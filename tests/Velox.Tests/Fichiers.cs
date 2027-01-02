// Écritures de Velox dans les dossiers d'Equalizer APO et de HeSuVi (souvent protégés en écriture), et fichiers échangés
// entre la fenêtre et le moteur « Pas boostés » : rien n'est réécrit sans raison, un fichier retenu un instant ne fait
// pas perdre les réglages, un refus ne laisse rien à moitié changé.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    /// <summary>Un seul à la fois : ces essais changent des chemins communs (dossier d'Equalizer APO d'essai, dossiers de Velox).</summary>
    [CollectionDefinition("Fichiers", DisableParallelization = true)]
    public class CollectionFichiers { }

    [Collection("Fichiers")]
    public class Fichiers : IDisposable
    {
        private readonly string racine, apo;

        public Fichiers()
        {
            racine = Path.Combine(Path.GetTempPath(), "velox-essai-" + Guid.NewGuid().ToString("N"));
            apo = Path.Combine(racine, "EqualizerAPO", "config");
            Directory.CreateDirectory(apo);
            // dossiers de Velox (réglages, Historique) dans le dossier d'essai : rien n'est écrit chez la personne qui lance les essais
            // (Windows et .NET ne donnent un dossier spécial que s'il existe déjà)
            Directory.CreateDirectory(Path.Combine(racine, "local")); Directory.CreateDirectory(Path.Combine(racine, "config"));
            Directory.CreateDirectory(Path.Combine(racine, "Documents"));
            Environment.SetEnvironmentVariable("NP_DOCUMENTS", Path.Combine(racine, "Documents"));
            Environment.SetEnvironmentVariable("HOME", racine);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(racine, "local"));
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(racine, "config"));
            AudioJeu.DossierEssai = apo;
            AudioJeu.ReglagesEssai = Path.Combine(racine, "audio-jeu.json");
            Directory.CreateDirectory(Chemins.Local);
        }

        public void Dispose()
        {
            AudioJeu.DossierEssai = null; AudioJeu.ReglagesEssai = null;
            try { foreach (var f in Directory.GetFiles(racine, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(racine, true); } catch { }
        }

        /// <summary>Vrai si ce compte ne peut vraiment pas écrire dans un fichier en lecture seule (faux pour root :
        /// l'essai du refus n'est alors pas concluant et n'est pas fait).</summary>
        private static bool LectureSeuleRespectee(string fichier)
        {
            File.SetAttributes(fichier, FileAttributes.ReadOnly);
            try { using (new FileStream(fichier, FileMode.Open, FileAccess.ReadWrite)) { } return false; }
            catch (UnauthorizedAccessException) { return true; }
        }

        // ------------------------------------------------------------ Historique et réglages jamais effacés par une lecture ratée

        [Fact]
        public void Historique_abime_une_copie_est_gardee()
        {
            Historique.Ajouter("registre", "avant", null);
            Assert.Single(Historique.Lire());
            File.WriteAllText(Historique.Fichier, "[ { \"Id\": coupé net");
            Historique.Ajouter("registre", "après", null);
            Assert.Equal("après", Historique.Lire().Single().Titre);
            Assert.Contains("coupé net", File.ReadAllText(Historique.Fichier + ".abime"));
        }

        [Fact]
        public void Historique_illisible_n_est_pas_remplace()
        {
            Historique.Ajouter("registre", "à garder", null);
            using (var retenu = new FileStream(Historique.Fichier, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                // Linux ne respecte ce verrou qu'entre ouvertures .NET : c'est justement ce que fait Velox
                Assert.Throws<IOException>(() => Json.LirePourModifier(Historique.Fichier));
                Historique.Ajouter("registre", "pendant", null);
            }
            Assert.Contains(Historique.Lire(), m => m.Titre == "à garder");
        }

        [Fact]
        public void Historique_deux_fils_rien_n_est_perdu()
        {
            Parallel.For(0, 24, i => Historique.Ajouter("registre", "n" + i, null));
            Assert.Equal(24, Historique.Lire().Count);
        }

        [Fact]
        public void Reglages_absents_ou_vides_donnent_les_reglages_de_base()
        {
            Assert.Null(Json.LirePourModifier(Path.Combine(racine, "absent.json")));
            string vide = Path.Combine(racine, "vide.json"); File.WriteAllText(vide, "");
            Assert.Null(Json.LirePourModifier(vide));
            Assert.Equal("fr", Parametres.LirePourModifier().Langue);
        }

        private static void Ancien(string fichier) { File.SetLastWriteTimeUtc(fichier, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)); }
        private static bool Inchange(string fichier) { return File.GetLastWriteTimeUtc(fichier) == new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc); }

        // ------------------------------------------------------------ réglages de « Pas boostés »

        /// <summary>Mode tournoi : plus rien ne change le son (force, style, arme, mes pas, réglages par jeu) tant qu'il est
        /// allumé ; couper Pas boostés, suivre le casque et couper le mode tournoi restent possibles.</summary>
        [Fact]
        public void Mode_tournoi_verrouille_le_reglage()
        {
            var r = new ReglagesMoteurSon { Actif = true, Force = 130, Style = 0, Tournoi = true, Destination = "{0.0.0.00000000}.{b}" };
            MoteurSon.Ecrire(r);
            var m = MoteurSon.LirePourModifier(); m.Force = 65;
            var ex = Assert.Throws<InvalidOperationException>(() => MoteurSon.Ecrire(m));
            Assert.Equal(MoteurSon.TournoiVerrouille, ex.Message);
            m = MoteurSon.LirePourModifier(); m.ParJeu["cod"] = new[] { 35, 0, -1, -1 };
            Assert.Throws<InvalidOperationException>(() => MoteurSon.Ecrire(m));
            m = MoteurSon.LirePourModifier(); m.TouchesPas = new[] { (int)'E' };
            Assert.Throws<InvalidOperationException>(() => MoteurSon.Ecrire(m));
            Assert.Equal(130, MoteurSon.Lire().Force);
            // casque repris sur un autre port, Pas boostés coupé : permis
            m = MoteurSon.LirePourModifier(); m.Destination = "{0.0.0.00000000}.{c}"; m.Actif = false; MoteurSon.Ecrire(m);
            Assert.False(MoteurSon.Lire().Actif);
            // le mode tournoi coupé dans la même écriture que le changement : permis (c'est le joueur qui l'a voulu)
            m = MoteurSon.LirePourModifier(); m.Tournoi = false; MoteurSon.Ecrire(m);
            m = MoteurSon.LirePourModifier(); m.Force = 65; MoteurSon.Ecrire(m);
            Assert.Equal(65, MoteurSon.Lire().Force);
            Assert.False(MoteurSon.Lire().Tournoi);
        }

        [Fact]
        public void Pas_boostes_fichier_retenu_un_instant_relu_sans_perte()
        {
            var r = new ReglagesMoteurSon { Actif = true, Force = 100, Source = "{0.0.1.00000000}.{a}", Destination = "{0.0.0.00000000}.{b}", DefautAvant = "{0.0.0.00000000}.{b}", Style = 0 };
            r.ParJeu["cod"] = new[] { 130, 2 };
            MoteurSon.Ecrire(r);
            // un autre programme (antivirus) garde le fichier pour lui 150 ms : la lecture attend au lieu de tout remettre à zéro
            var tenu = new FileStream(MoteurSon.FichierReglages, FileMode.Open, FileAccess.Read, FileShare.None);
            var lache = Task.Run(() => { Thread.Sleep(150); tenu.Dispose(); });
            var lu = MoteurSon.LireExact();
            lache.Wait();
            Assert.NotNull(lu);
            Assert.True(lu.Actif); Assert.Equal(100, lu.Force); Assert.Equal(r.Destination, lu.Destination); Assert.Equal(r.DefautAvant, lu.DefautAvant);
            Assert.Equal(new[] { 130, 2, -1, -1 }, lu.ParJeu["cod"]);
        }

        [Fact]
        public void Pas_boostes_fichier_illisible_jamais_pris_pour_coupe()
        {
            var r = new ReglagesMoteurSon { Actif = true, Force = 100, Destination = "{0.0.0.00000000}.{b}", DefautAvant = "{0.0.0.00000000}.{b}" };
            MoteurSon.Ecrire(r);
            using (new FileStream(MoteurSon.FichierReglages, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                // le moteur : « illisible », surtout pas « coupé » (il s'arrêtait net)
                Assert.Null(MoteurSon.LireExact());
                // la page : refus, au lieu de réécrire les réglages par défaut par-dessus (casque et sortie à remettre perdus)
                var ex = Assert.Throws<IOException>(() => MoteurSon.LirePourModifier());
                Assert.Equal(MoteurSon.ReglagesIllisibles, ex.Message);
            }
            var apres = MoteurSon.LirePourModifier();
            Assert.True(apres.Actif); Assert.Equal(r.Destination, apres.Destination); Assert.Equal(r.DefautAvant, apres.DefautAvant);
        }

        [Fact]
        public void Pas_boostes_sans_fichier_ou_fichier_abime_reglages_par_defaut()
        {
            try { File.Delete(MoteurSon.FichierReglages); } catch { }
            var d = MoteurSon.LireExact();
            Assert.NotNull(d); Assert.False(d.Actif); Assert.Equal(130, d.Force); Assert.Equal(CompresseurPas.StyleNet, d.Style);   // base 5.26 : Ultra + Net
            File.WriteAllText(MoteurSon.FichierReglages, "");   // vide (coupure de courant…) : par défaut, comme avant, pas bloqué
            Assert.NotNull(MoteurSon.LireExact());
            File.WriteAllText(MoteurSon.FichierReglages, "{ pas du json");
            Assert.False(MoteurSon.LirePourModifier().Actif);
        }

        [Fact]
        public void Pas_boostes_lecture_ne_gene_pas_le_remplacement()
        {
            MoteurSon.Ecrire(new ReglagesMoteurSon { Force = 35 });
            // la page lit pendant que le moteur (ou l'inverse) remplace le fichier : le remplacement passe quand même
            using (var lecture = new FileStream(MoteurSon.FichierReglages, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                MoteurSon.Ecrire(new ReglagesMoteurSon { Force = 100 });
            Assert.Equal(100, MoteurSon.Lire().Force);
            Assert.False(File.Exists(MoteurSon.FichierReglages + ".tmp"));
        }

        [Fact]
        public void Pas_boostes_demande_au_moteur_ecrite_d_un_coup()
        {
            // le moteur lit la demande pendant que la page en écrit une autre : l'écriture passe, rien n'est laissé à côté
            File.WriteAllText(MoteurSon.FichierReecoute, "stop");
            using (new FileStream(MoteurSon.FichierReecoute, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Assert.Equal("", MoteurSon.DemanderReecoute(true));
            Assert.Equal("go", File.ReadAllText(MoteurSon.FichierReecoute));
            Assert.Equal("", MoteurSon.DemanderLong(false));
            Assert.Equal("long-stop", File.ReadAllText(MoteurSon.FichierReecoute));
            Assert.False(File.Exists(MoteurSon.FichierReecoute + ".tmp"));
        }

        [Fact]
        public void Partage_lit_un_fichier_ouvert_en_ecriture_par_un_autre()
        {
            string f = Path.Combine(racine, "etat.txt");
            File.WriteAllText(f, "marche|12|3.0|1|");
            using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
                Assert.Equal("marche|12|3.0|1|", FichierPartage.Lire(f));
            Assert.Null(FichierPartage.Lire(Path.Combine(racine, "absent.txt")));
        }

        // ------------------------------------------------------------ égaliseur (Equalizer APO)

        [Fact]
        public void Egaliseur_reglages_identiques_pas_reecrits()
        {
            var r = new ReglagesAudioJeu { Actif = true };
            AudioJeu.Enregistrer(r);
            Assert.True(File.Exists(AudioJeu.ReglagesEssai));
            AudioJeu.Enregistrer(AudioJeu.Lire());   // (relus, quelques valeurs se complètent : premier passage enregistré)
            Ancien(AudioJeu.ReglagesEssai);
            AudioJeu.Enregistrer(AudioJeu.Lire());
            Assert.True(Inchange(AudioJeu.ReglagesEssai));
            var r2 = AudioJeu.Lire(); r2.Actif = false;
            AudioJeu.Enregistrer(r2);
            Assert.False(Inchange(AudioJeu.ReglagesEssai));
            Assert.False(AudioJeu.Lire().Actif);
        }

        [Fact]
        public void Egaliseur_allume_puis_rallume_fichiers_pas_reecrits()
        {
            File.WriteAllText(Path.Combine(apo, "config.txt"), "Preamp: -3 dB\r\n");
            var r = new ReglagesAudioJeu { Actif = true };
            Assert.Equal("", AudioJeu.Appliquer(r, "", true));
            string fichier = Path.Combine(apo, AudioJeu.NomFichier), config = Path.Combine(apo, "config.txt");
            Assert.True(AudioJeu.Etat().Actif); Assert.True(AudioJeu.Etat().Include);
            Ancien(fichier); Ancien(config);
            Assert.Equal("", AudioJeu.Appliquer(AudioJeu.Lire(), "", false));
            Assert.True(Inchange(fichier)); Assert.True(Inchange(config));
        }

        [Fact]
        public void Desinstallation_config_protege_sans_ligne_velox_accepte()
        {
            string config = Path.Combine(apo, "config.txt");
            byte[] origine = Encoding.ASCII.GetBytes("Preamp: -3 dB\r\nInclude: HeSuVi\\hesuvi.txt\r\n");
            File.WriteAllBytes(config, origine);
            bool concluant = LectureSeuleRespectee(config);
            try
            {
                // la ligne de Velox n'y est pas (déjà retirée) : config.txt est seulement lu, la désinstallation passe
                Assert.Equal(0, AudioJeu.Retirer());
                Assert.Equal(origine, File.ReadAllBytes(config));
            }
            finally { File.SetAttributes(config, FileAttributes.Normal); }
            if (!concluant) return;
            // avec la ligne de Velox, un config.txt protégé est bien refusé (et pas touché)
            byte[] avecLigne = Encoding.ASCII.GetBytes("Preamp: -3 dB\r\nInclude: MW_optimizer.txt\r\n");
            File.WriteAllBytes(config, avecLigne);
            File.SetAttributes(config, FileAttributes.ReadOnly);
            try { Assert.Equal(1, AudioJeu.Retirer()); Assert.Equal(avecLigne, File.ReadAllBytes(config)); }
            finally { File.SetAttributes(config, FileAttributes.Normal); }
        }

        [Fact]
        public void Annulation_config_protege_ligne_deja_retiree_acceptee()
        {
            string config = Path.Combine(apo, "config.txt");
            File.WriteAllText(config, "Preamp: -3 dB\r\n");
            Historique.Modifier(l => { l.Clear(); return true; });
            Assert.Equal("", AudioJeu.Appliquer(new ReglagesAudioJeu { Actif = true }, "", true));
            var m = Historique.Lire().Last(x => x.Type == "audiojeu");
            Assert.True(Json.Bool(m.Donnees, "IncludeAjoute"));
            // la personne retire elle-même la ligne puis protège config.txt (HeSuVi, Peace et les réinstallations le font aussi)
            byte[] protege = Encoding.ASCII.GetBytes("Preamp: -3 dB\r\n");
            File.WriteAllBytes(config, protege);
            bool concluant = LectureSeuleRespectee(config);
            try
            {
                Assert.Equal("", AudioJeu.Annuler(m));
                Assert.Equal(protege, File.ReadAllBytes(config));
                Assert.False(File.Exists(Path.Combine(apo, AudioJeu.NomFichier)));
            }
            finally { File.SetAttributes(config, FileAttributes.Normal); }
        }

        // ------------------------------------------------------------ son 7.1 virtuel (HeSuVi)

        private string PreparerHeSuVi()
        {
            string hs = Path.Combine(apo, "HeSuVi"), hr = Path.Combine(hs, "hrir");
            Directory.CreateDirectory(Path.Combine(hr, "44"));
            File.WriteAllText(Path.Combine(hs, "hesuvi.txt"), "Include: deact.txt\r\n");
            foreach (var n in new[] { "gsx", "atmos" }) File.WriteAllBytes(Path.Combine(hr, n + ".wav"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(hr, "44", "gsx.wav"), new byte[] { 1 });
            File.WriteAllText(Path.Combine(hs, "deact.txt"), HeSuVi.TexteActif(true));
            File.WriteAllText(Path.Combine(hs, "conv.txt"), HeSuVi.TexteConv("gsx", false));
            File.WriteAllText(Path.Combine(hs, "conv44.txt"), HeSuVi.TexteConv("gsx", true));
            Historique.Modifier(l => { l.Clear(); return true; });
            return hs;
        }

        [Fact]
        public void HeSuVi_deja_comme_voulu_rien_ecrit_rien_note()
        {
            string hs = PreparerHeSuVi();
            var fichiers = new[] { "deact.txt", "conv.txt", "conv44.txt" }.Select(n => Path.Combine(hs, n)).ToList();
            foreach (var f in fichiers) Ancien(f);
            bool concluant = LectureSeuleRespectee(fichiers[0]);
            try
            {
                // déjà allumé en GSX : accepté même si le dossier est protégé, aucun fichier réécrit (Equalizer APO ne recharge rien)
                Assert.Equal("", HeSuVi.Appliquer(true, "gsx"));
                Assert.All(fichiers, f => Assert.True(Inchange(f)));
                Assert.DoesNotContain(Historique.Lire(), m => m.Type == "hesuvi");
            }
            finally { File.SetAttributes(fichiers[0], FileAttributes.Normal); }
            // un vrai changement : seul le fichier qui change est réécrit et noté
            Assert.Equal("", HeSuVi.Appliquer(false, "gsx"));
            Assert.False(Inchange(fichiers[0])); Assert.True(Inchange(fichiers[1])); Assert.True(Inchange(fichiers[2]));
            var h = Historique.Lire().Single(m => m.Type == "hesuvi");
            Assert.Equal(new[] { "deact.txt" }, Json.Dict(h.Donnees, "Avant").Keys.ToArray());
            Assert.Equal("", Historique.Annuler(h));
            Assert.True(HeSuVi.Etat().Actif);
            Assert.Empty(Directory.GetFiles(hs, "*.velox-tmp"));
        }

        [Fact]
        public void HeSuVi_refus_au_milieu_rien_change()
        {
            string hs = PreparerHeSuVi();
            File.WriteAllText(Path.Combine(hs, "deact.txt"), HeSuVi.TexteActif(false));
            File.WriteAllText(Path.Combine(hs, "conv.txt"), HeSuVi.TexteConv("atmos", false));
            // conv44.txt ne peut pas être écrit (ici : un dossier à sa place) : deact.txt et conv.txt, déjà écrits, reviennent
            File.Delete(Path.Combine(hs, "conv44.txt"));
            Directory.CreateDirectory(Path.Combine(hs, "conv44.txt"));
            Assert.NotEqual("", HeSuVi.Appliquer(true, "gsx"));
            Assert.Equal(HeSuVi.TexteActif(false), File.ReadAllText(Path.Combine(hs, "deact.txt")));
            Assert.Equal(HeSuVi.TexteConv("atmos", false), File.ReadAllText(Path.Combine(hs, "conv.txt")));
            Assert.DoesNotContain(Historique.Lire(), m => m.Type == "hesuvi");
            Assert.Empty(Directory.GetFiles(hs, "*.velox-tmp"));
        }

        [Fact]
        public void HeSuVi_reglage_illisible_pas_note_comme_absent()
        {
            string hs = PreparerHeSuVi();
            string deact = Path.Combine(hs, "deact.txt");
            using (new FileStream(deact, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.Equal(HeSuVi.Occupe, HeSuVi.Appliquer(false, null));
            Assert.Equal(HeSuVi.TexteActif(true), File.ReadAllText(deact));
            Assert.DoesNotContain(Historique.Lire(), m => m.Type == "hesuvi");
        }
    }
}
