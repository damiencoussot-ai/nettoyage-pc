using System;
using System.IO;
using System.Linq;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    /// <summary>5.35 : six outils retirés. Rien ne doit encore les appeler, et une ancienne commande ne doit rien nettoyer.</summary>
    public class OutilsRetires
    {
        private static readonly string[] ActionsRetirees = { "ramlib", "rapport", "compat" }, OutilsPremiumRetires = { "energie", "bulletin", "moniteur" };

        /// <summary>« --rapport-seul » ou « --compat » (ancien raccourci) : sans protection, le moteur ferait un vrai nettoyage.</summary>
        [Theory]
        [InlineData("--rapport-seul")]
        [InlineData("--compat")]
        public void Ancienne_commande_ne_lance_pas_de_nettoyage(string option) { Assert.True(OptionsMoteur.Lire(new[] { option }).Retiree); }

        [Fact]
        public void Actions_et_favoris_retires()
        {
            var actions = CatalogueActions.Creer();
            Assert.DoesNotContain(actions.Keys, ActionsRetirees.Contains);
            Assert.DoesNotContain(actions.Values, a => a.Args.Contains("--liberer-ram"));
            Assert.DoesNotContain(Favoris5.Catalogue, o => ActionsRetirees.Contains(o.Id) || OutilsPremiumRetires.Contains(o.Id));
            Assert.DoesNotContain(CommandeExterne.Outils, OutilsPremiumRetires.Contains);
            Assert.All(Assistant.ActionsPermises.Keys, k => Assert.Contains(k, actions.Keys));
            Assert.All(Assistant.OutilsPermis.Keys, k => Assert.Contains(k, CommandeExterne.Outils));
        }

        /// <summary>Les mesures d'électricité des versions d'avant sont effacées, et rien d'autre.</summary>
        [Fact]
        public void Mesures_de_l_outil_retire_effacees()
        {
            string d = Path.Combine(Path.GetTempPath(), "velox-restes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            try
            {
                foreach (var n in new[] { "energie.json", "energie-prix.txt", "sante-temperatures.json" }) File.WriteAllText(Path.Combine(d, n), "{}");
                Chemins.EffacerRestes(d);
                Assert.Equal("sante-temperatures.json", Path.GetFileName(Assert.Single(Directory.GetFiles(d))));
            }
            finally { Directory.Delete(d, true); }
        }

        /// <summary>Clic droit > Propriétés sur le programme : la version de Base.cs (restée en 5.14 jusqu'à la 5.34).</summary>
        [Fact]
        public void Version_du_programme_a_jour()
        {
            var v = typeof(FenetrePrincipale).Assembly.GetName().Version;
            Assert.Equal(Appli.Version, v.Major + "." + v.Minor);
        }

        /// <summary>Une mémoire presque pleine propose de chercher le programme responsable, plus de vider la mémoire.</summary>
        [Fact]
        public void Memoire_pleine_montre_le_programme_responsable()
        {
            var p = BilanPc.Points(new DonneesBilan { RamTotal = 16, RamLibre = 1 }).Single(x => x.Texte.Contains("Mémoire vive utilisée"));
            Assert.Equal("outil:coupable", p.Cible);
        }
    }
}
