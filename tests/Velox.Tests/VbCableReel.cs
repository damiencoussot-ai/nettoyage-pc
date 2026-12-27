// Essai réel de l'installation de VB-Cable par Velox, sur un vrai Windows (GitHub, voir .github/workflows/essai-vbcable.yml) :
// téléchargement du paquet officiel, choix de l'installateur, signature de VB-Audio vérifiée par Windows, installation
// silencieuse en administrateur, pilote détecté, copie gardée pour le retirer. Ne tourne que si VELOX_VBCABLE_REEL=1
// (ailleurs, l'essai ne fait rien : il installerait un pilote sur la machine).
using System;
using System.IO;
using System.Threading;
using NettoyagePC;
using Xunit;
using Xunit.Abstractions;

namespace Velox.Tests
{
    public class VbCableReel
    {
        private readonly ITestOutputHelper sortie;
        public VbCableReel(ITestOutputHelper sortie) { this.sortie = sortie; }

        private static bool Actif { get { return Environment.GetEnvironmentVariable("VELOX_VBCABLE_REEL") == "1" && OperatingSystem.IsWindows(); } }

        [Fact]
        public void Installation_complete_sur_Windows()
        {
            if (!Actif) return;
            sortie.WriteLine("Windows : " + InstallationApo.Architecture + ", pilote déjà là : " + InstallationCable.PiloteInstalle());

            int dernier = -1;
            string dossier = InstallationCable.Telecharger(p => { if (p / 25 != dernier / 25) sortie.WriteLine("téléchargé " + p + " %"); dernier = p; }, CancellationToken.None);
            sortie.WriteLine("paquet décompressé : " + dossier);
            foreach (string f in Directory.GetFiles(dossier)) sortie.WriteLine("  " + Path.GetFileName(f) + " (" + new FileInfo(f).Length + " o)");
            Assert.Contains(Path.DirectorySeparatorChar + "NettoyagePC-cable-", dossier);

            // ce que fait le processus administrateur lancé par Velox (le runner GitHub est déjà administrateur)
            int code = InstallationCable.InstallerEnAdmin(new[] { "installer-cable", dossier });
            sortie.WriteLine("installer-cable : code " + code + " ; pilote installé : " + InstallationCable.PiloteInstalle());
            string journal = JournalDemarrage.Fichier;
            if (File.Exists(journal)) sortie.WriteLine("journal : " + File.ReadAllText(journal));
            Assert.Equal(0, code);
            Assert.True(InstallationCable.PiloteInstalle(), "pilote « VB-Audio Virtual Cable » introuvable après l'installation");

            // la copie gardée sert à le retirer (désinstalleur de Velox, bouton « Remove Driver »)
            string garde = Path.Combine(InstallationCable.Dossier, InstallationCable.Installateur(InstallationApo.Architecture, new[] { "VBCABLE_Setup.exe", "VBCABLE_Setup_x64.exe", "VBCABLE_Setup_ARM64.exe" }));
            sortie.WriteLine("copie gardée : " + garde);
            Assert.True(File.Exists(garde), "copie de l'installateur absente de " + InstallationCable.Dossier);
            try { Directory.Delete(dossier, true); } catch { }
            Septun();
        }

