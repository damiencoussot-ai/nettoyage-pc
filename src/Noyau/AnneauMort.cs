// Velox - « Réécouter ma mort » (Premium) : la partie qui tourne dans le moteur « Pas boostés ». Les dernières secondes du
// jeu sont gardées en mémoire, sans et avec Velox. Une touche (F10 de base), appuyée juste après une mort, les met de côté
// dans des fichiers. Rien n'est affiché ni joué pendant la partie : la réécoute se fait après, dans le Studio son.
//
// Le fil du son ne fait que recopier son paquet dans un anneau (aucune allocation, aucun disque). La touche, la copie et
// l'écriture des fichiers sont dans un autre fil : l'anneau est plus long que ce qui est gardé (quatre secondes d'avance),
// la copie est donc finie bien avant que le son qu'elle lit soit remplacé.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NettoyagePC
{
    /// <summary>Les dernières secondes du jeu, sans et avec Velox, en stéréo 16 bits quel que soit le nombre de voies reçues.</summary>
    internal sealed class AnneauMort
    {
        /// <summary>Secondes gardées avant la touche, un peu après (la touche est parfois appuyée juste avant la fin), et
        /// avance de l'anneau sur la copie.</summary>
        public const int AvantS = 30, ApresS = 2, AvanceS = 4;
        public readonly int Canaux, Frequence;
        private readonly int capacite;              // images
        private readonly short[] sans, avec;
        /// <summary>Le son de chaque voie après Pas boostés, avant le son 3D (5.1 et 7.1 seulement, moitié du niveau) : il permet de
        /// réentendre la même mort avec chaque profil du son 3D. Environ 28 Mo de mémoire en 7.1.</summary>
        private readonly short[] voies;
        // énergie de chaque voie reçue, seconde par seconde (l'anneau est en stéréo : sans elle, rien ne dirait si les côtés et
        // l'arrière d'un jeu en 7.1 portaient du son)
        private readonly double[] energies;
        private const int Secondes = AvantS + ApresS + AvanceS;
        private long seconde = -1;
        // devant, côtés, arrière (5.1 et 7.1 seulement) : énergie de chaque voie tous les 20 ms, dans la bande des pas et des tirs
        // (la même que l'analyse). C'est elle qui dira si un son venait de derrière : le son gardé, lui, est en stéréo.
        private const int ParSeconde = 50;
        private readonly int pas;
        private readonly double[] autour;           // null en stéréo
        private readonly DemoAudio.Biquad[] hauts, bas;
        private readonly DemoAudio.Biquad hautNeuf, basNeuf;
        private long tranche = -1;
        private long ecrites;                       // images écrites depuis le début

        public AnneauMort(int canaux, int frequence)
        {
            Canaux = Math.Max(1, canaux); Frequence = Math.Max(8000, frequence);
            capacite = Frequence * Secondes; energies = new double[Secondes * Canaux];
            sans = new short[2 * capacite]; avec = new short[2 * capacite];
            pas = Frequence / ParSeconde;
            if (Canaux != 6 && Canaux != 8) return;
            voies = new short[Canaux * capacite];
            autour = new double[Secondes * ParSeconde * Canaux];
            hauts = new DemoAudio.Biquad[Canaux]; bas = new DemoAudio.Biquad[Canaux];
            ReecouteMort.Bande(Frequence, out hautNeuf, out basNeuf);
            for (int c = 0; c < Canaux; c++) { hauts[c] = hautNeuf; bas[c] = basNeuf; }
        }

        /// <summary>Images reçues depuis le début.</summary>
        public long Images { get { return Interlocked.Read(ref ecrites); } }

        /// <summary>(fil du son) Garde le son d'origine de ce paquet, avant le traitement.</summary>
        public void GarderSans(float[] t, int images)
        {
            long s = ecrites / Frequence; int b = (int)(s % Secondes) * Canaux;
            if (s != seconde) { seconde = s; Array.Clear(energies, b, Canaux); }
            for (int i = 0, k = 0; i < images; i++) for (int c = 0; c < Canaux; c++, k++) { float v = t[k]; if (v > -4f && v < 4f) energies[b + c] += v * (double)v; }
            if (autour != null) MesurerAutour(t, images);
            Ranger(sans, t, images);
        }

        private void MesurerAutour(float[] t, int images)
        {
            int tranches = autour.Length / Canaux;
            for (int i = 0, k = 0; i < images; i++)
            {
                long s = (ecrites + i) / pas; int b = (int)(s % tranches) * Canaux;
                if (s != tranche)
                {
                    // voie muette : filtre remis à neuf, sinon il finit sur des nombres minuscules, très lents à calculer
                    if (tranche >= 0) { int p = (int)(tranche % tranches) * Canaux; for (int c = 0; c < Canaux; c++) if (!(autour[p + c] > 1e-20)) { hauts[c] = hautNeuf; bas[c] = basNeuf; } }
                    tranche = s; Array.Clear(autour, b, Canaux);
                }
                for (int c = 0; c < Canaux; c++, k++)
                {
                    if (c == 3) continue;   // caisson : il ne dit pas d'où vient un son
                    float v = t[k]; if (!(v > -4f && v < 4f)) v = 0;
                    double y = bas[c].Passer(hauts[c].Passer(v));
                    autour[b + c] += y * y;
                }
            }
        }

        /// <summary>(autre fil) Niveau de chaque voie tous les 20 ms dans les secondes gardées par Copier, un octet par voie :
        /// 2 × (dB + 120), 0 : rien. Null en stéréo.</summary>
        public byte[] Autour(long touche)
        {
            if (autour == null) return null;
            long fin = Math.Min(Images, touche + (long)ApresS * Frequence), debut = Math.Max(0, touche - (long)AvantS * Frequence);
            int tranches = autour.Length / Canaux, n = (int)(fin / pas - debut / pas);
            var r = new byte[n * Canaux];
            for (int k = 0; k < n; k++) for (int c = 0; c < Canaux; c++)
                r[k * Canaux + c] = (byte)Math.Max(0, Math.Min(255, Math.Round(2 * (120 + 10 * Math.Log10(autour[(int)((debut / pas + k) % tranches) * Canaux + c] / pas + 1e-12)))));
            return r;
        }

        /// <summary>(autre fil) Niveau moyen de chaque voie reçue (dB, −120 : rien) dans les secondes gardées par Copier.</summary>
        public double[] Voies(long touche)
        {
            long fin = Math.Min(Images, touche + (long)ApresS * Frequence), debut = Math.Max(0, touche - (long)AvantS * Frequence);
            var r = new double[Canaux];
            for (long s = debut / Frequence; s * Frequence < fin; s++) for (int c = 0; c < Canaux; c++) r[c] += energies[(int)(s % Secondes) * Canaux + c];
            for (int c = 0; c < Canaux; c++) r[c] = Math.Round(Math.Max(-120, 10 * Math.Log10(r[c] / Math.Max(1, fin - debut) + 1e-12)), 1);
            return r;
        }

        /// <summary>(fil du son) Garde le son traité du même paquet, et avance.</summary>
        public void GarderAvec(float[] t, int images, float gain = 1)
        {
            Ranger(avec, t, images, gain);
            Interlocked.Exchange(ref ecrites, ecrites + images);
        }

        /// <summary>(fil du son) Même chose avec le son déjà réuni en stéréo, tel qu'il part au casque (son 3D compris).</summary>
        public void GarderEcoute(float[] stereo, int images, float gain)
        {
            int p = (int)(ecrites % capacite);
            for (int i = 0; i < images; i++)
            {
                avec[2 * p] = Entier(stereo[2 * i] * gain); avec[2 * p + 1] = Entier(stereo[2 * i + 1] * gain);
                if (++p == capacite) p = 0;
            }
            Interlocked.Exchange(ref ecrites, ecrites + images);
        }

        /// <summary>(fil du son) Garde chaque voie du même paquet, traitée par Pas boostés (avant GarderAvec, qui avance).</summary>
        public void GarderVoies(float[] t, int images)
        {
            if (voies == null) return;
            int p = (int)(ecrites % capacite) * Canaux;
            for (int i = 0, k = 0; i < images; i++)
            {
                for (int c = 0; c < Canaux; c++) voies[p++] = Entier(0.5f * t[k++]);
                if (p == voies.Length) p = 0;
            }
        }

        /// <summary>(autre fil) Chaque voie des secondes gardées par Copier. Null en stéréo, ou si le son a été remplacé.</summary>
        public short[] CopierVoies(long touche)
        {
            if (voies == null) return null;
            long fin = Math.Min(Images, touche + (long)ApresS * Frequence), debut = Math.Max(0, touche - (long)AvantS * Frequence);
            var r = Extraire(voies, debut, fin, Canaux);
            return Images - debut > capacite - Frequence / 2 ? null : r;
        }

        private void Ranger(short[] dest, float[] t, int images, float gain = 1)
        {
            int p = (int)(ecrites % capacite);
            for (int i = 0; i < images; i++)
            {
                float g, d; Stereo(t, i * Canaux, Canaux, out g, out d);
                dest[2 * p] = Entier(g * gain); dest[2 * p + 1] = Entier(d * gain);
                if (++p == capacite) p = 0;
            }
        }

        private static short Entier(float v)
        {
            if (!(v > -1f)) return v <= -1f ? (short)-32767 : (short)0;   // (NaN : silence)
            return (short)(v >= 1f ? 32767 : v * 32767f);
        }

        /// <summary>Une image ramenée à deux voies. Ordre de Windows : avant gauche et droite, centre, caisson, puis des paires
        /// gauche / droite ; en quadri, deux paires. Chaque côté garde son côté. Au-delà de deux voies, tout est baissé de
        /// moitié pour ne pas saturer.</summary>
        internal static void Stereo(float[] t, int b, int canaux, out float g, out float d)
        {
            if (canaux == 1) { g = d = t[b]; return; }
            g = t[b]; d = t[b + 1];
            if (canaux == 2) return;
            if (canaux != 4) { float c = 0.7071f * t[b + 2]; g += c; d += c; }
            for (int k = canaux == 4 ? 2 : canaux == 5 ? 3 : 4; k + 1 < canaux; k += 2) { g += t[b + k]; d += t[b + k + 1]; }
            g *= 0.5f; d *= 0.5f;
        }

        /// <summary>
        /// (autre fil) Copie les dernières secondes : au plus AvantS avant l'image « touche », jusqu'à ApresS après. Faux s'il y
        /// a moins de 2 s, ou si le son a été remplacé pendant la copie. « position » : la touche, en images dans la copie.
        /// </summary>
        public bool Copier(long touche, out short[] s, out short[] a, out long position)
        {
            s = a = null; position = 0;
            long fin = Math.Min(Images, touche + (long)ApresS * Frequence), debut = Math.Max(0, touche - (long)AvantS * Frequence);
            if (fin - debut < 2L * Frequence) return false;
            s = Extraire(sans, debut, fin); a = Extraire(avec, debut, fin);
            if (Images - debut > capacite - Frequence / 2) { s = a = null; return false; }
            position = Math.Max(0, Math.Min(fin, touche) - debut);
            return true;
        }

        private short[] Extraire(short[] src, long debut, long fin, int largeur = 2)
        {
            int n = (int)(fin - debut), p = (int)(debut % capacite), premier = Math.Min(n, capacite - p);
            var r = new short[largeur * n];
            Array.Copy(src, largeur * p, r, 0, largeur * premier);
            if (premier < n) Array.Copy(src, 0, r, largeur * premier, largeur * (n - premier));
            return r;
        }
    }

    /// <summary>Le fil qui surveille la touche et écrit les fichiers.</summary>
    internal sealed class VeilleurMort
    {
        /// <summary>Deux appuis rapprochés sont la même mort.</summary>
        internal const int EcartMs = 5000;
        private volatile AnneauMort anneau;
        /// <summary>(fil du son) Profil du son 3D qui joue vraiment en ce moment (0 : aucun), noté avec la mort.</summary>
        public volatile int Relief;
        private int reliefTouche;
        private volatile string jeu = "", reglage = "";
        private volatile bool actif; private volatile int touche, canaux = 2, frequence = 48000;
        private volatile bool fin;
        private readonly Thread fil;
        private readonly Func<int, bool> enfoncee;
        private readonly Func<long> horloge;
        private bool avant = true; private long dernierAppui = long.MinValue / 2, echeance; private bool enAttente;
        private long imageTouche; private AnneauMort anneauTouche; private string jeuTouche, reglageTouche; private DateTime quand;

        public VeilleurMort(Func<int, bool> lireTouche = null, Func<long> heure = null)
        {
            enfoncee = lireTouche ?? (vk => (GetAsyncKeyState(vk) & 0x8000) != 0);
            horloge = heure ?? (() => Environment.TickCount64);
            if (lireTouche != null) return;   // (essais) tours faits à la main
            fil = new Thread(() =>
            {
                while (!fin) { try { Tour(); } catch (Exception ex) { enAttente = false; JournalDemarrage.Erreur("réécouter ma mort", ex); ReecouteMort.NoterEchec(DateTime.Now); } Thread.Sleep(actif || enAttente ? 15 : 250); }
                try { if (enAttente) Garder(); } catch (Exception ex) { JournalDemarrage.Erreur("réécouter ma mort", ex); }   // moteur arrêté juste après la touche
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Velox réécouter ma mort" };
            fil.Start();
        }

        /// <summary>(fil du son) Ce qui est en service : simples affectations. L'anneau est créé (et rendu, le jeu fermé) par
        /// l'autre fil : pas de grosse allocation dans le fil du son.</summary>
        public void Suivre(bool allume, int vk, string jeuCle, int voies, int fe) { touche = vk; jeu = jeuCle ?? ""; canaux = voies; frequence = fe; actif = allume && jeu != ""; }

        /// <summary>(fil du son) L'anneau à remplir pour ce format, ou null.</summary>
        public AnneauMort Anneau(int voies, int fe) { var a = anneau; return a != null && a.Canaux == voies && a.Frequence == fe ? a : null; }

        /// <summary>(fil du son) Réglage du moteur, noté avec la mort.</summary>
        public void Reglage(string texte) { reglage = texte ?? ""; }

        /// <summary>Un tour : la touche vient-elle d'être enfoncée, et y a-t-il une mort à écrire ?</summary>
        internal string Tour()
        {
            long t = horloge();
            if (actif)
            {
                int voies = canaux, fe = frequence;
                if (Anneau(voies, fe) == null) anneau = new AnneauMort(voies, fe);
                bool b = enfoncee(touche);
                // Ctrl, Alt ou Maj avec la touche : un autre raccourci (Ctrl+Alt+F10 de Velox, Alt+F10 de NVIDIA)
                if (b && !avant && !enAttente && t - dernierAppui >= EcartMs && !enfoncee(0x10) && !enfoncee(0x11) && !enfoncee(0x12))
                {
                    var a = anneau;
                    if (a != null)
                    {
                        dernierAppui = t; anneauTouche = a; imageTouche = a.Images; jeuTouche = jeu; reglageTouche = reglage; reliefTouche = Relief; quand = DateTime.Now;
                        enAttente = true; echeance = t + 1000 * AnneauMort.ApresS;
                    }
                }
                avant = b;
            }
            else { avant = true; anneau = null; }   // touche déjà enfoncée quand le jeu arrive : pas comptée
            return enAttente && t >= echeance ? Garder() : null;
        }

        private string Garder()
        {
            enAttente = false;
            var a = anneauTouche; anneauTouche = null;
            short[] s, v; long position;
            if (a == null || !a.Copier(imageTouche, out s, out v, out position)) return "";
            return ReecouteMort.Ecrire(quand, jeuTouche, reglageTouche, a.Frequence, position, s, v, a.Voies(imageTouche), a.Autour(imageTouche), a.CopierVoies(imageTouche), a.Canaux, reliefTouche);
        }

        /// <summary>Arrête le fil ; une mort en attente est écrite avant.</summary>
        public void Arreter() { fin = true; if (fil != null) fil.Join(3000); }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);
    }
}
