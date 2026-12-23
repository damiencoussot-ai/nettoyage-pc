using System.Collections.Generic;
using System.IO;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class ModeStreamerEssais
    {
        private const string Casque = "11111111-1111-1111-1111-111111111111", Cable = "22222222-2222-2222-2222-222222222222";

        // collection de scènes OBS réduite : l'audio du bureau global (DesktopAudioDevice1) et une source dans la liste
        private const string Collection = @"{
  ""DesktopAudioDevice1"": { ""id"": ""wasapi_output_capture"", ""name"": ""Audio du bureau"", ""settings"": { ""device_id"": ""{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}"" } },
  ""AuxAudioDevice1"": { ""id"": ""wasapi_input_capture"", ""name"": ""Micro"", ""settings"": { ""device_id"": ""default"" } },
  ""sources"": [
    { ""id"": ""wasapi_output_capture"", ""name"": ""Audio du bureau"", ""settings"": { ""device_id"": ""{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}"" } },
    { ""id"": ""wasapi_output_capture"", ""name"": ""Son 2"", ""settings"": { } },
    { ""id"": ""game_capture"", ""name"": ""Jeu"", ""settings"": { ""capture_mode"": ""any_fullscreen"" } }
  ]
}";

        private static DonneesStreamer Donnees(bool actif, params CaptureObs[] captures)
        {
            return new DonneesStreamer
            {
                ObsInstalle = true, PasActif = actif, Casque = Casque, Collection = "Essai", NomCable = "CABLE Input",
                Cables = new List<string> { Cable }, Noms = new Dictionary<string, string> { { Casque, "Casque" }, { Cable, "CABLE Input" } },
                Captures = captures.ToList(),
            };
        }

        [Fact]
        public void Lecture_de_la_collection_OBS()
        {
            var l = ModeStreamer.LireCollection(Collection);
            Assert.Equal(2, l.Count);   // doublon retiré, micro et capture de jeu ignorés
            Assert.Equal("{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}", l[0].Appareil);
            Assert.Equal("Son 2", l[1].Source);
            Assert.Equal("default", l[1].Appareil);
            Assert.Equal(Casque, ModeStreamer.Guid(l[0].Appareil));
            Assert.Empty(ModeStreamer.LireCollection("pas du json"));
        }

        [Fact]
        public void Le_stream_qui_capte_le_casque_est_signale()
        {
            var casque = new CaptureObs { Source = "Audio du bureau", Appareil = "{0.0.0.00000000}.{" + Casque + "}" };
            var pts = ModeStreamer.Analyser(Donnees(true, casque));
            Assert.Contains(pts, p => p.Etat == "probleme" && p.Texte.Contains("capte ton casque"));
            // Pas boostés coupé : le casque reçoit le son normal, rien à signaler sur la source
            pts = ModeStreamer.Analyser(Donnees(false, casque));
            Assert.DoesNotContain(pts, p => p.Etat == "probleme");
            Assert.Contains(pts, p => p.Bouton == "Allumer Pas boostés");
        }

        [Fact]
        public void Cable_ou_defaut_donnent_un_son_propre()
        {
            var pts = ModeStreamer.Analyser(Donnees(true, new CaptureObs { Source = "A", Appareil = "default" }, new CaptureObs { Source = "B", Appareil = "{0.0.0.00000000}.{" + Cable + "}" }));
            Assert.All(pts, p => Assert.Equal("ok", p.Etat));
            pts = ModeStreamer.Analyser(Donnees(true, new CaptureObs { Source = "C", Appareil = "{0.0.0.00000000}.{33333333-3333-3333-3333-333333333333}" }));
            Assert.Contains(pts, p => p.Etat == "attention" && p.Texte.Contains("un appareil débranché"));
            var sansObs = Donnees(true); sansObs.ObsInstalle = false;
            Assert.Contains(ModeStreamer.Analyser(sansObs), p => p.Texte.Contains("OBS Studio n'est pas trouvé"));
        }

        [Fact]
        public void Collection_en_cours_lue_dans_user_ini()
        {
            string dossier = Path.Combine(Path.GetTempPath(), "velox-obs-" + System.Guid.NewGuid().ToString("N"));
            string scenes = Path.Combine(dossier, "basic", "scenes");
            Directory.CreateDirectory(scenes);
            try
            {
                File.WriteAllText(Path.Combine(scenes, "Warzone.json"), Collection);
                File.WriteAllText(Path.Combine(scenes, "Autre.json"), "{}");
                File.SetLastWriteTimeUtc(Path.Combine(scenes, "Autre.json"), System.DateTime.UtcNow.AddMinutes(5));
                Assert.EndsWith("Autre.json", ModeStreamer.FichierCollection(dossier));   // sans .ini : la plus récente
                File.WriteAllText(Path.Combine(dossier, "user.ini"), "[Basic]\nProfile=Sans titre\nSceneCollectionFile=Warzone\n");
                Assert.EndsWith("Warzone.json", ModeStreamer.FichierCollection(dossier));
            }
            finally { Directory.Delete(dossier, true); }
        }
    }
}
