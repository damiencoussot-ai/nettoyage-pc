// Velox - « Entends la différence » : avant / après de « Pas boostés » sans rien installer (pas besoin de VB-Cable ni de
// Premium). Une scène de jeu fabriquée par Velox (rien à télécharger, toujours la même) : des pas ennemis faibles sur un
// fond de vent et de grondement, ta rafale au centre, une explosion, et des pas qui continuent dessous. Elle passe par le
// VRAI traitement de Pas boostés (CompresseurPas, en paquets de 10 ms comme le moteur), avec le réglage de l'utilisateur.
// On l'entend d'abord sans Velox, puis avec, au MÊME volume (le plus fort est baissé) : un son plus fort paraît toujours
// meilleur, la comparaison serait truquée sinon. Les chiffres montrés (« pas +X dB ») sont mesurés sur cette scène.
using System;
using System.Collections.Generic;

namespace NettoyagePC
{
    internal static class DemoPas
    {
        public const int Fe = DemoAudio.Frequence;
        public const double Duree = 9.0;
        /// <summary>Silence entre « sans » et « avec » (secondes).</summary>
        public const double Pause = 0.8;

        /// <summary>Instants des pas ennemis (secondes) et leur place (−1 gauche, +1 droite).</summary>
        public static readonly double[] InstantsPas = { 0.40, 0.85, 1.30, 1.75, 2.20, 2.65, 3.35, 3.80, 4.25, 4.70, 5.70, 6.15, 6.60, 7.05, 7.70, 8.15 };
        public static readonly double[] PlacesPas =   { -0.8, -0.8, -0.75, -0.7, -0.7, -0.65, 0.7, 0.7, 0.75, 0.75, -0.5, -0.45, -0.4, -0.4, 0.6, 0.6 };
        /// <summary>Ta rafale (au centre) et l'explosion.</summary>
        public const double DebutRafale = 2.95, FinRafale = 3.30, Explosion = 5.25;

        /// <summary>Résultat : sons entrelacés stéréo (sans, avec) au même volume, et les chiffres mesurés.</summary>
        internal sealed class Resultat
        {
            public float[] Sans, Avec;
            /// <summary>Gain des pas ennemis (dB, dans leur bande), une fois les deux sons au même volume.</summary>
            public double GainPas;
            /// <summary>Changement de niveau de ta rafale et de l'explosion (dB, négatif = baissé).</summary>
            public double GainRafale, GainExplosion;
            public int Force, Arme, Style;
        }

        private static Func<double> Bruit(Random a) { return () => a.NextDouble() * 2 - 1; }

