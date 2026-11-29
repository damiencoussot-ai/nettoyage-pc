// Velox - radar des pas (5.26) : une petite carte ronde dans l'overlay en jeu, façon mini-carte, qui montre d'où
// viennent les pas que « Pas boostés » remonte. Rien n'est lu dans le jeu : seulement le son qu'il envoie au câble
// (celui que tu entends au casque). Pas d'injection, pas de lecture de sa mémoire, l'overlay reste une fenêtre à part.
//
// Ce que le son permet, et ce qu'il ne permet pas :
// - en 5.1 / 7.1 (jeu réglé en son surround vers le câble), chaque voie a sa place autour de toi (avant, côtés,
//   arrière) : la part de chaque voie donne un angle sur 360°. Le jeu répartit un pas entre les deux voies les plus
//   proches de sa direction, l'angle est donc assez juste (à une vingtaine de degrés près) ;
// - en stéréo, un pas devant et un pas derrière donnent exactement le même son : le radar ne montre que gauche /
//   droite, sous forme d'une barre qui traverse la carte de l'avant à l'arrière (« quelque part sur cette ligne ») ;
// - jamais de vraie distance : un pas fort est dessiné plus près du centre qu'un pas faible, c'est tout. Un pas
//   discret (accroupi, atout silencieux) tout proche peut donc apparaître loin.
// Le moteur audio (processus à part) écrit les derniers pas dans une petite zone de mémoire partagée (rien sur le
// disque) ; l'overlay la relit 20 fois par seconde. Coupé de base : la plupart des tournois interdisent ce genre de
// radar, et le règlement de Call of Duty interdit les logiciels non autorisés qui donnent un avantage.
using System;
using System.IO.MemoryMappedFiles;

namespace NettoyagePC
{
    /// <summary>Un pas vu par le radar.</summary>
    internal struct PointRadar
    {
        /// <summary>Instant (TickCount64) ; 0 : vide.</summary>
        public long Instant;
        /// <summary>Direction en degrés : 0 devant, 90 à droite, 180 derrière, -90 à gauche. En stéréo : -90 à 90.</summary>
        public double Angle;
        /// <summary>Niveau du pas dans la bande des pas (dB, avant remontée).</summary>
        public double Niveau;
        /// <summary>Netteté de la direction (0 : son partout, 1 : une seule direction).</summary>
        public double Nettete;
        /// <summary>Vrai : stéréo (avant et arrière confondus).</summary>
        public bool Stereo;
        /// <summary>Remontée du pas (dB) : sert à garder le plus net d'un paquet.</summary>
        public double Force;
    }

    internal static class RadarPas
    {
        /// <summary>Temps pendant lequel un pas reste sur la carte (il s'efface peu à peu), ms.</summary>
        public const int DureeVisible = 1500;
        /// <summary>Au plus un point toutes les 70 ms (un pas dure ~70 ms : un point par pas, pas dix).</summary>
        public const int IntervalleMin = 70;
        /// <summary>Points gardés dans la mémoire partagée.</summary>
        public const int Places = 24;
        /// <summary>Niveaux (dB) dessinés au bord (faible) et près du centre (fort).</summary>
        public const double NiveauLoin = -60, NiveauPres = -22;

        // ------------------------------------------------------------------ direction d'après les voies

        /// <summary>Place des voies autour du joueur (degrés, 0 devant, positif à droite), ordre Windows. NaN : voie sans
        /// direction (caisson de basses). 4 voies : quadriphonie ; 6 : 5.1 (arrière à ±110°) ; 8 : 7.1.</summary>
        public static double[] AnglesVoies(int canaux)
        {
            const double N = double.NaN;
            switch (canaux)
            {
                case 2: return new[] { -90.0, 90 };
                case 4: return new[] { -45.0, 45, -135, 135 };
                case 6: return new[] { -30.0, 30, 0, N, -110, 110 };
                case 8: return new[] { -30.0, 30, 0, N, -150, 150, -90, 90 };
                default: return null;
            }
        }

