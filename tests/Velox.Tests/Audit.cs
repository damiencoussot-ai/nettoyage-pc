// Audit du 02/12/2026 : cas du même genre que la PR 41 (le son envoyé vers une sortie qui n'existe plus, un appareil perdu
// par son nom) et petits défauts trouvés dans les journaux d'un vrai PC.
using System.Collections.Generic;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class AuditEssais
    {
        const string Casque = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
        const string Cable = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
        const string HautParleurs = "{0.0.0.00000000}.{33333333-3333-3333-3333-333333333333}";
        const string Ecran = "{0.0.0.00000000}.{66666666-6666-6666-6666-666666666666}";
        const string Disparu = "{0.0.0.00000000}.{77777777-7777-7777-7777-777777777777}";

        static readonly List<string> Cables = new List<string> { Cable };
        static bool EstEcran(string id) { return id == Ecran; }

        // ---- couper « Pas boostés » : jamais une sortie disparue remise par défaut (le câble y restait, plus aucun son)

        [Fact]
        public void Couper_casque_branche_il_redevient_la_sortie()
        {
            var actives = new List<string> { Cable, Casque, HautParleurs };
            Assert.Equal(Casque, RetourCasque.SortieDeRetour(Casque, HautParleurs, actives, Cables, EstEcran));
        }

        [Fact]
        public void Couper_casque_absent_la_sortie_d_avant_est_remise()
        {
            var actives = new List<string> { Cable, HautParleurs };
            Assert.Equal(HautParleurs, RetourCasque.SortieDeRetour(Casque, HautParleurs, actives, Cables, EstEcran));
        }

        [Fact]
        public void Couper_casque_et_sortie_d_avant_absents_une_vraie_sortie_plutot_qu_un_ecran()
        {
            var actives = new List<string> { Cable, Ecran, HautParleurs };
            Assert.Equal(HautParleurs, RetourCasque.SortieDeRetour(Casque, Disparu, actives, Cables, EstEcran));
            // seul l'écran reste : mieux que le câble, qui ne mène plus nulle part
            Assert.Equal(Ecran, RetourCasque.SortieDeRetour(Casque, Disparu, new List<string> { Cable, Ecran }, Cables, EstEcran));
        }

        [Fact]
        public void Couper_jamais_le_cable_ni_rien_d_inventé()
        {
            Assert.Equal("", RetourCasque.SortieDeRetour(Casque, Cable, new List<string> { Cable }, Cables, EstEcran));
            Assert.Equal("", RetourCasque.SortieDeRetour("", "", new List<string>(), Cables, EstEcran));
            Assert.Equal("", RetourCasque.SortieDeRetour(null, null, null, null, null));
            // un test d'écran qui plante ne bloque pas le choix
            Assert.Equal(HautParleurs, RetourCasque.SortieDeRetour(Disparu, Disparu, new List<string> { Cable, HautParleurs }, Cables, id => throw new System.Exception()));
        }

        // ---- « Velox Studio » : seulement les sorties virtuelles, jamais un vrai casque (Voicemeeter, Discord, les jeux le perdraient)

        [Theory]
        [InlineData("CABLE Input (VB-Audio Virtual Cable)")]
        [InlineData("Velox Studio (VB-Audio Virtual Cable)")]
        [InlineData("CABLE-A Input (VB-Audio Cable A)")]
        [InlineData("Voicemeeter Input (VB-Audio Voicemeeter VAIO)")]
        [InlineData("Voicemeeter AUX Input (VB-Audio Voicemeeter AUX VAIO)")]
        public void Velox_Studio_permis_sur_une_sortie_virtuelle(string nom)
        {
            Assert.True(NomStudio.Renommable(nom));
        }

        [Theory]
        [InlineData("System (TC-HELICON GoXLR Mini)")]
        [InlineData("Casque (Arctis 7 Wireless)")]
        [InlineData("Velox Studio (TC-HELICON GoXLR Mini)")]
        [InlineData("2 - 27G2WG3 (AMD High Definition Audio Device)")]
        [InlineData("Haut-parleurs (Realtek(R) Audio)")]
        [InlineData("")]
        [InlineData(null)]
        public void Velox_Studio_refuse_sur_un_vrai_appareil(string nom)
        {
            Assert.False(NomStudio.Renommable(nom));
        }

        // ---- écoute du spectre : fermée par Windows à l'arrêt du PC, ce n'est pas un plantage

        [Fact]
        public void Ecoute_fermee_par_Windows_pas_comptee_comme_plantage()
        {
            Assert.False(EcouteDirecte.EstPlantage(1073807364));   // code noté 17 fois dans le journal d'un vrai PC, à chaque arrêt
            Assert.True(EcouteDirecte.EstPlantage(-1073741819));   // violation d'accès : un vrai plantage
            Assert.True(EcouteDirecte.EstPlantage(1));
        }
    }
}
