// « L'Onde » du Studio son (26/12/2026) : le son envoyé au casque passe en mémoire jusqu'à la page, seulement quand elle
// le demande, et chaque son se voit à sa place dans le relief.
using System;
using System.Linq;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    [Collection("OndeSon")]
    public class OndeEssais : IDisposable
    {
        public OndeEssais() { OndeSon.PourEssai(true); }
        public void Dispose() { OndeSon.PourEssai(false); }

        /// <summary>Envoie une sinusoïde par paquets de 480 images, comme le moteur.</summary>
        static void Jouer(double f, int canaux, int paquets, double niveau = 0.5)
        {
            int i = 0; var p = new float[480 * canaux];
            for (int k = 0; k < paquets; k++)
            {
                for (int n = 0; n < 480; n++, i++) for (int c = 0; c < canaux; c++) p[n * canaux + c] = (float)(niveau * Math.Sin(2 * Math.PI * f * i / 48000));
                OndeSon.Publier(p, 480, canaux, 48000);
            }
        }

        [Fact]
        public void Rien_n_est_copie_si_personne_ne_regarde()
        {
            Jouer(1000, 2, 20);
            Assert.Null(OndeSon.Spectre());   // cette lecture est la première demande
            Jouer(1000, 2, 20);
            Assert.NotNull(OndeSon.Spectre());
        }

        [Theory]
        [InlineData(100, 2)]
        [InlineData(2000, 2)]
        [InlineData(2000, 8)]
        public void Le_son_se_voit_a_sa_frequence(double f, int canaux)
        {
            OndeSon.Spectre();
            Jouer(f, canaux, 37);   // l'anneau a fait plusieurs tours
            var s = OndeSon.Spectre();
            int max = Array.IndexOf(s, s.Max());
            Assert.InRange(AnalyseurSpectre.Centres[max], f * 0.8, f * 1.25);
            Assert.InRange(s[max], -8f, -5f);   // 0,5 = -6 dB
        }

        [Fact]
        public void Un_gros_paquet_ne_deborde_pas()
        {
            OndeSon.Spectre();
            OndeSon.Publier(new float[20000 * 2], 20000, 2, 48000);
            Assert.True(OndeSon.Spectre().All(x => x < -100));
        }

        [Fact]
        public void Un_pas_se_voit_et_le_relief_retombe_a_plat()
        {
            var o = new Onde5();
            var db = Enumerable.Repeat(-100f, AnalyseurSpectre.NbBandes).ToArray();
            int pas = Array.FindIndex(AnalyseurSpectre.Centres, x => x > 2000);
            for (int i = -1; i <= 1; i++) db[pas + i] = -40;
            o.Ajouter(db);
            Assert.True(o.Devant[pas] > 0.3, "pas : " + o.Devant[pas]);
            Assert.True(o.Devant[10] < 0.01);
            for (int k = 0; k < 30; k++) o.Ajouter(null);
            Assert.True(o.Devant.All(x => x == 0));
        }

        [Fact]
        public void Les_hauteurs_restent_entre_0_et_1()
        {
            for (int b = 0; b < AnalyseurSpectre.NbBandes; b++)
                foreach (var db in new[] { -180f, -60f, 0f, 20f, float.NaN }) Assert.InRange(OndeSon.Hauteur(b, db), 0, 1);
        }
    }
}
