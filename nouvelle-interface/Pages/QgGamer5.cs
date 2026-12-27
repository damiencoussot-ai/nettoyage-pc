// Velox 5 - « QG GAMER » (profil Gamer, accueil HUD) : le PC est-il prêt pour jouer (score et liste de points),
// le niveau et l'XP gagnés en entretenant le PC, les succès débloqués, et le mode jeu en un clic.
// Tout est lu sur le PC (rien n'est envoyé) ; le mode jeu passe par le moteur comme d'habitude, avec sa question.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed class QgGamer5 : Cadre5
    {
        /// <summary>(captures) progression d'exemple : les fichiers de l'application ne sont pas lus.</summary>
        public static ProgressionJeu Exemple;

        private readonly FenetrePrincipale F;
        private readonly TextBlock tScore, tNiveau, tTitreNiveau, tXp, tSucces;
        private readonly StackPanel checklist = new StackPanel { Spacing = 5 };
        private readonly Border remplissage;
        private readonly Grid barreXp;
        private readonly WrapPanel badges = new WrapPanel { Orientation = Orientation.Horizontal };
        private readonly BoutonNoyau bModeJeu;
        private readonly Embleme embleme = new Embleme { Width = 46, Height = 52, VerticalAlignment = VerticalAlignment.Center };
        private readonly ContentControl zoneDefis = new ContentControl();
        private readonly JaugePret jauge = new JaugePret { Width = 104, Height = 104, VerticalAlignment = VerticalAlignment.Top };
        private bool premiereListe = true;
        private double avancement;
        private double memoire = -1, temperature = -1, gpu = -1; private int indice = -1;
        private int moisPilote = -1;   // âge du pilote de la carte graphique (mois), -1 = inconnu
        private static int moisPiloteCache = -2; private static DateTime piloteLu = DateTime.MinValue;

        public QgGamer5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Coupe = 18; UnCoin = false;
            Background = Habillage.Pinceau(P.Carte, P.Sombre ? 230 : 255);
            BorderBrush = Habillage.Pinceau(P.Accent, 80); BorderThickness = new Thickness(1);
            TraitHaut = P.Accent;
            Padding = new Thickness(18, 14, 18, 16);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,1.15*,24,Auto") };

            // ---- prêt pour jouer
            var a = new StackPanel { Spacing = 6 };
            a.Children.Add(Etiquette("PRÊT POUR JOUER"));
            tScore = new TextBlock { Text = "…", FontFamily = Habillage.Affichage, FontSize = 38, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Accent), Margin = new Thickness(0, -4, 0, 0) };
            // jauge circulaire à gauche, liste des points à droite
            var ligneScore = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            ligneScore.Children.Add(jauge);
            checklist.Margin = new Thickness(14, 4, 0, 0); checklist.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(checklist, 1); ligneScore.Children.Add(checklist);
            a.Children.Add(ligneScore);
            g.Children.Add(a);

            // ---- niveau, XP et succès
            var b = new StackPanel { Spacing = 6 };
            b.Children.Add(Etiquette("NIVEAU DU TECHNICIEN"));
            var ligneNiveau = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            tNiveau = new TextBlock { Text = "NIV. 1", FontFamily = Habillage.Affichage, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Texte), VerticalAlignment = VerticalAlignment.Bottom };
            tTitreNiveau = new TextBlock { Text = "", FontFamily = Habillage.Console, FontSize = 12, LetterSpacing = 1, Foreground = Habillage.Pinceau(P.Accent2), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) };
            ligneNiveau.Children.Add(embleme); ligneNiveau.Children.Add(tNiveau); ligneNiveau.Children.Add(tTitreNiveau);
            b.Children.Add(ligneNiveau);
            // barre d'XP à coins coupés, remplie d'un dégradé magenta → violet
            barreXp = new Grid { Height = 12 };
            barreXp.Children.Add(new Border { Background = Habillage.Pinceau(P.Accent, 26), BorderBrush = Habillage.Pinceau(P.Accent, 70), BorderThickness = new Thickness(1) });
            remplissage = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Margin = new Thickness(2),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(P.Accent, 0), new GradientStop(P.Accent2, 1) },
                },
            };
            if (P.Sombre) remplissage.BoxShadow = BoxShadows.Parse("0 0 10 0 " + Habillage.Alpha(P.Accent, 150).ToString());
            barreXp.Children.Add(remplissage);
            // reflet qui parcourt la barre d'XP (30 images par seconde, arrêté quand la fenêtre est en arrière-plan)
            barreXp.ClipToBounds = true;
            var reflet = new Border { Width = 70, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = new TranslateTransform(-80, 0), IsHitTestVisible = false,
                Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(0, 255, 255, 255), 0), new GradientStop(Color.FromArgb(110, 255, 255, 255), 0.5), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) } } };
            barreXp.Children.Add(reflet);
            long derniereImage = -1000;
            Action<long> pasReflet = ms =>
            {
                if (ms - derniereImage < 33) return; derniereImage = ms;
                double cycle = (ms % 2800) / 2800.0, larg = Math.Max(1, remplissage.Width);
                ((TranslateTransform)reflet.RenderTransform).X = cycle < 0.6 ? -80 + (larg + 80) * (cycle / 0.6) : -80;
            };
            barreXp.AttachedToVisualTree += (o, e) => Horloge.Ambiance(pasReflet);
            barreXp.DetachedFromVisualTree += (o, e) => Horloge.RetirerAmbiance(pasReflet);
            barreXp.SizeChanged += (o, e) => PlacerXp();
            b.Children.Add(barreXp);
            tXp = new TextBlock { Text = "", FontFamily = Habillage.Console, FontSize = 11, Foreground = Habillage.Pinceau(P.Discret) };
            b.Children.Add(tXp);
            var ligneSucces = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 4, 0, 0) };
            var gaucheSucces = new StackPanel { Spacing = 4 };
            tSucces = new TextBlock { Text = "", FontFamily = Habillage.Console, FontSize = 11, LetterSpacing = 1, Foreground = Habillage.Pinceau(P.Accent, 210) };
            gaucheSucces.Children.Add(tSucces); gaucheSucces.Children.Add(badges);
            ligneSucces.Children.Add(gaucheSucces);
            var voir = new BoutonNoyau("Succès", false, 0, 30) { TaillePolice = 12, Capitales = true, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 0) };
            voir.Clic += () => Succes5.Ouvrir(F);
            var carte = new BoutonNoyau("Carte", false, 0, 30) { TaillePolice = 12, Capitales = true, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 0) };
            ToolTip.SetTip(carte, Langue.T("Ta carte de joueur à partager (image)"));
            carte.Clic += () => Progression5.OuvrirCarte(F);
            var boutonsSucces = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Children = { voir, carte } };
            Grid.SetColumn(boutonsSucces, 1); ligneSucces.Children.Add(boutonsSucces);
            b.Children.Add(ligneSucces);
            b.Children.Add(CartePas());
            Grid.SetColumn(b, 2); g.Children.Add(b);

            // ---- actions
            var c = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center, MinWidth = 200 };
            bool actif = ModeJeuActif();
            bModeJeu = new BoutonNoyau(actif ? "Terminer le mode jeu" : "Lancer le mode jeu", !actif, 0, 50) { TaillePolice = 15, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            bModeJeu.Clic += () => Gamer5.Boost(F, MajBouton);
            c.Children.Add(bModeJeu);
            // BOOST automatique (Premium) : le gardien lance le mode jeu dès qu'un jeu s'ouvre et l'arrête à sa fermeture
            Func<string> texteAuto = () => !Licence.Premium ? "Boost auto (Premium)" : BoostAuto5.Disponible(ReglagesGardien.Lire()) ? "Boost auto : oui" : "Boost auto : non";
            var bBoostAuto = new BoutonNoyau(texteAuto(), false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(bBoostAuto, Langue.T("Premium : le BOOST se lance tout seul quelques secondes après l'ouverture d'un jeu et s'arrête quand tu le fermes, même Velox fermé (par le gardien)."));
            bBoostAuto.Clic += () =>
            {
                if (!Licence.Premium) { F.Afficher("Premium", true); return; }
                bool v = !BoostAuto5.Disponible(ReglagesGardien.Lire());
                OutilsPremium2.Regler(x => x.ModeJeuAuto = v);
                // le gardien fait le travail : allumé s'il ne l'était pas
                if (v && !ReglagesGardien.Lire().Actif) { string err = Gardien.Activer(); if (err != "") F.Statut(Langue.T("Gardien : ") + Langue.T(err), true); }
                bBoostAuto.Changer(texteAuto());
                Recalculer();
            };
            c.Children.Add(bBoostAuto);
            var fps = new BoutonNoyau("Preuve en FPS", false, 0, 40) { TaillePolice = 13, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            fps.Clic += () => F.OuvrirOutil("fps");
            c.Children.Add(fps);
            var diag = new BoutonNoyau("Diagnostic sur 100", false, 0, 40) { TaillePolice = 13, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(diag, Langue.T("Windows, disque, pilotes, réseau, son et chaleur : une note sur 100 pour jouer, et un bouton pour chaque correction."));
            diag.Clic += () => DiagnosticJeu5.Ouvrir(F);
            c.Children.Add(diag);
            var jeux = new BoutonNoyau("Réglages des jeux", false, 0, 40) { TaillePolice = 13, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            jeux.Clic += () => F.OuvrirOutil("reglagesjeux");
            c.Children.Add(jeux);
            // réglages rapides : sons (coupés par défaut) et overlay en jeu
            var options = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2 };
            var bSons = new BoutonNoyau(Sons5.Actifs ? "Sons : oui" : "Sons : non", false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(bSons, Langue.T("Petits sons au BOOST et quand un succès se débloque."));
            bSons.Clic += () =>
            {
                Sons5.Actifs = !Sons5.Actifs; bool v = Sons5.Actifs;
                F.EnregistrerReglage(r => r.SonsGamer = v);
                bSons.Changer(v ? "Sons : oui" : "Sons : non");
                if (v) Sons5.Succes();
            };
            var bOverlay = new BoutonNoyau("Overlay", false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(bOverlay, Langue.T("Processeur, carte graphique et mémoire par-dessus tes jeux. Ctrl+Alt+O pour l'afficher ou le cacher, même en jeu. Ctrl+Alt+M pour le glisser où tu veux à la souris. Clic droit : changer de coin de l'écran."));
            bOverlay.Clic += () => Overlay5.Basculer(F, false);
            bOverlay.PointerPressed += (o, e) => { if (e.GetCurrentPoint(bOverlay).Properties.IsRightButtonPressed) { e.Handled = true; Overlay5.ChangerCoin(F); } };
            options.Children.Add(bSons); options.Children.Add(bOverlay);
            c.Children.Add(options);
            // FPS en direct dans l'overlay (Premium) : une autorisation de Windows, s'arrête à la fermeture de Velox
            var options2 = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
            var bFps = new BoutonNoyau(Fps.DirectActif ? "FPS : oui" : "FPS en direct", false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 6, 0) };
            ToolTip.SetTip(bFps, Langue.T("Premium : le nombre d'images par seconde de ton jeu, en direct dans l'overlay. Windows demande une autorisation au démarrage."));
            bFps.Clic += () => Overlay5.BasculerFps(F, actif => bFps.Changer(actif ? "FPS : oui" : "FPS en direct"));
            options2.Children.Add(bFps);
            var bDiscord = new BoutonNoyau("Discord", false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(bDiscord, Langue.T("Copie ton code de joueur et ouvre le Discord de Velox : tape /score dans #tes-captures et colle-le pour afficher ton rang."));
            bDiscord.Clic += () => Progression5.PartagerDiscord(F);
            options2.Children.Add(bDiscord);
            c.Children.Add(options2);
            // Boîte noire : rapport de la dernière partie (saccades et leurs causes)
            var bBoite = new BoutonNoyau("Boîte noire", false, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 3, 0) };
            ToolTip.SetTip(bBoite, Langue.T("Premium : pendant les FPS en direct, Velox enregistre ta partie et t'explique chaque saccade. Ici, le rapport de tes dernières parties."));
            bBoite.Clic += () => BoiteNoire5.Ouvrir(F);
            var bAuto = new BoutonNoyau("Autopilote", Autopilote5.Actif, 0, 32) { TaillePolice = 11.5, Capitales = true, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(3, 6, 0, 0) };
            ToolTip.SetTip(bAuto, Langue.T("Premium : Velox essaie des réglages sur tes vraies parties et garde seulement ceux qui marchent sur ton PC, preuve à l'appui."));
            bAuto.Clic += () => Autopilote5.Ouvrir(F);
            var rangee3 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
            rangee3.Children.Add(bBoite);
            Grid.SetColumn(bAuto, 1); rangee3.Children.Add(bAuto);
            c.Children.Add(rangee3);
            Grid.SetColumn(c, 4); g.Children.Add(c);

            Child = new StackPanel { Children = { g, zoneDefis } };
            Survol.Lumineux(this, P.Accent, 80, 220);
            Recalculer();
            LirePas();
            ChargerProgression();
        }

        // ---- « Pas boostés » : allumé ou non, force et style, sans quitter l'accueil
        private TextBlock tPas, tPasDetail; private Border pointPas, cadreOndePas; private Onde5 ondePas; private bool lecturePas;

        private Control CartePas()
        {
            var P = Habillage.P;
            pointPas = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            tPas = new TextBlock { Text = "…", FontFamily = Habillage.Corps, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextTrimming = TextTrimming.CharacterEllipsis };
            tPasDetail = new TextBlock { Text = "", FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(P.Discret), TextTrimming = TextTrimming.CharacterEllipsis };
            var textes = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { tPas, tPasDetail } };
            var regler = new BoutonNoyau("Régler", false, 0, 30) { TaillePolice = 12, Capitales = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            ToolTip.SetTip(regler, Langue.T("Ouvrir le Studio son"));
            regler.Clic += () => F.Afficher("Audio", true);
            // le relief du son en petit, seulement quand Pas boostés tourne (rien n'est lu sinon)
            ondePas = new Onde5(true) { Source = OndeSon.Spectre };
            cadreOndePas = new Border { Height = 64, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = ondePas, Margin = new Thickness(0, 9, 0, 0), IsVisible = false };
            long derniereOnde = -1000;
            Action<long> imageOnde = ms => { if (ms - derniereOnde < 33) return; derniereOnde = ms; ondePas.Image(ms); };
            cadreOndePas.AttachedToVisualTree += (o, e) => Horloge.Ambiance(imageOnde);
            cadreOndePas.DetachedFromVisualTree += (o, e) => Horloge.RetirerAmbiance(imageOnde);
            if (Exemple != null) ondePas.Exemple();
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto") };
            Grid.SetColumn(textes, 1); Grid.SetColumn(regler, 2); Grid.SetRow(cadreOndePas, 1); Grid.SetColumnSpan(cadreOndePas, 3);
            g.Children.Add(cadreOndePas); g.Children.Add(pointPas); g.Children.Add(textes); g.Children.Add(regler);
            return new Border { Child = g, Padding = new Thickness(12, 9), Margin = new Thickness(0, 8, 0, 0), CornerRadius = new CornerRadius(Habillage.Arrondi ? 12 : 3), Background = Habillage.Pinceau(P.Accent, P.Sombre ? 16 : 10), BorderBrush = Habillage.Pinceau(P.Accent, 60), BorderThickness = new Thickness(1) };
        }

        /// <summary>État de « Pas boostés » en deux lignes, et s'il est allumé sans erreur. En attente d'un jeu, le réglage
        /// général est montré ; en jeu, celui de ce jeu.</summary>
        internal static Tuple<string, string, bool> TextePas(bool premium, ReglagesMoteurSon m, MoteurSon.EtatMoteur et)
        {
            m = m ?? new ReglagesMoteurSon(); et = et ?? new MoteurSon.EtatMoteur();
            if (!premium) return Tuple.Create(Langue.T("Pas boostés"), Langue.T("Inclus dans Premium"), false);
            if (!m.Actif) return Tuple.Create(Langue.T("Pas boostés : coupé"), Langue.T("Allume-le dans le Studio son."), false);
            int force, arme, style; bool mesPas; m.Effectifs(et.Marche ? et.JeuCle : "", out force, out arme, out style, out mesPas);
            string titre = Langue.T("Pas boostés : actif") + " · " + AudioJeu5.NomForce(force) + " · " + Langue.T(style == CompresseurPas.StylePuissant ? "Puissant" : "Net");
            if (et.Erreur != "") return Tuple.Create(titre, Langue.T(et.Erreur), false);
            if (!et.Marche) return Tuple.Create(titre, Langue.T("Démarrage du moteur…"), false);
            string jeu = AudioJeu5.NomJeuCle(et.JeuCle);
            return Tuple.Create(titre, et.Jeu ? (jeu != "" ? Langue.F("{0} détecté", jeu) : Langue.T("Son traité en direct")) : Langue.T("Prêt : il attend ton jeu"), true);
        }

        /// <summary>Relit l'état (fichiers et mémoire partagée) hors du fil de l'interface.</summary>
        private void LirePas()
        {
            if (Exemple != null) { var x = AudioJeu5.Exemple; MontrerPas(TextePas(true, x != null ? x.Moteur : null, x != null ? x.MoteurEtat : null)); return; }
            if (lecturePas) return;
            lecturePas = true;
            Task.Run(() => { var m = MoteurSon.Lire(); return TextePas(Licence.Premium, m, m.Actif ? MoteurSon.LireEtat() : null); })
                .ContinueWith(t => Dispatcher.UIThread.Post(() => { lecturePas = false; if (!t.IsFaulted) MontrerPas(t.Result); }));
        }

        private void MontrerPas(Tuple<string, string, bool> e)
        {
            cadreOndePas.IsVisible = e.Item3;
            if (tPas.Text == e.Item1 && tPasDetail.Text == e.Item2) return;
            tPas.Text = e.Item1; tPasDetail.Text = e.Item2; ToolTip.SetTip(tPas, e.Item1); ToolTip.SetTip(tPasDetail, e.Item2);
            pointPas.Background = Habillage.Pinceau(e.Item3 ? Habillage.P.Vert : Habillage.P.Discret);
        }

        private static TextBlock Etiquette(string texte)
        {
            return new TextBlock { Text = "▸ " + Langue.T(texte), FontFamily = Habillage.Console, FontSize = 10.5, LetterSpacing = 1.5, Foreground = Habillage.Pinceau(Habillage.P.Accent, 200) };
        }

        private static bool ModeJeuActif()
        {
            try { return File.Exists(Chemins.Fichier("modejeu.json")); } catch { return false; }
        }

        private void MajBouton()
        {
            bool actif = ModeJeuActif();
            bModeJeu.Changer(actif ? "Terminer le mode jeu" : "Lancer le mode jeu");
            Recalculer();
        }

        /// <summary>Bilan reçu par l'accueil (indice, mémoire, température).</summary>
        public void MajBilan(Bilan b)
        {
            if (b == null) return;
            indice = b.Score;
            if (Exemple != null) gpu = 63;
            if (b.Memoire >= 0) memoire = b.Memoire;
            if (b.Temperature > 0) temperature = b.Temperature;
            Recalculer();
        }

        /// <summary>Mesures en direct (toutes les deux secondes) : seuls les seuils franchis changent l'affichage.</summary>
        public void MajMesures(Mesures m)
        {
            if (m == null) return;
            LirePas();
            bool avant = Etat(memoire, 70) , avantT = Etat(temperature, 80), avantG = Etat(gpu, 85);
            double g = Exemple != null ? 63 : TemperatureGpu.Lire();
            bool nouveauGpu = (g > 0) != (gpu > 0);
            if (g > 0) gpu = g;
            if (m.Memoire >= 0) memoire = m.Memoire;
            if (m.Temperature > 0) temperature = m.Temperature;
            if (nouveauGpu || avant != Etat(memoire, 70) || avantT != Etat(temperature, 80) || avantG != Etat(gpu, 85)) Recalculer();
        }

        private static bool Etat(double v, double seuil) { return v >= 0 && v < seuil; }

        private void Recalculer()
        {
            var P = Habillage.P;
            bool auto = false;
            try { auto = BoostAuto5.Disponible(ReglagesGardien.Lire()); } catch { }
            // (point, réussi ?, connu ?)
            var points = new List<Tuple<string, bool, bool>>
            {
                Tuple.Create(Langue.T("Mode jeu lancé"), ModeJeuActif(), true),
                Tuple.Create(Licence.Premium ? Langue.T("Mode jeu automatique (gardien)") : Langue.T("Mode jeu automatique (Premium)"), auto, true),
                Tuple.Create(memoire >= 0 ? Langue.F("Mémoire vive : {0} % utilisée", Math.Round(memoire)) : Langue.T("Mémoire vive"), memoire >= 0 && memoire < 70, memoire >= 0),
                Tuple.Create(temperature > 0 ? Langue.F("Processeur : {0} °C", Math.Round(temperature)) : Langue.T("Température : non lue"), temperature > 0 && temperature < 80, temperature > 0),
                Tuple.Create(gpu > 0 ? Langue.F("Carte graphique : {0} °C", Math.Round(gpu)) : Langue.T("Carte graphique : non lue"), gpu > 0 && gpu < 85, gpu > 0),
                Tuple.Create(indice >= 0 ? Langue.F("Indice du PC : {0} / 100", indice) : Langue.T("Indice du PC : analyse…"), indice >= 80, indice >= 0),
                Tuple.Create(moisPilote < 0 ? Langue.T("Pilote graphique") : moisPilote < 1 ? Langue.T("Pilote graphique : récent") : Langue.F("Pilote graphique : {0} mois", moisPilote), moisPilote >= 0 && moisPilote < 4, moisPilote >= 0),
            };
            var connus = points.Where(x => x.Item3).ToList();
            int score = connus.Count == 0 ? 0 : (int)Math.Round(100.0 * connus.Count(x => x.Item2) / connus.Count);
            tScore.Text = score + " %";
            jauge.Montrer(score, score >= 80 ? P.Vert : score >= 50 ? P.Accent : P.Orange);
            checklist.Children.Clear();
            foreach (var p in points)
            {
                // grille (et non pile horizontale) : le texte est coupé avec « … » au lieu de déborder sur la colonne voisine
                var l = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*") };
                Color coul = !p.Item3 ? P.Discret : p.Item2 ? P.Vert : P.Orange;
                l.Children.Add(new TextBlock { Text = !p.Item3 ? "·" : p.Item2 ? "✔" : "✖", FontSize = 12.5, Foreground = Habillage.Pinceau(coul), VerticalAlignment = VerticalAlignment.Center });
                var tp = new TextBlock { Text = p.Item1, FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(p.Item3 ? P.Texte : P.Discret), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                ToolTip.SetTip(tp, p.Item1);
                Grid.SetColumn(tp, 1); l.Children.Add(tp);
                if (p.Item1.StartsWith(Langue.T("Pilote graphique")))
                {
                    // clic : page « Windows et pilotes » (outil officiel du fabricant pour mettre le pilote à jour)
                    l.Background = Brushes.Transparent; l.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                    ToolTip.SetTip(tp, Langue.T("Un pilote récent donne souvent plus d'images par seconde. Clique pour le mettre à jour avec l'outil officiel du fabricant."));
                    l.PointerReleased += (o, e) => { F.SousPage("MisesAJour", "Pilotes"); F.Afficher("MisesAJour", true); };
                }
                checklist.Children.Add(l);
            }
            if (premiereListe && !F.Source.Immediat) { premiereListe = false; Habillage.Cascade(checklist.Children.OfType<Control>(), 70, 280); }
        }

        /// <summary>Âge du pilote de la carte graphique (lu au plus une fois par heure) : plus de 4 mois = à mettre à jour.</summary>
        private void ChargerPilote()
        {
            if (Exemple != null) { moisPilote = 1; return; }
            if (moisPiloteCache > -2 && (DateTime.Now - piloteLu).TotalHours < 1) { moisPilote = moisPiloteCache; return; }
            Task.Run(() =>
            {
                try
                {
                    var g = InfosPc.CartesGraphiques().FirstOrDefault(x => x.DatePilote.HasValue);
                    return g == null ? -1 : (int)Math.Floor((DateTime.Now - g.DatePilote.Value).TotalDays / 30.4);
                }
                catch { return -1; }
            }).ContinueWith(t => Dispatcher.UIThread.Post(() => { moisPiloteCache = moisPilote = t.Result; piloteLu = DateTime.Now; Recalculer(); }));
        }

        private void ChargerProgression()
        {
            ChargerPilote();
            if (Exemple != null) { Afficher(Exemple); return; }
            Task.Run(() => Succes.Calculer()).ContinueWith(t => { if (!t.IsFaulted) Dispatcher.UIThread.Post(() => Afficher(t.Result)); });
        }

        private void Afficher(ProgressionJeu p)
        {
            var P = Habillage.P;
            tNiveau.Text = Langue.T("NIV.") + " " + p.Niveau;
            tTitreNiveau.Text = Langue.T(p.Titre).ToUpper(Langue.Culture) + (p.Rang.NiveauSuivant > 0 ? "  ·  " + Langue.F("{0} au niveau {1}", Langue.T(RangsJeu.Rangs[p.Rang.Palier + 1]).ToUpper(Langue.Culture), p.Rang.NiveauSuivant) : "");
            tTitreNiveau.Foreground = new SolidColorBrush(Progression5.CouleursRang(p.Rang.Palier)[0]);
            embleme.Palier = p.Rang.Palier; embleme.Niveau = p.Niveau; embleme.InvalidateVisual();
            zoneDefis.Content = Progression5.Defis(p);
            tXp.Text = Langue.F("{0} / {1} XP · encore {2} XP pour le niveau {3}", p.Xp, p.XpSuivant, Math.Max(0, p.XpSuivant - p.Xp), p.Niveau + 1);
            int obtenus = p.Succes.Count(s => s.Obtenu);
            tSucces.Text = Langue.F("SUCCÈS {0} / {1}", obtenus, p.Succes.Count);
            badges.Children.Clear();
            foreach (var s in p.Succes)
            {
                var losange = new Border
                {
                    Width = 13, Height = 13, Margin = new Thickness(0, 0, 9, 4), RenderTransform = new RotateTransform(45),
                    Background = s.Obtenu ? Habillage.Pinceau(Progression5.CouleurRarete(s.Rarete)) : Habillage.Pinceau(P.Discret, 40),
                    BorderBrush = Habillage.Pinceau(s.Obtenu ? Colors.White : P.Discret, s.Obtenu ? 170 : 110), BorderThickness = new Thickness(1),
                };
                if (s.Obtenu && P.Sombre) losange.BoxShadow = BoxShadows.Parse("0 0 6 0 " + Habillage.Alpha(Progression5.CouleurRarete(s.Rarete), 170).ToString());
                ToolTip.SetTip(losange, Langue.T(s.Nom) + (s.Obtenu ? " ✔" : "") + "  ·  " + Langue.T(Progression5.NomRarete(s.Rarete)) + " · +" + s.Xp + " XP\n" + Langue.T(s.Condition));
                badges.Children.Add(losange);
            }
            // succès débloqués ou niveau supérieur depuis la dernière fois : annonce façon console
            try { Gamer5.AnnoncerNouveautes(F, p); } catch (Exception ex) { JournalDemarrage.Erreur("annonce des succès", ex); }
            // la barre se remplit en douceur
            double cible = p.Avancement, depart = avancement; long t0 = Horloge.Maintenant;
            Horloge.Lancer(t =>
            {
                double k = Math.Min(1, (t - t0) / 900.0);
                avancement = depart + (cible - depart) * Habillage.Douce(k);
                PlacerXp();
                return k < 1;
            });
        }

        private void PlacerXp()
        {
            double w = Math.Max(0, barreXp.Bounds.Width - 4);
            remplissage.Width = Math.Max(0, Math.Min(1, avancement)) * w;
        }
    }

    /// <summary>Fenêtre « Succès » : chaque succès, débloqué ou non, avec sa condition.</summary>
    internal static class Succes5
    {
        public static void Ouvrir(FenetrePrincipale f)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 12 };
            var tete = new TextBlock { Text = Langue.T("Calcul…"), FontFamily = Habillage.Console, FontSize = 12, Foreground = Habillage.Pinceau(P.Accent) };
            s.Children.Add(tete);
            s.Children.Add(new TextBlock { Text = Langue.T("Tu gagnes de l'XP en entretenant ton PC : 10 par nettoyage, 1 par 100 Mo libérés, 5 par BOOST ou partie en mode jeu automatique, 20 par semaine entretenue, 5 par jour de série, 30 par défi du jour (50 de bonus pour les trois), et l'XP de chaque succès selon sa rareté."), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            var grille = new UniformGrid { Columns = 3 };
            s.Children.Add(new ScrollViewer { Content = grille, MaxHeight = 470, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
            f.Ouvrir("Succès", s, 900);
            Action<ProgressionJeu> afficher = p =>
            {
                tete.Text = Langue.F("NIVEAU {0} · {1} · {2} XP", p.Niveau, Langue.T(p.Titre).ToUpper(Langue.Culture), p.Xp) + "   ·   " + Langue.F("SÉRIE {0} · {1} DÉFIS", p.Serie, p.DefisFaits) + "   ·   " + Langue.F("{0} / {1} succès débloqués", p.Succes.Count(x => x.Obtenu), p.Succes.Count);
                foreach (var x in p.Succes.OrderByDescending(y => y.Obtenu).ThenByDescending(y => y.Rarete))
                {
                    var rc = Progression5.CouleurRarete(x.Rarete);
                    var c = new StackPanel { Spacing = 4 };
                    c.Children.Add(new TextBlock { Text = (x.Obtenu ? "◆  " : "◇  ") + Langue.T(x.Nom), FontFamily = Habillage.Affichage, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(x.Obtenu ? P.Texte : P.Discret) });
                    c.Children.Add(new TextBlock { Text = Langue.T(x.Condition), FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
                    c.Children.Add(new TextBlock { Text = Langue.T(x.Obtenu ? "DÉBLOQUÉ" : "VERROUILLÉ") + "  ·  " + Langue.T(Progression5.NomRarete(x.Rarete)) + "  ·  +" + x.Xp + " XP", FontFamily = Habillage.Console, FontSize = 10.5, LetterSpacing = 1.5, Foreground = Habillage.Pinceau(x.Obtenu ? rc : P.Discret) });
                    grille.Children.Add(new Cadre5
                    {
                        Child = c, Coupe = 10, Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 10, 10),
                        Background = Habillage.Pinceau(x.Obtenu ? Habillage.Alpha(P.Accent, P.Sombre ? 20 : 14) : P.Carte),
                        BorderBrush = Habillage.Pinceau(x.Obtenu ? rc : P.Bordure, x.Obtenu ? 170 : 255), BorderThickness = new Thickness(1),
                        TraitHaut = x.Obtenu ? rc : (Color?)null,
                    });
                }
            };
            if (QgGamer5.Exemple != null) { afficher(QgGamer5.Exemple); return; }
            Task.Run(() => Succes.Calculer()).ContinueWith(t => { if (!t.IsFaulted) Dispatcher.UIThread.Post(() => afficher(t.Result)); });
        }
    }
}
