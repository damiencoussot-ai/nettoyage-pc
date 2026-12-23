using System;
using System.Collections.Generic;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    /// <summary>Licence de la boutique : ce que le fichier seul ne prouve pas doit être confirmé par le service.</summary>
    public class LicenceEssais
    {
        static readonly DateTime Maintenant = new DateTime(2026, 12, 23, 9, 0, 0, DateTimeKind.Utc);

        static Dictionary<string, object> Etat(string type, DateTime verifiee)
        {
            return new Dictionary<string, object> { { "type", type }, { "cle", "X" }, { "verifiee", verifiee.ToString("o") } };
        }

        [Fact]
        public void Client_normal_jamais_derange()
        {
            Assert.False(Licence.AConfirmer(Etat("boutique", Maintenant.AddDays(-1)), false, Maintenant));
            Assert.False(Licence.AConfirmer(Etat("boutique", Maintenant.AddDays(-40)), false, Maintenant));
            Assert.False(Licence.AConfirmer(Etat("boutique", Maintenant.AddHours(12)), false, Maintenant));   // fuseau, horloge un peu en avance
            Assert.False(Licence.AConfirmer(new Dictionary<string, object>(), true, Maintenant));             // pas de licence
        }

        [Fact]
        public void Fichier_en_clair_ou_date_future_a_confirmer()
        {
            Assert.True(Licence.AConfirmer(Etat("boutique", Maintenant), true, Maintenant));
            Assert.True(Licence.AConfirmer(Etat("boutique", Maintenant.AddYears(70)), false, Maintenant));
        }

        [Fact]
        public void Cle_offerte_deja_signee()
        {
            Assert.False(Licence.AConfirmer(Etat("offerte", Maintenant), true, Maintenant));
        }
    }
}
