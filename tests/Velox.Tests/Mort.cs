// « Réécouter ma mort » : les 30 dernières secondes gardées à l'image près sans toucher au son du casque, la touche (une
// mort, pas un raccourci voisin), dix morts au plus sur le disque, et un côté annoncé seulement quand il s'entend.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Mort
    {
        private const int Fe = 8000;

        /// <summary>Remplit l'anneau : chaque image porte son numéro (sans : +, avec : −).</summary>
        private static void Remplir(AnneauMort a, long images, int paquet = 80)
        {
            var s = new float[paquet * 2]; var v = new float[paquet * 2];
            for (long fait = 0; fait < images; fait += paquet)
            {
                long p = a.Images;
                for (int i = 0; i < paquet; i++) { float x = Valeur(p + i); s[2 * i] = x; s[2 * i + 1] = x / 2; v[2 * i] = -x; v[2 * i + 1] = -x / 2; }
                a.GarderSans(s, paquet); a.GarderAvec(v, paquet);
            }
        }
        private static float Valeur(long image) { return (image % 30000 + 1) / 32767f; }

        [Theory]
        [InlineData(3)]      // début de partie : moins de 30 s
        [InlineData(33)]
        [InlineData(100)]    // l'anneau a fait plusieurs tours
        public void Les_trente_dernieres_secondes_sont_exactes(int secondes)
        {
            var a = new AnneauMort(2, Fe);
            Remplir(a, secondes * Fe);
            long touche = a.Images;
            Remplir(a, AnneauMort.ApresS * Fe + 800);   // un peu de retard du fil : la suite n'est pas gardée
            short[] s, v; long position;
            Assert.True(a.Copier(touche, out s, out v, out position));
            int avant = Math.Min(30, secondes);
            Assert.Equal(2 * (avant + AnneauMort.ApresS) * Fe, s.Length); Assert.Equal(s.Length, v.Length);
            Assert.Equal(avant * Fe, position);
            for (int i = 0; i < s.Length / 2; i += 7)
            {
                int attendu = (int)((touche - avant * Fe + i) % 30000) + 1;
                Assert.InRange(s[2 * i], attendu - 1, attendu + 1); Assert.InRange(v[2 * i], -attendu - 1, -attendu + 1);
            }
        }

        [Fact]
        public void Trop_court_ou_deja_remplace_rien_n_est_garde()
        {
            var a = new AnneauMort(2, Fe); short[] s, v; long p;
            Remplir(a, Fe);
            Assert.False(a.Copier(a.Images, out s, out v, out p));
            Remplir(a, 40 * Fe); long touche = a.Images;
            Remplir(a, 20 * Fe);   // fil bloqué 20 s : le son voulu n'est plus là
            Assert.False(a.Copier(touche, out s, out v, out p));
        }

        [Fact]
        public void Le_son_du_casque_n_est_pas_touche()
        {
            var a = new AnneauMort(2, Fe); var t = new[] { 0.5f, -1.7f, float.NaN, 0.1f }; var copie = (float[])t.Clone();
            a.GarderSans(t, 2); a.GarderAvec(t, 2);
            Assert.Equal(copie, t);
        }

        [Theory]
        [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(8)]
        public void Chaque_cote_garde_son_cote(int canaux)
        {
            if (canaux == 1) { float x, y; AnneauMort.Stereo(new[] { 0.4f }, 0, 1, out x, out y); Assert.Equal(x, y); return; }
            var gauche = canaux == 4 ? new[] { 0, 2 } : canaux == 5 ? new[] { 0, 3 } : canaux == 6 ? new[] { 0, 4 } : new[] { 0, 4, 6 };
            foreach (int k in gauche)
            {
                float g, d; var t = new float[canaux]; t[k] = 1;
                AnneauMort.Stereo(t, 0, canaux, out g, out d); Assert.Equal(0.5f, g); Assert.Equal(0f, d);
                t[k] = 0; t[k + 1] = 1;
                AnneauMort.Stereo(t, 0, canaux, out g, out d); Assert.Equal(0f, g); Assert.Equal(0.5f, d);
            }
        }

        /// <summary>7.1 : seule l'arrière droite sonne ; dit voie par voie, même après plusieurs tours, et oublié ensuite.</summary>
        [Fact]
        public void Chaque_voie_recue_est_mesuree()
        {
            var a = new AnneauMort(8, Fe); var t = new float[80 * 8]; var vide = new float[80 * 8];
            for (int i = 0; i < 80; i++) t[i * 8 + 5] = 0.1f;
            Action<float[], int> jouer = (x, s) => { for (int k = 0; k < s * 100; k++) { a.GarderSans(x, 80); a.GarderAvec(x, 80); } };
            jouer(t, 75);
            var v = a.Voies(a.Images);
            for (int c = 0; c < 8; c++) Assert.Equal(c == 5 ? -20 : -120, v[c], 1);
            Assert.True(new MortGardee { Voies = v }.AutourDuJoueur);
            jouer(vide, 40);
            Assert.All(a.Voies(a.Images), x => Assert.Equal(-120, x));
            Assert.False(new MortGardee { Voies = a.Voies(a.Images) }.AutourDuJoueur);
            Assert.Null(new MortGardee { Voies = new[] { -20.0, -20 } }.AutourDuJoueur); Assert.Null(new MortGardee().AutourDuJoueur);
            Assert.Contains("7.1", AudioJeu5.TexteVoies(new MortGardee { Voies = v })); Assert.Equal("", AudioJeu5.TexteVoies(new MortGardee()));
        }

        // ------------------------------------------------------------------ le côté

        /// <summary>32 s : fond et sons du joueur au centre, puis « g » et « d » de fin − 1,5 s à fin − 0,1 s, puis le silence.</summary>
        private static float[] Scene(double g, double d, double fin, bool silence, int fe = 48000)
        {
            var t = new float[2 * 32 * fe]; var a = new Random(3);
            for (int i = 0; i < 32 * fe; i++)
            {
                double s = i / (double)fe;
                if (silence && s >= fin && s < fin + 0.7) continue;
                t[2 * i] = (float)(0.003 * (a.NextDouble() - 0.5)); t[2 * i + 1] = (float)(0.003 * (a.NextDouble() - 0.5));
                double c = s % 0.5 < 0.06 ? 0.2 * (a.NextDouble() - 0.5) : 0; t[2 * i] += (float)c; t[2 * i + 1] += (float)c;   // tes pas
                if (s < fin - 1.5 || s > fin - 0.1) continue;
                t[2 * i] += (float)(g * (a.NextDouble() - 0.5)); t[2 * i + 1] += (float)(d * (a.NextDouble() - 0.5));
            }
            return t;
        }

        [Theory]
        [InlineData(0.8, 0.3, -1)] [InlineData(0.3, 0.8, 1)] [InlineData(0.6, 0.6, 0)] [InlineData(0, 0, 0)]
        public void Le_cote_est_dit_seulement_s_il_s_entend(double g, double d, int attendu)
        {
            foreach (int fe in new[] { 44100, 48000 })
            {
                var r = ReecouteMort.Analyser(Scene(g, d, 29.4, true, fe), fe, 30);
                Assert.True(r.SilenceVu); Assert.InRange(r.Fin, 29.36, 29.44);   // la mort, pas la touche
                Assert.Equal(attendu, r.Verdict);
                if (attendu != 0) Assert.InRange(r.PremierAvant, 1.3, 1.6);
            }
        }

        [Fact]
        public void Sans_silence_du_jeu_c_est_la_touche_qui_compte()
        {
            var r = ReecouteMort.Analyser(Scene(0.8, 0.3, 30, false), 48000, 30);
            Assert.False(r.SilenceVu); Assert.Equal(30, r.Fin, 2); Assert.Equal(-1, r.Verdict);
            string detail; Avalonia.Media.Color c;
            Assert.Contains("gauche", AudioJeu5.TexteMort(r, out detail, out c)); Assert.Contains("la touche", detail);
        }

        /// <summary>La touche est souvent appuyée 3 s après la mort : sans silence du jeu, le son d'avant la mort est retrouvé.</summary>
        [Fact]
        public void Touche_tardive_sans_silence_le_cote_est_retrouve()
        {
            var r = ReecouteMort.Analyser(Scene(0.8, 0.3, 26.5, false), 48000, 30);
            Assert.False(r.SilenceVu); Assert.Equal(-1, r.Verdict); Assert.InRange(r.PremierAvant, 4.8, 5.1); Assert.Equal(6, r.FenetreS);
            r = ReecouteMort.Analyser(Scene(0.8, 0.3, 22, false), 48000, 30);   // trop loin : rien n'est inventé
            Assert.Equal(0, r.Verdict); Assert.Equal(3, r.FenetreS);
        }

        [Fact]
        public void Son_vide_ou_muet_pas_d_erreur()
        {
            Assert.Equal(0, ReecouteMort.Analyser(new float[0], 48000, 30).Verdict);
            var r = ReecouteMort.Analyser(new float[2 * 48000 * 5], 48000, 4);
            Assert.Equal(0, r.Verdict); Assert.False(r.SilenceVu);
        }

        [Fact]
        public void Les_deux_ecoutes_ont_le_meme_volume()
        {
            var s = Enumerable.Range(0, 2000).Select(i => (float)Math.Sin(i) * 0.1f).ToArray(); var v = s.Select(x => x * 4).ToArray();
            float ks, kv; ReecouteMort.MemeVolume(s, v, out ks, out kv);
            Assert.Equal(1f, ks); Assert.Equal(0.25f, kv, 3);
            var e = AudioJeu5.Extrait(s, 1000, 0.2, 0.7, 1); Assert.Equal(1000, e.Length); Assert.Equal(0f, e[0]); Assert.Equal(s[400 + 500], e[500]);
        }

        // ------------------------------------------------------------------ derrière

        /// <summary>
        /// 32 s de jeu passées dans l'anneau, comme le moteur : ambiance sur toutes les voies, pas du joueur au centre, écho
        /// partout ; « tirs » : le joueur tire de 27 à 29,4 s (centre et avant, écho sur l'arrière). « source » : gain par voie
        /// d'un ennemi qui marche (un pas de 90 ms toutes les 330 ms) de 27,5 à 29,4 s. Mort à 29,4 s, touche à 30 s.
        /// </summary>
        private static AnalyseMort Jouer(int canaux, double[] source, bool tirs, double force = 0.12, int fe = 48000)
        {
            var anneau = new AnneauMort(canaux, fe); var a = new Random(11); int paquet = fe / 100; long touche = 0;
            var t = new float[paquet * canaux]; Func<double> b = () => a.NextDouble() * 2 - 1;
            for (long i = 0; i < 32L * fe; i += paquet)
            {
                for (int j = 0; j < paquet; j++)
                {
                    double s = (i + j) / (double)fe; bool muet = s >= 29.4 && s < 30.1;
                    double pasJoueur = s % 0.5 < 0.06 ? 0.05 * b() : 0, dt = s % 0.09, tir = tirs && s > 27 && s < 29.4 ? 0.5 * Math.Exp(-dt / 0.02) * b() : 0;
                    double echo = tirs && s > 27 && s < 29.4 ? 0.06 * Math.Exp(-dt / 0.06) : 0, ennemi = s >= 27.5 && s < 29.4 && (s - 27.5) % 0.33 < 0.09 ? force * b() : 0;
                    for (int c = 0; c < canaux; c++)
                        t[j * canaux + c] = muet || c == 3 ? 0 : (float)(0.002 * b() + echo * b() + (c == 2 ? pasJoueur + tir : c < 2 ? 0.5 * tir : 0) + source[c] * ennemi);
                }
                if (i == 30L * fe) touche = anneau.Images;
                anneau.GarderSans(t, paquet); anneau.GarderAvec(t, paquet);
            }
            short[] sans, avec; long position;
            Assert.True(anneau.Copier(touche, out sans, out avec, out position));
            return ReecouteMort.Analyser(sans.Select(x => x / 32768f).ToArray(), fe, position / (double)fe, anneau.Autour(touche), canaux);
        }

        [Theory]
        [InlineData(8, "0 0 0 0 0.7 0.7 0 0", true, 0)]      // droit derrière
        [InlineData(8, "0 0 0 0 1 0 0 0", true, -1)]
        [InlineData(8, "0 0 0 0 0 1 0 0", true, 1)]
        [InlineData(8, "0 0 0 0 0 0 1 0", false, 0)]         // plein côté
        [InlineData(8, "0.7 0 0 0 0 0 0.7 0", false, 0)]
        [InlineData(8, "1 0 0 0 0 0 0 0", false, 0)]         // devant
        [InlineData(8, "0.4 0.4 0.4 0 0.4 0.4 0.4 0.4", false, 0)]   // partout
        [InlineData(6, "0 0 0 0 0.7 0.7", true, 0)]
        [InlineData(6, "0 0 0 0 0 1", true, 1)]
        [InlineData(6, "0.36 0 0 0 0.93 0", false, 0)]       // plein côté en 5.1
        public void Derriere_est_dit_seulement_quand_ca_vient_de_derriere(int canaux, string source, bool attendu, int cote)
        {
            var g = source.Split(' ').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            foreach (int fe in new[] { 44100, 48000 })
            {
                var r = Jouer(canaux, g, false, 0.12, fe);
                Assert.True(r.ArriereConnu); Assert.True(r.SilenceVu); Assert.Equal(attendu, r.Derriere); Assert.Equal(cote, r.CoteDerriere);
                if (attendu) Assert.InRange(r.DerriereAvant, 1.5, 2.05);   // (le premier pas tombe sur un pas du joueur : en 5.1, le deuxième est le premier net)
            }
        }

        [Fact]
        public void Tes_propres_tirs_et_leur_echo_ne_font_pas_un_ennemi_derriere()
        {
            Assert.False(Jouer(8, new double[8], true).Derriere); Assert.False(Jouer(6, new double[6], true).Derriere);
            Assert.False(Jouer(8, new double[8], false).Derriere);
            Assert.True(Jouer(8, new[] { 0, 0, 0, 0, 0, 1.0, 0, 0 }, true, 0.5).Derriere);   // un tir derrière, plus fort que l'écho : entendu entre tes tirs
        }

        [Fact]
        public void En_stereo_ou_sur_une_fiche_abimee_rien_n_est_dit_de_l_arriere()
        {
            Assert.Null(new AnneauMort(2, Fe).Autour(0));
            var t = Scene(0.8, 0.3, 29.4, true);
            foreach (var r in new[] { ReecouteMort.Analyser(t, 48000, 30), ReecouteMort.Analyser(t, 48000, 30, new byte[3], 8), ReecouteMort.Analyser(t, 48000, 30, new byte[800], 2) })
            { Assert.False(r.ArriereConnu); Assert.False(r.Derriere); Assert.Equal(-1, r.Verdict); }
            Assert.False(ReecouteMort.Analyser(t, 48000, 30, new byte[80], 8).Derriere);   // plus court que le son
        }

        [Fact]
        public void Le_texte_dit_derriere_et_l_autre_cote()
        {
            string d; Avalonia.Media.Color c;
            var a = new AnalyseMort { ArriereConnu = true, SilenceVu = true, Derriere = true, CoteDerriere = 1, DerriereAvant = 1.2, Verdict = 1 };
            Assert.Equal("Juste avant, un son venait de derrière toi, à droite.", AudioJeu5.TexteMort(a, out d, out c)); Assert.Contains("1,2 s avant ta mort", d);
            Assert.Equal("", AudioJeu5.TexteAutreCote(a));
            a.Verdict = -1; Assert.Contains("gauche", AudioJeu5.TexteAutreCote(a));
            a.Derriere = false; Assert.Contains("ça venait de la gauche", AudioJeu5.TexteMort(a, out d, out c)); Assert.Equal("", AudioJeu5.TexteAutreCote(a));
            a.Verdict = 0; AudioJeu5.TexteMort(a, out d, out c); Assert.Contains("Derrière toi non plus", d);
        }

        [Theory]
        [InlineData("5.38", "5.38", true)] [InlineData("5.38|vue", "5.38", false)] [InlineData("5.37", "", false)] [InlineData("5.36", "", false)]
        [InlineData("", "", false)] [InlineData("n'importe quoi", "", false)]
        public void Une_mise_a_jour_ratee_est_dite_une_fois(string contenu, string ratee, bool aDire)
        {
            bool dire; Assert.Equal(ratee, MisesAJourAuto5.VersionRatee(contenu, "5.37", out dire)); Assert.Equal(aDire, dire);
        }

        // ------------------------------------------------------------------ rien pendant la partie, réglages, langues

        [Fact]
        public void Rien_n_est_montre_tant_que_le_jeu_est_devant()
        {
            Assert.True(AudioJeu5.CacherMort(true, false));
            Assert.False(AudioJeu5.CacherMort(true, true)); Assert.False(AudioJeu5.CacherMort(false, false));
        }

        [Fact]
        public void Reglages_relus_et_libres_en_mode_tournoi()
        {
            var r = ReglagesMoteurSon.Lire("{\"Actif\":true}");
            Assert.True(r.Mort); Assert.Equal(0x79, r.ToucheMort);
            string avant = r.SignatureSon();
            r.Mort = false; r.ToucheMort = 0x7A;
            var relu = r.Copie(); Assert.False(relu.Mort); Assert.Equal(0x7A, relu.ToucheMort);
            Assert.Equal(avant, relu.SignatureSon());
            Assert.Equal(0x79, ReglagesMoteurSon.Lire("{\"ToucheMort\":65}").ToucheMort);   // une lettre : refusée
            Assert.Equal("F8 F10 F11", string.Join(" ", ReecouteMort.Touches.Select(ReecouteMort.NomTouche)));
        }
    }

    [Collection("Fichiers")]
    public class MortFichiers : IDisposable
    {
        private readonly Fichiers dossiers = new Fichiers();   // dossiers de Velox dans un dossier d'essai
        public void Dispose() { dossiers.Dispose(); }

        private readonly HashSet<int> enfoncees = new HashSet<int>();
        private long heure = 100000;

        private static void Jouer(VeilleurMort v, int secondes)
        {
            var a = v.Anneau(2, 8000); var t = new float[1600];
            for (int i = 0; i < t.Length; i++) t[i] = 0.25f;
            for (int k = 0; k < secondes * 10; k++) { a.GarderSans(t, 800); a.GarderAvec(t, 800); }
        }
        private string Tour(VeilleurMort v, int ms = 15) { heure += ms; return v.Tour(); }
        private void Appuyer(VeilleurMort v, params int[] touches)
        {
            foreach (int k in touches) enfoncees.Add(k);
            Assert.Null(Tour(v)); enfoncees.Clear(); Assert.Null(Tour(v));
        }

        [Fact]
        public void La_touche_garde_une_mort_et_les_raccourcis_voisins_non()
        {
            var v = new VeilleurMort(enfoncees.Contains, () => heure);
            v.Reglage("Net Ultra"); v.Suivre(true, 0x79, "", 2, 8000);
            Assert.Null(Tour(v)); Assert.Null(v.Anneau(2, 8000));         // pas de jeu : ni mémoire, ni touche
            enfoncees.Add(0x79); Tour(v);
            v.Suivre(true, 0x79, "cod", 2, 8000); Tour(v); Jouer(v, 10); Assert.Null(Tour(v, 3000));   // déjà enfoncée à l'arrivée du jeu
            enfoncees.Clear(); Tour(v);
            Appuyer(v, 0x79, 0x12); Assert.Null(Tour(v, 3000));           // Alt+F10 : NVIDIA
            Appuyer(v, 0x79, 0x11, 0x12); Assert.Null(Tour(v, 3000));     // Ctrl+Alt+F10 : profil suivant de Velox
            Appuyer(v, 0x7A); Assert.Null(Tour(v, 3000));
            Assert.Empty(ReecouteMort.Lister());

            Appuyer(v, 0x79); Appuyer(v, 0x79);                           // deux appuis : la même mort
            Jouer(v, 2);
            string nom = Tour(v, 2000);
            Assert.False(string.IsNullOrEmpty(nom)); Assert.Null(Tour(v, 1000));
            var m = Assert.Single(ReecouteMort.Lister());
            Assert.Equal("cod", m.Jeu); Assert.Equal("Net Ultra", m.Reglage); Assert.Equal(10, m.Touche, 2);
            Assert.Equal(new[] { -12.0, -12.0 }, m.Voies);
            int fe; var son = ReecouteMort.LireWav(ReecouteMort.Chemin(m.Base, true), out fe);
            Assert.Equal(8000, fe); Assert.Equal(2 * 12 * 8000, son.Length); Assert.Equal(0.25f, son[5000], 3);

            v.Suivre(true, 0x79, "", 2, 8000); Tour(v); Assert.Null(v.Anneau(2, 8000));   // jeu fermé : mémoire rendue
        }

        /// <summary>7.1 : la mort gardée est ce que le casque a reçu, son 3D compris, et la recalculer depuis ses voies redonne
        /// exactement le même son. Les trois dernières seulement gardent leurs voies.</summary>
        [Theory]
        [InlineData(1)] [InlineData(3)]
        public void Le_son_3D_de_la_partie_est_dans_la_mort(int profil)
        {
            const int Fe = 48000; var v = new VeilleurMort(enfoncees.Contains, () => heure);
            v.Suivre(true, 0x79, "cod", 8, Fe); Tour(v); v.Relief = profil;
            var a = v.Anneau(8, Fe); var alea = new Random(4); var son = new Son3D(8, Fe); float gain = 1; var t = new float[480 * 8]; var o = new float[960];
            Action<int> jouer = s => { for (int k = 0; k < 100 * s; k++) {
                for (int i = 0; i < 480; i++) { float x = k % 30 < 8 ? (float)(0.1 * (alea.NextDouble() - 0.5)) : 0; t[i * 8 + 4] = x; t[i * 8] = 0.02f * (float)Math.Sin(i * 0.13); }
                a.GarderSans(t, 480); a.GarderVoies(t, 480); son.Choisir(profil); son.Traiter(t, 480, o, ref gain);
                for (int i = 0; i < 960; i++) o[i] *= 0.4f;            // volume d'écoute du joueur : il ne doit pas être dans la mort
                a.GarderEcoute(o, 480, 0.5f / 0.4f); } };
            jouer(5); Appuyer(v, 0x79); jouer(2); string nom = Tour(v, 2000);
            var m = Assert.Single(ReecouteMort.Lister()); Assert.Equal(profil, m.Son3D); Assert.True(m.VoiesGardees); Assert.Contains("agissait bien", AudioJeu5.TexteSon3DMort(m));
            int fe, c; var avec = ReecouteMort.LireWav(ReecouteMort.Chemin(nom, true), out fe); var voies = ReecouteMort.LireWavVoies(ReecouteMort.CheminVoies(nom), out fe, out c);
            Assert.Equal(8, c); Assert.Equal(avec.Length / 2, voies.Length / 8);
            var refait = ReecouteMort.AvecSon3D(voies, c, fe, profil); var coupe = ReecouteMort.AvecSon3D(voies, c, fe, 0); double ecart = 0;
            for (int i = 2 * 4800; i < avec.Length; i++) { Assert.InRange(avec[i] - refait[i], -0.0005f, 0.0005f); ecart = Math.Max(ecart, Math.Abs(avec[i] - coupe[i])); }
            Assert.True(ecart > 0.01, "le son 3D ne change rien : " + ecart);
        }

        [Fact]
        public void Une_mort_ratee_se_voit_puis_s_oublie()
        {
            Assert.Null(ReecouteMort.Echec()); var d = new DateTime(2026, 12, 30, 18, 28, 29);
            ReecouteMort.NoterEchec(d); Assert.Equal(d, ReecouteMort.Echec());
            ReecouteMort.Ecrire(d, "cod", "", 8000, 100, new short[400], new short[400]); Assert.Null(ReecouteMort.Echec());
            ReecouteMort.Preparer(); Assert.Single(ReecouteMort.Lister());   // la préparation du moteur ne laisse rien
            Assert.Equal("", AudioJeu5.TexteSon3DMort(new MortGardee()));
        }

        [Fact]
        public void Trois_morts_gardent_leurs_voies()
        {
            var t = new short[400]; var d = new DateTime(2026, 12, 30, 20, 0, 0);
            for (int i = 0; i < 5; i++) ReecouteMort.Ecrire(d.AddMinutes(i), "cod", "", 8000, 100, t, t, null, null, new short[1600], 8, 3);
            Assert.Equal(new[] { true, true, true, false, false }, ReecouteMort.Lister().Select(x => x.VoiesGardees).ToArray());
            foreach (var m in ReecouteMort.Lister()) Assert.True(ReecouteMort.Effacer(m.Base));
            Assert.Empty(Directory.GetFiles(ReecouteMort.Dossier));
        }

        [Fact]
        public void Dix_morts_au_plus_et_une_mort_s_efface_en_entier()
        {
            var t = new short[400]; var d = new DateTime(2026, 12, 27, 20, 0, 0);
            for (int i = 0; i < 13; i++) ReecouteMort.Ecrire(d.AddMinutes(i), "cod", "", 8000, 100, t, t, null, i == 12 ? new byte[] { 0, 7, 255 } : null);
            var l = ReecouteMort.Lister();
            Assert.Equal(new byte[] { 0, 7, 255 }, l[0].Autour); Assert.Null(l[1].Autour);
            Assert.Equal(10, l.Count); Assert.Equal(d.AddMinutes(12), l[0].Quand); Assert.Equal(d.AddMinutes(3), l[9].Quand);
            Assert.Equal(30, Directory.GetFiles(ReecouteMort.Dossier).Length);
            Assert.True(ReecouteMort.Effacer(l[0].Base));
            Assert.Equal(27, Directory.GetFiles(ReecouteMort.Dossier).Length);
            File.WriteAllText(Path.Combine(ReecouteMort.Dossier, "abime.json"), "{"); File.Delete(ReecouteMort.Chemin(l[1].Base, true));
            Assert.Equal(8, ReecouteMort.Lister().Count);                 // fiche abîmée ou son disparu : ignorés
        }
    }
}
