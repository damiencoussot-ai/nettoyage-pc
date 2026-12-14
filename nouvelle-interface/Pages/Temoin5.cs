// Velox 5 - le Témoin (gratuit ; IA en ligne avec Premium) : question du soir, souvenirs ressortis, discussion, carnet.
// Tout est gardé sur le PC (carnet local). Avec l'IA sur le PC (Ollama) rien ne part sur Internet ; avec Velox Premium
// sans IA locale, les textes passent par le relais de Velox (la clé d'API reste sur le serveur). Sans IA, le Témoin
// marche quand même : questions toutes prêtes et engagements repérés par des mots simples.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NettoyagePC.Nouveau.Temoin;

namespace NettoyagePC.Nouveau
{
    internal sealed class Temoin5 : StackPanel
    {
        private static Temoin5 ouverte;
        private readonly FenetrePrincipale F;
        private readonly TextBlock tCerveau = new TextBlock();
        private readonly StackPanel zoneSoir = new StackPanel { Spacing = 10 }, zoneParler = new StackPanel { Spacing = 10 }, zoneCarnet = new StackPanel { Spacing = 10 }, zoneReglages = new StackPanel { Spacing = 10 };
        private readonly List<BoutonNoyau> onglets = new List<BoutonNoyau>();
        private readonly StackPanel fil = new StackPanel { Spacing = 10 };
        private ScrollViewer defilement;
        private readonly TextBox saisie = new TextBox { AcceptsReturn = false };
        private bool occupe;
        private string brouillon = "";   // réponse en cours d'écriture : gardée si la page se redessine

        /// <summary>(captures) carnet d'exemple, sans lire ni écrire de fichier.</summary>
        public static bool Exemple;

        public static void Ouvrir(FenetrePrincipale f)
        {
            if (ouverte == null) { ouverte = new Temoin5(f); f.Ouvrir("Le Témoin", ouverte, 880); }
            ouverte.Montrer(0);
        }

        private Temoin5(FenetrePrincipale f)
        {
            F = f;
            var P = Habillage.P;
            Spacing = 12;
            if (!Exemple) MoteurTemoin.Charger(true);
            Children.Add(Premium5.Intro("Chaque soir, une question. Le Témoin garde tes réponses et, un jour, sans prévenir, il te ressort ce que tu as dit. Promesse tenue : une fleur pousse sur ta planète. Pas tenue : une pierre."));
            tCerveau.FontFamily = Habillage.Corps; tCerveau.FontSize = 12.5; tCerveau.Foreground = Habillage.Pinceau(P.Discret);
            Children.Add(tCerveau);
            var barre = new WrapPanel { Orientation = Orientation.Horizontal };
            string[] noms = { "Ce soir", "Parler", "Carnet", "Réglages" };
            for (int i = 0; i < noms.Length; i++)
            {
                int k = i;
                var b = new BoutonNoyau(noms[i], i == 0, 120, 34) { TaillePolice = 13.5, Margin = new Thickness(0, 0, 8, 0) };
                b.Clic += () => Montrer(k);
                onglets.Add(b); barre.Children.Add(b);
            }
            Children.Add(barre);
            Children.Add(zoneSoir); Children.Add(zoneParler); Children.Add(zoneCarnet); Children.Add(zoneReglages);
            ConstruireParler();
            Task.Run(() => { string n = Exemple ? "IA sur ton PC · qwen2.5:7b" : MoteurTemoin.NomCerveau(); Dispatcher.UIThread.Post(() => tCerveau.Text = Langue.T("Cerveau du Témoin : ") + n); });
            MoteurTemoin.Change += SurChange;
            DetachedFromVisualTree += (o, e) => { MoteurTemoin.Change -= SurChange; if (ouverte == this) ouverte = null; };
        }

        private void SurChange() { Dispatcher.UIThread.Post(() => { if (onglet == 0) RemplirSoir(); else if (onglet == 2) RemplirCarnet(); }); }

