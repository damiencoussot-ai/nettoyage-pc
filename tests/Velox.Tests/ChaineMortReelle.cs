// « Réécouter ma mort », de bout en bout, sur un vrai Windows avec le vrai VB-Cable (.github/workflows/essai-vbcable.yml) :
// le programme publié et son installateur, le moteur « Pas boostés » dans son processus, un faux Call of Duty, du son en 7.1,
// la vraie touche F10, puis les fichiers. Le 30/12/2026, chaque morceau marchait à part, mais une mort ne s'écrivait plus
// quand le moteur avait été lancé pendant l'installation. Ne tourne que si VELOX_CHAINE_REELLE donne le dossier du programme.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NettoyagePC;
using Xunit;
using Xunit.Abstractions;

namespace Velox.Tests
{
    public class ChaineMortReelle
    {
        private readonly ITestOutputHelper sortie;
        public ChaineMortReelle(ITestOutputHelper s) { sortie = s; }
        private static readonly string Dossier = Environment.GetEnvironmentVariable("VELOX_CHAINE_REELLE") ?? "";
        private static readonly string Setup = Environment.GetEnvironmentVariable("VELOX_CHAINE_SETUP") ?? "";
        private static bool Actif { get { return Dossier != "" && OperatingSystem.IsWindows(); } }

        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint drapeaux, UIntPtr extra);

        private static void Fermer()
        {
            foreach (var p in Process.GetProcessesByName("Velox")) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
            Thread.Sleep(1000);
        }

        private static string Journal() { try { return File.ReadAllText(JournalDemarrage.Fichier); } catch { return ""; } }

        /// <summary>Le faux casque est l'autre sortie du même câble : muet, sinon le moteur se réentendrait en boucle.</summary>
        private static void CouperVolume(string id)
        {
            var e = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom(); IMMDevice d; object o; var iid = typeof(IAudioEndpointVolume).GUID; var g = Guid.Empty;
            Assert.Equal(0, e.GetDevice(id, out d)); Assert.Equal(0, d.Activate(ref iid, 0x17, IntPtr.Zero, out o));
            Assert.Equal(0, ((IAudioEndpointVolume)o).SetMasterVolumeLevelScalar(0, ref g));
        }

        private static void Regler(string source, string casque, bool actif)
        {
            Directory.CreateDirectory(Chemins.Local);
            MoteurSon.Ecrire(new ReglagesMoteurSon { Actif = actif, Relais = !actif, Force = 100, Source = source, Destination = casque, DefautAvant = casque, Son3D = Son3D.Accentue });
        }

