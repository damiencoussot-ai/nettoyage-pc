// Son 3D pour casque (src/Noyau/Son3D.cs) : direction, volume, changement sans claquement, et son d'avant inchangé quand il est coupé.
using System;
using NettoyagePC;
using Xunit;
using Xunit.Abstractions;

namespace Velox.Tests
{
    public class Son3DEssais
    {
        private const int V = 8, AvG = 0, Centre = 2, ArG = 4, ArD = 5, CoG = 6, CoD = 7;
        private readonly ITestOutputHelper sortie;
        public Son3DEssais(ITestOutputHelper s) { sortie = s; }

        private static float[] PasSur(params int[] voies)
        {
            var s = new Scene(1.5, V); var g = new double[V]; foreach (var v in voies) g[v] = 1 / Math.Sqrt(voies.Length);
            for (int k = 0; k < 4; k++) s.Ajouter(Scene.Pas(0.1, 70 + k), 0.1 + 0.35 * k, g);
            return s.Son;
        }

        private static float[] Rendre(float[] src, int profil, int bloc = 480, int fe = Scene.Fe, int voies = V)
        {
            var d = new Son3D(voies, fe); d.Choisir(profil); float gain = 1;
            var vide = new float[fe / 10 * voies]; d.Traiter(vide, fe / 10, new float[fe / 10 * 2], ref gain);   // fondu d'allumage passé
            int n = src.Length / voies; var r = new float[2 * n]; var o = new float[2 * bloc];
            for (int p = 0; p < n; p += bloc)
            {
                int m = Math.Min(bloc, n - p); var t = new float[m * voies]; Array.Copy(src, p * voies, t, 0, t.Length);
                d.Choisir(profil); d.Traiter(t, m, o, ref gain); Array.Copy(o, 0, r, 2 * p, 2 * m);
            }
            return r;
        }

        private static double Niveau(float[] t, int oreille) { double s = 0; for (int i = oreille; i < t.Length; i += 2) s += t[i] * (double)t[i]; return 10 * Math.Log10(s + 1e-20); }
        private static double Total(float[] t) { return 10 * Math.Log10(Math.Pow(10, Niveau(t, 0) / 10) + Math.Pow(10, Niveau(t, 1) / 10)); }

        /// <summary>Énergie d'une oreille autour d'une fréquence (dB).</summary>
        private static double Bande(float[] t, int oreille, double f)
        {
            var b = DemoAudio.Biquad.PasseBande(f, 3); double s = 0; for (int i = oreille; i < t.Length; i += 2) { double y = b.Passer(t[i]); s += y * y; }
            return 10 * Math.Log10(s + 1e-20);
        }

        [Fact]
        public void Coupe_le_son_reste_celui_d_avant_au_bit_pres()
        {
            var alea = new Random(5); var src = new float[4800 * V]; for (int i = 0; i < src.Length; i++) src[i] = (float)(alea.NextDouble() - 0.5);
            var r = new float[9600]; float g1 = 1; MoteurSon.ReunirStereo(src, 4800, V, r, Scene.Fe, ref g1);
            float gain = 1, monte = 1 - (float)Math.Exp(-1 / (0.1 * Scene.Fe));   // le calcul de la 5.36
            for (int i = 0; i < 4800; i++)
            {
                float g, d; AnneauMort.Stereo(src, i * V, V, out g, out d); g *= 2; d *= 2;
                float c = Math.Max(Math.Abs(g), Math.Abs(d)); gain += (1 - gain) * monte; if (c * gain > 0.98f) gain = 0.98f / c;
                Assert.Equal(g * gain, r[2 * i]); Assert.Equal(d * gain, r[2 * i + 1]);
            }
        }

        [Theory]
        [InlineData(1)] [InlineData(2)] [InlineData(3)]
        public void Derriere_ne_sonne_plus_comme_devant(int profil)
        {
            float g = 1; var a = new float[PasSur(AvG).Length / 4]; var b = new float[a.Length];
            MoteurSon.ReunirStereo(PasSur(AvG), a.Length / 2, V, a, Scene.Fe, ref g); MoteurSon.ReunirStereo(PasSur(ArG), b.Length / 2, V, b, Scene.Fe, ref g);
            Assert.Equal(a, b);   // sans le son 3D : exactement le même son
            var av = Rendre(PasSur(AvG), profil); var ar = Rendre(PasSur(ArG), profil);
            double ecart = 0; var fs = new double[] { 1500, 2000, 3000, 4000, 5000, 6000 };
            foreach (var f in fs) ecart += Math.Abs(Bande(av, 0, f) - Bande(ar, 0, f)) / fs.Length;
            sortie.WriteLine("profil {0} : écart avant / arrière {1:F1} dB", profil, ecart);
            Assert.True(ecart > 1.5, "écart " + ecart);
            // et l'autre oreille l'entend aussi (6 à 15 dB plus bas), alors qu'un pas devant à gauche n'y est jamais
            Assert.True(Niveau(av, 1) < -150);
            Assert.InRange(Niveau(ar, 0) - Niveau(ar, 1), 4, 15);
        }

