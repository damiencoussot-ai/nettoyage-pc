// Calibration de Pas boostés à l'oreille (src/Noyau/CalibrationOreille.cs).
using System;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class CalibrationEssais
    {
        /// <summary>Joueur simulé qui situe tous les pas au-dessus de son seuil, et aucun en dessous.</summary>
        private static CalibrationOreille Jouer(double seuilJoueur)
        {
            var c = new CalibrationOreille(7);
            for (int i = 0; i < 40 && !c.Fini; i++) c.Repondre(c.Niveau >= seuilJoueur ? c.Cote : 0);
            Assert.True(c.Fini);
            return c;
        }

        [Theory]
        [InlineData(-20, 130)]   // n'entend que les pas forts : Ultra
        [InlineData(-38, 100)]
        [InlineData(-46, 65)]
        [InlineData(-70, 35)]    // entend tout : Léger
        public void Force_conseillee_selon_le_seuil(double seuilJoueur, int force)
        {
            var c = Jouer(seuilJoueur);
            Assert.True(!c.Seuil.HasValue || c.Seuil.Value >= seuilJoueur);
            Assert.True(!c.Seuil.HasValue || c.Seuil.Value - CalibrationOreille.Pas < seuilJoueur || c.Seuil.Value - CalibrationOreille.Pas < CalibrationOreille.Plancher);
            Assert.Equal(force, CalibrationOreille.ForceConseillee(c.Seuil));
        }

        [Fact]
        public void Rien_entendu_des_le_debut_et_une_seule_erreur_toleree()
        {
            var c = new CalibrationOreille(1);
            c.Repondre(0); Assert.False(c.Fini);
            c.Repondre(0); Assert.True(c.Fini);
            Assert.Null(c.Seuil);
            Assert.Equal(130, CalibrationOreille.ForceConseillee(c.Seuil));
            // une erreur isolée (mauvais côté) ne termine pas le test
            c = new CalibrationOreille(2);
            c.Repondre(-c.Cote); Assert.False(c.Fini);
            c.Repondre(c.Cote); Assert.Equal(CalibrationOreille.Debut, c.Seuil);
        }

        [Fact]
        public void Son_du_bon_cote_au_bon_niveau_sans_saturer()
        {
            foreach (int cote in new[] { -1, 1 })
            {
                var s = CalibrationOreille.Son(-18, cote, 3);
                double g = 0, d = 0; float crete = 0;
                int a = (int)(0.7 * CalibrationOreille.Fe), b = (int)(0.84 * CalibrationOreille.Fe);
                for (int i = a; i < b; i++) { g += s[2 * i] * (double)s[2 * i]; d += s[2 * i + 1] * (double)s[2 * i + 1]; }
                foreach (var v in s) crete = Math.Max(crete, Math.Abs(v));
                Assert.True(cote < 0 ? g > 3 * d : d > 3 * g);   // bien d'un côté, fond compris
                Assert.InRange(crete, 0.1f, 0.2f);   // −18 dB ≈ 0,126 (plus le fond)
            }
            // le fond seul est au niveau voulu (−40 dB)
            var f = CalibrationOreille.Son(-200, 1, 4);
            double e = 0; int n0 = (int)(0.1 * CalibrationOreille.Fe), n1 = (int)(0.6 * CalibrationOreille.Fe);
            for (int i = 2 * n0; i < 2 * n1; i++) e += f[i] * (double)f[i];
            Assert.InRange(10 * Math.Log10(e / (2 * (n1 - n0))), -41.5, -38.5);
        }
    }
}