        private int onglet = -1;
        private void Montrer(int k)
        {
            onglet = k;
            zoneSoir.IsVisible = k == 0; zoneParler.IsVisible = k == 1; zoneCarnet.IsVisible = k == 2; zoneReglages.IsVisible = k == 3;
            for (int i = 0; i < onglets.Count; i++) { onglets[i].Principal = i == k; onglets[i].InvalidateVisual(); }
            if (k == 0) RemplirSoir(); else if (k == 2) RemplirCarnet(); else if (k == 3) RemplirReglages(); else saisie.Focus();
        }

        // ------------------------------------------------------------------ éléments
        private static TextBlock Texte(string t, double taille = 14, bool fort = false, Color? c = null)
        {
            return new TextBlock { Text = t, FontFamily = fort ? Habillage.Affichage : Habillage.Corps, FontSize = taille, FontWeight = fort ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(c ?? Habillage.P.Texte), TextWrapping = TextWrapping.Wrap, LineHeight = taille * 1.45 };
        }
        private static Border Carte(Control c, Color? bord = null) { return Premium5.Carte(c, bord ?? Habillage.Alpha(Habillage.P.Accent, 60)); }
        private static BoutonNoyau Bouton(string t, bool principal, Action a, double largeur = 0)
        {
            var b = new BoutonNoyau(t, principal, largeur, 36) { TaillePolice = 13.5, Margin = new Thickness(0, 0, 8, 0) };
            b.Clic += a; return b;
        }