        /// <summary>Direction d'un son d'après la puissance de chaque voie (somme des directions pondérée par la puissance).
        /// Faux si le son est trop faible ou le nombre de voies inconnu. En stéréo, l'angle va de -90 (tout à gauche) à 90.</summary>
        public static bool Direction(double[] puissance, int canaux, out double angle, out double nettete)
        {
            angle = 0; nettete = 0;
            if (puissance == null) return false;
            if (canaux == 2)
            {
                double g = puissance[0], d = puissance[1], s = g + d;
                if (!(s > 1e-14)) return false;
                // loi de panoramique à puissance constante : g = cos²(θ), d = sin²(θ) avec θ de 0 (gauche) à 90° (droite)
                angle = Math.Atan2(Math.Sqrt(d), Math.Sqrt(g)) * 180 / Math.PI * 2 - 90;
                nettete = Math.Abs(g - d) / s;
                return true;
            }
            var a = AnglesVoies(canaux);
            if (a == null) return false;
            double x = 0, y = 0, tot = 0;
            for (int c = 0; c < canaux && c < puissance.Length; c++)
            {
                if (double.IsNaN(a[c])) continue;
                double p = Math.Max(0, puissance[c]), r = a[c] * Math.PI / 180;
                x += p * Math.Sin(r); y += p * Math.Cos(r); tot += p;
            }
            if (!(tot > 1e-14)) return false;
            nettete = Math.Min(1, Math.Sqrt(x * x + y * y) / tot);
            if (nettete < 0.05) return false;   // son venu de partout : pas de direction
            angle = Math.Atan2(x, y) * 180 / Math.PI;
            return true;
        }

        /// <summary>Carte en mode stéréo (avant et arrière confondus) : d'après le dernier pas reçu, sinon d'après le nombre
        /// de voies du son du jeu (inconnu : stéréo, le cas le plus courant).</summary>
        public static bool EstStereo(PointRadar[] points, int canaux)
        {
            if (points != null && points.Length > 0) return points[points.Length - 1].Stereo;
            return canaux <= 2 || AnglesVoies(canaux) == null;
        }

        /// <summary>Écart entre deux angles (degrés, 0 à 180).</summary>
        public static double Ecart(double a, double b)
        {
            double d = Math.Abs(((a - b) % 360 + 360) % 360);
            return d > 180 ? 360 - d : d;
        }

        /// <summary>Distance au centre sur la carte (0 centre, 1 bord) : un pas fort est dessiné près de toi, un faible
        /// au bord. Ce n'est pas une vraie distance.</summary>
        public static double Rayon(double niveauDb)
        {
            double k = (niveauDb - NiveauLoin) / (NiveauPres - NiveauLoin);
            return 0.92 - 0.62 * Math.Max(0, Math.Min(1, k));
        }

        /// <summary>Position du point sur la carte (x vers la droite, y vers l'avant, de -1 à 1). En stéréo : x seulement
        /// (y = 0, la barre est dessinée de l'avant à l'arrière).</summary>
        public static void Position(PointRadar p, out double x, out double y)
        {
            double r = Rayon(p.Niveau), a = p.Angle * Math.PI / 180;
            if (p.Stereo) { x = Math.Sin(a) * r; y = 0; return; }
            x = Math.Sin(a) * r; y = Math.Cos(a) * r;
        }

        /// <summary>Opacité d'un point selon son âge (1 à l'arrivée, 0 après DureeVisible).</summary>
        public static double Opacite(long instant, long maintenant)
        {
            if (instant <= 0 || maintenant < instant) return 0;
            long age = maintenant - instant;
            if (age >= DureeVisible) return 0;
            return age < 250 ? 1 : 1 - (age - 250) / (double)(DureeVisible - 250);
        }

        // ------------------------------------------------------------------ du moteur à la mémoire partagée

        private static PointRadar enAttente;
        private static long dernierEcrit;

        /// <summary>(moteur audio) Le pas le plus net du dernier paquet (Force 0 : aucun) est écrit, au plus un toutes les
        /// IntervalleMin ms ; un pas venu trop tôt attend le suivant (le plus fort est gardé).</summary>
        public static void Publier(ref PointRadar candidat, double seuil, long maintenant, AnneauRadar anneau)
        {
            if (candidat.Force >= seuil && candidat.Force > enAttente.Force) { enAttente = candidat; enAttente.Instant = maintenant; }
            candidat = default(PointRadar);
            if (enAttente.Force <= 0 || maintenant - dernierEcrit < IntervalleMin) return;
            if (anneau != null) anneau.Ecrire(enAttente);
            dernierEcrit = maintenant; enAttente = default(PointRadar);
        }

        /// <summary>(moteur audio) Même chose vers la mémoire partagée de Windows.</summary>
        public static void Publier(ref PointRadar candidat, double seuil) { Publier(ref candidat, seuil, Environment.TickCount64, Memoire()); }

