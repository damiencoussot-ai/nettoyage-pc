// Velox 5.38 - réglage automatique, la partie son : plusieurs réglages de « Pas boostés » sont passés sur le VRAI son du
// jeu du joueur (des extraits gardés pendant sa partie, voir ExtraitsSon.cs), et comparés en chiffres sur les mêmes sons.
//
// Ce qui est mesuré, dans la bande des pas (700 à 8 000 Hz) : les sons brefs et faibles du jeu (des pas, mais aussi des
// recharges ou des chocs : le son seul ne les distingue pas), et pour chacun :
//   - le relief : de combien il dépasse ce qui jouait juste avant lui. C'est ce qui fait qu'on l'entend ;
//   - la remontée face aux sons forts (tirs, explosions) ;
// et sur tout l'extrait, ce qu'un réglage peut abîmer :
//   - le fond qui bouge (« pompage ») ;
//   - les petits claquements ajoutés (« tics »).
// Chaque réglage traite exactement les mêmes sons : la différence vient du réglage, pas de la partie. Ce que la mesure ne
// dit pas : le confort et le goût. Un écart faible ou irrégulier ne change donc jamais rien.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace NettoyagePC
{
    /// <summary>Un extrait du son du jeu, avant traitement (entrelacé).</summary>
    internal sealed class ExtraitSon
    {
        public float[] Son; public int Canaux, Frequence;
    }

    /// <summary>Un réglage essayé et ce qui a été mesuré (médianes sur tous les sons brefs de tous les extraits).</summary>
    internal sealed class MesureSon
    {
        public int Force, Style;
        /// <summary>Relief gagné par les sons brefs et faibles, et remontée face aux sons forts (dB, par rapport au son d'origine).</summary>
        public double Relief, Remontee;
        /// <summary>Mouvement du fond ajouté (dB d'une tranche de 10 ms à l'autre) et claquements ajoutés par minute.</summary>
        public double Fond, Tics;
        internal List<double> Reliefs = new List<double>();
        /// <summary>Relief médian extrait par extrait (même ordre pour tous les réglages).</summary>
        internal List<double> ParExtrait = new List<double>();
    }

    internal static class EssaiSon
    {
        private const double TrancheS = 0.01;

        /// <summary>Niveaux (dB) de la bande des pas par tranches de 10 ms, toutes voies réunies (sans le caisson), et
        /// claquements : crêtes d'aigus de 1 ms isolées.</summary>
        internal static double[] Niveaux(float[] t, int canaux, int fe, int decalage, out bool[] tics)
        {
            int pas = (int)(fe * TrancheS), n = (t.Length / canaux - decalage) / pas;
            var e = new double[Math.Max(0, n)];
            int fin1 = fe / 1000; var fins = new double[n * pas / fin1];
            for (int c = 0; c < canaux; c++)
            {
                if (canaux >= 6 && c == 3) continue;
                DemoAudio.Biquad h, b; ReecouteMort.Bande(fe, out h, out b);
                var aigu = DemoAudio.Biquad.PasseHaut(3000 * (DemoAudio.Frequence / (double)fe), 0.7);
                for (int i = 0; i < n * pas; i++)
                {
                    float v = t[(i + decalage) * canaux + c];
                    double x = b.Passer(h.Passer(v)), y = aigu.Passer(v);
                    e[i / pas] += x * x;
                    int f = i / fin1; if (f < fins.Length) fins[f] += y * y;
                }
            }
            for (int k = 0; k < n; k++) e[k] = 10 * Math.Log10(e[k] / pas + 1e-10);
            tics = new bool[fins.Length];
            for (int k = 0; k < fins.Length; k++) fins[k] = 10 * Math.Log10(fins[k] / fin1 + 1e-10);
            for (int k = 6; k + 6 < fins.Length; k++)
                tics[k] = fins[k] > -55 && fins[k] - Math.Max(Math.Max(fins[k - 6], fins[k - 4]), Math.Max(fins[k + 4], fins[k + 6])) > 15 && fins[k] >= fins[k - 1] && fins[k] > fins[k + 1];
            return e;
        }

        /// <summary>Niveau minimal d'un son fort (dB, bande des pas). Vraies parties de Warzone : −10 à −18 en combat, −22 à −27
        /// dans les passages calmes.</summary>
        internal const double FortMin = -20;

        /// <summary>Sons brefs et faibles du son d'origine : tranche de leur sommet. Ils sortent d'au moins 6 dB des 100 ms
        /// d'avant, retombent d'autant en 150 ms, restent 12 dB sous les sons forts, et aucun son fort ne joue à 250 ms près.</summary>
        internal static List<int> SonsBrefs(double[] e, out double fort)
        {
            var l = new List<int>(); fort = -120;
            var tri = e.Where(x => x > -90).OrderBy(x => x).ToList();
            if (tri.Count < 100) return l;
            // passage calme, sans tir : les pas y sont ce qu'il y a de plus fort ; ils restent des sons faibles
            fort = Math.Max(FortMin, tri[(int)(tri.Count * 0.98)]);
            for (int k = 14; k + 25 < e.Length; k++)
            {
                if (e[k] < -70 || e[k] > fort - 12 || e[k] < e[k - 1] || e[k] <= e[k + 1]) continue;
                if (e[k] - Avant(e, k) < 6) continue;
                bool retombe = false; for (int j = 3; j <= 15 && !retombe; j++) retombe = e[k + j] < e[k] - 6;
                if (!retombe) continue;
                bool seul = true; for (int j = Math.Max(0, k - 25); j <= k + 25 && seul; j++) seul = e[j] < fort - 6;
                if (!seul) continue;
                if (l.Count > 0 && k - l[l.Count - 1] < 12) { if (e[k] > e[l[l.Count - 1]]) l[l.Count - 1] = k; continue; }
                l.Add(k);
            }
            return l;
        }

        /// <summary>Niveau moyen des 100 ms qui précèdent un son bref (son attaque, 30 ms, exclue).</summary>
        private static double Avant(double[] e, int k)
        {
            double s = 0; for (int j = k - 13; j <= k - 4; j++) s += Math.Pow(10, e[j] / 10);
            return 10 * Math.Log10(s / 10);
        }

        internal static double Mediane(List<double> l)
        {
            if (l.Count == 0) return 0;
            var t = l.OrderBy(x => x).ToList(); int m = t.Count / 2;
            return t.Count % 2 == 1 ? t[m] : (t[m - 1] + t[m]) / 2;
        }

        internal static float[] Traiter(ExtraitSon x, int force, int arme, int style, out int retard)
        {
            var c = new CompresseurPas(force, x.Frequence, arme, true, style);
            var t = (float[])x.Son.Clone(); int bloc = x.Frequence / 100 * x.Canaux; var b = new float[bloc];
            for (int p = 0; p + bloc <= t.Length; p += bloc) { Array.Copy(t, p, b, 0, bloc); c.Traiter(b, bloc / x.Canaux, x.Canaux); Array.Copy(b, 0, t, p, bloc); }
            retard = c.Retard; return t;
        }

        /// <summary>Mesure chaque réglage (force, style) sur tous les extraits. « sons » : nombre de sons brefs comparés.</summary>
        public static List<MesureSon> Mesurer(IEnumerable<ExtraitSon> extraits, List<int[]> reglages, int arme, out int sons, CancellationToken arret = default(CancellationToken))
        {
            sons = 0;
            var r = reglages.Select(x => new MesureSon { Force = x[0], Style = x[1] }).ToList();
            var remontees = r.Select(x => new List<double>()).ToList(); var fonds = r.Select(x => new List<double>()).ToList();
            double minutes = 0;
            foreach (var x in extraits)
            {
                bool[] t0; var e0 = Niveaux(x.Son, x.Canaux, x.Frequence, 0, out t0);
                double fort; var brefs = SonsBrefs(e0, out fort);
                if (brefs.Count < 3) continue;   // menu, silence, ou combat sans pause : rien à comparer
                sons += brefs.Count; minutes += e0.Length * TrancheS / 60;
                var forts = Enumerable.Range(0, e0.Length).OrderByDescending(k => e0[k]).Take(Math.Max(1, e0.Length / 50)).ToList();   // les 2 % les plus forts
                var pris = new HashSet<int>(brefs.SelectMany(k => Enumerable.Range(k - 4, 20)));
                var calmes = Enumerable.Range(1, e0.Length - 1).Where(k => !pris.Contains(k) && e0[k] < fort - 12 && e0[k] > -80 && Math.Abs(e0[k] - e0[k - 1]) < 3).ToList();
                double b0 = calmes.Count > 0 ? calmes.Average(k => Math.Abs(e0[k] - e0[k - 1])) : 0;
                for (int i = 0; i < r.Count; i++)
                {
                    arret.ThrowIfCancellationRequested();
                    int retard; var y = Traiter(x, r[i].Force, arme, r[i].Style, out retard);
                    bool[] t1; var e1 = Niveaux(y, x.Canaux, x.Frequence, retard, out t1);
                    int n = e1.Length;
                    var ici = new List<double>();
                    double gainFort = forts.Where(k => k < n).Select(k => e1[k] - e0[k]).DefaultIfEmpty(0).Average();
                    foreach (int k in brefs)
                    {
                        if (k + 1 >= n) continue;
                        ici.Add((e1[k] - Avant(e1, k)) - (e0[k] - Avant(e0, k)));
                        remontees[i].Add(e1[k] - e0[k] - gainFort);
                    }
                    r[i].Reliefs.AddRange(ici); r[i].ParExtrait.Add(Mediane(ici));
                    if (calmes.Count > 50) fonds[i].Add(calmes.Where(k => k < n).Average(k => Math.Abs(e1[k] - e1[k - 1])) - b0);
                    for (int k = 2; k + 2 < Math.Min(t0.Length, t1.Length); k++) if (t1[k] && !t0[k] && !t0[k - 1] && !t0[k + 1] && !t0[k - 2] && !t0[k + 2]) r[i].Tics++;
                }
            }
            for (int i = 0; i < r.Count; i++)
            {
                r[i].Relief = Mediane(r[i].Reliefs); r[i].Remontee = Mediane(remontees[i]);
                r[i].Fond = fonds[i].Count > 0 ? fonds[i].Average() : 0; r[i].Tics = minutes > 0 ? r[i].Tics / minutes : 0;
            }
            return r;
        }

        /// <summary>Réglages essayés : celui du joueur d'abord, puis Fort, Extrême et Ultra dans les deux styles.</summary>
        public static List<int[]> Candidats(int force, int style)
        {
            var l = new List<int[]> { new[] { force, style } };
            foreach (int s in new[] { CompresseurPas.StyleNet, CompresseurPas.StylePuissant })
                foreach (int f in new[] { 65, 100, 130 }) if (f != force || s != style) l.Add(new[] { f, s });
            return l;
        }

        /// <summary>Gain de relief à partir duquel un réglage en remplace un autre (dB), et part des extraits où il doit gagner.</summary>
        internal const double GainMin = 1, PartMin = 0.75;
        /// <summary>Fond qui bouge : toléré jusqu'à cette valeur (dB), ou celle du réglage du joueur si elle est plus haute. Mesuré
        /// sur deux vraies parties de Warzone (27 et 29/11/2026) : 0,04 à 0,11 en Net, 0,36 à 0,74 en Puissant.</summary>
        internal const double FondMax = 0.25;

        /// <summary>Le meilleur réglage : le premier de la liste (celui du joueur), sauf si un autre donne nettement plus de relief,
        /// dans presque tous les extraits, sans faire bouger le fond ni ajouter de claquements, et sans enfouir les sons faibles.</summary>
        public static MesureSon Choisir(List<MesureSon> l)
        {
            var a = l[0]; var meilleur = a;
            foreach (var m in l.Skip(1))
            {
                if (m.Relief - a.Relief < GainMin || m.Relief <= meilleur.Relief) continue;
                if (m.Fond > Math.Max(FondMax, a.Fond + 0.05) || m.Tics > a.Tics + 3 || m.Remontee < a.Remontee - 3) continue;
                int n = Math.Min(m.ParExtrait.Count, a.ParExtrait.Count), mieux = Enumerable.Range(0, n).Count(i => m.ParExtrait[i] > a.ParExtrait[i]);
                if (n == 0 || mieux < PartMin * n) continue;
                meilleur = m;
            }
            return meilleur;
        }
    }
}
