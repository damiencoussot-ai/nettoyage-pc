// Velox - petits fichiers échangés entre la fenêtre et le moteur audio (réglages, état, demandes) : lus sans bloquer
// celui qui écrit, remplacés d'un coup, avec quelques nouveaux essais quand un autre programme (antivirus, indexation de
// Windows, l'autre processus de Velox) les retient un court instant.
//
// Avant : une lecture par File.ReadAllText (partage « lecture » seulement) empêchait l'autre processus de remplacer le
// fichier à ce moment-là, et une lecture refusée un instant donnait les réglages par défaut (« Pas boostés » coupé) :
// le moteur s'arrêtait, ou la page réécrivait ces réglages par défaut par-dessus ceux de l'utilisateur.
using System;
using System.IO;
using System.Text;
using System.Threading;

namespace NettoyagePC
{
    internal static class FichierPartage
    {
        /// <summary>Nombre d'essais et attente entre deux (≈ 0,4 s au plus en tout).</summary>
        internal const int Essais = 10, AttenteMs = 40;

        // Fichiers présents mais retenus lors de leur dernière lecture : ce qui a été lu (« rien ») est faux. Le réécrire
        // aurait effacé tout leur contenu (jeux réglés, historique, planète…) : l'écriture est refusée tant qu'une lecture
        // n'a pas réussi (au plus 30 s).
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> illisibles = new System.Collections.Concurrent.ConcurrentDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        internal const int IllisibleMs = 30000;

        /// <summary>Vrai si ce fichier existe mais n'a pas pu être lu à l'instant : ne rien en conclure, ne pas le réécrire.</summary>
        public static bool Illisible(string chemin)
        {
            long t;
            return illisibles.TryGetValue(Path.GetFullPath(chemin), out t) && Environment.TickCount64 - t < IllisibleMs;
        }

        internal static void NoterLecture(string chemin, bool lue)
        {
            string plein = Path.GetFullPath(chemin); long t;
            if (lue) illisibles.TryRemove(plein, out t); else illisibles[plein] = Environment.TickCount64;
        }

        /// <summary>Texte du fichier, ou null s'il n'existe pas. Ouvert en laissant les autres écrire, remplacer ou effacer
        /// le fichier pendant la lecture. Exception si le fichier reste illisible après les nouveaux essais.</summary>
        public static string Lire(string chemin)
        {
            for (int essai = 1; ; essai++)
            {
                try
                {
                    using (var fs = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var lecteur = new StreamReader(fs, Encoding.UTF8, true))
                        return lecteur.ReadToEnd();
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && essai < Essais) { Thread.Sleep(AttenteMs); }
            }
        }

        /// <summary>Écrit le texte à côté puis le met à la place d'un coup : l'autre processus lit l'ancien ou le nouveau
        /// contenu, jamais un fichier à moitié écrit. Nouveaux essais si le fichier est retenu un instant ; exception sinon
        /// (le fichier d'origine n'est alors pas touché).</summary>
        public static void Remplacer(string chemin, string texte)
        {
            if (Illisible(chemin)) throw new IOException("fichier retenu par un autre programme : " + Path.GetFileName(chemin) + " n'est pas remplacé");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(chemin)));
            string temp = chemin + ".tmp";
            try
            {
                for (int essai = 1; ; essai++)
                {
                    try
                    {
                        File.WriteAllText(temp, texte);
                        File.Move(temp, chemin, true);
                        return;
                    }
                    catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && essai < Essais) { Thread.Sleep(AttenteMs); }
                }
            }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }
    }
}
