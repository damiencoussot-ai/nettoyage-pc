// Velox - « Aide » : dépannage sans intelligence artificielle. La personne choisit ce qui ne va pas (ou l'écrit avec ses
// mots), Velox relève l'état réel du PC (Studio son, Pas boostés, Equalizer APO, VB-Cable, fonctions de Velox, Premium)
// et dit ce qui cloche, avec le bouton qui le répare. Si tout est en ordre et que le problème reste, il propose un ticket
// sur le serveur Discord, rapport anonyme compris. Rien n'est inventé : chaque constat vient d'une vérification, et ce que
// Velox ne peut pas voir (les réglages dans le jeu) est donné comme « à vérifier toi-même ».
// Sans interface : le relevé (lent, Windows) est séparé des règles (rapides, testées sous Linux dans tests/Velox.Tests).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NettoyagePC
{
    /// <summary>Ce que Velox a relevé sur le PC pour le dépannage (lecture seule, aucune donnée personnelle).</summary>
    internal sealed class ReleveAide
    {
        public bool Windows = true, Premium, EnEssai;
        public int JoursEssai;
        public DateTime? FinPremium;
        /// <summary>Sorties de son actives de Windows (noms), sortie par défaut et si c'est le câble VB-Cable.</summary>
        public List<string> Sorties = new List<string>();
        public string SortieDefaut = "";
        public bool DefautEstCable;
        // Equalizer APO et égaliseur de Velox
        public bool Voicemeeter, ApoPresent, ApoRelie, EgaliseurActif;
        /// <summary>Résultat d'AudioJeu.Resoudre : 0 bon, 1 la sortie par défaut n'a pas APO, 2 la sortie choisie ne l'a plus,
        /// 3 installé sur aucune sortie, 4 Voicemeeter (bon).</summary>
        public int EtatApo;
        public List<string> ApoAutres = new List<string>();
        // Pas boostés
        public int Cables;
        public bool PasActif, PasJeuxSeulement, MoteurLance, MoteurMarche, MoteurTraite, AttenteCasque;
        public int Force = 65, Style = 1, Canaux, LatenceMs;
        public string MoteurErreur = "";
        /// <summary>Nom « Velox Studio » : porté par le câble, porté par une autre sortie, ou par aucune.</summary>
        public bool StudioSurCable, StudioAilleurs;
        public string NomStudioAilleurs = "";
        // jeux
        public string Jeu = "";
        public List<string> JeuxNonReconnus = new List<string>();
        // Velox lui-même
        public int ErreursJournal;
        /// <summary>Fonctions de Velox en panne : nom et problème (relevé de l'état des fonctions).</summary>
        public List<string[]> Fonctions = new List<string[]>();
    }

    /// <summary>Un constat du dépannage : ce qui va, ce qui cloche, et l'action proposée (clé lue par l'interface).</summary>
    internal sealed class ConstatAide
    {
        public const int Bon = 0, Conseil = 1, Probleme = 2;
        public int Niveau;
        public string Titre = "", Detail = "";
        /// <summary>Clé de l'action ("" : aucune) et texte de son bouton.</summary>
        public string Action = "", Bouton = "";
    }

    /// <summary>Ce qui ne va pas, tel que la personne le choisit.</summary>
    internal sealed class SymptomeAide
    {
        public string Id = "", Titre = "", Detail = "";
        public string[] Mots = new string[0];
        /// <summary>Le Studio son est nécessaire (Premium) pour ce symptôme.</summary>
        public bool Studio;
    }

    /// <summary>Question fréquente : réponse fixe, tirée des textes de Velox (rien d'autre).</summary>
    internal sealed class QuestionAide
    {
        public string Question = "", Reponse = "", Action = "", Bouton = "";
        public string[] Mots = new string[0];
    }

    internal static class Depannage
    {
        // ---------------------------------------------------------------- actions comprises par l'interface
        public const string ActionStudio = "studio", ActionPasAllumer = "pas-allumer", ActionApoInstaller = "apo-installer", ActionApoBrancher = "apo-brancher",
            ActionCableInstaller = "cable-installer", ActionNommer = "nommer", ActionSonWindows = "son-windows", ActionPremium = "premium",
            ActionEtat = "etat", ActionTicket = "ticket", ActionHistorique = "historique", ActionTestSortie = "test-sortie";

        public static readonly List<SymptomeAide> Symptomes = new List<SymptomeAide>
        {
            new SymptomeAide { Id = "pas", Studio = true, Titre = "Je n'entends pas mieux les pas", Detail = "Pas boostés, VB-Cable, jeu reconnu",
                Mots = new[] { "pas", "entend", "footstep", "ennemi", "boost", "fort", "derriere", "devant", "direction", "steps" } },
            new SymptomeAide { Id = "muet", Titre = "Je n'ai plus de son", Detail = "Sortie de Windows, câble, casque",
                Mots = new[] { "son", "muet", "silence", "rien", "plus", "coupe", "casque", "volume", "sound", "audio" } },
            new SymptomeAide { Id = "tic", Studio = true, Titre = "Le son grésille, fait des « tic tic » ou se coupe", Detail = "Style, force, autres traitements",
                Mots = new[] { "gresil", "tic", "crepit", "hache", "saccad", "clic", "craque", "gresill", "decal", "retard", "coupure", "bruit", "souffle" } },
            new SymptomeAide { Id = "eq", Studio = true, Titre = "L'égaliseur ne change rien", Detail = "Equalizer APO, sortie, config.txt",
                Mots = new[] { "egalis", "eq", "apo", "equalizer", "basse", "aigu", "profil", "calibr", "difference", "effet" } },
            new SymptomeAide { Id = "jeu", Studio = true, Titre = "Mon jeu ou Discord ne voit pas « Velox Studio »", Detail = "Nom de la sortie, réglages du jeu",
                Mots = new[] { "studio", "peripher", "sortie", "discord", "voix", "micro", "liste", "apparait", "trouve", "vocal" } },
            new SymptomeAide { Id = "velox", Titre = "Une fonction de Velox ne marche pas", Detail = "Gardien, entretien, erreurs récentes",
                Mots = new[] { "bug", "plant", "ferme", "marche", "erreur", "gardien", "nettoy", "lent", "crash", "fonction", "bloque" } },
            new SymptomeAide { Id = "premium", Titre = "Premium ou ma clé", Detail = "Abonnement, clé, essai",
                Mots = new[] { "cle", "premium", "licence", "abonn", "paiement", "achat", "activ", "essai", "payer", "key" } },
        };

        public static SymptomeAide Symptome(string id) { return Symptomes.FirstOrDefault(s => s.Id == id); }

        public static readonly List<QuestionAide> Questions = new List<QuestionAide>
        {
            new QuestionAide { Question = "Quels réglages mettre dans le jeu ?", Mots = new[] { "reglage", "jeu", "menu", "option", "casque", "spatial", "sortie" },
                Reponse = "Menu Audio du jeu : sortie (périphérique de son) sur « Velox Studio » ou « Par défaut ». Chat vocal sur ton casque directement, pour garder des voix naturelles. Si le jeu a une option de son spatial pour casque : allume-la si Velox Studio est en stéréo, coupe-la si tu l'as mis en 7.1." },
            new QuestionAide { Question = "Faut-il redémarrer après l'installation ?", Mots = new[] { "redemarr", "install", "vb", "cable", "apo", "reboot" },
                Reponse = "Oui : après VB-Cable comme après Equalizer APO (une fois ta sortie cochée dans sa fenêtre), redémarre le PC. Avant le redémarrage, ils n'agissent pas encore." },
            new QuestionAide { Question = "Quelle force choisir pour Pas boostés ?", Mots = new[] { "force", "leger", "extreme", "ultra", "reglage", "arme", "style", "net", "puissant" },
                Reponse = "Réglage conseillé (celui de base) : style Net, force Ultra, ton arme Réduite. Le style Net remonte surtout les sons sur les côtés ; Puissant remonte aussi ceux devant et derrière toi, mais remonte plus de petits bruits (« tic tic »)." },
            new QuestionAide { Question = "Comment comparer avec et sans Velox ?", Mots = new[] { "compar", "reecout", "avant", "apres", "test", "difference", "marche" },
                Reponse = "Lance une partie, puis « Réécouter sans / avec Velox » juste après un combat. Fais aussi le test de direction (module « Tests d'écoute »).", Action = ActionStudio, Bouton = "Ouvrir le Studio son" },
            new QuestionAide { Question = "Ma voix sur Discord est bizarre, ou mes amis sonnent mal", Mots = new[] { "discord", "voix", "ami", "micro", "vocal", "chat", "team" },
                Reponse = "Mets la sortie de Discord (et le chat vocal du jeu) sur ton casque directement, pas sur « Velox Studio » : les voix restent naturelles, Pas boostés ne traite que le son du jeu." },
            new QuestionAide { Question = "Comment annuler un changement de Velox ?", Mots = new[] { "annul", "revenir", "remettre", "historique", "avant", "defaire" },
                Reponse = "Rubrique Historique : tout ce que Velox a fait y est noté, et la plupart des changements s'annulent d'un clic (changement de sortie de son compris).", Action = ActionHistorique, Bouton = "Ouvrir l'Historique" },
            new QuestionAide { Question = "Comment prendre Premium ?", Mots = new[] { "premium", "abonn", "achat", "acheter", "prix", "cle", "payer" },
                Reponse = "L'abonnement se prend sur le serveur Discord officiel de Velox (commande /premium) : ta clé arrive en message privé. Colle-la ensuite dans l'onglet Premium de Velox.", Action = ActionPremium, Bouton = "Ouvrir Premium" },
            new QuestionAide { Question = "Velox envoie-t-il mes données ?", Mots = new[] { "donnee", "envoi", "prive", "confidential", "espion", "internet", "rgpd" },
                Reponse = "Non. Cette aide vérifie ton PC sans rien envoyer. Le rapport pour Discord est anonyme (ton nom, celui du PC, tes e-mails et tes dossiers sont masqués) et tu le vois en entier avant de le coller. L'assistant IA Premium tourne sur ton PC (Ollama)." },
        };

        // ---------------------------------------------------------------- recherche dans ce que la personne écrit

        /// <summary>Minuscules, sans accents ni ponctuation.</summary>
        public static string Normaliser(string t)
        {
            var d = (t ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (char c in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
            }
            return sb.ToString();
        }

        private static int Score(string texte, string[] mots)
        {
            var t = Normaliser(texte).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int s = 0;
            foreach (var m in mots)
                if (t.Any(x => m.Length <= 3 ? x == m : x.StartsWith(m, StringComparison.Ordinal))) s++;
            return s;
        }

        /// <summary>Symptômes qui correspondent à ce que la personne a écrit, du plus probable au moins probable (2 au plus).</summary>
        public static List<SymptomeAide> Trouver(string texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return new List<SymptomeAide>();
            return Symptomes.Select(s => Tuple.Create(s, Score(texte, s.Mots))).Where(x => x.Item2 > 0).OrderByDescending(x => x.Item2)
                .Take(2).Select(x => x.Item1).ToList();
        }

        /// <summary>Questions fréquentes qui correspondent (3 au plus).</summary>
        public static List<QuestionAide> TrouverQuestions(string texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return new List<QuestionAide>();
            return Questions.Select(q => Tuple.Create(q, Score(texte, q.Mots) + Score(texte, Normaliser(q.Question).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(m => m.Length >= 5).ToArray())))
                .Where(x => x.Item2 >= 2).OrderByDescending(x => x.Item2).Take(3).Select(x => x.Item1).ToList();
        }

        // ---------------------------------------------------------------- les règles

        private static ConstatAide C(int niveau, string titre, string detail, string action = "", string bouton = "")
        {
            return new ConstatAide { Niveau = niveau, Titre = Langue.T(titre), Detail = Langue.T(detail), Action = action ?? "", Bouton = Langue.T(bouton ?? "") };
        }

        /// <summary>Constats pour ce symptôme, les problèmes d'abord. Textes en français : l'interface les traduit.</summary>
        public static List<ConstatAide> Diagnostiquer(string symptome, ReleveAide r)
        {
            var l = new List<ConstatAide>();
            var s = Symptome(symptome);
            if (s == null) return l;
            if (!r.Windows) { l.Add(C(ConstatAide.Conseil, "Vérifications réservées à Windows", "Velox ne peut relever le son et ses fonctions que sous Windows.")); return l; }
            if (s.Studio && !r.Premium)
            {
                l.Add(C(ConstatAide.Probleme, "Le Studio son fait partie de Premium", "Pas boostés, l'égaliseur et le nom « Velox Studio » se règlent dans le Studio son, réservé à Premium (essai gratuit compris).", ActionPremium, "Voir Premium"));
                return l;
            }
            switch (symptome)
            {
                case "pas": Pas(r, l); break;
                case "muet": Muet(r, l); break;
                case "tic": Tic(r, l); break;
                case "eq": Egaliseur(r, l); break;
                case "jeu": NomJeu(r, l); break;
                case "velox": Velox(r, l); break;
                case "premium": Premium(r, l); break;
            }
            return l.OrderByDescending(c => c.Niveau).ToList();
        }

        /// <summary>Vrai si un constat est un problème (sinon : tout ce que Velox peut voir est en ordre).</summary>
        public static bool AUnProbleme(List<ConstatAide> l) { return l.Any(c => c.Niveau == ConstatAide.Probleme); }

        private static void Pas(ReleveAide r, List<ConstatAide> l)
        {
            if (r.Cables == 0)
            {
                l.Add(C(ConstatAide.Probleme, "VB-Cable n'est pas installé", "Il fait passer le son du jeu par Velox : sans lui, Pas boostés ne peut rien traiter. Velox l'installe depuis le site de VB-Audio ; redémarre le PC ensuite.", ActionCableInstaller, "Installer VB-Cable"));
                return;
            }
            if (!r.PasActif)
            {
                l.Add(C(ConstatAide.Probleme, "Pas boostés est coupé", "Allume-le : Velox met le câble en sortie par défaut et joue le son traité sur ton casque.", ActionPasAllumer, "Allumer Pas boostés"));
                return;
            }
            bool panne = Moteur(r, l);
            if (!panne && !r.DefautEstCable)
                l.Add(C(ConstatAide.Probleme, "Le son de Windows ne passe plus par Velox", Langue.F("La sortie par défaut est « {0} » au lieu du câble : le jeu contourne Pas boostés. Dans le Studio son, coupe puis rallume Pas boostés pour remettre le câble.", Nom(r.SortieDefaut)), ActionStudio, "Ouvrir le Studio son"));
            if (r.StudioAilleurs)
                l.Add(C(ConstatAide.Probleme, "« Velox Studio » est le nom d'une autre sortie", Langue.F("C'est « {0} » qui porte ce nom, pas le câble : un jeu réglé sur « Velox Studio » contourne Pas boostés. Le bouton donne ce nom au câble et rend à l'autre son nom d'origine.", r.NomStudioAilleurs), ActionNommer, "Nommer « Velox Studio »"));
            if (!panne && r.MoteurMarche && !r.MoteurTraite && r.PasJeuxSeulement)
            {
                if (r.JeuxNonReconnus.Count > 0)
                    l.Add(C(ConstatAide.Probleme, Langue.F("Ton jeu n'est pas reconnu : {0}", string.Join(", ", r.JeuxNonReconnus.Take(3))), "Pas boostés ne traite le son qu'en jeu, et Velox ne reconnaît pas ce programme. Demande son ajout sur Discord (le rapport donne ce nom) ; en attendant, coupe « Seulement en jeu » dans le Studio son.", ActionTicket, "Demander de l'aide"));
                else if (r.Jeu == "")
                    l.Add(C(ConstatAide.Conseil, "Aucun jeu en cours", "Hors jeu, le son passe tel quel : c'est normal. Lance ta partie, puis refais la vérification."));
            }
            if (!AUnProbleme(l))
            {
                l.Add(C(ConstatAide.Bon, "Pas boostés tourne et traite le son", r.MoteurTraite ? Langue.F("Le son du jeu passe par Velox ({0} canaux, retard {1} ms).", r.Canaux, r.LatenceMs) : "Le moteur est prêt."));
                l.Add(C(ConstatAide.Conseil, "À vérifier toi-même dans le jeu", "Menu Audio : sortie sur « Velox Studio » ou « Par défaut ». Si tu as allumé Pas boostés jeu ouvert, relance le jeu : il ne voit la nouvelle sortie qu'au démarrage."));
                if (r.Force < 65) l.Add(C(ConstatAide.Conseil, "Force basse", "Réglage conseillé : style Net, force Ultra, ton arme Réduite.", ActionStudio, "Ouvrir le Studio son"));
            }
        }

        /// <summary>Le moteur de Pas boostés : arrêté, en erreur, ou en attente du casque. Vrai s'il y a une panne.</summary>
        private static bool Moteur(ReleveAide r, List<ConstatAide> l)
        {
            if (r.AttenteCasque)
            {
                l.Add(C(ConstatAide.Probleme, "Velox attend ton casque", "Il est débranché, éteint ou en veille : Pas boostés repart tout seul dès qu'il revient (même sur un autre port USB). Vérifie le câble ou rallume le casque."));
                return true;
            }
            if (r.MoteurErreur != "")
            {
                l.Add(C(ConstatAide.Probleme, "Le moteur de Pas boostés signale une erreur", Langue.F("{0} Ouvre le Studio son pour le relancer ; si l'erreur revient, demande de l'aide sur Discord.", r.MoteurErreur), ActionStudio, "Ouvrir le Studio son"));
                return true;
            }
            if (!r.MoteurLance)
            {
                l.Add(C(ConstatAide.Probleme, "Pas boostés est allumé, mais son moteur ne tourne pas", "Ouvre le Studio son : Velox le relance. S'il s'arrête encore, demande de l'aide sur Discord.", ActionStudio, "Ouvrir le Studio son"));
                return true;
            }
            return false;
        }

        private static void Muet(ReleveAide r, List<ConstatAide> l)
        {
            if (r.Sorties.Count == 0)
            {
                l.Add(C(ConstatAide.Probleme, "Windows ne voit aucune sortie de son", "Casque ou haut-parleurs débranchés ou éteints ? Rebranche-les (essaie un autre port USB), puis vérifie la liste de Windows.", ActionSonWindows, "Ouvrir les réglages Son de Windows"));
                return;
            }
            if (r.DefautEstCable && !r.PasActif)
                l.Add(C(ConstatAide.Probleme, "Le son part dans VB-Cable, mais Pas boostés est coupé", "La sortie par défaut de Windows est le câble : sans Pas boostés, personne ne joue ce son sur ton casque. Rallume Pas boostés, ou choisis ton casque comme sortie par défaut dans Windows.", r.Premium ? ActionPasAllumer : ActionSonWindows, r.Premium ? "Allumer Pas boostés" : "Ouvrir les réglages Son de Windows"));
            else if (r.PasActif) Moteur(r, l);
            if (!AUnProbleme(l))
            {
                l.Add(C(ConstatAide.Bon, "La sortie de Windows est en place", Langue.F(r.PasActif ? "Sortie par défaut : « {0} » (le câble : Velox joue le son sur ton casque)." : "Sortie par défaut : « {0} ».", Nom(r.SortieDefaut))));
                l.Add(C(ConstatAide.Conseil, "À vérifier toi-même", "Le volume de Windows et le mélangeur de volume (clic droit sur le haut-parleur de la barre des tâches), le bouton muet du casque, et la sortie choisie dans le jeu.", ActionSonWindows, "Ouvrir les réglages Son de Windows"));
            }
            l.Add(C(ConstatAide.Conseil, "Teste ta sortie", "Le test montre où part le son, si ton casque est détecté, ce qui se passe quand tu le débranches, et joue un bip à gauche puis à droite.", ActionTestSortie, "Tester ma sortie"));
        }

        private static void Tic(ReleveAide r, List<ConstatAide> l)
        {
            if (r.PasActif) Moteur(r, l);
            if (r.PasActif && r.Style == 1 && r.Force >= 65)
                l.Add(C(ConstatAide.Conseil, "Style Puissant avec une force Fort ou plus", "Ce réglage remonte aussi de petits bruits brefs et aigus, entendus comme des « tic tic ». Essaie le style Net, ou baisse la force d'un cran.", ActionStudio, "Ouvrir le Studio son"));
            if (r.ApoAutres.Count > 0)
                l.Add(C(ConstatAide.Conseil, Langue.F("D'autres traitements tournent dans Equalizer APO : {0}", string.Join(", ", r.ApoAutres)), "Leurs effets s'ajoutent à ceux de Velox et peuvent saturer le son. Coupe ceux dont tu ne te sers plus."));
            if (!AUnProbleme(l))
                l.Add(C(ConstatAide.Conseil, "Enregistre le problème pour ta demande d'aide", "Studio son, Pas boostés : « Enregistrement long avec marqueurs (5 min) » garde le son sans et avec Velox. Joue normalement, appuie sur F9 à chaque « tic ». Les fichiers arrivent sur le Bureau : joins-les à ton message sur Discord.", ActionStudio, "Ouvrir le Studio son"));
        }

        private static void Egaliseur(ReleveAide r, List<ConstatAide> l)
        {
            if (r.Voicemeeter) { l.Add(C(ConstatAide.Bon, "L'égaliseur passe par Voicemeeter", "Equalizer APO n'est pas utilisé dans ce mode : vérifie que Voicemeeter est lancé.")); return; }
            if (!r.ApoPresent)
            {
                l.Add(C(ConstatAide.Probleme, "Equalizer APO n'est pas installé", "C'est lui qui applique l'égaliseur de Velox. Velox le télécharge depuis son site officiel ; Windows demande l'autorisation.", ActionApoInstaller, "Installer Equalizer APO"));
                return;
            }
            if (r.EtatApo == 3) l.Add(C(ConstatAide.Probleme, "Equalizer APO n'est branché sur aucune sortie", "Dans sa fenêtre, coche ton casque (pas « Velox Studio » ni « CABLE Input »), clique OK, puis redémarre le PC.", ActionApoBrancher, "Ouvrir la fenêtre d'Equalizer APO"));
            else if (r.EtatApo == 2) l.Add(C(ConstatAide.Probleme, "La sortie choisie n'a plus Equalizer APO", "Choisis-en une autre dans le Studio son, ou coche-la de nouveau dans la fenêtre d'Equalizer APO, puis redémarre le PC.", ActionApoBrancher, "Ouvrir la fenêtre d'Equalizer APO"));
            else if (r.EtatApo == 1) l.Add(C(ConstatAide.Probleme, "Ta sortie n'a pas Equalizer APO", "Coche ton casque dans la fenêtre d'Equalizer APO, clique OK, puis redémarre le PC.", ActionApoBrancher, "Ouvrir la fenêtre d'Equalizer APO"));
            if (!r.EgaliseurActif) l.Add(C(ConstatAide.Probleme, "L'égaliseur est coupé", "Allume-le dans le Studio son.", ActionStudio, "Ouvrir le Studio son"));
            else if (!r.ApoRelie) l.Add(C(ConstatAide.Probleme, "Equalizer APO ne lit pas l'égaliseur de Velox", "Son config.txt n'inclut pas le fichier de Velox. Dans le Studio son, coupe puis réactive l'égaliseur pour remettre la ligne.", ActionStudio, "Ouvrir le Studio son"));
            if (r.ApoAutres.Count > 0)
                l.Add(C(ConstatAide.Conseil, Langue.F("D'autres traitements tournent dans Equalizer APO : {0}", string.Join(", ", r.ApoAutres)), "Leurs effets s'ajoutent à ceux de Velox : l'un peut annuler l'autre."));
            if (!AUnProbleme(l))
            {
                l.Add(C(ConstatAide.Bon, "Equalizer APO est branché et lit l'égaliseur", "Tout ce que Velox peut vérifier est en place."));
                l.Add(C(ConstatAide.Conseil, "À vérifier toi-même", "Laisse les « Améliorations audio » de Windows activées sur ton casque : Equalizer APO en a besoin. Si tu viens de cocher une sortie, redémarre le PC."));
            }
        }

        private static void NomJeu(ReleveAide r, List<ConstatAide> l)
        {
            if (r.StudioAilleurs)
                l.Add(C(ConstatAide.Probleme, "« Velox Studio » est le nom d'une autre sortie", Langue.F(r.PasActif ? "C'est « {0} » qui porte ce nom, pas le câble : le jeu contourne Pas boostés. Le bouton donne ce nom à la bonne sortie." : "C'est « {0} » qui porte ce nom. Le bouton donne ce nom à la bonne sortie.", r.NomStudioAilleurs), ActionNommer, "Nommer « Velox Studio »"));
            else if (!r.StudioSurCable && r.PasActif)
                l.Add(C(ConstatAide.Conseil, "Aucune sortie ne s'appelle « Velox Studio »", "Le câble garde son nom VB-Audio (« CABLE Input »). Donne-lui le nom « Velox Studio » pour le retrouver dans tes jeux et dans Discord ; Windows demande l'autorisation.", ActionNommer, "Nommer « Velox Studio »"));
            if (!r.PasActif && !r.StudioAilleurs)
                l.Add(C(ConstatAide.Conseil, "Pas boostés est coupé", "« Velox Studio » désigne la sortie par laquelle Velox traite le son. Pour Pas boostés, c'est le câble : allume Pas boostés d'abord.", r.Cables > 0 ? ActionPasAllumer : ActionCableInstaller, r.Cables > 0 ? "Allumer Pas boostés" : "Installer VB-Cable"));
            l.Add(C(ConstatAide.Conseil, "Relance le jeu", "Un jeu ne voit une sortie nouvelle ou renommée qu'à son démarrage. S'il ne la liste toujours pas, choisis « Par défaut » : avec Pas boostés allumé, c'est le câble."));
            l.Add(C(ConstatAide.Conseil, "Discord et le chat vocal", "Mets-les sur ton casque directement, pas sur « Velox Studio » : les voix restent naturelles."));
        }

        private static void Velox(ReleveAide r, List<ConstatAide> l)
        {
            foreach (var f in r.Fonctions)
                l.Add(C(ConstatAide.Probleme, f[0], f[1], ActionEtat, "Voir l'état des fonctions"));
            if (r.ErreursJournal > 0)
                l.Add(C(ConstatAide.Conseil, Langue.F("{0} erreur(s) notée(s) ces 7 derniers jours", r.ErreursJournal), "Elles sont jointes au rapport pour Discord : c'est ce qui aide le plus à trouver la cause.", ActionTicket, "Demander de l'aide"));
            if (l.Count == 0) l.Add(C(ConstatAide.Bon, "Les fonctions de Velox tournent normalement", "Aucune panne relevée et aucune erreur ces 7 derniers jours."));
        }

        private static void Premium(ReleveAide r, List<ConstatAide> l)
        {
            if (r.Premium && r.EnEssai)
                l.Add(C(ConstatAide.Bon, "Essai gratuit en cours", Langue.F("{0} jour(s) restant(s). Ensuite, l'abonnement se prend sur le serveur Discord (commande /premium).", r.JoursEssai), ActionPremium, "Ouvrir Premium"));
            else if (r.Premium)
                l.Add(C(ConstatAide.Bon, "Premium est actif sur ce PC", r.FinPremium.HasValue ? Langue.F("Ta clé est valable jusqu'au {0}.", r.FinPremium.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)) : "Les outils Premium sont débloqués."));
            else
                l.Add(C(ConstatAide.Probleme, "Premium n'est pas actif sur ce PC", "L'abonnement se prend sur le serveur Discord officiel de Velox (commande /premium) : ta clé arrive en message privé. Colle-la dans l'onglet Premium. Clé refusée alors que tu as payé ? Demande de l'aide sur Discord.", ActionPremium, "Ouvrir Premium"));
        }

        private static string Nom(string n) { return string.IsNullOrEmpty(n) ? Langue.T("inconnue") : n; }

        // ---------------------------------------------------------------- résumé (rapport du ticket, assistant IA)

        /// <summary>Tous les problèmes relevés, tous symptômes confondus (sans doublon), en lignes courtes.</summary>
        public static List<string> Resume(ReleveAide r)
        {
            var l = new List<string>();
            foreach (var s in Symptomes)
                foreach (var c in Diagnostiquer(s.Id, r))
                    if (c.Niveau == ConstatAide.Probleme && !l.Contains(c.Titre)) l.Add(c.Titre);
            return l;
        }

        /// <summary>Texte joint au rapport d'un ticket : symptôme choisi et constats.</summary>
        public static string PourTicket(string symptome, List<ConstatAide> constats, string texte)
        {
            var sb = new StringBuilder();
            var s = Symptome(symptome);
            if (s != null) sb.AppendLine("Problème choisi dans l'Aide : " + s.Titre);
            if (!string.IsNullOrWhiteSpace(texte)) sb.AppendLine("Écrit par la personne : " + texte.Trim());
            if (constats != null && constats.Count > 0)
            {
                sb.AppendLine("Vérifications de l'Aide :");
                foreach (var c in constats) sb.AppendLine("- [" + (c.Niveau == ConstatAide.Probleme ? "problème" : c.Niveau == ConstatAide.Conseil ? "conseil" : "ok") + "] " + c.Titre);
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>Questions fréquentes, en texte, pour l'assistant IA.</summary>
        public static string QuestionsTexte()
        {
            var sb = new StringBuilder();
            foreach (var q in Questions) sb.AppendLine("- " + q.Question + " " + q.Reponse);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- relevé (Windows, lent : hors du fil de l'interface)

        /// <summary>Relève l'état du PC. « fonctions » : inclure l'état des fonctions de Velox (le plus lent, winget).</summary>
        public static ReleveAide Relever(bool fonctions)
        {
            var r = new ReleveAide { Windows = Natif.EstWindows };
            try { r.Premium = Licence.Premium; r.EnEssai = Licence.EnEssai; r.JoursEssai = Licence.JoursEssaiRestants; r.FinPremium = Licence.Fin; } catch { }
            try { r.ErreursJournal = EtatFonctions.ErreursRecentes(); } catch { }
            if (!r.Windows) return r;
            try { Son(r); } catch (Exception ex) { JournalDemarrage.Erreur("aide (relevé du son)", ex); }
            if (fonctions)
                try { foreach (var e in EtatFonctions.Collecter()) if (!e.Ok && e.Id != "erreurs") r.Fonctions.Add(new[] { e.Nom, e.Probleme }); }
                catch (Exception ex) { JournalDemarrage.Erreur("aide (état des fonctions)", ex); }
            return r;
        }

        private static void Son(ReleveAide r)
        {
            var fen = AudioWindows.Lister();
            r.Sorties = fen.Select(w => w.Nom).ToList();
            string defaut = AudioWindows.ParDefaut();
            var sd = fen.FirstOrDefault(w => w.Id == defaut);
            r.SortieDefaut = sd != null ? sd.Nom : "";
            var cables = MoteurSon.Cables(fen);
            r.Cables = cables.Count;
            r.DefautEstCable = sd != null && cables.Any(c => c.Sortie == sd.Id);
            // égaliseur et Equalizer APO
            var eq = AudioJeu.Lire();
            r.EgaliseurActif = eq.Actif;
            r.Voicemeeter = eq.Moteur == "vm";
            var e = AudioJeu.Etat();
            r.ApoPresent = e.Present; r.ApoRelie = e.Include; r.ApoAutres = e.Autres.ToList();
            if (e.Present)
            {
                var sorties = AudioJeu.Sorties();
                string g = AudioJeu.SortieParDefaut();
                var d = sorties.FirstOrDefault(x => x.Guid == g);
                int etat; AudioJeu.Resoudre(eq.Cible, sorties, g, out etat, d != null ? d.Libelle : AudioJeu.NomSortie(g), eq.AppareilVm);
                r.EtatApo = etat;
            }
            // Pas boostés
            var m = MoteurSon.Lire();
            var et = MoteurSon.LireEtat();
            r.PasActif = m.Actif; r.PasJeuxSeulement = m.JeuxSeulement; r.Force = m.Force; r.Style = m.Style;
            r.MoteurLance = MoteurSon.EnMarche(); r.MoteurMarche = et.Marche; r.MoteurTraite = et.Jeu; r.Canaux = et.Canaux; r.LatenceMs = et.LatenceMs;
            r.MoteurErreur = et.Erreur ?? ""; r.AttenteCasque = et.AttenteCasque;
            // nom « Velox Studio »
            Func<string, bool> studio = n => n == NomStudio.Nom || (n ?? "").StartsWith(NomStudio.Nom + " (", StringComparison.Ordinal);
            var nommees = fen.Where(w => studio(w.Nom)).ToList();
            r.StudioSurCable = nommees.Any(w => cables.Any(c => c.Sortie == w.Id));
            var ailleurs = nommees.FirstOrDefault(w => !cables.Any(c => c.Sortie == w.Id));
            // seulement un piège quand Pas boostés est allumé (sinon, la sortie traitée est bien celle de l'égaliseur)
            if (ailleurs != null && m.Actif && cables.Count > 0) { r.StudioAilleurs = true; r.NomStudioAilleurs = ailleurs.Nom; }
            // jeux
            try { r.Jeu = AudioJeu.JeuDetecte() ?? ""; } catch { }
            try { r.JeuxNonReconnus = RapportBug.JeuxPossibles(); } catch { }
        }
    }
}
