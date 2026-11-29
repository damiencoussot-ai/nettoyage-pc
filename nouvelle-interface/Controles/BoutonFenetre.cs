// Velox 5 - boutons « réduire » et « quitter » dessinés dans l'en-tête de Velox, à la place de la barre de titre de Windows.
// Discrets au repos (trait gris), case claire au survol ; « quitter » passe au rouge au survol, comme sous Windows.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    public sealed class BoutonFenetre : Control
    {
        /// <summary>"reduire" ou "quitter".</summary>
        public readonly string Sorte;
        public event Action Clic;

        private bool survol, appui;

        public BoutonFenetre(string sorte)
        {
            Sorte = sorte;
            Width = 34; Height = 30;
            Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(this, Langue.T(sorte == "quitter" ? "Quitter" : "Réduire"));
            Avalonia.Automation.AutomationProperties.SetName(this, Langue.T(sorte == "quitter" ? "Quitter" : "Réduire"));
        }

        protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); survol = true; InvalidateVisual(); }
        protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); survol = false; appui = false; InvalidateVisual(); }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            // marqué comme traité : l'en-tête ne lance pas le déplacement de la fenêtre
            e.Handled = true;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            appui = true; InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Handled = true;
            bool declencher = appui && new Rect(Bounds.Size).Contains(e.GetPosition(this));
            appui = false; InvalidateVisual();
            if (declencher) { var c = Clic; if (c != null) c(); }
        }

        public override void Render(DrawingContext ctx)
        {
            var P = Habillage.P;
            var r = new Rect(Bounds.Size);
            bool quitter = Sorte == "quitter";
            Color trait = P.Discret;
            if (survol)
            {
                Color fond = quitter ? Color.FromRgb(232, 17, 35) : P.Sombre ? Color.FromArgb((byte)(appui ? 46 : 28), 255, 255, 255) : Color.FromArgb((byte)(appui ? 40 : 22), 0, 0, 0);
                if (quitter && appui) fond = Color.FromRgb(200, 15, 30);
                ctx.DrawRectangle(new SolidColorBrush(fond), null, new RoundedRect(r.Deflate(1), Habillage.Hud ? 2 : 7));
                trait = quitter ? Colors.White : P.Texte;
            }
            else ctx.DrawRectangle(Brushes.Transparent, null, r);   // toute la case reçoit le pointeur
            var crayon = new Pen(new SolidColorBrush(trait), 1.3, lineCap: PenLineCap.Round);
            var c = new Point(Math.Round(r.Width / 2) + 0.5, Math.Round(r.Height / 2) + 0.5);
            if (quitter)
            {
                ctx.DrawLine(crayon, new Point(c.X - 5, c.Y - 5), new Point(c.X + 5, c.Y + 5));
                ctx.DrawLine(crayon, new Point(c.X + 5, c.Y - 5), new Point(c.X - 5, c.Y + 5));
            }
            else ctx.DrawLine(crayon, new Point(c.X - 5.5, c.Y), new Point(c.X + 5.5, c.Y));
        }
    }
}
