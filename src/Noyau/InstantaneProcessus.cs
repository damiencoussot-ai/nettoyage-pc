// Velox - activité des programmes en un seul appel à Windows (05/12/2026).
// La boîte noire (FPS en direct) relevait chaque seconde la catégorie « Process » des compteurs de performance de
// Windows : tous les compteurs de tous les programmes, recalculés par Windows à chaque lecture (plusieurs dizaines de ms de
// processeur, chaque seconde, pendant la partie). Ici, une seule demande au noyau (NtQuerySystemInformation, la même que
// le Gestionnaire des tâches) donne pour chaque programme son temps de processeur et ses octets lus et écrits : quelques
// dizaines de microsecondes, sans droits administrateur, antivirus et Windows Update compris.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace NettoyagePC
{
    internal static class InstantaneProcessus
    {
        /// <summary>Un programme à l'instant du relevé : temps de processeur cumulé (unités de 100 ns), octets
        /// lus + écrits + autres cumulés, mémoire vive occupée (octets).</summary>
        internal struct Ligne { public int Pid; public string Nom; public long Temps; public long Octets; public long Memoire; }

        // SYSTEM_PROCESS_INFORMATION (64 bits) : décalages des champs utiles
        internal const int OffSuivant = 0, OffTempsUtilisateur = 40, OffTempsNoyau = 48, OffNomLongueur = 56, OffNomTampon = 64,
            OffPid = 80, OffMemoire = 144, OffLus = 232, OffEcrits = 240, OffAutres = 248, TailleMin = 256;

        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(int classe, IntPtr tampon, int taille, out int requis);
        private const int SystemProcessInformation = 5, STATUS_INFO_LENGTH_MISMATCH = unchecked((int)0xC0000004);

        private static IntPtr tampon = IntPtr.Zero;
        private static int tailleTampon;
        private static readonly object verrou = new object();

        /// <summary>Relevé de tous les programmes, ou null si Windows refuse (l'appelant garde alors l'ancienne méthode).</summary>
        public static List<Ligne> Relever()
        {
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return null;
            lock (verrou)
            {
                try
                {
                    for (int essai = 0; essai < 4; essai++)
                    {
                        if (tampon == IntPtr.Zero) { tailleTampon = Math.Max(tailleTampon, 512 * 1024); tampon = Marshal.AllocHGlobal(tailleTampon); }
                        int requis;
                        int r = NtQuerySystemInformation(SystemProcessInformation, tampon, tailleTampon, out requis);
                        if (r == STATUS_INFO_LENGTH_MISMATCH)
                        {
                            Marshal.FreeHGlobal(tampon); tampon = IntPtr.Zero;
                            tailleTampon = Math.Max(requis, tailleTampon) + 64 * 1024;
                            continue;
                        }
                        if (r != 0) return null;
                        return Analyser(tampon, tailleTampon);
                    }
                }
                catch { }
                return null;
            }
        }

        /// <summary>
        /// Programmes ouverts (numéro, nom sans « .exe », mémoire). Toujours une liste : si Windows refuse le relevé unique,
        /// l'ancienne méthode sert de repli. Process.GetProcesses décrit aussi chaque fil d'exécution de chaque programme
        /// (plusieurs milliers d'objets à chaque appel) ; appelé toutes les 2 à 6 secondes par le moteur du son, la planète et
        /// le gardien, il usait le processeur et la mémoire pour ne garder que des noms.
        /// </summary>
        public static List<Ligne> Programmes()
        {
            var l = Relever();
            if (l != null) return l;
            l = new List<Ligne>();
            foreach (var p in System.Diagnostics.Process.GetProcesses())
            {
                try { l.Add(new Ligne { Pid = p.Id, Nom = p.ProcessName, Memoire = p.WorkingSet64, Temps = -1 }); }
                catch { }
                finally { p.Dispose(); }
            }
            return l;
        }

        /// <summary>Temps de processeur (100 ns) d'un programme : celui du relevé, sinon (repli) demandé à Windows ; -1 inconnu.</summary>
        public static long TempsDe(Ligne x)
        {
            if (x.Temps >= 0) return x.Temps;
            try { using (var p = System.Diagnostics.Process.GetProcessById(x.Pid)) return p.TotalProcessorTime.Ticks; } catch { return -1; }
        }

        /// <summary>Lit la liste chaînée renvoyée par Windows (vérifiée : jamais de lecture hors du tampon).</summary>
        internal static List<Ligne> Analyser(IntPtr t, int taille)
        {
            var l = new List<Ligne>();
            long pos = 0;
            for (int n = 0; n < 100000; n++)
            {
                if (pos < 0 || pos + TailleMin > taille) break;
                IntPtr e = IntPtr.Add(t, (int)pos);
                int suivant = Marshal.ReadInt32(e, OffSuivant);
                string nom = "";
                int longueur = Marshal.ReadInt16(e, OffNomLongueur) & 0xFFFF;
                IntPtr chaine = Marshal.ReadIntPtr(e, OffNomTampon);
                if (longueur > 0 && longueur <= 1024 && chaine != IntPtr.Zero) nom = Marshal.PtrToStringUni(chaine, longueur / 2);
                l.Add(new Ligne
                {
                    Pid = (int)Marshal.ReadIntPtr(e, OffPid).ToInt64(),
                    Nom = SansExe(nom),
                    Temps = Marshal.ReadInt64(e, OffTempsUtilisateur) + Marshal.ReadInt64(e, OffTempsNoyau),
                    Octets = Marshal.ReadInt64(e, OffLus) + Marshal.ReadInt64(e, OffEcrits) + Marshal.ReadInt64(e, OffAutres),
                    Memoire = Marshal.ReadInt64(e, OffMemoire),
                });
                if (suivant <= 0) break;
                pos += suivant;
            }
            return l;
        }

        /// <summary>« cod.exe » → « cod » (comme les compteurs de Windows) ; le processus inactif (sans nom) → « Idle ».</summary>
        internal static string SansExe(string nom)
        {
            if (string.IsNullOrEmpty(nom)) return "Idle";
            return nom.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? nom.Substring(0, nom.Length - 4) : nom;
        }

        /// <summary>
        /// Activité entre deux relevés séparés de « ecouleMs » : part d'un cœur (100 = un cœur plein, comme le Gestionnaire
        /// des tâches) et octets par seconde. Un programme absent du relevé précédent (il vient de démarrer) est ignoré.
        /// </summary>
        internal static List<ProgrammeActif> Comparer(List<Ligne> avant, List<Ligne> maintenant, double ecouleMs)
        {
            var l = new List<ProgrammeActif>();
            if (avant == null || maintenant == null || ecouleMs <= 0) return l;
            var a = new Dictionary<long, Ligne>();
            foreach (var x in avant) a[Cle(x)] = x;
            foreach (var x in maintenant)
            {
                Ligne p;
                if (x.Pid == 0 || !a.TryGetValue(Cle(x), out p)) continue;
                double coeur = Math.Max(0, x.Temps - p.Temps) / (ecouleMs * 10000.0) * 100.0;
                double disque = Math.Max(0, x.Octets - p.Octets) / (ecouleMs / 1000.0);
                if (coeur < 1 && disque < 1048576) continue;   // ni processeur ni disque : pas la peine de le garder
                l.Add(new ProgrammeActif { Nom = x.Nom, Pid = x.Pid, Coeur = coeur, Disque = disque });
            }
            return l;
        }

        // même numéro et même nom : un numéro réutilisé par un autre programme n'est pas confondu
        private static long Cle(Ligne x) { return ((long)x.Pid << 32) ^ (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(x.Nom ?? ""); }
    }
}
