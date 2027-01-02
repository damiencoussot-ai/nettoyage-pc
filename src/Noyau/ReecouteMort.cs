// Velox - « Réécouter ma mort » (Premium) : les morts mises de côté par le moteur (voir AnneauMort.cs), et ce qu'on peut en
// dire honnêtement. Chaque mort tient en trois fichiers sur le PC du joueur, rien n'est envoyé : le son sans Velox, le son
// avec Velox (tel que le casque l'a reçu, son 3D compris), et une fiche. Les dix dernières sont gardées (environ 12 Mo
// chacune) ; en 5.1 ou 7.1, les trois dernières gardent aussi chaque voie, pour réentendre la mort avec chaque son 3D.
//
// Le côté : dans un son stéréo, seuls la gauche et la droite se distinguent. Un son au centre peut venir de devant, de
// derrière ou du joueur lui-même : Velox le dit, il ne devine pas. Derrière : quand le jeu envoie du 5.1 ou du 7.1, le niveau
// de chaque voie est noté dans la fiche tous les 20 ms (AnneauMort.Autour), et un son porté surtout par l'arrière est dit
// « derrière toi ». Jamais « devant » : c'est aussi là que sortent les tirs et les pas du joueur. Mesuré sur de vraies parties (27 et 29/11/2026) : au
// moment d'une mort, Call of Duty coupe tout son pendant 0,6 à 1 s, et les tirs reçus juste avant sont nettement d'un côté
// (de 5 à 10 dB) alors que les sons du joueur sont au centre.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace NettoyagePC
{
    /// <summary>Une mort gardée : la fiche (les sons sont lus à la demande).</summary>
    internal sealed class MortGardee
    {
        public string Base = "", Jeu = "", Reglage = "";
        public DateTime Quand;
        /// <summary>Instant de la touche dans le son (secondes).</summary>
        public double Touche;
        /// <summary>Niveau moyen de chaque voie reçue du jeu (dB, −120 : rien), ordre de Windows. Vide : mort d'une version d'avant.</summary>
        public double[] Voies = new double[0];

        /// <summary>5.1 ou 7.1 : niveau de chaque voie tous les 20 ms (AnneauMort.Autour). Null en stéréo ou avant la 5.37.</summary>
        public byte[] Autour;

        /// <summary>Profil du son 3D qui jouait vraiment au moment de la touche (0 : aucun) ; −1 : mort d'avant la 6.0.</summary>
        public int Son3D = -1;

        /// <summary>Chaque voie est gardée : la mort peut être réentendue avec chaque son 3D.</summary>
        public bool VoiesGardees;

        /// <summary>En 5.1 ou 7.1 : le jeu a-t-il vraiment envoyé du son sur les côtés ou l'arrière ? Null en stéréo.</summary>
        public bool? AutourDuJoueur { get { return Voies.Length != 6 && Voies.Length != 8 ? (bool?)null : Voies.Skip(4).Any(x => x > -80); } }
    }

    /// <summary>Un moment où le son vient nettement d'un côté.</summary>
    internal sealed class SonDeCote
    {
        public double Debut, Fin;
        /// <summary>−1 : à gauche, +1 : à droite.</summary>
        public int Cote;
        internal double Energie, EnergieG, EnergieD;
    }

    /// <summary>Ce que le son dit de cette mort.</summary>
    internal sealed class AnalyseMort
    {
        public double Duree;
        /// <summary>Fin utile (secondes) : la mort si le jeu s'est tu, sinon la touche.</summary>
        public double Fin; public bool SilenceVu;
        /// <summary>Niveau à gauche et à droite (0 à 1), tous les PasS.</summary>
        public float[] Gauche, Droite;
        public List<SonDeCote> Cotes = new List<SonDeCote>();
        /// <summary>D'où venait le son le plus fort sur un côté dans les dernières secondes : −1, +1, 2 (les deux), 0 (rien de net).</summary>
        public int Verdict;
        /// <summary>Durée regardée avant la fin (secondes) : plus longue si le jeu ne s'est pas tu et que rien ne ressort juste avant la touche.</summary>
        public double FenetreS = ReecouteMort.VerdictS;
        /// <summary>Première fois où ce côté s'est fait entendre dans les cinq dernières secondes (secondes avant la fin).</summary>
        public double PremierAvant;
        /// <summary>Vrai si l'arrière a pu être jugé (jeu en 5.1 ou 7.1).</summary>
        public bool ArriereConnu;
        /// <summary>Niveau de l'arrière (0 à 1), tous les PasS. Null si inconnu.</summary>
        public float[] Arriere;
        /// <summary>Moments où le son venait surtout de derrière (Cote 0 : derrière, sans côté net).</summary>
        public List<SonDeCote> Derrieres = new List<SonDeCote>();
        /// <summary>Un son net venait de derrière dans les dernières secondes ; son côté (−1, 0, +1) ; quand il a commencé.</summary>
        public bool Derriere; public int CoteDerriere; public double DerriereAvant;
        public const double PasS = 0.02;
    }

    internal static class ReecouteMort
    {
        public const int Max = 10;
        /// <summary>Morts dont chaque voie est gardée à part (environ 25 Mo chacune en 7.1).</summary>
        public const int MaxVoies = 3;
        /// <summary>Touches proposées : F8, F10, F11 (F9 sert aux « tics », F12 aux captures de Steam).</summary>
        public static readonly int[] Touches = { 0x77, 0x79, 0x7A };
        public const int ToucheDeBase = 0x79;
        public static string NomTouche(int vk) { return "F" + (vk - 0x6F).ToString(CultureInfo.InvariantCulture); }

        public static string Dossier { get { return Path.Combine(Chemins.Local, "morts"); } }

        // ------------------------------------------------------------------ fichiers

        /// <summary>Écrit une mort (la fiche en dernier : sans elle, la mort n'existe pas), puis retire les plus anciennes.
        /// Rend son nom.</summary>
        internal static string Ecrire(DateTime quand, string jeu, string reglage, int fe, long position, short[] sans, short[] avec, double[] voies = null, byte[] autour = null, short[] parVoie = null, int canaux = 0, int son3D = -1)
        {
            Directory.CreateDirectory(Dossier);
            string nom = quand.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture), b = Path.Combine(Dossier, nom);
            try
            {
                EcrireWav(b + "-sans.wav", sans, fe); EcrireWav(b + "-avec.wav", avec, fe);
                if (parVoie != null) { try { EcrireWav(CheminVoies(nom), parVoie, fe, canaux); } catch { try { File.Delete(CheminVoies(nom)); } catch { } } }   // en plus : sans elles, la mort reste entière
                FichierPartage.Remplacer(b + ".json", Json.Ecrire(Fiche(quand, jeu, reglage, position / (double)fe, voies, autour, son3D)));
            }
            catch { Effacer(nom); throw; }
            var gardees = Lister();
            foreach (var m in gardees.Skip(Max)) Effacer(m.Base);
            foreach (var m in gardees.Skip(MaxVoies)) { try { File.Delete(CheminVoies(m.Base)); } catch { } }
            try { File.Delete(FichierEchec); } catch { }
            return nom;
        }

        private static Dictionary<string, object> Fiche(DateTime quand, string jeu, string reglage, double touche, double[] voies, byte[] autour, int son3D)
        {
            return new Dictionary<string, object>
            {
                { "Quand", quand.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) }, { "Jeu", jeu }, { "Reglage", reglage }, { "Touche", touche },
                { "Voies", (voies ?? new double[0]).Select(x => (object)x).ToList() },
                { "Autour", autour == null ? "" : Convert.ToBase64String(autour) }, { "Son3D", son3D },
            };
        }

        private static string FichierEchec { get { return Path.Combine(Dossier, "echec.txt"); } }

        /// <summary>(moteur) La touche a été vue, mais la mort n'a pas pu être écrite : la page le dit (avant, rien ne le montrait).</summary>
        internal static void NoterEchec(DateTime quand)
        {
            try { Directory.CreateDirectory(Dossier); File.WriteAllText(FichierEchec, quand.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)); } catch { }
        }

        /// <summary>Quand la dernière mort n'a pas pu être écrite ; null si la dernière a bien été gardée.</summary>
        public static DateTime? Echec()
        {
            try
            {
                DateTime d;
                return File.Exists(FichierEchec) && DateTime.TryParseExact(File.ReadAllText(FichierEchec).Trim(), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null;
            }
            catch { return null; }
        }

        /// <summary>
        /// (moteur, au démarrage) Une fiche écrite pour rien : .NET charge tout de suite ce qu'il lui faudra à la première mort.
        /// Un programme déplacé ou remplacé pendant que le moteur tourne ne peut plus la faire échouer.
        /// </summary>
        internal static void Preparer()
        {
            var t = new short[2 * 64]; short[] v = new short[8 * 64]; string essai = Path.Combine(Path.GetTempPath(), "velox-mort-" + Environment.ProcessId + ".wav");
            try { EcrireWav(essai, t, 48000); EcrireWav(essai, v, 48000, 8); int c, f; LireWavVoies(essai, out f, out c); } finally { try { File.Delete(essai); } catch { } }
            var fiche = Json.Lire(Json.Ecrire(Fiche(DateTime.Now, "", "", 0, new[] { -20.0 }, new byte[8], 0))) as Dictionary<string, object>;
            LireVoies(fiche); LireAutour(fiche); Lister(); Echec();
            var a = new AnneauMort(8, 8000); var p = new float[8 * 80];
            for (int i = 0; i < 300; i++) { a.GarderSans(p, 80); a.GarderVoies(p, 80); a.GarderEcoute(p, 80, 1); }
            short[] s, e; long pos; a.Copier(a.Images, out s, out e, out pos); a.Voies(a.Images); a.Autour(a.Images); a.CopierVoies(a.Images);
        }

        /// <summary>Morts gardées, de la plus récente à la plus ancienne.</summary>
        public static List<MortGardee> Lister()
        {
            var l = new List<MortGardee>();
            try
            {
                if (!Directory.Exists(Dossier)) return l;
                foreach (var f in Directory.GetFiles(Dossier, "*.json"))
                {
                    try
                    {
                        var d = Json.Lire(FichierPartage.Lire(f)) as Dictionary<string, object>;
                        DateTime q;
                        string b = Path.GetFileNameWithoutExtension(f);
                        if (d == null || !DateTime.TryParseExact(Json.Texte(d, "Quand"), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out q)) continue;
                        if (!File.Exists(Chemin(b, false)) || !File.Exists(Chemin(b, true))) continue;
                        l.Add(new MortGardee { Base = b, Quand = q, Jeu = Json.Texte(d, "Jeu"), Reglage = Json.Texte(d, "Reglage"), Touche = Math.Max(0, Json.Double(d, "Touche")), Voies = LireVoies(d), Autour = LireAutour(d), VoiesGardees = File.Exists(CheminVoies(b)), Son3D = d.ContainsKey("Son3D") ? (int)Json.Long(d, "Son3D") : -1 });
                    }
                    catch { }
                }
            }
            catch { }
            return l.OrderByDescending(x => x.Quand).ToList();
        }

        private static double[] LireVoies(Dictionary<string, object> d)
        {
            object o; var l = d.TryGetValue("Voies", out o) ? o as System.Collections.IEnumerable : null;
            if (l == null || o is string) return new double[0];
            try { return l.Cast<object>().Take(16).Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray(); } catch { return new double[0]; }
        }

        private static byte[] LireAutour(Dictionary<string, object> d)
        {
            string s = Json.Texte(d, "Autour");
            if (string.IsNullOrEmpty(s)) return null;
            try { return Convert.FromBase64String(s); } catch { return null; }
        }

        public static string Chemin(string nom, bool avec) { return Path.Combine(Dossier, nom + (avec ? "-avec.wav" : "-sans.wav")); }

        /// <summary>Chaque voie de cette mort, après Pas boostés (5.1 ou 7.1, les trois dernières morts seulement).</summary>
        public static string CheminVoies(string nom) { return Path.Combine(Dossier, nom + "-voies.wav"); }

        /// <summary>Efface une mort. Vrai si plus rien n'en reste.</summary>
        public static bool Effacer(string nom)
        {
            bool ok = true;
            foreach (var f in new[] { Path.Combine(Dossier, nom + ".json"), Chemin(nom, false), Chemin(nom, true), CheminVoies(nom) }) { try { File.Delete(f); } catch { ok = false; } }
            return ok;
        }

        internal static void EcrireWav(string chemin, short[] d, int fe, int canaux = 2)
        {
            using (var f = new FileStream(chemin, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
            using (var w = new BinaryWriter(f))
            {
                int octets = d.Length * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + octets); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)1); w.Write((short)canaux); w.Write(fe); w.Write(fe * 2 * canaux); w.Write((short)(2 * canaux)); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(octets);
                w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(d.AsSpan()));
            }
        }

        /// <summary>Lit un son écrit par EcrireWav (stéréo, 16 bits).</summary>
        public static float[] LireWav(string chemin, out int fe)
        {
            var o = File.ReadAllBytes(chemin);
            if (o.Length < 48 || BitConverter.ToInt16(o, 22) != 2 || BitConverter.ToInt16(o, 34) != 16) throw new InvalidDataException("Son illisible.");
            fe = BitConverter.ToInt32(o, 24);
            if (fe < 8000 || fe > 384000) throw new InvalidDataException("Son illisible.");
            var t = new float[(o.Length - 44) / 4 * 2];
            for (int i = 0; i < t.Length; i++) t[i] = BitConverter.ToInt16(o, 44 + 2 * i) / 32768f;
            return t;
        }

        /// <summary>Lit un son de plusieurs voies écrit par EcrireWav (16 bits).</summary>
        internal static short[] LireWavVoies(string chemin, out int fe, out int canaux)
        {
            var o = File.ReadAllBytes(chemin); fe = canaux = 0;
            if (o.Length >= 44) { canaux = BitConverter.ToInt16(o, 22); fe = BitConverter.ToInt32(o, 24); }
            if (!NettoyagePC.Son3D.Possible(canaux) || fe < 8000 || fe > 384000 || BitConverter.ToInt16(o, 34) != 16) throw new InvalidDataException("Son illisible.");
            var t = new short[(o.Length - 44) / (2 * canaux) * canaux];
            Buffer.BlockCopy(o, 44, t, 0, 2 * t.Length);
            return t;
        }

        /// <summary>Cette mort, telle qu'elle sonne avec un autre choix de son 3D : même calcul que le moteur, à partir des voies
        /// gardées. Stéréo, au niveau des deux autres sons.</summary>
        internal static float[] AvecSon3D(short[] voies, int canaux, int fe, int profil)
        {
            int n = voies.Length / canaux, bloc = Math.Max(1, fe / 100); var r = new float[2 * n];
            var son = new Son3D(canaux, fe); var x = new float[bloc * canaux]; var y = new float[2 * bloc]; float gain = 1;
            for (int k = 0; k < 4; k++) { son.Choisir(profil); son.Traiter(x, bloc, y, ref gain); }   // fondu d'allumage passé dans le vide
            for (int p = 0; p < n; p += bloc)
            {
                int m = Math.Min(bloc, n - p);
                for (int i = 0; i < m * canaux; i++) x[i] = voies[p * canaux + i] / 16383.5f;   // gardées à moitié du niveau
                son.Choisir(profil); son.Traiter(x, m, y, ref gain);
                for (int i = 0; i < 2 * m; i++) r[2 * p + i] = 0.5f * y[i];
            }
            return r;
        }

        /// <summary>Gains pour écouter les deux au même volume : le plus fort est baissé (sinon « plus fort » paraît mieux).</summary>
        public static void MemeVolume(float[] sans, float[] avec, out float kSans, out float kAvec)
        {
            double es = 0, ea = 0;
            foreach (var v in sans) es += v * (double)v;
            foreach (var v in avec) ea += v * (double)v;
            kSans = kAvec = 1;
            if (es < 1e-9 || ea < 1e-9) return;
            if (ea > es) kAvec = (float)Math.Sqrt(es / ea); else kSans = (float)Math.Sqrt(ea / es);
        }

        // ------------------------------------------------------------------ analyse

        /// <summary>Écart gauche / droite (dB) à partir duquel un son est « d'un côté », et niveau au-dessus du fond.</summary>
        internal const double EcartCote = 4, AuDessusDuFond = 6;
        /// <summary>Le verdict porte sur ces dernières secondes.</summary>
        internal const double VerdictS = 3, AvantS = 5;
        /// <summary>Sans silence du jeu, la fin est la touche, souvent appuyée 2 ou 3 s après la mort : si rien ne ressort dans les
        /// VerdictS dernières secondes, Velox regarde jusque-là.</summary>
        internal const double VerdictLongS = 6;

        /// <summary>« Derrière » : son porté surtout par l'arrière, au moins ce temps-là dans les dernières secondes. Un écho très
        /// bref d'un tir du joueur ne suffit pas.</summary>
        internal const double DerriereMinS = 0.1;

        /// <summary>Bande des pas et des tirs (700 à 8000 Hz) : les graves (explosions, véhicules) ne disent pas le côté.
        /// (Filtres écrits pour 48 kHz : fréquences ramenées à celle du son.)</summary>
        internal static void Bande(int fe, out DemoAudio.Biquad haut, out DemoAudio.Biquad bas)
        {
            double kf = DemoAudio.Frequence / (double)fe;
            haut = DemoAudio.Biquad.PasseHaut(700 * kf, 0.7); bas = DemoAudio.Biquad.PasseBas(Math.Min(20000, 8000 * kf), 0.7);
        }

        /// <summary>Analyse le son d'origine (« sans Velox », stéréo) : la mort, les sons d'un côté, le verdict. « autour » (niveau
        /// de chaque voie, « canaux » voies) : dit aussi ce qui venait de derrière.</summary>
        public static AnalyseMort Analyser(float[] t, int fe, double touche, byte[] autour = null, int canaux = 0)
        {
            int pas = (int)(fe * AnalyseMort.PasS), n = t.Length / 2 / pas;
            var r = new AnalyseMort { Duree = t.Length / 2 / (double)fe, Gauche = new float[n], Droite = new float[n] };
            var eg = new double[n]; var ed = new double[n]; var muet = new bool[n];
            DemoAudio.Biquad hg, bg; Bande(fe, out hg, out bg); var hd = hg; var bd = bg;
            for (int k = 0; k < n; k++)
            {
                double sg = 0, sd = 0; float crete = 0;
                for (int i = k * pas; i < (k + 1) * pas; i++)
                {
                    float g = t[2 * i], d = t[2 * i + 1];
                    crete = Math.Max(crete, Math.Max(Math.Abs(g), Math.Abs(d)));
                    double x = bg.Passer(hg.Passer(g)), y = bd.Passer(hd.Passer(d));
                    sg += x * x; sd += y * y;
                }
                eg[k] = sg / pas; ed[k] = sd / pas; muet[k] = crete < 0.0002f;
            }
            r.Fin = Math.Max(0, Math.Min(r.Duree, touche));
            ChercherSilence(r, muet);
            int finK = Math.Min(n, (int)Math.Round(r.Fin / AnalyseMort.PasS));
            JugerArriere(r, autour, canaux, finK);
            // niveaux lissés sur 100 ms : un côté se juge sur un son entier, pas sur 20 ms
            var lg = Lisser(eg); var ld = Lisser(ed);
            var db = new double[n];
            for (int k = 0; k < n; k++)
            {
                db[k] = 10 * Math.Log10(lg[k] + ld[k] + 1e-12);
                r.Gauche[k] = Hauteur(eg[k]); r.Droite[k] = Hauteur(ed[k]);
            }
            var tri = Enumerable.Range(0, finK).Where(k => !muet[k]).Select(k => db[k]).OrderBy(x => x).ToList();
            if (tri.Count == 0) { Juger(r); return r; }
            double fond = Math.Max(-75, tri[tri.Count / 5]);
            SonDeCote c = null;
            for (int k = 0; k < finK; k++)
            {
                if (muet[k] || db[k] < fond + AuDessusDuFond) continue;
                double e = 10 * Math.Log10((ld[k] + 1e-12) / (lg[k] + 1e-12));
                if (Math.Abs(e) < EcartCote) continue;
                int cote = e > 0 ? 1 : -1; double debut = k * AnalyseMort.PasS, energie = lg[k] + ld[k];
                if (c != null && c.Cote == cote && debut - c.Fin <= 0.2) { c.Fin = debut + AnalyseMort.PasS; c.Energie += energie; }
                else r.Cotes.Add(c = new SonDeCote { Debut = debut, Fin = debut + AnalyseMort.PasS, Cote = cote, Energie = energie });
            }
            r.Cotes.RemoveAll(x => x.Fin - x.Debut < 0.07);
            Juger(r);
            return r;
        }

        /// <summary>
        /// Derrière ? Chaque enceinte tire vers sa direction, du poids de son niveau : la moyenne dit d'où vient le son à cet
        /// instant. Il vient de derrière si elle dépasse nettement les côtés (au-delà de 112° en 7.1, de 95° en 5.1), et si l'arrière sort de
        /// son propre fond. Un tir du joueur au même instant ramène la moyenne devant : Velox ne dit alors rien.
        /// </summary>
        private static void JugerArriere(AnalyseMort r, byte[] autour, int canaux, int finK)
        {
            if (autour == null || (canaux != 6 && canaux != 8) || autour.Length < canaux) return;
            int n = autour.Length / canaux; finK = Math.Min(finK, n);
            // cosinus de la direction de chaque voie (1 : devant, −1 : derrière) ; ordre de Windows : arrière avant côtés
            var vers = canaux == 8 ? new[] { 0.866, 0.866, 1, 0, -0.707, -0.707, 0, 0 } : new[] { 0.866, 0.866, 1, 0, -0.342, -0.342 };
            double limite = canaux == 8 ? -0.35 : -0.25;
            var voies = new double[canaux][];
            for (int c = 0; c < canaux; c++)
            {
                var e = new double[n];
                for (int k = 0; k < n; k++) { int o = autour[k * canaux + c]; e[k] = o == 0 ? 0 : Math.Pow(10, (o / 2.0 - 120) / 10); }
                voies[c] = e;   // (pas lissé : un pas derrière s'entend aussi entre deux balles du joueur)
                if (c == 4) r.Arriere = e.Select(x => (float)x).ToArray();
                else if (c == 5) r.Arriere = r.Arriere.Select((x, k) => Hauteur(x + e[k])).ToArray();
            }
            r.ArriereConnu = true;
            var db = new double[n]; for (int k = 0; k < n; k++) db[k] = 10 * Math.Log10(voies[4][k] + voies[5][k] + 1e-12);
            var tri = db.Take(finK).Where(x => x > -110).OrderBy(x => x).ToList();
            if (tri.Count == 0) return;
            double fond = Math.Max(-75, tri[tri.Count / 5]);
            SonDeCote m = null;
            for (int k = 0; k < finK; k++)
            {
                if (db[k] < fond + AuDessusDuFond) continue;
                double total = 0, y = 0;
                for (int c = 0; c < canaux; c++) if (c != 3) { total += voies[c][k]; y += voies[c][k] * vers[c]; }
                if (y > limite * total) continue;
                double debut = k * AnalyseMort.PasS;
                if (m == null || debut - m.Fin > 0.2) r.Derrieres.Add(m = new SonDeCote { Debut = debut });
                m.Fin = debut + AnalyseMort.PasS; m.Energie++; m.EnergieG += voies[4][k]; m.EnergieD += voies[5][k];
            }
            // (Energie : ici, le nombre de tranches vraiment portées par l'arrière)
            r.Derrieres.RemoveAll(x => x.Energie * AnalyseMort.PasS < 0.05);
            foreach (var x in r.Derrieres) x.Cote = CoteNet(x.EnergieG, x.EnergieD);
        }

        /// <summary>−1 ou +1 si un côté dépasse l'autre de EcartCote dB, sinon 0.</summary>
        private static int CoteNet(double g, double d)
        {
            double e = 10 * Math.Log10((d + 1e-12) / (g + 1e-12));
            return Math.Abs(e) < EcartCote ? 0 : e > 0 ? 1 : -1;
        }

        /// <summary>À la mort, le jeu coupe tout son (0,3 s au moins) : le dernier silence total autour de la touche. Le son qui
        /// le précède doit exister : un son absent depuis le début n'est pas une mort.</summary>
        private static void ChercherSilence(AnalyseMort r, bool[] muet)
        {
            int k1 = Math.Min(muet.Length, (int)((r.Fin + 2) / AnalyseMort.PasS)), k0 = Math.Max(1, (int)((r.Fin - 15) / AnalyseMort.PasS)), min = (int)(0.3 / AnalyseMort.PasS);
            for (int k = k1 - 1; k >= k0; k--)
            {
                if (!muet[k]) continue;
                int fin = k; while (k > 0 && muet[k - 1]) k--;
                if (k > 0 && fin - k + 1 >= min) { r.Fin = k * AnalyseMort.PasS; r.SilenceVu = true; return; }
            }
        }

        private static void Juger(AnalyseMort r)
        {
            if (!r.SilenceVu && !Ressort(r)) { r.FenetreS = VerdictLongS; if (!Ressort(r)) r.FenetreS = VerdictS; }
            double debut = r.Fin - r.FenetreS, loin = debut - (AvantS - VerdictS);
            if (ArriereNet(r))
            {
                var proches = r.Derrieres.Where(x => x.Fin > debut).ToList();
                r.Derriere = true; r.CoteDerriere = CoteNet(proches.Sum(x => x.EnergieG), proches.Sum(x => x.EnergieD));
                r.DerriereAvant = r.Fin - Math.Max(loin, r.Derrieres.First(x => x.Fin > loin).Debut);
            }
            double g = 0, d = 0;
            foreach (var c in r.Cotes.Where(x => x.Fin > debut)) { if (c.Cote < 0) g += c.Energie; else d += c.Energie; }
            if (g + d <= 0) return;
            r.Verdict = g > 2 * d ? -1 : d > 2 * g ? 1 : 2;
            if (r.Verdict == 2) return;
            r.PremierAvant = r.Fin - r.Cotes.First(x => x.Cote == r.Verdict && x.Fin > loin).Debut;
        }

        /// <summary>Un son net, sur un côté ou derrière, dans la durée regardée.</summary>
        private static bool Ressort(AnalyseMort r) { return r.Cotes.Exists(x => x.Fin > r.Fin - r.FenetreS) || ArriereNet(r); }
        private static bool ArriereNet(AnalyseMort r)
        {
            double n = r.Derrieres.Where(x => x.Fin > r.Fin - r.FenetreS).Sum(x => x.Energie);
            return n > 0 && n * AnalyseMort.PasS >= DerriereMinS;
        }

        private static double[] Lisser(double[] e)
        {
            var r = new double[e.Length];
            for (int k = 0; k < e.Length; k++)
            {
                double s = 0; int m = 0;
                for (int j = Math.Max(0, k - 2); j <= Math.Min(e.Length - 1, k + 2); j++) { s += e[j]; m++; }
                r[k] = s / m;
            }
            return r;
        }

        /// <summary>Hauteur dessinée : de −60 dB (rien) à −10 dB (plein).</summary>
        private static float Hauteur(double e) { return (float)Math.Max(0, Math.Min(1, (10 * Math.Log10(e + 1e-12) + 60) / 50)); }

        /// <summary>(mise au point) « --analyser-mort son.wav touche » : ce que Velox dirait des 30 s avant cet instant.</summary>
        public static int AnalyserFichier(string chemin, double touche)
        {
            int fe; var t = LireWav(chemin, out fe);
            int a = Math.Max(0, (int)((touche - AnneauMort.AvantS) * fe)), b = Math.Min(t.Length / 2, (int)((touche + AnneauMort.ApresS) * fe));
            var r = Analyser(t.AsSpan(2 * a, 2 * (b - a)).ToArray(), fe, touche - a / (double)fe);
            var c = CultureInfo.InvariantCulture; double d0 = a / (double)fe;
            Console.WriteLine("fin " + (d0 + r.Fin).ToString("F2", c) + (r.SilenceVu ? " (silence du jeu)" : " (touche)") + ", verdict " + r.Verdict + ", premier son de ce côté " + r.PremierAvant.ToString("F2", c) + " s avant");
            foreach (var x in r.Cotes.Where(x => x.Fin > r.Fin - 10)) Console.WriteLine("  " + (d0 + x.Debut).ToString("F2", c) + " à " + (d0 + x.Fin).ToString("F2", c) + (x.Cote < 0 ? " gauche" : " droite"));
            return 0;
        }
    }
}