        /// <summary>Lance le moteur, joue un « pas » derrière à gauche dans un faux jeu, appuie sur F10, et rend la mort écrite.</summary>
        private MortGardee Partie(string exe, string so, Action pendant)
        {
            var avant = ReecouteMort.Lister().Select(x => x.Base).ToList();
            string cod = Path.Combine(Path.GetTempPath(), "cod.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), cod, true);
            using (var jeu = Process.Start(new ProcessStartInfo(cod, "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true }))
            using (var moteur = Process.Start(new ProcessStartInfo(exe, "--moteur-son") { UseShellExecute = false, CreateNoWindow = true }))
                try
                {
                    Thread.Sleep(6000); Assert.False(moteur.HasExited, "moteur arrêté : " + Journal());
                    pendant();
                    var t = new float[48000 * 8 * 14]; var a = new Random(2);
                    for (int i = 0; i < 48000 * 14; i++) if (i % 16000 < 4000) t[i * 8 + 4] = (float)(0.2 * (a.NextDouble() - 0.5));
                    string joue = null; var fil = new Thread(() => joue = MoteurSon.JouerSur(so, t, 8, 48000, CancellationToken.None)); fil.Start();
                    Thread.Sleep(9000);
                    keybd_event(0x79, 0, 0, UIntPtr.Zero); Thread.Sleep(120); keybd_event(0x79, 0, 2, UIntPtr.Zero);
                    MortGardee m = null;
                    for (int k = 0; k < 40 && m == null; k++) { Thread.Sleep(250); m = ReecouteMort.Lister().FirstOrDefault(x => !avant.Contains(x.Base)); }
                    fil.Join(10000);
                    sortie.WriteLine("lecture : « " + joue + " » ; état : " + string.Join("|", File.Exists(MoteurSon.FichierEtat) ? File.ReadAllText(MoteurSon.FichierEtat) : "absent"));
                    if (m == null) sortie.WriteLine(Journal());
                    Assert.True(m != null, "aucune mort écrite ; échec noté : " + ReecouteMort.Echec());
                    return m;
                }
                finally { try { moteur.Kill(); moteur.WaitForExit(5000); } catch { } try { jeu.Kill(); jeu.WaitForExit(5000); } catch { } }
        }

        private void Verifier(MortGardee m)
        {
            sortie.WriteLine("mort " + m.Base + " : " + m.Jeu + ", " + m.Reglage + ", son 3D " + m.Son3D + ", voies " + string.Join(" ", m.Voies));
            Assert.Equal("cod", m.Jeu); Assert.Equal(8, m.Voies.Length); Assert.True(m.Voies[4] > -50, "rien derrière à gauche");
            Assert.Equal(Son3D.Accentue, m.Son3D); Assert.True(m.VoiesGardees); Assert.Null(ReecouteMort.Echec());
            int fe, c; var avec = ReecouteMort.LireWav(ReecouteMort.Chemin(m.Base, true), out fe); var voies = ReecouteMort.LireWavVoies(ReecouteMort.CheminVoies(m.Base), out fe, out c);
            Assert.True(avec.Any(x => Math.Abs(x) > 0.005f), "son vide");
            // ce que le casque a reçu : plus proche du son 3D recalculé depuis les voies que du son sans 3D
            double e3 = Ecart(avec, ReecouteMort.AvecSon3D(voies, c, fe, Son3D.Accentue)), e0 = Ecart(avec, ReecouteMort.AvecSon3D(voies, c, fe, Son3D.Coupe));
            sortie.WriteLine("écart avec le son 3D : " + e3.ToString("F1") + " dB, avec le son coupé : " + e0.ToString("F1") + " dB");
            Assert.True(e3 < e0 - 10, "le son 3D n'est pas dans la mort");
        }

        /// <summary>Énergie de la différence (dB) sur les trois dernières secondes avant la touche.</summary>
        private static double Ecart(float[] a, float[] b)
        {
            double s = 0; int n = a.Length; for (int i = Math.Max(0, n - 2 * 48000 * 5); i < n - 2 * 48000 * 2; i++) { double d = a[i] - b[i]; s += d * d; }
            return 10 * Math.Log10(s + 1e-12);
        }

        [Fact]
        public void Installation_moteur_touche_et_fichier()
        {
            if (!Actif) return;
            var cables = MoteurSon.Cables(); Assert.True(cables.Count > 1, "câble absent");
            string so = cables[0].Sortie, en = cables[0].Entree, casque = cables[1].Sortie;
            Assert.Equal("", MoteurSon.RegleCanaux(so, 8)); Assert.Equal("", MoteurSon.RegleCanaux(en, 8)); Thread.Sleep(1500);
            CouperVolume(casque);
            string exe = Path.Combine(Dossier, "Velox.exe");

            // 1. l'installateur remplace Velox alors que le moteur doit tourner : aucun processus ne vient du dossier provisoire.
            // Pas de Premium sur cette machine : « Velox Studio » gardé branché, relancé par la même page sans Premium.
            Regler(en, casque, false);
            for (int k = 0; k < 2; k++)
            {
                using (var p = Process.Start(new ProcessStartInfo(Setup, "/S") { UseShellExecute = false })) { Assert.True(p.WaitForExit(240000)); Assert.Equal(0, p.ExitCode); }
                // le moteur ne tourne plus ou vient du programme en place
                Thread.Sleep(1000);
                foreach (var p in Process.GetProcessesByName("Velox"))
                {
                    string f = ""; try { f = p.MainModule.FileName; } catch (Exception ex) { f = ex.Message; }
                    sortie.WriteLine("après l'installation " + (k + 1) + " : " + p.Id + " " + f + ", lancé à " + p.StartTime.ToString("HH:mm:ss"));
                    Assert.Equal(exe, f, true);
                }
            }
            string j = Journal(); int controle = j.LastIndexOf("--- Auto-contrôle"); Assert.True(controle >= 0); sortie.WriteLine(j.Substring(controle));
            Fermer();

            // 2. une partie, la touche F10, les fichiers
            Regler(en, casque, true);
            Verifier(Partie(exe, so, () => { }));

            // 3. même si le programme est déplacé pendant que le moteur tourne (ce qui arrivait) : la mort est gardée
            string provisoire = Path.Combine(Path.GetTempPath(), "velox-provisoire"); Directory.CreateDirectory(provisoire);
            string la = Path.Combine(provisoire, "Velox.exe"), ailleurs = Path.Combine(provisoire, "deplace.exe"); File.Copy(exe, la, true); File.Delete(ailleurs);
            Verifier(Partie(la, so, () => File.Move(la, ailleurs)));
        }
    }
}
