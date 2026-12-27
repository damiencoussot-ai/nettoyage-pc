// Velox - espace membre : la rubrique Premium d'un abonné (ou pendant l'essai). Sa carte et sa licence, ses réglages de son
// jeu par jeu à partager, ce que Velox fait tout seul, puis ses outils. Ni prix ni comparatif : il a déjà Premium.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    /// <summary>État des quatre automatismes montrés à l'abonné.</summary>
    internal sealed class EtatAutomatismes
    {
        public ReglagesGardien Gardien = new ReglagesGardien();
        public bool Applications;
    }

    internal sealed partial class PagePremium5
    {
        /// <summary>(captures) réglages de Pas boostés et automatismes d'exemple : rien n'est lu ni modifié.</summary>
        public static ReglagesMoteurSon ExempleSon;
        public static EtatAutomatismes ExempleAutomatismes;

        private void ConstruireMembre()
        {
            Children.Add(DeuxColonnes(Carte(), ReglagesDeSon(), "35*,60*", 640, 16));
            Children.Add(Section("Velox s'en occupe tout seul", Automatismes()));
            Children.Add(Outils());
            Children.Add(Liens("Une question sur ta licence ?"));
        }

        // ---------------------------------------------------------------- la carte
        private Control Carte()
        {
            var P = Habillage.P;
            bool essai = Licence.EnEssai;
            // fond foncé dans les deux thèmes et avec toutes les couleurs de l'interface : le texte reste blanc
            Color c1 = Habillage.Melanger(P.Accent2, Color.FromRgb(20, 8, 40), 0.45), c2 = Habillage.Melanger(P.Accent, Color.FromRgb(20, 12, 60), 0.45), c3 = Habillage.Melanger(P.Accent, Color.FromRgb(14, 10, 44), 0.72);
            Color doux = Color.FromRgb(240, 235, 255);
            var haut = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            haut.Children.Add(Texte(essai ? "Essai gratuit" : "Membre Premium", 14, Colors.White, true));
            var etoile = new TextBlock { Text = "★", FontSize = 22, Foreground = Brushes.White }; Grid.SetColumn(etoile, 1); haut.Children.Add(etoile);
            var bas = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Bottom };
            string nom = Licence.Titulaire != "" ? Licence.Titulaire : "Velox";
            bas.Children.Add(new TextBlock
            {
                Text = !essai ? nom : Licence.JoursEssaiRestants <= 1 ? Langue.T("Dernier jour") : Langue.F("{0} jours restants", Licence.JoursEssaiRestants),
                FontFamily = Habillage.Affichage, FontSize = 27, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (essai)
            {
                var t = Texte("", 13, doux);
                t.Text = (Licence.FinEssai.HasValue ? Langue.F("Se termine le {0}.", Licence.FinEssai.Value.ToString("dd/MM/yyyy")) + " " : "") + Langue.T("Rien n'est facturé.");
                bas.Children.Add(t);
            }
            else
            {
                var l = new WrapPanel { Orientation = Orientation.Horizontal };
                if (Licence.CleMasquee != "") l.Children.Add(new TextBlock { Text = Licence.CleMasquee, FontFamily = Habillage.Console, FontSize = 13, Foreground = Habillage.Pinceau(doux), Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center });
                string date = Licence.Fin.HasValue ? Langue.F("Valable jusqu'au {0}", Licence.Fin.Value.ToString("dd/MM/yyyy"))
                    : Licence.ActiveeLe.HasValue ? Langue.F("Activé le {0}", Licence.ActiveeLe.Value.ToString("dd/MM/yyyy")) : "";
                if (date != "") { var t = Texte("", 13, doux); t.Text = date; l.Children.Add(t); }
                bas.Children.Add(l);
            }
            var dedans = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), MinHeight = 140 };
            Grid.SetRow(bas, 1); dedans.Children.Add(haut); dedans.Children.Add(bas);
            var carte = new Border
            {
                Child = dedans, Padding = new Thickness(20, 16), CornerRadius = Habillage.Rayon(4), BorderThickness = new Thickness(1), BorderBrush = Habillage.Pinceau(P.Accent2, 170),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(c1, 0), new GradientStop(c2, 0.6), new GradientStop(c3, 1) },
                },
            };

            var dessous = new StackPanel { Spacing = 10, Margin = new Thickness(0, 12, 0, 0) };
            if (Licence.Remarque != "") dessous.Children.Add(Texte(Licence.Remarque, 13, P.Orange));
            if (essai)
            {
                dessous.Children.Add(Texte("Tes réglages restent sur ce PC. À la fin de l'essai, les outils se verrouillent, c'est tout.", 13, P.Discret));
                var garder = new BoutonNoyau(Langue.F("Garder Premium · {0} / mois", Boutique.Prix), true, 0, 42) { TaillePolice = 14 };
                garder.Clic += () => Achat5.Ouvrir(F);
                var cle = new BoutonNoyau("J'ai une clé", false, 0, 42) { TaillePolice = 14 };
                cle.Clic += () => Achat5.Ouvrir(F, true);
                dessous.Children.Add(garder); dessous.Children.Add(cle);
            }
            else
            {
                if (Licence.PcActifs > 0) dessous.Children.Add(Places(Licence.PcActifs));
                var licence = new BoutonNoyau("Ma licence", false, 0, 42) { TaillePolice = 14 };
                licence.Clic += GererLicence;
                if (Licence.Type == "boutique")
                {
                    var abonnement = new BoutonNoyau("Mon abonnement", false, 0, 42) { TaillePolice = 14 };
                    abonnement.Clic += MonAbonnement;
                    Grid.SetColumn(abonnement, 1);
                    dessous.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*"), ColumnSpacing = 10, Children = { licence, abonnement } });
                }
                else dessous.Children.Add(licence);
            }
            var g = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            Grid.SetRow(dessous, 1); g.Children.Add(carte); g.Children.Add(dessous);
            return g;
        }

        /// <summary>« Active sur 2 PC sur 3 », un petit écran par place.</summary>
        private static Control Places(int utilisees)
        {
            var P = Habillage.P;
            var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            for (int i = 0; i < Boutique.NombrePc; i++)
            {
                var b = Habillage.Pinceau(i < utilisees ? P.Vert : P.Discret, i < utilisees ? 255 : 130);
                s.Children.Add(new StackPanel
                {
                    Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
                    Children = { new Border { Width = 25, Height = 16, CornerRadius = new CornerRadius(2), BorderBrush = b, BorderThickness = new Thickness(2) }, new Border { Width = 12, Height = 2, Background = b, HorizontalAlignment = HorizontalAlignment.Center } },
                });
            }
            var t = Texte("", 13, P.Texte); t.Text = Langue.F("Active sur {0} PC sur {1}", utilisees, Boutique.NombrePc); t.Margin = new Thickness(4, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
            s.Children.Add(t);
            return s;
        }

        private void MonAbonnement()
        {
            F.Demander("Mon abonnement", "Pour changer de carte bancaire ou arrêter l'abonnement, ouvre le lien reçu dans l'e-mail de Stripe. Tu ne le retrouves pas ? Demande-le sur le Discord de Velox.\n\nSi tu arrêtes, Premium reste actif jusqu'à la fin du mois payé. Si tu as acheté Premium en une fois avant, il reste à vie : il n'y a rien à gérer.",
                "Ouvrir Discord", "Fermer", oui => { if (oui) try { Programmes.Ouvrir(Boutique.UrlDiscord); } catch (Exception ex) { F.Statut(ex.Message, true); } });
        }

        // ---------------------------------------------------------------- réglages de son
        private const int JeuxMontres = 3;

        private Control ReglagesDeSon()
        {
            var P = Habillage.P;
            ReglagesMoteurSon m;
            try { m = ExempleSon ?? MoteurSon.Lire(); } catch (Exception ex) { JournalDemarrage.Erreur("réglages de Pas boostés (espace membre)", ex); m = new ReglagesMoteurSon(); }
            var haut = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            haut.Children.Add(Titre("Tes réglages de son"));
            var ce = m.Actif ? P.Vert : P.Discret;
            var etat = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
                Children = { new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Habillage.Pinceau(ce), VerticalAlignment = VerticalAlignment.Center }, Texte(m.Actif ? "Pas boostés actif" : "Pas boostés coupé", 13, ce, true) },
            };
            Grid.SetColumn(etat, 1); haut.Children.Add(etat);

            var lignes = new StackPanel();
            var tous = EspaceMembre.Reglages(m);
            var montres = tous.Take(tous.Count - 1).Take(JeuxMontres).Concat(tous.Skip(tous.Count - 1)).ToList();
            foreach (var r in montres) lignes.Children.Add(LigneReglage(r));
            int restants = tous.Count - montres.Count;
            if (restants > 0) { var t = Texte("", 12.5, P.Discret); t.Text = Langue.F("{0} autre(s) jeu(x) avec leur réglage : ouvre Velox Sync pour les voir.", restants); lignes.Children.Add(t); }

            var boutons = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            boutons.Children.Add(Bouton("Ouvrir le Studio son", true, () => F.Afficher("Audio", true)));
            // Velox Sync peut changer un réglage : la page est refaite à sa fermeture
            boutons.Children.Add(Bouton(restants > 0 ? "Ouvrir Velox Sync" : "Coller un code", false, () => VeloxSync5.Ouvrir(F).Fermee += () => Dispatcher.UIThread.Post(Construire)));
            var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
            Grid.SetRow(lignes, 1); Grid.SetRow(boutons, 2);
            g.Children.Add(haut); g.Children.Add(lignes); g.Children.Add(boutons);
            var b = Boite(g, new Thickness(20, 16, 20, 14));
            b.Background = Habillage.Pinceau(Habillage.Melanger(P.Carte, P.Accent, P.Sombre ? 0.10 : 0.04)); b.BorderBrush = Habillage.Pinceau(P.Accent, 140);
            return b;
        }

        private Control LigneReglage(ReglageMembre r)
        {
            var P = Habillage.P;
            string detail = VeloxSync5.Decrire(r.Reglage), code = VeloxSync.Coder(r.Reglage);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            var t = Texte("", 12.5, P.Discret); t.Text = detail;
            g.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Texte(r.Nom, 14, P.Texte, true), t } });
            var b = new BoutonNoyau("Partager", false, 0, 32) { TaillePolice = 13, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(b, Langue.T("Partager") + " : " + Langue.T(r.Nom));
            ToolTip.SetTip(b, Langue.T("Copie le code de ce réglage, à coller sur Discord."));
            b.Clic += async () =>
            {
                try
                {
                    if (F.Clipboard == null) return;
                    await F.Clipboard.SetTextAsync(code);
                    t.Text = Langue.F("{0} copié : colle-le sur Discord.", code); t.Foreground = Habillage.Pinceau(P.Vert);
                }
                catch (Exception ex) { JournalDemarrage.Erreur("copie du code Velox Sync", ex); F.Statut(Langue.T("Windows n'a pas pu copier le code : réessaie."), true); }
            };
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return new Border { Child = g, Padding = new Thickness(0, 7), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(0, 1, 0, 0) };
        }

        // ---------------------------------------------------------------- automatismes
        private static EtatAutomatismes LireAutomatismes()
        {
            var e = new EtatAutomatismes();
            try { e.Gardien = ReglagesGardien.Lire(); } catch (Exception ex) { JournalDemarrage.Erreur("réglages du gardien (espace membre)", ex); }
            return e;
        }

        private Control Automatismes()
        {
            var exemple = ExempleAutomatismes;
            var e = exemple ?? LireAutomatismes();
            var tSauvegarde = new TextBlock();
            var iGardien = new Interrupteur5(false); var iJeu = new Interrupteur5(false); var iSauvegarde = new Interrupteur5(false);
            var iApps = new Interrupteur5(e.Applications);
            Action montrer = () =>
            {
                // le mode jeu et la sauvegarde sont faits par le gardien : arrêté, ils ne marchent pas, et c'est ce qui est montré
                iGardien.Actif = e.Gardien.Actif;
                iJeu.Actif = e.Gardien.Actif && e.Gardien.ModeJeuAuto;
                iSauvegarde.Actif = e.Gardien.Actif && e.Gardien.SauvegardeAuto;
                tSauvegarde.Text = e.Gardien.SauvegardeId == "" ? Langue.T("Branche un disque pour commencer") : e.Gardien.SauvegardeLibelle != "" ? Langue.F("Sur « {0} »", e.Gardien.SauvegardeLibelle) : Langue.T("Sur ton disque de sauvegarde");
            };
            Action relire = () => { if (exemple == null) e.Gardien = LireAutomatismes().Gardien; montrer(); };
            Action parGardien = () => Gardien5.OuvrirPuis(F, relire);
            montrer();
            iGardien.Demande += oui => { if (exemple == null) Gardien5.Commuter(F, oui, x => relire()); };
            iJeu.Demande += oui => { if (exemple == null) AvecGardien(oui, x => x.ModeJeuAuto = oui, relire); };
            iSauvegarde.Demande += oui =>
            {
                if (exemple != null) return;
                if (oui && e.Gardien.SauvegardeId == "") { parGardien(); return; }   // pas encore de disque : on le choisit dans la fenêtre du gardien
                AvecGardien(oui, x => x.SauvegardeAuto = oui, relire);
            };
            Action lireApps = () =>
            {
                if (exemple != null) return;
                // la liste des tâches de Windows se lit en une fraction de seconde : hors du fil de l'interface
                Task.Run(() => MajAppsAuto.Active).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (!t.IsFaulted) iApps.Actif = t.Result; }));
            };
            iApps.Demande += oui => { if (exemple == null) F.LancerAction(oui ? "planifierapps" : "deplanifierapps", () => Dispatcher.UIThread.Post(lireApps)); };
            if (!F.Source.Immediat) lireApps();
            return Colonnes(new[]
            {
                Automatisme("Gardien", new TextBlock { Text = Langue.T("Démarrage, disque, antivirus, chaleur") }, iGardien),
                Automatisme("Mode jeu automatique", new TextBlock { Text = Langue.T("Dès qu'un jeu se lance") }, iJeu),
                Automatisme("Sauvegarde", tSauvegarde, iSauvegarde),
                Automatisme("Mises à jour", new TextBlock { Text = Langue.T("Tes applications, chaque semaine") }, iApps),
            }, 4, 860);
        }

        /// <summary>Change un réglage tenu par le gardien ; pour l'allumer, le gardien doit marcher (question s'il est arrêté).</summary>
        private void AvecGardien(bool oui, Action<ReglagesGardien> change, Action apres)
        {
            Action ecrire = () => { OutilsPremium2.Regler(change); apres(); };
            bool actif; try { actif = ReglagesGardien.Lire().Actif; } catch { actif = false; }
            if (!oui || actif) { ecrire(); return; }
            F.Demander("Le gardien est arrêté", "C'est le gardien qui fait ce travail en arrière-plan. L'activer maintenant ?", "Activer", "Annuler", ok =>
            {
                if (ok) Gardien5.Commuter(F, true, x => ecrire());
            });
        }

        private static Control Automatisme(string nom, TextBlock detail, Interrupteur5 i)
        {
            var P = Habillage.P;
            detail.FontFamily = Habillage.Corps; detail.FontSize = 12.5; detail.Foreground = Habillage.Pinceau(P.Discret); detail.TextWrapping = TextWrapping.Wrap;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
            g.Children.Add(new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { Texte(nom, 14, P.Texte, true), detail } });
            AutomationProperties.SetName(i, Langue.T(nom));
            i.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(i, 1); g.Children.Add(i);
            return Boite(g, new Thickness(16, 12));
        }
    }
}
