// Ping de l'overlay (src/Noyau/Reseau.cs) : texte, couleur et région.
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class PingOverlay
    {
        [Fact]
        public void Texte_et_niveau()
        {
            int n;
            Assert.Equal("23 ms", Reseau.TexteOverlay(new ResultatPing { Moyenne = 25, Min = 23.4 }, out n)); Assert.Equal(0, n);
            Assert.Equal("80 ms", Reseau.TexteOverlay(new ResultatPing { Moyenne = 82, Min = 80 }, out n)); Assert.Equal(1, n);
            Assert.Equal("140 ms", Reseau.TexteOverlay(new ResultatPing { Moyenne = 150, Min = 140 }, out n)); Assert.Equal(2, n);
            Assert.Equal("30 ms", Reseau.TexteOverlay(new ResultatPing { Moyenne = 30, Min = 30, Perte = 10 }, out n)); Assert.Equal(1, n);   // une perte : pas « bon »
            Assert.Equal("PERTE 50 %", Reseau.TexteOverlay(new ResultatPing { Moyenne = 30, Min = 30, Perte = 50 }, out n)); Assert.Equal(2, n);
            Assert.Equal("—", Reseau.TexteOverlay(new ResultatPing { Moyenne = -1, Perte = 100 }, out n)); Assert.Equal(2, n);
            Assert.Equal("—", Reseau.TexteOverlay(null, out n));
        }

        [Fact]
        public void Region_connue_sinon_Paris()
        {
            Assert.Equal("eu-central-1", Reseau.RegionOverlay("eu-central-1"));
            Assert.Equal("eu-west-3", Reseau.RegionOverlay(""));
            Assert.Equal("eu-west-3", Reseau.RegionOverlay("evil.example.com"));
            Assert.Equal("dynamodb.eu-west-3.amazonaws.com", Reseau.HoteRegion(Reseau.RegionOverlay(null)));
        }
    }
}
