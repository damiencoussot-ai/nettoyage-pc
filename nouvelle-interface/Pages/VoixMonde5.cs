// Velox 6.0 - « Velox te parle » : ce que la voix lit et change vraiment sur ce PC. Les changements passent par les mêmes
// chemins que le Studio son et l'Autopilote (réglage par jeu, mode tournoi, remise en place après un arrêt brutal).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace NettoyagePC.Nouveau
{
    internal sealed class VoixMonde5 : IMondeVoix
    {
        private const double CoeurGenant = 50, DisqueGenant = 30.0 * 1048576;   // un demi-cœur, 30 Mo/s
        private const int MesureMs = 1200;
        private readonly FenetrePrincipale f;
        public VoixMonde5(FenetrePrincipale f) { this.f = f; }

        public bool Simulation { get { return f.Simulation; } }
        public bool Tournoi { get { return MoteurSon.Lire().Tournoi; } }

        // préparé pendant que la personne parle : ces lectures ne la font plus attendre
        private const int PrepareMax = 15000;
        private readonly object verrou = new object();
        private Task<ReleveAide> releve;
        private List<InstantaneProcessus.Ligne> processus;
        private long quand;

        public void Preparer()
        {
            var t = Task.Run(() => Depannage.Relever(false));
            var p = InstantaneProcessus.Relever();
            lock (verrou) { releve = t; processus = p; quand = Environment.TickCount64; }
        }

        public ReleveAide Relever()
        {
            Task<ReleveAide> t;
            // servi une seule fois : après un changement, l'état est relu
            lock (verrou) { t = Environment.TickCount64 - quand < PrepareMax ? releve : null; releve = null; }
            if (t != null) try { return t.Result; } catch { }
            return Depannage.Relever(false);
        }

        public string BasculerPas(bool allumer) { return AudioJeu5.BasculerPasVoix(allumer); }

        private static string Jeu() { var e = MoteurSon.LireEtat(); return e.Marche ? e.JeuCle : ""; }
        public int Force() { int force, arme; MoteurSon.Lire().Effectifs(Jeu(), out force, out arme); return force; }

        public string MettreForce(int force)
        {
            var m = MoteurSon.LirePourModifier();
            AudioJeu5.AppliquerReglagePas(m, Jeu(), force, null);
            MoteurSon.Ecrire(m);   // le moteur relit ses réglages dans les 100 ms
            AudioJeu5.RechargerPage();
            return "";
        }

        public ProgrammeActif Genant(Predicate<string> sauf)
        {
            // deux relevés à soi : ceux d'ActiviteProgrammes servent à la Boîte noire, chaque seconde. Le premier date en
            // général du moment où la personne a commencé à parler : il ne reste rien à attendre
            List<InstantaneProcessus.Ligne> avant; long t;
            lock (verrou) { avant = Environment.TickCount64 - quand < PrepareMax ? processus : null; t = quand; processus = null; }
            if (avant == null) { avant = InstantaneProcessus.Relever(); t = Environment.TickCount64; }
            if (avant == null) return null;
            int reste = (int)(MesureMs - (Environment.TickCount64 - t));
            if (reste > 0) Thread.Sleep(reste);
            var apres = InstantaneProcessus.Relever();
            if (apres == null) return null;
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            string jeu = ""; try { jeu = AudioJeu.JeuDetecte() ?? ""; } catch { }
            string devant = ""; try { using (var p = Process.GetProcessById((int)pid)) devant = p.ProcessName; } catch { }
            // un navigateur, c'est dix processus : ils sont additionnés. Le programme au premier plan n'est pas « derrière le jeu »
            var l = InstantaneProcessus.Comparer(avant, apres, Environment.TickCount64 - t).Where(p => !p.Nom.Equals(devant, StringComparison.OrdinalIgnoreCase) && !p.Nom.Equals("piper", StringComparison.OrdinalIgnoreCase) && !sauf(p.Nom))
                .GroupBy(p => p.Nom, StringComparer.OrdinalIgnoreCase).Select(g => new ProgrammeActif { Nom = g.Key, Pid = g.First().Pid, Coeur = g.Sum(x => x.Coeur), Disque = g.Sum(x => x.Disque) }).ToList();
            var pire = BoiteNoire.PlusGenant(l, 0, jeu);
            return pire != null && (pire.Coeur >= CoeurGenant || pire.Disque >= DisqueGenant) ? pire : null;
        }

        public bool Ralentir(string nom)
        {
            bool un = false;
            foreach (var p in Process.GetProcessesByName(nom)) using (p) if (Autopilote.Priorite(p.Id, ProcessPriorityClass.BelowNormal)) un = true;
            return un;
        }

        public void Retablir(string nom)
        {
            foreach (var p in Process.GetProcessesByName(nom)) using (p) Autopilote.Retablir(p.Id, ProcessPriorityClass.BelowNormal);
        }

        private double Mesure(Func<double> lire) { try { return lire(); } catch { return -1; } }
        public double TempGpu() { return Mesure(TemperatureGpu.Lire); }
        public double TempCpu() { return Mesure(() => { var m = f.Source.Mesurer(true); return m != null ? m.Temperature : -1; }); }
        public double SeuilCpu() { return Overlay5.SeuilCpu(); }
        public double UsageGpu() { return Mesure(NettoyagePC.UsageGpu.Lire); }
        public double Fps() { return NettoyagePC.Fps.DirectActif ? BoiteNoire5.FpsActuel : -1; }
        public double RamPourcent() { ulong t, d; Natif.Memoire(out t, out d); return t > 0 ? 100.0 * (t - d) / t : -1; }
        public double Ping()
        {
            return Mesure(() =>
            {
                var r = Reseau.PingTcp(Reseau.HoteRegion(Reseau.RegionOverlay(Parametres.Lire().OverlayRegionPing)), "", 3);
                return r != null && r.Moyenne >= 0 ? r.Min : -1;
            });
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }

    internal sealed partial class AudioJeu5
    {
        /// <summary>Allume ou coupe Pas boostés depuis la voix : jamais d'autorisation de Windows en pleine partie (le nom
        /// « Velox Studio » du câble, s'il est à remettre, le sera au prochain allumage depuis la page).</summary>
        internal static string BasculerPasVoix(bool allumer)
        {
            if (pasOccupeRaccourci) return "Un changement est déjà en cours.";
            pasOccupeRaccourci = true;
            try
            {
                var m = MoteurSon.Lire();
                string err = allumer ? MoteurSon.Allumer(m.Force, m.JeuxSeulement)
                    : MoteurSon.Couper(true, MoteurSon.Cables().Any(c => { try { return NomStudio.EstNomme(c.Sortie); } catch { return false; } }));
                RechargerPage();
                return err;
            }
            finally { pasOccupeRaccourci = false; }
        }

        internal static void RechargerPage() { Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (page != null) page.Recharger(); }); }
    }
}
