// Velox 5 - Premium. Avec un abonnement ou l'essai : l'espace membre (EspaceMembre5.cs). Sans : la démo de Pas boostés, le
// prix, gratuit ou Premium ?, les outils, les questions fréquentes. Achat et activation : même service de licences que la version 4. Rien n'est payé sans le vouloir :
// l'achat se fait dans le navigateur, après avoir accepté les conditions de vente.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed partial class PagePremium5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private readonly Action surChange;

        public PagePremium5(FenetrePrincipale f)
        {
            F = f;
            Spacing = 18; Margin = new Thickness(28, 6, 28, 28);
            Construire();
            surChange = () => Dispatcher.UIThread.Post(Construire);
            AttachedToVisualTree += (s, e) => Licence.Change += surChange;
            DetachedFromVisualTree += (s, e) => { Licence.Change -= surChange; ArreterDemo(); };
        }

        private void Construire()
        {
            Children.Clear();
            tDemoPhase = null; ondeSans = ondeAvec = null;
            if (Licence.Premium)
            {
                ArreterDemo(); bDemo = null;
                ConstruireMembre();
                return;
            }
            Children.Add(EntendsLaDifference());
            Children.Add(Prix());
            Children.Add(Section("Gratuit ou Premium ?", Comparatif()));
            Children.Add(Outils());
            Children.Add(Section("Questions fréquentes", Questions()));
            Children.Add(Liens("Avant de t'abonner :"));
        }

        // ---------------------------------------------------------------- « Entends la différence » (Pas boostés)
        // La scène de DemoPas passe par le vrai traitement de Pas boostés, avec le réglage enregistré (ou celui de base) :
        // jouée sans Velox, puis avec, au même volume. Sans VB-Cable, sans Premium : c'est fait pour donner envie.
        private System.Threading.CancellationTokenSource lectureDemo;
        private DispatcherTimer minuteurDemo;
        private BoutonNoyau bDemo;
        private TextBlock tDemoPhase;

        private OndeDemo5 ondeSans, ondeAvec;

        private Control EntendsLaDifference()
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(new TextBlock { Text = Langue.T("Entends les pas avant de les voir"), FontFamily = Habillage.Affichage, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            s.Children.Add(Texte("Pas boostés remonte les pas ennemis et retient les explosions. Mets ton casque et compare, au même volume.", 14, P.Discret));
            var tPas = Chiffre("…", OndeDemo5.Pas); var tExplosion = Chiffre("…", OndeDemo5.Explosion);
            s.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 28,
                Children = { new StackPanel { Children = { tPas, Texte("Pas ennemis", 12.5, P.Discret) } }, new StackPanel { Children = { tExplosion, Texte("Explosion", 12.5, P.Discret) } } },
            });
            bDemo = new BoutonNoyau(lectureDemo != null ? "■  Arrêter" : "▶  Écouter sans, puis avec", true, 0, 46) { TaillePolice = 15, HorizontalAlignment = HorizontalAlignment.Left };
            bDemo.Clic += BasculerDemo;
            s.Children.Add(bDemo);

            ondeSans = new OndeDemo5(Langue.T("Sans Velox")); ondeAvec = new OndeDemo5(Langue.T("Avec Pas boostés"));
            var d = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            tDemoPhase = new TextBlock { Text = "", FontFamily = Habillage.Console, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Accent), HorizontalAlignment = HorizontalAlignment.Right };
            d.Children.Add(new Grid { Children = { Texte("Sans Velox", 13.5, P.Discret, true), tDemoPhase } });
            d.Children.Add(ondeSans);
            d.Children.Add(Texte("Avec Pas boostés", 13.5, P.Texte, true));
            d.Children.Add(ondeAvec);
            var legende = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var x in new[] { Tuple.Create("Pas ennemis", OndeDemo5.Pas), Tuple.Create("Ton arme", OndeDemo5.Arme), Tuple.Create("Explosion, avec des pas dessous", OndeDemo5.Explosion) })
                legende.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(0, 0, 18, 4),
                    Children = { new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = Habillage.Pinceau(x.Item2), VerticalAlignment = VerticalAlignment.Center }, Texte(x.Item1, 12.5, P.Discret) },
                });
            d.Children.Add(legende);

            var m = MoteurSon.Lire();
            var os = ondeSans; var oa = ondeAvec;
            // la scène passe par tout le traitement du son (jusqu'à une demi-seconde) : hors du fil de l'interface, la page s'ouvre tout de suite
            Func<Tuple<DemoPas.Resultat, float[], float[]>> mesurer = () => { var r = DemoPas.Preparer(m.Force, m.Arme, m.Style); return Tuple.Create(r, EspaceMembre.Cretes(r.Sans, 180), EspaceMembre.Cretes(r.Avec, 180)); };
            Action<Tuple<DemoPas.Resultat, float[], float[]>> montrer = r =>
            {
                tPas.Text = Decibels(r.Item1.GainPas); tExplosion.Text = Decibels(r.Item1.GainExplosion);
                os.Cretes = r.Item2; oa.Cretes = r.Item3;
            };
            if (F.Source.Immediat) montrer(mesurer());   // captures et essais : tout de suite
            else Task.Run(mesurer).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (t.IsFaulted) { tPas.Text = tExplosion.Text = "—"; JournalDemarrage.Erreur("démo de Pas boostés", t.Exception); } else montrer(t.Result); }));
            return new Border
            {
                Child = DeuxColonnes(s, d, "5*,6*", 760, 30), Padding = new Thickness(26, 22), CornerRadius = Habillage.Rayon(4),
                Background = Habillage.Pinceau(Habillage.Melanger(P.Carte, P.Accent, P.Sombre ? 0.10 : 0.04)), BorderBrush = Habillage.Pinceau(P.Accent2, 130), BorderThickness = new Thickness(1),
            };
        }

        private static string Decibels(double v) { double a = Math.Round(v); return (a > 0 ? "+" : a < 0 ? "−" : "") + Math.Abs(a).ToString("0") + " dB"; }

        private static TextBlock Chiffre(string t, Color c) { return new TextBlock { Text = t, FontFamily = Habillage.Console, FontSize = 24, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(c) }; }

        private void BasculerDemo()
        {
            if (lectureDemo != null) { ArreterDemo(); return; }
            if (!OperatingSystem.IsWindows()) { F.Statut(Langue.T("Windows uniquement."), true); return; }
            var m = MoteurSon.Lire();
            var r = DemoPas.Preparer(m.Force, m.Arme, m.Style);
            var son = DemoPas.Enchainer(r);
            // Pas boostés allumé : le son par défaut passe déjà par Velox ; la démo va directement au casque
            string sortie = MoteurSon.SortieCasque();
            var cts = new System.Threading.CancellationTokenSource(); lectureDemo = cts;
            long debut = 0;
            bDemo.Changer("■  Arrêter");
            minuteurDemo = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            minuteurDemo.Tick += (o, e) =>
            {
                if (tDemoPhase == null) return;
                long d = System.Threading.Interlocked.Read(ref debut);
                if (d == 0) { tDemoPhase.Text = ""; return; }
                double t = (Environment.TickCount64 - d) / 1000.0;
                if (ondeSans != null) ondeSans.Lecture = Math.Min(1, t / DemoPas.Duree);
                if (ondeAvec != null) ondeAvec.Lecture = Math.Max(0, Math.Min(1, (t - DemoPas.DebutAvec) / DemoPas.Duree));
                tDemoPhase.Text = t < DemoPas.Duree ? Langue.T("SANS VELOX") : t < DemoPas.DebutAvec ? "…" : Langue.T("AVEC PAS BOOSTÉS");
                tDemoPhase.Foreground = Habillage.Pinceau(t < DemoPas.Duree ? Habillage.P.Discret : Habillage.P.Accent);
            };
            minuteurDemo.Start();
            System.Threading.Tasks.Task.Run(() => MoteurSon.JouerSur(sortie, son, 2, DemoPas.Fe, cts.Token, x => System.Threading.Interlocked.Exchange(ref debut, x))).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                string err = t.IsFaulted ? (t.Exception.InnerException ?? t.Exception).Message : t.Result;
                if (!string.IsNullOrEmpty(err) && !cts.IsCancellationRequested) F.Statut(Langue.T(err), true);
                if (lectureDemo == cts) ArreterDemo();
            }));
        }

        private void ArreterDemo()
        {
            var c = lectureDemo; lectureDemo = null;
            if (c != null) { try { c.Cancel(); } catch { } }
            if (minuteurDemo != null) { minuteurDemo.Stop(); minuteurDemo = null; }
            if (tDemoPhase != null) tDemoPhase.Text = "";
            if (ondeSans != null) ondeSans.Lecture = -1;
            if (ondeAvec != null) ondeAvec.Lecture = -1;
            if (bDemo != null) bDemo.Changer("▶  Écouter sans, puis avec");
        }

        // ---------------------------------------------------------------- briques
        private static TextBlock Texte(string t, double taille, Color c, bool gras = false)
        {
            return new TextBlock { Text = Langue.T(t), FontFamily = gras ? Habillage.Affichage : Habillage.Corps, FontSize = taille, LineHeight = taille * 1.45, FontWeight = gras ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(c), TextWrapping = TextWrapping.Wrap };
        }

        private static TextBlock Titre(string t)
        {
            return new TextBlock { Text = Langue.T(t), FontFamily = Habillage.Affichage, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(Habillage.P.Texte), TextWrapping = TextWrapping.Wrap };
        }

        private static Control Section(string titre, Control contenu) { return new StackPanel { Spacing = 10, Margin = new Thickness(0, 4, 0, 0), Children = { Titre(titre), contenu } }; }

        private static Border Boite(Control c, Thickness marge)
        {
            var P = Habillage.P;
            return new Border { Child = c, Padding = marge, CornerRadius = Habillage.Rayon(4), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) };
        }

        /// <summary>Deux blocs côte à côte ; l'un sous l'autre quand la place manque.</summary>
        private static Grid DeuxColonnes(Control gauche, Control droite, string colonnes, double seuil, double ecart)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions(colonnes), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = ecart, RowSpacing = ecart * 0.7 };
            Grid.SetColumn(droite, 1); g.Children.Add(gauche); g.Children.Add(droite);
            bool cote = true;
            g.SizeChanged += (o, e) =>
            {
                bool c = e.NewSize.Width >= seuil;
                if (c == cote) return;
                cote = c;
                g.ColumnDefinitions = new ColumnDefinitions(c ? colonnes : "*");
                g.ColumnSpacing = c ? ecart : 0;
                Grid.SetColumn(droite, c ? 1 : 0); Grid.SetRow(droite, c ? 0 : 1);
            };
            return g;
        }

        /// <summary>Blocs de même largeur : « large » colonnes quand il y a la place, sinon la moitié.</summary>
        private static Control Colonnes(IEnumerable<Control> blocs, int large, double seuil)
        {
            var g = new Avalonia.Controls.Primitives.UniformGrid { Columns = large, ColumnSpacing = 12, RowSpacing = 12 };
            foreach (var b in blocs) g.Children.Add(b);
            g.SizeChanged += (o, e) => { int c = e.NewSize.Width >= seuil ? large : Math.Max(1, large / 2); if (g.Columns != c) g.Columns = c; };
            return g;
        }

        // ---------------------------------------------------------------- outils
        private sealed class OutilPremium { public string Titre, Texte; public Action Ouvrir; }
        private static OutilPremium O(string titre, string texte, Action ouvrir) { return new OutilPremium { Titre = titre, Texte = texte, Ouvrir = ouvrir }; }

        private List<Tuple<string, OutilPremium[]>> Groupes()
        {
            return new List<Tuple<string, OutilPremium[]>>
            {
                Tuple.Create("En jeu", new[]
                {
                    O("Studio son", "Le Studio son : entends les pas et les recharges dans Call of Duty / Warzone. Profils d'égaliseur, spectre en direct, Auto Warzone, raccourcis en plein jeu, sortie audio et Voicemeeter.", () => F.Afficher("Audio", true)),
                    O("Velox Sync", "Partage ton réglage de Pas boostés en un code à coller sur Discord, applique celui d'un pro, et découvre le classement des réglages les plus importés pour chaque jeu.", () => VeloxSync5.Ouvrir(F)),
                    O("Mode streamer", "Tu entends les pas avec Pas boostés, tes viewers entendent le son du jeu normal. Velox vérifie ce que capte OBS et peut cacher l'overlay au stream.", () => ModeStreamer5.Ouvrir(F)),
                    O("Mode jeu automatique", "Quand un jeu se lance, le PC passe en mode performances et OneDrive se met en pause. Quand le jeu se ferme, tout revient comme avant, tout seul.", () => ModeJeu5.Ouvrir(F)),
                    O("Preuve en FPS", "Mesure les images par seconde réelles de tes jeux (moyenne, 1 % et 0,1 % les plus lents) avant et après un réglage : le vrai gain, en chiffres. Et les FPS en direct dans l'overlay du profil Gamer.", () => Fps5.Ouvrir(F)),
                }),
                Tuple.Create("En continu", new[]
                {
                    O("Gardien en temps réel", "Veille sur ton PC en continu : programme ajouté au démarrage, disque presque plein (avec nettoyage léger automatique), antivirus coupé, mémoire saturée, surchauffe.", () => Gardien5.Ouvrir(F)),
                    O("Sauvegarde automatique", "Dès que ta clé USB ou ton disque externe est branché, les nouvelles photos et les documents modifiés sont copiés. Rien n'est jamais effacé de la sauvegarde.", () => Gardien5.Ouvrir(F)),
                    O("Mises à jour automatiques", "Chaque semaine, tes applications se mettent à jour par winget, l'outil officiel de Microsoft (souvent des correctifs de sécurité). Tu choisis celles à exclure.", () => MajApps5.Ouvrir(F)),
                    O("Surveillance du réseau", "Alerte quand un appareil inconnu se connecte à ta box, et liste des applications connectées à Internet en ce moment.", () => ReseauPremium5.Ouvrir(F)),
                    O("Widget de bureau", "Une petite fenêtre toujours visible en bas de l'écran : l'indice du PC, le processeur, la mémoire, la température, et un bouton « Nettoyer ».", () => Widget5.Basculer(F)),
                }),
                Tuple.Create("Trouver la panne", new[]
                {
                    O("Pourquoi mon PC ralentit ?", "L'enquêteur retrace tout ce qui a changé (applications, pilotes, mises à jour, démarrage, réglages) et le compare aux performances : il désigne le coupable.", () => Enqueteur5.Ouvrir(F)),
                    O("Velox prévient", "Compare tes parties dans le temps : FPS et chaleur de la carte graphique, avant et après chaque pilote. Si ça se dégrade, Velox te le dit et te propose de revenir au pilote d'avant.", () => Vigie5.Ouvrir(F)),
                    O("Santé prédictive", "Repère les signes qui annoncent une panne avant qu'elle arrive : erreurs du matériel et du disque, usure des SSD, batterie, chauffe. Avec la tendance.", () => Sante5.Ouvrir(F)),
                    O("Analyse des plantages", "Écrans bleus, arrêts brutaux, applications qui plantent, erreurs matérielles : la cause expliquée simplement, et quoi faire.", () => Plantages5.Ouvrir(F)),
                    O("Analyse du démarrage", "Combien de temps met ton PC à démarrer, et qui le ralentit : le pilote, le service ou le programme précis, sur les 90 derniers jours.", () => Demarrage5.Ouvrir(F)),
                    O("Mesure des performances", "Processeur, mémoire vive et disque mesurés en chiffres. Compare avant / après un réglage (EXPO, pilote, nettoyage) pour voir le vrai gain.", () => Benchmark5.Ouvrir(F)),
                    O("Santé de la batterie", "Pour les portables : usure de la batterie, nombre de cycles, autonomie réelle comparée à celle d'origine, et conseils pour la faire durer.", () => Batterie5.Ouvrir(F)),
                }),
                Tuple.Create("Pratique", new[]
                {
                    O("Assistant local", "Pose tes questions sur ton PC avec tes mots. L'IA tourne sur ton PC (Ollama) : rien ne part sur Internet.", () => Assistant5.Ouvrir(F)),
                    O("Kit de réinstallation", "Avant de réinstaller Windows ou de changer de PC : tes applications (réinstallées d'un coup), tes pilotes et tes réseaux Wi-Fi, avec un script qui remet tout en place.", () => F.LancerAction("kit")),
                    O("Photos en double", "Rafales, copies redimensionnées, photos un peu retouchées : Velox garde la meilleure et propose les autres pour la Corbeille.", () => Photos5.Ouvrir(F)),
                }),
            };
        }

        /// <summary>Les outils en quatre groupes : le nom ouvre l'outil (la fenêtre d'achat sans Premium), l'explication est dans la bulle.</summary>
        private Control Outils()
        {
            var P = Habillage.P;
            var groupes = Groupes();
            var blocs = new List<Control>();
            foreach (var g in groupes)
            {
                var s = new StackPanel();
                s.Children.Add(new TextBlock { Text = Langue.T(g.Item1), FontFamily = Habillage.Affichage, FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Sombre ? Habillage.Melanger(P.Accent2, Colors.White, 0.35) : P.Accent2), Margin = new Thickness(10, 0, 0, 5) });
                foreach (var o in g.Item2) s.Children.Add(LigneOutil(o));
                blocs.Add(Boite(s, new Thickness(8, 14, 8, 8)));
            }
            int n = groupes.Sum(g => g.Item2.Length);
            return new StackPanel { Spacing = 10, Margin = new Thickness(0, 4, 0, 0), Children = { Titre(Langue.F(Licence.Premium ? "Tes {0} outils Premium" : "Les {0} outils Premium", n)), Colonnes(blocs, 4, 860) } };
        }

        private Control LigneOutil(OutilPremium o)
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(new TextBlock { Text = Langue.T(o.Titre), FontFamily = Habillage.Corps, FontSize = 13.5, FontWeight = FontWeight.Medium, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            var favori = Favoris5.ParTitre(o.Titre == "Studio son" ? "Audio jeu" : o.Titre);
            if (favori != null) { var e = Favoris5.Etoile(F, favori.Id, 15); e.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(e, 1); g.Children.Add(e); }
            var b = new Border { Child = g, MinHeight = 38, Padding = new Thickness(10, 5, 4, 5), CornerRadius = Habillage.Rayon(2), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand), Focusable = true };
            ToolTip.SetTip(b, new TextBlock { Text = Langue.T(o.Texte), TextWrapping = TextWrapping.Wrap, MaxWidth = 320 });
            AutomationProperties.SetName(b, Langue.T(o.Titre)); AutomationProperties.SetHelpText(b, Langue.T(o.Texte));
            AutomationProperties.SetControlTypeOverride(b, Avalonia.Automation.Peers.AutomationControlType.Button);
            Action ouvrir = () =>
            {
                if (!Licence.Premium) { Achat5.Ouvrir(F); return; }
                try { o.Ouvrir(); } catch (Exception ex) { JournalDemarrage.Erreur("outil Premium " + o.Titre, ex); F.Statut(Langue.T("Une erreur s'est produite :") + " " + ex.Message, true); }
            };
            b.PointerEntered += (s, e) => b.Background = Habillage.Pinceau(P.CarteSurvol);
            b.PointerExited += (s, e) => b.Background = Brushes.Transparent;
            b.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left && new Rect(b.Bounds.Size).Contains(e.GetPosition(b))) ouvrir(); };
            b.KeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Space) { e.Handled = true; ouvrir(); } };
            b.GotFocus += (s, e) => { if (e.NavigationMethod != NavigationMethod.Pointer) b.BorderBrush = Habillage.Pinceau(P.Accent); };
            b.LostFocus += (s, e) => b.BorderBrush = Brushes.Transparent;
            return b;
        }

        // ---------------------------------------------------------------- sans abonnement
        private Control Prix()
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            var ligne = new WrapPanel { Orientation = Orientation.Horizontal };
            ligne.Children.Add(new TextBlock { Text = Boutique.Prix, FontFamily = Habillage.Affichage, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Texte), Margin = new Thickness(0, 0, 10, 0) });
            var t = Texte("", 13.5, P.Texte); t.Text = Langue.F("TTC par mois, sans engagement, sur {0} PC", Boutique.NombrePc); t.VerticalAlignment = VerticalAlignment.Center;
            ligne.Children.Add(t);
            s.Children.Add(ligne);
            s.Children.Add(Texte("Paiement par Stripe. Satisfait ou remboursé pendant 14 jours. Ni publicité, ni pistage.", 12.5, P.Discret));
            if (!Licence.EssaiDisponible) s.Children.Add(Texte("Ton essai gratuit est terminé : merci de l'avoir essayé !", 12.5, P.Discret));
            if (Licence.Remarque != "") s.Children.Add(Texte(Licence.Remarque, 13, P.Orange));

            var boutons = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (Licence.EssaiDisponible) boutons.Children.Add(Bouton("Essayer gratuitement 7 jours", true, () => Achat5.LancerEssai(F)));
            boutons.Children.Add(Bouton("S'abonner", !Licence.EssaiDisponible, () => Achat5.Ouvrir(F)));
            boutons.Children.Add(Bouton("J'ai une clé", false, () => Achat5.Ouvrir(F, true)));
            var b = Boite(DeuxColonnes(s, boutons, "*,Auto", 780, 20), new Thickness(22, 16));
            b.BorderBrush = Habillage.Pinceau(P.Accent, 130);
            return b;
        }

        private static BoutonNoyau Bouton(string t, bool principal, Action clic)
        {
            var b = new BoutonNoyau(t, principal, 0, 42) { TaillePolice = 14, Margin = new Thickness(0, 3, 10, 3) };
            b.Clic += clic;
            return b;
        }

        private static Control Questions()
        {
            var P = Habillage.P;
            var blocs = new List<Control>();
            foreach (var q in new[]
            {
                new[] { "Et si ça ne me convient pas ?", "Essaie d'abord gratuitement 7 jours. Après l'achat, tu es satisfait ou remboursé pendant 14 jours, sans justification." },
                new[] { "Est-ce un abonnement ?", Langue.F("Oui : {0} par mois, sans engagement. Tu arrêtes quand tu veux (lien dans l'e-mail de Stripe) ; Premium reste actif jusqu'à la fin du mois payé. Si tu as acheté Premium en une fois avant, il reste à vie.", Boutique.Prix) },
                new[] { "Sur combien de PC ?", Langue.F("{0} en même temps. Avant de donner un PC, « Ma licence » libère sa place.", Boutique.NombrePc) },
                new[] { "Faut-il Internet ?", "Pour activer la clé, puis une petite vérification par semaine. Sans Internet, Premium reste actif 45 jours." },
                new[] { "Qu'est-ce qui reste gratuit ?", "Tout le reste : nettoyage, sécurité, mises à jour, sauvegarde, jeux, aide à distance." },
            })
                blocs.Add(new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 14, 4), Children = { Texte(q[0], 14, P.Texte, true), Texte(q[1], 13, P.Discret) } });
            return Colonnes(blocs, 2, 620);
        }

        private Control Liens(string intro)
        {
            var w = new WrapPanel { Orientation = Orientation.Horizontal };
            var t = Texte(intro, 13, Habillage.P.Discret); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 12, 6); w.Children.Add(t);
            var aide = new BoutonNoyau("Aide", false, 0, 30) { TaillePolice = 12.5, Margin = new Thickness(0, 0, 8, 6) };
            aide.Clic += () => F.Afficher("Assistance", true);
            w.Children.Add(aide);
            foreach (var kv in DocumentsLegaux.Liste)
            {
                string cle = kv.Key;
                var b = new BoutonNoyau(Langue.T(kv.Value), false, 0, 30) { TaillePolice = 12.5, Margin = new Thickness(0, 0, 8, 6) };
                b.Clic += () => PageReglages5.Legal5(F, cle);
                w.Children.Add(b);
            }
            return w;
        }

        private static Control Comparatif()
        {
            var P = Habillage.P;
            string[][] lignes =
            {
                new[] { "Son", "Écouter la démo, voir le classement Velox Sync", "1" },
                new[] { "", "Pas boostés : pas remontés, explosions retenues", "0" },
                new[] { "", "Studio son : égaliseur, profils, un réglage par jeu", "0" },
                new[] { "", "Réécouter ma mort : les 30 dernières secondes, sans et avec Velox", "0" },
                new[] { "", "Appliquer le réglage d'un autre joueur (Velox Sync)", "0" },
                new[] { "", "Mode streamer : son normal pour tes viewers", "0" },
                new[] { "Jeu", "Mode jeu, overlay, profil Gamer", "1" },
                new[] { "", "Mode jeu automatique, FPS en direct", "0" },
                new[] { "PC", "Nettoyage, sécurité, mises à jour, pilotes", "1" },
                new[] { "", "Gardien, sauvegarde automatique", "0" },
                new[] { "", "Analyse des plantages, du démarrage, des ralentissements", "0" },
            };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("76,*,100,110") };
            for (int i = 0; i <= lignes.Length; i++) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            // colonne Premium mise en valeur
            var fond = new Border { Background = Habillage.Pinceau(P.Accent, P.Sombre ? 36 : 18) };
            Grid.SetColumn(fond, 3); Grid.SetRowSpan(fond, lignes.Length + 1); g.Children.Add(fond);
            var tg = Texte("Gratuit", 13, P.Discret, true); tg.HorizontalAlignment = HorizontalAlignment.Center; tg.Margin = new Thickness(0, 11);
            Grid.SetColumn(tg, 2); g.Children.Add(tg);
            var tp = Texte("Premium", 13, P.Texte, true); tp.HorizontalAlignment = HorizontalAlignment.Center; tp.Margin = new Thickness(0, 11);
            Grid.SetColumn(tp, 3); g.Children.Add(tp);
            for (int i = 0; i < lignes.Length; i++)
            {
                bool groupe = lignes[i][0] != "";
                var sep = new Border { Height = 1, Background = Habillage.Pinceau(P.Bordure), VerticalAlignment = VerticalAlignment.Top };
                Grid.SetRow(sep, i + 1); Grid.SetColumn(sep, groupe ? 0 : 1); Grid.SetColumnSpan(sep, groupe ? 4 : 3); g.Children.Add(sep);
                if (groupe)
                {
                    var tt = Texte(lignes[i][0], 13.5, P.Sombre ? Habillage.Melanger(P.Accent2, Colors.White, 0.35) : P.Accent2, true); tt.Margin = new Thickness(18, 9, 0, 0);
                    Grid.SetRow(tt, i + 1); g.Children.Add(tt);
                }
                var t = Texte(lignes[i][1], 13.5, P.Texte); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 9, 12, 9);
                Grid.SetRow(t, i + 1); Grid.SetColumn(t, 1); g.Children.Add(t);
                for (int c = 2; c <= 3; c++)
                {
                    bool oui = c == 3 || lignes[i][2] == "1";
                    var m = new TextBlock { Text = oui ? "✔" : "—", FontSize = oui ? 15 : 13, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(oui ? (c == 3 ? P.Accent2 : P.Vert) : P.Discret), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    AutomationProperties.SetName(m, Langue.T(oui ? "Oui" : "Non"));
                    Grid.SetRow(m, i + 1); Grid.SetColumn(m, c); g.Children.Add(m);
                }
            }
            var boite = Boite(g, new Thickness(0)); boite.ClipToBounds = true;
            return boite;
        }

        private void GererLicence()
        {
            string info = Langue.T("Licence Premium active sur ce PC.") + "\n\n" + Langue.T(Licence.Type == "offerte" ? "Type : clé offerte" : "Type : achat sur la boutique") +
                (Licence.Titulaire != "" ? "\n" + Langue.T("Titulaire") + " : " + Licence.Titulaire : "") + (Licence.Courriel != "" ? "\nE-mail : " + Licence.Courriel : "") + "\n" + Langue.T("Clé") + " : " + Licence.CleMasquee + (Licence.Fin.HasValue ? "\n" + Langue.F("Clé offerte valable jusqu'au {0}.", Licence.Fin.Value.ToString("dd/MM/yyyy")) : "") +
                "\n\n" + Langue.T("Retirer la licence de ce PC ? (par exemple avant de le donner ou de le vendre : la place est libérée pour un autre PC)");
            F.Demander("Velox Premium", info, "Retirer la licence de ce PC", "Garder", oui =>
            {
                if (!oui) return;
                F.Statut("Retrait de la licence…");
                Task.Run(() => { try { return Licence.Retirer(); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    if (t.Result == "")
                    {
                        try { Gardien.Desactiver(); } catch { }
                        F.Demander("Licence retirée de ce PC", "Tu peux l'activer sur un autre PC avec la même clé.", "Compris", null, r => { });
                    }
                    else F.Demander("La licence n'a pas pu être retirée", Langue.T(t.Result), "Compris", null, r => { }, true);
                }));
            }, true);
        }
    }

    /// <summary>Fenêtre d'achat : essai gratuit, conditions de vente à accepter, achat dans le navigateur, activation d'une clé.</summary>
    internal sealed class Achat5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private readonly TextBox zone = new TextBox { AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Height = 58, Watermark = "NPC-… ou la clé reçue par e-mail" };
        private readonly TextBlock resultat;
        private readonly BoutonNoyau bActiver, bAcheter;
        private BoutonNoyau bCarte;
        private DispatcherTimer attenteAchat;
        private readonly CheckBox conditions;
        private FenetreInterieure fenetre;

        public static void Ouvrir(FenetrePrincipale f, bool cle = false)
        {
            var a = new Achat5(f);
            a.fenetre = f.Ouvrir("Velox Premium", a, 700);
            if (cle) Dispatcher.UIThread.Post(() => a.zone.Focus());
            if (Licence.AchatEnAttente && !(Licence.Premium && !Licence.EnEssai)) a.SuivreAchat();   // paiement lancé puis fenêtre fermée : la clé est encore demandée
        }

        private static bool essaiEnCours;

        /// <summary>Essai gratuit de 7 jours (avec question).</summary>
        public static void LancerEssai(FenetrePrincipale f, Action apres = null)
        {
            f.Demander("Essayer Premium gratuitement pendant 7 jours ?",
                "Tous les outils Premium sont débloqués tout de suite. Aucun paiement, aucune adresse e-mail : à la fin de l'essai, ils se verrouillent simplement, sans rien facturer.\n\nL'essai ne peut être lancé qu'une fois sur ce PC.",
                "Lancer l'essai", "Annuler", oui =>
                {
                    if (!oui) return;
                    // le service de licences est interrogé (essai déjà fait sur ce PC ?) : la fenêtre ne doit pas se figer pendant ce temps
                    if (essaiEnCours) return;
                    essaiEnCours = true;
                    Task.Run(() => { try { return Licence.DemarrerEssai(); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                    {
                        essaiEnCours = false;
                        string r = t.Result;
                        if (r != "") { f.Demander("L'essai gratuit n'a pas pu démarrer", Langue.T(r) + ".", "Compris", null, x => { }, true); return; }
                        if (Licence.JoursEssaiRestants < Licence.JoursEssai)
                            f.Demander("Essai gratuit repris ✔", Langue.F("L'essai avait déjà commencé sur ce PC : il te reste {0} jour(s).", Licence.JoursEssaiRestants), "C'est parti", null, x => { });
                        else f.Demander("Essai gratuit activé ✔", "Tu as 7 jours pour tout essayer. Commence par le gardien en temps réel ou l'analyse des plantages.", "C'est parti", null, x => { });
                        if (apres != null) apres();
                    }));
                });
        }

        private Achat5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Spacing = 12;
            Children.Add(new TextBlock { Text = Langue.F("{0} TTC par mois · sans engagement · {1} PC", Boutique.Prix, Boutique.NombrePc), FontFamily = Habillage.Affichage, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Accent), TextWrapping = TextWrapping.Wrap });
            Children.Add(new TextBlock
            {
                Text = Langue.T("✦  Studio son et Pas boostés : les pas ennemis remontés, les explosions retenues") + "\n" + Langue.T("✦  Gardien en temps réel, avec nettoyage léger automatique quand le disque se remplit\n" +
                    "✦  « Pourquoi mon PC ralentit ? » : l'enquêteur qui trouve le coupable\n" +
                    "✦  Santé prédictive : les signes d'une panne, repérés avant qu'elle arrive\n" +
                    "✦  Assistant local (IA sur ton PC), preuve en FPS\n" +
                    "✦  Sauvegarde automatique, plantages, démarrage, performances, kit de réinstallation, batterie, thèmes"),
                FontFamily = Habillage.Corps, FontSize = 13.5, LineHeight = 21, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap,
            });
            if (!Licence.Premium && Licence.EssaiDisponible)
            {
                var essai = new BoutonNoyau("Essayer gratuitement 7 jours", false, 0, 40) { TaillePolice = 14, HorizontalAlignment = HorizontalAlignment.Left };
                essai.Clic += () => LancerEssai(F, () => { if (fenetre != null) fenetre.Fermer(); });
                Children.Add(essai);
                Children.Add(new TextBlock { Text = Langue.T("Aucun paiement ni adresse e-mail. Une fois par PC."), FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(P.Discret) });
            }
            conditions = new CheckBox { Content = new TextBlock { Text = Langue.T("J'ai lu et j'accepte les conditions de vente et le contrat de licence"), FontFamily = Habillage.Corps, FontSize = 13, TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 8, 0, 0) };
            Children.Add(conditions);
            var liens = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var lCgv = new BoutonNoyau("Lire les conditions de vente", false, 0, 28) { TaillePolice = 12 };
            lCgv.Clic += () => PageReglages5.Legal5(F, "CONDITIONS-DE-VENTE");
            var lLic = new BoutonNoyau("Lire le contrat de licence", false, 0, 28) { TaillePolice = 12 };
            lLic.Clic += () => PageReglages5.Legal5(F, "LICENCE");
            liens.Children.Add(lCgv); liens.Children.Add(lLic);
            Children.Add(liens);
            bAcheter = new BoutonNoyau(Langue.F("S'abonner ({0} TTC / mois)", Boutique.Prix), true, 0, 42) { TaillePolice = 14.5, IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            conditions.IsCheckedChanged += (s, e) => bAcheter.IsEnabled = conditions.IsChecked == true;
            bAcheter.Clic += Acheter;
            if (Boutique.AchatAutomatique)
            {
                // 5.27 : paiement direct par carte (lien Stripe de l'éditeur) ; la clé arrive toute seule dans Velox. Discord reste possible.
                bCarte = new BoutonNoyau("Payer par carte (Stripe)", false, 0, 42) { TaillePolice = 14, IsEnabled = false, Margin = new Thickness(12, 4, 0, 0) };
                conditions.IsCheckedChanged += (s, e) => bCarte.IsEnabled = conditions.IsChecked == true;
                bCarte.Clic += PayerParCarte;
                Children.Add(new WrapPanel { Orientation = Orientation.Horizontal, Children = { bAcheter, bCarte } });
            }
            else Children.Add(bAcheter);
            Children.Add(new TextBlock
            {
                Text = Langue.T("L'abonnement se prend sur le serveur Discord officiel de Velox : paiement sécurisé par Stripe, et ta clé arrive en message privé. Sans engagement ; premier mois remboursé si tu changes d'avis dans les 14 jours."),
                FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap,
            });
            Children.Add(new TextBlock { Text = Langue.T("J'ai une clé :"), FontFamily = Habillage.Affichage, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), Margin = new Thickness(0, 10, 0, 0) });
            Children.Add(zone);
            var ligne = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
            bActiver = new BoutonNoyau("Activer", true, 130, 36) { TaillePolice = 14 };
            bActiver.Clic += Activer;
            resultat = new TextBlock { FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 480 };
            ligne.Children.Add(bActiver); ligne.Children.Add(resultat);
            Children.Add(ligne);
        }

        private void Message(string texte, Color c) { resultat.Text = texte; resultat.Foreground = Habillage.Pinceau(c); }

        private void Acheter()
        {
            if (conditions.IsChecked != true) return;
            // l'abonnement se prend sur le serveur Discord officiel : /premium, puis la clé arrive en message privé
            // (5.24 : l'ancien achat par page de paiement, jamais utilisé depuis le passage à Discord, est retiré)
            try { Programmes.Ouvrir(Boutique.UrlDiscord); } catch { }
            Message(Langue.T("Le serveur Discord de Velox s'ouvre : dans le salon #acheter-premium, tape /premium puis clique sur « S'abonner ». Ta clé arrive en message privé : colle-la ci-dessous."), Habillage.P.Accent);
            zone.Focus();
        }

        /// <summary>Ouvre la page de paiement Stripe (avec la référence de ce PC), puis demande la clé toutes les 5 s pendant 15 min.</summary>
        private void PayerParCarte()
        {
            if (conditions.IsChecked != true) return;
            string url = Licence.AdresseAchat();
            if (url == "") return;
            try { Programmes.Ouvrir(url); } catch { }
            Message(Langue.T("La page de paiement s'ouvre dans ton navigateur. Une fois le paiement fait, Premium s'active tout seul ici (garde cette fenêtre ouverte)."), Habillage.P.Accent);
            SuivreAchat();
        }

        private void SuivreAchat()
        {
            if (attenteAchat != null) attenteAchat.Stop();
            var debut = DateTime.UtcNow; bool enCours = false;
            attenteAchat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            attenteAchat.Tick += (s, e) =>
            {
                if (enCours) return;
                if (DateTime.UtcNow - debut > TimeSpan.FromMinutes(15) || !IsVisible || Licence.Premium && !Licence.EnEssai) { attenteAchat.Stop(); return; }
                enCours = true;
                Task.Run(() => { string c; try { return Licence.RecupererAchat(out c); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    enCours = false;
                    if (t.Result == "paid")
                    {
                        attenteAchat.Stop();
                        if (fenetre != null) fenetre.Fermer();
                        F.Demander("Premium activé ✔", Langue.T("Merci ! Tous les outils Premium sont débloqués sur ce PC."), "Super", null, x => { });
                    }
                    else if (t.Result == "disabled") { attenteAchat.Stop(); Message(Langue.T("Ce paiement a été annulé ou remboursé."), Habillage.P.Rouge); }
                }));
            };
            attenteAchat.Start();
        }

        private void Activer()
        {
            string cle = zone.Text ?? "";
            if (cle.Trim() == "") { zone.Focus(); return; }
            bActiver.IsEnabled = false;
            Message(Langue.T("Vérification de la clé…"), Habillage.P.Accent);
            Task.Run(() => { try { return Licence.Activer(cle); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                bActiver.IsEnabled = true;
                if (t.Result == "")
                {
                    if (fenetre != null) fenetre.Fermer();
                    F.Demander("Premium activé ✔", Langue.T("Merci ! Tous les outils Premium sont débloqués sur ce PC."), "Super", null, x => { });
                }
                else Message(Langue.T("Clé non activée") + " : " + Langue.T(t.Result), Habillage.P.Rouge);
            }));
        }
    }
}
