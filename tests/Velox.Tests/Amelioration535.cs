// 5.35 : remontée par enceinte en 5.1 / 7.1, « Mes pas » en 7.1, menu des petites fenêtres, Pas boostés sur l'accueil Gamer.
using System;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Amelioration535
    {
        /// <summary>Gain moyen (dB) ajouté par le renforceur sur une voie pendant un pas joué dans « gains ».</summary>
        private static double Ajout(int style, int canaux, int voie, bool bouge, params double[] gains)
        {
            var n = new double[2];
            for (int renfort = 0; renfort < 2; renfort++)
            {
                var s = new Scene(2, canaux); s.AjouterSouffle(0.002, 3);
                s.Ajouter(Scene.Pas(0.02, 9), 1.0, gains);
                var y = Mesure.Traiter(new CompresseurPas(100, Scene.Fe, 0, renfort == 1, style) { JoueurBouge = bouge }, s.Son, canaux);
                n[renfort] = Mesure.NiveauCanal(y, canaux, voie, 1.0, 1.04);
            }
            return n[1] - n[0];
        }

        /// <summary>7.1 : un pas à l'arrière gauche est remonté là, et le fond des autres enceintes ne monte pas avec lui.</summary>
        [Theory]
        [InlineData(CompresseurPas.StyleNet)] [InlineData(CompresseurPas.StylePuissant)]
        public void Septun_remonte_la_voie_du_pas(int style)
        {
            var g = new double[] { 0, 0, 0, 0, 1, 0, 0, 0 };   // voie 4 : arrière gauche
            double pas = Ajout(style, 8, 4, false, g);
            Assert.True(pas >= 4, $"arrière gauche : +{pas:F1} dB");
            foreach (int c in new[] { 0, 1, 5, 6, 7 }) { double a = Ajout(style, 8, c, false, g); Assert.True(a < pas / 3, $"voie {c} : +{a:F1} dB (pas : +{pas:F1})"); }
        }

        /// <summary>7.1 : tes pas, identiques à l'avant gauche et droite, sont moins remontés quand tu bouges ; un ennemi derrière garde tout.</summary>
        [Theory]
        [InlineData(CompresseurPas.StyleNet)] [InlineData(CompresseurPas.StylePuissant)]
        public void Septun_mes_pas(int style)
        {
            var moi = new double[] { 1, 1 }; var derriere = new double[] { 0, 0, 0, 0, 1, 1, 0, 0 };
            double arret = Ajout(style, 8, 0, false, moi), marche = Ajout(style, 8, 0, true, moi);
            Assert.True(arret >= 4 && marche <= arret * 0.5, $"mes pas : +{arret:F1} dB à l'arrêt, +{marche:F1} dB en marchant");
            Assert.True(Math.Abs(Ajout(style, 8, 4, false, derriere) - Ajout(style, 8, 4, true, derriere)) < 1);
        }

        [Fact]
        public void Poids_d_une_voie()
        {
            Assert.Equal(1, CompresseurPas.PoidsVoie(0)); Assert.Equal(1, CompresseurPas.PoidsVoie(3));
            Assert.Equal(0.5, CompresseurPas.PoidsVoie(7.5), 9);
            Assert.Equal(0, CompresseurPas.PoidsVoie(12)); Assert.Equal(0, CompresseurPas.PoidsVoie(60));
        }

        [Fact]
        public void Menu_tient_dans_une_fenetre_basse()
        {
            Assert.Equal(50, FenetrePrincipale.HauteurRubrique(600, 9, 2, 50));
            double h = FenetrePrincipale.HauteurRubrique(380, 9, 2, 50);
            Assert.True(h < 50 && 9 * h + 8 * 2 <= 380);
            Assert.Equal(34, FenetrePrincipale.HauteurRubrique(100, 9, 2, 50));
        }

        [Fact]
        public void Pas_boostes_sur_l_accueil()
        {
            var m = new ReglagesMoteurSon();
            Assert.Equal("Inclus dans Premium", QgGamer5.TextePas(false, m, null).Item2);
            Assert.Equal("Pas boostés : coupé", QgGamer5.TextePas(true, m, null).Item1);
            m.Actif = true;
            var t = QgGamer5.TextePas(true, m, new MoteurSon.EtatMoteur { Marche = true });
            Assert.Equal("Pas boostés : actif · Ultra · Net", t.Item1); Assert.Equal("Prêt : il attend ton jeu", t.Item2); Assert.True(t.Item3);
            // en jeu : le réglage retenu pour ce jeu
            m.ParJeu["cod"] = new[] { 65, 1, CompresseurPas.StylePuissant, 1 };
            Assert.Equal("Pas boostés : actif · Fort · Puissant", QgGamer5.TextePas(true, m, new MoteurSon.EtatMoteur { Marche = true, Jeu = true, JeuCle = "cod" }).Item1);
            Assert.False(QgGamer5.TextePas(true, m, new MoteurSon.EtatMoteur { Erreur = "x" }).Item3);
        }
    }
}
