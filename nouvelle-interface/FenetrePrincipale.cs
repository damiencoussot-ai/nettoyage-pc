// Velox 5 - fenêtre principale : menu de gauche (indicateur lumineux qui glisse), en-tête (titre
// qui se décode, lumière qui parcourt le trait du bas), pages avec fondu, barre d'état.
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace NettoyagePC.Nouveau
{
    public sealed class Rubrique
    {
        public string Cle, Nom, Sous;
        public bool EnBas;
        public Func<Control> Page;
    }

    public sealed class FenetrePrincipale : Window
    {
        /// <summary>
        /// En anglais et en espagnol, tout texte affiché (TextBlock, y compris celui des listes, cases et menus déroulants)
        /// passe par la traduction : une phrase connue de la table est remplacée, le reste (noms de fichiers, chiffres) ne
        /// bouge pas. En français, seules les espaces avant « ? », « ! », « : » et dans les guillemets deviennent insécables :
        /// ces signes se retrouvaient parfois seuls au début ou au bout d'une ligne.
        /// </summary>
        static FenetrePrincipale()
        {
            TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((tb, e) =>
            {
                var t = e.NewValue as string;
                if (string.IsNullOrEmpty(t)) return;
                string r = Langue.Code == "fr" ? Habillage.Insecables(t) : Langue.T(t);
                if (r != t) tb.Text = r;
            });
            TextBox.WatermarkProperty.Changed.AddClassHandler<TextBox>((tb, e) =>
            {
                var t = e.NewValue as string;
                if (string.IsNullOrEmpty(t) || Langue.Code == "fr") return;
                string r = Langue.T(t);
                if (r != t) tb.Watermark = r;
            });
        }

        public readonly List<Rubrique> Rubriques = new List<Rubrique>();
        private readonly Dictionary<string, ElementMenu> menu = new Dictionary<string, ElementMenu>();
        private TransitioningContentControl contenu;
        private TextBlock titre, sousTitre, statut, numeroRubrique;
        /// <summary>Zones montrées par la visite guidée.</summary>
        public Control ZoneMenu, ZoneRecherche;
        private BalayageHud balayage;
        private Border indicateur, lumiere;
        private readonly TranslateTransform positionIndicateur = new TranslateTransform(), positionLumiere = new TranslateTransform(-400, 0);
        private Canvas calqueIndicateur;
        private Panel ligneEntete;
        private Action<long> ambianceRgb;   // profil Gamer : ligne RGB qui défile sous l'en-tête
        public string PageActive { get; private set; } = "Accueil";
        public readonly ISourceBilan Source;
        // mode réel dès l'ouverture (comme la version 4) : chaque action pose sa question avant de se lancer ;
        // la pastille en haut passe en simulation pour voir ce qui serait fait sans rien modifier
        public bool Simulation = false;
        public string Pseudo = "";

        // ---- bilan de l'accueil : calculé en arrière-plan, gardé entre deux visites de l'accueil
        public Bilan Bilan { get; private set; }
        public bool BilanEnCours { get; private set; }
        /// <summary>Un bouton du bilan a ouvert une page ou un réglage de Windows (pilote, antivirus, démarrage…) : le bilan
        /// est recalculé au retour à l'accueil, pas 5 minutes plus tard.</summary>
        public bool BilanPerime;
        private bool bilanARelancer;
        /// <summary>Le bilan vient d'être (re)calculé (appelé sur le fil de l'interface).</summary>
        public event Action<Bilan> BilanPret;

        public void ActualiserBilan()
        {
            // un calcul est déjà en cours : il sera refait juste après (sinon une action finie pendant ce calcul serait ignorée)
            if (BilanEnCours) { bilanARelancer = true; return; }
            BilanPerime = false; bilanARelancer = false;
            if (Source.Immediat) { Bilan = Source.Calculer(); var h = BilanPret; if (h != null) h(Bilan); return; }
            BilanEnCours = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                Bilan b = null;
                try { b = Source.Calculer(); }
                catch (Exception ex) { try { JournalDemarrage.Erreur("bilan (version 5)", ex); } catch { } }
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    BilanEnCours = false;
                    if (b == null) { Statut("Le bilan n'a pas pu être calculé. Détails : journal de démarrage.", true); return; }
                    Bilan = b;
                    var h = BilanPret; if (h != null) h(b);
                    if (bilanARelancer) ActualiserBilan();
                });
            });
        }

        /// <summary>Texte de la barre d'état (alerte : en orange).</summary>
        public void Statut(string texte, bool alerte = false)
        {
            if (statut == null) return;
            statut.Text = Habillage.Hud ? Langue.T(texte).TrimEnd('.').ToUpper(Langue.Culture) : Langue.T(texte);
            statut.Foreground = Habillage.Pinceau(alerte ? Habillage.P.Orange : Habillage.P.Discret);
        }

        // ---- actions du moteur (catalogue partagé avec la version 4)
        internal readonly ServiceMoteur Moteur = new ServiceMoteur();
        internal readonly Dictionary<string, ActionMoteur> Actions = CatalogueActions.Creer();
        private Dictionary<string, bool> disponible;
        private PanneauAction panneauAction;
        private bool panneauVisible;
        private Panel calqueDialogue;

        /// <summary>Pose une question dans la fenêtre ; « reponse » reçoit vrai pour le bouton principal.</summary>
        public void Demander(string titre, string texte, string oui, string non, Action<bool> reponse, bool alerte = false)
        {
            Dialogue d = null;
            d = new Dialogue(titre, texte, oui, non, r => { Retirer(d); reponse(r); }, alerte);
            Superposer(d);
        }

        /// <summary>Calque par-dessus la fenêtre (question, fenêtre intérieure) ; les calques s'empilent.</summary>
        public void Superposer(Control c)
        {
            calqueDialogue.Children.Add(c);
            calqueDialogue.IsVisible = true;
        }

        /// <summary>Ferme tous les calques (captures, changement de thème).</summary>
        /// <summary>Calque libre par-dessus toute la fenêtre (cinématique du mode jeu, succès débloqués) ; disparaît si l'interface est reconstruite.</summary>
        public void AjouterCalque(Control c) { var p = Content as Panel; if (p != null && !p.Children.Contains(c)) p.Children.Add(c); }
        public void RetirerCalque(Control c) { var p = Content as Panel; if (p != null) p.Children.Remove(c); }
        public void ViderCalques() { calqueDialogue.Children.Clear(); calqueDialogue.IsVisible = false; }

        public void Retirer(Control c)
        {
            calqueDialogue.Children.Remove(c);
            calqueDialogue.IsVisible = calqueDialogue.Children.Count > 0;
        }

        /// <summary>Fenêtre intérieure (fond assombri, carte avec titre et « Fermer ») : bouclier, réglages de Windows...</summary>
        public FenetreInterieure Ouvrir(string titre, Control contenu, double largeur = 720)
        {
            var f = new FenetreInterieure(this, titre, contenu, largeur);
            Superposer(f);
            return f;
        }

        /// <summary>Onglets des rubriques : rubrique, clé de l'onglet (même clé que la page de la version 4), nom affiché.</summary>
        public static readonly string[][] Onglets5 =
        {
            new[] { "Nettoyer", "Nettoyage", "Nettoyage" }, new[] { "Nettoyer", "Disques", "Disques et gros fichiers" }, new[] { "Nettoyer", "Doublons", "Doublons" },
            new[] { "Accelerer", "Optimisation", "Optimisation" }, new[] { "Accelerer", "Demarrage", "Démarrage" }, new[] { "Accelerer", "Applications", "Applications" }, new[] { "Accelerer", "Jeux", "Jeux" },
            new[] { "Proteger", "Securite", "Sécurité" }, new[] { "Proteger", "Sauvegarde", "Sauvegarde" },
            new[] { "Outils", "MonPc", "Mon PC" }, new[] { "Outils", "Materiel", "Matériel" }, new[] { "Outils", "Potentiel", "Plein potentiel" }, new[] { "Outils", "Reseau", "Réseau" }, new[] { "Outils", "Aide", "Aide à distance" },
            new[] { "MisesAJour", "MisesAJour", "Mises à jour de Velox" }, new[] { "MisesAJour", "Pilotes", "Windows et pilotes" },
        };

        /// <summary>« Que veux-tu faire ? » (Ctrl+K) : rubriques, onglets et actions du moteur.</summary>
        public void OuvrirPalette()
        {
            if (calqueDialogue.Children.OfType<PaletteCommandes>().Any()) return;
            var l = new List<EntreeCommande>();
            foreach (var r in Rubriques)
            {
                var rr = r;
                // « Studio son » s'appelait « Audio » jusqu'à la 5.21 : on le trouve encore en tapant « audio »
                l.Add(new EntreeCommande { Titre = r.Nom, Detail = r.Sous, Type = "Rubrique", Alias = rr.Cle == "Audio" ? "audio " + Langue.T("Audio") : "", Faire = () => Afficher(rr.Cle, true) });
            }
            foreach (var o in Onglets5)
            {
                var oo = o;
                var r = Rubriques.FirstOrDefault(x => x.Cle == o[0]);
                l.Add(new EntreeCommande { Titre = Langue.T(o[2]), Detail = r != null ? r.Nom : "", Type = "Rubrique", Faire = () => { SousPage(oo[0], oo[1]); Afficher(oo[0], true); } });
            }
            // comme la version 4 : les actions qui ont besoin d'options (destination, mises à jour choisies...) ou de leur
            // propre fenêtre ne se lancent pas directement d'ici
            var exclues = new HashSet<string> { "sauvegarde", "majwin", "finmodejeu", "analyselite", "deplanifier", "pilotes", "santedisques", "demarrage", "kit", "plantages", "planifierapps", "deplanifierapps" };
            foreach (var a in Actions.Values.Where(x => !exclues.Contains(x.Cle)))
            {
                var aa = a;
                l.Add(new EntreeCommande { Titre = a.Titre, Detail = Simulation && a.Simu ? Langue.T("en simulation : rien n'est modifié") : a.SansAdmin ? "" : Langue.T("demande l'autorisation de Windows"), Type = "Action", Faire = () => LancerAction(aa.Cle) });
            }
            foreach (var o in new[] { new[] { "plantages", "Analyse des plantages" }, new[] { "demarrage", "Analyse du démarrage" }, new[] { "enqueteur", "Pourquoi mon PC ralentit ?" }, new[] { "sante", "Santé prédictive" }, new[] { "vigie", "Velox prévient" },
                new[] { "fps", "Preuve en FPS" }, new[] { "gardien", "Gardien en temps réel" }, new[] { "assistant", "Assistant local" }, new[] { "benchmark", "Mesure des performances" }, new[] { "batterie", "Santé de la batterie" },
                new[] { "modejeu", "Mode jeu automatique" }, new[] { "majapps", "Mises à jour automatiques des applications" }, new[] { "photos", "Photos en double et presque identiques" },
                new[] { "reseau", "Surveillance du réseau" },
                new[] { "widget", "Widget de bureau" } })
            {
                string cle = o[0];
                l.Add(new EntreeCommande { Titre = Langue.T(o[1]), Detail = Licence.Premium ? Langue.T("Premium") : Langue.T("Premium (essai gratuit 7 jours)"), Type = "Outil", Faire = () => OuvrirOutil(cle) });
            }
            l.Add(new EntreeCommande { Titre = Langue.T("Le Témoin"), Detail = Langue.T("Ta question du soir, tes promesses vérifiées"), Type = "Outil", Faire = () => OuvrirOutil("temoin") });
            l.Add(new EntreeCommande { Titre = Langue.T("Planète vivante"), Detail = Langue.T("Ton PC en planète animée, en fond d'écran"), Type = "Outil", Faire = () => OuvrirOutil("planete") });
            l.Add(new EntreeCommande { Titre = Langue.T("Overlay en jeu"), Detail = Langue.T("Processeur, carte graphique et mémoire par-dessus tes jeux (Ctrl+Alt+O)"), Type = "Action", Faire = () => Overlay5.Basculer(this, false) });
            l.Add(new EntreeCommande { Titre = Langue.T("Rapport de session de jeu"), Detail = Langue.T("Durée, processeur et températures de ta dernière session en mode jeu"), Type = "Action", Faire = () => SessionJeu5.Rapport(this, Gamer5.ModeJeuActif() ? SessionJeu5.Debut() : null) });
            l.Add(new EntreeCommande { Titre = Langue.T("Succès et niveau"), Detail = Langue.T("Ton XP, ton niveau et les succès débloqués en entretenant ton PC"), Type = "Action", Faire = () => Succes5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Résumé de la semaine"), Detail = Langue.T("Espace libéré et indice des 7 derniers jours"), Type = "Action", Faire = () => MisesAJourAuto5.MontrerResume(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Profil d'utilisation"), Detail = Langue.T("Gamer, Bureautique ou PC familial"), Type = "Action", Faire = () => Profils5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Temps de démarrage"), Detail = Langue.T("Graphique sur 30 jours, du bouton marche au bureau"), Type = "Action", Faire = () => TempsDemarrage5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Réglages jeu par jeu"), Detail = Langue.T("Mode jeu automatique, priorité haute, OneDrive en pause, pour chaque jeu"), Type = "Action", Faire = () => ModeJeu5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Ping des serveurs de jeu"), Detail = Langue.T("Latence vers les régions de serveurs."), Type = "Action", Faire = () => PingJeu5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Mes jeux"), Detail = Langue.T("Tes jeux installés et la place qu'ils prennent."), Type = "Action", Faire = () => MesJeux5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Minuteur d'extinction"), Detail = Langue.T("Éteindre le PC dans un moment."), Type = "Action", Faire = () => Extinction5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Test du Wi-Fi"), Detail = Langue.T("Signal, bande, canal et conseils."), Type = "Action", Faire = () => Wifi5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Boîte noire du jeu"), Detail = Langue.T("Premium : pourquoi ton jeu a saccadé, à la seconde près"), Type = "Action", Faire = () => BoiteNoire5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Réglage automatique"), Detail = Langue.T("Premium : Velox essaie, mesure les FPS et le son, et garde le meilleur réglage"), Type = "Action", Faire = () => ReglageAuto5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Autopilote du mode jeu"), Detail = Langue.T("Premium : les réglages qui marchent vraiment sur ton PC, prouvés partie après partie"), Type = "Action", Faire = () => Autopilote5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Qui ralentit mon PC ?"), Detail = Langue.T("Le programme qui occupe le processeur, la mémoire ou le disque en ce moment"), Type = "Action", Faire = () => Coupable5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Audio jeu"), Detail = Langue.T("Premium : égaliseur de pas pour Call of Duty / Warzone, sorties audio, Voicemeeter"), Type = "Outil", Faire = () => AudioJeu5.Ouvrir(this) });
            // tu décris ton problème avec tes mots : Velox ouvre le bon outil
            l.Add(new EntreeCommande { Titre = Langue.T("Mon jeu saccade"), Detail = Langue.T("lag, freeze, à-coups, micro-coupures, FPS qui chutent : la Boîte noire cherche la cause"), Type = "Problème", Faire = () => BoiteNoire5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Je n'entends pas les pas"), Detail = Langue.T("bruits de pas, footsteps, ennemis inaudibles, son du jeu, Warzone : l'égaliseur Audio jeu"), Type = "Problème", Faire = () => AudioJeu5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Mon PC est lent"), Detail = Langue.T("rame, ralentit, se fige, met du temps : Velox cherche le programme responsable"), Type = "Problème", Faire = () => Coupable5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Mon PC met longtemps à démarrer"), Detail = Langue.T("allumage lent, démarrage long : les programmes lancés avec Windows"), Type = "Problème", Faire = () => { SousPage("Accelerer", "Demarrage"); Afficher("Accelerer", true); } });
            l.Add(new EntreeCommande { Titre = Langue.T("Je n'ai plus de place"), Detail = Langue.T("disque plein, stockage saturé, espace insuffisant : le nettoyage et les gros fichiers"), Type = "Problème", Faire = () => Afficher("Nettoyer", true) });
            l.Add(new EntreeCommande { Titre = Langue.T("Internet est lent"), Detail = Langue.T("connexion lente, Wi-Fi faible, ping élevé, ça coupe : les outils réseau"), Type = "Problème", Faire = () => { SousPage("Outils", "Reseau"); Afficher("Outils", true); } });
            l.Add(new EntreeCommande { Titre = Langue.T("Mon PC chauffe ou fait du bruit"), Detail = Langue.T("ventilateurs bruyants, surchauffe, température : la santé prédictive"), Type = "Problème", Faire = () => OuvrirOutil("sante") });
            l.Add(new EntreeCommande { Titre = Langue.T("J'ai moins de FPS qu'avant"), Detail = Langue.T("perte de FPS, nouveau pilote, mise à jour : Velox compare tes parties avant et après"), Type = "Problème", Faire = () => OuvrirOutil("vigie") });
            l.Add(new EntreeCommande { Titre = Langue.T("Mon PC plante"), Detail = Langue.T("écran bleu, redémarre tout seul, se bloque : l'analyse des plantages"), Type = "Problème", Faire = () => OuvrirOutil("plantages") });
            l.Add(new EntreeCommande { Titre = Langue.T("FPS en direct dans l'overlay"), Detail = Langue.T("Premium : les images par seconde de ton jeu, en direct"), Type = "Action", Faire = () => Overlay5.BasculerFps(this, null) });
            l.Add(new EntreeCommande { Titre = Langue.T("Overlay : changer de coin"), Detail = Langue.T("Haut gauche, haut droite, bas droite, bas gauche"), Type = "Action", Faire = () => Overlay5.ChangerCoin(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Overlay : déplacer à la souris"), Detail = Langue.T("Glisse-le où tu veux, même sur un autre écran (Ctrl+Alt+M en jeu)"), Type = "Action", Faire = () => Overlay5.Deplacer(this, false) });
            if (Overlay5.VoyantDisponible) l.Add(new EntreeCommande { Titre = Langue.T("Overlay : voyant des pas"), Detail = Langue.T("Pas boostés : gauche, centre ou droite s'allume quand un pas est remonté"), Type = "Action", Faire = () => Overlay5.ReglerVoyant(this, !Overlay5.VoyantActif) });
            l.Add(new EntreeCommande { Titre = Langue.T("Rejoindre le Discord"), Detail = Langue.T("Le serveur officiel de Velox : aide, nouveautés, concours"), Type = "Action", Faire = () => { try { Programmes.Ouvrir(Boutique.UrlDiscord); } catch { } } });
            l.Add(new EntreeCommande { Titre = Langue.T("Partager mon rang sur Discord"), Detail = Langue.T("Copie ton code de joueur pour la commande /score"), Type = "Action", Faire = () => Progression5.PartagerDiscord(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Résoudre un problème"), Detail = Langue.T("Aide : Velox vérifie le son, Pas boostés, l'égaliseur et ses fonctions, puis te dit quoi faire"), Type = "Problème", Alias = "aide help ticket support souci bug", Faire = () => Afficher("Assistance", true) });
            l.Add(new EntreeCommande { Titre = Langue.T("Velox te parle"), Detail = Langue.T("Dis ce qui ne va pas en jeu : Velox répare et te répond dans le casque"), Type = "Outil", Alias = "voix vocal micro parler voice speak voz", Faire = () => Voix5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Signaler un problème"), Detail = Langue.T("Rapport anonyme, montré avant l'envoi"), Type = "Action", Faire = () => Signaler5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Visite guidée"), Detail = Langue.T("30 secondes pour découvrir l'interface"), Type = "Action", Faire = () => { Afficher("Accueil", false); Visite5.Lancer(this); } });
            l.Add(new EntreeCommande { Titre = Langue.T("Avant / après"), Detail = Langue.T("Tes derniers nettoyages comparés"), Type = "Action", Faire = () => Ouvrir("Avant / après", Gains5.Comparaisons(AvantApres.Liste()), 720) });
            l.Add(new EntreeCommande { Titre = Langue.T("Ce qui est activé"), Detail = Langue.T("Vérifier que tout fonctionne"), Type = "Action", Faire = () => Etat5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Choisir mes favoris"), Detail = Langue.T("Les outils affichés sur l'accueil"), Type = "Action", Faire = () => Favoris5.Choisir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T("Bouclier anti-arnaque"), Detail = Langue.T("Faux technicien ? Logiciels de prise en main à distance"), Type = "Action", Faire = () => Bouclier5.Ouvrir(this) });
            l.Add(new EntreeCommande { Titre = Langue.T(Habillage.P.Sombre ? "Thème clair" : "Thème sombre"), Detail = Langue.T("Apparence"), Type = "Action", Faire = () => { ChangerTheme(!Habillage.P.Sombre); EnregistrerReglage(r => r.Theme = Habillage.P.Sombre ? "Sombre" : "Clair"); } });
            foreach (var e in l) e.Cle = PaletteCommandes.Normaliser(e.Titre + " " + e.Detail + " " + e.Alias);
            Superposer(new PaletteCommandes(this, l));
        }

        protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            bool ctrl = e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control);
            if (ctrl && e.Key == Avalonia.Input.Key.K) { e.Handled = true; OuvrirPalette(); return; }
            // comme la version 4 : Ctrl+1 à Ctrl+9 ouvrent les rubriques, F5 actualise l'accueil (pas quand une question est ouverte)
            if (ModeSimple || calqueDialogue.IsVisible) return;
            int n = e.Key >= Avalonia.Input.Key.D1 && e.Key <= Avalonia.Input.Key.D9 ? e.Key - Avalonia.Input.Key.D1
                : e.Key >= Avalonia.Input.Key.NumPad1 && e.Key <= Avalonia.Input.Key.NumPad9 ? e.Key - Avalonia.Input.Key.NumPad1 : -1;
            if (ctrl && n >= 0 && n < Rubriques.Count) { e.Handled = true; Afficher(Rubriques[n].Cle, true); return; }
            // Ctrl+0 : Réglages (Ctrl+1 Accueil … Ctrl+7 Studio son, Ctrl+8 Fond d'écran, Ctrl+9 Aide)
            if (ctrl && (e.Key == Avalonia.Input.Key.D0 || e.Key == Avalonia.Input.Key.NumPad0)) { e.Handled = true; Afficher("Reglages", true); return; }
            if (e.Key == Avalonia.Input.Key.F5 && e.KeyModifiers == Avalonia.Input.KeyModifiers.None && PageActive == "Accueil") { e.Handled = true; ActualiserBilan(); }
        }

        /// <summary>Une fonction pas encore refaite dans la nouvelle interface : on le dit simplement.</summary>
        public void Bientot(string nom)
        {
            Demander(nom, "Cette fonction arrive bientôt dans la nouvelle interface. Elle existe déjà dans la version 4 de Velox.", "Compris", null, r => { });
        }

        // ---- « Plus d'options » ouverts (gardés dans les réglages, comme la version 4) et page choisie dans chaque rubrique
        private HashSet<string> optionsOuvertes;
        private readonly Dictionary<string, string> sousPages = new Dictionary<string, string>();

        public bool OptionOuverte(string cle)
        {
            if (optionsOuvertes == null)
            {
                optionsOuvertes = new HashSet<string>();
                try { foreach (var o in (Parametres.Lire().OptionsOuvertes ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) optionsOuvertes.Add(o); } catch { }
            }
            return optionsOuvertes.Contains(cle);
        }

        public void OptionOuverte(string cle, bool ouvert)
        {
            OptionOuverte(cle);
            if (ouvert) optionsOuvertes.Add(cle); else optionsOuvertes.Remove(cle);
            if (Source.Immediat) return;   // aperçus et essais : rien n'est enregistré
            try { var r = Parametres.LirePourModifier(); r.OptionsOuvertes = string.Join(",", optionsOuvertes); r.Ecrire(); } catch { }
        }

        /// <summary>Modifie et enregistre les réglages (même fichier que la version 4) ; rien n'est écrit pendant les aperçus.</summary>
        internal void EnregistrerReglage(Action<Parametres> modifier)
        {
            if (Source.Immediat) return;
            try { var r = Parametres.LirePourModifier(); modifier(r); r.Ecrire(); }
            catch (Exception ex) { JournalDemarrage.Erreur("réglages (version 5)", ex); }
        }

        public string SousPage(string rubrique) { string s; return sousPages.TryGetValue(rubrique, out s) ? s : null; }
        public void SousPage(string rubrique, string cle) { sousPages[rubrique] = cle; }

        public void FermerPanneauAction() { panneauVisible = false; if (panneauAction != null) panneauAction.IsVisible = false; }

        public void MontrerPanneauAction() { panneauVisible = true; if (panneauAction != null) panneauAction.IsVisible = true; }

        /// <summary>
        /// Lance une action du moteur. Simulation (pastille en haut) : l'action montre ce qu'elle ferait, sans rien modifier.
        /// Sinon, une question est posée avant toute action qui modifie le PC.
        /// </summary>
        public void LancerAction(string cle, Action apres = null) { LancerAction(cle, null, null, apres); }

        /// <summary>Avec des options en plus (sauvegarde : destination, dossiers) et une question propre à ce lancement.</summary>
        public void LancerAction(string cle, IEnumerable<string> supplementaires, string confirmation, Action apres = null)
        {
            ActionMoteur a;
            if (!Actions.TryGetValue(cle, out a)) { Statut("Action inconnue : " + cle, true); return; }
            if (disponible == null) { try { disponible = CatalogueActions.Disponibilites(); } catch { disponible = new Dictionary<string, bool>(); } }
            bool dispo;
            if (a.Requiert != null && disponible.TryGetValue(a.Requiert, out dispo) && !dispo)
            {
                string raison; CatalogueActions.Raisons.TryGetValue(a.Requiert, out raison);
                Demander(a.Titre, Langue.T(raison ?? "Cette action n'est pas disponible sur ce PC."), "Compris", null, r => { });
                return;
            }
            // aperçu : les tâches planifiées pointeraient vers ce fichier d'aperçu (qui peut être déplacé ou supprimé)
            if (Installation5.Apercu && (cle == "planifier" || cle == "deplanifier" || cle == "planifierapps" || cle == "deplanifierapps"))
            {
                Demander(a.Titre, "Dans cet aperçu de la version 5, l'entretien automatique se règle depuis la version 4 installée (Réglages > Entretien automatique) : les tâches de Windows doivent pointer vers le programme installé, pas vers ce fichier d'aperçu.", "Compris", null, r => { });
                return;
            }
            if (Moteur.EnCours) { Demander("Une action est déjà en cours", "Attends qu'elle se termine, ou arrête-la avec le bouton « Arrêter » en bas de la fenêtre.", "Compris", null, r => { }); return; }
            bool simulation = Simulation && a.Simu;
            var options = supplementaires == null ? null : supplementaires.ToList();
            Action partir = () =>
            {
                MontrerPanneauAction();
                Statut((simulation ? "Simulation : " : "En cours : ") + a.Titre + "…");
                int noteAvant = Bilan != null ? Bilan.Score : -1;
                DateTime debut = DateTime.Now;
                DateTime? debutJeu = cle == "finmodejeu" ? SessionJeu5.Debut() : null;   // lu avant que le moteur efface modejeu.json
                Action fini = null;
                fini = () =>
                {
                    Moteur.Fini -= fini;
                    Statut((Moteur.Arrete ? "Arrêtée : " : "Terminé : ") + Moteur.Titre + " (" + DateTime.Now.ToString("HH:mm") + ")");
                    // profil Gamer : BOOST, rapport de session, défis du jour (quel que soit le bouton qui a lancé l'action)
                    if (!simulation && !Moteur.Arrete) { try { Gamer5.ApresAction(this, cle, debutJeu); } catch (Exception ex) { JournalDemarrage.Erreur("profil Gamer après l'action", ex); } }
                    if (apres != null) { try { apres(); } catch (Exception ex) { JournalDemarrage.Erreur("après l'action (version 5)", ex); } }
                    if (!simulation && !Moteur.Arrete && (cle == "standard" || cle == "complet")) ResumerGains(noteAvant, debut, cle);
                    if (!simulation) ActualiserBilan();
                    if (cle == "planifier" || cle == "deplanifier") { PageReglages5.EntretienActif = null; if (PageActive == "Reglages") Afficher("Reglages", false); }
                };
                Moteur.Fini += fini;
                Moteur.Lancer(a, simulation, options, erreur =>
                {
                    Moteur.Fini -= fini;
                    if (erreur == "refus") Statut("Autorisation refusée : l'action n'a pas été lancée, rien n'a été modifié.", true);
                    else Statut("Action impossible : " + erreur, true);
                    FermerPanneauAction();
                });
            };
            string conf = confirmation ?? a.Confirmer;
            if (simulation || conf == null) { partir(); return; }
            DemanderConfirmation(conf, oui => { if (oui) partir(); else Statut("Annulé : rien n'a été modifié."); });
        }

        /// <summary>« Ce que tu as gagné » après un nettoyage réel : attend le nouveau bilan pour la note après.</summary>
        private void ResumerGains(int noteAvant, DateTime debut, string cle)
        {
            Action<Bilan> pret = null;
            pret = b =>
            {
                BilanPret -= pret;
                System.Threading.Tasks.Task.Run(() =>
                {
                    var g = Gains5.Exemple ?? Gains.Lire();
                    int attendre = 0;
                    try { attendre = ConseilsDemarrage.PeuventAttendre(ElementsDemarrage.Lister()).Count; } catch { }
                    return Tuple.Create(g, attendre);
                }).ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    var g = t.Result.Item1;
                    // seulement si le moteur a bien noté ce nettoyage (statistiques.csv) pendant cette action
                    if (Gains5.Exemple == null && (!g.Dernier.HasValue || g.Dernier.Value < debut.AddMinutes(-1))) return;
                    // rapport avant / après : gardé pour comparer les nettoyages entre eux
                    if (Gains5.Exemple == null && !Source.Immediat) AvantApres.Enregistrer(cle == "complet" ? "profond" : "rapide", noteAvant, b != null ? b.Score : -1, g.DernierOctets);
                    try { Gains5.Montrer(this, g, noteAvant, b != null ? b.Score : -1, t.Result.Item2); } catch (Exception ex) { JournalDemarrage.Erreur("résumé des gains (version 5)", ex); }
                }));
            };
            BilanPret += pret;
            // si le bilan échoue, l'abonnement ne doit pas rester (un résumé surgirait plus tard, hors de propos)
            var garde = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
            garde.Tick += (o, e) => { garde.Stop(); BilanPret -= pret; };
            garde.Start();
        }

        /// <summary>Question d'une action du moteur (texte de la version 4 : première ligne = question, le reste = explication),
        /// traduite d'un bloc AVANT d'être coupée (les traductions portent sur le texte entier).</summary>
        public void DemanderConfirmation(string conf, Action<bool> reponse)
        {
            conf = Langue.T(conf ?? "");
            int coupe = conf.IndexOf("\n\n", StringComparison.Ordinal);
            string question = coupe > 0 ? conf.Substring(0, coupe) : conf, detail = coupe > 0 ? conf.Substring(coupe + 2) : "";
            Demander(question, detail, "Oui, lancer", "Annuler", reponse);
        }

        /// <summary>Bouton d'un point du bilan (ou de l'accueil) : action du moteur, rubrique, lien.</summary>
        /// <summary>
        /// Demande venue de l'extérieur (gardien, raccourci, assistant vocal) : page, outil, question à l'assistant, ou action
        /// du moteur — une action est TOUJOURS proposée avec la question habituelle, jamais lancée directement.
        /// </summary>
        internal void TraiterCommande(CommandeExterne c, bool auDemarrage)
        {
            if (c == null || (c.Vide && !c.Montrer)) return;
            try
            {
                Ramener();
                if (c.Page != null && (!ModeSimple || !auDemarrage)) Executer("page:" + c.Page, c.Page);
                if (c.Ouvrir != null) OuvrirOutil(c.Ouvrir);
                if (c.Action != null)
                {
                    ActionMoteur a;
                    if (!Assistant.ActionsPermises.ContainsKey(c.Action) || !Actions.TryGetValue(c.Action, out a)) Statut(Langue.F("Action refusée ou inconnue : « {0} ».", c.Action), true);
                    else LancerAction(c.Action, null, Langue.F("Une demande est arrivée de l'extérieur (raccourci ou assistant vocal) : « {0} ».", Langue.T(a.Titre)) + "\n\n" + Langue.T(a.Confirmer ?? "Lancer cette action maintenant ?"));
                }
                if (c.Question != null) Assistant5.Ouvrir(this, c.Question);
            }
            catch (Exception ex) { JournalDemarrage.Erreur("commande externe (version 5)", ex); }
        }

        /// <summary>Ouvre un outil Premium par sa clé ; sans Premium, la fenêtre d'achat (essai gratuit possible).</summary>
        public bool OuvrirOutil(string cle)
        {
            var outils = new Dictionary<string, Action>
            {
                { "batterie", () => Batterie5.Ouvrir(this) }, { "sante", () => Sante5.Ouvrir(this) }, { "vigie", () => Vigie5.Ouvrir(this) },
                { "gardien", () => Gardien5.Ouvrir(this) }, { "sauvegardeauto", () => Gardien5.Ouvrir(this) }, { "enqueteur", () => Enqueteur5.Ouvrir(this) },
                { "fps", () => Fps5.Ouvrir(this) }, { "plantages", () => Plantages5.Ouvrir(this) }, { "demarrage", () => Demarrage5.Ouvrir(this) },
                { "assistant", () => Assistant5.Ouvrir(this) }, { "benchmark", () => Benchmark5.Ouvrir(this) },
                { "modejeu", () => ModeJeu5.Ouvrir(this) }, { "majapps", () => MajApps5.Ouvrir(this) }, { "photos", () => Photos5.Ouvrir(this) },
                { "reseau", () => ReseauPremium5.Ouvrir(this) },
                { "widget", () => Widget5.Basculer(this) },
            };
            // le bouclier anti-arnaque est gratuit
            if (cle == "bouclier") { Bouclier5.Ouvrir(this); return true; }
            // le Témoin et la planète vivante sont gratuits (l'IA en ligne du Témoin fait partie de Premium)
            if (cle == "temoin") { Temoin5.Ouvrir(this); return true; }
            if (cle == "planete") { Afficher("FondEcran", true); return true; }
            // outils gratuits ouverts par une clé (bouton « Réglages des jeux » du QG Gamer : rien ne s'ouvrait avant la 5.9.10)
            if (cle == "reglagesjeux") { ReglagesWindows5.Jeux(this); return true; }
            if (cle == "tempsdemarrage") { TempsDemarrage5.Ouvrir(this); return true; }
            if (cle == "pingjeu") { PingJeu5.Ouvrir(this); return true; }
            if (cle == "mesjeux") { MesJeux5.Ouvrir(this); return true; }
            if (cle == "extinction") { Extinction5.Ouvrir(this); return true; }
            if (cle == "wifi") { Wifi5.Ouvrir(this); return true; }
            if (cle == "boitenoire") { BoiteNoire5.Ouvrir(this); return true; }
            if (cle == "reglageauto") { ReglageAuto5.Ouvrir(this); return true; }
            if (cle == "autopilote") { Autopilote5.Ouvrir(this); return true; }
            if (cle == "coupable") { Coupable5.Ouvrir(this); return true; }
            if (cle == "audiojeu") { AudioJeu5.Ouvrir(this); return true; }
            Action ouvrir;
            if (!outils.TryGetValue(cle, out ouvrir))
            {
                // jamais de bouton qui ne fait rien : l'erreur est dite et notée (pour la corriger)
                JournalDemarrage.Noter("Outil inconnu demandé : " + cle);
                Statut(Langue.T("Cet outil n'est pas disponible dans cette version."), true);
                return false;
            }
            if (!Licence.Premium) { Achat5.Ouvrir(this); return true; }
            ouvrir();
            return true;
        }

        public void Executer(string cible, string libelle)
        {
            if (string.IsNullOrEmpty(cible)) return;
            if (!cible.StartsWith("action:", StringComparison.Ordinal)) BilanPerime = true;   // les actions le recalculent elles-mêmes
            int i = cible.IndexOf(':');
            string type = i < 0 ? cible : cible.Substring(0, i), cle = i < 0 ? "" : cible.Substring(i + 1);
            if (type == "action" && Actions.ContainsKey(cle)) { LancerAction(cle); return; }
            if (type == "page")
            {
                // pages de la version 4 → rubrique (et onglet) de la nouvelle interface
                var ou = Onglets5.Where(o => o[1] == cle).Select(o => new[] { o[0], o[1] }).ToDictionary(o => o[1], o => o);
                string[] cible2;
                string rubrique = ou.TryGetValue(cle, out cible2) ? cible2[0] : cle;
                if (cible2 != null) SousPage(cible2[0], cible2[1]);
                if (Rubriques.Any(r => r.Cle == rubrique)) { Afficher(rubrique, true); return; }
            }
            if (type == "code" && cle == "bouclier") { Bouclier5.Ouvrir(this); return; }
            if (type == "code" && cle == "redemarrer")
            {
                Demander("Redémarrer le PC maintenant ?", "Enregistre ton travail et ferme tes applications avant.", "Redémarrer", "Annuler", oui =>
                {
                    if (oui) Programmes.Executer(System.IO.Path.Combine(Chemins.Systeme32, "shutdown.exe"), "/r /t 5", 5000);
                }, true);
                return;
            }
            if (type == "uri" && cle.StartsWith("windowsdefender:", StringComparison.OrdinalIgnoreCase))
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cle) { UseShellExecute = true }); return; } catch { }
            }
            // liens des listes fixes du moteur (réglages de Windows, outils de Windows, pages officielles)
            if (type == "uri" && cle != "") { try { Programmes.Ouvrir(cle); return; } catch { } }
            // outils Premium (sans Premium : la fenêtre d'achat)
            if (type == "outil" && OuvrirOutil(cle)) return;
            Statut(Langue.F("« {0} » arrive dans la prochaine étape de la nouvelle interface ; la version 4 le fait déjà.", Langue.T(libelle)), true);
        }

        public FenetrePrincipale(ISourceBilan source)
        {
            Source = source;
            Title = "Velox";
            Width = 1240; Height = 800; MinWidth = EtatFenetre.LargeurMin; MinHeight = EtatFenetre.HauteurMin;
            // pas de barre de titre Windows : le contenu de Velox occupe toute la fenêtre, « réduire » et « quitter »
            // sont dans l'en-tête, et la fenêtre se déplace en tirant le haut (en-tête ou logo). Windows garde les bords
            // pour redimensionner, l'ombre, et l'aimantation (Win+flèches, glisser contre un bord de l'écran).
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
            ExtendClientAreaTitleBarHeightHint = -1;
            // agrandie, une fenêtre sans barre déborde un peu de l'écran : on rentre le contenu d'autant
            PropertyChanged += (s, e) => { if (e.Property == OffScreenMarginProperty || e.Property == WindowStateProperty) AjusterMarges(); };
            try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Velox/Assets/Velox.ico"))); } catch { }
            DefinirRubriques();
            // taille, position et dernière rubrique de la fois d'avant ; le × peut laisser Velox en fond (raccourcis en jeu)
            Retenir = OperatingSystem.IsWindows() && !source.Immediat && App.FichierEssaiDemarrage == null && !Installation5.Apercu;
            if (Retenir) RetablirFenetre();
            if (OperatingSystem.IsWindows() && !source.Immediat)
            {
                TenirDansEcran(true);
                PremiereOuverture(() => TenirDansEcran(true));
                ScalingChanged += (s, e) => TenirDansEcran(false);
                try { Screens.Changed += (s, e) => TenirDansEcran(true); } catch { }
            }
            Closing += (s, e) => SurFermeture(e);
            Construire();
            Horloge.Fenetre = this;
            Action surLicence = () => Avalonia.Threading.Dispatcher.UIThread.Post(ActualiserPremium);
            Licence.Change += surLicence;
            Closed += (s, e) => Licence.Change -= surLicence;
            // profil Gamer : raccourci Ctrl+Alt+O de l'overlay en jeu, et suivi des sessions de mode jeu
            PremiereOuverture(() => { try { Overlay5.Initialiser(this); } catch (Exception ex) { JournalDemarrage.Erreur("overlay en jeu", ex); } });
            // 6.0 : la voix repart si elle était allumée (coupée par défaut, le micro n'est pas ouvert)
            PremiereOuverture(() => { try { Voix5.Demarrer(this); } catch (Exception ex) { JournalDemarrage.Erreur("voix", ex); } });
            // Audio jeu : veille de l'Auto Warzone et de la sortie par défaut (rien n'est lu tant que l'outil ne sert pas)
            Opened += (s, e) => { try { AudioJeu5.Demarrer(this); } catch (Exception ex) { JournalDemarrage.Erreur("audio jeu", ex); } };
            // BOOST automatique (Premium, par le gardien) : le bouton BOOST suit la partie, rapport de session à la fin
            Opened += (s, e) => { try { BoostAuto5.Demarrer(this); } catch (Exception ex) { JournalDemarrage.Erreur("boost automatique", ex); } };
            Opened += (s, e) => { try { PresenceDiscord.Demarrer(); } catch (Exception ex) { JournalDemarrage.Erreur("statut Discord", ex); } };
            Activated += (s, e) => Horloge.Pause(false);
            // retour dans Velox après Sécurité Windows, une page de pilote… : bilan recalculé si on est à l'accueil
            Activated += (s, e) => { if (BilanPerime && PageActive == "Accueil" && !Simulation) ActualiserBilan(); };
            Deactivated += (s, e) => Horloge.Pause(true);
            PropertyChanged += (s, e) => { if (e.Property == WindowStateProperty) { Horloge.Pause(WindowState == WindowState.Minimized); Endormir(WindowState == WindowState.Minimized || EnFond || couverte); } };
            PremiereOuverture(() => { if (!source.Immediat) { try { FenetreCouverte5.Surveiller(this); } catch (Exception ex) { JournalDemarrage.Erreur("fenêtre couverte", ex); } } });
            // comme la version 4 : les durées de démarrage et la santé des disques lues par le moteur sont gardées
            // pour l'enquêteur et la santé prédictive
            Moteur.Donnees += (cle, v) =>
            {
                try { if (cle == "demarrage") Enqueteur.EnregistrerDemarrages(v); else if (cle == "disques") Sante.EnregistrerDisques(v); }
                catch (Exception ex) { JournalDemarrage.Erreur("données du moteur « " + cle + " » (version 5)", ex); }
            };
        }

        /// <summary>Fait « a » à la première ouverture de la fenêtre seulement. Avalonia redéclenche « Opened » à chaque fois que
        /// la fenêtre cachée (Velox en fond) est remontrée : la demande du lancement était rejouée (page, outil, question d'une
        /// action), et l'écoute des commandes et la recherche de mise à jour s'ajoutaient en double à chaque retour.</summary>
        internal void PremiereOuverture(Action a)
        {
            EventHandler h = null;
            h = (s, e) => { Opened -= h; a(); };
            Opened += h;
        }

        private static string PastillePremium { get { return Licence.Premium && !Licence.EnEssai ? "" : "PRO"; } }

        private static string SousPremium
        {
            get { return Langue.T(!Licence.Premium ? "Entends les pas ennemis, et bien plus." : Licence.EnEssai ? "Ton essai gratuit." : "Ton espace membre."); }
        }

        /// <summary>Licence activée, retirée ou finie : la pastille « PRO » du menu et le sous-titre de Premium suivent.</summary>
        private void ActualiserPremium()
        {
            foreach (var cle in new[] { "Premium", "Audio" })
            {
                ElementMenu e;
                if (menu.TryGetValue(cle, out e) && e.Pastille != PastillePremium) { e.Pastille = PastillePremium; e.InvalidateVisual(); }
            }
            var r = Rubriques.FirstOrDefault(x => x.Cle == "Premium");
            if (r == null) return;
            r.Sous = SousPremium;
            if (PageActive == "Premium" && !ModeSimple && sousTitre != null) sousTitre.Text = r.Sous;
        }

        private void DefinirRubriques()
        {
            Rubriques.Add(new Rubrique { Cle = "Accueil", Nom = Langue.T("Accueil"), Sous = Langue.T("L'état de ton PC en un coup d'œil."), Page = () => new PageAccueil(this) });
            Rubriques.Add(new Rubrique { Cle = "Nettoyer", Nom = Langue.T("Nettoyer"), Sous = Langue.T("Libère de l'espace sans toucher à tes documents."), Page = () => PageNettoyer.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Accelerer", Nom = Langue.T("Accélérer"), Sous = Langue.T("Démarrage, jeux, pilotes et applications."), Page = () => PageAccelerer.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Proteger", Nom = Langue.T("Protéger"), Sous = Langue.T("Antivirus, bouclier anti-arnaque, sauvegarde et confidentialité."), Page = () => PageProteger.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Outils", Nom = Langue.T("Outils"), Sous = Langue.T("Matériel, plein potentiel, réseau et aide à distance."), Page = () => PageOutils.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Premium", Nom = Langue.T("Premium"), Sous = SousPremium, Page = () => new PagePremium5(this) });
            Rubriques.Add(new Rubrique { Cle = "Audio", Nom = Langue.T("Studio son"), Sous = Langue.T("Studio son : entends chaque pas dans tes jeux."), Page = () => AudioJeu5.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "FondEcran", Nom = Langue.T("Fond d'écran"), Sous = Langue.T("Ta planète vivante, derrière tes icônes."), Page = () => Planete5.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Assistance", Nom = Langue.T("Aide"), Sous = Langue.T("Un souci ? Velox vérifie ton PC et te dit quoi faire."), Page = () => Depannage5.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "MisesAJour", Nom = Langue.T("Mises à jour"), Sous = Langue.T("Version installée et nouveautés."), EnBas = true, Page = () => RubriqueMisesAJour.Creer(this) });
            Rubriques.Add(new Rubrique { Cle = "Historique", Nom = Langue.T("Historique"), Sous = Langue.T("Tout ce que Velox a fait, et l'annulation."), EnBas = true, Page = () => new PageHistorique5(this) });
            Rubriques.Add(new Rubrique { Cle = "Reglages", Nom = Langue.T("Réglages"), Sous = Langue.T("Apparence, langue, profil et informations."), EnBas = true, Page = () => PageReglages5.Creer(this) });
        }

        // ------------------------------------------------------------ construction (refaite à chaque changement de thème)
        private void Construire()
        {
            Habillage.HabillerChamps(Resources);
            var P = Habillage.P;
            Background = Habillage.Pinceau(P.Fond);
            // mode simple : pas de menu, un seul écran à trois gros boutons
            var racine = new Grid { ColumnDefinitions = new ColumnDefinitions(ModeSimple ? "0,*" : "220,*") };
            var barreMenu = BarreDeMenu();
            ZoneMenu = barreMenu;
            barreMenu.IsVisible = !ModeSimple;
            racine.Children.Add(barreMenu);
            var droite = new DockPanel { LastChildFill = true };
            Grid.SetColumn(droite, 1);
            var entete = EnTete(); DockPanel.SetDock(entete, Dock.Top); droite.Children.Add(entete);
            var barreEtat = BarreEtat(); DockPanel.SetDock(barreEtat, Dock.Bottom); droite.Children.Add(barreEtat);
            panneauAction = new PanneauAction(this, Moteur) { IsVisible = panneauVisible };
            DockPanel.SetDock(panneauAction, Dock.Bottom); droite.Children.Add(panneauAction);
            contenu = new TransitioningContentControl { PageTransition = Habillage.Animations ? new CrossFade(TimeSpan.FromMilliseconds(180)) : null };
            // HUD : trait lumineux qui balaie la page à chaque changement de rubrique
            balayage = new BalayageHud { IsHitTestVisible = false, IsVisible = false };
            droite.Children.Add(new Panel { Children = { contenu, balayage } });
            racine.Children.Add(droite);
            // calque des questions (par-dessus tout, caché tant qu'aucune question n'est posée)
            // style ou thème changé par Ctrl+K au-dessus d'une fenêtre ouverte : elle se ferme proprement (ses minuteries aussi)
            if (calqueDialogue != null) foreach (var ouverte in calqueDialogue.Children.OfType<FenetreInterieure>().ToList()) ouverte.Fermer();
            calqueDialogue = new Panel { IsVisible = false };
            var fond = new Panel();
            if (Habillage.Hud) fond.Children.Add(new GrilleFond { IsHitTestVisible = false });   // grille holographique derrière les pages
            fond.Children.Add(racine); fond.Children.Add(calqueDialogue);
            Content = fond;
            AjusterMarges();
            Afficher(PageActive, false);
        }

        private Control BarreDeMenu()
        {
            var A = Habillage.P.AccentBarre;
            var barre = new Border { Background = Habillage.Pinceau(Habillage.P.Barre), BorderBrush = Habillage.Pinceau(A, 46), BorderThickness = new Thickness(0, 0, 1, 0) };
            var grille = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
            // logo et nom
            var tete = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 22, 0, 18), Spacing = 10 };
            try { tete.Children.Add(new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://Velox/Assets/logo.png"))), Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center }); } catch { }
            var noms = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            noms.Children.Add(new TextBlock { Text = Habillage.Hud || Habillage.Arrondi ? "VELOX" : "Velox", FontFamily = Habillage.Affichage, FontSize = 17, FontWeight = Habillage.Hud ? FontWeight.Bold : FontWeight.SemiBold, Foreground = Brushes.White });
            string version = Installation5.Apercu ? Langue.T("Version 5.0 · aperçu") : Langue.T("Version") + " " + Appli.Version;
            if (Habillage.Hud && !Installation5.Apercu) version = "v" + Appli.Version + (Habillage.Gamer ? " · " + Langue.T("MODE GAMER") : "");
            if (Habillage.Arrondi && !Installation5.Apercu) version = "v" + Appli.Version + (Habillage.Gamer ? " · " + Langue.T("mode gamer") : "");
            noms.Children.Add(new TextBlock { Text = Habillage.Hud ? version.ToUpper(Langue.Culture) : version, FontFamily = Habillage.Hud ? Habillage.Console : Habillage.Corps, FontSize = Habillage.Hud ? 10.5 : 11, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150, Foreground = Habillage.Pinceau(Habillage.Hud ? Color.FromRgb(111, 168, 188) : Color.FromRgb(138, 160, 180)) });
            tete.Children.Add(noms);
            // le haut de la barre de menu (logo) sert aussi à déplacer la fenêtre ; une bande transparente couvre la marge
            var poignee = new Panel { Background = Brushes.Transparent, Children = { tete } };
            PoigneeDeplacement(poignee);
            grille.Children.Add(poignee);
            // menu principal et groupe du bas
            var haut = new StackPanel { Spacing = 2 };
            var bas = new StackPanel { Spacing = 1, Margin = new Thickness(0, 0, 0, 16) };
            // profils d'utilisation, choisis en un clic sans passer par Réglages
            if (!Installation5.Apercu) bas.Children.Add(Profils5.Barre(this));
            if (Habillage.Hud) bas.Children.Add(new TextBlock { Text = "// " + Langue.T("SYSTÈME"), FontFamily = Habillage.Console, FontSize = 10.5, Foreground = Habillage.Pinceau(Color.FromRgb(79, 127, 146)), Margin = new Thickness(31, 0, 0, 6) });
            menu.Clear();
            int n = 0;
            foreach (var r in Rubriques)
            {
                var e = new ElementMenu(r.Cle, r.Nom, r.EnBas ? 0 : ++n, Habillage.Arrondi ? (r.EnBas ? 36 : 50) : r.EnBas ? 36 : 42) { Margin = new Thickness(Habillage.Arrondi ? 2 : 5, 0, 0, 0) };
                if (r.Cle == "Premium" || r.Cle == "Audio") e.Pastille = PastillePremium;
                e.Clic += x => Afficher(x.Cle, true);
                menu[r.Cle] = e;
                (r.EnBas ? bas : haut).Children.Add(e);
            }
            // fenêtre basse : les rubriques se resserrent pour ne jamais passer sous les profils ; en dernier recours, elles défilent
            var defile = new ScrollViewer { Content = haut, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            double pleine = Habillage.Arrondi ? 50 : 42;
            defile.SizeChanged += (s, e) =>
            {
                double h = HauteurRubrique(e.NewSize.Height, haut.Children.Count, haut.Spacing, pleine);
                foreach (var x in haut.Children) if (x.Height != h) x.Height = h;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => PlacerIndicateur(false), Avalonia.Threading.DispatcherPriority.Background);
            };
            Grid.SetRow(defile, 1); Grid.SetRow(bas, 2);
            grille.Children.Add(defile); grille.Children.Add(bas);
            // indicateur lumineux de la rubrique active (bande de gauche), qui glisse
            calqueIndicateur = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(calqueIndicateur, 3);
            indicateur = new Border { Width = 6, Height = 34, RenderTransform = positionIndicateur, Opacity = 0, Background = Habillage.Pinceau(A, 45), IsVisible = !Habillage.Hud && !Habillage.Arrondi };
            indicateur.Child = new Border { Width = 3, Height = 28, CornerRadius = new CornerRadius(1.5), Background = Habillage.Pinceau(A), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            calqueIndicateur.Children.Add(indicateur);
            grille.Children.Add(calqueIndicateur);
            barre.Child = grille;
            barre.LayoutUpdated += (s, e) => { if (indicateur.Opacity == 0) PlacerIndicateur(false); };
            return barre;
        }

        /// <summary>Hauteur d'une rubrique du menu pour que toutes tiennent dans la place donnée (jamais sous 34).</summary>
        internal static double HauteurRubrique(double place, int nombre, double espace, double pleine)
        {
            if (nombre <= 0) return pleine;
            return Math.Max(34, Math.Min(pleine, Math.Floor((place - espace * (nombre - 1)) / nombre)));
        }

        private Icone5 iconeEntete;

        private Control EnTete()
        {
            iconeEntete = null;
            var P = Habillage.P;
            var cadre = new Grid { Height = 78, RowDefinitions = new RowDefinitions("*,Auto") };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(28, 10, 24, 0) };
            var textes = new StackPanel();
            titre = new TextBlock { Text = "", FontFamily = Habillage.Affichage, FontSize = 26, FontWeight = FontWeight.SemiBold, Foreground = Habillage.Pinceau(P.Texte), LetterSpacing = Habillage.Hud ? 1 : 0 };
            numeroRubrique = new TextBlock { Text = "", FontFamily = Habillage.Console, FontSize = 12, Foreground = Habillage.Pinceau(P.Accent), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 0), IsVisible = Habillage.Hud };
            sousTitre = new TextBlock { Text = "", FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), TextTrimming = TextTrimming.CharacterEllipsis };
            // texte complet au survol (une traduction plus longue peut être coupée par la recherche)
            sousTitre.PropertyChanged += (o, e) => { if (e.Property == TextBlock.TextProperty) ToolTip.SetTip(sousTitre, string.IsNullOrEmpty(sousTitre.Text) ? null : sousTitre.Text); };
            if (Habillage.Hud)
            {
                numeroRubrique.Margin = new Thickness(0, 6, 0, 0); numeroRubrique.FontSize = 10.5; numeroRubrique.LetterSpacing = 1.5;
                numeroRubrique.Foreground = Habillage.Pinceau(P.Accent, 190);
                titre.FontSize = 24;
                textes.Children.Add(numeroRubrique); textes.Children.Add(titre);
                sousTitre.IsVisible = false;
                textes.Children.Add(sousTitre);
            }
            else { textes.Children.Add(titre); textes.Children.Add(sousTitre); }
            if (Habillage.Arrondi)
            {
                // style arrondi : icône de la rubrique dans une case, à gauche du titre
                titre.FontSize = 23; titre.FontWeight = FontWeight.SemiBold;
                iconeEntete = new Icone5 { Width = 22, Height = 22, Couleur = P.Texte, Epaisseur = 1.8 };
                var caseIcone = new Border
                {
                    Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = Habillage.Pinceau(P.Carte), BorderBrush = Habillage.Pinceau(P.Bordure), BorderThickness = new Thickness(1),
                    Child = iconeEntete, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0),
                };
                textes.VerticalAlignment = VerticalAlignment.Center;
                // grille (et non pile horizontale) : le sous-titre se coupe avec « … » au lieu de passer sous la recherche
                var gTitre = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 0, 14, 0) };
                Grid.SetColumn(textes, 1); gTitre.Children.Add(caseIcone); gTitre.Children.Add(textes);
                g.Children.Add(gTitre);
            }
            else g.Children.Add(textes);
            var droite = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
            var recherche = new Cadre5
            {
                Width = 250, Height = 38, Coupe = 10, CornerRadius = new CornerRadius(Habillage.Arrondi ? 14 : 3), Background = Habillage.Pinceau(Habillage.Hud && P.Sombre ? Habillage.Alpha(P.Accent, 14) : P.Carte),
                BorderBrush = Habillage.Pinceau(Habillage.Hud && P.Sombre ? Habillage.Alpha(P.Accent, 75) : P.Bordure), BorderThickness = new Thickness(1),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(12, 0, 8, 0),
                    Children =
                    {
                        new TextBlock { Text = "Que veux-tu faire ?", FontFamily = Habillage.Corps, FontSize = 13, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center },
                        Pastille("Ctrl+K", 1),
                    },
                },
            };
            recherche.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
            ZoneRecherche = recherche;
            recherche.PointerReleased += (s, e) => OuvrirPalette();
            recherche.IsVisible = !ModeSimple;
            // petite fenêtre : la recherche se resserre pour laisser le titre de la page entier
            g.SizeChanged += (s, e) =>
            {
                bool serre = e.NewSize.Width < 780;
                if (recherche.Width == (serre ? 160 : 250)) return;
                recherche.Width = serre ? 160 : 250;
                ((Grid)recherche.Child).Children[1].IsVisible = !serre;   // « Ctrl+K » : rappelé dans les Réglages et l'Aide
            };
            droite.Children.Add(recherche);
            var bTheme = new BoutonNoyau("", false, 38, 38) { Icone = P.Sombre ? "soleil" : "lune" };
            ToolTip.SetTip(bTheme, P.Sombre ? "Passer en thème clair" : "Passer en thème sombre");
            bTheme.Clic += () => { ChangerTheme(!Habillage.P.Sombre); EnregistrerReglage(r => r.Theme = Habillage.P.Sombre ? "Sombre" : "Clair"); };
            droite.Children.Add(bTheme);
            if (!ModeSimple) droite.Children.Add(PastilleSimulation());
            // boutons de la fenêtre (il n'y a plus de barre de titre Windows)
            var bReduire = new BoutonFenetre("reduire") { VerticalAlignment = VerticalAlignment.Center };
            bReduire.Clic += () => WindowState = WindowState.Minimized;
            bAgrandir = new BoutonFenetre("agrandir") { VerticalAlignment = VerticalAlignment.Center, Agrandie = WindowState == WindowState.Maximized };
            bAgrandir.Clic += () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            var bQuitter = new BoutonFenetre("quitter") { VerticalAlignment = VerticalAlignment.Center };
            bQuitter.Clic += () => Close();
            droite.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 0, -10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { bReduire, bAgrandir, bQuitter } });
            Grid.SetColumn(droite, 1);
            g.Children.Add(droite);
            cadre.Children.Add(g);
            cadre.Background = Brushes.Transparent;   // tout l'en-tête reçoit le pointeur, même entre les textes
            PoigneeDeplacement(cadre);
            // trait du bas et lumière qui le parcourt au changement de rubrique
            ligneEntete = new Panel { Height = 2, ClipToBounds = true, IsVisible = !Habillage.Arrondi || Habillage.Gamer };
            ligneEntete.Children.Add(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom, Background = Habillage.Pinceau(P.Accent, P.Sombre ? 40 : 60) });
            if (ambianceRgb != null) { Horloge.RetirerAmbiance(ambianceRgb); ambianceRgb = null; }
            if (Habillage.Gamer)
            {
                // ligne RGB : les couleurs glissent doucement (un tour en 6 secondes), comme l'éclairage d'un PC gamer
                var arrets = new GradientStops();
                for (int k = 0; k <= 6; k++) arrets.Add(new GradientStop(Habillage.Rgb(k / 6.0), k / 6.0));
                var degrade = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative), GradientStops = arrets };
                ligneEntete.Children.Add(new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, Background = degrade, Opacity = P.Sombre ? 0.9 : 0.75 });
                long derniere = -1000;
                ambianceRgb = ms =>
                {
                    if (ms - derniere < 30) return;   // 30 images par seconde suffisent pour un dégradé qui glisse
                    derniere = ms;
                    double d = (ms % 6000) / 6000.0;
                    for (int k = 0; k < arrets.Count; k++) arrets[k].Color = Habillage.Rgb(k / 6.0 - d);
                };
                Horloge.Ambiance(ambianceRgb);
            }
            lumiere = new Border
            {
                Width = 320, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = positionLumiere,
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Habillage.Alpha(P.Accent, 0), 0), new GradientStop(Habillage.Alpha(P.Accent, 230), 0.7), new GradientStop(Habillage.Alpha(P.Accent, 0), 1) },
                },
            };
            ligneEntete.Children.Add(lumiere);
            Grid.SetRow(ligneEntete, 1);
            cadre.Children.Add(ligneEntete);
            return cadre;
        }

        /// <summary>Fond de la fenêtre (rebâti à chaque thème) : rentré quand la fenêtre agrandie déborde de l'écran.</summary>
        // ------------------------------------------------------------ fenêtre retenue, Velox en fond

        /// <summary>La fenêtre retient sa taille, sa position et sa rubrique (jamais pendant les essais ni sous Linux).</summary>
        private readonly bool Retenir;
        /// <summary>Le prochain Close() ferme vraiment Velox (menu de l'icône « Quitter Velox »).</summary>
        private bool quitterVraiment;
        private TrayIcon icone;
        /// <summary>Dernière taille et position de la fenêtre non agrandie (une fenêtre agrandie rouvre à sa taille d'avant).</summary>
        private double largeurNormale, hauteurNormale;
        private PixelPoint positionNormale;
        private bool normaleConnue;
        /// <summary>Velox tourne en fond : fenêtre cachée, icône près de l'horloge.</summary>
        public bool EnFond { get; private set; }

        private void RetablirFenetre()
        {
            var et = EtatFenetre.Lire();
            if (et.TailleConnue) { Width = et.Largeur; Height = et.Hauteur; }
            try
            {
                var ecrans = Screens;
                double k = ecrans != null && ecrans.Primary != null ? ecrans.Primary.Scaling : 1;
                if (et.TailleConnue && ecrans != null && EtatFenetre.PositionVisible(et.X, et.Y, (int)(et.Largeur * k),
                    ecrans.All.Select(e => new[] { e.WorkingArea.X, e.WorkingArea.Y, e.WorkingArea.Width, e.WorkingArea.Height })))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Position = new PixelPoint(et.X, et.Y);
                }
                else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            catch { WindowStartupLocation = WindowStartupLocation.CenterScreen; }
            if (et.Agrandie) WindowState = WindowState.Maximized;
            if (et.Page != "" && Rubriques.Any(r => r.Cle == et.Page)) PageActive = et.Page;
            // taille et position « normales » suivies pendant que la fenêtre n'est ni agrandie ni réduite
            PositionChanged += (s, e) => NoterNormale();
            PropertyChanged += (s, e) => { if (e.Property == BoundsProperty) NoterNormale(); };
        }

        /// <summary>Petit écran ou zoom de Windows (1366 × 768, portable 1080p à 150 %) : la fenêtre de 1240 × 800 y dépassait en haut et
        /// en bas, avec les boutons « réduire » et « quitter » hors de l'écran. Elle prend au plus la zone libre de son écran.</summary>
        private void TenirDansEcran(bool taille)
        {
            try
            {
                var ecran = (IsVisible ? Screens.ScreenFromWindow(this) : WindowStartupLocation == WindowStartupLocation.Manual ? Screens.ScreenFromPoint(Position) : null) ?? Screens.Primary;
                if (ecran == null || ecran.Scaling <= 0) return;
                double l = ecran.WorkingArea.Width / ecran.Scaling, h = ecran.WorkingArea.Height / ecran.Scaling;
                if (l < 300 || h < 300) return;
                MinWidth = Math.Min(EtatFenetre.LargeurMin, l); MinHeight = Math.Min(EtatFenetre.HauteurMin, h);
                if (!taille || WindowState != WindowState.Normal) return;
                bool reduite = false;
                if (Width > l) { Width = l; reduite = true; }
                if (Height > h) { Height = h; reduite = true; }
                // déjà affichée (écran changé, station d'accueil débranchée) : l'en-tête reste sur l'écran
                if (reduite && IsVisible) Position = new PixelPoint(ecran.WorkingArea.X + (int)((l - Width) * ecran.Scaling / 2), ecran.WorkingArea.Y + (int)((h - Height) * ecran.Scaling / 2));
            }
            catch (Exception ex) { JournalDemarrage.Erreur("fenêtre (taille de l'écran)", ex); }
        }

        private void NoterNormale()
        {
            if (WindowState != WindowState.Normal || !IsVisible) return;
            largeurNormale = Bounds.Width; hauteurNormale = Bounds.Height; positionNormale = Position; normaleConnue = true;
        }

        private void RetenirFenetre()
        {
            if (!Retenir) return;
            try
            {
                NoterNormale();
                bool agrandie = WindowState == WindowState.Maximized;
                string page = ModeSimple ? "" : PageActive == "Accueil" ? "" : PageActive;
                EtatFenetre.Modifier(x =>
                {
                    if (normaleConnue && largeurNormale >= EtatFenetre.LargeurMin && hauteurNormale >= EtatFenetre.HauteurMin)
                    { x.X = positionNormale.X; x.Y = positionNormale.Y; x.Largeur = largeurNormale; x.Hauteur = hauteurNormale; }
                    x.Agrandie = agrandie; x.Page = page;
                });
            }
            catch (Exception ex) { JournalDemarrage.Erreur("fenêtre (état retenu)", ex); }
        }

        /// <summary>Des raccourcis en jeu ne marchent que Velox ouvert : Ctrl+Alt+F6 à F10 (Studio son), Ctrl+Alt+O (overlay).</summary>
        private static bool RaccourcisEnJeu { get { return RaccourcisAudio.Actifs || Overlay5.RaccourciActif || Voix5.Active; } }

        private void SurFermeture(WindowClosingEventArgs e)
        {
            RetenirFenetre();
            if (quitterVraiment || !Retenir || e.CloseReason != WindowCloseReason.WindowClosing || !RaccourcisEnJeu) return;
            var et = EtatFenetre.Lire();
            if (!et.FondALaFermeture) return;
            e.Cancel = true;
            MettreEnFond(!et.FondExplique);
        }

        /// <summary>Cache la fenêtre : Velox continue en fond (raccourcis, overlay, Auto jeux), une icône près de l'horloge
        /// le ramène. Relancer Velox le ramène aussi.</summary>
        private void MettreEnFond(bool expliquer)
        {
            EnFond = true;
            MontrerIcone(true);
            Hide();
            Horloge.Pause(true);
            Endormir(true);
            if (expliquer)
            {
                EtatFenetre.Modifier(x => x.FondExplique = true);
                BulleAudio.Montrer(Langue.T("VELOX RESTE EN FOND"), Langue.T("raccourcis actifs · icône près de l'horloge"), true);
            }
            JournalDemarrage.Noter("Fenêtre fermée avec des raccourcis en jeu actifs : Velox reste en fond (icône près de l'horloge).");
        }

        /// <summary>Remet la fenêtre à l'écran (icône près de l'horloge, nouveau lancement de Velox, gardien).</summary>
        public void Ramener()
        {
            EnFond = false;
            MontrerIcone(false);
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Horloge.Pause(false);
            couverte = false;
            Endormir(WindowState == WindowState.Minimized);
        }

        private void QuitterVraiment()
        {
            quitterVraiment = true;
            MontrerIcone(false);
            Close();
        }

        private void MontrerIcone(bool oui)
        {
            try
            {
                if (icone == null)
                {
                    if (!oui) return;
                    var menuIcone = new NativeMenu();
                    var ouvrir = new NativeMenuItem(Langue.T("Ouvrir Velox"));
                    ouvrir.Click += (s, e) => Ramener();
                    var quitter = new NativeMenuItem(Langue.T("Quitter Velox"));
                    quitter.Click += (s, e) => QuitterVraiment();
                    menuIcone.Items.Add(ouvrir);
                    menuIcone.Items.Add(new NativeMenuItemSeparator());
                    menuIcone.Items.Add(quitter);
                    icone = new TrayIcon { Icon = Icon, ToolTipText = Langue.T("Velox (en fond : raccourcis en jeu actifs)"), Menu = menuIcone };
                    icone.Clicked += (s, e) => Ramener();
                    TrayIcon.SetIcons(Application.Current, new TrayIcons { icone });
                }
                icone.IsVisible = oui;
            }
            catch (Exception ex) { JournalDemarrage.Erreur("icône près de l'horloge", ex); }
        }

        private BoutonFenetre bAgrandir;

        private void AjusterMarges()
        {
            if (bAgrandir != null) bAgrandir.Agrandie = WindowState == WindowState.Maximized;
            if (Content is Control c) c.Margin = WindowState == WindowState.Maximized ? OffScreenMargin : default;
        }

        /// <summary>Tirer la zone (bouton gauche) déplace la fenêtre ; un double-clic l'agrandit ou la rétablit.
        /// Les boutons, la recherche et la pastille du mode gardent leur clic : ils traitent l'appui eux-mêmes
        /// ou sont repérés à leur curseur en forme de main.</summary>
        private void PoigneeDeplacement(Control zone)
        {
            zone.PointerPressed += (s, e) =>
            {
                if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                for (var v = e.Source as Visual; v != null && v != zone; v = v.GetVisualParent())
                    if (v is Avalonia.Input.InputElement ie && ie.Cursor != null) return;   // élément cliquable (curseur main)
                if (e.ClickCount == 2)
                {
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                    e.Handled = true;
                    return;
                }
                try { BeginMoveDrag(e); e.Handled = true; } catch { }
            };
        }

        private static Control Pastille(string texte, int colonne)
        {
            var P = Habillage.P;
            var b = new Border
            {
                Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(Habillage.Arrondi ? 7 : 2), Background = Habillage.Pinceau(P.Bordure, 160), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = texte, FontFamily = Habillage.Console, FontSize = 11, Foreground = Habillage.Pinceau(P.Discret) },
            };
            Grid.SetColumn(b, colonne);
            return b;
        }

        private Control PastilleSimulation()
        {
            var P = Habillage.P;
            var point = new Border { Width = 8, Height = 8, CornerRadius = Habillage.Rayon(4), Background = Habillage.Pinceau(Simulation ? P.Orange : P.Vert), VerticalAlignment = VerticalAlignment.Center };
            bool hud = Habillage.Hud;
            string libelle = Langue.T(Simulation ? "Simulation : rien n'est modifié" : "Mode réel");
            var texte = new TextBlock { Text = hud ? libelle.ToUpper(Langue.Culture) : libelle, FontFamily = hud ? Habillage.Console : Habillage.Corps, FontSize = hud ? 11.5 : 13, Foreground = Habillage.Pinceau(hud ? (Simulation ? P.Orange : P.Vert) : P.Texte), VerticalAlignment = VerticalAlignment.Center };
            if (hud) point.BoxShadow = BoxShadows.Parse("0 0 8 0 " + (Simulation ? P.Orange : P.Vert).ToString());
            var b = new Border
            {
                Height = 38, Padding = new Thickness(14, 0), CornerRadius = new CornerRadius(hud ? 0 : 19), BorderThickness = new Thickness(1),
                BorderBrush = Habillage.Pinceau(Simulation ? P.Orange : hud || Habillage.Arrondi ? P.Vert : P.Bordure, Simulation ? 150 : hud ? 120 : Habillage.Arrondi ? 110 : 255),
                Background = Habillage.Pinceau(Simulation ? P.Orange : hud || Habillage.Arrondi ? P.Vert : P.Carte, Simulation ? 22 : hud ? 14 : Habillage.Arrondi ? 22 : 255),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { point, texte } },
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            };
            ToolTip.SetTip(b, Langue.T(Simulation ? "Simulation : tu vois ce qui serait fait, rien n'est modifié. Clique pour revenir en mode réel."
                : "Velox agit pour de vrai. Clique pour passer en simulation : tu vois ce qui serait fait, rien n'est modifié."));
            b.PointerReleased += (s, e) =>
            {
                if (Simulation) { Simulation = false; Construire(); return; }
                // un clic par erreur ne doit plus arrêter Velox sans le dire : un nettoyage ne libérait alors plus rien
                Demander("Passer en simulation ?", "En simulation, Velox montre ce qu'il ferait, sans rien modifier : un nettoyage ne libère rien. Pour revenir en mode réel, clique de nouveau sur ce bouton.",
                    "Passer en simulation", "Rester en mode réel", oui => { if (oui) { Simulation = true; Construire(); } });
            };
            return b;
        }

        private Control BarreEtat()
        {
            var P = Habillage.P;
            if (Habillage.Hud) return BarreEtatHud();
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 44, Margin = new Thickness(18, 0, 14, 0) };
            statut = new TextBlock { Text = Simulation ? "Mode simulation : rien n'est modifié tant que tu ne passes pas en mode réel." : "Prêt.", FontFamily = Habillage.Hud ? Habillage.Console : Habillage.Corps, FontSize = Habillage.Hud ? 12 : 13, Foreground = Habillage.Pinceau(Simulation ? P.Orange : P.Discret), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            g.Children.Add(statut);
            var b = new BoutonNoyau("Afficher les détails", false, 160, 30) { TaillePolice = 13, VerticalAlignment = VerticalAlignment.Center };
            // la dernière action (panneau du bas) ; sans action depuis l'ouverture : le dossier des journaux
            b.Clic += () =>
            {
                if (Moteur.Lignes.Count > 0 || Moteur.EnCours) { MontrerPanneauAction(); return; }
                Demander("Aucune action depuis l'ouverture", "Le détail de chaque nettoyage et de chaque bilan est enregistré dans Documents\\Velox (gardé 60 jours).", "Ouvrir le dossier", "Fermer", oui =>
                {
                    if (oui) { try { Chemins.CreerDonnees(); Programmes.Ouvrir(Chemins.Donnees); } catch { } }
                });
            };
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return new Border { Background = Habillage.Pinceau(Habillage.Arrondi ? P.Fond : P.Sombre ? (Habillage.Hud ? Color.FromRgb(4, 9, 14) : Color.FromRgb(8, 13, 24)) : Color.FromRgb(246, 249, 251)), BorderBrush = Habillage.Pinceau(Habillage.Hud && P.Sombre ? Habillage.Alpha(P.Accent, 36) : P.Bordure), BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
        }

        /// <summary>HUD : « ● PRÊT », le matériel du PC, et « DÉTAILS ▸ », en petites capitales.</summary>
        private Control BarreEtatHud()
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Height = 36, Margin = new Thickness(24, 0, 14, 0) };
            var point = new Border { Width = 7, Height = 7, CornerRadius = Habillage.Rayon(4), Background = Habillage.Pinceau(Simulation ? P.Orange : P.Vert), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            g.Children.Add(point);
            statut = new TextBlock { FontFamily = Habillage.Console, FontSize = 11, LetterSpacing = 1, Foreground = Habillage.Pinceau(Simulation ? P.Orange : P.Discret), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(statut, 1); g.Children.Add(statut);
            Statut(Simulation ? "Mode simulation : rien n'est modifié tant que tu ne passes pas en mode réel." : "Prêt.", Simulation);
            var materiel = new TextBlock { Text = MaterielCourt ?? "", FontFamily = Habillage.Console, FontSize = 11, LetterSpacing = 1, Foreground = Habillage.Pinceau(P.Discret), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
            Grid.SetColumn(materiel, 2); g.Children.Add(materiel);
            if (MaterielCourt == null)
            {
                MaterielCourt = "";
                if (Source.Immediat) { MaterielCourt = "RYZEN 7 7800X3D · RX 7900 XTX"; materiel.Text = MaterielCourt; }
                else System.Threading.Tasks.Task.Run(() =>
                {
                    string m = "";
                    try
                    {
                        Func<string, string> court = x => System.Text.RegularExpressions.Regex.Replace(x ?? "", @"\((R|TM|tm)\)|\b(AMD|Intel|NVIDIA|Radeon|GeForce|Core|Processor|CPU|Graphics)\b|\d+-Core|@.*$", "").Trim();
                        string cpu = System.Text.RegularExpressions.Regex.Replace(court(InfosPc.Processeur()), @"\s+", " ");
                        var carte = InfosPc.CarteGraphiquePrincipale();
                        string gpu = carte == null ? "" : System.Text.RegularExpressions.Regex.Replace(court(carte.Nom), @"\s+", " ");
                        m = string.Join(" · ", new[] { cpu, gpu }.Where(x => x != "")).ToUpperInvariant();
                    }
                    catch { }
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => { MaterielCourt = m; materiel.Text = m; });
                });
            }
            var b = new BoutonNoyau("Détails ▸", false, 0, 26) { TaillePolice = 11, Capitales = true, VerticalAlignment = VerticalAlignment.Center };
            b.Clic += () =>
            {
                if (Moteur.Lignes.Count > 0 || Moteur.EnCours) { MontrerPanneauAction(); return; }
                Demander("Aucune action depuis l'ouverture", "Le détail de chaque nettoyage et de chaque bilan est enregistré dans Documents\\Velox (gardé 60 jours).", "Ouvrir le dossier", "Fermer", oui =>
                {
                    if (oui) { try { Chemins.CreerDonnees(); Programmes.Ouvrir(Chemins.Donnees); } catch { } }
                });
            };
            Grid.SetColumn(b, 3); g.Children.Add(b);
            return new Border { Background = Habillage.Pinceau(P.Sombre ? Color.FromRgb(4, 9, 14) : Color.FromRgb(246, 249, 251)), BorderBrush = Habillage.Pinceau(P.Accent, P.Sombre ? 36 : 60), BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
        }

        /// <summary>Processeur et carte graphique, en court (« RYZEN 7 7800X3D · RX 7900 XTX ») ; lu une fois.</summary>
        private static string MaterielCourt;

        // ------------------------------------------------------------ navigation
        /// <summary>Mode simple (débutants) : un seul écran, actions réelles avec question avant chacune (comme la version 4).</summary>
        public bool ModeSimple;

        public void AppliquerModeSimple(bool simple)
        {
            ModeSimple = simple;
            if (simple) Simulation = false;
            EnregistrerReglage(r => r.ModeSimple = simple);
            PageActive = "Accueil";
            Construire();
        }

        /// <summary>La page demandée. Si elle ne peut pas être construite, un message à sa place : Velox reste ouvert.
        /// (contrôle après installation, captures et essais : l'erreur remonte, elle doit être vue)</summary>
        private Control CreerPage(Rubrique r)
        {
            if (Source.Immediat) return r.Page();
            try { return r.Page(); }
            catch (Exception ex)
            {
                JournalDemarrage.Erreur("page « " + r.Cle + " »", ex);
                return new TextBlock
                {
                    Text = Langue.T("Cette page n'a pas pu s'ouvrir. Le reste de Velox marche normalement : demande de l'aide dans la rubrique Aide, l'erreur est notée dans le rapport."),
                    Margin = new Thickness(28, 20), FontFamily = Habillage.Corps, FontSize = 15, Foreground = Habillage.Pinceau(Habillage.P.Orange), TextWrapping = TextWrapping.Wrap,
                };
            }
        }

        public void Afficher(string cle, bool anime)
        {
            if (ModeSimple)
            {
                PageActive = "Accueil";
                titre.Text = Langue.T("Accueil"); sousTitre.Text = Langue.T("Tout ce qu'il faut, en trois boutons.");
                if (iconeEntete != null) { iconeEntete.Cle = "Accueil"; iconeEntete.InvalidateVisual(); }
                PoserPage(new ScrollViewer { Content = new PageSimple5(this), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                return;
            }
            var r = Rubriques.FirstOrDefault(x => x.Cle == cle) ?? Rubriques[0];
            bool change = r.Cle != PageActive || titre.Text == "";
            PageActive = r.Cle;
            foreach (var kv in menu) kv.Value.Actif = kv.Key == r.Cle;
            sousTitre.Text = r.Sous;
            string nom = Habillage.Hud ? r.Nom.ToUpper(Langue.Culture) : r.Nom;
            int rang = Rubriques.Where(x => !x.EnBas).ToList().IndexOf(r);
            if (numeroRubrique != null) numeroRubrique.Text = Langue.T("MODULE") + " " + (rang >= 0 ? (rang + 1).ToString("00") : "00") + " // " + Langue.T(Habillage.Gamer && r.Cle == "Accueil" ? "QG GAMER" : Module(r.Cle)).ToUpper(Langue.Culture);
            if (iconeEntete != null) { iconeEntete.Cle = r.Cle; iconeEntete.InvalidateVisual(); }
            if (anime && change && Habillage.Animations && !Habillage.Arrondi) { Decoder(nom); Balayer(); if (balayage != null) balayage.Lancer(); } else titre.Text = nom;
            PoserPage(new ScrollViewer { Content = CreerPage(r), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            PlacerIndicateur(anime);
            // petit écran : le menu défile, la rubrique ouverte (Ctrl+9, bouton d'une page) reste en vue
            ElementMenu choisi; if (menu.TryGetValue(r.Cle, out choisi)) choisi.BringIntoView();
        }

        // ---- fenêtre cachée ou réduite (en jeu) : la page est mise de côté
        // Avant, la page restait branchée : à la page Studio son, l'écoute du spectre (un 2e processus qui capte le son)
        // et l'affichage en direct (10 images par seconde) tournaient pendant toute la partie, fenêtre cachée près de
        // l'horloge ; à l'accueil, les mesures du PC continuaient toutes les 2 s. Détachée, chaque page arrête d'elle-même
        // ses minuteries ; elle est remise telle quelle au retour (rien n'est reconstruit).
        private Control pageEndormie;
        private bool couverte;

        /// <summary>Un jeu en plein écran recouvre Velox laissé ouvert dessous (ou ne le recouvre plus) : même repos que réduit.</summary>
        internal void Couvrir(bool oui)
        {
            if (oui == couverte) return;
            couverte = oui;
            JournalDemarrage.Noter(oui ? "Velox est sous un jeu en plein écran : la page se met au repos." : "Velox est de nouveau visible : la page reprend.");
            Endormir(WindowState == WindowState.Minimized || EnFond || couverte);
        }

        private bool endormi;

        /// <summary>Vrai tant que la page est mise de côté (fenêtre cachée ou réduite).</summary>
        internal bool Endormi { get { return endormi; } }

        internal void Endormir(bool oui)
        {
            if (oui == endormi || contenu == null) return;
            endormi = oui;
            if (oui) { pageEndormie = contenu.Content as Control; contenu.Content = null; }
            else { var p = pageEndormie; pageEndormie = null; if (p != null) contenu.Content = p; }
        }

        private void PoserPage(Control page)
        {
            if (endormi) pageEndormie = page; else contenu.Content = page;
        }

        private void PlacerIndicateur(bool anime)
        {
            ElementMenu e;
            if (calqueIndicateur == null || !menu.TryGetValue(PageActive, out e)) return;
            var pos = e.TranslatePoint(new Point(0, 0), calqueIndicateur);
            if (!pos.HasValue || e.Bounds.Height <= 0) return;
            double cible = pos.Value.Y + (e.Bounds.Height - indicateur.Height) / 2;
            bool premiere = indicateur.Opacity == 0;
            indicateur.Opacity = 1;
            if (!anime || premiere || !Habillage.Animations) { positionIndicateur.Y = cible; return; }
            double depart = positionIndicateur.Y; long t0 = Horloge.Maintenant;
            Horloge.Lancer(t => { double p = Math.Min(1, (t - t0) / 260.0); positionIndicateur.Y = depart + (cible - depart) * Habillage.Douce(p); return p < 1; });
        }

        /// <summary>HUD : nom du module affiché au-dessus du titre.</summary>
        private static string Module(string cle)
        {
            switch (cle)
            {
                case "Accueil": return "Tableau de bord";
                case "Nettoyer": return "Espace disque";
                case "Accelerer": return "Performances";
                case "Proteger": return "Sécurité";
                case "Outils": return "Diagnostic";
                case "Premium": return "Outils pro";
                case "Audio": return "Studio son";
                case "FondEcran": return "Planète vivante";
                case "Assistance": return "Assistance";
                default: return "Système";
            }
        }

        private static readonly Random hasard = new Random();
        private void Decoder(string texte)
        {
            const string signes = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            long t0 = Horloge.Maintenant;
            Horloge.Lancer(t =>
            {
                double p = Math.Min(1, (t - t0) / 320.0);
                int reveles = (int)Math.Round(texte.Length * Habillage.Douce(p));
                if (p >= 1) { titre.Text = texte; return false; }
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < texte.Length; i++) sb.Append(i < reveles || char.IsWhiteSpace(texte[i]) ? texte[i] : signes[hasard.Next(signes.Length)]);
                titre.Text = sb.ToString();
                return true;
            });
        }

        private void Balayer()
        {
            long t0 = Horloge.Maintenant;
            Horloge.Lancer(t =>
            {
                double p = Math.Min(1, (t - t0) / 700.0), w = Math.Max(400, ligneEntete.Bounds.Width);
                positionLumiere.X = -lumiere.Width + Habillage.Douce(p) * (w + lumiere.Width);
                if (p >= 1) positionLumiere.X = -lumiere.Width;
                return p < 1;
            });
        }

        /// <summary>Couleur de l'interface (Réglages) : « Noyau » pour tous, les autres avec Premium.</summary>
        public void ChangerCouleur(string cle)
        {
            CouleurInterface c = null;
            foreach (var x in Habillage.Couleurs) if (x.Cle == cle) c = x;
            if (c == null) return;
            if (c.Premium && !Licence.Premium) { Achat5.Ouvrir(this); return; }
            EnregistrerReglage(r => r.Accent = c.Cle);
            Habillage.ChoisirCouleur(c.Cle);
            Construire();
        }

        /// <summary>Style de l'interface : « arrondi » (depuis la 5.22), « hud » (5.5 à 5.21) ou « classique ». Enregistré
        /// dans les réglages comme un choix de la personne.</summary>
        public void ChangerStyle(string nom)
        {
            Habillage.ChoisirStyle(nom);
            string n = Habillage.NomStyle;
            EnregistrerReglage(r => { r.Style = n; r.StyleChoisi = true; });
            ChangerTheme(Habillage.P.Sombre);
        }

        public void ChangerTheme(bool sombre)
        {
            Habillage.P = Palette.Pour(sombre);
            if (Application.Current != null) Application.Current.RequestedThemeVariant = sombre ? ThemeVariant.Dark : ThemeVariant.Light;
            Construire();
        }
    }
}
