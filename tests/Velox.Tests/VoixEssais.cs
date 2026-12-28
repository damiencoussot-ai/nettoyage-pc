// « Velox te parle » (6.0) : ce que Velox comprend, y compris avec les fautes que fait vraiment la reconnaissance vocale.
using System;
using System.Collections.Generic;
using System.IO;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class VoixEssais
    {
        [Theory]
        // écrit par la reconnaissance vocale pendant les essais (voix de synthèse françaises), fautes comprises
        [InlineData("Velox, j'entends mal les pas.", IntentionVoix.Pas)]
        [InlineData("j'entends mal les pas", IntentionVoix.Pas)]
        [InlineData("lox mon jeu sacade", IntentionVoix.Saccade)]
        [InlineData("mon jeu sacae.", IntentionVoix.Saccade)]
        [InlineData("Volox mon jeu saccade", IntentionVoix.Saccade)]
        [InlineData("remet comme avant.", IntentionVoix.Annuler)]
        [InlineData("Vlox, c'est quoi ma température", IntentionVoix.Temperature)]
        [InlineData("T lox, s'est quoi ma température", IntentionVoix.Temperature)]
        [InlineData("m les pas plus forts", IntentionVoix.PasPlusFort)]
        [InlineData("les pas plus forts.", IntentionVoix.PasPlusFort)]
        // autres façons de le dire
        [InlineData("Velox je n'entends pas les ennemis derrière moi", IntentionVoix.Pas)]
        [InlineData("les pas sont trop forts", IntentionVoix.PasMoinsFort)]
        [InlineData("baisse les pas", IntentionVoix.PasMoinsFort)]
        [InlineData("coupe pas boostés", IntentionVoix.PasCouper)]
        [InlineData("coupe le son des pas", IntentionVoix.PasCouper)]
        [InlineData("allume pas boostés", IntentionVoix.PasAllumer)]
        [InlineData("je n'ai plus de son", IntentionVoix.Muet)]
        [InlineData("j'entends plus rien", IntentionVoix.Muet)]
        [InlineData("le son grésille", IntentionVoix.Gresille)]
        [InlineData("mon jeu lag", IntentionVoix.Saccade)]
        [InlineData("ça rame", IntentionVoix.Saccade)]
        [InlineData("j'ai plus de fps", IntentionVoix.Saccade)]
        [InlineData("combien de fps", IntentionVoix.Fps)]
        [InlineData("j'ai combien de ping", IntentionVoix.Ping)]
        [InlineData("mon PC chauffe", IntentionVoix.Temperature)]
        [InlineData("tais-toi", IntentionVoix.Silence)]
        [InlineData("Velox", IntentionVoix.Bonjour)]
        [InlineData("I can't hear footsteps", IntentionVoix.Pas)]
        [InlineData("no oigo los pasos", IntentionVoix.Pas)]
        [InlineData("undo", IntentionVoix.Annuler)]
        [InlineData("my game stutters", IntentionVoix.Saccade)]
        [InlineData("turn off footsteps", IntentionVoix.PasCouper)]
        [InlineData("What's my temperature?", IntentionVoix.Temperature)]
        [InlineData("mi juego va a tirones", IntentionVoix.Saccade)]
        [InlineData("como antes", IntentionVoix.Annuler)]
        [InlineData("apaga los pasos", IntentionVoix.PasCouper)]
        // ce que le modèle Canary écrit vraiment (voix de synthèse, bruit léger)
        [InlineData("Belox mangeait sa cade.", IntentionVoix.Saccade)]
        [InlineData("Volox, mon jeu s'accade.", IntentionVoix.Saccade)]
        [InlineData("Volox, mon jeu s'accable", IntentionVoix.Saccade)]
        [InlineData("Mon jeu RAM.", IntentionVoix.Saccade)]
        [InlineData("Coupe les paboustères.", IntentionVoix.PasCouper)]
        [InlineData("Coupe les pattes boussées.", IntentionVoix.PasCouper)]
        [InlineData("Coupe les Pawbooths Taes.", IntentionVoix.PasCouper)]
        [InlineData("Mais elle est pas plus fort.", IntentionVoix.PasPlusFort)]
        [InlineData("Combien j'ai de f postes?", IntentionVoix.Fps)]
        [InlineData("Pelox remet comme avant.", IntentionVoix.Annuler)]
        // ce qui ne le concerne pas : jamais d'action au hasard
        [InlineData("", IntentionVoix.Inconnu)]
        [InlineData("il est au deuxième étage", IntentionVoix.Inconnu)]
        [InlineData("je ne sais pas", IntentionVoix.Inconnu)]
        [InlineData("passe à gauche", IntentionVoix.Inconnu)]
        [InlineData("on se retrouve dehors", IntentionVoix.Inconnu)]
        internal void Comprend(string phrase, IntentionVoix attendu) { Assert.Equal(attendu, VoixCommandes.Comprendre(phrase)); }

        [Theory]
        [InlineData("Velox mon jeu saccade", true, "mon jeu saccade")]
        [InlineData("Vlox, c'est quoi ma température", true, "c est quoi ma temperature")]
        [InlineData("ok Velux remet comme avant", true, "remet comme avant")]
        [InlineData("Celox coupe mon égaliseur", true, "coupe mon egaliseur")]
        [InlineData("Veulox remet comme avant", true, "remet comme avant")]
        [InlineData("Belox mangeait sa cade", true, "mangeait sa cade")]
        [InlineData("je prends le vélo", false, "je prends le velo")]
        [InlineData("il y a deux gars derrière toi", false, "il y a deux gars derriere toi")]
        [InlineData("on relance le relax", false, "on relance le relax")]
        public void ReconnaitSonNom(string phrase, bool appelle, string reste)
        {
            string r; Assert.Equal(appelle, VoixCommandes.Appelle(phrase, out r)); Assert.Equal(reste, r);
        }
    }

    /// <summary>Faux PC : note ce que la voix y change.</summary>
    internal sealed class FauxMondeVoix : IMondeVoix
    {
        public ReleveAide R = new ReleveAide { Premium = true, Cables = 1, PasActif = true, MoteurLance = true, MoteurMarche = true, MoteurTraite = true, DefautEstCable = true, Sorties = { "Casque" } };
        public int ForceSon = 65; public string ErreurSon = ""; public List<string> Faits = new List<string>();
        public ProgrammeActif Pire; public bool PeutRalentir = true;
        public double Gpu = 60, Cpu = 60, Usage = 80, Ram = 50, Images = -1, Latence = 20;
        public bool Simulation { get; set; }
        public bool Tournoi { get; set; }
        public ReleveAide Relever() { return R; }
        public string BasculerPas(bool a) { if (ErreurSon == "") { R.PasActif = a; R.MoteurLance = true; R.MoteurErreur = ""; R.DefautEstCable = a; Faits.Add(a ? "allumer" : "couper"); } return ErreurSon; }
        public int Force() { return ForceSon; }
        public string MettreForce(int f) { if (ErreurSon == "") { ForceSon = f; Faits.Add("force " + f); } return ErreurSon; }
        public ProgrammeActif Genant() { return Pire; }
        public bool Ralentir(string n) { if (PeutRalentir) Faits.Add("ralentir " + n); return PeutRalentir; }
        public void Retablir(string n) { Faits.Add("retablir " + n); }
        public double TempGpu() { return Gpu; }
        public double TempCpu() { return Cpu; }
        public double SeuilCpu() { return 92; }
        public double UsageGpu() { return Usage; }
        public double RamPourcent() { return Ram; }
        public double Fps() { return Images; }
        public double Ping() { return Latence; }
    }

    public class VoixActionsEssais
    {
        private readonly FauxMondeVoix m = new FauxMondeVoix();
        private readonly VoixActions v;
        public VoixActionsEssais() { v = new VoixActions(m); }

        [Fact]
        public void PasCoupesSontRallumesPuisRemis()
        {
            m.R.PasActif = false; m.R.DefautEstCable = false;
            var r = v.Repondre("Velox, j'entends mal les pas");
            Assert.True(r.Repare); Assert.True(m.R.PasActif); Assert.Contains("Fort", r.Texte);
            Assert.False(v.Repondre("remets comme avant").Echec);
            Assert.False(m.R.PasActif); Assert.Equal(0, v.Annulables);
        }

        [Fact]
        public void ToutVaBienLaForceMonteDUnCranPuisRevient()
        {
            v.Repondre("j'entends mal les pas"); Assert.Equal(100, m.ForceSon);
            v.Repondre("j'entends mal les pas"); Assert.Equal(130, m.ForceSon);
            var r = v.Repondre("j'entends mal les pas"); Assert.False(r.Repare); Assert.Equal(130, m.ForceSon);
            v.Repondre("remets comme avant"); v.Repondre("remets comme avant");
            Assert.Equal(65, m.ForceSon);
            Assert.False(v.Repondre("remets comme avant").Repare); Assert.Equal(65, m.ForceSon);
        }

        [Fact]
        public void MoteurArreteOuSortieChangeeEstRelance()
        {
            m.R.MoteurLance = false;
            Assert.True(v.Repondre("j'entends mal les pas").Repare); Assert.Equal(new[] { "allumer" }, m.Faits);
            m.R.DefautEstCable = false;
            Assert.True(v.Repondre("j'entends mal les pas").Repare);
            Assert.Equal(0, v.Annulables);   // annuler remettrait la panne
        }

        [Theory]
        [InlineData("premium")]
        [InlineData("cable")]
        [InlineData("casque")]
        [InlineData("tournoi")]
        [InlineData("simulation")]
        [InlineData("erreur")]
        public void QuandIlNePeutPasIlLeDitEtNeChangeRien(string cas)
        {
            m.R.PasActif = false;
            if (cas == "premium") m.R.Premium = false;
            if (cas == "cable") m.R.Cables = 0;
            if (cas == "casque") m.R.AttenteCasque = true;
            if (cas == "tournoi") m.Tournoi = true;
            if (cas == "simulation") m.Simulation = true;
            if (cas == "erreur") m.ErreurSon = "non";
            foreach (string p in new[] { "j'entends mal les pas", "allume les pas", "je n'ai plus de son" })
            {
                var r = v.Repondre(p);
                Assert.True(r.Echec, p + " : " + r.Texte); Assert.False(r.Repare); Assert.NotEqual("", r.Texte);
            }
            Assert.Empty(m.Faits); Assert.Equal(0, v.Annulables);
        }

        [Fact]
        public void AnnulationRateeResteAFaire()
        {
            v.Repondre("les pas plus forts"); m.ErreurSon = "occupé";
            Assert.True(v.Repondre("remets comme avant").Echec); Assert.Equal(1, v.Annulables);
            m.ErreurSon = ""; v.Repondre("remets comme avant"); Assert.Equal(65, m.ForceSon);
        }

        [Fact]
        public void SaccadeUnProgrammePasseDerriereSansEtreFerme()
        {
            m.Pire = new ProgrammeActif { Nom = "chrome", Coeur = 180 };
            var r = v.Repondre("Velox, mon jeu saccade");
            Assert.True(r.Repare); Assert.Contains("Google Chrome", r.Texte);
            v.Repondre("annule");
            Assert.Equal(new[] { "ralentir chrome", "retablir chrome" }, m.Faits);
        }

        [Theory]
        [InlineData("MsMpEng")]
        [InlineData("Discord")]
        [InlineData("obs64")]
        [InlineData("EasyAntiCheat")]
        [InlineData("vgc")]
        [InlineData("svchost")]
        [InlineData("TiWorker")]
        public void JamaisToucheAuxProgrammesSensibles(string nom)
        {
            m.Pire = new ProgrammeActif { Nom = nom, Coeur = 300 };
            Assert.True(v.Repondre("mon jeu saccade").Echec); Assert.Empty(m.Faits);
        }

        [Fact]
        public void SaccadeSansCauseTrouveeIlNInventeRien()
        {
            var r = v.Repondre("mon jeu saccade");
            Assert.False(r.Repare); Assert.Contains("rien d'anormal", r.Texte); Assert.Empty(m.Faits);
        }

        [Fact]
        public void SaccadeLaVraieCauseEstDite()
        {
            m.Gpu = 91; Assert.Contains("91", v.Repondre("ça rame").Texte); m.Gpu = 60;
            m.Cpu = 95; Assert.Contains("95", v.Repondre("ça rame").Texte); m.Cpu = 60;
            m.Ram = 96; Assert.Contains("96", v.Repondre("ça rame").Texte); m.Ram = 50;
            m.Usage = 99; Assert.Contains("à fond", v.Repondre("ça rame").Texte); m.Usage = 80;
            m.Latence = 150; Assert.Contains("150", v.Repondre("ça rame").Texte);
        }

        [Fact]
        public void PhraseIncomprise() { Assert.True(v.Repondre("passe à gauche").Echec); Assert.Empty(m.Faits); }

        [Fact]
        public void MesuresInconnuesNeSontPasInventees()
        {
            m.Gpu = m.Cpu = m.Images = m.Latence = -1;
            foreach (string p in new[] { "c'est quoi ma température", "combien de fps", "mon ping" }) { var r = v.Repondre(p); Assert.True(r.Echec, p); Assert.DoesNotContain("-1", r.Texte); }
        }
    }

    public class VoixSonEssais
    {
        private static float[] Morceau(double niveau, Random r) { var m = new float[800]; for (int i = 0; i < m.Length; i++) m[i] = (float)((r.NextDouble() * 2 - 1) * niveau * 1.732); return m; }

        [Fact]
        public void UnePhraseEstDecoupeeAvecSonDebut()
        {
            var d = new DecoupeurVoix(); var r = new Random(1); var finies = new List<float[]>();
            Action<double, int> passer = (n, fois) => { for (int i = 0; i < fois; i++) { var p = d.Ajouter(Morceau(n, r)); if (p != null) finies.Add(p); } };
            passer(0.002, 40); Assert.Empty(finies);
            passer(0.08, 20); passer(0.002, 20);
            Assert.Single(finies);
            // 1 s de voix, moins de 400 ms gardés avant, 700 ms après
            Assert.InRange(finies[0].Length / 16000.0, 1.9, 2.2);
            passer(0.08, 1); passer(0.002, 30); Assert.Single(finies);   // clic
            passer(0.08, 3); passer(0.002, 30); Assert.Single(finies);   // bruit bref
        }

        [Fact]
        public void UnBruitQuiDureDevientLeFond()
        {
            var d = new DecoupeurVoix(); var r = new Random(2); int n = 0;
            for (int i = 0; i < 1200; i++) if (d.Ajouter(Morceau(0.03, r)) != null) n++;   // une minute de ventilateur
            Assert.True(n <= 1, n + " phrases");
        }

        [Fact]
        public void ReglagesRelusEtValeursAbsurdesRefusees()
        {
            var r = ReglagesVoix.Depuis(new ReglagesVoix { Mode = ReglagesVoix.ParNom, Touche = 0x05, Grave = true, Volume = 0 }.VersJson());
            Assert.Equal(ReglagesVoix.ParNom, r.Mode); Assert.Equal(0x05, r.Touche); Assert.True(r.Grave); Assert.Equal(0, r.Volume);
            r = ReglagesVoix.Depuis(new Dictionary<string, object> { { "Mode", "x" }, { "Touche", 0x57 }, { "Volume", 900 } });
            Assert.Equal(ReglagesVoix.Coupe, r.Mode); Assert.Equal(ReglagesVoix.ToucheDeBase, r.Touche); Assert.Equal(100, r.Volume);
            Assert.Equal(ReglagesVoix.Coupe, ReglagesVoix.Depuis(null).Mode);   // micro jamais ouvert sans accord
        }

        /// <summary>Vrais fichiers (VELOX_VOIX : dossier des archives téléchargées, et « piper » pour Linux) : installation, parole,
        /// puis reconnaissance de ce qui vient d'être dit. Sans cette variable, l'essai ne fait rien.</summary>
        [Fact]
        public void VraieVoixEtVraieReconnaissance()
        {
            string source = Environment.GetEnvironmentVariable("VELOX_VOIX");
            if (string.IsNullOrEmpty(source)) return;
            string racine = VoixInstallation.Racine;
            VoixInstallation.Racine = Path.Combine(Path.GetTempPath(), "velox-voix-" + Guid.NewGuid().ToString("N"));
            try
            {
                VoixReconnaissance.ProgrammeEssai = Environment.GetEnvironmentVariable("VELOX_EXE");   // le vrai Velox.exe publié, en un seul fichier
                // « telecharger » : comme chez la personne, Velox télécharge et vérifie tout lui-même (vrai Windows sur GitHub)
                bool telecharger = source == "telecharger";
                if (telecharger)
                {
                    int dernier = -1;
                    Assert.Equal("", VoixInstallation.Installer(new List<PaquetVoix> { VoixInstallation.Ecoute, VoixInstallation.Piper, VoixInstallation.Claire, VoixInstallation.Grave }, p => { Assert.True(p >= dernier); dernier = p; }, System.Threading.CancellationToken.None));
                    Assert.Equal(100, dernier);
                    using (var windows = new VoixParole(null, "en")) { float[] w; int few; Assert.Equal("", windows.Fabriquer("Boosted footsteps is on.", out w, out few)); Assert.True(w.Length > few, "voix de Windows : " + w.Length); }
                }
                else foreach (var p in new[] { VoixInstallation.Ecoute, VoixInstallation.Claire, VoixInstallation.Grave })
                {
                    string a = Path.Combine(source, p.Cle + ".tar.bz2"), d = VoixInstallation.Dossier(p);
                    Assert.Equal(p.Empreinte, Moteur.Empreinte(a), true); Assert.Equal(p.Taille, new FileInfo(a).Length);
                    Directory.CreateDirectory(d); VoixInstallation.Extraire(p, a, d, System.Threading.CancellationToken.None);
                    Assert.False(VoixInstallation.Present(p)); File.WriteAllText(Path.Combine(d, "installe.txt"), p.Empreinte); Assert.True(VoixInstallation.Present(p));
                }
                if (!telecharger) Directory.CreateSymbolicLink(VoixInstallation.Dossier(VoixInstallation.Piper), Path.Combine(source, "piper"));
                using (var ecoute = new VoixReconnaissance(VoixInstallation.Dossier(VoixInstallation.Ecoute), "fr"))
                    foreach (var voix in new[] { VoixInstallation.Claire, VoixInstallation.Grave })
                        using (var parole = new VoixParole(voix, "fr"))
                            foreach (var cas in new Dictionary<string, IntentionVoix> { { "Velox, j'entends mal les pas.", IntentionVoix.Pas }, { "Velox, remets comme avant.", IntentionVoix.Annuler }, { "Velox, c'est quoi ma température ?", IntentionVoix.Temperature } })
                            {
                                float[] s; int fe; Assert.Equal("", parole.Fabriquer(cas.Key, out s, out fe));
                                Assert.Equal(22050, fe);
                                // 22 050 Hz deux voies → 16 000 Hz une voie, avec un peu de silence avant
                                var son = new float[8000 + (int)(s.Length / 2 * 16000L / fe)];
                                for (int i = 8000; i < son.Length; i++) { double x = (i - 8000) * (double)fe / 16000; int k = (int)x; if (2 * k + 2 < s.Length) son[i] = (float)(s[2 * k] * (1 - (x - k)) + s[2 * k + 2] * (x - k)); }
                                string texte = ecoute.Transcrire(son);
                                Console.WriteLine(voix.Cle + " | " + cas.Key + " → " + texte);
                                Assert.Equal(cas.Value, VoixCommandes.Comprendre(texte));
                            }
            }
            finally { try { Directory.Delete(VoixInstallation.Racine, true); } catch { } VoixInstallation.Racine = racine; }
        }
    }
}
