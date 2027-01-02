// Velox - mode jeu automatique (Premium, par le gardien) : quand un jeu se lance, le PC passe en mode
// d'alimentation « Performances élevées » (et OneDrive se met en pause si tu l'as choisi) ; quand le jeu se ferme,
// tout revient comme avant. Rien n'est fermé d'autre, rien n'est désinstallé. Sans interface : partagé v4 / v5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal class SessionJeu
    {
        public string Jeu = "";
        public DateTime Debut, Fin;
        public bool Performances, OneDrive, Notifications;
        public TimeSpan Duree { get { return Fin > Debut ? Fin - Debut : TimeSpan.Zero; } }
    }

    /// <summary>Réglages d'un jeu pour le mode jeu automatique (5.9.9) : rien n'est fermé, tout revient comme avant à la fin.</summary>
    internal class ProfilJeu
    {
        public string Exe = "", Nom = "";
        public bool Auto = true;          // mode jeu automatique pour ce jeu
        public bool Performances = true;  // mode d'alimentation « Performances élevées »
        public bool Priorite;             // priorité haute pour le jeu (rendue par Windows à la fermeture du jeu)
        public bool OneDrive = true;      // OneDrive en pause (si l'option générale du gardien est cochée)
        public bool Notifications = true; // notifications de Windows en sourdine pendant la partie
    }

    internal static class ModeJeuAuto
    {
        private static string FichierProfils { get { return Path.Combine(Chemins.Local, "profils-jeux.json"); } }
        /// <summary>Programme (« cod.exe ») et numéro du dernier jeu trouvé par JeuEnCours.</summary>
        public static string DernierExe = "";
        private static int dernierPid;
        public static int DernierPid { get { return dernierPid; } }

        /// <summary>Profils enregistrés, par programme (« cod.exe »).</summary>
        public static Dictionary<string, ProfilJeu> Profils()
        {
            var d = new Dictionary<string, ProfilJeu>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var x in Json.Objets(Json.LireFichier(FichierProfils)))
                {
                    var p = new ProfilJeu { Exe = Json.Texte(x, "Exe"), Nom = Json.Texte(x, "Nom"), Auto = Json.Bool(x, "Auto"), Performances = Json.Bool(x, "Performances"), Priorite = Json.Bool(x, "Priorite"), OneDrive = Json.Bool(x, "OneDrive"), Notifications = Json.Bool(x, "Notifications", true) };
                    if (p.Exe != "") d[p.Exe] = p;
                }
            }
            catch { }
            return d;
        }

        public static ProfilJeu ProfilPour(string exe)
        {
            ProfilJeu p; return exe != null && Profils().TryGetValue(exe, out p) ? p : new ProfilJeu { Exe = exe ?? "" };
        }

        public static void EnregistrerProfils(IEnumerable<ProfilJeu> l)
        {
            Directory.CreateDirectory(Chemins.Local);
            FichierPartage.Remplacer(FichierProfils, Json.Ecrire(l.Where(p => p.Exe != "").Select(p => (object)new Dictionary<string, object>
                { { "Exe", p.Exe }, { "Nom", p.Nom }, { "Auto", p.Auto }, { "Performances", p.Performances }, { "Priorite", p.Priorite }, { "OneDrive", p.OneDrive }, { "Notifications", p.Notifications } }).ToList()));
        }
        private static string FichierEtat { get { return Path.Combine(Chemins.Local, "modejeu-auto.json"); } }
        private static string FichierSessions { get { return Path.Combine(Chemins.Local, "modejeu-sessions.json"); } }

        private static HashSet<string> exesJeux;
        private static readonly HashSet<string> nonJeux = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // « numéro:nom » des programmes ouverts déjà vus : pas des jeux
        /// <summary>Un seul démarrage ou une seule fin à la fois, entre la fenêtre de Velox et le gardien.</summary>
        private const string NomVerrou = @"Local\NettoyagePC-ModeJeuAuto";

        private static T SousVerrou<T>(Func<T> f)
        {
            System.Threading.Mutex m = null; bool pris = false;
            try
            {
                m = new System.Threading.Mutex(false, NomVerrou);
                try { pris = m.WaitOne(15000); } catch (System.Threading.AbandonedMutexException) { pris = true; }
            }
            catch { }
            try { return f(); }
            finally { if (pris) { try { m.ReleaseMutex(); } catch { } } if (m != null) m.Dispose(); }
        }
        private static DateTime exesLus = DateTime.MinValue;

        /// <summary>Jeu ouvert en ce moment (titre de sa fenêtre), ou null : programme d'un jeu détecté (Steam, Epic...).</summary>
        public static string JeuEnCours()
        {
            var profils = Profils();
            if (exesJeux == null || (DateTime.Now - exesLus).TotalHours >= 1)
            {
                try { exesJeux = new HashSet<string>(DetectionJeux.Lister().Where(j => j.Exe != "").Select(j => Path.GetFileName(j.Exe)), StringComparer.OrdinalIgnoreCase); }
                catch { exesJeux = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
                exesLus = DateTime.Now;
                lock (nonJeux) nonJeux.Clear();
            }
            // programmes qui ont une fenêtre principale, en un seul passage sur les fenêtres (avant : .NET reparcourait
            // toutes les fenêtres du bureau pour chacun des ~250 programmes, toutes les 5 s pendant la partie)
            var avecFenetre = ProgrammesAvecFenetre();
            foreach (var ligne in InstantaneProcessus.Programmes())
            {
                if (avecFenetre != null && !avecFenetre.Contains(ligne.Pid)) continue;
                Process p = null;   // ouvert seulement pour les quelques programmes qui ont une fenêtre
                try
                {
                    p = Process.GetProcessById(ligne.Pid);
                    if (avecFenetre == null && p.MainWindowHandle == IntPtr.Zero) continue;
                    string exe = p.ProcessName + ".exe";
                    // les lanceurs eux-mêmes ne sont pas des jeux
                    if (Regex.IsMatch(p.ProcessName, @"^(steam|steamwebhelper|EpicGamesLauncher|EADesktop|Origin|UbisoftConnect|upc|Battle\.net|RiotClientServices|GalaxyClient|XboxPcApp)$", RegexOptions.IgnoreCase)) continue;
                    // jeux de la bibliothèque (Steam, Epic…) et jeux reconnus par l'audio (Call of Duty / Warzone, Valorant…)
                    bool jeu = exesJeux.Contains(exe) || AudioJeu.EstJeu(exe);
                    string vu = p.Id + ":" + p.ProcessName;
                    bool dejaVu; lock (nonJeux) dejaVu = nonJeux.Contains(vu);
                    if (!jeu && !dejaVu)
                    {
                        // chemin du programme : lu une fois par programme ouvert (la fenêtre de Velox regarde toutes les 5 s)
                        string chemin = ""; try { chemin = p.MainModule.FileName; } catch { }
                        jeu = Regex.IsMatch(chemin, @"steamapps\\common|\\Epic Games\\|\\XboxGames\\|\\Riot Games\\|Ubisoft Game Launcher\\games|\\EA Games\\|GOG Galaxy\\Games", RegexOptions.IgnoreCase);
                        if (!jeu) lock (nonJeux) nonJeux.Add(vu);
                    }
                    // jeu exclu par son profil : le mode jeu automatique ne se déclenche pas pour lui
                    ProfilJeu pj;
                    if (jeu && profils.TryGetValue(exe, out pj) && !pj.Auto) jeu = false;
                    if (jeu)
                    {
                        DernierExe = exe; dernierPid = p.Id;
                        // jeu reconnu : son nom (le titre de la fenêtre peut être une question du jeu, « Lancer en mode sans échec ? »)
                        var connu = AudioJeu.JeuDe(exe);
                        if (connu != null && !string.IsNullOrWhiteSpace(connu.Nom)) return connu.Nom;
                        string t = (p.MainWindowTitle ?? "").Trim(); return t != "" ? t : p.ProcessName;
                    }
                }
                catch { }
                finally { if (p != null) p.Dispose(); }
            }
            return null;
        }

        public static bool Actif { get { return File.Exists(FichierEtat); } }

        private delegate bool RappelFenetre(IntPtr h, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(RappelFenetre rappel, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        /// <summary>Numéros des programmes qui ont une fenêtre visible sans propriétaire (ce que .NET appelle la fenêtre
        /// principale), lus en un seul passage. Null si Windows refuse : on revient à MainWindowHandle.</summary>
        internal static HashSet<int> ProgrammesAvecFenetre()
        {
            if (!OperatingSystem.IsWindows()) return null;
            var l = new HashSet<int>();
            try
            {
                RappelFenetre rappel = (h, x) =>
                {
                    try { uint pid; if (IsWindowVisible(h) && GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0) l.Add((int)pid); } catch { }
                    return true;
                };
                if (!EnumWindows(rappel, IntPtr.Zero)) return null;
                GC.KeepAlive(rappel);
            }
            catch { return null; }
            return l;
        }

        private static string FichierCoupe { get { return Path.Combine(Chemins.Local, "modejeu-auto-coupe.txt"); } }

        /// <summary>« Stop boost » dans Velox pendant une partie lancée toute seule : tout revient comme avant, et le gardien
        /// ne relance pas le mode jeu pour ce jeu tant qu'il n'est pas fermé.</summary>
        public static SessionJeu CouperALaMain()
        {
            string exe = JeuDeLaSession();
            try { if (exe != "") { Directory.CreateDirectory(Chemins.Local); File.WriteAllText(FichierCoupe, exe); } } catch { }
            return Terminer();
        }

        /// <summary>Jeu coupé à la main depuis la dernière lecture (lu une fois, puis effacé), sinon null.</summary>
        public static string LireCoupeALaMain()
        {
            try
            {
                if (!File.Exists(FichierCoupe)) return null;
                string exe = File.ReadAllText(FichierCoupe).Trim();
                File.Delete(FichierCoupe);
                return Regex.IsMatch(exe, @"^[^\\/:*?""<>|]{1,120}\.exe$", RegexOptions.IgnoreCase) ? exe : null;
            }
            catch { return null; }
        }

        /// <summary>Début de la session en cours (DateTime.MinValue si aucune).</summary>
        public static DateTime DebutSession()
        {
            try
            {
                DateTime d;
                if (DateTime.TryParse(Json.Texte(Json.LireFichier(FichierEtat) as Dictionary<string, object>, "Debut"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out d)) return d;
            }
            catch { }
            return DateTime.MinValue;
        }

        /// <summary>Programme du jeu de la session en cours (« cod.exe »), "" si inconnu.</summary>
        public static string JeuDeLaSession()
        {
            try { return Json.Texte(Json.LireFichier(FichierEtat) as Dictionary<string, object>, "Exe"); } catch { return ""; }
        }

        /// <summary>Jeu pour lequel le mode jeu est actif ("" si inactif).</summary>
        public static string JeuActif()
        {
            try { return Json.Texte(Json.LireFichier(FichierEtat) as Dictionary<string, object>, "Jeu"); } catch { return ""; }
        }

        /// <summary>Active le mode jeu. Retourne ce qui a été fait (pour la notification).</summary>
        public static string Demarrer(string jeu, bool pauseOneDrive) { return SousVerrou(() => DemarrerSeul(jeu, pauseOneDrive)); }

        private static string DemarrerSeul(string jeu, bool pauseOneDrive)
        {
            if (Actif) return "";
            var faits = new List<string>();
            string avant = "", oneDrive = "", notifs = "";
            var profil = ProfilPour(DernierExe);
            pauseOneDrive = pauseOneDrive && profil.OneDrive;
            if (profil.Priorite && dernierPid > 0)
            {
                // priorité du jeu lui-même (seulement si c'est toujours le même programme) ; Windows la remet à la fermeture du jeu
                try
                {
                    using (var p = Process.GetProcessById(dernierPid))
                        if ((p.ProcessName + ".exe").Equals(DernierExe, StringComparison.OrdinalIgnoreCase))
                        {
                            try { p.PriorityClass = ProcessPriorityClass.High; faits.Add(Langue.T("priorité haute pour le jeu")); }
                            catch { p.PriorityClass = ProcessPriorityClass.AboveNormal; faits.Add(Langue.T("priorité plus haute pour le jeu")); }
                        }
                }
                catch { }
            }
            try
            {
                if (!profil.Performances) throw new OperationCanceledException();
                avant = Alimentation.PlanActif();
                if (avant != "" && avant != Alimentation.Performances && Alimentation.Liste().Contains(Alimentation.Performances) && Alimentation.Activer(Alimentation.Performances))
                    faits.Add(Langue.T("mode « Performances élevées »"));
                else avant = "";
            }
            catch { avant = ""; }
            if (pauseOneDrive)
            {
                try
                {
                    var od = Process.GetProcessesByName("OneDrive").FirstOrDefault();
                    if (od != null)
                    {
                        string chemin = ""; try { chemin = od.MainModule.FileName; } catch { }
                        if (chemin != "" && File.Exists(chemin))
                        {
                            Programmes.Executer(chemin, "/shutdown", 20000);
                            oneDrive = chemin;
                            faits.Add(Langue.T("OneDrive en pause"));
                        }
                    }
                }
                catch { }
            }
            if (profil.Notifications)
            {
                notifs = NotificationsJeu.Couper();
                if (notifs != "") faits.Add(Langue.T("notifications de Windows en sourdine"));
            }
            try
            {
                Directory.CreateDirectory(Chemins.Local);
                FichierPartage.Remplacer(FichierEtat, Json.Ecrire(new Dictionary<string, object> { { "Jeu", jeu ?? "" }, { "Exe", DernierExe ?? "" }, { "Debut", DateTime.Now.ToString("o") }, { "PlanAvant", avant }, { "OneDrive", oneDrive }, { "Notifications", notifs } }));
            }
            catch { }
            return string.Join(", ", faits);
        }

        /// <summary>Remet tout comme avant le jeu et note la session. Retourne la session (null si le mode jeu n'était pas actif).</summary>
        public static SessionJeu Terminer() { return SousVerrou(TerminerSeul); }

        private static SessionJeu TerminerSeul()
        {
            if (!Actif) return null;
            Dictionary<string, object> e = null;
            try { e = Json.LireFichier(FichierEtat) as Dictionary<string, object>; } catch { }
            if (e == null && FichierPartage.Illisible(FichierEtat)) return null;   // retenu un instant : l'effacer aurait laissé le PC en « Performances élevées »
            try { File.Delete(FichierEtat); } catch { }
            if (e == null) return null;
            var s = new SessionJeu { Jeu = Json.Texte(e, "Jeu"), Fin = DateTime.Now };
            DateTime d; if (DateTime.TryParse(Json.Texte(e, "Debut"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out d)) s.Debut = d; else s.Debut = s.Fin;
            string avant = Json.Texte(e, "PlanAvant");
            if (Regex.IsMatch(avant, @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$"))
            {
                // seulement si personne n'a changé le mode entre-temps
                try { if (Alimentation.PlanActif() == Alimentation.Performances) { Alimentation.Activer(avant); s.Performances = true; } } catch { }
            }
            s.Notifications = NotificationsJeu.Remettre(Json.Texte(e, "Notifications"));
            string od = Json.Texte(e, "OneDrive");
            if (od != "" && File.Exists(od) && Path.GetFileName(od).Equals("OneDrive.exe", StringComparison.OrdinalIgnoreCase))
            {
                try { if (Process.GetProcessesByName("OneDrive").Length == 0) { Process.Start(new ProcessStartInfo(od, "/background") { UseShellExecute = false }); s.OneDrive = true; } } catch { }
            }
            try
            {
                var l = Sessions(); l.Insert(0, s);
                FichierPartage.Remplacer(FichierSessions, Json.Ecrire(l.Take(40).Select(x => (object)new Dictionary<string, object>
                    { { "Jeu", x.Jeu }, { "Debut", x.Debut.ToString("o") }, { "Fin", x.Fin.ToString("o") }, { "Performances", x.Performances }, { "OneDrive", x.OneDrive }, { "Notifications", x.Notifications } }).ToList()));
            }
            catch { }
            return s;
        }

        /// <summary>Dernières parties (la plus récente d'abord).</summary>
        public static List<SessionJeu> Sessions()
        {
            var l = new List<SessionJeu>();
            try
            {
                foreach (var o in Json.Objets(Json.LireFichier(FichierSessions)))
                {
                    DateTime d, f;
                    DateTime.TryParse(Json.Texte(o, "Debut"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out d);
                    DateTime.TryParse(Json.Texte(o, "Fin"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out f);
                    l.Add(new SessionJeu { Jeu = Json.Texte(o, "Jeu"), Debut = d, Fin = f, Performances = Json.Bool(o, "Performances"), OneDrive = Json.Bool(o, "OneDrive"), Notifications = Json.Bool(o, "Notifications") });
                }
            }
            catch { }
            return l;
        }

        public static string TexteDuree(TimeSpan t)
        {
            return t.TotalHours >= 1 ? Langue.F("{0} h {1:00}", (int)t.TotalHours, t.Minutes) : Langue.F("{0} min", Math.Max(1, (int)t.TotalMinutes));
        }
    }
}
