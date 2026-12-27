using System;
using System.Collections.Generic;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    /// <summary>Essai gratuit une fois par PC : ce que l'application fait de la réponse du service de licences.</summary>
    public class EssaiGratuit
    {
        static readonly TimeSpan Local = TimeSpan.FromHours(5);

        static string Lire(int code, Dictionary<string, object> rep, out TimeSpan ecoule) { return Licence.LireReponseEssai(code, rep, Local, out ecoule); }
        static Dictionary<string, object> Rep(string cle, object valeur) { return new Dictionary<string, object> { { cle, valeur } }; }

        [Fact]
        public void Le_temps_du_service_fait_foi()
        {
            TimeSpan e;
            Assert.Equal("", Lire(200, Rep("ecoule", 0L), out e)); Assert.Equal(TimeSpan.Zero, e);
            Assert.Equal("", Lire(200, Rep("ecoule", 259200L), out e)); Assert.Equal(3, e.TotalDays);
            Assert.Equal("", Lire(200, Rep("ecoule", -50L), out e)); Assert.Equal(TimeSpan.Zero, e);
            Assert.Equal("", Lire(200, Rep("ecoule", long.MaxValue), out e)); Assert.Equal(3650, e.TotalDays);
        }

        [Theory]
        [InlineData(404)]   // service pas encore mis à jour
        [InlineData(500)]
        [InlineData(503)]
        [InlineData(429)]   // limite de Cloudflare (page HTML, sans réponse lisible)
        public void Service_en_panne_essai_quand_meme(int code)
        {
            TimeSpan e;
            Assert.Equal("", Lire(code, null, out e));
            Assert.Equal(Local, e);
        }

        [Fact]
        public void Refus_clairs()
        {
            TimeSpan e;
            Assert.Contains("demain", Lire(429, Rep("error", "too many trials"), out e));
            Assert.NotEqual("", Lire(200, null, out e));
            Assert.NotEqual("", Lire(400, Rep("error", "bad request"), out e));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("00000000-0000-0000-0000-000000000000")]
        [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF")]
        [InlineData("03000200-0400-0500-0006-000700080009")]
        [InlineData("12345678-1234-5678-90AB-CDDEEFAABBCC")]
        public void Carte_mere_sans_vrai_identifiant_ignoree(string uuid)
        {
            Assert.Equal("", Licence.IdentifiantMateriel(uuid, "B450", "Default string"));
        }

        [Fact]
        public void Carte_mere_reconnue()
        {
            string a = Licence.IdentifiantMateriel("4c4c4544-0042-3510-8054-b7c04f4e3532", "B450", "X1");
            Assert.NotEqual("", a);
            Assert.Equal(a, Licence.IdentifiantMateriel("4C4C4544-0042-3510-8054-B7C04F4E3532", " b450 ", "x1"));
            Assert.NotEqual(a, Licence.IdentifiantMateriel("4C4C4544-0042-3510-8054-B7C04F4E3532", "B450", "X2"));
        }
    }
}
