// Velox 5 - élément du menu de gauche : numéro, nom en capitales, pastille (PRO, mise à jour).
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    public sealed class ElementMenu : Control
    {
        public readonly string Cle, Nom;
        public readonly int Numero;     // 0 : sans numéro (groupe du bas)
        public string Pastille = "";
        public event Action<ElementMenu> Clic;
        private bool actif;
        private double survol, vActif;
        private const double TourComete = 3000;   // durée d'un tour, en millisecondes
        private double angleComete = 60;          // position de la lumière sur le contour (fixe si les animations sont coupées)
        private long derniereImage;
        private bool attache, cometeEnMarche, focusClavier;

        public ElementMenu(string cle, string nom, int numero, double hauteur)
        {
            Cle = cle; Nom = nom; Numero = numero; Height = hauteur;
            Focusable = true; Cursor = new Cursor(StandardCursorType.Hand);
            FocusAdorner = null;   // le repère clavier est dessiné ici ; sans cela, Avalonia ajoute un second cadre blanc autour
            AttachedToVisualTree += (s, e) => { attache = true; ReglerComete(); };
            DetachedFromVisualTree += (s, e) => { attache = false; ReglerComete(); };
        }

        /// <summary>La lumière ne tourne que sur la rubrique active, en style arrondi ; l'horloge l'arrête en arrière-plan.</summary>
        private void ReglerComete()
        {
            bool voulu = attache && actif && Habillage.Arrondi;
            if (voulu == cometeEnMarche) return;
            cometeEnMarche = voulu;
            if (voulu) Horloge.Ambiance(TournerComete); else Horloge.RetirerAmbiance(TournerComete);
        }

        private void TournerComete(long t)
        {
            if (t - derniereImage < 15) return;   // 60 images par seconde au plus, même sur un écran 144 Hz
            derniereImage = t;
            angleComete = t % (long)TourComete / TourComete * 360;
            InvalidateVisual();
        }

        // repère de sélection : seulement quand on arrive au clavier (avant : aussi après un clic, par-dessus la pastille)
        protected override void OnGotFocus(GotFocusEventArgs e)
        {
            base.OnGotFocus(e);
            focusClavier = e.NavigationMethod == NavigationMethod.Tab || e.NavigationMethod == NavigationMethod.Directional;
            InvalidateVisual();
        }
        protected override void OnLostFocus(RoutedEventArgs e) { base.OnLostFocus(e); focusClavier = false; InvalidateVisual(); }

        public bool Actif
        {
            get { return actif; }
            set
            {
                if (actif == value) return;
                actif = value;
                ReglerComete();
                Glisser(v => vActif = v, vActif, value ? 1 : 0, 200);
            }
        }

        private void Glisser(Action<double> fixer, double depart, double cible, int duree)
        {
            if (!Habillage.Animations) { fixer(cible); InvalidateVisual(); return; }
            long t0 = Horloge.Maintenant;
            Horloge.Lancer(t => { double p = Math.Min(1, (t - t0) / (double)duree); fixer(depart + (cible - depart) * Habillage.Douce(p)); InvalidateVisual(); return p < 1; });
        }

        protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); Glisser(v => survol = v, survol, 1, 120); }
        protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Glisser(v => survol = v, survol, 0, 160); }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (new Rect(Bounds.Size).Contains(e.GetPosition(this))) { var c = Clic; if (c != null) c(this); } }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == Key.Enter || e.Key == Key.Space) { e.Handled = true; var c = Clic; if (c != null) c(this); } }

        public override void Render(DrawingContext ctx)
        {
            if (Habillage.Arrondi) { RenderArrondi(ctx); return; }
            var A = Habillage.P.AccentBarre;           // la barre reste sombre : accent lumineux dans les deux thèmes
            Color discret = Color.FromRgb(120, 142, 162), texte = Habillage.Melanger(Color.FromRgb(200, 216, 230), Colors.White, Math.Max(vActif, survol));
            var r = new Rect(12, 3, Bounds.Width - 24, Bounds.Height - 6);
            bool hud = Habillage.Hud;
            if (hud)
            {
                // HUD : la rubrique active est un bloc cyan lumineux à coins coupés, texte sombre dessus
                var forme = Habillage.Chanfrein(r, Numero > 0 ? 11 : 8);
                if (survol > 0.01 && vActif < 0.99) ctx.DrawGeometry(Habillage.Pinceau(A, (int)(26 * survol * (1 - vActif))), new Pen(Habillage.Pinceau(A, (int)(70 * survol * (1 - vActif))), 1), forme);
                if (vActif > 0.01)
                {
                    ctx.DrawGeometry(null, new Pen(Habillage.Pinceau(A, (int)(45 * vActif)), 8), forme);
                    ctx.DrawGeometry(Habillage.Pinceau(A, (int)(255 * vActif)), null, forme);
                }
                var sombre = Color.FromRgb(4, 7, 12);
                texte = Habillage.Melanger(Habillage.Melanger(Color.FromRgb(169, 199, 211), Colors.White, survol), sombre, vActif);
                discret = Habillage.Melanger(Color.FromRgb(79, 127, 146), sombre, vActif);
            }
            if (!hud && survol > 0.01 && vActif < 0.99) ctx.DrawRectangle(Habillage.Pinceau(Color.FromRgb(16, 28, 44), (int)(200 * survol * (1 - vActif))), null, new RoundedRect(r, 2));
            if (!hud && vActif > 0.01)
            {
                double dx = (1 - vActif) * 10;
                var ra = new Rect(r.X - dx, r.Y, r.Width, r.Height);
                ctx.DrawRectangle(Habillage.Pinceau(A, (int)(36 * vActif)), new Pen(Habillage.Pinceau(A, (int)(120 * vActif)), 1), new RoundedRect(ra.Deflate(0.5), 2));
            }
            double x = 26;
            if (Numero > 0)
            {
                var num = new FormattedText(Numero.ToString("00"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Habillage.Console), 11, Habillage.Pinceau(hud ? discret : Habillage.Melanger(discret, A, vActif)));
                ctx.DrawText(num, new Point(24, (Bounds.Height - num.Height) / 2));
                x = 54;
            }
            // HUD : le groupe du bas (Mises à jour, Historique, Réglages) en minuscules, plus discret
            bool basHud = hud && Numero == 0;
            var nom = new FormattedText(basHud ? Nom : Nom.ToUpper(CultureInfo.GetCultureInfo("fr-FR")), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                basHud ? new Typeface(Habillage.Corps, FontStyle.Normal, actif ? FontWeight.SemiBold : FontWeight.Normal)
                       : new Typeface(Habillage.Affichage, FontStyle.Normal, actif || hud ? (actif ? FontWeight.Bold : FontWeight.SemiBold) : FontWeight.Normal), basHud ? 13 : Numero > 0 ? 14 : 12,
                Habillage.Pinceau(basHud && !actif ? Habillage.Melanger(Color.FromRgb(134, 169, 183), Colors.White, survol) : Numero > 0 || hud ? texte : Habillage.Melanger(discret, Colors.White, Math.Max(vActif, survol * 0.6))));
            ctx.DrawText(nom, new Point(x, (Bounds.Height - nom.Height) / 2));
            if (Pastille != "")
            {
                var p = new FormattedText(Pastille, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(hud ? Habillage.Console : Habillage.Corps, FontStyle.Normal, FontWeight.Bold), hud ? 10 : 11,
                    Habillage.Pinceau(hud ? (actif ? A : Color.FromRgb(205, 184, 255)) : Color.FromRgb(4, 18, 26)));
                double lp = Math.Max(26, p.Width + 12);
                var rp = new Rect(Bounds.Width - 22 - lp, (Bounds.Height - 20) / 2, lp, 20);
                if (hud && !actif) ctx.DrawRectangle(Habillage.Pinceau(Color.FromRgb(183, 156, 255), 30), new Pen(Habillage.Pinceau(Color.FromRgb(183, 156, 255)), 1), new RoundedRect(rp.Deflate(0.5), 0));
                else ctx.DrawRectangle(Habillage.Pinceau(hud ? Color.FromRgb(4, 7, 12) : A), null, new RoundedRect(rp, 2));
                ctx.DrawText(p, new Point(rp.X + (lp - p.Width) / 2, rp.Y + (20 - p.Height) / 2));
            }
            if (focusClavier) ctx.DrawRectangle(null, new Pen(Habillage.Pinceau(A, 150), 1), new RoundedRect(r.Deflate(2), 2));
        }

        /// <summary>Dégradé tournant du contour : traînée accent 1 vers accent 2, tête blanche, le reste à peine visible.</summary>
        private IBrush Comete(Color a1, Color a2, double force, bool trait)
        {
            Color repos = Habillage.Alpha(Color.FromRgb(74, 66, 150), trait ? (int)(255 * force) : 0);
            Func<Color, Color> c = x => Habillage.Alpha(x, (int)(255 * force));
            return new ConicGradientBrush
            {
                Center = RelativePoint.Center, Angle = angleComete,
                GradientStops =
                {
                    new GradientStop(repos, 0), new GradientStop(repos, 0.5), new GradientStop(c(a1), 0.7),
                    new GradientStop(c(a2), 0.86), new GradientStop(c(Colors.White), 0.97), new GradientStop(repos, 1),
                },
            };
        }

        /// <summary>Style arrondi : icône dans une petite case, nom en minuscules ; la rubrique active a le contour « Comète »
        /// (un trait de lumière violet-rose qui tourne). Le groupe du bas (Mises à jour, Historique, Réglages) est plus discret.</summary>
        private void RenderArrondi(DrawingContext ctx)
        {
            var P = Habillage.P;
            Color a1 = P.AccentBarre, a2 = P.Sombre ? P.Accent2 : Habillage.Melanger(P.Accent2, Colors.White, 0.15);
            bool principal = Numero > 0;
            var r = new Rect(10, principal ? 3 : 2, Bounds.Width - 20, Bounds.Height - (principal ? 6 : 4));
            double rayon = principal ? 13 : 10;
            if (survol > 0.01 && vActif < 0.99) ctx.DrawRectangle(Habillage.Pinceau(Colors.White, (int)(14 * survol * (1 - vActif))), null, new RoundedRect(r, rayon));
            if (vActif > 0.01)
            {
                // « Comète » : fond sombre et un trait de lumière qui fait le tour du bouton, avec un halo léger
                ctx.DrawRectangle(Habillage.Pinceau(Color.FromRgb(27, 22, 72), (int)(255 * vActif)), null, new RoundedRect(r, rayon));
                ctx.DrawRectangle(null, new Pen(Comete(a1, a2, 0.22 * vActif, false), 7), new RoundedRect(r.Deflate(1), rayon - 1));
                ctx.DrawRectangle(null, new Pen(Comete(a1, a2, vActif, true), 2), new RoundedRect(r.Deflate(1), rayon - 1));
            }
            Color texte = Habillage.Melanger(Habillage.Melanger(Color.FromRgb(198, 193, 238), Colors.White, survol * 0.6), Colors.White, vActif);
            double x = r.X + 12;
            if (principal)
            {
                var caseIcone = new Rect(x, r.Y + (r.Height - 30) / 2, 30, 30);
                ctx.DrawRectangle(Habillage.Pinceau(Habillage.Melanger(Color.FromRgb(19, 21, 48), Colors.White, 0.13 * vActif)),
                    vActif > 0.5 ? null : new Pen(Habillage.Pinceau(Color.FromRgb(40, 43, 78)), 1), new RoundedRect(caseIcone.Deflate(0.5), 9));
                Icones5.Dessiner(ctx, Cle, caseIcone.Deflate(7), texte, 1.8);
                x = caseIcone.Right + 12;
            }
            else
            {
                Icones5.Dessiner(ctx, Cle, new Rect(x + 1, (Bounds.Height - 17) / 2, 17, 17), Habillage.Melanger(Color.FromRgb(150, 145, 196), texte, Math.Max(vActif, survol)), 1.7);
                x += 28;
            }
            var nom = new FormattedText(Nom, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Habillage.Corps, FontStyle.Normal, actif ? FontWeight.SemiBold : FontWeight.Normal), principal ? 14.5 : 13,
                Habillage.Pinceau(principal ? texte : Habillage.Melanger(Color.FromRgb(160, 155, 205), Colors.White, Math.Max(vActif, survol * 0.6))))
            { MaxTextWidth = Math.Max(10, r.Right - x - (Pastille != "" ? 46 : 6)), Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
            ctx.DrawText(nom, new Point(x, (Bounds.Height - nom.Height) / 2));
            if (Pastille != "")
            {
                var p = new FormattedText(Pastille, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Habillage.Corps, FontStyle.Normal, FontWeight.Bold), 10,
                    Habillage.Pinceau(actif ? Colors.White : Color.FromRgb(201, 184, 255)));
                double lp = Math.Max(30, p.Width + 14);
                var rp = new Rect(r.Right - 10 - lp, (Bounds.Height - 19) / 2, lp, 19);
                ctx.DrawRectangle(actif ? Habillage.Pinceau(Colors.White, 55) : Habillage.Pinceau(Color.FromRgb(42, 31, 85)), null, new RoundedRect(rp, 7));
                ctx.DrawText(p, new Point(rp.X + (lp - p.Width) / 2, rp.Y + (19 - p.Height) / 2));
            }
            if (focusClavier) ctx.DrawRectangle(null, new Pen(Habillage.Pinceau(Colors.White, 150), 1), new RoundedRect(r.Deflate(4), rayon - 4));
        }
    }
}
