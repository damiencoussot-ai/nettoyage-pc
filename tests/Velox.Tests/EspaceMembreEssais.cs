using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    /// <summary>Espace membre (rubrique Premium) : réglages montrés, démo dessinée, nombre de PC de la licence.</summary>
    public class EspaceMembreEssais
    {
        [Fact]
        public void Reglages_du_jeu_puis_le_general()
        {
            var m = new ReglagesMoteurSon();
            m.ParJeu["fortnite"] = new[] { 100, 1, 0, 1 };
            m.ParJeu["cod"] = new[] { 65, 2, 1, 0 };
            var l = EspaceMembre.Reglages(m);
            Assert.Equal(new[] { "cod", "fortnite", "" }, l.Select(x => x.Jeu));
            Assert.Equal(65, l[0].Reglage.Force); Assert.Equal(2, l[0].Reglage.Arme); Assert.Equal(1, l[0].Reglage.Style); Assert.False(l[0].Reglage.MesPas);
            Assert.Equal(m.Force, l[2].Reglage.Force);
            Assert.Equal("Tous les autres jeux", l[2].Nom);
        }

        [Fact]
        public void Un_reglage_par_jeu_coupe_ne_montre_que_le_general()
        {
            var m = new ReglagesMoteurSon { ParJeuActif = false };
            m.ParJeu["cod"] = new[] { 65, 2, 1, 0 };
            var l = EspaceMembre.Reglages(m);
            Assert.Single(l);
            Assert.Equal("Tous tes jeux", l[0].Nom);
        }

        [Fact]
        public void Cretes_des_vraies_valeurs()
        {
            var c = EspaceMembre.Cretes(new[] { 0.1f, -0.4f, 0.2f, 0f, 0f, 0f, 0.9f, 0f }, 2);
            Assert.Equal(new[] { 0.4f, 0.9f }, c);
            Assert.Equal(new float[3], EspaceMembre.Cretes(null, 3));
        }

        [Fact]
        public void La_demo_remonte_les_pas_et_retient_l_explosion()
        {
            // ce que la page affiche en gros doit rester vrai avec le réglage de base
            var r = DemoPas.Preparer(ReglagesMoteurSon.ForceDeBase, 1, ReglagesMoteurSon.StyleDeBase);
            Assert.True(r.GainPas > 6, "pas " + r.GainPas);
            Assert.True(r.GainExplosion < -2, "explosion " + r.GainExplosion);
        }

        static Dictionary<string, object> Reponse(object n)
        {
            return new Dictionary<string, object> { { "license_key", new Dictionary<string, object> { { "activation_usage", n } } } };
        }

        [Fact]
        public void Nombre_de_pc_retenu_et_garde_sans_reponse()
        {
            var e = new Dictionary<string, object> { { "type", "boutique" } };
            Licence.NoterPc(e, Reponse(2L));
            Assert.Equal(2L, Json.Long(e, "pc"));
            Licence.NoterPc(e, new Dictionary<string, object>());
            Licence.NoterPc(e, Reponse(0L));
            Assert.Equal(2L, Json.Long(e, "pc"));
        }
    }
}
