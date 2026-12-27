// Velox - Studio son, carte « Velox Studio » (27/12/2026) : la sortie à choisir dans le jeu, à la place de « Par défaut ».
// Elle montre le nom exact que le jeu affiche, l'état du branchement et le bouton qui manque (un seul clic : Pas boostés
// allumé si besoin, puis nom donné au câble). Une fois « Velox Studio » choisi dans le jeu, couper Pas boostés ne coupe
// pas le son : le moteur continue de le transmettre au casque sans le modifier (ReglagesMoteurSon.Relais).
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed partial class AudioJeu5
    {
        /// <summary>Où en est « Velox Studio » (la sortie proposée aux jeux).</summary>
        internal enum EtatStudio
        {
            /// <summary>Pas de câble : rien à proposer (le guide s'en occupe).</summary>
            SansCable,
            /// <summary>Le câble n'a pas encore ce nom : les jeux affichent « CABLE Input ».</summary>
            ANommer,
            /// <summary>Le câble porte le nom, mais rien ne transmet son son au casque : un jeu réglé dessus serait muet.</summary>
            Debranche,
            /// <summary>Nom en place, Pas boostés coupé : le son du jeu arrive au casque sans traitement.</summary>
            SonNormal,
            /// <summary>Nom en place, Pas boostés allumé.</summary>
            Branche,
        }

        internal static EtatStudio LireStudio(ReleveAudioJeu v)
        {
            if (v == null || v.Cables.Count == 0) return EtatStudio.SansCable;
            var m = v.Moteur ?? new ReglagesMoteurSon();
            var s = v.Windows.FirstOrDefault(w => w.Id == v.Cables[0].Sortie);
            if (s == null || !PorteNomStudio(s.Nom)) return EtatStudio.ANommer;
            return m.Actif ? EtatStudio.Branche : m.Relais ? EtatStudio.SonNormal : EtatStudio.Debranche;
        }

        private Grid grilleStudio;
        private Control menuStudio;

        private Control CarteStudio(ReleveAudioJeu v, EtatStudio etat)
        {
            var jeu = AudioJeu.JeuVise(v.Jeu, r);
            var sortie = v.Windows.FirstOrDefault(w => w.Id == v.Cables[0].Sortie);
            bool nomme = etat != EtatStudio.ANommer, bon = etat == EtatStudio.Branche || etat == EtatStudio.SonNormal;
            var degrade = Studio.Degrade(0, Studio.Violet, Studio.Magenta);

            // à gauche : le nom en grand, ce qu'il fait, et ce qu'il reste à faire
            var titre = new TextBlock { FontFamily = Studio.Titre, FontSize = 30, FontWeight = FontWeight.Bold, LetterSpacing = 1, Inlines = new InlineCollection { new Run("VELOX ") { Foreground = Studio.P(Studio.Texte) }, new Run("STUDIO") { Foreground = degrade } } };
            AutomationProperties.SetName(titre, NomStudio.Nom);
            // nom donné par une version d'avant à la deuxième sortie du câble (« CABLE In 16 Ch »), sans « Configurer » dans Windows
            bool mauvaise = etat == EtatStudio.ANommer && v.Windows.Any(w => w.Id != v.Cables[0].Sortie && PorteNomStudio(w.Nom) && MoteurSon.EstCable(w.Nom));
            string texte = mauvaise ? Langue.T("Velox Studio est sur la sortie du câble qui n'accepte pas le 7.1. Un clic le met sur la bonne ; choisis-le ensuite de nouveau dans ton jeu.")
                : etat == EtatStudio.ANommer ? Langue.F("Mets Velox Studio dans {0} : un clic ici, puis choisis ce nom dans le menu audio du jeu.", jeu.Nom)
                : etat == EtatStudio.Debranche ? Langue.T("Velox Studio est débranché : un jeu réglé dessus n'a pas de son. Rebranche-le.")
                : etat == EtatStudio.SonNormal ? Langue.T("Pas boostés est coupé : ton jeu garde son son normal. Rien à changer dans le jeu.")
                : Langue.F("Choisis Velox Studio dans le menu audio de {0}. S'il n'apparaît pas, relance le jeu.", jeu.Nom);
            var gauche = new StackPanel
            {
                Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children =
                {
                    Etiquette("La sortie audio de ton jeu"), titre,
                    Studio.T(texte, 13.5, etat == EtatStudio.Debranche ? Studio.Ambre : Studio.Texte),
                },
            };
            if (bon)
            {
                var pastille = Pastille(Langue.T(etat == EtatStudio.Branche ? "Branché sur Pas boostés" : "Branché, son normal"), etat == EtatStudio.Branche ? Studio.Vert : Studio.Cyan, true);
                pastille.Margin = new Thickness(0, 2, 0, 0);
                gauche.Children.Add(new WrapPanel { Children = { pastille } });
            }
            else
            {
                bool occupe = pasOccupe || nomOccupe;
                var b = BoutonE(Langue.T(occupe ? "Un instant…" : etat == EtatStudio.Debranche ? "Rebrancher Velox Studio" : "Mettre Velox Studio dans mes jeux"), BrancherStudio,
                    Langue.T("Allume Pas boostés si besoin, puis donne ce nom au câble. Windows demande l'autorisation une fois. Annulable dans l'Historique."));
                b.IsEnabled = !occupe;
                gauche.Children.Add(new WrapPanel { Children = { b } });
            }

            // à droite : ce que le joueur doit voir dans le menu de son jeu
            Func<string, bool, Control> choix = (nom, choisi) =>
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                g.Children.Add(new TextBlock { Text = nom, FontFamily = Studio.Titre, FontSize = 14, FontWeight = choisi ? FontWeight.Bold : FontWeight.Normal, Foreground = Studio.P(choisi ? Colors.White : Studio.Faible), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                if (choisi)
                {
                    var coche = new Icone5 { Cle = "Coche", Couleur = Colors.White, Epaisseur = 2.4, Width = 16, Height = 16, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(coche, 1); g.Children.Add(coche);
                }
                return new Border { Child = g, Padding = new Thickness(13, 9), CornerRadius = new CornerRadius(10), Background = choisi ? degrade : Brushes.Transparent };
            };
            string nomVu = nomme && sortie != null ? sortie.Nom : "Velox Studio (VB-Audio Virtual Cable)";
            menuStudio = new Border
            {
                Padding = new Thickness(14, 12), CornerRadius = new CornerRadius(14), Background = Studio.P(Studio.Fond1, 230), BorderBrush = Studio.P(Studio.Bord), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Spacing = 6, Children = { Etiquette("Dans le menu de ton jeu"), choix(Langue.T("Par défaut"), false), choix(nomVu, true) } },
            };
            ToolTip.SetTip(menuStudio, Langue.T("Exemple : la forme du menu change selon le jeu. Le nom entre parenthèses est celui du pilote VB-Cable. Laisse le chat vocal sur ton casque."));
            grilleStudio = new Grid { ColumnDefinitions = new ColumnDefinitions("1.2*,20,1*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
            grilleStudio.Children.Add(gauche); grilleStudio.Children.Add(menuStudio);
            var carte = CarteE(grilleStudio, 18, new Thickness(22, 18));
            carte.Background = Studio.Degrade(0, Habillage.Alpha(Studio.Violet, 46), Habillage.Alpha(Studio.Panneau, 235));
            carte.BorderBrush = Studio.P(etat == EtatStudio.Debranche ? Studio.Ambre : Studio.Violet, 170);
            AutomationProperties.SetName(carte, NomStudio.Nom);
            return carte;
        }

        /// <summary>En étroit, l'exemple de menu passe sous le texte.</summary>
        private void AjusterStudio(double largeur)
        {
            if (grilleStudio == null || menuStudio == null) return;
            bool une = largeur < 700;
            grilleStudio.ColumnDefinitions = new ColumnDefinitions(une ? "*" : "1.2*,20,1*");
            Grid.SetColumn(menuStudio, une ? 0 : 2); Grid.SetRow(menuStudio, une ? 1 : 0);
            menuStudio.Margin = new Thickness(0, une ? 14 : 0, 0, 0);
        }

        /// <summary>Un seul clic : « Pas boostés » allumé s'il ne tourne pas, puis le câble nommé « Velox Studio ».</summary>
        private void BrancherStudio()
        {
            if (exemple || pasOccupe || nomOccupe) return;
            if (simulation) { F.Statut(Langue.T("Simulation : le nom de la sortie changerait, rien n'est modifié."), true); return; }
            var v = Releve ?? new ReleveAudioJeu();
            var m = v.Moteur ?? new ReglagesMoteurSon();
            bool allumer = !m.Tourne, jeux = m.JeuxSeulement; int force = m.Force;
            var sorties = v.Cables.Select(c => c.Sortie).ToList();
            var f = F;
            Action<bool> occuper = o => { pasOccupe = nomOccupe = o; signaturePas = null; signatureSimple = null; signatureNom = null; };
            occuper(true); MajPas(v); MajNom(v); MajSimple(v);
            Task.Run(() =>
            {
                if (allumer) { bool _; string e = AllumerOuCouperPas(true, force, jeux, sorties, out _); if (e != "") return e; }
                var cables = MoteurSon.Cables(); string source = MoteurSon.Lire().Source;
                var cable = cables.FirstOrDefault(c => c.Entree == source) ?? cables.FirstOrDefault();
                return cable == null ? "VB-Cable n'est pas installé : installe-le (gratuit), redémarre, puis réessaie." : NomStudio.Appliquer(cable.Sortie);
            }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                occuper(false);
                string err = t.IsFaulted ? (t.Exception.InnerException ?? t.Exception).Message : t.Result;
                if (err != "") f.Statut(Langue.T(err), true);
                else
                {
                    Confirmer(f, NomStudio.Nom, Langue.T("choisis-le dans ton jeu"), true);
                    f.Statut(Langue.T("Velox Studio est prêt : choisis-le comme sortie audio dans ton jeu. Si le jeu était ouvert, relance-le."));
                }
                Relever();
            }));
        }
    }
}
