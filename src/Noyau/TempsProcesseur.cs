// Velox - temps de processeur vraiment pris par Velox (30/12/2026).
// Windows compte d'habitude le temps d'un programme par pas entiers de 15,6 ms, au moment du battement de son horloge. Une animation
// réveillée par ce même battement est donc mal comptée : sur un vrai Windows sans carte graphique, la planète paraissait prendre 14 %
// du processeur (et même 0,5 %) quand elle en prenait 40, et son frein se réglait sur ces chiffres. Ici, les cycles que le noyau
// relève à chaque changement de tâche : le même coût est trouvé sur les trois Windows essayés.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NettoyagePC
{
    internal static class TempsProcesseur
    {
        [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(IntPtr processus, out ulong cycles);
        [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr fil, out ulong cycles);

        private static readonly double cyclesParMs = Etalonner();

        /// <summary>Temps de processeur pris par ce programme depuis son lancement (ms, tous fils confondus).</summary>
        public static double Ms
        {
            get
            {
                ulong c;
                if (cyclesParMs > 0 && QueryProcessCycleTime(new IntPtr(-1), out c)) return c / cyclesParMs;   // -1 : ce programme
                return MsWindows;
            }
        }

        /// <summary>Le même, compté par Windows par pas de 15,6 ms (repli, et comparaison dans les essais).</summary>
        public static double MsWindows { get { return Environment.CpuUsage.TotalTime.TotalMilliseconds; } }

        /// <summary>Cycles comptés pendant une milliseconde de travail : la meilleure de cinq mesures très courtes (un fil interrompu
        /// en compte moins). 0 : mesure impossible, le compte de Windows sert.</summary>
        private static double Etalonner()
        {
            if (!OperatingSystem.IsWindows()) return 0;
            try
            {
                double mieux = 0; long duree = Stopwatch.Frequency / 2500;   // 0,4 ms
                for (int i = 0; i < 5; i++)
                {
                    ulong c0, c1; long t0 = Stopwatch.GetTimestamp(), t;
                    if (!QueryThreadCycleTime(new IntPtr(-2), out c0)) return 0;   // -2 : ce fil
                    while ((t = Stopwatch.GetTimestamp()) - t0 < duree) { }
                    if (!QueryThreadCycleTime(new IntPtr(-2), out c1)) return 0;
                    mieux = Math.Max(mieux, (c1 - c0) / ((t - t0) * 1000.0 / Stopwatch.Frequency));
                }
                return mieux > 1000 ? mieux : 0;   // moins d'un million de cycles par seconde : compteur inutilisable
            }
            catch { return 0; }
        }
    }
}
