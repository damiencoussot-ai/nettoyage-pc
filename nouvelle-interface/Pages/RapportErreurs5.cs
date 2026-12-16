// Velox 5.32 - fenêtre du rapport d'erreurs anonyme : montre le texte EXACT qui serait envoyé,
// avec « Envoyer » et « Ne pas envoyer ». Rien ne part sans ce clic.
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class RapportErreurs5
    {
        /// <summary>Texte d'exemple (captures d'écran).</summary>
        public static string Exemple;

        public static void Montrer(FenetrePrincipale f)
        {
            var P = Habillage.P;
            string texte = Exemple ?? RapportErreurs.Construire();
            var s = new StackPanel { Spacing = 12 };
            if (texte == "")
            {
                s.Children.Add(new TextBlock { Text = Langue.T("Aucune erreur depuis le dernier rapport : il n'y a rien à envoyer. ✔"), FontFamily = Habillage.Corps, FontSize = 14, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
                f.Ouvrir("Rapport d'erreurs", s, 640);
                return;
            }
            s.Children.Add(new TextBlock
            {
                Text = Langue.T("Voici exactement ce qui sera envoyé à l'éditeur de Velox pour corriger ces erreurs. Ton nom, le nom du PC, tes chemins personnels, adresses e-mail et IP et ta clé Premium en sont retirés. Aucun fichier, aucun identifiant de PC n'est joint."),
                FontFamily = Habillage.Corps, FontSize = 13.5, LineHeight = 20, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap,
            });
            var contenu = new SelectableTextBlock { Text = texte, FontFamily = Habillage.Console, FontSize = 12, LineHeight = 18, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap };
            s.Children.Add(new Border
            {
                Child = new ScrollViewer { Content = contenu, MaxHeight = 320, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
                Padding = new Thickness(14, 12), CornerRadius = Habillage.Rayon(2), Background = Habillage.Pinceau(P.Fond), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1),
            });
            var etat = new TextBlock { FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), TextWrapping = TextWrapping.Wrap, IsVisible = false };
            var boutons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            var envoyer = new BoutonNoyau("Envoyer ce rapport", true, 210, 40) { TaillePolice = 14 };
            var non = new BoutonNoyau("Ne pas envoyer", false, 170, 40) { TaillePolice = 14 };
            boutons.Children.Add(envoyer); boutons.Children.Add(non);
            s.Children.Add(boutons); s.Children.Add(etat);
            FenetreInterieure fen = null;
            non.Clic += () => { if (Exemple == null) RapportErreurs.Ignorer(); if (fen != null) fen.Fermer(); };
            envoyer.Clic += () =>
            {
                if (Exemple != null) return;
                envoyer.IsEnabled = non.IsEnabled = false;
                etat.IsVisible = true; etat.Text = Langue.T("Envoi…");
                Task.Run(() => RapportErreurs.Envoyer(texte)).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    string err = t.IsFaulted ? "Envoi impossible : vérifie la connexion Internet." : t.Result;
                    if (err == "")
                    {
                        if (fen != null) fen.Fermer();
                        f.Statut(Langue.T("Rapport envoyé. Merci, il aide à corriger Velox."));
                        return;
                    }
                    etat.Text = Langue.T(err); etat.Foreground = Habillage.Pinceau(P.Orange);
                    envoyer.IsEnabled = non.IsEnabled = true;
                }));
            };
            fen = f.Ouvrir("Rapport d'erreurs", s, 760);
        }

        /// <summary>À l'ouverture de Velox : si l'option est cochée et qu'il y a de nouvelles erreurs (au plus une fois par jour).</summary>
        public static bool SiBesoin(FenetrePrincipale f)
        {
            if (!RapportErreurs.AProposer()) return false;
            int n = RapportErreurs.Lignes().Count;
            f.Demander(Langue.T("Velox a rencontré des erreurs"),
                Langue.F("{0} erreur(s) depuis le dernier rapport. Veux-tu voir le rapport anonyme avant de décider de l'envoyer ?", n),
                "Voir le rapport", "Plus tard", oui => { if (oui) Montrer(f); });
            return true;
        }
    }
}
