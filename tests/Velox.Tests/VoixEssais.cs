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
        // la suite d'un échange
        [InlineData("encore", IntentionVoix.Encore)]
        [InlineData("Velox, encore un peu", IntentionVoix.Encore)]
        [InlineData("encore plus fort", IntentionVoix.PlusFort)]
        [InlineData("c'est trop fort", IntentionVoix.MoinsFort)]
        [InlineData("Non.", IntentionVoix.Pareil)]
        [InlineData("c'est toujours pareil", IntentionVoix.Pareil)]
        [InlineData("ça ne change rien", IntentionVoix.Pareil)]
        [InlineData("c'est pas mieux", IntentionVoix.Pareil)]
        [InlineData("still the same", IntentionVoix.Pareil)]
        [InlineData("sigue igual", IntentionVoix.Pareil)]
        [InlineData("Oui.", IntentionVoix.Merci)]
        [InlineData("merci Velox", IntentionVoix.Merci)]
        [InlineData("c'est mieux", IntentionVoix.Merci)]
        [InlineData("répète", IntentionVoix.Repeter)]
        // ce qui ne le concerne pas : jamais d'action au hasard
        [InlineData("", IntentionVoix.Inconnu)]
        [InlineData("il est au deuxième étage", IntentionVoix.Inconnu)]
        [InlineData("je ne sais pas", IntentionVoix.Inconnu)]
        [InlineData("passe à gauche", IntentionVoix.Inconnu)]
        [InlineData("on se retrouve dehors", IntentionVoix.Inconnu)]
        [InlineData("oui il est là-bas", IntentionVoix.Inconnu)]
        [InlineData("non pas par là", IntentionVoix.Inconnu)]
        [InlineData("il y en a encore deux", IntentionVoix.Inconnu)]
        internal void Comprend(string phrase, IntentionVoix attendu) { Assert.Equal(attendu, VoixCommandes.Comprendre(phrase)); }

        [Theory]
        [InlineData("Velox mon jeu saccade", true, "mon jeu saccade")]
        [InlineData("Vlox, c'est quoi ma température", true, "c est quoi ma temperature")]
        [InlineData("ok Velux remet comme avant", true, "remet comme avant")]
        [InlineData("merci Velox", true, "merci")]
        [InlineData("ok Velox", true, "")]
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
        public string Jeu = ""; public string JeuDuSon() { return Jeu; }
        public int Force(string jeu) { return ForceSon; }
        public string MettreForce(string jeu, int f) { if (ErreurSon == "") { ForceSon = f; Faits.Add("force " + f); } return ErreurSon; }
        public ProgrammeActif Second;
        public void Preparer() { }
        public ProgrammeActif Genant(Predicate<string> sauf) { return Pire != null && !sauf(Pire.Nom) ? Pire : Second != null && !sauf(Second.Nom) ? Second : null; }
        public bool Ralentir(string n) { if (PeutRalentir) Faits.Add("ralentir " + n); return PeutRalentir; }
        public void Retablir(string n) { Faits.Add("retablir " + n); }
        public HashSet<string> Finis = new HashSet<string>();
        public bool EncoreRalenti(string n) { return !Finis.Contains(n); }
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
        public void ReglageChangeParUnAutreDepuisIlNYTouchePas()
        {
            v.Repondre("les pas plus forts"); m.ForceSon = 45;   // réglage automatique ou Studio son entre-temps
            var r = v.Repondre("remets comme avant");
            Assert.True(r.Echec); Assert.Equal(45, m.ForceSon); Assert.Equal(0, v.Annulables);
        }

        [Fact]
        public void PartieFinieLeProgrammePeutEtreRalentiDeNouveau()
        {
            m.Pire = new ProgrammeActif { Nom = "chrome", Coeur = 180 };
            v.Repondre("mon jeu saccade"); m.Finis.Add("chrome"); v.Repondre("mon jeu saccade");
            Assert.Equal(new[] { "ralentir chrome", "ralentir chrome" }, m.Faits);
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

    /// <summary>Un échange de plusieurs phrases, et ce qui rend la réponse plus rapide.</summary>
    public class VoixDialogueEssais
    {
        private readonly FauxMondeVoix m = new FauxMondeVoix();
        private readonly VoixActions v;
        public VoixDialogueEssais() { v = new VoixActions(m); }

        [Fact]
        public void EncoreContinueDansLeMemeSens()
        {
            v.Repondre("les pas plus forts"); Assert.Equal(100, m.ForceSon);
            v.Repondre("encore"); Assert.Equal(130, m.ForceSon);
            v.Repondre("moins fort"); Assert.Equal(100, m.ForceSon);
            v.Repondre("baisse les pas"); Assert.Equal(65, m.ForceSon);
            v.Repondre("encore"); Assert.True(m.ForceSon < 65);
        }

        [Fact]
        public void SansSujetEncoreNeFaitRien() { Assert.True(v.Repondre("encore").Echec); Assert.Empty(m.Faits); }

        [Fact]
        public void ToujoursPareilChercheLaCauseSuivante()
        {
            m.Pire = new ProgrammeActif { Nom = "chrome", Coeur = 180 }; m.Second = new ProgrammeActif { Nom = "steam", Coeur = 90 };
            v.Repondre("mon jeu saccade"); v.Repondre("c'est toujours pareil");
            Assert.Equal(new[] { "ralentir chrome", "ralentir steam" }, m.Faits);
            m.Ram = 96; Assert.Contains("96", v.Repondre("non").Texte);
            v.Repondre("annule"); v.Repondre("annule"); m.Ram = 50;
            v.Repondre("mon jeu saccade"); Assert.Equal("ralentir chrome", m.Faits[m.Faits.Count - 1]);   // rétabli : il peut l'être de nouveau
        }

        [Fact]
        public void RemercierEtRepeterNeChangentRien()
        {
            string dit = v.Repondre("les pas plus forts").Texte; int f = m.ForceSon;
            Assert.Equal(dit, v.Repondre("répète").Texte);
            Assert.False(v.Repondre("merci").Echec); Assert.False(v.Repondre("non").Repare == false && m.ForceSon != f);
        }

        [Theory]
        [InlineData("encore un peu", true)]
        [InlineData("remets comme avant", true)]
        [InlineData("non", false)]
        [InlineData("oui", false)]
        [InlineData("mon jeu saccade", false)]
        [InlineData("non mais il y en a encore un plus fort que toi derrière", false)]
        public void SansSonNomSeulementLesSuitesSures(string phrase, bool attendu) { Assert.Equal(attendu, VoixCommandes.SuiteSansNom(phrase)); }

        [Fact]
        public void LaPhraseEstCompriseEnAvanceMaisJamaisCoupee()
        {
            var e = new EcouteAnticipee();
            Func<double, int, int> dire = (n, fois) => { int x = 0; for (int i = 0; i < fois; i++) if (e.Ajouter(n)) x++; return x; };
            Assert.Equal(0, dire(0.001, 20)); Assert.False(e.AJour);     // silence : rien à comprendre
            Assert.Equal(0, dire(0.05, 20)); Assert.False(e.Calme);
            Assert.Equal(1, dire(0.001, 10)); Assert.True(e.AJour); Assert.True(e.Calme);
            Assert.Equal(0, dire(0.05, 8)); Assert.False(e.AJour);        // elle reprend : le texte d'avant ne vaut plus rien
            Assert.Equal(1, dire(0.001, 6)); Assert.True(e.AJour);
        }

        [Fact]
        public void LaPauseDuneConversationEstReperee()
        {
            var d = new DecoupeurVoix(); var r = new Random(3); int pauses = 0; float[] fin = null;
            Action<double, int> passer = (n, fois) => { for (int i = 0; i < fois; i++) { var b = new float[800]; for (int k = 0; k < 800; k++) b[k] = (float)((r.NextDouble() * 2 - 1) * n * 1.732); fin = d.Ajouter(b) ?? fin; if (d.EnPause) pauses++; } };
            passer(0.002, 40); passer(0.08, 20); passer(0.002, 6);
            Assert.Equal(1, pauses); Assert.Null(fin); int dit = d.Parle, no = d.Numero;
            passer(0.002, 8); Assert.NotNull(fin); Assert.Equal(dit, d.Parle); Assert.Equal(no, d.Numero); Assert.Equal(1, pauses);
        }

        [Fact]
        public void UneReponseEstDecoupeeEnPhrases()
        {
            string t = "Trouvé : Pas boostés était coupé. Je l'ai rallumé, force Fort.";
            var p = VoixParole.Phrases(t);
            Assert.Equal(2, p.Count); Assert.Equal(0, p[0].Key); Assert.Equal(t.Length, p[1].Value); Assert.Equal("Je l'ai rallumé, force Fort.", t.Substring(p[1].Key, p[1].Value - p[1].Key).Trim());
            Assert.Single(VoixParole.Phrases("D'accord")); Assert.Empty(VoixParole.Phrases(""));
            foreach (string c in VoixActions.Courantes()) Assert.DoesNotContain("{", c);
        }

        [Fact]
        public void LesMotsSuiventLaVoix()
        {
            var son = new float[2 * 22050]; for (int i = 0; i < 22050; i++) son[2 * i] = son[2 * i + 1] = i < 11025 ? (float)Math.Sin(i * 2 * Math.PI * 400 / 22050) * .5f : 0;
            var n = SpectreVoix.Phrase(son, 22050); Assert.InRange(n.Length, 29, 31);
            var s = new SonVoix(); var b = new float[SpectreVoix.Bandes]; double l;
            s.Lire(b, 0, out l); Assert.Equal(-1, l);
            s.Parole(n, 10, 30, 1000);
            Assert.True(s.Lire(b, 1250, out l) > .8); Assert.InRange(l, 14, 16); Assert.True(b[5] > b[15] * 2, b[5] + " " + b[15]);
            Assert.True(s.Lire(b, 1800, out l) < .05); s.Lire(b, 9000, out l); Assert.Equal(30, l);
            s.Vider(); s.Lire(b, 9000, out l); Assert.Equal(-1, l);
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
                VoixParole.SansHasard = true;   // la même phrase dite autrement à chaque fois échouait par hasard (1 fois sur 11)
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
            finally { VoixParole.SansHasard = false; try { Directory.Delete(VoixInstallation.Racine, true); } catch { } VoixInstallation.Racine = racine; }
        }
    }
}
