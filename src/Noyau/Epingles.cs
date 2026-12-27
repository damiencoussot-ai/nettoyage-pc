// Velox - raccourcis épinglés à la barre des tâches : l'ancien programme s'appelait NettoyagePC.exe, son épingle ne mènerait
// plus nulle part. Elle est redirigée vers Velox.exe ; les épingles des autres programmes ne sont jamais touchées.
using System;
using System.IO;

namespace NettoyagePC
{
    internal static class Epingles
    {
        /// <summary>Vrai si ce raccourci visait l'ancien programme et que celui-ci n'existe plus.</summary>
        internal static bool AncienProgramme(string cible)
        {
            if (string.IsNullOrEmpty(cible)) return false;
            string nom = cible.Substring(cible.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            return nom.Equals("NettoyagePC.exe", StringComparison.OrdinalIgnoreCase) && !File.Exists(cible);
        }

        public static void Corriger()
        {
            if (!Natif.EstWindows) return;
            try
            {
                string dossier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (!Directory.Exists(dossier)) return;
                dynamic wsh = null;
                foreach (var f in Directory.GetFiles(dossier, "*.lnk"))
                {
                    if (wsh == null) wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    dynamic lnk = wsh.CreateShortcut(f);
                    if (!AncienProgramme(lnk.TargetPath as string)) continue;
                    lnk.TargetPath = Chemins.Exe;
                    lnk.WorkingDirectory = Chemins.Ici;
                    string ico = Path.Combine(Chemins.Ici, "Velox.ico");
                    lnk.IconLocation = (File.Exists(ico) ? ico : Chemins.Exe) + ",0";
                    lnk.Save();
                    JournalDemarrage.Noter("Épingle de la barre des tâches mise à jour.");
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("épingle de la barre des tâches", ex); }
        }
    }
}
