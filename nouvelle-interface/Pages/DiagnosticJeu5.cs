// Velox - diagnostic complet du PC pour jouer, noté sur 100 (gratuit) : système, réseau, son, carte graphique, avec un
// bouton pour chaque point à corriger. Le calcul est dans src/Noyau/DiagnosticJeu.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed class DiagnosticJeu5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private FenetreInterieure fenetre;
        private readonly StackPanel zone = new StackPanel { Spacing = 12 };
        private readonly BoutonNoyau bLancer;
        private bool enCours;
        /// <summary>(captures) diagnostic d'exemple : rien n'est lu.</summary>
        public static DonneesDiagJeu Exemple;

        public static void Ouvrir(FenetrePrincipale f)
        {
            var d = new DiagnosticJeu5(f);
            d.fenetre = f.Ouvrir("Diagnostic jeu sur 100", d, 820);
            d.Lancer();
        }

        private DiagnosticJeu5(FenetrePrincipale f)
        {
            F = f; Spacing = 14;
            Children.Add(Premium5.Intro("Velox vérifie tout ce qui compte pour jouer : Windows, disque, sécurité, pilote graphique, mémoire vive, réseau, son et chaleur de la carte graphique. Chaque point à corriger a son bouton. Rien n'est modifié pendant le diagnostic (environ 15 secondes)."));
            bLancer = new BoutonNoyau("Refaire le diagnostic", false, 0, 36) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left };
            bLancer.Clic += Lancer;
            Children.Add(zone);
            Children.Add(bLancer);
        }

        private void Lancer()
        {
            if (enCours) return;
            enCours = true; bLancer.IsEnabled = false;
            zone.Children.Clear();
            zone.Children.Add(Premium5.Titre("Diagnostic en cours…"));
            string region = ""; try { region = Parametres.Lire().OverlayRegionPing; } catch { }
            var ex = Exemple;
            Task.Run(() => ex ?? (OperatingSystem.IsWindows() ? DiagnosticJeu.Collecter(region) : new DonneesDiagJeu())).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                enCours = false; bLancer.IsEnabled = true;
                Montrer(t.IsFaulted ? new DonneesDiagJeu() : t.Result);
            }));
        }

        private void Montrer(DonneesDiagJeu d)
        {
            var P = Habillage.P;
            zone.Children.Clear();
            var groupes = DiagnosticJeu.Groupes(d);
            int score = DiagnosticJeu.Score(groupes);
            Color cs = score >= 85 ? P.Vert : score >= 60 ? P.Accent : P.Orange;
            // note globale et une note par groupe
            var haut = new WrapPanel { Orientation = Orientation.Horizontal };
            var gros = new StackPanel { Margin = new Thickness(0, 0, 28, 8) };
            gros.Children.Add(new TextBlock { Text = score + "/100", FontFamily = Habillage.Affichage, FontSize = 46, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(cs) });
            gros.Children.Add(new TextBlock { Text = Langue.T(score >= 85 ? "PC prêt pour jouer" : score >= 60 ? "Quelques points à corriger" : "Ton PC freine tes parties"), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret) });
            haut.Children.Add(gros);
            foreach (var g in groupes)
            {
                Color c = g.Score >= 85 ? P.Vert : g.Score >= 60 ? P.Accent : P.Orange;
                var s = new StackPanel { Margin = new Thickness(0, 6, 22, 8), VerticalAlignment = VerticalAlignment.Center };
                s.Children.Add(new TextBlock { Text = g.Score.ToString(), FontFamily = Habillage.Console, FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(c) });
                s.Children.Add(new TextBlock { Text = Langue.T(g.Nom).ToUpper(Langue.Culture), FontFamily = Habillage.Console, FontSize = 10.5, LetterSpacing = 1.2, Foreground = Habillage.Pinceau(P.Discret) });
                haut.Children.Add(s);
            }
            zone.Children.Add(Premium5.Carte(haut, Habillage.Alpha(cs, 120)));
            // points, les problèmes d'abord
            var ordre = new Dictionary<string, int> { { "probleme", 0 }, { "attention", 1 }, { "ok", 2 } };
            foreach (var g in groupes)
            {
                zone.Children.Add(Premium5.Titre(g.Nom));
                var pile = new StackPanel { Spacing = 6 };
                foreach (var p in g.Points.OrderBy(x => ordre.ContainsKey(x.Etat) ? ordre[x.Etat] : 3))
                {
                    var ligne = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
                    Color c = p.Etat == "probleme" ? P.Orange : p.Etat == "attention" ? P.Accent : P.Vert;
                    ligne.Children.Add(new TextBlock { Text = p.Etat == "ok" ? "✔" : p.Etat == "probleme" ? "✖" : "!", FontFamily = Habillage.Console, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(c), Width = 22, VerticalAlignment = VerticalAlignment.Center });
                    var t = new TextBlock { Text = Langue.T(p.Texte), FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(p.Etat == "ok" ? P.Discret : P.Texte), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(t, 1); ligne.Children.Add(t);
                    if (p.Bouton != null && p.Cible != null && p.Etat != "ok")
                    {
                        var pp = p;
                        var b = new BoutonNoyau(Langue.T(p.Bouton), p.Etat == "probleme", 0, 32) { TaillePolice = 12.5, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                        b.Clic += () => Premium5.Agir(F, fenetre, pp.Cible, Langue.T(pp.Bouton));
                        Grid.SetColumn(b, 2); ligne.Children.Add(b);
                    }
                    pile.Children.Add(ligne);
                }
                zone.Children.Add(Premium5.Carte(pile));
            }
            if (Exemple == null) { int sc = score; Task.Run(() => { try { FichierSur.AjouterLigne(Chemins.Fichier("scores-jeu.csv"), DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ";" + sc); } catch { } }); }
        }
    }
}
