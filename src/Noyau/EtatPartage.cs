// Velox - état du moteur « Pas boostés » partagé en mémoire (05/12/2026).
// Avant, le moteur réécrivait moteur-son-etat.txt deux fois par seconde pendant toute la partie (fichier temporaire puis
// remplacement) : autant d'écritures sur le disque, chacune relue par l'antivirus, pendant que le jeu tourne. L'état
// passe maintenant par une petite zone de mémoire partagée (comme le voyant des pas), lue par la page, l'overlay et le
// gardien. Le fichier n'est plus écrit que quand l'état change vraiment (allumé, arrêté, erreur, casque absent) et au plus
// toutes les 5 s sinon : il reste le repli si la mémoire partagée n'est pas lisible.
using System;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace NettoyagePC
{
    internal static class EtatPartage
    {
        /// <summary>Le fichier d'état est réécrit au plus tard après ce délai même sans changement (ms).</summary>
        public const int FichierToutesLesMs = 5000;
        /// <summary>Un état plus ancien que ce délai veut dire que le moteur ne tourne plus (ms). Mémoire : 4 s ; fichier,
        /// écrit moins souvent : 12 s.</summary>
        public const int PerimeMemoireMs = 4000, PerimeFichierMs = 12000;

        /// <summary>
        /// Faut-il aussi écrire le fichier ? Oui à la première écriture, quand ce qui compte change (marche, erreur, casque
        /// absent, jeu, réécoute, enregistrement long) et au plus tard toutes les 5 s. Les niveaux qui bougent sans cesse
        /// (réduction, retard, secondes) ne déclenchent pas d'écriture.
        /// </summary>
        public static bool EcrireFichier(string ligneAvant, string ligne, long depuisMs)
        {
            if (ligneAvant == null || depuisMs >= FichierToutesLesMs) return true;
            return Essentiel(ligneAvant) != Essentiel(ligne);
        }

        /// <summary>Champs d'une ligne d'état qui changent rarement : marche, jeu, erreur, réécoute (phase), clé du jeu,
        /// enregistrement long en cours, casque absent.</summary>
        internal static string Essentiel(string ligne)
        {
            var p = (ligne ?? "").Split('|');
            Func<int, string> c = i => i < p.Length ? p[i] : "";
            return c(0) + "|" + c(3) + "|" + c(4) + "|" + c(7) + "|" + c(10) + "|" + (c(12) != "" && c(12) != "0" ? "1" : "0") + "|" + c(15);
        }

        // ------------------------------------------------------------------ mémoire partagée (Windows)
        // [0..8) compteur de version (impair pendant une écriture), [8..16) instant TickCount64 de l'écriture,
        // [16..20) longueur, [20..) la ligne en UTF-8.

        private const string NomMemoire = @"Local\VeloxMoteurSonEtat";
        internal const int Taille = 1024;
        private const int Entete = 20;
        private static MemoryMappedFile memoire;
        private static MemoryMappedViewAccessor vue;
        private static long prochainEssai;
        private static readonly object verrou = new object();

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

        /// <summary>(moteur) Publie la ligne d'état. Faux si la mémoire partagée n'est pas disponible.</summary>
        public static bool Publier(string ligne)
        {
            lock (verrou)
            {
                var v = Vue();
                if (v == null) return false;
                try
                {
                    var o = Encoder(ligne);
                    long n = v.ReadInt64(0);
                    if ((n & 1) != 0) n++;
                    v.Write(0, n + 1);   // écriture en cours
                    v.Write(16, o.Length);
                    v.WriteArray(Entete, o, 0, o.Length);
                    v.Write(8, Environment.TickCount64);
                    v.Write(0, n + 2);   // fini
                    return true;
                }
                catch { return false; }
            }
        }

        /// <summary>(page, overlay, gardien) Ligne publiée il y a moins de 4 s, sinon null. « connue » : la mémoire a déjà
        /// été écrite par un moteur ; dans ce cas, une ligne trop ancienne veut dire moteur arrêté (le fichier, moins à
        /// jour, n'est pas relu). Sinon (mémoire illisible, ancien moteur) l'appelant relit le fichier.</summary>
        public static string Lire(out bool connue)
        {
            connue = false;
            MemoryMappedViewAccessor v;
            lock (verrou) v = Vue();   // overlay et veille lisent depuis deux fils : une seule ouverture
            if (v == null) return null;
            try
            {
                for (int essai = 0; essai < 3; essai++)
                {
                    long n1 = v.ReadInt64(0);
                    if (n1 == 0) return null;   // jamais écrite
                    if ((n1 & 1) != 0) { System.Threading.Thread.Yield(); continue; }
                    long t = v.ReadInt64(8);
                    int l = v.ReadInt32(16);
                    if (l < 0 || l > Taille - Entete) return null;
                    var o = new byte[l];
                    v.ReadArray(Entete, o, 0, l);
                    if (v.ReadInt64(0) != n1) continue;   // réécrite pendant la lecture
                    connue = true;
                    if (Environment.TickCount64 - t > PerimeMemoireMs) return null;
                    return Encoding.UTF8.GetString(o);
                }
            }
            catch { }
            return null;
        }

        /// <summary>Ligne en UTF-8, coupée pour tenir dans la zone partagée.</summary>
        internal static byte[] Encoder(string ligne)
        {
            var o = Encoding.UTF8.GetBytes(ligne ?? "");
            if (o.Length <= Taille - Entete) return o;
            // coupe sans casser un caractère : on retire les octets de suite (10xxxxxx) en trop
            int n = Taille - Entete;
            while (n > 0 && (o[n] & 0xC0) == 0x80) n--;
            var c = new byte[n];
            Array.Copy(o, c, n);
            return c;
        }
    }
}
