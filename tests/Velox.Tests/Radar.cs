// Radar des pas de l'overlay (5.26) : direction d'un pas d'après les voies du son (360° en 5.1 / 7.1, gauche / droite
// en stéréo), point plus près du centre quand le pas est fort, rien pour les tirs ni pour tes propres pas, et passage
// du moteur à l'overlay par l'anneau de mémoire partagée.
using System;
using System.Collections.Generic;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Radar
    {
        private static double[] P(params double[] v) { return v; }

        /// <summary>Un pas faible posé à 1 s sur un léger souffle, gains par voie ; renvoie le pas relevé pour le radar.</summary>
        private static PointRadar Relever(out double seuil, bool bouge, params double[] gains)
        {
            int canaux = gains.Length;
            var s = new Scene(2, canaux);
            s.AjouterSouffle(0.001, 3);
            s.Ajouter(Scene.Pas(0.01, 9), 1.0, gains);
            var comp = new CompresseurPas(65, Scene.Fe, 0, true, CompresseurPas.StylePuissant) { JoueurBouge = bouge };
            Mesure.Traiter(comp, s.Son, canaux);
            seuil = comp.SeuilVoyant;
            return comp.PasRadar;
        }

        private static void Pres(double attendu, double angle, double tolerance)
        {
            Assert.True(RadarPas.Ecart(attendu, angle) <= tolerance, $"angle {angle:F1}°, attendu {attendu}° à {tolerance}° près");
        }

        // ------------------------------------------------------------ direction d'après les voies

        [Fact]
        public void Stereo_gauche_centre_droite()
        {
            Assert.True(RadarPas.Direction(P(1, 1), 2, out double a, out _)); Pres(0, a, 0.01);
            Assert.True(RadarPas.Direction(P(1, 0), 2, out a, out _)); Pres(-90, a, 0.01);
            Assert.True(RadarPas.Direction(P(0, 1), 2, out a, out _)); Pres(90, a, 0.01);
            Assert.True(RadarPas.Direction(P(1, 0.1), 2, out a, out double n)); Assert.True(a < -45 && n > 0.5, $"{a:F1}° netteté {n:F2}");
            Assert.False(RadarPas.Direction(P(0, 0), 2, out _, out _));
        }

        [Fact]
        public void Septun_chaque_voie_a_sa_place()
        {
            // ordre Windows : avant G, avant D, centre, caisson, arrière G, arrière D, côté G, côté D
            var attendus = new[] { -30.0, 30, 0, double.NaN, -150, 150, -90, 90 };
            for (int c = 0; c < 8; c++)
            {
                var p = new double[8]; p[c] = 1;
                bool ok = RadarPas.Direction(p, 8, out double a, out double n);
                if (double.IsNaN(attendus[c])) { Assert.False(ok, "le caisson de basses n'a pas de direction"); continue; }
                Assert.True(ok); Pres(attendus[c], a, 0.01); Assert.Equal(1, n, 6);
            }
            // entre deux voies : entre leurs deux places
            Assert.True(RadarPas.Direction(P(0, 0, 0, 0, 1, 0, 1, 0), 8, out double m, out _)); Pres(-120, m, 0.01);
            Assert.True(RadarPas.Direction(P(1, 1, 0, 0, 0, 0, 0, 0), 8, out m, out _)); Pres(0, m, 0.01);
            Assert.True(RadarPas.Direction(P(0, 0, 0, 0, 1, 1, 0, 0), 8, out m, out _)); Pres(180, m, 0.01);
        }

        [Fact]
        public void Cinqun_et_quadri()
        {
            Assert.True(RadarPas.Direction(P(0, 0, 0, 0, 1, 0), 6, out double a, out _)); Pres(-110, a, 0.01);
            Assert.True(RadarPas.Direction(P(0, 0, 0, 0, 0, 1), 6, out a, out _)); Pres(110, a, 0.01);
            Assert.True(RadarPas.Direction(P(0, 0, 0, 1), 4, out a, out _)); Pres(135, a, 0.01);
            Assert.False(RadarPas.Direction(P(1, 1, 1), 3, out _, out _));   // nombre de voies inconnu
        }

        [Fact]
        public void Ecart_entre_angles()
        {
            Assert.Equal(0, RadarPas.Ecart(10, 10), 9);
            Assert.Equal(20, RadarPas.Ecart(170, -170), 9);
            Assert.Equal(180, RadarPas.Ecart(0, 180), 9);
            Assert.Equal(60, RadarPas.Ecart(-30, 30), 9);
        }

        [Fact]
        public void Fort_plus_pres_que_faible()
        {
            Assert.True(RadarPas.Rayon(-25) < RadarPas.Rayon(-40));
            Assert.True(RadarPas.Rayon(-40) < RadarPas.Rayon(-55));
            Assert.Equal(RadarPas.Rayon(-90), RadarPas.Rayon(RadarPas.NiveauLoin), 9);   // jamais hors de la carte
            Assert.True(RadarPas.Rayon(RadarPas.NiveauLoin) <= 1 && RadarPas.Rayon(0) >= 0.2);
            // arrière droite en 7.1 : en bas à droite ; stéréo : sur l'axe gauche / droite seulement
            RadarPas.Position(new PointRadar { Angle = 150, Niveau = -40 }, out double x, out double y);
            Assert.True(x > 0 && y < 0);
            RadarPas.Position(new PointRadar { Angle = -90, Niveau = -40, Stereo = true }, out x, out y);
            Assert.True(x < 0); Assert.Equal(0, y, 9);
        }

        [Fact]
        public void Point_qui_s_efface()
        {
            Assert.Equal(0, RadarPas.Opacite(0, 5000), 9);
            Assert.Equal(1, RadarPas.Opacite(5000, 5100), 9);
            double o = RadarPas.Opacite(5000, 5000 + RadarPas.DureeVisible / 2);
            Assert.True(o > 0 && o < 1);
            Assert.Equal(0, RadarPas.Opacite(5000, 5000 + RadarPas.DureeVisible), 9);
            Assert.Equal(0, RadarPas.Opacite(5000, 4000), 9);   // horloge d'avant
        }

        // ------------------------------------------------------------ moteur : pas réels dans une scène

        [Fact]
        public void Septun_pas_arriere_droite()
        {
            var p = Relever(out double seuil, false, 0, 0.05, 0, 0, 0.1, 1, 0, 0.3);
            Assert.True(p.Force >= seuil, $"remontée +{p.Force:F1} dB, seuil {seuil:F1}");
            Assert.False(p.Stereo);
            Pres(150, p.Angle, 25);
        }

        [Fact]
        public void Septun_pas_avant_gauche()
        {
            var p = Relever(out double seuil, false, 1, 0.1, 0.2, 0, 0.05, 0, 0.2, 0);
            Assert.True(p.Force >= seuil, $"remontée +{p.Force:F1} dB, seuil {seuil:F1}");
            Pres(-30, p.Angle, 25);
        }

        [Fact]
        public void Septun_pas_derriere()
        {
            var p = Relever(out double seuil, false, 0, 0, 0, 0, 1, 1, 0.1, 0.1);
            Assert.True(p.Force >= seuil);
            Pres(180, p.Angle, 20);   // en 7.1, derrière n'est plus confondu avec devant
        }

        [Fact]
        public void Cinqun_pas_arriere_gauche()
        {
            var p = Relever(out double seuil, false, 0.1, 0, 0, 0, 1, 0.05);
            Assert.True(p.Force >= seuil);
            Pres(-110, p.Angle, 25);
        }

        [Fact]
        public void Stereo_pas_a_gauche_et_au_centre()
        {
            var p = Relever(out double seuil, false, 1, 0.15);
            Assert.True(p.Force >= seuil && p.Stereo);
            Assert.True(p.Angle < -45, $"angle {p.Angle:F1}°");
            p = Relever(out seuil, false, 1, 1);
            Assert.True(p.Force >= seuil && p.Stereo);
            Pres(0, p.Angle, 15);   // devant OU derrière : la barre traverse la carte
        }

        /// <summary>Tes propres pas (au centre, pendant que tu bouges) ne vont pas sur le radar ; un ennemi sur le côté, si.</summary>
        [Fact]
        public void Tes_pas_hors_du_radar()
        {
            var p = Relever(out double seuil, true, 0, 0, 1, 0, 0, 0, 0, 0);       // 7.1 : voie centrale
            Assert.True(p.Force < seuil, $"tes pas : +{p.Force:F1} dB");
            p = Relever(out seuil, false, 0, 0, 1, 0, 0, 0, 0, 0);                 // immobile : un ennemi juste devant
            Assert.True(p.Force >= seuil); Pres(0, p.Angle, 10);
            p = Relever(out seuil, true, 0, 0, 0, 0, 0.1, 0, 1, 0.05);             // tu bouges, ennemi à gauche : gardé
            Assert.True(p.Force >= seuil); Pres(-90, p.Angle, 25);
            p = Relever(out seuil, true, 1, 1);                                     // stéréo : son mono au centre
            Assert.True(p.Force < seuil, $"tes pas (stéréo) : +{p.Force:F1} dB");
        }

        [Theory]
        [InlineData(2)] [InlineData(8)]
        public void Tirs_et_fond_rien_sur_le_radar(int canaux)
        {
            var s = new Scene(3, canaux);
            s.AjouterSouffle(0.02, 5);
            var g = new double[canaux]; g[0] = 1; g[1] = 0.3;
            for (double t = 0.5; t < 2.5; t += 0.15) s.Ajouter(Scene.Tir(0.6, (int)(t * 100)), t, g);
            s.AjouterSinus(60, 0.3);
            var comp = new CompresseurPas(65, Scene.Fe, 0, true, CompresseurPas.StylePuissant);
            Mesure.Traiter(comp, s.Son, canaux);
            Assert.True(comp.PasRadar.Force < comp.SeuilVoyant, $"+{comp.PasRadar.Force:F1} dB (seuil {comp.SeuilVoyant:F1})");
        }

        [Fact]
        public void Hors_jeu_rien()
        {
            var s = new Scene(2, 8);
            s.AjouterSouffle(0.001, 3);
            s.Ajouter(Scene.Pas(0.01, 9), 1.0, 0, 0, 0, 0, 0, 1, 0, 0.3);
            var comp = new CompresseurPas(65, Scene.Fe, 0, true, CompresseurPas.StylePuissant) { MelangeCible = 0 };
            Mesure.Traiter(comp, s.Son, 8);
            Assert.True(comp.PasRadar.Force < comp.SeuilVoyant);
        }

        // ------------------------------------------------------------ du moteur à l'overlay

        [Fact]
        public void Anneau_aller_retour()
        {
            var a = AnneauRadar.EnMemoire();
            Assert.Empty(a.Lire(10000));
            a.Ecrire(new PointRadar { Instant = 10000, Angle = 150.5, Niveau = -41.25, Nettete = 0.8, Stereo = false });
            a.Ecrire(new PointRadar { Instant = 10100, Angle = -60, Niveau = -30, Nettete = 0.5, Stereo = true });
            var l = a.Lire(10200);
            Assert.Equal(2, l.Length);
            Assert.Equal(10000, l[0].Instant); Assert.Equal(150.5, l[0].Angle, 3); Assert.Equal(-41.25, l[0].Niveau, 3); Assert.Equal(0.8, l[0].Nettete, 3); Assert.False(l[0].Stereo);
            Assert.True(l[1].Stereo); Assert.Equal(-60, l[1].Angle, 3);
            // effacés après DureeVisible
            Assert.Single(a.Lire(10000 + RadarPas.DureeVisible + 50));
            Assert.Empty(a.Lire(10100 + RadarPas.DureeVisible));
        }

        [Fact]
        public void Anneau_garde_les_derniers()
        {
            var a = AnneauRadar.EnMemoire();
            for (int k = 0; k < RadarPas.Places + 10; k++) a.Ecrire(new PointRadar { Instant = 1000 + k, Angle = k, Niveau = -40 });
            var l = a.Lire(1000 + RadarPas.Places + 10);
            Assert.Equal(RadarPas.Places, l.Length);
            Assert.Equal(10, l[0].Angle, 3);                                  // les 10 plus anciens remplacés
            Assert.Equal(RadarPas.Places + 9, l[l.Length - 1].Angle, 3);
        }

        [Fact]
        public void Un_point_par_pas_au_plus()
        {
            RadarPas.Oublier();
            var a = AnneauRadar.EnMemoire();
            var c = new PointRadar { Force = 9, Angle = 30, Niveau = -40 };
            RadarPas.Publier(ref c, 5, 100000, a);
            Assert.Equal(0, c.Force, 9);                                       // relevé remis à zéro
            Assert.Single(a.Lire(100000));
            // 30 ms plus tard : trop tôt, gardé en attente (le plus fort des deux)
            c = new PointRadar { Force = 7, Angle = 60, Niveau = -40 }; RadarPas.Publier(ref c, 5, 100030, a);
            c = new PointRadar { Force = 12, Angle = 90, Niveau = -35 }; RadarPas.Publier(ref c, 5, 100050, a);
            Assert.Single(a.Lire(100050));
            // trop faible : jamais publié
            c = new PointRadar { Force = 3, Angle = -90, Niveau = -50 }; RadarPas.Publier(ref c, 5, 100080, a);
            var l = a.Lire(100080);
            Assert.Equal(2, l.Length);
            Assert.Equal(90, l[1].Angle, 3); Assert.Equal(100050, l[1].Instant);
            c = default(PointRadar); RadarPas.Publier(ref c, 5, 100300, a);
            Assert.Equal(2, a.Lire(100300).Length);
            RadarPas.Oublier();
        }

        [Fact]
        public void Lire_sans_windows_rien()
        {
            if (OperatingSystem.IsWindows()) return;
            Assert.Empty(RadarPas.Lire());
            var c = new PointRadar { Force = 9 };
            RadarPas.Publier(ref c, 5);   // rien n'est partagé, mais le relevé repart de zéro
            Assert.Equal(0, c.Force, 9);
            RadarPas.Oublier();
        }

        [Fact]
        public void Radar_coupe_de_base_et_retenu()
        {
            Assert.False(Parametres.Depuis(null).OverlayRadarPas);
            Assert.False(Parametres.Depuis(new Dictionary<string, object>()).OverlayRadarPas);
            Assert.True(Parametres.Depuis(new Dictionary<string, object> { { "OverlayRadarPas", true } }).OverlayRadarPas);
        }

        [Fact]
        public void Overlay_sait_le_nombre_de_voies()
        {
            var r = new ReglagesMoteurSon { Force = 65, Actif = true };
            var e = EtatPas.Depuis(r, new MoteurSon.EtatMoteur { Marche = true, Jeu = true, Canaux = 8 });
            Assert.Equal(8, e.Canaux);
            Assert.False(RadarPas.EstStereo(new PointRadar[0], 8));
            Assert.True(RadarPas.EstStereo(new PointRadar[0], 2));
            Assert.True(RadarPas.EstStereo(null, 0));
            Assert.True(RadarPas.EstStereo(new[] { new PointRadar { Instant = 1, Stereo = true } }, 8));   // le dernier pas reçu fait foi
        }
    }
}