        [Theory]
        [InlineData(1)] [InlineData(2)] [InlineData(3)]
        public void L_avant_est_intact_et_un_pas_autour_reste_aussi_fort_que_coupe(int profil)
        {
            var avant = PasSur(AvG, Centre); var sans = new float[avant.Length / 4]; float g = 1; MoteurSon.ReunirStereo(avant, sans.Length / 2, V, sans, Scene.Fe, ref g);
            var avec = Rendre(avant, profil); for (int i = 0; i < sans.Length; i++) Assert.Equal(sans[i], avec[i], 5);
            foreach (int v in new[] { ArG, CoG })
            {
                var s = PasSur(v); g = 1; MoteurSon.ReunirStereo(s, sans.Length / 2, V, sans, Scene.Fe, ref g); var a = Rendre(s, profil);
                double e = 0; var fs = new double[] { 1500, 2000, 2700, 3600, 4800, 6400 }; foreach (var f in fs) e += (Bande(a, 0, f) - Bande(sans, 0, f)) / fs.Length;
                sortie.WriteLine("profil {0}, voie {1} : {2:+0.0;-0.0} dB dans la zone des pas", profil, v, e);
                Assert.InRange(e, -1.0, profil == Son3D.Accentue ? 4.0 : 3.0);   // (accentué : un pas derrière ressort un peu plus)
            }
        }

        [Theory]
        [InlineData(1)] [InlineData(2)] [InlineData(3)]
        public void Chaque_son_reste_de_son_cote_et_la_face_au_milieu(int profil)
        {
            foreach (var v in new[] { AvG, ArG, CoG })
            {
                var g = Rendre(PasSur(v), profil); var d = Rendre(PasSur(v + 1), profil);
                Assert.True(Niveau(g, 0) - Niveau(g, 1) > 4, "voie " + v + " : " + (Niveau(g, 0) - Niveau(g, 1)));
                for (int i = 0; i < g.Length; i += 2) { Assert.Equal(g[i], d[i + 1], 6); Assert.Equal(g[i + 1], d[i], 6); }   // en miroir
            }
            var c = Rendre(PasSur(Centre), profil); for (int i = 0; i < c.Length; i += 2) Assert.Equal(c[i], c[i + 1]);
        }

        [Theory]
        [InlineData(1)] [InlineData(2)] [InlineData(3)]
        public void Meme_volume_moyen_que_sans(int profil)
        {
            double sans = 0, avec = 0; var places = new[] { new[] { AvG }, new[] { CoG }, new[] { ArG }, new[] { ArG, ArD }, new[] { Centre }, new[] { CoD } };
            foreach (var p in places)
            {
                var s = PasSur(p); var r = new float[s.Length / 4]; float g = 1; MoteurSon.ReunirStereo(s, r.Length / 2, V, r, Scene.Fe, ref g);
                sans += Total(r) / places.Length; avec += Total(Rendre(s, profil)) / places.Length;
            }
            sortie.WriteLine("profil {0} : {1:+0.0;-0.0} dB", profil, avec - sans);
            Assert.InRange(avec - sans, -2, profil == Son3D.Accentue ? 3 : 2);   // accentué : les échos ajoutent un peu de son autour, jamais devant
        }

        [Fact]
        public void Le_decoupage_en_paquets_ne_change_rien()
        {
            var s = PasSur(ArG, CoD); var a = Rendre(s, 3, 480); var b = Rendre(s, 3, 137);
            for (int i = 0; i < a.Length; i++) Assert.Equal(a[i], b[i], 5);
        }

        [Theory]
        [InlineData(44100)] [InlineData(96000)]
        public void Meme_timbre_a_une_autre_frequence(int fe)
        {
            // un son pur sur l'arrière gauche : même niveau à chaque oreille qu'à 48 kHz
            foreach (double f in new[] { 500.0, 2000, 4500, 8000 })
            {
                Func<int, float[]> son = e => { var t = new float[e / 2 * V]; for (int i = 0; i < e / 2; i++) t[i * V + ArG] = (float)(0.1 * Math.Sin(2 * Math.PI * f * i / e)); return t; };
                var a = Rendre(son(48000), 1); var b = Rendre(son(fe), 1, 480, fe); double c = 10 * Math.Log10(fe / 48000.0);
                for (int o = 0; o < 2; o++) Assert.InRange(Niveau(b, o) - c - Niveau(a, o), -0.5, 0.5);
            }
        }

