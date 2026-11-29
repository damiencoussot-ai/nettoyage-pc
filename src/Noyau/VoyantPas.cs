// Velox - voyant des pas dans l'overlay en jeu (5.25) : quand « Pas boostés » remonte un pas, le moteur audio (processus
// à part) note de quel côté il vient (gauche, centre ou droite) ; l'overlay allume le voyant de ce côté un court instant.
// En stéréo, un pas juste devant et un pas juste derrière arrivent tous les deux au centre : le voyant ne dit pas
// « devant » ou « derrière », seulement « centre ». Les tirs et explosions (sons forts) ne sont jamais remontés, ils
// n'allument donc rien ; un son continu (vent, moteur) non plus.
// Le moteur et la fenêtre se parlent par une petite zone de mémoire partagée (rien n'est écrit sur le disque, 20 fois
// par seconde, pendant toute une partie). Le voyant est désactivable : certains tournois interdisent ce genre de radar.
using System;
using System.IO.MemoryMappedFiles;

namespace NettoyagePC
{
    internal static class VoyantPas
    {
        public const int Gauche = 0, Centre = 1, Droite = 2;
        /// <summary>Écart gauche/droite (dB, bande des pas) à partir duquel un pas vient d'un côté. En dessous : centre.</summary>
        public const double EcartCote = 4;
        /// <summary>Temps pendant lequel un voyant reste allumé après le dernier pas de ce côté (ms).</summary>
        public const int DureeAllume = 350;
        /// <summary>Un pas allume le voyant s'il a été remonté d'au moins cette part de la remontée maximale du réglage
        /// (et d'au moins 2 dB) : un frémissement du fond, à peine remonté, n'allume rien.</summary>
        public const double PartSeuil = 0.4;

        /// <summary>Côté d'un pas d'après son niveau à gauche et à droite (dB).</summary>
        public static int Cote(double gaucheDb, double droiteDb)
        {
            double e = gaucheDb - droiteDb;
            return e >= EcartCote ? Gauche : e <= -EcartCote ? Droite : Centre;
        }

        /// <summary>Remontée (dB) à partir de laquelle un pas allume le voyant, pour un réglage (remontée maximale).</summary>
        public static double Seuil(double renfortMax) { return Math.Max(2, PartSeuil * renfortMax); }

        /// <summary>Voyant allumé : un pas de ce côté a été noté il y a moins de DureeAllume ms (horloge TickCount64,
        /// commune à tous les programmes). 0 : jamais.</summary>
        public static bool Allume(long dernierPas, long maintenant)
        {
            return dernierPas > 0 && maintenant >= dernierPas && maintenant - dernierPas < DureeAllume;
        }

        // ------------------------------------------------------------------ mémoire partagée (Windows)
        // 3 entiers de 64 bits : instant (TickCount64) du dernier pas remonté à gauche, au centre, à droite.

        private const string NomMemoire = @"Local\VeloxVoyantPas";
        private const int Taille = 3 * 8;
        private static MemoryMappedFile memoire;
        private static MemoryMappedViewAccessor vue;
        private static long prochainEssai;

        private static MemoryMappedViewAccessor Vue()
        {
            if (vue != null) return vue;
            if (!OperatingSystem.IsWindows()) return null;
            long t = Environment.TickCount64;
            if (t < prochainEssai) return null;
            prochainEssai = t + 2000;   // refusé (droits, mémoire) : réessayé dans 2 s, pas à chaque paquet de son
            try
            {
                memoire = MemoryMappedFile.CreateOrOpen(NomMemoire, Taille, MemoryMappedFileAccess.ReadWrite);
                vue = memoire.CreateViewAccessor(0, Taille, MemoryMappedFileAccess.ReadWrite);
            }
            catch
            {
                try { if (memoire != null) memoire.Dispose(); } catch { }
                memoire = null; vue = null;
            }
            return vue;
        }

        /// <summary>(moteur audio) Note les pas remontés depuis le dernier paquet : remontée (dB) par côté, remise à zéro.</summary>
        public static void Publier(double[] remonteeParCote, double seuil)
        {
            if (remonteeParCote == null) return;
            bool un = false;
            for (int k = 0; k < 3; k++) if (remonteeParCote[k] >= seuil) un = true;
            if (un)
            {
                var v = Vue();
                if (v != null)
                {
                    long t = Environment.TickCount64;
                    try { for (int k = 0; k < 3; k++) if (remonteeParCote[k] >= seuil) v.Write(k * 8, t); } catch { }
                }
            }
            for (int k = 0; k < 3; k++) remonteeParCote[k] = 0;
        }

        /// <summary>(overlay) Voyants allumés en ce moment : gauche, centre, droite. Moteur absent : tout éteint.</summary>
        public static bool[] Lire()
        {
            var r = new bool[3];
            var v = Vue();
            if (v == null) return r;
            long t = Environment.TickCount64;
            try { for (int k = 0; k < 3; k++) r[k] = Allume(v.ReadInt64(k * 8), t); } catch { }
            return r;
        }
    }
}