        /// <summary>(essais) Oublie le point en attente.</summary>
        internal static void Oublier() { enAttente = default(PointRadar); dernierEcrit = 0; }

        /// <summary>(overlay) Pas encore visibles. Moteur absent : aucun.</summary>
        public static PointRadar[] Lire()
        {
            var m = Memoire();
            return m == null ? new PointRadar[0] : m.Lire(Environment.TickCount64);
        }

        private const string NomMemoire = @"Local\VeloxRadarPas";
        private static MemoryMappedFile memoire;
        private static AnneauRadar anneauWindows;
        private static long prochainEssai;

        private static AnneauRadar Memoire()
        {
            if (anneauWindows != null) return anneauWindows;
            if (!OperatingSystem.IsWindows()) return null;
            long t = Environment.TickCount64;
            if (t < prochainEssai) return null;
            prochainEssai = t + 2000;
            try
            {
                memoire = MemoryMappedFile.CreateOrOpen(NomMemoire, AnneauRadar.Taille, MemoryMappedFileAccess.ReadWrite);
                var vue = memoire.CreateViewAccessor(0, AnneauRadar.Taille, MemoryMappedFileAccess.ReadWrite);
                anneauWindows = new AnneauRadar(i => vue.ReadInt64(i * 8), (i, v) => vue.Write(i * 8, v));
            }
            catch
            {
                try { if (memoire != null) memoire.Dispose(); } catch { }
                memoire = null; anneauWindows = null;
            }
            return anneauWindows;
        }
    }

    /// <summary>Anneau des derniers pas, sur des entiers de 64 bits (mémoire partagée sous Windows, tableau dans les essais).
    /// Case 0 : nombre de pas écrits ; puis 3 cases par place : instant, angle + niveau, netteté + stéréo.</summary>
    internal sealed class AnneauRadar
    {
        public const int Taille = (1 + 3 * RadarPas.Places) * 8;
        private readonly Func<int, long> lire; private readonly Action<int, long> ecrire;

        public AnneauRadar(Func<int, long> lire, Action<int, long> ecrire) { this.lire = lire; this.ecrire = ecrire; }

        /// <summary>Anneau en mémoire ordinaire (essais).</summary>
        public static AnneauRadar EnMemoire()
        {
            var t = new long[Taille / 8];
            return new AnneauRadar(i => t[i], (i, v) => t[i] = v);
        }

        private static long Paire(float a, float b) { return ((long)BitConverter.SingleToInt32Bits(a) << 32) | (uint)BitConverter.SingleToInt32Bits(b); }
        private static float Haut(long v) { return BitConverter.Int32BitsToSingle((int)(v >> 32)); }
        private static float Bas(long v) { return BitConverter.Int32BitsToSingle((int)(v & 0xFFFFFFFF)); }

        public void Ecrire(PointRadar p)
        {
            try
            {
                long n = lire(0);
                int b = 1 + (int)(((n % RadarPas.Places) + RadarPas.Places) % RadarPas.Places) * 3;
                ecrire(b, 0);   // place vidée pendant l'écriture : l'overlay ne lit jamais un pas à moitié écrit
                ecrire(b + 1, Paire((float)p.Angle, (float)p.Niveau));
                ecrire(b + 2, Paire((float)p.Nettete, p.Stereo ? 1 : 0));
                ecrire(b, p.Instant);
                ecrire(0, n + 1);
            }
            catch { }
        }

        /// <summary>Pas encore visibles à cet instant (plus anciens d'abord).</summary>
        public PointRadar[] Lire(long maintenant)
        {
            var l = new System.Collections.Generic.List<PointRadar>();
            try
            {
                for (int k = 0; k < RadarPas.Places; k++)
                {
                    int b = 1 + k * 3;
                    long t = lire(b);
                    if (RadarPas.Opacite(t, maintenant) <= 0) continue;
                    long a = lire(b + 1), c = lire(b + 2);
                    if (lire(b) != t) continue;   // réécrit pendant la lecture
                    float angle = Haut(a), niveau = Bas(a), nettete = Haut(c);
                    if (float.IsNaN(angle) || float.IsNaN(niveau) || float.IsNaN(nettete)) continue;
                    l.Add(new PointRadar { Instant = t, Angle = angle, Niveau = niveau, Nettete = nettete, Stereo = Bas(c) != 0 });
                }
            }
            catch { }
            l.Sort((x, y) => x.Instant.CompareTo(y.Instant));
            return l.ToArray();
        }
    }
}
