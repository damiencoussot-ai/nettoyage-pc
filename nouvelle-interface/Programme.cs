// Velox 5 - démarrage. « --captures DOSSIER » : rendu sans écran de la fenêtre, enregistré en PNG
// (aperçus et essais automatiques ; rien n'est lu ni modifié sur le PC).
using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NettoyagePC.Nouveau
{
    public sealed class App : Application
    {
        public override void Initialize()
        {
            Styles.Add(new FluentTheme());
            RequestedThemeVariant = Habillage.P.Sombre ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        /// <summary>Source des données de l'accueil : le vrai PC sous Windows, l'exemple ailleurs (essais sous Linux).</summary>
        public static ISourceBilan Source = OperatingSystem.IsWindows() ? new SourceBilanPc() : (ISourceBilan)new BilanExemple();
        public static string Pseudo = "";
        public static bool ModeSimple, ProfilCree = true;

        /// <summary>(essais) --essai-demarrage FICHIER : mesure l'ouverture de la fenêtre et l'arrivée du bilan, puis ferme.</summary>
        public static string FichierEssaiDemarrage;
        /// <summary>Demande reçue au lancement (--page, --ouvrir, --action, --assistant), du gardien ou d'un raccourci.</summary>
        internal static CommandeExterne CommandeInitiale = new CommandeExterne();

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime bureau)
            {
                var f = new FenetrePrincipale(Source) { Pseudo = Pseudo };
                if (ModeSimple) f.AppliquerModeSimple(true);
                // premier lancement : « Faisons connaissance » (pseudo, mode simple ou complet)
                if (!ProfilCree && FichierEssaiDemarrage == null) f.PremiereOuverture(() => Bienvenue5.Ouvrir(f));
                // demandes du gardien ou d'un raccourci : au lancement, puis transmises par un deuxième lancement
                // (une seule fois : « Opened » revient aussi quand la fenêtre ressort de l'icône près de l'horloge)
                f.PremiereOuverture(() =>
                {
                    if (!CommandeInitiale.Vide) f.TraiterCommande(CommandeInitiale, true);
                    if (!Installation5.Apercu && FichierEssaiDemarrage == null) CommandeExterne.Ecouter(c => Dispatcher.UIThread.Post(() => f.TraiterCommande(c, false)));
                    // nouveautés après une mise à jour, puis recherche d'une nouvelle version (« Installer maintenant »)
                    if (!Installation5.Apercu && FichierEssaiDemarrage == null) Dispatcher.UIThread.Post(() => MisesAJourAuto5.AuDemarrage(f, ProfilCree), DispatcherPriority.Background);
                });
                if (FichierEssaiDemarrage == null) f.PremiereOuverture(() => GardeInterface.Poser(t => f.Statut(t, true)));
                bureau.MainWindow = f;
                if (FichierEssaiDemarrage != null)
                {
                    var debut = System.Diagnostics.Process.GetCurrentProcess().StartTime;
                    string ouverture = "?";
                    f.Opened += (s, e) => ouverture = ((int)(DateTime.Now - debut).TotalMilliseconds).ToString();
                    f.BilanPret += b =>
                    {
                        string texte = "fenêtre ouverte : " + ouverture + " ms\nbilan affiché : " + (int)(DateTime.Now - debut).TotalMilliseconds + " ms (note " + b.Score + ", " + b.Points.Count + " points)\n";
                        try { File.WriteAllText(FichierEssaiDemarrage, texte); } catch { }
                        // puis ce que coûte la vraie fenêtre posée à l'écran, sans que personne y touche (contour qui tourne compris)
                        double avant = 0, avantW = 0;
                        DispatcherTimer.RunOnce(() => { avant = TempsProcesseur.Ms; avantW = TempsProcesseur.MsWindows; }, TimeSpan.FromSeconds(10));
                        DispatcherTimer.RunOnce(() =>
                        {
                            try { File.AppendAllText(FichierEssaiDemarrage, "accueil au repos : " + ((TempsProcesseur.Ms - avant) / 80).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " % d'un cœur (compte de Windows : " + ((TempsProcesseur.MsWindows - avantW) / 80).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + ")\n"); } catch { }
                            bureau.Shutdown(0);
                        }, TimeSpan.FromSeconds(18));
                    };
                    DispatcherTimer.RunOnce(() => { try { File.AppendAllText(FichierEssaiDemarrage, "délai dépassé (fenêtre : " + ouverture + " ms)\n"); } catch { } bureau.Shutdown(2); }, TimeSpan.FromSeconds(60));
                }
            }
            base.OnFrameworkInitializationCompleted();
        }
    }

    public static class Programme
    {
        private static System.Threading.Mutex verrou;

        [STAThread]
        public static int Main(string[] args)
        {
            Langue.FixerFormats();
            int i = Array.IndexOf(args, "--captures");
            // --captures DOSSIER [--reel] : avec --reel (sous Windows), l'accueil montre le vrai bilan du PC (lecture seule)
            if (i >= 0 && i + 1 < args.Length) return Captures.Faire(args[i + 1], Array.IndexOf(args, "--reel") >= 0);

            // même programme que la version 4 pour tout ce qui n'a pas de fenêtre : moteur (--moteur ...),
            // commandes administrateur (--commande ...), état du PC en JSON (--etat)...
            JournalDemarrage.Preparer();
            Demarrage.AppliquerDossiersUtilisateur(args);
            int? code = Demarrage.SansInterface(args);
            if (code.HasValue) return code.Value;
            // planète vivante en fond d'écran (lancée à l'ouverture de session si elle est activée ; gratuite)
            if (args.Length > 0 && args[0] == "--planete") return Planete.HotePlanete.Executer(args);
            // démarrage différé (5.32) : programmes lancés par Velox 1 à 3 minutes après l'ouverture de session
            if (args.Length > 0 && args[0] == "--demarrage-differe") return DemarrageDiffere.Executer();
            // gardien (icône près de l'horloge) : dans l'aperçu, c'est celui de la version 4 installée qui tourne
            if (args.Length > 0 && args[0] == "--gardien")
            {
                if (Installation5.Apercu) { JournalDemarrage.Noter("Aperçu de la version 5 : le gardien reste celui de la version 4."); return 0; }
                return GardienNatif.Executer();
            }
            // contrôle après installation (lancé par l'installateur) : fenêtre et pages construites sans rien afficher
            if (args.Length > 0 && args[0] == "--autocontrole") return Captures.AutoControle();
            // (réglage) fluidité : ouverture de chaque rubrique et processeur utilisé au repos
            if (args.Length >= 2 && args[0] == "--mesurer-interface") return MesureInterface.Executer(args[1], Array.IndexOf(args, "--gamer") >= 0, Array.IndexOf(args, "--reel") >= 0);
            // (réglage) ce que « Réécouter ma mort » dit d'un instant d'un enregistrement stéréo : --analyser-mort son.wav secondes
            if (args.Length >= 3 && args[0] == "--analyser-mort") return ReecouteMort.AnalyserFichier(args[1], double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
            // (réglage) passe un fichier WAV 16 bits par le traitement de Pas boostés : --traiter-wav entree sortie force [arme] [style] [bouge : 1 = en marche tout le long]
            if (args.Length >= 1 && args[0] == "--mesurer-son")
            {
                foreach (int fo in new[] { 35, 65, 100, 130 })
                {
                    double es, ea, rp; float cr; MoteurSon.Mesurer(fo, out es, out ea, out rp, out cr);
                    double ps, pa; MoteurSon.MesurerSousExplosion(fo, out ps, out pa);
                    double rs, ra, cs, ca; MoteurSon.MesurerRenfort(fo, out rs, out ra, out cs, out ca);
                    Console.WriteLine("force " + fo + " : explosion/pas " + es.ToString("F1") + " -> " + ea.ToString("F1") + " (retour " + rp.ToString("F1") + ", crete " + cr.ToString("F2") + ") ; sous explosion " + ps.ToString("F1") + " -> " + pa.ToString("F1") + " ; renfort " + rs.ToString("F1") + " -> " + ra.ToString("F1") + " (tir " + cs.ToString("F2") + " -> " + ca.ToString("F2") + ")");
                }
                return 0;
            }
            if (args.Length >= 4 && args[0] == "--traiter-wav") return MoteurSon.TraiterWav(args[1], args[2], int.Parse(args[3]), args.Length >= 5 ? int.Parse(args[4]) : 1, args.Length >= 6 ? int.Parse(args[5]) : 1, args.Length >= 7 && args[6] == "1");
            App.CommandeInitiale = CommandeExterne.Lire(args);

            int ie = Array.IndexOf(args, "--essai-demarrage");
            if (ie >= 0 && ie + 1 < args.Length) App.FichierEssaiDemarrage = Path.GetFullPath(args[ie + 1]);
            JournalDemarrage.Noter("--- Démarrage de Velox " + Appli.Version + (Installation5.Apercu ? " (aperçu)" : "") + " : Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version + ", dossier " + Chemins.Ici);
            if (!Installation5.Apercu) System.Threading.Tasks.Task.Run(() => TempsDemarrage.Noter());   // temps « allumage → bureau » si Velox se lance au démarrage
            // toujours avec les droits normaux : lancée en administrateur, l'application se relance par l'Explorateur
            if (Appli.EstAdmin && Natif.EstWindows && App.FichierEssaiDemarrage == null && Demarrage.RelancerSansAdmin()) return 0;
            // une seule fenêtre (programme installé ou portable) : un deuxième lancement ramène la fenêtre ouverte et lui
            // transmet sa demande (page, outil...). L'aperçu, lui, ne partage rien avec la version 4 installée.
            if (!Installation5.Apercu && App.FichierEssaiDemarrage == null)
            {
                bool nouveau;
                verrou = new System.Threading.Mutex(true, @"Local\NettoyagePC-Interface", out nouveau);
                if (!nouveau)
                {
                    // (relance demandée par l'application elle-même, après un changement de langue : on attend la fermeture)
                    int attente = Array.IndexOf(args, "--relance") >= 0 ? 15000 : 1500;
                    try { if (!verrou.WaitOne(attente)) { App.CommandeInitiale.Transmettre(); Demarrage.RamenerAutreFenetre(); return 0; } }
                    catch (System.Threading.AbandonedMutexException) { }
                }
            }
            AppDomain.CurrentDomain.UnhandledException += (s, e) => JournalDemarrage.Erreur("fatale (version 5)", e.ExceptionObject as Exception);
            string couleur = "aurore";
            // Documents\NettoyagePC devient Documents\Velox (une seule fois, avant la première lecture des réglages)
            if (!Installation5.Apercu && App.FichierEssaiDemarrage == null && Appli.DossierAutotest == null && Chemins.RenommerDonnees()) JournalDemarrage.Noter("Dossier des réglages renommé : " + Chemins.Donnees);
            try
            {
                var reglages = Parametres.Lire();
                couleur = reglages.Accent ?? "aurore";
                Langue.Choisir(reglages.Langue);
                App.Pseudo = reglages.Pseudo ?? "";
                App.ModeSimple = reglages.ModeSimple;
                App.ProfilCree = reglages.ProfilCree || !string.IsNullOrEmpty(reglages.Pseudo);
                Habillage.ChoisirStyle(reglages.Style);
                Habillage.Gamer = reglages.ProfilUsage == "gamer";
                Sons5.Actifs = reglages.SonsGamer;   // profil Gamer : néon, ligne RGB, QG GAMER
                Habillage.P = Palette.Pour(!(reglages.Theme == "Clair" || (reglages.Theme == "Auto" && WindowsEnClair())));
            }
            catch (Exception ex) { JournalDemarrage.Erreur("réglages (version 5)", ex); }
            try { Licence.Charger(); } catch (Exception ex) { JournalDemarrage.Erreur("licence (version 5)", ex); }
            // après une mise à jour, l'installateur a arrêté le gardien et le moteur « Pas boostés » : ils repartent ici
            // (sans moteur, le son partirait dans le câble virtuel sans arriver au casque)
            // (sans Premium, Surveiller coupe « Pas boostés » au lieu de le relancer)
            if (!Installation5.Apercu && Natif.EstWindows && Appli.DossierAutotest == null && App.FichierEssaiDemarrage == null)
            {
                System.Threading.Tasks.Task.Run(() =>
                {
                    try { Gardien.DemarrerSiBesoin(); } catch (Exception ex) { JournalDemarrage.Erreur("relance du gardien", ex); }
                    Chemins.EffacerRestes();
                    if (Chemins.EstInstalle) Epingles.Corriger();
                    DemarrageDiffere.Verifier();   // entrée du démarrage différé à jour (programme déplacé ou mis à jour)
                    // planète arrêtée par l'installateur (mise à jour) : elle revient tout de suite, pas seulement à la prochaine session
                    // (allumée par défaut : au premier lancement après l'installation, elle s'installe aussi au démarrage de Windows)
                    try { if (Planete.ReglagesPlanete.Lire().Active) Planete.ReglagesPlanete.Activer(true); } catch (Exception ex) { JournalDemarrage.Erreur("relance de la planète", ex); }
                    try { if (MoteurSon.Lire().Tourne && (!MoteurSon.EnMarche() || !Licence.Premium)) MoteurSon.Surveiller(); } catch (Exception ex) { JournalDemarrage.Erreur("relance du moteur audio", ex); }
                });
                // Premium perdu pendant que Velox est ouvert (clé désactivée vue à la vérification, essai fini) : coupé aussi
                Licence.Change += () =>
                {
                    if (!Licence.Premium) System.Threading.Tasks.Task.Run(() => { try { MoteurSon.Surveiller(); } catch (Exception ex) { JournalDemarrage.Erreur("moteur audio (fin de Premium)", ex); } });
                };
            }
            // licence de la boutique revérifiée en arrière-plan (au plus une fois par semaine, ou tout de suite si une clé offerte
            // est arrivée à sa date de fin : elle a peut-être été prolongée) ; l'interface suit grâce à Licence.Change
            if (Appli.DossierAutotest == null) System.Threading.Tasks.Task.Run(() => { try { Licence.VerifierSiBesoin(); } catch { } });
            // couleur de l'interface : celles autres que « Noyau » font partie de Premium (comme dans la version 4)
            try { Habillage.ChoisirCouleur(Licence.Premium ? couleur : "aurore"); } catch (Exception ex) { JournalDemarrage.Erreur("couleur (version 5)", ex); }
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            JournalDemarrage.Noter("Fin normale (version 5).");
            return 0;
        }

        /// <summary>Thème des applications choisi dans Windows (Paramètres > Personnalisation > Couleurs).</summary>
        internal static bool WindowsEnClair()
        {
            if (!OperatingSystem.IsWindows()) return false;
            try { return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) ?? 0) == 1; }
            catch { return false; }
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().AvecPolicesSures().AvecAffichage(ModeAffichage.PourFenetre(Environment.GetCommandLineArgs()));
        }
    }

    /// <summary>Captures de la fenêtre dans les deux thèmes, sur l'accueil et une autre rubrique.</summary>
    public static class Captures
    {
        /// <summary>(captures) question de l'optimisation complète, comme au vrai lancement.</summary>
        /// <summary>Réglages de son d'exemple pour l'espace membre : trois jeux et le réglage général.</summary>
        private static ReglagesMoteurSon SonDeMembre()
        {
            var son = new ReglagesMoteurSon { Actif = true };
            son.ParJeu["cod"] = new[] { 130, 1, 0, 1 }; son.ParJeu["fortnite"] = new[] { 100, 1, 0, 1 }; son.ParJeu["valorant"] = new[] { 65, 0, 0, 1 };
            return son;
        }

        private static string QuestionComplete() { return CatalogueActions.Creer()["complet"].Confirmer; }

        private static void Capturer(FenetrePrincipale f, string dossier, string nom, System.Text.StringBuilder rapport, ref int erreurs)
        {
            Console.Error.WriteLine("capture : " + nom); Console.Error.Flush();   // pour situer un arrêt brutal du rendu
            for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            var image = f.CaptureRenderedFrame();
            if (image == null) { erreurs++; rapport.AppendLine("ERREUR : capture vide " + nom); return; }
            // image libérée tout de suite après l'enregistrement : laissées au ramasse-miettes, les images étaient libérées
            // sur un autre fil pendant l'encodage PNG suivant (arrêts brutaux dans sk_image_encode)
            using (image) image.Save(Path.Combine(dossier, nom));
            rapport.AppendLine("OK : " + nom);
        }

        /// <summary>
        /// Contrôle rapide après une installation (lancé par l'installateur) : crée la fenêtre et toutes les rubriques et
        /// onglets, dans les deux thèmes, en français et en anglais, sans rien afficher ni modifier (bilan d'exemple).
        /// Code 0 si tout va bien ; sinon l'installateur remet la version précédente.
        /// </summary>
        public static int AutoControle()
        {
            Appli.Controle = true;
            var garde = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(120000); JournalDemarrage.Noter("Auto-contrôle (version 5) : délai dépassé."); Environment.Exit(3); }) { IsBackground = true };
            garde.Start();
            try
            {
                JournalDemarrage.Noter("--- Auto-contrôle de Velox " + Appli.Version);
                Habillage.Animations = false;
                AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).AvecPolicesSures().SetupWithoutStarting();
                try { Licence.Charger(); } catch { }
                foreach (var code in new[] { "fr", "en" })
                {
                    Langue.Choisir(code);
                    var f = new FenetrePrincipale(new BilanExemple()) { Pseudo = "" };
                    f.Show();
                    foreach (var sombre in new[] { true, false })
                    {
                        f.ChangerTheme(sombre);
                        foreach (var r in f.Rubriques.ToList()) { f.Afficher(r.Cle, false); Pomper(); }
                        // (sans les onglets qui lancent une recherche longue : Windows Update, analyse du matériel)
                        foreach (var o in FenetrePrincipale.Onglets5.Where(x => x[1] != "Pilotes" && x[1] != "Potentiel"))
                        {
                            f.SousPage(o[0], o[1]); f.Afficher(o[0], false); Pomper();
                        }
                        using (var essai = f.CaptureRenderedFrame()) if (essai == null) throw new InvalidOperationException("rendu de la fenêtre impossible");
                    }
                    f.Close();
                }
                Langue.Choisir("fr");
                if (PolicesSures.Protegees == 0) throw new InvalidOperationException("lecture sûre des polices inactive");
                JournalDemarrage.Noter("Auto-contrôle (version 5) réussi.");
                return 0;
            }
            catch (Exception ex) { JournalDemarrage.Erreur("auto-contrôle (version 5)", ex); return 1; }
        }

        /// <summary>(captures) relevé et réglages d'exemple de l'outil « Audio jeu » : Equalizer APO présent ou absent.</summary>
        private const string ExempleEqCasque = "Preamp: -5.9 dB\nFilter 1: ON LSC Fc 105 Hz Gain -4.1 dB Q 0.70\nFilter 2: ON PK Fc 134 Hz Gain -5.8 dB Q 0.90\nFilter 3: ON PK Fc 56 Hz Gain 4.4 dB Q 1.50\n"
            + "Filter 4: ON PK Fc 3993 Hz Gain 5.8 dB Q 3.24\nFilter 5: ON PK Fc 341 Hz Gain 2.6 dB Q 2.32\nFilter 6: ON HSC Fc 10000 Hz Gain -1.9 dB Q 0.70\nFilter 7: ON PK Fc 6469 Hz Gain 3.7 dB Q 5.11\n"
            + "Filter 8: ON PK Fc 9152 Hz Gain 2.7 dB Q 2.58\nFilter 9: ON PK Fc 1532 Hz Gain 2.0 dB Q 2.79\nFilter 10: ON PK Fc 824 Hz Gain -1.4 dB Q 1.88\n";

        private static ReglagesAudioJeu ExempleAudioJeu(out ReleveAudioJeu releve, bool present)
        {
            string casque = "11111111-2222-3333-4444-555555555555";
            var r = new ReglagesAudioJeu { Actif = true, Intensite = 110, CibleEcrite = casque };
            // calibration d'exemple (mesure oratory1990 publiée par AutoEq pour ce casque)
            r.CalibActive = true; r.CalibNom = "SteelSeries Arctis Nova Pro Wireless (wired)"; r.CalibSource = "oratory1990";
            r.CalibFiltres = Casques.LireEq(ExempleEqCasque);
            r.AssistantFait = true;   // (le démarrage rapide a sa propre capture)
            r.ModeExpert = true;      // (captures de tous les modules ; le mode Simple a sa propre capture)
            releve = new ReleveAudioJeu { Dossier = @"C:\Program Files\EqualizerAPO\config" };
            if (!present) return r;
            releve.Etat = new EtatAudioJeu { Present = true, Fichier = true, Actif = true, Include = true, Contenu = AudioJeu.Generer(r, casque), Autres = { "YouSound", "HeSuVi" } };
            releve.Sorties.Add(new SortieAudio { Guid = casque, Nom = "Casque", Carte = "Arctis Nova Pro" });
            releve.Sorties.Add(new SortieAudio { Guid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", Nom = "Haut-parleurs", Carte = "Realtek(R) Audio" });
            releve.Defaut = casque; releve.NomDefaut = "Casque (Arctis Nova Pro)"; releve.Jeu = "cod.exe"; releve.Configurator = true;
            releve.HeSuVi = new EtatHeSuVi { Present = true, Inclus = true, Actif = true, Modele = "gsx", Appareil = "Casque (Arctis Nova Pro)" };
            releve.Cables.Add(new CableVirtuel { Nom = "VB-Cable", Sortie = "{0.0.0.00000000}.{abcdef01-2345-6789-abcd-ef0123456789}", Entree = "{0.0.1.00000000}.{abcdef01-2345-6789-abcd-ef0123456780}" });
            releve.Moteur = new ReglagesMoteurSon { Actif = true, Force = 65, JeuxSeulement = true, Son3D = Son3D.Accentue };
            releve.Moteur.ParJeu["cod"] = new[] { 100, 1 };
            releve.MoteurEtat = new MoteurSon.EtatMoteur { Marche = true, Jeu = true, LatenceMs = 24, Reduction = 14, Canaux = 8, ReductionArme = 7, Memoire = 10, JeuCle = "cod" };
            foreach (var m in new[] { "gsx;Sennheiser GSX", "atmos;Dolby Atmos for Headphones", "dtshx;DTS Headphone:X", "razer;Razer Surround", "sbx;Sound Blaster X-Fi MB", "cmss_game;Creative CMSS-3D Game", "dh-;Dolby Headphone", "oal;OpenAL" })
                releve.HeSuVi.Modeles.Add(new ModeleHeSuVi { Nom = m.Split(';')[0], Description = m.Split(';')[1] });
            releve.Windows.Add(new SortieWindows { Id = "{0.0.0.00000000}.{" + casque + "}", Guid = casque, Nom = "Casque (Arctis Nova Pro)", ParDefaut = true });
            releve.Windows.Add(new SortieWindows { Id = "{0.0.0.00000000}.{aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee}", Guid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", Nom = "Haut-parleurs (Realtek(R) Audio)" });
            releve.Windows.Add(new SortieWindows { Id = "{0.0.0.00000000}.{12345678-90ab-cdef-1234-567890abcdef}", Guid = "12345678-90ab-cdef-1234-567890abcdef", Nom = "Voicemeeter Input (VB-Audio Voicemeeter VAIO)" });
            return r;
        }

        /// <summary>(captures) Une mort fabriquée : des sons au centre, un échange à gauche, puis des tirs à droite et le silence.</summary>
        private static AnalyseMort ExempleMort()
        {
            const int fe = 48000; var t = new float[2 * 32 * fe]; var a = new Random(5);
            Action<double, double, double, double> son = (debut, fin, g, d) => { for (int i = (int)(debut * fe); i < (int)(fin * fe); i++) { double e = 0.35 + 0.65 * Math.Exp(-((i / (double)fe) % 0.11) / 0.03); t[2 * i] += (float)(g * e * (a.NextDouble() * 2 - 1)); t[2 * i + 1] += (float)(d * e * (a.NextDouble() * 2 - 1)); } };
            son(0, 30, 0.004, 0.004);
            for (double p = 1; p < 27; p += 0.42) { double c = 0.02 + 0.015 * Math.Sin(p); son(p, p + 0.09, c, c); }
            son(8, 9.4, 0.3, 0.09); son(11, 11.8, 0.16, 0.16); son(17, 18.1, 0.22, 0.2); son(25.9, 26.5, 0.05, 0.16); son(28.2, 29.9, 0.12, 0.42);
            // en 7.1 : tout est devant (le joueur, l'échange), sauf des pas derrière à droite juste avant la fin
            var autour = new byte[32 * 50 * 8];
            for (int k = 0; k < 32 * 50; k++)
            {
                double s = k * AnalyseMort.PasS; bool pas = s >= 28.3 && s < 29.9 && s % 0.4 < 0.14, ancien = s >= 11 && s < 11.8;
                for (int c = 0; c < 8; c++) autour[k * 8 + c] = (byte)(s >= 29.9 && s < 30.6 ? 0 : c == 3 ? 0 : c == 5 && pas ? 190 : c == 4 && (pas || ancien) ? 172 : c < 3 && !pas ? 150 + 25 * Math.Abs(Math.Sin(k)) : 118 + 12 * Math.Abs(Math.Sin(k * 0.7 + c)));
            }
            return ReecouteMort.Analyser(t, fe, 30.6, autour, 8);
        }

        /// <summary>(captures) Voicemeeter Banana lancé, avec des niveaux d'exemple.</summary>
        private static EtatVoicemeeter ExempleVoicemeeter()
        {
            var e = new EtatVoicemeeter { Installe = true, Lance = true, Type = 2, Version = "2.1.1.8" };
            e.Bus = Voicemeeter.Disposition(2);
            e.Bus[0].Appareil = "Casque (Arctis Nova Pro)"; e.Bus[0].G = 0.5f; e.Bus[0].D = 0.42f;
            e.Bus[3].Label = "Discord"; e.Bus[3].G = 0.12f; e.Bus[3].D = 0.1f;
            e.Bus[0].Gain = -2; e.Bus[1].Muet = true;
            e.Entrees = Voicemeeter.DispositionEntrees(2);
            e.Entrees[0].Label = "Micro"; e.Entrees[0].Gain = 3; e.Entrees[0].G = 0.3f; e.Entrees[0].D = 0.3f; e.Entrees[0].Envois[3] = true;
            e.Entrees[2].Muet = true;
            e.Entrees[3].Label = "Jeu"; e.Entrees[3].Gain = -4.5f; e.Entrees[3].G = 0.62f; e.Entrees[3].D = 0.55f; e.Entrees[3].Envois[0] = true;
            e.Entrees[4].Label = "Discord"; e.Entrees[4].G = 0.2f; e.Entrees[4].D = 0.18f; e.Entrees[4].Envois[0] = true; e.Entrees[4].Envois[1] = true;
            return e;
        }

        private static void Pomper() { for (int k = 0; k < 3; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } }

        /// <summary>
        /// Essais de l'outil « Audio jeu » : le fichier écrit pour Equalizer APO (dont les deux valeurs de contrôle du
        /// cahier des charges), la détection du jeu, le choix de la sortie, et les écritures (config.txt jamais modifié
        /// en dehors de la ligne Include, Historique, annulation, désinstallation) dans un dossier d'essai.
        /// </summary>
        private static void EssaisAudioJeu(System.Text.StringBuilder rapport, ref int erreurs)
        {
            int avant = erreurs;
            var echecs = new System.Collections.Generic.List<string>();
            Action<bool, string> verifier = (ok, quoi) => { if (!ok) echecs.Add(quoi); };
            Func<string, string[]> lignes = t => t.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            var competitif = AudioJeu.Profil("competitif").Gains;

            // ---- valeur de contrôle 1 : « Pas / competitif », force 100 %, niveau 0, rien d'autre
            var r1 = new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone() };
            string f1 = AudioJeu.Generer(r1, "");
            string attendu1 = string.Join("\r\n", new[]
            {
                "# MW Sound Optimizer 3.0 - fichier genere automatiquement",
                "If: (sizeof(regexSearch(\"capture\", stage)) == 0)",
                "Preamp: -5.2 dB",
                "Filter 1: ON LSC Fc 100 Hz Gain -5.0 dB Q 0.70",
                "Filter 2: ON PK Fc 250 Hz Gain -3.0 dB Q 1.00",
                "Filter 3: ON PK Fc 1200 Hz Gain 2.0 dB Q 1.20",
                "Filter 4: ON PK Fc 2500 Hz Gain 4.0 dB Q 1.40",
                "Filter 5: ON PK Fc 4000 Hz Gain 3.0 dB Q 1.50",
                "Filter 6: ON PK Fc 7500 Hz Gain -3.0 dB Q 2.00",
                "EndIf:",
            }) + "\r\n";
            verifier(f1 == attendu1, "contrôle 1 : fichier inattendu :\n" + f1);
            verifier(lignes(f1).Count(x => x.StartsWith("Filter ")) == 6 && lignes(f1).Contains("Preamp: -5.2 dB"), "contrôle 1 : 6 filtres et Preamp -5.2 dB");

            // ---- valeur de contrôle 2 : même profil + passe-haut 90 Hz + largeur 50 % + inversion + balance +2, sur une sortie précise
            var r2 = new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone(), CoupeBas = 90, Largeur = 50, Inversion = true, Balance = 2 };
            string f2 = AudioJeu.Generer(r2, "{0A1B2C3D-4E5F-6789-ABCD-EF0123456789}");
            string attendu2 = string.Join("\r\n", new[]
            {
                "# MW Sound Optimizer 3.0 - fichier genere automatiquement",
                "If: (sizeof(regexSearch(\"0a1b2c3d-4e5f-6789-abcd-ef0123456789\", tolower(deviceGuid))) > 0) and (sizeof(regexSearch(\"capture\", stage)) == 0)",
                "Preamp: -7.2 dB",
                "Filter 1: ON HP Fc 90 Hz",
                "Filter 2: ON LSC Fc 100 Hz Gain -5.0 dB Q 0.70",
                "Filter 3: ON PK Fc 250 Hz Gain -3.0 dB Q 1.00",
                "Filter 4: ON PK Fc 1200 Hz Gain 2.0 dB Q 1.20",
                "Filter 5: ON PK Fc 2500 Hz Gain 4.0 dB Q 1.40",
                "Filter 6: ON PK Fc 4000 Hz Gain 3.0 dB Q 1.50",
                "Filter 7: ON PK Fc 7500 Hz Gain -3.0 dB Q 2.00",
                "Copy: L=1.250*R+-0.250*L R=1.250*L+-0.250*R",
                "Channel: L",
                "Preamp: -2.0 dB",
                "Channel: all",
                "EndIf:",
            }) + "\r\n";
            verifier(f2 == attendu2, "contrôle 2 : fichier inattendu :\n" + f2);

            // ---- autres règles du format
            verifier(AudioJeu.Generer(new ReglagesAudioJeu(), "") == "# MW Sound Optimizer : desactive\r\n", "égaliseur coupé : une seule ligne de commentaire");
            var r3 = new ReglagesAudioJeu { Actif = true, Gains = (double[])AudioJeu.Profil("immersion").Gains.Clone() };
            var l3 = lignes(AudioJeu.Generer(r3, "")).Where(x => x.StartsWith("Filter ")).ToArray();
            verifier(l3.Length == 5 && l3[3] == "Filter 4: ON PK Fc 2500 Hz Gain -1.0 dB Q 1.40" && l3[4] == "Filter 5: ON PK Fc 7500 Hz Gain 1.0 dB Q 2.00" && !l3.Any(x => x.Contains("4000")), "bande à gain nul omise, filtres numérotés à la suite");
            r3.Intensite = 0;
            verifier(!AudioJeu.Generer(r3, "").Contains("Filter ") && AudioJeu.Generer(r3, "").Contains("Preamp: 0.0 dB"), "force 0 % : aucun filtre, Preamp 0.0 dB");
            var r4 = new ReglagesAudioJeu { Actif = true, Gains = new double[] { -8, 12, 0, 6, 2.5, 0 }, Intensite = 150 };
            string f4 = AudioJeu.Generer(r4, "");
            verifier(f4.Contains("Fc 100 Hz Gain -12.0 dB") && f4.Contains("Fc 250 Hz Gain 12.0 dB") && f4.Contains("Fc 2500 Hz Gain 9.0 dB"), "gain effectif = gain × force, borné à ±12 dB :\n" + f4);
            r4.Intensite = 50;
            verifier(AudioJeu.Generer(r4, "").Contains("Fc 4000 Hz Gain 1.2 dB"), "arrondi au plus proche, pair si égalité (2,5 dB × 50 % = 1,25 → 1.2) :\n" + AudioJeu.Generer(r4, ""));
            var r5 = new ReglagesAudioJeu { Actif = true, Gains = new double[6], Inversion = true, Balance = -1.5, Niveau = 3 };
            string f5 = AudioJeu.Generer(r5, "");
            verifier(f5.Contains("Copy: L=R R=L\r\nChannel: R\r\nPreamp: -1.5 dB\r\nChannel: all\r\nEndIf:") && f5.Contains("Preamp: 3.0 dB"), "inversion seule et balance à gauche :\n" + f5);
            r5.Inversion = false; r5.Balance = 0; r5.Largeur = 100;
            verifier(AudioJeu.Generer(r5, "").Contains("Copy: L=1.500*L+-0.500*R R=1.500*R+-0.500*L") && AudioJeu.Generer(r5, "").Contains("Preamp: -0.5 dB"), "largeur 100 % : w = 0,5 et préampli compensé :\n" + AudioJeu.Generer(r5, ""));
            verifier(Math.Abs(AudioJeu.Reponse("PK", 2500, 4, 1.4, 2500) - 4) < 0.001 && Math.Abs(AudioJeu.Reponse("HP", 90, 0, 0.7071, 90) + 3.01) < 0.02 && Math.Abs(AudioJeu.Reponse("LSC", 100, -5, 0.7, 20) + 5) < 0.2, "réponse des filtres (cloche au centre, passe-haut à −3 dB, plateau des graves)");

            // ---- réglages : bornes, et relecture quelle que soit la langue de Windows (virgule décimale)
            var cultureAvant = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                var r6 = new ReglagesAudioJeu { Actif = true, Gains = new double[] { 2.5, -0.5, 0, 11.5, -12, 4 }, Intensite = 135, Niveau = -2.5, Balance = 1.5, Largeur = 35, CoupeBas = 120, Inversion = true, AutoJeu = true, Cible = "0a1b2c3d-4e5f-6789-abcd-ef0123456789" };
                var relu = ReglagesAudioJeu.DepuisJson(Json.Lire(Json.Ecrire(r6.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                verifier(relu.Gains.SequenceEqual(r6.Gains) && relu.Intensite == 135 && relu.Niveau == -2.5 && relu.Balance == 1.5 && relu.Largeur == 35 && relu.CoupeBas == 120 && relu.Inversion && relu.AutoJeu && relu.Actif && relu.Cible == r6.Cible, "réglages relus à l'identique (langue française)");
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = cultureAvant; }
            var r7 = new ReglagesAudioJeu { Gains = new double[] { 99, -99, 0.26, double.NaN, 1, 1 }, Intensite = 900, Niveau = 40, Balance = -40, Largeur = -5, CoupeBas = 75, Cible = "n'importe quoi" }.Borner();
            verifier(r7.Gains.SequenceEqual(new double[] { 12, -12, 0.5, 0, 1, 1 }) && r7.Intensite == 150 && r7.Niveau == 6 && r7.Balance == -6 && r7.Largeur == 0 && r7.CoupeBas == 0 && r7.Cible == "auto", "réglages ramenés dans leurs bornes");
            verifier(AudioJeu.NomProfil(r1) == "Pas / compétitif" && AudioJeu.NomProfil(r4) == "Personnalisé" && AudioJeu.Titre(r1) == "Audio jeu : égaliseur actif (Pas / compétitif)" && AudioJeu.Titre(new ReglagesAudioJeu()) == "Audio jeu : égaliseur coupé", "profil en cours et ligne de l'Historique");

            // ---- détection du jeu (lecture seule) et choix de la sortie
            foreach (var exe in new[] { "cod.exe", "COD.EXE", "cod23-cod.exe", "sp24-cod.exe", "cod-hq.exe", "codhq.exe", "ModernWarfare.exe", "Warzone.exe", "BlackOps6.exe", "blackopscoldwar.exe", "Vanguard.exe" })
                verifier(AudioJeu.EstJeu(exe), "jeu non reconnu : " + exe);
            foreach (var exe in new[] { "chrome.exe", "codex.exe", "mycod.exe", "cod.exe.bak", "cod", "steam.exe", "warzone2.exe", "cod2-cod.exe", null })
                verifier(!AudioJeu.EstJeu(exe), "pris à tort pour le jeu : " + exe);
            verifier(AudioJeu.JeuDetecte() == null || AudioJeu.EstJeu(AudioJeu.JeuDetecte()), "lecture de la liste des programmes");
            string ga = "11111111-2222-3333-4444-555555555555", gb = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", gc = "99999999-8888-7777-6666-555555555555";
            var sorties = new System.Collections.Generic.List<SortieAudio> { new SortieAudio { Guid = ga, Nom = "Casque", Carte = "USB" }, new SortieAudio { Guid = gb } };
            int etat;
            verifier(AudioJeu.Resoudre("auto", sorties, "{" + ga.ToUpperInvariant() + "}", out etat) == ga && etat == 0, "Auto : la sortie par défaut a Equalizer APO");
            verifier(AudioJeu.Resoudre("auto", sorties, gc, out etat) == "" && etat == 1, "Auto : la sortie par défaut ne l'a pas → toutes, avec avertissement");
            verifier(AudioJeu.Resoudre("auto", sorties, "", out etat) == "" && etat == 1, "Auto : sortie par défaut inconnue → toutes, avec avertissement");
            verifier(AudioJeu.Resoudre("toutes", sorties, ga, out etat) == "" && etat == 0, "Toutes");
            verifier(AudioJeu.Resoudre(gb, sorties, ga, out etat) == gb && etat == 0 && AudioJeu.Resoudre(gc, sorties, ga, out etat) == gc && etat == 2, "sortie précise, présente puis absente");
            verifier(AudioJeu.Resoudre("auto", new System.Collections.Generic.List<SortieAudio>(), ga, out etat) == "" && etat == 3, "aucune sortie avec Equalizer APO");
            verifier(sorties[0].Libelle == "Casque (USB)" && sorties[1].Libelle == gb, "nom lisible d'une sortie");

            // ---- écritures, dans un dossier d'essai
            string racine = Path.Combine(Path.GetTempPath(), "velox-essai-audio-" + Guid.NewGuid().ToString("N"));
            string dossier = Path.Combine(racine, "config"), documents = Path.Combine(racine, "documents");
            string fichier = Path.Combine(dossier, AudioJeu.NomFichier), config = Path.Combine(dossier, "config.txt"), fReglages = Path.Combine(racine, "audio-jeu.json");
            string documentsAvant = Environment.GetEnvironmentVariable("NP_DOCUMENTS");
            var latin = System.Text.Encoding.Latin1;
            Func<int> notes = () => Historique.Lire().Count(m => m.Type == "audiojeu");
            try
            {
                Directory.CreateDirectory(documents);
                Environment.SetEnvironmentVariable("NP_DOCUMENTS", documents);   // l'Historique des essais reste dans le dossier d'essai
                AudioJeu.DossierEssai = dossier; AudioJeu.ReglagesEssai = fReglages;

                // Equalizer APO absent : rien n'est fait
                verifier(!AudioJeu.Present && !AudioJeu.Etat().Present && AudioJeu.Appliquer(r1.Copie(), "", true) == AudioJeu.Absent && !Directory.Exists(dossier) && AudioJeu.Retirer() == 0, "Equalizer APO absent : rien n'est créé");

                // config.txt avec d'autres traitements, un caractère accentué, et sans fin de ligne à la fin
                Directory.CreateDirectory(dossier);
                byte[] origine = latin.GetBytes("Preamp: -6 dB\r\nInclude: YouSound\\yousound.txt\r\n# café : Include: Peace.txt\r\nInclude: HeSuVi\\hesuvi.txt");
                File.WriteAllBytes(config, origine);
                var coupe = new ReglagesAudioJeu { Gains = (double[])competitif.Clone() };
                verifier(AudioJeu.Appliquer(coupe.Copie(), "", true) == "" && !File.Exists(fichier) && File.ReadAllBytes(config).SequenceEqual(origine) && notes() == 0, "égaliseur coupé et aucun fichier : rien n'est créé, rien n'est noté");
                File.Delete(fReglages);   // (comme au tout premier usage : aucun réglage enregistré)
                var e0 = AudioJeu.Etat();
                verifier(e0.Present && !e0.Fichier && !e0.Actif && !e0.Include && string.Join(",", e0.Autres) == "YouSound,HeSuVi", "état : autres traitements trouvés (les commentaires ne comptent pas) : " + string.Join(",", e0.Autres));

                // activation : fichier écrit, ligne Include ajoutée à la fin, le reste de config.txt intact à l'octet près
                var actif = r1.Copie();
                verifier(AudioJeu.Appliquer(actif, ga, true) == "" && actif.CibleEcrite == ga, "activation");
                verifier(File.ReadAllText(fichier, System.Text.Encoding.ASCII) == AudioJeu.Generer(r1, ga) && File.ReadAllBytes(fichier)[0] == (byte)'#', "fichier de l'égaliseur écrit tel quel, sans marque d'encodage");
                verifier(File.ReadAllBytes(config).SequenceEqual(origine.Concat(latin.GetBytes("\r\nInclude: MW_optimizer.txt\r\n"))), "config.txt = l'original + la ligne Include à la fin");
                var e1 = AudioJeu.Etat();
                verifier(e1.Actif && e1.Include && e1.Fichier && e1.Contenu == AudioJeu.Generer(r1, ga), "état après activation");
                byte[] configActif = File.ReadAllBytes(config);
                var extreme = r1.Copie(); extreme.Gains = (double[])AudioJeu.Profil("extreme").Gains.Clone();
                verifier(AudioJeu.Appliquer(extreme, ga, true) == "" && AudioJeu.Appliquer(extreme.Copie(), ga, true) == "" && File.ReadAllBytes(config).SequenceEqual(configActif) && File.ReadAllText(fichier).Contains("Gain -8.0 dB"), "autre profil : le fichier suit, config.txt ne bouge plus");
                // config.txt en lecture seule (laissé ainsi par HeSuVi, Peace ou une réinstallation) avec la ligne Include déjà
                // là : l'égaliseur s'allume quand même (il était refusé : « Windows refuse l'écriture… »)
                var coupeLs = extreme.Copie(); coupeLs.Actif = false;
                verifier(AudioJeu.Appliquer(coupeLs, ga, true) == "" && !AudioJeu.Etat().Actif, "lecture seule : égaliseur coupé d'abord");
                File.SetAttributes(config, File.GetAttributes(config) | FileAttributes.ReadOnly);
                string errLs;
                try { errLs = AudioJeu.Appliquer(extreme.Copie(), ga, true); }
                finally { File.SetAttributes(config, File.GetAttributes(config) & ~FileAttributes.ReadOnly); }
                verifier(errLs == "" && AudioJeu.Etat().Actif && File.ReadAllText(fichier).Contains("Gain -8.0 dB") && File.ReadAllBytes(config).SequenceEqual(configActif), "config.txt en lecture seule, ligne Include déjà là : l'égaliseur se rallume (" + errLs + ")");
                var arret = extreme.Copie(); arret.Actif = false;
                verifier(AudioJeu.Appliquer(arret, ga, true) == "" && File.ReadAllText(fichier) == "# MW Sound Optimizer : desactive\r\n" && File.ReadAllBytes(config).SequenceEqual(configActif) && !AudioJeu.Etat().Actif && arret.CibleEcrite == "", "égaliseur coupé : une ligne de commentaire");

                // Historique : ces changements rapprochés forment une seule ligne, qui s'annule d'un coup
                var h = Historique.Lire().Where(m => m.Type == "audiojeu").ToList();
                verifier(h.Count == 1 && h[0].Titre == "Audio jeu : égaliseur coupé" && Json.Bool(h[0].Donnees, "IncludeAjoute") && !Json.Bool(h[0].Donnees, "Existait"), "Historique : une ligne pour les changements rapprochés (" + h.Count + ")");
                verifier(AudioJeu.Lire().Gains.SequenceEqual(extreme.Gains) && !AudioJeu.Lire().Actif, "réglages enregistrés");
                bool prevenu = false; Action surAnnule = () => prevenu = true;
                AudioJeu.Annule += surAnnule;
                verifier(h.Count == 1 && Historique.Annuler(h[0]) == "" && prevenu, "annulation");
                AudioJeu.Annule -= surAnnule;
                verifier(!File.Exists(fichier) && File.ReadAllBytes(config).SequenceEqual(origine) && !File.Exists(fReglages), "après annulation : fichier retiré, config.txt revenu à l'octet près, réglages d'avant");

                // le fichier existe déjà (écrit par le prototype) et config.txt l'inclut déjà, en fins de ligne Unix
                Historique.Modifier(l => { l.Clear(); return true; });
                byte[] proto = latin.GetBytes("# MW Sound Optimizer 3.0 - fichier genere automatiquement\nIf: (sizeof(regexSearch(\"capture\", stage)) == 0)\nPreamp: -3.0 dB\nEndIf:\n");
                byte[] configProto = latin.GetBytes("Include: MW_optimizer.txt\nInclude: HeSuVi\\hesuvi.txt\n");
                File.WriteAllBytes(fichier, proto); File.WriteAllBytes(config, configProto);
                AudioJeu.FusionSecondes = 0;   // chaque changement a sa ligne
                var a1 = r1.Copie(); var a2 = extreme.Copie();
                verifier(AudioJeu.Etat().Actif && AudioJeu.Appliquer(a1, "", true) == "" && AudioJeu.Appliquer(a2, "", true) == "" && File.ReadAllBytes(config).SequenceEqual(configProto), "fichier du prototype remplacé, config.txt déjà complet : pas touché");
                h = Historique.Lire().Where(m => m.Type == "audiojeu").ToList();
                verifier(h.Count == 2 && !Json.Bool(h[0].Donnees, "IncludeAjoute") && Json.Bool(h[0].Donnees, "Existait") && h[1].Titre == "Audio jeu : égaliseur actif (Pas extrême)", "Historique : une ligne par changement éloigné (" + h.Count + ")");
                verifier(h.Count == 2 && Historique.Annuler(h[1]) == "" && File.ReadAllText(fichier) == AudioJeu.Generer(r1, "") && AudioJeu.Lire().Gains.SequenceEqual(competitif), "annuler le dernier changement : retour à l'état précédent (fichier et réglages)");
                verifier(h.Count == 2 && Historique.Annuler(h[0]) == "" && File.ReadAllBytes(fichier).SequenceEqual(proto) && File.ReadAllBytes(config).SequenceEqual(configProto), "annuler le premier : le fichier du prototype revient à l'octet près, sa ligne Include reste");

                // bascule automatique (Auto Warzone) : pas de ligne en plus, sauf si elle a dû compléter config.txt
                Historique.Modifier(l => { l.Clear(); return true; });
                File.Delete(fichier); File.WriteAllBytes(config, origine); File.Delete(fReglages);
                var auto = r1.Copie(); auto.Actif = false; auto.AutoJeu = true;
                verifier(AudioJeu.Appliquer(auto, "", true, true) == "" && notes() == 1 && !File.Exists(fichier), "Auto Warzone activé : noté même sans changement immédiat");
                auto.Actif = true;
                verifier(AudioJeu.Appliquer(auto, "", false) == "" && notes() == 1 && Json.Bool(Historique.Lire().Last().Donnees, "IncludeAjoute") && AudioJeu.Etat().Include, "le jeu se lance : pas de nouvelle ligne, mais l'ajout de l'Include est rattaché au choix noté");
                auto.Actif = false;
                verifier(AudioJeu.Appliquer(auto, "", false) == "" && notes() == 1, "le jeu se ferme : pas de nouvelle ligne");
                verifier(Historique.Annuler(Historique.Lire().Last()) == "" && !File.Exists(fichier) && File.ReadAllBytes(config).SequenceEqual(origine), "annuler Auto Warzone : fichier retiré, config.txt revenu à l'octet près");

                // config.txt en UTF-16, puis désinstallation : la ligne et le fichier sont retirés, le reste est intact
                byte[] utf16 = new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes("Preamp: -1 dB\r\n# été ♫\r\n")).ToArray();
                File.WriteAllBytes(config, utf16);
                verifier(AudioJeu.Appliquer(r1.Copie(), "", true) == "" && File.ReadAllBytes(config).SequenceEqual(utf16.Concat(System.Text.Encoding.Unicode.GetBytes("Include: MW_optimizer.txt\r\n"))) && AudioJeu.Etat().Include, "config.txt en UTF-16 : la ligne est ajoutée dans le même encodage");
                verifier(AudioJeu.Retirer() == 0 && !File.Exists(fichier) && File.ReadAllBytes(config).SequenceEqual(utf16), "désinstallation : fichier et ligne Include retirés, config.txt revenu à l'octet près");
                byte[] milieu = latin.GetBytes("ï»¿Include: MW_optimizer.txt\r\nPreamp: -2 dB\r\n  Include :  mw_OPTIMIZER.TXT  \r\n# Include: MW_optimizer.txt\r\ninclude: MW_optimizer.txt\r\nInclude: MW_optimizer.txt.bak\r\nFin");
                File.WriteAllBytes(config, milieu); File.WriteAllText(fichier, "x");
                verifier(AudioJeu.Etat().Include && AudioJeu.Retirer() == 0 && !File.Exists(fichier) && File.ReadAllBytes(config).SequenceEqual(latin.GetBytes("ï»¿Preamp: -2 dB\r\n# Include: MW_optimizer.txt\r\ninclude: MW_optimizer.txt\r\nInclude: MW_optimizer.txt.bak\r\nFin")), "seules les vraies lignes Include de l'égaliseur sont retirées (marque d'encodage, commentaire et autres lignes gardés)");
                verifier(AudioJeu.Retirer() == 0, "désinstallation sans rien à retirer");

                // bouton « Comparer » : égaliseur coupé pendant l'appui, puis le même fichier ; un fichier d'un autre outil n'est pas touché
                File.WriteAllBytes(config, origine);
                var cmp = r1.Copie();
                verifier(AudioJeu.Appliquer(cmp, "", true) == "", "comparer : préparation");
                string ecritCmp = File.ReadAllText(fichier);
                int notesCmp = notes();
                verifier(AudioJeu.Comparer(true, AudioJeu.Generer(cmp, "")) == "" && File.ReadAllText(fichier) == "# MW Sound Optimizer : desactive\r\n"
                    && AudioJeu.Comparer(false, AudioJeu.Generer(cmp, "")) == "" && File.ReadAllText(fichier) == ecritCmp && notes() == notesCmp && AudioJeu.Lire().Actif, "comparer : coupé pendant l'appui, puis rétabli, sans Historique ni réglages changés");
                File.WriteAllText(fichier, "Preamp: -3 dB\r\n");
                verifier(AudioJeu.Comparer(true, AudioJeu.Generer(cmp, "")) != "" && File.ReadAllText(fichier) == "Preamp: -3 dB\r\n", "comparer : fichier d'un autre outil pas touché");

                // ---- son 7.1 virtuel : pilotage de HeSuVi (seulement deact.txt, conv.txt, conv44.txt)
                {
                    string hs = Path.Combine(dossier, "HeSuVi"), hr = Path.Combine(hs, "hrir");
                    verifier(!NettoyagePC.HeSuVi.Etat().Present && NettoyagePC.HeSuVi.Appliquer(true, null) != "" && !Directory.Exists(hs), "HeSuVi absent : rien n'est créé");
                    Directory.CreateDirectory(Path.Combine(hr, "44"));
                    File.WriteAllText(Path.Combine(hs, "hesuvi.txt"), "Include: deact.txt\r\n");
                    foreach (var n in new[] { "gsx", "atmos", "none", "zzz_autre" }) File.WriteAllBytes(Path.Combine(hr, n + ".wav"), new byte[] { 1 });
                    File.WriteAllBytes(Path.Combine(hr, "44", "gsx.wav"), new byte[] { 1 });
                    File.WriteAllText(Path.Combine(hr, "info.csv"), "gsx;Sennheiser GSX\natmos;Dolby Atmos\n", System.Text.Encoding.UTF8);
                    File.WriteAllText(Path.Combine(hs, "deact.txt"), "Eval: active=false\r\n");
                    File.WriteAllText(Path.Combine(hs, "conv.txt"), "Convolution: hrir\\atmos.wav\r\n");
                    File.WriteAllText(Path.Combine(hs, "devna.txt"), "Eval: device=\"Casque\"\r\n");
                    string cfgAvant = File.ReadAllText(config);
                    File.WriteAllText(config, "Preamp: -6 dB\r\n");
                    int fusionAvant = AudioJeu.FusionSecondes; AudioJeu.FusionSecondes = 120;
                    var eh = NettoyagePC.HeSuVi.Etat();
                    verifier(eh.Present && !eh.Inclus && !eh.Actif && eh.Modele == "atmos" && eh.Appareil == "Casque", "HeSuVi : état lu (" + eh.Modele + ")");
                    verifier(eh.Modeles.Select(m => m.Nom).SequenceEqual(new[] { "gsx", "atmos", "zzz_autre" }) && eh.Modeles[0].Description == "Sennheiser GSX", "HeSuVi : modèles installés, conseillés d'abord, « none » écarté");
                    File.WriteAllText(config, "Preamp: -6 dB\r\nInclude: HeSuVi\\hesuvi.txt\r\n");
                    verifier(NettoyagePC.HeSuVi.Etat().Inclus, "HeSuVi : branché dans config.txt");
                    Historique.Modifier(l => { l.Clear(); return true; });
                    verifier(NettoyagePC.HeSuVi.Appliquer(null, "../../x") != "" && NettoyagePC.HeSuVi.Appliquer(null, "inconnu") != "" && File.ReadAllText(Path.Combine(hs, "conv.txt")) == "Convolution: hrir\\atmos.wav\r\n", "HeSuVi : modèle absent ou invalide refusé");
                    string cfgH = File.ReadAllText(config);
                    verifier(NettoyagePC.HeSuVi.Appliquer(true, "gsx") == "" && NettoyagePC.HeSuVi.Etat().Actif && NettoyagePC.HeSuVi.Etat().Modele == "gsx"
                        && File.ReadAllText(Path.Combine(hs, "conv44.txt")) == "Convolution: hrir\\44\\gsx.wav\r\n" && File.ReadAllText(config) == cfgH, "HeSuVi : allumé en GSX (44,1 kHz aussi), config.txt pas touché");
                    verifier(NettoyagePC.HeSuVi.Appliquer(false, null) == "" && !NettoyagePC.HeSuVi.Etat().Actif, "HeSuVi : coupé");
                    var hh = Historique.Lire().Where(m => m.Type == "hesuvi").ToList();
                    verifier(hh.Count == 1 && Historique.Annuler(hh[0]) == "" && File.ReadAllText(Path.Combine(hs, "deact.txt")) == "Eval: active=false\r\n"
                        && File.ReadAllText(Path.Combine(hs, "conv.txt")) == "Convolution: hrir\\atmos.wav\r\n" && !File.Exists(Path.Combine(hs, "conv44.txt")), "HeSuVi : annulation (fusionnée), état d'avant à l'octet près, conv44.txt qui n'existait pas retiré");
                    var piege = new Modif { Type = "hesuvi", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Avant", new System.Collections.Generic.Dictionary<string, object> { { "conv.txt", Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("Include: C:\\piege.txt\r\n")) } } } } };
                    var piege2 = new Modif { Type = "hesuvi", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Avant", new System.Collections.Generic.Dictionary<string, object> { { "..\\config.txt", "" } } } } };
                    verifier(NettoyagePC.HeSuVi.Annuler(piege) != "" && NettoyagePC.HeSuVi.Annuler(piege2) != "" && NettoyagePC.HeSuVi.Annuler(new Modif { Type = "hesuvi", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Avant", new System.Collections.Generic.Dictionary<string, object> { { "deact.txt", Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("Eval: x=os.execute(1)\r\n")) } } } } }) != "" && File.ReadAllText(Path.Combine(hs, "conv.txt")) == "Convolution: hrir\\atmos.wav\r\n" && File.Exists(config), "HeSuVi : entrée d'historique piégée refusée");
                    verifier(Directory.GetFiles(hs, "*.velox-tmp").Length == 0, "HeSuVi : aucun fichier temporaire laissé");
                    File.WriteAllText(config, cfgAvant); Directory.Delete(hs, true); AudioJeu.FusionSecondes = fusionAvant;
                    Historique.Modifier(l => { l.Clear(); return true; });
                }

                // Windows refuse l'écriture (fichier en lecture seule) : rien n'est modifié, et c'est dit
                File.WriteAllBytes(config, origine); File.WriteAllBytes(fichier, proto);
                File.SetAttributes(fichier, FileAttributes.ReadOnly);
                string refus = AudioJeu.Appliquer(r1.Copie(), "", true);
                File.SetAttributes(fichier, FileAttributes.Normal);
                if (refus == "") rapport.AppendLine("Audio jeu (refus d'accès) : non essayé ici (ce compte écrit malgré la lecture seule)");
                else verifier(refus == AudioJeu.Refus && File.ReadAllBytes(fichier).SequenceEqual(proto) && File.ReadAllBytes(config).SequenceEqual(origine), "refus d'accès : rien n'est modifié (" + refus + ")");
                verifier(Directory.GetFiles(dossier, "*.velox-tmp").Length == 0, "écriture d'un seul coup : aucun fichier temporaire laissé dans le dossier d'Equalizer APO");
            }
            finally
            {
                AudioJeu.DossierEssai = null; AudioJeu.ReglagesEssai = null; AudioJeu.FusionSecondes = 120;
                Environment.SetEnvironmentVariable("NP_DOCUMENTS", documentsAvant);
                try { if (File.Exists(fichier)) File.SetAttributes(fichier, FileAttributes.Normal); Directory.Delete(racine, true); } catch { }
            }

            // ---- lot 2 : spectre, Voicemeeter, sortie par défaut, raccourcis (logique, sans Windows)
            {
                // sinusoïde à −6 dB sur une case exacte de l'analyse (48 kHz, 1031,25 Hz) : sa bande à −6 dB, les autres bien plus bas
                var sin = new float[AnalyseurSpectre.Taille];
                for (int n = 0; n < sin.Length; n++) sin[n] = (float)(0.5 * Math.Sin(2 * Math.PI * 1031.25 * n / 48000));
                var sp = AnalyseurSpectre.Analyser(sin, 48000);
                int maxi = Array.IndexOf(sp, sp.Max());
                double centre = AnalyseurSpectre.Centres[maxi];
                verifier(Math.Abs(sp.Max() + 6.02) < 0.3 && centre > 900 && centre < 1200 && sp[2] < -60 && sp[sp.Length - 3] < -60, "spectre : sinusoïde à 1 kHz, −6 dB (max " + sp.Max() + " dB à " + Math.Round(centre) + " Hz, graves " + sp[2] + ", aigus " + sp[sp.Length - 3] + ")");
                verifier(AnalyseurSpectre.Analyser(new float[AnalyseurSpectre.Taille], 48000).All(x => x <= -170), "spectre : silence");
                verifier(Math.Abs(AnalyseurSpectre.Centres[0] - 20 * Math.Pow(1000, 0.5 / AnalyseurSpectre.NbBandes)) < 0.01 && AnalyseurSpectre.Centres.Last() < 20000, "spectre : bandes de 20 Hz à 20 kHz");

                // Voicemeeter : bus et canaux de niveaux (Voicemeeter Remote API), noms de paramètres autorisés, réglages de l'égaliseur
                var d1 = Voicemeeter.Disposition(1); var d2 = Voicemeeter.Disposition(2); var d3 = Voicemeeter.Disposition(3);
                verifier(string.Join(",", d1.Select(x => x.Nom + x.PremierCanal)) == "A0,B8" && string.Join(",", d2.Select(x => x.Nom + x.PremierCanal)) == "A10,A28,A316,B124,B232"
                    && d3.Count == 8 && d3[5].Nom == "B1" && d3[5].PremierCanal == 40 && d3[7].PremierCanal == 56 && d3.Count(x => x.Physique) == 5, "Voicemeeter : bus et canaux");
                verifier(Voicemeeter.ParametreAutorise("Bus[0].EQ.on") && Voicemeeter.ParametreAutorise("Bus[4].EQ.channel[1].cell[5].gain") && Voicemeeter.ParametreAutorise("Bus[7].EQ.channel[0].Trim")
                    && Voicemeeter.ParametreAutorise("Bus[0].Gain") && Voicemeeter.ParametreAutorise("Strip[0].Mute") && !Voicemeeter.ParametreAutorise("Bus[0].EQ.channel[2].cell[0].gain") && !Voicemeeter.ParametreAutorise("Strip[0].Comp") && !Voicemeeter.ParametreAutorise("Command.Shutdown") && !Voicemeeter.ParametreAutorise("Bus[0].EQ.on;Strip[0].Mute=1") && !Voicemeeter.ParametreAutorise(null), "Voicemeeter : paramètres autorisés");
                var vm = Voicemeeter.ScriptEq(new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone(), Balance = 2 }, 0);
                verifier(vm.Count == 1 + 2 * (6 * 5 + 1) && vm["Bus[0].EQ.on"] == 1 && vm["Bus[0].EQ.channel[0].cell[0].type"] == 5 && vm["Bus[0].EQ.channel[1].cell[3].type"] == 0
                    && vm["Bus[0].EQ.channel[0].cell[3].f"] == 2500 && vm["Bus[0].EQ.channel[1].cell[3].gain"] == 4 && vm["Bus[0].EQ.channel[0].cell[0].q"] == 1 && vm["Bus[0].EQ.channel[0].cell[5].q"] == 2
                    && vm["Bus[0].EQ.channel[1].Trim"] == -5.2f && vm["Bus[0].EQ.channel[0].Trim"] == -7.2f, "Voicemeeter : égaliseur (plateau grave, cloches, Q, compensation, balance)");
                var vm2 = Voicemeeter.ScriptEq(new ReglagesAudioJeu { Actif = false, Gains = (double[])competitif.Clone(), CoupeBas = 90 }, 3);
                verifier(vm2["Bus[3].EQ.on"] == 0 && vm2["Bus[3].EQ.channel[0].cell[0].type"] == 4 && vm2["Bus[3].EQ.channel[0].cell[0].f"] == 90 && vm2["Bus[3].EQ.channel[1].cell[0].on"] == 1 && vm2.Keys.All(Voicemeeter.ParametreAutorise), "Voicemeeter : coupe-explosions dans la première cellule, égaliseur coupé");
                string sc = Voicemeeter.Script(new System.Collections.Generic.Dictionary<string, float> { { "Bus[0].EQ.on", 1 }, { "Bus[0].EQ.channel[0].Trim", -5.25f }, { "Strip[0].Comp", 1 }, { "Command.Shutdown", 1 } });
                verifier(sc == "Bus[0].EQ.on=1;Bus[0].EQ.channel[0].Trim=-5.25", "Voicemeeter : script (point décimal, paramètres inconnus écartés) : " + sc);
                verifier(Voicemeeter.Annuler(new Modif { Type = "voicemeeter", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Avant", new System.Collections.Generic.Dictionary<string, object> { { "Command.Shutdown", 1 } } } } }).StartsWith("entrée de l'historique invalide")
                    && Voicemeeter.Annuler(new Modif { Type = "voicemeeter" }).StartsWith("entrée de l'historique invalide"), "Voicemeeter : annulation refusée pour un paramètre inconnu");

                // sortie par défaut : seuls de vrais identifiants de sortie sont acceptés
                verifier(AudioWindows.IdValide("{0.0.0.00000000}.{0A1B2C3D-4E5F-6789-ABCD-EF0123456789}") && AudioWindows.GuidDe("{0.0.0.00000000}.{0A1B2C3D-4E5F-6789-ABCD-EF0123456789}") == "0a1b2c3d-4e5f-6789-abcd-ef0123456789"
                    && !AudioWindows.IdValide("{0.0.1.00000000}.{0a1b2c3d-4e5f-6789-abcd-ef0123456789}") && !AudioWindows.IdValide("C:\\Windows\\x.dll") && !AudioWindows.IdValide(null), "sortie par défaut : identifiants");
                verifier(AudioWindows.Annuler(new Modif { Type = "sortieaudio", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Console", "pas un identifiant" } } }).StartsWith("entrée de l'historique invalide")
                    && AudioWindows.Annuler(new Modif { Type = "sortieaudio" }) == "", "sortie par défaut : annulation vérifiée");

                // raccourci « profil suivant », nouveaux réglages relus
                verifier(AudioJeu.ProfilSuivant(competitif).Cle == "equilibre" && AudioJeu.ProfilSuivant(AudioJeu.Profil("immersion").Gains).Cle == "competitif" && AudioJeu.ProfilSuivant(AudioJeu.Profil("neutre").Gains).Cle == "competitif" && AudioJeu.ProfilSuivant(new double[] { 1, 2, 3, 4, 5, 6 }).Cle == "competitif", "profil suivant");
                var rv = ReglagesAudioJeu.DepuisJson(Json.Lire(Json.Ecrire(new ReglagesAudioJeu { Raccourcis = true, Moteur = "vm", BusVm = 2, VmEcrit = 2 }.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                var rd = new ReglagesAudioJeu { Moteur = "autre", BusVm = 12, VmEcrit = -9 }.Borner();
                verifier(rv.Raccourcis && rv.Moteur == "vm" && rv.BusVm == 2 && rv.VmEcrit == 2 && rd.Moteur == "apo" && rd.BusVm == 7 && rd.VmEcrit == -1 && !new ReglagesAudioJeu().Raccourcis && new ReglagesAudioJeu().VmEcrit == -1, "réglages : raccourcis, moteur, bus de Voicemeeter");

                // lot 3 : Voicemeeter comme sortie par défaut → l'égaliseur vise l'appareil du bus A (nom éventuellement coupé par Voicemeeter)
                var sv = new System.Collections.Generic.List<SortieAudio>
                {
                    new SortieAudio { Guid = "11111111-2222-3333-4444-555555555555", Nom = "Casque", Carte = "Arctis Nova Pro Wireless" },
                    new SortieAudio { Guid = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", Nom = "Haut-parleurs", Carte = "Realtek(R) Audio" },
                };
                int ev;
                verifier(AudioJeu.EstVoicemeeter("Voicemeeter Input (VB-Audio Voicemeeter VAIO)") && !AudioJeu.EstVoicemeeter("Casque (Arctis)") && !AudioJeu.EstVoicemeeter(null), "Voicemeeter reconnu comme sortie");
                verifier(AudioJeu.SortieVoicemeeter("Casque (Arctis Nova Pro Wireless)", sv) == "11111111-2222-3333-4444-555555555555"
                    && AudioJeu.SortieVoicemeeter("WDM: Haut-parleurs (Realtek(R) Audio)", sv) == "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"
                    && AudioJeu.SortieVoicemeeter("Casque (Arctis Nova Pro Wir", sv) == "11111111-2222-3333-4444-555555555555"
                    && AudioJeu.SortieVoicemeeter("Ca", sv) == "" && AudioJeu.SortieVoicemeeter("", sv) == "" && AudioJeu.SortieVoicemeeter("Voicemeeter Input", sv) == "", "appareil du bus A retrouvé parmi les sorties (nom coupé, préfixe WDM)");
                verifier(AudioJeu.Resoudre("auto", sv, "99999999-8888-7777-6666-555555555555", out ev, "Voicemeeter Input (VB-Audio Voicemeeter VAIO)", "Casque (Arctis Nova Pro Wireless)") == "11111111-2222-3333-4444-555555555555" && ev == 4
                    && AudioJeu.Resoudre("auto", sv, "99999999-8888-7777-6666-555555555555", out ev, "Écran (HDMI)", "Casque (Arctis Nova Pro Wireless)") == "" && ev == 1
                    && AudioJeu.Resoudre("toutes", sv, "99999999-8888-7777-6666-555555555555", out ev, "Voicemeeter Input", "Casque (Arctis Nova Pro Wireless)") == "" && ev == 0, "Auto avec Voicemeeter : l'appareil du bus A, seulement en Auto");

                // processus d'écoute : lignes envoyées puis relues à l'identique, état de Voicemeeter compris
                var spl = Enumerable.Range(0, AnalyseurSpectre.NbBandes).Select(i => (float)(-i * 1.5)).ToArray();
                string lsp = EcouteDirecte.Ligne(spl, 0.5f, 0.25f, "Format audio illisible.");
                EcouteDirecte.Traiter(lsp);
                verifier(EcouteDirecte.Spectre != null && EcouteDirecte.Spectre.Length == spl.Length && Math.Abs(EcouteDirecte.Spectre[10] + 15) < 0.01 && EcouteDirecte.CreteG == 0.5f && EcouteDirecte.CreteD == 0.25f && EcouteDirecte.Erreur == "Format audio illisible.", "écoute : ligne relue (" + lsp.Substring(0, 30) + "…)");
                EcouteDirecte.Traiter(EcouteDirecte.Ligne(null, 0, 0, null));
                EcouteDirecte.Traiter("S 1,2,3 0 0");   // ligne abîmée : ignorée
                verifier(EcouteDirecte.Spectre == null && EcouteDirecte.Erreur == "", "écoute : silence, ligne abîmée ignorée");
                var evm = ExempleVoicemeeter();
                var etatAvant = Voicemeeter.Etat;
                EcouteDirecte.Traiter("V " + Json.Compact(evm.VersJson()));
                var evr = Voicemeeter.Etat;
                verifier(evr.Lance && evr.Type == 2 && evr.Version == "2.1.1.8" && evr.Bus.Count == 5 && evr.Bus[0].Appareil == "Casque (Arctis Nova Pro)" && Math.Abs(evr.Bus[0].G - 0.5f) < 0.001 && evr.Bus[3].Label == "Discord" && evr.EgaliseurNatif, "écoute : état de Voicemeeter relu");
                Voicemeeter.Etat = etatAvant;
                verifier(EtatVoicemeeter.DepuisJson(null) == null && EtatVoicemeeter.DepuisJson(new System.Collections.Generic.Dictionary<string, object> { { "T", 99 } }).Type == 3, "écoute : état de Voicemeeter borné");
                EcouteDirecte.Traiter("V " + Json.Compact(evm.VersJson()));
                var em = Voicemeeter.Etat; Voicemeeter.Etat = etatAvant;
                verifier(em.Entrees.Count == 5 && em.Entrees[3].Label == "Jeu" && Math.Abs(em.Entrees[3].Gain + 4.5f) < 0.01 && em.Entrees[3].Envois.Length == 5 && em.Entrees[3].Envois[0] && !em.Entrees[3].Envois[1]
                    && em.Entrees[2].Muet && em.Bus[1].Muet && Math.Abs(em.Bus[0].Gain + 2) < 0.01 && em.Entrees[3].Virtuelle && !em.Entrees[0].Virtuelle, "table de mixage : entrées, volumes, mute et envois relus");
                var hors = new System.Collections.Generic.Dictionary<string, object> { { "L", true }, { "T", 2 }, { "S", new object[] { new System.Collections.Generic.Dictionary<string, object> { { "i", 99 }, { "k", 500 }, { "c", 999 }, { "r", "1111111111111" } } } } };
                var eh = EtatVoicemeeter.DepuisJson(hors);
                verifier(eh.Entrees.Count == 1 && eh.Entrees[0].Index == 7 && eh.Entrees[0].Gain == 12 && eh.Entrees[0].PremierCanal == 33 && eh.Entrees[0].Envois.Length == 0, "table de mixage : valeurs reçues bornées");
                // disposition des entrées (Voicemeeter Remote API : canaux des niveaux, 2 par entrée physique, 8 par entrée virtuelle)
                verifier(string.Join(",", Voicemeeter.DispositionEntrees(1).Select(x => x.PremierCanal)) == "0,2,4" && string.Join(",", Voicemeeter.DispositionEntrees(2).Select(x => x.PremierCanal)) == "0,2,4,6,14"
                    && string.Join(",", Voicemeeter.DispositionEntrees(3).Select(x => x.PremierCanal)) == "0,2,4,6,8,10,18,26" && Voicemeeter.DispositionEntrees(3).Count(x => x.Virtuelle) == 3, "table de mixage : entrées de chaque version");
                verifier(Voicemeeter.Routes(1).Length == Voicemeeter.Disposition(1).Count && Voicemeeter.Routes(2).Length == Voicemeeter.Disposition(2).Count && Voicemeeter.Routes(3).Length == Voicemeeter.Disposition(3).Count
                    && string.Join(",", Voicemeeter.Routes(1)) == "A1,B1", "table de mixage : un envoi par bus (Voicemeeter : A1 et B1)");
                verifier(Voicemeeter.EntreeVirtuelle("VoiceMeeter Input (VB-Audio VoiceMeeter VAIO)", 1) == 2 && Voicemeeter.EntreeVirtuelle("VoiceMeeter Aux Input (VB-Audio VoiceMeeter AUX VAIO)", 2) == 4
                    && Voicemeeter.EntreeVirtuelle("VoiceMeeter VAIO3 Input (VB-Audio VoiceMeeter VAIO3)", 3) == 7 && Voicemeeter.EntreeVirtuelle("Casque (Arctis Nova Pro)", 2) == -1
                    && Voicemeeter.EntreeVirtuelle("VoiceMeeter Aux Input (VB-Audio VoiceMeeter AUX VAIO)", 1) == -1, "Voicemeeter Input reconnu comme entrée de Voicemeeter");
                // ce que Velox accepte d'écrire dans Voicemeeter
                verifier(Voicemeeter.ValeurValide("Strip[0].Gain", -6) && Voicemeeter.ValeurValide("Bus[7].Gain", 12) && !Voicemeeter.ValeurValide("Strip[0].Gain", 13) && !Voicemeeter.ValeurValide("Strip[0].Gain", -61)
                    && Voicemeeter.ValeurValide("Strip[3].A1", 1) && !Voicemeeter.ValeurValide("Strip[3].A1", 2) && !Voicemeeter.ValeurValide("Strip[3].A6", 1) && !Voicemeeter.ValeurValide("Strip[8].Gain", 0)
                    && !Voicemeeter.ValeurValide("Strip[0].Gain;Bus[0].Mute", 0) && !Voicemeeter.ValeurValide("Strip[0].Label", 0) && !Voicemeeter.ValeurValide("Command.Shutdown", 1)
                    && Voicemeeter.ValeurValide("Bus[0].EQ.channel[0].cell[0].gain", -3) && !Voicemeeter.ValeurValide("Strip[0].Mute", double.NaN), "table de mixage : seuls les réglages connus, dans leurs bornes");
                verifier(Voicemeeter.Mixer(new System.Collections.Generic.Dictionary<string, float> { { "Strip[0].Gain", 40 } }).StartsWith("Réglage de Voicemeeter refusé") && Voicemeeter.Mixer(new System.Collections.Generic.Dictionary<string, float> { { "Bus[0].EQ.on", 1 } }).StartsWith("Réglage de Voicemeeter refusé"), "table de mixage : valeur hors bornes ou égaliseur refusés");
                verifier(Voicemeeter.LabelSur("Velox Studio") == "Velox Studio" && Voicemeeter.LabelSur("a\"b") == null && Voicemeeter.LabelSur("a;Command.Shutdown=1") == null && Voicemeeter.LabelSur(new string('x', 33)) == null
                    && Voicemeeter.ScriptLabels(new System.Collections.Generic.Dictionary<string, string> { { "Bus[0].Label", "Velox Studio" }, { "Strip[2].Label", "" }, { "Bus[1].Label", "x\"y" }, { "Command.Restart", "1" } }) == "Bus[0].Label=\"Velox Studio\";Strip[2].Label=\"\"", "nom « Velox Studio » : écrit seulement sans caractère risqué");
                var annMix = new Modif { Type = "voicemeeter", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Avant", new System.Collections.Generic.Dictionary<string, object> { { "Strip[0].Gain", 99.0 } } } } };
                verifier(Voicemeeter.Annuler(annMix).Contains("refusée par sécurité"), "table de mixage : l'Historique ne remet jamais une valeur hors bornes");
                // calibration du casque (base AutoEq) : liste, recherche, lecture stricte des corrections, fichier écrit
                string idx = "# Index\n- [SteelSeries Arctis Nova Pro](./Rtings/Bruel%20&%20Kjaer%205128%20over-ear/SteelSeries%20Arctis%20Nova%20Pro) by Rtings on Bruel & Kjaer 5128\n"
                    + "- [Sennheiser HD 650](./Innerfidelity/over-ear/Sennheiser%20HD%20650) by Innerfidelity\n- [Sennheiser HD 650](./oratory1990/over-ear/Sennheiser%20HD%20650) by oratory1990\n"
                    + "- [Piège](./../../etc/passwd) by x\n- [Piège 2](./a/b%2F..%2Fc) by x\n- [Moondrop Aria](./crinacle/711%20in-ear/Moondrop%20Aria) by crinacle on 711\n";
                var liste = Casques.LireIndex(idx);
                var hd = liste.FirstOrDefault(c => c.Nom == "Sennheiser HD 650");
                verifier(liste.Count == 3 && hd != null && hd.Source == "oratory1990" && liste.First(c => c.Nom == "Moondrop Aria").IntraAuriculaire && !liste.Any(c => c.Nom.StartsWith("Piège")), "casques : liste lue, meilleure mesure gardée, chemins douteux écartés");
                verifier(Casques.AdresseEq(hd) == "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/master/results/oratory1990/over-ear/Sennheiser%20HD%20650/Sennheiser%20HD%20650%20ParametricEQ.txt", "casques : adresse de la correction");
                verifier(Casques.Chercher(liste, "hd650").Count == 0 && Casques.Chercher(liste, "hd 650").Count == 1 && Casques.Chercher(liste, "arctis nova").Count == 1 && Casques.Chercher(liste, "a").Count == 0, "casques : recherche par mots");
                // « Velox Studio » : les appareils renommés restent reconnus (d'après leur pilote), noms et demandes vérifiés
                {
                    string sx;
                    bool cables = MoteurSon.EstCable("CABLE Input (VB-Audio Virtual Cable)") && MoteurSon.EstCable("Velox Studio (VB-Audio Virtual Cable)")
                        && MoteurSon.EstCable("Velox Studio (VB-Audio Cable B)", out sx) && sx == "-B" && MoteurSon.EstCable("CABLE-A Input (VB-Audio Cable A)", out sx) && sx == "-A"
                        && !MoteurSon.EstCable("Voicemeeter Input (VB-Audio Voicemeeter VAIO)") && !MoteurSon.EstCable("Velox Studio (Arctis Nova Pro)");
                    bool vmRenomme = Voicemeeter.EntreeVirtuelle("Velox Studio (VB-Audio Voicemeeter VAIO)", 2) == 3 && Voicemeeter.EntreeVirtuelle("Velox Studio (VB-Audio Voicemeeter AUX VAIO)", 2) == 4
                        && Voicemeeter.EntreeVirtuelle("Voicemeeter Input (VB-Audio Voicemeeter VAIO)", 2) == 3;
                    bool noms = NomStudio.NomValide("Casque (Arctis)") && NomStudio.NomValide("CABLE-A Input") && !NomStudio.NomValide("") && !NomStudio.NomValide("a\nb") && !NomStudio.NomValide(new string('x', 121)) && !NomStudio.NomValide(" x");
                    bool demandes = NomStudio.RenommerEnAdmin(new[] { "renommer-sortie" }) == 3 && NomStudio.RenommerEnAdmin(new[] { "renommer-sortie", "pas un id", "eA==" }) == 3
                        && NomStudio.RenommerEnAdmin(new[] { "renommer-sortie", "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("x\u0001")) }) == 3;
                    var piegeNom = new Modif { Type = "nomsortie", Donnees = new System.Collections.Generic.Dictionary<string, object> { { "Id", "C:\\x" }, { "Avant", "Casque" } } };
                    bool annul = NomStudio.Annuler(piegeNom).Contains("refusée par sécurité");
                    bool studio = AudioJeu5.PorteNomStudio("Velox Studio (Arctis Nova Pro)") && AudioJeu5.PorteNomStudio("Velox Studio") && !AudioJeu5.PorteNomStudio("Velox Studios (x)") && Casques.RequeteDepuisSortie("Velox Studio (VB-Audio Virtual Cable)") == "";
                    verifier(cables && vmRenomme && noms && demandes && annul && studio, "« Velox Studio » : câble et Voicemeeter reconnus même renommés, noms et demandes invalides refusés, Historique piégé refusé");
                }
                // vérification du son : les maillons cassés sont trouvés
                {
                    var rVerif = new ReglagesAudioJeu { Actif = true };
                    var vOk = new ReleveAudioJeu { NomDefaut = "Casque (Arctis)", Etat = new EtatAudioJeu { Present = true, Include = true } };
                    bool tousOk = AudioJeu5.Diagnostic(rVerif, vOk, new EtatVoicemeeter(), 0).All(x => x.Item1);
                    var vVm = new ReleveAudioJeu { NomDefaut = "Voicemeeter Input (VB-Audio Voicemeeter VAIO)", Etat = new EtatAudioJeu { Present = true, Include = true } };
                    vVm.Sorties.Add(new SortieAudio { Guid = "11111111-2222-3333-4444-555555555555", Nom = "Casque", Carte = "Arctis" });
                    var dVm = AudioJeu5.Diagnostic(rVerif, vVm, new EtatVoicemeeter { Installe = true, Lance = false }, 1);
                    bool vmFerme = dVm.Any(x => !x.Item1 && x.Item2.Contains("Voicemeeter n'est pas lancé"));
                    bool contourne = dVm.Any(x => !x.Item1 && x.Item2.Contains("le contourne"));
                    bool attente = AudioJeu5.Diagnostic(new ReglagesAudioJeu { AutoJeu = true }, vOk, new EtatVoicemeeter(), 0).Any(x => !x.Item1 && x.Item2.StartsWith("Égaliseur en attente"));
                    verifier(tousOk && vmFerme && contourne && attente, "vérification du son : chaîne complète reconnue ; Voicemeeter fermé, Equalizer APO contourné par Voicemeeter et Auto jeux en attente signalés");
                }
                // démarrage rapide : le modèle deviné d'après le nom de la sortie de Windows
                var dev = Casques.Deviner(liste, "Casque (SteelSeries Arctis Nova Pro Wireless)");
                verifier(Casques.RequeteDepuisSortie("Haut-parleurs (Realtek(R) Audio)") == "" && Casques.RequeteDepuisSortie("Headphones (High Definition Audio Device)") == ""
                    && Casques.RequeteDepuisSortie("CABLE Input (VB-Audio Virtual Cable)") == "" && Casques.RequeteDepuisSortie("Casque (Arctis Nova Pro Wireless)") == "arctis nova pro wireless"
                    && dev.Count == 1 && dev[0].Nom == "SteelSeries Arctis Nova Pro" && Casques.Deviner(liste, "Casque (HD 650)").Count == 1 && Casques.Deviner(liste, "Speakers (Realtek(R) Audio)").Count == 0,
                    "démarrage rapide : modèle du casque deviné d'après le nom de la sortie (noms génériques ignorés)");
                var eqc = Casques.LireEq(ExempleEqCasque + "Include: piege.txt\nFilter 11: ON PK Fc 100 Hz Gain 3 dB Q 1 ; Include: x\nFilter 12: ON PK Fc 5 Hz Gain 3 dB Q 1\nFilter 13: ON PK Fc 100 Hz Gain 45 dB Q 1\nFilter 14: ON HP Fc 100 Hz\n");
                verifier(eqc != null && eqc.Count == 10 && eqc[5].Type == "HSC" && eqc[5].Gain == -1.9 && eqc[3].Q == 3.24 && Casques.LireEq("Preamp: -3 dB\n") == null, "casques : seules les lignes de filtre valables sont gardées");
                var rc = new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone(), CalibActive = true, CalibNom = "Test", CalibSource = "oratory1990", CalibFiltres = eqc };
                string gCal = AudioJeu.Generer(rc, "");
                double creteSans = AudioJeu.Crete(AudioJeu.Filtres(new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone() }));
                verifier(gCal.Contains("Filter 1: ON LSC Fc 105 Hz Gain -4.1 dB Q 0.70") && gCal.Contains("Filter 6: ON HSC Fc 10000 Hz Gain -1.9 dB Q 0.70") && gCal.Contains("Filter 11: ON LSC Fc 100 Hz") && AudioJeu.Crete(AudioJeu.Filtres(rc)) > creteSans, "casques : correction écrite avant le profil, préampli recalculé");
                {
                    // pic étroit (Q 12 à 3 300 Hz, +10 dB) : il tombe entre deux points de la grille, la crête doit quand même le voir
                    var etroit = new System.Collections.Generic.List<FiltreAudio> { new FiltreAudio { Type = "PK", Fc = 3300, Gain = 10, Q = 12 } };
                    double ce = AudioJeu.Crete(etroit);
                    verifier(ce >= 10 && ce <= 10.3, "crête d'un filtre étroit bien relevée (" + ce.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " dB, préampli assez bas pour ne pas saturer)");
                }
                verifier(Math.Abs(AudioJeu.Reponse("HSC", 10000, -6, 0.7, 20000) + 6) < 0.8 && Math.Abs(AudioJeu.Reponse("HSC", 10000, -6, 0.7, 50)) < 0.05 && Math.Abs(AudioJeu.Reponse("HSC", 10000, -6, 0.7, 10000) + 3) < 0.3, "casques : plateau aigu (HSC) calculé");
                var rcj = ReglagesAudioJeu.DepuisJson(Json.Lire(Json.Ecrire(rc.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                verifier(rcj.CalibActive && rcj.CalibNom == "Test" && rcj.CalibFiltres.Count == 10 && rcj.CalibFiltres[5].Type == "HSC" && AudioJeu.Generer(rcj, "") == gCal, "casques : calibration enregistrée et relue à l'identique");
                var faux = new System.Collections.Generic.Dictionary<string, object> { { "CalibActive", true }, { "CalibFiltres", new object[] { new object[] { "Include", 100, 3, 1 }, new object[] { "PK", 5, 3, 1 }, new object[] { "PK", 100, 99, 1 } } } };
                verifier(!ReglagesAudioJeu.DepuisJson(faux).CalibActive && ReglagesAudioJeu.DepuisJson(faux).CalibFiltres.Count == 0, "casques : réglages trafiqués refusés");
                verifier(AudioJeu.Generer(new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone(), CalibActive = false, CalibFiltres = eqc }, "") == AudioJeu.Generer(new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone() }, ""), "casques : calibration coupée = fichier inchangé");
                // profils par jeu et Auto jeux
                var exes = new System.Collections.Generic.Dictionary<string, string> { { "cod.exe", "cod" }, { "VALORANT-Win64-Shipping.exe", "valorant" }, { "cs2.exe", "cs2" }, { "FortniteClient-Win64-Shipping_EAC.exe", "fortnite" },
                    { "r5apex_dx12.exe", "apex" }, { "TslGame.exe", "pubg" }, { "RainbowSix_Vulkan.exe", "r6" }, { "EscapeFromTarkov.exe", "tarkov" }, { "Overwatch.exe", "overwatch" }, { "BF2042.exe", "bf2042" } };
                verifier(exes.All(x => AudioJeu.JeuDe(x.Key)?.Cle == x.Value) && AudioJeu.JeuDe("notepad.exe") == null && AudioJeu.JeuDe("cs2launcher.exe") == null && AudioJeu.JeuDe(null) == null, "jeux reconnus par leur programme");
                verifier(AudioJeu.Jeux.All(j => j.Gains.Length == AudioJeu.Bandes.Length && j.Gains.All(x => x >= -12 && x <= 12 && x * 2 == Math.Round(x * 2)) && new[] { 0, 60, 90, 120 }.Contains(j.CoupeBas)) && AudioJeu.Jeux.Select(j => j.Cle).Distinct().Count() == AudioJeu.Jeux.Length, "profils par jeu dans leurs bornes");
                verifier(AudioJeu.JeuVise("valorant-win64-shipping.exe", null).Cle == "valorant" && AudioJeu.JeuVise(null, new ReglagesAudioJeu { Gains = (double[])AudioJeu.Jeux.First(j => j.Cle == "fortnite").Gains.Clone() }).Cle == "fortnite"
                    && AudioJeu.JeuVise("notepad.exe", null).Cle == "cod" && AudioJeu.Jeux[0].Spatial != "" && AudioJeu.Jeux[0].DansLeJeu != "", "jeu visé par les conseils (en cours, profil chargé, sinon Warzone)");
                var rj = new ReglagesAudioJeu { AutoJeu = true, ProfilParJeu = true, Gains = new double[6] };
                bool c1 = AudioJeu.SuivreJeu(rj, "VALORANT-Win64-Shipping.exe", false);
                bool okV = c1 && rj.Actif && rj.JeuEnCours == "valorant" && rj.Gains.SequenceEqual(AudioJeu.JeuDe("cs2.exe") == null ? null : AudioJeu.Jeux.First(j => j.Cle == "valorant").Gains);
                rj.Gains[3] = 6;   // réglé pendant la partie
                bool c2 = AudioJeu.SuivreJeu(rj, "VALORANT-Win64-Shipping.exe", true);
                bool c3 = AudioJeu.SuivreJeu(rj, "cs2.exe", true);
                bool okCs = c3 && rj.JeuEnCours == "cs2" && rj.Gains.SequenceEqual(AudioJeu.Jeux.First(j => j.Cle == "cs2").Gains);
                bool c4 = AudioJeu.SuivreJeu(rj, null, true);
                verifier(okV && !c2 && okCs && c4 && !rj.Actif && rj.JeuEnCours == "", "Auto jeux : profil du jeu chargé au lancement, réglage de la partie gardé, coupé à la fermeture");
                var rj2 = new ReglagesAudioJeu { AutoJeu = true, ProfilParJeu = false, Gains = (double[])competitif.Clone() };
                verifier(AudioJeu.SuivreJeu(rj2, "r5apex.exe", false) && rj2.Actif && rj2.Gains.SequenceEqual(competitif), "Auto jeux sans profil par jeu : le profil choisi reste");
                {
                    // profil choisi pour un jeu : repris à son lancement à la place du profil prévu ; relu ; effacé si on reprend celui du jeu
                    var ultra = AudioJeu.Profils.First(p => p.Cle == "ultra").Gains;
                    var rp = new ReglagesAudioJeu { AutoJeu = true, ProfilParJeu = true };
                    string nomJ = AudioJeu5.RetenirProfilJeu(rp, null, ultra);
                    var rpl = ReglagesAudioJeu.DepuisJson(NettoyagePC.Json.Lire(NettoyagePC.Json.Ecrire(rp.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                    rpl.Gains = (double[])AudioJeu.Profils[0].Gains.Clone();
                    bool okP = nomJ == AudioJeu.Jeux[0].Nom && AudioJeu.SuivreJeu(rpl, "cod.exe", false) && rpl.Gains.SequenceEqual(ultra);
                    AudioJeu5.RetenirProfilJeu(rpl, "cod.exe", AudioJeu.Jeux[0].Gains);
                    okP &= rpl.GainsParJeu.Count == 0 && AudioJeu5.RetenirProfilJeu(new ReglagesAudioJeu(), "cod.exe", ultra) == "";
                    verifier(okP, "profil adapté à chaque jeu : le profil choisi est retenu pour le jeu, repris à son lancement, effacé si on revient au profil du jeu");
                }
                var rjj = ReglagesAudioJeu.DepuisJson(Json.Lire(Json.Ecrire(new ReglagesAudioJeu { ProfilParJeu = true, JeuEnCours = "tarkov" }.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                var rjf = ReglagesAudioJeu.DepuisJson(new System.Collections.Generic.Dictionary<string, object> { { "JeuEnCours", "x\ninclude" } });
                verifier(rjj.ProfilParJeu && rjj.JeuEnCours == "tarkov" && rjf.JeuEnCours == "", "Auto jeux : réglages enregistrés et relus (jeu inconnu refusé)");
                // test avant / après : la scène de démonstration
                var wavDemo = DemoAudio.Wav();
                int nDemo = (int)(DemoAudio.Duree * DemoAudio.Frequence);
                bool enTete = System.Text.Encoding.ASCII.GetString(wavDemo, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(wavDemo, 8, 4) == "WAVE" && BitConverter.ToInt16(wavDemo, 22) == 2
                    && BitConverter.ToInt32(wavDemo, 24) == 48000 && BitConverter.ToInt16(wavDemo, 34) == 16 && BitConverter.ToInt32(wavDemo, 40) == nDemo * 4 && wavDemo.Length == 44 + nDemo * 4;
                float[] sgA, sdA, sgB, sdB; DemoAudio.Scene(out sgA, out sdA); DemoAudio.Scene(out sgB, out sdB);
                float creteDemo = 0; for (int i = 0; i < sgA.Length; i++) creteDemo = Math.Max(creteDemo, Math.Max(Math.Abs(sgA[i]), Math.Abs(sdA[i])));
                // le premier pas (avant l'explosion) s'entend : son énergie dépasse nettement celle du fond juste avant
                Func<float[], double, double, double> energie = (x, t0, t1) => { double e = 0; for (int i = (int)(t0 * 48000); i < (int)(t1 * 48000); i++) e += x[i] * x[i]; return e / ((t1 - t0) * 48000); };
                double pas1 = energie(sgA, 0.45, 0.55), fondAvant = energie(sgA, 0.30, 0.40);
                // le premier pas part à gauche, le dernier à droite. Le dernier tombe dans la traîne de l'explosion (au centre,
                // la même des deux côtés) : on compare ce qu'il ajoute au son juste avant lui, de chaque côté
                double eg1 = energie(sgA, 0.45, 0.6), ed1 = energie(sdA, 0.45, 0.6), eg8 = energie(sgA, 3.95, 4.1), ed8 = energie(sdA, 3.95, 4.1);
                double ajoutG8 = eg8 - energie(sgA, 3.80, 3.95), ajoutD8 = ed8 - energie(sdA, 3.80, 3.95);
                // l'explosion (1,2 s) est bien jouée : bien plus forte que les pas (elle n'était jamais jouée avant la 5.27)
                double explosion = energie(sgA, 1.2, 1.5);
                verifier(enTete && sgA.SequenceEqual(sgB) && creteDemo <= 0.8001f && creteDemo > 0.79f && pas1 > 4 * fondAvant && eg1 > 2 * ed1 && ajoutD8 > 2 * Math.Max(ajoutG8, 1e-9) && explosion > 20 * pas1,
                    "avant / après : scène WAV 48 kHz stéréo, identique à chaque fois, sans saturation, pas de gauche à droite, explosion jouée");
                // comparaison au même volume : écart mesuré sur la scène, fichier « volume seul » reconnu et réversible
                var rcomp = new ReglagesAudioJeu { Actif = true, Gains = (double[])competitif.Clone(), CalibActive = true, CalibFiltres = eqc };
                double ecartV = DemoAudio.EcartNiveau(rcomp), ecartN = DemoAudio.EcartNiveau(new ReglagesAudioJeu { Actif = true, Gains = new double[6] });
                string vs = AudioJeu.VolumeSeul(rcomp, "11111111-2222-3333-4444-555555555555", ecartV);
                verifier(ecartV < -3 && ecartV >= -12 && ecartN == 0 && vs.Contains("Preamp: " + ecartV.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " dB") && !vs.Contains("Filter") && vs.Contains("11111111-2222-3333-4444-555555555555")
                    && !AudioJeu.ContenuActif(vs), "comparaison au même volume : « sans » baissé de " + ecartV + " dB, sans filtre, compté comme égaliseur coupé");
                // moteur « Pas boostés » : sur la scène de jeu, le pas isolé se rapproche de l'explosion, sans jamais saturer
                {
                    var ci = System.Globalization.CultureInfo.InvariantCulture;
                    double e0 = 0, prec = double.MaxValue, gain65 = 0, retour65 = 0; bool ok = true; var txt = new System.Text.StringBuilder();
                    foreach (int force in new[] { 0, 35, 65, 100, 130 })
                    {
                        double sans, avec, retour; float cr;
                        MoteurSon.Mesurer(force, out sans, out avec, out retour, out cr);
                        e0 = sans;
                        if (force == 65) { gain65 = sans - avec; retour65 = retour; }
                        txt.Append(" force " + force + " : " + avec.ToString("F1", ci) + " dB (pas d'après " + retour.ToString("+0.0;-0.0;0.0", ci) + ", crête " + cr.ToString("F3", ci) + ")");
                        ok &= cr <= 0.9501f && !double.IsNaN(avec) && avec <= prec + 0.5;   // Extrême et Ultra touchent le même plafond
                        prec = avec;
                    }
                    {
                        var sb2 = new System.Text.StringBuilder(); double gainSous = 0;
                        foreach (int force in new[] { 35, 65, 100, 130 })
                        {
                            double ps, pa; MoteurSon.MesurerSousExplosion(force, out ps, out pa);
                            sb2.Append(" force " + force + " : " + ps.ToString("F1", ci) + " → " + pa.ToString("F1", ci) + " dB");
                            if (force == 65) gainSous = pa - ps;
                        }
                        rapport.AppendLine("Pas boostés : part du pas sous une explosion" + sb2);
                        verifier(gainSous >= 6, "pas boostés : un pas sous une explosion ressort de " + gainSous.ToString("F1", ci) + " dB (force 65)");
                    }
                    {
                        // « ton arme » : tes tirs baissés, le pas ennemi sur le côté ressort ; en stéréo et en 7.1
                        var sb3 = new System.Text.StringBuilder(); double g2 = 0, g7 = 0; bool okA = true;
                        foreach (bool sept in new[] { false, true })
                            foreach (int arme in new[] { 1, 2 })
                            {
                                double ps, pa; float crA; MoteurSon.MesurerArme(arme, sept, out ps, out pa, out crA);
                                sb3.Append(" " + (sept ? "7.1" : "stéréo") + " niveau " + arme + " : " + ps.ToString("F1", ci) + " → " + pa.ToString("F1", ci) + " dB");
                                okA &= crA <= 0.9501f && !double.IsNaN(pa) && pa >= ps;
                                if (arme == 2) { if (sept) g7 = pa - ps; else g2 = pa - ps; }
                            }
                        rapport.AppendLine("Pas boostés : part du pas ennemi pendant que tu tires" + sb3);
                        verifier(okA && g2 >= 2.5 && g7 >= 3, "ton arme : pendant tes rafales, le pas ennemi ressort de " + g2.ToString("F1", ci) + " dB (stéréo) et " + g7.ToString("F1", ci) + " dB (7.1), sans saturation");
                        // un son faible au centre (pas ennemi devant toi) n'est pas touché par « ton arme »
                        var cA = new CompresseurPas(0, 48000, 2); var cB = new CompresseurPas(0, 48000, 0);
                        var fa = new float[48000 * 2]; var alA = new Random(9); for (int i = 0; i < 48000; i++) { float v = (float)((alA.NextDouble() * 2 - 1) * 0.01); fa[2 * i] = v; fa[2 * i + 1] = v; }
                        var fb = (float[])fa.Clone(); cA.Traiter(fa, 48000, 2); cB.Traiter(fb, 48000, 2);
                        double dif = 0; for (int i = 0; i < fa.Length; i++) dif = Math.Max(dif, Math.Abs(fa[i] - fb[i]));
                        verifier(dif < 1e-5 && cA.ReductionArmeMax < 0.01, "ton arme : un son faible au centre (pas devant toi) passe intact");
                    }
                    {
                        // réécoute : 3 s gardées, rejouées sans puis avec, au même volume, puis silence et retour au direct
                        var mr = new MemoireReecoute(2, 48000, 10);
                        bool tropTot = mr.Lancer();
                        var paquetS = new float[480 * 2]; var paquetT = new float[480 * 2]; int ech = 0;
                        for (int p = 0; p < 300; p++)
                        {
                            for (int i = 0; i < 480; i++, ech++) { float v = (float)Math.Sin(2 * Math.PI * 440 * ech / 48000.0); paquetS[2 * i] = paquetS[2 * i + 1] = 0.1f * v; }
                            mr.GarderSec(paquetS, 480);
                            for (int i = 0; i < paquetS.Length; i++) paquetT[i] = paquetS[i] * 4;
                            mr.GarderTraite(paquetT, 480);
                        }
                        bool lance = mr.Lancer(); int restantDebut = mr.SecondesRestantes;
                        var sortie = new System.Collections.Generic.List<float>(); var bloc = new float[480 * 2];
                        int tours = 0;
                        while (mr.Phase != 0 && tours++ < 1000) { mr.Remplir(bloc, 480); sortie.AddRange(bloc); }
                        double es1 = 0, es2 = 0, silRe = 0;
                        for (int i = 0; i < 3 * 48000 * 2; i++) es1 += sortie[i] * (double)sortie[i];
                        for (int i = 3 * 48000 * 2; i < 4 * 48000 * 2; i++) silRe = Math.Max(silRe, Math.Abs(sortie[i]));
                        for (int i = 4 * 48000 * 2; i < 7 * 48000 * 2 && i < sortie.Count; i++) es2 += sortie[i] * (double)sortie[i];
                        double ecartRe = 10 * Math.Log10(es2 / Math.Max(1e-20, es1));
                        {
                            // export pour analyse : deux WAV lisibles (en-tête, taille), avant la réécoute
                            var me = new MemoireReecoute(2, 48000, 10); var pe = new float[480 * 2];
                            for (int k = 0; k < 300; k++) { for (int i = 0; i < pe.Length; i++) pe[i] = 0.1f; me.GarderSec(pe, 480); for (int i = 0; i < pe.Length; i++) pe[i] = 0.2f; me.GarderTraite(pe, 480); }
                            string pref = Path.Combine(Path.GetTempPath(), "velox-essai-export-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                            bool okE = me.Exporter(pref);
                            try
                            {
                                var bs = File.ReadAllBytes(pref + "-sans.wav"); var ba = File.ReadAllBytes(pref + "-avec.wav");
                                okE &= bs.Length == 44 + 3 * 48000 * 4 && ba.Length == bs.Length && System.Text.Encoding.ASCII.GetString(bs, 0, 4) == "RIFF"
                                    && BitConverter.ToInt16(bs, 44) == (short)Math.Round(0.1 * 32767) && BitConverter.ToInt16(ba, 44) == (short)Math.Round(0.2 * 32767);
                            }
                            catch { okE = false; }
                            finally { try { File.Delete(pref + "-sans.wav"); File.Delete(pref + "-avec.wav"); } catch { } }
                            verifier(okE && !new MemoireReecoute(2, 48000, 10).Exporter(pref), "enregistrement pour analyse : deux fichiers WAV corrects (sans et avec Velox)");
                        }
                        verifier(!tropTot && lance && Math.Abs(mr.GainTraite - 0.25f) < 0.01 && mr.GainSec == 1 && sortie.Count == 7 * 48000 * 2 && silRe == 0 && Math.Abs(ecartRe) < 0.1
                            && restantDebut == 7 && mr.Phase == 0 && mr.Secondes == 0 && !mr.Lancer(),
                            "réécoute : 3 s rejouées sans puis avec Velox (écart de volume " + ecartRe.ToString("F2", ci) + " dB), une seconde de silence entre les deux, puis retour au direct");
                    }
                    {
                        // 5.22 : style arrondi par défaut ; le HUD écrit par défaut jusqu'à la 5.21 passe à l'arrondi, un choix explicite reste
                        Func<string, Parametres> lireP = j => Parametres.Depuis(NettoyagePC.Json.Lire(j) as System.Collections.Generic.Dictionary<string, object>);
                        bool migration = lireP("{}").Style == "arrondi" && lireP("{\"Style\":\"hud\"}").Style == "arrondi"
                            && lireP("{\"Style\":\"hud\",\"StyleChoisi\":true}").Style == "hud" && lireP("{\"Style\":\"classique\"}").Style == "classique"
                            && lireP("{\"Style\":\"n'importe quoi\"}").Style == "arrondi" && lireP("{\"Style\":\"arrondi\",\"StyleChoisi\":true}").StyleChoisi;
                        bool h0 = Habillage.Hud, a0 = Habillage.Arrondi;
                        Habillage.ChoisirStyle("hud"); bool sHud = Habillage.Hud && !Habillage.Arrondi && Habillage.NomStyle == "hud" && Habillage.Rayon(3).TopLeft == 3;
                        Habillage.ChoisirStyle("classique"); bool sCla = !Habillage.Hud && !Habillage.Arrondi && Habillage.NomStyle == "classique";
                        Habillage.ChoisirStyle("autre"); bool sArr = !Habillage.Hud && Habillage.Arrondi && Habillage.NomStyle == "arrondi" && Habillage.Rayon(3).TopLeft == 12 && Habillage.Rayon(2).TopLeft == 8
                            && Palette.Pour(true) == Palette.SombreArrondi && Palette.Pour(false) == Palette.ClairArrondi;
                        Habillage.Hud = h0; Habillage.Arrondi = a0;
                        verifier(migration && sHud && sCla && sArr, "style de l'interface : arrondi par défaut, ancien HUD par défaut migré, choix explicite gardé, rayons et palettes");
                        verifier(new[] { "Accueil", "Nettoyer", "Accelerer", "Proteger", "Outils", "Premium", "Audio", "FondEcran", "Assistance", "MisesAJour", "Historique", "Reglages" }.All(Icones5.Existe),
                            "icônes du menu arrondi : une par rubrique");
                    }
                    {
                        // « Dernières parties » : suivi dans le moteur, ligne du journal, lignes abîmées refusées
                        var suiviP = new SuiviPartie(); var t0 = new DateTime(2026, 11, 21, 20, 0, 0);
                        bool rien = suiviP.Relever(t0, "", 1, 65, 0, 0) == null && suiviP.Relever(t0.AddSeconds(1), "cod", 1, 65, 10, 20) == null
                            && suiviP.Relever(t0.AddMinutes(10), "cod", 0, 100, 18.4, 30) == null;
                        var finie = suiviP.Relever(t0.AddMinutes(20), "", 0, 100, 0, 0);
                        bool courte = suiviP.Relever(t0.AddMinutes(21), "apex", 1, 65, 5, 25) == null && suiviP.Relever(t0.AddMinutes(21.5), "valorant", 1, 65, 5, 25) == null;   // 30 s d'Apex : pas retenu
                        var arret = suiviP.Finir(t0.AddMinutes(30));
                        var relue = finie != null ? PartieJouee.Lire(finie.Ligne()) : null;
                        verifier(rien && finie != null && finie.Jeu == "cod" && finie.Minutes == 20 && finie.Style == 0 && finie.Force == 100 && Math.Abs(finie.Explosions - 18.4) < 0.01 && finie.Retard == 25
                            && courte && arret != null && arret.Jeu == "valorant" && suiviP.Finir(t0.AddMinutes(40)) == null
                            && relue != null && relue.Ligne() == finie.Ligne() && relue.Debut == t0
                            && PartieJouee.Lire("2026-11-21T20:00|../x|5|1|65|3|20") == null && PartieJouee.Lire("abc") == null && PartieJouee.Lire(null) == null
                            && PartieJouee.Lire("2026-11-21T20:00|cod|5|7|999|80|9999").Force == 200 && PartieJouee.Lire("2026-11-21T20:00|cod|5|7|999|80|9999").Style == 1,
                            "dernières parties : partie suivie (jeu, durée, dernier réglage, explosions, retard moyen), parties de moins d'une minute ignorées, lignes abîmées refusées");
                        int[] crans = { 35, 65, 100, 130 };
                        verifier(Crans5.Position(crans, 35) == 0 && Crans5.Position(crans, 65) == 1 && Crans5.Position(crans, 130) == 3 && Math.Abs(Crans5.Position(crans, 80) - (1 + 15.0 / 35)) < 1e-9
                            && Crans5.Position(crans, 10) == 0 && Crans5.Position(crans, 500) == 3,
                            "curseur à crans : position des niveaux, valeur hors crans placée entre deux");
                        var nuit = new DateTime(2026, 11, 21, 23, 0, 0);
                        verifier(AudioJeu5.QuandPartie(new DateTime(2026, 11, 21, 20, 8, 0), nuit) == "20:08" && AudioJeu5.QuandPartie(new DateTime(2026, 11, 20, 19, 47, 0), nuit) == "hier 19:47"
                            && AudioJeu5.QuandPartie(new DateTime(2026, 11, 2, 19, 47, 0), nuit) == "02/11" && AudioJeu5.NomForce(65) == "Fort" && AudioJeu5.NomForce(80) == "80 %",
                            "dernières parties : heure (aujourd'hui, hier, date) et nom de la force");
                    }
                    {
                        // un réglage par jeu : retenu pendant la partie, réglage général sinon ; clés invalides refusées
                        var mj = ReglagesMoteurSon.Lire("{\"Force\":35,\"Arme\":0,\"ParJeu\":{\"cod\":[100,2],\"../x\":[65,1],\"valorant\":[999,9]}}");
                        int fj1, aj1, fj2, aj2, fj3, aj3; mj.Effectifs("cod", out fj1, out aj1); mj.Effectifs("apex", out fj2, out aj2); mj.Effectifs("", out fj3, out aj3);
                        bool okJ = fj1 == 100 && aj1 == 2 && fj2 == 35 && aj2 == 0 && fj3 == 35 && mj.ParJeu.Count == 2 && mj.ParJeu["valorant"][0] == 130 && mj.ParJeu["valorant"][1] == 2 && !mj.ParJeu.ContainsKey("../x");
                        var relu = ReglagesMoteurSon.Lire(mj.Json()); int fj4, aj4; relu.Effectifs("cod", out fj4, out aj4);
                        okJ &= fj4 == 100 && aj4 == 2 && relu.ParJeuActif;
                        AudioJeu5.AppliquerReglagePas(relu, "cod", 65, null); relu.Effectifs("cod", out fj4, out aj4);
                        okJ &= fj4 == 65 && aj4 == 2 && relu.Force == 35;
                        AudioJeu5.AppliquerReglagePas(relu, "", null, 1);
                        okJ &= relu.Arme == 1 && relu.ParJeu["cod"][1] == 2;
                        relu.ParJeuActif = false; relu.Effectifs("cod", out fj4, out aj4);
                        okJ &= fj4 == 35 && aj4 == 1 && AudioJeu5.NomJeuCle("cod") != "" && AudioJeu5.NomJeuCle("zzz") == "";
                        verifier(okJ, "un réglage par jeu : retenu pour le jeu en cours, réglage général ailleurs, relu, bornes et clés vérifiées");
                        {
                            // un échantillon invalide (NaN, infini) ne doit pas bloquer le traitement pour toujours
                            var cn = new CompresseurPas(100, 48000, 2); var bn = new float[480 * 2];
                            bn[10] = float.NaN; bn[11] = float.PositiveInfinity; cn.Traiter(bn, 480, 2);
                            var bn2 = new float[480 * 2]; for (int i = 0; i < 480; i++) bn2[2 * i] = bn2[2 * i + 1] = (float)(0.1 * Math.Sin(i * 0.3));
                            cn.Traiter(bn2, 480, 2);
                            verifier(bn.Concat(bn2).All(x => !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= 0.9501f) && bn2.Any(x => x != 0), "pas boostés : un échantillon invalide est remplacé par du silence, le son repart");
                        }
                        {
                            // bilan : fichiers temporaires comptés comme le nettoyage les supprime (plus de 2 jours)
                            string dt = Path.Combine(Path.GetTempPath(), "velox-essai-bilan-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                            Directory.CreateDirectory(dt);
                            try
                            {
                                string vieux = Path.Combine(dt, "vieux.tmp"), recent = Path.Combine(dt, "recent.tmp");
                                File.WriteAllBytes(vieux, new byte[3000]); File.WriteAllBytes(recent, new byte[5000]);
                                File.SetLastWriteTime(vieux, DateTime.Now.AddDays(-3));
                                long tout = TailleFichiers.Dossier(dt), nettoyable = TailleFichiers.Dossier(dt, null, DateTime.Now.AddDays(-new OptionsMoteur().JoursTemp));
                                verifier(tout == 8000 && nettoyable == 3000, "bilan : seuls les fichiers temporaires que le nettoyage supprime sont comptés (" + nettoyable + " sur " + tout + " octets)");
                            }
                            finally { try { Directory.Delete(dt, true); } catch { } }
                            // disque presque plein, déjà nettoyé aujourd'hui : le bouton mène aux gros fichiers (pas un nettoyage de plus)
                            var db = new DonneesBilan { DisqueTotal = 100e9, DisqueLibre = 15e9, DernierJournal = DateTime.Now.AddHours(-1) };
                            var p1 = BilanPc.Points(db).First();
                            db.DernierJournal = DateTime.Now.AddDays(-3); var p2 = BilanPc.Points(db).First();
                            db.DisqueLibre = 5e9; var p3 = BilanPc.Points(db).First();
                            verifier(p1.Cible == "page:Disques" && p2.Cible == "action:standard" && p3.Cible == "action:complet" && p3.Etat == "probleme", "bilan : disque plein déjà nettoyé → gros fichiers ; sinon nettoyage");
                        }
                        {
                            // 5.32 : version publique du pilote graphique et comparaison au dernier publié
                            var gN = new CarteGraphique { Nom = "NVIDIA GeForce RTX 4070", VersionPilote = "32.0.15.6614" };
                            var gI = new CarteGraphique { Nom = "Intel(R) Arc(TM) Graphics", VersionPilote = "32.0.101.6297" };
                            verifier(DernierPilote.VersionPublique(gN) == "566.14" && DernierPilote.VersionPublique(gI) == "101.6297", "pilote graphique : version NVIDIA/Intel lue comme sur le site du fabricant");
                            verifier(DernierPilote.Comparer("566.14", "621.47") < 0 && DernierPilote.Comparer("621.47", "621.47") == 0 && DernierPilote.Comparer("101.6297", "101.62") > 0, "pilote graphique : comparaison des versions");
                            // note du test « jeux » (latence sous charge)
                            verifier(Reseau.NoteCharge(2) == "A+" && Reseau.NoteCharge(45) == "B" && Reseau.NoteCharge(500) == "F", "réseau : note du test pour les jeux");
                            // démarrage différé : la commande « exe arguments » est bien découpée
                            string ex1, ar1;
                            DemarrageDiffere.Decouper("\"C:\\Program Files\\App\\app.exe\" --tray", out ex1, out ar1);
                            verifier(ex1 == "C:\\Program Files\\App\\app.exe" && ar1 == "--tray", "démarrage différé : commande découpée");
                            // rapport d'erreurs : rien qui désigne la personne ou le PC
                            string anon = RapportErreurs.Anonymiser(@"ERREUR (x) : IOException : C:\Users\Marie Dupont\AppData\a.txt | \\NAS\partage\b | jean.martin@exemple.fr 192.168.1.20 ABCD-EFGH-IJKL-MNOP " + Environment.MachineName + " " + Environment.UserName);
                            bool propre = !anon.Contains("Marie") && !anon.Contains("NAS") && !anon.Contains("@") && !anon.Contains("192.168") && !anon.Contains("ABCD-EFGH") && anon.Contains("IOException")
                                && (Environment.MachineName.Length < 3 || anon.IndexOf(Environment.MachineName, StringComparison.OrdinalIgnoreCase) < 0) && (Environment.UserName.Length < 3 || anon.IndexOf(Environment.UserName, StringComparison.OrdinalIgnoreCase) < 0);
                            rapport.AppendLine("Rapport anonyme : " + anon);
                            verifier(propre, "rapport d'erreurs : nom, PC, chemins, e-mail, IP et clé retirés");
                            // code /planete : même contrôle que le bot Discord (valeur calculée côté Worker)
                            var ep = new NettoyagePC.Nouveau.Planete.EtatPlanete { Palier = 5, Energie = 500.7, Serie = 3, Vitalite = 80.2 };
                            string cp = NettoyagePC.Nouveau.Planete.PartagePlanete.Code(ep);
                            rapport.AppendLine("Code planète : " + cp);
                            verifier(cp == "VLP1-5-500-3-80-885d26", "planète : code /planete identique à celui du bot Discord");
                            // album des créatures (5.33) : rangs
                            var fl = new NettoyagePC.Nouveau.Planete.FicheCreature { Nom = "a", Jours = 30 };
                            var fd = new NettoyagePC.Nouveau.Planete.FicheCreature { Nom = "b", Jours = 3, Dore = 1 };
                            var fc = new NettoyagePC.Nouveau.Planete.FicheCreature { Nom = "c", Jours = 2 };
                            verifier(Planete5.Rang(fl, false) == "Légendaire" && Planete5.Rang(fd, true) == "Dorée" && Planete5.Rang(fc, true) == "Apprivoisée" && Planete5.Rang(fc, false) == "Commune"
                                && Planete5.Rang(new NettoyagePC.Nouveau.Planete.FicheCreature { Jours = 7 }, false) == "Fidèle", "album des créatures : rangs");
                        }
                        if (Natif.EstWindows)
                        {
                            // Corbeille relue par Windows (SHQUERYRBINFO de 64 bits) : un fichier envoyé à la Corbeille y est compté
                            string fc = Path.Combine(Path.GetTempPath(), "velox-essai-corbeille-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
                            long nAvant, nApres; Natif.TailleCorbeille(out nAvant);
                            try { File.WriteAllText(fc, new string('x', 5000)); Corbeille.Envoyer(fc); } catch { }
                            long tApres = Natif.TailleCorbeille(out nApres);
                            rapport.AppendLine("Corbeille : code " + Natif.DernierCodeCorbeille + ", " + nAvant + " → " + nApres + " élément(s), " + tApres + " octets");
                            verifier(Natif.DernierCodeCorbeille == 0 && nApres >= 1 && tApres > 0, "corbeille : Windows donne sa taille et son nombre d'éléments (vider la Corbeille marche)");
                        }
                        {
                            // volume de Windows sur le câble : compensé à l'entrée, remis à la sortie, au plus 40 dB
                            float gEnt, gSor; bool okVol = true;
                            MoteurSon.CompensationVolume(0, out gEnt, out gSor); okVol &= gEnt == 1 && gSor == 1;
                            MoteurSon.CompensationVolume(-20, out gEnt, out gSor); okVol &= Math.Abs(gEnt - 10) < 0.01 && Math.Abs(gSor - 0.1) < 0.001 && Math.Abs(gEnt * gSor - 1) < 0.001;
                            MoteurSon.CompensationVolume(-96, out gEnt, out gSor); okVol &= Math.Abs(gEnt - 100) < 0.1 && Math.Abs(gSor - 0.01) < 0.0001 && Math.Abs(gEnt * gSor - 1) < 0.001;   // le câble a déjà baissé de 96 dB : rien de plus
                            MoteurSon.CompensationVolume(float.NaN, out gEnt, out gSor); okVol &= gEnt == 1 && gSor == 1;
                            verifier(okVol, "pas boostés : le volume de Windows sur le câble est compensé (entrée), puis remis (sortie), au plus 40 dB");
                        }
                        {
                            // renforceur de pas : ne rend jamais les pas moins visibles, ne remonte pas un tir
                            var sbR = new System.Text.StringBuilder(); bool okR = true;
                            foreach (int fr in new[] { 35, 65, 100, 130 })
                            {
                                double rPs, rPa, rCs, rCa; MoteurSon.MesurerRenfort(fr, out rPs, out rPa, out rCs, out rCa);
                                sbR.Append(" force " + fr + " : " + rPs.ToString("F1", ci) + " → " + rPa.ToString("F1", ci) + " dB (crête d'un tir " + rCs.ToString("F2", ci) + " → " + rCa.ToString("F2", ci) + ")");
                                okR &= rPa >= rPs - 0.2 && rCa <= rCs * 1.15 + 0.01 && rCa <= 0.9501;
                            }
                            rapport.AppendLine("Pas boostés : renforceur de pas (part des pas sur une ambiance continue)" + sbR);
                            verifier(okR, "renforceur de pas : les pas ne sont jamais moins visibles, un tir n'est pas remonté");
                            // défaut vu sur de vrais enregistrements de Warzone : les pas proches ne doivent plus se noyer dans le fond
                            var sbC = new System.Text.StringBuilder(); bool okC = true;
                            foreach (int fr in new[] { 35, 65, 100, 130 })
                            {
                                double cS, cA; MoteurSon.MesurerContraste(fr, out cS, out cA);
                                sbC.Append(" force " + fr + " : " + cS.ToString("F1", ci) + " → " + cA.ToString("F1", ci) + " dB");
                                okC &= cA >= cS - 4 && cS > 12;
                            }
                            foreach (int fr in new[] { 65, 100 }) { double cS, cA; MoteurSon.MesurerContraste(fr, out cS, out cA, CompresseurPas.StylePuissant); sbC.Append(" (Puissant " + fr + " : " + cA.ToString("F1", ci) + " dB)"); }
                            rapport.AppendLine("Pas boostés : contraste des pas proches sur un fond faible (style Net)" + sbC);
                            verifier(okC, "pas boostés : les pas proches gardent leur contraste sur le fond (plus d'écrasement)" + sbC);
                        }
                        verifier(ReglagesMoteurSon.Lire(new ReglagesMoteurSon { Style = 0 }.Json()).Style == 0 && new ReglagesMoteurSon().Style == 0 && new ReglagesMoteurSon().Force == 130 && ReglagesMoteurSon.Lire("{\"Style\":7}").Style == 1 && ReglagesMoteurSon.Lire("{\"Actif\":true}").Force == 65, "pas boostés : style (Net et Ultra de base, ancien fichier gardé) gardé et borné");
                        verifier(ReglagesMoteurSon.Lire(new ReglagesMoteurSon { RenommerAuRallumage = true }.Json()).RenommerAuRallumage && !new ReglagesMoteurSon().RenommerAuRallumage, "Velox Studio : le nom à remettre au rallumage est gardé dans les réglages");
                    }
                    {
                        // test de direction : son sur les bonnes voies seulement, notation et conseils
                        bool okD = true;
                        for (int d = 0; d < 8; d++)
                        {
                            var sd = TestDirection.Son(d, 48000, d); var e8 = new double[8]; float pk = 0;
                            for (int i = 0; i < sd.Length; i++) { e8[i % 8] += sd[i] * (double)sd[i]; pk = Math.Max(pk, Math.Abs(sd[i])); }
                            int voies = e8.Count(x => x > 1e-6);
                            okD &= pk < 0.9f && pk > 0.05f && voies == (d == 4 ? 2 : 1) && e8[3] == 0;
                        }
                        var joues = new[] { 0, 1, 2, 3, 4, 5, 6, 7 };
                        var parfait = TestDirection.Noter(joues, joues, true);
                        var miroir = TestDirection.Noter(joues, joues.Select(TestDirection.Miroir).ToArray(), false);
                        var inverse = TestDirection.Noter(joues, joues.Select(x => (8 - x) % 8).ToArray(), true);
                        okD &= parfait.Score == 8 && parfait.Exacts == 8 && parfait.Conseil.StartsWith("Très bonne")
                            && miroir.DevantDerriere == 6 && miroir.Conseil.Contains("Son 7.1 virtuel") && inverse.GaucheDroite == 6 && inverse.Conseil.Contains("inversées");
                        verifier(okD, "test de direction : chaque pas sur ses voies du 7.1, notation exacte, confusions devant/derrière et gauche/droite repérées");
                    }
                    {
                        // test d'audition : niveaux des bips, clic → niveau, compensation (baisses seulement), lignes d'Equalizer APO
                        var rampeA = TestAudition.Rampe(1000, 1, 48000); bool okA2 = true;
                        foreach (int b in new[] { 0, 8, 16 })
                        {
                            double eg = 0, ed = 0; int a0 = b * 24000, a1 = a0 + 14400;
                            for (int i = a0 + 960; i < a1 - 960; i++) { eg += rampeA[2 * i] * (double)rampeA[2 * i]; ed += rampeA[2 * i + 1] * (double)rampeA[2 * i + 1]; }
                            double niv = 10 * Math.Log10(ed / (a1 - a0 - 1920));
                            okA2 &= eg == 0 && Math.Abs(niv - (TestAudition.Depart + TestAudition.Pas * b)) < 0.2;
                        }
                        okA2 &= TestAudition.NiveauAuClic(0.3 + 0.5 * 3 + 0.1) == -80 && TestAudition.NiveauAuClic(0.1) == -95 && TestAudition.NiveauAuClic(99) == -15;
                        double[] cg, cd;
                        TestAudition.Compensation(new double?[] { -60, -60, -60, -60, -60, -60, null }, new double?[] { -45, -52, -60, -80, -60, -60, -80 }, out cg, out cd);
                        okA2 &= cg[0] == -5 && cd[0] == 0 && cg[1] == 0 && cd[3] == -6 && cg[3] == 0 && cd[6] == -6 && cg.Concat(cd).All(x => x <= 0 && x >= -6);
                        var ro = new ReglagesAudioJeu { Actif = true, OreilleG = cg, OreilleD = cd };
                        string go = AudioJeu.Generer(ro, ""), gs = AudioJeu.Generer(new ReglagesAudioJeu { Actif = true }, "");
                        var rlu = ReglagesAudioJeu.DepuisJson(NettoyagePC.Json.Lire(NettoyagePC.Json.Ecrire(ro.VersJson())) as System.Collections.Generic.Dictionary<string, object>);
                        okA2 &= go.Contains("Channel: L\r\nFilter: ON PK Fc 500 Hz Gain -5.0 dB Q 1.41") && go.Contains("Channel: R\r\nFilter: ON PK Fc 3000 Hz Gain -6.0 dB Q 1.41") && go.Contains("Channel: all\r\nEndIf:")
                            && !gs.Contains("Channel:") && rlu.OreilleG.SequenceEqual(cg) && rlu.OreilleD.SequenceEqual(cd) && rlu.Oreilles && !new ReglagesAudioJeu().Oreilles
                            && AudioJeu.Preampli(ro) == AudioJeu.Preampli(new ReglagesAudioJeu { Actif = true });
                        verifier(okA2, "test d'audition : bips au bon niveau dans une seule oreille, compensation par baisses (≤ 6 dB) écrite pour Equalizer APO et relue");
                    }
                    rapport.AppendLine("Pas boostés : explosion / pas lointain sans compresseur " + e0.ToString("F1", ci) + " dB ;" + txt);
                    // silence : rien n'est fabriqué ; souffle très faible : pas remonté
                    var cs = new CompresseurPas(100, 48000); var sil = new float[9600]; cs.Traiter(sil, 4800, 2);
                    var souffle = new float[96000]; var al = new Random(3); for (int i = 0; i < souffle.Length; i++) souffle[i] = (float)((al.NextDouble() * 2 - 1) * 0.0001);
                    double ns = 0; foreach (var v in souffle) ns += v * (double)v; cs = new CompresseurPas(100, 48000); cs.Traiter(souffle, 48000, 2);
                    double ns2 = 0; foreach (var v in souffle) ns2 += v * (double)v;
                    verifier(ok && gain65 >= 8 && Math.Abs(retour65) <= 3 && sil.All(v => v == 0) && 10 * Math.Log10(ns2 / ns) < 3, "pas boostés : le pas lointain gagne " + gain65.ToString("F1", ci) + " dB sur l'explosion (force 65), et celui d'après aussi, aucune saturation, silence et souffle pas remontés [ok=" + ok + " retour=" + retour65.ToString("F1", ci) + " silence=" + sil.All(v => v == 0) + " souffle=" + (10 * Math.Log10(ns2 / ns)).ToString("F1", ci) + "]");
                    var rm = new ReglagesMoteurSon { Actif = true, Force = 140, Arme = 7, Source = "{0.0.1.00000000}.{11111111-2222-3333-4444-555555555555}", Destination = "pas un id", DefautAvant = "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}" }.Borner();
                    var rr = ReglagesMoteurSon.Lire(rm.Json());
                    // sans câble virtuel (machine d'essai) : rien n'est branché ni lancé, et c'est dit
                    if (OperatingSystem.IsWindows() && MoteurSon.Cables().Count == 0)
                    {
                        string defAvant = AudioWindows.ParDefaut();
                        string err = MoteurSon.Allumer(65, true);
                        verifier(err.StartsWith("VB-Cable n'est pas installé") && !MoteurSon.EnMarche() && AudioWindows.ParDefaut() == defAvant && !MoteurSon.Lire().Actif, "pas boostés sans VB-Cable : refusé proprement (" + err + ")");
                    }
                    else if (!OperatingSystem.IsWindows()) verifier(MoteurSon.Allumer(65, true) == "Windows uniquement." && MoteurSon.Executer() == 2, "pas boostés hors Windows : refusé");
                    var ra = new ReglagesAudioJeu { AssistantFait = true };
                    verifier(ReglagesAudioJeu.DepuisJson(NettoyagePC.Json.Lire(NettoyagePC.Json.Ecrire(ra.VersJson())) as System.Collections.Generic.Dictionary<string, object>).AssistantFait && !new ReglagesAudioJeu().AssistantFait, "démarrage rapide : « fait » gardé dans les réglages");
                    verifier(rr.Actif && rr.Force == 130 && rr.Arme == 2 && new ReglagesMoteurSon().Arme == 1 && rr.Source == rm.Source && rr.Destination == "" && rr.DefautAvant == rm.DefautAvant && rr.JeuxSeulement && ReglagesMoteurSon.Lire("{\"Source\":\"C:\\\\x\"}").Source == "", "pas boostés : réglages bornés et relus, identifiants invalides refusés");
                }
                // duel à l'oreille : candidats différents, tous au même volume, aucun ne sature
                {
                    var cands = AudioJeu5.CandidatsDuel(rcomp, "cod.exe");
                    var sons = DemoAudio.Duel(cands.Select(x => x.Item2).ToList());
                    Func<byte[], Tuple<double, int>> mesure = w =>
                    {
                        double e = 0; int crete = 0, n = (w.Length - 44) / 2;
                        for (int i = 44; i + 1 < w.Length; i += 2) { int v = BitConverter.ToInt16(w, i); e += (double)v * v; crete = Math.Max(crete, Math.Abs(v)); }
                        return Tuple.Create(10 * Math.Log10(e / n + 1e-9), crete);
                    };
                    var m = sons.Select(mesure).ToList();
                    bool memeVolume = m.Max(x => x.Item1) - m.Min(x => x.Item1) < 0.3;
                    bool sansSaturer = m.All(x => x.Item2 <= 31200) && m.Max(x => x.Item2) >= 30500;
                    bool differents = cands.Select(x => string.Join(",", x.Item2.Gains)).Distinct().Count() == cands.Count && sons.Select(x => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(x))).Distinct().Count() == sons.Count;
                    bool calibres = cands.All(x => x.Item2.CalibActive && x.Item2.Actif);
                    verifier(cands.Count >= 3 && cands.Count <= 4 && memeVolume && sansSaturer && differents && calibres,
                        "duel à l'oreille : " + cands.Count + " profils différents (calibration comprise), même volume (écart " + (m.Max(x => x.Item1) - m.Min(x => x.Item1)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " dB), sans saturer");
                }
                // installation d'Equalizer APO par Velox : fichiers officiels figés, demande invalide refusée sans rien lancer
                string nApo, eApo, nApoArm, eApoArm, nAutre, eAutre;
                verifier(InstallationApo.Fichier("X64", out nApo, out eApo) && nApo == "EqualizerAPO-x64-1.4.2.exe" && eApo.Length == 64 && eApo == eApo.ToUpperInvariant()
                    && InstallationApo.Fichier("Arm64", out nApoArm, out eApoArm) && nApoArm == "EqualizerAPO-ARM64-1.4.2.exe" && eApoArm != eApo && !InstallationApo.Fichier("X86", out nAutre, out eAutre)
                    && InstallationApo.Adresse(nApo) == "https://downloads.sourceforge.net/project/equalizerapo/1.4.2/EqualizerAPO-x64-1.4.2.exe", "Equalizer APO : installateur officiel figé (nom, adresse, empreinte)");
                string fauxApo = Path.Combine(Path.GetTempPath(), "velox-essai-autre-nom.exe");
                File.WriteAllText(fauxApo, "x");
                {
                    // fenêtre d'Equalizer APO : chemin exact des modules Qt, variables Qt d'autres programmes retirées
                    var psiQt = new System.Diagnostics.ProcessStartInfo("x.exe") { UseShellExecute = false };
                    psiQt.Environment["QT_PLUGIN_PATH"] = @"C:\autre\plugins"; psiQt.Environment["QT_SCALE_FACTOR"] = "3";
                    InstallationApo.PreparerQt(psiQt, @"C:\Program Files\EqualizerAPO");
                    verifier(psiQt.Environment["QT_PLUGIN_PATH"] == Path.Combine(@"C:\Program Files\EqualizerAPO", "qt") && psiQt.Environment["QT_QPA_PLATFORM_PLUGIN_PATH"] == Path.Combine(@"C:\Program Files\EqualizerAPO", "qt", "platforms")
                        && !psiQt.Environment.ContainsKey("QT_SCALE_FACTOR"), "fenêtre d'Equalizer APO : chemin des modules Qt donné, autres variables Qt retirées");
                }
                try { verifier(InstallationApo.InstallerEnAdmin(new[] { "installer-apo" }) == 3 && InstallationApo.InstallerEnAdmin(new[] { "installer-apo", fauxApo }) == 3 && InstallationApo.InstallerEnAdmin(new[] { "installer-apo", Path.Combine(Path.GetTempPath(), "absent", nApo) }) == 3, "Equalizer APO : demande invalide refusée (rien n'est lancé)"); }
                finally { File.Delete(fauxApo); }
                // installation de VB-Cable par Velox : paquet officiel, bon installateur par architecture, demande invalide refusée
                {
                    var noms = new[] { "vbMmeCable64_win10.inf", "VBCABLE_Setup.exe", "VBCABLE_Setup_x64.exe", "VBCABLE_Setup_ARM64.exe", "readme.txt" };
                    verifier(InstallationCable.Adresse == "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip"
                        && InstallationCable.Installateur("X64", noms) == "VBCABLE_Setup_x64.exe" && InstallationCable.Installateur("Arm64", noms) == "VBCABLE_Setup_ARM64.exe"
                        && InstallationCable.Installateur("X86", noms) == "VBCABLE_Setup.exe" && InstallationCable.Installateur("Arm", noms) == null
                        && InstallationCable.Installateur("X64", new[] { "VBCABLE_Setup.exe" }) == null, "VB-Cable : paquet officiel et installateur choisi selon Windows");
                    verifier(InstallationCable.Signataire.IsMatch("CN=Vincent Burel, O=Vincent Burel, L=Paris, C=FR") && InstallationCable.Signataire.IsMatch("CN=VB-Audio Software, O=VB-Audio Software, C=FR") && InstallationCable.Signataire.IsMatch("CN=BUREL VINCENT Entrepreneur individuel, O=BUREL VINCENT Entrepreneur individuel, L=Eymet, C=FR")
                        && !InstallationCable.Signataire.IsMatch("CN=Autre Editeur, O=Autre, C=FR") && !InstallationCable.Signataire.IsMatch("CN=Faux, O=Faux, OU=VB-Audio")
                        && !InstallationCable.Signataire.IsMatch("CN=Pas VB-Audio, O=Pirate, C=FR") && !InstallationCable.Signataire.IsMatch("CN=\"Faux Vincent Burel\", C=FR"), "VB-Cable : seul un installateur signé par VB-Audio est lancé");
                    string fauxCable = Path.Combine(Path.GetTempPath(), "velox-essai-cable");
                    Directory.CreateDirectory(fauxCable);
                    try
                    {
                        verifier(InstallationCable.InstallerEnAdmin(new[] { "installer-cable" }) == 3 && InstallationCable.InstallerEnAdmin(new[] { "installer-cable", fauxCable }) == 3
                            && InstallationCable.InstallerEnAdmin(new[] { "installer-cable", Path.Combine(Path.GetTempPath(), "NettoyagePC-cable-absent") }) == 3, "VB-Cable : demande invalide refusée (rien n'est lancé)");
                    }
                    finally { Directory.Delete(fauxCable, true); }
                }
                verifier(AudioWindows.ChangerEnProcessus(new[] { "--sortie-audio-defaut", "C:\\Windows\\x.dll", "0" }) == 3 && AudioWindows.ChangerEnProcessus(new[] { "--sortie-audio-defaut", "{0.0.0.00000000}.{0a1b2c3d-4e5f-6789-abcd-ef0123456789}", "0,7" }) == 3, "changement de sortie (processus à part) : arguments vérifiés");
            }

            // ---- traductions : les lignes de l'Historique et les noms des profils existent en anglais et en espagnol
            string langueAvant = Langue.Code;
            try
            {
                foreach (var code in new[] { "en", "es" })
                {
                    Langue.Choisir(code);
                    foreach (var p in AudioJeu.Profils)
                    {
                        var rp = new ReglagesAudioJeu { Actif = true, Gains = (double[])p.Gains.Clone() };
                        var ra = rp.Copie(); ra.AutoJeu = true;
                        foreach (var t in new[] { AudioJeu.Titre(rp), AudioJeu.Titre(ra), p.Nom, p.Carte, p.Texte })
                            verifier(Langue.Connue(t), "sans traduction (" + code + ") : " + t);
                    }
                    foreach (var t in new[] { "Audio", "Studio son", "Entends chaque pas.", "Le Studio son fait partie de Velox Premium", "Réponse en fréquence", "Raccourcis clavier", "Audio jeu : égaliseur Voicemeeter coupé", "Voicemeeter n'est pas lancé : rien n'a été modifié.", "Cette sortie n'est plus branchée ou n'est plus active.", "Ctrl+Alt+F9 est déjà pris par un autre logiciel.",
                        "Audio jeu", "Audio jeu : égaliseur coupé", "Personnalisé", AudioJeu.Absent, AudioJeu.Refus, AudioJeu.Occupe, AudioJeu.ConfigInattendu }.Concat(AudioJeu.Bandes.Select(b => b.Nom)))
                        verifier(Langue.Connue(t), "sans traduction (" + code + ") : " + t);
                }
            }
            finally { Langue.Choisir(langueAvant); }

            foreach (var e in echecs) { erreurs++; rapport.AppendLine("ERREUR : audio jeu : " + e); }
            rapport.AppendLine("Audio jeu (fichier d'Equalizer APO, config.txt, Historique, annulation, désinstallation) : " + (erreurs == avant ? "tous les essais passent" : (erreurs - avant) + " essai(s) en échec") + " ; Preamp des deux valeurs de contrôle : " + lignes(f1)[2] + " et " + lignes(f2)[2]);
        }

        public static int Faire(string dossier, bool reel)
        {
            Directory.CreateDirectory(dossier);
            Habillage.Animations = false;   // états finaux, sans attendre les animations
            int erreurs = 0;
            var rapport = new System.Text.StringBuilder();
            ISourceBilan source = new BilanExemple();
            if (reel)
            {
                // vrai bilan, calculé une fois avant les captures (quelques secondes ; rien n'est modifié)
                try
                {
                    JournalDemarrage.Preparer();
                    var chrono = System.Diagnostics.Stopwatch.StartNew();
                    var figee = new SourceFigee(new SourceBilanPc());
                    rapport.AppendLine("Bilan réel : note " + figee.Bilan.Score + ", " + figee.Bilan.Points.Count + " points, en " + chrono.ElapsedMilliseconds + " ms");
                    foreach (var p in figee.Bilan.Points) rapport.AppendLine("  [" + p.Etat + "] " + p.Texte + (p.Cible != null ? "  -> " + p.Cible : ""));
                    rapport.AppendLine("  secteurs : " + string.Join(" / ", figee.Bilan.Secteurs));
                    rapport.AppendLine("  mesures : processeur " + figee.Bilan.Processeur + " %, mémoire " + figee.Bilan.Memoire + " %, disque " + figee.Bilan.DisqueLibre + ", température " + figee.Bilan.Temperature);
                    source = figee;
                }
                catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : bilan réel : " + ex); }
                // essais réels des outils de la 5.10 (lecture seule : rien n'est programmé ni modifié)
                try
                {
                    if (MisesAJour.Comparer("5.10", "5.9.10") <= 0 || MisesAJour.Comparer("5.10", "5.10.0.0") != 0 || MisesAJour.Comparer("5.9.10", "5.9.9") <= 0)
                    { erreurs++; rapport.AppendLine("ERREUR : comparaison des versions"); }
                    else rapport.AppendLine("Versions : 5.10 > 5.9.10 > 5.9.9, 5.10 = 5.10.0.0");
                    int joignables = 0;
                    foreach (var reg in new[] { "us-east-1", "eu-west-3", "eu-south-2", "ap-southeast-1" })
                    {
                        var r = Reseau.PingTcp(Reseau.HoteRegion(reg), reg, 3);
                        if (r.Moyenne >= 0) joignables++;
                        rapport.AppendLine("Ping " + reg + " : " + (r.Moyenne >= 0 ? Math.Round(r.Min) + " ms (gigue " + Math.Round(r.Gigue, 1) + ", perte " + r.Perte + " %) : " + Reseau.VerdictJeu(r.Min, r.Gigue, r.Perte) : "injoignable"));
                    }
                    if (joignables == 0) { erreurs++; rapport.AppendLine("ERREUR : aucune région de jeu joignable"); }
                    string etc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc");
                    double taille = DetectionJeux.TailleDossier(etc);
                    if (taille <= 0) { erreurs++; rapport.AppendLine("ERREUR : taille de dossier illisible (" + etc + ")"); }
                    else rapport.AppendLine("Taille de " + etc + " : " + Format.Taille(taille));
                    var jeux = DetectionJeux.Lister();
                    rapport.AppendLine("Jeux détectés : " + jeux.Count);
                    rapport.AppendLine("Extinction prévue : " + (Extinction.Prevue() == null ? "aucune" : "oui"));
                    rapport.AppendLine("Démarrages notés : " + TempsDemarrage.Lire().Count + " ; code de joueur : " + Succes.CodePartage(Succes.Exemple()));
                    // ---- 5.11
                    double u1 = UsageGpu.Lire(); System.Threading.Thread.Sleep(UsageGpu.IntervalleMs + 200); double u2 = UsageGpu.Lire();
                    rapport.AppendLine("Utilisation GPU : " + u1 + " puis " + u2 + " (−1 = pas de compteur sur cette machine)");
                    // relevé unique des programmes : même liste que Process.GetProcesses, et son coût
                    {
                        long o0 = GC.GetAllocatedBytesForCurrentThread(); var ch = System.Diagnostics.Stopwatch.StartNew();
                        for (int k = 0; k < 20; k++) foreach (var x in System.Diagnostics.Process.GetProcesses()) { var _ = x.ProcessName; x.Dispose(); }
                        double msAvant = ch.Elapsed.TotalMilliseconds / 20; long o1 = GC.GetAllocatedBytesForCurrentThread(); ch.Restart();
                        for (int k = 0; k < 20; k++) InstantaneProcessus.Programmes();
                        double msApres = ch.Elapsed.TotalMilliseconds / 20; long o2 = GC.GetAllocatedBytesForCurrentThread();
                        ch.Restart();
                        for (int k = 0; k < 3; k++) foreach (var x in System.Diagnostics.Process.GetProcesses()) { try { var _ = x.TotalProcessorTime; } catch { } x.Dispose(); }
                        double msOuverts = ch.Elapsed.TotalMilliseconds / 3;
                        var releve = InstantaneProcessus.Relever(); var liste = System.Diagnostics.Process.GetProcesses();
                        int communs = 0, memoireOk = 0;
                        foreach (var x in liste)
                        {
                            int i = releve == null ? -1 : releve.FindIndex(y => y.Pid == x.Id && y.Nom == x.ProcessName);
                            if (i >= 0) { communs++; if (Math.Abs(releve[i].Memoire - x.WorkingSet64) <= Math.Max(4 << 20, x.WorkingSet64 / 4)) memoireOk++; }
                            x.Dispose();
                        }
                        rapport.AppendLine("Liste des programmes : " + liste.Length + ", retrouvés " + communs + ", mémoire égale " + memoireOk + " ; avant " + msAvant.ToString("0.00") + " ms et " + (o1 - o0) / 20 / 1024 + " Ko (" + msOuverts.ToString("0.0") + " ms en ouvrant chaque programme), maintenant " + msApres.ToString("0.00") + " ms et " + (o2 - o1) / 20 / 1024 + " Ko");
                        if (releve == null || communs < liste.Length * 0.9 || memoireOk < communs * 0.9) { erreurs++; rapport.AppendLine("ERREUR : relevé des programmes différent de celui de Windows"); }
                        ch.Restart(); string src; InfosPc.Temperature(out src); double t1 = ch.Elapsed.TotalMilliseconds; ch.Restart(); InfosPc.Temperature(out src);
                        rapport.AppendLine("Température : " + t1.ToString("0.0") + " ms la première fois, " + ch.Elapsed.TotalMilliseconds.ToString("0.0") + " ms ensuite (source « " + src + " »)");
                    }
                    var wifi = Wifi.Lire(); string vw; int nw; var cw = Wifi.Conseils(wifi, out vw, out nw);
                    rapport.AppendLine("Wi-Fi : disponible " + wifi.Disponible + ", connecté " + wifi.Connecte + ", erreur « " + wifi.Erreur + " » ; verdict : " + vw + " (" + cw.Count + " conseil(s))");
                    double bande; int canal = Wifi.CanalDepuisFrequence(5180000, out bande);
                    if (canal != 36 || bande != 5 || Wifi.CanalDepuisFrequence(2437000, out bande) != 6 || bande != 2.4 || Wifi.CanalDepuisFrequence(5955000, out bande) != 1 || bande != 6)
                    { erreurs++; rapport.AppendLine("ERREUR : canaux Wi-Fi mal calculés"); }
                    var progs = ProgrammesInstalles.Lister();
                    rapport.AppendLine("Programmes installés : " + progs.Count);
                    if (Desinstalleur.NomSimple("Mon Appli 2.4.1 (x64)") != "Mon Appli" || Desinstalleur.NomSimple("Outil (64-bit)") != "Outil") { erreurs++; rapport.AppendLine("ERREUR : nom simplifié : " + Desinstalleur.NomSimple("Mon Appli 2.4.1 (x64)") + " / " + Desinstalleur.NomSimple("Outil (64-bit)")); }
                    // restes : un faux programme « VeloxEssaiRestes » avec un dossier de réglages et un raccourci, créés puis retirés ici
                    string nomEssai = "VeloxEssaiRestes";
                    string dRoaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), nomEssai);
                    string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), nomEssai + ".lnk");
                    Directory.CreateDirectory(dRoaming); File.WriteAllText(Path.Combine(dRoaming, "reglages.txt"), new string('x', 5000));
                    Directory.CreateDirectory(Path.GetDirectoryName(lnk)); File.WriteAllText(lnk, "essai");
                    var restes = Desinstalleur.ChercherRestes(new ProgrammeInstalle { Nom = nomEssai + " 1.2.3", Dossier = "" }, progs);
                    rapport.AppendLine("Restes trouvés : " + string.Join(" | ", restes.Select(x => x.Genre + " " + x.Chemin + " (" + x.Taille + " o, protégé " + x.Protege + ")")));
                    if (restes.Count != 2 || restes.Any(x => x.Protege)) { erreurs++; rapport.AppendLine("ERREUR : restes attendus : 2, non protégés"); }
                    int retires = restes.Count(Desinstalleur.Retirer);
                    rapport.AppendLine("Restes mis à la corbeille : " + retires + " ; dossier encore là : " + Directory.Exists(dRoaming) + " ; raccourci encore là : " + File.Exists(lnk));
                    if (Directory.Exists(dRoaming) || File.Exists(lnk))
                    {
                        // sur une machine sans corbeille (serveur d'essai), Windows refuse : ce n'est pas une erreur de Velox, on nettoie
                        rapport.AppendLine("  (corbeille refusée sur cette machine : nettoyage direct de l'essai)");
                        try { Directory.Delete(dRoaming, true); } catch { } try { File.Delete(lnk); } catch { }
                    }
                    else
                    {
                        int okR, perdus; Historique.RestaurerCorbeille(new[] { dRoaming, lnk }, out okR, out perdus);
                        rapport.AppendLine("Restauration depuis la corbeille : " + okR + " remis, " + perdus + " introuvable(s) ; dossier revenu : " + Directory.Exists(dRoaming));
                        if (okR != 2 || !File.Exists(Path.Combine(dRoaming, "reglages.txt"))) { erreurs++; rapport.AppendLine("ERREUR : restauration des restes"); }
                        try { Directory.Delete(dRoaming, true); } catch { } try { File.Delete(lnk); } catch { }
                    }
                    // FPS en direct : lecture d'un fichier de mesures fabriqué (2 programmes, 100 puis 50 images)
                    string csv = Path.Combine(Path.GetTempPath(), "velox-essai-fps.csv");
                    var sb = new System.Text.StringBuilder("Application,ProcessID,SwapChainAddress,PresentRuntime,MsBetweenPresents\r\n");
                    for (int i = 0; i < 100; i++) sb.Append("jeu.exe,4242,0x1,DXGI,10.0\r\n");
                    for (int i = 0; i < 30; i++) sb.Append("dwm.exe,900,0x2,DXGI,16.6\r\n");
                    File.WriteAllText(csv, sb.ToString());
                    string app; double fps1 = Fps.LireDirect(csv, 0, out app);
                    sb.Clear(); for (int i = 0; i < 50; i++) sb.Append("jeu.exe,4242,0x1,DXGI,20.0\r\n");
                    File.AppendAllText(csv, sb.ToString());
                    string app2; double fps2 = Fps.LireDirect(csv, 4242, out app2);
                    rapport.AppendLine("FPS en direct (fichier d'essai) : " + Math.Round(fps1) + " (" + app + ") puis " + Math.Round(fps2) + " (" + app2 + ")");
                    if (Math.Abs(fps1 - 100) > 0.5 || Math.Abs(fps2 - 50) > 0.5 || app != "jeu.exe") { erreurs++; rapport.AppendLine("ERREUR : calcul des FPS en direct"); }
                    try { File.Delete(csv); } catch { }
                    string appVide; Fps.LireDirect(csv, 0, out appVide);   // fichier absent : la lecture repart de zéro
                    // ---- 5.12 : Boîte noire. D'abord la logique (partie simulée de 90 secondes à 100 imagesSim par seconde, deux saccades)
                    {
                        string fichierBoite = Path.Combine(Chemins.Local, "boite-noire.json");
                        string sauvegardeBoite = File.Exists(fichierBoite) ? File.ReadAllText(fichierBoite) : null;
                        var ancienneSim = BoiteNoire.PartieFinie;
                        SessionBoite recueSim = null;
                        BoiteNoire.PartieFinie = xb => recueSim = xb;
                        BoiteNoire.SeuilCpu = 92;
                        var debutSim = DateTime.Now.AddMinutes(-5);
                        for (int iSim = 0; iSim < 90; iSim++)
                        {
                            var imagesSim = Enumerable.Repeat(10.0, 100).ToList();
                            var etatSim = new SecondeBoite { Heure = debutSim.AddSeconds(iSim), Cpu = 40, Ram = 50, TempCpu = 60, TempGpu = 65, Disque = 5 };
                            if (iSim == 50) { imagesSim[40] = 200; etatSim.Programme = "Discord"; etatSim.ProgrammeCoeur = 95; }
                            if (iSim == 70) { imagesSim[10] = 150; etatSim.TempCpu = 95; }
                            if (iSim == 80) { imagesSim[10] = 25; }   // 25 ms : trop court pour une saccade
                            BoiteNoire.Seconde(etatSim, imagesSim, "jeu-essai.exe", 4242);
                        }
                        bool enCoursBoite = BoiteNoire.EnCours;
                        BoiteNoire.Terminer();
                        BoiteNoire.PartieFinie = ancienneSim;
                        var relueSim = BoiteNoire.Parties().FirstOrDefault();
                        var causesSim = recueSim != null ? BoiteNoire.Causes(recueSim) : new System.Collections.Generic.List<CauseBoite>();
                        rapport.AppendLine("Boîte noire (partie simulée) : en cours " + enCoursBoite + ", reçue " + (recueSim != null) + (recueSim != null ? ", saccades " + recueSim.Saccades.Count + " (" + string.Join(", ", recueSim.Saccades.Select(kb => kb.Cause + ":" + kb.Programme + ":" + kb.Ms)) + "), FPS moyen " + Math.Round(recueSim.FpsMoyen, 1) + ", FPS 1 % " + Math.Round(recueSim.Fps1, 1) + ", note " + recueSim.Note + ", causes " + causesSim.Count : "") + ", relue " + (relueSim != null ? relueSim.Jeu + " " + relueSim.Saccades.Count : "non"));
                        if (!enCoursBoite || recueSim == null || recueSim.Saccades.Count != 2 || recueSim.Saccades[0].Cause != "programme" || recueSim.Saccades[0].Programme != "Discord" || recueSim.Saccades[1].Cause != "chaleur"
                            || recueSim.FpsMoyen < 95 || recueSim.FpsMoyen > 100.5 || recueSim.Fps1 < 90 || recueSim.Fps1 > 100.5 || recueSim.Note < 35 || recueSim.Note > 45 || causesSim.Count != 2
                            || relueSim == null || relueSim.Jeu != "jeu-essai.exe" || relueSim.Saccades.Count != 2 || BoiteNoire.EnCours)
                        { erreurs++; rapport.AppendLine("ERREUR : Boîte noire (partie simulée)"); }
                        try { if (sauvegardeBoite != null) File.WriteAllText(fichierBoite, sauvegardeBoite); else File.Delete(fichierBoite); } catch { }
                        bool reglesBoite = BoiteNoire.EstSaccade(40, 8) && !BoiteNoire.EstSaccade(30, 5) && !BoiteNoire.EstSaccade(60, 20) && !BoiteNoire.EstSaccade(4000, 10)
                            && ActiviteProgrammes.NomSansNumero("chrome#3") == "chrome" && ActiviteProgrammes.Famille("MsMpEng") == "antivirus" && BoiteNoire5.EstUnJeu("Cyberpunk2077.exe") && !BoiteNoire5.EstUnJeu("chrome.exe") && !BoiteNoire5.EstUnJeu("dwm.exe");
                        rapport.AppendLine("Boîte noire (règles) : " + reglesBoite);
                        if (!reglesBoite) { erreurs++; rapport.AppendLine("ERREUR : Boîte noire (règles)"); }
                        // puis les vrais compteurs de Windows : activité des programmes et du disque
                        ActiviteProgrammes.Lire(); ActiviteProgrammes.Disque();
                        var chronoSim = System.Diagnostics.Stopwatch.StartNew();
                        while (chronoSim.ElapsedMilliseconds < 1200) { }   // ce programme travaille : il doit apparaître dans le relevé
                        var actifsSim = ActiviteProgrammes.Lire();
                        double occupationSim = ActiviteProgrammes.Disque();
                        string moiNom = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
                        var moiActif = actifsSim.FirstOrDefault(xb => xb.Pid == Environment.ProcessId);
                        rapport.AppendLine("Activité des programmes : " + actifsSim.Count + " actif(s), ce programme (" + moiNom + ") : " + (moiActif != null ? Math.Round(moiActif.Coeur) + " % d'un cœur" : "absent") + ", disque occupé à " + Math.Round(occupationSim) + " %, les plus actifs : " + string.Join(", ", actifsSim.OrderByDescending(xb => xb.Coeur).Take(4).Select(xb => xb.Nom + " " + Math.Round(xb.Coeur) + "%")));
                        if (moiActif == null || moiActif.Coeur < 30 || moiActif.Coeur > 250 || occupationSim < 0) { erreurs++; rapport.AppendLine("ERREUR : activité des programmes"); }
                        var coupableSim = Coupable.Observer(2, null, null, null);
                        int nivC; string progC;
                        string verdictC = Coupable.Verdict(coupableSim, out nivC, out progC);
                        rapport.AppendLine("Qui ralentit mon PC (2 s) : " + coupableSim.Programmes.Count + " programme(s), verdict « " + verdictC + " » " + progC);
                        if (verdictC == "") { erreurs++; rapport.AppendLine("ERREUR : Qui ralentit mon PC"); }
                    }
                    // ---- 5.13 : Autopilote. D'abord la logique, avec des réglages simulés : la priorité haute réduit les images lentes
                    // (elle doit être gardée), le mode d'alimentation ne change rien (il doit être annulé « aucun effet »)
                    {
                        string apFichier = Path.Combine(Chemins.Local, "autopilote.json");
                        string apSauve = File.Exists(apFichier) ? File.ReadAllText(apFichier) : null;
                        var apAppliquer = Autopilote.Appliquer; var apVerdict = Autopilote.Verdict;
                        int apDuree = Autopilote.DureeBloc, apEchauffement = Autopilote.Echauffement;
                        var apAppels = new System.Collections.Generic.List<string>(); var apVerdicts = new System.Collections.Generic.List<string>();
                        bool apPriorite = false;
                        try
                        {
                            Autopilote.Appliquer = (r, avec, pid, cible) => { apAppels.Add(r + (avec ? "+" : "-")); if (r == "priorite") apPriorite = avec; return true; };
                            Autopilote.Verdict = (j, e) => apVerdicts.Add(e.Reglage + ":" + e.Etat + ":" + e.Raison);
                            Autopilote.DureeBloc = 20; Autopilote.Echauffement = 5;
                            Autopilote.Recommencer("jeu-auto.exe");
                            var apHasard = new Random(7);
                            for (int apI = 0; apI < 3000 && apVerdicts.Count < 2; apI++)
                            {
                                var apImages = new System.Collections.Generic.List<double>();
                                for (int apK = 0; apK < 100; apK++) apImages.Add(10 + (apHasard.NextDouble() < (apPriorite ? 0.004 : 0.03) ? 6 : 0) + apHasard.NextDouble() * 0.5);
                                Autopilote.Seconde("jeu-auto.exe", 4343, apImages, false);
                            }
                            Autopilote.Terminer();
                            var apRelu = Autopilote.Charger().FirstOrDefault(x => x.Jeu == "jeu-auto.exe");
                            string apEtats = apRelu == null ? "non relu" : string.Join(", ", apRelu.Essais.Select(x => x.Reglage + "=" + x.Etat + "(" + x.Raison + ", " + x.Blocs.Count + " blocs, FPS min " + Math.Round(x.Gain1 * 100) + " %)"));
                            int apPlus = apAppels.Count(x => x.EndsWith("+")), apMoins = apAppels.Count(x => x.EndsWith("-"));
                            rapport.AppendLine("Autopilote (simulé) : verdicts " + string.Join(" / ", apVerdicts) + " ; relu : " + apEtats + " ; réglages appliqués " + apPlus + ", retirés " + apMoins + ", priorité encore appliquée : " + apPriorite);
                            if (apVerdicts.Count != 2 || apVerdicts[0] != "priorite:garde:" || apVerdicts[1] != "alimentation:annule:aucun" || apPriorite || apRelu == null
                                || apRelu.Essais.First(x => x.Reglage == "priorite").Etat != "garde" || apRelu.Essais.First(x => x.Reglage == "priorite").Gain1 < 0.2)
                            { erreurs++; rapport.AppendLine("ERREUR : Autopilote (simulé)"); }
                        }
                        finally
                        {
                            Autopilote.Appliquer = apAppliquer; Autopilote.Verdict = apVerdict; Autopilote.DureeBloc = apDuree; Autopilote.Echauffement = apEchauffement;
                            try { if (apSauve != null) File.WriteAllText(apFichier, apSauve); else File.Delete(apFichier); } catch { }
                        }
                        bool apStats = Autopilote.MannWhitney(new System.Collections.Generic.List<double> { 5, 6, 7, 8, 9, 10 }, new System.Collections.Generic.List<double> { 1, 2, 3, 4, 5, 6 }) < 0.05
                            && Autopilote.MannWhitney(new System.Collections.Generic.List<double> { 1, 2, 3, 4, 5, 6 }, new System.Collections.Generic.List<double> { 5, 6, 7, 8, 9, 10 }) > 0.9;
                        rapport.AppendLine("Autopilote (test statistique) : " + apStats);
                        if (!apStats) { erreurs++; rapport.AppendLine("ERREUR : Autopilote (test statistique)"); }
                        // puis pour de vrai : priorité d'un vrai programme changée, notée pour un arrêt brutal, puis rétablie
                        string apRetablir = Path.Combine(Chemins.Local, "autopilote-retablir.json");
                        var apPing = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Chemins.Systeme32, "ping.exe"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
                        try
                        {
                            // (le programme d'essai hérite de la priorité de ce processus de test, parfois « inférieure »)
                            apPing.PriorityClass = System.Diagnostics.ProcessPriorityClass.Normal;
                            bool apHaut = Autopilote.Priorite(apPing.Id, System.Diagnostics.ProcessPriorityClass.High);
                            apPing.Refresh(); var apLu = apPing.PriorityClass; bool apNote = File.Exists(apRetablir);
                            Autopilote.Retablir(apPing.Id, System.Diagnostics.ProcessPriorityClass.High);
                            apPing.Refresh(); var apLu2 = apPing.PriorityClass; bool apNote2 = File.Exists(apRetablir);
                            rapport.AppendLine("Autopilote (priorité réelle) : haute " + apHaut + " (" + apLu + "), notée " + apNote + ", rétablie " + apLu2 + ", note effacée " + !apNote2 + ", anti-triche vu : " + Autopilote.AntiTricheActif());
                            if (!apHaut || apLu != System.Diagnostics.ProcessPriorityClass.High || !apNote || apLu2 != System.Diagnostics.ProcessPriorityClass.Normal || apNote2) { erreurs++; rapport.AppendLine("ERREUR : Autopilote (priorité réelle)"); }
                        }
                        finally { try { apPing.Kill(); } catch { } apPing.Dispose(); }
                        // et le mode d'alimentation, si le PC n'est pas déjà en « Performances élevées »
                        string apPlanInitial = Alimentation.PlanActif();
                        // machine d'essai déjà en « Performances élevées » : on passe un instant en « Équilibré » pour pouvoir essayer
                        if (apPlanInitial == Alimentation.Performances && Alimentation.Liste().Contains(Alimentation.Equilibre)) Alimentation.Activer(Alimentation.Equilibre);
                        string apPlan = Alimentation.PlanActif();
                        if (apPlan != "" && apPlan != Alimentation.Performances && Alimentation.Liste().Contains(Alimentation.Performances) && !File.Exists(Chemins.Fichier("modejeu.json")))
                        {
                            bool apOk = Autopilote.Appliquer("alimentation", true, 0, "");
                            string apPendant = Alimentation.PlanActif();
                            Autopilote.Appliquer("alimentation", false, 0, "");
                            string apApres = Alimentation.PlanActif();
                            rapport.AppendLine("Autopilote (alimentation réelle) : avant " + apPlan + ", pendant " + apPendant + " (" + apOk + "), après " + apApres);
                            if (!apOk || apPendant != Alimentation.Performances || apApres != apPlan) { erreurs++; rapport.AppendLine("ERREUR : Autopilote (alimentation réelle)"); }
                        }
                        else rapport.AppendLine("Autopilote (alimentation réelle) : non essayé (plan actif « " + apPlan + " », Performances élevées absent ou déjà actif)");
                        if (apPlanInitial != "" && Alimentation.PlanActif() != apPlanInitial) Alimentation.Activer(apPlanInitial);
                    }
                    // FPS en direct pour de vrai : PresentMon officiel téléchargé, lancé comme le fait le processus administrateur,
                    // et son fichier de mesures lu PENDANT qu'il tourne ; puis arrêt dès que le témoin disparaît.
                    try
                    {
                        string emp = null, ver, src = "-";
                        if (Fps.OutilPresent) emp = Moteur.Empreinte(Fps.Exe); else src = Fps.Telecharger(out emp, out ver);
                        var tem = new System.Threading.Mutex(false, @"Local\VeloxFpsDirect");
                        var tache = System.Threading.Tasks.Task.Run(() => Fps.DirectEnAdmin(new[] { "fps-direct", src, emp }));
                        bool lisible = false; long tailleCsv = -1; double vu = -1; string appVue = ""; int lectures = 0;
                        for (int i = 0; i < 12 && !tache.IsCompleted; i++)
                        {
                            System.Threading.Thread.Sleep(1000);
                            try { using (var fs = new FileStream(Fps.CsvDirect, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { lisible = true; tailleCsv = fs.Length; } } catch { }
                            string a2; double v = Fps.LireDirect(Fps.CsvDirect, 0, out a2); lectures++;
                            if (v > 0) { vu = v; appVue = a2; }
                        }
                        bool finiTropTot = tache.IsCompleted;
                        string fin = finiTropTot ? (tache.IsFaulted ? "exception " + tache.Exception.InnerException : "code " + tache.Result) : "en marche";
                        tem.Dispose();
                        bool arrete = false; try { arrete = tache.Wait(25000); } catch { arrete = true; }
                        bool reste = File.Exists(Fps.CsvDirect);
                        rapport.AppendLine("FPS en direct (PresentMon réel) : fichier lisible pendant la mesure " + lisible + " (" + tailleCsv + " o), " + lectures + " lecture(s), FPS vus " + Math.Round(vu) + " (" + appVue + "), état avant l'arrêt : " + fin + ", arrêté après le témoin : " + arrete + ", fichier laissé : " + reste);
                        if (finiTropTot && tache.IsFaulted && tache.Exception.InnerException is System.Net.WebException) rapport.AppendLine("(réseau indisponible : essai non concluant)");
                        else if (!lisible || finiTropTot || !arrete || reste) { erreurs++; rapport.AppendLine("ERREUR : FPS en direct avec le vrai PresentMon"); }
                    }
                    catch (System.Net.WebException ex) { rapport.AppendLine("FPS en direct (PresentMon réel) : non essayé, téléchargement impossible : " + ex.Message); }
                }
                catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : essais 5.10 : " + ex); }
            }
            // Audio jeu : calcul du fichier d'Equalizer APO, config.txt, Historique et annulation (dans un dossier d'essai : rien n'est lu ni écrit ailleurs)
            try { EssaisAudioJeu(rapport, ref erreurs); }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : essais de l'audio jeu : " + ex); }
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).AvecPolicesSures().SetupWithoutStarting();
            var f = new FenetrePrincipale(source) { Pseudo = "Damien" };
            f.Show();
            // style classique (l'apparence d'avant la 5.5), pour comparer
            try
            {
                foreach (var st in new[] { "classique", "hud" })
                {
                    Habillage.ChoisirStyle(st); f.ChangerTheme(true); f.Afficher("Accueil", false);
                    for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    Capturer(f, dossier, st + "-Accueil.png", rapport, ref erreurs);
                }
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : styles classique et HUD : " + ex); }
            finally { Habillage.ChoisirStyle("arrondi"); f.ChangerTheme(true); }
            foreach (var sombre in new[] { true, false })
            {
                f.ChangerTheme(sombre);
                foreach (var cle in new[] { "Accueil", "Nettoyer", "Premium" })
                {
                    try
                    {
                        f.Afficher(cle, false);
                        for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                        var image = f.CaptureRenderedFrame();
                        string nom = (sombre ? "sombre-" : "clair-") + cle + ".png";
                        if (image == null) { erreurs++; rapport.AppendLine("ERREUR : capture vide " + nom); continue; }
                        using (image) image.Save(Path.Combine(dossier, nom));
                        rapport.AppendLine("OK : " + nom);
                    }
                    catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : " + cle + " : " + ex); }
                }
            }
            // rubrique Nettoyer : ses trois onglets, et « Plus d'options » ouvert
            try
            {
                f.ChangerTheme(true);
                foreach (var onglet in new[] { "Disques", "Doublons" })
                {
                    f.SousPage("Nettoyer", onglet);
                    f.Afficher("Nettoyer", false);
                    Capturer(f, dossier, "sombre-Nettoyer-" + onglet + ".png", rapport, ref erreurs);
                }
                f.SousPage("Nettoyer", "Nettoyage");
                f.OptionOuverte("Nettoyage", true);
                f.Afficher("Nettoyer", false);
                Capturer(f, dossier, "sombre-Nettoyer-options.png", rapport, ref erreurs);
                f.OptionOuverte("Nettoyage", false);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : onglets de Nettoyer : " + ex); }

            // rubrique Accélérer : optimisation et jeux (les listes de démarrage et d'applications ne sont lues que sous Windows)
            try
            {
                foreach (var onglet in new[] { "Optimisation", "Jeux" })
                {
                    f.SousPage("Accelerer", onglet);
                    f.Afficher("Accelerer", false);
                    Capturer(f, dossier, "sombre-Accelerer-" + onglet + ".png", rapport, ref erreurs);
                }
                if (OperatingSystem.IsWindows())
                    foreach (var onglet in new[] { "Demarrage", "Applications" })
                    {
                        f.SousPage("Accelerer", onglet);
                        f.Afficher("Accelerer", false);
                        for (int k = 0; k < 40; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(100); }   // liste lue en arrière-plan
                        Capturer(f, dossier, "sombre-Accelerer-" + onglet + ".png", rapport, ref erreurs);
                    }
                f.SousPage("Accelerer", "Optimisation");
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : onglets d'Accélérer : " + ex); }

            // programmes au démarrage d'exemple (conseils, impact, bouton « ceux qui peuvent attendre ») et résumé après nettoyage
            try
            {
                Func<string, string, bool, ElementDemarrage> el = (nom, cmd, actif) => new ElementDemarrage { Nom = nom, Commande = cmd, Lieu = "Registre (ton compte)", Actif = actif };
                PageDemarrage5.Exemple = new System.Collections.Generic.List<ElementDemarrage>
                {
                    el("Steam", @"""C:\Program Files (x86)\Steam\steam.exe"" -silent", true),
                    el("Discord", @"C:\Users\Camille\AppData\Local\Discord\Update.exe --processStart Discord.exe", true),
                    el("EpicGamesLauncher", @"""C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"" -silent", true),
                    el("Spotify", @"C:\Users\Camille\AppData\Roaming\Spotify\Spotify.exe /minimized", true),
                    el("MicrosoftEdgeAutoLaunch_0A1B2C", @"""C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"" --no-startup-window", true),
                    el("OneDrive", @"""C:\Program Files\Microsoft OneDrive\OneDrive.exe"" /background", true),
                    el("SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", true),
                    el("RtkAudUService", @"""C:\Windows\System32\DriverStore\FileRepository\realtekservice.inf_amd64\RtkAudUService64.exe"" -background", true),
                    el("Logi Options+", @"""C:\Program Files\LogiOptionsPlus\logioptionsplus_agent.exe"" /minimized", true),
                    el("Updater de Pilote Gratuit", @"""C:\Program Files\PiloteGratuit\updater.exe"" /tray", false),
                };
                f.SousPage("Accelerer", "Demarrage");
                f.Afficher("Accelerer", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-demarrage-conseils.png", rapport, ref erreurs);
                PageDemarrage5.Exemple = null;
                f.SousPage("Accelerer", "Optimisation");
                Gains5.Exemple = new GainsNettoyage { Dernier = DateTime.Now, DernierOctets = (long)(2.7 * 1073741824.0), Total = (long)(18.4 * 1073741824.0), Nombre = 9 };
                Gains5.Montrer(f, Gains5.Exemple, 72, 86, 4);
                Capturer(f, dossier, "sombre-gains.png", rapport, ref erreurs);
                f.ViderCalques(); Gains5.Exemple = null;
            }
            catch (Exception ex) { PageDemarrage5.Exemple = null; Gains5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : démarrage et gains : " + ex); }
            try
            {
                // 5.7 : mises à jour des applications, profils, signaler un problème
                MajApplis5.Exemple = new System.Collections.Generic.List<AppAMettreAJour>
                {
                    new AppAMettreAJour { Nom = "Discord", Id = "Discord.Discord", Version = "1.0.9210", Disponible = "1.0.9215" },
                    new AppAMettreAJour { Nom = "Mozilla Firefox (x64 fr)", Id = "Mozilla.Firefox.fr", Version = "144.0.2", Disponible = "145.0" },
                    new AppAMettreAJour { Nom = "7-Zip 25.00 (x64)", Id = "7zip.7zip", Version = "25.00", Disponible = "25.01" },
                    new AppAMettreAJour { Nom = "VLC media player", Id = "VideoLAN.VLC", Version = "3.0.21", Disponible = "3.0.22" },
                    new AppAMettreAJour { Nom = "Steam", Id = "Valve.Steam", Version = "2.10.91.91", Disponible = "—", Exclue = true },
                };
                MajApplis5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-majapplis.png", rapport, ref erreurs);
                f.ViderCalques(); MajApplis5.Exemple = null;
                // diagnostic jeu sur 100 : PC d'exemple (rien n'est lu)
                DiagnosticJeu5.Exemple = new DonneesDiagJeu
                {
                    Ping = new ResultatPing { Moyenne = 31, Min = 24, Gigue = 3 }, RegionPing = "Paris", TemperatureGpu = 47,
                    Wifi = new EtatWifi { Disponible = true, Connecte = true, Signal = 41 },
                    Son = new System.Collections.Generic.List<ConstatAide> { new ConstatAide { Niveau = ConstatAide.Bon, Titre = "Le son sort sur ton casque", Detail = "Arctis Nova 7" } },
                    Bilan = new DonneesBilan { DisqueLibre = 30e9, DisqueTotal = 500e9, RamTotal = 32e9, RamLibre = 18e9, Tache = true, MpPresent = true, MpTempsReel = true, MpAge = 1, PointConnu = true, PointDate = DateTime.Now.AddDays(-3),
                        Demarre = DateTime.Now.AddHours(-5), DernierJournal = DateTime.Now.AddDays(-2), NomGpu = "NVIDIA GeForce RTX 4070", DatePiloteGpu = DateTime.Now.AddMonths(-7), RamPrevue = 6000, RamReelle = 4800 },
                };
                DiagnosticJeu5.Ouvrir(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(80); }
                Capturer(f, dossier, "sombre-diagnostic-jeu.png", rapport, ref erreurs);
                f.ViderCalques(); DiagnosticJeu5.Exemple = null;
                // mode streamer : OBS d'exemple qui capte le casque (rien n'est lu)
                ModeStreamer5.Exemple = new DonneesStreamer
                {
                    ObsInstalle = true, PasActif = true, Collection = "Warzone", Casque = "11111111-1111-1111-1111-111111111111", NomCable = "CABLE Input (VB-Audio Virtual Cable)",
                    Cables = new System.Collections.Generic.List<string> { "22222222-2222-2222-2222-222222222222" },
                    Noms = new System.Collections.Generic.Dictionary<string, string> { { "11111111-1111-1111-1111-111111111111", "Casque (Arctis Nova 7)" }, { "22222222-2222-2222-2222-222222222222", "CABLE Input (VB-Audio Virtual Cable)" } },
                    Captures = new System.Collections.Generic.List<CaptureObs> { new CaptureObs { Source = "Audio du bureau", Appareil = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}" }, new CaptureObs { Source = "Son Discord", Appareil = "default" } },
                };
                ModeStreamer5.Ouvrir(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(80); }
                Capturer(f, dossier, "sombre-mode-streamer.png", rapport, ref erreurs);
                f.ViderCalques(); ModeStreamer5.Exemple = null;
                // Velox te parle : réglages d'exemple (rien n'est écouté ni écrit)
                Voix5.Exemple = new ReglagesVoix { Mode = ReglagesVoix.ParTouche };
                Voix5.Ouvrir(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(80); }
                Capturer(f, dossier, "sombre-voix.png", rapport, ref erreurs);
                f.ViderCalques(); Voix5.Exemple = null;
                VoixEnJeu5.Capturer(dossier, (w, nom) => { using (var i = w.CaptureRenderedFrame()) i.Save(Path.Combine(dossier, nom)); rapport.AppendLine("OK : " + nom); });
                // Velox Sync : classement d'exemple (rien n'est demandé au service)
                VeloxSync5.Exemple = new System.Collections.Generic.List<PresetPartage>
                {
                    new PresetPartage { Code = VeloxSync.Coder(new ReglagePartage { Force = 130, Arme = 1, Style = 0, MesPas = true }), Nom = "Réglage de Damien", Jeu = "cod", Imports = 248 },
                    new PresetPartage { Code = VeloxSync.Coder(new ReglagePartage { Force = 100, Arme = 2, Style = 1, MesPas = true }), Nom = "Warzone Rebirth", Jeu = "cod", Imports = 131 },
                    new PresetPartage { Code = VeloxSync.Coder(new ReglagePartage { Force = 65, Arme = 1, Style = 0, MesPas = false }), Nom = "Calme et net", Jeu = "cod", Imports = 47 },
                };
                VeloxSync5.Ouvrir(f, "cod");
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-velox-sync.png", rapport, ref erreurs);
                f.ViderCalques(); VeloxSync5.Exemple = null;
                Profils5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-profils.png", rapport, ref erreurs);
                f.ViderCalques();
                // fenêtre de question au texte très long (nouveautés de trois versions) : le texte défile, le bouton et la croix restent visibles
                f.Demander(Langue.F("Velox {0} est installé : voici les nouveautés", Appli.Version), string.Join("\n", JournalVersions.Liste.Take(3).SelectMany(v => new[] { Langue.T("Version") + " " + v.Key }.Concat(v.Value.Select(l => "•  " + Langue.T(l))).Concat(new[] { "" }))).Trim(), "Super", null, r => { });
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-nouveautes-longues.png", rapport, ref erreurs);
                f.ViderCalques();
                Signaler5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-signaler.png", rapport, ref erreurs);
                f.ViderCalques();
                // planète vivante et le Témoin : données d'exemple (rien n'est mesuré ni écrit)
                Planete5.Exemple = true; Planete5.Ouvrir(f);
                for (int k = 0; k < 20; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-planete.png", rapport, ref erreurs);
                // 5.33 : l'album des créatures (plus bas dans la page)
                foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is Planete5).Take(1))
                {
                    var titreAlbum = f.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == Langue.T("Album de créatures"));
                    var posAlbum = titreAlbum?.TranslatePoint(new Point(0, 0), (Visual)defil.Content);
                    defil.Offset = new Vector(0, Math.Max(0, (posAlbum?.Y ?? 900) - 60));
                }
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-planete-album.png", rapport, ref erreurs);
                f.ViderCalques();
                Temoin.MoteurTemoin.ChargerExemple(); Temoin5.Exemple = true; Temoin5.Ouvrir(f);
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-temoin.png", rapport, ref erreurs);
                f.ViderCalques();
                Widget5.Apercu(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-widget.png", rapport, ref erreurs);
                f.ViderCalques();
                f.Afficher("Accueil", false);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Visite5.Lancer(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-visite.png", rapport, ref erreurs);
                f.ViderCalques();
                f.SousPage("Nettoyer", "Nettoyage"); f.Afficher("Nettoyer", false);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-Nettoyer-hud.png", rapport, ref erreurs);
                Annonce5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-annonce.png", rapport, ref erreurs);
                f.ViderCalques();
                AnnonceVelox5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-annonce-velox.png", rapport, ref erreurs);
                f.ViderCalques();
                // profil Gamer : néon, ligne RGB, QG GAMER, succès
                Habillage.Gamer = true; QgGamer5.Exemple = Succes.Exemple();
                Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(true); f.Afficher("Accueil", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-accueil.png", rapport, ref erreurs);
                Gamer5.Trophee(f, Langue.T("SUCCÈS DÉBLOQUÉ"), Langue.T("Dix gigas"), Langue.T("Libérer 10 Go au total"), true);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-trophee.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                Gamer5.Cinematique(f);
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-boost.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                SessionJeu5.CpuMoyen = 38; SessionJeu5.CpuMax = 71; SessionJeu5.TempMax = 74; SessionJeu5.GpuMax = 68; SessionJeu5.RamMax = 57; SessionJeu5.NbMesures = 800;
                SessionJeu5.Rapport(f, DateTime.Now.AddMinutes(-134));
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-session.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                ExempleAudioJeu(out AudioJeu5.Exemple, true);   // carte Pas boostés allumée, avec son relief
                {
                    // QG Gamer refait (5.36) : avant la partie, menu ouvert, mode jeu prêt, en partie, version gratuite, petite fenêtre, thème clair
                    var exQg = AudioJeu5.Exemple; string idQg = exQg.Cables[0].Sortie;
                    exQg.Windows.Add(new SortieWindows { Id = idQg, Guid = AudioWindows.GuidDe(idQg), Nom = "Velox Studio (VB-Audio Virtual Cable)" });
                    f.Pseudo = "Damien";
                    Action<QgModele5.Moment, bool, string, string[]> qg = (moment, gratuit, fichier, attendus) =>
                    {
                        QgGamer5.ExempleMoment = moment; QgGamer5.ExempleGratuit = gratuit;
                        f.Afficher("Outils", false); f.Afficher("Accueil", false); Pomper();
                        int e = 0; Capturer(f, dossier, fichier, rapport, ref e); erreurs += e;
                        var vus = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                        foreach (var a in attendus) if (!vus.Contains(a)) { erreurs++; rapport.AppendLine("ERREUR : QG Gamer, " + fichier + " : « " + a + " » absent"); }
                        if (f.GetVisualDescendants().OfType<Onde5>().Count(x => x.IsEffectivelyVisible) != 1) { erreurs++; rapport.AppendLine("ERREUR : QG Gamer, " + fichier + " : l'Onde est absente"); }
                        // rien ne déborde : la colonne tient dans la scène, chaque texte dans sa carte
                        foreach (var q in f.GetVisualDescendants().OfType<QgGamer5>())
                            foreach (var d in q.Debordements()) { erreurs++; rapport.AppendLine("ERREUR : QG Gamer, " + fichier + " : déborde : " + d); }
                    };
                    var A = QgModele5.Moment.Avant;
                    qg(A, false, "sombre-gamer-qg.png", new[] { "JOUER", "Prêt à jouer, Damien ?", "Velox Studio", "Branché", "Pas boostés", "Outils de jeu" });
                    f.GetVisualDescendants().OfType<QgGamer5>().First().OuvrirMenu(); Pomper();
                    Capturer(f, dossier, "sombre-gamer-qg-menu.png", rapport, ref erreurs);
                    foreach (var a in new[] { "Réglages des jeux", "Diagnostic sur 100", "Preuve en FPS", "Boîte noire", "Overlay", "FPS en direct", "Boost auto", "Autopilote", "Sons", "Succès", "Carte de joueur", "Partager sur Discord" })
                        if (!f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == a)) { erreurs++; rapport.AppendLine("ERREUR : QG Gamer : « " + a + " » absent du menu"); }
                    f.GetVisualDescendants().OfType<QgGamer5>().First().FermerMenu();
                    qg(QgModele5.Moment.EnPartie, false, "sombre-gamer-qg-partie.png", new[] { "Partie en cours", "Explosions tenues", "Arrêter le mode jeu", "Call of Duty / Warzone détecté" });
                    qg(QgModele5.Moment.Pret, false, "sombre-gamer-qg-pret.png", new[] { "Mode jeu activé", "Lancer Call of Duty" });
                    qg(A, true, "sombre-gamer-qg-gratuit.png", new[] { "JOUER", "Inclus dans Premium" });
                    double lQg = f.Width, hQg = f.Height; f.Width = 980; f.Height = 640;
                    qg(A, false, "mini-gamer-qg.png", new[] { "JOUER" });
                    qg(QgModele5.Moment.EnPartie, false, "mini-gamer-qg-partie.png", new[] { "Partie en cours" });
                    f.GetVisualDescendants().OfType<QgGamer5>().First().OuvrirMenu(); Pomper();
                    Capturer(f, dossier, "mini-gamer-qg-menu.png", rapport, ref erreurs);
                    f.GetVisualDescendants().OfType<QgGamer5>().First().FermerMenu();
                    foreach (var code in new[] { "en", "es" })
                    {
                        Langue.Choisir(code);
                        qg(A, false, "mini-gamer-qg-" + code + ".png", new string[0]); qg(QgModele5.Moment.Pret, false, "mini-gamer-qg-pret-" + code + ".png", new string[0]);
                    }
                    Langue.Choisir("fr");
                    f.Width = lQg; f.Height = hQg;
                    Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(false);
                    qg(A, false, "clair-gamer-qg.png", new[] { "JOUER" });
                    f.GetVisualDescendants().OfType<QgGamer5>().First().OuvrirMenu(); Pomper();
                    Capturer(f, dossier, "clair-gamer-qg-menu.png", rapport, ref erreurs);
                    f.GetVisualDescendants().OfType<QgGamer5>().First().FermerMenu();
                    Habillage.ChoisirStyle("hud"); Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(true);
                    qg(A, false, "hud-gamer-qg.png", new[] { "JOUER" });
                    Habillage.ChoisirStyle("arrondi"); Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(true);
                    QgGamer5.ExempleMoment = A; QgGamer5.ExempleGratuit = false; f.Pseudo = "";
                }
                AudioJeu5.Exemple = null;
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                Progression5.OuvrirCarte(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-carte.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                Progression5.NiveauSuperieur(f, QgGamer5.Exemple, true);
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-niveau.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Succes5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-gamer-succes.png", rapport, ref erreurs);
                f.ViderCalques();
                Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(false); f.Afficher("Accueil", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "clair-gamer-accueil.png", rapport, ref erreurs);
                Habillage.Gamer = false; QgGamer5.Exemple = null;
                Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(true);
                Etat5.Exemple = new System.Collections.Generic.List<EtatFonction>
                {
                    new EtatFonction { Id = "premium", Nom = "Premium", Groupe = EtatFonctions.Application, Actif = true, Detail = "Actif sur ce PC, pour les versions 4, 5 et 6." },
                    new EtatFonction { Id = "entretien", Nom = "Entretien automatique", Groupe = EtatFonctions.Automatique, Actif = true, Detail = "Nettoyage rapide chaque dimanche, optimisation complète toutes les 4 semaines, surveillance des disques." },
                    new EtatFonction { Id = "verifmaj", Nom = "Recherche des nouvelles versions", Groupe = EtatFonctions.Automatique, Actif = true, Detail = "À l'ouverture, puis toutes les 6 heures si la fenêtre reste ouverte." },
                    new EtatFonction { Id = "gardien", Nom = "Gardien en temps réel", Groupe = EtatFonctions.Automatique, Actif = true, Premium = true, Detail = "Veille en continu : démarrage, disque, antivirus, mémoire, chauffe.", Probleme = Langue.T("Activé, mais il ne tourne pas en ce moment."), Reparation = "gardien-demarrer" },
                    new EtatFonction { Id = "sauvegardeauto", Nom = "Sauvegarde automatique", Groupe = EtatFonctions.Automatique, Actif = true, Premium = true, Detail = Langue.F("Dernière sauvegarde : {0}.", DateTime.Now.AddDays(-1).ToString("dd/MM/yyyy") + " 18:42") },
                    new EtatFonction { Id = "modejeuauto", Nom = "Mode jeu automatique", Groupe = EtatFonctions.Automatique, Actif = true, Premium = true, Detail = "Se lance tout seul avec tes jeux." },
                    new EtatFonction { Id = "majappsauto", Nom = "Mises à jour automatiques des applications", Groupe = EtatFonctions.Automatique, Actif = false, Premium = true, Detail = "Désactivées." },
                    new EtatFonction { Id = "appareils", Nom = "Surveillance du réseau", Groupe = EtatFonctions.Automatique, Actif = true, Premium = true, Detail = "Alerte quand un appareil inconnu se connecte à ta box." },
                    new EtatFonction { Id = "donnees", Nom = "Dossier de Velox", Groupe = EtatFonctions.Application, Actif = true, Detail = @"C:\Users\Camille\Documents\Velox" },
                    new EtatFonction { Id = "reglages", Nom = "Fichier des réglages", Groupe = EtatFonctions.Application, Actif = true, Detail = "Lu sans problème." },
                    new EtatFonction { Id = "erreurs", Nom = "Erreurs récentes", Groupe = EtatFonctions.Application, Actif = true, Detail = "Aucune erreur ces 7 derniers jours." },
                };
                Etat5.Ouvrir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-etat.png", rapport, ref erreurs);
                f.ViderCalques();
                Favoris5.Exemple = new System.Collections.Generic.List<string> { "rapide", "modejeuauto", "gardien", "sauvegardeauto", "secu", "majappsauto" };
                f.Afficher("Accueil", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-Accueil-etat.png", rapport, ref erreurs);
                Etat5.Exemple = null; Favoris5.Exemple = null;
                Favoris5.Choisir(f);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-favoris.png", rapport, ref erreurs);
                f.ViderCalques();
            }
            catch (Exception ex) { Etat5.Exemple = null; Favoris5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : favoris et état : " + ex); }

            // Aide : cartes des problèmes, puis le diagnostic de « je n'entends pas mieux les pas » sur un PC d'exemple où
            // Pas boostés est coupé et « Velox Studio » est le nom du casque (rien n'est lu sur le PC)
            try
            {
                Depannage5.Exemple = new ReleveAide
                {
                    Premium = true, Sorties = { "CABLE Input (VB-Audio Virtual Cable)", "Velox Studio (Arctis Nova Pro Wireless)" }, SortieDefaut = "Velox Studio (Arctis Nova Pro Wireless)",
                    ApoPresent = true, ApoRelie = true, EgaliseurActif = true, Cables = 1, PasActif = false, PasJeuxSeulement = true, Force = 65, Style = 1, Jeu = "cod.exe",
                };
                f.Afficher("Assistance", false);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                Capturer(f, dossier, "sombre-aide.png", rapport, ref erreurs);
                foreach (var pg in f.GetVisualDescendants().OfType<Depannage5>().Take(1)) pg.Essayer("pas");
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(40); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                bool vu = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Langue.T("Pas boostés est coupé"));
                if (!vu) { erreurs++; rapport.AppendLine("ERREUR : Aide : le diagnostic « pas » n'affiche pas « Pas boostés est coupé »"); }
                Capturer(f, dossier, "sombre-aide-diagnostic.png", rapport, ref erreurs);
                Depannage5.Exemple = null;
            }
            catch (Exception ex) { Depannage5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : Aide : " + ex); }

            // Aide, « Tester ma sortie » : Pas boostés allumé, casque branché, haut-parleurs et son de l'écran en plus
            try
            {
                const string cable = "{0.0.0.00000000}.{00000000-0000-0000-0000-00000000000c}", casque = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000a1}",
                    hp = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000b2}", ecran = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000e3}";
                Depannage5.ExempleSortie = new ReleveSortie
                {
                    Sorties =
                    {
                        new SortieTest { Id = cable, Nom = "Velox Studio (VB-Audio Virtual Cable)", Cable = true },
                        new SortieTest { Id = casque, Nom = "System (TC-Helicon GoXLR Mini)" },
                        new SortieTest { Id = hp, Nom = "Haut-parleurs (Realtek(R) Audio)" },
                        new SortieTest { Id = ecran, Nom = "2 - 27G2WG3 (AMD High Definition Audio Device)", Ecran = true },
                    },
                    Defaut = cable, PasActif = true, MoteurLance = true, Destination = casque, DefautAvant = casque,
                };
                f.Afficher("Assistance", false);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                foreach (var pg in f.GetVisualDescendants().OfType<Depannage5>().Take(1)) pg.EssayerTest();
                for (int k = 0; k < 8; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(40); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                bool vu = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Langue.T("Ordre de priorité de tes sorties"));
                if (!vu) { erreurs++; rapport.AppendLine("ERREUR : Aide : « Tester ma sortie » n'affiche pas l'ordre de priorité"); }
                Capturer(f, dossier, "sombre-aide-test-sortie.png", rapport, ref erreurs);
                Depannage5.ExempleSortie = null;
            }
            catch (Exception ex) { Depannage5.ExempleSortie = null; erreurs++; rapport.AppendLine("ERREUR : Aide, test de la sortie : " + ex); }

            // Outils : matériel, aide à distance (plein potentiel : sous Windows seulement, l'analyse lit le matériel)
            try
            {
                // « Mon PC » avec une fiche d'exemple (rien n'est lu)
                PageMonPc5.Exemple = new FicheMonPc
                {
                    Resume = "PC fixe · environ 2 an(s) · 32 Go de mémoire vive", AgeAnnees = 2,
                    Pieces =
                    {
                        new PieceMonPc { Categorie = "Windows", Nom = "Windows 11 Famille", Detail = "build 26200 · installé le 14/03/2024" },
                        new PieceMonPc { Categorie = "Processeur", Nom = "AMD Ryzen 7 7800X3D 8-Core Processor", Detail = "16 cœurs logiques" },
                        new PieceMonPc { Categorie = "Mémoire vive", Nom = "32 Go DDR5 · bridée à 4800 MT/s", Detail = "2 barrette(s)", Etat = 1 },
                        new PieceMonPc { Categorie = "Carte graphique", Nom = "AMD Radeon RX 7900 XTX", Detail = "carte dédiée · pilote 32.0.21025.1024" },
                        new PieceMonPc { Categorie = "Carte mère", Nom = "ASUS TUF GAMING B650-PLUS", Detail = "BIOS 3024 du 12/06/2025" },
                        new PieceMonPc { Categorie = "Disque", Nom = "Samsung SSD 990 PRO 2TB", Detail = "SSD · 1,82 To · usure 3 %" },
                        new PieceMonPc { Categorie = "Disque de Windows", Nom = "C:", Detail = "27,60 Go libres sur 1,82 To", Etat = 2 },
                    },
                    Conseils =
                    {
                        new ConseilMonPc { Priorite = 1, Titre = "Active le profil EXPO", Texte = "Tes barrettes tournent moins vite que prévu. Le guide pas à pas est dans Outils > Matériel > Mémoire vive et BIOS." },
                        new ConseilMonPc { Priorite = 1, Titre = "Libère de la place sur le disque de Windows", Texte = "Moins de 15 % libres ralentit Windows et ses mises à jour. Lance un nettoyage, ou ajoute un second disque pour tes jeux et vidéos." },
                    },
                };
                f.SousPage("Outils", "MonPc"); f.Afficher("Outils", false);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-Outils-MonPc.png", rapport, ref erreurs);
                PageMonPc5.Exemple = null;
                foreach (var onglet in OperatingSystem.IsWindows() ? new[] { "Materiel", "Potentiel", "Aide" } : new[] { "Materiel", "Aide" })
                {
                    f.SousPage("Outils", onglet);
                    f.Afficher("Outils", false);
                    if (onglet == "Potentiel") for (int k = 0; k < 60; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(100); }
                    Capturer(f, dossier, "sombre-Outils-" + onglet + ".png", rapport, ref erreurs);
                }
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : onglets d'Outils : " + ex); }

            // mémoire vive bridée (exemple : rien n'est lu sur le PC) et son guide du BIOS
            try
            {
                var m = new InfosMateriel { CarteMere = "ASUSTeK COMPUTER INC. TUF GAMING B650-PLUS", MarqueCarteMere = "ASUS", Bios = "3024 du 12/03/2026", Processeur = "AMD Ryzen 7 7800X3D 8-Core Processor", Prevue = 6000, Reelle = 4800 };
                foreach (var emplacement in new[] { "DIMM_A2", "DIMM_B2" })
                    m.Barrettes.Add(new Barrette { Capacite = 16L * 1073741824, TypeSmbios = 34, Vitesse = 6000, VitesseConfiguree = 4800, Fabricant = "Kingston", Reference = "KF560C36-16", Emplacement = emplacement });
                Memoire5.Exemple = m;
                f.ChangerTheme(true); f.SousPage("Outils", "Materiel"); f.Afficher("Outils", false);
                Memoire5.Ouvrir(f);
                Capturer(f, dossier, "sombre-memoire.png", rapport, ref erreurs);
                f.ViderCalques();
                Memoire5.Exemple = null;
            }
            catch (Exception ex) { Memoire5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : mémoire vive : " + ex); }

            // Preuve en FPS avec deux mesures d'exemple (rien n'est mesuré)
            try
            {
                var j = DateTime.Now;
                Fps5.Exemple = new System.Collections.Generic.List<MesureFps>
                {
                    new MesureFps { Date = j.ToString("yyyy-MM-dd HH:mm"), Jeu = "Cyberpunk2077", Libelle = "après nettoyage", Secondes = 60, Images = 8142, Moyenne = 135.7, Bas1 = 98.4, Bas01 = 81.2, Saccades = 6 },
                    new MesureFps { Date = j.AddMinutes(-25).ToString("yyyy-MM-dd HH:mm"), Jeu = "Cyberpunk2077", Libelle = "avant", Secondes = 60, Images = 7410, Moyenne = 123.5, Bas1 = 71.9, Bas01 = 52.6, Saccades = 41 },
                };
                f.ChangerTheme(true); f.SousPage("Accelerer", "Jeux"); f.Afficher("Accelerer", false);
                Fps5.Ouvrir(f);
                Capturer(f, dossier, "sombre-fps.png", rapport, ref erreurs);
                f.ViderCalques(); f.SousPage("Accelerer", "Optimisation");
                Fps5.Exemple = null;
            }
            catch (Exception ex) { Fps5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : FPS : " + ex); }

            // outils Premium avec des données d'exemple (rien n'est lu, mesuré ni modifié)
            try
            {
                var j = DateTime.Today;
                var hasard = new Random(7);
                f.ChangerTheme(true); f.Afficher("Premium", false);

                var bat = new InfosBatterie { Presente = true, Nom = "5B10W51867", Fabricant = "Celxpert", Chimie = "LiP", Origine = 57000, Actuelle = 46100, Cycles = 312, Charge = 78, SurSecteur = true, AutonomieActuelle = new TimeSpan(5, 12, 0), AutonomieOrigine = new TimeSpan(7, 40, 0) };
                for (int m = 18; m >= 0; m--) bat.Historique.Add(Tuple.Create(j.AddMonths(-m), 57000L - (18 - m) * 600L - hasard.Next(0, 300), 57000L));
                Batterie5.Exemple = bat;
                Batterie5.Ouvrir(f);
                Capturer(f, dossier, "sombre-batterie.png", rapport, ref erreurs);
                f.ViderCalques(); Batterie5.Exemple = null;

                var ssd = new IndicateurSante { Cle = "ssd", Nom = "Usure du SSD (Samsung 990 PRO 2 To)", Valeur = "18 % de la durée de vie prévue consommée", Etat = "ok", Explication = "Un SSD s'use un peu à chaque écriture ; 100 % correspond à la durée prévue par le fabricant (il fonctionne souvent bien au-delà).", Prevision = "À ce rythme : 100 % dans environ 9 ans.", Unite = "%", Pente = 0.025, PrevisionJusqua = j.AddYears(2), Seuil = 100 };
                for (int m = 12; m >= 0; m--) ssd.Points.Add(Tuple.Create(j.AddMonths(-m), 9.0 + (12 - m) * 0.75));
                var arrets = new IndicateurSante { Cle = "arrets", Nom = "Arrêts brutaux", Valeur = "3 ces 30 derniers jours", Etat = "attention", Explication = "Le PC s'est éteint sans passer par « Arrêter » : coupure de courant, bouton maintenu, ou plantage.", Conseil = "Si ce n'était pas toi, l'analyse des plantages en donne la cause probable.", Bouton = "Analyser les plantages", Cible = "outil:plantages", Barres = true, Unite = "par semaine" };
                for (int s2 = 12; s2 >= 0; s2--) arrets.Points.Add(Tuple.Create(j.AddDays(-7 * s2), s2 < 4 ? (double)(s2 % 2) + 0.0 : 0.0));
                var gpu = new IndicateurSante { Cle = "gpu", Nom = "Température de la carte graphique", Valeur = "74 °C au maximum (moyenne des 7 derniers jours)", Etat = "ok", Explication = "Une carte graphique supporte jusqu'à 90 °C environ en jeu.", Unite = "°C" };
                for (int d = 20; d >= 0; d--) gpu.Points.Add(Tuple.Create(j.AddDays(-d), 66.0 + hasard.Next(0, 9)));
                var disque = new IndicateurSante { Cle = "erreurs", Nom = "Erreurs du disque", Valeur = "Aucune erreur ces 90 derniers jours", Etat = "ok" };
                Sante5.Exemple = new System.Collections.Generic.List<IndicateurSante> { ssd, arrets, gpu, disque };
                Sante5.Ouvrir(f);
                Capturer(f, dossier, "sombre-sante.png", rapport, ref erreurs);
                f.ViderCalques(); Sante5.Exemple = null;

                Vigie5.Exemple = Vigie.Exemple();
                foreach (var sombre in new[] { true, false })
                {
                    f.ChangerTheme(sombre); Vigie5.Ouvrir(f);
                    Capturer(f, dossier, (sombre ? "sombre" : "clair") + "-velox-previent.png", rapport, ref erreurs);
                    f.ViderCalques();
                }
                Vigie5.Exemple = new System.Collections.Generic.List<ComparaisonVigie>();
                f.ChangerTheme(true); Vigie5.Ouvrir(f);
                Capturer(f, dossier, "sombre-velox-previent-debut.png", rapport, ref erreurs);
                f.ViderCalques(); Vigie5.Exemple = null;

                Gardien5.Exemple = new ReglagesGardien { Actif = true, SauvegardeAuto = true };
                Gardien5.Ouvrir(f);
                Capturer(f, dossier, "sombre-gardien.png", rapport, ref erreurs);
                f.ViderCalques(); Gardien5.Exemple = null;

                var enquete = new ResultatEnquete { NbInstantanes = 24, ChronoDemarrages = true };
                enquete.Changements.Add(new Changement { Date = j.AddDays(-9), Type = "Démarrage", Titre = "« Updater de Pilote Gratuit » ajouté au démarrage", Pourquoi = "Ajouté juste avant que le démarrage ralentisse (+14 s)", Cible = "page:Demarrage", Suspicion = 2 });
                enquete.Changements.Add(new Changement { Date = j.AddDays(-9), Type = "Application", Titre = "Installation : Updater de Pilote Gratuit 3.2", Pourquoi = "Logiciel de « mise à jour des pilotes » : souvent inutile et publicitaire", Cible = "page:Applications", Suspicion = 2 });
                enquete.Changements.Add(new Changement { Date = j.AddDays(-6), Type = "Mise à jour Windows", Titre = "Mise à jour cumulative (KB5066835)", Pourquoi = "", Cible = "uri:ms-settings:windowsupdate-history", Suspicion = 0 });
                enquete.Changements.Add(new Changement { Date = j.AddDays(-3), Type = "Pilote", Titre = "Pilote graphique AMD 25.10.1", Pourquoi = "Change les performances en jeu (dans un sens ou dans l'autre)", Cible = "page:Pilotes", Suspicion = 1 });
                var dem = new Metrique { Cle = "demarrage", Nom = "Durée du démarrage", Unite = "s" };
                for (int d = 27; d >= 0; d--) dem.Points.Add(Tuple.Create(j.AddDays(-d), (d > 9 ? 21.0 : 35.0) + hasard.Next(0, 4)));
                enquete.Metriques.Add(dem);
                Enqueteur5.Exemple = enquete;
                Enqueteur5.Ouvrir(f);
                Capturer(f, dossier, "sombre-enqueteur.png", rapport, ref erreurs);
                f.ViderCalques(); Enqueteur5.Exemple = null;

                Benchmark5.Exemple = new System.Collections.Generic.List<ResultatBenchmark>
                {
                    new ResultatBenchmark { Date = j.AddDays(-1).ToString("dd/MM/yyyy") + " 21:04", Note = "avant EXPO", RamMts = 4800, Cpu1 = 268, CpuN = 3120, Memoire = 61.8, DisqueLecture = 6950, DisqueEcriture = 6120, DisqueAleatoire = 92000 },
                    new ResultatBenchmark { Date = j.ToString("dd/MM/yyyy") + " 09:31", Note = "après EXPO", RamMts = 6000, Cpu1 = 274, CpuN = 3262, Memoire = 75.4, DisqueLecture = 6990, DisqueEcriture = 6080, DisqueAleatoire = 93500 },
                };
                Benchmark5.Ouvrir(f);
                Capturer(f, dossier, "sombre-benchmark.png", rapport, ref erreurs);
                f.ViderCalques(); Benchmark5.Exemple = null;

                Assistant5.Essai = true;
                Assistant5.Ouvrir(f);
                for (int k = 0; k < 20; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-assistant.png", rapport, ref erreurs);
                f.ViderCalques(); Assistant5.Essai = false;
            }
            catch (Exception ex) { Batterie5.Exemple = null; Sante5.Exemple = null; Vigie5.Exemple = null; Gardien5.Exemple = null; Enqueteur5.Exemple = null; Benchmark5.Exemple = null; Assistant5.Essai = false; erreurs++; rapport.AppendLine("ERREUR : outils Premium : " + ex); }

            // outils Premium de la 5.2, avec des données d'exemple (rien n'est lu ni modifié)
            try
            {
                Gardien5.Exemple = new ReglagesGardien { Actif = true };
                var maintenant = new DateTime(2026, 10, 30, 21, 40, 0);
                ModeJeu5.Exemple = new System.Collections.Generic.List<SessionJeu>
                {
                    new SessionJeu { Jeu = "Cyberpunk 2077", Debut = maintenant.AddHours(-2.3), Fin = maintenant, Performances = true, OneDrive = true },
                    new SessionJeu { Jeu = "Counter-Strike 2", Debut = maintenant.AddDays(-1).AddHours(-1.1), Fin = maintenant.AddDays(-1), Performances = true, OneDrive = true },
                    new SessionJeu { Jeu = "Fortnite", Debut = maintenant.AddDays(-2).AddMinutes(-48), Fin = maintenant.AddDays(-2), Performances = true },
                };
                ModeJeu5.ExempleJeux = new System.Collections.Generic.List<Jeu>
                {
                    new Jeu { Nom = "Call of Duty", Plateforme = "Steam", Exe = @"C:\Jeux\cod.exe" },
                    new Jeu { Nom = "Forza Horizon 6", Plateforme = "Xbox", Exe = @"C:\Jeux\ForzaHorizon6.exe" },
                    new Jeu { Nom = "Overwatch", Plateforme = "Battle.net", Exe = @"C:\Jeux\Overwatch.exe" },
                };
                ModeJeu5.Ouvrir(f);
                Capturer(f, dossier, "sombre-modejeu.png", rapport, ref erreurs);
                f.ViderCalques(); ModeJeu5.Exemple = null; ModeJeu5.ExempleJeux = null;
                TempsDemarrage5.Exemple = Enumerable.Range(0, 30).Select(i => Tuple.Create(new DateTime(2026, 10, 8).AddDays(i), 36.0 - i * 0.45 + (i % 4 == 1 ? 4 : i % 5 == 3 ? -2 : 0))).ToList();
                TempsDemarrage5.Ouvrir(f);
                Capturer(f, dossier, "sombre-temps-demarrage.png", rapport, ref erreurs);
                f.ViderCalques(); TempsDemarrage5.Exemple = null;
                // ---- 5.10 : ping des serveurs de jeu, mes jeux, minuteur d'extinction
                double[] ms = { 9, 14, 17, 22, 27, 21, 34, 92, 158, 214, 248, 196 };
                PingJeu5.Exemple = Reseau.RegionsJeu.Select((r, i) => new ResultatPing { Cible = Reseau.HoteRegion(r[2]), Nom = r[0], Min = ms[i], Moyenne = ms[i] + 2, Max = ms[i] + 6, Gigue = 1 + i % 4, Perte = 0 }).ToList();
                PingJeu5.Ouvrir(f);
                Capturer(f, dossier, "sombre-ping-jeu.png", rapport, ref erreurs);
                f.ViderCalques(); PingJeu5.Exemple = null;
                MesJeux5.Exemple = new System.Collections.Generic.List<Jeu>
                {
                    new Jeu { Nom = "Call of Duty", Plateforme = "Steam", Dossier = @"D:\Jeux\Call of Duty", Lancer = "steam://rungameid/1938090", Taille = 231.4 * 1073741824.0 },
                    new Jeu { Nom = "Forza Horizon 6", Plateforme = "Xbox", Dossier = @"C:\XboxGames\Forza Horizon 6", Lancer = "x", Taille = 148.2 * 1073741824.0 },
                    new Jeu { Nom = "Euro Truck Simulator 2", Plateforme = "Steam", Dossier = @"D:\Jeux\Euro Truck Simulator 2", Lancer = "x", Taille = 24.7 * 1073741824.0 },
                    new Jeu { Nom = "Overwatch", Plateforme = "Battle.net", Dossier = @"D:\Jeux\Overwatch", Lancer = "x", Taille = 61.3 * 1073741824.0 },
                    new Jeu { Nom = "Call of Duty: Black Ops II", Plateforme = "Steam", Dossier = @"D:\Jeux\Black Ops II", Lancer = "x", Taille = 16.9 * 1073741824.0 },
                };
                MesJeux5.Ouvrir(f);
                Capturer(f, dossier, "sombre-mes-jeux.png", rapport, ref erreurs);
                f.ViderCalques(); MesJeux5.Exemple = null;
                Extinction5.Exemple = true;
                Extinction5.Ouvrir(f);
                Capturer(f, dossier, "sombre-extinction.png", rapport, ref erreurs);
                f.ViderCalques(); Extinction5.Exemple = false;
                // ---- 5.11 : test du Wi-Fi, restes d'un programme désinstallé
                Wifi5.Exemple = new EtatWifi
                {
                    Disponible = true, Connecte = true, Nom = "Livebox-A4F2", Carte = "Intel Wi-Fi 6E AX211", Norme = "Wi-Fi 6 (802.11ax)", Signal = 62, Canal = 6, Bande = 2.4, DebitMbps = 144, VoisinsLus = true, Genants = 5, BandeRapideDisponible = true,
                    Voisins = Enumerable.Range(0, 9).Select(i => new ReseauVoisin { Nom = "Box-" + i, Signal = 40 + i * 3, Canal = i < 5 ? 6 : 11, Bande = 2.4 }).ToList(),
                };
                Wifi5.Ouvrir(f);
                Capturer(f, dossier, "sombre-wifi.png", rapport, ref erreurs);
                f.ViderCalques(); Wifi5.Exemple = null;
                Restes5.OuvrirExemple(f);
                Capturer(f, dossier, "sombre-restes.png", rapport, ref erreurs);
                f.ViderCalques(); Restes5.Exemple = false;
                // ---- 5.12 : Boîte noire du jeu, « Qui ralentit mon PC ? »
                BoiteNoire5.Exemple = BoiteNoire.Exemple();
                BoiteNoire5.Ouvrir(f);
                Capturer(f, dossier, "sombre-boitenoire.png", rapport, ref erreurs);
                f.ViderCalques(); BoiteNoire5.Exemple = null;
                Coupable5.Exemple = new ResultatCoupable
                {
                    Cpu = 71, Ram = 64, Disque = 22, TempCpu = 68, Coeurs = 16,
                    Programmes = new System.Collections.Generic.List<ProgrammeActif>
                    {
                        new ProgrammeActif { Nom = "MsMpEng", Coeur = 520, Disque = 41.0 * 1048576 }, new ProgrammeActif { Nom = "chrome", Coeur = 96, Disque = 0 },
                        new ProgrammeActif { Nom = "Discord", Coeur = 38, Disque = 0 }, new ProgrammeActif { Nom = "steamwebhelper", Coeur = 21, Disque = 3.0 * 1048576 },
                    },
                };
                Coupable5.Ouvrir(f);
                Capturer(f, dossier, "sombre-coupable.png", rapport, ref erreurs);
                f.ViderCalques(); Coupable5.Exemple = null;
                Autopilote5.Exemple = Autopilote.Exemple();
                Autopilote5.Ouvrir(f);
                Capturer(f, dossier, "sombre-autopilote.png", rapport, ref erreurs);
                Autopilote5.Exemple = null;
                f.ViderCalques();
                ReglageAuto5.Exemple = ReglageAuto.Exemple();
                ReglageAuto5.Ouvrir(f);
                Capturer(f, dossier, "sombre-reglageauto.png", rapport, ref erreurs);
                f.ViderCalques(); ReglageAuto5.Exemple = null;
                ReglageAuto5.Ouvrir(f);
                Capturer(f, dossier, "sombre-reglageauto-debut.png", rapport, ref erreurs);
                f.ViderCalques(); Coupable5.Exemple = null;

                MajApps5.Exemple = new System.Collections.Generic.List<AppAMettreAJour>
                {
                    new AppAMettreAJour { Nom = "Google Chrome", Id = "Google.Chrome", Version = "141.0.7390.66", Disponible = "142.0.7444.60" },
                    new AppAMettreAJour { Nom = "Discord", Id = "Discord.Discord", Version = "1.0.9208", Disponible = "1.0.9265" },
                    new AppAMettreAJour { Nom = "VLC media player", Id = "VideoLAN.VLC", Version = "3.0.20", Disponible = "3.0.21" },
                    new AppAMettreAJour { Nom = "7-Zip 24.08 (x64)", Id = "7zip.7zip", Version = "24.08", Disponible = "25.01" },
                    new AppAMettreAJour { Nom = "OBS Studio", Id = "OBSProject.OBSStudio", Version = "31.1.2", Disponible = "32.0.1", Exclue = true },
                };
                MajApps5.Ouvrir(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(30); }
                Capturer(f, dossier, "sombre-majapps.png", rapport, ref erreurs);
                f.ViderCalques(); MajApps5.Exemple = null;

                Func<string, int, int, long, int, PhotoSimilaire> ph = (nom, w, h, o, jours) => new PhotoSimilaire { Chemin = @"C:\Users\Camille\Pictures\Vacances 2026\" + nom, Largeur = w, Hauteur = h, Taille = o, Modif = maintenant.AddDays(-jours) };
                var g1 = new GroupePhotos { Photos = { ph("IMG_2041.jpg", 4032, 3024, 3900000, 90), ph("IMG_2041 (1).jpg", 4032, 3024, 3900000, 60), ph("IMG_2041-whatsapp.jpg", 1600, 1200, 310000, 59) }, Identiques = false };
                var g2 = new GroupePhotos { Photos = { ph("IMG_2052.jpg", 4032, 3024, 4100000, 88), ph("IMG_2053.jpg", 4032, 3024, 4050000, 88), ph("IMG_2054.jpg", 4032, 3024, 4080000, 88) } };
                var g3 = new GroupePhotos { Photos = { ph("plage.png", 1920, 1440, 5200000, 80), ph("plage - copie.png", 1920, 1440, 5200000, 30) }, Identiques = true };
                foreach (var g in new[] { g1, g2, g3 }) PhotosSimilaires.Proposer(g);
                Photos5.Exemple = new System.Collections.Generic.List<GroupePhotos> { g1, g2, g3 };
                Photos5.Ouvrir(f);
                Capturer(f, dossier, "sombre-photos.png", rapport, ref erreurs);
                f.ViderCalques(); Photos5.Exemple = null;

                ReseauPremium5.ExempleAppareils = new System.Collections.Generic.List<AppareilReseau>
                {
                    new AppareilReseau { Ip = "192.168.1.254", Mac = "A4:3E:51:0C:22:10", Nom = "livebox", Box = true, Connu = true, Premier = maintenant.AddDays(-40) },
                    new AppareilReseau { Ip = "192.168.1.20", Mac = "D8:BB:C1:5A:90:E2", Nom = "PC-CAMILLE", CePc = true, Connu = true, Premier = maintenant.AddDays(-40) },
                    new AppareilReseau { Ip = "192.168.1.31", Mac = "F2:6C:3A:91:7B:04", Surnom = "Téléphone de Camille", Connu = true, Premier = maintenant.AddDays(-38) },
                    new AppareilReseau { Ip = "192.168.1.42", Mac = "7C:2E:BD:11:4F:9A", Nom = "Chromecast", Connu = true, Premier = maintenant.AddDays(-20) },
                    new AppareilReseau { Ip = "192.168.1.57", Mac = "3A:91:0F:C4:68:B2", Connu = false, Premier = maintenant.AddMinutes(-12) },
                };
                ReseauPremium5.ExempleApps = new System.Collections.Generic.List<AppConnectee>
                {
                    new AppConnectee { Processus = "chrome", Connexions = 23, Adresses = { "142.250.75.238", "151.101.1.140", "104.18.32.7" } },
                    new AppConnectee { Processus = "Discord", Connexions = 6, Adresses = { "162.159.135.234", "162.159.130.233" } },
                    new AppConnectee { Processus = "steam", Connexions = 4, Adresses = { "23.33.67.12", "155.133.252.38" } },
                    new AppConnectee { Processus = "OneDrive", Connexions = 2, Adresses = { "13.107.42.12" } },
                };
                ReseauPremium5.Ouvrir(f);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(30); }
                Capturer(f, dossier, "sombre-reseau-premium.png", rapport, ref erreurs);
                f.ViderCalques(); ReseauPremium5.ExempleAppareils = null; ReseauPremium5.ExempleApps = null;
                Gardien5.Exemple = null;
            }
            catch (Exception ex) { ModeJeu5.Exemple = null; MajApps5.Exemple = null; Photos5.Exemple = null; ReseauPremium5.ExempleAppareils = null; ReseauPremium5.ExempleApps = null; Gardien5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : outils Premium 5.2 : " + ex); }

            // Audio (Premium) : la rubrique « Studio son », sous Premium dans le menu ; la page verrouillée sans Premium, puis
            // (aperçu) déverrouillée avec un relevé d'exemple : rien n'est lu ni écrit. Favoris, carte des Jeux et Ctrl+K.
            try
            {
                f.ChangerTheme(true); f.SousPage("Accelerer", "Jeux"); f.Afficher("Accelerer", false);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                bool carteVue = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Audio jeu");
                var cles = f.Rubriques.Select(x => x.Cle).ToList();
                bool sousPremium = cles.IndexOf("Audio") == cles.IndexOf("Premium") + 1 && !f.Rubriques.First(x => x.Cle == "Audio").EnBas;
                bool favoriVu = Favoris5.Par("audiojeu") != null && Favoris5.Par("audiojeu").Premium && Favoris5.Par("audiojeu").Rubrique == "Audio";
                AudioJeu5.ExempleReglages = ExempleAudioJeu(out AudioJeu5.Exemple, true); AudioJeu5.ExempleVoicemeeter = ExempleVoicemeeter();
                bool ouvert = f.OuvrirOutil("audiojeu") && f.PageActive == "Audio";
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                bool verrouVu = Licence.Premium || (f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Le Studio son fait partie de Velox Premium") && !f.GetVisualDescendants().OfType<Marche5>().Any());
                Capturer(f, dossier, "sombre-audio-verrou.png", rapport, ref erreurs);
                AudioJeu5.ApercuPremium = true;
                f.Afficher("Audio", false);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                var vus = f.GetVisualDescendants().ToList();
                // mode Expert rangé en onglets : il s'ouvre sur « Pas boostés » ; la table de mixage (onglet Sorties) n'est
                // mise en place qu'une fois affichée
                Action<int> onglet = n =>
                {
                    foreach (var pg in f.GetVisualDescendants().OfType<AudioJeu5>().Take(1)) pg.ChoisirOnglet(n);
                    foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 0);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                };
                Func<string, bool> titreVu = t => f.GetVisualDescendants().OfType<TextBlock>().Any(x => x.IsEffectivelyVisible && x.Text == t);
                bool ongletsVus = AudioJeu5.OngletsExpert.All(o => titreVu(o)) && titreVu("PAS BOOSTÉS (BÊTA)") && !titreVu("BANDES") && !titreVu("SORTIES");
                bool studioVu = vus.OfType<Marche5>().Count(x => x.IsEffectivelyVisible) == 1 && vus.OfType<CourbeEq5>().Count() == 5 && vus.OfType<Molette5>().Count() == 4 && vus.OfType<VuMetre5>().Count() >= 3
                    && vus.OfType<TextBlock>().Any(t => t.Text == "COMPARER") && Avalonia.Automation.AutomationProperties.GetName(vus.OfType<Molette5>().First()) == "Force";
                Capturer(f, dossier, "sombre-audio.png", rapport, ref erreurs);
                // fenêtre réduite (en jeu) : la page est mise de côté (écoute du spectre et direct arrêtés), puis remise telle quelle
                {
                    var avantReduite = f.GetVisualDescendants().OfType<AudioJeu5>().FirstOrDefault();
                    f.WindowState = WindowState.Minimized;
                    for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); System.Threading.Thread.Sleep(40); }
                    bool partie = f.Endormi && !f.GetVisualDescendants().OfType<AudioJeu5>().Any();
                    f.WindowState = WindowState.Normal;
                    for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); System.Threading.Thread.Sleep(40); }
                    bool revenue = !f.Endormi && ReferenceEquals(f.GetVisualDescendants().OfType<AudioJeu5>().FirstOrDefault(), avantReduite);
                    rapport.AppendLine("Fenêtre réduite : page mise de côté " + partie + ", remise telle quelle " + revenue);
                    if (!partie || !revenue) { erreurs++; rapport.AppendLine("ERREUR : page pas mise en veille quand la fenêtre est réduite"); }
                }
                // Velox mis en fond puis ramené : ce qui se fait à l'ouverture ne se refait pas (demande du lancement, mise à jour…)
                {
                    int faites = 0;
                    var g = new FenetrePrincipale(new BilanExemple()) { Pseudo = "" };
                    g.PremiereOuverture(() => faites++);
                    g.Show(); Pomper(); g.Hide(); Pomper(); g.Show(); Pomper(); g.Close();
                    Horloge.Fenetre = f;
                    rapport.AppendLine("Fenêtre cachée puis remontrée : ouverture faite " + faites + " fois");
                    if (faites != 1) { erreurs++; rapport.AppendLine("ERREUR : les actions d'ouverture sont rejouées au retour de la fenêtre"); }
                }
                onglet(3);
                ongletsVus &= titreVu("SORTIES") && titreVu("TABLE DE MIXAGE") && !titreVu("PAS BOOSTÉS (BÊTA)");
                studioVu &= f.GetVisualDescendants().OfType<Fader5>().Count() == 6 + AudioJeu5.ExempleVoicemeeter.Entrees.Count + AudioJeu5.ExempleVoicemeeter.Bus.Count;
                if (!ongletsVus) { erreurs++; rapport.AppendLine("ERREUR : audio : onglets du mode Expert (modules mal rangés)"); }
                onglet(0);
                AudioJeu5.Confirmer(f, Langue.T("Profil appliqué"), "Valorant", true);
                for (int k = 0; k < 30; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); System.Threading.Thread.Sleep(10); }
                Capturer(f, dossier, "sombre-audio-confirmation.png", rapport, ref erreurs);
                AudioJeu5.RetirerConfirmation(f);
                onglet(1);
                foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 330);
                Capturer(f, dossier, "sombre-audio-bas.png", rapport, ref erreurs);
                onglet(3);
                foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 330);
                Capturer(f, dossier, "sombre-audio-sorties.png", rapport, ref erreurs);
                onglet(2);
                foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 330);
                Capturer(f, dossier, "sombre-audio-fin.png", rapport, ref erreurs);
                onglet(0);
                {
                    var page = f.GetVisualDescendants().OfType<AudioJeu5>().FirstOrDefault();
                    var titre = f.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => (t.Text ?? "").StartsWith("Le son spatial au casque"));
                    var pos = page != null && titre != null ? titre.TranslatePoint(new Point(0, 0), page) : null;
                    bool surroundVu = pos.HasValue && f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "GSX") && f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Son 7.1 virtuel actif");
                    if (!surroundVu) { erreurs++; rapport.AppendLine("ERREUR : audio : module Son 7.1 virtuel (HeSuVi) absent de la page"); }
                    if (pos.HasValue) foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, Math.Max(0, pos.Value.Y - 90));
                    Capturer(f, dossier, "sombre-audio-surround.png", rapport, ref erreurs);
                }
                {
                    var page = f.GetVisualDescendants().OfType<AudioJeu5>().FirstOrDefault();
                    var titre = f.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => (t.Text ?? "").StartsWith("Le vrai saut pour entendre les pas"));
                    var pos = page != null && titre != null ? titre.TranslatePoint(new Point(0, 0), page) : null;
                    bool pasVu = pos.HasValue && f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Pas boostés : actif") && f.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").StartsWith("En marche · sons forts tenus jusqu'à −14 dB"));
                    if (!pasVu) { erreurs++; rapport.AppendLine("ERREUR : audio : module « Pas boostés » absent ou incomplet"); }
                    if (pos.HasValue) foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, Math.Max(0, pos.Value.Y - 90));
                    Capturer(f, dossier, "sombre-audio-pas-boostes.png", rapport, ref erreurs);
                }
                onglet(3);
                foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 100000);
                Capturer(f, dossier, "sombre-audio-mixage.png", rapport, ref erreurs);
                {
                    // démarrage rapide (première utilisation) : en haut de la page, étapes cochées d'après le PC
                    AudioJeu5.ExempleReglages.AssistantFait = false; AudioJeu5.ExempleReglages.AutoJeu = false;
                    f.Afficher("Accueil", false); f.Afficher("Audio", false);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    onglet(4);
                    bool demVu = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Terminer la configuration") && f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Equalizer APO installé");
                    if (!demVu) { erreurs++; rapport.AppendLine("ERREUR : audio : démarrage rapide absent"); }
                    Capturer(f, dossier, "sombre-audio-demarrage.png", rapport, ref erreurs);
                    AudioJeu5.ExempleReglages.AssistantFait = true;
                }
                {
                    // mode Simple : l'essentiel seulement (console, bandes, sorties, Voicemeeter, 7.1, fichier et table cachés)
                    AudioJeu5.ExempleReglages.ModeExpert = false;
                    f.Afficher("Accueil", false); f.Afficher("Audio", false);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    var visibles = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    var vusSimple = f.GetVisualDescendants().Where(x => x.IsEffectivelyVisible).ToList();
                    bool simpleOk = visibles.Contains("ACTIF") && visibles.Contains("▶ Réécouter sans / avec") && visibles.Contains("Tout fonctionne") && visibles.Contains("Compétitif")
                        && visibles.Contains("Call of Duty / Warzone détecté") && visibles.Contains("conseillé") && visibles.Contains("Ultra") && visibles.Contains("EN DIRECT") && visibles.Contains("Retard ajouté") && vusSimple.OfType<Marche5>().Count() == 1 && vusSimple.OfType<Onde5>().Count() == 1 && visibles.Contains("Son du jeu en direct")
                        && !visibles.Contains("COMPARER") && !visibles.Contains("Pas boostés : actif") && !visibles.Contains("Inversion gauche / droite") && !visibles.Contains("Voir le fichier écrit") && visibles.Contains("Tous les réglages (Expert) ›")
                        && !visibles.Contains("Affichage :") && !visibles.Any(t => t.StartsWith("D'autres traitements sont actifs", StringComparison.Ordinal));
                    if (!simpleOk) { erreurs++; rapport.AppendLine("ERREUR : audio : mode Simple (modules experts encore visibles, ou essentiels cachés)"); }
                    Capturer(f, dossier, "sombre-audio-simple.png", rapport, ref erreurs);
                    // son 3D : le choix et sa note (HeSuVi allumé dans l'exemple)
                    if (!visibles.Contains("Accentué") || !visibles.Any(t => t.StartsWith("HeSuVi fait déjà du son 3D", StringComparison.Ordinal))) { erreurs++; rapport.AppendLine("ERREUR : audio : son 3D absent du mode Simple"); }
                    foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1))
                    {
                        defil.Offset = new Vector(0, 460); Capturer(f, dossier, "sombre-audio-simple-son3d.png", rapport, ref erreurs);
                        double l = f.Width; f.Width = 1000; for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                        Capturer(f, dossier, "petit-audio-simple-son3d.png", rapport, ref erreurs);
                        f.Width = l; defil.Offset = new Vector(0, 0); for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                    }
                    // carte « Velox Studio » : à nommer, branché, Pas boostés coupé (son normal), débranché
                    {
                        var ex = AudioJeu5.Exemple; string idCable = ex.Cables[0].Sortie;
                        Func<string, string, bool> etatStudioVu = (attendu, fichier) =>
                        {
                            f.Afficher("Accueil", false); f.Afficher("Audio", false); Pomper();
                            var vs = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                            int err = 0;
                            if (fichier != null) Capturer(f, dossier, fichier, rapport, ref err);
                            return err == 0 && vs.Contains(attendu) && vs.Contains("DANS LE MENU DE TON JEU") && vs.Any(t => AudioJeu5.PorteNomStudio(t));
                        };
                        bool aNommer = etatStudioVu("Mettre Velox Studio dans mes jeux", null);
                        var nommee = new SortieWindows { Id = idCable, Guid = AudioWindows.GuidDe(idCable), Nom = "Velox Studio (VB-Audio Virtual Cable)" };
                        ex.Windows.Add(nommee);
                        bool branche = etatStudioVu("Branché sur Pas boostés", "sombre-audio-studio-branche.png");
                        double lAvant = f.Width, hAvant = f.Height; f.Width = 980; f.Height = 640;
                        bool petit = etatStudioVu("Branché sur Pas boostés", "mini-audio-studio.png");
                        f.Width = lAvant; f.Height = hAvant;
                        ex.Moteur.Actif = false; ex.Moteur.Relais = true;
                        bool normal = etatStudioVu("Branché, son normal", "sombre-audio-studio-son-normal.png");
                        ex.Moteur.Relais = false;
                        bool debranche = etatStudioVu("Rebrancher Velox Studio", null);
                        ex.Moteur.Actif = true; ex.Windows.Remove(nommee);
                        f.Afficher("Accueil", false); f.Afficher("Audio", false); Pomper();
                        if (!aNommer || !branche || !petit || !normal || !debranche) { erreurs++; rapport.AppendLine("ERREUR : audio : carte Velox Studio (à nommer " + aNommer + ", branché " + branche + ", petit " + petit + ", son normal " + normal + ", débranché " + debranche + ")"); }
                    }
                    // l'Onde et les réglages animés : la force change, l'animation se joue, et tout finit comme sans animation ;
                    // le coût d'une image du relief est noté
                    try
                    {
                        Habillage.Animations = true;
                        var m5 = AudioJeu5.Exemple.Moteur; string cle5 = AudioJeu5.Exemple.MoteurEtat.JeuCle; int forceAvant, armeAvant, styleAvant; bool mesAvant; m5.Effectifs(cle5, out forceAvant, out armeAvant, out styleAvant, out mesAvant);
                        AudioJeu5.AppliquerReglagePas(m5, cle5, 35, null, 1 - styleAvant);
                        f.GetVisualDescendants().OfType<AudioJeu5>().First().MettreAJour();
                        var fin = System.Diagnostics.Stopwatch.StartNew();
                        bool milieu = false;
                        while (fin.ElapsedMilliseconds < 900) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); milieu |= f.GetVisualDescendants().OfType<Border>().Any(x => x.IsEffectivelyVisible && x.Opacity > 0.3 && x.Opacity < 0.95 && x.Child is StackPanel); System.Threading.Thread.Sleep(5); }
                        var textes = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
                        Func<string, bool> plein = nom => textes.Any(t => t.Text == nom && t.GetVisualAncestors().OfType<Border>().Take(2).Any(x => x.Opacity == 1 && x.Background != null && x.Background != Avalonia.Media.Brushes.Transparent) && t.FontWeight == Avalonia.Media.FontWeight.Bold);
                        bool finie = plein("Léger") && plein(1 - styleAvant == 1 ? "Puissant" : "Net");
                        if (!milieu || !finie) { erreurs++; rapport.AppendLine("ERREUR : audio : réglages animés (animation vue " + milieu + ", état final " + finie + ")"); }
                        var onde = f.GetVisualDescendants().OfType<Onde5>().First(x => x.IsEffectivelyVisible);
                        var son = Enumerable.Range(0, 8192).Select(i => (float)(0.3 * Math.Sin(i * 0.26) + 0.2 * Math.Sin(i * 0.012))).ToArray();
                        onde.Source = () => AnalyseurSpectre.Analyser(son, 48000);
                        var cible = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)onde.Bounds.Width, (int)onde.Bounds.Height));
                        for (int k = 0; k < 30; k++) { onde.Image(k * 33); cible.Render(onde); }
                        var montre = System.Diagnostics.Stopwatch.StartNew();
                        for (int k = 30; k < 150; k++) { onde.Image(k * 33); cible.Render(onde); }
                        rapport.AppendLine("Onde : " + (montre.Elapsed.TotalMilliseconds / 120).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms par image (calcul et dessin par le processeur)");
                        cible.Dispose();
                        AudioJeu5.AppliquerReglagePas(m5, cle5, forceAvant, null, styleAvant);
                    }
                    finally { Habillage.Animations = false; }
                    // dernières parties remplies, « Changer » du casque (le module s'ouvre), puis petite fenêtre et thème clair
                    var hier = DateTime.Now.Date.AddDays(-1);
                    AudioJeu5.Exemple.Parties = new System.Collections.Generic.List<PartieJouee>
                    {
                        new PartieJouee { Debut = hier.AddHours(19).AddMinutes(32), Jeu = "cod", Minutes = 14, Style = 0, Force = 65, Explosions = 10, Retard = 28 },
                        new PartieJouee { Debut = DateTime.Now.Date.AddHours(0).AddMinutes(7), Jeu = "cod", Minutes = 22, Style = 1, Force = 100, Explosions = 23.4, Retard = 30 },
                        new PartieJouee { Debut = DateTime.Now.Date.AddHours(0).AddMinutes(8), Jeu = "valorant", Minutes = 31, Style = 1, Force = 65, Explosions = 18, Retard = 26 },
                    };
                    f.Afficher("Accueil", false); f.Afficher("Audio", false);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    var vp = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    bool partiesVues = vp.Contains("Valorant") && vp.Contains("hier 19:32") && vp.Contains("jusqu'à −23 dB") && vp.Contains("Extrême") && !vp.Contains("Tes parties apparaîtront ici après ta première partie avec Pas boostés (une minute au moins).");
                    bool casqueFerme = !vp.Contains("CALIBRATION DU CASQUE");
                    var changer = f.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == "Changer ›");
                    if (changer != null) changer.RaiseEvent(new Avalonia.Input.PointerReleasedEventArgs(changer, null, changer, new Point(1, 1), 0, new Avalonia.Input.PointerPointProperties(), Avalonia.Input.KeyModifiers.None, Avalonia.Input.MouseButton.Left));
                    for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                    bool casqueOuvert = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "CALIBRATION DU CASQUE");
                    if (!partiesVues || !casqueFerme || !casqueOuvert) { erreurs++; rapport.AppendLine("ERREUR : audio : mode Simple, dernières parties ou « Changer » (parties " + partiesVues + ", casque fermé " + casqueFerme + ", ouvert " + casqueOuvert + ")"); }
                    foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 0);
                    Capturer(f, dossier, "sombre-audio-simple-parties.png", rapport, ref erreurs);
                    // « Réécouter ma mort » : aucune, puis cachée pendant le jeu, puis ouverte (côté, frise, boutons)
                    {
                        Func<System.Collections.Generic.List<string>> textesMort = () => { for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); } return f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList(); };
                        bool aucune = textesMort().Any(t => t.StartsWith("Aucune mort gardée pour l'instant.", StringComparison.Ordinal));
                        AudioJeu5.Exemple.Morts = new System.Collections.Generic.List<MortGardee>
                        {
                            new MortGardee { Base = "m3", Jeu = "cod", Quand = DateTime.Now.Date.AddMinutes(8), Reglage = "Net Ultra (force 130), ton arme 1", Son3D = 3, VoiesGardees = true },
                            new MortGardee { Base = "m2", Jeu = "cod", Quand = DateTime.Now.Date.AddMinutes(2), Reglage = "Net Ultra (force 130), ton arme 1" },
                            new MortGardee { Base = "m1", Jeu = "cod", Quand = hier.AddHours(21).AddMinutes(46), Reglage = "Net Ultra (force 130), ton arme 1" },
                        };
                        var pageMort = f.GetVisualDescendants().OfType<AudioJeu5>().First();
                        pageMort.MettreAJour();
                        var tj = textesMort();
                        bool enJeu = tj.Any(t => t.StartsWith("3 morts gardées. Reviens dans Velox après ta partie", StringComparison.Ordinal)) && !tj.Any(t => t.Contains("ça venait")) && !f.GetVisualDescendants().OfType<FriseMort5>().Any();
                        AudioJeu5.ExempleAnalyseMort = ExempleMort();
                        pageMort.MettreAJour();
                        var ta = textesMort();
                        bool ouverte = ta.Contains("Juste avant, un son venait de derrière toi, à droite.") && ta.Contains("▶ Sans Velox") && ta.Contains("▶ Avec Velox") && f.GetVisualDescendants().OfType<FriseMort5>().Count(x => x.IsEffectivelyVisible) == 1;
                        if (!aucune || !enJeu || !ouverte) { erreurs++; rapport.AppendLine("ERREUR : audio : réécouter ma mort (aucune " + aucune + ", cachée en jeu " + enJeu + ", ouverte " + ouverte + ")"); }
                        Action cadrer = () => { var frise = f.GetVisualDescendants().OfType<FriseMort5>().FirstOrDefault(); if (frise != null) frise.BringIntoView(new Rect(0, -330, 10, 700)); for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs(); };
                        cadrer(); Capturer(f, dossier, "sombre-audio-mort.png", rapport, ref erreurs);
                        f.Width = 1000; f.Height = 760; textesMort(); cadrer();
                        Capturer(f, dossier, "petit-audio-mort.png", rapport, ref erreurs);
                        f.Width = 1240; f.Height = 800;
                        AudioJeu5.Exemple.Morts = new System.Collections.Generic.List<MortGardee>(); AudioJeu5.ExempleAnalyseMort = null;
                        foreach (var defil in f.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 0);
                    }
                    f.Width = 1000; f.Height = 760; f.Afficher("Audio", false);
                    Capturer(f, dossier, "petit-audio-simple.png", rapport, ref erreurs);
                    f.Width = 1240; f.Height = 800;
                    f.ChangerTheme(false); f.Afficher("Audio", false);
                    Capturer(f, dossier, "clair-audio-simple.png", rapport, ref erreurs);
                    f.ChangerTheme(true);
                    AudioJeu5.Exemple.Parties = new System.Collections.Generic.List<PartieJouee>();
                    // débutant : VB-Cable pas encore installé, puis Pas boostés coupé
                    var cablesAvant = AudioJeu5.Exemple.Cables; bool actifAvant = AudioJeu5.Exemple.Moteur.Actif;
                    AudioJeu5.Exemple.Cables = new System.Collections.Generic.List<CableVirtuel>();
                    f.Afficher("Accueil", false); f.Afficher("Audio", false);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    var vc = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    var rond = f.GetVisualDescendants().OfType<Marche5>().FirstOrDefault(x => x.IsEffectivelyVisible);
                    bool sansCable = vc.Contains("À INSTALLER") && vc.Contains("Suivre le guide") && rond != null && !rond.IsEffectivelyEnabled && !rond.Actif
                        && !vc.Contains("conseillé");
                    Capturer(f, dossier, "sombre-audio-simple-sans-cable.png", rapport, ref erreurs);
                    AudioJeu5.Exemple.Cables = cablesAvant; AudioJeu5.Exemple.Moteur.Actif = false;
                    f.Afficher("Accueil", false); f.Afficher("Audio", false);
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    var vo = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    bool coupe = vo.Contains("COUPÉ") && vo.Contains("Pas boostés est coupé : allume-le pour entendre les pas.") && vo.Count(x => x == "—") >= 4;
                    AudioJeu5.Exemple.Moteur.Actif = actifAvant;
                    if (!sansCable || !coupe) { erreurs++; rapport.AppendLine("ERREUR : audio : mode Simple, débutant (sans câble " + sansCable + ", coupé " + coupe + ")"); }
                    AudioJeu5.ExempleReglages.ModeExpert = true;
                }
                try { File.WriteAllBytes(Path.Combine(dossier, "scene-avant-apres.wav"), DemoAudio.Wav()); } catch { }   // (pour écouter la scène du test avant / après)
                f.Width = 1600; f.Height = 1000; f.Afficher("Audio", false);
                Capturer(f, dossier, "grand-audio.png", rapport, ref erreurs);
                f.Width = 1240; f.Height = 800;
                f.ChangerTheme(false); f.Afficher("Audio", false);
                Capturer(f, dossier, "clair-audio.png", rapport, ref erreurs);
                f.ChangerTheme(true); f.Width = 1100; f.Height = 680; f.Afficher("Audio", false);
                Capturer(f, dossier, "petit-audio.png", rapport, ref erreurs);
                f.Width = 1240; f.Height = 800;
                AudioJeu5.ExempleReglages = ExempleAudioJeu(out AudioJeu5.Exemple, false); AudioJeu5.ExempleVoicemeeter = new EtatVoicemeeter();
                f.Afficher("Audio", false);
                Capturer(f, dossier, "sombre-audio-sans-apo.png", rapport, ref erreurs);
                f.OuvrirPalette();
                for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                foreach (var tb in f.GetVisualDescendants().OfType<TextBox>()) tb.Text = "audio";
                for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                var dansPalette = f.GetVisualDescendants().OfType<PaletteCommandes>().SelectMany(x => x.GetVisualDescendants().OfType<TextBlock>()).ToList();
                bool recherche = dansPalette.Any(t => t.Text == "Audio jeu") && dansPalette.Any(t => t.Text == "Studio son");
                foreach (var tb in f.GetVisualDescendants().OfType<TextBox>()) tb.Text = "entends pas les pas";
                for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                bool probleme = f.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Je n'entends pas les pas");
                Capturer(f, dossier, "sombre-palette-audiojeu.png", rapport, ref erreurs);
                f.ViderCalques(); f.SousPage("Accelerer", "Optimisation"); f.Afficher("Accueil", false);
                rapport.AppendLine("Audio (interface) : rubrique sous Premium " + sousPremium + ", carte dans Accélérer > Jeux " + carteVue + ", favori Premium " + favoriVu + ", ouverture par sa clé " + ouvert + ", page verrouillée sans Premium " + verrouVu + ", studio " + studioVu + ", Ctrl+K « audio » " + recherche + ", Ctrl+K « entends pas les pas » " + probleme);
                if (!sousPremium || !carteVue || !favoriVu || !ouvert || !verrouVu || !studioVu || !recherche || !probleme) { erreurs++; rapport.AppendLine("ERREUR : audio (interface)"); }
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : audio (interface) : " + ex); }
            finally { AudioJeu5.Exemple = null; AudioJeu5.ExempleReglages = null; AudioJeu5.ExempleVoicemeeter = null; AudioJeu5.ApercuPremium = false; f.Width = 1240; f.Height = 800; }

            // analyses des plantages et du démarrage avec des résultats d'exemple (rien n'est lancé)
            try
            {
                f.ChangerTheme(true); f.Afficher("Premium", false);
                Plantages5.Exemple = Json.Lire(@"{""Ecrans"": [{""Categorie"": ""pilote"", ""Code"": ""0x00000116"", ""Nom"": ""VIDEO_TDR_FAILURE"", ""Explication"": ""Le pilote de la carte graphique a cessé de répondre et Windows n'a pas pu le relancer."", ""Date"": ""2026-10-02T21:14:00"", ""Dump"": ""amdkmdag.sys""}], ""Arrets"": [{""Type"": ""bouton"", ""Date"": ""2026-10-05T22:40:00""}, {""Type"": ""coupure"", ""Date"": ""2026-09-20T18:02:00""}], ""Materiel"": [{""Nom"": ""Erreur matérielle corrigée (processeur)"", ""Grave"": false, ""Fois"": 3, ""Dernier"": ""2026-10-12T09:00:00"", ""Detail"": ""WHEA-Logger 19, bus PCI Express""}], ""Disques"": [], ""Affichage"": 2, ""DernierAffichage"": ""2026-10-02T21:13:00"", ""Applications"": [{""Nom"": ""Cyberpunk2077.exe"", ""Plantages"": 3, ""Figee"": 1, ""Module"": ""amdxx64.dll"", ""Explication"": ""pilote de la carte graphique"", ""Categorie"": ""graphique"", ""Dernier"": ""2026-10-14T20:11:00""}, {""Nom"": ""Discord.exe"", ""Plantages"": 0, ""Figee"": 2, ""Module"": """", ""Explication"": """", ""Categorie"": """", ""Dernier"": ""2026-10-09T12:00:00""}], ""Semaines"": [[0, 0, 0], [0, 1, 0], [0, 0, 0], [1, 0, 0], [0, 0, 0], [0, 2, 1], [0, 0, 0], [0, 0, 0], [1, 1, 2], [2, 0, 0], [0, 1, 0], [0, 0, 1], [0, 1, 0]], ""Indice"": 6.4, ""Conseils"": [""Mets à jour le pilote de la carte graphique : la plupart des plantages viennent de lui (Mises à jour > Windows et pilotes).""]}") as System.Collections.Generic.Dictionary<string, object>;
                Plantages5.Ouvrir(f);
                Capturer(f, dossier, "sombre-plantages.png", rapport, ref erreurs);
                f.ViderCalques(); Plantages5.Exemple = null;
                Demarrage5.Exemple = Json.Lire(@"{""Admin"": true, ""DemarrageRapide"": false, ""Demarrages"": [{""Date"": ""23/10"", ""Total"": 48200, ""Principal"": 31000, ""Apres"": 17200}, {""Date"": ""22/10"", ""Total"": 51800, ""Principal"": 32500, ""Apres"": 19300}, {""Date"": ""21/10"", ""Total"": 47100, ""Principal"": 30800, ""Apres"": 16300}, {""Date"": ""20/10"", ""Total"": 29900, ""Principal"": 21000, ""Apres"": 8900}, {""Date"": ""19/10"", ""Total"": 28800, ""Principal"": 20500, ""Apres"": 8300}, {""Date"": ""18/10"", ""Total"": 31200, ""Principal"": 21900, ""Apres"": 9300}, {""Date"": ""17/10"", ""Total"": 30100, ""Principal"": 21200, ""Apres"": 8900}, {""Date"": ""16/10"", ""Total"": 28500, ""Principal"": 20100, ""Apres"": 8400}], ""Ralentissements"": [{""Nom"": ""Updater de Pilote Gratuit"", ""Type"": ""Application"", ""Moyenne"": 9400, ""Fois"": 6, ""Dernier"": ""23/10/2026""}, {""Nom"": ""Pilote Realtek Audio"", ""Type"": ""Pilote"", ""Moyenne"": 3100, ""Fois"": 11, ""Dernier"": ""22/10/2026""}, {""Nom"": ""Service Steam Client"", ""Type"": ""Service"", ""Moyenne"": 1200, ""Fois"": 4, ""Dernier"": ""20/10/2026""}]}") as System.Collections.Generic.Dictionary<string, object>;
                Demarrage5.Ouvrir(f);
                Capturer(f, dossier, "sombre-demarrage.png", rapport, ref erreurs);
                f.ViderCalques(); Demarrage5.Exemple = null;
            }
            catch (Exception ex) { Plantages5.Exemple = null; Demarrage5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : analyses : " + ex); }

            // Réseau avec une connexion et des mesures d'exemple (rien n'est mesuré ni modifié)
            try
            {
                Reseau5.Exemple = true;
                f.ChangerTheme(true); f.SousPage("Outils", "Reseau"); f.Afficher("Outils", false);
                Capturer(f, dossier, "sombre-Outils-Reseau.png", rapport, ref erreurs);
                f.SousPage("Outils", "Materiel");
                Reseau5.Exemple = false;
            }
            catch (Exception ex) { Reseau5.Exemple = false; erreurs++; rapport.AppendLine("ERREUR : réseau : " + ex); }

            // Historique avec des données d'exemple (rien n'est lu ni annulé)
            try
            {
                var j = DateTime.Today;
                PageHistorique5.Exemple = Tuple.Create(
                    new System.Collections.Generic.List<Tuple<DateTime, long>> { Tuple.Create(j.AddDays(-27), 1900000000L), Tuple.Create(j.AddDays(-20), 640000000L), Tuple.Create(j.AddDays(-13), 2800000000L), Tuple.Create(j.AddDays(-6), 410000000L), Tuple.Create(j, 1250000000L) },
                    new System.Collections.Generic.List<Tuple<DateTime, int>> { Tuple.Create(j.AddDays(-12), 58), Tuple.Create(j.AddDays(-9), 65), Tuple.Create(j.AddDays(-6), 72), Tuple.Create(j.AddDays(-3), 79), Tuple.Create(j, 86) },
                    new System.Collections.Generic.List<Modif>
                    {
                        new Modif { Date = j.AddDays(-13).ToString("yyyy-MM-dd") + " 10:02", Titre = "Téléchargements de plus de 90 jours rangés dans « _A_verifier » (14 fichiers)" },
                        new Modif { Date = j.AddDays(-6).ToString("yyyy-MM-dd") + " 21:40", Titre = "Programme au démarrage désactivé : Discord", Annule = true },
                        new Modif { Date = j.ToString("yyyy-MM-dd") + " 09:15", Titre = "Mode d'alimentation : Performances élevées (avant : Équilibré)" },
                    });
                f.ChangerTheme(true);
                f.Afficher("Historique", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(50); }
                Capturer(f, dossier, "sombre-Historique.png", rapport, ref erreurs);
                PageHistorique5.Exemple = null;
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : historique : " + ex); }

            // Mises à jour : nouveautés intégrées (sans Internet), et l'onglet des pilotes
            try
            {
                f.SousPage("MisesAJour", "MisesAJour");
                f.Afficher("MisesAJour", false);
                Capturer(f, dossier, "sombre-MisesAJour.png", rapport, ref erreurs);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : mises à jour : " + ex); }

            // Windows et pilotes, avec une carte graphique et des mises à jour d'exemple (rien n'est demandé à Windows Update)
            try
            {
                var j = DateTime.Today;
                Pilotes5.Exemple = Tuple.Create(
                    new System.Collections.Generic.List<CarteGraphique> { new CarteGraphique { Nom = "AMD Radeon RX 7900 XTX", PnpId = "PCI\\VEN_1002&DEV_744C", VersionPilote = "32.0.21001.9024", DatePilote = j.AddMonths(-7), Memoire = 24L * 1073741824 } },
                    new System.Collections.Generic.List<MajWindows>
                    {
                        new MajWindows { Id = "8a7c3f12-4b1e-4d6a-9f0e-2c5b7d9e1a31", Titre = "Mise à jour de la veille de sécurité pour Microsoft Defender Antivirus - KB2267602", Taille = 182000000 },
                        new MajWindows { Id = "1f2e3d4c-5b6a-4978-8a1b-2c3d4e5f6a7b", Titre = "Mise à jour cumulative pour Windows 11 Version 25H2 pour les systèmes x64 (KB5066835)", Taille = 812000000, Redemarrage = true },
                        new MajWindows { Id = "9e8d7c6b-5a4f-4321-9abc-def012345678", Titre = "Advanced Micro Devices, Inc. - Display - 31.0.24033.1003", Pilote = true, Classe = "Display", Fournisseur = "Advanced Micro Devices, Inc.", DatePilote = j.AddMonths(-11), Facultative = true, Taille = 640000000 },
                        new MajWindows { Id = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d", Titre = "Realtek Semiconductor Corp. - Extension - 10.0.26100.21", Pilote = true, Facultative = true, Taille = 1200000 },
                        new MajWindows { Id = "5f4e3d2c-1b0a-4f9e-8d7c-6b5a4f3e2d1c", Titre = "Mise à jour cumulative préliminaire pour Windows 11 Version 25H2 (KB5067036)", Facultative = true, Taille = 790000000 },
                    });
                f.ChangerTheme(true); f.SousPage("MisesAJour", "Pilotes"); f.Afficher("MisesAJour", false);
                Capturer(f, dossier, "sombre-Pilotes.png", rapport, ref erreurs);
                f.SousPage("MisesAJour", "MisesAJour");
                Pilotes5.Exemple = null;
            }
            catch (Exception ex) { Pilotes5.Exemple = null; erreurs++; rapport.AppendLine("ERREUR : pilotes : " + ex); }

            // Premium (licence lue sur ce PC : sous Linux, aucune) et la fenêtre d'achat
            try
            {
                f.ChangerTheme(true);
                f.Afficher("Premium", false);
                Capturer(f, dossier, "sombre-Premium-page.png", rapport, ref erreurs);
                Achat5.Ouvrir(f);
                Capturer(f, dossier, "sombre-achat.png", rapport, ref erreurs);
                f.ViderCalques();
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : premium : " + ex); }

            // Premium de haut en bas : sans abonnement, puis l'espace membre (clé achetée, clé offerte, essai), petite fenêtre
            // et thème clair ; réglages d'exemple, rien n'est lu ni modifié
            try
            {
                Licence.PourCaptures = true;
                PagePremium5.ExempleSon = SonDeMembre();
                PagePremium5.ExempleAutomatismes = new EtatAutomatismes { Gardien = new ReglagesGardien { Actif = true, ModeJeuAuto = true }, Applications = true };
                foreach (var c in new[]
                {
                    Tuple.Create("", true, 1240, 1980, "sombre-premium-gratuit"), Tuple.Create("", true, 980, 2300, "sombre-premium-gratuit-petite"), Tuple.Create("", false, 1240, 1980, "clair-premium-gratuit"),
                    Tuple.Create("boutique", true, 1240, 1180, "sombre-membre"), Tuple.Create("boutique", true, 980, 1560, "sombre-membre-petite"), Tuple.Create("boutique", false, 1240, 1180, "clair-membre"),
                    Tuple.Create("offerte", true, 1240, 1180, "sombre-membre-cle-offerte"), Tuple.Create("essai", true, 1240, 1180, "sombre-membre-essai"),
                })
                {
                    Licence.SimulerPourAutotest(c.Item1);
                    f.Width = c.Item3; f.Height = c.Item4;
                    f.ChangerTheme(c.Item2); f.Afficher("Premium", false);
                    Capturer(f, dossier, c.Item5 + ".png", rapport, ref erreurs);
                    var textes = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    bool membre = c.Item1 != "", prixVu = textes.Any(t => t == Boutique.Prix), reglagesVus = textes.Contains("Tes réglages de son"), placesVues = textes.Any(t => t.StartsWith("Active sur "));
                    if (prixVu == membre || reglagesVus != membre || placesVues != (c.Item1 == "boutique")) { erreurs++; rapport.AppendLine("ERREUR : espace membre (" + c.Item5 + ") : prix " + prixVu + ", réglages " + reglagesVus + ", places " + placesVues); }
                }
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : espace membre : " + ex); }
            finally
            {
                PagePremium5.ExempleSon = null; PagePremium5.ExempleAutomatismes = null;
                Licence.SimulerPourAutotest(""); Licence.PourCaptures = false;
                f.Width = 1240; f.Height = 800; f.ChangerTheme(true);
            }

            // carte de l'espace disque, sur le dossier du programme (rien n'est modifié)
            try
            {
                f.ChangerTheme(true); f.SousPage("Nettoyer", "Disques"); f.Afficher("Nettoyer", false);
                var carte = CarteEspace5.Ouvrir(f);
                for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                string d = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
                carte.AnalyserPourEssai(Directory.Exists(d) ? d : AppContext.BaseDirectory);
                Capturer(f, dossier, "sombre-carte-espace.png", rapport, ref erreurs);
                f.ViderCalques(); f.SousPage("Nettoyer", "Nettoyage");
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : carte de l'espace : " + ex); }

            // réglages de confidentialité (état lu sur ce PC ; rien n'est appliqué)
            try
            {
                f.ChangerTheme(true); f.Afficher("Proteger", false);
                ReglagesWindows5.Confidentialite(f);
                Capturer(f, dossier, "sombre-confidentialite.png", rapport, ref erreurs);
                f.ViderCalques();
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : confidentialité : " + ex); }

            // premier lancement : « Faisons connaissance »
            try
            {
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                Bienvenue5.Ouvrir(f);
                Capturer(f, dossier, "sombre-bienvenue.png", rapport, ref erreurs);
                f.ViderCalques();
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : bienvenue : " + ex); }

            // mode simple (trois gros boutons), sombre et clair
            try
            {
                foreach (var sombre in new[] { true, false })
                {
                    f.ChangerTheme(sombre);
                    f.ModeSimple = true; f.Simulation = false; f.ChangerTheme(sombre);
                    Capturer(f, dossier, (sombre ? "sombre" : "clair") + "-simple.png", rapport, ref erreurs);
                }
                f.ModeSimple = false; f.Simulation = false; f.ChangerTheme(true);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : mode simple : " + ex); f.ModeSimple = false; f.Simulation = false; }

            // pastille « Mode réel » : la question d'abord, « Rester » ne change rien, « Passer » passe en simulation, retour direct
            try
            {
                Action<string> cliquer = texte =>
                {
                    for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    Control c = f.GetVisualDescendants().OfType<TextBlock>().LastOrDefault(t => t.IsEffectivelyVisible && t.Text == texte);
                    if (c == null) c = f.GetVisualDescendants().OfType<BoutonNoyau>().LastOrDefault(b => b.IsEffectivelyVisible && b.Texte == texte);
                    var ou = c == null ? null : c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), f);
                    if (ou == null) throw new InvalidOperationException("« " + texte + " » introuvable");
                    f.MouseDown(ou.Value, Avalonia.Input.MouseButton.Left); f.MouseUp(ou.Value, Avalonia.Input.MouseButton.Left);
                    for (int k = 0; k < 4; k++) Dispatcher.UIThread.RunJobs();
                };
                cliquer("Mode réel"); bool demande = !f.Simulation;
                Capturer(f, dossier, "sombre-question-simulation.png", rapport, ref erreurs);
                cliquer("Rester en mode réel"); bool reste = !f.Simulation;
                cliquer("Mode réel"); cliquer("Passer en simulation"); bool passe = f.Simulation;
                cliquer("Simulation : rien n'est modifié"); bool revient = !f.Simulation;
                if (!demande || !reste || !passe || !revient) { erreurs++; rapport.AppendLine("ERREUR : pastille Mode réel (demande " + demande + ", reste " + reste + ", passe " + passe + ", revient " + revient + ")"); }
                else rapport.AppendLine("Pastille Mode réel : question, refus, accord et retour OK");
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : pastille Mode réel : " + ex); }
            f.Simulation = false; f.ChangerTheme(true);

            // Réglages
            try
            {
                f.ChangerTheme(true);
                f.Afficher("Reglages", false);
                Capturer(f, dossier, "sombre-Reglages.png", rapport, ref erreurs);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : réglages : " + ex); }

            // Couleurs Premium de l'interface (appliquées sans être enregistrées)
            try
            {
                Habillage.ChoisirCouleur("rubis");
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                Capturer(f, dossier, "sombre-couleur-rubis.png", rapport, ref erreurs);
                Habillage.ChoisirCouleur("emeraude");
                f.ChangerTheme(false); f.Afficher("Reglages", false);
                Capturer(f, dossier, "clair-couleur-emeraude.png", rapport, ref erreurs);
                Habillage.ChoisirCouleur("amethyste");
                f.ChangerTheme(true); f.Afficher("Premium", false);
                Capturer(f, dossier, "sombre-couleur-amethyste.png", rapport, ref erreurs);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : couleurs : " + ex); }
            finally { Habillage.ChoisirCouleur("aurore"); f.ChangerTheme(true); }

            // Protéger, et le bouclier anti-arnaque avec deux logiciels d'exemple (rien n'est détecté ni fermé)
            try
            {
                f.ChangerTheme(true);
                f.Afficher("Proteger", false);
                Capturer(f, dossier, "sombre-Proteger.png", rapport, ref erreurs);
                f.SousPage("Proteger", "Sauvegarde");
                f.Afficher("Proteger", false);
                for (int k = 0; k < 10; k++) { Dispatcher.UIThread.RunJobs(); System.Threading.Thread.Sleep(30); }
                Capturer(f, dossier, "sombre-Sauvegarde.png", rapport, ref erreurs);
                f.SousPage("Proteger", "Securite");
                Bouclier5.Exemple = new System.Collections.Generic.List<AccesDistant>
                {
                    new AccesDistant { Nom = "AnyDesk", Connexions = 1 },
                    new AccesDistant { Nom = "Assistance rapide", Microsoft = true },
                };
                Bouclier5.Ouvrir(f);
                Capturer(f, dossier, "sombre-bouclier.png", rapport, ref erreurs);
                f.ViderCalques();
                f.ChangerTheme(false);
                f.Afficher("Proteger", false);
                Bouclier5.Ouvrir(f, true);
                Capturer(f, dossier, "clair-bouclier-urgence.png", rapport, ref erreurs);
                f.ViderCalques();
                Bouclier5.Exemple = null;
                f.ChangerTheme(true);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : bouclier : " + ex); }

            // « Que veux-tu faire ? » avec une recherche tapée
            try
            {
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                f.OuvrirPalette();
                for (int k = 0; k < 3; k++) Dispatcher.UIThread.RunJobs();
                foreach (var tb in f.GetVisualDescendants().OfType<TextBox>()) tb.Text = "demar";
                Capturer(f, dossier, "sombre-palette.png", rapport, ref erreurs);
                f.ViderCalques();
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : palette : " + ex); }

            // action en cours, puis terminée (lignes d'exemple, rien n'est lancé), et question de confirmation
            try
            {
                f.ChangerTheme(true); f.Afficher("Accueil", false);
                var lignes = new[]
                {
                    "=== Velox - SIMULATION (rien n'est supprimé ni déplacé) ===", "",
                    "=== Fichiers temporaires ===", "  Temporaires de Windows : 412 Mo libérables", "  Temporaires de ton compte : 1,2 Go libérables",
                    "=== Caches des navigateurs ===", "  Edge : 318 Mo libérables", "  Chrome : 655 Mo libérables",
                };
                f.Moteur.Montrer("Nettoyage rapide (simulation)", lignes, 3, 7, false, true);
                f.MontrerPanneauAction();
                Capturer(f, dossier, "sombre-action-en-cours.png", rapport, ref erreurs);
                var fin = new System.Collections.Generic.List<string>(lignes)
                {
                    "=== Corbeille ===", "  Corbeille : 96 Mo libérables", "", "=== Résumé ===",
                    "TOTAL : 2,7 Go libérables", "Téléchargements de plus de 90 jours : 14 fichiers seraient rangés dans « _A_verifier »", "Aucun document personnel n'est touché.",
                };
                f.Moteur.Montrer("Nettoyage rapide (simulation)", fin, 7, 7, true, true);
                Capturer(f, dossier, "sombre-action-finie.png", rapport, ref erreurs);
                f.FermerPanneauAction();
                f.DemanderConfirmation(QuestionComplete(), r => { });
                Capturer(f, dossier, "sombre-question.png", rapport, ref erreurs);
                f.ChangerTheme(false);
                f.DemanderConfirmation(QuestionComplete(), r => { });
                Capturer(f, dossier, "clair-question.png", rapport, ref erreurs);
                f.ChangerTheme(true);
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : action / question : " + ex); }

            // petite fenêtre (portable 1366 x 768 avec la barre des tâches)
            try
            {
                f.ChangerTheme(true); f.Width = 1100; f.Height = 680; f.Afficher("Accueil", false);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                var image = f.CaptureRenderedFrame();
                if (image != null) { using (image) image.Save(Path.Combine(dossier, "petit-Accueil.png")); rapport.AppendLine("OK : petit-Accueil.png"); }
                // la plus petite taille permise : les rubriques restent au-dessus des profils, le titre à gauche de la recherche
                f.Width = 980; f.Height = 640; f.Afficher("Audio", false);
                for (int k = 0; k < 6; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                Capturer(f, dossier, "mini-audio.png", rapport, ref erreurs);
                var rubriques = f.GetVisualDescendants().OfType<ElementMenu>().ToList();
                double basMenu = rubriques.Where(x => x.Numero > 0).Max(x => x.TranslatePoint(new Point(0, x.Bounds.Height), f).Value.Y);
                double hautProfils = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == Langue.T("PROFIL")).Select(t => t.TranslatePoint(new Point(0, 0), f).Value.Y).DefaultIfEmpty(double.MaxValue).Min();
                double gaucheRecherche = f.ZoneRecherche.TranslatePoint(new Point(0, 0), f).Value.X;
                double droiteTitre = f.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text == "Studio son : entends chaque pas dans tes jeux.").Select(t => t.TranslatePoint(new Point(t.Bounds.Width, 0), f).Value.X).DefaultIfEmpty(0).Max();
                if (basMenu > hautProfils || hautProfils == double.MaxValue || droiteTitre > gaucheRecherche || droiteTitre == 0) { erreurs++; rapport.AppendLine("ERREUR : petite fenêtre : menu " + basMenu + " / profils " + hautProfils + ", titre " + droiteTitre + " / recherche " + gaucheRecherche); }
            }
            catch (Exception ex) { erreurs++; rapport.AppendLine("ERREUR : petite fenêtre : " + ex); }

            // anglais et espagnol : une nouvelle fenêtre dans chaque langue (les textes sont posés à la construction)
            foreach (var code in new[] { "en", "es" })
            {
                try
                {
                    Langue.Choisir(code);
                    var g = new FenetrePrincipale(source) { Pseudo = "Damien" };
                    g.Show();
                    g.ChangerTheme(true);
                    foreach (var cle in new[] { "Accueil", "Nettoyer", "Proteger", "Premium" })
                    {
                        g.Afficher(cle, false);
                        Capturer(g, dossier, code + "-" + cle + ".png", rapport, ref erreurs);
                    }
                    // l'espace membre et l'essai aussi, dans la fenêtre la plus étroite
                    try
                    {
                        Licence.PourCaptures = true; PagePremium5.ExempleSon = SonDeMembre();
                        PagePremium5.ExempleAutomatismes = new EtatAutomatismes { Gardien = new ReglagesGardien { Actif = true, ModeJeuAuto = true }, Applications = true };
                        double largeur = g.Width, hauteur = g.Height;
                        g.Width = 980; g.Height = 1560;
                        foreach (var type in new[] { "boutique", "essai" })
                        {
                            Licence.SimulerPourAutotest(type); g.Afficher("Premium", false);
                            Capturer(g, dossier, code + (type == "essai" ? "-membre-essai.png" : "-membre.png"), rapport, ref erreurs);
                        }
                        g.Width = largeur; g.Height = hauteur;
                    }
                    finally { PagePremium5.ExempleSon = null; PagePremium5.ExempleAutomatismes = null; Licence.SimulerPourAutotest(""); Licence.PourCaptures = false; }
                    // tous les onglets et rubriques sont affichés une fois (sans capture) pour la liste des phrases non traduites
                    foreach (var o in FenetrePrincipale.Onglets5)
                    {
                        if (o[1] == "Reseau" || o[1] == "Potentiel") continue;
                        g.SousPage(o[0], o[1]); g.Afficher(o[0], false);
                        for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    }
                    foreach (var cle in new[] { "Historique", "Reglages" })
                    {
                        g.Afficher(cle, false);
                        for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    }
                    Capturer(g, dossier, code + "-Reglages.png", rapport, ref erreurs);
                    Reseau5.Exemple = true;
                    g.SousPage("Outils", "Reseau"); g.Afficher("Outils", false);
                    Capturer(g, dossier, code + "-Outils-Reseau.png", rapport, ref erreurs);
                    Reseau5.Exemple = false;
                    g.DemanderConfirmation(QuestionComplete(), r => { });
                    Capturer(g, dossier, code + "-question.png", rapport, ref erreurs);
                    g.ViderCalques();
                    // Audio : verrouillé, puis le studio (aperçu Premium) avec Voicemeeter et un niveau au-dessus de 0 dB
                    try
                    {
                        AudioJeu5.ExempleReglages = ExempleAudioJeu(out AudioJeu5.Exemple, true); AudioJeu5.ExempleVoicemeeter = ExempleVoicemeeter();
                        g.Afficher("Audio", false);
                        for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                        AudioJeu5.ApercuPremium = true;
                        AudioJeu5.ExempleReglages.Niveau = 2; AudioJeu5.ExempleReglages.Balance = 1.5; AudioJeu5.ExempleReglages.Largeur = 30; AudioJeu5.ExempleReglages.Cible = "toutes"; AudioJeu5.ExempleReglages.AutoJeu = true; AudioJeu5.ExempleReglages.Raccourcis = true;
                        g.Afficher("Audio", false);
                        Capturer(g, dossier, code + "-audio.png", rapport, ref erreurs);
                        foreach (var defil in g.GetVisualDescendants().OfType<ScrollViewer>().Where(x => x.Content is AudioJeu5).Take(1)) defil.Offset = new Vector(0, 760);
                        Capturer(g, dossier, code + "-audio-bas.png", rapport, ref erreurs);
                        AudioJeu5.ExempleReglages = ExempleAudioJeu(out AudioJeu5.Exemple, false); AudioJeu5.ExempleVoicemeeter = new EtatVoicemeeter { Installe = true };
                        g.Afficher("Audio", false);
                        for (int k = 0; k < 4; k++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                    }
                    finally { AudioJeu5.Exemple = null; AudioJeu5.ExempleReglages = null; AudioJeu5.ExempleVoicemeeter = null; AudioJeu5.ApercuPremium = false; }
                    g.Close();
                }
                catch (Exception ex) { Reseau5.Exemple = false; erreurs++; rapport.AppendLine("ERREUR : captures en " + code + " : " + ex); }
            }
            Langue.EcrireManquantes();
            Langue.Choisir("fr");
            rapport.AppendLine("Fin : " + erreurs + " erreur(s).");
            // planète vivante : scènes d'exemple dessinées sans écran
            erreurs += Planete.CapturesPlanete.Faire(dossier, rapport);
            rapport.AppendLine("polices protégées : " + PolicesSures.Protegees + ", relectures sûres : " + PolicesSures.Relectures);
            if (PolicesSures.Protegees == 0 || PolicesSures.Relectures == 0) { erreurs++; rapport.AppendLine("ERREUR : lecture sûre des polices inactive"); }
            File.WriteAllText(Path.Combine(dossier, "rapport.txt"), rapport.ToString());
            Console.WriteLine(rapport.ToString());
            return erreurs == 0 ? 0 : 1;
        }
    }

    /// <summary>Bilan calculé une seule fois puis servi tel quel (captures avec les vraies données).</summary>
    public sealed class SourceFigee : ISourceBilan
    {
        public readonly Bilan Bilan;
        public SourceFigee(ISourceBilan source) { Bilan = source.Calculer(); }
        public bool Immediat { get { return true; } }
        public Bilan Calculer() { return Bilan; }
        public Mesures Mesurer(bool avecTemperature) { return null; }
    }
}
