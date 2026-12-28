// Velox - Studio son, « Réécouter ma mort » : les dernières secondes dessinées, la gauche en haut, la droite en bas, et l'arrière
// dessous si le jeu envoyait du 5.1 ou du 7.1. Un son
// nettement d'un côté est en couleur, le reste en gris. Un clic (ou les flèches du clavier) choisit d'où part la réécoute.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    internal sealed class FriseMort5 : Control
    {
        private AnalyseMort a;
        private double depart, tete = -1;
        /// <summary>Le joueur a choisi un nouveau départ (secondes).</summary>
        public event Action<double> Choisi;

        public FriseMort5() { Height = 150; Focusable = true; Cursor = new Cursor(StandardCursorType.Hand); }

        public static Color CouleurGauche { get { return Studio.Cyan; } }
        public static Color CouleurDroite { get { return Studio.Magenta; } }
        public static Color CouleurDerriere { get { return Studio.Violet; } }
        /// <summary>Hauteur de la bande « derrière », seulement si le jeu envoyait du 5.1 ou du 7.1.</summary>
        private const double BandeDerriere = 46;

        public void Montrer(AnalyseMort analyse, double departS) { a = analyse; Height = 150 + (a != null && a.ArriereConnu ? BandeDerriere : 0); depart = departS; tete = -1; InvalidateVisual(); }
        /// <summary>Position de la lecture (secondes), −1 : à l'arrêt.</summary>
        public void Lire(double position) { if (tete != position) { tete = position; InvalidateVisual(); } }

        /// <summary>Le dessin s'arrête un peu après la mort : la suite (caméra de l'ennemi, écran de fin) n'apprend rien.</summary>
        private double Total { get { return a == null ? 1 : Math.Max(1, Math.Min(a.Duree, a.Fin + 1)); } }

        private void Choisir(double s)
        {
            if (a == null) return;
            depart = Math.Max(0, Math.Min(Math.Max(0, a.Fin - 0.5), s)); InvalidateVisual();
            if (Choisi != null) Choisi(depart);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (Bounds.Width > 0) Choisir(e.GetPosition(this).X / Bounds.Width * Total);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key != Key.Left && e.Key != Key.Right) return;
            e.Handled = true; Choisir(depart + (e.Key == Key.Left ? -1 : 1));
        }

        protected override void OnGotFocus(GotFocusEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
        protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

        public override void Render(DrawingContext ctx)
        {
            double l = Bounds.Width, h = Bounds.Height - 18, bande = a != null && a.ArriereConnu ? BandeDerriere : 0, hc = h - bande, m = hc / 2;
            var cadre = new Rect(0, 0, l, h);
            ctx.DrawRectangle(Studio.P(Studio.Fond1, 200), new Pen(Studio.P(Studio.Bord), 1), new RoundedRect(cadre, 10));
            if (a == null || l < 20) return;
            double total = Total; Func<double, double> x = s => s / total * l;
            using (ctx.PushClip(new RoundedRect(cadre, 10)))
            {
                // colonnes de 3 pixels : le plus fort de chaque côté
                for (double p = 0; p < l; p += 4)
                {
                    int k0 = (int)(p / l * total / AnalyseMort.PasS), k1 = Math.Max(k0 + 1, (int)((p + 4) / l * total / AnalyseMort.PasS));
                    float g = 0, d = 0;
                    for (int k = k0; k < k1 && k < a.Gauche.Length; k++) { g = Math.Max(g, a.Gauche[k]); d = Math.Max(d, a.Droite[k]); }
                    int cote = 0; double t0 = k0 * AnalyseMort.PasS, t1 = k1 * AnalyseMort.PasS;
                    foreach (var c in a.Cotes) if (c.Debut < t1 && c.Fin > t0) { cote = c.Cote; break; }
                    double hg = Math.Max(1, g * (m - 8)), hd = Math.Max(1, d * (m - 8));
                    ctx.FillRectangle(cote < 0 ? Studio.P(CouleurGauche) : Studio.P(Studio.Faible, 150), new Rect(p, m - 1 - hg, 3, hg));
                    ctx.FillRectangle(cote > 0 ? Studio.P(CouleurDroite) : Studio.P(Studio.Faible, 150), new Rect(p, m + 1, 3, hd));
                    if (bande == 0) continue;
                    float r = 0; for (int k = k0; k < k1 && k < a.Arriere.Length; k++) r = Math.Max(r, a.Arriere[k]);
                    double hr = Math.Max(1, r * (bande - 8));
                    ctx.FillRectangle(a.Derrieres.Exists(c => c.Debut < t1 && c.Fin > t0) ? Studio.P(CouleurDerriere) : Studio.P(Studio.Faible, 150), new Rect(p, h - 3 - hr, 3, hr));
                }
                if (bande > 0) ctx.FillRectangle(Studio.P(Studio.Bord), new Rect(0, hc, l, 1));
                // avant le départ choisi : assombri
                ctx.FillRectangle(Studio.P(Studio.Fond1, 130), new Rect(0, 0, x(depart), h));
                ctx.FillRectangle(Studio.P(Studio.Texte, 170), new Rect(x(depart), 0, 1.5, h));
                ctx.FillRectangle(Studio.P(Studio.Ambre), new Rect(x(a.Fin) - 1, 0, 2, h));
                if (tete >= 0) ctx.FillRectangle(Studio.P(Colors.White), new Rect(x(Math.Min(total, tete)) - 1, 0, 2, h));
            }
            ctx.DrawText(Studio.Mesure(Langue.T("GAUCHE"), 10.5, CouleurGauche, null, true), new Point(8, 5));
            ctx.DrawText(Studio.Mesure(Langue.T("DROITE"), 10.5, CouleurDroite, null, true), new Point(8, hc - 19));
            if (bande > 0) ctx.DrawText(Studio.Mesure(Langue.T("DERRIÈRE"), 10.5, CouleurDerriere, null, true), new Point(8, hc + 5));
            // graduations, comptées à rebours depuis la mort
            var mort = Studio.Mesure(Langue.T(a.SilenceVu ? "ta mort" : "la touche"), 10.5, Studio.Ambre, null, true);
            double xMort = Math.Min(l - mort.Width, x(a.Fin) - mort.Width / 2);
            ctx.DrawText(mort, new Point(xMort, h + 3));
            for (int s = 5; s <= a.Fin; s += 5)
            {
                var t = Studio.Mesure("−" + s + " s", 10.5, Studio.Discret);
                double xt = x(a.Fin - s) - t.Width / 2;
                if (xt >= 0 && xt + t.Width < xMort - 6) ctx.DrawText(t, new Point(xt, h + 3));
            }
            if (IsFocused) Studio.Focus(ctx, cadre.Deflate(1), 10);
        }
    }
}
