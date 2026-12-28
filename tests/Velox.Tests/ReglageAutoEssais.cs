// Réglage automatique (5.38) : la mesure du son, le choix, les extraits pris par le moteur, l'application et l'annulation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    [Collection("Fichiers")]
    public class ReglageAutoEssais : IDisposable
    {
        private readonly string racine;

        public ReglageAutoEssais()
        {
            racine = Path.Combine(Path.GetTempPath(), "velox-essai-" + Guid.NewGuid().ToString("N"));
            foreach (var d in new[] { "local", "config", "Documents" }) Directory.CreateDirectory(Path.Combine(racine, d));
            Environment.SetEnvironmentVariable("NP_DOCUMENTS", Path.Combine(racine, "Documents"));
            Environment.SetEnvironmentVariable("HOME", racine);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(racine, "local"));
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(racine, "config"));
            Directory.CreateDirectory(Chemins.Local);
            Assert.StartsWith(racine, Chemins.Local);
        }

        public void Dispose() { try { Directory.Delete(racine, true); } catch { } }

        /// <summary>Un bout de partie : souffle, pas faibles sur un côté, et quelques tirs forts à l'écart.</summary>
        private static ExtraitSon Partie(int graine, int canaux = 2, double secondes = 8)
        {
            var s = new Scene(secondes, canaux);
            s.AjouterSouffle(0.0025, graine);
            var g = new double[canaux]; g[0] = 1; g[1] = 0.3;
            for (double t = 0.4; t < secondes - 2; t += 0.5) s.Ajouter(Scene.Pas(0.05, graine * 100 + (int)(t * 10)), t, g);
            for (double t = secondes - 1.4; t < secondes - 0.5; t += 0.1) s.Ajouter(Scene.Tir(0.6, graine + (int)(t * 10)), t, 1, 1);
            return new ExtraitSon { Son = s.Son, Canaux = canaux, Frequence = Scene.Fe };
        }

        [Theory]
        [InlineData(2)] [InlineData(8)]
        public void Les_pas_faibles_sont_reperes_pas_les_tirs(int canaux)
        {
            bool[] tics; double fort;
            var x = Partie(1, canaux);
            var l = EssaiSon.SonsBrefs(EssaiSon.Niveaux(x.Son, canaux, x.Frequence, 0, out tics), out fort);
            Assert.InRange(l.Count, 9, 13);   // 12 pas
            Assert.All(l, k => Assert.True(k < 640, "tir pris pour un pas à " + k * 10 + " ms"));
        }

        [Fact]
        public void La_force_donne_plus_de_relief_et_un_reglage_nul_ne_donne_rien()
        {
            int sons;
            var l = EssaiSon.Mesurer(new[] { Partie(1), Partie(2) }, new List<int[]> { new[] { 0, 0 }, new[] { 65, 0 }, new[] { 130, 0 } }, 0, out sons);
            Assert.InRange(sons, 18, 26);
            Assert.InRange(l[0].Relief, -0.7, 0.7);
            Assert.True(l[2].Relief > l[0].Relief + 1, $"{l[0].Relief:F1} / {l[1].Relief:F1} / {l[2].Relief:F1}");
        }

        [Fact]
        public void Menu_ou_silence_pas_garde()
        {
            var s = new Scene(4); s.AjouterSouffle(0.003, 5);
            Assert.False(ExtraitsSon.Utile(new ExtraitSon { Son = s.Son, Canaux = 2, Frequence = Scene.Fe }));
            Assert.False(ExtraitsSon.Utile(new ExtraitSon { Son = new float[4 * Scene.Fe * 2], Canaux = 2, Frequence = Scene.Fe }));
            Assert.True(ExtraitsSon.Utile(Partie(3)));
        }

        private static MesureSon M(int f, int s, double relief, double fond, double tics, params double[] parExtrait)
        {
            return new MesureSon { Force = f, Style = s, Relief = relief, Fond = fond, Tics = tics, Remontee = 10, ParExtrait = parExtrait.ToList() };
        }

        [Fact]
        public void Choix_seulement_si_c_est_net_regulier_et_sans_degat()
        {
            var a = M(65, 0, 1, 0.05, 2, 1, 1, 1, 1);
            Func<MesureSon, bool> pris = m => EssaiSon.Choisir(new List<MesureSon> { a, m }) == m;
            Assert.True(pris(M(130, 0, 2.5, 0.1, 3, 2.5, 2.5, 2.4, 2.6)));
            Assert.False(pris(M(130, 0, 1.9, 0.1, 3, 1.9, 1.9, 1.9, 1.9)));      // écart trop faible
            Assert.False(pris(M(130, 1, 5, 0.6, 3, 5, 5, 5, 5)));                // le fond bouge
            Assert.False(pris(M(130, 0, 2.5, 0.1, 9, 2.5, 2.5, 2.5, 2.5)));      // claquements
            Assert.False(pris(M(130, 0, 2.5, 0.1, 3, 6, 5, 0.5, 0.5)));          // une partie sur deux seulement
            var enfoui = M(130, 0, 2.5, 0.1, 3, 2.5, 2.5, 2.5, 2.5); enfoui.Remontee = 5;
            Assert.False(pris(enfoui));
            // déjà en Puissant : le fond du joueur est la référence
            var p = M(65, 1, 1, 0.5, 2, 1, 1, 1, 1); var q = M(100, 1, 3, 0.52, 2, 3, 3, 3, 3);
            Assert.Same(q, EssaiSon.Choisir(new List<MesureSon> { p, q }));
        }

        [Fact]
        public void Candidats_sans_doublon_le_joueur_d_abord()
        {
            Assert.Equal(6, EssaiSon.Candidats(130, 0).Count);
            var l = EssaiSon.Candidats(80, 1);
            Assert.Equal(7, l.Count); Assert.Equal(new[] { 80, 1 }, l[0]);
        }

        [Fact]
        public void Le_moteur_garde_des_extraits_quand_il_faut()
        {
            long t = 0; bool veut = true;
            var p = new PreneurExtraits(() => t, j => veut);
            var son = Partie(4, 2, ExtraitsSon.Secondes + 1).Son; var paquet = new float[960]; int pos = 0;
            Action envoyer = () => { for (int k = 0; k < 100; k++) { Array.Copy(son, pos, paquet, 0, 960); pos = (pos + 960) % (ExtraitsSon.Secondes * 96000); p.Garder(paquet, 480, 2, 48000); } };
            Func<int, int> jouer = s => { int n = 0; for (int i = 0; i < s; i++) { t += 1000; envoyer(); if (p.Tour()) n++; } return n; };
            Assert.Equal(0, jouer(200));                       // pas de jeu
            p.Suivre(true, "cod", 2, 48000);
            Assert.Equal(0, jouer(115));                       // menus
            Assert.Equal(1, jouer(40));
            var f = Assert.Single(ExtraitsSon.Lister("cod"));
            var x = ExtraitsSon.Lire(f);
            Assert.Equal(ExtraitsSon.Secondes * 96000, x.Son.Length); Assert.Equal(2, x.Canaux);
            Assert.Equal(new[] { "cod" }, ExtraitsSon.Jeux());
            Assert.Equal(0, jouer(100));                       // pas deux de suite
            veut = false; Assert.Equal(0, jouer(400));
            veut = true; p.Suivre(false, "cod", 2, 48000); Assert.Equal(0, jouer(400));
            // le format change au milieu d'un extrait : il est abandonné, rien ne casse
            p.Suivre(true, "cod", 2, 48000); jouer(125); p.Suivre(true, "cod", 8, 48000); Assert.Equal(0, jouer(60));
        }

        private static void Extraits(string jeu, int n) { for (int i = 0; i < n; i++) ExtraitsSon.Ecrire(jeu, new DateTime(2026, 12, 28, 20, i, 0), Partie(10 + i)); }

        [Fact]
        public void De_la_mesure_a_l_annulation()
        {
            MoteurSon.Ecrire(new ReglagesMoteurSon { Actif = true, Force = 0, Style = 0, Arme = 2, MesPas = false });
            Assert.False(ReglageAuto.VeutDesExtraits("cod"));  // éteint
            Extraits("cod", 5);
            ReglageAuto.Modifier(d => d.Actif = true);
            Assert.True(ReglageAuto.VeutDesExtraits("cod")); Assert.False(ReglageAuto.VeutDesExtraits("../x"));
            Assert.Null(ReglageAuto.JeuAMesurer());            // il en manque un
            Extraits("cod", 6);
            Assert.Equal("cod", ReglageAuto.JeuAMesurer());

            var r = ReglageAuto.Mesurer("cod", CancellationToken.None);
            Assert.Equal("change", r.Etat); Assert.Equal(6, r.Extraits); Assert.Equal(7, r.Mesures.Count);
            int f, a, s; bool mp; MoteurSon.Lire().Effectifs("cod", out f, out a, out s, out mp);
            Assert.Equal(r.Mesures[r.Choisi].Force, f); Assert.Equal(r.Mesures[r.Choisi].Style, s);
            Assert.Equal(2, a); Assert.False(mp);              // le reste n'a pas bougé
            Assert.Equal(0, MoteurSon.Lire().Force);           // ni les autres jeux
            Assert.Empty(ExtraitsSon.Lister("cod")); Assert.False(ReglageAuto.VeutDesExtraits("cod"));

            var lu = Assert.Single(ReglageAuto.Lire().Sons);
            Assert.Equal(r.Choisi, lu.Choisi); Assert.Null(lu.Avant); Assert.Equal(r.Mesures[r.Choisi].Relief, lu.Mesures[lu.Choisi].Relief, 2);
            ReglageAuto.Annuler("cod");
            Assert.Empty(MoteurSon.Lire().ParJeu); Assert.Equal("annule", ReglageAuto.Lire().Sons[0].Etat);
            ReglageAuto.Recommencer("cod"); Assert.True(ReglageAuto.VeutDesExtraits("cod"));
        }

        [Fact]
        public void Annuler_respecte_un_choix_fait_depuis()
        {
            var m = new ReglagesMoteurSon { Actif = true }; m.ParJeu["cod"] = new[] { 100, 1, 0, 1 }; MoteurSon.Ecrire(m);
            ReglageAuto.Modifier(d => d.Sons.Add(new SonAuto { Jeu = "cod", Etat = "change", Choisi = 1, Avant = new[] { 65, 1 }, Mesures = { M(65, 0, 1, 0, 0), M(130, 0, 3, 0, 0) } }));
            ReglageAuto.Annuler("cod");
            Assert.Equal(100, MoteurSon.Lire().ParJeu["cod"][0]);
            m.ParJeu["cod"] = new[] { 130, 1, 0, 1 }; MoteurSon.Ecrire(m);
            ReglageAuto.Modifier(d => d.Sons[0].Etat = "change");
            ReglageAuto.Annuler("cod");
            Assert.Equal(65, MoteurSon.Lire().ParJeu["cod"][0]);
        }

        [Fact]
        public void Mode_tournoi_et_partie_qui_commence_rien_ne_change()
        {
            MoteurSon.Ecrire(new ReglagesMoteurSon { Actif = true, Force = 0, Tournoi = true });
            ReglageAuto.Modifier(d => d.Actif = true); Extraits("cod", 6);
            Assert.Null(ReglageAuto.Mesurer("cod", CancellationToken.None));
            var m = MoteurSon.Lire(); m.Tournoi = false; MoteurSon.Ecrire(m);
            Assert.Throws<OperationCanceledException>(() => ReglageAuto.Mesurer("cod", new CancellationToken(true)));
            Assert.Equal(6, ExtraitsSon.Lister("cod").Count); Assert.Empty(MoteurSon.Lire().ParJeu);
        }

        [Fact]
        public void Casque_seulement_si_le_modele_est_sur()
        {
            Func<string, CasqueAutoEq> c = n => new CasqueAutoEq { Nom = n };
            var l = new List<CasqueAutoEq> { c("Sennheiser HD 650"), c("Sennheiser HD 600"), c("HyperX Cloud II"), c("SteelSeries Arctis 7"), c("SteelSeries Arctis 7 (2019)"), c("Sony WH-1000XM4"), c("Sony WH-1000XM4 (ANC off)") };
            Assert.Equal("Sennheiser HD 650", ReglageAuto.CasqueSur(l, "Casque (HD 650)").Nom);
            Assert.Equal("Sony WH-1000XM4", ReglageAuto.CasqueSur(l, "Casque (Sony WH-1000XM4)").Nom);
            Assert.Null(ReglageAuto.CasqueSur(l, "Casque (HyperX Cloud II Wireless)"));   // un autre modèle
            Assert.Null(ReglageAuto.CasqueSur(l, "Casque (Arctis 7)"));                   // deux possibles
            Assert.Null(ReglageAuto.CasqueSur(l, "Haut-parleurs (Realtek(R) Audio)"));
            Assert.Null(ReglageAuto.CasqueSur(l, "Game (TC-HELICON GoXLR)"));
        }

        // la numérotation passe à 6 : l'expression qui lit la version ne voyait que les numéros en 5
        [Fact]
        public void Le_programme_porte_le_bon_numero_de_version()
        {
            Assert.Equal(Version.Parse(Appli.Version), Version.Parse(typeof(Autopilote).Assembly.GetName().Version.ToString(2)));
            Assert.Equal(Appli.Version, JournalVersions.Liste[0].Key);
        }

        [Fact]
        public void Programme_ralenti_a_la_voix_l_autopilote_le_laisse_derriere()
        {
            var ancien = Autopilote.Appliquer; var duree = Autopilote.DureeBloc; var appels = new List<string>();
            try
            {
                Autopilote.Appliquer = (r, avec, pid, cible) => { appels.Add(r + (avec ? "+" : "-")); return true; };
                File.WriteAllText(Path.Combine(Chemins.Local, "autopilote.json"), "[{\"Jeu\":\"jeu.exe\",\"Cible\":\"chrome\",\"Essais\":[{\"Reglage\":\"retrait\",\"Etat\":\"test\"},{\"Reglage\":\"priorite\",\"Etat\":\"attente\"}]}]");
                Autopilote.Demande("chrome", true);
                Assert.True(Autopilote.Demande("Chrome"));
                Assert.Equal(OperatingSystem.IsWindows(), ancien("retrait", false, 0, "chrome"));   // un bloc « sans » ne le remet pas devant
                for (int i = 0; i < Autopilote.Echauffement + 5; i++) Autopilote.Seconde("jeu.exe", 7, new List<double> { 10, 10 }, false);
                Autopilote.Terminer();
                Assert.DoesNotContain(appels, a => a.StartsWith("retrait"));   // pas mesurable : il est déjà derrière
                Autopilote.OublierDemandes(); Assert.False(Autopilote.Demande("chrome"));
            }
            finally { Autopilote.Appliquer = ancien; Autopilote.DureeBloc = duree; Autopilote.OublierDemandes(); }
        }

        [Fact]
        public void Reglages_de_fps_gardes_appliques_sans_mesure()
        {
            var ancien = Autopilote.Appliquer; var appels = new List<string>();
            try
            {
                Autopilote.Appliquer = (r, avec, pid, cible) => { appels.Add(r + (avec ? "+" : "-") + pid); return true; };
                File.WriteAllText(Path.Combine(Chemins.Local, "autopilote.json"), "[{\"Jeu\":\"jeu.exe\",\"Cible\":\"\",\"Essais\":[{\"Reglage\":\"priorite\",\"Etat\":\"garde\"},{\"Reglage\":\"alimentation\",\"Etat\":\"annule\",\"Raison\":\"aucun\"}]}]");
                Autopilote.SansMesure("jeu.exe", 7); Autopilote.SansMesure("jeu.exe", 7); Autopilote.SansMesure("autre.exe", 8); Autopilote.SansMesure("", 0);
                Assert.Equal(new[] { "priorite+7", "priorite-7" }, appels);
                Autopilote.SansMesure("jeu.exe", 9); Autopilote.Terminer();
                Assert.Equal(new[] { "priorite+9", "priorite-9" }, appels.Skip(2));
                Assert.False(Autopilote.ResteAEssayer(Autopilote.Charger()[0])); Assert.True(Autopilote.ResteAEssayer(null));
            }
            finally { Autopilote.Appliquer = ancien; }
        }
    }
}
