// Velox Sync : partager son réglage de « Pas boostés » par un code VLX-…, en appliquer un, et le classement des
// réglages les plus importés pour chaque jeu (service de l'éditeur, voir src/Noyau/VeloxSync.cs). Regarder et publier :
// pour tous ; appliquer un réglage : Premium (c'est un réglage de Pas boostés).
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
    internal sealed class VeloxSync5 : StackPanel
    {
        private readonly FenetrePrincipale F;
        private string jeu;
        private readonly StackPanel zoneClassement = new StackPanel { Spacing = 6 };
        private readonly WrapPanel zoneJeux = new WrapPanel { Orientation = Orientation.Horizontal };
        private TextBlock tCode;
        /// <summary>(captures) classement d'exemple : rien n'est demandé au service.</summary>
        public static List<PresetPartage> Exemple;

        public static FenetreInterieure Ouvrir(FenetrePrincipale f, string jeuEnCours = null)
        {
            return f.Ouvrir("Velox Sync : réglages partagés", new VeloxSync5(f, jeuEnCours), 760);
        }

        private VeloxSync5(FenetrePrincipale f, string jeuEnCours)
        {
            F = f; Spacing = 14;
            jeu = AudioJeu.Jeux.Any(j => j.Cle == jeuEnCours) ? jeuEnCours : "cod";
            Construire();
        }

        private static TextBlock Texte(string t, double taille, Color c, bool gras = false)
        {
            return new TextBlock { Text = t, FontFamily = gras ? Habillage.Affichage : Habillage.Corps, FontSize = taille, FontWeight = gras ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(c), TextWrapping = TextWrapping.Wrap };
        }

        private static TextBox Saisie(string filigrane, double largeur)
        {
            var P = Habillage.P;
            return new TextBox { Watermark = Langue.T(filigrane), Width = largeur, FontFamily = Habillage.Console, FontSize = 13, Padding = new Thickness(10, 7), Margin = new Thickness(0, 0, 10, 6), Background = Habillage.Pinceau(P.Carte), Foreground = Habillage.Pinceau(P.Texte), BorderBrush = Habillage.Pinceau(P.Bordure) };
        }

        private static BoutonNoyau Bouton(string t, bool principal) { return new BoutonNoyau(t, principal, 0, 36) { TaillePolice = 13, Margin = new Thickness(0, 0, 10, 6) }; }

        /// <summary>« Ultra · Net · arme réduite · mes pas plus discrets »</summary>
        internal static string Decrire(ReglagePartage r)
        {
            var niveau = MoteurSon.Niveaux.OrderBy(n => Math.Abs(n.Item2 - r.Force)).First();
            string force = niveau.Item2 == r.Force ? Langue.T(niveau.Item1) : Langue.F("force {0}", r.Force);
            string[] armes = { "arme normale", "arme réduite", "arme très réduite" };
            return force + " · " + Langue.T(r.Style == CompresseurPas.StyleNet ? "Net" : "Puissant") + " · " + Langue.T(armes[Math.Max(0, Math.Min(2, r.Arme))]) + (r.MesPas ? " · " + Langue.T("mes pas plus discrets") : "");
        }

        private void Construire()
        {
            var P = Habillage.P;
            Children.Clear();
            Children.Add(Texte(Langue.T("Partage ton réglage de Pas boostés avec un code à coller sur Discord, ou prends celui d'un autre joueur. Le classement montre les réglages les plus importés pour chaque jeu."), 13.5, P.Discret));

            // jeu
            zoneJeux.Children.Clear();
            foreach (var j in AudioJeu.Jeux)
            {
                var jj = j;
                var b = new BoutonNoyau(j.Nom, j.Cle == jeu, 0, 30) { TaillePolice = 12, Margin = new Thickness(0, 0, 6, 6) };
                b.Clic += () => { jeu = jj.Cle; Construire(); };
                zoneJeux.Children.Add(b);
            }
            Children.Add(zoneJeux);

            // ton code
            var m = MoteurSon.Lire();
            var mien = VeloxSync.Depuis(m, jeu);
            string code = VeloxSync.Coder(mien);
            var carte = new StackPanel { Spacing = 6 };
            carte.Children.Add(Texte(Langue.F("Ton réglage pour {0}", AudioJeu.Jeux.First(j => j.Cle == jeu).Nom), 15, P.Texte, true));
            tCode = new TextBlock { Text = code, FontFamily = Habillage.Console, FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(P.Accent) };
            carte.Children.Add(tCode);
            carte.Children.Add(Texte(Decrire(mien), 12.5, P.Discret));
            var ligne = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var copier = Bouton("Copier le code", true);
            copier.Clic += async () => { try { if (F.Clipboard != null) await F.Clipboard.SetTextAsync(code); F.Statut(Langue.T("Code copié : colle-le sur Discord avec Ctrl+V.")); } catch { } };
            ligne.Children.Add(copier);
            var nom = Saisie("Nom (ex. Réglage de Damien)", 230);
            ligne.Children.Add(nom);
            var publier = Bouton("Publier dans le classement", false);
            publier.Clic += () => Publier(code, nom.Text);
            ligne.Children.Add(publier);
            carte.Children.Add(ligne);
            Children.Add(Cadre(carte));

            // coller un code
            var coller = new StackPanel { Spacing = 6 };
            coller.Children.Add(Texte(Langue.T("Appliquer le code d'un autre joueur"), 15, P.Texte, true));
            var l2 = new WrapPanel { Orientation = Orientation.Horizontal };
            var saisie = Saisie("VLX-XXXX-XXXX-XXXX", 230);
            l2.Children.Add(saisie);
            var appliquer = Bouton("Appliquer", true);
            appliquer.Clic += () => Appliquer(saisie.Text);
            l2.Children.Add(appliquer);
            coller.Children.Add(l2);
            Children.Add(Cadre(coller));

            // classement
            Children.Add(Texte(Langue.F("Les plus importés pour {0}", AudioJeu.Jeux.First(j => j.Cle == jeu).Nom), 16, P.Texte, true));
            Children.Add(zoneClassement);
            ChargerClassement();
        }

        private static Border Cadre(Control c)
        {
            var P = Habillage.P;
            return new Border { Child = c, Padding = new Thickness(18, 14), CornerRadius = Habillage.Rayon(3), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) };
        }

        private void ChargerClassement()
        {
            var P = Habillage.P;
            zoneClassement.Children.Clear();
            zoneClassement.Children.Add(Texte(Langue.T("Chargement du classement…"), 12.5, P.Discret));
            string j = jeu;
            if (Exemple != null) { Montrer(Exemple, null); return; }
            Task.Run(() => VeloxSync.Classement(j)).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (j != jeu) return;
                Montrer(t.IsFaulted ? null : t.Result, t.IsFaulted ? (t.Exception.InnerException ?? t.Exception).Message : null);
            }));
        }

        private void Montrer(List<PresetPartage> l, string erreur)
        {
            var P = Habillage.P;
            zoneClassement.Children.Clear();
            if (erreur != null) { zoneClassement.Children.Add(Texte(Langue.T("Le classement ne répond pas pour le moment : réessaie plus tard. Les codes marchent quand même."), 12.5, P.Orange)); return; }
            if (l == null || l.Count == 0) { zoneClassement.Children.Add(Texte(Langue.T("Aucun réglage publié pour ce jeu : publie le tien, il sera le premier."), 12.5, P.Discret)); return; }
            int rang = 0;
            foreach (var p in l)
            {
                rang++;
                var pp = p;
                var r = VeloxSync.Decoder(p.Code);
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("40,*,Auto,Auto") };
                var tr = Texte("#" + rang, 15, rang <= 3 ? P.Accent : P.Discret, true); tr.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(tr);
                var s = new StackPanel { Spacing = 2 };
                s.Children.Add(Texte(p.Nom, 14, P.Texte, true));
                s.Children.Add(Texte(Decrire(r) + "   " + p.Code, 12, P.Discret));
                Grid.SetColumn(s, 1); g.Children.Add(s);
                var ti = Texte(Langue.F("{0} import(s)", p.Imports), 12.5, P.Discret); ti.VerticalAlignment = VerticalAlignment.Center; ti.Margin = new Thickness(10, 0, 12, 0);
                Grid.SetColumn(ti, 2); g.Children.Add(ti);
                var b = new BoutonNoyau("Appliquer", false, 0, 32) { TaillePolice = 12.5, VerticalAlignment = VerticalAlignment.Center };
                b.Clic += () => Appliquer(pp.Code);
                Grid.SetColumn(b, 3); g.Children.Add(b);
                zoneClassement.Children.Add(new Border { Child = g, Padding = new Thickness(14, 10), CornerRadius = Habillage.Rayon(2), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1) });
            }
        }

        private void Appliquer(string code)
        {
            var r = VeloxSync.Decoder(code);
            if (r == null) { F.Statut(Langue.T("Ce code n'est pas valable : vérifie qu'il est complet (VLX- puis 12 caractères)."), true); return; }
            if (!Licence.Premium) { Achat5.Ouvrir(F); return; }
            if (F.Simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            try
            {
                var m = MoteurSon.LirePourModifier();
                VeloxSync.Appliquer(m, r, jeu);
                MoteurSon.Ecrire(m);   // refusé en mode tournoi ; le moteur relit ses réglages dans les 100 ms
                string c = VeloxSync.Normaliser(code), j = jeu;
                Task.Run(() => VeloxSync.CompterImport(c, j));
                AudioJeu5.Confirmer(F, Langue.T("Réglage appliqué"), Decrire(r), true);
                F.Statut(Langue.F(m.ParJeuActif ? "Réglage appliqué pour {0} : {1}." : "Réglage appliqué : {1}.", AudioJeu.Jeux.First(x => x.Cle == jeu).Nom, Decrire(r)));
                Construire();
            }
            catch (Exception ex) { F.Statut(Langue.T(ex.Message), true); }
        }

        private void Publier(string code, string nom)
        {
            if (VeloxSync.NomPropre(nom) == "") { F.Statut(Langue.T("Donne un nom à ton réglage (3 à 32 lettres ou chiffres)."), true); return; }
            if (F.Simulation) { F.Statut(Langue.T("Simulation : rien n'est envoyé."), true); return; }
            string j = jeu;
            Task.Run(() => { try { return VeloxSync.Publier(code, j, nom); } catch (Exception ex) { return ex.Message; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                string err = t.Result;
                if (err != "") { F.Statut(Langue.T(err), true); return; }
                F.Statut(Langue.T("Réglage publié dans le classement : partage ton code sur Discord pour qu'il monte."));
                if (j == jeu) ChargerClassement();
            }));
        }
    }
}
