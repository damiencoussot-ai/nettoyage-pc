// « Velox Studio » choisi dans le jeu (27/12/2026) : couper Pas boostés ne coupe pas le son du jeu, et Pas boostés allumé
// traite exactement comme avant.
using System;
using System.Collections.Generic;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class VeloxStudio
    {
        /// <summary>7.1 dans un casque stéréo : niveau de l'avant inchangé, côtés entiers, jamais de dépassement ni de saut.</summary>
        [Fact]
        public void Le_7_1_reuni_en_stereo_garde_niveau_et_cote()
        {
            var t = new float[8 * 480]; var r = new float[960]; float gain = 1;
            foreach (int voie in new[] { 0, 1, 4, 5, 6, 7 })
            {
                Array.Clear(t, 0, t.Length); for (int i = 0; i < 480; i++) t[8 * i + voie] = 0.5f;
                MoteurSon.ReunirStereo(t, 480, 8, r, 48000, ref gain);
                Assert.Equal(1f, gain, 4); Assert.Equal(voie % 2 == 0 ? 0.5f : 0f, r[700], 4); Assert.Equal(voie % 2 == 0 ? 0f : 0.5f, r[701], 4);
            }
            // tout à fond : 440 Hz sur les huit voies
            float avant = 0;
            for (int p = 0; p < 20; p++)
            {
                for (int i = 0; i < 480; i++) for (int c = 0; c < 8; c++) t[8 * i + c] = (float)Math.Sin(2 * Math.PI * 440 * (p * 480 + i) / 48000);
                MoteurSon.ReunirStereo(t, 480, 8, r, 48000, ref gain);
                for (int i = 0; i < 480; i++) { Assert.InRange(r[2 * i], -0.981f, 0.981f); Assert.True(Math.Abs(r[2 * i] - avant) < 0.25f); avant = r[2 * i]; }
            }
            Array.Clear(t, 0, t.Length);
            for (int p = 0; p < 100; p++) MoteurSon.ReunirStereo(t, 480, 8, r, 48000, ref gain);
            Assert.Equal(1f, gain, 3);
        }

        private const string Cable = "{0.0.0.00000000}.{aaaaaaaa-0000-0000-0000-000000000001}";
        private const string EntreeCable = "{0.0.1.00000000}.{aaaaaaaa-0000-0000-0000-000000000002}";
        private const string Casque = "{0.0.0.00000000}.{bbbbbbbb-0000-0000-0000-000000000001}";
        private const string Enceintes = "{0.0.0.00000000}.{cccccccc-0000-0000-0000-000000000001}";
        private const string Ecran = "{0.0.0.00000000}.{dddddddd-0000-0000-0000-000000000001}";
        private const string Vm = "{0.0.0.00000000}.{eeeeeeee-0000-0000-0000-000000000001}";
        private static readonly string[] Toutes = { Cable, Casque, Enceintes, Ecran, Vm };

        private static string Relais(string destination, string defaut, params string[] actives)
        {
            return RetourCasque.SortieDuRelais(destination, defaut, actives.Length > 0 ? actives : Toutes, new[] { Cable }, id => id == Ecran, id => id == Vm);
        }

        [Fact]
        public void Le_relais_est_garde_dans_les_reglages_et_absent_des_anciens()
        {
            Assert.True(ReglagesMoteurSon.Lire(new ReglagesMoteurSon { Relais = true }.Json()).Relais);
            var ancien = ReglagesMoteurSon.Lire("{\"Actif\":false,\"Force\":65}");
            Assert.False(ancien.Relais); Assert.False(ancien.Tourne);
        }

        [Theory]
        [InlineData(true, true, true, true)]
        [InlineData(true, true, false, false)]
        [InlineData(true, false, false, true)]
        [InlineData(true, false, true, true)]
        public void Pas_boostes_allume_traite_comme_avant(bool actif, bool jeuxSeulement, bool jeu, bool traite)
        {
            foreach (bool relais in new[] { false, true })
                Assert.Equal(traite, new ReglagesMoteurSon { Actif = actif, Relais = relais, JeuxSeulement = jeuxSeulement }.Traite(jeu));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Pas_boostes_coupe_le_moteur_tourne_sans_rien_traiter(bool jeuxSeulement)
        {
            var r = new ReglagesMoteurSon { Actif = false, Relais = true, JeuxSeulement = jeuxSeulement };
            Assert.True(r.Tourne);
            Assert.False(r.Traite(true)); Assert.False(r.Traite(false));
        }

        /// <summary>Son transmis tel quel : « sans Velox » et « avec Velox » seraient identiques, aucune mort n'est gardée.</summary>
        [Theory]
        [InlineData(true, false, true, true)]
        [InlineData(true, true, true, true)]
        [InlineData(false, true, true, false)]
        [InlineData(true, false, false, false)]
        public void Pas_boostes_coupe_aucune_mort_n_est_gardee(bool actif, bool relais, bool mort, bool garde)
        {
            Assert.Equal(garde, new ReglagesMoteurSon { Actif = actif, Relais = relais, Mort = mort }.GardeLesMorts);
        }

        /// <summary>VB-Cable a deux sorties sous Windows 10 et 11 : le nom va à celle qui se règle en 7.1, même si l'autre s'appelle
        /// déjà « Velox Studio » (nom d'origine gardé) ou si sa forme est illisible.</summary>
        [Theory]
        [InlineData(1, "CABLE Input (VB-Audio Virtual Cable)", 0)]
        [InlineData(-1, "CABLE Input (VB-Audio Virtual Cable)", 0)]
        [InlineData(-1, "CABLE-A Input (VB-Audio Cable A)", 0)]
        [InlineData(1, "Velox Studio (VB-Audio Virtual Cable)", 0)]
        [InlineData(-1, "Velox Studio (VB-Audio Virtual Cable)", 1)]
        [InlineData(2, "Velox Studio (VB-Audio Virtual Cable)", 2)]
        [InlineData(2, "CABLE In 16 Ch (VB-Audio Virtual Cable)", 2)]
        [InlineData(-1, "CABLE In 16ch", 2)]
        public void Le_cable_reglable_en_7_1_passe_en_premier(int forme, string origine, int rang)
        {
            Assert.Equal(rang, MoteurSon.RangCable(forme, origine));
        }

        [Fact]
        public void La_sortie_par_defaut_ne_change_qu_entre_les_deux_sorties_du_meme_cable()
        {
            var l = new List<CableVirtuel> { new CableVirtuel { Sortie = Cable, Entree = EntreeCable }, new CableVirtuel { Sortie = Vm, Entree = EntreeCable }, new CableVirtuel { Sortie = Ecran, Entree = "autre" } };
            Assert.True(MoteurSon.AutreSortieDuCable(l, Vm, Cable));
            Assert.False(MoteurSon.AutreSortieDuCable(l, Cable, Cable));
            Assert.False(MoteurSon.AutreSortieDuCable(l, Casque, Cable));
            Assert.False(MoteurSon.AutreSortieDuCable(l, Ecran, Cable));
        }

        [Theory]
        [InlineData(8, 2, 8)]
        [InlineData(6, 2, 6)]
        [InlineData(2, 8, 2)]
        [InlineData(8, 8, 0)]
        [InlineData(0, 2, 0)]
        [InlineData(8, 0, 0)]
        [InlineData(16, 2, 0)]
        public void L_entree_du_cable_prend_autant_de_voies_que_sa_sortie(int sortie, int entree, int voulus)
        {
            Assert.Equal(voulus, MoteurSon.CanauxVoulus(sortie, entree));
        }

        [Fact]
        public void Le_mode_tournoi_n_empeche_pas_de_garder_Velox_Studio_branche()
        {
            Assert.Equal(new ReglagesMoteurSon { Actif = true }.SignatureSon(), new ReglagesMoteurSon { Relais = true }.SignatureSon());
        }

        [Fact]
        public void Fin_de_Premium_ne_coupe_pas_en_boucle_le_relais()
        {
            Assert.False(MoteurSon.CouperSansPremium(false, false, new ReglagesMoteurSon { Relais = true }));
        }

        [Fact]
        public void Le_relais_suit_la_sortie_ecoutee()
        {
            Assert.Equal(Casque, Relais(Casque, Casque));
            Assert.Equal(Enceintes, Relais(Casque, Enceintes));
        }

        [Fact]
        public void Le_relais_ne_joue_jamais_dans_le_cable_ni_dans_Voicemeeter()
        {
            Assert.Equal(Casque, Relais(Casque, Cable));
            Assert.Equal(Casque, Relais(Casque, Vm));
            Assert.Equal(Casque, Relais(Casque, ""));
        }

        [Fact]
        public void Le_relais_ne_part_pas_vers_l_ecran_tant_que_le_casque_est_la()
        {
            Assert.Equal(Casque, Relais(Casque, Ecran));
            Assert.Equal(Ecran, Relais(Casque, Ecran, Cable, Ecran));
        }

        [Fact]
        public void Casque_absent_et_rien_d_autre_le_relais_l_attend()
        {
            Assert.Equal(Casque, Relais(Casque, Cable, Cable));
        }

        private static ReleveAudioJeu Releve(string nomCable, bool actif, bool relais)
        {
            var v = new ReleveAudioJeu { Moteur = new ReglagesMoteurSon { Actif = actif, Relais = relais } };
            v.Cables.Add(new CableVirtuel { Nom = "VB-Cable", Sortie = Cable, Entree = EntreeCable });
            v.Windows.Add(new SortieWindows { Id = Cable, Nom = nomCable });
            return v;
        }

        [Fact]
        public void La_carte_dit_ou_en_est_Velox_Studio()
        {
            const string nomme = "Velox Studio (VB-Audio Virtual Cable)", brut = "CABLE Input (VB-Audio Virtual Cable)";
            Assert.Equal(AudioJeu5.EtatStudio.SansCable, AudioJeu5.LireStudio(new ReleveAudioJeu()));
            Assert.Equal(AudioJeu5.EtatStudio.ANommer, AudioJeu5.LireStudio(Releve(brut, true, false)));
            Assert.Equal(AudioJeu5.EtatStudio.Branche, AudioJeu5.LireStudio(Releve(nomme, true, false)));
            Assert.Equal(AudioJeu5.EtatStudio.SonNormal, AudioJeu5.LireStudio(Releve(nomme, false, true)));
            Assert.Equal(AudioJeu5.EtatStudio.Debranche, AudioJeu5.LireStudio(Releve(nomme, false, false)));
        }
    }
}
