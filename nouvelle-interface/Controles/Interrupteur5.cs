// Velox - interrupteur marche / arrêt : le bouton glisse, clavier (Entrée, Espace) et lecteurs d'écran compris. Il demande le
// changement (Demande) et ne bouge que si l'état change vraiment (Actif) : une autorisation refusée ne ment pas à l'écran.
using System;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    internal sealed class Interrupteur5 : Control
    {
        private bool actif;
        private double place;   // 0 : arrêt, 1 : marche
        public event Action<bool> Demande;

        public Interrupteur5(bool actif) { this.actif = actif; place = actif ? 1 : 0; Width = 48; Height = 28; Focusable = true; Cursor = new Cursor(StandardCursorType.Hand); }

        public bool Actif
        {
            get { return actif; }
            set
            {
                if (value == actif) return;
                actif = value;
                double cible = actif ? 1 : 0, depart = place;
                if (!Habillage.Animations) { place = cible; InvalidateVisual(); return; }
                long debut = Horloge.Maintenant;
                Horloge.Lancer(t =>
                {
                    if (cible != (actif ? 1 : 0)) return false;   // rebasculé entre-temps
                    double p = Math.Max(0, Math.Min(1, (t - debut) / 180.0));
                    place = depart + (cible - depart) * Habillage.Douce(p);
                    InvalidateVisual();
                    return p < 1;
                });
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new PeerMarche5(this, () => actif, Demander); }
        private void Demander() { if (!IsEffectivelyEnabled) return; var d = Demande; if (d != null) d(!actif); }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); e.Handled = true; }
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (new Rect(Bounds.Size).Contains(e.GetPosition(this))) { e.Handled = true; Demander(); }
        }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == Key.Enter || e.Key == Key.Space) { e.Handled = true; Demander(); } }
        protected override void OnGotFocus(GotFocusEventArgs e) { base.OnGotFocus(e); InvalidateVisual(); }
        protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e) { base.OnLostFocus(e); InvalidateVisual(); }

        public override void Render(DrawingContext ctx)
        {
            var P = Habillage.P;
            var r = new Rect(Bounds.Size).Deflate(1);
            var forme = new RoundedRect(r, r.Height / 2);
            ctx.DrawRectangle(Habillage.Pinceau(Habillage.Melanger(P.Bordure, P.Discret, 0.45)), null, forme);
            if (place > 0.01) using (ctx.PushOpacity(place)) ctx.DrawRectangle(Habillage.DegradeAccent(), null, forme);
            double rayon = r.Height / 2 - 3;
            ctx.DrawEllipse(Brushes.White, null, new Point(r.X + r.Height / 2 + (r.Width - r.Height) * place, r.Center.Y), rayon, rayon);
            if (IsFocused) ctx.DrawRectangle(null, new Pen(Habillage.Pinceau(P.Texte, 200), 1), new RoundedRect(new Rect(Bounds.Size).Deflate(0.5), Bounds.Height / 2));
        }
    }
}