        /// <summary>7.1 à travers le vrai câble : la bonne sortie en premier, puis un son sur chaque voie, capté d'abord avec
        /// l'entrée en stéréo (ce qui se passait avant), puis avec l'entrée réglée par Velox.</summary>
        private void Septun()
        {
            var cables = new System.Collections.Generic.List<CableVirtuel>();
            for (int i = 0; i < 60 && cables.Count == 0; i++) { cables = MoteurSon.Cables(); if (cables.Count == 0) Thread.Sleep(500); }
            foreach (var s in AudioWindows.Lister()) sortie.WriteLine("sortie « " + s.Nom + " » forme " + AudioWindows.Forme(s.Id) + ", " + MoteurSon.CanauxDe(s.Id) + " voies");
            foreach (var c in cables) sortie.WriteLine("câble : " + c.Sortie + " → " + c.Entree + " (" + MoteurSon.CanauxDe(c.Entree) + " voies)");
            Assert.NotEmpty(cables);
            Assert.Equal(1, AudioWindows.Forme(cables[0].Sortie));
            string so = cables[0].Sortie, en = cables[0].Entree;
            Assert.Equal("", MoteurSon.RegleCanaux(so, 8));
            Assert.Equal(8, MoteurSon.CanauxDe(so));
            // une capture ouverte pendant le changement : la coupure doit être vue par le moteur, qui rouvre alors la capture
            Assert.Equal("", MoteurSon.RegleCanaux(en, 6));
            Thread.Sleep(1000);
            string coupure = "";
            Capter(en, 3000, () => Assert.Equal("", MoteurSon.RegleCanaux(en, 2)), x => coupure = x);
            sortie.WriteLine("capture ouverte pendant le changement : " + coupure);
            Assert.Contains("88890004", coupure);
            Thread.Sleep(1000);
            foreach (int n in new[] { 2, 8 })
            {
                string e = MoteurSon.RegleCanaux(en, n);
                sortie.WriteLine("entrée réglée sur " + n + " : " + (e == "" ? "fait" : e) + ", lue " + MoteurSon.CanauxDe(en));
                Assert.Equal("", e); Assert.Equal(n, MoteurSon.CanauxDe(en));
                // Windows ferme pendant un instant tout flux ouvert juste après un changement de format (0x88890004) :
                // même attente d'une seconde que le moteur avant de rouvrir la capture
                Thread.Sleep(1000);
                for (int voie = 0; voie < 8; voie++)
                {
                    var t = new float[48000 * 8];
                    for (int i = 0; i < 48000; i++) t[i * 8 + voie] = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 48000));
                    string joue = null;
                    var fil = new Thread(() => joue = MoteurSon.JouerSur(so, t, 8, 48000, CancellationToken.None));
                    var cretes = Capter(en, 1500, () => fil.Start());
                    fil.Join(5000);
                    sortie.WriteLine("  voie " + voie + " (lecture : " + joue + ") → " + string.Join(" ", System.Linq.Enumerable.Select(cretes, x => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))));
                    Assert.Equal("", joue);
                    if (n == 8) for (int k = 0; k < 8; k++) Assert.True(k == voie ? cretes[k] > 0.2f : cretes[k] < 0.05f, "voie " + voie + " captée sur " + k + " : " + cretes[k]);
                }
            }
            // 7.1 joué sur une sortie stéréo, comme le moteur sur un casque : c'est Windows qui réunit les voies. Les côtés et
            // l'arrière doivent rester, chacun de son côté.
            Assert.Equal("", MoteurSon.RegleCanaux(so, 2)); Assert.Equal("", MoteurSon.RegleCanaux(en, 2));
            Thread.Sleep(1000);
            for (int voie = 0; voie < 8; voie++)
            {
                var t = new float[48000 * 8];
                for (int i = 0; i < 48000; i++) t[i * 8 + voie] = (float)(0.5 * Math.Sin(2 * Math.PI * 440 * i / 48000));
                string joue = null;
                var fil = new Thread(() => joue = MoteurSon.JouerSur(so, t, 8, 48000, CancellationToken.None));
                var c = Capter(en, 1500, () => fil.Start());
                fil.Join(5000);
                sortie.WriteLine("  casque stéréo, voie " + voie + " (lecture : " + joue + ") → " + string.Join(" ", System.Linq.Enumerable.Select(c, x => x.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))));
                Assert.Equal("", joue);
                if (voie >= 4) Assert.True(c[voie % 2] > 0.05f && c[1 - voie % 2] < c[voie % 2] / 4, "voie " + voie + " mal réunie : " + c[0] + " " + c[1]);
            }
        }

        /// <summary>Crête de chaque voie captée pendant « ms » (mode partagé, format de l'appareil, comme le moteur).</summary>
        private static float[] Capter(string id, int ms, Action pret, Action<string> coupee = null)
        {
            var e = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom(); IMMDevice d; object o; IntPtr f;
            Assert.Equal(0, e.GetDevice(id, out d));
            var iid = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
            Assert.Equal(0, d.Activate(ref iid, 0x17, IntPtr.Zero, out o));
            var c = (IAudioClient)o;
            Assert.Equal(0, c.GetMixFormat(out f));
            int n = System.Runtime.InteropServices.Marshal.ReadInt16(f, 2);
            Assert.Equal(0, c.Initialize(0, 0, 5000000, 0, f, IntPtr.Zero));
            iid = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
            Assert.Equal(0, c.GetService(ref iid, out o));
            var lu = (IAudioCaptureClient)o; var cretes = new float[n];
            Assert.Equal(0, c.Start());
            pret();
            var fin = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < fin)
            {
                int paquet = 0;
                while (true)
                {
                    try { paquet = MoteurSon.PaquetSuivant(lu); }
                    catch (InvalidOperationException x) when (coupee != null) { coupee(x.Message); fin = DateTime.MinValue; break; }
                    if (paquet == 0) break;
                    IntPtr p; int images, drapeaux; long a, b;
                    Assert.Equal(0, lu.GetBuffer(out p, out images, out drapeaux, out a, out b));
                    if ((drapeaux & 2) == 0)
                    {
                        var t = new float[images * n];
                        System.Runtime.InteropServices.Marshal.Copy(p, t, 0, t.Length);
                        for (int i = 0; i < t.Length; i++) cretes[i % n] = Math.Max(cretes[i % n], Math.Abs(t[i]));
                    }
                    lu.ReleaseBuffer(images);
                }
                Thread.Sleep(5);
            }
            c.Stop();
            foreach (object x in new object[] { lu, c, d, e }) AudioWindows.Liberer(x);
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem(f);
            return cretes;
        }
    }
}
