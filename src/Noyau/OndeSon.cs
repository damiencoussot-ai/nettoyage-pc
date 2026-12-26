// Velox - « L'Onde » du Studio son (26/12/2026) : le son que « Pas boostés » envoie au casque, partagé en mémoire pour que
// la page puisse le dessiner. L'écoute de Windows (CapteurAudio) lit la sortie par défaut, c'est-à-dire le câble quand
// Pas boostés tourne : le son d'AVANT Velox. Ici, c'est celui d'APRÈS (et, pendant « Réécouter sans / avec », ce qu'on
// entend vraiment). Le moteur ne copie rien tant que personne ne regarde : la page redemande le son à chaque lecture,
// et la demande expire toute seule. Aucun calcul dans le fil du son, seulement une copie en mono ; le spectre est
// calculé par la page.
using System;
using System.IO.MemoryMappedFiles;

namespace NettoyagePC
{
    internal static class OndeSon
    {
        /// <summary>Échantillons gardés (mono) : le double de ce que l'analyse lit, pour ne pas lire pendant l'écriture.</summary>
        internal const int Longueur = 2 * AnalyseurSpectre.Taille;
        /// <summary>Le moteur arrête de copier si la page n'a rien lu depuis ce délai ; la page considère le son absent si
        /// le moteur n'a rien écrit depuis ce délai (ms).</summary>
        internal const int DemandeMs = 1500, PerimeMs = 400;

        // [0..8) instant de la dernière demande, [8..16) nombre d'échantillons écrits depuis le début, [16..24) instant de
        // la dernière écriture, [24..28) fréquence, [32..) les échantillons en anneau
        private const string NomMemoire = @"Local\VeloxOndeSon";
        private const int Entete = 32, Taille = Entete + 4 * Longueur;
        private static MemoryMappedFile memoire;
        private static MemoryMappedViewAccessor vue;
        private static long prochainEssai;
        private static float[] mono = new float[1024];

        private static MemoryMappedViewAccessor Vue()
        {
            if (vue != null) return vue;
            if (!OperatingSystem.IsWindows()) return null;
            long t = Environment.TickCount64;
            if (t < prochainEssai) return null;
            prochainEssai = t + 2000;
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

        /// <summary>(essais) Mémoire sans nom, neuve, qui marche aussi hors de Windows. Faux : la retire.</summary>
        internal static void PourEssai(bool oui)
        {
            if (vue != null) vue.Dispose(); if (memoire != null) memoire.Dispose();
            memoire = oui ? MemoryMappedFile.CreateNew(null, Taille) : null;
            vue = oui ? memoire.CreateViewAccessor(0, Taille) : null;
        }

        /// <summary>(moteur) Copie ce paquet en mono si une page le demande. Ne lève jamais d'erreur.</summary>
        public static void Publier(float[] tampon, int images, int canaux, int fe)
        {
            var v = Vue();
            if (v == null || images <= 0 || canaux <= 0) return;
            try
            {
                long t = Environment.TickCount64, demande = v.ReadInt64(0);
                if (demande == 0 || t - demande > DemandeMs) return;
                int debut = Math.Max(0, images - Longueur), n = images - debut;
                if (mono.Length < n) mono = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float s = 0; int o = (debut + i) * canaux;
                    for (int c = 0; c < canaux; c++) s += tampon[o + c];
                    mono[i] = s / canaux;
                }
                long ecrits = v.ReadInt64(8);
                int pos = (int)(ecrits % Longueur), un = Math.Min(n, Longueur - pos);
                v.WriteArray(Entete + 4 * pos, mono, 0, un);
                if (n > un) v.WriteArray(Entete, mono, un, n - un);
                v.Write(24, fe);
                v.Write(16, t);
                v.Write(8, ecrits + n);
            }
            catch { }
        }

        /// <summary>(page) Demande le son et lit les derniers échantillons. Null si le moteur n'envoie rien (coupé, casque
        /// absent, ou première demande : le son arrive au paquet suivant).</summary>
        public static float[] Lire(out int fe)
        {
            fe = 48000;
            var v = Vue();
            if (v == null) return null;
            try
            {
                long t = Environment.TickCount64;
                v.Write(0, t);
                if (t - v.ReadInt64(16) > PerimeMs) return null;
                long ecrits = v.ReadInt64(8);
                if (ecrits < AnalyseurSpectre.Taille) return null;
                int f = v.ReadInt32(24); if (f > 0) fe = f;
                var r = new float[AnalyseurSpectre.Taille];
                int pos = (int)((ecrits - r.Length) % Longueur), un = Math.Min(r.Length, Longueur - pos);
                v.ReadArray(Entete + 4 * pos, r, 0, un);
                if (r.Length > un) v.ReadArray(Entete, r, un, r.Length - un);
                return r;
            }
            catch { return null; }
        }

        /// <summary>(page) Spectre (dB par bande d'AnalyseurSpectre) du son envoyé au casque, ou null.</summary>
        public static float[] Spectre()
        {
            int fe; var s = Lire(out fe);
            return s == null ? null : AnalyseurSpectre.Analyser(s, fe);
        }

        /// <summary>Hauteur d'une bande dans le relief (0 à 1). Le son d'un jeu baisse naturellement vers les aigus : 3 dB
        /// par octave sont rendus, sinon les pas resteraient invisibles à côté des graves.</summary>
        internal static double Hauteur(int bande, float db)
        {
            if (float.IsNaN(db)) return 0;
            double octaves = Math.Max(0, Math.Log(AnalyseurSpectre.Centres[bande] / 100, 2));
            double h = Math.Max(0, Math.Min(1, (db + 72 + 3 * octaves) / 66));
            return Math.Pow(h, 1.6);
        }
    }
}
