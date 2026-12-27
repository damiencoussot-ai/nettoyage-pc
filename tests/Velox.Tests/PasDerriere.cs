// 5.1 / 7.1 : un pas derrière pendant qu'on se bat devant (damien, 27/12/2026 : des pas derrière lui pas entendus).
using System;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class PasDerriere
    {
        private const int V = 8, ArG = 4;

        /// <summary>Rafale devant (avant et centre, écho plus faible derrière si demandé) et souffle partout.</summary>
        private static Scene Combat(bool echo)
        {
            var s = new Scene(3, V); s.AjouterSouffle(0.002, 3);
            double e = echo ? 0.05 : 0;
            for (int k = 0; k < 28; k++) s.Ajouter(Scene.Tir(0.5, 100 + k), 0.2 + 0.095 * k, 0.8, 0.8, 1, 0, e, e, e, e);
            return s;
        }

        /// <summary>Remontée (dB) du pas arrière gauche : moitié de la différence entre la scène avec le pas et avec son opposé.</summary>
        private static double Remontee(int style, bool combat)
        {
            var pas = new Scene(3, V);
            for (int k = 0; k < 6; k++) pas.Ajouter(Scene.Pas(0.05, 40 + k), 0.52 + 0.38 * k, 0, 0, 0, 0, 1);
            var fond = combat ? Combat(false).Son : new Scene(3, V).Son;
            var plus = new float[fond.Length]; var moins = new float[fond.Length];
            for (int i = 0; i < fond.Length; i++) { plus[i] = fond[i] + pas.Son[i]; moins[i] = fond[i] - pas.Son[i]; }
            var a = Mesure.Traiter(new CompresseurPas(100, Scene.Fe, 1, true, style), plus, V);
            var b = Mesure.Traiter(new CompresseurPas(100, Scene.Fe, 1, true, style), moins, V);
            for (int i = 0; i < a.Length; i++) a[i] = (a[i] - b[i]) / 2;
            return Mesure.NiveauCanal(a, V, ArG, 0.5, 2.6) - Mesure.NiveauCanal(pas.Son, V, ArG, 0.5, 2.6);
        }

        [Theory]
        [InlineData(CompresseurPas.StyleNet, 5)]
        [InlineData(CompresseurPas.StylePuissant, 8)]
        public void Un_pas_derriere_est_remonte_pendant_un_combat_devant(int style, double minimum)
        {
            double calme = Remontee(style, false), combat = Remontee(style, true);
            Assert.True(combat >= minimum, "en combat " + combat.ToString("F1") + " dB, au calme " + calme.ToString("F1"));
        }

        [Theory]
        [InlineData(CompresseurPas.StyleNet)]
        [InlineData(CompresseurPas.StylePuissant)]
        public void L_echo_d_un_tir_derriere_ne_passe_pas_pour_un_pas(int style)
        {
            var s = Combat(true);
            var y = Mesure.Traiter(new CompresseurPas(100, Scene.Fe, 1, true, style), s.Son, V);
            double devant = Mesure.NiveauCanal(y, V, 0, 0.5, 2.6), derriere = Mesure.NiveauCanal(y, V, ArG, 0.5, 2.6);
            Assert.True(devant - derriere > 12, "l'écho derrière n'est plus qu'à " + (devant - derriere).ToString("F1") + " dB du tir");
        }
    }
}
