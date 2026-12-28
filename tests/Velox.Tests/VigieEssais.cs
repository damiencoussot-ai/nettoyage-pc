// « Velox prévient » (5.39) : une dégradation n'est annoncée que si elle est mesurée avant ET après, sur assez de parties, et
// plus grande que les variations habituelles ; relevé de chaleur d'une partie ; paramètres du retour au pilote vérifiés.
using System;
using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class VigieEssais
    {
        private static readonly DateTime Ce = new DateTime(2027, 1, 20, 23, 0, 0);
        private const string A = "32.0.16.1047", B = "32.0.16.2147";

        private static PartieSuivie P(double joursAvant, double valeur, string pilote, string jeu = "cod.exe", string ecran = "2560x1440@165", double charge = -1, string windows = "")
        {
            var d = Ce.AddDays(-joursAvant);
            return new PartieSuivie { Jeu = jeu, Debut = d, Fin = d.AddMinutes(40), Valeur = valeur, Pilote = pilote, Ecran = ecran, Charge = charge, Windows = windows, Carte = "NVIDIA GeForce RTX 4070" };
        }

        /// <summary>Une partie par jour, de la plus ancienne à la plus récente (la dernière : hier).</summary>
        private static List<PartieSuivie> Suite(string pilote, int finIlYa, params double[] v) { return v.Select((x, i) => P(finIlYa + v.Length - 1 - i, x, pilote)).ToList(); }

        private static ComparaisonVigie Pilote(string mesure, List<PartieSuivie> l, string actuel = B) { return Vigie.Comparer(mesure, l, actuel, Ce).SingleOrDefault(c => c.Repere == "pilote"); }

        [Fact]
        public void NouveauPiloteQuiFaitPerdreDesFps()
        {
            var c = Pilote("fps", Suite(A, 5, 140, 146, 138, 143).Concat(Suite(B, 1, 121, 118, 125)).ToList());
            Assert.Equal("pire", c.Etat);
            Assert.Equal(141.5, c.Avant); Assert.Equal(121, c.Apres);
            Assert.Equal(A, c.PiloteAvant); Assert.Equal(B, c.PiloteApres);
            Assert.Equal(4, c.NbAvant); Assert.Equal(3, c.NbApres);
        }

        [Fact]
        public void PasAssezDePartiesAucuneAccusation()
        {
            Assert.Equal("attente", Pilote("fps", Suite(A, 3, 140, 146, 138).Concat(Suite(B, 1, 80, 82)).ToList()).Etat);
            Assert.Equal("attente", Pilote("fps", Suite(A, 4, 140, 146).Concat(Suite(B, 1, 80, 82, 81)).ToList()).Etat);
        }

        [Fact]
        public void PetitEcartOuPartiesMelangeesRienADire()
        {
            Assert.Equal("pareil", Pilote("fps", Suite(A, 4, 140, 142, 141).Concat(Suite(B, 1, 133, 134, 132)).ToList()).Etat);      // -6 %
            Assert.Equal("pareil", Pilote("fps", Suite(A, 5, 150, 110, 148, 112).Concat(Suite(B, 1, 115, 149, 111)).ToList()).Etat);   // très variable
        }

        [Fact]
        public void PiloteQuiFaitGagnerEtRetourVerifie()
        {
            Assert.Equal("mieux", Pilote("fps", Suite(A, 4, 100, 102, 101).Concat(Suite(B, 1, 121, 118, 125)).ToList()).Etat);
            // A, puis B plus lent, puis retour à A : la dernière comparaison est B contre A
            var c = Pilote("fps", Suite(A, 7, 140, 142, 141).Concat(Suite(B, 4, 120, 118, 121)).Concat(Suite(A, 1, 139, 143, 140)).ToList(), A);
            Assert.Equal("mieux", c.Etat); Assert.Equal(B, c.PiloteAvant);
        }

        [Fact]
        public void PiloteDejaRemplaceOuJeuPlusJoue()
        {
            var l = Suite(A, 4, 140, 142, 141).Concat(Suite(B, 1, 120, 118, 121)).ToList();
            Assert.Empty(Vigie.Comparer("fps", l, "32.0.16.9999", Ce));
            Assert.Empty(Vigie.Comparer("fps", l, B, Ce.AddDays(30)));
        }

        [Fact]
        public void EcranDifferentPasCompare()
        {
            // avant en 1080p, après en 1440p : la baisse vient de l'écran, pas du pilote
            var l = Enumerable.Range(0, 4).Select(i => P(8 - i, 200, A, "cod.exe", "1920x1080@165")).Concat(Suite(B, 1, 120, 118, 121)).ToList();
            Assert.DoesNotContain(Vigie.Comparer("fps", l, B, Ce), c => c.Etat == "pire" || c.Etat == "mieux");
        }

        [Fact]
        public void ChaqueJeuEstCompareAvecLuiMeme()
        {
            var l = Suite(A, 4, 300, 302, 301); foreach (var p in l) p.Jeu = "cs2.exe";
            l.AddRange(Suite(B, 1, 120, 118, 121));
            Assert.DoesNotContain(Vigie.Comparer("fps", l, B, Ce), c => c.Etat == "pire");
        }

        [Fact]
        public void WindowsChangeEnMemeTempsEstDit()
        {
            var l = Enumerable.Range(0, 3).Select(i => P(8 - i, 140, A, windows: "25H2 (26200.1)")).Concat(Enumerable.Range(0, 3).Select(i => P(3 - i, 110, B, windows: "25H2 (26200.2)"))).ToList();
            var c = Pilote("fps", l);
            Assert.Equal("pire", c.Etat);
            Assert.Equal("25H2 (26200.1) → 25H2 (26200.2)", c.WindowsAussi);
        }

        [Fact]
        public void ChaleurQuiMonteSansChangementDePilote()
        {
            var l = new[] { 20, 17, 14, 11 }.Select(j => P(j, 70, B, charge: 95)).Concat(new[] { 4, 3, 1 }.Select(j => P(j, 77, B, charge: 96))).ToList();
            var c = Assert.Single(Vigie.Comparer("chaleur", l, B, Ce));
            Assert.Equal("temps", c.Repere); Assert.Equal("pire", c.Etat); Assert.Equal(7, c.Ecart);
        }

        [Fact]
        public void PlusChaudeParceQuElleTravaillePlusPasDAlerte()
        {
            var l = new[] { 20, 17, 14, 11 }.Select(j => P(j, 60, B, charge: 50)).Concat(new[] { 4, 3, 1 }.Select(j => P(j, 77, B, charge: 97))).ToList();
            Assert.DoesNotContain(Vigie.Comparer("chaleur", l, B, Ce), c => c.Etat == "pire");
        }

        [Fact]
        public void ReleveDeChaleurDUnePartie()
        {
            var s = new SuiviChaleur(); var t = Ce;
            Assert.Null(s.Minute(null, 40, 5, t));
            for (int i = 0; i < 15; i++) Assert.Null(s.Minute("cod.exe", i < 3 ? 50 : 72, 90, t = t.AddMinutes(1)));
            var p = s.Minute(null, 45, 3, t = t.AddMinutes(1));
            Assert.Equal("cod.exe", p.Jeu); Assert.Equal(72, p.Valeur); Assert.Equal(90, p.Charge); Assert.Equal(14, (p.Fin - p.Debut).TotalMinutes);
            Assert.Null(s.Minute(null, 45, 3, t.AddMinutes(1)));
            // partie trop courte, ou carte dont la température ne se lit pas : rien n'est gardé
            for (int i = 0; i < 5; i++) s.Minute("cs2.exe", 70, 90, t);
            Assert.Null(s.Minute(null, -1, -1, t));
            for (int i = 0; i < 20; i++) s.Minute("cs2.exe", -1, -1, t);
            Assert.Null(s.Minute(null, -1, -1, t));
        }

        [Fact]
        public void PartiesDAvantLa539ReprisesSeulementSiLePiloteEstCertain()
        {
            Func<int, SessionBoite> s = j => new SessionBoite { Jeu = "cod.exe", Debut = Ce.AddDays(-j), Fin = Ce.AddDays(-j).AddMinutes(30), FpsMoyen = 100 };
            var photos = new List<Tuple<DateTime, string>> { Tuple.Create(Ce.Date.AddDays(-9), A), Tuple.Create(Ce.Date.AddDays(-7), A), Tuple.Create(Ce.Date.AddDays(-5), B), Tuple.Create(Ce.Date.AddDays(-3), B) };
            var l = Vigie.Anciennes(new List<SessionBoite> { s(8), s(6), s(4), s(1), s(12) }, photos, DateTime.MaxValue);
            Assert.Equal(new[] { A, B }, l.Select(p => p.Pilote));   // entre A et B, avant la première photo et après la dernière : écartées
        }

        [Fact]
        public void PartieEcriteEtRelue()
        {
            var p = P(1, 121.4, B, charge: 93, windows: "25H2 (26200.1)");
            var q = PartieSuivie.DepuisJson(Json.Lire(Json.Ecrire(p.VersJson())) as Dictionary<string, object>);
            Assert.Equal(p.Debut, q.Debut); Assert.Equal(p.Valeur, q.Valeur); Assert.Equal(p.Pilote, q.Pilote); Assert.Equal(p.Ecran, q.Ecran); Assert.Equal(93, q.Charge);
        }

        [Fact]
        public void ReglagesDeVeloxChangesEntreLesDeux()
        {
            var c = new ComparaisonVigie { FinAvant = Ce.AddDays(-5), DebutApres = Ce.AddDays(-3) };
            Func<int, string, string, bool, Modif> m = (j, type, cle, annule) => new Modif { Date = Ce.AddDays(-j).ToString("yyyy-MM-dd HH:mm"), Type = type, Annule = annule, Donnees = new Dictionary<string, object> { { "Cle", cle } } };
            const string jeu = @"HKCU:\Software\Microsoft\GameBar";
            var l = Vigie.ReglagesEntre(new List<Modif> { m(4, "registre", jeu, false), m(4, "registre", jeu, true), m(8, "registre", jeu, false), m(1, "alimentation", "", false), m(4, "alimentation", "", false), m(4, "corbeille", "", false), m(4, "registre", @"HKCU:\Software\Microsoft\Siuf\Rules", false) }, c);
            Assert.Equal(new[] { "registre", "alimentation" }, l.Select(x => x.Type));
        }

        [Theory]
        [InlineData(@"PCI\VEN_10DE&DEV_2786&SUBSYS_88E31043&REV_A1\4&1F5B7C8D&0&0008", B, true)]
        [InlineData(@"ROOT\DISPLAY\0000", B, false)]
        [InlineData(@"PCI\VEN_10DE&DEV_2786\4&1"" /x", B, false)]
        [InlineData(@"PCI\VEN_10DE&DEV_2786\4&1&0&0008", "", false)]
        [InlineData(@"PCI\VEN_10DE&DEV_2786\4&1&0&0008", "32.0 /force", false)]
        public void RetourAuPiloteParametresVerifies(string id, string version, bool accepte)
        {
            Assert.Equal(accepte, PiloteGraphique.Commande(new CarteGraphique { PnpId = id, VersionPilote = version }) != null);
            if (!accepte) Assert.Equal(3, PiloteGraphique.RetourEnAdmin(new[] { "pilote-retour", id, version }));
        }

        /// <summary>Sur la machine Windows de GitHub seulement (jamais sur un vrai PC : le pilote y changerait) : la carte est lue par
        /// l'API de Windows, et le retour, sans ancien pilote gardé, répond proprement sans rien changer.</summary>
        [Fact]
        public void PiloteWindowsLuEtRetourSansAncienPilote()
        {
            if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
            var vues = new List<string>(); int code = -99;
            PiloteGraphique.Parcourir((liste, d, c) => { vues.Add(c.Nom + " | " + c.PnpId + " | " + c.VersionPilote); code = PiloteGraphique.Retour(liste, d); return true; });
            string vu = string.Join(" ; ", vues) + " -> " + code;
            Console.WriteLine("Pilote graphique : " + vu);
            Assert.True(vues.Count > 0, "aucune carte lue");
            Assert.Matches(@"\| \d+(\.\d+)+ ->", vu);
            Assert.True(code == PiloteGraphique.AucunAncien, vu);
        }

        [Fact]
        public void TextesAvecLesChiffresMesures()
        {
            Langue.Choisir("fr");
            var c = Vigie.Exemple()[0];
            string t = Vigie.Titre(c);
            Assert.Contains("121 FPS", t); Assert.Contains("142 FPS", t); Assert.Contains("621.47", t);
            Assert.DoesNotContain("à cause", t);
            Assert.True(("Ton jeu tourne moins bien qu'avant").Length < 64);
            Assert.True((t + ". Clique pour comparer et, si tu veux, revenir au pilote d'avant.").Length <= 255);   // place d'une notification de Windows
        }
    }
}
