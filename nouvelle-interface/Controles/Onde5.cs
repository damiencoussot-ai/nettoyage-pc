// Velox 5 - « L'Onde » (26/12/2026) : le son du jeu dessiné comme un relief qui avance vers toi. Graves et explosions à
// gauche (orange), corps des tirs au milieu (violet), bande des pas à droite (rose). Le trait pointillé est le plafond :
// il s'éclaire quand Velox retient une explosion. Le relief montre le vrai son (jamais un son inventé) et ne dit pas d'où
// vient un pas. Rien n'est redessiné quand tout est plat et immobile, ni quand le dessin n'est pas visible.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    internal sealed class Onde5 : Control
    {
        private const int N = AnalyseurSpectre.NbBandes, IntervalleMs = 75;
        private readonly bool petit;
        /// <summary>QG Gamer : le relief avance devant un coucher de soleil, à droite de la page (le bouton JOUER est à gauche).</summary>
        private readonly bool paysage;
        private readonly int nbLignes;
        private readonly double[][] lignes;
        private long derniere = -1000, derniereImage = -1000;
        private double plafond;
        private bool plat;

        /// <summary>Spectre à montrer (dB par bande), null : silence.</summary>
        public Func<float[]> Source;
        /// <summary>Pas boostés allumé : le plafond est actif et les couleurs sont vives.</summary>
        public bool Actif { get { return actif; } set { if (actif != value) { actif = value; InvalidateVisual(); } } }
        private bool actif = true;
        /// <summary>Baisse des explosions en ce moment (dB) : éclaire le plafond.</summary>
        public double Reduction;

        public Onde5(bool petit = false, bool paysage = false)
        {
            this.petit = petit; this.paysage = paysage;
            nbLignes = petit ? 10 : paysage ? 22 : 24;
            lignes = new double[nbLignes][];
            for (int i = 0; i < nbLignes; i++) lignes[i] = new double[N];
            ClipToBounds = true; IsHitTestVisible = false;
        }

        /// <summary>Avance le relief (à appeler à chaque image de la page, t en ms).</summary>
        public void Image(long t)
        {
            if (!IsEffectivelyVisible || Bounds.Width < 10) return;
            if (t < derniere) derniere = t;
            if (t - derniere >= IntervalleMs)
            {
                var s = Source != null ? Source() : null;
                Ajouter(s);
                // retard d'une image ralentie (fenêtre en arrière-plan) : on repart de maintenant, sans rattraper
                derniere = t - derniere > 3 * IntervalleMs ? t : derniere + IntervalleMs;
            }
            double cible = actif ? Math.Min(1, Reduction / 12) : 0;
            double dt = Math.Min(0.2, Math.Max(0, (t - derniereImage) / 1000.0)); derniereImage = t;
            plafond += (cible - plafond) * (1 - Math.Exp(-dt * 5));
            bool calme = Math.Abs(cible - plafond) < 0.01 && Plat();
            if (calme && plat) return;
            plat = calme;
            InvalidateVisual();
        }

        private bool Plat()
        {
            foreach (var l in lignes) foreach (var x in l) if (x > 0.004) return false;
            return true;
        }

        /// <summary>Nouvelle ligne devant : montée immédiate, descente douce, voisines adoucies.</summary>
        internal void Ajouter(float[] db)
        {
            var avant = lignes[0]; var neuve = lignes[nbLignes - 1];
            Array.Copy(lignes, 0, lignes, 1, nbLignes - 1); lignes[0] = neuve;
            for (int i = 0; i < N; i++)
            {
                double h = 0;
                if (db != null && db.Length == N)
                    h = 0.25 * OndeSon.Hauteur(Math.Max(0, i - 1), db[Math.Max(0, i - 1)]) + 0.5 * OndeSon.Hauteur(i, db[i]) + 0.25 * OndeSon.Hauteur(Math.Min(N - 1, i + 1), db[Math.Min(N - 1, i + 1)]);
                double bord = Math.Min(1, Math.Min(i, N - 1 - i) / 4.0);   // les bords rejoignent le sol
                neuve[i] = Math.Max(h * bord, avant[i] * 0.72);
                if (neuve[i] < 0.004) neuve[i] = 0;
            }
        }

        /// <summary>Hauteurs de la ligne de devant (essais).</summary>
        internal double[] Devant { get { return lignes[0]; } }

        // couleurs selon la fréquence, de gauche à droite ; une ligne lointaine est plus transparente
        private static readonly double[] Places = { 0, 0.26, 0.38, 0.5, 0.58, 0.8, 1 };
        private static Color[] Couleurs { get { return new[] { Studio.Ambre, Studio.Ambre, Color.FromRgb(160, 120, 255), Color.FromRgb(140, 110, 255), Studio.Magenta, Studio.Magenta, Studio.Violet }; } }
        private IPen[] traits; private bool traitsActifs;
        private static readonly IBrush Corps = Studio.P(Color.FromRgb(13, 10, 42)), CorpsDevant = Studio.P(Color.FromRgb(26, 18, 70));

        private void Traits()
        {
            if (traits != null && traitsActifs == actif) return;
            traitsActifs = actif; traits = new IPen[nbLignes];
            for (int k = 0; k < nbLignes; k++)
            {
                double p = Math.Pow(1 - (double)k / nbLignes, 1.6);
                var g = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
                int a = (int)((k == 0 ? 255 : 60 + 150 * p) * (actif ? 1 : 0.6));
                var c = Couleurs;
                for (int i = 0; i < c.Length; i++) g.GradientStops.Add(new GradientStop(Habillage.Alpha(c[i], a), Places[i]));
                traits[k] = new Pen(g.ToImmutable(), k == 0 ? (petit ? 2 : 3) : 0.9 + p, lineJoin: PenLineJoin.Round).ToImmutable();
            }
        }

        public override void Render(DrawingContext ctx)
        {
            double W = Bounds.Width, H = Bounds.Height;
            if (W < 10 || H < 10) return;
            Traits();
            double x0 = W * 0.05, large = W - 2 * x0, devant = H * (petit ? 0.9 : 0.85), fond = H * (petit ? 0.42 : 0.4), amplitude = H * 0.6;
            if (paysage)
            {
                double horizon = H * 0.55;
                x0 = W * DebutPaysage(W); large = W * 0.985 - x0; devant = H * 0.9; fond = horizon + H * 0.03;
                FondSynthwave.Ciel5(ctx, W, H, horizon, x0 + large / 2, Math.Min(H * 0.37, large * 0.3));
            }
            else ctx.FillRectangle(Studio.Degrade(1, Color.FromRgb(9, 8, 34), Color.FromRgb(22, 15, 60)), new Rect(Bounds.Size));
            double f = Habillage.Animations ? Math.Max(0, Math.Min(1, (derniereImage - derniere) / (double)IntervalleMs)) : 0;
            for (int k = nbLignes - 1; k >= 0; k--)
            {
                double p = Math.Pow(1 - Math.Min(1, (k + f) / nbLignes), 1.6), y = fond + (devant - fond) * p, w = large * (0.58 + 0.42 * p), x = (W - w) / 2, h = amplitude * (0.35 + 0.65 * p);
                var l = lignes[k];
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    var avant = new Point(x, y - l[0] * h);
                    c.BeginFigure(avant, true);
                    for (int i = 1; i < N; i++)
                    {
                        var q = new Point(x + w * i / (N - 1), y - l[i] * h);
                        c.QuadraticBezierTo(avant, new Point((avant.X + q.X) / 2, (avant.Y + q.Y) / 2));
                        avant = q;
                    }
                    c.LineTo(avant);
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(k == 0 ? CorpsDevant : Corps, traits[k], g);
            }
            if (petit) return;
            if (paysage)
            {
                Legendes(ctx, x0, large, H - 24);
                FondSynthwave.Voiler(ctx, W, H);
                return;
            }
            // le plafond, au-dessus des graves
            double yp = devant - amplitude * 0.86;
            var trait = new Pen(Studio.P(Color.FromRgb(214, 203, 255), actif ? 110 + (int)(145 * plafond) : 45), 1.5 + 1.8 * plafond, new DashStyle(new double[] { 4, 4 }, 0));
            ctx.DrawLine(trait, new Point(x0, yp), new Point(x0 + large * 0.4, yp));
            Texte(ctx, Langue.T(actif ? "Plafond" : "Plafond coupé"), Color.FromRgb(214, 203, 255), x0, yp - 19, false, actif ? 255 : 150);
            Legendes(ctx, x0, large, H - 23);
        }

        /// <summary>Où commence le relief dans le paysage (part de la largeur) : le bouton JOUER garde sa place à gauche.</summary>
        internal static double DebutPaysage(double largeur) { return largeur < 800 ? 0.455 : 0.385; }

        private static void Legendes(DrawingContext ctx, double x0, double large, double bas)
        {
            Texte(ctx, Langue.T("Explosions"), Studio.Ambre, x0 + large * 0.16, bas, true);
            Texte(ctx, Langue.T("Ton arme"), Color.FromRgb(185, 166, 255), x0 + large * 0.4, bas, true);
            Texte(ctx, Langue.T("Pas"), Color.FromRgb(255, 134, 189), x0 + large * 0.67, bas, true);
        }

        private static void Texte(DrawingContext ctx, string t, Color c, double x, double y, bool centre, int opacite = 255)
        {
            var m = Studio.Mesure(t, 12.5, Habillage.Alpha(c, opacite), Studio.Corps, true);
            ctx.DrawText(m, new Point(centre ? x - m.Width / 2 : x, y));
        }

        /// <summary>(captures) Relief d'exemple : un pas, puis une explosion retenue.</summary>
        internal void Exemple()
        {
            for (int k = nbLignes - 1; k >= 0; k--)
            {
                double pas = Math.Exp(-(k % 5) * 0.55), boum = k < 13 ? Math.Exp(-(13 - k) * 0.16) * (k > 0 ? 1 : 0.9) : 0;
                for (int i = 0; i < N; i++)
                {
                    double x = i / (double)(N - 1), bord = Math.Min(1, Math.Min(i, N - 1 - i) / 4.0);
                    double v = 0.05 + 0.02 * Math.Sin(i * 1.3 + k * 0.7) + 0.55 * pas * Math.Exp(-Math.Pow((x - 0.67) / 0.055, 2)) + 0.62 * boum * Math.Exp(-Math.Pow((x - 0.16) / 0.1, 2));
                    lignes[k][i] = Math.Max(0, v * bord);
                }
            }
            plafond = 0.8; InvalidateVisual();
        }
    }
}
