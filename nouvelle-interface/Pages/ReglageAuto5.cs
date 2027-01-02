// Velox 5.38 : fenêtre et veille du « Réglage automatique » (Premium). Un seul interrupteur ; ensuite, pendant les parties,
// l'Autopilote essaie les réglages qui jouent sur les FPS, le moteur garde des extraits du son, et les réglages du son sont
// comparés une fois le jeu fermé. Tout ce qui est écrit ici a été mesuré ; ce qui ne l'est pas encore est dit.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class ReglageAuto5
    {
        public static bool Actif;
        /// <summary>Allumé dans les réglages : la licence peut n'être confirmée que quelques secondes après l'ouverture.</summary>
        private static bool voulu;
        /// <summary>(captures) données d'exemple : rien n'est lu.</summary>
        public static DonneesReglageAuto Exemple;

        private static FenetrePrincipale principale;
        private static DispatcherTimer veille;
        private static bool enVeille, fpsRefuses;
        private static volatile string jeuOuvert = "", mesureEnCours = "";
        private static CancellationTokenSource arret;
        private static DateTime jeuVu = DateTime.MinValue;
        // casque : ce que Windows dit de la sortie, et ce que la base en fait
        private static string sortie = "", etatCasque = "", nomCasque = "", sortieEchec = ""; private static DateTime echecCasque;
        private static List<CasqueAutoEq> modeles = new List<CasqueAutoEq>();
        private static Action rafraichir;

        // ================================================================ veille

        public static void Demarrer(FenetrePrincipale f)
        {
            if (veille != null) return;
            principale = f;
            try { voulu = ReglageAuto.Lire().Actif; } catch { }
            Actif = voulu && Licence.Premium;
            veille = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            veille.Tick += (s, e) => Veiller(f);
            veille.Start();
            f.Closed += (s, e) => { veille.Stop(); var a = arret; if (a != null) a.Cancel(); };
        }

        private static void Veiller(FenetrePrincipale f)
        {
            if (Autopilote.PlanARendre) Task.Run(() => Autopilote.FinirPlan());
            if (voulu && !enVeille && !Actif && Licence.Premium) { Actif = true; Autopilote5.Regler(f, true); }
            if (voulu && !Licence.Premium && !Licence.Illisible) { FinPremium(f); return; }
            bool autopiloteSeul = !Actif && Autopilote5.Actif;   // l'Autopilote sans le réglage automatique : ses réglages gardés aussi
            if (enVeille || (!Actif && !autopiloteSeul)) return;
            if (!Licence.Premium && Licence.Illisible) return;   // licence pas encore lue : rien ne change
            if (!Licence.Premium || f.Simulation) { var a = arret; if (a != null) a.Cancel(); Task.Run(() => Autopilote.SansMesure("", 0)); return; }
            enVeille = true;
            Task.Run(() =>
            {
                string jeu = ModeJeuAuto.JeuEnCours();
                bool change = (jeu ?? "") != jeuOuvert;
                jeuOuvert = jeu ?? "";
                // réglages déjà gagnants : appliqués même sans les FPS en direct
                if (Autopilote5.Actif && !Fps.DirectActif) Autopilote.SansMesure(jeu != null ? ModeJeuAuto.DernierExe : "", jeu != null ? ModeJeuAuto.DernierPid : 0);
                if (autopiloteSeul) return change;
                if (jeu != null)
                {
                    jeuVu = DateTime.Now;
                    var a = arret; if (a != null) a.Cancel();   // une partie commence : la mesure attendra
                }
                else if ((DateTime.Now - jeuVu).TotalSeconds >= 30)
                {
                    if (mesureEnCours == "") { string m = ReglageAuto.JeuAMesurer(); if (m != null) LancerMesure(f, m); }
                    change |= VerifierCasque(f);
                }
                return change;
            }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                enVeille = false;
                if (t.IsFaulted) JournalDemarrage.Erreur("réglage automatique", t.Exception.InnerException ?? t.Exception);
                else if (t.Result && rafraichir != null) rafraichir();
            }));
        }

        /// <summary>Premium est terminé : tout s'arrête, et les extraits du son ne restent pas sur le PC. Les réglages déjà trouvés
        /// restent notés ; pour s'en resservir plus tard, il faudra le rallumer.</summary>
        private static void FinPremium(FenetrePrincipale f)
        {
            Actif = voulu = false; var a = arret; if (a != null) a.Cancel();
            Autopilote5.Regler(f, false);
            Task.Run(() => { ReglageAuto.Modifier(d => d.Actif = false); ExtraitsSon.Effacer(null); Autopilote.SansMesure("", 0); })
                .ContinueWith(t => { if (t.IsFaulted) { JournalDemarrage.Erreur("réglage automatique, fin de Premium", t.Exception.GetBaseException()); voulu = true; } });
            if (rafraichir != null) rafraichir();
        }

        private static void LancerMesure(FenetrePrincipale f, string jeu)
        {
            mesureEnCours = jeu; var a = arret = new CancellationTokenSource();
            var fil = new Thread(() =>
            {
                SonAuto r = null;
                try { r = ReglageAuto.Mesurer(jeu, a.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { JournalDemarrage.Erreur("réglage automatique, mesure du son", ex); }
                arret = null; mesureEnCours = "";
                Dispatcher.UIThread.Post(() =>
                {
                    if (r != null) f.Statut(Langue.T("Réglage automatique") + " · " + AudioJeu5.NomJeuCle(jeu) + " : " + Phrase(r));
                    if (rafraichir != null) rafraichir();
                });
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Velox mesure du son" };
            fil.Start();
        }

        /// <summary>(hors du fil de l'interface) Le casque derrière la sortie de Windows. Vrai si l'affichage change.</summary>
        private static bool VerifierCasque(FenetrePrincipale f)
        {
            string s; ReglagesAudioJeu r;
            try { if (MoteurSon.Lire().Tournoi) return false; } catch { return false; }   // mode tournoi : plus rien ne change le son
            try { r = AudioJeu.Lire(); s = AudioJeu.NomSortie(MoteurSon.DefautEffectif(AudioJeu.NormaliserGuid(AudioJeu.SortieParDefaut()))) ?? ""; } catch { return false; }
            string avant = sortie + "|" + etatCasque + "|" + nomCasque;
            sortie = s;
            if (r.CalibActive) { etatCasque = "calibre"; nomCasque = r.CalibNom; }
            else if (s == "" || Casques.RequeteDepuisSortie(s) == "") etatCasque = "inconnu";
            else if (r.Moteur == "vm" || !AudioJeu.Present) etatCasque = "apo";
            else if (!avant.StartsWith(s + "|") || etatCasque == "calibre" || etatCasque == "apo" || etatCasque == "" || etatCasque == "reseau")
            {
                if (s == sortieEchec && (DateTime.Now - echecCasque).TotalMinutes < 10) return false;
                try
                {
                    var liste = Casques.Index();
                    var sur = ReglageAuto.CasqueSur(liste, s);
                    if (sur != null && !ReglageAuto.Lire().Casques.Contains(s))
                    {
                        var filtres = Casques.Correction(sur);
                        ReglageAuto.Modifier(d => d.Casques.Add(s));   // une seule fois : si le joueur la retire, elle ne revient pas
                        etatCasque = "calibre"; nomCasque = sur.Nom;
                        Dispatcher.UIThread.Post(() => AudioJeu5.CalibrerCasque(f, sur, filtres));
                    }
                    else { modeles = Casques.Deviner(liste, s, 4); etatCasque = modeles.Count > 0 ? "choix" : "inconnu"; }
                }
                catch { etatCasque = "reseau"; sortieEchec = s; echecCasque = DateTime.Now; }
            }
            return avant != sortie + "|" + etatCasque + "|" + nomCasque;
        }

        /// <summary>
        /// Bouton JOUER : s'il reste des réglages à mesurer sur ce jeu, les FPS en direct démarrent d'abord (Windows demande une
        /// autorisation : avant le jeu, pas par-dessus). Refus ou panne : le jeu se lance quand même, et Velox ne redemande plus
        /// avant sa prochaine ouverture.
        /// </summary>
        public static void AvantJeu(FenetrePrincipale f, Jeu jeu, Action lancer)
        {
            if (!Actif || !Autopilote5.Actif || fpsRefuses || !Licence.Premium || Fps.DirectActif) { lancer(); return; }
            Task.Run(() =>
            {
                string exe = System.IO.Path.GetFileName(jeu.Exe ?? "");
                if (exe == "") return;
                var connu = AudioJeu.JeuDe(exe);
                var essais = Autopilote.Charger().FirstOrDefault(j => j.Jeu.Equals(exe, StringComparison.OrdinalIgnoreCase) || (connu != null && AudioJeu.JeuDe(j.Jeu) == connu));
                if (!Autopilote.ResteAEssayer(essais)) return;
                string err = Fps.DemarrerDirect(t => Dispatcher.UIThread.Post(() => f.Statut(t)));
                if (err != "") { fpsRefuses = true; JournalDemarrage.Noter("Réglage automatique, FPS : " + err); }
            }).ContinueWith(t => Dispatcher.UIThread.Post(lancer));
        }

        // ================================================================ textes

        internal static string NomReglage(MesureSon m)
        {
            var n = MoteurSon.Niveaux.FirstOrDefault(x => x.Item2 == m.Force);
            return Langue.T(m.Style == CompresseurPas.StyleNet ? "Net" : "Puissant") + " " + (n != null ? Langue.T(n.Item1) : m.Force.ToString());
        }

        private static string Db(double v) { return (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.0", Langue.Culture) + " dB"; }

        /// <summary>Le résultat du son en une phrase (traduite).</summary>
        internal static string Phrase(SonAuto s)
        {
            var a = s.Mesures[0]; var c = s.Mesures[s.Choisi];
            if (s.Etat == "change") return Langue.F("{0} remplace {1} : les sons brefs et faibles, comme les pas, ressortent de {2} au lieu de {3}.", NomReglage(c), NomReglage(a), Db(c.Relief), Db(a.Relief));
            if (s.Etat == "annule") return Langue.F("changement annulé, {0} est revenu.", NomReglage(a));
            return Langue.F("ton réglage {0} est gardé : aucun autre ne fait nettement mieux sans abîmer le son.", NomReglage(a));
        }

        /// <summary>Pourquoi ce réglage n'a pas été choisi (traduit), "" pour celui qui l'est.</summary>
        internal static string Raison(SonAuto s, int i)
        {
            if (i == s.Choisi) return Langue.T(s.Etat == "annule" ? "annulé" : "gardé");
            var a = s.Mesures[0]; var m = s.Mesures[i];
            if (i == 0) return Langue.T("avant");
            if (m.Relief - a.Relief < EssaiSon.GainMin) return Langue.T("écart trop faible");
            if (m.Fond > Math.Max(EssaiSon.FondMax, a.Fond + 0.05)) return Langue.T("le fond bouge trop");
            if (m.Tics > a.Tics + 3) return Langue.T("claquements");
            if (m.Remontee < a.Remontee - 3) return Langue.T("pas trop faibles");
            return Langue.T(m.Relief < s.Mesures[s.Choisi].Relief ? "moins bien" : "irrégulier");
        }

        // ================================================================ fenêtre

        public static void Ouvrir(FenetrePrincipale f)
        {
            var s = new StackPanel { Spacing = 14 };
            Remplir(f, s);
            Action moi = () => Remplir(f, s);
            s.AttachedToVisualTree += (o, e) => rafraichir = moi;
            s.DetachedFromVisualTree += (o, e) => { if (rafraichir == moi) rafraichir = null; };
            f.Ouvrir("Réglage automatique", s, 860);
            if (Actif && Exemple == null) Veiller(f);
        }

        private static TextBlock T(string t, double taille, Color c, bool gras = false)
        {
            return new TextBlock { Text = t, FontFamily = gras ? Habillage.Affichage : Habillage.Corps, FontSize = taille, FontWeight = gras ? FontWeight.SemiBold : FontWeight.Normal, Foreground = Habillage.Pinceau(c), TextWrapping = TextWrapping.Wrap };
        }

        private static void Remplir(FenetrePrincipale f, StackPanel s)
        {
            bool exemple = Exemple != null;
            if (exemple) { Montrer(f, s, Exemple, Autopilote.Exemple().Skip(1).ToList(), "", new Dictionary<string, int>()); return; }
            Task.Run(() => Tuple.Create(ReglageAuto.Lire(), Autopilote.Charger(), MoteurPret(), ExtraitsSon.Jeux().ToDictionary(j => j, j => ExtraitsSon.Lister(j).Count)))
                .ContinueWith(t => Dispatcher.UIThread.Post(() => { if (!t.IsFaulted) Montrer(f, s, t.Result.Item1, t.Result.Item2, t.Result.Item3, t.Result.Item4); }));
        }

        /// <summary>Ce qui empêche de mesurer le son (non traduit), ou "".</summary>
        private static string MoteurPret()
        {
            var m = MoteurSon.Lire();
            if (!m.Actif) return "« Pas boostés » est coupé : allume-le dans le Studio son pour que Velox puisse mesurer le son de tes jeux.";
            return m.Tournoi ? "Mode tournoi allumé : le son est verrouillé, Velox attend que tu le coupes." : "";
        }

        private static void Montrer(FenetrePrincipale f, StackPanel s, DonneesReglageAuto d, List<JeuAutopilote> fps, string blocage, Dictionary<string, int> extraits)
        {
            var P = Habillage.P; bool exemple = Exemple != null, actif = exemple || Actif;
            s.Children.Clear();
            s.Children.Add(Premium5.Intro("Joue comme d'habitude. Velox reconnaît ton jeu et ton casque, essaie plusieurs réglages, mesure les FPS et le son, puis garde le meilleur. Si rien ne fait mieux que ton réglage, il ne change rien."));

            var tete = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var etat = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            etat.Children.Add(T(Langue.T(actif ? "Réglage automatique activé" : "Réglage automatique désactivé"), 17, actif ? P.Vert : P.Texte, true));
            if (actif) etat.Children.Add(T(EnCeMoment(exemple), 13.5, P.Discret));
            tete.Children.Add(etat);
            var b = new BoutonNoyau(actif ? "Désactiver" : "Activer", !actif, 0, 42) { TaillePolice = 14, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (!exemple) b.Clic += () => Basculer(f);
            Grid.SetColumn(b, 1); tete.Children.Add(b);
            s.Children.Add(Premium5.Carte(tete, actif ? Habillage.Alpha(P.Vert, 110) : (Color?)null));

            if (actif) s.Children.Add(Casque(f, exemple));

            // un bloc par jeu : ses FPS (par programme) et son son (par jeu reconnu)
            var cles = d.Sons.Select(x => x.Jeu).Concat(extraits.Keys).Concat(fps.Select(j => { var c = AudioJeu.JeuDe(j.Jeu); return c != null ? c.Cle : "?" + j.Jeu; })).Distinct().ToList();
            foreach (string cle in cles)
            {
                var son = d.Sons.FirstOrDefault(x => x.Jeu == cle);
                var pf = fps.Where(j => { var c = AudioJeu.JeuDe(j.Jeu); return (c != null ? c.Cle : "?" + j.Jeu) == cle; }).ToList();
                s.Children.Add(BlocJeu(f, cle, pf, son, extraits.ContainsKey(cle) ? extraits[cle] : 0, blocage, exemple));
            }
            if (cles.Count == 0)
            {
                s.Children.Add(Premium5.Titre("Comment ça se passe"));
                foreach (string t in new[]
                {
                    "Les FPS : lance ton jeu avec le bouton JOUER et accepte l'autorisation de Windows. Velox alterne 3 minutes avec un réglage et 3 minutes sans. Compte au moins 40 minutes de jeu par réglage.",
                    "Le son : avec « Pas boostés » allumé, Velox garde jusqu'à 8 extraits de 20 secondes du son de ton jeu. Une fois le jeu fermé, il compare 6 ou 7 réglages dessus, puis efface les extraits.",
                    "Le casque : si Windows donne son modèle exact, Velox applique sa correction mesurée en laboratoire. Sinon, il te demande.",
                }) s.Children.Add(T(Langue.T(t), 13.5, P.Texte));
                if (actif && blocage != "") s.Children.Add(T(Langue.T(blocage), 13.5, P.Orange));
            }
        }

        private static string EnCeMoment(bool exemple)
        {
            if (exemple) return Langue.T("Lance un jeu : Velox s'occupe du reste.");
            if (mesureEnCours != "") return Langue.F("Mesure du son de {0} en cours, une à deux minutes…", AudioJeu5.NomJeuCle(mesureEnCours));
            bool avec; string r = Autopilote.Etat(out avec);
            if (r != "") return Langue.F("En ce moment : essai « {0} », bloc {1}.", Langue.T(Autopilote5.NomReglage(r)), Langue.T(avec ? "avec" : "sans"));
            if (jeuOuvert != "") return Langue.F("Jeu reconnu : {0}.", jeuOuvert) + (Fps.DirectActif ? "" : " " + Langue.T("Les FPS ne sont pas mesurés pour cette partie : lance le jeu avec JOUER, ou démarre les FPS en direct."));
            return Langue.T("Lance un jeu : Velox s'occupe du reste.");
        }

        private static Control Casque(FenetrePrincipale f, bool exemple)
        {
            var P = Habillage.P; var s = new StackPanel { Spacing = 6 };
            string e = exemple ? "calibre" : etatCasque, nom = exemple ? "SteelSeries Arctis Nova Pro" : nomCasque;
            s.Children.Add(T(Langue.T("Ton casque") + (e == "calibre" ? " · " + nom : !exemple && sortie != "" ? " · " + sortie : ""), 16, P.Texte, true));
            string t = e == "calibre" ? "Calibré : la correction vient de mesures en laboratoire de ce modèle, pas de ton exemplaire."
                : e == "choix" ? "Velox hésite entre plusieurs modèles. Lequel est le tien ?"
                : e == "apo" ? "La correction du casque passe par Equalizer APO : installe-le depuis le Studio son."
                : e == "reseau" ? "La base des casques ne répond pas : Velox réessaiera."
                : e == "inconnu" ? "Windows ne donne pas le modèle de ton casque (carte son, table de mixage ou prise jack). Choisis-le une fois dans le Studio son, « Calibration du casque »."
                : "Velox regarde ta sortie audio dès qu'aucun jeu n'est ouvert.";
            s.Children.Add(T(Langue.T(t), 13, P.Discret));
            var boutons = new WrapPanel();
            if (e == "choix")
                foreach (var c in modeles)
                {
                    var cc = c; var b = new BoutonNoyau(c.Nom, false, 0, 34) { TaillePolice = 12.5, Margin = new Thickness(0, 4, 8, 0) };
                    b.Clic += () => Task.Run(() => Casques.Correction(cc)).ContinueWith(x => Dispatcher.UIThread.Post(() =>
                    {
                        if (x.IsFaulted) { f.Statut(Langue.T("La base des casques ne répond pas : vérifie ta connexion Internet."), true); return; }
                        etatCasque = "calibre"; nomCasque = cc.Nom; AudioJeu5.CalibrerCasque(f, cc, x.Result);
                        if (rafraichir != null) rafraichir();
                    }));
                    boutons.Children.Add(b);
                }
            else if (e == "inconnu" || e == "apo")
            {
                var b = new BoutonNoyau("Ouvrir le Studio son", false, 0, 34) { TaillePolice = 12.5, Margin = new Thickness(0, 4, 0, 0) };
                b.Clic += () => { f.ViderCalques(); AudioJeu5.Ouvrir(f); };
                boutons.Children.Add(b);
            }
            if (boutons.Children.Count > 0) s.Children.Add(boutons);
            return Premium5.Carte(s);
        }

        private static Control BlocJeu(FenetrePrincipale f, string cle, List<JeuAutopilote> fps, SonAuto son, int extraits, string blocage, bool exemple)
        {
            var P = Habillage.P; var s = new StackPanel { Spacing = 10 };
            string nom = cle.StartsWith("?") ? BoiteNoire.NomJeu(cle.Substring(1)) : AudioJeu5.NomJeuCle(cle);
            s.Children.Add(T(nom, 18, P.Texte, true));

            // ---- FPS
            s.Children.Add(T(Langue.T("FPS"), 14, P.Accent, true));
            var essais = fps.SelectMany(j => j.Essais.Select(e => Tuple.Create(j, e))).ToList();
            if (essais.Count == 0) s.Children.Add(T(Langue.T("Pas encore mesurés : lance ce jeu avec le bouton JOUER et accepte l'autorisation de Windows."), 13, P.Discret));
            foreach (var x in essais)
            {
                var e = x.Item2;
                s.Children.Add(Ligne(Langue.T(Autopilote5.NomReglage(e.Reglage)), Langue.T(Autopilote5.Resume(e)), e.Etat == "garde" ? P.Vert : e.Etat == "test" ? P.Accent : P.Discret, Autopilote5.Detail(e, x.Item1.Cible)));
            }

            // ---- son
            if (!cle.StartsWith("?"))
            {
                s.Children.Add(T(Langue.T("Son"), 14, P.Accent, true));
                if (son == null)
                    s.Children.Add(T(blocage != "" && extraits < ExtraitsSon.Min ? Langue.T(blocage)
                        : mesureEnCours == cle ? Langue.T("Mesure en cours…")
                        : extraits == 0 ? Langue.T("Pas encore mesuré : joue avec « Pas boostés » allumé, Velox garde des extraits tout seul.")
                        : Langue.F("Extraits gardés : {0} sur les {1} nécessaires. La mesure se fait une fois le jeu fermé.", extraits, ExtraitsSon.Min), 13, P.Discret));
                else
                {
                    string ph = Phrase(son); s.Children.Add(T(char.ToUpper(ph[0], Langue.Culture) + ph.Substring(1), 13.5, son.Etat == "change" ? P.Vert : P.Texte));
                    s.Children.Add(Tableau(son));
                    s.Children.Add(T(Langue.F("Mesuré sur {0} sons brefs et faibles de tes parties ({1} extraits). Relief : de combien ils ressortent en plus du fond grâce à Velox. Le son seul ne distingue pas un pas d'une recharge.", son.Sons, son.Extraits), 12, P.Discret));
                }
            }

            var boutons = new WrapPanel();
            Action<string, Action> bouton = (t, a) => { var b = new BoutonNoyau(t, false, 0, 32) { TaillePolice = 12, Margin = new Thickness(0, 0, 8, 0) }; if (!exemple) b.Clic += a; boutons.Children.Add(b); };
            Action<Action> faire = a => Task.Run(a).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.IsFaulted) f.Statut(Langue.T((t.Exception.InnerException ?? t.Exception).Message), true);
                if (rafraichir != null) rafraichir();
            }));
            if (son != null && son.Etat == "change") bouton("Annuler le changement de son", () => faire(() => ReglageAuto.Annuler(cle)));
            if (son != null || essais.Count > 0)
                bouton("Recommencer les essais", () => f.Demander("Recommencer les essais ?", Langue.F("Les verdicts de {0} seront oubliés et les essais reprendront à la prochaine partie.", nom), "Recommencer", "Annuler", oui =>
                {
                    if (oui) faire(() => { foreach (var j in fps) Autopilote.Recommencer(j.Jeu); if (!cle.StartsWith("?")) ReglageAuto.Recommencer(cle); });
                }));
            if (boutons.Children.Count > 0) s.Children.Add(boutons);
            return Premium5.Carte(s);
        }

        private static Control Ligne(string titre, string verdict, Color couleur, string detail)
        {
            var P = Habillage.P; var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(T(titre, 13.5, P.Texte));
            var v = T(verdict, 13, couleur); v.Margin = new Thickness(12, 0, 0, 0); Grid.SetColumn(v, 1); g.Children.Add(v);
            return new StackPanel { Spacing = 1, Children = { g, T(detail, 12.5, P.Discret) } };
        }

        private static Control Tableau(SonAuto son)
        {
            var P = Habillage.P;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*,1.6*") };
            Action<int, int, string, Color> mettre = (l, c, t, couleur) => { var x = T(t, 13, couleur); x.Margin = new Thickness(0, 4, 8, 4); Grid.SetRow(x, l); Grid.SetColumn(x, c); g.Children.Add(x); };
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            mettre(0, 0, Langue.T("Réglage essayé"), P.Discret); mettre(0, 1, Langue.T("Relief"), P.Discret); mettre(0, 2, Langue.T("Résultat"), P.Discret);
            for (int i = 0; i < son.Mesures.Count; i++)
            {
                g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                bool pris = i == (son.Etat == "annule" ? 0 : son.Choisi); Color c = pris ? P.Vert : P.Texte;
                mettre(i + 1, 0, NomReglage(son.Mesures[i]), c);
                mettre(i + 1, 1, Db(son.Mesures[i].Relief), c);
                mettre(i + 1, 2, pris ? Langue.T("gardé") : Raison(son, i), pris ? P.Vert : P.Discret);
            }
            return g;
        }

        private static void Basculer(FenetrePrincipale f)
        {
            if (f.Simulation) { f.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            if (Actif)
            {
                Actif = voulu = false; var a = arret; if (a != null) a.Cancel();
                bool garder = ReglageAuto.Lire().AutopiloteAvant;
                Changer(f, () => { ReglageAuto.Modifier(d => d.Actif = false); ExtraitsSon.Effacer(null); }, "Réglage automatique désactivé. Le son garde les réglages trouvés ; ceux des FPS sont rétablis.");
                if (!garder) Autopilote5.Regler(f, false);
                return;
            }
            if (!Licence.Premium) { Achat5.Ouvrir(f); return; }
            f.Demander("Activer le réglage automatique ?", "Pendant tes parties, Velox essaiera un réglage à la fois et mesurera les FPS, si tu acceptes l'autorisation de Windows. Avec « Pas boostés » allumé, il gardera aussi quelques extraits de 20 secondes du son qui passe par Velox (le jeu, et ton vocal s'il sort au même endroit). Ces extraits restent sur ton PC et sont effacés après la mesure. Un meilleur réglage est appliqué tout seul, et tu peux revenir en arrière ici.", "Activer", "Annuler", oui =>
            {
                if (!oui) return;
                Actif = voulu = true; bool avant = Autopilote5.Actif; fpsRefuses = false;
                Autopilote5.Regler(f, true);
                Changer(f, () => ReglageAuto.Modifier(d => { d.Actif = true; d.AutopiloteAvant = avant; }), "Réglage automatique activé : lance un jeu, Velox s'occupe du reste.");
            });
        }

        private static void Changer(FenetrePrincipale f, Action ecrire, string message)
        {
            Task.Run(ecrire).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.IsFaulted) { Actif = voulu = ReglageAuto.Lire().Actif; f.Statut(Langue.T("Le réglage n'a pas pu être enregistré : réessaie dans un instant."), true); }
                else f.Statut(Langue.T(message));
                if (rafraichir != null) rafraichir();
                if (Actif) Veiller(f);
            }));
        }
    }
}
