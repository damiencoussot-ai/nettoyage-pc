using System;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    /// <summary>L'outil « Nettoyage de disque » de Windows peut rester ouvert sans rien faire : Velox ne doit pas l'attendre 90 minutes.</summary>
    public class NettoyageDisque
    {
        private static VeilleActivite Veille() { return new VeilleActivite(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(90)); }

        /// <summary>Relevé sur un vrai Windows : 17 s de travail la première minute, puis presque plus rien.</summary>
        [Fact]
        public void Immobile_est_arrete_apres_5_minutes()
        {
            var v = Veille();
            Assert.False(v.Bloque(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(17)));
            Assert.False(v.Bloque(TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(18)));
            Assert.True(v.Bloque(TimeSpan.FromMinutes(6), TimeSpan.FromSeconds(18)));
        }

        [Fact]
        public void Au_travail_est_attendu_jusqu_au_maximum()
        {
            var v = Veille();
            for (int m = 1; m < 90; m++) Assert.False(v.Bloque(TimeSpan.FromMinutes(m), TimeSpan.FromSeconds(10 * m)));
            Assert.True(v.Bloque(TimeSpan.FromMinutes(90), TimeSpan.FromSeconds(900)));
        }

        [Fact]
        public void Un_programme_qui_se_ferme_compte_comme_du_travail()
        {
            var v = Veille();
            Assert.False(v.Bloque(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(60)));
            Assert.False(v.Bloque(TimeSpan.FromMinutes(4), TimeSpan.FromSeconds(5)));
            Assert.False(v.Bloque(TimeSpan.FromMinutes(8), TimeSpan.FromSeconds(5)));
            Assert.True(v.Bloque(TimeSpan.FromMinutes(9), TimeSpan.FromSeconds(5)));
        }
    }
}
