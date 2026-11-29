// Velox 5 - rubrique « Aide » : la personne choisit ce qui ne va pas (ou l'écrit), Velox vérifie le PC (Depannage) et
// montre chaque constat avec le bouton qui répare. Toujours un problème après ça : ticket sur le serveur Discord, rapport
// anonyme montré avant d'être copié. Sans intelligence artificielle : rien n'est inventé, rien n'est envoyé tout seul.
// Avec Premium et Ollama, l'assistant IA local reçoit les mêmes vérifications (bouton « Demander à l'assistant IA »).
using System;
using System.Collections.Generic;
using System.Linq;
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

        private readonly FenetrePrincipale F;
        private readonly TextBox saisie = new TextBox { AcceptsReturn = false, MaxLength = 400 };
        private readonly StackPanel zoneRecherche = new StackPanel { Spacing = 10 };
        private readonly StackPanel zoneResultat = new StackPanel { Spacing = 10 };
        private readonly WrapPanel grille = new WrapPanel { Orientation = Orientation.Horizontal };
        private string symptome;
        private List<ConstatAide> constats = new List<ConstatAide>();
        private int tour;   // un diagnostic plus récent remplace le précédent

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
            t.Children.Add(new TextBlock { Text = Langue.T("Ouvre un ticket sur Discord"), FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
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
                zoneRecherche.Children.Add(Premium5.Intro("Velox n'a pas reconnu ce problème. Choisis la carte la plus proche ci-dessous, ou ouvre un ticket sur Discord."));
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
            fin.Children.Add(Premium5.Intro("Ouvre un ticket sur le serveur Discord de Velox : le rapport anonyme (avec ces vérifications) est copié, tu n'as qu'à le coller. Un ticket par vrai problème, c'est ce qui permet d'y répondre vite."));
            var boutons = new WrapPanel { Orientation = Orientation.Horizontal };
            var bTicket = new BoutonNoyau("Ouvrir un ticket sur Discord", true, 0, 36) { TaillePolice = 13.5, Margin = new Thickness(0, 0, 10, 6) };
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
            if (Exemple != null) return;
            switch (action)
            {
                case Depannage.ActionTicket: Ticket(F, symptome, constats, saisie.Text); break;
                case Depannage.ActionPremium: F.Afficher("Premium", true); break;
                case Depannage.ActionEtat: Etat5.Ouvrir(F); break;
                case Depannage.ActionHistorique: F.Afficher("Historique", true); break;
                case Depannage.ActionSonWindows: try { Programmes.Ouvrir("control.exe", "mmsys.cpl"); } catch { } break;
                default: AudioJeu5.Reparer(F, action); break;   // Studio son : installer, brancher, allumer, nommer
            }
        }

        // ---------------------------------------------------------------- ticket Discord

        /// <summary>Fenêtre du ticket : rapport anonyme (avec les vérifications de l'Aide) montré en entier, puis copié et
        /// serveur Discord ouvert. L'e-mail reste possible (Signaler un problème).</summary>
        public static void Ticket(FenetrePrincipale f, string symptome, List<ConstatAide> constats, string texte)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 12 };
            s.Children.Add(Premium5.Intro("Sur le serveur Discord de Velox, ouvre un ticket dans le salon d'aide, puis colle ce rapport (Ctrl+V). Il est anonyme : ton nom, celui du PC, tes e-mails et tes dossiers sont masqués."));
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
                try { Programmes.Ouvrir(Boutique.UrlDiscord); f.Statut("Rapport copié : ouvre un ticket dans le salon d'aide du serveur Discord, puis colle-le avec Ctrl+V."); }
                catch { f.Statut(Langue.F("Rapport copié. Ouvre {0} dans ton navigateur, puis colle-le dans un ticket.", Boutique.UrlDiscord), true); }
                if (fen != null) fen.Fermer();
            };
            var bMail = new BoutonNoyau("Envoyer par e-mail plutôt", false, 0, 40) { TaillePolice = 14, Margin = new Thickness(0, 0, 10, 8) };
            bMail.Clic += () => { if (fen != null) fen.Fermer(); Signaler5.Ouvrir(f); };
            boutons.Children.Add(bDiscord); boutons.Children.Add(bMail);
            s.Children.Add(boutons);
            fen = f.Ouvrir("Ouvrir un ticket", s, 820);
        }
    }
}