        [Fact]
        public void Changer_de_son_ne_claque_pas_et_s_eteint_sans_reste()
        {
            var d = new Son3D(V, Scene.Fe); float gain = 1, avant = 0, saut = 0; long n = 0; var o = new float[960];
            foreach (int profil in new[] { 0, 3, 1, 2, 0 })
                for (int p = 0; p < 20; p++)
                {
                    var t = new float[480 * V]; for (int i = 0; i < 480; i++, n++) t[i * V + ArG] = (float)(0.3 * Math.Sin(2 * Math.PI * 300 * n / Scene.Fe));
                    d.Choisir(profil); d.Traiter(t, 480, o, ref gain);
                    for (int i = 0; i < 480; i++) { if (n > 480) saut = Math.Max(saut, Math.Abs(o[2 * i] - avant)); avant = o[2 * i]; }
                }
            Assert.False(d.Agit);
            Assert.True(saut < 0.3 * 2 * Math.PI * 300 / Scene.Fe * 2, "saut " + saut);
            d.Choisir(1); d.Traiter(new float[480 * V], 480, o, ref gain); Assert.All(o, v => Assert.Equal(0f, v));
        }

        [Fact]
        public void Jamais_de_saturation_et_peu_de_calcul()
        {
            var alea = new Random(9); var src = new float[Scene.Fe * 5 * V]; for (int i = 0; i < src.Length; i++) src[i] = (float)(alea.NextDouble() * 1.9 - 0.95);
            Rendre(src, 1); var m = System.Diagnostics.Stopwatch.StartNew(); var r = Rendre(src, 3); m.Stop();
            sortie.WriteLine("5 s de 7.1 plein en {0} ms ({1:F1} % d'un cœur)", m.ElapsedMilliseconds, m.ElapsedMilliseconds / 50.0);
            Assert.True(Mesure.Crete(r) <= 0.9801f); Assert.True(m.ElapsedMilliseconds < 2500);
        }

        /// <summary>« Accentué » : un pas derrière garde son attaque, puis des échos différents à chaque oreille ; devant reste sec.</summary>
        [Fact]
        public void Accentue_met_une_piece_autour_mais_pas_devant()
        {
            Func<int, int, double> queue = (voie, profil) =>
            {
                var t = new float[4800 * V]; t[480 * V + voie] = 0.5f; var r = Rendre(t, profil); double s = 0;
                for (int i = 2 * (480 + 480); i < r.Length; i++) s += r[i] * (double)r[i]; return 10 * Math.Log10(s / 0.25 + 1e-12);
            };
            sortie.WriteLine("après 10 ms : derrière profil 1 {0:F1}, accentué {1:F1} ; devant accentué {2:F1} dB", queue(ArG, 1), queue(ArG, 3), queue(AvG, 3));
            Assert.True(queue(AvG, 3) < -100); Assert.InRange(queue(ArG, 3), -14, -4); Assert.True(queue(ArG, 3) > queue(ArG, 1) + 10);
            // éteint puis rallumé : la pièce est vide
            var d = new Son3D(V, Scene.Fe); float g = 1; var o = new float[960]; var x = new float[480 * V]; for (int i = 0; i < 480; i++) x[i * V + ArG] = 0.3f;
            for (int k = 0; k < 10; k++) { d.Choisir(3); d.Traiter(x, 480, o, ref g); }
            for (int k = 0; k < 10; k++) { d.Choisir(0); d.Traiter(new float[480 * V], 480, o, ref g); }
            for (int k = 0; k < 10; k++) { d.Choisir(3); d.Traiter(new float[480 * V], 480, o, ref g); Assert.All(o, v => Assert.Equal(0f, v)); }
        }

        [Fact]
        public void La_preuve_n_est_montree_que_si_le_son_3D_agit()
        {
            var m = new ReglagesMoteurSon { Actif = true, Son3D = 3 }; Func<string, bool> agit = f => NettoyagePC.Nouveau.AudioJeu5.Son3DAgit(m, MoteurSon.LireLigneEtat("marche|32|0.0|" + f), null);
            Assert.True(agit("1||8|0.3|0|0|10|cod|0|0|0|0|0|1"));
            Assert.False(agit("1||8|0.3|0|0|10|cod|0|0|0|0|0|2")); Assert.False(agit("1||8|0.3|0|0|10|cod|0|0|0|0|0|0")); Assert.False(agit("0||8|0.3|0|0|10||0|0|0|0|0|1"));
            m.Son3D = 0; Assert.False(agit("1||8|0.3|0|0|10|cod|0|0|0|0|0|1"));
        }

