// Velox laissé ouvert sous un jeu en plein écran : la page se met au repos, mais jamais pour le bureau, une capture
// d'écran ou un autre écran, ni sur une page qui a une recherche en cours.
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Couverte
    {
        private static FenetreCouverte5.RECT R(int g, int h, int d, int b) { return new FenetreCouverte5.RECT { Left = g, Top = h, Right = d, Bottom = b }; }

        [Fact]
        public void Un_jeu_plein_ecran_recouvre_seulement_son_ecran()
        {
            var jeu = R(0, 0, 2560, 1440);
            var ecrans = new[] { R(0, 0, 2560, 1440), R(2560, 0, 4480, 1080) };
            Assert.True(FenetreCouverte5.Recouverte(jeu, R(600, 300, 1840, 1100), ecrans));
            Assert.False(FenetreCouverte5.Recouverte(jeu, R(2600, 200, 3800, 1000), ecrans));   // Velox sur le deuxième écran
            Assert.False(FenetreCouverte5.Recouverte(jeu, R(2000, 200, 3240, 1000), ecrans));   // à cheval : encore visible
            Assert.False(FenetreCouverte5.Recouverte(R(100, 100, 2000, 1300), R(600, 300, 1840, 1100), ecrans));   // jeu en fenêtre
            Assert.False(FenetreCouverte5.Recouverte(jeu, R(-32000, -32000, -31840, -31972), ecrans));   // fenêtre réduite
        }

        [Fact]
        public void Velox_agrandi_ou_plus_grand_que_l_ecran_est_bien_recouvert()
        {
            var ecrans = new[] { R(0, 0, 2560, 1440), R(2560, 0, 4480, 1080) };
            Assert.True(FenetreCouverte5.Recouverte(R(0, 0, 2560, 1440), R(-8, -8, 2568, 1448), ecrans));   // agrandi : 8 pixels de débord
            Assert.True(FenetreCouverte5.Recouverte(R(0, 0, 1024, 768), R(-108, -16, 1132, 784), new[] { R(0, 0, 1024, 768) }));   // petit écran
        }

        [Theory]
        [InlineData("Progman", true)]
        [InlineData("WorkerW", true)]
        [InlineData("SnipOverlayRootWindow", true)]
        [InlineData("IW8", false)]
        [InlineData("UnrealWindow", false)]
        public void Le_bureau_et_les_captures_ne_sont_pas_un_jeu(string classe, bool bureau) { Assert.Equal(bureau, FenetreCouverte5.Bureau(classe)); }

        [Fact]
        public void Une_recherche_en_cours_n_est_jamais_arretee()
        {
            Assert.True(FenetreCouverte5.Reposable("Audio"));
            Assert.False(FenetreCouverte5.Reposable("Nettoyer"));
            Assert.False(FenetreCouverte5.Reposable("Outils"));
        }
    }
}
