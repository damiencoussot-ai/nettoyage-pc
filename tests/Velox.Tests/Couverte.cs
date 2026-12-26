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
            Assert.True(FenetreCouverte5.Contient(jeu, R(600, 300, 1840, 1100)));
            Assert.False(FenetreCouverte5.Contient(jeu, R(2600, 300, 3800, 1100)));   // Velox sur le deuxième écran
            Assert.False(FenetreCouverte5.Contient(jeu, R(2000, 300, 3240, 1100)));   // à cheval : encore visible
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
