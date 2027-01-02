// Velox 5 - Planète vivante : le fond d'écran (processus « Velox --planete », lancé à l'ouverture de session).
// Une fenêtre Avalonia, dessinée par la carte graphique, est glissée DERRIÈRE les icônes du bureau (comme les fonds
// d'écran animés) : sous le calque « WorkerW » créé par l'Explorateur (Windows 10, Windows 11), ou sous l'affichage
// des icônes dans « Progman » (Windows 11 24H2 et plus). La souris est suivie par un crochet bas niveau : un clic sur
// le bureau à l'endroit de la planète est transmis à la scène (rien n'est bloqué : les icônes restent cliquables).
// Toujours active : un surveillant sans fenêtre la relance si elle plante. Économe : 30 images par seconde au
// repos, 60 quand la souris la touche, 15 sur batterie, aucune quand personne ne la voit (voir RythmePlanete). Si l'Explorateur redémarre,
// la planète se raccroche toute seule.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace NettoyagePC.Nouveau.Planete
{
    // ------------------------------------------------------------------ appels à Windows
    internal static class Bureau
    {
        /// <summary>Le ciel s'étend sur tous les écrans (sinon l'écran principal seulement).</summary>
        public static bool TousLesEcrans = true;

        public delegate bool EnumProc(IntPtr h, IntPtr p);
        public delegate IntPtr CrochetProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string classe, string titre);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr apres, string classe, string titre);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint drapeaux, uint delai, out IntPtr resultat);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr p);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr enfant, IntPtr parent);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr apres, int x, int y, int cx, int cy, uint drapeaux);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr valeur);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern int MapWindowPoints(IntPtr de, IntPtr vers, ref POINT p, int n);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, uint param, StringBuilder valeur, uint drapeaux);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, ref RECT valeur, uint drapeaux);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, CrochetProc proc, IntPtr module, uint fil);
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint fil, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string nom);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribut, out int v, int taille);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int etat);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint drapeau);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint cle, byte alpha, uint drapeaux);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        public const int GWL_STYLE = -16; public const long WS_CHILD = 0x40000000, WS_POPUP = 0x80000000L, WS_CAPTION = 0xC00000, WS_THICKFRAME = 0x40000;
        public const int WS_EX_LAYERED = 0x80000;
        /// <summary>Vrai parent (GetParent renvoie le propriétaire d'une fenêtre popup, pas son parent).</summary>
        public static IntPtr Parent(IntPtr h) { return GetAncestor(h, 1); }   // GA_PARENT

        /// <summary>Bureau « surélevé » de Windows 11 24H2 et plus : les icônes restent dans Progman.</summary>
        public static bool BureauSureleve()
        {
            try
            {
                IntPtr progman = FindWindow("Progman", null); IntPtr r;
                if (progman == IntPtr.Zero) return false;
                SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out r);
                return FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;
            }
            catch { return false; }
        }

        public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_APPWINDOW = 0x40000;
        public const uint SWP_NOACTIVATE = 0x10, SWP_NOZORDER = 0x4, SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, SWP_SHOWWINDOW = 0x40;
        public const int WH_MOUSE_LL = 14, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202;

        public static string Classe(IntPtr h) { var sb = new StringBuilder(64); GetClassName(h, sb, 64); return sb.ToString(); }

        /// <summary>Calque du bureau sous les icônes. nouveau : organisation de Windows 11 24H2 (WorkerW dans Progman).</summary>
        public sealed class Calque { public IntPtr Parent, Icones, WorkerW; public bool Nouveau; public string Mode; }

        public static Calque Trouver()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return null;
            IntPtr r;
            // demande à l'Explorateur de créer le calque WorkerW (message non documenté, utilisé par tous les fonds d'écran animés)
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out r);
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out r);
            IntPtr icones = IntPtr.Zero, workerw = IntPtr.Zero;
            EnumWindows((haut, _) =>
            {
                IntPtr dv = FindWindowEx(haut, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (dv != IntPtr.Zero) { icones = dv; workerw = FindWindowEx(IntPtr.Zero, haut, "WorkerW", null); }
                return true;
            }, IntPtr.Zero);
            if (workerw != IntPtr.Zero && GetParent(icones) != progman) return new Calque { Parent = workerw, Icones = icones, WorkerW = workerw, Mode = "WorkerW (Windows 10/11)" };
            // Windows 11 24H2 : les icônes restent dans Progman, le WorkerW est son enfant
            // (Progman a parfois de minuscules WorkerW d'aide : on garde le plus grand, celui du fond d'écran)
            IntPtr w2 = IntPtr.Zero, cand = IntPtr.Zero; long aire = 0;
            while ((cand = FindWindowEx(progman, cand, "WorkerW", null)) != IntPtr.Zero)
            {
                RECT rr; if (!GetWindowRect(cand, out rr)) continue;
                long a = (long)(rr.Right - rr.Left) * (rr.Bottom - rr.Top);
                if (a > aire) { aire = a; w2 = cand; }
            }
            IntPtr dv2 = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv2 != IntPtr.Zero) return new Calque { Parent = progman, Icones = dv2, WorkerW = w2, Nouveau = true, Mode = "Progman (Windows 11 24H2)" };
            if (workerw != IntPtr.Zero) return new Calque { Parent = workerw, Icones = icones, WorkerW = workerw, Mode = "WorkerW" };
            return null;
        }

        /// <summary>Accroche la fenêtre derrière les icônes, sur l'écran principal.</summary>
        public static bool Accrocher(IntPtr fenetre, Calque c, out string detail)
        {
            detail = "";
            if (c == null || fenetre == IntPtr.Zero) { detail = "bureau introuvable"; return false; }
            long ex = GetWindowLongPtr(fenetre, GWL_EXSTYLE).ToInt64();
            ex = (ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW;
            // bureau surélevé (24H2+) : un enfant de Progman n'est affiché que s'il est « en couches » (alpha 255, avant SetParent)
            if (c.Nouveau) ex |= WS_EX_LAYERED;
            SetWindowLongPtr(fenetre, GWL_EXSTYLE, new IntPtr(ex));
            if (c.Nouveau) SetLayeredWindowAttributes(fenetre, 0, 255, 2);   // LWA_ALPHA
            // enfant, et plus fenêtre indépendante (comme le demande la documentation de SetParent)
            long st = GetWindowLongPtr(fenetre, GWL_STYLE).ToInt64();
            SetWindowLongPtr(fenetre, GWL_STYLE, new IntPtr((st | WS_CHILD) & ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME)));
            SetParent(fenetre, c.Parent);
            // tout le bureau (tous les écrans) : le ciel couvre chaque écran, la planète reste sur l'écran principal
            // (réglage « Ciel sur tous mes écrans » éteint : l'écran principal seulement)
            var p = TousLesEcrans ? new POINT { X = GetSystemMetrics(76), Y = GetSystemMetrics(77) } : new POINT { X = 0, Y = 0 };   // SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN
            MapWindowPoints(IntPtr.Zero, c.Parent, ref p, 1);
            int w = TousLesEcrans ? GetSystemMetrics(78) : GetSystemMetrics(0), h = TousLesEcrans ? GetSystemMetrics(79) : GetSystemMetrics(1);   // SM_CXVIRTUALSCREEN, SM_CYVIRTUALSCREEN
            if (w <= 0 || h <= 0) { w = GetSystemMetrics(0); h = GetSystemMetrics(1); }
            if (c.Nouveau)
            {
                // juste sous les icônes, et le WorkerW (fond de Windows) sous la planète
                SetWindowPos(fenetre, c.Icones, p.X, p.Y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                if (c.WorkerW != IntPtr.Zero) SetWindowPos(c.WorkerW, new IntPtr(1), 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE);   // HWND_BOTTOM
            }
            else SetWindowPos(fenetre, IntPtr.Zero, p.X, p.Y, w, h, SWP_NOACTIVATE | SWP_NOZORDER | SWP_SHOWWINDOW);
            detail = c.Mode + ", " + w + "×" + h + " à " + p.X + "," + p.Y;
            return Parent(fenetre) == c.Parent;
        }

        /// <summary>(essais) Ce que voit BureauCache : état donné par Windows et fenêtre au premier plan.</summary>
        internal static string EtatPremierPlan()
        {
            try
            {
                int etat, masquee; SHQueryUserNotificationState(out etat); IntPtr fg = GetForegroundWindow(); RECT r; GetWindowRect(fg, out r); DwmGetWindowAttribute(fg, 14, out masquee, 4);
                return "état " + etat + ", premier plan " + Classe(fg) + " " + (r.Right - r.Left) + "×" + (r.Bottom - r.Top) + (IsWindowVisible(fg) ? "" : ", invisible") + (masquee != 0 ? ", masquée" : "");
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Le bureau est-il caché (application plein écran, jeu, présentation, fenêtre qui couvre l'écran) ?</summary>
        public static bool BureauCache()
        {
            try
            {
                int etat;
                if (SHQueryUserNotificationState(out etat) == 0 && etat >= 1 && etat <= 4) return true;   // session verrouillée ou économiseur d'écran, occupé, jeu Direct3D plein écran, présentation
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                string cl = Classe(fg);
                if (cl == "Progman" || cl == "WorkerW" || cl == "Shell_TrayWnd") return false;
                // premier plan tenu par une fenêtre que Windows garde invisible (menu Démarrer refermé, application en veille) : rien n'est caché
                int masquee; if (DwmGetWindowAttribute(fg, 14, out masquee, 4) == 0 && masquee != 0) return false;   // DWMWA_CLOAKED
                RECT r, zone = new RECT();
                if (!GetWindowRect(fg, out r) || !SystemParametersInfo(0x30, 0, ref zone, 0)) return false;   // SPI_GETWORKAREA
                return IsWindowVisible(fg) && r.Left <= zone.Left && r.Top <= zone.Top && r.Right >= zone.Right && r.Bottom >= zone.Bottom;
            }
            catch { return false; }
        }

        public static bool SurBatterie() { try { SYSTEM_POWER_STATUS s; return GetSystemPowerStatus(out s) && s.ACLineStatus == 0; } catch { return false; } }

        /// <summary>Après le départ de la planète : Windows redessine son propre fond d'écran.</summary>
        public static void RafraichirFond()
        {
            try
            {
                var sb = new StringBuilder(520);
                if (SystemParametersInfo(0x73, 520, sb, 0) && sb.Length > 0) SystemParametersInfo(0x14, 0, sb, 2);   // SPI_GETDESKWALLPAPER puis SPI_SETDESKWALLPAPER (SPIF_SENDCHANGE)
            }
            catch { }
        }

        /// <summary>La souris est-elle sur le bureau (icônes, fond) plutôt que sur une fenêtre ?</summary>
        public static bool SurLeBureau(POINT p, IntPtr planete)
        {
            IntPtr h = WindowFromPoint(p);
            if (h == planete) return true;
            string c = Classe(h);
            return c == "SysListView32" || c == "SHELLDLL_DefView" || c == "WorkerW" || c == "Progman";
        }
    }

    // ------------------------------------------------------------------ dessin dans Avalonia (SkiaSharp direct)
    internal sealed class VuePlanete : Control
    {
        public readonly ScenePlanete Scene = new ScenePlanete();
        private readonly Stopwatch chrono = Stopwatch.StartNew();
        private double derniere;
        public int Images;
        public static readonly Stopwatch TempsDessin = new Stopwatch();
        /// <summary>(essai) Moments des images, en millisecondes : cadence réelle et régularité.</summary>
        public static System.Collections.Generic.List<double> Moments;

        public override void Render(DrawingContext context)
        {
            context.Custom(new Operation(this, new Rect(Bounds.Size)));
        }

        private sealed class Operation : ICustomDrawOperation
        {
            private readonly VuePlanete vue;
            public Operation(VuePlanete v, Rect b) { vue = v; Bounds = b; }
            public Rect Bounds { get; }
            public bool HitTest(Point p) { return false; }
            public bool Equals(ICustomDrawOperation autre) { return false; }
            public void Dispose() { }
            public void Render(ImmediateDrawingContext context)
            {
                var f = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                if (f == null) return;
                TempsDessin.Start();
                using (var bail = f.Lease())
                {
                    var c = bail.SkCanvas;
                    double t = vue.chrono.Elapsed.TotalSeconds; float dt = (float)Math.Min(.1, t - vue.derniere); vue.derniere = t;
                    lock (vue.Scene)
                    {
                        vue.Scene.Dimensionner((float)Bounds.Width, (float)Bounds.Height);
                        c.Save();
                        try { vue.Scene.Image(c, dt); } catch (Exception ex) { JournalDemarrage.Erreur("planète : dessin", ex); }
                        c.Restore();
                    }
                    vue.Images++;
                    var m = Moments; if (m != null) lock (m) m.Add(vue.chrono.Elapsed.TotalMilliseconds);
                }
                TempsDessin.Stop();
            }
        }
    }

    internal sealed class FenetrePlanete : Window
    {
        public readonly VuePlanete Vue = new VuePlanete();
        public IntPtr Hwnd;
        public FenetrePlanete()
        {
            Title = "Velox - Planète";
            SystemDecorations = SystemDecorations.None;
            ShowInTaskbar = false; CanResize = false; ShowActivated = false;
            Background = new SolidColorBrush(Color.FromRgb(5, 8, 23));
            Content = Vue;
            Position = new PixelPoint(-32000, -32000);   // hors de l'écran tant qu'elle n'est pas derrière les icônes
            var ecran = Screens?.Primary;
            double s = ecran?.Scaling ?? 1;
            Width = (ecran?.Bounds.Width ?? 1920) / s; Height = (ecran?.Bounds.Height ?? 1080) / s;
        }
    }

    // ------------------------------------------------------------------ le processus « --planete »
    internal sealed class ActionsBureau : IActionsPlanete
    {
        public void FermerProgramme(string nom, Action<string> fini) { DonneesPlanete.FermerEnFond(nom, fini); }
        public void OuvrirVelox(string page, string outil)
        {
            try
            {
                var psi = new ProcessStartInfo(Chemins.Exe) { UseShellExecute = false };
                if (page != null) { psi.ArgumentList.Add("--page"); psi.ArgumentList.Add(page); }
                if (outil != null) { psi.ArgumentList.Add("--ouvrir"); psi.ArgumentList.Add(outil); }
                Process.Start(psi)?.Dispose();
            }
            catch (Exception ex) { JournalDemarrage.Erreur("planète : ouverture de Velox", ex); }
        }
    }

    internal sealed class AppPlanete : Application
    {
        public static string FichierEssai;
        public override void Initialize() { Styles.Add(new Avalonia.Themes.Fluent.FluentTheme()); }
        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime bureau)
            {
                bureau.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                HotePlanete.Lancer(bureau);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    internal static class HotePlanete
    {
        public const string NomMutex = @"Local\NettoyagePC-Planete", NomArret = @"Local\NettoyagePC-Planete-Arret";
        private static Mutex verrou;
        private static FenetrePlanete fenetre;
        private static Bureau.Calque calque;
        private static readonly DonneesPlanete donnees = new DonneesPlanete();
        private static IntPtr crochet; private static Bureau.CrochetProc procCrochet;   // gardé : Windows l'appelle tant qu'il existe
        private static uint filCrochet;
        private static int ticEnCours;
        private static volatile bool accrochee;
        private static IntPtr hwndCrochet;   // copie lue par le fil de la souris
        private static DateTime prochainEssai = DateTime.MinValue; private static double delaiEssai = 2;
        private static int largeurEcran, hauteurEcran, largeurPrincipal; private static double echelleEcran; private static bool masquee;
        private static DispatcherTimer garde; private static BattementImages image;
        private static bool enPause, invisible, touchee, arret, bas;
        private static RythmePlanete rythme;
        private static string detailAccroche = "non accrochée";
        private static IClassicDesktopStyleApplicationLifetime vie;
        private static int fps = 30;   // cadence en cours
        private static string Composition = "defaut";
        private static double ConsoMesuree = -1;

        /// <summary>« Velox --planete » : fond d'écran vivant jusqu'à la fermeture de session (ou l'arrêt demandé).</summary>
        public static int Executer(string[] args)
        {
            if (!Natif.EstWindows) { Console.WriteLine("La planète en fond d'écran demande Windows."); return 2; }
            int ie = Array.IndexOf(args, "--essai-planete");
            if (ie >= 0 && ie + 1 < args.Length) AppPlanete.FichierEssai = Path.GetFullPath(args[ie + 1]);
            bool scene = Array.IndexOf(args, "--scene") >= 0;
            // toujours active : un petit surveillant (sans fenêtre) lance la planète et la relance si elle plante
            if (!scene && AppPlanete.FichierEssai == null) return Surveiller(args);
            bool nouveau;
            verrou = new Mutex(true, scene ? NomMutex + "-Scene" : NomMutex, out nouveau);
            if (!nouveau) { JournalDemarrage.Noter("Planète : déjà lancée."); return 0; }
            try { var r = Parametres.Lire(); Langue.Choisir(r.Langue); } catch { }
            // la licence : thèmes Premium de la planète, IA en ligne du Témoin (horloge du soir)
            try { Licence.Charger(); } catch (Exception ex) { JournalDemarrage.Erreur("planète : licence", ex); }
            JournalDemarrage.Noter("--- Planète de Velox " + Appli.Version + " : Windows " + Environment.OSVersion.Version);
            // mode d'affichage d'Avalonia : celui par défaut s'affiche aussi sur le bureau surélevé (vérifié sous 24H2)
            string compo = ModeAffichage.Demande(args);
            var b = AppBuilder.Configure<AppPlanete>().UsePlatformDetect().LogToTrace().AvecPolicesSures().AvecAffichage(compo);
            Composition = compo;
            AppDomain.CurrentDomain.UnhandledException += (o, e) => { try { JournalDemarrage.Erreur("planète : plantage", e.ExceptionObject as Exception); } catch { } };
            int code = b.StartWithClassicDesktopLifetime(args);
            JournalDemarrage.Noter("Planète : fin (" + (arret ? "arrêt demandé" : "fin de session") + ", code " + code + ").");
            return code;
        }

        /// <summary>Processus « --planete » : garde le verrou (Velox sait qu'elle tourne), lance la planète (« --scene ») et la
        /// relance si elle s'arrête sur une erreur : 3 s, puis de plus en plus espacé ; au-delà de 6 plantages en 15 minutes,
        /// il abandonne (pas de boucle infinie). Sortie normale (fin de session) ou arrêt demandé : il s'arrête aussi.</summary>
        private static int Surveiller(string[] args)
        {
            bool nouveau;
            verrou = new Mutex(true, NomMutex, out nouveau);
            if (!nouveau) { JournalDemarrage.Noter("Planète : déjà lancée."); return 0; }
            // signal manuel : le surveillant ET la planète le voient (un signal automatique n'en réveillerait qu'un)
            using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, NomArret))
            {
                var plantages = new System.Collections.Generic.List<DateTime>();
                while (true)
                {
                    Process enfant = null;
                    try
                    {
                        var psi = new ProcessStartInfo(Chemins.Exe) { UseShellExecute = false };
                        psi.ArgumentList.Add("--planete"); psi.ArgumentList.Add("--scene");
                        // mémoire : petite génération 0 (sinon .NET la cale sur le cache du processeur, très grand sur les
                        // processeurs récents) et ramassage économe. Seulement pour la planète, pas pour la fenêtre de Velox.
                        psi.Environment["DOTNET_GCgen0size"] = "0x800000";
                        psi.Environment["DOTNET_GCConserveMemory"] = "7";
                        int ic = Array.IndexOf(args, "--composition");
                        if (ic >= 0 && ic + 1 < args.Length) { psi.ArgumentList.Add("--composition"); psi.ArgumentList.Add(args[ic + 1]); }
                        enfant = Process.Start(psi);
                    }
                    catch (Exception ex) { JournalDemarrage.Erreur("planète : lancement", ex); }
                    if (enfant != null)
                    {
                        using (enfant)
                        using (var fin = new AttenteProcessus(enfant))
                        {
                            int qui = WaitHandle.WaitAny(new WaitHandle[] { stop, fin });
                            if (qui == 0)
                            {
                                if (!enfant.WaitForExit(6000)) try { enfant.Kill(); } catch { }
                                return 0;
                            }
                            enfant.WaitForExit();
                            int code = enfant.ExitCode;
                            if (code == 0) return 0;   // fin de session ou arrêt normal
                            JournalDemarrage.Noter("Planète : arrêt inattendu (code " + code + "), relance.");
                        }
                    }
                    var t = DateTime.Now; plantages.Add(t); plantages.RemoveAll(d => (t - d).TotalMinutes > 15);
                    if (plantages.Count > 6) { JournalDemarrage.Noter("Planète : trop d'arrêts en 15 minutes, elle reste éteinte jusqu'au prochain lancement de Velox."); return 1; }
                    if (stop.WaitOne(TimeSpan.FromSeconds(3 * plantages.Count))) return 0;
                }
            }
        }

        private sealed class AttenteProcessus : WaitHandle
        {
            public AttenteProcessus(Process p) { SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(p.Handle, false); }
        }

        /// <summary>Demande à la planète en cours de s'arrêter (réglages de Velox).</summary>
        public static void DemanderArret()
        {
            try { using (var e = EventWaitHandle.OpenExisting(NomArret)) e.Set(); } catch { }
        }

        public static bool EnMarche()
        {
            try { using (var m = Mutex.OpenExisting(NomMutex)) return true; } catch { return false; }
        }

        internal static void Lancer(IClassicDesktopStyleApplicationLifetime bureau)
        {
            vie = bureau;
            var reg = ReglagesPlanete.Lire(); Bureau.TousLesEcrans = reg.TousEcrans;
            rythme = new RythmePlanete(reg.FpsProfil, Environment.ProcessorCount, reg.Profil == "auto", BilanRythme.Lire()?.Allege ?? false);
            DonneesPlanete.Allege = rythme.Allege; fps = rythme.Cadence(false, false);
            donnees.Demarrer();
            Creer();
            // arrêt demandé depuis Velox
            var evt = new EventWaitHandle(false, EventResetMode.AutoReset, NomArret);
            ThreadPool.RegisterWaitForSingleObject(evt, (o, t) => Dispatcher.UIThread.Post(Quitter), null, -1, true);
            // horloge : données à jour, pause si le bureau est caché, raccrochage si l'Explorateur a redémarré, Témoin
            int tics = 0;
            // frein : le coût réel (processeur, carte graphique) toutes les 6 s, et la cadence qui tient dans le budget
            var verrouGpu = new object(); double cpuAvant = TempsProcesseur.Ms; var tAvant = DateTime.Now; int imagesAvant = 0, mesuresFrein = 0; bool mesurePropre = false;
            double gpuIps = 0; int gpuEnCours = 0; int imagesGpu = 0; var tGpu = DateTime.MinValue; double gpuLu = -1;
            garde = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (s, e) =>
            {
                tics++;
                if (fenetre == null) return;
                lock (fenetre.Vue.Scene) fenetre.Vue.Scene.Etat = donnees.Etat;
                bool cache = Bureau.BureauCache();
                bool batterie = Bureau.SurBatterie();
                // Jeux : quand un jeu est ouvert ou que le bureau est caché, la planète ne dessine plus rien, retire son
                // suivi de la souris (aucun délai ajouté aux clics du jeu) et espace ses mesures. Elle reprend tout de
                // suite quand le bureau revient : personne ne la voyait.
                bool jeu = cache || DonneesPlanete.JeuOuvert;
                // d'autres fenêtres couvrent tout son écran (deux fenêtres côte à côte, ou souris sur le deuxième écran) : plus
                // d'images non plus, mais les mesures et le Témoin continuent
                bool cachee = !jeu && VuePlaneteLibre.Couverte();
                if (cachee != invisible) JournalDemarrage.Noter(cachee ? "Planète : couverte par des fenêtres, elle ne dessine plus." : "Planète : de nouveau visible.");
                if (jeu != enPause || batterie != bas || cachee != invisible)
                {
                    if ((jeu || cachee) != (enPause || invisible)) { if (jeu || cachee) RetirerCrochet(); else InstallerCrochet(); }
                    invisible = cachee;
                    mesurePropre = false;
                    if (jeu != enPause) { JournalDemarrage.Noter(jeu ? "Planète : jeu ou plein écran, elle se fait discrète." : "Planète : bureau de retour."); }
                    enPause = jeu; bas = batterie; DonneesPlanete.Discret = jeu; RegleRythme();
                }
                // cachée longtemps : une image par minute (le ciel des autres écrans suit l'heure)
                if (invisible && tics % 30 == 0 && accrochee && !masquee) fenetre.Vue.InvalidateVisual();
                if (fenetre.Hwnd != IntPtr.Zero)
                {
                    bool perdue = accrochee && (calque == null || !Bureau.IsWindow(calque.Parent) || Bureau.Parent(fenetre.Hwnd) != calque.Parent);
                    // résolution ou échelle d'affichage changée (autre écran, réglage de Windows) : la planète suit
                    bool taille = accrochee && (Bureau.GetSystemMetrics(78) != largeurEcran || Bureau.GetSystemMetrics(79) != hauteurEcran || Bureau.GetSystemMetrics(0) != largeurPrincipal || Math.Abs(fenetre.RenderScaling - echelleEcran) > .001);
                    // « Masquer pendant 1 heure » (clic droit sur la pastille)
                    bool masque; lock (fenetre.Vue.Scene) masque = DateTime.Now < fenetre.Vue.Scene.MasqueJusque;
                    if (masque != masquee && accrochee) { masquee = masque; mesurePropre = false; Bureau.ShowWindow(fenetre.Hwnd, masque ? 0 : 8); RegleRythme(); JournalDemarrage.Noter(masque ? "Planète masquée pour une heure." : "Planète de retour."); }
                    if (perdue) JournalDemarrage.Noter("Planète : bureau recréé (Explorateur redémarré ?), raccrochage.");
                    if (taille) JournalDemarrage.Noter("Planète : résolution ou échelle changée, nouvelle mise en place.");
                    if (perdue || taille || (!accrochee && DateTime.Now >= prochainEssai)) Raccrocher();
                }
                if (tics % 3 == 0 && !enPause && !invisible && !masquee)
                {
                    double cpu = TempsProcesseur.Ms; var t = DateTime.Now; int images = fenetre.Vue.Images;
                    double secondes = Math.Max(1, (t - tAvant).TotalSeconds), ips = (images - imagesAvant) / secondes;
                    double pct = (cpu - cpuAvant) / 1000 / secondes / Environment.ProcessorCount * 100;
                    cpuAvant = cpu; tAvant = t; imagesAvant = images;
                    // une mesure compte si la planète a dessiné du début à la fin, sans comptage de fichiers à côté, et après le démarrage
                    bool compte = mesurePropre && !DonneesPlanete.Occupe && accrochee && ++mesuresFrein > 1;
                    mesurePropre = !DonneesPlanete.Occupe;
                    if (compte)
                    {
                        ConsoMesuree = pct;
                        double gpu; lock (verrouGpu) { gpu = gpuLu < 0 || gpuIps < 1 ? -1 : gpuLu * ips / gpuIps; }   // ramené à la cadence du moment
                        if (rythme.Mesurer(pct, gpu, ips))
                        {
                            DonneesPlanete.Allege = rythme.Allege; RegleRythme();
                            JournalDemarrage.Noter("Planète : " + pct.ToString("0.0") + " % du processeur" + (gpu >= 0 ? ", " + gpu.ToString("0") + " % de la carte graphique" : "") + ", au plus " + rythme.Plafond + " images par seconde" + (rythme.Allege ? ", dessin allégé" : "") + ".");
                            mesurePropre = false;
                        }
                        if (mesuresFrein == 2 || mesuresFrein % 10 == 0) { var bilan = new BilanRythme.Etat { Allege = rythme.Allege, Ips = (int)Math.Round(ips), Cpu = pct, Gpu = gpu }; System.Threading.Tasks.Task.Run(() => BilanRythme.Ecrire(bilan)); }
                    }
                }
                // carte graphique : lecture coûteuse pour Windows, donc hors de l'interface et toutes les 30 s (deux relevés rapprochés au départ)
                if (enPause || invisible || masquee) tGpu = DateTime.MinValue;
                else if (tics % 15 == 0 || tics == 5)
                {
                    int images = fenetre.Vue.Images; var t = DateTime.Now;
                    double ips = tGpu == DateTime.MinValue ? 0 : (images - imagesGpu) / Math.Max(1, (t - tGpu).TotalSeconds);
                    imagesGpu = images; tGpu = t;
                    if (Interlocked.Exchange(ref gpuEnCours, 1) == 0)
                        System.Threading.Tasks.Task.Run(() =>
                        {
                            try { double g = UsageGpu.DuProcessus(Environment.ProcessId); lock (verrouGpu) { if (ips >= 1) { gpuLu = g; gpuIps = ips; } } }
                            finally { Interlocked.Exchange(ref gpuEnCours, 0); }
                        });
                }
                // (une seule horloge du Témoin à la fois : la question par l'IA peut prendre plus de 20 s)
                if (tics % 10 == 0 && !enPause && Interlocked.Exchange(ref ticEnCours, 1) == 0)   // (pendant un jeu : pas d'IA locale qui prendrait la carte graphique)
                {
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        try { string q = Temoin.MoteurTemoin.Tic(); if (q != null && !enPause) PrevenirTemoin(q); }   // jamais par-dessus un jeu : la question attend
                        catch (Exception ex) { JournalDemarrage.Erreur("Témoin : horloge", ex); }
                        finally { Interlocked.Exchange(ref ticEnCours, 0); }
                    });
                }
            });
            garde.Start();
            image = new BattementImages(() =>
            {
                if (accrochee && !masquee) fenetre?.Vue.InvalidateVisual();
                SuivreSouris();   // plus touchée : retour à la cadence de repos
            });   // rien n'est dessiné tant qu'elle est cachée
            image.Demarrer(fps);
            InstallerCrochet();
            if (AppPlanete.FichierEssai != null) Essai();
        }

        private static void RegleRythme()
        {
            if (image == null) return;
            fps = rythme.Cadence(touchee, bas);
            if (masquee || enPause || invisible) { image.Arreter(); return; }   // personne ne la voit : aucune image dessinée
            image.Demarrer(fps);
        }

        /// <summary>60 images par seconde dès que la souris touche la planète, 30 au plus ensuite.</summary>
        private static void SuivreSouris()
        {
            var f = fenetre; if (f == null) return;
            bool t; lock (f.Vue.Scene) t = f.Vue.Scene.Touche;
            if (t != touchee) { touchee = t; RegleRythme(); }
        }

        private static void Creer()
        {
            fenetre = new FenetrePlanete();
            fenetre.Vue.Scene.Actions = new ActionsBureau();
            fenetre.Vue.Scene.Etat = donnees.Etat;
            fenetre.Opened += (s, e) =>
            {
                fenetre.Hwnd = fenetre.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                delaiEssai = 2;
                Raccrocher();
            };
            fenetre.Closed += (s, e) =>
            {
                accrochee = false; hwndCrochet = IntPtr.Zero;
                if (arret) return;
                // fenêtre détruite avec le bureau (Explorateur redémarré) : nouvelle fenêtre dans 3 secondes
                fenetre = null;
                DispatcherTimer.RunOnce(() => { if (!arret) Creer(); }, TimeSpan.FromSeconds(3));
            };
            fenetre.Show();
        }

        /// <summary>Glisse la fenêtre derrière les icônes. En cas d'échec, elle reste CACHÉE (jamais par-dessus le bureau)
        /// et un nouvel essai est fait par l'horloge, de plus en plus espacé (2, 4, 8… 60 s) : rien ne bloque l'interface.</summary>
        private static void Raccrocher()
        {
            if (fenetre == null || fenetre.Hwnd == IntPtr.Zero) return;
            bool ok = false;
            try { calque = Bureau.Trouver(); ok = Bureau.Accrocher(fenetre.Hwnd, calque, out detailAccroche); }
            catch (Exception ex) { detailAccroche = ex.Message; }
            accrochee = ok;
            largeurEcran = Bureau.GetSystemMetrics(78); hauteurEcran = Bureau.GetSystemMetrics(79); largeurPrincipal = Bureau.GetSystemMetrics(0); echelleEcran = fenetre.RenderScaling;
            lock (fenetre.Vue.Scene)
            {
                var sc = fenetre.Vue.Scene; float e = (float)echelleEcran; sc.Echelle = e;
                // l'écran principal dans la fenêtre (qui commence au coin du bureau virtuel)
                float vx = Bureau.GetSystemMetrics(76), vy = Bureau.GetSystemMetrics(77);
                sc.Zone = Bureau.TousLesEcrans && (largeurEcran > largeurPrincipal || hauteurEcran > Bureau.GetSystemMetrics(1))
                    ? new SkiaSharp.SKRect(-vx / e, -vy / e, (-vx + largeurPrincipal) / e, (-vy + Bureau.GetSystemMetrics(1)) / e) : SkiaSharp.SKRect.Empty;
                sc.Replacer();
            }
            if (ok)
            {
                hwndCrochet = fenetre.Hwnd; delaiEssai = 2;
                JournalDemarrage.Noter("Planète accrochée : " + detailAccroche);
                RegleRythme();   // un autre écran n'a pas forcément la même fréquence (60, 144 Hz…)
                return;
            }
            hwndCrochet = IntPtr.Zero;
            Bureau.ShowWindow(fenetre.Hwnd, 0);   // SW_HIDE
            prochainEssai = DateTime.Now.AddSeconds(delaiEssai);
            JournalDemarrage.Noter("Planète : accrochage impossible (" + detailAccroche + "), nouvel essai dans " + delaiEssai + " s.");
            delaiEssai = Math.Min(60, delaiEssai * 2);
        }

        /// <summary>Crochet de souris bas niveau sur un fil à part, avec sa propre boucle de messages : Windows l'appelle à
        /// chaque mouvement de souris de tout le PC, il doit répondre tout de suite même si la planète dessine. Il ne fait
        /// que lire la position et transmettre à l'interface ; rien n'est jamais bloqué.</summary>
        /// <summary>Le Témoin a une question ou un rappel : une notification Windows (discrète, respecte « Ne pas déranger »),
        /// et un clic dessus ouvre le Témoin. Velox ne s'ouvre plus tout seul par-dessus ce que tu fais.</summary>
        private static void PrevenirTemoin(string raison)
        {
            string titre = Langue.T("Le Témoin"), texte;
            if (raison == "rappel")
            {
                string r = null; try { r = Temoin.MoteurTemoin.Alertes.LastOrDefault(); } catch { }
                texte = r != null ? Langue.T("Rappel : ") + r : Langue.T("Tu m'as demandé de te rappeler quelque chose.");
            }
            else if (raison == "confrontation") texte = Langue.T("J'ai retrouvé quelque chose que tu m'as dit. Clique pour le relire.");
            else texte = Langue.T("Ta question du soir t'attend. Clique pour répondre.");
            new System.Threading.Thread(() => Notification.Afficher(titre, texte, "--ouvrir temoin")) { IsBackground = true, Name = "Témoin : notification" }.Start();
            JournalDemarrage.Noter("Témoin : notification (" + raison + ")");
        }

        /// <summary>Retire le suivi de la souris (le fil de la souris s'arrête).</summary>
        private static void RetirerCrochet()
        {
            uint f = filCrochet; filCrochet = 0; bouton = false;   // (bouton tenu au lancement d'un jeu : il restait « appuyé »)
            try { if (f != 0) Bureau.PostThreadMessage(f, 0x12, IntPtr.Zero, IntPtr.Zero); } catch { }   // WM_QUIT : le fil retire son crochet
        }

        private static void InstallerCrochet()
        {
            if (filCrochet != 0) return;   // déjà là
            procCrochet = (code, w, l) =>
            {
                try
                {
                    IntPtr hwnd = hwndCrochet;
                    if (code >= 0 && hwnd != IntPtr.Zero && !enPause && !invisible && !masquee)
                    {
                        int msg = w.ToInt32();
                        // clic droit sur la pastille : le menu de la planète (le clic n'atteint pas le menu du bureau)
                        if (msg == 0x204 || msg == 0x205)
                        {
                            var info = Marshal.PtrToStructure<Bureau.MSLLHOOKSTRUCT>(l);
                            var f = fenetre;
                            if (f != null && Bureau.SurLeBureau(info.pt, hwnd))
                            {
                                var p = info.pt; Bureau.ScreenToClient(hwnd, ref p);
                                float s = f.Vue.Scene.Echelle, x = p.X / s, y = p.Y / s;
                                if (f.Vue.Scene.SurPastille(x, y))
                                {
                                    if (msg == 0x205) Dispatcher.UIThread.Post(() => { var g = fenetre; if (g != null) lock (g.Vue.Scene) g.Vue.Scene.MenuPastille(); });
                                    return new IntPtr(1);
                                }
                            }
                        }
                        if (msg == Bureau.WM_MOUSEMOVE && !bouton)
                        {
                            long maintenant = Environment.TickCount64;
                            if (maintenant - dernierSurvol >= 33)
                            {
                                dernierSurvol = maintenant;
                                var info = Marshal.PtrToStructure<Bureau.MSLLHOOKSTRUCT>(l);
                                bool dessus = Bureau.SurLeBureau(info.pt, hwnd);
                                if (dessus || survolait)
                                {
                                    survolait = dessus;
                                    var p = info.pt; Bureau.ScreenToClient(hwnd, ref p);
                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        var f = fenetre; if (f == null) return;
                                        lock (f.Vue.Scene) { float s = f.Vue.Scene.Echelle; if (dessus) f.Vue.Scene.Survoler(p.X / s, p.Y / s); else f.Vue.Scene.Survoler(float.NaN, float.NaN); }
                                        SuivreSouris();
                                    }, DispatcherPriority.Input);   // (« Background » n'était jamais servi entre deux images : la planète ne voyait pas la souris)
                                }
                            }
                        }
                        else if (msg == Bureau.WM_LBUTTONDOWN || msg == Bureau.WM_LBUTTONUP || (msg == Bureau.WM_MOUSEMOVE && bouton))
                        {
                            var info = Marshal.PtrToStructure<Bureau.MSLLHOOKSTRUCT>(l);
                            bool transmettre = true;
                            if (msg == Bureau.WM_LBUTTONDOWN) { if (Bureau.SurLeBureau(info.pt, hwnd)) bouton = true; else transmettre = false; }
                            else if (msg == Bureau.WM_LBUTTONUP) { transmettre = bouton; bouton = false; }
                            if (transmettre)
                            {
                                var p = info.pt; Bureau.ScreenToClient(hwnd, ref p);
                                Dispatcher.UIThread.Post(() =>
                                {
                                    var f = fenetre; if (f == null) return;
                                    lock (f.Vue.Scene)
                                    {
                                        float s = f.Vue.Scene.Echelle, x = p.X / s, y = p.Y / s;
                                        if (msg == Bureau.WM_LBUTTONDOWN) f.Vue.Scene.Appui(x, y);
                                        else if (msg == Bureau.WM_MOUSEMOVE) f.Vue.Scene.Deplacer(x, y);
                                        else f.Vue.Scene.Relacher(x, y);
                                    }
                                    SuivreSouris();
                                });
                            }
                        }
                    }
                }
                catch { }
                return Bureau.CallNextHookEx(crochet, code, w, l);
            };
            var pret = new ManualResetEventSlim(false);
            new Thread(() =>
            {
                filCrochet = Bureau.GetCurrentThreadId();
                crochet = Bureau.SetWindowsHookEx(Bureau.WH_MOUSE_LL, procCrochet, Bureau.GetModuleHandle(null), 0);
                if (crochet == IntPtr.Zero) JournalDemarrage.Noter("Planète : souris non suivie (crochet refusé : " + Marshal.GetLastWin32Error() + ")");
                pret.Set();
                if (crochet == IntPtr.Zero) { filCrochet = 0; return; }   // (refusé : retenté au prochain retour sur le bureau)
                while (Bureau.GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { }   // WM_QUIT (envoyé par Quitter) : fin
                Bureau.UnhookWindowsHookEx(crochet); crochet = IntPtr.Zero;
            }) { IsBackground = true, Name = "Planète : souris" }.Start();
            pret.Wait(3000);
        }
        private static bool bouton, survolait; private static long dernierSurvol;

        private static void Quitter()
        {
            arret = true;
            RetirerCrochet();
            image?.Arreter(); garde?.Stop(); donnees.Arreter();
            try { fenetre?.Close(); } catch { }
            Bureau.RafraichirFond();
            vie?.Shutdown(0);
        }

        // ------------------------------------------------------------------ essai sur un vrai Windows (fabrication)
        private static void Essai()
        {
            // les autres fenêtres sont réduites pour voir le bureau (comme le bouton « Afficher le bureau »)
            try { var t = Type.GetTypeFromProgID("Shell.Application"); var shell = Activator.CreateInstance(t); t.InvokeMember("MinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); } catch { }
            var debut = DateTime.Now;
            double cpu0 = TempsProcesseur.Ms, cpu0w = TempsProcesseur.MsWindows;
            DispatcherTimer.RunOnce(() =>
            {
                var rapport = new StringBuilder();
                try
                {
                    var proc = Process.GetCurrentProcess(); proc.Refresh();
                    double secondes = (DateTime.Now - debut).TotalSeconds;
                    double cpu = (TempsProcesseur.Ms - cpu0) / 1000 / secondes / Environment.ProcessorCount * 100, cpuw = (TempsProcesseur.MsWindows - cpu0w) / 1000 / secondes / Environment.ProcessorCount * 100;
                    int images = fenetre?.Vue.Images ?? 0;
                    rapport.AppendLine("accrochage : " + detailAccroche + " ; parent " + (calque != null ? Bureau.Classe(calque.Parent) : "-") + " ; parent réel " + (fenetre != null ? Bureau.Classe(Bureau.Parent(fenetre.Hwnd)) : "-") + " ; composition " + Composition);
                    rapport.AppendLine("images : " + images + " en " + secondes.ToString("0.0") + " s (" + (images / secondes).ToString("0.0") + " par seconde) ; pause : " + enPause + " (" + Bureau.EtatPremierPlan() + ") ; batterie : " + bas);
                    rapport.AppendLine("processeur utilisé : " + cpu.ToString("0.00") + " % en moyenne (démarrage et premier comptage des fichiers compris ; compte de Windows : " + cpuw.ToString("0.00") + " %) ; dernière mesure du régulateur : " + ConsoMesuree.ToString("0.00") + " % ; images par seconde visées : " + fps + " ; mémoire : " + (proc.WorkingSet64 / 1048576) + " Mo (privée " + (proc.PrivateMemorySize64 / 1048576) + " Mo, tas .NET " + (GC.GetGCMemoryInfo().HeapSizeBytes / 1048576) + " Mo) ; souris suivie : " + (crochet != IntPtr.Zero));
                    var e = donnees.Etat;
                    rapport.AppendLine("temps : dessin " + VuePlanete.TempsDessin.Elapsed.TotalMilliseconds.ToString("0") + " ms (" + (VuePlanete.TempsDessin.Elapsed.TotalMilliseconds / Math.Max(1, images)).ToString("0.0") + " ms par image), mesures " + DonneesPlanete.TempsMesures.Elapsed.TotalMilliseconds.ToString("0") + " ms, comptage des temporaires " + DonneesPlanete.TempsComptage.Elapsed.TotalMilliseconds.ToString("0") + " ms");
                    rapport.AppendLine("mesures : processeur " + e.Cpu + " %, mémoire " + e.Ram + " %, disque " + e.Lecteur + " " + e.Disque + " %, temporaires " + e.TempGo + " Go, " + e.Programmes.Count + " programmes (" + string.Join(", ", e.Programmes.ConvertAll(p => p.Nom)) + "), santé " + e.Sante);
                    string dossier = Path.GetDirectoryName(AppPlanete.FichierEssai);
                    var avec = Capturer(Path.Combine(dossier, "planete-bureau.png"));
                    // preuve d'affichage : la même capture, planète cachée, doit être différente au centre de l'écran
                    Bureau.ShowWindow(fenetre.Hwnd, 0);
                    Thread.Sleep(700);
                    var sans = Capturer(Path.Combine(dossier, "planete-bureau-cachee.png"));
                    Bureau.ShowWindow(fenetre.Hwnd, 8);   // SW_SHOWNA
                    double ecart = Ecart(avec, sans);
                    rapport.AppendLine("affichée sur le bureau : " + (ecart > 8 ? "OUI" : "NON") + " (écart moyen au centre : " + ecart.ToString("0.0") + ")");
                    avec?.Dispose(); sans?.Dispose();
                    // un clic sur la première créature (comme un vrai clic transmis par le crochet) : la bulle doit s'ouvrir
                    lock (fenetre.Vue.Scene) fenetre.Vue.Scene.BulleExemple();
                    DispatcherTimer.RunOnce(async () =>
                    {
                        Capturer(Path.Combine(dossier, "planete-bureau-bulle.png"))?.Dispose();
                        // deux fenêtres côte à côte cachent tout l'écran : plus aucune image, puis reprise à leur fermeture
                        var zone = new Bureau.RECT(); Bureau.SystemParametersInfo(0x30, 0, ref zone, 0);
                        var cotes = new System.Collections.Generic.List<Window>(); double ech = fenetre.RenderScaling; int moitie = (zone.Right - zone.Left) / 2;
                        for (int i = 0; i < 2; i++)
                        {
                            var w = new Window { Title = "Essai " + i, Background = Brushes.Gray, ShowActivated = true, Width = moitie / ech + 16, Height = (zone.Bottom - zone.Top) / ech, Position = new PixelPoint(zone.Left + i * moitie - 8, zone.Top) };
                            cotes.Add(w); w.Show();
                        }
                        await System.Threading.Tasks.Task.Delay(3500);
                        int i1 = fenetre.Vue.Images; bool vue = invisible; await System.Threading.Tasks.Task.Delay(3000); int i2 = fenetre.Vue.Images;
                        foreach (var w in cotes) w.Close();
                        await System.Threading.Tasks.Task.Delay(3000);
                        int i3 = fenetre.Vue.Images; await System.Threading.Tasks.Task.Delay(1000); int i4 = fenetre.Vue.Images;
                        bool sansImages = vue && i2 - i1 <= 1, reprise = i4 > i3;
                        rapport.AppendLine("sous deux fenêtres côte à côte : " + (i2 - i1) + " image(s) en 3 s (cachée : " + vue + ") ; fermées : " + (i4 - i3) + " image(s) en 1 s");
                        // la souris touche la planète : 60 images par seconde visées (si le PC suit)
                        double cpu1 = TempsProcesseur.Ms, cpu1w = TempsProcesseur.MsWindows; long t1 = Stopwatch.GetTimestamp();
                        string repos = await Mesurer(3000);
                        double diviseur = Stopwatch.GetElapsedTime(t1).TotalMilliseconds * Environment.ProcessorCount / 100;
                        rapport.AppendLine("au repos : " + repos + ", " + ((TempsProcesseur.Ms - cpu1) / diviseur).ToString("0.0") + " % du processeur (compte de Windows : " + ((TempsProcesseur.MsWindows - cpu1w) / diviseur).ToString("0.0") + " %)");
                        lock (fenetre.Vue.Scene) fenetre.Vue.Scene.Appui(-5000, -5000); SuivreSouris();
                        rapport.AppendLine("cadence : " + rythme.Cadence(false, false) + " au repos, " + fps + " touchée, plafond " + rythme.Plafond + ", dessin allégé : " + rythme.Allege + ", carte graphique : " + rythme.Gpu.ToString("0.0") + " %");
                        rapport.AppendLine("touchée : " + await Mesurer(1000));
                        // l'horloge des images seule, sans dessin : ce que donnerait un PC dont la carte graphique suit
                        rapport.AppendLine("horloge : " + (image.Precis ? "précise" : "ordinaire") + ", écran " + BattementImages.FrequenceEcran().ToString("0.0") + " Hz ; " + string.Join(" ; ", await Horloge(15), await Horloge(30), await Horloge(60)));
                        bool ok = sansImages && reprise && images > 20 && calque != null && Bureau.Parent(fenetre.Hwnd) == calque.Parent && ecart > 8;
                        rapport.AppendLine(ok ? "RÉSULTAT : OK" : "RÉSULTAT : ÉCHEC");
                        try { File.WriteAllText(AppPlanete.FichierEssai, rapport.ToString()); } catch { }
                        arret = true; Bureau.RafraichirFond(); vie?.Shutdown(ok ? 0 : 1);
                    }, TimeSpan.FromSeconds(1.5));
                }
                catch (Exception ex) { rapport.AppendLine("ERREUR : " + ex); try { File.WriteAllText(AppPlanete.FichierEssai, rapport.ToString()); } catch { } vie?.Shutdown(1); }
            }, TimeSpan.FromSeconds(25));
        }

        private static async System.Threading.Tasks.Task<string> Mesurer(int ms)
        {
            var l = new System.Collections.Generic.List<double>(); VuePlanete.Moments = l;
            await System.Threading.Tasks.Task.Delay(ms); VuePlanete.Moments = null;
            lock (l) return Regularite(l);
        }
        private static async System.Threading.Tasks.Task<string> Horloge(int parSeconde)
        {
            var l = new System.Collections.Generic.List<double>(); var c = Stopwatch.StartNew();
            var b = new BattementImages(() => l.Add(c.Elapsed.TotalMilliseconds));
            image.Arreter(); b.Demarrer(parSeconde); await System.Threading.Tasks.Task.Delay(2000); b.Arreter();
            return parSeconde + " voulues, " + Regularite(l);
        }
        internal static string Regularite(System.Collections.Generic.List<double> moments)
        {
            var e = new System.Collections.Generic.List<double>();
            for (int i = 1; i < moments.Count; i++) e.Add(moments[i] - moments[i - 1]);
            if (e.Count < 2) return moments.Count + " image(s)";
            double duree = moments[moments.Count - 1] - moments[0]; e.Sort();
            return (e.Count * 1000 / duree).ToString("0.0") + " images par seconde, une toutes les " + e[e.Count / 2].ToString("0.0") + " ms (les 5 % plus lentes : " + e[(int)(e.Count * .95)].ToString("0.0") + " ms)";
        }

        private static System.Drawing.Bitmap Capturer(string fichier)
        {
            try
            {
                int w = Bureau.GetSystemMetrics(0), h = Bureau.GetSystemMetrics(1);
                var bmp = new System.Drawing.Bitmap(w, h);
                using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(w, h));
                bmp.Save(fichier, System.Drawing.Imaging.ImageFormat.Png);
                return bmp;
            }
            catch (Exception ex) { try { File.WriteAllText(fichier + ".erreur.txt", ex.ToString()); } catch { } return null; }
        }

        /// <summary>Écart moyen (0-255) entre deux captures, sur le carré central de l'écran (là où est la planète).</summary>
        private static double Ecart(System.Drawing.Bitmap a, System.Drawing.Bitmap b)
        {
            if (a == null || b == null) return 0;
            double somme = 0; int n = 0;
            int x0 = a.Width / 2 - a.Height / 4, y0 = a.Height / 4, cote = a.Height / 2;
            for (int y = y0; y < y0 + cote; y += 6)
                for (int x = x0; x < x0 + cote; x += 6)
                {
                    var p = a.GetPixel(x, y); var q = b.GetPixel(x, y);
                    somme += (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B)) / 3.0; n++;
                }
            return n == 0 ? 0 : somme / n;
        }
    }

    // ------------------------------------------------------------------ réglages et démarrage avec Windows
    internal sealed class ReglagesPlanete
    {
        public bool Active = true; public int Fps = 60;   // allumée par défaut ; fluide (le régulateur descend tout seul si besoin)
        public string Ville = ""; public double Latitude, Longitude;   // vraie météo (facultatif)
        public string Theme = "classique";   // désert, glace, océan, volcan : Premium
        // onglet Fond d'écran
        public string Position = "centre", Taille = "moyenne";   // gauche / centre / droite ; petite / moyenne / grande
        public string Profil = "auto";   // auto (30 i/s au repos, 60 sous la souris, s'allège seule), econome (30), modeste (15, dessin allégé)
        public bool Fetes = true, TousEcrans = true, NomsToujours;
        /// <summary>Images par seconde maximum selon le profil.</summary>
        public int FpsProfil { get { return Profil == "modeste" ? 15 : Profil == "econome" ? 30 : 60; } }
        private static ReglagesPlanete cacheLu; private static DateTime cacheLe = DateTime.MinValue;
        /// <summary>Lecture rapide (relue toutes les 5 s : un réglage changé dans Velox se voit tout de suite sur le bureau).</summary>
        public static ReglagesPlanete LireCache()
        {
            if (cacheLu == null || (DateTime.Now - cacheLe).TotalSeconds > 5)
            {
                var r = Lire(out bool ok);
                if (ok || cacheLu == null) cacheLu = r;   // fichier illisible un instant : on garde les derniers réglages lus
                cacheLe = DateTime.Now;
            }
            return cacheLu;
        }
        private static string Fichier { get { return Path.Combine(Chemins.Local, "planete-reglages.json"); } }
        private const string CleRun = @"Software\Microsoft\Windows\CurrentVersion\Run", NomRun = "Velox Planete";

        public static ReglagesPlanete Lire() { return Lire(out _); }
        private static ReglagesPlanete Lire(out bool ok)
        {
            var r = new ReglagesPlanete(); ok = !File.Exists(Fichier);
            try
            {
                if (Json.LireFichier(Fichier) is System.Collections.Generic.Dictionary<string, object> d)
                {
                    ok = true;
                    r.Active = Json.Bool(d, "active", true);
                    // (réglages d'avant la version 2 : 30 était la valeur par défaut, pas un choix → passage au mode fluide)
                    r.Fps = Json.Long(d, "v") < 2 ? 60 : (int)Math.Max(10, Math.Min(60, Json.Long(d, "fps", 60)));
                    r.Ville = Json.Texte(d, "ville"); r.Latitude = Json.Double(d, "lat"); r.Longitude = Json.Double(d, "lon"); r.Theme = Json.Texte(d, "theme", "classique");
                    r.Position = Json.Texte(d, "position", "centre"); r.Taille = Json.Texte(d, "taille", "moyenne");
                    r.Profil = Json.Texte(d, "profil", r.Fps <= 30 ? "econome" : "auto");
                    r.Fetes = Json.Bool(d, "fetes", true); r.TousEcrans = Json.Bool(d, "tousEcrans", true); r.NomsToujours = Json.Bool(d, "nomsToujours");
                }
            }
            catch { }
            return r;
        }

        public void Ecrire()
        {
            try
            {
                // écrit à côté puis remplace d'un coup : la planète ne lit jamais un fichier à moitié écrit
                FichierPartage.Remplacer(Fichier, Json.Ecrire(new System.Collections.Generic.Dictionary<string, object> { { "v", 2 }, { "active", Active }, { "fps", Fps }, { "ville", Ville ?? "" }, { "lat", Latitude }, { "lon", Longitude }, { "theme", Theme ?? "classique" },
                    { "position", Position ?? "centre" }, { "taille", Taille ?? "moyenne" }, { "profil", Profil ?? "auto" }, { "fetes", Fetes }, { "tousEcrans", TousEcrans }, { "nomsToujours", NomsToujours } }));
                cacheLu = null;
            }
            catch { }
        }

        /// <summary>Allume ou éteint la planète, maintenant et aux prochaines ouvertures de session.</summary>
        public static void Activer(bool oui)
        {
            var r = Lire(); r.Active = oui; r.Ecrire();
            if (!Natif.EstWindows) return;
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(CleRun))
                {
                    if (oui) k.SetValue(NomRun, "\"" + Chemins.Exe + "\" --planete");
                    else k.DeleteValue(NomRun, false);
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("planète : démarrage avec Windows", ex); }
            if (oui) { if (!HotePlanete.EnMarche()) try { Process.Start(new ProcessStartInfo(Chemins.Exe, "--planete") { UseShellExecute = false })?.Dispose(); } catch { } }
            else HotePlanete.DemanderArret();
        }
    }
}