        // ------------------------------------------------------------------ ce soir
        private void RemplirSoir()
        {
            var P = Habillage.P;
            zoneSoir.Children.Clear();
            if (!Exemple) MoteurTemoin.Charger();
            // rappels arrivés
            foreach (var a in MoteurTemoin.Alertes.ToList())
            {
                var s = new StackPanel { Spacing = 8 };
                s.Children.Add(Texte(Langue.T("Rappel"), 12, false, P.Discret)); s.Children.Add(Texte(a, 16, true));
                s.Children.Add(Bouton("C'est vu", false, () => { MoteurTemoin.AlerteVue(); RemplirSoir(); }, 140));
                zoneSoir.Children.Add(Carte(s));
            }
            // souvenir ressorti
            var c = MoteurTemoin.ConfrontationEnAttente;
            if (c != null)
            {
                var e = MoteurTemoin.Entrees.FirstOrDefault(x => x.Id == c.EntreeId);
                var s = new StackPanel { Spacing = 8 };
                if (e != null)
                {
                    s.Children.Add(Texte(string.Format(Langue.T("Le {0}, à la question « {1} », tu as répondu :"), e.Date.ToString("d MMMM yyyy", Langue.Culture), e.Question), 12.5, false, P.Discret));
                    s.Children.Add(Texte("« " + e.Texte + " »", 17, true));
                }
                s.Children.Add(new Border { BorderBrush = Habillage.Pinceau(P.Accent), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 4), Child = Texte(c.Ligne, 14.5, false, P.Accent) });
                var commentaire = new TextBox { Watermark = Langue.T("Un mot là-dessus ? (facultatif)"), AcceptsReturn = true, Height = 64, TextWrapping = TextWrapping.Wrap };
                s.Children.Add(commentaire);
                var choix = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var (v, lib) in new[] { ("kept", "Tenu"), ("partial", "À moitié"), ("broken", "Pas tenu") })
                    choix.Children.Add(Bouton(lib, v == "kept", () =>
                    {
                        MoteurTemoin.Verdict(v, commentaire.Text);
                        F.Statut(v == "kept" ? Langue.T("Une fleur vient de pousser sur ta planète.") : v == "partial" ? Langue.T("Un bourgeon apparaît sur ta planète.") : Langue.T("Une pierre de plus sur ta planète. Elle restera là."));
                        RemplirSoir();
                    }, 150));
                s.Children.Add(choix);
                zoneSoir.Children.Add(Carte(s, Habillage.Alpha(P.Accent, 140)));
            }
            // ta journée sur la planète (missions, énergie, palier)
            try
            {
                var j = Exemple ? new Planete.Croissance.Journee { Faites = 2, Total = 3, Gain = 34, Palier = 5, NomPalier = "Lune", Energie = 610, SeuilSuivant = 750, NomSuivant = "Anneaux" } : Planete.Croissance.Aujourdhui();
                var s = new StackPanel { Spacing = 6 };
                s.Children.Add(Texte(Langue.T("Ta journée sur ta planète"), 12.5, false, P.Discret));
                string missions = j.Total == 0 ? Langue.T("Pas encore de missions aujourd'hui.")
                    : j.Faites == j.Total ? string.Format(Langue.T("Toutes tes missions sont faites ({0}/{1}). Bravo."), j.Faites, j.Total)
                    : string.Format(Langue.T("{0} mission(s) faite(s) sur {1}."), j.Faites, j.Total);
                s.Children.Add(Texte(missions + " " + string.Format(Langue.T("{0} d'énergie aujourd'hui."), (j.Gain >= 0 ? "+" : "") + Math.Round(j.Gain)), 15, true));
                s.Children.Add(Texte(string.Format(Langue.T("Palier {0} : {1}."), j.Palier, Langue.T(j.NomPalier))
                    + (j.NomSuivant != null ? " " + string.Format(Langue.T("Encore {0} d'énergie avant « {1} »."), Math.Max(0, Math.Round(j.SeuilSuivant - j.Energie)), Langue.T(j.NomSuivant)) : ""), 13.5, false, P.Discret));
                zoneSoir.Children.Add(Carte(s, Habillage.Alpha(P.Vert, 90)));
            }
            catch { }
            // question du soir
            string q = MoteurTemoin.QuestionEnAttente;
            if (q != null)
            {
                var s = new StackPanel { Spacing = 10 };
                s.Children.Add(Texte(Langue.T("Question du soir"), 12.5, false, P.Discret));
                s.Children.Add(Texte(q, 22, true));
                var rep = new TextBox { Watermark = Langue.T("Ta réponse… (sois honnête : personne d'autre ne la lira)"), AcceptsReturn = true, Height = 120, TextWrapping = TextWrapping.Wrap, Text = brouillon };
                rep.TextChanged += (o, ev) => brouillon = rep.Text ?? "";
                s.Children.Add(rep);
                var ligne = new WrapPanel { Orientation = Orientation.Horizontal };
                BoutonNoyau garder = null;
                garder = Bouton("Garder ma réponse", true, () =>
                {
                    string t = rep.Text ?? "";
                    if (t.Trim() == "" || occupe) return;
                    occupe = true; garder.Changer(Langue.T("Le Témoin écoute…"));
                    Task.Run(() =>
                    {
                        Entree e = null; try { e = MoteurTemoin.Repondre(t); } catch (Exception ex) { JournalDemarrage.Erreur("Témoin : réponse", ex); }
                        Dispatcher.UIThread.Post(() => { occupe = false; if (e != null) brouillon = ""; RemplirSoir(); if (e != null) MontrerReaction(e); });
                    });
                }, 200);
                ligne.Children.Add(garder);
                ligne.Children.Add(Bouton("Pas ce soir", false, () => { MoteurTemoin.PasCeSoir(); RemplirSoir(); }, 140));
                s.Children.Add(ligne);
                zoneSoir.Children.Add(Carte(s));
            }
            else if (c == null)
            {
                var s = new StackPanel { Spacing = 10 };
                int n = MoteurTemoin.Entrees.Count, ouverts = MoteurTemoin.Entrees.Sum(e => e.Engagements.Count(g => g.Verdict == null));
                s.Children.Add(Texte(n == 0 ? Langue.T("Ton carnet est vide.") : string.Format(Langue.T("{0} réponse(s) gardée(s), {1} engagement(s) en attente de vérification."), n, ouverts), 16, true));
                s.Children.Add(Texte(string.Format(Langue.T("La prochaine question arrive à {0}. Tu peux aussi la demander tout de suite."), MoteurTemoin.Reglages.HeureSoir), 13.5, false, P.Discret));
                BoutonNoyau b = null;
                b = Bouton("Pose-moi la question maintenant", true, () =>
                {
                    if (occupe) return; occupe = true; b.Changer(Langue.T("Le Témoin réfléchit…"));
                    Task.Run(() => { try { MoteurTemoin.PoserMaintenant(); } catch { } Dispatcher.UIThread.Post(() => { occupe = false; RemplirSoir(); }); });
                }, 280);
                s.Children.Add(b);
                zoneSoir.Children.Add(Carte(s));
            }
        }

        private void MontrerReaction(Entree e)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 8 };
            s.Children.Add(Texte(Langue.T("Gardé."), 18, true));
            if (!string.IsNullOrWhiteSpace(e.Reaction)) s.Children.Add(new Border { BorderBrush = Habillage.Pinceau(P.Accent), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 4), Child = Texte(e.Reaction, 14.5, false, P.Accent) });
            if (e.Engagements.Count > 0)
            {
                s.Children.Add(Texte(Langue.T("Je retiens :"), 12.5, false, P.Discret));
                foreach (var g in e.Engagements) s.Children.Add(Texte("•  " + g.Texte + "  (" + string.Format(Langue.T("je vérifierai vers le {0}"), g.VerifierApres.ToString("d MMMM", Langue.Culture)) + ")", 13.5));
            }
            zoneSoir.Children.Insert(0, Carte(s, Habillage.Alpha(P.Vert, 120)));
        }

        // ------------------------------------------------------------------ parler
        private void ConstruireParler()
        {
            var P = Habillage.P;
            defilement = new ScrollViewer { Content = new Border { Child = fil, Padding = new Thickness(16, 12) }, Height = 330, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            zoneParler.Children.Add(new Border { Child = defilement, CornerRadius = Habillage.Rayon(3), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) });
            var idees = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var q in new[] { "Qu'est-ce que je t'ai promis ?", "Comment va mon PC ?", "Rappelle-moi demain à 18 h d'appeler ma mère", "Qu'est-ce que je disais il y a un mois ?" })
            {
                string question = Langue.T(q);
                var b = new BoutonNoyau(question, false, 0, 30) { TaillePolice = 12.5, Margin = new Thickness(0, 0, 8, 6) };
                b.Clic += () => Envoyer(question);
                idees.Children.Add(b);
            }
            zoneParler.Children.Add(idees);
            var bas = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            saisie.Watermark = Langue.T("Écris au Témoin…");
            saisie.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Envoyer(saisie.Text); } };
            bas.Children.Add(saisie);
            var bEnvoyer = new BoutonNoyau("Envoyer", true, 120, 34) { TaillePolice = 13.5, Margin = new Thickness(10, 0, 0, 0) };
            bEnvoyer.Clic += () => Envoyer(saisie.Text);
            Grid.SetColumn(bEnvoyer, 1); bas.Children.Add(bEnvoyer);
            zoneParler.Children.Add(bas);
            foreach (var m in MoteurTemoin.Discussion.Skip(Math.Max(0, MoteurTemoin.Discussion.Count - 20))) Message(m.Role == "user" ? "Toi" : "Le Témoin", m.Texte, m.Role == "user");
            if (fil.Children.Count == 0) Message("Le Témoin", Langue.T("Je suis là. Demande-moi ce que tu m'as promis, comment va ton PC, ou demande-moi de te rappeler quelque chose."), false);
        }

        private SelectableTextBlock Message(string qui, string texte, bool moi)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 2 };
            s.Children.Add(new TextBlock { Text = Langue.T(qui), FontFamily = Habillage.Console, FontSize = 11, Foreground = Habillage.Pinceau(moi ? P.Discret : P.Accent) });
            var corps = new SelectableTextBlock { Text = texte, FontFamily = Habillage.Corps, FontSize = 14, LineHeight = 21, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap };
            s.Children.Add(corps);
            fil.Children.Add(s);
            Dispatcher.UIThread.Post(() => defilement?.ScrollToEnd(), DispatcherPriority.Background);
            return corps;
        }

        private void Envoyer(string texte)
        {
            texte = (texte ?? "").Trim();
            if (texte == "" || occupe) return;
            occupe = true; saisie.Text = "";
            Message("Toi", texte, true);
            var r = Message("Le Témoin", "…", false);
            Task.Run(() =>
            {
                List<string> notes = new List<string>(); string rep;
                try { rep = MoteurTemoin.Parler(texte, out notes); } catch (Exception ex) { rep = ex.Message; }
                Dispatcher.UIThread.Post(() =>
                {
                    r.Text = rep;
                    foreach (var n in notes) Message("Noté", "✓ " + n, true);
                    occupe = false;
                });
            });
        }

        // ------------------------------------------------------------------ carnet
        private void RemplirCarnet()
        {
            var P = Habillage.P;
            zoneCarnet.Children.Clear();
            int f = 0, b = 0, p = 0;
            MoteurTemoin.Jardin(out f, out b, out p, null);
            var jardin = new UniformGrid { Columns = 3 };
            foreach (var (n, lib, col) in new[] { (f, "fleurs · tenu", P.Vert), (b, "bourgeons · à moitié", P.Accent), (p, "pierres · pas tenu", P.Rouge) })
            {
                var s = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(6) };
                s.Children.Add(new TextBlock { Text = n.ToString(), FontFamily = Habillage.Affichage, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(col), HorizontalAlignment = HorizontalAlignment.Center });
                s.Children.Add(Texte(Langue.T(lib), 12.5, false, P.Discret));
                jardin.Children.Add(s);
            }
            zoneCarnet.Children.Add(Carte(jardin));
            var actions = new WrapPanel { Orientation = Orientation.Horizontal };
            BoutonNoyau bc = null;
            bc = Bouton("Ressors-moi un souvenir maintenant", false, () =>
            {
                if (occupe) return; occupe = true; bc.Changer(Langue.T("Le Témoin fouille ton carnet…"));
                Task.Run(() => { bool ok = false; try { ok = MoteurTemoin.Confronter(true); } catch { } Dispatcher.UIThread.Post(() => { occupe = false; if (ok) Montrer(0); else { bc.Changer(Langue.T("Ressors-moi un souvenir maintenant")); F.Statut(Langue.T("Rien à ressortir pour l'instant : réponds d'abord à une question.")); } }); });
            }, 320);
            actions.Children.Add(bc);
            zoneCarnet.Children.Add(actions);
            if (MoteurTemoin.Entrees.Count == 0) { zoneCarnet.Children.Add(Texte(Langue.T("Encore rien. Ta première réponse apparaîtra ici."), 14, false, P.Discret)); return; }
            foreach (var e in MoteurTemoin.Entrees.AsEnumerable().Reverse().Take(60))
            {
                var s = new StackPanel { Spacing = 4 };
                var haut = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                haut.Children.Add(Texte(e.Date.ToString("dddd d MMMM yyyy", Langue.Culture), 12, false, P.Discret));
                var suppr = new BoutonNoyau("Supprimer", false, 0, 26) { TaillePolice = 11.5 };
                bool arme = false; string id = e.Id;
                suppr.Clic += () => { if (!arme) { arme = true; suppr.Changer(Langue.T("Sûr ? Re-cliquer")); return; } MoteurTemoin.Supprimer(id); RemplirCarnet(); };
                Grid.SetColumn(suppr, 1); haut.Children.Add(suppr);
                s.Children.Add(haut);
                s.Children.Add(Texte(e.Question, 14, true));
                if (e.Texte != "") s.Children.Add(Texte(e.Texte, 13.5));
                foreach (var g in e.Engagements)
                {
                    string v = g.Verdict == "kept" ? Langue.T("tenu") : g.Verdict == "partial" ? Langue.T("à moitié") : g.Verdict == "broken" ? Langue.T("pas tenu") : Langue.T("en attente");
                    var col = g.Verdict == "kept" ? P.Vert : g.Verdict == "partial" ? P.Accent : g.Verdict == "broken" ? P.Rouge : P.Discret;
                    s.Children.Add(Texte("→  " + g.Texte + "   ·   " + v, 12.5, false, col));
                }
                zoneCarnet.Children.Add(Carte(s, Habillage.Alpha(P.Bordure, 255)));
            }
        }

        // ------------------------------------------------------------------ réglages
        private void RemplirReglages()
        {
            var P = Habillage.P; var r = MoteurTemoin.Reglages;
            zoneReglages.Children.Clear();
            var s = new StackPanel { Spacing = 10 };
            var actif = new CheckBox { Content = Langue.T("Le Témoin est actif (question du soir et souvenirs ressortis)"), IsChecked = r.Actif };
            var ouvrir = new CheckBox { Content = Langue.T("Me prévenir par une notification Windows à l'heure de la question (si la planète est allumée)"), IsChecked = r.OuvrirSeul };
            var prenom = new TextBox { Text = r.Prenom, Watermark = Langue.T("Ton prénom"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            var heure = new TextBox { Text = r.HeureSoir, Width = 90 };
            var silence1 = new TextBox { Text = r.SilenceDebut, Width = 90 }; var silence2 = new TextBox { Text = r.SilenceFin, Width = 90 };
            var frequence = new ComboBox { Width = 260 };
            var valeurs = new[] { 0.5, 1, 2, 4, 7 };
            foreach (var v in valeurs) frequence.Items.Add(v < 1 ? Langue.T("toutes les deux semaines") : string.Format(Langue.T("{0} fois par semaine"), v));
            frequence.SelectedIndex = Math.Max(0, Array.FindIndex(valeurs, v => Math.Abs(v - r.ParSemaine) < .01));
            var cerveau = new ComboBox { Width = 380 };
            var modes = new[] { ("auto", "Automatique : IA sur le PC, sinon IA en ligne (Premium)"), ("local", "IA sur le PC uniquement (Ollama)"), ("relais", "IA en ligne de Velox Premium uniquement"), ("aucun", "Sans IA : questions toutes prêtes") };
            foreach (var (_, lib) in modes) cerveau.Items.Add(Langue.T(lib));
            cerveau.SelectedIndex = Math.Max(0, Array.FindIndex(modes, m => m.Item1 == r.Cerveau));
            Func<string, Control, Control> ligne = (lib, c) => { var w = new WrapPanel { Orientation = Orientation.Horizontal }; var t = Texte(Langue.T(lib), 13.5); t.Width = 260; t.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(t); w.Children.Add(c); return w; };
            s.Children.Add(actif); s.Children.Add(ouvrir);
            s.Children.Add(ligne("Comment le Témoin t'appelle", prenom));
            s.Children.Add(ligne("Heure de la question (HH:MM)", heure));
            var sil = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 }; sil.Children.Add(silence1); sil.Children.Add(Texte(Langue.T("à"), 13.5)); sil.Children.Add(silence2);
            s.Children.Add(ligne("Ne pas me déranger de", sil));
            s.Children.Add(ligne("Souvenirs ressortis", frequence));
            s.Children.Add(ligne("Cerveau", cerveau));
            s.Children.Add(Texte(Langue.T("Ton carnet reste sur ce PC. Avec l'IA sur le PC, rien ne part sur Internet. Avec l'IA en ligne (Premium), le texte de tes réponses passe par le relais de Velox puis par l'IA, sans être gardé par Velox."), 12.5, false, P.Discret));
            s.Children.Add(Bouton("Enregistrer", true, () =>
            {
                r.Actif = actif.IsChecked == true; r.OuvrirSeul = ouvrir.IsChecked == true; r.Prenom = (prenom.Text ?? "").Trim();
                if (System.Text.RegularExpressions.Regex.IsMatch(heure.Text ?? "", @"^([01]\d|2[0-3]):[0-5]\d$")) r.HeureSoir = heure.Text;
                if (System.Text.RegularExpressions.Regex.IsMatch(silence1.Text ?? "", @"^([01]\d|2[0-3]):[0-5]\d$")) r.SilenceDebut = silence1.Text;
                if (System.Text.RegularExpressions.Regex.IsMatch(silence2.Text ?? "", @"^([01]\d|2[0-3]):[0-5]\d$")) r.SilenceFin = silence2.Text;
                r.ParSemaine = valeurs[Math.Max(0, frequence.SelectedIndex)]; r.Cerveau = modes[Math.Max(0, cerveau.SelectedIndex)].Item1;
                MoteurTemoin.SauverReglages();
                F.Statut(Langue.T("Réglages du Témoin enregistrés."));
                Task.Run(() => { MoteurTemoin.Cerveau(true); string n = MoteurTemoin.NomCerveau(); Dispatcher.UIThread.Post(() => tCerveau.Text = Langue.T("Cerveau du Témoin : ") + n); });
            }, 160));
            zoneReglages.Children.Add(Carte(s));
        }
    }
}