        /// <summary>La scène seule (stéréo entrelacée) ; « pasSeuls » : seulement les pas (pour les mesures).</summary>
        public static float[] Scene(bool pasSeuls = false)
        {
            int n = (int)(Duree * Fe);
            var s = new float[2 * n];
            var alea = new Random(20261210);
            var bruit = Bruit(alea);

            // fond : vent (souffle filtré) et grondement grave, un peu différents à gauche et à droite (ambiance)
            {
                var ventG = DemoAudio.Biquad.PasseBande(900, 0.5); var ventD = DemoAudio.Biquad.PasseBande(1000, 0.5);
                var grave = DemoAudio.Biquad.PasseBas(90, 0.7);
                for (int i = 0; i < n; i++)
                {
                    double lent = 0.7 + 0.3 * Math.Sin(2 * Math.PI * 0.23 * i / Fe);
                    double g = 0.020 * lent * ventG.Passer(bruit()) + 0.030 * grave.Passer(bruit());
                    double d = 0.020 * lent * ventD.Passer(bruit()) + 0.030 * grave.Passer(bruit());
                    if (!pasSeuls) { s[2 * i] += (float)g; s[2 * i + 1] += (float)d; }
                }
            }

            // pas ennemis : choc du talon + frottement (vers 2,5 kHz), faibles, sur un côté
            for (int k = 0; k < InstantsPas.Length; k++)
            {
                int debut = (int)(InstantsPas[k] * Fe), lg = (int)(0.14 * Fe);
                var talon = DemoAudio.Biquad.PasseBande(250, 1.2); var frot = DemoAudio.Biquad.PasseBande(2500, 1.4); var frot2 = DemoAudio.Biquad.PasseBande(4200, 1.8);
                double pan = PlacesPas[k], ga = Math.Sqrt((1 - pan) / 2), da = Math.Sqrt((1 + pan) / 2);
                double niveau = 0.050 * (0.85 + 0.3 * alea.NextDouble());
                for (int i = 0; i < lg && debut + i < n; i++)
                {
                    double t = i / (double)Fe;
                    double env = Math.Min(1, t / 0.003) * Math.Exp(-t / 0.028);
                    double env2 = Math.Min(1, Math.Max(0, (t - 0.035) / 0.003)) * Math.Exp(-Math.Max(0, t - 0.035) / 0.025);
                    double v = niveau * (2.0 * env * talon.Passer(bruit()) + 2.4 * (env + 0.7 * env2) * (frot.Passer(bruit()) + 0.6 * frot2.Passer(bruit())));
                    s[2 * (debut + i)] += (float)(v * ga); s[2 * (debut + i) + 1] += (float)(v * da);
                }
            }
            if (pasSeuls) return s;

            // ta rafale : 5 tirs forts, au centre (identiques à gauche et à droite)
            for (double ti = DebutRafale; ti < FinRafale; ti += 0.085)
            {
                int debut = (int)(ti * Fe);
                var hp = DemoAudio.Biquad.PasseHaut(300, 0.7); var corps = DemoAudio.Biquad.PasseBas(700, 0.8);
                for (int i = 0; i < (int)(0.25 * Fe) && debut + i < n; i++)
                {
                    double t = i / (double)Fe;
                    double v = Math.Min(1, t / 0.001) * (0.55 * Math.Exp(-t / 0.035) * hp.Passer(bruit()) + 0.45 * Math.Exp(-t / 0.07) * corps.Passer(bruit()) * 2);
                    s[2 * (debut + i)] += (float)v; s[2 * (debut + i) + 1] += (float)v;
                }
            }

            // explosion : grondement grave qui couvre les pas suivants
            {
                int debut = (int)(Explosion * Fe);
                var lp = DemoAudio.Biquad.PasseBas(140, 0.8); var lp2 = DemoAudio.Biquad.PasseBas(500, 0.7);
                double phase = 0;
                for (int i = 0; debut + i < n; i++)
                {
                    double t = i / (double)Fe;
                    double env = Math.Min(1, t / 0.01) * Math.Exp(-t / 0.9);
                    if (t > 0.1 && env < 0.0005) break;   // (pas à t = 0 : l'attaque part de zéro)
                    phase += 2 * Math.PI * (32 + 20 * Math.Exp(-t / 0.4)) / Fe;
                    double v = env * (0.6 * lp.Passer(bruit()) * 4 + 0.35 * Math.Sin(phase) + 0.15 * lp2.Passer(bruit()) * 2 * Math.Exp(-t / 0.2));
                    s[2 * (debut + i)] += (float)(v * 0.95); s[2 * (debut + i) + 1] += (float)v;
                }
            }
            return s;
        }

        /// <summary>Passe la scène par le traitement de Pas boostés (paquets de 10 ms) et retire le retard ajouté.</summary>
        public static float[] Traiter(float[] son, int force, int arme, int style)
        {
            var comp = new CompresseurPas(force, Fe, arme, true, style);
            var t = (float[])son.Clone();
            int images = t.Length / 2, bloc = Fe / 100;
            var b = new float[bloc * 2];
            for (int p = 0; p < images; p += bloc)
            {
                int m = Math.Min(bloc, images - p);
                Array.Copy(t, p * 2, b, 0, m * 2);
                comp.Traiter(b, m, 2);
                Array.Copy(b, 0, t, p * 2, m * 2);
            }
            int dec = Math.Min(comp.Retard, images);
            Array.Copy(t, dec * 2, t, 0, t.Length - dec * 2);
            Array.Clear(t, t.Length - dec * 2, dec * 2);
            return t;
        }

        private static readonly object verrou = new object();
        private static Resultat dernier;

