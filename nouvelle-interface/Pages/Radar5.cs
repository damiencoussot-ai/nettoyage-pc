// Velox 5.26 - radar des pas de l'overlay : petite carte ronde façon mini-carte. Toi au centre (le triangle pointe
// devant toi), les pas remontés par « Pas boostés » apparaissent en rouge autour et s'effacent en 1,5 s.
// En 5.1 / 7.1 : un point à la bonne direction (360°). En stéréo : une barre de l'avant à l'arrière, à gauche ou à
// droite (devant et derrière sont confondus dans un son stéréo). Un pas fort est dessiné près du centre, un faible au
// bord : ce n'est pas une vraie distance. Voir src/Noyau/RadarPas.cs.
using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NettoyagePC.Nouveau
{
    internal sealed class CarteRadar : Control
    {
        public const double Diametre = 150;
        /// <summary>Pas à dessiner (lus dans la mémoire partagée) et instant de la lecture.</summary>
        public PointRadar[] Points = new PointRadar[0];
        public long Maintenant;
        /// <summary>Voies du son du jeu (2 : stéréo, 6 : 5.1, 8 : 7.1 ; 0 : inconnu).</summary>
        public int Canaux;

        private static readonly IBrush Fond = new SolidColorBrush(Color.FromArgb(185, 8, 3, 20));
        private static readonly IPen Bord = new Pen(new SolidColorBrush(Color.FromArgb(200, 34, 230, 255)), 1.5);
        private static readonly IPen Anneau = new Pen(new SolidColorBrush(Color.FromArgb(60, 34, 230, 255)), 1);
        private static readonly IPen Axe = new Pen(new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)), 1);
        private static readonly IBrush Joueur = new SolidColorBrush(Color.FromRgb(34, 230, 255));
        private static readonly IBrush Repere = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
        private static readonly Color Ennemi = Color.FromRgb(255, 59, 80);

        public CarteRadar() { Width = Diametre; Height = Diametre; IsHitTestVisible = false; }

        /// <summary>Stéréo : avant et arrière confondus (d'après les pas reçus, sinon d'après le nombre de voies).</summary>
        public bool Stereo { get { return RadarPas.EstStereo(Points, Canaux); } }

        private static FormattedText Texte(string t, double taille, IBrush b)
        {
            return new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Habillage.Console), taille, b);
        }

        public override void Render(DrawingContext ctx)
        {
            double r = Math.Min(Bounds.Width, Bounds.Height) / 2 - 1;
            if (r < 10) return;
            var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
            ctx.DrawEllipse(Fond, Bord, c, r, r);
            ctx.DrawEllipse(null, Anneau, c, r * 0.62, r * 0.62);
            ctx.DrawEllipse(null, Anneau, c, r * 0.3, r * 0.3);
            ctx.DrawLine(Axe, new Point(c.X, c.Y - r), new Point(c.X, c.Y + r));
            ctx.DrawLine(Axe, new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));
            bool stereo = Stereo;
            using (ctx.PushGeometryClip(new EllipseGeometry(new Rect(c.X - r, c.Y - r, 2 * r, 2 * r))))
            {
                if (Points != null)
                    foreach (var p in Points)
                    {
                        double o = RadarPas.Opacite(p.Instant, Maintenant);
                        if (o <= 0) continue;
                        double x, y;
                        RadarPas.Position(p, out x, out y);
                        var px = new Point(c.X + x * r, c.Y - y * r);
                        if (p.Stereo)
                        {
                            // quelque part sur cette ligne, devant ou derrière
                            double demi = Math.Sqrt(Math.Max(0, 1 - x * x)) * r * 0.92, l = 9;
                            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(70 * o), Ennemi.R, Ennemi.G, Ennemi.B)), null, new Rect(px.X - l, c.Y - demi, 2 * l, 2 * demi), l, l);
                            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(200 * o), Ennemi.R, Ennemi.G, Ennemi.B)), null, new Rect(px.X - 2.5, c.Y - demi, 5, 2 * demi), 2.5, 2.5);
                        }
                        else
                        {
                            // un son peu net (venu de plusieurs voies) est dessiné plus large et plus pâle
                            double t = 4 + (1 - Math.Max(0, Math.Min(1, p.Nettete))) * 7;
                            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(80 * o), Ennemi.R, Ennemi.G, Ennemi.B)), null, px, t * 2, t * 2);
                            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(235 * o), Ennemi.R, Ennemi.G, Ennemi.B)), null, px, t, t);
                        }
                    }
            }
            // toi, au centre : le triangle pointe devant toi
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new Point(c.X, c.Y - 7), true);
                s.LineTo(new Point(c.X + 5, c.Y + 5)); s.LineTo(new Point(c.X, c.Y + 2.5)); s.LineTo(new Point(c.X - 5, c.Y + 5));
                s.EndFigure(true);
            }
            ctx.DrawGeometry(Joueur, null, g);
            var av = Texte(Langue.T("AV"), 9, Repere);
            ctx.DrawText(av, new Point(c.X - av.Width / 2, c.Y - r + 3));
            string mode = stereo ? Langue.T("STÉRÉO G/D") : Canaux == 6 ? "5.1" : Canaux == 4 ? "4.0" : "7.1";
            var m = Texte(mode, 8.5, Repere);
            ctx.DrawText(m, new Point(c.X - m.Width / 2, c.Y + r - m.Height - 4));
        }
    }
}
