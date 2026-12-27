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
using System.Runtime.InteropServices;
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
        private long reseauPrec = -1; private DateTime reseauT = DateTime.MinValue; private double reseauKo;
        private readonly Dictionary<int, long> cpuPrec = new Dictionary<int, long>();
        private DateTime procT = DateTime.MinValue;
        private List<ProgrammePlanete> programmes = new List<ProgrammePlanete>();
        private double vitalite = 75; private bool morte; private DateTime renaissance = DateTime.MinValue, derniereVitalite = DateTime.MinValue, dernierTick;
        private int n, enCours, sautees;
        /// <summary>Un jeu est ouvert (Call of Duty, Valorant, jeux Steam…) : la planète ne touche pas à son processus.</summary>
        public static volatile bool JeuOuvert;
        /// <summary>Bureau caché ou jeu ouvert (réglé par la planète) : mesures espacées, rien de lourd.</summary>
        public static volatile bool Discret;
        /// <summary>Profil automatique sur un PC qui peine : même dessin allégé que « PC modeste » (réglé par le frein).</summary>
        public static volatile bool Allege;
        /// <summary>Comptage des fichiers ou bilan en cours : le frein ne juge pas la planète pendant ce travail passager.</summary>
        public static volatile bool Occupe;
        // jeux protégés par un anti-triche, et les anti-triches eux-mêmes : on ne leur ouvre jamais de « poignée »
        private static readonly System.Text.RegularExpressions.Regex Proteges2 = new System.Text.RegularExpressions.Regex(
            @"^(cod|cod\d*|BlackOps\w*|ModernWarfare\w*|Warzone\w*|cod\w*-cod|VALORANT\w*|vgc|vgtray|EasyAntiCheat\w*|EAAntiCheat\w*|BEService\w*|BattlEye\w*|FortniteClient\w*|r5apex\w*|cs2|csgo|RainbowSix\w*|FiveM\w*|GTA5|PUBG\w*|TslGame|Overwatch|League of Legends|RiotClient\w*|FaceIT\w*|faceitclient|EADesktop|atvi-\w*|Randgrid\w*)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        private static bool JeuProtege(string nom) { try { return Proteges2.IsMatch(nom) || AudioJeu.EstJeu(nom + ".exe"); } catch { return Proteges2.IsMatch(nom); } }
        private Timer minuteur;
        private ManualResetEventSlim arret = new ManualResetEventSlim(false);   // un par mise en marche
        private long cpuInactif = -1, cpuTotal = -1;
        private readonly Stopwatch procChrono = new Stopwatch();

        public EtatPlanete Etat { get { lock (verrou) return dernier; } }
        /// <summary>(essais) temps passé à mesurer et à compter les fichiers temporaires.</summary>
        public static readonly Stopwatch TempsMesures = new Stopwatch(), TempsComptage = new Stopwatch();
        /// <summary>Délai avant le premier comptage des fichiers temporaires (le démarrage de Windows reste léger).</summary>
        public TimeSpan DelaiComptage = TimeSpan.FromSeconds(60);
        /// <summary>Faux : lecture seule de la vitalité (page de Velox), c'est le fond d'écran qui la fait évoluer.</summary>
        private readonly bool ecrit;
        public DonneesPlanete(bool ecrit = true) { this.ecrit = ecrit; if (ecrit) Croissance.Ecrivain = true; }
        /// <summary>Page de Velox quand la planète n'est pas en fond d'écran : c'est elle qui fait avancer les paliers et
        /// les missions (sinon elles restaient figées tant que la planète était éteinte).</summary>
        public bool CroissanceEcrite { get { return croissanceEcrite; } set { croissanceEcrite = value; if (!ecrit) Croissance.Ecrivain = value; } }
        private volatile bool croissanceEcrite;
        private readonly AutoResetEvent recompter = new AutoResetEvent(false);
        private DateTime journalVu = DateTime.MinValue, dossierJournauxLe = DateTime.MinValue;

        public void Demarrer()
        {
            if (minuteur != null) return;   // déjà en marche
            LireSauvegarde();
            Processeur();   // première mesure : sert de référence
            // signal neuf à chaque mise en marche : remis à zéro trop vite (page quittée puis rouverte), l'ancien fil de comptage
            // ne voyait pas l'arrêt et restait en marche à côté du nouveau
            var stop = arret = new ManualResetEventSlim(false);
            new Thread(() => BoucleTemp(stop)) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Planète : fichiers temporaires" }.Start();
            minuteur = new Timer(_ =>
            {
                // une mesure lente (PC chargé) ne se superpose jamais à la suivante
                if (Interlocked.Exchange(ref enCours, 1) == 1) return;
                // pendant un jeu : une mesure toutes les 10 s au lieu de 2 (rien ne se voit de toute façon)
                if (Discret && Interlocked.Increment(ref sautees) % 5 != 0) { Interlocked.Exchange(ref enCours, 0); return; }
                lock (TempsMesures) TempsMesures.Start();
                try { Mesurer(); } catch (Exception ex) { JournalDemarrage.Erreur("planète : mesure", ex); }
                finally { lock (TempsMesures) TempsMesures.Stop(); Interlocked.Exchange(ref enCours, 0); }
            }, null, 300, 2000);
        }

        /// <summary>Un nettoyage de Velox laisse un journal (Documents\NettoyagePC\journal_*.txt) : un nettoyage réel
        /// fait aujourd'hui (pas une simple analyse) compte pour la mission « nettoyer », même s'il a libéré peu de place.</summary>
        private void JournalNettoyage()
        {
            try
            {
                var dossier = new DirectoryInfo(Chemins.Donnees);
                if (!dossier.Exists || dossier.LastWriteTime == dossierJournauxLe) return;
                dossierJournauxLe = dossier.LastWriteTime;
                var j = dossier.EnumerateFiles("journal_*.txt").OrderByDescending(f => f.LastWriteTime).FirstOrDefault();
                if (j == null || j.LastWriteTime <= journalVu || j.LastWriteTime.Date != DateTime.Today) return;
                journalVu = j.LastWriteTime;
                string tete;
                using (var r = new StreamReader(j.FullName, true)) tete = r.ReadLine() ?? "";
                // seul un vrai nettoyage compte : pas une simulation, ni le mode jeu, une sauvegarde, un bilan ou des mises à jour
                // (qui laissent aussi un journal ; avant, ils cochaient la mission « nettoyer » à tort)
                if (!tete.Contains("NETTOYAGE RÉEL")) return;
                lock (verrou) if (j.LastWriteTime > nettoyage) nettoyage = j.LastWriteTime;
                recompter.Set();
            }
            catch { }
        }

        public void Arreter() { minuteur?.Dispose(); minuteur = null; arret.Set(); }

        // Processeur mesuré ici, avec sa propre référence : l'appel partagé de Velox (Natif.Processeur) donnerait des
        // valeurs fausses quand une autre page de Velox le lit en même temps.
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long inactif, out long noyau, out long utilisateur);
        private double Processeur()
        {
            if (!Natif.EstWindows) return Natif.Processeur();
            try
            {
                if (!GetSystemTimes(out long i, out long k, out long u)) return -1;
                long total = k + u;   // le temps « noyau » compte déjà le temps inactif
                double r = -1;
                if (cpuTotal >= 0 && total > cpuTotal) r = Math.Max(0, Math.Min(100, 100.0 * (1 - (double)(i - cpuInactif) / (total - cpuTotal))));
                cpuInactif = i; cpuTotal = total;
                return r;
            }
            catch { return -1; }
        }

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
                File.Move(tmp, Fichier, true);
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
            var e = new EtatPlanete { Ok = true, NoteVelox = Note.Lire(), Premium = Licence.Premium };
            try
            {
                var rg = ReglagesPlanete.LireCache();
                e.Theme = rg.Theme; e.Position = rg.Position; e.Taille = rg.Taille; e.Modeste = rg.Profil == "modeste" || Allege; e.Fetes = rg.Fetes; e.NomsToujours = rg.NomsToujours;
            }
            catch { }
            double cpu = Processeur(); e.Cpu = cpu < 0 ? 0 : Math.Round(cpu, 1);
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
            // liste des cartes réseau : assez lourde à demander à Windows, et la planète lisse la valeur ; toutes les 6 s suffisent
            if ((DateTime.Now - reseauT).TotalSeconds >= (Discret ? 30 : 5.5)) reseauKo = Reseau();
            e.ReseauKo = reseauKo;
            if ((DateTime.Now - procT).TotalSeconds >= (Discret ? 30 : 6)) { procT = DateTime.Now; programmes = Programmes(); }   // nouvelle liste : la scène refait ses créatures
            e.Programmes = programmes;
            lock (verrou)
            {
                if (tempGo >= 0) e.TempGo = Math.Round(tempGo, 2);
                // de la place libérée d'un coup (au moins 0,5 Go) : un nettoyage vient d'avoir lieu
                if (disquePrecedent >= 0 && e.DisqueLibreGo - disquePrecedent >= .5) { nettoyage = DateTime.Now; recompter.Set(); }
                disquePrecedent = e.DisqueLibreGo;
                e.Nettoyage = nettoyage;
            }
            if ((DateTime.Now - derniereVitalite).TotalSeconds >= 60) { derniereVitalite = DateTime.Now; Vitalite(e.Sante); }
            e.Vitalite = Math.Round(vitalite, 1); e.Morte = morte; e.Renaissance = renaissance;
            try { TemoinPlanete.Remplir(e); } catch { }
            if (n % 15 == 4) JournalNettoyage();
            // la planète qui grandit : comptée par le fond d'écran (une fois par minute), lue par la page de Velox
            bool compte = ecrit || croissanceEcrite;
            try { if (compte) Croissance.AppliquerEvenements(); } catch { }
            try { if (compte && n % 30 == 2) Croissance.Avancer(e); else Croissance.Remplir(e); } catch (Exception ex) { JournalDemarrage.Erreur("planète : croissance", ex); }
            try { if (ecrit && n % 30 == 3 && !Discret) Meteo.ActualiserSiBesoin(); Meteo.Remplir(e); } catch { }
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
            catch { reseauT = DateTime.Now; return 0; }
        }

        private List<ProgrammePlanete> Programmes()
        {
            var groupes = new Dictionary<string, ProgrammePlanete>(StringComparer.OrdinalIgnoreCase);
            var vus = new HashSet<int>(); bool jeu = false;
            // temps réellement écoulé depuis le dernier relevé (pas un 6 s supposé : un minuteur peut prendre du retard)
            double coeurs = Math.Max(1, Environment.ProcessorCount), ecart = procChrono.IsRunning ? Math.Max(500, procChrono.Elapsed.TotalMilliseconds) : 6000;
            procChrono.Restart();
            // un seul relevé de Windows, sans ouvrir aucun programme (avant : chacun des ~250 programmes était ouvert toutes les 6 s)
            foreach (var p in InstantaneProcessus.Programmes())
            {
                string nom = p.Nom;
                if (p.Pid == 0 || Ignores.Contains(nom)) continue;
                vus.Add(p.Pid);
                double cpu = 0;
                // un jeu (et son anti-triche) : seulement la mémoire
                if (JeuProtege(nom)) jeu = true;
                else
                {
                    long t = InstantaneProcessus.TempsDe(p);
                    if (t >= 0)
                    {
                        if (cpuPrec.TryGetValue(p.Pid, out var avant)) cpu = Math.Max(0, (t - avant) / 10000.0 / ecart / coeurs * 100);
                        cpuPrec[p.Pid] = t;
                    }
                }
                if (!groupes.TryGetValue(nom, out var g)) groupes[nom] = g = new ProgrammePlanete { Nom = nom };
                g.MemoireMo += p.Memoire / 1048576.0;
                g.Cpu += cpu;
            }
            foreach (var id in cpuPrec.Keys.Where(k => !vus.Contains(k)).ToList()) cpuPrec.Remove(id);
            JeuOuvert = jeu;
            return groupes.Values.OrderByDescending(g => g.MemoireMo + g.Cpu * 40).Take(9)
                .Select(g => new ProgrammePlanete { Nom = g.Nom, MemoireMo = Math.Round(g.MemoireMo), Cpu = Math.Round(g.Cpu, 1) }).ToList();
        }

        private void BoucleTemp(ManualResetEventSlim arret)
        {
            if (arret.Wait(DelaiComptage)) return;
            while (!arret.IsSet)
            {
                if (Discret) { if (arret.Wait(60000)) return; continue; }   // pendant un jeu : aucun parcours du disque
                Occupe = true;
                try
                {
                    lock (TempsComptage) TempsComptage.Start();
                    double go;
                    try { go = TailleTemp(arret); } finally { lock (TempsComptage) TempsComptage.Stop(); }
                    if (arret.IsSet) return;
                    lock (verrou)
                    {
                        if (tempPrecedent >= 0) { double baisse = tempPrecedent - go; if (baisse > .2 && baisse > tempPrecedent * .3) nettoyage = DateTime.Now; }
                        tempPrecedent = go; tempGo = go;
                    }
                }
                catch { }
                // la note « État du PC » de Velox : recalculée ici si Velox ne l'a pas fait depuis 30 minutes (planète seule)
                if (ecrit && Note.Age().TotalMinutes > 30)
                {
                    try { var d = BilanPc.Collecter(); Note.Ecrire(BilanPc.Score(BilanPc.Points(d).Select(p => p.Etat))); }
                    catch (Exception ex) { JournalDemarrage.Erreur("planète : note de Velox", ex); }
                    if (arret.IsSet) return;
                }
                Occupe = false;
                DateTime vu; lock (verrou) vu = nettoyage;
                // (après un nettoyage : nouveau comptage tout de suite, les déchets disparaissent de la planète)
                if (WaitHandle.WaitAny(new[] { arret.WaitHandle, recompter }, (DateTime.Now - vu).TotalMinutes < 10 ? 120000 : 600000) == 0) return;
            }
        }

        /// <summary>Note « État du PC » partagée entre Velox (accueil) et la planète : un seul chiffre partout.</summary>
        public static class Note
        {
            private static string Fichier { get { return Path.Combine(Chemins.Local, "note-etat.txt"); } }
            private static int lue = -1; private static DateTime luLe = DateTime.MinValue, fichierLe = DateTime.MinValue;
            public static void Ecrire(int note)
            {
                try { Directory.CreateDirectory(Chemins.Local); FichierSur.Ecrire(Fichier, Math.Max(0, Math.Min(100, note)).ToString()); } catch { }
                lue = note; luLe = DateTime.MinValue;
            }
            /// <summary>Dernière note (relue au plus toutes les 20 s), -1 si inconnue.</summary>
            public static int Lire()
            {
                if ((DateTime.Now - luLe).TotalSeconds < 20) return lue;
                luLe = DateTime.Now;
                try
                {
                    var fi = new FileInfo(Fichier);
                    if (!fi.Exists) return lue = -1;
                    if (fi.LastWriteTime != fichierLe) { fichierLe = fi.LastWriteTime; lue = int.TryParse(File.ReadAllText(Fichier).Trim(), out int n) ? n : -1; }
                }
                catch { }
                return lue;
            }
            public static TimeSpan Age() { try { var fi = new FileInfo(Fichier); return fi.Exists ? DateTime.Now - fi.LastWriteTime : TimeSpan.MaxValue; } catch { return TimeSpan.MaxValue; } }
        }

        /// <summary>Taille des dossiers temporaires (utilisateur et Windows), en Go. Au plus 25 s et 400 000 fichiers.</summary>
        public static double TailleTemp(ManualResetEventSlim arret = null)
        {
            var racines = new List<string> { Path.GetTempPath() };
            if (Natif.EstWindows) racines.Add(Path.Combine(Chemins.Windows, "Temp"));
            long total = 0; int fichiers = 0; var chrono = Stopwatch.StartNew();
            foreach (var r in racines.Distinct())
            {
                var pile = new Stack<string>(); pile.Push(r);
                while (pile.Count > 0 && fichiers < 400000 && chrono.Elapsed.TotalSeconds < 25 && !(arret?.IsSet ?? false))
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

        /// <summary>Ferme un programme demandé depuis la planète. Jamais de force sur une fenêtre : le programme reçoit la même
        /// demande que la croix (il peut proposer d'enregistrer). Seuls ses processus SANS fenêtre (aides, onglets en
        /// arrière-plan) sont arrêtés, et seulement une fois ses fenêtres fermées. Peut prendre plusieurs secondes : à
        /// appeler hors du fil de l'interface.</summary>
        /// <summary>Programme que la planète ne propose jamais de fermer (Windows ou Velox en ont besoin).</summary>
        public static bool EstProtege(string nom) { return string.IsNullOrWhiteSpace(nom) || Proteges.Contains(nom) || ProtegesSon.IsMatch(nom); }

        // le son : table de mixage, logiciels de casque et de carte son, Voicemeeter, Equalizer APO… (les fermer couperait
        // le son du PC ou casserait les réglages du Studio son de Velox)
        private static readonly System.Text.RegularExpressions.Regex ProtegesSon = new System.Text.RegularExpressions.Regex(
            @"^(voicemeeter\w*|vbvoicemeeter\w*|VBAudio\w*|GoXLR.*|TC-Helicon.*|WaveLink\w*|Elgato.*Wave.*|SteelSeries(Sonar|GG|Engine)\w*|NVIDIA Broadcast\w*|Nahimic\w*|RtkAudUService64|RtkNGUI64|WavesSvc64|WavesSysSvc64|DeviceSelector|EqualizerAPO\w*|Peace|SonicStudio\w*|AudioSrv|AudioEndpointBuilder|lghub\w*|LGHUB\w*)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

        public static string Fermer(string nom)
        {
            if (EstProtege(nom)) return Langue.T("Ce programme est protégé : Windows, ton son ou Velox en a besoin.");
            var liste = Process.GetProcessesByName(nom).Where(p => p.Id != Environment.ProcessId).ToList();
            if (liste.Count == 0) return Langue.T("Programme introuvable : il est peut-être déjà fermé.");
            int fermes = 0, resistent = 0;
            try
            {
                var fenetres = liste.Where(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch { return false; } }).ToList();
                foreach (var p in fenetres) { try { p.CloseMainWindow(); } catch { } }
                var limite = Stopwatch.StartNew();
                foreach (var p in fenetres)
                {
                    try { if (p.WaitForExit((int)Math.Max(0, 6000 - limite.ElapsedMilliseconds))) fermes++; else resistent++; }
                    catch { }
                }
                if (resistent == 0)
                    foreach (var p in liste.Except(fenetres))
                    {
                        try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } fermes++; }
                        catch { }
                    }
            }
            finally { foreach (var p in liste) p.Dispose(); }
            JournalDemarrage.Noter("Planète : fermeture de " + nom + " demandée (" + fermes + " processus fermés, " + resistent + " fenêtre(s) encore ouverte(s))");
            if (resistent > 0) return string.Format(Langue.T("{0} n'est pas encore fermé : il te demande peut-être d'enregistrer. Regarde sa fenêtre."), nom);
            return fermes > 0 ? string.Format(Langue.T("{0} est parti ({1} processus fermé(s))."), nom, fermes) : Langue.T("Windows a refusé de fermer ce programme.");
        }

        /// <summary>Même chose, en arrière-plan : la planète ne se fige jamais pendant la fermeture.</summary>
        public static void FermerEnFond(string nom, Action<string> fini)
        {
            Task.Run(() =>
            {
                string m;
                try { m = Fermer(nom); } catch (Exception ex) { m = ex.Message; JournalDemarrage.Erreur("planète : fermeture", ex); }
                fini?.Invoke(m);
            });
        }
    }
}
