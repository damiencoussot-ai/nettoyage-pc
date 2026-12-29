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
        private readonly ContourComete contour;   // la lumière a son propre dessin : l'icône et le nom ne sont pas refaits à chaque image
        private bool focusClavier;

        public ElementMenu(string cle, string nom, int numero, double hauteur)
        {
            Cle = cle; Nom = nom; Numero = numero; Height = hauteur;
            Focusable = true; Cursor = new Cursor(StandardCursorType.Hand);
            FocusAdorner = null;   // le repère clavier est dessiné ici ; sans cela, Avalonia ajoute un second cadre blanc autour
            if (Habillage.Arrondi)
            {
                contour = new ContourComete(numero > 0);
                VisualChildren.Add(contour); LogicalChildren.Add(contour);
            }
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
                if (contour != null) contour.Tourner(value);
                Glisser(v => { vActif = v; if (contour != null) contour.Force = v; }, vActif, value ? 1 : 0, 200);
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

        /// <summary>Style arrondi : icône dans une petite case, nom en minuscules ; la rubrique active a le contour « Comète »
        /// (un trait de lumière violet-rose qui tourne). Le groupe du bas (Mises à jour, Historique, Réglages) est plus discret.</summary>
        private void RenderArrondi(DrawingContext ctx)
        {
            bool principal = Numero > 0;
            var r = new Rect(10, principal ? 3 : 2, Bounds.Width - 20, Bounds.Height - (principal ? 6 : 4));
            double rayon = principal ? 13 : 10;
            if (survol > 0.01 && vActif < 0.99) ctx.DrawRectangle(Habillage.Pinceau(Colors.White, (int)(14 * survol * (1 - vActif))), null, new RoundedRect(r, rayon));
            if (vActif > 0.01)
            {
                // « Comète » : fond sombre ; le trait de lumière qui en fait le tour est dessiné par ContourComete
                ctx.DrawRectangle(Habillage.Pinceau(Color.FromRgb(27, 22, 72), (int)(255 * vActif)), null, new RoundedRect(r, rayon));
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
                Habillage.Pinceau(principal ? texte : Habillage.Melanger(Color.FromRgb(160, 155, 205), Colors.White, Math.Max(vActif, survol * 0.6))));
            double place = Math.Max(10, r.Right - x - (Pastille != "" ? 46 : 6));
            // nom plus long que la place (« Estudio de sonido ») : plus petit et sur deux lignes, au lieu d'être coupé
            if (principal && nom.Width > place) { nom.SetFontSize(12.5); nom.MaxLineCount = 2; nom.LineHeight = 15; } else nom.MaxLineCount = 1;
            nom.MaxTextWidth = place; nom.Trimming = TextTrimming.CharacterEllipsis;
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

    /// <summary>Trait de lumière qui fait le tour de la rubrique active (« Comète »), avec un halo léger. À part du reste de
    /// l'élément, avec des pinceaux gardés : une image ne redessine que ce trait.</summary>
    internal sealed class ContourComete : Control
    {
        private const double Tour = 3000;   // durée d'un tour, en millisecondes
        private readonly bool principal;
        private readonly ConicGradientBrush halo, trait;
        private readonly Pen crayonHalo, crayonTrait;
        private bool attache, voulu, enMarche;
        private double force;

        public ContourComete(bool principal)
        {
            this.principal = principal;
            IsHitTestVisible = false; IsVisible = false;
            var P = Habillage.P;
            Color a1 = P.AccentBarre, a2 = P.Sombre ? P.Accent2 : Habillage.Melanger(P.Accent2, Colors.White, 0.15);
            halo = Degrade(a1, a2, 0.22, false); trait = Degrade(a1, a2, 1, true);
            crayonHalo = new Pen(halo, 7); crayonTrait = new Pen(trait, 2);
            AttachedToVisualTree += (s, e) => { attache = true; Regler(); };
            DetachedFromVisualTree += (s, e) => { attache = false; Regler(); };
        }

        /// <summary>Présence du contour (0 à 1), en fondu quand la rubrique change.</summary>
        public double Force { set { force = value; IsVisible = value > 0.01; Opacity = value; } }

        public void Tourner(bool oui) { voulu = oui; Regler(); }

        /// <summary>La lumière ne tourne que sur la rubrique active ; l'horloge l'arrête en arrière-plan.</summary>
        private void Regler()
        {
            bool marche = attache && voulu;
            if (marche == enMarche) return;
            enMarche = marche;
            if (marche) Horloge.Ambiance(Avancer); else Horloge.RetirerAmbiance(Avancer);
        }

        private void Avancer(long t)
        {
            if (force <= 0.01) return;
            halo.Angle = trait.Angle = t % (long)Tour / Tour * 360;
            InvalidateVisual();
        }

        /// <summary>Dégradé tournant : traînée accent 1 vers accent 2, tête blanche, le reste à peine visible.</summary>
        private static ConicGradientBrush Degrade(Color a1, Color a2, double force, bool trait)
        {
            Color repos = Habillage.Alpha(Color.FromRgb(74, 66, 150), trait ? 255 : 0);
            Func<Color, Color> c = x => Habillage.Alpha(x, (int)(255 * force));
            return new ConicGradientBrush
            {
                Center = RelativePoint.Center, Angle = 60,   // position fixe si les animations sont coupées
                GradientStops =
                {
                    new GradientStop(repos, 0), new GradientStop(repos, 0.5), new GradientStop(c(a1), 0.7),
                    new GradientStop(c(a2), 0.86), new GradientStop(c(Colors.White), 0.97), new GradientStop(repos, 1),
                },
            };
        }

        public override void Render(DrawingContext ctx)
        {
            var r = new Rect(10, principal ? 3 : 2, Bounds.Width - 20, Bounds.Height - (principal ? 6 : 4));
            var forme = new RoundedRect(r.Deflate(1), (principal ? 13 : 10) - 1);
            ctx.DrawRectangle(null, crayonHalo, forme);
            ctx.DrawRectangle(null, crayonTrait, forme);
        }
    }
}
