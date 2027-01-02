// Velox 5.32 - démarrage différé : au lieu de couper un programme du démarrage, Velox le lance lui-même 1 à 3 minutes
// après l'ouverture de session. Le bureau arrive plus vite et rien ne manque.
// Fonctionnement : le programme est désactivé au démarrage de Windows (même réglage que le Gestionnaire des tâches),
// noté dans demarrage-differe.json, et une seule entrée « Velox Demarrage differe » (compte de l'utilisateur, sans
// droits d'administrateur) lance « Velox.exe --demarrage-differe » à chaque ouverture de session.
// Sécurité : le fichier ne contient que l'emplacement de l'entrée (clé et nom). La commande lancée est relue à cet
// emplacement au moment du lancement, jamais copiée : modifier le fichier ne permet pas de lancer autre chose.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace NettoyagePC
{
    internal sealed class ElementDiffere
    {
        public string Nom = "", Appro = "", NomAppro = "";
        public int Secondes = 90;
    }

    internal static class DemarrageDiffere
    {
        public const string ValeurRun = "Velox Demarrage differe";
        private const string CleRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static readonly int[] Delais = { 60, 120, 180 };
        private static string Fichier { get { return Path.Combine(Chemins.Local, "demarrage-differe.json"); } }
        private static readonly object verrou = new object();

        public static List<ElementDiffere> Lire()
        {
            var l = new List<ElementDiffere>();
            try
            {
                foreach (var d in Json.Objets(Json.LireFichier(Fichier)))
                {
                    var e = new ElementDiffere { Nom = Json.Texte(d, "Nom"), Appro = Registre.Normaliser(Json.Texte(d, "Appro")), NomAppro = Json.Texte(d, "NomAppro"), Secondes = (int)Json.Long(d, "Secondes", 90) };
                    e.Secondes = Math.Max(30, Math.Min(600, e.Secondes));
                    if (e.NomAppro != "" && GestionDemarrage.ApprosConnus.Any(a => a.Equals(e.Appro, StringComparison.OrdinalIgnoreCase))) l.Add(e);
                }
            }
            catch { }
            return l;
        }

        private static void Ecrire(List<ElementDiffere> l)
        {
            Directory.CreateDirectory(Chemins.Local);
            if (!FichierSur.Ecrire(Fichier, Json.Ecrire(l.Select(e => (object)new Dictionary<string, object> { { "Nom", e.Nom }, { "Appro", e.Appro }, { "NomAppro", e.NomAppro }, { "Secondes", e.Secondes } }).ToList())))
                throw new IOException("la liste des programmes retardés n'a pas pu être enregistrée");
            MajRun(l.Count > 0);
        }

        /// <summary>Entrée unique du compte de l'utilisateur qui lance Velox à l'ouverture de session (retirée quand la liste est vide).</summary>
        private static void MajRun(bool voulu)
        {
            if (!Natif.EstWindows) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(CleRun))
                {
                    string v = "\"" + Chemins.Exe + "\" --demarrage-differe";
                    if (voulu) { if ((k.GetValue(ValeurRun) as string) != v) k.SetValue(ValeurRun, v); }
                    else if (k.GetValue(ValeurRun) != null) k.DeleteValue(ValeurRun, false);
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("démarrage différé (entrée du démarrage)", ex); }
        }

        /// <summary>Le chemin du programme a pu changer (mise à jour, version déplacée) : l'entrée est remise à jour.</summary>
        public static void Verifier() { try { lock (verrou) MajRun(Lire().Count > 0); } catch { } }

        public static ElementDiffere Trouver(string appro, string nomAppro)
        {
            return Lire().FirstOrDefault(e => e.Appro.Equals(Registre.Normaliser(appro ?? ""), StringComparison.OrdinalIgnoreCase) && e.NomAppro == nomAppro);
        }

        /// <summary>Retarde un programme : désactivé au démarrage de Windows, lancé par Velox après « secondes ».
        /// Lève une exception si Windows refuse (programme de tous les comptes sans droits d'administrateur).</summary>
        public static void Ajouter(ElementDemarrage el, int secondes)
        {
            lock (verrou)
            {
                GestionDemarrage.Approuver(el.Appro, el.NomAppro, false);
                var l = Lire();
                l.RemoveAll(e => e.Appro.Equals(Registre.Normaliser(el.Appro), StringComparison.OrdinalIgnoreCase) && e.NomAppro == el.NomAppro);
                l.Add(new ElementDiffere { Nom = el.Nom, Appro = Registre.Normaliser(el.Appro), NomAppro = el.NomAppro, Secondes = Math.Max(30, Math.Min(600, secondes)) });
                // liste pas enregistrée : le programme, coupé dans Windows, n'aurait plus été lancé par personne
                try { Ecrire(l); } catch { GestionDemarrage.Approuver(el.Appro, el.NomAppro, true); throw; }
            }
        }

        /// <summary>Plus de retard : le programme est simplement retiré de la liste (réactiver = Windows le relance tout de suite).</summary>
        public static void Retirer(string appro, string nomAppro)
        {
            lock (verrou)
            {
                var l = Lire();
                int n = l.RemoveAll(e => e.Appro.Equals(Registre.Normaliser(appro ?? ""), StringComparison.OrdinalIgnoreCase) && e.NomAppro == nomAppro);
                if (n > 0) Ecrire(l);
            }
        }

        /// <summary>Désinstallation de Velox : plus personne ne lancerait les programmes retardés. Windows les relance de nouveau
        /// tout de suite, comme avant, et l'entrée de Velox au démarrage est retirée.</summary>
        public static void ToutRemettre()
        {
            lock (verrou)
            {
                foreach (var e in Lire())
                    // un programme désinstallé entre-temps : rien à remettre
                    try { if (Commande(e) != "") GestionDemarrage.Approuver(e.Appro, e.NomAppro, true); }
                    catch (Exception ex) { JournalDemarrage.Erreur("démarrage remis : " + e.Nom, ex); }
                try { Ecrire(new List<ElementDiffere>()); } catch { MajRun(false); }
            }
        }

        /// <summary>Commande de l'entrée, relue à son emplacement d'origine (clé Run ou dossier Démarrage) ; "" si elle n'existe plus.</summary>
        public static string Commande(ElementDiffere e)
        {
            var s = GestionDemarrage.Sources.FirstOrDefault(x => x.Appro.Equals(e.Appro, StringComparison.OrdinalIgnoreCase));
            if (s != null) return Convert.ToString(Registre.Lire(s.Cle, e.NomAppro) ?? "").Trim();
            string dossier = e.Appro.Equals(GestionDemarrage.ApproDossierUtilisateur, StringComparison.OrdinalIgnoreCase) ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
                : e.Appro.Equals(GestionDemarrage.ApproDossierTous, StringComparison.OrdinalIgnoreCase) ? Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) : "";
            if (dossier == "" || e.NomAppro.IndexOfAny(new[] { '\\', '/' }) >= 0 || e.NomAppro.Contains("..")) return "";
            string f = Path.Combine(dossier, e.NomAppro);
            return File.Exists(f) ? f : "";
        }

        /// <summary>Sépare une ligne de commande de la clé Run en programme et arguments.</summary>
        public static bool Decouper(string commande, out string exe, out string arguments)
        {
            exe = ""; arguments = "";
            commande = Environment.ExpandEnvironmentVariables((commande ?? "").Trim());
            if (commande == "") return false;
            if (commande.StartsWith("\""))
            {
                int fin = commande.IndexOf('"', 1);
                if (fin < 2) return false;
                exe = commande.Substring(1, fin - 1); arguments = commande.Substring(fin + 1).Trim();
            }
            else
            {
                // chemin sans guillemets : jusqu'au premier « .exe » (un chemin peut contenir des espaces)
                var m = Regex.Match(commande, @"^(.+?\.(exe|com|bat|cmd))(\s+(.*))?$", RegexOptions.IgnoreCase);
                if (m.Success) { exe = m.Groups[1].Value; arguments = m.Groups[4].Value.Trim(); }
                else { int sp = commande.IndexOf(' '); exe = sp < 0 ? commande : commande.Substring(0, sp); arguments = sp < 0 ? "" : commande.Substring(sp + 1).Trim(); }
            }
            return exe != "";
        }

        /// <summary>À l'ouverture de session (--demarrage-differe) : attend, puis lance chaque programme retardé, l'un après
        /// l'autre. Un programme réactivé entre-temps (Windows le lance déjà) ou déjà ouvert n'est pas relancé.</summary>
        public static int Executer()
        {
            if (!Natif.EstWindows) return 0;
            bool nouveau;
            using (var m = new Mutex(true, @"Local\VeloxDemarrageDiffere", out nouveau))
            {
                if (!nouveau) return 0;
                var l = Lire().OrderBy(e => e.Secondes).ToList();
                if (l.Count == 0) { MajRun(false); return 0; }
                // délai compté depuis l'ouverture de session (lancement de ce programme), au moins 20 secondes entre deux
                var chrono = Stopwatch.StartNew(); long dernier = -20000;
                foreach (var e in l)
                {
                    long attente = Math.Max(e.Secondes * 1000L - chrono.ElapsedMilliseconds, dernier + 20000 - chrono.ElapsedMilliseconds);
                    if (attente > 0) Thread.Sleep((int)Math.Min(attente, 600000));
                    dernier = chrono.ElapsedMilliseconds;
                    try { Lancer(e); } catch (Exception ex) { JournalDemarrage.Erreur("démarrage différé : " + e.Nom, ex); }
                }
                try { m.ReleaseMutex(); } catch { }
            }
            return 0;
        }

        private static void Lancer(ElementDiffere e)
        {
            if (GestionDemarrage.EstApprouve(e.Appro, e.NomAppro)) return;   // réactivé : Windows l'a déjà lancé
            string c = Commande(e);
            if (c == "") { JournalDemarrage.Noter("Démarrage différé : « " + e.Nom + " » n'est plus au démarrage, ignoré."); return; }
            if (File.Exists(c) && !c.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                // raccourci du dossier Démarrage : ouvert comme un double-clic
                Process.Start(new ProcessStartInfo(c) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(c) });
                JournalDemarrage.Noter("Démarrage différé : « " + e.Nom + " » lancé.");
                return;
            }
            string exe, args;
            if (!Decouper(c, out exe, out args) || !File.Exists(exe)) { JournalDemarrage.Noter("Démarrage différé : programme introuvable pour « " + e.Nom + " »."); return; }
            string nom = Path.GetFileNameWithoutExtension(exe);
            try { var p = Process.GetProcessesByName(nom); bool deja = p.Length > 0; foreach (var x in p) x.Dispose(); if (deja) return; } catch { }
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            JournalDemarrage.Noter("Démarrage différé : « " + e.Nom + " » lancé après " + e.Secondes + " s.");
        }
    }
}
