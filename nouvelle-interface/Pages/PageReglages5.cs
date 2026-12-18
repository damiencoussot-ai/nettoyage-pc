// Velox 5 - réglages : profil (pseudo), apparence, langue, entretien automatique, raccourci, à propos,
// informations légales. Mêmes réglages que la version 4 (même fichier parametres.json).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class PageReglages5
    {
        /// <summary>Entretien automatique programmé ? (null : pas encore lu ; remis à null après « planifier » ou « déplanifier »)</summary>
        public static bool? EntretienActif;

        public static Control Creer(FenetrePrincipale f)
        {
            var pile = new StackPanel { Spacing = 16, Margin = new Thickness(28, 6, 16, 24) };
            Parametres r;
            try { r = Parametres.Lire(); } catch { r = new Parametres(); }
            string theme = r.Theme ?? "Sombre";
            bool fond = EtatFenetre.Lire().FondALaFermeture;
            string libelleTheme = theme == "Auto" ? "Automatique (comme Windows)" : theme == "Clair" ? "Thème clair" : "Thème sombre";
            var entretien = CarteAction.A("Entretien automatique", "Nettoyage rapide chaque dimanche, optimisation complète toutes les 4 semaines et surveillance des disques, même application fermée.", "Activer", "planifier", true);
            pile.Children.Add(Cartes.Grille(f, new[]
            {
                CarteAction.Code("Mon profil", "Ton pseudo, affiché à l'accueil. Il reste sur ce PC : pas de compte, pas de mot de passe.", "Modifier mon profil", () => Profil5(f), true),
                CarteAction.Code("Apparence", Langue.T("Thème clair, sombre, ou automatique (suit le réglage de Windows). Le bouton soleil / lune en haut bascule aussi en un clic.") + " " + Langue.F("Actuellement : {0}.", Langue.T(libelleTheme)),
                    theme == "Sombre" ? "Passer en clair" : theme == "Clair" ? "Passer en automatique" : "Passer en sombre", () => ChangerTheme(f, theme)),
                entretien,
            }));
            pile.Children.Add(CarteLangue(f, r));
            pile.Children.Add(CarteCouleur(f));
            pile.Children.Add(Cartes.Page(f, null, new[]
            {
                CarteAction.Code("Profil d'utilisation", Langue.T("Gamer, Bureautique ou PC familial : règle d'un coup tes favoris et ce que le gardien surveille.") + (Profils5.Actuel() != "" ? " " + Langue.F("Actuellement : {0}.", Profils5.Actuel()) : ""),
                    "Choisir un profil", () => Profils5.Ouvrir(f), true),
                CarteAction.Code("Style de l'interface", Langue.T("Arrondi : le look clair et doux, depuis la version 5.22. HUD : le look futuriste de la 5.5. Classique : l'apparence d'avant. Tes outils, tes favoris et tes réglages restent les mêmes.") + " " + Langue.F("Actuellement : {0}.", Langue.T(Habillage.Arrondi ? "Arrondi" : Habillage.Hud ? "HUD" : "Classique")),
                    Habillage.Arrondi ? "Passer au style HUD" : Habillage.Hud ? "Passer au style classique" : "Passer au style arrondi",
                    () => { f.ChangerStyle(Habillage.Arrondi ? "hud" : Habillage.Hud ? "classique" : "arrondi"); f.Afficher("Reglages", false); }, true),
                CarteAction.Code("Corbeille pendant le nettoyage", Langue.T("Par défaut, le nettoyage ne touche pas à la Corbeille : ce que tu y as mis reste récupérable. Tu peux demander à Velox de la vider à chaque nettoyage pour libérer plus d'espace.") + " " + Langue.T(r.ViderCorbeille ? "Actuellement : la Corbeille est vidée à chaque nettoyage." : "Actuellement : la Corbeille n'est jamais vidée par Velox."),
                    r.ViderCorbeille ? "Ne plus la vider" : "Vider la Corbeille", () =>
                    {
                        if (r.ViderCorbeille) { f.EnregistrerReglage(x => x.ViderCorbeille = false); f.Statut(Langue.T("Velox ne videra plus la Corbeille.")); f.Afficher("Reglages", false); return; }
                        f.Demander("Vider la Corbeille à chaque nettoyage ?", "Tout ce qui se trouve dans la Corbeille sera supprimé définitivement à chaque nettoyage, y compris les nettoyages automatiques. Les fichiers que Velox y a mis (gros fichiers, doublons, restes de programmes) ne pourront alors plus être restaurés depuis l'Historique.", "Vider la Corbeille", "Annuler", oui =>
                        {
                            if (!oui) return;
                            f.EnregistrerReglage(x => x.ViderCorbeille = true); f.Statut(Langue.T("La Corbeille sera vidée à chaque nettoyage.")); f.Afficher("Reglages", false);
                        });
                    }),
                CarteAction.Code("Statut Discord", Langue.T("Quand Velox est ouvert, ton profil Discord affiche « Joue à Velox », le palier de ta planète et un bouton pour le télécharger. Velox parle seulement à l'application Discord de ce PC, et le statut disparaît pendant tes jeux pour laisser voir le jeu.") + " " + Langue.T(r.SansStatutDiscord ? "Actuellement : masqué." : "Actuellement : affiché."),
                    r.SansStatutDiscord ? "Afficher" : "Masquer", () =>
                    {
                        bool masquer = !r.SansStatutDiscord;
                        f.EnregistrerReglage(x => x.SansStatutDiscord = masquer);
                        f.Statut(Langue.T(masquer ? "Ton statut Discord ne montrera plus Velox (dans quelques secondes)." : "Ton statut Discord montrera Velox (dans quelques secondes, si Discord est ouvert)."));
                        f.Afficher("Reglages", false);
                    }),
                CarteAction.Code("Rapport d'erreurs anonyme", Langue.T("Facultatif. Quand Velox rencontre une erreur, il peut te proposer d'envoyer un rapport anonyme à l'éditeur pour la corriger. Tu vois le texte exact avant chaque envoi, et rien ne part sans ton clic.") + " " + Langue.T(r.RapportErreurs ? "Actuellement : Velox te le propose (au plus une fois par jour)." : "Actuellement : désactivé, rien n'est jamais envoyé."),
                    r.RapportErreurs ? "Désactiver" : "Activer", () =>
                    {
                        bool actif = !r.RapportErreurs;
                        f.EnregistrerReglage(x => x.RapportErreurs = actif);
                        f.Statut(Langue.T(actif ? "Velox te proposera un rapport anonyme quand il rencontre une erreur." : "Plus aucun rapport ne te sera proposé."));
                        f.Afficher("Reglages", false);
                        if (actif) RapportErreurs5.Montrer(f);
                    }),
                CarteAction.Code("Fermer la fenêtre", Langue.T("Les raccourcis en jeu (Pas boostés, égaliseur, overlay Ctrl+Alt+O) ne marchent que Velox ouvert. Quand ils sont actifs, le × peut laisser Velox en fond : une icône près de l'horloge le ramène, et son clic droit le quitte.") + " " + Langue.T(fond ? "Actuellement : Velox reste en fond quand des raccourcis sont actifs." : "Actuellement : le × quitte toujours Velox."),
                    fond ? "Toujours quitter" : "Rester en fond", () =>
                    {
                        EtatFenetre.Modifier(x => x.FondALaFermeture = !fond);
                        f.Statut(Langue.T(fond ? "Le × quittera Velox, même avec des raccourcis actifs." : "Le × laissera Velox en fond quand des raccourcis en jeu sont actifs."));
                        f.Afficher("Reglages", false);
                    }),
                CarteAction.Code("Visite guidée", "30 secondes pour découvrir l'interface : les rubriques, l'indice du PC, l'accès rapide, les alertes et Ctrl+K.", "Lancer la visite", () => { f.Afficher("Accueil", false); Visite5.Lancer(f); }),
                CarteAction.Code("Mode simple", "Pour un débutant (un parent, par exemple) : un seul écran avec trois gros boutons, sans les options avancées.", "Activer le mode simple", () =>
                    f.Demander("Passer au mode simple ?", "L'écran ne montrera plus que trois gros boutons : Nettoyer mon PC, Vérifier mon PC, Appeler à l'aide. Le lien « Afficher toutes les options » en bas de l'écran permet de revenir au mode complet.", "Passer au mode simple", "Annuler", oui => { if (oui) f.AppliquerModeSimple(true); })),
                CarteAction.Code("Informations légales", "Contrat de licence, conditions de vente, politique de confidentialité et mentions légales.", "Consulter", () => Legal5(f)),
                CarteAction.Code("À propos", "Version, éditeur, page officielle et engagements de Velox.", "Afficher", () => APropos(f)),
                CarteAction.Code("Raccourci sur le Bureau", "Ajoute « Velox » sur ton Bureau pour lancer l'application en un double-clic.", "Créer le raccourci", () => CreerRaccourci(f)).Plus(),
                CarteAction.A("Compatibilité de ce PC", "Version de Windows, matériel, disques, antivirus : ce que Velox a détecté et les fonctions disponibles sur ce PC.", "Vérifier", "compat").Plus(),
            }, "Reglages"));
            // entretien : « Activer » ou « Désactiver » selon que les tâches sont programmées (lu une fois en arrière-plan)
            if (EntretienActif == true) { entretien.Bouton = "Désactiver"; entretien.Cible = "action:deplanifier"; entretien.Principal = false; }
            if (EntretienActif == null && !f.Source.Immediat)
                Task.Run(() => { try { return Moteur.TacheExiste(Moteur.TacheHebdo); } catch { return false; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    EntretienActif = t.Result;
                    if (t.Result && f.PageActive == "Reglages") f.Afficher("Reglages", false);
                }));
            return pile;
        }

        private static void ChangerTheme(FenetrePrincipale f, string actuel)
        {
            string suivant = actuel == "Sombre" ? "Clair" : actuel == "Clair" ? "Auto" : "Sombre";
            f.EnregistrerReglage(r => r.Theme = suivant);
            bool sombre = suivant == "Sombre" || (suivant == "Auto" && !Programme.WindowsEnClair());
            f.ChangerTheme(sombre);
            f.Afficher("Reglages", false);
        }

        private static Control CarteLangue(FenetrePrincipale f, Parametres r)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 8 };
            s.Children.Add(new TextBlock { Text = Langue.T("Langue"), FontFamily = Habillage.Affichage, FontSize = 16.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte) });
            s.Children.Add(new TextBlock { Text = Langue.T("Langue de l'interface. Les journaux détaillés des actions restent en français."), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            var cb = new ComboBox { Width = 260, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var l in Langue.Disponibles) cb.Items.Add(l.Value);
            cb.SelectedIndex = Math.Max(0, Langue.Disponibles.FindIndex(l => l.Key == Langue.Code));
            cb.SelectionChanged += (o, e) =>
            {
                if (cb.SelectedIndex < 0) return;
                string code = Langue.Disponibles[cb.SelectedIndex].Key;
                if (code == (r.Langue ?? "fr")) return;
                r.Langue = code;
                f.EnregistrerReglage(x => x.Langue = code);
                string q = code == "en" ? "The language will change when Velox restarts. Restart now?" : code == "es" ? "El idioma cambiará al reiniciar Velox. ¿Reiniciar ahora?" : "La langue changera au redémarrage de Velox. Redémarrer maintenant ?";
                if (f.Moteur.EnCours) { f.Statut(q.Split('.')[0] + "."); return; }
                f.Demander(q, null, code == "en" ? "Restart" : code == "es" ? "Reiniciar" : "Redémarrer", code == "en" ? "Later" : code == "es" ? "Más tarde" : "Plus tard", oui =>
                {
                    if (!oui) return;
                    try
                    {
                        Process.Start(new ProcessStartInfo(Chemins.Exe, "--relance") { UseShellExecute = false, WorkingDirectory = Chemins.Ici });
                        f.Close();
                    }
                    catch (Exception ex) { f.Statut("Impossible de redémarrer : " + ex.Message, true); }
                });
            };
            s.Children.Add(cb);
            return new Border { Child = s, Padding = new Thickness(20, 18), CornerRadius = Habillage.Rayon(3), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0) };
        }

        /// <summary>Couleur de l'interface : « Noyau » pour tous, les cinq autres avec Premium (mêmes couleurs que la version 4).</summary>
        private static Control CarteCouleur(FenetrePrincipale f)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 8 };
            s.Children.Add(new TextBlock { Text = Langue.T("Couleur de l'interface"), FontFamily = Habillage.Affichage, FontSize = 16.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte) });
            s.Children.Add(new TextBlock { Text = Langue.T(Habillage.Arrondi ? "Noyau (violet et rose) est la couleur d'origine. Océan, Émeraude, Améthyste, Coucher de soleil et Rubis font partie de Premium." : "Noyau (cyan) est la couleur d'origine. Océan, Émeraude, Améthyste, Coucher de soleil et Rubis font partie de Premium."), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap });
            var rangee = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var c in Habillage.Couleurs)
            {
                var couleur = c;
                bool choisie = c.Cle == Habillage.CouleurActuelle, verrou = c.Premium && !Licence.Premium;
                var pastille = new Border
                {
                    Width = 38, Height = 38, CornerRadius = new CornerRadius(19), HorizontalAlignment = HorizontalAlignment.Center,
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        // style arrondi : « Noyau » y est violet vers rose
                        GradientStops = Habillage.Arrondi && c.Cle == "aurore"
                            ? new GradientStops { new GradientStop(P.Sombre ? Color.FromRgb(124, 92, 255) : Color.FromRgb(98, 60, 230), 0), new GradientStop(P.Sombre ? Color.FromRgb(255, 63, 164) : Color.FromRgb(214, 30, 130), 1) }
                            : new GradientStops { new GradientStop(P.Sombre ? c.Sombre1 : c.Clair1, 0), new GradientStop(P.Sombre ? c.Sombre2 : c.Clair2, 1) },
                    },
                    Opacity = verrou ? 0.55 : 1,
                };
                if (verrou)
                    pastille.Child = new TextBlock { Text = "PRO", FontFamily = Habillage.Console, FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var anneau = new Border
                {
                    Child = pastille, Padding = new Thickness(3), CornerRadius = new CornerRadius(23), HorizontalAlignment = HorizontalAlignment.Center,
                    BorderThickness = new Thickness(2), BorderBrush = Habillage.Pinceau(choisie ? P.Texte : Colors.Transparent),
                };
                var element = new StackPanel { Spacing = 5, Width = 104, Margin = new Thickness(0, 0, 6, 6), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Background = Brushes.Transparent };
                element.Children.Add(anneau);
                element.Children.Add(new TextBlock { Text = Langue.T(c.Nom), FontFamily = Habillage.Corps, FontSize = 12, Foreground = Habillage.Pinceau(choisie ? P.Texte : P.Discret), FontWeight = choisie ? FontWeight.SemiBold : FontWeight.Normal, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
                ToolTip.SetTip(element, Langue.T(c.Nom) + (verrou ? " (Premium)" : ""));
                element.PointerReleased += (o, e) =>
                {
                    if (couleur.Cle == Habillage.CouleurActuelle) return;
                    f.ChangerCouleur(couleur.Cle);
                    if (f.PageActive == "Reglages") f.Afficher("Reglages", false);
                };
                rangee.Children.Add(element);
            }
            s.Children.Add(rangee);
            return new Border { Child = s, Padding = new Thickness(20, 18), CornerRadius = Habillage.Rayon(3), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0) };
        }

        /// <summary>Profil : le pseudo (24 caractères au plus), enregistré sur ce PC.</summary>
        private static void Profil5(FenetrePrincipale f)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 10 };
            s.Children.Add(new TextBlock { Text = Langue.T("Comment veux-tu qu'on t'appelle ? (facultatif)"), FontFamily = Habillage.Corps, FontSize = 14, Foreground = Habillage.Pinceau(P.Texte) });
            var tb = new TextBox { Text = f.Pseudo ?? "", MaxLength = 24, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Watermark = Langue.T("Ton pseudo") };
            s.Children.Add(tb);
            s.Children.Add(new TextBlock { Text = Langue.T("Il s'affiche à l'accueil (« Bonjour, … »). Il reste sur ce PC."), FontFamily = Habillage.Corps, FontSize = 12.5, Foreground = Habillage.Pinceau(P.Discret) });
            var ok = new BoutonNoyau("Enregistrer", true, 140, 36) { TaillePolice = 14, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            s.Children.Add(ok);
            var w = f.Ouvrir("Mon profil", s, 520);
            ok.Clic += () =>
            {
                string p = Profil.Nettoyer(tb.Text);
                f.Pseudo = p;
                f.EnregistrerReglage(r => { r.Pseudo = p; r.ProfilCree = true; });
                w.Fermer();
                f.Statut(p == "" ? "Pseudo retiré." : Langue.F("Pseudo enregistré : {0}.", p));
                f.Afficher(f.PageActive, false);
            };
        }

        /// <summary>Textes légaux intégrés au programme, un onglet par document.</summary>
        public static void Legal5(FenetrePrincipale f, string premiere = null)
        {
            var P = Habillage.P;
            var texte = new SelectableTextBlock { FontFamily = Habillage.Corps, FontSize = 13, LineHeight = 20, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap };
            var onglets = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 12) };
            var pile = new StackPanel();
            pile.Children.Add(onglets);
            pile.Children.Add(texte);
            Action<string> montrer = null;
            montrer = cle =>
            {
                onglets.Children.Clear();
                foreach (var kv in DocumentsLegaux.Liste)
                {
                    string k = kv.Key;
                    var b = new BoutonNoyau(Langue.T(kv.Value), k == cle, Math.Max(130, kv.Value.Length * 7.6 + 34), 30) { TaillePolice = 12.5 };
                    b.Clic += () => montrer(k);
                    onglets.Children.Add(b);
                }
                string t = DocumentsLegaux.Texte(cle);
                texte.Text = t == "" ? Langue.T("Texte introuvable.") : t;
            };
            montrer(premiere != null && DocumentsLegaux.Liste.Any(kv => kv.Key == premiere) ? premiere : DocumentsLegaux.Liste[0].Key);
            f.Ouvrir("Informations légales", pile, 860);
        }

        private static void APropos(FenetrePrincipale f)
        {
            string texte = "Nettoyage, optimisation, sécurité, disques et mémoire vive pour Windows 10 et 11.\n\nÉditeur : Damien\nPage officielle : https://github.com/" + MisesAJour.Depot +
                "\nJournaux : " + Chemins.Donnees + "\n\nEngagements :\n- Tes documents, photos et vidéos ne sont jamais supprimés.\n- Un point de restauration est créé avant les opérations importantes.\n- Chaque modification peut être annulée (Historique).\n- Velox ne tourne jamais en administrateur : Windows demande l'autorisation pour chaque action qui touche tout le PC.\n- Les mises à jour sont vérifiées (SHA256) avant installation.\n- Ni publicité, ni pistage, ni télémétrie.\n\nWindows et Microsoft Defender sont des marques de Microsoft Corporation. Velox est un logiciel indépendant, non affilié à Microsoft.";
            // programme installé : sa vraie version (le titre « aperçu » ne concerne que le fichier d'aperçu)
            f.Demander(Installation5.Apercu ? Langue.F("Velox 5 (aperçu) — moteur {0}", Appli.Version) : "Velox " + Appli.Version, texte, "Fermer", null, r => { });
        }

        private static void CreerRaccourci(FenetrePrincipale f)
        {
            try
            {
                string bureau = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                dynamic wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic lnk = wsh.CreateShortcut(Path.Combine(bureau, "Velox.lnk"));
                lnk.TargetPath = Chemins.Exe;
                lnk.WorkingDirectory = Chemins.Ici;
                lnk.Description = "Velox : nettoyage, optimisation et sécurité";
                string ico = Path.Combine(Chemins.Ici, "Velox.ico"); lnk.IconLocation = File.Exists(ico) ? ico + ",0" : Chemins.Exe + ",0";   // logo Velox (fichier à part : Windows garde l'ancienne image de l'exe en cache)
                lnk.Save();
                Task.Run(() => { try { Programmes.RafraichirIcones(); } catch { } });
                f.Demander("Raccourci créé", "Le raccourci « Velox » est sur le Bureau." + (Chemins.EstInstalle ? "" : "\n\nNe déplace pas le dossier de l'application, sinon le raccourci ne fonctionnera plus."), "Compris", null, r => { });
            }
            catch (Exception ex) { f.Demander("Impossible de créer le raccourci", ex.Message, "Compris", null, r => { }, true); }
        }
    }
}
