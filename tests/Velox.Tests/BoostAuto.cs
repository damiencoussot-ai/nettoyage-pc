// BOOST automatique (Premium, 5.25) : le mode jeu démarre quand un jeu s'ouvre, s'arrête quand il est fermé (après
// quelques tours, le temps d'un relancement du jeu), ne revient pas après un « Stop boost » pendant la même partie,
// ne touche jamais à un BOOST lancé à la main, et il est allumé de base avec le profil Gamer.
using System;
using System.IO;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class SuiviDuBoost
    {
        [Fact]
        public void DemarreDesQueLeJeuApparait()
        {
            var s = new SuiviBoost(3);
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, false, false));
            Assert.Equal(ActionBoost.Demarrer, s.Suivre("cod.exe", false, false));
            // démarré : plus rien à faire tant que le jeu tourne
            for (int i = 0; i < 20; i++) Assert.Equal(ActionBoost.Rien, s.Suivre("cod.exe", true, false));
        }

        [Fact]
        public void SArreteApresTroisToursSansJeu()
        {
            var s = new SuiviBoost(3);
            s.Suivre("cod.exe", false, false);
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Terminer, s.Suivre(null, true, false));
        }

        [Fact]
        public void UnRelancementDuJeuNeCoupePasLeBoost()
        {
            // Call of Duty se ferme et se relance au premier lancement (shaders) : 10 s sans jeu, puis le jeu revient
            var s = new SuiviBoost(3);
            s.Suivre("cod.exe", false, false);
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Rien, s.Suivre("cod.exe", true, false));
            // le compte repart de zéro
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Rien, s.Suivre(null, true, false));
            Assert.Equal(ActionBoost.Terminer, s.Suivre(null, true, false));
        }

        [Fact]
        public void StopBoostTientJusquALaFermetureDuJeu()
        {
            var s = new SuiviBoost(3);
            s.Suivre("cod.exe", false, false);
            s.CoupeParLaPersonne("cod.exe");
            for (int i = 0; i < 10; i++) Assert.Equal(ActionBoost.Rien, s.Suivre("COD.exe", false, false));
            // un autre jeu, lui, a son boost
            Assert.Equal(ActionBoost.Demarrer, s.Suivre("cs2.exe", false, false));
        }

        [Fact]
        public void LaPartieSuivanteRetrouveSonBoost()
        {
            var s = new SuiviBoost(3);
            s.Suivre("cod.exe", false, false);
            s.CoupeParLaPersonne("cod.exe");
            // jeu fermé assez longtemps (rien à terminer : le boost était déjà coupé)
            for (int i = 0; i < 3; i++) Assert.Equal(ActionBoost.Rien, s.Suivre(null, false, false));
            Assert.Equal("", s.CoupeALaMain);
            Assert.Equal(ActionBoost.Demarrer, s.Suivre("cod.exe", false, false));
        }

        [Fact]
        public void UnBoostALaMainNEstJamaisTouche()
        {
            var s = new SuiviBoost(3);
            for (int i = 0; i < 5; i++) Assert.Equal(ActionBoost.Rien, s.Suivre("cod.exe", false, true));
            for (int i = 0; i < 5; i++) Assert.Equal(ActionBoost.Rien, s.Suivre(null, false, true));
        }

        [Fact]
        public void UnModeJeuOublieEstRemisCommeAvant()
        {
            // Velox fermé de force pendant une partie : au retour, sans jeu, le PC est remis comme avant
            var s = new SuiviBoost(3);
            s.Suivre(null, true, false); s.Suivre(null, true, false);
            Assert.Equal(ActionBoost.Terminer, s.Suivre(null, true, false));
        }

        [Fact]
        public void LeGardienRegardeToutesLesCinqSecondes()
        {
            Assert.Equal(5000, GardienCoeur.IntervalleJeuMs);
        }
    }

    [Collection("Fichiers")]
    public class BoostAutoFichiers : IDisposable
    {
        private readonly string racine;

        public BoostAutoFichiers()
        {
            racine = Path.Combine(Path.GetTempPath(), "velox-essai-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(racine, "local")); Directory.CreateDirectory(Path.Combine(racine, "config"));
            Directory.CreateDirectory(Path.Combine(racine, "Documents"));
            Environment.SetEnvironmentVariable("NP_DOCUMENTS", Path.Combine(racine, "Documents"));
            Environment.SetEnvironmentVariable("HOME", racine);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(racine, "local"));
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(racine, "config"));
            Directory.CreateDirectory(Chemins.Local);
            Assert.StartsWith(racine, Chemins.Local);
            Assert.StartsWith(racine, Chemins.Donnees);
        }

        public void Dispose() { try { Directory.Delete(racine, true); } catch { } }

        private static void Profil(string p) { var x = new Parametres { ProfilUsage = p }; x.Ecrire(); }

        [Fact]
        public void AllumeDeBaseAvecLeProfilGamer()
        {
            Profil("gamer");
            Assert.True(ReglagesGardien.Lire().ModeJeuAuto);
            Profil("famille");
            Assert.False(ReglagesGardien.Lire().ModeJeuAuto);
        }

        [Fact]
        public void UnChoixFaitResteLeChoix()
        {
            Profil("gamer");
            var r = ReglagesGardien.Lire(); r.ModeJeuAuto = false; r.Ecrire();
            Assert.False(ReglagesGardien.Lire().ModeJeuAuto);
            Profil("famille");
            r = ReglagesGardien.Lire(); r.ModeJeuAuto = true; r.Ecrire();
            Assert.True(ReglagesGardien.Lire().ModeJeuAuto);
        }

        [Fact]
        public void StopBoostDansVeloxPrevientLeGardien()
        {
            ModeJeuAuto.DernierExe = "cod.exe";
            ModeJeuAuto.Demarrer("Call of Duty", false);
            Assert.True(ModeJeuAuto.Actif);
            Assert.Equal("cod.exe", ModeJeuAuto.JeuDeLaSession());
            Assert.True((DateTime.Now - ModeJeuAuto.DebutSession()).TotalMinutes < 1);
            // un deuxième démarrage (gardien et fenêtre en même temps) ne change rien
            Assert.Equal("", ModeJeuAuto.Demarrer("Call of Duty", false));

            var s = ModeJeuAuto.CouperALaMain();
            Assert.NotNull(s);
            Assert.False(ModeJeuAuto.Actif);
            Assert.Equal("Call of Duty", s.Jeu);
            // le gardien le lit une fois, puis plus
            Assert.Equal("cod.exe", ModeJeuAuto.LireCoupeALaMain());
            Assert.Null(ModeJeuAuto.LireCoupeALaMain());
            Assert.Equal("Call of Duty", ModeJeuAuto.Sessions()[0].Jeu);
        }

        [Fact]
        public void UnFichierDeCoupeBizarreEstIgnore()
        {
            File.WriteAllText(Path.Combine(Chemins.Local, "modejeu-auto-coupe.txt"), @"..\..\Windows\System32\cmd");
            Assert.Null(ModeJeuAuto.LireCoupeALaMain());
            Assert.False(File.Exists(Path.Combine(Chemins.Local, "modejeu-auto-coupe.txt")));
        }

        [Fact]
        public void LesJeuxReconnusParLAudioComptent()
        {
            // Call of Duty (Battle.net) n'est pas toujours dans la bibliothèque : reconnu par son programme
            Assert.True(AudioJeu.EstJeu("cod.exe"));
        }
    }
}
