// La planète en fond d'écran : la cadence tient dans son budget sur tous les PC, elle s'arrête quand des fenêtres la
// cachent, et ses images fixes ne sont plus recopiées à chaque dessin.
using System;
using System.Collections.Generic;
using System.Reflection;
using NettoyagePC.Nouveau.Planete;
using SkiaSharp;
using Xunit;

namespace Velox.Tests
{
    public class PlaneteLegere
    {
        private static Bureau.RECT R(int g, int h, int d, int b) { return new Bureau.RECT { Left = g, Top = h, Right = d, Bottom = b }; }

        [Fact]
        public void Trente_images_au_repos_soixante_sous_la_souris_quinze_sur_batterie()
        {
            var r = new RythmePlanete(60, 8, true);
            Assert.Equal(30, r.Cadence(false, false));
            Assert.Equal(60, r.Cadence(true, false));
            Assert.Equal(15, r.Cadence(true, true));
            Assert.Equal(15, new RythmePlanete(15, 4, false).Cadence(true, false));   // PC modeste
        }

        [Theory]
        [InlineData(4, 3.5)]
        [InlineData(24, 3.5)]
        [InlineData(32, 3.125)]   // un cœur
        public void Le_budget_ne_grandit_pas_avec_le_processeur(int coeurs, double budget) { Assert.Equal(budget, new RythmePlanete(60, coeurs, true).BudgetCpu, 5); }

        [Fact]
        public void Trop_lourd_la_bonne_cadence_tout_de_suite_et_le_dessin_allege()
        {
            var r = new RythmePlanete(60, 4, true);
            Assert.False(r.Mesurer(7, -1, 30));  // une mesure isolée ne change rien
            Assert.True(r.Mesurer(7, -1, 30));   // deux fois le budget à 30 images par seconde
            Assert.Equal(15, r.Plafond);
            Assert.True(r.Allege);
            r.Mesurer(1, -1, 15);                // allégée, elle tient mieux : remontée d'une marche à la fois
            Assert.Equal(20, r.Plafond);
            Assert.True(r.Allege);
        }

        [Fact]
        public void La_carte_graphique_compte_aussi_et_un_bon_pc_garde_tout()
        {
            var r = new RythmePlanete(60, 16, true);
            r.Mesurer(.2, 5, 30);
            Assert.Equal(60, r.Plafond); Assert.False(r.Allege);
            r.Mesurer(.2, 24, 30); r.Mesurer(.2, 24, 30);
            Assert.Equal(15, r.Plafond);
            var choisi = new RythmePlanete(30, 4, false);
            choisi.Mesurer(20, -1, 30); choisi.Mesurer(20, -1, 30);
            Assert.Equal(6, choisi.Plafond); Assert.False(choisi.Allege);   // profil choisi à la main : son aspect ne change pas
        }

        /// <summary>Relevé sur un PC à 24 fils (4480 × 1440) : 0,3 à 1,2 % du processeur suffisaient à la brider entre 10 et 30 images
        /// par seconde, dessin allégé.</summary>
        [Fact]
        public void Un_pc_puissant_garde_trente_images_et_tout_son_decor()
        {
            var r = new RythmePlanete(60, 24, true);
            foreach (var cpu in new[] { .9, 1.2, .3, 1.1, 1.2, .5, 1.2, 1.2, .4, 1.0, 1.2, 1.2 })
            {
                r.Mesurer(cpu, 2, 28);
                Assert.Equal(30, r.Cadence(false, false)); Assert.False(r.Allege);
            }
            // cadence déjà basse (démarrage, PC occupé) : le coût fixe par image ne doit pas l'y enfermer
            r.Mesurer(1.2, 2, 16); r.Mesurer(1.2, 2, 16);
            Assert.True(r.Cadence(false, false) >= 30); Assert.False(r.Allege);
        }

        [Fact]
        public void La_cadence_n_oscille_pas()
        {
            var r = new RythmePlanete(60, 4, true); int changements = 0;
            for (int i = 0; i < 300; i++)   // une demi-heure : 15 images tiennent, 20 jamais (le coût n'est pas proportionnel)
            {
                int f = r.Cadence(false, false);
                if (r.Mesurer(f >= 20 ? 5 : 1.5, -1, f)) changements++;
            }
            Assert.True(changements <= 24, changements + " changements");
        }

