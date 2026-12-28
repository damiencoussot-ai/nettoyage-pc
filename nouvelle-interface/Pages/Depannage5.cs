// Velox 5 - rubrique « Aide » : la personne choisit ce qui ne va pas (ou l'écrit), Velox vérifie le PC (Depannage) et
// montre chaque constat avec le bouton qui répare. Toujours un problème après ça : ticket sur le serveur Discord, rapport
// anonyme montré avant d'être copié. Sans intelligence artificielle : rien n'est inventé, rien n'est envoyé tout seul.
// Avec Premium et Ollama, l'assistant IA local reçoit les mêmes vérifications (bouton « Demander à l'assistant IA »).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed class Depannage5 : StackPanel
    {
        /// <summary>(captures et essais) relevé d'exemple : rien n'est lu sur le PC.</summary>
        public static ReleveAide Exemple;
        /// <summary>(captures et essais) sorties d'exemple pour « Tester ma sortie » : rien n'est lu sur le PC.</summary>
        public static ReleveSortie ExempleSortie;

        private readonly FenetrePrincipale F;
        private readonly TextBox saisie = new TextBox { AcceptsReturn = false, MaxLength = 400 };
        private readonly StackPanel zoneRecherche = new StackPanel { Spacing = 10 };
        private readonly StackPanel zoneResultat = new StackPanel { Spacing = 10 };
        private readonly WrapPanel grille = new WrapPanel { Orientation = Orientation.Horizontal };
        private string symptome;
        private List<ConstatAide> constats = new List<ConstatAide>();
        private int tour;   // un diagnostic plus récent remplace le précédent
        private readonly StackPanel zoneTest = new StackPanel { Spacing = 10 };
        private ReleveSortie releveSortie;
        private BilanSortie bilanSortie;
        private int tourTest, tourDirect;
        private bool directEnCours;

        public static Control Creer(FenetrePrincipale f) { return new Depannage5(f); }

        private Depannage5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Spacing = 16;
            Margin = new Thickness(24, 6, 24, 24);
            Children.Add(Premium5.Intro("Choisis ce qui ne va pas, ou décris-le : Velox vérifie ton PC et te dit quoi faire, avec le bouton qui répare. Rien n'est envoyé sur Internet."));

            // ---- écrire le problème avec ses mots
            var ligne = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            saisie.Watermark = Langue.T("Décris ton problème avec tes mots (par exemple : j'entends pas les pas derrière moi)");
            saisie.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Chercher(); } };
            ligne.Children.Add(saisie);
            var bChercher = new BoutonNoyau("Chercher", true, 120, 34) { TaillePolice = 13.5, Margin = new Thickness(10, 0, 0, 0) };
            bChercher.Clic += Chercher;
            Grid.SetColumn(bChercher, 1); ligne.Children.Add(bChercher);
            Children.Add(ligne);
            Children.Add(zoneRecherche);

            // ---- tester ma sortie : où part le son, casque détecté, débranchement, ordre de priorité des sorties
            var test = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            test.Children.Add(new Icone5 { Cle = "Audio", Couleur = P.Accent, Width = 26, Height = 26, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
            var testTextes = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            testTextes.Children.Add(new TextBlock { Text = Langue.T("Tester ma sortie de son"), FontFamily = Habillage.Corps, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            testTextes.Children.Add(new TextBlock { Text = Langue.T("En 10 secondes : quelle sortie joue le son, si ton casque est détecté, ce qui se passe quand tu le débranches, et l'ordre dans lequel Velox choisit tes sorties."), FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(testTextes, 1); test.Children.Add(testTextes);
            var bTest = new BoutonNoyau("Tester ma sortie", true, 0, 36) { TaillePolice = 13.5, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bTest.Clic += TesterSortie;
            Grid.SetColumn(bTest, 2); test.Children.Add(bTest);
            Children.Add(Premium5.Carte(test, Habillage.Alpha(P.Accent, 110)));
            Children.Add(zoneTest);

            // ---- 6.0 : la même aide, à la voix, sans quitter le jeu
            var voix = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var voixTextes = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            voixTextes.Children.Add(new TextBlock { Text = Langue.T("Velox te parle"), FontFamily = Habillage.Corps, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            voixTextes.Children.Add(new TextBlock { Text = Langue.T("En pleine partie, dis « j'entends mal les pas » ou « mon jeu saccade » : Velox répare et te répond dans le casque."), FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            voix.Children.Add(voixTextes);
            var bVoix = new BoutonNoyau("Régler la voix", true, 0, 36) { TaillePolice = 13.5, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bVoix.Clic += () => Voix5.Ouvrir(F);
            Grid.SetColumn(bVoix, 1); voix.Children.Add(bVoix);
            Children.Add(Premium5.Carte(voix, Habillage.Alpha(P.Accent, 110)));

            // ---- ou choisir
            Children.Add(Premium5.Titre("Qu'est-ce qui ne va pas ?"));
            foreach (var s in Depannage.Symptomes) grille.Children.Add(CarteSymptome(s));
            grille.Children.Add(CarteAutre());
            Children.Add(grille);
            Children.Add(zoneResultat);

            // ---- questions fréquentes
            Children.Add(Premium5.Titre("Questions fréquentes"));
            var faq = new StackPanel { Spacing = 8 };
            foreach (var q in Depannage.Questions) faq.Children.Add(Question(q, false));
            Children.Add(faq);
        }

        // ---------------------------------------------------------------- cartes

        private Control CarteSymptome(SymptomeAide s)
        {
            var P = Habillage.P;
            var t = new StackPanel { Spacing = 4 };
            t.Children.Add(new TextBlock { Text = Langue.T(s.Titre), FontFamily = Habillage.Corps, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            t.Children.Add(new TextBlock { Text = Langue.T(s.Detail), FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            return Cliquable(t, s.Id == symptome, () => Diagnostiquer(s.Id));
        }

        private Control CarteAutre()
        {
            var P = Habillage.P;
            var t = new StackPanel { Spacing = 4 };
            t.Children.Add(new TextBlock { Text = Langue.T("Autre chose"), FontFamily = Habillage.Corps, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte) });
            t.Children.Add(new TextBlock { Text = Langue.T("Demande de l'aide sur Discord"), FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            return Cliquable(t, false, () => Ticket(F, null, null, saisie.Text));
        }

        private static Border Cliquable(Control contenu, bool choisi, Action clic)
        {
            var P = Habillage.P;
            var b = new Border
            {
                Child = contenu, Width = 250, MinHeight = 74, Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 10, 10), CornerRadius = Habillage.Rayon(3),
                Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(choisi ? P.Accent : P.Bordure), BorderThickness = new Thickness(choisi ? 2 : 1),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            b.PointerEntered += (s, e) => b.Background = Habillage.Pinceau(P.CarteSurvol);
            b.PointerExited += (s, e) => b.Background = Habillage.Pinceau(P.Carte);
            b.PointerReleased += (s, e) => clic();
            return b;
        }

        private Control Question(QuestionAide q, bool ouverte)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 6 };
            var titre = new TextBlock { Text = (ouverte ? "▾  " : "▸  ") + Langue.T(q.Question), FontFamily = Habillage.Corps, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap, Cursor = new Cursor(StandardCursorType.Hand) };
            var corps = new StackPanel { Spacing = 8, IsVisible = ouverte, Margin = new Thickness(20, 0, 0, 0) };
            corps.Children.Add(new SelectableTextBlock { Text = Langue.T(q.Reponse), FontFamily = Habillage.Corps, FontSize = 13, LineHeight = 20, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            if (q.Action != "")
            {
                var b = new BoutonNoyau(q.Bouton, false, 0, 30) { TaillePolice = 12.5, HorizontalAlignment = HorizontalAlignment.Left };
                b.Clic += () => Agir(q.Action);
                corps.Children.Add(b);
            }
            titre.PointerReleased += (o, e) => { corps.IsVisible = !corps.IsVisible; titre.Text = (corps.IsVisible ? "▾  " : "▸  ") + Langue.T(q.Question); };
            s.Children.Add(titre); s.Children.Add(corps);
            return Premium5.Carte(s);
        }

        // ---------------------------------------------------------------- recherche

        private void Chercher()
        {
            zoneRecherche.Children.Clear();
            string texte = saisie.Text ?? "";
            if (string.IsNullOrWhiteSpace(texte)) return;
            var trouves = Depannage.Trouver(texte);
            var questions = Depannage.TrouverQuestions(texte);
            if (trouves.Count == 0 && questions.Count == 0)
            {
                zoneRecherche.Children.Add(Premium5.Intro("Velox n'a pas reconnu ce problème. Choisis la carte la plus proche ci-dessous, ou demande de l'aide sur Discord."));
                return;
            }
            // le plus probable est vérifié tout de suite ; l'autre reste à un clic
            if (trouves.Count > 0) Diagnostiquer(trouves[0].Id);
            if (trouves.Count > 1)
            {
                var autre = new BoutonNoyau(Langue.F("Vérifier aussi : {0}", Langue.T(trouves[1].Titre)), false, 0, 30) { TaillePolice = 12.5, HorizontalAlignment = HorizontalAlignment.Left };
                string id = trouves[1].Id;
                autre.Clic += () => Diagnostiquer(id);
                zoneRecherche.Children.Add(autre);
            }
            foreach (var q in questions) zoneRecherche.Children.Add(Question(q, true));
        }

        // ---------------------------------------------------------------- diagnostic

        /// <summary>(captures) lance le diagnostic d'un symptôme comme un clic sur sa carte.</summary>
        internal void Essayer(string id) { Diagnostiquer(id); }

        private void Diagnostiquer(string id)
        {
            symptome = id;
            int t = ++tour;
            grille.Children.Clear();
            foreach (var s in Depannage.Symptomes) grille.Children.Add(CarteSymptome(s));
            grille.Children.Add(CarteAutre());
            zoneResultat.Children.Clear();
            var s0 = Depannage.Symptome(id);
            zoneResultat.Children.Add(Premium5.Titre(s0.Titre));
            zoneResultat.Children.Add(Premium5.Intro("Vérification en cours…"));
            var exemple = Exemple;
            Task.Run(() => exemple ?? Depannage.Relever(id == "velox")).ContinueWith(x => Dispatcher.UIThread.Post(() =>
            {
                if (t != tour) return;
                var r = x.IsFaulted ? new ReleveAide() : x.Result;
                constats = Depannage.Diagnostiquer(id, r);
                Afficher(s0, r);
                Dispatcher.UIThread.Post(() => zoneResultat.BringIntoView(), DispatcherPriority.Background);
            }));
        }

        private void Afficher(SymptomeAide s, ReleveAide r)
        {
            var P = Habillage.P;
            zoneResultat.Children.Clear();
            bool probleme = Depannage.AUnProbleme(constats);
            zoneResultat.Children.Add(Premium5.Titre(s.Titre));
            zoneResultat.Children.Add(new TextBlock
            {
                Text = probleme ? Langue.T("Velox a trouvé ce qui cloche :") : Langue.T("Tout ce que Velox peut vérifier est en ordre. Reste ce qu'il ne voit pas :"),
                FontFamily = Habillage.Corps, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(probleme ? P.Orange : P.Vert), TextWrapping = TextWrapping.Wrap,
            });
            foreach (var c in constats) zoneResultat.Children.Add(Constat(c));

            // ---- toujours un problème
            var fin = new StackPanel { Spacing = 10 };
            fin.Children.Add(Premium5.Titre("Toujours un problème ?"));
            fin.Children.Add(Premium5.Intro("Demande de l'aide sur le serveur Discord de Velox : le rapport anonyme (avec ces vérifications) est copié, tu n'as qu'à le coller. Un message avec le rapport, c'est ce qui permet d'y répondre vite."));
            var boutons = new WrapPanel { Orientation = Orientation.Horizontal };
            var bTicket = new BoutonNoyau("Demander de l'aide sur Discord", true, 0, 36) { TaillePolice = 13.5, Margin = new Thickness(0, 0, 10, 6) };
            bTicket.Clic += () => Ticket(F, symptome, constats, saisie.Text);
            boutons.Children.Add(bTicket);
            if (r.Premium)
            {
                var bIa = new BoutonNoyau("Demander à l'assistant IA", false, 0, 36) { TaillePolice = 13, Margin = new Thickness(0, 0, 10, 6) };
                ToolTip.SetTip(bIa, Langue.T("L'assistant tourne sur ton PC (Ollama) et reçoit ces vérifications."));
                bIa.Clic += () => Assistant5.Ouvrir(F, string.IsNullOrWhiteSpace(saisie.Text) ? Langue.T(s.Titre) : saisie.Text.Trim());
                boutons.Children.Add(bIa);
            }
            var bRefaire = new BoutonNoyau("Vérifier de nouveau", false, 0, 36) { TaillePolice = 13, Margin = new Thickness(0, 0, 10, 6) };
            bRefaire.Clic += () => Diagnostiquer(s.Id);
            boutons.Children.Add(bRefaire);
            fin.Children.Add(boutons);
            zoneResultat.Children.Add(Premium5.Carte(fin, Habillage.Alpha(P.Accent, 90)));
        }

        private Control Constat(ConstatAide c)
        {
            var P = Habillage.P;
            var couleur = c.Niveau == ConstatAide.Probleme ? P.Orange : c.Niveau == ConstatAide.Bon ? P.Vert : P.Discret;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var icone = new Icone5 { Cle = c.Niveau == ConstatAide.Probleme ? "Alerte" : c.Niveau == ConstatAide.Bon ? "Coche" : "Assistance", Couleur = couleur, Width = 20, Height = 20, Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            g.Children.Add(icone);
            var s = new StackPanel { Spacing = 6 };
            s.Children.Add(new TextBlock { Text = Langue.T(c.Titre), FontFamily = Habillage.Corps, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            s.Children.Add(new SelectableTextBlock { Text = Langue.T(c.Detail), FontFamily = Habillage.Corps, FontSize = 13, LineHeight = 20, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            if (c.Action != "")
            {
                var b = new BoutonNoyau(c.Bouton, c.Niveau == ConstatAide.Probleme, 0, 32) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
                b.Clic += () => Agir(c.Action);
                s.Children.Add(b);
            }
            Grid.SetColumn(s, 1); g.Children.Add(s);
            return Premium5.Carte(g, c.Niveau == ConstatAide.Probleme ? Habillage.Alpha(P.Orange, 140) : (Color?)null);
        }

        private void Agir(string action)
        {
            if (action == Depannage.ActionTestSortie) { TesterSortie(); return; }
            if (Exemple != null || ExempleSortie != null) return;
            switch (action)
            {
                case Depannage.ActionTicket: Ticket(F, symptome, constats, saisie.Text); break;
                case Depannage.ActionPremium: F.Afficher("Premium", true); break;
                case Depannage.ActionEtat: Etat5.Ouvrir(F); break;
                case Depannage.ActionHistorique: F.Afficher("Historique", true); break;
                case Depannage.ActionSonWindows: try { Programmes.Ouvrir("control.exe", "mmsys.cpl"); } catch { } break;
                case Depannage.ActionTestSortie: TesterSortie(); break;
                default: AudioJeu5.Reparer(F, action); break;   // Studio son : installer, brancher, allumer, nommer
            }
        }

        // ---------------------------------------------------------------- tester ma sortie

        /// <summary>(captures) lance « Tester ma sortie » comme un clic sur son bouton.</summary>
        internal void EssayerTest() { TesterSortie(); }

        private void TesterSortie()
        {
            int t = ++tourTest;
            tourDirect++; directEnCours = false;
            zoneTest.Children.Clear();
            zoneTest.Children.Add(Premium5.Titre("Ta sortie de son"));
            zoneTest.Children.Add(Premium5.Intro("Test en cours…"));
            var exemple = ExempleSortie;
            Task.Run(() => exemple ?? TestSortie.Relever(true)).ContinueWith(x => Dispatcher.UIThread.Post(() =>
            {
                if (t != tourTest) return;
                releveSortie = x.IsFaulted || x.Result == null ? new ReleveSortie() : x.Result;
                if (x.IsFaulted) JournalDemarrage.Erreur("test de la sortie", x.Exception);
                bilanSortie = TestSortie.Analyser(releveSortie);
                AfficherTest();
                Dispatcher.UIThread.Post(() => zoneTest.BringIntoView(), DispatcherPriority.Background);
            }));
        }

        private TextBlock Texte(string t, double taille, Color couleur, bool gras = false)
        {
            return new TextBlock { Text = t, FontFamily = Habillage.Corps, FontSize = taille, FontWeight = gras ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(couleur), TextWrapping = TextWrapping.Wrap };
        }

        private void AfficherTest()
        {
            var P = Habillage.P;
            var b = bilanSortie;
            zoneTest.Children.Clear();
            zoneTest.Children.Add(Premium5.Titre("Ta sortie de son"));

            // ---- le chemin du son, étape par étape
            var chemin = new StackPanel { Spacing = 10 };
            chemin.Children.Add(Texte(Langue.T("Chemin du son en ce moment"), 13, P.Discret, true));
            var etapes = new WrapPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < b.Chemin.Count; i++)
            {
                bool derniere = i == b.Chemin.Count - 1;
                var c = derniere ? (b.Fin != "" ? P.Vert : P.Orange) : P.Accent;
                etapes.Children.Add(new Border
                {
                    Child = Texte(b.Chemin[i], 13, P.Texte, derniere), Padding = new Thickness(12, 6), Margin = new Thickness(0, 0, 0, 6), CornerRadius = Habillage.Rayon(2),
                    Background = Habillage.Pinceau(Habillage.Alpha(c, 34)), BorderBrush = Habillage.Pinceau(Habillage.Alpha(c, 170)), BorderThickness = new Thickness(1),
                });
                if (!derniere) etapes.Children.Add(new TextBlock { Text = "→", FontSize = 16, Foreground = Habillage.Pinceau(P.Discret), Margin = new Thickness(8, 4, 8, 0) });
            }
            chemin.Children.Add(etapes);
            string casque = b.CasqueAbsent ? Langue.F("Casque « {0} » : absent, Velox l'attend.", b.NomCasque != "" ? b.NomCasque : Langue.T("ton casque"))
                : b.Fin != "" ? Langue.F("Casque ou enceintes détectés : « {0} ».", b.Fin) : Langue.T("Le son n'arrive sur aucun casque ni enceinte.");
            chemin.Children.Add(Texte(casque, 13.5, b.Fin != "" && !b.CasqueAbsent ? P.Vert : P.Orange, true));
            zoneTest.Children.Add(Premium5.Carte(chemin));

            foreach (var c in b.Constats) zoneTest.Children.Add(Constat(c));

            // ---- l'ordre de priorité des sorties
            var ordre = new StackPanel { Spacing = 8 };
            ordre.Children.Add(Texte(Langue.T("Ordre de priorité de tes sorties"), 14, P.Texte, true));
            ordre.Children.Add(Texte(Langue.T("Quand Velox doit remettre une sortie (en coupant Pas boostés, ou si ton casque manque), il prend la première branchée de cette liste :"), 12.5, P.Discret));
            if (b.Ordre.Count == 0) ordre.Children.Add(Texte(Langue.T("Aucune sortie utilisable n'est branchée."), 13, P.Orange));
            foreach (var o in b.Ordre)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("34,*") };
                g.Children.Add(Texte(o.Absente ? "–" : o.Rang + ".", 14, o.Absente ? P.Orange : P.Accent, true));
                var s = new StackPanel { Spacing = 1 };
                s.Children.Add(Texte(o.Nom, 13.5, o.Absente ? P.Discret : P.Texte, true));
                s.Children.Add(Texte(o.Raison, 12, o.Absente ? P.Orange : P.Discret));
                Grid.SetColumn(s, 1); g.Children.Add(s);
                ordre.Children.Add(g);
            }
            if (b.Jamais.Count > 0)
            {
                ordre.Children.Add(Texte(Langue.T("Jamais choisies :"), 12.5, P.Discret, true));
                foreach (var j in b.Jamais) ordre.Children.Add(Texte("•  " + j, 12, P.Discret));
            }
            zoneTest.Children.Add(Premium5.Carte(ordre));

            // ---- si je débranche mon casque, avec le test en direct
            var deb = new StackPanel { Spacing = 8 };
            deb.Children.Add(Texte(Langue.T("Si tu débranches ton casque"), 14, P.Texte, true));
            foreach (var d in b.Debranchement) deb.Children.Add(Texte("•  " + d, 12.5, P.Discret));
            var direct = new StackPanel { Spacing = 6 };
            var bDirect = new BoutonNoyau(Langue.F("Essayer pour de vrai ({0} s)", TestSortie.DureeTest), false, 0, 32) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            ToolTip.SetTip(bDirect, Langue.T("Débranche ton casque pendant le décompte puis rebranche-le : Velox note ce qu'il voit."));
            bDirect.Clic += () => TesterDebranchement(direct);
            // (avec Voicemeeter en sortie par défaut, le casque est derrière lui : Windows ne le voit pas disparaître)
            bool suivable = releveSortie.PasActif ? releveSortie.Destination != "" : releveSortie.Sorties.Any(x => x.Id == releveSortie.Defaut && x.Reelle);
            if (releveSortie.Windows && suivable) deb.Children.Add(bDirect);
            deb.Children.Add(direct);
            if (b.Debranchement.Count > 0 || deb.Children.Count > 2) zoneTest.Children.Add(Premium5.Carte(deb));

            // ---- boutons
            var boutons = new WrapPanel { Orientation = Orientation.Horizontal };
            var bSon = new BoutonNoyau("Jouer un son de test", true, 0, 36) { TaillePolice = 13.5, Margin = new Thickness(0, 0, 10, 6) };
            ToolTip.SetTip(bSon, Langue.T("Un bip à gauche, puis un bip à droite, sur la sortie par défaut de Windows (en passant par Velox si Pas boostés est allumé)."));
            bSon.Clic += JouerSon;
            var bRefaire = new BoutonNoyau("Vérifier de nouveau", false, 0, 36) { TaillePolice = 13, Margin = new Thickness(0, 0, 10, 6) };
            bRefaire.Clic += TesterSortie;
            var bWindows = new BoutonNoyau("Ouvrir les réglages Son de Windows", false, 0, 36) { TaillePolice = 13, Margin = new Thickness(0, 0, 10, 6) };
            bWindows.Clic += () => Agir(Depannage.ActionSonWindows);
            boutons.Children.Add(bSon); boutons.Children.Add(bRefaire); boutons.Children.Add(bWindows);
            zoneTest.Children.Add(boutons);
        }

        private void JouerSon()
        {
            if (ExempleSortie != null || !OperatingSystem.IsWindows()) return;
            string fin = bilanSortie != null ? bilanSortie.Fin : "";
            Task.Run(() => MoteurSon.JouerSur("", TestSortie.SonDeTest(48000), 2, 48000, CancellationToken.None)).ContinueWith(x => Dispatcher.UIThread.Post(() =>
            {
                string err = x.IsFaulted ? Langue.T("Son de test impossible.") : x.Result;
                if (err != "") F.Statut(Langue.T(err), true);
                else if (fin != "") F.Statut(Langue.F("Son de test joué : un bip à gauche, puis à droite, sur « {0} ». Rien entendu ? Vérifie le volume et le bouton muet du casque.", fin));
                else F.Statut(Langue.T("Son de test joué, mais il n'arrive sur aucun casque ni enceinte : regarde les constats ci-dessus."), true);
            }));
        }

        /// <summary>Test en direct : deux photos des sorties par seconde pendant que la personne débranche et rebranche son
        /// casque ; chaque changement est noté, puis Velox dit si tout est reparti comme prévu.</summary>
        private void TesterDebranchement(StackPanel zone)
        {
            if (directEnCours || releveSortie == null || bilanSortie == null) return;
            if (ExempleSortie != null || !OperatingSystem.IsWindows()) return;
            var P = Habillage.P;
            directEnCours = true;
            int t = ++tourDirect;
            var r = releveSortie;
            bool pas = r.PasActif;
            string id = pas ? r.Destination : r.Defaut;
            string nom = bilanSortie.NomCasque;
            var cables = r.Sorties.Where(x => x.Cable).Select(x => x.Id).ToList();
            zone.Children.Clear();
            zone.Children.Add(Texte(Langue.T("Débranche (ou éteins) ton casque maintenant, attends 3 secondes, puis rebranche-le."), 13, P.Texte, true));
            var decompte = Texte("", 12.5, P.Accent, true);
            zone.Children.Add(decompte);
            var journal = new StackPanel { Spacing = 3 };
            zone.Children.Add(journal);
            Task.Run(() =>
            {
                var avant = TestSortie.Photo();
                bool disparu = !TestSortie.Present(avant, id, nom);
                int retour = -1;
                var montre = System.Diagnostics.Stopwatch.StartNew();
                while (montre.Elapsed.TotalSeconds < TestSortie.DureeTest && t == tourDirect)
                {
                    Thread.Sleep(500);
                    var p = TestSortie.Photo();
                    int s = (int)montre.Elapsed.TotalSeconds;
                    var ev = TestSortie.Comparer(avant, p, s);
                    bool present = TestSortie.Present(p, id, nom);
                    if (!present) { disparu = true; retour = -1; }
                    else if (disparu && retour < 0) retour = s;
                    int reste = Math.Max(0, TestSortie.DureeTest - s);
                    string etat = !present ? Langue.F("Casque débranché : rebranche-le… ({0} s)", reste)
                        : disparu ? Langue.F("Casque revenu : Velox regarde la suite… ({0} s)", reste) : Langue.F("Débranche ton casque… ({0} s)", reste);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (t != tourDirect) return;
                        foreach (var e in ev) journal.Children.Add(Texte("•  " + e, 12.5, P.Discret));
                        decompte.Text = etat;
                    });
                    avant = p;
                    if (retour >= 0 && s - retour >= TestSortie.ApresRetour && (!pas || (!p.AttenteCasque && cables.Contains(p.Defaut)))) break;
                }
                return Tuple.Create(avant, disparu);
            }).ContinueWith(x => Dispatcher.UIThread.Post(() =>
            {
                if (t != tourDirect) return;
                directEnCours = false;
                if (x.IsFaulted) { decompte.Text = Langue.T("Le test s'est arrêté sur une erreur."); JournalDemarrage.Erreur("test de débranchement", x.Exception); return; }
                decompte.Text = Langue.T("Test terminé.");
                var c = TestSortie.Conclure(x.Result.Item1, id, nom, x.Result.Item2, pas, cables);
                JournalDemarrage.Noter("Aide, test de débranchement : " + c.Titre);
                zone.Children.Add(Constat(c));
            }));
        }

        // ---------------------------------------------------------------- ticket Discord

        /// <summary>Fenêtre du ticket : rapport anonyme (avec les vérifications de l'Aide) montré en entier, puis copié et
        /// serveur Discord ouvert. L'e-mail reste possible (Signaler un problème).</summary>
        public static void Ticket(FenetrePrincipale f, string symptome, List<ConstatAide> constats, string texte)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 12 };
            s.Children.Add(Premium5.Intro("Sur le serveur Discord de Velox, écris dans le salon #support et colle ce rapport (Ctrl+V). Il est anonyme : ton nom, celui du PC, tes e-mails et tes dossiers sont masqués. Un souci de son ? Joins aussi le fichier des journaux : c'est ce qui permet de comprendre un bug audio."));
            s.Children.Add(new TextBlock { Text = Langue.T("Que s'est-il passé ? (facultatif)"), FontFamily = Habillage.Corps, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte) });
            var description = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 64, MaxLength = 1500, Text = texte ?? "" };
            s.Children.Add(description);
            var apercu = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 220, FontFamily = Habillage.Console, FontSize = 11.5 };
            string son = Langue.T("Son : relevé en cours…") + Environment.NewLine;
            Func<string> rapport = () => RapportBug.Creer(Depannage.PourTicket(symptome, constats, description.Text), son);
            apercu.Text = rapport();
            description.TextChanged += (o, e) => apercu.Text = rapport();
            if (OperatingSystem.IsWindows() && Exemple == null)
                Task.Run(() => RapportBug.SectionSon()).ContinueWith(t => Dispatcher.UIThread.Post(() => { son = t.IsFaulted ? "Son : illisible" + Environment.NewLine : t.Result; apercu.Text = rapport(); }));
            else son = "";
            s.Children.Add(apercu);
            var boutons = new WrapPanel { Orientation = Orientation.Horizontal };
            FenetreInterieure fen = null;
            var bDiscord = new BoutonNoyau("Copier et ouvrir Discord", true, 0, 40) { TaillePolice = 14, Margin = new Thickness(0, 0, 10, 8) };
            bDiscord.Clic += async () =>
            {
                try { if (f.Clipboard != null) await f.Clipboard.SetTextAsync(apercu.Text ?? ""); } catch { }
                try { Programmes.Ouvrir(Boutique.UrlDiscord); f.Statut("Rapport copié : sur le serveur Discord, écris dans le salon #support et colle-le avec Ctrl+V."); }
                catch { f.Statut(Langue.F("Rapport copié. Ouvre {0} dans ton navigateur, puis colle-le dans le salon #support.", Boutique.UrlDiscord), true); }
                if (fen != null) fen.Fermer();
            };
            var bMail = new BoutonNoyau("Envoyer par e-mail plutôt", false, 0, 40) { TaillePolice = 14, Margin = new Thickness(0, 0, 10, 8) };
            bMail.Clic += () => { if (fen != null) fen.Fermer(); Signaler5.Ouvrir(f); };
            // fichier à joindre au message (rien n'est envoyé tout seul) : le rapport, le test de la sortie et la fin du
            // journal de Velox, anonymisés, enregistrés sur le Bureau et montrés dans l'Explorateur
            var bJournaux = new BoutonNoyau("Enregistrer les journaux (fichier à joindre)", false, 0, 40) { TaillePolice = 14, Margin = new Thickness(0, 0, 10, 8) };
            ToolTip.SetTip(bJournaux, Langue.T("Un fichier texte sur le Bureau, anonyme comme le rapport. Glisse-le dans ton message sur Discord."));
            bool enregistrement = false;
            bJournaux.Clic += () =>
            {
                if (enregistrement || Exemple != null || !OperatingSystem.IsWindows()) return;
                enregistrement = true;
                string desc = Depannage.PourTicket(symptome, constats, description.Text);
                f.Statut("Enregistrement des journaux…");
                Task.Run(() => TestSortie.EnregistrerJournaux(RapportBug.Creer(desc), null)).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    enregistrement = false;
                    if (t.IsFaulted) { f.Statut(Langue.T("Impossible d'enregistrer le fichier des journaux."), true); JournalDemarrage.Erreur("fichier des journaux", t.Exception); return; }
                    Programmes.MontrerDansExplorateur(t.Result);
                    f.Statut(Langue.F("Fichier enregistré sur le Bureau : {0}. Glisse-le dans ton message sur Discord (#support).", System.IO.Path.GetFileName(t.Result)));
                }));
            };
            boutons.Children.Add(bDiscord); boutons.Children.Add(bJournaux); boutons.Children.Add(bMail);
            s.Children.Add(boutons);
            fen = f.Ouvrir("Demander de l'aide", s, 820);
        }
    }
}
