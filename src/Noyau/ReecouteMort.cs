// Velox - « Réécouter ma mort » (Premium) : les morts mises de côté par le moteur (voir AnneauMort.cs), et ce qu'on peut en
// dire honnêtement. Chaque mort tient en trois fichiers sur le PC du joueur, rien n'est envoyé : le son sans Velox, le son
// avec Velox, et une fiche. Les dix dernières sont gardées (environ 12 Mo chacune).
//
// Le côté : dans un son stéréo, seuls la gauche et la droite se distinguent. Un son au centre peut venir de devant, de
// derrière ou du joueur lui-même : Velox le dit, il ne devine pas. Mesuré sur de vraies parties (27 et 29/11/2026) : au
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

        /// <summary>En 5.1 ou 7.1 : le jeu a-t-il vraiment envoyé du son sur les côtés ou l'arrière ? Null en stéréo.</summary>
        public bool? AutourDuJoueur { get { return Voies.Length != 6 && Voies.Length != 8 ? (bool?)null : Voies.Skip(4).Any(x => x > -80); } }
    }

    /// <summary>Un moment où le son vient nettement d'un côté.</summary>
    internal sealed class SonDeCote
    {
        public double Debut, Fin;
        /// <summary>−1 : à gauche, +1 : à droite.</summary>
        public int Cote;
        internal double Energie;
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
        /// <summary>Première fois où ce côté s'est fait entendre dans les cinq dernières secondes (secondes avant la fin).</summary>
        public double PremierAvant;
        public const double PasS = 0.02;
    }

    internal static class ReecouteMort
    {
        public const int Max = 10;
        /// <summary>Touches proposées : F8, F10, F11 (F9 sert aux « tics », F12 aux captures de Steam).</summary>
        public static readonly int[] Touches = { 0x77, 0x79, 0x7A };
        public const int ToucheDeBase = 0x79;
        public static string NomTouche(int vk) { return "F" + (vk - 0x6F).ToString(CultureInfo.InvariantCulture); }

        public static string Dossier { get { return Path.Combine(Chemins.Local, "morts"); } }

        // ------------------------------------------------------------------ fichiers

        /// <summary>Écrit une mort (la fiche en dernier : sans elle, la mort n'existe pas), puis retire les plus anciennes.
        /// Rend son nom.</summary>
        internal static string Ecrire(DateTime quand, string jeu, string reglage, int fe, long position, short[] sans, short[] avec, double[] voies = null)
        {
            Directory.CreateDirectory(Dossier);
            string nom = quand.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture), b = Path.Combine(Dossier, nom);
            try
            {
                EcrireWav(b + "-sans.wav", sans, fe); EcrireWav(b + "-avec.wav", avec, fe);
                FichierPartage.Remplacer(b + ".json", Json.Ecrire(new Dictionary<string, object>
                {
                    { "Quand", quand.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) }, { "Jeu", jeu }, { "Reglage", reglage }, { "Touche", position / (double)fe },
                    { "Voies", (voies ?? new double[0]).Select(x => (object)x).ToList() },
                }));
            }
            catch { Effacer(nom); throw; }
            foreach (var m in Lister().Skip(Max)) Effacer(m.Base);
            return nom;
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
                        l.Add(new MortGardee { Base = b, Quand = q, Jeu = Json.Texte(d, "Jeu"), Reglage = Json.Texte(d, "Reglage"), Touche = Math.Max(0, Json.Double(d, "Touche")), Voies = LireVoies(d) });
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

        public static string Chemin(string nom, bool avec) { return Path.Combine(Dossier, nom + (avec ? "-avec.wav" : "-sans.wav")); }

        /// <summary>Efface une mort. Vrai si plus rien n'en reste.</summary>
        public static bool Effacer(string nom)
        {
            bool ok = true;
            foreach (var f in new[] { Path.Combine(Dossier, nom + ".json"), Chemin(nom, false), Chemin(nom, true) }) { try { File.Delete(f); } catch { ok = false; } }
            return ok;
        }

        internal static void EcrireWav(string chemin, short[] d, int fe)
        {
            using (var f = new FileStream(chemin, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
            using (var w = new BinaryWriter(f))
            {
                int octets = d.Length * 2;
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + octets); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
                w.Write((short)1); w.Write((short)2); w.Write(fe); w.Write(fe * 4); w.Write((short)4); w.Write((short)16);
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

        /// <summary>Analyse le son d'origine (« sans Velox », stéréo) : la mort, les sons d'un côté, le verdict.</summary>
        public static AnalyseMort Analyser(float[] t, int fe, double touche)
        {
            int pas = (int)(fe * AnalyseMort.PasS), n = t.Length / 2 / pas;
            var r = new AnalyseMort { Duree = t.Length / 2 / (double)fe, Gauche = new float[n], Droite = new float[n] };
            var eg = new double[n]; var ed = new double[n]; var muet = new bool[n];
            // bande des pas et des tirs : les graves (explosions, véhicules) ne disent pas le côté
            // (filtres écrits pour 48 kHz : fréquences ramenées à celle du son)
            double kf = DemoAudio.Frequence / (double)fe, haut = Math.Min(20000, 8000 * kf);
            var hg = DemoAudio.Biquad.PasseHaut(700 * kf, 0.7); var hd = hg; var bg = DemoAudio.Biquad.PasseBas(haut, 0.7); var bd = bg;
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
            // niveaux lissés sur 100 ms : un côté se juge sur un son entier, pas sur 20 ms
            var lg = Lisser(eg); var ld = Lisser(ed);
            var db = new double[n];
            for (int k = 0; k < n; k++)
            {
                db[k] = 10 * Math.Log10(lg[k] + ld[k] + 1e-12);
                r.Gauche[k] = Hauteur(eg[k]); r.Droite[k] = Hauteur(ed[k]);
            }
            var tri = Enumerable.Range(0, finK).Where(k => !muet[k]).Select(k => db[k]).OrderBy(x => x).ToList();
            if (tri.Count == 0) return r;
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
            double g = 0, d = 0;
            foreach (var c in r.Cotes.Where(x => x.Fin > r.Fin - VerdictS)) { if (c.Cote < 0) g += c.Energie; else d += c.Energie; }
            if (g + d <= 0) return;
            r.Verdict = g > 2 * d ? -1 : d > 2 * g ? 1 : 2;
            if (r.Verdict == 2) return;
            r.PremierAvant = r.Fin - r.Cotes.First(x => x.Cote == r.Verdict && x.Fin > r.Fin - AvantS).Debut;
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
