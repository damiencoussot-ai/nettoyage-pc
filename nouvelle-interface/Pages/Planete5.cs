// Velox 5 - Planète vivante (gratuite) : ta vraie planète, en direct et cliquable dans la fenêtre, et l'interrupteur
// qui la met en fond d'écran (derrière les icônes, à chaque ouverture de session). Lecture seule : la planète ne
// modifie rien d'elle-même ; fermer un programme demande deux clics, nettoyer passe par la page Nettoyer.
using System;
using Avalonia;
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
        private readonly DispatcherTimer image = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / 30) };
        private readonly DispatcherTimer mesures = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        private readonly BoutonNoyau bActiver;
        private readonly TextBlock tEtat;

        /// <summary>(captures) planète d'exemple, sans mesurer le PC ni lancer le fond d'écran.</summary>
        public static bool Exemple;

        public static void Ouvrir(FenetrePrincipale f) { f.Ouvrir("Planète vivante", new Planete5(f), 900); }

        private Planete5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Spacing = 12;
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

            Children.Add(new Border { Child = vue, CornerRadius = Habillage.Rayon(3), ClipToBounds = true, BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) });

            var reglages = new WrapPanel { Orientation = Orientation.Horizontal };
            reglages.Children.Add(new TextBlock { Text = Langue.T("Fluidité :"), FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var fps = new ComboBox { MinWidth = 400 };
            fps.Items.Add(Langue.T("Fluide : jusqu'à 60 images par seconde (conseillé, ralentit seule si besoin)"));
            fps.Items.Add(Langue.T("Économe : 30 images par seconde"));
            var r = Exemple ? new ReglagesPlanete() : ReglagesPlanete.Lire();
            fps.SelectedIndex = r.Fps >= 60 ? 0 : 1;
            fps.SelectionChanged += (s, e) => { if (Exemple) return; var rr = ReglagesPlanete.Lire(); rr.Fps = fps.SelectedIndex == 0 ? 60 : 30; rr.Ecrire(); Relancer(); };
            reglages.Children.Add(fps);
            Children.Add(reglages);

            // thème de la planète : classique pour tous, les autres avec Velox Premium
            var ligneTheme = new WrapPanel { Orientation = Orientation.Horizontal };
            ligneTheme.Children.Add(new TextBlock { Text = Langue.T("Thème :"), FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var theme = new ComboBox { MinWidth = 260 };
            foreach (var (id, nom) in ScenePlanete.Themes) theme.Items.Add(Langue.T(nom) + (id == "classique" ? "" : " (Premium)"));
            int it = Array.FindIndex(ScenePlanete.Themes, x => x.Id == (r.Theme ?? "classique"));
            theme.SelectedIndex = Math.Max(0, it);
            theme.SelectionChanged += (s, e) =>
            {
                if (Exemple || theme.SelectedIndex < 0) return;
                string id = ScenePlanete.Themes[theme.SelectedIndex].Id;
                if (id != "classique" && !Licence.Premium) { F.Statut(Langue.T("Ce thème fait partie de Velox Premium (avec les créatures rares du jour).")); theme.SelectedIndex = 0; return; }
                var rr = ReglagesPlanete.Lire(); rr.Theme = id; rr.Ecrire();
                lock (vue.Scene) vue.Scene.Etat.Theme = id;
                F.Statut(Langue.T("Thème appliqué : ta planète change de couleurs."));
            };
            ligneTheme.Children.Add(theme);
            Children.Add(ligneTheme);

            // vraie météo (facultatif) : seul le nom de la ville part au service gratuit Open-Meteo
            var ligneMeteo = new WrapPanel { Orientation = Orientation.Horizontal };
            ligneMeteo.Children.Add(new TextBlock { Text = Langue.T("Vraie météo :"), FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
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
            Children.Add(ligneMeteo);
            Children.Add(new TextBlock
            {
                Text = Langue.T("Toujours là : elle se relance toute seule si besoin. Quand le bureau est caché (jeu, vidéo plein écran), elle continue de vivre au ralenti, et sur batterie elle ralentit aussi : elle ne prend presque rien à ton PC. Le ciel suit la vraie heure, et elle réagit quand ta souris passe dessus. Elle ne modifie rien d'elle-même : fermer un programme demande deux clics, et le nettoyage passe par la page Nettoyer, comme d'habitude."),
                FontFamily = Habillage.Corps, FontSize = 12.5, LineHeight = 19, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap,
            });

            vue.Scene.Actions = new ActionsFenetre(f);
            if (Exemple) { vue.Scene.Etat = EtatPlanete.Exemple(); vue.Scene.Demo = true; }
            else vue.Scene.Etat = donnees.Etat;
            vue.Scene.PanneauVisible = false;
            image.Tick += (s, e) => vue.InvalidateVisual();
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
            AttachedToVisualTree += (o, e) => { vue.Scene.Echelle = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1); if (!Exemple) donnees.Demarrer(); image.Start(); mesures.Start(); MajEtat(); };
            DetachedFromVisualTree += (o, e) => { image.Stop(); mesures.Stop(); donnees.Arreter(); };
            MajEtat();
        }

        private void MajEtat()
        {
            bool marche = !Exemple && HotePlanete.EnMarche(), active = !Exemple && ReglagesPlanete.Lire().Active;
            var et = vue.Scene.Etat; int s = et.Sante;
            tEtat.Text = (marche ? Langue.T("En fond d'écran, derrière tes icônes.") : active ? Langue.T("Activée : elle apparaîtra à la prochaine ouverture de session.") : Langue.T("Pas encore en fond d'écran."))
                + "  " + string.Format(Langue.T("Santé de ton PC : {0} / 100 ({1})."), s, Langue.T(ScenePlanete.MotSante(s)).ToLower(Langue.Culture))
                + "  " + string.Format(Langue.T("Palier {0} : {1}."), et.Palier, Langue.T(et.NomPalier))
                + (et.NomSuivant != null ? " " + string.Format(Langue.T("{0} / {1} d'énergie avant « {2} »."), Math.Round(et.Energie), Math.Round(et.SeuilSuivant), Langue.T(et.NomSuivant)) : "");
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
                string msg;
                try { var f = PartagePlanete.Creer(etat); PartagePlanete.Montrer(f); msg = string.Format(Langue.T("Image enregistrée : {0}. Glisse-la dans Discord, Insta ou TikTok !"), System.IO.Path.GetFileName(f)); }
                catch (Exception ex) { msg = Langue.T("Impossible de créer l'image : ") + ex.Message; }
                Dispatcher.UIThread.Post(() => F.Statut(msg));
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
