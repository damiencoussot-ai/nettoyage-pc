// Diagnostic jeu sur 100 (src/Noyau/DiagnosticJeu.cs) : réseau, son, carte graphique et note.
using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class DiagnosticJeuEssais
    {
        [Fact]
        public void PC_parfait_100()
        {
            var d = new DonneesDiagJeu { Ping = new ResultatPing { Moyenne = 20, Min = 18, Gigue = 2 }, RegionPing = "Paris", TemperatureGpu = 42,
                Son = new List<ConstatAide> { new ConstatAide { Niveau = ConstatAide.Bon, Titre = "Le son sort sur ton casque" } } };
            var g = DiagnosticJeu.Groupes(d);
            Assert.Equal(100, DiagnosticJeu.Score(g));
            Assert.Equal(new[] { "Réseau", "Son", "Carte graphique" }, g.Select(x => x.Nom).ToArray());   // système absent : pas de bilan
        }

        [Fact]
        public void Problemes_comptes_avec_leur_bouton()
        {
            var d = new DonneesDiagJeu
            {
                Ping = new ResultatPing { Moyenne = 60, Min = 55, Perte = 40 }, RegionPing = "Paris",
                Wifi = new EtatWifi { Disponible = true, Connecte = true, Signal = 30 },
                Son = new List<ConstatAide> { new ConstatAide { Niveau = ConstatAide.Probleme, Titre = "Pas boostés est coupé", Action = Depannage.ActionPasAllumer, Bouton = "Allumer Pas boostés" } },
                TemperatureGpu = 80,
            };
            var g = DiagnosticJeu.Groupes(d);
            var res = g.First(x => x.Nom == "Réseau");
            Assert.Equal("probleme", res.Points[0].Etat); Assert.Equal("page:Reseau", res.Points[0].Cible);
            Assert.Equal("attention", res.Points[1].Etat);                       // Wi-Fi faible
            var son = g.First(x => x.Nom == "Son").Points[0];
            Assert.Equal("probleme", son.Etat); Assert.Equal("page:Audio", son.Cible); Assert.Equal("Allumer Pas boostés", son.Bouton);
            Assert.Equal("probleme", g.First(x => x.Nom == "Carte graphique").Points[0].Etat);
            Assert.Equal(100 - 20 - 7 - 20 - 20, DiagnosticJeu.Score(g));
            Assert.Equal(73, res.Score);
        }

        [Fact]
        public void Ping_lent_ou_irregulier()
        {
            var lent = DiagnosticJeu.Groupes(new DonneesDiagJeu { Ping = new ResultatPing { Moyenne = 130, Min = 120 }, RegionPing = "Paris" })[0].Points[0];
            Assert.Equal("attention", lent.Etat); Assert.StartsWith("Ping de 120 ms vers Paris", lent.Texte);
            var irr = DiagnosticJeu.Groupes(new DonneesDiagJeu { Ping = new ResultatPing { Moyenne = 40, Min = 25, Gigue = 30 }, RegionPing = "Paris" })[0].Points[0];
            Assert.Equal("attention", irr.Etat);
            var mort = DiagnosticJeu.Groupes(new DonneesDiagJeu { Ping = new ResultatPing { Moyenne = -1, Perte = 100 } })[0].Points[0];
            Assert.Equal("probleme", mort.Etat);
            Assert.Empty(DiagnosticJeu.Groupes(new DonneesDiagJeu()));            // rien de mesuré : rien d'inventé
        }
    }
}
