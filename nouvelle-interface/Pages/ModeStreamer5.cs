// Velox - mode streamer (Premium) : Pas boostés pour le joueur, le son du jeu normal pour le stream, et l'overlay Velox
// caché à la capture si le joueur le veut. La vérification d'OBS est dans src/Noyau/ModeStreamer.cs (lecture seule).
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed class ModeStreamer5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private FenetreInterieure fenetre;
        private readonly StackPanel zone = new StackPanel { Spacing = 6 };
        private readonly BoutonNoyau bVerifier;
        private bool enCours;
        /// <summary>(captures) vérification d'exemple : rien n'est lu.</summary>
        public static DonneesStreamer Exemple;

        public static void Ouvrir(FenetrePrincipale f)
        {
            var m = new ModeStreamer5(f);
            m.fenetre = f.Ouvrir("Mode streamer", m, 780);
            m.Verifier();
        }

        private ModeStreamer5(FenetrePrincipale f)
        {
            F = f; Spacing = 14;
            var P = Habillage.P;
            Children.Add(Premium5.Intro("Toi, tu entends les pas remontés par Pas boostés. Tes viewers, eux, entendent le son du jeu normal, sans le traitement. Ton jeu joue dans le câble virtuel et Velox envoie le son traité à ton casque : il suffit que ton logiciel de stream capte le câble (ou « Par défaut »), jamais ton casque."));
            // schéma du chemin du son
            var schema = new WrapPanel { Orientation = Orientation.Horizontal };
            Action<string, Color> Etape = (t, c) => schema.Children.Add(new Border { Padding = new Thickness(12, 7), Margin = new Thickness(0, 0, 8, 6), CornerRadius = new CornerRadius(6), Background = Habillage.Pinceau(Habillage.Alpha(c, 40)), BorderBrush = Habillage.Pinceau(Habillage.Alpha(c, 140)), BorderThickness = new Thickness(1), Child = new TextBlock { Text = Langue.T(t), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Texte) } });
            Action<string> Fleche = t => schema.Children.Add(new TextBlock { Text = t, FontFamily = Habillage.Console, FontSize = 15, Foreground = Habillage.Pinceau(P.Discret), Margin = new Thickness(0, 6, 8, 6) });
            Etape("Jeu", P.Accent); Fleche("→"); Etape("Câble virtuel", P.Accent); Fleche("→"); Etape("Stream : son normal", P.Vert);
            Fleche("|"); Etape("Velox → ton casque : Pas boostés", P.Orange);
            Children.Add(Premium5.Carte(schema));
            Children.Add(Premium5.Titre("Ton stream"));
            Children.Add(Premium5.Carte(zone));
            bVerifier = new BoutonNoyau("Revérifier", false, 0, 36) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left };
            bVerifier.Clic += Verifier;
            Children.Add(bVerifier);
            Children.Add(Premium5.Titre("Overlay"));
            bool cacher = false; try { cacher = Parametres.Lire().OverlayCacheStream; } catch { }
            Children.Add(OutilsPremium2.Case("Cacher l'overlay Velox au stream (tu le vois, tes viewers non)", cacher, v =>
            {
                F.EnregistrerReglage(r => r.OverlayCacheStream = v);
                if (OperatingSystem.IsWindows() && !Overlay5.CacherAuStream(v)) F.Statut(Langue.T("Windows 10 version 2004 ou plus récent est nécessaire pour cacher l'overlay à la capture."), true);
            }));
            Children.Add(Premium5.Intro("Avec « Capture de jeu » dans OBS, l'overlay n'apparaît déjà pas sur le stream. Cette case sert pour « Capture d'écran » et « Capture de fenêtre », et pour le partage d'écran de Discord."));
        }

        private void Verifier()
        {
            if (enCours) return;
            enCours = true; bVerifier.IsEnabled = false;
            zone.Children.Clear();
            zone.Children.Add(new TextBlock { Text = Langue.T("Vérification…"), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(Habillage.P.Discret) });
            var ex = Exemple;
            Task.Run(() => ex ?? (OperatingSystem.IsWindows() ? ModeStreamer.Collecter() : new DonneesStreamer())).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                enCours = false; bVerifier.IsEnabled = true;
                Montrer(t.IsFaulted ? new DonneesStreamer() : t.Result);
            }));
        }

        private void Montrer(DonneesStreamer d)
        {
            var P = Habillage.P;
            zone.Children.Clear();
            foreach (var p in ModeStreamer.Analyser(d).OrderBy(x => x.Etat == "probleme" ? 0 : x.Etat == "attention" ? 1 : 2))
            {
                var ligne = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
                Color c = p.Etat == "probleme" ? P.Orange : p.Etat == "attention" ? P.Accent : P.Vert;
                ligne.Children.Add(new TextBlock { Text = p.Etat == "ok" ? "✔" : p.Etat == "probleme" ? "✖" : "!", FontFamily = Habillage.Console, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(c), Width = 22, VerticalAlignment = VerticalAlignment.Center });
                var t = new TextBlock { Text = Langue.T(p.Texte), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(p.Etat == "ok" ? P.Discret : P.Texte), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(t, 1); ligne.Children.Add(t);
                if (p.Bouton != null && p.Cible != null)
                {
                    var pp = p;
                    var b = new BoutonNoyau(Langue.T(p.Bouton), true, 0, 32) { TaillePolice = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    b.Clic += () => Premium5.Agir(F, fenetre, pp.Cible, Langue.T(pp.Bouton));
                    Grid.SetColumn(b, 2); ligne.Children.Add(b);
                }
                zone.Children.Add(ligne);
            }
        }
    }
}