        [Fact]
        public void Cachee_seulement_si_les_fenetres_couvrent_vraiment_l_ecran()
        {
            var zone = R(0, 0, 1920, 1040);
            Assert.Equal(1, VuePlaneteLibre.Reste(zone, new Bureau.RECT[0]), 5);
            Assert.Equal(0, VuePlaneteLibre.Reste(zone, new[] { R(0, 0, 960, 1040), R(960, 0, 1920, 1040) }), 5);
            Assert.Equal(0, VuePlaneteLibre.Reste(zone, new[] { R(-8, -8, 1928, 1048) }), 5);
            Assert.Equal(.5, VuePlaneteLibre.Reste(zone, new[] { R(0, 0, 960, 1040), R(100, 100, 700, 700) }), 5);   // superposées : comptées une fois
            Assert.Equal(1, VuePlaneteLibre.Reste(zone, new[] { R(1920, 0, 3840, 1080) }), 5);   // autre écran
            Assert.True(VuePlaneteLibre.Opaque(0xC00000, 0));
            Assert.False(VuePlaneteLibre.Opaque(0xC00000, 0x80000));   // surcouche transparente
            Assert.False(VuePlaneteLibre.Opaque(0, 0));
        }

        private static ScenePlanete Scene(bool modeste, int heure)
        {
            var e = EtatPlanete.Exemple(); e.Modeste = modeste;
            var s = new ScenePlanete { Demo = true, Etat = e, HeureFigee = true, Maintenant = new DateTime(2026, 6, 13, heure, 0, 0) };
            s.Dimensionner(800, 450);
            return s;
        }
        private static SKBitmap Image(ScenePlanete s, string nom) { return (SKBitmap)typeof(ScenePlanete).GetField(nom, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(s); }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Le_ciel_et_le_sol_sont_gardes_d_une_image_a_l_autre(bool modeste)
        {
            var s = Scene(modeste, 14);
            using (var surface = SKSurface.Create(new SKImageInfo(800, 450)))
            {
                s.Image(surface.Canvas, 1 / 30f);
                var ciel = Image(s, "ciel"); var disque = Image(s, "disque");
                Assert.True(ciel.IsImmutable); Assert.True(disque.IsImmutable);
                for (int i = 0; i < 10; i++) s.Image(surface.Canvas, 1 / 30f);
                Assert.Same(ciel, Image(s, "ciel")); Assert.Same(disque, Image(s, "disque"));
                s.Maintenant = new DateTime(2026, 6, 13, 23, 30, 0);
                s.Image(surface.Canvas, 1 / 30f);
                if (modeste) Assert.NotSame(ciel, Image(s, "ciel")); else Assert.Same(ciel, Image(s, "ciel"));   // PC modeste : la nuit est peinte dans le ciel
            }
        }

        [Fact]
        public void Touchee_seulement_quand_la_souris_bouge_sur_elle()
        {
            var s = Scene(false, 14);
            using (var surface = SKSurface.Create(new SKImageInfo(800, 450))) s.Image(surface.Canvas, 1 / 30f);   // chacun prend sa place
            Assert.False(s.Touche);
            s.Survoler(2, 2);
            Assert.False(s.Touche);          // ciel vide
            s.Survoler(400, 238);
            Assert.True(s.Touche);
        }

        [Theory]
        [InlineData(30, 60, 2)] [InlineData(60, 60, 1)] [InlineData(15, 60, 4)] [InlineData(45, 60, 1)]
        [InlineData(30, 144, 5)] [InlineData(60, 144, 2)] [InlineData(30, 75, 3)] [InlineData(60, 75, 1)] [InlineData(30, 240, 8)]
        public void Une_image_dure_un_nombre_entier_de_tours_d_ecran(int voulues, double hz, int tours)
        {
            Assert.Equal(tours * 1000 / hz, BattementImages.Periode(voulues, hz), 6);
        }

        [Fact]
        public void Ecran_de_frequence_inconnue_ou_arrondie_par_Windows()
        {
            Assert.Equal(1000.0 / 30, BattementImages.Periode(30, 0), 6);
            Assert.Equal(1000.0 / 30, BattementImages.Periode(30, 1), 6);
            Assert.Equal(59.94, BattementImages.Vraie(59), 2);
            Assert.Equal(60, BattementImages.Vraie(60), 6);
        }
    }
}
