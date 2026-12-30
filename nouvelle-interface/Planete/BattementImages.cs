// Velox 6.0 - le battement des images de la planète. Une minuterie ordinaire de Windows n'avance que par pas de 15,6 ms :
// réglée sur 30 images par seconde elle en donnait 21, irrégulières, et 32 au lieu de 60 sous la souris. Ici, une horloge
// précise de Windows (10 version 1803 et plus) sur un petit fil à part, à un nombre entier d'images de l'écran : le
// mouvement est régulier sur un écran 60, 75, 120, 144 ou 240 Hz. Sans elle (Windows plus ancien), minuterie ordinaire.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed class BattementImages
    {
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateWaitableTimerExW(IntPtr securite, IntPtr nom, uint options, uint acces);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetWaitableTimer(IntPtr h, ref long quand, int periode, IntPtr rappel, IntPtr arg, bool reveil);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nom;
            public ushort Version, VersionPilote, Taille, Extra; public uint Champs;
            public int X, Y, Orientation, SortieFixe; public short Couleur, Duplex, YRes, TT, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Formulaire;
            public ushort Pixels; public uint Bits, Largeur, Hauteur, Drapeaux, Frequence, M1, M2, M3, M4, R1, R2, P1, P2;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string ecran, int mode, ref DEVMODE d);

        private readonly Action image;
        private readonly DispatcherTimer repli;
        private readonly AutoResetEvent change = new AutoResetEvent(false);
        private readonly WaitHandle horloge;
        private long periode;                 // en dixièmes de microseconde (unité de Windows) ; 0 : arrêté
        private int attendue;                 // une image est déjà demandée : jamais deux en file (PC occupé)
        private int voulues = 30;

        public BattementImages(Action image)
        {
            this.image = image;
            if (OperatingSystem.IsWindows())
            {
                IntPtr h = IntPtr.Zero;
                try { h = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 2, 0x1F0003); } catch { }   // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION
                if (h != IntPtr.Zero)
                {
                    horloge = new Attente(h);
                    new Thread(Battre) { IsBackground = true, Name = "Planète : images", Priority = ThreadPriority.AboveNormal }.Start();
                    return;
                }
            }
            repli = new DispatcherTimer(DispatcherPriority.Render);
            repli.Tick += (s, e) => image();
        }

        private sealed class Attente : WaitHandle { public Attente(IntPtr h) { SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(h, true); } }

        public bool Precis { get { return horloge != null; } }
        public bool EnMarche { get { return repli != null ? repli.IsEnabled : Interlocked.Read(ref periode) != 0; } }

        /// <summary>Part (ou change de cadence) ; sans effet si rien ne change.</summary>
        public void Demarrer(int parSeconde)
        {
            voulues = Math.Max(1, parSeconde);
            double ms = Periode(voulues, horloge != null ? FrequenceEcran() : 0);
            if (repli != null)
            {
                var i = TimeSpan.FromMilliseconds(ms);
                if (repli.Interval != i) repli.Interval = i;
                if (!repli.IsEnabled) repli.Start();
                return;
            }
            long p = (long)(ms * 10000);
            if (Interlocked.Exchange(ref periode, p) != p) change.Set();
        }

        public void Arreter()
        {
            if (repli != null) { repli.Stop(); return; }
            if (Interlocked.Exchange(ref periode, 0) != 0) change.Set();
        }

        /// <summary>Durée d'une image (ms) : le nombre entier d'images de l'écran le plus proche de la cadence voulue. Sinon une
        /// image reste affichée deux tours d'écran et la suivante trois : le mouvement tremble.</summary>
        internal static double Periode(int parSeconde, double hz)
        {
            if (hz < 24) return 1000.0 / parSeconde;   // inconnue (0 ou 1 : « par défaut »)
            return Math.Max(1, Math.Round(hz / parSeconde, MidpointRounding.AwayFromZero)) * 1000 / hz;
        }

        /// <summary>Images par seconde de l'écran principal ; 0 si Windows ne le dit pas.</summary>
        internal static double FrequenceEcran()
        {
            try
            {
                var d = new DEVMODE(); d.Taille = (ushort)Marshal.SizeOf<DEVMODE>();
                return EnumDisplaySettingsW(null, -1, ref d) ? Vraie(d.Frequence) : 0;
            }
            catch { return 0; }
        }
        /// <summary>Windows arrondit vers le bas : 59 veut dire 59,94.</summary>
        internal static double Vraie(uint hz) { return hz == 23 || hz == 29 || hz == 59 || hz == 119 || hz == 143 || hz == 239 ? (hz + 1) / 1.001 : hz; }

        private void Battre()
        {
            var attentes = new WaitHandle[] { change, horloge };
            double unite = 10000000.0 / Stopwatch.Frequency;
            long prochaine = 0;
            while (true)
            {
                try
                {
                    long p = Interlocked.Read(ref periode);
                    if (p == 0) { change.WaitOne(); prochaine = 0; continue; }
                    long t = (long)(Stopwatch.GetTimestamp() * unite);
                    // en retard d'une image ou plus (PC occupé, veille) : on repart d'ici, sans rattrapage en rafale
                    if (prochaine == 0 || prochaine <= t) prochaine = t + p;
                    long quand = -(prochaine - t);
                    if (!SetWaitableTimer(horloge.SafeWaitHandle.DangerousGetHandle(), ref quand, 0, IntPtr.Zero, IntPtr.Zero, false)) Thread.Sleep((int)(p / 10000));
                    else if (WaitHandle.WaitAny(attentes) == 0) { prochaine = 0; continue; }
                    prochaine += p;
                    if (Interlocked.Exchange(ref attendue, 1) == 0)
                        Dispatcher.UIThread.Post(() =>
                        {
                            Interlocked.Exchange(ref attendue, 0);
                            if (EnMarche) image();
                        }, DispatcherPriority.Render);
                }
                catch (Exception ex) { JournalDemarrage.Erreur("planète : battement", ex); Thread.Sleep(1000); }
            }
        }
    }
}
