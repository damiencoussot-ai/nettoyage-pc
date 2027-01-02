// Essais des défauts trouvés en relisant tout le code avant la 6.0 (29/12/2026).
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    [Collection("Fichiers")]
    public class Relecture60 : IDisposable
    {
        private readonly string dossier = Path.Combine(Path.GetTempPath(), "velox-relecture-" + Guid.NewGuid().ToString("N"));
        public Relecture60() { Directory.CreateDirectory(dossier); GardeInterface.Oublier(); }
        public void Dispose() { GardeInterface.Oublier(); try { Directory.Delete(dossier, true); } catch { } }

        [Fact]
        public void Un_fichier_qui_n_a_pas_pu_etre_lu_n_est_pas_efface()
        {
            string f = Path.Combine(dossier, "reglages.json");
            File.WriteAllText(f, "{\"a\":1}");
            FichierPartage.NoterLecture(f, false);
            Assert.True(FichierPartage.Illisible(f));
            Assert.Throws<IOException>(() => FichierPartage.Remplacer(f, "{}"));
            Assert.False(FichierSur.Ecrire(f, "{}"));
            Assert.Equal("{\"a\":1}", File.ReadAllText(f));
            Assert.NotNull(Json.LireFichier(f));   // relu : l'écriture est de nouveau permise
            Assert.False(FichierPartage.Illisible(f));
            FichierPartage.Remplacer(f, "{\"a\":2}");
            Assert.Equal("{\"a\":2}", File.ReadAllText(f));
        }

        [Fact]
        public void Les_erreurs_isolees_sont_tolerees_pas_les_rafales()
        {
            for (int i = 0; i < 100; i++) Assert.True(GardeInterface.Tolerer(i * 1000L));   // une par seconde
            GardeInterface.Oublier();
            for (int i = 0; i < GardeInterface.Maximum; i++) Assert.True(GardeInterface.Tolerer(5));
            Assert.False(GardeInterface.Tolerer(6));
            Assert.True(GardeInterface.Tolerer(6 + GardeInterface.FenetreMs + 1));
        }

        [Fact]
        public void Un_reglage_qui_apporte_des_saccades_n_est_pas_pareil()
        {
            var e = new EssaiAutopilote();
            for (int i = 0; i < 8; i++)
            {
                e.Blocs.Add(new BlocAutopilote { Avec = true, Fps = 150, Fps1 = 100, SaccadesMin = 3 + i * 0.1, Secondes = 180 });
                e.Blocs.Add(new BlocAutopilote { Avec = false, Fps = 150, Fps1 = 100, SaccadesMin = 0, Secondes = 180 });
            }
            string avant = e.Etat;
            Autopilote.Juger(e);
            Assert.Equal(-1, e.GainSaccades);
            Assert.NotEqual(avant, e.Etat);
            Assert.NotEqual("garde", e.Etat);
        }

        [Theory]
        [InlineData("2026-12 Mise à jour cumulative pour .NET Framework 3.5 et 4.8.1 pour Windows 11, version 24H2 pour x64 (KB5049622)", false)]
        [InlineData("Windows 11, version 25H2", true)]
        public void Une_mise_a_jour_cumulative_n_est_pas_une_nouvelle_version(string titre, bool nouvelle)
        {
            var c = Pilotes.Classer(new MajWindows { Titre = titre }, new List<CarteGraphique>(), "");
            Assert.Equal(nouvelle, c.Type == "Nouvelle version");
            Assert.Equal(!nouvelle, c.Coche);
        }

        [Fact]
        public void Niveaux_gauche_et_droite_en_7_1()
        {
            float g, d;
            // avant G/D, centre, graves, arrière G/D, côtés G/D : le centre et les graves ne penchent d'aucun côté
            CapteurAudio.Cotes(new[] { 0.1f, 0.2f, 0.9f, 0.8f, 0.3f, 0.4f, 0.5f, 0.1f }, out g, out d);
            Assert.Equal(0.5f, g); Assert.Equal(0.4f, d);
        }

        [Fact]
        public void L_antivirus_n_est_pas_dit_actif_quand_Windows_ne_repond_pas()
        {
            Assert.DoesNotContain(BilanPc.Points(new DonneesBilan()), p => p.Texte.Contains("Defender actif"));
            Assert.Contains(BilanPc.Points(new DonneesBilan { MpPresent = true, MpTempsReel = true }), p => p.Texte.Contains("Defender actif"));
        }

        [Theory]
        [InlineData("fr-FR")]
        [InlineData("es-ES")]
        [InlineData("fi-FI")]   // « 20.13 » pour l'heure
        [InlineData("da-DK")]
        [InlineData("sv-SE")]   // signe moins particulier
        [InlineData("th-TH")]   // année 2569
        [InlineData("fa-IR")]
        [InlineData("ar-SA")]
        public void Les_dates_ecrites_se_relisent_quel_que_soit_le_Windows(string nom)
        {
            var origine = System.Globalization.CultureInfo.GetCultureInfo(nom);
            var c = Langue.Stable(origine);
            var quand = new DateTime(2026, 12, 29, 20, 13, 0);
            Assert.Equal("2026-12-29 20:13", quand.ToString("yyyy-MM-dd HH:mm", c));
            Assert.Equal("2026-12-29T20:13:00", quand.ToString("yyyy-MM-ddTHH:mm:ss", c));
            Assert.Equal("-5", (-5).ToString(c));
            Assert.Equal(origine.NumberFormat.NumberDecimalSeparator, c.NumberFormat.NumberDecimalSeparator);   // le reste suit Windows
        }
    }
}
