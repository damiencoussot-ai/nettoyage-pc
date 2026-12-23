// Notifications de Windows en sourdine pendant le jeu (src/Noyau/NotificationsJeu.cs), avec un faux registre.
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    [Collection("Notifications")]
    public class NotificationsEssais
    {
        private static int? registre;

        private static void Faux(int? depart)
        {
            registre = depart;
            NotificationsJeu.LireEssai = () => registre;
            NotificationsJeu.EcrireEssai = v => registre = v;
        }

        [Fact]
        public void Coupees_puis_remises_comme_avant()
        {
            try
            {
                Faux(1);
                string avant = NotificationsJeu.Couper();
                Assert.Equal("1", avant); Assert.Equal(0, registre);
                Assert.True(NotificationsJeu.Remettre(avant)); Assert.Equal(1, registre);

                // valeur absente avant (réglage jamais touché) : remise absente
                Faux(null);
                avant = NotificationsJeu.Couper();
                Assert.Equal(NotificationsJeu.Absente, avant); Assert.Equal(0, registre);
                Assert.True(NotificationsJeu.Remettre(avant)); Assert.Null(registre);

                // déjà coupées par le joueur : rien à remettre à la fin (elles restent coupées)
                Faux(0);
                Assert.Equal("", NotificationsJeu.Couper());
                Assert.False(NotificationsJeu.Remettre(""));
                Assert.Equal(0, registre);

                // le joueur les a rallumées pendant la partie : on ne touche à rien
                Faux(1);
                avant = NotificationsJeu.Couper();
                registre = 1;
                Assert.False(NotificationsJeu.Remettre(avant));
                Assert.Equal(1, registre);
            }
            finally { NotificationsJeu.LireEssai = null; NotificationsJeu.EcrireEssai = null; }
        }
    }
}
