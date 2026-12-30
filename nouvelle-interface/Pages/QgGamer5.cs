// Velox 5 - « QG GAMER » (profil Gamer, haut de l'accueil, refait en 5.36) : un gros bouton JOUER (mode jeu, puis le jeu),
// l'Onde sous le soleil (le vrai son du jeu, plate sans son), Velox Studio et Pas boostés juste en dessous, puis la
// progression. Les outils moins courants sont dans le menu « Outils de jeu ». Tout est lu sur le PC, rien n'est envoyé.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NettoyagePC.Nouveau
{
    internal sealed class QgGamer5 : StackPanel
    {
        /// <summary>(captures) progression d'exemple : les fichiers de l'application ne sont pas lus.</summary>
        public static ProgressionJeu Exemple;
        /// <summary>(captures) moment montré, version gratuite, et âge du pilote (mois).</summary>
        public static QgModele5.Moment ExempleMoment; public static bool ExempleGratuit; public static int ExemplePilote = 5;

        private readonly FenetrePrincipale F;
        private double memoire = -1, temperature = -1, gpu = -1; private int indice = -1;
        private int moisPilote = -1;   // âge du pilote de la carte graphique (mois), -1 = inconnu
        private static int moisPiloteCache = -2; private static DateTime piloteLu = DateTime.MinValue;
        private static List<Jeu> jeux; private static DateTime jeuxLus = DateTime.MinValue;

        /// <summary>Ce que la page montre, lu d'un coup hors du fil de l'interface.</summary>
        private sealed class Etat
        {
            public bool Premium, ModeJeu; public string JeuOuvert = ""; public DateTime? Debut;
            public ReglagesMoteurSon Moteur = new ReglagesMoteurSon(); public MoteurSon.EtatMoteur Son = new MoteurSon.EtatMoteur();
            public AudioJeu5.EtatStudio Studio; public string NomStudio = "";
        }
        private Etat etat = new Etat();
        private bool lecture, occupePas; private int tour; private string signature = "";
        private static ReleveAudioJeu sorties; private static DateTime sortiesLues = DateTime.MinValue;

        public QgGamer5(FenetrePrincipale f)
        {
            F = f; Spacing = 14;
            Children.Add(Scene());
            Children.Add(Cartes());
            Children.Add(Progression());
            etat.Premium = Exemple != null ? !ExempleGratuit : Licence.Premium;
            etat.ModeJeu = Exemple == null && Gamer5.ModeJeuActif();
            Montrer();
            Lire();
            ChargerJeux(); ChargerPilote(); ChargerProgression();
            DetachedFromVisualTree += (o, e) => FermerMenu();
        }

        // ============================================================ briques

        private static readonly Color Blanc = Colors.White, Magenta = Color.FromRgb(255, 43, 214), Lilas = Color.FromRgb(222, 216, 247);

        private static TextBlock T(string texte, double taille, Color couleur, bool gras = false)
        {
            return new TextBlock { Text = texte, FontFamily = Habillage.Corps, FontSize = taille, FontWeight = gras ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(couleur), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Zone cliquable à la souris et au clavier (Entrée, Espace), avec un contour quand le clavier est dessus.</summary>
        private static Border Clic(Border b, string nom, Action clic)
        {
            b.Focusable = true; b.Cursor = new Cursor(StandardCursorType.Hand);
            AutomationProperties.SetName(b, nom); AutomationProperties.SetControlTypeOverride(b, Avalonia.Automation.Peers.AutomationControlType.Button);
            b.FocusAdorner = null;
            IBrush bord = null; Thickness trait = default;
            bool appui = false;
            b.PointerEntered += (o, e) => b.Opacity = 0.88;
            b.PointerExited += (o, e) => { b.Opacity = 1; appui = false; };
            b.PointerPressed += (o, e) => { appui = e.GetCurrentPoint(b).Properties.IsLeftButtonPressed; e.Handled = true; };
            b.PointerReleased += (o, e) => { if (appui && b.IsEffectivelyEnabled) { appui = false; e.Handled = true; clic(); } };
            b.KeyDown += (o, e) => { if (e.Key == Key.Enter || e.Key == Key.Space) { e.Handled = true; clic(); } };
            b.GotFocus += (o, e) => { if (e.NavigationMethod != NavigationMethod.Tab && e.NavigationMethod != NavigationMethod.Directional) return; bord = b.BorderBrush; trait = b.BorderThickness; b.BorderBrush = Habillage.Pinceau(Habillage.P.Texte); b.BorderThickness = new Thickness(2); };
            b.LostFocus += (o, e) => { if (trait == default && bord == null) return; b.BorderBrush = bord; b.BorderThickness = trait; bord = null; trait = default; };
            return b;
        }

        /// <summary>Texte souligné cliquable.</summary>
        private static Border Lien(string texte, Color couleur, Action clic)
        {
            var t = T(texte, 13.5, couleur, true); t.TextDecorations = TextDecorations.Underline;
            return Clic(new Border { Child = t, Background = Brushes.Transparent, Padding = new Thickness(2, 4), CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left }, texte, clic);
        }

        private static Cadre5 Carte(Control contenu, bool accent)
        {
            var P = Habillage.P;
            return new Cadre5
            {
                Child = contenu, Coupe = 18, Padding = new Thickness(20, 16), BorderThickness = new Thickness(1),
                Background = Habillage.Pinceau(accent ? Habillage.Melanger(P.Carte, P.Accent2, P.Sombre ? 0.1 : 0.05) : P.Carte),
                BorderBrush = Habillage.Pinceau(accent ? P.Accent2 : P.Bordure, accent ? 150 : 255),
            };
        }

        private static TextBlock Titre(string texte) { return new TextBlock { Text = texte, FontFamily = Habillage.Affichage, FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(Habillage.P.Texte), VerticalAlignment = VerticalAlignment.Center }; }

        private static IBrush Degrade() { return Habillage.P.Sombre ? Studio.Degrade(0, Color.FromRgb(212, 31, 178), Color.FromRgb(124, 92, 255)) : Studio.Degrade(0, Habillage.P.Accent, Habillage.P.Accent2); }

        // ============================================================ la scène : JOUER et l'Onde

        private Onde5 onde; private StackPanel colonne; private Border scene, bOutils;
        private double largeurScene;

        private Control Scene()
        {
            onde = new Onde5(false, true) { Source = OndeSon.Spectre };
            if (Exemple != null && ExempleMoment == QgModele5.Moment.EnPartie) onde.Exemple();
            colonne = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(28, 0, 0, 0) };
            var tOutils = T(Langue.T("Outils de jeu"), 14.5, Blanc, true);
            var ligne = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { tOutils, new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M0 0 L5 5 L10 0"), Stroke = Brushes.White, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center } } };
            bOutils = Clic(new Border
            {
                Child = ligne, Padding = new Thickness(18, 11), CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 16, 0),
                Background = Habillage.Pinceau(Color.FromRgb(19, 10, 43)), BorderBrush = Habillage.Pinceau(Color.FromRgb(109, 74, 168)), BorderThickness = new Thickness(1),
            }, Langue.T("Outils de jeu"), OuvrirMenu);
            // l'Onde : 30 images par seconde au plus ; plate et immobile sans son, elle n'est pas redessinée
            long derniere = -1000;
            Action<long> image = ms => { if (ms - derniere < 30) return; derniere = ms; onde.Image(ms); };
            onde.AttachedToVisualTree += (o, e) => Horloge.Ambiance(image);
            onde.DetachedFromVisualTree += (o, e) => Horloge.RetirerAmbiance(image);
            scene = new Border
            {
                Height = 354, CornerRadius = new CornerRadius(Habillage.Arrondi ? 20 : 3), BorderBrush = Habillage.Pinceau(Magenta, 160), BorderThickness = new Thickness(1),
                Background = Habillage.Pinceau(Color.FromRgb(10, 4, 26)), Child = Habillage.Interieur(new Panel { Children = { onde, colonne, bOutils } }, new CornerRadius(Habillage.Arrondi ? 20 : 3)),
            };
            scene.SizeChanged += (o, e) =>
            {
                if (Math.Abs(e.NewSize.Width - largeurScene) < 1) return;
                bool avant = Etroit; largeurScene = e.NewSize.Width;
                colonne.Width = Math.Max(200, largeurScene * Onde5.DebutPaysage(largeurScene) - 34);
                if (avant != Etroit) { scene.Height = Etroit ? 300 : 354; signature = ""; Montrer(); }
            };
            return scene;
        }

        private bool Etroit { get { return largeurScene > 0 && largeurScene < 800; } }

        private void RemplirScene()
        {
            var moment = Exemple != null ? ExempleMoment : QgModele5.Ou(etat.ModeJeu, etat.JeuOuvert != "");
            var jeu = LeJeu();
            bool petit = Etroit;
            colonne.Spacing = petit ? 10 : 14;
            colonne.Children.Clear(); tExplosions = tArme = tMesures = null;

            // le jeu : celui qui tourne, sinon celui que JOUER lance (un clic pour en choisir un autre)
            bool ouvert = etat.JeuOuvert != "";
            string nom = ouvert ? Langue.F("{0} détecté", etat.JeuOuvert) : jeu != null ? jeu.Nom : jeux == null && Exemple == null ? Langue.T("Recherche de tes jeux…") : Langue.T("Aucun jeu choisi");
            var tNom = T(nom, 14, Blanc, true); tNom.TextWrapping = TextWrapping.NoWrap; tNom.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(tNom, nom);
            var ligne = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto") };
            ligne.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center, Background = Habillage.Pinceau(ouvert ? Color.FromRgb(95, 242, 165) : Magenta) });
            tNom.MaxWidth = Math.Max(120, (colonne.Width > 0 ? colonne.Width : 300) - 100);
            Grid.SetColumn(tNom, 1); ligne.Children.Add(tNom);
            if (!ouvert && jeux != null && jeux.Count(j => j.Lancer != "") > (jeu == null ? 0 : 1))
            {
                var changer = Lien(Langue.T(jeu == null ? "Choisir" : "Changer"), Color.FromRgb(255, 170, 238), ChoisirJeu);
                changer.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(changer, 2); ligne.Children.Add(changer);
            }
            colonne.Children.Add(ligne);

            string pseudo = F.Pseudo ?? "";
            string titre = moment == QgModele5.Moment.EnPartie ? Langue.T("Partie en cours") : moment == QgModele5.Moment.Pret ? Langue.T("Mode jeu activé")
                : pseudo == "" ? Langue.T("Prêt à jouer ?") : Langue.F("Prêt à jouer, {0} ?", pseudo);
            colonne.Children.Add(new TextBlock { Text = titre, FontFamily = Habillage.Affichage, FontSize = petit ? 27 : 36, LineHeight = petit ? 31 : 41, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis });

            if (moment == QgModele5.Moment.Avant)
            {
                bool lance = jeu != null && !ouvert;
                colonne.Children.Add(BoutonJouer(petit, lance || !ouvert ? Langue.T("JOUER") : Langue.T("Activer le mode jeu"), !ouvert));
                colonne.Children.Add(T(lance ? Langue.F("Active le mode jeu, puis lance {0}.", jeu.Nom) : ouvert ? Langue.T("Alimentation au maximum pendant ta partie. Rien n'est fermé.") : Langue.T("Active le mode jeu. Lance ensuite ton jeu."), 13.5, Lilas));
                var point = QgModele5.ARegler(temperature, gpu, memoire, moisPilote, indice);
                if (point != null)
                {
                    var l = new WrapPanel { Orientation = Orientation.Horizontal };
                    l.Children.Add(new Icone5 { Cle = "Alerte", Couleur = Color.FromRgb(255, 207, 122), Epaisseur = 2, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                    var tp = T(point.Texte, 13.5, Color.FromRgb(255, 207, 122)); tp.Margin = new Thickness(0, 0, 6, 0); l.Children.Add(tp);
                    l.Children.Add(Lien(Langue.T(point.Bouton), Blanc, () =>
                    {
                        if (point.Ouvre == "pilotes") { F.SousPage("MisesAJour", "Pilotes"); F.Afficher("MisesAJour", true); }
                        else DiagnosticJeu5.Ouvrir(F);
                    }));
                    colonne.Children.Add(l);
                }
                return;
            }

            if (moment == QgModele5.Moment.EnPartie && etat.Premium && etat.Moteur.Actif && etat.Son.Marche)
            {
                Func<TextBlock, string, Color, Control> mesure = (chiffre, texte, couleur) =>
                {
                    chiffre.FontFamily = Habillage.Console; chiffre.FontSize = petit ? 20 : 24; chiffre.FontWeight = FontWeight.Bold; chiffre.Foreground = Habillage.Pinceau(couleur);
                    return new StackPanel { Spacing = 1, Children = { chiffre, T(texte, 13, Lilas) } };
                };
                tExplosions = new TextBlock(); tArme = new TextBlock();
                colonne.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 26, Children = { mesure(tExplosions, Langue.T("Explosions tenues"), Studio.Ambre), mesure(tArme, Langue.T("Ton arme"), Color.FromRgb(185, 166, 255)) } });
            }
            else colonne.Children.Add(T(Langue.T(moment == QgModele5.Moment.Pret ? "Ton PC est prêt. Ouvre ton jeu, puis arrête le mode jeu après ta partie." : "Alimentation au maximum pendant ta partie. Rien n'est fermé."), 13.5, Lilas));
            var arret = new Border { Child = new TextBlock { Text = Langue.T("Arrêter le mode jeu"), FontFamily = Habillage.Corps, FontSize = 15.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }, Padding = new Thickness(28, 14), CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Left, Background = Habillage.Pinceau(Color.FromRgb(27, 10, 48)), BorderBrush = Habillage.Pinceau(Magenta), BorderThickness = new Thickness(1.5) };
            colonne.Children.Add(Clic(arret, Langue.T("Arrêter le mode jeu"), () => Gamer5.Boost(F, Relire)));
            if (moment == QgModele5.Moment.Pret && jeu != null) colonne.Children.Add(Lien(Langue.F("Lancer {0}", jeu.Nom), Blanc, () => LancerJeu(jeu)));
            tMesures = T("", 13, Lilas); colonne.Children.Add(tMesures);
            Chiffres();
        }

        private TextBlock tExplosions, tArme, tMesures;

        /// <summary>Les nombres en direct changent sans refaire la colonne : un clic en cours n'est jamais perdu.</summary>
        private void Chiffres()
        {
            Func<double, string> db = v => (Math.Abs(v) >= 0.5 ? "−" : "") + Math.Round(Math.Abs(v)) + " dB";
            if (tExplosions != null) { tExplosions.Text = db(etat.Son.Reduction); tArme.Text = db(etat.Son.ReductionArme); }
            if (tMesures == null) return;
            var l = new List<string>();
            if (etat.Debut.HasValue) l.Add(QgModele5.Duree(DateTime.Now - etat.Debut.Value));
            if (temperature > 0) l.Add(Langue.F("Processeur {0} °C", Math.Round(temperature)));
            if (gpu > 0) l.Add(Langue.F("Carte graphique {0} °C", Math.Round(gpu)));
            tMesures.Text = string.Join(" · ", l.Select(x => x.Replace(' ', '\u00A0'))); tMesures.IsVisible = l.Count > 0;
        }

        private Control BoutonJouer(bool petit, string texte, bool triangle)
        {
            var contenu = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (triangle) contenu.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M2 2 L21 13 L2 24 Z"), Fill = Brushes.White, Stroke = Brushes.White, StrokeThickness = 3.5, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center });
            contenu.Children.Add(new TextBlock { Text = texte, FontFamily = Habillage.Affichage, FontSize = triangle ? 30 : 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            var b = new Border
            {
                Child = contenu, Width = petit ? 272 : 292, Height = petit ? 64 : 76, CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Left,
                Background = Studio.Degrade(0, Magenta, Color.FromRgb(124, 92, 255)), BoxShadow = BoxShadows.Parse("0 0 30 3 #90FF2BD6"),
            };
            ToolTip.SetTip(b, Langue.T("Le mode jeu met l'alimentation sur « Performances élevées ». Rien n'est fermé. Windows demande ton autorisation. Avec Premium, « Boost auto » le lance tout seul quand un jeu s'ouvre."));
            return Clic(b, texte, Jouer);
        }

        // ---- JOUER : mode jeu, puis le jeu

        private Jeu LeJeu()
        {
            if (Exemple != null) return new Jeu { Nom = "Call of Duty", Lancer = "exemple" };
            return QgModele5.ChoisirJeu(jeux, choix);
        }
        private static string choix = "";

        private void Jouer()
        {
            if (Exemple != null) return;
            var jeu = etat.JeuOuvert != "" ? null : LeJeu();
            if (Gamer5.ModeJeuActif()) { if (jeu != null) LancerJeu(jeu); Relire(); return; }
            // autorisation refusée ou action arrêtée : le jeu n'est pas lancé, et la barre du bas dit pourquoi
            bool simulation = F.Simulation;
            Gamer5.Boost(F, () =>
            {
                Relire();
                if (jeu == null) return;
                if (simulation) { F.Statut(Langue.F("Simulation : {0} serait lancé, rien n'est modifié.", jeu.Nom), true); return; }
                if (Gamer5.ModeJeuActif()) LancerJeu(jeu);
            });
        }

        private void LancerJeu(Jeu j)
        {
            if (Exemple != null) return;
            if (F.Simulation) { F.Statut(Langue.F("Simulation : {0} serait lancé, rien n'est modifié.", j.Nom), true); return; }
            // réglage automatique : les FPS se mettent en route juste avant le jeu (autorisation de Windows), s'il reste à mesurer
            ReglageAuto5.AvantJeu(F, j, () =>
            {
                try { Programmes.Ouvrir(j.Lancer, j.Arguments == "" ? null : j.Arguments); F.Statut(Langue.F("{0} se lance…", j.Nom)); }
                catch (Exception ex) { F.Statut(Langue.T("Impossible de lancer ce jeu :") + " " + ex.Message, true); }
            });
        }

        private void ChargerJeux()
        {
            if (Exemple != null) return;
            if (jeux != null && (DateTime.Now - jeuxLus).TotalHours < 1) return;
            Task.Run(() =>
            {
                string c = ""; try { c = Parametres.Lire().JeuQg; } catch { }
                List<Jeu> l; try { l = DetectionJeux.Lister(); } catch { l = new List<Jeu>(); }
                return Tuple.Create(l, c);
            }).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (t.IsFaulted) return; jeux = t.Result.Item1; choix = t.Result.Item2; jeuxLus = DateTime.Now; signature = ""; Montrer(); }));
        }

        private void ChoisirJeu()
        {
            var actuel = LeJeu();
            var s = new StackPanel { Spacing = 8 };
            FenetreInterieure fen = null;
            foreach (var j in (jeux ?? new List<Jeu>()).Where(x => x.Lancer != ""))
            {
                var jj = j; bool pris = actuel != null && actuel.Nom == j.Nom;
                var P = Habillage.P;
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                g.Children.Add(T(j.Nom, 14.5, P.Texte, true));
                var plate = T(j.Plateforme, 13, P.Discret); Grid.SetColumn(plate, 1); g.Children.Add(plate);
                s.Children.Add(Clic(new Border { Child = g, Padding = new Thickness(16, 12), CornerRadius = new CornerRadius(12), Background = Habillage.Pinceau(P.CarteSurvol), BorderBrush = Habillage.Pinceau(pris ? P.Accent : P.Bordure), BorderThickness = new Thickness(pris ? 2 : 1) }, j.Nom, () =>
                {
                    choix = jj.Nom; F.EnregistrerReglage(r => r.JeuQg = jj.Nom);
                    signature = ""; Montrer(); if (fen != null) fen.Fermer();
                }));
            }
            fen = F.Ouvrir(Langue.T("Quel jeu lance JOUER ?"), s, 560);
        }

        // ============================================================ Velox Studio et Pas boostés

        private readonly StackPanel zoneStudio = new StackPanel { Spacing = 10 }, zonePas = new StackPanel { Spacing = 11 };

        private Control Cartes()
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
            var a = Carte(zoneStudio, true); var b = Carte(zonePas, false);
            Grid.SetColumn(b, 2); g.Children.Add(a); g.Children.Add(b);
            return g;
        }

        private static Grid Entete(string titre, Control droite)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 30 };
            g.Children.Add(Titre(titre));
            if (droite != null) { Grid.SetColumn(droite, 1); g.Children.Add(droite); }
            return g;
        }

        private static Control Pastille(string texte, Color c)
        {
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center, Children = { new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Habillage.Pinceau(c), VerticalAlignment = VerticalAlignment.Center }, T(texte, 13, c, true) } };
        }

        private void RemplirStudio()
        {
            var P = Habillage.P;
            zoneStudio.Children.Clear();
            var e = etat.Studio;
            if (!etat.Premium)
            {
                zoneStudio.Children.Add(Entete(NomStudio.Nom, null));
                zoneStudio.Children.Add(T(Langue.T("Une sortie audio à choisir dans ton jeu, pour que Velox travaille son son."), 13.5, P.Discret));
                zoneStudio.Children.Add(T(Langue.T("Inclus dans Premium"), 13.5, P.Texte, true));
                return;
            }
            bool bon = e == AudioJeu5.EtatStudio.Branche || e == AudioJeu5.EtatStudio.SonNormal;
            zoneStudio.Children.Add(Entete(NomStudio.Nom, Pastille(Langue.T(e == AudioJeu5.EtatStudio.Branche ? "Branché" : e == AudioJeu5.EtatStudio.SonNormal ? "Branché, son normal" : e == AudioJeu5.EtatStudio.Debranche ? "Débranché" : "À installer"),
                e == AudioJeu5.EtatStudio.Branche ? P.Vert : e == AudioJeu5.EtatStudio.SonNormal ? P.Accent2 : P.Orange)));
            if (bon)
            {
                zoneStudio.Children.Add(T(Langue.T("Dans le menu audio de ton jeu, choisis :"), 13.5, P.Discret));
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var nom = T(etat.NomStudio, 14, Blanc, true); nom.TextWrapping = TextWrapping.NoWrap; nom.TextTrimming = TextTrimming.CharacterEllipsis;
                var coche = new Icone5 { Cle = "Coche", Couleur = Blanc, Epaisseur = 2.4, Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(coche, 1); g.Children.Add(nom); g.Children.Add(coche);
                zoneStudio.Children.Add(new Border { Child = g, Padding = new Thickness(14, 11), CornerRadius = new CornerRadius(12), Background = Degrade() });
            }
            else zoneStudio.Children.Add(T(Langue.T(e == AudioJeu5.EtatStudio.SansCable ? "Il faut VB-Cable (gratuit). Le Studio son te guide pour l'installer." : e == AudioJeu5.EtatStudio.ANommer ? "Encore un clic dans le Studio son, et tes jeux affichent ce nom." : "Un jeu réglé dessus n'a pas de son. Rebranche-le dans le Studio son."), 13.5, P.Discret));
            zoneStudio.Children.Add(Lien(Langue.T("Ouvrir le Studio son"), P.Accent, () => F.Afficher("Audio", true)));
        }

        private void RemplirPas()
        {
            var P = Habillage.P;
            zonePas.Children.Clear();
            if (!etat.Premium)
            {
                zonePas.Children.Add(Entete(Langue.T("Pas boostés"), null));
                zonePas.Children.Add(T(Langue.T("Les pas remontent, les explosions restent tenues."), 13.5, P.Discret));
                var b = new BoutonNoyau("Découvrir Premium", true, 0, 42) { TaillePolice = 14, HorizontalAlignment = HorizontalAlignment.Left };
                b.Clic += () => F.Afficher("Premium", true);
                zonePas.Children.Add(b);
                return;
            }
            var m = etat.Moteur; bool actif = m.Actif;
            // interrupteur
            var rond = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Brushes.White, HorizontalAlignment = actif ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            var inter = new Border { Child = rond, Width = 54, Height = 30, Padding = new Thickness(3), CornerRadius = new CornerRadius(15), Background = actif ? Degrade() : Habillage.Pinceau(P.Discret, 110), IsEnabled = !occupePas };
            Clic(inter, Langue.T(actif ? "Couper Pas boostés" : "Allumer Pas boostés"), () =>
            {
                if (occupePas) return;
                occupePas = true; signature = ""; Montrer();
                AudioJeu5.BasculerDepuisQg(F, !actif, () => { occupePas = false; sortiesLues = DateTime.MinValue; signature = ""; Montrer(); Relire(); });
            });
            zonePas.Children.Add(Entete(Langue.T("Pas boostés"), inter));
            int force, arme, style; bool mesPas; m.Effectifs(etat.Son.Marche ? etat.Son.JeuCle : "", out force, out arme, out style, out mesPas);
            var forces = new UniformGrid { Columns = MoteurSon.Niveaux.Length, Margin = new Thickness(-3, 0) };
            foreach (var n in MoteurSon.Niveaux) { var nn = n; forces.Children.Add(Choix(Langue.T(n.Item1), n.Item2 == force, 40, () => Regler(nn.Item2, null))); }
            var ligne = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 0, -3, 0) };
            var t = TextePas(true, m, etat.Son);
            var detail = T(occupePas ? Langue.T("Un instant…") : !actif ? Langue.T("Coupé. L'interrupteur l'allume.") : t.Item2, 13, !actif || t.Item3 ? P.Discret : P.Orange); detail.MaxLines = 2; detail.TextTrimming = TextTrimming.CharacterEllipsis; detail.Margin = new Thickness(0, 0, 10, 0); if (actif) ToolTip.SetTip(detail, t.Item2);
            ligne.Children.Add(detail);
            var net = Choix(Langue.T("Net"), style == 0, 34, () => Regler(null, 0)); var puissant = Choix(Langue.T("Puissant"), style == 1, 34, () => Regler(null, 1));
            Grid.SetColumn(net, 1); Grid.SetColumn(puissant, 2); ligne.Children.Add(net); ligne.Children.Add(puissant);
            forces.Opacity = net.Opacity = puissant.Opacity = actif ? 1 : 0.55;
            zonePas.Children.Add(forces); zonePas.Children.Add(ligne);
        }

        private static Border Choix(string texte, bool pris, double hauteur, Action clic)
        {
            var P = Habillage.P;
            var t = T(texte, 13.5, pris ? Blanc : P.Texte, true); t.TextWrapping = TextWrapping.NoWrap; t.HorizontalAlignment = HorizontalAlignment.Center;
            return Clic(new Border { Child = t, Height = hauteur, Padding = new Thickness(hauteur < 40 ? 14 : 4, 0), Margin = new Thickness(3, 0), CornerRadius = new CornerRadius(12), Background = pris ? Degrade() : Habillage.Pinceau(P.CarteSurvol), BorderBrush = Habillage.Pinceau(pris ? P.Accent : P.Bordure), BorderThickness = new Thickness(1) },
                texte + (pris ? " ✔" : ""), () => { if (!pris) clic(); });
        }

        private void Regler(int? force, int? style) { if (AudioJeu5.ReglerDepuisQg(F, force, style)) Relire(); }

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

        // ============================================================ progression

        private readonly Embleme embleme = new Embleme { Width = 42, Height = 48, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock tNiveau = T("", 13.5, Habillage.P.Texte, true), tXp = T("", 13, Habillage.P.Discret), tDefis = T("", 13.5, Habillage.P.Texte, true), tDefi = T("", 13, Habillage.P.Discret), tSerie = new TextBlock { FontFamily = Habillage.Affichage, FontSize = 17, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        private readonly Flamme flamme = new Flamme { Width = 18, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        private readonly ColumnDefinitions partsXp = new ColumnDefinitions("0*,1*");
        private StackPanel defis, serie; private double avancement; private int nbSucces, nbTotal;

        private Control Progression()
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
            g.Children.Add(embleme);
            tNiveau.TextWrapping = tXp.TextWrapping = TextWrapping.NoWrap;
            var textes = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            tNiveau.TextTrimming = TextTrimming.CharacterEllipsis; tXp.Margin = new Thickness(10, 0, 0, 0);
            textes.Children.Add(tNiveau); Grid.SetColumn(tXp, 1); textes.Children.Add(tXp);
            var barre = new Grid { ColumnDefinitions = partsXp };
            barre.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Degrade() });
            var niveau = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 22, 0), Children = { textes, new Border { Height = 8, CornerRadius = new CornerRadius(4), ClipToBounds = true, Background = Habillage.Pinceau(P.Discret, 55), Child = barre } } };
            Grid.SetColumn(niveau, 1); g.Children.Add(niveau);
            tDefi.MaxWidth = 230; tDefi.MaxLines = 2; tDefi.TextTrimming = TextTrimming.CharacterEllipsis;
            defis = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0), Background = Brushes.Transparent, Children = { tDefis, tDefi } };
            Grid.SetColumn(defis, 2); g.Children.Add(defis);
            tSerie.Foreground = Habillage.Pinceau(P.Orange);
            serie = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Children = { flamme, tSerie } };
            Grid.SetColumn(serie, 3); g.Children.Add(serie);
            var c = Carte(g, false); c.Padding = new Thickness(20, 14);
            return c;
        }

        private void Afficher(ProgressionJeu p)
        {
            tNiveau.Text = Langue.F("Niveau {0} · {1}", p.Niveau, Langue.T(p.Titre));
            ToolTip.SetTip(tNiveau, p.Rang.NiveauSuivant > 0 ? Langue.F("{0} au niveau {1}", Langue.T(RangsJeu.Rangs[p.Rang.Palier + 1]), p.Rang.NiveauSuivant) : null);
            embleme.Palier = p.Rang.Palier; embleme.Niveau = p.Niveau; embleme.InvalidateVisual();
            tXp.Text = p.Xp + " / " + p.XpSuivant + " XP";
            nbSucces = p.Succes.Count(s => s.Obtenu); nbTotal = p.Succes.Count;
            int faits = p.DefisDuJour.Count(x => x.Fait);
            tDefis.Text = Langue.F("Défis du jour : {0} sur {1}", faits, p.DefisDuJour.Count);
            var suivant = p.DefisDuJour.FirstOrDefault(x => !x.Fait);
            tDefi.Text = suivant == null ? Langue.T("Tous réussis. À demain !") : Langue.T(suivant.Nom) + ", +" + suivant.Xp + " XP";
            ToolTip.SetTip(defis, string.Join("\n", p.DefisDuJour.Select(d => (d.Fait ? "✔ " : "· ") + Langue.T(d.Nom) + "  +" + d.Xp + " XP")) + "\n" + Langue.T("Trois nouveaux défis chaque jour : +30 XP chacun, +50 XP si tu réussis les trois."));
            tSerie.Text = Langue.F(p.Serie == 1 ? "{0} jour" : "{0} jours", p.Serie); flamme.Allumee = p.Serie > 0; flamme.InvalidateVisual();
            ToolTip.SetTip(serie, Langue.F("record : {0}", p.MeilleureSerie) + "\n" + Langue.T("Ouvre Velox ou fais un nettoyage chaque jour pour garder ta série : +5 XP par jour."));
            try { Gamer5.AnnoncerNouveautes(F, p); } catch (Exception ex) { JournalDemarrage.Erreur("annonce des succès", ex); }
            // la barre se remplit en douceur
            double cible = Math.Max(0, Math.Min(1, p.Avancement)), depart = avancement; long t0 = Horloge.Maintenant;
            Horloge.Lancer(t =>
            {
                double k = Math.Min(1, (t - t0) / 900.0);
                avancement = depart + (cible - depart) * Habillage.Douce(k);
                partsXp[0].Width = new GridLength(avancement, GridUnitType.Star); partsXp[1].Width = new GridLength(1 - avancement, GridUnitType.Star);
                return k < 1;
            });
        }

        private void ChargerProgression()
        {
            if (Exemple != null) { Afficher(Exemple); return; }
            Task.Run(() => Succes.Calculer()).ContinueWith(t => { if (!t.IsFaulted) Dispatcher.UIThread.Post(() => Afficher(t.Result)); });
        }

        // ============================================================ menu « Outils de jeu »

        private Panel menu;

        internal void OuvrirMenu()
        {
            if (menu != null) { FermerMenu(); return; }
            var hote = F.Content as Visual; if (hote == null) return;
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,14,Auto,14,Auto") };
            var premier = new List<Border>();
            Action<int, string, Border[]> groupe = (col, nom, lignes) =>
            {
                var t = T(Langue.T(nom), 13.5, P.Accent, true); t.Margin = new Thickness(10, 0, 0, 6);
                var s = new StackPanel { Children = { t } };
                foreach (var l in lignes) { s.Children.Add(l); premier.Add(l); }
                Grid.SetColumn(s, col); g.Children.Add(s);
            };
            bool premium = etat.Premium;
            Func<bool, string> ouiNon = v => Langue.T(v ? "Oui" : "Non");
            groupe(0, "Préparer", new[]
            {
                Outil("Réglage automatique", () => premium ? ouiNon(Exemple == null && ReglageAuto5.Actif) : "PRO", "Premium : Velox essaie plusieurs réglages pendant tes vraies parties, mesure les FPS et le son, et garde le meilleur.", () => ReglageAuto5.Ouvrir(F)),
                Outil("Réglages des jeux", null, null, () => F.OuvrirOutil("reglagesjeux")),
                Outil("Diagnostic sur 100", null, "Windows, disque, pilotes, réseau, son et chaleur : une note sur 100 pour jouer, et un bouton pour chaque correction.", () => DiagnosticJeu5.Ouvrir(F)),
                Outil("Preuve en FPS", null, null, () => F.OuvrirOutil("fps")),
                Outil("Boîte noire", premium ? null : (Func<string>)(() => "PRO"), "Premium : pendant les FPS en direct, Velox enregistre ta partie et t'explique chaque saccade. Ici, le rapport de tes dernières parties.", () => BoiteNoire5.Ouvrir(F)),
            });
            Border overlay = null, fps = null, auto = null, sons = null;
            overlay = Outil("Overlay", () => ouiNon(Exemple == null && Overlay5.Ouvert), "Processeur, carte graphique et mémoire par-dessus tes jeux. Ctrl+Alt+O pour l'afficher ou le cacher, même en jeu. Ctrl+Alt+M pour le glisser où tu veux à la souris. Clic droit : changer de coin de l'écran.", () => { Overlay5.Basculer(F, false); MajEtat(overlay); }, true);
            overlay.PointerPressed += (o, e) => { if (e.GetCurrentPoint(overlay).Properties.IsRightButtonPressed) Overlay5.ChangerCoin(F); };
            fps = Outil("FPS en direct", () => premium ? ouiNon(Fps.DirectActif) : "PRO", "Premium : le nombre d'images par seconde de ton jeu, en direct dans l'overlay. Windows demande une autorisation au démarrage.", () => { if (!premium) FermerMenu(); Overlay5.BasculerFps(F, a => MajEtat(fps)); }, true);
            auto = Outil("Boost auto", () => premium ? ouiNon(Exemple == null && BoostAuto5.Disponible(ReglagesGardien.Lire())) : "PRO", "Premium : le BOOST se lance tout seul quelques secondes après l'ouverture d'un jeu et s'arrête quand tu le fermes, même Velox fermé (par le gardien).", () => { BasculerAuto(); MajEtat(auto); }, true);
            sons = Outil("Sons", () => ouiNon(Sons5.Actifs), "Petits sons au BOOST et quand un succès se débloque.", () =>
            {
                Sons5.Actifs = !Sons5.Actifs; bool v = Sons5.Actifs; F.EnregistrerReglage(r => r.SonsGamer = v); if (v) Sons5.Succes(); MajEtat(sons);
            }, true);
            groupe(2, "Pendant la partie", new[] { overlay, fps, auto,
                Outil("Autopilote", () => premium ? ouiNon(Autopilote5.Actif) : "PRO", "Premium : Velox essaie des réglages sur tes vraies parties et garde seulement ceux qui marchent sur ton PC, preuve à l'appui.", () => Autopilote5.Ouvrir(F)), sons });
            groupe(4, "Ton profil", new[]
            {
                Outil("Succès", () => nbTotal > 0 ? nbSucces + " / " + nbTotal : "", null, () => Succes5.Ouvrir(F)),
                Outil("Carte de joueur", null, "Ta carte de joueur à partager (image)", () => Progression5.OuvrirCarte(F)),
                Outil("Partager sur Discord", null, "Copie ton code de joueur et ouvre le Discord de Velox : tape /score dans #tes-captures et colle-le pour afficher ton rang.", () => Progression5.PartagerDiscord(F)),
            });
            var p = bOutils.TranslatePoint(new Point(bOutils.Bounds.Width, bOutils.Bounds.Height + 8), hote) ?? new Point(0, 0);
            var carte = new Border
            {
                Child = g, Padding = new Thickness(12, 18, 12, 14), CornerRadius = new CornerRadius(Habillage.Arrondi ? 20 : 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8, p.Y, Math.Max(8, hote.Bounds.Width - p.X), 8), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Accent2, 190), BorderThickness = new Thickness(1), BoxShadow = BoxShadows.Parse("0 18 50 0 #90000000"),
            };
            carte.PointerPressed += (o, e) => e.Handled = true;
            menu = new Panel { Background = Brushes.Transparent, Children = { carte } };
            KeyboardNavigation.SetTabNavigation(menu, KeyboardNavigationMode.Cycle);
            menu.PointerPressed += (o, e) => { e.Handled = true; FermerMenu(); };
            menu.KeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; FermerMenu(); bOutils.Focus(); } };
            // fenêtre redimensionnée : le menu ne serait plus sous son bouton
            var taille = hote.Bounds.Size;
            menu.SizeChanged += (o, e) => { if (menu == o && (Math.Abs(e.NewSize.Width - taille.Width) > 1 || Math.Abs(e.NewSize.Height - taille.Height) > 1)) Dispatcher.UIThread.Post(FermerMenu); };
            F.AjouterCalque(menu);
            premier[0].Focus();
        }

        internal void FermerMenu() { if (menu == null) return; var m = menu; menu = null; F.RetirerCalque(m); }

        /// <summary>Une ligne du menu. « reste » : le menu reste ouvert (réglage oui / non).</summary>
        private Border Outil(string nom, Func<string> etatLigne, string bulle, Action clic, bool reste = false)
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var t = T(Langue.T(nom), 14, P.Texte); t.TextWrapping = TextWrapping.NoWrap; g.Children.Add(t);
            var te = T("", 13, P.Discret, true); te.Margin = new Thickness(14, 0, 0, 0); Grid.SetColumn(te, 1); g.Children.Add(te);
            var b = new Border { Child = g, Height = 40, Padding = new Thickness(10, 0), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Tag = Tuple.Create(te, etatLigne) };
            if (bulle != null) ToolTip.SetTip(b, Langue.T(bulle));
            Clic(b, Langue.T(nom), () => { if (!reste) FermerMenu(); clic(); });
            b.PointerEntered += (o, e) => { b.Opacity = 1; b.Background = Habillage.Pinceau(P.Accent2, P.Sombre ? 45 : 26); };
            b.PointerExited += (o, e) => b.Background = Brushes.Transparent;
            MajEtat(b);
            return b;
        }

        private static void MajEtat(Border ligne)
        {
            var x = ligne == null ? null : ligne.Tag as Tuple<TextBlock, Func<string>>;
            if (x == null || x.Item2 == null) return;
            string v; try { v = x.Item2(); } catch { v = ""; }
            x.Item1.Text = v; x.Item1.Foreground = Habillage.Pinceau(v == Langue.T("Oui") ? Habillage.P.Vert : v == "PRO" ? Habillage.P.Accent2 : Habillage.P.Discret);
            AutomationProperties.SetHelpText(ligne, v);
        }

        private void BasculerAuto()
        {
            if (!Licence.Premium) { FermerMenu(); F.Afficher("Premium", true); return; }
            bool v = !BoostAuto5.Disponible(ReglagesGardien.Lire());
            OutilsPremium2.Regler(x => x.ModeJeuAuto = v);
            // le gardien fait le travail : allumé s'il ne l'était pas
            if (v && !ReglagesGardien.Lire().Actif) { string err = Gardien.Activer(); if (err != "") F.Statut(Langue.T("Gardien : ") + Langue.T(err), true); }
        }

        // ============================================================ lecture de l'état

        private void Relire() { tour = 0; Lire(); }

        /// <summary>Relit l'état (fichiers, mémoire partagée, sorties de Windows) hors du fil de l'interface.</summary>
        private void Lire()
        {
            if (Exemple != null) { etat = EtatExemple(); Montrer(); return; }
            if (lecture) return;
            lecture = true;
            bool chercherJeu = tour++ % 3 == 0;   // programmes ouverts : toutes les 6 secondes
            string avant = etat.JeuOuvert;
            Task.Run(() =>
            {
                var e = new Etat { Premium = Licence.Premium, ModeJeu = Gamer5.ModeJeuActif(), JeuOuvert = avant, Moteur = MoteurSon.Lire() };
                if (e.Moteur.Tourne) e.Son = MoteurSon.LireEtat() ?? e.Son;
                if (e.Son.Marche && e.Son.Jeu && AudioJeu5.NomJeuCle(e.Son.JeuCle) != "") e.JeuOuvert = AudioJeu5.NomJeuCle(e.Son.JeuCle);
                else if (chercherJeu) { try { e.JeuOuvert = ModeJeuAuto.JeuEnCours() ?? ""; } catch { e.JeuOuvert = ""; } }
                if (e.ModeJeu) { try { e.Debut = SessionJeu5.Debut(); } catch { } }
                if (e.Premium)
                {
                    if (sorties == null || (DateTime.Now - sortiesLues).TotalSeconds > 30)
                    {
                        try { var w = AudioWindows.Lister(); sorties = new ReleveAudioJeu { Windows = w, Cables = MoteurSon.Cables(w) }; sortiesLues = DateTime.Now; }
                        catch { sorties = sorties ?? new ReleveAudioJeu(); }
                    }
                    var s = sorties;
                    Completer(e, new ReleveAudioJeu { Windows = s.Windows, Cables = s.Cables, Moteur = e.Moteur });
                }
                return e;
            }).ContinueWith(t => Dispatcher.UIThread.Post(() => { lecture = false; if (t.IsFaulted) return; etat = t.Result; Montrer(); }));
        }

        private static void Completer(Etat e, ReleveAudioJeu v)
        {
            e.Studio = AudioJeu5.LireStudio(v);
            var w = v.Cables.Count == 0 ? null : v.Windows.FirstOrDefault(x => x.Id == v.Cables[0].Sortie);
            e.NomStudio = w != null ? w.Nom : NomStudio.Nom;
        }

        private static Etat EtatExemple()
        {
            var e = new Etat { Premium = !ExempleGratuit, ModeJeu = ExempleMoment != QgModele5.Moment.Avant };
            var x = AudioJeu5.Exemple;
            if (x != null) { e.Moteur = x.Moteur; Completer(e, x); }
            if (ExempleMoment == QgModele5.Moment.EnPartie) { e.JeuOuvert = "Call of Duty / Warzone"; e.Debut = DateTime.Now.AddMinutes(-42); if (x != null) e.Son = x.MoteurEtat; }
            return e;
        }

        /// <summary>Redessine seulement si quelque chose de visible a changé.</summary>
        private void Montrer()
        {
            var m = etat.Moteur; var s = etat.Son; var jeu = LeJeu(); var point = QgModele5.ARegler(temperature, gpu, memoire, moisPilote, indice);
            string sig = string.Join("|", new object[] { etat.Premium, etat.ModeJeu, etat.JeuOuvert, jeu != null ? jeu.Nom : "", jeux == null, etat.Studio, etat.NomStudio, m.Actif, m.Relais, m.Force, m.Style, m.ParJeuActif, s.Marche, s.Jeu, s.JeuCle, s.Erreur, occupePas,
                point != null ? point.Texte : "", string.Join(",", m.ReglageDuJeu(s.Marche ? s.JeuCle : "") ?? new int[0]) });
            Chiffres();
            if (sig == signature) return;
            string cartes = signatureCartes;
            signatureCartes = string.Join("|", new object[] { etat.Premium, etat.Studio, etat.NomStudio, m.Actif, m.Relais, m.Force, m.Style, m.ParJeuActif, s.Marche, s.Jeu, s.JeuCle, s.Erreur, occupePas, string.Join(",", m.ReglageDuJeu(s.Marche ? s.JeuCle : "") ?? new int[0]) });
            bool force = signature == ""; signature = sig;
            RemplirScene();
            // les cartes ne sont refaites que si elles changent : un clic ou le clavier n'est pas interrompu par une mesure
            if (force || cartes != signatureCartes) { RemplirStudio(); RemplirPas(); }
        }
        private string signatureCartes = "";

        /// <summary>(captures) Ce qui sort de son cadre : la colonne de la scène, et les textes coupés des cartes.</summary>
        internal IEnumerable<string> Debordements()
        {
            colonne.Measure(new Size(colonne.Width + 28, double.PositiveInfinity));
            if (colonne.DesiredSize.Height > scene.Height - 8) yield return "scène (" + Math.Round(colonne.DesiredSize.Height) + " px sur " + scene.Height + ")";
            foreach (var t in this.GetVisualDescendants().OfType<TextBlock>().Where(x => x.IsEffectivelyVisible && !string.IsNullOrEmpty(x.Text) && !x.GetVisualAncestors().Contains(colonne)))
            {
                var p = t.TranslatePoint(new Point(t.Bounds.Width, 0), this);
                if (p.HasValue && p.Value.X > Bounds.Width + 1) yield return t.Text;
                else if (t.TextLayout.TextLines.Any(x => x.HasCollapsed)) yield return "coupé : " + t.Text;
            }
        }

        /// <summary>Bilan reçu par l'accueil (indice, mémoire, température).</summary>
        public void MajBilan(Bilan b)
        {
            if (b == null) return;
            indice = b.Score;
            if (Exemple != null) gpu = 63;
            if (b.Memoire >= 0) memoire = b.Memoire;
            if (b.Temperature > 0) temperature = b.Temperature;
            Montrer();
        }

        /// <summary>Mesures en direct (toutes les deux secondes).</summary>
        public void MajMesures(Mesures m)
        {
            if (m == null) return;
            double g = Exemple != null ? 63 : TemperatureGpu.Lire();
            if (g > 0) gpu = g;
            if (m.Memoire >= 0) memoire = m.Memoire;
            if (m.Temperature > 0) temperature = m.Temperature;
            Lire();
        }

        /// <summary>Âge du pilote de la carte graphique (lu au plus une fois par heure) : 4 mois ou plus = à mettre à jour.</summary>
        private void ChargerPilote()
        {
            if (Exemple != null) { moisPilote = ExemplePilote; signature = ""; Montrer(); return; }
            if (moisPiloteCache > -2 && (DateTime.Now - piloteLu).TotalHours < 1) { moisPilote = moisPiloteCache; Montrer(); return; }
            Task.Run(() =>
            {
                try
                {
                    var g = InfosPc.CartesGraphiques().FirstOrDefault(x => x.DatePilote.HasValue);
                    return g == null ? -1 : (int)Math.Floor((DateTime.Now - g.DatePilote.Value).TotalDays / 30.4);
                }
                catch { return -1; }
            }).ContinueWith(t => Dispatcher.UIThread.Post(() => { moisPiloteCache = moisPilote = t.Result; piloteLu = DateTime.Now; Montrer(); }));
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
                    c.Children.Add(new TextBlock { Text = Langue.T(x.Obtenu ? "DÉBLOQUÉ" : "VERROUILLÉ") + " · " + Langue.T(Progression5.NomRarete(x.Rarete)) + " · +" + x.Xp + "\u00A0XP", FontFamily = Habillage.Console, FontSize = 10.5, LetterSpacing = 0.5, TextWrapping = TextWrapping.Wrap, Foreground = Habillage.Pinceau(x.Obtenu ? rc : P.Discret) });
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
