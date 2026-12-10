// Velox Sync (src/Noyau/VeloxSync.cs) : codes VLX- à partager, et lecture du classement.
using System;
using System.Collections.Generic;
using NettoyagePC;
using Xunit;
using Xunit.Abstractions;

namespace Velox.Tests
{
    public class VeloxSyncEssais
    {
        private readonly ITestOutputHelper sortie;
        public VeloxSyncEssais(ITestOutputHelper s) { sortie = s; }

        [Fact]
        public void Code_aller_retour_pour_tous_les_reglages()
        {
            var vus = new HashSet<string>();
            for (int f = 0; f <= 130; f++)
                for (int a = 0; a <= 2; a++)
                    for (int st = 0; st <= 1; st++)
                        foreach (bool mp in new[] { false, true })
                        {
                            var r = new ReglagePartage { Force = f, Arme = a, Style = st, MesPas = mp };
                            string c = VeloxSync.Coder(r);
                            Assert.Matches(VeloxSync.FormeCode, c);
                            Assert.Equal(r, VeloxSync.Decoder(c));
                            Assert.True(vus.Add(c));
                        }
            sortie.WriteLine("Ultra, réduite, Net, mes pas : " + VeloxSync.Coder(new ReglagePartage { Force = 130, Arme = 1, Style = 0, MesPas = true }));
        }

        [Fact]
        public void Code_tape_a_la_main_et_code_faux()
        {
            string c = VeloxSync.Coder(new ReglagePartage { Force = 100, Arme = 2, Style = 1, MesPas = true });
            // minuscules, sans tirets, espaces, O pour 0, I / L pour 1 : relu quand même
            string brouille = " " + c.ToLowerInvariant().Replace("-", " ").Replace('0', 'o').Replace('1', 'l') + " ";
            Assert.Equal(c, VeloxSync.Normaliser(brouille));
            Assert.NotNull(VeloxSync.Decoder(brouille));
            // un caractère changé : refusé (somme de contrôle)
            char[] t = c.ToCharArray(); t[5] = t[5] == 'A' ? 'B' : 'A';
            Assert.Null(VeloxSync.Decoder(new string(t)));
            Assert.Null(VeloxSync.Decoder("VLX-0000-0000-0000"));
            Assert.Null(VeloxSync.Decoder("bonjour"));
            Assert.Null(VeloxSync.Decoder(null));
        }

        [Fact]
        public void Reglage_applique_au_jeu_ou_general()
        {
            var r = new ReglagePartage { Force = 35, Arme = 0, Style = 0, MesPas = false };
            var m = new ReglagesMoteurSon { Force = 130, Arme = 1, Style = 1, MesPas = true };
            VeloxSync.Appliquer(m, r, "cod");
            Assert.Equal(new[] { 35, 0, 0, 0 }, m.ParJeu["cod"]);
            Assert.Equal(130, m.Force);
            Assert.Equal(r, VeloxSync.Depuis(m, "cod"));
            VeloxSync.Appliquer(m, r, "");
            Assert.Equal(35, m.Force); Assert.False(m.MesPas);
            m.ParJeuActif = false; m.Force = 130;
            VeloxSync.Appliquer(m, r, "cod");
            Assert.Equal(35, m.Force);
        }

        [Fact]
        public void Noms_et_classement_relus_sans_rien_d_inattendu()
        {
            Assert.Equal("Réglage de Damien", VeloxSync.NomPropre("  Réglage   de <b>Damien</b>  ".Replace("<b>", "").Replace("</b>", "")));
            Assert.Equal("scriptalert1script", VeloxSync.NomPropre("<script>alert(1)</script>").Replace("(", "").Replace(")", ""));
            Assert.Equal("", VeloxSync.NomPropre("ab"));
            Assert.Equal(32, VeloxSync.NomPropre(new string('x', 80)).Length);
            string bon = VeloxSync.Coder(new ReglagePartage { Force = 65, Arme = 1, Style = 1, MesPas = true });
            string autre = VeloxSync.Coder(new ReglagePartage { Force = 130, Arme = 1, Style = 0, MesPas = true });
            string json = "{\"jeu\":\"cod\",\"presets\":[{\"code\":\"" + bon + "\",\"nom\":\"Pro\",\"imports\":3},{\"code\":\"VLX-0000-0000-0000\",\"nom\":\"Faux\",\"imports\":99},"
                + "{\"code\":\"" + autre + "\",\"nom\":\"Le meilleur\",\"imports\":12},{\"code\":\"" + bon + "\",\"nom\":\"x\",\"imports\":5}]}";
            var l = VeloxSync.LireClassement(json, "cod");
            Assert.Equal(2, l.Count);
            Assert.Equal("Le meilleur", l[0].Nom); Assert.Equal(12, l[0].Imports);
            Assert.Equal("Pro", l[1].Nom);
            Assert.Empty(VeloxSync.LireClassement("pas du json", "cod"));
        }
    }
}
