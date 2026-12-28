// Velox 6.0 - « Velox te parle » : l'affichage par-dessus le jeu. Le V de Velox, fait de filaments, vibre avec la voix de la
// personne puis avec celle de Velox ; dessous, la phrase entendue et la réponse, dont les mots s'allument quand ils sont dits.
// Tout ce qui se change pour un autre style (couleurs, tailles, durées, place) est dans StyleVoix.
// Poids en jeu : la fenêtre n'existe à l'écran que le temps d'un échange, et rien n'est calculé ni dessiné quand elle est cachée.
// Visible dans les jeux en « fenêtré plein écran » ; en plein écran exclusif le jeu passe par-dessus, la voix reste.
// Aucun lien avec les ennemis : le V ne réagit qu'aux voix, jamais au son du jeu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace NettoyagePC.Nouveau
{
    /// <summary>Le style de l'affichage de la voix, au même endroit pour en changer facilement.</summary>
    internal static class StyleVoix
    {
        // le V : dégradé du bras gauche au bras droit, et sa couleur quand il a réparé ou n'a pas pu
        public static readonly uint[] Degrade = { 0xFF25DCFF, 0xFF4F8DFF, 0xFF8F55FF, 0xFFFF3FB4 };
        public static readonly float[] Places = { 0f, .34f, .58f, .86f };
        public const uint Repare = 0xFF59FFB2, Echec = 0xFFFFB454, Halo = 0xFF6246FF;
        public const int Filaments = 19, Points = 40;
        public const double TailleV = 118, LargeurV = 260, HauteurV = 176;
        // les textes
        public const double Largeur = 640, Hauteur = 370, TailleReponse = 23, TailleEntendu = 15;
        public static readonly Color Reponse = Colors.White, Entendu = Color.FromRgb(207, 203, 243), Fond = Color.FromRgb(4, 5, 15);
        public const double OpaciteFond = .74, MotEteint = .34;
        /// <summary>Place : au milieu, sous la boussole des jeux de tir, en part de la hauteur de l'écran.</summary>
        public const double DuHaut = .07;
        // les durées, en secondes
        public const double Entree = .22, Sortie = .32, Reste = 1.7;
        public const int ImagesMax = 60;
        /// <summary>Temps de lecture d'une réponse qui n'est pas dite à voix haute.</summary>
        public static double Lecture(string t) { return Math.Min(9, 1.4 + t.Length * .052); }
    }

    /// <summary>Mouvement du V, indépendant du nombre d'images par seconde : même allure à 30 ou à 60.</summary>
    internal sealed class MouvementV
    {
        public EtatVoix Etat = EtatVoix.Pret;
        public float Ouvert, Ampleur, Largeur = .5f, Phase, Niveau, Teinte;
        public uint CouleurTeinte = StyleVoix.Repare;
        public readonly float[] Bandes = new float[SpectreVoix.Bandes];
        private readonly float[] lu = new float[SpectreVoix.Bandes];

        private static float Vers(float a, float b, float vitesse, float dt) { return a + (b - a) * (1 - (float)Math.Exp(-vitesse * dt)); }

        /// <summary>Avance de « dt » secondes. Renvoie le nombre de lettres déjà dites, -1 si Velox ne parle pas.</summary>
        public double Avancer(SonVoix son, float dt, long maintenant)
        {
            double lettres = -1, n = 0;
            if (son != null) n = son.Lire(lu, maintenant, out lettres); else Array.Clear(lu, 0, lu.Length);
            // montée vive, descente douce : le V répond à la syllabe sans trembler
            for (int k = 0; k < Bandes.Length; k++) Bandes[k] = Vers(Bandes[k], lu[k], lu[k] > Bandes[k] ? 38 : 13, dt);
            Niveau = Vers(Niveau, (float)n, n > Niveau ? 38 : 9, dt);
            bool parle = lettres >= 0;
            Ouvert = Vers(Ouvert, Etat == EtatVoix.Reflechit ? .8f : 1f, 7, dt);
            Ampleur = Vers(Ampleur, parle || Etat == EtatVoix.Ecoute ? .26f + Niveau * .72f : Etat == EtatVoix.Reflechit ? .32f : .14f, 14, dt);
            Largeur = Vers(Largeur, parle ? 1.1f + Niveau * .9f : Etat == EtatVoix.Ecoute ? 1.2f + Niveau * .8f : Etat == EtatVoix.Reflechit ? .35f : .8f, 7, dt);
            Phase += dt * (Etat == EtatVoix.Reflechit ? 5f : 1.1f + 1.9f * Niveau);
            Teinte = Vers(Teinte, 0, .9f, dt);
            return lettres;
        }
    }

    internal static class DessinV
    {
        private static readonly SKColor[] couleurs = Array.ConvertAll(StyleVoix.Degrade, c => new SKColor(c));

        private static SKColor Melange(SKColor a, SKColor b, float x) { return new SKColor((byte)(a.Red + (b.Red - a.Red) * x), (byte)(a.Green + (b.Green - a.Green) * x), (byte)(a.Blue + (b.Blue - a.Blue) * x)); }

        /// <summary>Deux bras de filaments qui s'ajoutent en lumière (même dessin que la maquette de la 6.0).</summary>
        public static void Dessiner(SKCanvas c, float cx, float cy, float taille, float opacite, MouvementV m)
        {
            if (opacite <= .004f) return;
            float t = taille * (.72f + .28f * m.Ouvert);
            var teinte = new SKColor(m.CouleurTeinte);
            using (var peinture = new SKPaint { IsAntialias = true })
            {
                // fond sombre puis halo : le V reste net sur une scène claire
                float r = taille * .745f, x = Math.Min(1, m.Teinte);
                var fond = new SKColor(StyleVoix.Fond.R, StyleVoix.Fond.G, StyleVoix.Fond.B);
                using (var ombre = SKShader.CreateRadialGradient(new SKPoint(cx, cy), r, new[] { fond.WithAlpha((byte)(170 * opacite)), fond.WithAlpha((byte)(110 * opacite)), fond.WithAlpha(0) }, new[] { 0f, .5f, 1f }, SKShaderTileMode.Clamp))
                { peinture.Shader = ombre; c.DrawRect(cx - r, cy - r, 2 * r, 2 * r, peinture); }
                var h = Melange(new SKColor(StyleVoix.Halo), teinte, x);
                using (var halo = SKShader.CreateRadialGradient(new SKPoint(cx, cy), r, new[] { h.WithAlpha((byte)(255 * opacite * Math.Min(.6f, .16f + .3f * m.Niveau + .22f * x))), h.WithAlpha(0) }, null, SKShaderTileMode.Clamp))
                { peinture.Shader = halo; peinture.BlendMode = SKBlendMode.Plus; c.DrawRect(cx - r, cy - r, 2 * r, 2 * r, peinture); }

                var teintes = couleurs;
                if (x > .01f) { teintes = new SKColor[couleurs.Length]; for (int i = 0; i < teintes.Length; i++) teintes[i] = Melange(couleurs[i], teinte, x * .85f); }
                using (var degrade = SKShader.CreateLinearGradient(new SKPoint(cx - t * .62f, cy - t * .5f), new SKPoint(cx + t * .62f, cy + t * .45f), teintes, StyleVoix.Places, SKShaderTileMode.Clamp))
                using (var trait = new SKPath())
                {
                    peinture.Shader = degrade; peinture.IsStroke = true; peinture.StrokeCap = SKStrokeCap.Round; peinture.StrokeJoin = SKStrokeJoin.Round;
                    int n = StyleVoix.Filaments, pts = StyleVoix.Points;
                    float ep = Math.Max(.45f, t / 190f);
                    for (int i = 0; i < n; i++)
                    {
                        float k = i / (n - 1f) * 2 - 1, centre = 1 - Math.Abs(k);
                        trait.Rewind();
                        for (int j = 0; j <= pts; j++)
                        {
                            float x0 = (j / (float)pts - .5f) * 2, haut = Math.Abs(x0), cote = Math.Sign(x0);   // haut : 0 à la pointe, 1 au bout des bras
                            float b = haut * 13; int ib = Math.Min(m.Bandes.Length - 2, (int)b);
                            float bande = m.Bandes[ib] + (m.Bandes[ib + 1] - m.Bandes[ib]) * (b - ib);   // entre deux bandes, sans marche
                            float enveloppe = (float)Math.Pow(Math.Max(0, Math.Sin(Math.PI * Math.Min(1, haut * 1.02))), .8) + .12f;
                            float onde = (float)(Math.Sin(haut * 9 + m.Phase * 2.1 + k * 2.6 + cote) * .5 + Math.Sin(haut * 17 - m.Phase * 3.3 + k * 4.1) * .32 + Math.Sin(haut * 31 + m.Phase * 5 + i) * .18 * bande);
                            float ecart = k * m.Largeur * (.055f + .05f * haut) + onde * m.Ampleur * (.05f + .17f * bande) * enveloppe;
                            float px = cx + t * (x0 * .56f + ecart * .87f * cote), py = cy + t * (.46f - haut * .94f + (haut < .06f ? 0 : ecart * .5f));
                            if (j == 0) trait.MoveTo(px, py); else trait.LineTo(px, py);
                        }
                        peinture.Color = SKColors.White.WithAlpha((byte)(255 * opacite * (.2f + .66f * centre * centre)));
                        peinture.StrokeWidth = ep * (1.1f + 1.5f * centre);
                        c.DrawPath(trait, peinture);
                    }
                }
            }
        }
    }

    /// <summary>Le V seul, réutilisable (affichage en jeu et fenêtre « Velox te parle »).</summary>
    internal sealed class VueV : Control
    {
        public readonly MouvementV Mouvement = new MouvementV();
        public double Visible = 1;
        /// <summary>(mesure) temps passé à dessiner.</summary>
        internal static readonly Stopwatch TempsDessin = new Stopwatch();
        internal static int Images;

        public VueV() { Width = StyleVoix.LargeurV; Height = StyleVoix.HauteurV; IsHitTestVisible = false; }
        public override void Render(DrawingContext ctx) { ctx.Custom(new Operation(this)); }

        private sealed class Operation : ICustomDrawOperation
        {
            private readonly VueV v; private readonly float opacite;
            public Operation(VueV v) { this.v = v; opacite = (float)v.Visible; Bounds = new Rect(v.Bounds.Size); }
            public Rect Bounds { get; }
            public bool HitTest(Point p) { return false; }
            public bool Equals(ICustomDrawOperation autre) { return false; }
            public void Dispose() { }
            public void Render(ImmediateDrawingContext contexte)
            {
                var f = contexte.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                if (f == null) return;
                using (var bail = f.Lease())
                {
                    TempsDessin.Start();
                    float t = (float)Math.Min(StyleVoix.TailleV, Math.Min(Bounds.Width * .6, Bounds.Height * .67));
                    try { DessinV.Dessiner(bail.SkCanvas, (float)Bounds.Width / 2, (float)Bounds.Height / 2, t, opacite, v.Mouvement); }
                    catch (Exception ex) { JournalDemarrage.Erreur("voix (dessin)", ex); }
                    TempsDessin.Stop(); Images++;
                }
            }
        }
    }

    /// <summary>La phrase entendue et la réponse, dont chaque mot s'allume quand Velox le dit.</summary>
    internal sealed class VueMots : Control
    {
        private struct Mot { public int De, Longueur; public double Lumiere; }
        private string entendu = "", reponse = "";
        private readonly List<Mot> mots = new List<Mot>();
        private FormattedText tEntendu, tReponse;
        private double visible = 1, largeurReponse;

        public VueMots() { IsHitTestVisible = false; }

        public string Reponse { get { return reponse; } }
        public double Visible { get { return visible; } set { if (Math.Abs(visible - value) < .004) return; visible = value; tEntendu = tReponse = null; InvalidateVisual(); } }

        public void Entendre(string t) { t = t == "" ? "" : "« " + t + " »"; if (t == entendu) return; entendu = t; tEntendu = null; InvalidateVisual(); }

        public void Repondre(string t)
        {
            reponse = t ?? ""; mots.Clear(); tReponse = null; largeurReponse = 0;
            for (int i = 0; i < reponse.Length;)
            {
                while (i < reponse.Length && reponse[i] == ' ') i++;
                int de = i;
                while (i < reponse.Length && reponse[i] != ' ') i++;
                if (i > de) mots.Add(new Mot { De = de, Longueur = i - de });
            }
            InvalidateVisual();
        }

        /// <summary>Allume les mots commencés à cette lettre.</summary>
        public void Avancer(double lettres, float dt)
        {
            bool change = false;
            for (int i = 0; i < mots.Count; i++)
            {
                var m = mots[i];
                if (m.Lumiere >= 1 || lettres < m.De) continue;
                m.Lumiere = Math.Min(1, m.Lumiere + dt / .16); mots[i] = m; change = true;
            }
            if (change) { tReponse = null; InvalidateVisual(); }
        }

        private static FormattedText Texte(string t, double taille, FontWeight gras, IBrush b, double largeur, int lignes)
        {
            return new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Habillage.Corps, FontStyle.Normal, gras), taille, b) { MaxTextWidth = largeur, MaxLineCount = lignes, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis };
        }

        /// <summary>Largeur la plus étroite qui garde le même nombre de lignes : jamais un mot seul sur la dernière.</summary>
        private double Equilibrer(double l)
        {
            Func<double, double> hauteur = x => Texte(reponse, StyleVoix.TailleReponse, FontWeight.SemiBold, Brushes.White, x, 4).Height;
            double h = hauteur(l), bas = l * .4, haut = l;
            for (int i = 0; i < 6; i++) { double x = (bas + haut) / 2; if (hauteur(x) > h + 1) bas = x; else haut = x; }
            return Math.Ceiling(haut) + 1;
        }

        private IBrush Encre(Color c, double opacite) { return new Avalonia.Media.Immutable.ImmutableSolidColorBrush(c, opacite * visible); }

        public override void Render(DrawingContext ctx)
        {
            if (visible < .004 || (entendu == "" && reponse == "")) return;
            const double marge = 38;
            double l = Bounds.Width - 2 * marge, y = 20;
            if (entendu != "" && tEntendu == null) tEntendu = Texte(entendu, StyleVoix.TailleEntendu, FontWeight.Medium, Encre(StyleVoix.Entendu, 1), l, 1);
            if (reponse != "" && tReponse == null)
            {
                if (largeurReponse == 0) largeurReponse = Equilibrer(l);
                tReponse = Texte(reponse, StyleVoix.TailleReponse, FontWeight.SemiBold, Encre(StyleVoix.Reponse, 1), largeurReponse, 4);
                foreach (var m in mots) if (m.Lumiere < 1) tReponse.SetForegroundBrush(Encre(StyleVoix.Reponse, StyleVoix.MotEteint + (1 - StyleVoix.MotEteint) * m.Lumiere), m.De, m.Longueur);
            }
            double he = entendu != "" ? tEntendu.Height + 6 : 0, hr = reponse != "" ? tReponse.Height : 0;
            double large = Math.Max(entendu != "" ? tEntendu.WidthIncludingTrailingWhitespace : 0, reponse != "" ? tReponse.WidthIncludingTrailingWhitespace : 0);
            ctx.Custom(new Ombre(new Rect(Bounds.Width / 2 - large / 2 - marge, 0, large + 2 * marge, he + hr + 2 * y), StyleVoix.OpaciteFond * visible));
            if (entendu != "") ctx.DrawText(tEntendu, new Point(marge, y));
            if (reponse != "") ctx.DrawText(tReponse, new Point((Bounds.Width - largeurReponse) / 2, y + he));
        }

        /// <summary>Ombre fondue derrière les mots : lisible sur la neige comme de nuit, sans faire un cadre.</summary>
        private sealed class Ombre : ICustomDrawOperation
        {
            private readonly Rect r; private readonly double opacite;
            public Ombre(Rect r, double opacite) { this.r = r; this.opacite = opacite; Bounds = r.Inflate(4); }
            public Rect Bounds { get; }
            public bool HitTest(Point p) { return false; }
            public bool Equals(ICustomDrawOperation autre) { return false; }
            public void Dispose() { }
            public void Render(ImmediateDrawingContext contexte)
            {
                var f = contexte.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                if (f == null) return;
                const float flou = 9;
                var c = StyleVoix.Fond;
                using (var bail = f.Lease())
                using (var masque = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, flou))
                using (var p = new SKPaint { IsAntialias = true, MaskFilter = masque, Color = new SKColor(c.R, c.G, c.B, (byte)(255 * opacite)) })
                    bail.SkCanvas.DrawRoundRect(SKRect.Create((float)r.X + 2 * flou, (float)r.Y + flou * 1.4f, (float)r.Width - 4 * flou, (float)r.Height - 2.8f * flou), 16, 16, p);
            }
        }
    }

    internal static class VoixEnJeu5
    {
        private static Window fenetre;
        private static AffichageVoix vue;

        /// <summary>État de la voix (fil de l'interface) : ouvre l'affichage au premier mot, il se referme tout seul.</summary>
        public static void Suivre(SonVoix son, EtatVoix e, string phrase, ReponseVoix r)
        {
            try
            {
                bool utile = e == EtatVoix.Ecoute || e == EtatVoix.Reflechit || r != null;
                if (vue == null && !utile) return;
                if (vue == null) Creer();
                vue.Changer(son, e, phrase, r);
                if (utile && !fenetre.IsVisible) Montrer();
            }
            catch (Exception ex) { JournalDemarrage.Erreur("voix (affichage en jeu)", ex); }
        }

        public static void Fermer() { var f = fenetre; fenetre = null; vue = null; if (f != null) try { f.Close(); } catch { } }

        /// <summary>(captures) l'affichage à trois moments, avec un son d'exemple ; rien n'est écouté ni dit.</summary>
        internal static void Capturer(string dossier, Action<Window, string> garder)
        {
            var son = new float[2 * 22050 * 3]; var alea = new Random(6);
            for (int i = 0; i < son.Length / 2; i++) { double t = i / 22050.0; son[2 * i] = son[2 * i + 1] = (float)((Math.Sin(t * 1150) + .7 * Math.Sin(t * 3900) + .5 * Math.Sin(t * 9100) + .4 * (alea.NextDouble() - .5)) * (.25 + .2 * Math.Sin(t * 19))); }
            var n = SpectreVoix.Phrase(son, 22050);
            var rep = new ReponseVoix { Texte = Langue.F("Trouvé : Pas boostés était coupé. Je l'ai rallumé, force {0}.", Langue.T("Fort")), Repare = true };
            var a = new AffichageVoix(); var s = new SonVoix(); long h = 1000;
            var w = new Window { Width = StyleVoix.Largeur, Height = StyleVoix.Hauteur, SystemDecorations = SystemDecorations.None, Background = new SolidColorBrush(Color.FromRgb(58, 66, 84)), Content = a };
            w.Show();
            Action<int> avancer = images => { for (int i = 0; i < images; i++) { h += 16; a.Avancer(.016f, h); } Dispatcher.UIThread.RunJobs(); };
            s.Parole(n, -1, -1, h); a.Changer(s, EtatVoix.Ecoute, "", null); a.Changer(s, EtatVoix.Ecoute, Langue.T("j'entends mal les pas"), null); avancer(40); garder(w, "voix-1-ecoute.png");
            s.Vider(); a.Changer(s, EtatVoix.Reflechit, Langue.T("j'entends mal les pas"), null); avancer(30); garder(w, "voix-2-cherche.png");
            a.Changer(s, EtatVoix.Parle, Langue.T("j'entends mal les pas"), rep); s.Parole(n, 0, rep.Texte.Length, h); avancer(90); garder(w, "voix-3-repond.png");
            a.Changer(s, EtatVoix.Pret, "", null);
            w.Close();
        }

        // une seule fenêtre, cachée entre deux échanges : la recréer ferait sauter la première image
        private static void Creer()
        {
            var v = new AffichageVoix();
            var w = new Window
            {
                Width = StyleVoix.Largeur, Height = StyleVoix.Hauteur, SystemDecorations = SystemDecorations.None, Topmost = true, CanResize = false, ShowInTaskbar = false, ShowActivated = false,
                Background = Brushes.Transparent, TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent }, Title = "Velox voix", Content = v, Focusable = false,
            };
            v.Fini = () => { if (fenetre == w) w.Hide(); };
            w.Closed += (s, e) => { if (fenetre == w) { fenetre = null; vue = null; } };
            fenetre = w; vue = v;
        }

        private static void Montrer()
        {
            fenetre.Show();
            Overlay5.PoserSurLeJeu(fenetre);
            var ecran = fenetre.Screens.Primary;
            if (ecran == null) return;
            var z = ecran.Bounds;
            fenetre.Position = new PixelPoint(z.X + (z.Width - (int)(StyleVoix.Largeur * ecran.Scaling)) / 2, z.Y + (int)(z.Height * StyleVoix.DuHaut));
        }
    }

    /// <summary>Le contenu de la fenêtre : enchaîne écoute, recherche, réponse et sortie, image par image.</summary>
    internal sealed class AffichageVoix : StackPanel
    {
        private readonly VueV v = new VueV { HorizontalAlignment = HorizontalAlignment.Center };
        private readonly VueMots mots = new VueMots { Height = StyleVoix.Hauteur - StyleVoix.HauteurV, Width = StyleVoix.Largeur };
        private SonVoix son;
        private EtatVoix etat = EtatVoix.Pret;
        private bool demande, dite;
        private double present, finDans = double.MaxValue, cascade;
        private long derniere;
        private TimeSpan precedente = TimeSpan.MinValue;
        /// <summary>Appelé quand tout est effacé.</summary>
        public Action Fini;

        public AffichageVoix()
        {
            IsHitTestVisible = false; Children.Add(v); Children.Add(mots);
            v.Visible = 0; mots.Visible = 0;
        }

        public void Changer(SonVoix s, EtatVoix e, string phrase, ReponseVoix r)
        {
            // une phrase comprise en avance arrive parfois après que la touche a été lâchée
            if (e == EtatVoix.Ecoute && phrase != "" && etat != EtatVoix.Ecoute) return;
            son = s;
            if (e == EtatVoix.Ecoute && phrase == "") { mots.Entendre(""); mots.Repondre(""); }
            if (phrase != "" || r != null) mots.Entendre(phrase);
            if (e == EtatVoix.Reflechit && r == null) mots.Repondre("");
            if (r != null)
            {
                mots.Repondre(r.Texte); dite = false; cascade = 0;
                if (r.Repare || r.Echec) { v.Mouvement.CouleurTeinte = r.Echec ? StyleVoix.Echec : StyleVoix.Repare; v.Mouvement.Teinte = r.Echec ? .7f : 1.15f; }
            }
            // la réponse reste le temps d'être lue si elle n'a pas été dite, sinon un court instant
            if (e == EtatVoix.Pret || e == EtatVoix.Coupe) finDans = mots.Reponse == "" ? 0 : dite ? StyleVoix.Reste : StyleVoix.Lecture(mots.Reponse);
            else finDans = double.MaxValue;
            etat = v.Mouvement.Etat = e;
            Lancer();
        }

        private void Lancer()
        {
            if (demande) return;
            var h = TopLevel.GetTopLevel(this);
            if (h == null) { Dispatcher.UIThread.Post(() => { if (!demande && TopLevel.GetTopLevel(this) != null) Lancer(); }, DispatcherPriority.Background); return; }
            demande = true; derniere = 0; precedente = TimeSpan.MinValue;
            h.RequestAnimationFrame(Image);
        }

        private void Image(TimeSpan t)
        {
            var h = TopLevel.GetTopLevel(this);
            if (h == null) { demande = false; return; }
            // l'écran peut aller à 144 ou 240 Hz : au-delà de 60 images par seconde, le jeu a mieux à faire
            if (precedente != TimeSpan.MinValue && (t - precedente).TotalSeconds < .8 / StyleVoix.ImagesMax) { h.RequestAnimationFrame(Image); return; }
            precedente = t;
            long maintenant = Environment.TickCount64;
            double dt = derniere == 0 ? 1.0 / StyleVoix.ImagesMax : Math.Min(.1, (maintenant - derniere) / 1000.0);
            derniere = maintenant;
            if (Avancer((float)dt, maintenant)) h.RequestAnimationFrame(Image);
            else { demande = false; if (Fini != null) Fini(); }
        }

        /// <summary>Une image de plus. Faux : tout est effacé, il n'y a plus rien à dessiner.</summary>
        internal bool Avancer(float dt, long maintenant)
        {
            double lettres = v.Mouvement.Avancer(son, dt, maintenant);
            if (lettres >= 0) { dite = true; mots.Avancer(lettres, dt); }
            else if (finDans < double.MaxValue) { cascade += dt * 90; mots.Avancer(dite ? double.MaxValue : cascade, dt); }   // réponse écrite seulement : les mots s'allument à la suite
            finDans -= finDans < double.MaxValue ? dt : 0;
            bool sort = finDans <= 0;
            present = Math.Max(0, Math.Min(1, present + (sort ? -dt / StyleVoix.Sortie : dt / StyleVoix.Entree)));
            double doux = present * present * (3 - 2 * present);
            v.Visible = doux; mots.Visible = doux;
            if (sort) v.Mouvement.Largeur *= 1 - .08f * Math.Min(1, dt * 60);   // il se referme
            v.InvalidateVisual();
            if (sort && present <= 0) { mots.Entendre(""); mots.Repondre(""); v.Mouvement.Ouvert = 0; v.Mouvement.Teinte = 0; return false; }
            return true;
        }
    }
}