        /// <summary>Sans / avec au même volume, et les chiffres, pour ce réglage (gardé tant que le réglage ne change pas).</summary>
        public static Resultat Preparer(int force, int arme, int style)
        {
            force = Math.Max(0, Math.Min(130, force)); arme = Math.Max(0, Math.Min(2, arme)); style = style == CompresseurPas.StyleNet ? CompresseurPas.StyleNet : CompresseurPas.StylePuissant;
            lock (verrou) if (dernier != null && dernier.Force == force && dernier.Arme == arme && dernier.Style == style) return dernier;
            var sans = Scene();
            // crête ramenée à 0,8 avant tout (jamais de saturation), fondu de 30 ms à la fin
            float crete = 1e-9f;
            foreach (var v in sans) crete = Math.Max(crete, Math.Abs(v));
            float k0 = 0.8f / crete; int fondu = (int)(0.03 * Fe), images = sans.Length / 2;
            for (int i = 0; i < images; i++) { float f = i >= images - fondu ? (images - i) / (float)fondu : 1; sans[2 * i] *= k0 * f; sans[2 * i + 1] *= k0 * f; }
            var avec = Traiter(sans, force, arme, style);

            // même volume : le plus fort des deux est baissé (comme « Réécouter sans / avec Velox »)
            double es = Energie(sans, 0, Duree), ea = Energie(avec, 0, Duree);
            if (es > 1e-12 && ea > 1e-12)
            {
                float k = (float)Math.Sqrt(Math.Min(es, ea) / Math.Max(es, ea));
                var plusFort = ea > es ? avec : sans;
                for (int i = 0; i < plusFort.Length; i++) plusFort[i] *= k;
            }

            var r = new Resultat { Sans = sans, Avec = avec, Force = force, Arme = arme, Style = style };
            r.GainPas = GainBandePas(sans, avec);
            r.GainRafale = Db(Energie(avec, DebutRafale, FinRafale + 0.1)) - Db(Energie(sans, DebutRafale, FinRafale + 0.1));
            r.GainExplosion = Db(Energie(avec, Explosion, Explosion + 0.4)) - Db(Energie(sans, Explosion, Explosion + 0.4));
            lock (verrou) dernier = r;
            return r;
        }

        /// <summary>Ce qui est joué : « sans », une courte pause, puis « avec » (stéréo entrelacée).</summary>
        public static float[] Enchainer(Resultat r)
        {
            int pause = (int)(Pause * Fe) * 2;
            var t = new float[r.Sans.Length + pause + r.Avec.Length];
            Array.Copy(r.Sans, 0, t, 0, r.Sans.Length);
            Array.Copy(r.Avec, 0, t, r.Sans.Length + pause, r.Avec.Length);
            return t;
        }

        /// <summary>Début de la partie « avec » dans Enchainer (secondes).</summary>
        public static double DebutAvec { get { return Duree + Pause; } }

        private static double Db(double e) { return 10 * Math.Log10(e + 1e-20); }

        private static double Energie(float[] t, double t0, double t1)
        {
            int a = Math.Max(0, (int)(t0 * Fe)) * 2, b = Math.Min(t.Length, (int)(t1 * Fe) * 2);
            double e = 0;
            for (int i = a; i < b; i++) e += t[i] * (double)t[i];
            return e / Math.Max(1, b - a);
        }

        /// <summary>Niveau des pas dans leur bande (1,5 à 5 kHz), sur les 60 premières ms de chaque pas, avec moins sans.
        /// Les pas joués pendant la rafale ou l'explosion comptent aussi : c'est là que Velox doit les faire ressortir.</summary>
        private static double GainBandePas(float[] sans, float[] avec)
        {
            double es = 0, ea = 0;
            var bs = new[] { DemoAudio.Biquad.PasseHaut(1500, 0.7), DemoAudio.Biquad.PasseHaut(1500, 0.7) };
            var ba = new[] { DemoAudio.Biquad.PasseHaut(1500, 0.7), DemoAudio.Biquad.PasseHaut(1500, 0.7) };
            var fs = new float[sans.Length]; var fa = new float[avec.Length];
            for (int i = 0; i < sans.Length; i++) { fs[i] = (float)bs[i & 1].Passer(sans[i]); fa[i] = (float)ba[i & 1].Passer(avec[i]); }
            foreach (double tp in InstantsPas)
            {
                es += Energie(fs, tp, tp + 0.06);
                ea += Energie(fa, tp, tp + 0.06);
            }
            return Db(ea) - Db(es);
        }
    }
}
