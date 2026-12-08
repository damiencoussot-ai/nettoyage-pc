// Rubrique Aide (src/Noyau/Depannage.cs) : chaque symptôme donne le bon constat et le bon bouton d'après l'état relevé,
// rien n'est dit « en ordre » quand une vérification échoue, la recherche comprend les mots des joueurs (sans accents,
// fautes de frappe courantes), et le texte du ticket reprend le symptôme et les constats.
using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class Aide
    {
        /// <summary>Un PC où tout est en place : Premium, APO branché, câble, Pas boostés qui traite le son d'un jeu.</summary>
        private static ReleveAide Bon()
        {
            return new ReleveAide
            {
                Premium = true, Sorties = new List<string> { "Velox Studio", "Casque (Arctis)" }, SortieDefaut = "Velox Studio", DefautEstCable = true,
                ApoPresent = true, ApoRelie = true, EgaliseurActif = true, EtatApo = 0,
                Cables = 1, PasActif = true, PasJeuxSeulement = true, MoteurLance = true, MoteurMarche = true, MoteurTraite = true, Force = 65, Style = 0, Canaux = 2, LatenceMs = 12,
                StudioSurCable = true, Jeu = "cod.exe",
            };
        }

        private static List<ConstatAide> D(string s, ReleveAide r) { return Depannage.Diagnostiquer(s, r); }

        [Fact]
        public void ToutEnOrdreNeSignaleAucunProbleme()
        {
            foreach (var s in Depannage.Symptomes)
                Assert.False(Depannage.AUnProbleme(D(s.Id, Bon())), s.Id);
            Assert.Empty(Depannage.Resume(Bon()));
        }

        [Fact]
        public void SansPremiumLeStudioSonRenvoieVersPremium()
        {
            var r = Bon(); r.Premium = false;
            var l = D("pas", r);
            Assert.Single(l);
            Assert.Equal(Depannage.ActionPremium, l[0].Action);
            // le son coupé, lui, se vérifie sans Premium
            Assert.DoesNotContain(D("muet", r), c => c.Action == Depannage.ActionPremium);
        }

        [Fact]
        public void PasSansCableProposeDeLInstaller()
        {
            var r = Bon(); r.Cables = 0; r.PasActif = false;
            var l = D("pas", r);
            Assert.Equal(Depannage.ActionCableInstaller, l[0].Action);
            Assert.Equal(ConstatAide.Probleme, l[0].Niveau);
        }

        [Fact]
        public void PasCoupeProposeDeLAllumer()
        {
            var r = Bon(); r.PasActif = false; r.DefautEstCable = false;
            Assert.Equal(Depannage.ActionPasAllumer, D("pas", r)[0].Action);
        }

        [Fact]
        public void MoteurArreteOuEnErreur()
        {
            var r = Bon(); r.MoteurLance = false; r.MoteurMarche = false; r.MoteurTraite = false;
            Assert.Contains(D("pas", r), c => c.Niveau == ConstatAide.Probleme && c.Titre.Contains("moteur ne tourne pas"));
            r = Bon(); r.MoteurErreur = "périphérique introuvable.";
            Assert.Contains(D("pas", r), c => c.Detail.StartsWith("périphérique introuvable."));
            r = Bon(); r.AttenteCasque = true;
            Assert.Contains(D("pas", r), c => c.Titre == "Velox attend ton casque");
        }

        [Fact]
        public void SortieParDefautQuiContourneLeCable()
        {
            var r = Bon(); r.DefautEstCable = false; r.SortieDefaut = "Casque (Arctis)";
            var l = D("pas", r);
            Assert.Contains(l, c => c.Niveau == ConstatAide.Probleme && c.Detail.Contains("Casque (Arctis)"));
        }

        [Fact]
        public void VeloxStudioSurUneAutreSortie()
        {
            var r = Bon(); r.StudioAilleurs = true; r.NomStudioAilleurs = "Velox Studio (Arctis)";
            Assert.Contains(D("pas", r), c => c.Action == Depannage.ActionNommer);
            Assert.Contains(D("jeu", r), c => c.Action == Depannage.ActionNommer && c.Niveau == ConstatAide.Probleme);
        }

        [Fact]
        public void JeuNonReconnuDonneSonNomEtUnTicket()
        {
            var r = Bon(); r.MoteurTraite = false; r.Jeu = ""; r.JeuxNonReconnus = new List<string> { "deltaforce-win64.exe" };
            var c = D("pas", r).First();
            Assert.Contains("deltaforce-win64.exe", c.Titre);
            Assert.Equal(Depannage.ActionTicket, c.Action);
            // sans jeu du tout : pas un problème, un conseil
            r.JeuxNonReconnus.Clear();
            Assert.False(Depannage.AUnProbleme(D("pas", r)));
            Assert.Contains(D("pas", r), x => x.Titre == "Aucun jeu en cours");
        }

        [Fact]
        public void PlusDeSonQuandLeCableResteParDefaut()
        {
            var r = Bon(); r.PasActif = false; r.MoteurLance = false;
            var l = D("muet", r);
            Assert.Equal(ConstatAide.Probleme, l[0].Niveau);
            Assert.Equal(Depannage.ActionPasAllumer, l[0].Action);
            r.Sorties.Clear();
            Assert.Equal(Depannage.ActionSonWindows, D("muet", r)[0].Action);
        }

        [Fact]
        public void EgaliseurSelonEqualizerApo()
        {
            var r = Bon(); r.ApoPresent = false;
            Assert.Equal(Depannage.ActionApoInstaller, D("eq", r)[0].Action);
            foreach (int etat in new[] { 1, 2, 3 })
            {
                r = Bon(); r.EtatApo = etat;
                Assert.Equal(Depannage.ActionApoBrancher, D("eq", r)[0].Action);
            }
            r = Bon(); r.ApoRelie = false;
            Assert.Contains(D("eq", r), c => c.Niveau == ConstatAide.Probleme && c.Titre.Contains("ne lit pas"));
            r = Bon(); r.EgaliseurActif = false;
            Assert.Contains(D("eq", r), c => c.Titre == "L'égaliseur est coupé");
            r = Bon(); r.Voicemeeter = true; r.ApoPresent = false;
            Assert.False(Depannage.AUnProbleme(D("eq", r)));
        }

        [Fact]
        public void TicTicEnPuissantFort()
        {
            var r = Bon(); r.Style = 1; r.Force = 100;
            Assert.Contains(D("tic", r), c => c.Titre.StartsWith("Style Puissant"));
            r.Style = 0;
            Assert.DoesNotContain(D("tic", r), c => c.Titre.StartsWith("Style Puissant"));
        }

        [Fact]
        public void FonctionsEnPanneEtPremium()
        {
            var r = Bon(); r.Fonctions.Add(new[] { "Gardien en temps réel", "Activé, mais il ne tourne pas en ce moment." });
            Assert.Equal(Depannage.ActionEtat, D("velox", r)[0].Action);
            r = Bon(); r.Premium = false;
            Assert.Equal(ConstatAide.Probleme, D("premium", r)[0].Niveau);
        }

        [Fact]
        public void HorsWindowsRienNEstAffirme()
        {
            var r = Bon(); r.Windows = false;
            foreach (var s in Depannage.Symptomes)
            {
                var l = D(s.Id, r);
                Assert.Single(l);
                Assert.Equal(ConstatAide.Conseil, l[0].Niveau);
            }
        }

        [Theory]
        [InlineData("j'entends pas les pas derrière moi", "pas")]
        [InlineData("J'ENTEND PAS LES ENNEMIS", "pas")]
        [InlineData("le son grésille et fait des tic tic", "tic")]
        [InlineData("egaliseur sans effet", "eq")]
        [InlineData("discord ne trouve pas velox studio", "jeu")]
        [InlineData("ma clé premium est refusée", "premium")]
        [InlineData("le gardien plante", "velox")]
        public void RechercheDesMotsDesJoueurs(string texte, string attendu)
        {
            var t = Depannage.Trouver(texte);
            Assert.NotEmpty(t);
            Assert.Equal(attendu, t[0].Id);
        }

        [Fact]
        public void RechercheVideOuInconnue()
        {
            Assert.Empty(Depannage.Trouver(""));
            Assert.Empty(Depannage.Trouver("zzz qwerty"));
            Assert.Contains(Depannage.TrouverQuestions("faut il redemarrer apres vb cable"), q => q.Question.StartsWith("Faut-il redémarrer"));
        }

        [Fact]
        public void TexteDuTicket()
        {
            var r = Bon(); r.PasActif = false;
            var l = D("pas", r);
            string t = Depannage.PourTicket("pas", l, "  rien ne change  ");
            Assert.Contains("Je n'entends pas mieux les pas", t);
            Assert.Contains("Écrit par la personne : rien ne change", t);
            Assert.Contains("[problème] Pas boostés est coupé", t);
        }

        [Fact]
        public void ChaqueActionEstConnue()
        {
            var connues = new[] { Depannage.ActionStudio, Depannage.ActionPasAllumer, Depannage.ActionApoInstaller, Depannage.ActionApoBrancher, Depannage.ActionCableInstaller,
                Depannage.ActionNommer, Depannage.ActionSonWindows, Depannage.ActionPremium, Depannage.ActionEtat, Depannage.ActionTicket, Depannage.ActionHistorique, Depannage.ActionTestSortie, "" };
            foreach (var q in Depannage.Questions) Assert.Contains(q.Action, connues);
            // une série d'états abîmés : chaque constat a un titre, et une action connue avec un texte de bouton
            var etats = new List<ReleveAide>();
            for (int i = 0; i < 64; i++)
            {
                var r = Bon();
                r.Cables = i % 2; r.PasActif = (i & 2) != 0; r.MoteurLance = (i & 4) != 0; r.DefautEstCable = (i & 8) != 0; r.ApoPresent = (i & 16) != 0; r.StudioAilleurs = (i & 32) != 0;
                r.NomStudioAilleurs = "Casque"; r.Premium = i != 0;
                etats.Add(r);
            }
            foreach (var r in etats)
                foreach (var s in Depannage.Symptomes)
                    foreach (var c in D(s.Id, r))
                    {
                        Assert.False(string.IsNullOrWhiteSpace(c.Titre));
                        Assert.Contains(c.Action, connues);
                        Assert.True(c.Action == "" || c.Bouton != "", c.Titre);
                    }
        }
    }
}