        [Fact]
        public void En_5_1_aussi()
        {
            var s = new float[24000 * 6]; for (int i = 0; i < 24000; i++) s[i * 6 + 4] = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
            var r = Rendre(s, 2, 480, 48000, 6); Assert.True(Niveau(r, 0) > Niveau(r, 1) + 3);
            Assert.False(Son3D.Possible(2));
        }

        [Fact]
        public void Reglage_garde_borne_et_coupe_par_defaut()
        {
            Assert.Equal(0, new ReglagesMoteurSon().Son3D);
            Assert.Equal(0, ReglagesMoteurSon.Lire("{\"Actif\":true,\"Force\":100}").Son3D);
            Assert.Equal(3, ReglagesMoteurSon.Lire(new ReglagesMoteurSon { Son3D = 3 }.Json()).Son3D);
            Assert.Equal(3, ReglagesMoteurSon.Lire("{\"Son3D\":9}").Son3D);
            Assert.NotEqual(new ReglagesMoteurSon().SignatureSon(), new ReglagesMoteurSon { Son3D = 1 }.SignatureSon());   // verrouillé en tournoi
        }

        private static VoiesDuJeu Joue(int canaux, int secondes, params int[] voies)
        {
            var v = new VoiesDuJeu(canaux, 48000); var t = new float[480 * canaux]; var a = new Random(3);
            for (int k = 0; k < secondes * 100; k++)
            {
                Array.Clear(t, 0, t.Length);
                for (int i = 0; i < 480; i++) foreach (int c in voies) t[i * canaux + c] = (float)(0.1 * (a.NextDouble() * 2 - 1));
                v.Suivre(t, 480);
            }
            return v;
        }

        [Fact]
        public void JeuEnStereoDansUnCable71EstReconnu()
        {
            Assert.Equal(0, Joue(8, 19, 0, 1).Etat);
            Assert.Equal(2, Joue(8, 21, 0, 1).Etat);
            Assert.Equal(2, Joue(8, 21, 0, 1, 2, 3).Etat);   // centre et graves : toujours rien derrière
            Assert.Equal(0, Joue(8, 60).Etat);               // silence : rien à dire
            Assert.Equal(1, Joue(8, 1, 0, 1, 4).Etat);
            Assert.Equal(1, Joue(8, 1, 0, 1, 7).Etat);
            Assert.Equal(1, Joue(6, 1, 0, 1, 5).Etat);
            Assert.Contains("ArG vide", Joue(8, 21, 0, 1).Niveaux());
        }

        [Fact]
        public void EtatDesVoiesLuParLaPage()
        {
            var e = MoteurSon.LireLigneEtat("marche|32|0.0|1||8|0.3|0|0|10|cod|0|0|0|0|0|2");
            Assert.True(e.DevantSeulement);
            Assert.False(MoteurSon.LireLigneEtat("marche|32|0.0|1||8|0.3|0|0|10|cod|0|0|0|0|0").DevantSeulement);
            var m = new ReglagesMoteurSon { Actif = true, Son3D = Son3D.Profil1 };
            Assert.StartsWith("Ton jeu n'envoie rien", NettoyagePC.Nouveau.AudioJeu5.NoteSon3D(m, e, null));
            e = MoteurSon.LireLigneEtat("marche|32|0.0|1||8|0.3|0|0|10|cod|0|0|0|0|0|3");   // casque lui-même en 7.1
            Assert.False(e.DevantSeulement);
            Assert.StartsWith("Ton casque est réglé", NettoyagePC.Nouveau.AudioJeu5.NoteSon3D(m, e, null));
            Assert.Equal("", NettoyagePC.Nouveau.AudioJeu5.NoteSon3D(new ReglagesMoteurSon { Actif = true }, e, null));
        }

        [Fact]
        public void UnMenuEnStereoNeFaitPasOublierLes71()
        {
            var v = Joue(8, 1, 0, 1, 4); var t = new float[480 * 8];
            for (int i = 0; i < 480; i++) t[i * 8] = t[i * 8 + 1] = 0.1f;
            for (int k = 0; k < 6000; k++) v.Suivre(t, 480);   // une minute de musique devant
            Assert.Equal(1, v.Etat);
        }
    }
}
