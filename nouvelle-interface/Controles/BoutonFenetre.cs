// Velox 5 - boutons « réduire », « agrandir » et « quitter » dessinés dans l'en-tête de Velox, à la place de la barre de titre de Windows.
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
        /// <summary>"reduire", "agrandir" ou "quitter".</summary>
        public readonly string Sorte;
        public event Action Clic;

        private bool survol, appui, agrandie;

        /// <summary>« agrandir » : fenêtre déjà agrandie, le bouton rend sa taille d'avant (deux carrés).</summary>
        public bool Agrandie { get { return agrandie; } set { if (agrandie != value) { agrandie = value; Nommer(); InvalidateVisual(); } } }

        public BoutonFenetre(string sorte)
        {
            Sorte = sorte;
            Width = 34; Height = 30;
            Cursor = new Cursor(StandardCursorType.Hand);
            Nommer();
        }

        private void Nommer()
        {
            string nom = Langue.T(Sorte == "quitter" ? "Quitter" : Sorte == "reduire" ? "Réduire" : agrandie ? "Rétablir la taille" : "Agrandir");
            ToolTip.SetTip(this, nom);
            Avalonia.Automation.AutomationProperties.SetName(this, nom);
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
            else if (Sorte == "agrandir")
            {
                if (!agrandie) ctx.DrawRectangle(null, crayon, new Rect(c.X - 5, c.Y - 5, 10, 10), 2, 2);
                else
                {
                    ctx.DrawRectangle(null, crayon, new Rect(c.X - 5, c.Y - 2, 7, 7), 1.5, 1.5);
                    ctx.DrawLine(crayon, new Point(c.X - 2, c.Y - 5), new Point(c.X + 5, c.Y - 5));
                    ctx.DrawLine(crayon, new Point(c.X + 5, c.Y - 5), new Point(c.X + 5, c.Y + 2));
                }
            }
            else ctx.DrawLine(crayon, new Point(c.X - 5.5, c.Y), new Point(c.X + 5.5, c.Y));
        }
    }
}
