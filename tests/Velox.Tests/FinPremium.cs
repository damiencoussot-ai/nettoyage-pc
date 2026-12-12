// Audit du 12/12/2026 : « Pas boostés » (Premium) restait allumé, et relancé à chaque ouverture de Velox, après la fin de
// Premium ; la page verrouillée n'offrait aucun moyen de le couper. Il est maintenant coupé (casque remis par défaut).
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class FinPremiumEssais
    {
        static ReglagesMoteurSon Allume() { return new ReglagesMoteurSon { Actif = true }; }

        [Fact]
        public void Sans_Premium_Pas_boostes_allume_est_coupe()
        {
            Assert.True(MoteurSon.CouperSansPremium(false, false, Allume()));
        }

        [Fact]
        public void Avec_Premium_rien_ne_change()
        {
            Assert.False(MoteurSon.CouperSansPremium(true, false, Allume()));
        }

        [Fact]
        public void Deja_coupe_rien_a_faire()
        {
            Assert.False(MoteurSon.CouperSansPremium(false, false, new ReglagesMoteurSon { Actif = false }));
            Assert.False(MoteurSon.CouperSansPremium(false, false, null));
        }

        [Fact]
        public void Licence_illisible_un_instant_jamais_coupe()
        {
            // fichier de licence retenu par l'antivirus au démarrage : ce n'est pas une fin de Premium
            Assert.False(MoteurSon.CouperSansPremium(false, true, Allume()));
        }
    }
}
