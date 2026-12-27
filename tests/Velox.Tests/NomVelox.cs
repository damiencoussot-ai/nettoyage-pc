using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    /// <summary>5.36 : « NettoyagePC » ne se voit plus nulle part, et les dossiers d'avant sont repris sans rien perdre.</summary>
    public class NomVelox
    {
        private static void DansUnDossier(Action<string> essai)
        {
            string d = Path.Combine(Path.GetTempPath(), "velox-nom-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            try { essai(d); } finally { Directory.Delete(d, true); }
        }

        /// <summary>Le mélangeur de volume et le Gestionnaire des tâches montrent le titre du programme, à défaut le nom du fichier.</summary>
        [Fact]
        public void Windows_affiche_Velox()
        {
            var a = typeof(Programme).Assembly;
            Assert.Equal("Velox", a.GetName().Name);
            Assert.Equal("Velox", a.GetCustomAttribute<AssemblyTitleAttribute>().Title);
            Assert.Equal("Velox", a.GetCustomAttribute<AssemblyProductAttribute>().Product);
        }

        [Fact]
        public void Dossier_des_reglages_renomme_avec_son_contenu()
        {
            DansUnDossier(d =>
            {
                string ancien = Path.Combine(d, "NettoyagePC"), nouveau = Path.Combine(d, "Velox");
                Directory.CreateDirectory(ancien); File.WriteAllText(Path.Combine(ancien, "parametres.json"), "{}");
                Assert.Equal(ancien, Chemins.DonneesDans(d));   // pas encore renommé : les réglages restent lus au bon endroit
                Assert.True(Chemins.RenommerDossier(ancien, nouveau));
                Assert.Equal(nouveau, Chemins.DonneesDans(d));
                Assert.True(File.Exists(Path.Combine(nouveau, "parametres.json")));
                Assert.False(Directory.Exists(ancien));
                Assert.False(Chemins.RenommerDossier(ancien, nouveau));
            });
        }

        [Fact]
        public void Nouvelle_installation_directement_dans_Velox() { DansUnDossier(d => Assert.Equal(Path.Combine(d, "Velox"), Chemins.DonneesDans(d))); }

        /// <summary>Un dossier « Velox » créé par la personne dans ses Documents n'est ni écrasé ni pris pour le nôtre.</summary>
        [Fact]
        public void Dossier_Velox_de_la_personne_jamais_touche()
        {
            DansUnDossier(d =>
            {
                string ancien = Path.Combine(d, "NettoyagePC"), sien = Path.Combine(d, "Velox");
                Directory.CreateDirectory(ancien); Directory.CreateDirectory(sien); File.WriteAllText(Path.Combine(sien, "a-moi.txt"), "x");
                Assert.False(Chemins.RenommerDossier(ancien, sien));
                Assert.Equal(ancien, Chemins.DonneesDans(d));
                Assert.Equal(new[] { "a-moi.txt" }, Directory.GetFiles(sien).Select(Path.GetFileName));
            });
        }

        [Fact]
        public void Sauvegarde_continuee_dans_le_meme_dossier_renomme()
        {
            DansUnDossier(d =>
            {
                string ancien = Path.Combine(d, "NettoyagePC-Sauvegarde");
                Directory.CreateDirectory(Path.Combine(ancien, "PC", "Automatique")); File.WriteAllText(Path.Combine(ancien, Gardien.FichierMarqueur), "id");
                Assert.Equal(ancien, Chemins.Sauvegardes(d));
                string nouveau = Chemins.PreparerSauvegardes(d);
                Assert.Equal(Path.Combine(d, "Velox-Sauvegarde"), nouveau);
                Assert.True(File.Exists(Path.Combine(nouveau, Gardien.FichierMarqueur)));
                Assert.True(Directory.Exists(Path.Combine(nouveau, "PC", "Automatique")));
            });
        }

        [Fact]
        public void Seule_l_epingle_de_l_ancien_programme_est_corrigee()
        {
            Assert.True(Epingles.AncienProgramme(@"C:\Program Files\Nettoyage PC\NettoyagePC.exe"));
            Assert.False(Epingles.AncienProgramme(@"C:\Program Files\Velox\Velox.exe"));
            Assert.False(Epingles.AncienProgramme(@"C:\Jeux\cod.exe"));
            Assert.False(Epingles.AncienProgramme(""));
        }
    }
}
