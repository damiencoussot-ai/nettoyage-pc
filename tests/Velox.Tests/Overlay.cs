// Version 5.26 : overlay en jeu déplacé à la souris (Ctrl+Alt+M). La position retenue est accrochée au coin de l'écran
// le plus proche, l'overlay reste entier dans un écran branché, et le réglage survit à l'aller-retour du fichier.
using System.Collections.Generic;
using Avalonia;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Overlay
    {
        private static readonly PixelRect Principal = new PixelRect(0, 0, 1920, 1080);
        private static readonly PixelRect Gauche = new PixelRect(-2560, 0, 2560, 1440);   // deuxième écran à gauche
        private static readonly PixelRect[] DeuxEcrans = { Principal, Gauche };

        [Fact]
        public void Le_coin_le_plus_proche_est_retenu()
        {
            Overlay5.Ancrer(100, 50, 400, 40, Principal, out int c, out int ax, out int ay);
            Assert.Equal((0, 100, 50), (c, ax, ay));                   // haut gauche : bord gauche et bord haut
            Overlay5.Ancrer(1400, 900, 400, 40, Principal, out c, out ax, out ay);
            Assert.Equal((2, 1800, 940), (c, ax, ay));                 // bas droite : bord droit et bord bas
            Overlay5.Ancrer(1400, 50, 400, 40, Principal, out c, out ax, out ay);
            Assert.Equal((1, 1800, 50), (c, ax, ay));
            Overlay5.Ancrer(100, 900, 400, 40, Principal, out c, out ax, out ay);
            Assert.Equal((3, 100, 940), (c, ax, ay));
        }

        [Fact]
        public void Aller_retour_sans_bouger()
        {
            foreach (var (x, y) in new[] { (37, 12), (1500, 20), (1300, 1000), (5, 1000), (-2000, 700) })
            {
                var ecran = x < 0 ? Gauche : Principal;
                Overlay5.Ancrer(x, y, 380, 36, ecran, out int c, out int ax, out int ay);
                Assert.Equal(new PixelPoint(x, y), Overlay5.PositionLibre(c, ax, ay, 380, 36, DeuxEcrans, Principal));
            }
        }

        [Fact]
        public void Accroche_a_droite_il_grandit_vers_la_gauche()
        {
            // posé en haut à droite, puis les FPS en direct apparaissent : le bord droit ne bouge pas
            Overlay5.Ancrer(1500, 20, 380, 36, Principal, out int c, out int ax, out int ay);
            var p = Overlay5.PositionLibre(c, ax, ay, 460, 36, DeuxEcrans, Principal);
            Assert.Equal(new PixelPoint(1420, 20), p);
        }

        [Fact]
        public void Jamais_hors_de_l_ecran()
        {
            // glissé à moitié hors de l'écran : ramené entier dedans
            var p = Overlay5.PositionLibre(0, -100, 1070, 400, 40, new[] { Principal }, Principal);
            Assert.Equal(new PixelPoint(0, 1040), p);
            // deuxième écran débranché : l'overlay revient dans l'écran principal, au même coin
            Overlay5.Ancrer(-2500, 1300, 400, 40, Gauche, out int c, out int ax, out int ay);
            Assert.Equal(3, c);
            p = Overlay5.PositionLibre(c, ax, ay, 400, 40, new[] { Principal }, Principal);
            Assert.Equal(new PixelPoint(0, 1040), p);
            // plus grand que l'écran (cas absurde) : collé en haut à gauche, sans exception
            p = Overlay5.PositionLibre(2, 1900, 1000, 3000, 2000, new[] { Principal }, Principal);
            Assert.Equal(new PixelPoint(0, 0), p);
        }

        [Fact]
        public void Position_libre_retenue_dans_les_reglages()
        {
            var r = new Parametres { OverlayLibre = true, OverlayCoin = 2, OverlayX = -1234, OverlayY = 987 };
            var d = Json.Lire(Json.Ecrire(new Dictionary<string, object> { { "OverlayLibre", r.OverlayLibre }, { "OverlayCoin", r.OverlayCoin }, { "OverlayX", r.OverlayX }, { "OverlayY", r.OverlayY } })) as Dictionary<string, object>;
            var lu = Parametres.Depuis(d);
            Assert.True(lu.OverlayLibre);
            Assert.Equal((2, -1234, 987), (lu.OverlayCoin, lu.OverlayX, lu.OverlayY));
            // ancien fichier (avant 5.26) : rangé dans un coin, comme avant
            lu = Parametres.Depuis(new Dictionary<string, object> { { "OverlayCoin", 1L } });
            Assert.False(lu.OverlayLibre);
            Assert.Equal(1, lu.OverlayCoin);
            // valeur folle : bornée
            lu = Parametres.Depuis(new Dictionary<string, object> { { "OverlayLibre", true }, { "OverlayX", 99999999999L } });
            Assert.Equal(100000, lu.OverlayX);
        }
    }
}
