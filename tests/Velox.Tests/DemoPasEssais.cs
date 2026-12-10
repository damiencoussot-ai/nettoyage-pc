// « Entends la différence » (src/Noyau/DemoPas.cs) : l'avant / après de Pas boostés joué sans rien installer.
using System;
using NettoyagePC;
using Xunit;
using Xunit.Abstractions;

namespace Velox.Tests
{
    public class DemoPasEssais
    {
        private readonly ITestOutputHelper sortie;
        public DemoPasEssais(ITestOutputHelper s) { sortie = s; }

        [Theory]
        [InlineData(130, 1, 0)]   // réglage de base : Ultra, arme réduite, Net
        [InlineData(65, 1, 1)]    // Fort, Puissant
        [InlineData(35, 0, 0)]    // Léger, sans « ton arme »
        public void Pas_qui_ressortent_au_meme_volume(int force, int arme, int style)
        {
            var r = DemoPas.Preparer(force, arme, style);
            sortie.WriteLine("force {0} arme {1} style {2} : pas {3:+0.0;-0.0} dB, rafale {4:+0.0;-0.0} dB, explosion {5:+0.0;-0.0} dB", force, arme, style, r.GainPas, r.GainRafale, r.GainExplosion);
            Assert.Equal(r.Sans.Length, r.Avec.Length);
            // au même volume moyen (à 0,1 dB près)
            double es = 0, ea = 0;
            for (int i = 0; i < r.Sans.Length; i++) { es += r.Sans[i] * (double)r.Sans[i]; ea += r.Avec[i] * (double)r.Avec[i]; }
            Assert.InRange(10 * Math.Log10(ea / es), -0.1, 0.1);
            // jamais de saturation
            foreach (var v in r.Avec) Assert.True(Math.Abs(v) <= 0.951f);
            foreach (var v in r.Sans) Assert.True(Math.Abs(v) <= 0.81f);
            // les pas ressortent nettement, l'explosion est calmée ; ta rafale ne prend pas le dessus (au même volume
            // moyen, ce que l'explosion perd remonte un peu tout le reste)
            Assert.True(r.GainPas >= (force >= 65 ? 8 : 3), "pas " + r.GainPas);
            Assert.True(r.GainExplosion <= -2, "explosion " + r.GainExplosion);
            Assert.True(r.GainRafale <= 4, "rafale " + r.GainRafale);
            Assert.True(r.GainPas > r.GainRafale + 1, "pas plus remontés que ta rafale");
        }

        [Fact]
        public void Toujours_la_meme_scene_et_enchainement_complet()
        {
            var a = DemoPas.Scene(); var b = DemoPas.Scene();
            Assert.Equal(a, b);
            var r = DemoPas.Preparer(100, 1, 0);
            var t = DemoPas.Enchainer(r);
            Assert.Equal(r.Sans.Length * 2 + (int)(DemoPas.Pause * DemoPas.Fe) * 2, t.Length);
            Assert.Equal(DemoPas.Duree + DemoPas.Pause, DemoPas.DebutAvec, 6);
            Assert.Same(r, DemoPas.Preparer(100, 1, 0));   // gardé tant que le réglage ne change pas
        }
    }
}
