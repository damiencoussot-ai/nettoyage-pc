// Velox 5 - Planète vivante (gratuite) : ta vraie planète, en direct et cliquable dans la fenêtre, et l'interrupteur
// qui la met en fond d'écran (derrière les icônes, à chaque ouverture de session). Lecture seule : la planète ne
// modifie rien d'elle-même ; fermer un programme demande deux clics, nettoyer passe par la page Nettoyer.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NettoyagePC.Nouveau.Planete;

namespace NettoyagePC.Nouveau
{
    internal sealed class Planete5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private readonly VuePlanete vue = new VuePlanete { Height = 440 };
        private readonly DonneesPlanete donnees = new DonneesPlanete(false) { DelaiComptage = TimeSpan.FromSeconds(2) };
        private int suite; private double derniereImage;   // images au rythme de l'écran (une minuterie de Windows en donnait 21 au lieu de 30)
        private readonly DispatcherTimer mesures = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        private readonly BoutonNoyau bActiver;
        private readonly TextBlock tEtat;
        private TextBlock tDiagnostic;
        private WrapPanel grillePaliers; private int palierMontre = -1;
        private WrapPanel grilleAlbum; private TextBlock tAlbum; private BoutonNoyau bAlbumTout; private bool albumTout; private string albumMontre;
        private bool attachee; private int imagesFond;

        /// <summary>(captures) planète d'exemple, sans mesurer le PC ni lancer le fond d'écran.</summary>
        public static bool Exemple;

        public static void Ouvrir(FenetrePrincipale f) { f.Afficher("FondEcran", true); }
        /// <summary>La rubrique « Fond d'écran » du menu.</summary>
        public static Control Creer(FenetrePrincipale f) { return new Planete5(f); }

        private Planete5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Spacing = 14;
            Margin = new Thickness(24, 6, 24, 24);
            Children.Add(Premium5.Intro("Ton PC devient une petite planète qui vit sur ton bureau : la forêt, c'est ton stockage, la météo ta mémoire, le vent ton processeur, et chaque créature un de tes programmes. Clique dessus, fais-la tourner."));

