// Velox 5.39 - « Velox prévient » (Premium) : ce qui s'est dégradé d'une partie à l'autre (FPS, chaleur de la carte graphique),
// avec les chiffres d'avant et d'après, et le retour au pilote précédent en un clic. Rien ne change sans ce clic.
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
    internal sealed class Vigie5 : StackPanel
    {
        private sealed class Donnees
        {
            public List<ComparaisonVigie> Comparaisons = new List<ComparaisonVigie>();
            public List<Modif> Modifs = new List<Modif>();
            public CarteGraphique Carte;
            public bool Gardien, FpsDirect;
        }

        private readonly FenetrePrincipale F;
        private readonly TextBlock tResume;
        private readonly StackPanel corps = new StackPanel { Spacing = 12 };
        private bool enCours;
        private static bool retourEnCours;

        /// <summary>(captures) comparaisons d'exemple : rien n'est lu ni modifié. Liste vide : première ouverture.</summary>
        public static List<ComparaisonVigie> Exemple;

        public static void Ouvrir(FenetrePrincipale f) { f.Ouvrir("Velox prévient", new Vigie5(f), 960); }

        private Vigie5(FenetrePrincipale f)
        {
            F = f;
            Spacing = 12;
            Children.Add(Premium5.Intro("Velox compare tes parties jeu par jeu. Si un jeu perd des FPS ou si ta carte graphique chauffe plus qu'avant, il te le dit, chiffres à l'appui."));
            tResume = new TextBlock { Text = Langue.T("Comparaison de tes parties…"), FontFamily = Habillage.Affichage, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(Habillage.P.Accent), TextWrapping = TextWrapping.Wrap };
            Children.Add(tResume);
            Children.Add(corps);
            AttachedToVisualTree += (o, e) => Charger();
        }

        private void Charger()
        {
            if (enCours) return;
            if (Exemple != null) { Afficher(new Donnees { Comparaisons = Exemple, Carte = new CarteGraphique { Nom = "NVIDIA GeForce RTX 4070", PnpId = @"PCI\VEN_10DE&DEV_2786\4&1&0&0008", VersionPilote = "32.0.16.2147" }, Gardien = Exemple.Count > 0, FpsDirect = Exemple.Count > 0 }); return; }
            enCours = true;
            Task.Run(() =>
            {
                var d = new Donnees { FpsDirect = Fps.DirectActif };
                try { var ignorees = Vigie.Ignorees(); d.Comparaisons = Vigie.Analyser().Where(c => c.Etat != "pire" || !ignorees.Contains(c.Cle)).ToList(); } catch (Exception ex) { JournalDemarrage.Erreur("Velox prévient", ex); }
                try { d.Modifs = Historique.Lire(); } catch { }
                d.Carte = PiloteGraphique.Principale();
                try { var r = ReglagesGardien.Lire(); d.Gardien = r.Actif && r.Vigie; } catch { }
                return d;
            }).ContinueWith(t => Dispatcher.UIThread.Post(() => { enCours = false; if (!t.IsFaulted) Afficher(t.Result); }));
        }

        private static TextBlock Texte(string t, Color c, double taille = 13) { return new TextBlock { Text = t, FontFamily = Habillage.Corps, FontSize = taille, Foreground = Habillage.Pinceau(c), TextWrapping = TextWrapping.Wrap }; }

        private void Afficher(Donnees d)
        {
            var P = Habillage.P;
            corps.Children.Clear();
            var pires = d.Comparaisons.Where(c => c.Etat == "pire").ToList();
            var jugees = d.Comparaisons.Where(c => c.Etat != "attente").ToList();
            tResume.Text = pires.Count > 0 ? Langue.F(pires.Count == 1 ? "1 chose va moins bien qu'avant" : "{0} choses vont moins bien qu'avant", pires.Count)
                : jugees.Count > 0 ? "✔  " + Langue.T("Rien ne s'est dégradé dans tes parties") : Langue.T("Velox apprend à connaître tes parties");
            tResume.Foreground = Habillage.Pinceau(pires.Count > 0 ? P.Orange : jugees.Count > 0 ? P.Vert : P.Accent);

            foreach (var c in pires) corps.Children.Add(Alerte(c, d));

            var autres = d.Comparaisons.Where(c => c.Etat != "pire").ToList();
            if (autres.Count > 0)
            {
                var t = Premium5.Titre(pires.Count > 0 ? "Le reste de tes parties" : "Tes parties comparées"); t.Margin = new Thickness(0, 6, 0, 0);
                corps.Children.Add(t);
                var l = new StackPanel { Spacing = 10 };
                foreach (var c in autres) l.Children.Add(Ligne(c));
                corps.Children.Add(Premium5.Carte(l));
            }
            else if (pires.Count == 0)
                corps.Children.Add(Texte(Langue.F("Il faut au moins {0} parties avant et {0} après pour comparer un jeu. Joue comme d'habitude, Velox s'occupe du reste.", Vigie.PartiesMin), P.Texte, 13.5));

            if (!d.Gardien) corps.Children.Add(AActiver("Chaleur : le gardien est arrêté", "C'est lui qui relève la température de ta carte graphique pendant tes parties, une fois par minute, et qui te prévient.", "Ouvrir le gardien", () => Gardien5.OuvrirPuis(F, Charger)));
            if (!d.FpsDirect) corps.Children.Add(AActiver("FPS : le compteur est arrêté", "Velox compare les FPS des parties jouées avec les FPS en direct allumés. Windows demande ton autorisation à chaque démarrage de Velox.", "Allumer les FPS en direct", () => Overlay5.BasculerFps(F, ok => { if (ok) Charger(); })));
        }

        private Control AActiver(string titre, string texte, string bouton, Action clic)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var s = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 16, 0) };
            s.Children.Add(new TextBlock { Text = Langue.T(titre), FontFamily = Habillage.Affichage, FontSize = 14.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(Habillage.P.Texte), TextWrapping = TextWrapping.Wrap });
            s.Children.Add(Texte(Langue.T(texte), Habillage.P.Discret));
            g.Children.Add(s);
            var b = new BoutonNoyau(bouton, false, 0, 34) { TaillePolice = 13, VerticalAlignment = VerticalAlignment.Center };
            b.Clic += () => { if (Exemple == null) clic(); };
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return Premium5.Carte(g);
        }

        private static Control Ligne(ComparaisonVigie c)
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*,Auto") };
            Color couleur = c.Etat == "mieux" ? P.Vert : c.Etat == "pareil" ? P.Texte : P.Discret;
            g.Children.Add(new TextBlock { Text = c.Etat == "attente" ? "…" : "✔", FontSize = 13, Foreground = Habillage.Pinceau(c.Etat == "attente" ? P.Discret : P.Vert) });
            string quoi = Vigie.NomJeu(c.Jeu) + "  ·  " + Langue.T(c.Mesure == "fps" ? "FPS" : "chaleur") + "  ·  "
                + (c.Repere == "pilote" ? Langue.F("avant / après le pilote {0}", PiloteGraphique.Affichee(c.Carte, c.PiloteApres)) : Langue.T("cette semaine / les semaines d'avant"));
            var t = Texte(quoi, P.Texte); t.Margin = new Thickness(0, 0, 14, 0); Grid.SetColumn(t, 1); g.Children.Add(t);
            string valeur = c.Etat == "attente" ? Langue.F("{0} / {2} avant, {1} / {2} après", Math.Min(c.NbAvant, Vigie.PartiesMin), Math.Min(c.NbApres, Vigie.PartiesMin), Vigie.PartiesMin)
                : Vigie.Valeur(c.Mesure, c.Avant) + "  →  " + Vigie.Valeur(c.Mesure, c.Apres);
            var v = Texte(valeur, couleur); v.FontWeight = FontWeight.SemiBold; Grid.SetColumn(v, 2); g.Children.Add(v);
            return g;
        }

        private static Control Chiffre(string nom, string valeur, Color c)
        {
            var s = new StackPanel { Spacing = 1 };
            s.Children.Add(Texte(Langue.T(nom), Habillage.P.Discret, 12));
            s.Children.Add(new TextBlock { Text = valeur, FontFamily = Habillage.Affichage, FontSize = 28, FontWeight = FontWeight.Bold, Foreground = Habillage.Pinceau(c) });
            return s;
        }

        private Control Alerte(ComparaisonVigie c, Donnees d)
        {
            var P = Habillage.P;
            var s = new StackPanel { Spacing = 10 };
            s.Children.Add(new TextBlock { Text = Vigie.Titre(c), FontFamily = Habillage.Affichage, FontSize = 16.5, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), TextWrapping = TextWrapping.Wrap });
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*") };
            var av = Chiffre("avant", Vigie.Valeur(c.Mesure, c.Avant), P.Texte); g.Children.Add(av);
            var fleche = new TextBlock { Text = "→", FontSize = 22, Foreground = Habillage.Pinceau(P.Discret), Margin = new Thickness(16, 18, 16, 0) }; Grid.SetColumn(fleche, 1); g.Children.Add(fleche);
            var ap = Chiffre("maintenant", Vigie.Valeur(c.Mesure, c.Apres), P.Orange); Grid.SetColumn(ap, 2); g.Children.Add(ap);
            var courbe = new CourbeTemps5
            {
                Titre = c.Mesure == "fps" ? "FPS moyens, partie par partie" : "température, partie par partie", Points = c.Points, DepuisZero = false, Format = v => v.ToString("0", Appli.Fr) + (c.Mesure == "fps" ? "" : " °C"),
                Reperes = new List<Tuple<DateTime, bool>> { Tuple.Create(c.FinAvant.AddTicks((c.DebutApres - c.FinAvant).Ticks / 2), true) }, Height = 150, Margin = new Thickness(24, 0, 0, 0),
            };
            Grid.SetColumn(courbe, 3); g.Children.Add(courbe);
            s.Children.Add(g);
            s.Children.Add(Texte(Vigie.Preuve(c), P.Discret));
            if (c.WindowsAussi != "") s.Children.Add(Texte(Langue.F("Windows a aussi été mis à jour entre les deux : {0}. L'écart peut venir de lui.", c.WindowsAussi), P.Orange));
            s.Children.Add(Texte(Vigie.Conseil(c), P.Texte));

            var boutons = new WrapPanel { Orientation = Orientation.Horizontal };
            Action<BoutonNoyau, Action> ajouter = (b, clic) => { b.TaillePolice = 13; b.Margin = new Thickness(0, 0, 10, 6); b.Clic += clic; boutons.Children.Add(b); };
            if (c.Repere == "pilote" && PiloteGraphique.Commande(d.Carte) != null && d.Carte.VersionPilote == c.PiloteApres)
                ajouter(new BoutonNoyau("Revenir au pilote d'avant", true, 0, 36), () => Revenir(d.Carte));
            // réglages de Velox changés entre les deux : montrés comme un fait, avec leur propre retour en arrière
            foreach (var m in Vigie.ReglagesEntre(d.Modifs, c).Take(3))
            {
                var mm = m;
                s.Children.Add(Texte(Langue.F("Changé entre les deux avec Velox : {0}", Langue.T(m.Titre)), P.Texte));
                ajouter(new BoutonNoyau(Langue.F("Annuler « {0} »", Langue.T(m.Titre)), false, 0, 36), () => AnnulerReglage(mm));
            }
            if (c.Repere == "temps") ajouter(new BoutonNoyau(c.Mesure == "fps" ? "Voir ce qui a changé sur le PC" : "Voir la santé du PC", true, 0, 36), () => { if (Exemple == null) F.OuvrirOutil(c.Mesure == "fps" ? "enqueteur" : "sante"); });
            ajouter(new BoutonNoyau("Ne plus me le dire", false, 0, 36), () => { if (Exemple != null) return; Vigie.Ignorer(c); Charger(); });
            s.Children.Add(boutons);
            return Premium5.Carte(s, Habillage.Alpha(P.Orange, 120));
        }

        private void AnnulerReglage(Modif m)
        {
            if (Exemple != null) return;
            if (F.Simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            F.Demander(Langue.F("Annuler « {0} » ?", Langue.T(m.Titre)), "Le réglage redevient comme avant. Rien d'autre ne change.", "Annuler ce réglage", "Laisser comme ça", oui =>
            {
                if (!oui) return;
                Task.Run(() => { string e = Historique.Annuler(m); if (e == "") Historique.MarquerAnnulees(x => x.Id == m.Id); return e; }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    string e = t.IsFaulted ? t.Exception.GetBaseException().Message : t.Result;
                    if (e != "") F.Demander("Le réglage n'a pas pu être annulé", e, "Compris", null, x => { }, true);
                    else { F.Statut("Réglage remis comme avant."); Charger(); }
                }));
            });
        }

        // ------------------------------------------------------------ retour au pilote précédent
        private void Revenir(CarteGraphique carte)
        {
            if (Exemple != null || retourEnCours) return;
            if (F.Simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            string version = PiloteGraphique.Affichee(carte.Marque, carte.VersionPilote);
            F.Demander("Revenir au pilote d'avant ?",
                Langue.F("Windows remplace le pilote {0} par le dernier qu'il a gardé, comme le bouton « Version précédente » du Gestionnaire de périphériques.\n\nFerme tes jeux avant. L'écran peut devenir noir quelques secondes, et un redémarrage peut être nécessaire. Pour remettre le pilote {0} plus tard, il faudra le réinstaller avec l'outil du fabricant.", version),
                "Revenir au pilote d'avant", "Annuler", oui =>
            {
                if (!oui || retourEnCours) return;
                retourEnCours = true;
                F.Statut("Retour au pilote d'avant : Windows demande ton autorisation, puis ça peut prendre une ou deux minutes…");
                Task.Run(() =>
                {
                    if (ModeJeuAuto.JeuEnCours() != null) return Tuple.Create(-2, "");
                    int code = Elevation.CommandeAttendre(600, PiloteGraphique.Commande(carte));
                    var c = PiloteGraphique.Principale();
                    return Tuple.Create(code, c == null ? "" : c.VersionPilote);
                }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    retourEnCours = false;
                    if (t.IsFaulted) JournalDemarrage.Erreur("retour au pilote précédent", t.Exception.GetBaseException());
                    Resultat(carte, t.IsFaulted ? 1 : t.Result.Item1, t.IsFaulted ? "" : t.Result.Item2);
                }));
            }, true);
        }

        private void Resultat(CarteGraphique carte, int code, string versionApres)
        {
            string apres = PiloteGraphique.Affichee(carte.Marque, versionApres);
            bool change = versionApres != "" && versionApres != carte.VersionPilote;
            F.Statut("");
            if (code == PiloteGraphique.Fait || code == PiloteGraphique.FaitRedemarrer)
            {
                JournalDemarrage.Noter("Pilote graphique : " + carte.VersionPilote + " → " + versionApres + (code == PiloteGraphique.FaitRedemarrer ? " (redémarrage demandé)" : ""));
                string texte = (change ? Langue.F("Pilote installé maintenant : {0}.", apres) + " " : "") + Langue.T("Joue comme d'habitude : après 3 parties, Velox te dira si c'est mieux. Windows Update ou l'outil du fabricant peuvent reproposer le nouveau pilote.");
                if (code == PiloteGraphique.FaitRedemarrer) F.Demander("Redémarre pour finir le retour au pilote d'avant", texte, "Redémarrer", "Plus tard", oui => { if (oui) F.Executer("code:redemarrer", "Redémarrer"); });
                else F.Demander(change ? "Le pilote d'avant est revenu" : "Windows a terminé le retour au pilote d'avant", texte, "Compris", null, x => { });
                Charger();
                return;
            }
            if (code == -1) { F.Statut("Retour au pilote annulé : l'autorisation de Windows a été refusée. Rien n'a changé."); return; }
            if (code == -2) { F.Demander("Ferme ton jeu d'abord", "Changer de pilote pendant une partie ferait planter le jeu. Rien n'a changé.", "Compris", null, x => { }); return; }
            if (code == PiloteGraphique.DejaChange) { F.Demander("Le pilote a changé entre-temps", "Velox n'a touché à rien. Rejoue quelques parties pour une nouvelle comparaison.", "Compris", null, x => { }); Charger(); return; }
            if (code == PiloteGraphique.AucunAncien)
            {
                // Windows n'a rien gardé (installation « propre » du fabricant, nettoyage des anciens pilotes) : le site officiel reste la bonne voie
                var o = OutilPilote.Pour(carte.Marque);
                F.Demander("Windows n'a pas gardé l'ancien pilote", "Rien n'a changé. Tu peux télécharger une version précédente sur le site officiel du fabricant.", o.Site.StartsWith("http") ? "Ouvrir le site officiel" : "Compris", o.Site.StartsWith("http") ? "Annuler" : null, oui => { if (oui && o.Site.StartsWith("http")) Programmes.Ouvrir(o.Site); });
                return;
            }
            F.Demander("Le retour au pilote d'avant n'a pas pu être confirmé", change ? Langue.F("Pilote installé maintenant : {0}.", apres) : Langue.F("Windows n'a pas confirmé le changement (code {0}). Ton pilote actuel est toujours en place.", code), "Compris", null, x => { }, true);
        }
    }
}
