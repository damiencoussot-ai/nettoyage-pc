// Velox - moteur : surveillance, entretien automatique
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace NettoyagePC
{
    internal partial class Moteur
    {
        public static string Empreinte(string fichier)
        {
            try { using (var sha = SHA256.Create()) using (var f = File.OpenRead(fichier)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }
            catch { return null; }
        }

        // ------------------------------------------------------------ Surveillance quotidienne (tâche planifiée)
        private void SurveillanceDisques()
        {
            string dossier = Chemins.Donnees;
            try { Directory.CreateDirectory(dossier); } catch { }
            string fichier = Path.Combine(dossier, "surveillance.json");
            var etat = new Dictionary<string, object>();
            var j = Json.LireFichier(fichier) as Dictionary<string, object>;
            if (j != null) foreach (var kv in j) etat[kv.Key] = Convert.ToString(kv.Value);
            string auj = DateTime.Now.ToString("yyyy-MM-dd");
            var alertes = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize < 20L * 1073741824) continue;
                    double pct = 100.0 * d.AvailableFreeSpace / d.TotalSize;
                    string cle = "disque_" + d.Name.Substring(0, 1);
                    if ((pct < 10 || d.AvailableFreeSpace < 10L * 1073741824) && Convert.ToString(Json.Valeur(etat, cle)) != auj)
                    {
                        alertes.Add("Disque " + d.Name.TrimEnd('\\') + " presque plein : " + (d.AvailableFreeSpace / 1073741824.0).ToString("0.0", Appli.Fr) + " Go libres (" + pct.ToString("0", Appli.Fr) + " %).");
                        etat[cle] = auj;
                    }
                }
                catch { }
            }
            foreach (var pd in DisquePhysique.Lister(false).Where(x => !x.EnBonneSante && x.Type != "Externe USB"))
            {
                string cle = "sante_" + pd.Id;
                if (Convert.ToString(Json.Valeur(etat, cle)) != auj) { alertes.Add("Disque " + pd.Nom + " : état de santé « " + pd.Sante + " ». Sauvegarde tes données."); etat[cle] = auj; }
            }
            if (alertes.Count > 0)
            {
                Notification.Afficher("Velox : attention", string.Join(" ", alertes) + " Ouvre Velox pour libérer de la place.");
                FichierSur.Ecrire(fichier, Json.Ecrire(etat));
            }
        }

        // ------------------------------------------------------------ Entretien automatique (tâches planifiées)
        public const string TacheHebdo = "Velox - hebdomadaire";
        public const string TacheComplet = "Velox - complet (toutes les 4 semaines)";
        public const string TacheSurveillance = "Velox - surveillance des disques";
        public const string TacheAncienne = "Nettoyage PC hebdomadaire";
        // noms d'avant le changement de nom (Nettoyage PC -> Velox) : reconnus, puis remplacés à la prochaine planification
        public static readonly Dictionary<string, string> NomsAvantVelox = new Dictionary<string, string>
        {
            { TacheHebdo, "Nettoyage PC - hebdomadaire" }, { TacheComplet, "Nettoyage PC - complet (toutes les 4 semaines)" },
            { TacheSurveillance, "Nettoyage PC - surveillance des disques" }, { MajAppsAuto.Tache, "Nettoyage PC - applications (Premium)" },
        };

        /// <summary>La tâche existe, sous son nom Velox ou sous son ancien nom « Nettoyage PC - ... ».</summary>
        public static bool TacheExiste(string nom)
        {
            string ancien;
            return TacheExisteNom(nom) || (NomsAvantVelox.TryGetValue(nom, out ancien) && TacheExisteNom(ancien));
        }

        private static bool TacheExisteNom(string nom)
        {
            try
            {
                dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                svc.Connect();
                dynamic t = svc.GetFolder("\\").GetTask(nom);
                return t != null;
            }
            catch { return false; }
        }

        /// <summary>Supprime une tâche sous son nom Velox et sous son ancien nom ; vrai si au moins une a été supprimée.</summary>
        private bool SupprimerTache(string schtasks, string nom)
        {
            bool fait = false; string ancien;
            foreach (var n in NomsAvantVelox.TryGetValue(nom, out ancien) ? new[] { nom, ancien } : new[] { nom })
            {
                if (!TacheExisteNom(n)) continue;
                int c; Programmes.Executer(schtasks, "/Delete /TN \"" + n + "\" /F", 30000, null, out c);
                if (c == 0) fait = true;
            }
            return fait;
        }

        /// <summary>(essais) remplace la détection du jeu et l'attente.</summary>
        internal static Func<bool> JeuEssai; internal static Action<TimeSpan> AttendreEssai;

        /// <summary>Un jeu tourne : mode jeu automatique en cours, ou un jeu reconnu a une fenêtre ouverte.</summary>
        internal static bool JeuOuvert()
        {
            if (JeuEssai != null) return JeuEssai();
            try { if (ModeJeuAuto.Actif) return true; } catch { }
            try { return !string.IsNullOrEmpty(ModeJeuAuto.JeuEnCours()); } catch { return false; }
        }

        /// <summary>Attend qu'aucun jeu ne tourne. Faux si un jeu tourne encore au bout de « auPlus ».</summary>
        internal static bool AttendreFinDuJeu(TimeSpan auPlus, TimeSpan pas)
        {
            var attendu = TimeSpan.Zero;
            while (JeuOuvert())
            {
                if (attendu >= auPlus) return false;
                if (AttendreEssai != null) AttendreEssai(pas); else System.Threading.Thread.Sleep(pas);
                attendu += pas;
            }
            return true;
        }

        private void Planification()
        {
            if (!Admin) { Ecrire("Opération impossible : il faut l'autorisation administrateur."); return; }
            string schtasks = Path.Combine(Chemins.Systeme32, "schtasks.exe");
            if (O.Deplanifier)
            {
                int supprimees = 0;
                foreach (var nom in O.DeplanifierApps ? new[] { TacheHebdo, TacheComplet, TacheAncienne, TacheSurveillance, MajAppsAuto.Tache } : new[] { TacheHebdo, TacheComplet, TacheAncienne, TacheSurveillance })
                {
                    if (SupprimerTache(schtasks, nom)) { Ecrire("Tâche supprimée : " + nom); supprimees++; }
                }
                if (supprimees == 0) Ecrire("Aucune tâche de nettoyage planifiée trouvée.");
                return;
            }
            // Une tâche lancée avec les droits administrateur ne doit exécuter qu'un fichier que seul un administrateur
            // peut modifier (Program Files), sinon n'importe quel programme pourrait le remplacer.
            if (!Chemins.EstInstalle)
            {
                Ecrire("Opération impossible : l'entretien automatique ne peut être activé que si Velox est installé (dossier Program Files). Installe-le avec NettoyagePC-Setup puis réactive l'entretien automatique.");
                return;
            }
            if (TacheExisteNom(TacheAncienne)) Programmes.Executer(schtasks, "/Delete /TN \"" + TacheAncienne + "\" /F", 30000);
            // changement de nom : les tâches « Nettoyage PC - ... » sont remplacées par les mêmes, nommées « Velox - ... »
            bool appsAnciennes = TacheExisteNom(NomsAvantVelox[MajAppsAuto.Tache]);
            foreach (var kv in NomsAvantVelox) if (TacheExisteNom(kv.Value)) Programmes.Executer(schtasks, "/Delete /TN \"" + kv.Value + "\" /F", 30000);
            string utilisateur = WindowsIdentity.GetCurrent().Name;
            if (appsAnciennes) CreerTache(MajAppsAuto.Tache, "--tache applications", "Mises à jour des applications par winget, sauf celles exclues dans Velox (Premium).",
                "<CalendarTrigger><StartBoundary>2026-01-07T19:00:00</StartBoundary><ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Wednesday /></DaysOfWeek></ScheduleByWeek></CalendarTrigger>", "PT3H", utilisateur);
            bool ok = CreerTache(TacheHebdo, "--tache hebdo", "Nettoyage standard : temporaires, caches, vieux téléchargements.",
                    "<CalendarTrigger><StartBoundary>2026-01-04T10:00:00</StartBoundary><ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Sunday /></DaysOfWeek></ScheduleByWeek></CalendarTrigger>", "PT3H", utilisateur)
                & CreerTache(TacheComplet, "--tache complet", "Nettoyage complet : standard + profond (Windows Update, DISM) + disques (santé, TRIM, optimisation) + sécurité.",
                    "<CalendarTrigger><StartBoundary>2026-01-04T11:00:00</StartBoundary><ScheduleByWeek><WeeksInterval>4</WeeksInterval><DaysOfWeek><Sunday /></DaysOfWeek></ScheduleByWeek></CalendarTrigger>", "PT6H", utilisateur)
                & CreerTache(TacheSurveillance, "--tache surveillance", "Prévient si un disque est presque plein ou en mauvaise santé (une fois par jour au maximum).",
                    "<CalendarTrigger><StartBoundary>2026-01-01T13:00:00</StartBoundary><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger><LogonTrigger><UserId>" + System.Security.SecurityElement.Escape(utilisateur) + "</UserId><Delay>PT15M</Delay></LogonTrigger>", "PT10M", utilisateur);
            if (ok)
            {
                Ecrire("Tâches planifiées créées :");
                Ecrire("  - Nettoyage standard : chaque dimanche à 10h00");
                Ecrire("  - Nettoyage complet  : toutes les 4 semaines, le dimanche à 11h00 (profond + disques + sécurité)");
                Ecrire("  - Surveillance       : chaque jour, alerte si un disque est presque plein ou en mauvaise santé");
                Ecrire("  Si le PC est éteint à l'heure prévue, elles s'exécutent dès qu'il est allumé.");
            }
            else Ecrire("Opération impossible : le Planificateur de tâches a refusé une tâche.");
        }

        /// <summary>Mises à jour automatiques des applications (Premium) : une tâche par semaine, ou sa suppression.</summary>
        private void PlanificationApps()
        {
            if (!Admin) { Ecrire("Opération impossible : il faut l'autorisation administrateur."); return; }
            string schtasks = Path.Combine(Chemins.Systeme32, "schtasks.exe");
            if (O.DeplanifierApps)
            {
                if (!TacheExiste(MajAppsAuto.Tache)) { Ecrire("Les mises à jour automatiques des applications n'étaient pas activées."); return; }
                Ecrire(SupprimerTache(schtasks, MajAppsAuto.Tache) ? "Mises à jour automatiques des applications désactivées." : "Opération impossible : le Planificateur de tâches a refusé la suppression.");
                return;
            }
            if (!Chemins.EstInstalle) { Ecrire("Opération impossible : les mises à jour automatiques ne peuvent être activées que si Velox est installé (dossier Program Files)."); return; }
            string ancienneApps = NomsAvantVelox[MajAppsAuto.Tache];
            if (TacheExisteNom(ancienneApps)) Programmes.Executer(schtasks, "/Delete /TN \"" + ancienneApps + "\" /F", 30000);
            string utilisateur = WindowsIdentity.GetCurrent().Name;
            bool ok = CreerTache(MajAppsAuto.Tache, "--tache applications", "Mises à jour des applications par winget, sauf celles exclues dans Velox (Premium).",
                "<CalendarTrigger><StartBoundary>2026-01-07T19:00:00</StartBoundary><ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Wednesday /></DaysOfWeek></ScheduleByWeek></CalendarTrigger>", "PT3H", utilisateur);
            if (ok)
            {
                Ecrire("Mises à jour automatiques des applications activées : chaque mercredi à 19h00.");
                Ecrire("  Si le PC est éteint à cette heure-là, elles se font dès qu'il est allumé.");
            }
            else Ecrire("Opération impossible : le Planificateur de tâches a refusé la tâche.");
        }

        private bool CreerTache(string nom, string arguments, string description, string declencheurs, string duree, string utilisateur)
        {
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<RegistrationInfo><Description>" + System.Security.SecurityElement.Escape(description) + "</Description><Author>Velox</Author></RegistrationInfo>" +
                "<Triggers>" + declencheurs + "</Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + System.Security.SecurityElement.Escape(utilisateur) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>" + duree + "</ExecutionTimeLimit><Enabled>true</Enabled><Priority>7</Priority></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(Chemins.Exe) + "</Command><Arguments>--moteur " + arguments + "</Arguments><WorkingDirectory>" + System.Security.SecurityElement.Escape(Chemins.Ici) + "</WorkingDirectory></Exec></Actions></Task>";
            // fichier temporaire dans le dossier temporaire de Windows (réservé aux administrateurs)
            string tmp = Path.Combine(Chemins.Windows, "Temp", "NettoyagePC-tache-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                int c; Programmes.Executer(Path.Combine(Chemins.Systeme32, "schtasks.exe"), "/Create /TN \"" + nom + "\" /XML \"" + tmp + "\" /F", 30000, null, out c);
                return c == 0;
            }
            catch { return false; }
            finally { try { File.Delete(tmp); } catch { } }
        }
    }

    /// <summary>Programmes installés (liste de « Applications installées »).</summary>
    internal class ProgrammeInstalle
    {
        public string Nom = "", Editeur = "", Version = "", Desinstaller = "", DesinstallerSilencieux = "", Cle = "", Dossier = "", Icone = "";
        public long Octets;
        public DateTime? Date;
        public bool Utilisateur;
    }

    internal static class ProgrammesInstalles
    {
        public static List<ProgrammeInstalle> Lister()
        {
            var l = new List<ProgrammeInstalle>();
            var sources = new[]
            {
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, false), Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, false),
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64, true)
            };
            foreach (var s in sources)
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(s.Item1, s.Item2))
                    using (var u = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (u == null) continue;
                        foreach (var n in u.GetSubKeyNames())
                        {
                            try
                            {
                                using (var k = u.OpenSubKey(n))
                                {
                                    string nom = k.GetValue("DisplayName") as string, des = k.GetValue("UninstallString") as string;
                                    if (string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(des)) continue;
                                    object sc = k.GetValue("SystemComponent"); if (sc is int && (int)sc == 1) continue;
                                    if (k.GetValue("ParentKeyName") != null) continue;
                                    string rt = k.GetValue("ReleaseType") as string ?? ""; if (rt.Contains("Update") || rt.Contains("Hotfix")) continue;
                                    var p = new ProgrammeInstalle
                                    {
                                        Nom = nom.Trim(), Editeur = (k.GetValue("Publisher") as string ?? "").Trim(), Version = (k.GetValue("DisplayVersion") as string ?? "").Trim(),
                                        Desinstaller = des, DesinstallerSilencieux = k.GetValue("QuietUninstallString") as string ?? "", Utilisateur = s.Item3, Cle = n,
                                        Dossier = (k.GetValue("InstallLocation") as string ?? "").Trim().Trim('"'), Icone = k.GetValue("DisplayIcon") as string ?? ""
                                    };
                                    object es = k.GetValue("EstimatedSize"); if (es is int) p.Octets = (long)(int)es * 1024;
                                    string d = k.GetValue("InstallDate") as string; DateTime dt;
                                    if (d != null && DateTime.TryParseExact(d, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out dt)) p.Date = dt;
                                    l.Add(p);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return l.GroupBy(p => p.Nom + "|" + p.Version, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(p => p.Nom, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
