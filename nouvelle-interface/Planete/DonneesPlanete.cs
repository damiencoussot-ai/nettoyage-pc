// Velox 5 - Planète vivante : les mesures (lecture seule, rien n'est modifié).
// Processeur et mémoire par les appels de Windows déjà utilisés par Velox (Natif), disque de Windows, fichiers
// temporaires (comptés toutes les 10 minutes, en arrière-plan), programmes les plus gourmands, réseau, durée depuis
// le dernier redémarrage. La vitalité suit la santé du PC sur environ trois jours et est gardée dans planete.json :
// une semaine de PC négligé et la planète s'éteint, quelques jours en forme et elle renaît.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed class DonneesPlanete
    {
        private static readonly HashSet<string> Ignores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Idle", "System", "Registry", "Memory Compression", "MemCompression", "Secure System", "smss", "csrss", "wininit", "services", "lsass", "fontdrvhost", "dwm" };

        private const double TauMinutes = 3 * 24 * 60, MortSous = 15, RenaissanceAuDessus = 60;
        private static string Fichier { get { return Path.Combine(Chemins.Local, "planete.json"); } }

        private readonly object verrou = new object();
        private EtatPlanete dernier = new EtatPlanete();
        private double tempGo = -1, tempPrecedent = -1, disquePrecedent = -1;
        private DateTime nettoyage = DateTime.MinValue;
        private long reseauPrec = -1; private DateTime reseauT;
        private readonly Dictionary<int, TimeSpan> cpuPrec = new Dictionary<int, TimeSpan>();
        private DateTime procT = DateTime.MinValue;
        private List<ProgrammePlanete> programmes = new List<ProgrammePlanete>();
        private double vitalite = 75; private bool morte; private DateTime renaissance = DateTime.MinValue, derniereVitalite = DateTime.MinValue, dernierTick;
        private int n;
        private Timer minuteur;

        public EtatPlanete Etat { get { lock (verrou) return dernier; } }
        /// <summary>(essais) temps passé à mesurer et à compter les fichiers temporaires.</summary>
        public static readonly Stopwatch TempsMesures = new Stopwatch(), TempsComptage = new Stopwatch();
        /// <summary>Délai avant le premier comptage des fichiers temporaires (le démarrage de Windows reste léger).</summary>
        public TimeSpan DelaiComptage = TimeSpan.FromSeconds(60);
        /// <summary>Faux : lecture seule de la vitalité (page de Velox), c'est le fond d'écran qui la fait évoluer.</summary>
        private readonly bool ecrit;
        public DonneesPlanete(bool ecrit = true) { this.ecrit = ecrit; }

        public void Demarrer()
        {
            LireSauvegarde();
            Natif.Processeur();   // première mesure : sert de référence
            new Thread(BoucleTemp) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Planète : fichiers temporaires" }.Start();
            minuteur = new Timer(_ => { TempsMesures.Start(); try { Mesurer(); } catch (Exception ex) { JournalDemarrage.Erreur("planète : mesure", ex); } finally { TempsMesures.Stop(); } }, null, 300, 2000);
        }

        public void Arreter() { minuteur?.Dispose(); minuteur = null; }

        private void LireSauvegarde()
        {
            try
            {
                if (Json.LireFichier(Fichier) is Dictionary<string, object> d)
                {
                    if (d.TryGetValue("vitalite", out var v)) vitalite = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);
                    if (d.TryGetValue("morte", out var m)) morte = m is bool b && b;
                    if (d.TryGetValue("renaissance", out var r) && DateTime.TryParse(r as string, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dr)) renaissance = dr;
                    if (d.TryGetValue("dernier", out var t) && DateTime.TryParse(t as string, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt)) dernierTick = dt;
                }
            }
            catch { }
            if (dernierTick == default) dernierTick = DateTime.Now;
        }

        private void Sauver()
        {
            try
            {
                Directory.CreateDirectory(Chemins.Local);
                var d = new Dictionary<string, object> { { "vitalite", Math.Round(vitalite, 3) }, { "morte", morte }, { "renaissance", renaissance.ToString("o") }, { "dernier", dernierTick.ToString("o") } };
                string tmp = Fichier + ".tmp";
                File.WriteAllText(tmp, Json.Ecrire(d));
                File.Copy(tmp, Fichier, true); File.Delete(tmp);
            }
            catch { }
        }

        private void Vitalite(int sante)
        {
            if (!ecrit) { LireSauvegarde(); return; }
            var maintenant = DateTime.Now;
            // PC éteint : au plus une heure rattrapée d'un coup (la planète ne meurt pas pendant les vacances)
            double minutes = Math.Max(0, Math.Min(60, (maintenant - dernierTick).TotalMinutes));
            dernierTick = maintenant;
            double k = 1 - Math.Exp(-minutes / TauMinutes);
            vitalite += (sante - vitalite) * k;
            if (!morte && vitalite < MortSous) morte = true;
            else if (morte && vitalite > RenaissanceAuDessus) { morte = false; renaissance = maintenant; }
            Sauver();
        }

        // ------------------------------------------------------------------ mesures
        private void Mesurer()
        {
            n++;
            var e = new EtatPlanete { Ok = true };
            double cpu = Natif.Processeur(); e.Cpu = cpu < 0 ? 0 : Math.Round(cpu, 1);
            Natif.Memoire(out ulong total, out ulong dispo);
            if (total > 0) { e.Ram = Math.Round((total - dispo) * 100.0 / total, 1); e.RamTotaleGo = Math.Round(total / 1073741824.0, 1); e.RamUtiliseeGo = Math.Round((total - dispo) / 1073741824.0, 1); }
            try
            {
                string racine = Path.GetPathRoot(Environment.SystemDirectory);
                if (string.IsNullOrEmpty(racine)) racine = "/";
                var di = new DriveInfo(racine);
                e.Disque = Math.Round((di.TotalSize - di.AvailableFreeSpace) * 100.0 / di.TotalSize, 1);
                e.DisqueLibreGo = Math.Round(di.AvailableFreeSpace / 1073741824.0, 1);
                e.Lecteur = racine.TrimEnd('\\', '/');
                if (e.Lecteur.Length == 0) e.Lecteur = "/";
            }
            catch { }
            e.JoursAllume = Math.Round(Environment.TickCount64 / 86400000.0, 2);
            e.ReseauKo = Reseau();
            if ((DateTime.Now - procT).TotalSeconds >= 6) { procT = DateTime.Now; programmes = Programmes(); }
            e.Programmes = programmes;
            lock (verrou)
            {
                if (tempGo >= 0) e.TempGo = Math.Round(tempGo, 2);
                if (disquePrecedent >= 0 && disquePrecedent - e.Disque > 2) nettoyage = DateTime.Now;
                disquePrecedent = e.Disque;
                e.Nettoyage = nettoyage;
            }
            if ((DateTime.Now - derniereVitalite).TotalSeconds >= 60) { derniereVitalite = DateTime.Now; Vitalite(e.Sante); }
            e.Vitalite = Math.Round(vitalite, 1); e.Morte = morte; e.Renaissance = renaissance;
            try { TemoinPlanete.Remplir(e); } catch { }
            lock (verrou) dernier = e;
        }

        private double Reseau()
        {
            try
            {
                long somme = 0;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var s = ni.GetIPStatistics(); somme += s.BytesReceived + s.BytesSent;
                }
                var t = DateTime.Now; double r = 0;
                if (reseauPrec >= 0) r = Math.Max(0, (somme - reseauPrec) / 1024.0 / Math.Max(.5, (t - reseauT).TotalSeconds));
                reseauPrec = somme; reseauT = t;
                return Math.Round(r);
            }
            catch { return 0; }
        }

        private List<ProgrammePlanete> Programmes()
        {
            var groupes = new Dictionary<string, ProgrammePlanete>(StringComparer.OrdinalIgnoreCase);
            var vus = new HashSet<int>();
            double coeurs = Math.Max(1, Environment.ProcessorCount), ecart = 6000;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    string nom = p.ProcessName;
                    if (p.Id == 0 || Ignores.Contains(nom)) continue;
                    vus.Add(p.Id);
                    double cpu = 0;
                    try
                    {
                        var t = p.TotalProcessorTime;
                        if (cpuPrec.TryGetValue(p.Id, out var avant)) cpu = Math.Max(0, (t - avant).TotalMilliseconds / ecart / coeurs * 100);
                        cpuPrec[p.Id] = t;
                    }
                    catch { }
                    if (!groupes.TryGetValue(nom, out var g)) groupes[nom] = g = new ProgrammePlanete { Nom = nom };
                    g.MemoireMo += p.WorkingSet64 / 1048576.0;
                    g.Cpu += cpu;
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var id in cpuPrec.Keys.Where(k => !vus.Contains(k)).ToList()) cpuPrec.Remove(id);
            return groupes.Values.OrderByDescending(g => g.MemoireMo + g.Cpu * 40).Take(9)
                .Select(g => new ProgrammePlanete { Nom = g.Nom, MemoireMo = Math.Round(g.MemoireMo), Cpu = Math.Round(g.Cpu, 1) }).ToList();
        }

        private void BoucleTemp()
        {
            Thread.Sleep(DelaiComptage);
            while (minuteur != null || n == 0)
            {
                try
                {
                    TempsComptage.Start();
                    double go;
                    try { go = TailleTemp(); } finally { TempsComptage.Stop(); }
                    lock (verrou)
                    {
                        if (tempPrecedent >= 0) { double baisse = tempPrecedent - go; if (baisse > .2 && baisse > tempPrecedent * .3) nettoyage = DateTime.Now; }
                        tempPrecedent = go; tempGo = go;
                    }
                }
                catch { }
                Thread.Sleep((DateTime.Now - nettoyage).TotalMinutes < 10 ? 120000 : 600000);
            }
        }

        /// <summary>Taille des dossiers temporaires (utilisateur et Windows), en Go. Au plus 25 s et 400 000 fichiers.</summary>
        public static double TailleTemp()
        {
            var racines = new List<string> { Path.GetTempPath() };
            if (Natif.EstWindows) racines.Add(Path.Combine(Chemins.Windows, "Temp"));
            long total = 0; int fichiers = 0; var chrono = Stopwatch.StartNew();
            foreach (var r in racines.Distinct())
            {
                var pile = new Stack<string>(); pile.Push(r);
                while (pile.Count > 0 && fichiers < 400000 && chrono.Elapsed.TotalSeconds < 25)
                {
                    string d = pile.Pop();
                    try { foreach (var f in new DirectoryInfo(d).EnumerateFiles()) { try { total += f.Length; } catch { } if (++fichiers % 400 == 0) Thread.Sleep(2); } } catch { }
                    try { foreach (var s in Directory.EnumerateDirectories(d)) { try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) pile.Push(s); } catch { } } } catch { }
                }
            }
            return total / 1073741824.0;
        }

        // ------------------------------------------------------------------ fermer un programme (demandé depuis la planète)
        private static readonly HashSet<string> Proteges = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "svchost", "csrss", "winlogon", "wininit", "services", "lsass", "smss", "dwm", "fontdrvhost", "sihost", "ctfmon",
            "taskhostw", "RuntimeBroker", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "audiodg",
            "spoolsv", "MsMpEng", "SecurityHealthService", "conhost", "System", "Registry", "Memory Compression", "NettoyagePC", "Velox",
            "WmiPrvSE", "LsaIso", "MpDefenderCoreService", "NisSrv", "SgrmBroker", "Widgets", "explorer.exe"
        };

        public static string Fermer(string nom)
        {
            if (string.IsNullOrWhiteSpace(nom) || Proteges.Contains(nom)) return Langue.T("Ce programme est protégé : Windows ou Velox en a besoin.");
            var liste = Process.GetProcessesByName(nom).Where(p => p.Id != Environment.ProcessId).ToList();
            if (liste.Count == 0) return Langue.T("Programme introuvable : il est peut-être déjà fermé.");
            int fermes = 0;
            foreach (var p in liste)
            {
                try
                {
                    // d'abord poliment (comme la croix de la fenêtre : le programme peut proposer d'enregistrer), puis de force
                    bool poli = p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow() && p.WaitForExit(4000);
                    if (!poli && !p.HasExited) { p.Kill(); p.WaitForExit(3000); }
                    fermes++;
                }
                catch { }
                finally { p.Dispose(); }
            }
            JournalDemarrage.Noter("Planète : " + nom + " fermé à la demande (" + fermes + " processus)");
            return fermes > 0 ? string.Format(Langue.T("{0} est parti ({1} processus fermé(s))."), nom, fermes) : Langue.T("Windows a refusé de fermer ce programme.");
        }
    }
}
