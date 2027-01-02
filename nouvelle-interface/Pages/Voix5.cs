// Velox 6.0 - « Velox te parle » : allumer la voix, choisir quand Velox écoute, la touche, la voix et son volume, et essayer.
// La voix est coupée tant que la personne ne l'a pas allumée ici : le micro n'est jamais ouvert sans son accord.
// En jeu, la réponse est dite dans le casque et montrée un instant par-dessus le jeu (VoixEnJeu5).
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
    internal sealed class Voix5 : StackPanel
    {
        // ---------------------------------------------------------------- la voix elle-même, fenêtre ouverte ou non

        private static VoixAssistant assistant;
        private static FenetrePrincipale principale;
        private static Voix5 page;
        /// <summary>Velox écoute la touche ou son nom : il doit rester ouvert, au besoin en fond.</summary>
        public static bool Active { get { return assistant != null; } }

        /// <summary>À l'ouverture de Velox : la voix repart si elle était allumée.</summary>
        public static void Demarrer(FenetrePrincipale f)
        {
            principale = f;
            if (f.Source.Immediat || !OperatingSystem.IsWindows()) return;
            f.Closed += (s, e) => { Arreter(); Autopilote.OublierDemandes(); };
            Appliquer(ReglagesVoix.Lire());
        }

        private static void Arreter() { var a = assistant; assistant = null; VoixEnJeu5.Fermer(); if (a != null) { a.Change -= SurChange; Task.Run(() => a.Dispose()); } }

        private static List<PaquetVoix> Paquets(ReglagesVoix r) { return VoixInstallation.Necessaires(r.Grave, Langue.Code); }
        private static bool Installe(ReglagesVoix r) { return Paquets(r).All(VoixInstallation.Present); }

        private static void Appliquer(ReglagesVoix r)
        {
            Arreter();
            if (r.Mode == ReglagesVoix.Coupe || !OperatingSystem.IsWindows() || !VoixInstallation.Present(VoixInstallation.Ecoute)) return;
            try
            {
                var a = new VoixAssistant(r, new VoixMonde5(principale), Langue.Code);
                a.Change += SurChange;
                assistant = a;
                a.Demarrer();
            }
            catch (Exception ex) { JournalDemarrage.Erreur("voix", ex); assistant = null; }
        }

        private static void SurChange(EtatVoix e, string phrase, ReponseVoix r)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (assistant == null) return;
                VoixEnJeu5.Suivre(assistant.Son, e, phrase, r);
                if (r != null && page != null) page.MontrerReponse(phrase, r);
            });
        }

        // ---------------------------------------------------------------- la fenêtre

        private readonly FenetrePrincipale F;
        private readonly StackPanel zone = new StackPanel { Spacing = 14 };
        private readonly TextBlock tEtat = Premium5.Intro(""), tReponse = Premium5.Intro("");
        private ReglagesVoix r;
        private CancellationTokenSource installation;
        private int pourcent;
        /// <summary>(captures) réglages d'exemple : rien n'est lu, écrit ni écouté.</summary>
        public static ReglagesVoix Exemple;

        public static void Ouvrir(FenetrePrincipale f)
        {
            var p = new Voix5(f);
            page = p;
            f.Ouvrir("Velox te parle", p, 780);
            p.DetachedFromVisualTree += (s, e) => { if (page == p) page = null; if (p.installation != null) p.installation.Cancel(); };
        }

        private Voix5(FenetrePrincipale f)
        {
            F = f; Spacing = 14; r = Exemple ?? ReglagesVoix.Lire();
            Children.Add(Premium5.Intro("Dis ce qui ne va pas sans quitter ton jeu : Velox cherche la cause, répare ce qu'il peut et te répond dans le casque. « Remets comme avant » défait son dernier changement."));
            Children.Add(Premium5.Intro("Continue ensuite comme avec quelqu'un : « encore », « moins fort », « c'est toujours pareil », « répète »."));
            Children.Add(zone);
            Remplir();
        }

        private static Control Pastilles(IEnumerable<Tuple<string, bool, Action>> choix)
        {
            var w = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var c in choix)
            {
                var cc = c;
                var b = new BoutonNoyau(Langue.T(c.Item1), c.Item2, 0, 34) { TaillePolice = 13, Margin = new Thickness(0, 0, 8, 8) };
                b.Clic += () => cc.Item3();
                w.Children.Add(b);
            }
            return w;
        }

        private void Changer(Action<ReglagesVoix> c)
        {
            c(r);
            if (Exemple == null)
            {
                if (F.Simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); r = ReglagesVoix.Lire(); Remplir(); return; }
                r.Ecrire();
                if (Installe(r)) Appliquer(r); else { Arreter(); if (r.Mode != ReglagesVoix.Coupe) Installer(); }
            }
            Remplir();
        }

        private void Remplir()
        {
            zone.Children.Clear();
            bool allume = r.Mode != ReglagesVoix.Coupe;
            var ecoute = new StackPanel { Spacing = 8 };
            ecoute.Children.Add(Pastilles(new[]
            {
                Tuple.Create("Coupée", !allume, (Action)(() => Changer(x => x.Mode = ReglagesVoix.Coupe))),
                Tuple.Create("Une touche à maintenir", r.Mode == ReglagesVoix.ParTouche, (Action)(() => Changer(x => x.Mode = ReglagesVoix.ParTouche))),
                Tuple.Create("Dire « Velox »", r.Mode == ReglagesVoix.ParNom, (Action)(() => Changer(x => x.Mode = ReglagesVoix.ParNom)))
            }));
            ecoute.Children.Add(Premium5.Intro(r.Mode == ReglagesVoix.ParTouche ? "Le micro s'ouvre seulement pendant que tu maintiens la touche. Ton jeu reçoit aussi cette touche : choisis-en une qui n'y sert à rien."
                : r.Mode == ReglagesVoix.ParNom ? "Le micro reste ouvert et Velox réagit à son nom. Il garde environ 500 Mo de mémoire et travaille un peu à chaque phrase dite, même à tes amis : préfère la touche sur un PC modeste."
                : "Le micro n'est jamais ouvert."));
            if (allume) ecoute.Children.Add(Premium5.Intro("Casque Bluetooth : ouvrir son micro baisse la qualité du son du jeu tant que Velox écoute. Un micro séparé ou un casque à dongle USB n'a pas ce défaut."));
            if (r.Mode == ReglagesVoix.ParTouche) ecoute.Children.Add(Pastilles(ReglagesVoix.Touches.Select(t => Tuple.Create(t.Value, t.Key == r.Touche, (Action)(() => Changer(x => x.Touche = t.Key))))));
            zone.Children.Add(Premium5.Titre("Quand Velox écoute"));
            zone.Children.Add(Premium5.Carte(ecoute));

            if (allume)
            {
                if (Exemple == null && !Installe(r)) zone.Children.Add(Premium5.Carte(CarteInstallation(), Habillage.P.Accent));
                var voix = new StackPanel { Spacing = 8 };
                if (Langue.Code == "fr")
                    voix.Children.Add(Pastilles(new[] { Tuple.Create("Voix claire", !r.Grave, (Action)(() => Changer(x => x.Grave = false))), Tuple.Create("Voix grave", r.Grave, (Action)(() => Changer(x => x.Grave = true))) }));
                else voix.Children.Add(Premium5.Intro("Dans ta langue, Velox parle avec la voix de Windows."));
                voix.Children.Add(Pastilles(new[] { Tuple.Create("Écrit seulement", 0), Tuple.Create("Doucement", 40), Tuple.Create("Normal", 70), Tuple.Create("Fort", 100) }
                    .Select(v => Tuple.Create(v.Item1, r.Volume == v.Item2, (Action)(() => Changer(x => x.Volume = v.Item2))))));
                zone.Children.Add(Premium5.Titre("Sa voix"));
                zone.Children.Add(Premium5.Carte(voix));

                var essai = new StackPanel { Spacing = 8 };
                essai.Children.Add(Premium5.Intro(r.Mode == ReglagesVoix.ParTouche ? Langue.F("Maintiens {0}, dis une de ces phrases, puis relâche. Tu peux aussi cliquer : Velox fait la même chose.", ReglagesVoix.NomTouche(r.Touche)) : Langue.T("Dis « Velox », puis une de ces phrases. Tu peux aussi cliquer : Velox fait la même chose.")));
                essai.Children.Add(Pastilles(new[] { "J'entends mal les pas", "Mon jeu saccade", "Je n'ai plus de son", "C'est quoi ma température ?", "Remets comme avant" }.Select(p => Tuple.Create(p, false, (Action)(() => Demander(p))))));
                essai.Children.Add(tReponse);
                zone.Children.Add(Premium5.Titre("Essayer"));
                zone.Children.Add(Premium5.Carte(essai));
            }
            zone.Children.Add(Premium5.Intro("Tout se passe sur ton PC, sans Internet une fois installé : ta voix n'est ni enregistrée ni envoyée. Écoute : Canary, de NVIDIA (CC BY 4.0), avec sherpa-onnx (Apache 2.0). Parole : Piper (MIT), voix SIWIS (CC BY 4.0) et UPMC Pierre (CC BY-SA 4.0)."));
            if (Exemple == null && !allume && System.IO.Directory.Exists(VoixInstallation.Racine))
            {
                var retirer = new BoutonNoyau(Langue.T("Effacer les fichiers de voix"), false, 0, 34) { TaillePolice = 13, HorizontalAlignment = HorizontalAlignment.Left };
                retirer.Clic += () =>
                {
                    retirer.IsEnabled = false;
                    Task.Run(() => VoixInstallation.Retirer()).ContinueWith(t => Dispatcher.UIThread.Post(() => { F.Statut(t.Result == "" ? Langue.T("Fichiers de voix effacés.") : t.Result, t.Result != ""); Remplir(); }));
                };
                zone.Children.Add(retirer);
            }
        }

        private Control CarteInstallation()
        {
            var l = new StackPanel { Spacing = 8 };
            tEtat.Text = installation != null ? Langue.F("Installation de la voix : {0} %. Garde cette fenêtre ouverte.", pourcent) : Langue.T("Velox doit télécharger de quoi écouter et parler (une seule fois).");
            if (tEtat.Parent is Panel p) p.Children.Remove(tEtat);
            l.Children.Add(tEtat);
            if (installation == null)
            {
                long mo = Paquets(r).Where(x => !VoixInstallation.Present(x)).Sum(x => x.Taille) / 1048576;
                var b = new BoutonNoyau(Langue.F("Télécharger ({0} Mo)", mo), true, 0, 38) { HorizontalAlignment = HorizontalAlignment.Left };
                b.Clic += Installer;
                l.Children.Add(b);
            }
            return l;
        }

        private void Installer()
        {
            if (installation != null || Exemple != null || !OperatingSystem.IsWindows()) return;
            var stop = installation = new CancellationTokenSource(); pourcent = 0;
            var paquets = Paquets(r);
            Task.Run(() => VoixInstallation.Installer(paquets, p => Dispatcher.UIThread.Post(() => { pourcent = p; if (installation != null) tEtat.Text = Langue.F("Installation de la voix : {0} %. Garde cette fenêtre ouverte.", p); }), stop.Token))
                .ContinueWith(t => Dispatcher.UIThread.Post(() =>
                {
                    installation = null;
                    string err = t.IsFaulted ? (t.Exception.InnerException ?? t.Exception).Message : t.Result;
                    F.Statut(Langue.T(err != "" ? err : "Velox est prêt à t'écouter."), err != "");
                    var maintenant = ReglagesVoix.Lire();
                    if (err == "" && Installe(maintenant)) Appliquer(maintenant);
                    Remplir();
                }));
            Remplir();
        }

        private void Demander(string phrase)
        {
            var a = assistant;
            if (a == null) { F.Statut(Langue.T("Installe d'abord la voix : le bouton est au-dessus."), true); return; }
            tReponse.Text = Langue.T("Velox regarde…");
            Task.Run(() => a.Demander(phrase)).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.IsFaulted) return;
                a.Montrer(phrase, t.Result);   // comme en jeu : dit et affiché en haut de l'écran
            }));
        }

        private void MontrerReponse(string phrase, ReponseVoix rep) { tReponse.Text = (phrase != "" ? "« " + phrase + " »\n" : "") + rep.Texte; }
    }
}
