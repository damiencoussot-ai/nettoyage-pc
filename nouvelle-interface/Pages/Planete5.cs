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
            Grid.SetColumn(bActiver, 1); etat.Children.Add(bActiver);
            Children.Add(Premium5.Carte(etat, Habillage.Alpha(P.Accent, 90)));

            Children.Add(new Border { Child = vue, CornerRadius = Habillage.Rayon(3), ClipToBounds = true, BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) });

            var reglages = new WrapPanel { Orientation = Orientation.Horizontal };
            reglages.Children.Add(new TextBlock { Text = Langue.T("Fluidité :"), FontFamily = Habillage.Corps, FontSize = 13.5, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var fps = new ComboBox { MinWidth = 400 };
            fps.Items.Add(Langue.T("Économe : 30 images par seconde (conseillé)"));
            fps.Items.Add(Langue.T("Très fluide : 60 images par seconde"));
            var r = Exemple ? new ReglagesPlanete() : ReglagesPlanete.Lire();
            fps.SelectedIndex = r.Fps >= 60 ? 1 : 0;
            fps.SelectionChanged += (s, e) => { if (Exemple) return; var rr = ReglagesPlanete.Lire(); rr.Fps = fps.SelectedIndex == 1 ? 60 : 30; rr.Ecrire(); F.Statut(Langue.T("Pris en compte au prochain démarrage de la planète.")); };
            reglages.Children.Add(fps);
            Children.Add(reglages);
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
            vue.PointerPressed += (s, e) => { var p = e.GetPosition(vue); lock (vue.Scene) vue.Scene.Appui((float)p.X, (float)p.Y); };
            vue.PointerMoved += (s, e) => { var p = e.GetPosition(vue); lock (vue.Scene) { vue.Scene.Deplacer((float)p.X, (float)p.Y); vue.Cursor = vue.Scene.Survol((float)p.X, (float)p.Y) != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default; } };
            vue.PointerReleased += (s, e) => { var p = e.GetPosition(vue); lock (vue.Scene) vue.Scene.Relacher((float)p.X, (float)p.Y); };
            AttachedToVisualTree += (o, e) => { vue.Scene.Echelle = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1); if (!Exemple) donnees.Demarrer(); image.Start(); mesures.Start(); MajEtat(); };
            DetachedFromVisualTree += (o, e) => { image.Stop(); mesures.Stop(); donnees.Arreter(); };
            MajEtat();
        }

        private void MajEtat()
        {
            bool marche = !Exemple && HotePlanete.EnMarche(), active = !Exemple && ReglagesPlanete.Lire().Active;
            int s = vue.Scene.Etat.Sante;
            tEtat.Text = (marche ? Langue.T("En fond d'écran, derrière tes icônes.") : active ? Langue.T("Activée : elle apparaîtra à la prochaine ouverture de session.") : Langue.T("Pas encore en fond d'écran."))
                + "  " + string.Format(Langue.T("Santé de ton PC : {0} / 100 ({1})."), s, Langue.T(ScenePlanete.MotSante(s)).ToLower(Langue.Culture));
            bActiver.Changer(marche || active ? "Retirer du fond d'écran" : "Mettre en fond d'écran");
            bActiver.Principal = !(marche || active); bActiver.InvalidateVisual();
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
