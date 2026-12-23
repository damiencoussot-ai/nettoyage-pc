// Velox - calibration de « Pas boostés » à l'oreille : la force qui te convient, d'après ce que TU entends.
// Un pas, à gauche ou à droite au hasard, sur un fond de vent continu, de plus en plus faible (4 dB de moins à chaque
// bonne réponse). Le joueur dit de quel côté il l'a entendu, ou « rien entendu ». Deux erreurs (ou « rien ») à un même
// niveau arrêtent le test : le dernier niveau bien situé est son seuil. Plus le seuil est bas (il entend des pas très
// faibles), moins il faut remonter les pas : la force conseillée en découle. Le fond reste au même niveau tout le long ;
// le volume du casque compte (le test le dit) : c'est ce qui rend le résultat juste POUR ce joueur, avec ce casque.
using System;
using System.Collections.Generic;

namespace NettoyagePC
{
    internal sealed class CalibrationOreille
    {
        public const int Fe = DemoAudio.Frequence;
        public const double Debut = -18, Pas = 4, Plancher = -58;   // dB sous la crête du pas « fort »
        /// <summary>Fond de vent continu (niveau moyen, dB plein échelle).</summary>
        public const double NiveauFond = -40;

        public double Niveau { get; private set; } = Debut;
        /// <summary>Dernier niveau bien situé (dB), ou null si aucun.</summary>
        public double? Seuil { get; private set; }
        public bool Fini { get; private set; }
        public int Essais { get; private set; }
        /// <summary>Côté du pas en cours : −1 gauche, +1 droite.</summary>
        public int Cote { get; private set; }
        private int erreursIci;
        private readonly Random hasard;

        public CalibrationOreille(int graine) { hasard = new Random(graine); Tirer(); }

        private void Tirer() { Cote = hasard.Next(2) == 0 ? -1 : 1; }

        /// <summary>Réponse du joueur : −1 gauche, +1 droite, 0 « rien entendu ».</summary>
        public void Repondre(int cote)
        {
            if (Fini) return;
            Essais++;
            if (cote == Cote)
            {
                Seuil = Niveau; erreursIci = 0;
                Niveau -= Pas;
                if (Niveau < Plancher || Essais >= 20) Fini = true;
            }
            else if (++erreursIci >= 2 || Essais >= 20) Fini = true;
            if (!Fini) Tirer();
        }

        /// <summary>Force conseillée (Léger 35, Fort 65, Extrême 100, Ultra 130) d'après le seuil.</summary>
        public static int ForceConseillee(double? seuil)
        {
            if (!seuil.HasValue || seuil.Value > -34) return 130;   // même des pas assez forts se perdent dans le fond
            if (seuil.Value > -42) return 100;
            if (seuil.Value > -50) return 65;
            return 35;                                              // il entend les pas les plus faibles : peu suffit
        }

        /// <summary>Le son de l'essai en cours : 1,6 s de fond, le pas à 0,7 s (stéréo entrelacée).</summary>
        public float[] Son(int graine) { return Son(Niveau, Cote, graine); }

        public static float[] Son(double niveauDb, int cote, int graine)
        {
            int n = (int)(1.6 * Fe);
            var s = new float[2 * n];
            var a = new Random(graine);
            Func<double> b = () => a.NextDouble() * 2 - 1;
            var ventG = DemoAudio.Biquad.PasseBande(800, 0.5); var ventD = DemoAudio.Biquad.PasseBande(900, 0.5);
            // fond : niveau moyen NiveauFond (un bruit filtré de cette sorte fait environ −10 dB : corrigé par la mesure)
            var fg = new double[n]; var fd = new double[n]; double e = 0;
            for (int i = 0; i < n; i++) { fg[i] = ventG.Passer(b()); fd[i] = ventD.Passer(b()); e += fg[i] * fg[i] + fd[i] * fd[i]; }
            double k = Math.Pow(10, NiveauFond / 20) / Math.Sqrt(e / (2.0 * n) + 1e-20);
            int fondu = (int)(0.05 * Fe);
            for (int i = 0; i < n; i++)
            {
                double f = Math.Min(1, Math.Min(i, n - 1 - i) / (double)fondu);
                s[2 * i] = (float)(fg[i] * k * f); s[2 * i + 1] = (float)(fd[i] * k * f);
            }
            // pas : choc + frottement, crête à « niveauDb », bien d'un côté
            int debut = (int)(0.7 * Fe), lg = (int)(0.14 * Fe);
            var talon = DemoAudio.Biquad.PasseBande(250, 1.2); var frot = DemoAudio.Biquad.PasseBande(2500, 1.4); var frot2 = DemoAudio.Biquad.PasseBande(4200, 1.8);
            var p = new double[lg]; double crete = 1e-12;
            for (int i = 0; i < lg; i++)
            {
                double t = i / (double)Fe;
                double env = Math.Min(1, t / 0.003) * Math.Exp(-t / 0.028);
                double env2 = Math.Min(1, Math.Max(0, (t - 0.035) / 0.003)) * Math.Exp(-Math.Max(0, t - 0.035) / 0.025);
                p[i] = 2.0 * env * talon.Passer(b()) + 2.4 * (env + 0.7 * env2) * (frot.Passer(b()) + 0.6 * frot2.Passer(b()));
                crete = Math.Max(crete, Math.Abs(p[i]));
            }
            double kp = Math.Pow(10, niveauDb / 20) / crete;
            double ga = cote < 0 ? 1 : 0.18, da = cote < 0 ? 0.18 : 1;
            for (int i = 0; i < lg && debut + i < n; i++) { s[2 * (debut + i)] += (float)(p[i] * kp * ga); s[2 * (debut + i) + 1] += (float)(p[i] * kp * da); }
            return s;
        }
    }
}
