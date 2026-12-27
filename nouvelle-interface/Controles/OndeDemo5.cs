// Velox - le son de la démo « Entends la différence » dessiné : ce sont les vraies mesures de la scène (EspaceMembre.Cretes),
// sans Velox ou avec Pas boostés, à la même échelle. Rien n'est inventé : pas de mesure, pas de dessin.
using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    internal sealed class OndeDemo5 : Control
    {
        private float[] cretes;
        private double lecture = -1;

        public OndeDemo5(string nom) { Height = 92; AutomationProperties.SetName(this, nom); }

        /// <summary>Crête de chaque tranche de la scène (0 à 1).</summary>
        public float[] Cretes { set { cretes = value; InvalidateVisual(); } }

        /// <summary>Endroit écouté (0 à 1), ou −1 : la partie pas encore jouée est plus pâle.</summary>
        public double Lecture { set { if (Math.Abs(lecture - value) < 0.001) return; lecture = value; InvalidateVisual(); } }

        // même code couleur que l'Onde du Studio son ; plus foncé sur le thème clair
        public static Color Pas { get { return Habillage.P.Sombre ? Color.FromRgb(255, 79, 192) : Color.FromRgb(200, 24, 130); } }
        public static Color Arme { get { return Habillage.P.Sombre ? Color.FromRgb(160, 140, 255) : Color.FromRgb(98, 60, 230); } }
        public static Color Explosion { get { return Habillage.P.Sombre ? Color.FromRgb(255, 181, 71) : Color.FromRgb(176, 100, 0); } }

        public override void Render(DrawingContext ctx)
        {
            if (cretes == null || cretes.Length == 0 || Bounds.Width <= 0) return;
            double l = Bounds.Width / cretes.Length, milieu = Bounds.Height / 2;
            var pinceaux = new[] { Habillage.Pinceau(Pas), Habillage.Pinceau(Arme), Habillage.Pinceau(Explosion) };
            for (int i = 0; i < cretes.Length; i++)
            {
                double t = (i + 0.5) / cretes.Length;
                double h = Math.Max(0.8, Math.Min(1, cretes[i]) * (milieu - 1)), e = Math.Max(1, l * 0.62);
                var r = new RoundedRect(new Rect(i * l + (l - e) / 2, milieu - h, e, 2 * h), e / 2);
                var b = pinceaux[EspaceMembre.Moment(t * DemoPas.Duree)];
                if (lecture >= 0 && t > lecture) using (ctx.PushOpacity(0.35)) ctx.DrawRectangle(b, null, r);
                else ctx.DrawRectangle(b, null, r);
            }
        }
    }
}
