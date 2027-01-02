// Velox sur tous les PC : carte graphique reconnue, cadence des animations d'ambiance.
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class TousLesPc
    {
        [Theory]
        [InlineData("AMD Radeon(TM) RX Vega 11 Graphics", true)]
        [InlineData("AMD Radeon(TM) Vega 8 Graphics", true)]
        [InlineData("AMD Radeon(TM) Graphics", true)]
        [InlineData("AMD Radeon 780M Graphics", true)]
        [InlineData("Intel(R) UHD Graphics 630", true)]
        [InlineData("Intel(R) Iris(R) Xe Graphics", true)]
        [InlineData("Intel(R) Arc(TM) Graphics", true)]
        [InlineData("Intel(R) Arc(TM) 140V GPU (16GB)", true)]
        [InlineData("Intel(R) Arc(TM) Pro 140T GPU (16GB)", true)]
        [InlineData("Qualcomm(R) Adreno(TM) X1-85 GPU", true)]
        [InlineData("Microsoft Basic Display Adapter", true)]
        [InlineData("Intel(R) Arc(TM) A770 Graphics", false)]
        [InlineData("Intel(R) Arc(TM) B580 Graphics", false)]
        [InlineData("Radeon RX Vega", false)]
        [InlineData("AMD Radeon RX 7900 XTX", false)]
        [InlineData("NVIDIA GeForce RTX 4070 Laptop GPU", false)]
        public void Puce_integree_ou_carte(string nom, bool integree) { Assert.Equal(integree, new CarteGraphique { Nom = nom }.Integree); }

        /// <summary>Fait tourner les ambiances « secondes » secondes ; « cout » : processeur pris par image (ms).</summary>
        private static void Tourner(RythmeAmbiance r, ref long t, ref double cpu, int secondes, double cout, double fixe = 0)
        {
            long fin = t + secondes * 1000;
            while (t < fin)
            {
                int pas = r.Niveau == 0 ? 16 : r.Ecart;
                t += pas; cpu += cout + fixe * pas; double c = cpu;
                r.Image(t, () => c, true);
            }
        }

        [Fact]
        public void Un_pc_avec_carte_graphique_garde_60_images()
        {
            var r = new RythmeAmbiance(8); long t = 0; double cpu = 0;
            Tourner(r, ref t, ref cpu, 60, 1);   // 6 % d'un cœur
            Assert.Equal(0, r.Niveau);
        }

        [Fact]
        public void Sans_carte_graphique_elle_descend_et_n_oscille_pas()
        {
            var r = new RythmeAmbiance(4); long t = 0; double cpu = 0;
            Tourner(r, ref t, ref cpu, 10, 4);   // 25 % d'un cœur à 60 images, 13 % à 30
            Assert.Equal(1, r.Niveau);
            int changements = 0, avant = r.Niveau;
            for (int i = 0; i < 300; i++) { Tourner(r, ref t, ref cpu, 1, 4); if (r.Niveau != avant) { changements++; avant = r.Niveau; } }
            Assert.Equal(0, changements);
            var lourd = new RythmeAmbiance(2);
            Tourner(lourd, ref t, ref cpu, 20, 6);
            Assert.Equal(2, lourd.Niveau);
        }

        [Fact]
        public void Une_recherche_passagere_ne_la_bride_pas_pour_toujours()
        {
            var r = new RythmeAmbiance(8); long t = 0; double cpu = 0;
            Tourner(r, ref t, ref cpu, 12, .5, .9);   // Velox travaille à côté
            Assert.True(r.Niveau > 0);
            Tourner(r, ref t, ref cpu, 30, .5);
            Assert.Equal(0, r.Niveau);
        }

        [Fact]
        public void Une_page_qui_s_ouvre_ne_compte_pas()
        {
            var r = new RythmeAmbiance(4); double cpu = 0;
            for (long t = 0; t < 20000; t += 16) { cpu += 16; double c = cpu; r.Image(t, () => c, t % 1600 >= 800); }
            Assert.Equal(0, r.Niveau);
        }
    }

    public class AffichageSansCarte
    {
        [Theory]
        [InlineData(0x1414u, 0x8Cu, 2u, true)]     // Microsoft Basic Render Driver
        [InlineData(0x1414u, 0x8Cu, 0u, true)]
        [InlineData(0x10DEu, 0x2684u, 0u, false)]  // NVIDIA
        [InlineData(0x8086u, 0x3E92u, 0u, false)]  // Intel
        [InlineData(0x4D4F4351u, 0x36334330u, 0u, false)]  // Qualcomm
        public void Seul_l_affichage_de_secours_de_Windows_compte_comme_sans_carte(uint fabricant, uint modele, uint drapeaux, bool attendu)
        {
            Assert.Equal(attendu, ModeAffichage.DeSecours(fabricant, modele, drapeaux));
        }

        [Fact]
        public void La_description_de_carte_a_la_taille_que_Windows_attend()
        {
            Assert.Equal(312, System.Runtime.InteropServices.Marshal.SizeOf<ModeAffichage.DescriptionCarte>());
        }

        [Fact]
        public void Un_mode_demande_est_respecte()
        {
            Assert.Equal("carte", ModeAffichage.PourFenetre(new[] { "--composition", "carte" }));
            Assert.Equal("defaut", ModeAffichage.Demande(new string[0]));
        }
    }
}
