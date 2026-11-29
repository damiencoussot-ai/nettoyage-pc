// Voyant des pas de l'overlay (5.25) : quand « Pas boostés » remonte un pas, le bon côté s'allume (gauche, centre,
// droite) ; un tir, une explosion ou un son continu n'allument rien, et rien ne s'allume hors jeu (« seulement en jeu »).
using System.Collections.Generic;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Voyant
    {
        /// <summary>Un pas faible posé à 1 s sur un léger souffle ; renvoie la remontée relevée par côté et le seuil.</summary>
        private static double[] Relever(int style, int force, out double seuil, params double[] gains)
        {
            int canaux = gains.Length;
            var s = new Scene(2, canaux);
            s.AjouterSouffle(0.001, 3);
            s.Ajouter(Scene.Pas(0.01, 9), 1.0, gains);
            var comp = new CompresseurPas(force, Scene.Fe, 0, true, style);
            Mesure.Traiter(comp, s.Son, canaux);
            seuil = comp.SeuilVoyant;
            return (double[])comp.PasParCote.Clone();
        }

        [Fact]
        public void Cote_selon_l_ecart()
        {
            Assert.Equal(VoyantPas.Centre, VoyantPas.Cote(-30, -30));
            Assert.Equal(VoyantPas.Centre, VoyantPas.Cote(-30, -33));
            Assert.Equal(VoyantPas.Gauche, VoyantPas.Cote(-30, -30 - VoyantPas.EcartCote));
            Assert.Equal(VoyantPas.Droite, VoyantPas.Cote(-40, -20));
        }

        [Fact]
        public void Allume_un_court_instant()
        {
            Assert.False(VoyantPas.Allume(0, 5000));                                   // jamais de pas
            Assert.True(VoyantPas.Allume(10000, 10000));
            Assert.True(VoyantPas.Allume(10000, 10000 + VoyantPas.DureeAllume - 1));
            Assert.False(VoyantPas.Allume(10000, 10000 + VoyantPas.DureeAllume));
            Assert.False(VoyantPas.Allume(10000, 9000));                               // horloge d'avant : éteint
        }

        [Fact]
        public void Seuil_selon_le_reglage()
        {
            Assert.Equal(2, VoyantPas.Seuil(0), 9);
            Assert.Equal(VoyantPas.PartSeuil * 21.6, VoyantPas.Seuil(21.6), 9);
        }

        [Theory]
        [InlineData(CompresseurPas.StylePuissant, 35)] [InlineData(CompresseurPas.StylePuissant, 65)] [InlineData(CompresseurPas.StylePuissant, 130)]
        [InlineData(CompresseurPas.StyleNet, 65)] [InlineData(CompresseurPas.StyleNet, 100)]
        public void Pas_a_gauche_allume_la_gauche(int style, int force)
        {
            var r = Relever(style, force, out double seuil, 1, 0.15);
            Assert.True(r[VoyantPas.Gauche] >= seuil, $"gauche +{r[VoyantPas.Gauche]:F1} dB, seuil {seuil:F1}");
            Assert.True(r[VoyantPas.Droite] < seuil, $"droite +{r[VoyantPas.Droite]:F1} dB");
        }

        [Theory]
        [InlineData(CompresseurPas.StylePuissant, 65)] [InlineData(CompresseurPas.StyleNet, 65)]
        public void Pas_a_droite_allume_la_droite(int style, int force)
        {
            var r = Relever(style, force, out double seuil, 0.15, 1);
            Assert.True(r[VoyantPas.Droite] >= seuil, $"droite +{r[VoyantPas.Droite]:F1} dB, seuil {seuil:F1}");
            Assert.True(r[VoyantPas.Gauche] < seuil, $"gauche +{r[VoyantPas.Gauche]:F1} dB");
        }

        /// <summary>Un ennemi juste devant ou derrière (stéréo) : le centre s'allume, pas les côtés.</summary>
        [Theory]
        [InlineData(CompresseurPas.StylePuissant, 65)] [InlineData(CompresseurPas.StyleNet, 65)] [InlineData(CompresseurPas.StyleNet, 130)]
        public void Pas_au_centre_allume_le_centre(int style, int force)
        {
            var r = Relever(style, force, out double seuil, 1, 1);
            Assert.True(r[VoyantPas.Centre] >= seuil, $"centre +{r[VoyantPas.Centre]:F1} dB, seuil {seuil:F1}");
            Assert.True(r[VoyantPas.Gauche] < seuil && r[VoyantPas.Droite] < seuil, $"côtés +{r[VoyantPas.Gauche]:F1} / +{r[VoyantPas.Droite]:F1} dB");
        }

        /// <summary>7.1 : un pas dans l'arrière gauche allume la gauche.</summary>
        [Fact]
        public void Septun_arriere_gauche()
        {
            var r = Relever(CompresseurPas.StylePuissant, 65, out double seuil, 0.1, 0.02, 0, 0, 1, 0.1, 0.3, 0.05);
            Assert.True(r[VoyantPas.Gauche] >= seuil, $"gauche +{r[VoyantPas.Gauche]:F1} dB, seuil {seuil:F1}");
            Assert.True(r[VoyantPas.Droite] < seuil);
        }

        /// <summary>Tirs forts, explosion sourde et souffle continu : aucun voyant (ce ne sont pas des pas remontés).</summary>
        [Theory]
        [InlineData(CompresseurPas.StylePuissant)] [InlineData(CompresseurPas.StyleNet)]
        public void Tirs_et_fond_n_allument_rien(int style)
        {
            var s = new Scene(3);
            s.AjouterSouffle(0.02, 5);
            for (double t = 0.5; t < 2.5; t += 0.15) s.Ajouter(Scene.Tir(0.6, (int)(t * 100)), t, 1, 0.3);
            s.AjouterSinus(60, 0.3);
            var comp = new CompresseurPas(65, Scene.Fe, 0, true, style);
            Mesure.Traiter(comp, s.Son, 2);
            for (int k = 0; k < 3; k++) Assert.True(comp.PasParCote[k] < comp.SeuilVoyant, $"voyant {k} : +{comp.PasParCote[k]:F1} dB (seuil {comp.SeuilVoyant:F1})");
        }

        /// <summary>« Seulement en jeu », hors jeu : le son passe tel quel, aucun voyant.</summary>
        [Fact]
        public void Hors_jeu_rien()
        {
            var s = new Scene(2);
            s.AjouterSouffle(0.001, 3);
            s.Ajouter(Scene.Pas(0.01, 9), 1.0, 1, 0.15);
            var comp = new CompresseurPas(65, Scene.Fe, 0, true, CompresseurPas.StylePuissant) { MelangeCible = 0 };
            Mesure.Traiter(comp, s.Son, 2);
            for (int k = 0; k < 3; k++) Assert.True(comp.PasParCote[k] < comp.SeuilVoyant);
        }

        [Fact]
        public void Publier_remet_a_zero()
        {
            var r = new double[] { 9, 1, 0 };
            VoyantPas.Publier(r, 5);   // hors Windows : rien n'est partagé, mais le relevé repart de zéro
            Assert.Equal(new double[] { 0, 0, 0 }, r);
            Assert.Equal(new bool[3], VoyantPas.Lire());
        }

        [Fact]
        public void Overlay_etat_de_pas_boostes()
        {
            var r = new ReglagesMoteurSon { Force = 65 };
            Assert.False(EtatPas.Depuis(r, null).Actif);                              // coupé : rien dans l'overlay
            r.Actif = true;
            var e = EtatPas.Depuis(r, new MoteurSon.EtatMoteur { Marche = true, Jeu = true });
            Assert.True(e.Actif && e.Traite);
            Assert.Equal(Langue.T("Fort").ToUpperInvariant(), e.Texte);
            e = EtatPas.Depuis(r, new MoteurSon.EtatMoteur { Marche = true, Jeu = false });
            Assert.True(e.Actif && !e.Traite);                                         // seulement en jeu, aucun jeu : pas de voyant
            e = EtatPas.Depuis(r, new MoteurSon.EtatMoteur { Marche = false, Erreur = "casque débranché" });
            Assert.True(e.Erreur && !e.Traite);
            // réglage propre au jeu en cours
            r.ParJeuActif = true; r.ParJeu["cod"] = new[] { 130, 0 };
            e = EtatPas.Depuis(r, new MoteurSon.EtatMoteur { Marche = true, Jeu = true, JeuCle = "cod" });
            Assert.Equal(Langue.T("Ultra").ToUpperInvariant(), e.Texte);
        }

        [Fact]
        public void Voyant_allume_de_base_et_retenu()
        {
            Assert.True(Parametres.Depuis(null).OverlayVoyantPas);
            Assert.True(Parametres.Depuis(new Dictionary<string, object>()).OverlayVoyantPas);
            Assert.False(Parametres.Depuis(new Dictionary<string, object> { { "OverlayVoyantPas", false } }).OverlayVoyantPas);
        }
    }
}