            var etat = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2, 0, 2) };
            tEtat = new TextBlock { FontFamily = Habillage.Affichage, FontSize = 15.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Habillage.Pinceau(P.Texte) };
            etat.Children.Add(tEtat);
            bActiver = new BoutonNoyau("Mettre en fond d'écran", true, 240, 38) { TaillePolice = 14 };
            bActiver.Clic += Basculer;
            var boutons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var bPartager = new BoutonNoyau("Partager ma planète", false, 200, 38) { TaillePolice = 14 };
            bPartager.Clic += Partager;
            boutons.Children.Add(bPartager); boutons.Children.Add(bActiver);
            Grid.SetColumn(boutons, 1); etat.Children.Add(boutons);
            Children.Add(Premium5.Carte(etat, Habillage.Alpha(P.Accent, 90)));

            Children.Add(Habillage.Cadre(vue));

            var r = Exemple ? new ReglagesPlanete() : ReglagesPlanete.Lire();

            // ---- paliers : ceux gagnés, l'actuel, ceux qui arrivent
            var paliers = Section("Paliers", "Ta planète grandit avec tes bonnes habitudes, et toute seule quand ton PC va bien (un peu d'énergie chaque heure).");
            grillePaliers = new WrapPanel { Orientation = Orientation.Horizontal };
            paliers.Children.Add(grillePaliers);
            Children.Add(Premium5.Carte(paliers, Habillage.Alpha(Habillage.P.Accent, 40)));

            // ---- 5.33 : l'album des créatures, comme un pokédex de ta planète
            var album = Section("Album de créatures", "Chaque programme qui passe sur ta planète a sa page. Reviens chaque jour : plus tu la vois, plus elle monte en rang, et une créature vue 30 jours devient légendaire.");
            tAlbum = new TextBlock { FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(Habillage.P.Texte), TextWrapping = TextWrapping.Wrap };
            album.Children.Add(tAlbum);
            grilleAlbum = new WrapPanel { Orientation = Orientation.Horizontal };
            album.Children.Add(grilleAlbum);
            bAlbumTout = new BoutonNoyau("Voir tout l'album", false, 200, 34) { TaillePolice = 13, IsVisible = false };
            bAlbumTout.Clic += () => { albumTout = !albumTout; albumMontre = null; MajEtat(); };
            album.Children.Add(bAlbumTout);
            if (!Licence.Premium && !Exemple) album.Children.Add(Aide("Avec Velox Premium, des créatures dorées apparaissent chaque jour : elles ont leur page dorée dans l'album."));
            Children.Add(Premium5.Carte(album, Habillage.Alpha(Habillage.P.Accent, 40)));

            // ---- apparence
            var apparence = Section("Apparence", "Où et comment ta planète apparaît sur ton bureau.");
            var position = Choix(new[] { "À gauche", "Au centre", "À droite" }, Array.IndexOf(new[] { "gauche", "centre", "droite" }, r.Position));
            position.SelectionChanged += (s, e) => Regler(rr => rr.Position = new[] { "gauche", "centre", "droite" }[Math.Max(0, position.SelectedIndex)], et => et.Position = new[] { "gauche", "centre", "droite" }[Math.Max(0, position.SelectedIndex)]);
            apparence.Children.Add(Ligne("Position", position));
            var taille = Choix(new[] { "Petite", "Moyenne", "Grande" }, Array.IndexOf(new[] { "petite", "moyenne", "grande" }, r.Taille));
            taille.SelectionChanged += (s, e) => Regler(rr => rr.Taille = new[] { "petite", "moyenne", "grande" }[Math.Max(0, taille.SelectedIndex)], et => et.Taille = new[] { "petite", "moyenne", "grande" }[Math.Max(0, taille.SelectedIndex)]);
            apparence.Children.Add(Ligne("Taille", taille));
            // thème : classique pour tous, les autres avec Velox Premium
            var theme = Choix(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(ScenePlanete.Themes, t => Langue.T(t.Nom) + (t.Id == "classique" ? "" : " (Premium)"))), Array.FindIndex(ScenePlanete.Themes, x => x.Id == (r.Theme ?? "classique")));
            theme.SelectionChanged += (s, e) =>
            {
                if (Exemple || theme.SelectedIndex < 0) return;
                string id = ScenePlanete.Themes[theme.SelectedIndex].Id;
                if (id != "classique" && !Licence.Premium) { F.Statut(Langue.T("Ce thème fait partie de Velox Premium (avec les créatures rares du jour).")); theme.SelectedIndex = 0; return; }
                Regler(rr => rr.Theme = id, et => et.Theme = id);
                F.Statut(Langue.T("Thème appliqué : ta planète change de couleurs."));
            };
            apparence.Children.Add(Ligne("Thème", theme));
            var noms = Choix(new[] { "Au survol de la souris (épuré)", "Toujours affichés" }, r.NomsToujours ? 1 : 0);
            noms.SelectionChanged += (s, e) => Regler(rr => rr.NomsToujours = noms.SelectedIndex == 1, et => et.NomsToujours = noms.SelectedIndex == 1);
            apparence.Children.Add(Ligne("Noms des créatures", noms));
            var ecrans = new CheckBox { Content = Langue.T("Ciel étoilé sur tous mes écrans (la planète reste sur l'écran principal)"), IsChecked = r.TousEcrans };
            ecrans.IsCheckedChanged += (s, e) => { if (Exemple) return; var rr = ReglagesPlanete.Lire(); rr.TousEcrans = ecrans.IsChecked == true; rr.Ecrire(); Relancer(); };
            apparence.Children.Add(ecrans);
            Children.Add(Premium5.Carte(apparence, Habillage.Alpha(Habillage.P.Accent, 40)));

            // ---- vivant
            var vivant = Section("Vivante", "Ce qui change au fil des jours.");
            var fetes = new CheckBox { Content = Langue.T("Fêtes : guirlandes à Noël, feu d'artifice au Nouvel an, citrouilles à Halloween"), IsChecked = r.Fetes };
            fetes.IsCheckedChanged += (s, e) => Regler(rr => rr.Fetes = fetes.IsChecked == true, et => et.Fetes = fetes.IsChecked == true);
            vivant.Children.Add(fetes);
            // vraie météo (facultatif) : seul le nom de la ville part au service gratuit Open-Meteo
            var ligneMeteo = new StackPanel { Orientation = Orientation.Horizontal };
            var ville = new TextBox { Width = 260, Watermark = Langue.T("Ta ville (facultatif)"), Text = r.Ville ?? "" };
            ligneMeteo.Children.Add(ville);
            var bVille = new BoutonNoyau(string.IsNullOrEmpty(r.Ville) ? "Activer" : "Changer", false, 120, 34) { TaillePolice = 13, Margin = new Thickness(8, 0, 0, 0) };
            var bSans = new BoutonNoyau("Retirer", false, 110, 34) { TaillePolice = 13, Margin = new Thickness(8, 0, 0, 0), IsVisible = !string.IsNullOrEmpty(r.Ville) };
            bVille.Clic += () =>
            {
                if (Exemple) return;
                string v = ville.Text ?? "";
                F.Statut(Langue.T("Recherche de la ville…"));
                System.Threading.Tasks.Task.Run(() =>
                {
                    string msg;
                    try
                    {
                        var t = Meteo.Chercher(v);
                        if (t == null) msg = Langue.T("Ville introuvable. Essaie avec son nom exact.");
                        else
                        {
                            var rr = ReglagesPlanete.Lire(); rr.Ville = t.Value.Nom; rr.Latitude = t.Value.Lat; rr.Longitude = t.Value.Lon; rr.Ecrire();
                            Meteo.ActualiserSiBesoin(true);
                            msg = string.Format(Langue.T("Météo réelle : {0}. La planète la suit d'ici une minute."), t.Value.Nom);
                            Dispatcher.UIThread.Post(() => { ville.Text = t.Value.Nom; bSans.IsVisible = true; });
                        }
                    }
                    catch (Exception ex) { msg = Langue.T("Service météo injoignable : ") + ex.Message; }
                    Dispatcher.UIThread.Post(() => F.Statut(msg));
                });
            };
            bSans.Clic += () => { if (Exemple) return; var rr = ReglagesPlanete.Lire(); rr.Ville = ""; rr.Ecrire(); ville.Text = ""; bSans.IsVisible = false; F.Statut(Langue.T("Météo réelle retirée : plus rien n'est envoyé.")); };
            ligneMeteo.Children.Add(bVille); ligneMeteo.Children.Add(bSans);
            vivant.Children.Add(Ligne("Vraie météo", ligneMeteo));
            vivant.Children.Add(Aide("Facultatif : seul le nom de ta ville part au service gratuit Open-Meteo, puis la planète suit la pluie, la neige et les nuages de chez toi."));
            Children.Add(Premium5.Carte(vivant, Habillage.Alpha(Habillage.P.Accent, 40)));

            // ---- ton PC : pour tous les PC, du plus modeste au plus puissant
            var pc = Section("Ton PC", "Choisis selon ton ordinateur. Pendant un jeu ou une vidéo en plein écran, la planète s'arrête toute seule.");
            var profils = new[] { "auto", "econome", "modeste" };
            var profil = Choix(new[] { "Automatique : 30 images par seconde, 60 quand ta souris la touche, et elle s'allège seule si ton PC peine (conseillé)", "Économe : 30 images par seconde", "PC modeste : 15 images par seconde, décor simplifié" }, Math.Max(0, Array.IndexOf(profils, r.Profil)));
            profil.SelectionChanged += (s, e) => { if (Exemple) return; var rr = ReglagesPlanete.Lire(); rr.Profil = profils[Math.Max(0, profil.SelectedIndex)]; rr.Ecrire(); BilanRythme.Oublier(); Relancer(); };
            pc.Children.Add(Ligne("Profil", profil));
            tDiagnostic = Aide("");
            pc.Children.Add(tDiagnostic);
            var bReparer = new BoutonNoyau("Relancer la planète", false, 200, 34) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left };
            bReparer.Clic += () => { if (Exemple) return; if (!ReglagesPlanete.Lire().Active) { F.Statut(Langue.T("Mets d'abord la planète en fond d'écran.")); return; } Relancer(); };
            pc.Children.Add(bReparer);
            Children.Add(Premium5.Carte(pc, Habillage.Alpha(Habillage.P.Accent, 40)));

            Children.Add(Aide("Toujours là : elle se relance toute seule si besoin, et sur batterie elle ralentit. Le ciel suit la vraie heure, et elle réagit quand ta souris passe dessus. Elle ne modifie rien d'elle-même : fermer un programme demande deux clics, et le nettoyage passe par la page Nettoyer, comme d'habitude."));

            vue.Scene.Actions = new ActionsFenetre(f);
            if (Exemple) { vue.Scene.Etat = EtatPlanete.Exemple(); vue.Scene.Demo = true; }
            else vue.Scene.Etat = donnees.Etat;
            vue.Scene.PanneauVisible = false;
            Action<TimeSpan, int> image = null;
            image = (t, n) =>
            {
                if (n != suite) return;   // page quittée, ou quittée puis remise (fenêtre réduite) : une seule suite d'images
                TopLevel.GetTopLevel(this)?.RequestAnimationFrame(x => image(x, n));
                // 30 par seconde ; 15 si ce PC peine à dessiner (pas de vraie carte graphique), sauf quand la souris la touche
                if (t.TotalMilliseconds - derniereImage < 1000.0 / (Horloge.Rythme.Niveau > 0 && !vue.Scene.Touche ? 15 : 30) - 3) return;
                derniereImage = t.TotalMilliseconds;
                // Velox derrière une autre fenêtre : 10 images par seconde ; un jeu est ouvert : aucune (la carte graphique est à lui)
                if (!F.IsActive && !Exemple && (DonneesPlanete.JeuOuvert || ++imagesFond % 3 != 0)) return;
                vue.InvalidateVisual();
            };
            mesures.Tick += (s, e) => { if (!Exemple) lock (vue.Scene) vue.Scene.Etat = donnees.Etat; MajEtat(); };
            vue.PointerPressed += (s, e) =>
            {
                var p = e.GetPosition(vue);
                lock (vue.Scene)
                {
                    if (e.GetCurrentPoint(vue).Properties.IsRightButtonPressed) { if (vue.Scene.SurPastille((float)p.X, (float)p.Y)) vue.Scene.MenuPastille(); return; }
                    vue.Scene.Appui((float)p.X, (float)p.Y);
                }
            };
            vue.PointerExited += (s, e) => { lock (vue.Scene) vue.Scene.Survoler(float.NaN, float.NaN); };
            vue.PointerMoved += (s, e) => { var p = e.GetPosition(vue); lock (vue.Scene) { vue.Scene.Survoler((float)p.X, (float)p.Y); vue.Scene.Deplacer((float)p.X, (float)p.Y); vue.Cursor = vue.Scene.Survol((float)p.X, (float)p.Y) != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default; } };
            vue.PointerReleased += (s, e) => { if (e.InitialPressMouseButton != MouseButton.Left) return; var p = e.GetPosition(vue); lock (vue.Scene) vue.Scene.Relacher((float)p.X, (float)p.Y); };
            AttachedToVisualTree += (o, e) => { attachee = true; vue.Scene.Echelle = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1); if (!Exemple) donnees.Demarrer(); mesures.Start(); MajEtat(); int n = ++suite; TopLevel.GetTopLevel(this)?.RequestAnimationFrame(x => image(x, n)); };
            DetachedFromVisualTree += (o, e) => { suite++; mesures.Stop(); donnees.Arreter(); attachee = false; donnees.CroissanceEcrite = false; };
            MajEtat();
        }

        private StackPanel Section(string titre, string sous)
        {
            var P = Habillage.P;
            var sp = new StackPanel { Spacing = 10 };
            sp.Children.Add(new TextBlock { Text = Langue.T(titre), FontFamily = Habillage.Affichage, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte) });
            sp.Children.Add(Aide(sous));
            return sp;
        }

        private static TextBlock Aide(string texte)
        {
            return new TextBlock { Text = Langue.T(texte), FontFamily = Habillage.Corps, FontSize = 12.5, LineHeight = 19, Foreground = Habillage.Pinceau(Habillage.P.Discret), TextWrapping = TextWrapping.Wrap };
        }

        private static Control Ligne(string libelle, Control c)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*") };
            g.Children.Add(new TextBlock { Text = Langue.T(libelle), FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(Habillage.P.Texte), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(c, 1); g.Children.Add(c);
            return g;
        }

        private static ComboBox Choix(string[] options, int choisi)
        {
            var cb = new ComboBox { MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var o in options) cb.Items.Add(Langue.T(o));
            cb.SelectedIndex = Math.Max(0, choisi);
            return cb;
        }

        /// <summary>Un réglage appliqué tout de suite : enregistré (la planète du bureau le voit en quelques secondes) et montré ici.</summary>
        private void Regler(Action<ReglagesPlanete> changer, Action<EtatPlanete> montrer)
        {
            if (Exemple) return;
            var rr = ReglagesPlanete.Lire(); changer(rr); rr.Ecrire();
            lock (vue.Scene) montrer(vue.Scene.Etat);
        }

        /// <summary>Les 20 paliers nommés (et le prochain palier de légende) : gagnés en couleur, l'actuel encadré, les suivants
        /// avec l'énergie qu'il faut.</summary>
        private void RemplirPaliers(EtatPlanete et)
        {
            var P = Habillage.P;
            grillePaliers.Children.Clear();
            int fin = Math.Max(Croissance.PaliersNommes, et.Palier) + 1;
            foreach (var pal in Croissance.Paliers)
            {
                if (pal.Numero > fin || pal.Numero > Croissance.PaliersNommes && pal.Numero < et.Palier) continue;   // légende : seulement l'actuel et le suivant
                bool gagne = pal.Numero < et.Palier, actuel = pal.Numero == et.Palier;
                var sp = new StackPanel { Spacing = 2, Width = 132 };
                sp.Children.Add(new TextBlock { Text = (gagne ? "✓ " : actuel ? "★ " : "") + string.Format(Langue.T("Palier {0}"), pal.Numero), FontFamily = Habillage.Corps, FontSize = 11.5, Foreground = Habillage.Pinceau(gagne || actuel ? P.Accent : P.Discret) });
                sp.Children.Add(new TextBlock { Text = Langue.T(pal.Nom), FontFamily = Habillage.Corps, FontSize = 13, FontWeight = actuel ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(gagne || actuel ? P.Texte : P.Discret), TextWrapping = TextWrapping.Wrap });
                if (!gagne && !actuel) sp.Children.Add(new TextBlock { Text = string.Format(Langue.T("{0} d'énergie"), pal.Seuil), FontFamily = Habillage.Corps, FontSize = 11, Foreground = Habillage.Pinceau(P.Discret) });
                ToolTip.SetTip(sp, Langue.T(pal.Apparition));
                grillePaliers.Children.Add(new Border
                {
                    Child = sp, Padding = new Thickness(10, 8), Margin = new Thickness(0, 0, 8, 8), CornerRadius = Habillage.Rayon(2),
                    Background = Habillage.Pinceau(actuel ? Habillage.Alpha(P.Accent, 40) : gagne ? Habillage.Alpha(P.Accent, 16) : Habillage.Alpha(P.Texte, 6)),
                    BorderBrush = Habillage.Pinceau(actuel ? P.Accent : P.Bordure), BorderThickness = new Thickness(actuel ? 1.5 : 1), Opacity = gagne || actuel ? 1 : .75,
                });
            }
        }

        /// <summary>Rang d'une créature dans l'album (du plus rare au plus courant).</summary>
        public static string Rang(FicheCreature f, bool apprivoisee)
        {
            if (f.Legendaire) return "Légendaire";
            if (f.Dore > 0) return "Dorée";
            if (apprivoisee) return "Apprivoisée";
            if (f.Jours >= 7) return "Fidèle";
            return "Commune";
        }
        private static int Poids(string rang) { switch (rang) { case "Légendaire": return 5; case "Dorée": return 4; case "Apprivoisée": return 3; case "Fidèle": return 2; default: return 1; } }

        private void RemplirAlbum(EtatPlanete et)
        {
            var P = Habillage.P;
            grilleAlbum.Children.Clear();
            Func<FicheCreature, bool> apprivoisee = f => et.Affection.TryGetValue(f.Nom, out int n) && n >= Croissance.CaressesPourApprivoiser;
            var fiches = et.Album.Select(f => (F: f, Rang: Rang(f, apprivoisee(f)))).OrderByDescending(x => Poids(x.Rang)).ThenByDescending(x => x.F.Jours).ThenBy(x => x.F.Nom, StringComparer.OrdinalIgnoreCase).ToList();
            int nLeg = fiches.Count(x => x.F.Legendaire), nDore = fiches.Count(x => x.F.Dore > 0), nAppr = fiches.Count(x => apprivoisee(x.F));
            int cap = Croissance.CapsAlbum.FirstOrDefault(c => c > fiches.Count);
            tAlbum.Text = fiches.Count == 0
                ? Langue.T("Ton album est encore vide : mets la planète en fond d'écran, et chaque programme qui passe dessus y entrera.")
                : Langue.F("{0} créature(s) découverte(s) · {1} apprivoisée(s) · {2} dorée(s) · {3} légendaire(s).", fiches.Count, nAppr, nDore, nLeg)
                  + (cap > 0 ? " " + string.Format(Langue.T("Prochain cap : {0} créatures (+10 d'énergie)."), cap) : "");
            int max = albumTout ? fiches.Count : Math.Min(fiches.Count, 12);
            foreach (var (f, rang) in fiches.Take(max)) grilleAlbum.Children.Add(CarteCreature(f, rang, et.Surnoms.TryGetValue(f.Nom, out var sn) ? sn : null));
            bAlbumTout.IsVisible = fiches.Count > 12;
            bAlbumTout.Changer(albumTout ? Langue.T("Voir moins") : string.Format(Langue.T("Voir tout l'album ({0})"), fiches.Count));
        }

        private static Control CarteCreature(FicheCreature f, string rang, string surnom)
        {
            var P = Habillage.P;
            int h = 0; foreach (char ch in f.Nom) h = unchecked(h * 31 + ch);   // même couleur que sur la planète
            Color corps = rang == "Dorée" || f.Dore > 0 && rang == "Légendaire" ? Color.FromRgb(250, 205, 80) : new HslColor(1, Math.Abs(h % 360), .62, .55).ToRgb();
            var dessin = new Canvas { Width = 64, Height = 54 };
            void Placer(Control c, double x, double y) { Canvas.SetLeft(c, x); Canvas.SetTop(c, y); dessin.Children.Add(c); }
            if (rang == "Légendaire") Placer(new TextBlock { Text = "👑", FontSize = 15 }, 22, -2);
            Placer(new Line { StartPoint = new Point(0, 0), EndPoint = new Point(-3, 9), Stroke = Habillage.Pinceau(Color.FromRgb(30, 34, 52)), StrokeThickness = 2.4, StrokeLineCap = PenLineCap.Round }, 24, 41);
            Placer(new Line { StartPoint = new Point(0, 0), EndPoint = new Point(3, 9), Stroke = Habillage.Pinceau(Color.FromRgb(30, 34, 52)), StrokeThickness = 2.4, StrokeLineCap = PenLineCap.Round }, 40, 41);
            Placer(new Ellipse { Width = 40, Height = 32, Fill = new SolidColorBrush(corps) }, 12, 14);
            if (f.Monstre) Placer(new TextBlock { Text = "▲▲▲", FontSize = 9, Foreground = Habillage.Pinceau(Color.FromRgb(120, 20, 40)) }, 20, 8);
            Placer(new Ellipse { Width = 9, Height = 10, Fill = Brushes.White }, 27, 20);
            Placer(new Ellipse { Width = 8, Height = 9, Fill = Brushes.White }, 38, 21);
            Placer(new Ellipse { Width = 4, Height = 4, Fill = Habillage.Pinceau(Color.FromRgb(17, 17, 17)) }, 31, 23);
            Placer(new Ellipse { Width = 3.6, Height = 3.6, Fill = Habillage.Pinceau(Color.FromRgb(17, 17, 17)) }, 41, 24);
            if (f.Dore > 0) Placer(new TextBlock { Text = "✨", FontSize = 12 }, 48, 6);

            var sp = new StackPanel { Spacing = 2, Width = 146 };
            sp.Children.Add(new Border { Child = dessin, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) });
            string nom = ScenePlanete.Joli(f.Nom);
            sp.Children.Add(new TextBlock { Text = surnom ?? nom, FontFamily = Habillage.Corps, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            if (surnom != null) sp.Children.Add(new TextBlock { Text = nom, FontFamily = Habillage.Corps, FontSize = 11, Foreground = Habillage.Pinceau(P.Discret), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
            Color teinte = rang == "Légendaire" ? Color.FromRgb(255, 196, 70) : rang == "Dorée" ? Color.FromRgb(240, 190, 60) : rang == "Apprivoisée" ? P.Accent : rang == "Fidèle" ? P.Vert : P.Discret;
            sp.Children.Add(new TextBlock { Text = Langue.T(rang), FontFamily = Habillage.Corps, FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(teinte), HorizontalAlignment = HorizontalAlignment.Center });
            string vue = Langue.F("Vue {0} jour(s)", f.Jours) + (f.Dore > 0 ? " · " + string.Format(Langue.T("dorée {0} fois"), f.Dore) : "");
            sp.Children.Add(new TextBlock { Text = vue, FontFamily = Habillage.Corps, FontSize = 11, Foreground = Habillage.Pinceau(P.Discret), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            DateTime d0;
            string depuis = DateTime.TryParseExact(f.Premier, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d0) ? string.Format(Langue.T("Découverte le {0}"), d0.ToString("d", Langue.Culture)) : "";
            string conseil = rang == "Légendaire" ? Langue.T("Légendaire : vue 30 jours différents.")
                : Langue.F("Encore {0} jour(s) de visite pour qu'elle devienne légendaire.", Croissance.JoursLegende - f.Jours);
            ToolTip.SetTip(sp, depuis + "\n" + conseil + (f.Monstre ? "\n" + Langue.T("A déjà été un monstre : son programme a dévoré ta mémoire ou ton processeur.") : ""));
            return new Border
            {
                Child = sp, Padding = new Thickness(8, 8), Margin = new Thickness(0, 0, 8, 8), CornerRadius = Habillage.Rayon(2),
                Background = Habillage.Pinceau(rang == "Légendaire" || rang == "Dorée" ? Color.FromArgb(34, 250, 200, 80) : Habillage.Alpha(P.Texte, 6)),
                BorderBrush = Habillage.Pinceau(rang == "Légendaire" || rang == "Dorée" ? Color.FromArgb(160, 250, 200, 80) : P.Bordure), BorderThickness = new Thickness(rang == "Légendaire" ? 1.5 : 1),
            };
        }

        private void MajEtat()
        {
            bool marche = !Exemple && HotePlanete.EnMarche(), active = !Exemple && ReglagesPlanete.Lire().Active;
            // planète éteinte : c'est cette page qui fait avancer missions et paliers pendant qu'elle est ouverte
            donnees.CroissanceEcrite = !Exemple && !marche && attachee;
            var et = vue.Scene.Etat; int s = et.Sante;
            tEtat.Text = (marche ? Langue.T("En fond d'écran, derrière tes icônes.") : active ? Langue.T("Activée : elle apparaîtra à la prochaine ouverture de session.") : Langue.T("Pas encore en fond d'écran."))
                + "  " + string.Format(Langue.T("Santé de ton PC : {0} / 100 ({1})."), s, Langue.T(ScenePlanete.MotSante(s)).ToLower(Langue.Culture))
                + "  " + string.Format(Langue.T("Palier {0} : {1}."), et.Palier, Langue.T(et.NomPalier))
                + (et.NomSuivant != null ? " " + string.Format(Langue.T("{0} / {1} d'énergie avant « {2} »."), Math.Round(et.Energie), Math.Round(et.SeuilSuivant), Langue.T(et.NomSuivant)) : "");
            if (grillePaliers != null && et.Palier != palierMontre) { palierMontre = et.Palier; RemplirPaliers(et); }
            if (grilleAlbum != null)
            {
                // refait seulement quand l'album change (la page se met à jour toutes les 2 secondes)
                string sig = et.Album.Count + "|" + et.Album.Sum(x => x.Jours + x.Dore * 1000 + (x.Monstre ? 7 : 0)) + "|" + et.Surnoms.Count + "|" + et.Affection.Values.Sum() + "|" + albumTout;
                if (sig != albumMontre) { albumMontre = sig; RemplirAlbum(et); }
            }
            if (tDiagnostic != null)
            {
                var rg = Exemple ? new ReglagesPlanete() : ReglagesPlanete.LireCache();
                int nEcrans = 1; try { nEcrans = TopLevel.GetTopLevel(this)?.Screens?.ScreenCount ?? 1; } catch { }
                tDiagnostic.Text = Langue.F("Sur ce PC : {0} écran(s). Elle ralentit toute seule si elle coûte trop ou sur batterie, et s'arrête pendant les jeux ou quand des fenêtres la cachent.", nEcrans)
                    + " " + (marche ? Langue.T("En marche.") : Langue.T("Pas en marche."));
                var bilan = marche ? BilanRythme.Lire() : null;
                if (bilan != null)
                {
                    tDiagnostic.Text += " " + string.Format(Langue.T("Dernière mesure : {0} images par seconde, {1} % du processeur."), bilan.Ips, bilan.Cpu.ToString("0.0", Langue.Culture));
                    if (bilan.Allege && rg.Profil == "auto") tDiagnostic.Text += " " + Langue.T("Ce PC peine avec elle : Velox a déjà simplifié son décor. Le profil « PC modeste » la rend encore plus légère.");
                }
            }
            bActiver.Changer(marche || active ? "Retirer du fond d'écran" : "Mettre en fond d'écran");
            bActiver.Principal = !(marche || active); bActiver.InvalidateVisual();
        }

        private void Partager()
        {
            if (Exemple) return;
            F.Statut(Langue.T("Ta planète pose pour la photo…"));
            EtatPlanete etat; lock (vue.Scene) etat = vue.Scene.Etat;
            System.Threading.Tasks.Task.Run(() =>
            {
                string msg, code = "";
                try { code = PartagePlanete.Code(etat); } catch { }
                try { var f = PartagePlanete.Creer(etat); PartagePlanete.Montrer(f); msg = string.Format(Langue.T("Image enregistrée : {0}. Glisse-la dans Discord, Insta ou TikTok !"), System.IO.Path.GetFileName(f)); }
                catch (Exception ex) { msg = Langue.T("Impossible de créer l'image : ") + ex.Message; }
                Dispatcher.UIThread.Post(async () =>
                {
                    // 5.32 : le code /planete est copié, pour le classement de la semaine sur le Discord de Velox
                    if (code != "")
                    {
                        try { if (F.Clipboard != null) { await F.Clipboard.SetTextAsync(code); msg += " " + Langue.T("Code copié : tape /planete sur le Discord de Velox et colle-le pour entrer dans le classement de la semaine."); } } catch { }
                    }
                    F.Statut(msg);
                });
            });
        }

        /// <summary>Applique un réglage tout de suite : la planète en fond d'écran redémarre.</summary>
        private void Relancer()
        {
            if (!HotePlanete.EnMarche()) { F.Statut(Langue.T("Pris en compte au prochain démarrage de la planète.")); return; }
            System.Threading.Tasks.Task.Run(() =>
            {
                HotePlanete.DemanderArret();
                for (int i = 0; i < 40 && HotePlanete.EnMarche(); i++) System.Threading.Thread.Sleep(150);
                ReglagesPlanete.Activer(true);
            });
            F.Statut(Langue.T("La planète redémarre avec ce réglage."));
        }

        private void Basculer()
        {
            if (Exemple || !Natif.EstWindows) return;
            bool actif = ReglagesPlanete.Lire().Active || HotePlanete.EnMarche();
            ReglagesPlanete.Activer(!actif);
            F.Statut(actif ? Langue.T("La planète quitte ton bureau : Windows remet ton fond d'écran.") : Langue.T("La planète arrive sur ton bureau (quelques secondes)."));
            DispatcherTimer.RunOnce(MajEtat, TimeSpan.FromSeconds(3));
        }

        /// <summary>Dans la fenêtre de Velox : les demandes de la planète ouvrent directement la bonne page.</summary>
        private sealed class ActionsFenetre : IActionsPlanete
        {
            private readonly FenetrePrincipale f;
            public ActionsFenetre(FenetrePrincipale f) { this.f = f; }
            public void FermerProgramme(string nom, Action<string> fini) { DonneesPlanete.FermerEnFond(nom, fini); }
            public void OuvrirVelox(string page, string outil)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        if (outil == "temoin") Temoin5.Ouvrir(f);
                        else if (page != null) new CommandeExterne { Page = page }.Transmettre();
                    }
                    catch (Exception ex) { JournalDemarrage.Erreur("planète : ouverture", ex); }
                });
            }
        }
    }
}
