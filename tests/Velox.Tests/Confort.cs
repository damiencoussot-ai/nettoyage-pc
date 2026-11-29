// Version 5.25 : réglage par jeu complet (style et « mes pas » retenus pour chaque jeu), crans de force des raccourcis
// Ctrl+Alt+F7 / F8, et fenêtre retenue d'une ouverture à l'autre (fichier fenetre.json).
using System.Collections.Generic;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Confort
    {
        // ------------------------------------------------------------ réglage par jeu complet

        [Fact]
        public void Style_et_mes_pas_retenus_pour_un_jeu()
        {
            var r = new ReglagesMoteurSon { Force = 65, Arme = 1, Style = CompresseurPas.StylePuissant, MesPas = true };
            AudioJeu5.AppliquerReglagePas(r, "cs2", null, null, CompresseurPas.StyleNet, null);
            AudioJeu5.AppliquerReglagePas(r, "cs2", null, null, null, false);
            r.Effectifs("cs2", out int f, out int a, out int st, out bool mp);
            Assert.Equal((65, 1, CompresseurPas.StyleNet, false), (f, a, st, mp));
            // le réglage général n'a pas bougé, et Warzone garde le sien
            Assert.Equal(CompresseurPas.StylePuissant, r.Style); Assert.True(r.MesPas);
            r.Effectifs("cod", out f, out a, out st, out mp);
            Assert.Equal((65, 1, CompresseurPas.StylePuissant, true), (f, a, st, mp));
        }

        [Fact]
        public void Changer_la_force_en_jeu_laisse_le_style_suivre_le_general()
        {
            var r = new ReglagesMoteurSon { Force = 65, Style = CompresseurPas.StylePuissant };
            AudioJeu5.AppliquerReglagePas(r, "cod", 100, null);
            Assert.Equal(new[] { 100, 1, -1, -1 }, r.ParJeu["cod"]);
            r.Style = CompresseurPas.StyleNet; r.MesPas = false;   // changés hors jeu, dans le réglage général
            r.Effectifs("cod", out int f, out _, out int st, out bool mp);
            Assert.Equal((100, CompresseurPas.StyleNet, false), (f, st, mp));
        }

        [Fact]
        public void Hors_jeu_le_style_change_le_reglage_general()
        {
            var r = new ReglagesMoteurSon { Style = CompresseurPas.StylePuissant, MesPas = true };
            AudioJeu5.AppliquerReglagePas(r, "", null, null, CompresseurPas.StyleNet, false);
            Assert.Equal(CompresseurPas.StyleNet, r.Style); Assert.False(r.MesPas); Assert.Empty(r.ParJeu);
            // « un réglage par jeu » coupé : même chose pendant une partie
            r.ParJeuActif = false;
            AudioJeu5.AppliquerReglagePas(r, "cod", null, null, CompresseurPas.StylePuissant, null);
            Assert.Equal(CompresseurPas.StylePuissant, r.Style); Assert.Empty(r.ParJeu);
        }

        [Fact]
        public void Reglage_par_jeu_complet_relu_et_borne()
        {
            var r = new ReglagesMoteurSon();
            r.ParJeu["cs2"] = new[] { 35, 0, CompresseurPas.StyleNet, 0 };
            var l = ReglagesMoteurSon.Lire(r.Json());
            Assert.Equal(new[] { 35, 0, CompresseurPas.StyleNet, 0 }, l.ParJeu["cs2"]);
            l.Effectifs("cs2", out _, out _, out int st, out bool mp);
            Assert.Equal((CompresseurPas.StyleNet, false), (st, mp));
            var b = ReglagesMoteurSon.Lire("{\"ParJeu\": {\"cod\": [65, 1, 9, -7], \"apex\": [65, 1, 0]}}");
            Assert.Equal(new[] { 65, 1, 1, -1 }, b.ParJeu["cod"]);
            Assert.False(b.ParJeu.ContainsKey("apex"));   // 3 valeurs : abîmé
        }

        // ------------------------------------------------------------ crans des raccourcis de force

        [Theory]
        [InlineData(0, 0)] [InlineData(35, 0)] [InlineData(51, 1)] [InlineData(65, 1)] [InlineData(80, 1)] [InlineData(90, 2)] [InlineData(100, 2)] [InlineData(130, 3)]
        public void Cran_de_force_le_plus_proche(int force, int cran)
        {
            Assert.Equal(cran, AudioJeu5.CranForce(force));
        }

        // ------------------------------------------------------------ fenêtre retenue

        [Fact]
        public void Etat_fenetre_aller_retour()
        {
            var e = new EtatFenetre { X = -1900, Y = 40, Largeur = 1400, Hauteur = 900, Agrandie = true, Page = "Audio", FondALaFermeture = false, FondExplique = true };
            var l = EtatFenetre.Lire(e.Json());
            Assert.Equal((-1900, 40, 1400.0, 900.0, true, "Audio", false, true), (l.X, l.Y, l.Largeur, l.Hauteur, l.Agrandie, l.Page, l.FondALaFermeture, l.FondExplique));
        }

        [Theory]
        [InlineData("")] [InlineData("pas du json")] [InlineData("{\"Largeur\": 200, \"Hauteur\": 100}")] [InlineData("{\"Largeur\": 99999, \"Hauteur\": 900}")]
        public void Etat_fenetre_abime_ou_trop_petit_ignore(string json)
        {
            var l = EtatFenetre.Lire(json);
            Assert.False(l.TailleConnue);
            Assert.True(l.FondALaFermeture);   // activé de base
        }

        [Fact]
        public void Etat_fenetre_page_invalide_ignoree()
        {
            Assert.Equal("", EtatFenetre.Lire("{\"Page\": \"../../x\"}").Page);
            Assert.Equal("Nettoyer", EtatFenetre.Lire("{\"Page\": \"Nettoyer\"}").Page);
        }

        [Fact]
        public void Position_reprise_seulement_sur_un_ecran_branche()
        {
            var zones = new List<int[]> { new[] { 0, 0, 1920, 1040 }, new[] { 1920, 0, 2560, 1400 } };
            Assert.True(EtatFenetre.PositionVisible(100, 100, 1240, zones));
            Assert.True(EtatFenetre.PositionVisible(2200, 50, 1240, zones));        // deuxième écran
            Assert.True(EtatFenetre.PositionVisible(-1000, 20, 1240, zones));       // dépasse à gauche, l'en-tête reste attrapable
            Assert.False(EtatFenetre.PositionVisible(-2500, 100, 1240, zones));     // écran de gauche débranché
            Assert.False(EtatFenetre.PositionVisible(100, 1030, 1240, zones));      // en-tête sous la barre des tâches
            Assert.False(EtatFenetre.PositionVisible(100, -500, 1240, zones));      // en-tête au-dessus de l'écran
            Assert.False(EtatFenetre.PositionVisible(100, 100, 1240, new List<int[]>()));
        }
    }
}
