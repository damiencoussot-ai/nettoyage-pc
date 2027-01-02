// Velox 6.0 - « Velox te parle » : ce que Velox fait quand il a compris une phrase. Il cherche la cause, répare ce qui peut
// l'être sans quitter le jeu, sans droits administrateur et sans relancer le PC, puis répond en une ou deux phrases courtes.
// Chaque réparation est gardée dans une pile : « remets comme avant » défait la dernière, puis celle d'avant.
// Velox ne dit que ce qu'il a vérifié : quand il ne trouve rien, il le dit au lieu d'inventer une cause.
// Sans interface ni Windows : ce que Velox lit et change passe par IMondeVoix (faux monde dans tests/Velox.Tests/VoixEssais.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace NettoyagePC
{
    /// <summary>Ce que la voix peut lire et changer sur le PC.</summary>
    internal interface IMondeVoix
    {
        /// <summary>Mode simulation de Velox : rien ne doit être changé.</summary>
        bool Simulation { get; }
        bool Tournoi { get; }
        ReleveAide Relever();
        /// <summary>Allume ou coupe Pas boostés, sans question ni autorisation de Windows : "" si c'est fait, sinon la raison.</summary>
        string BasculerPas(bool allumer);
        /// <summary>Jeu dont le son passe par Velox en ce moment (« cod »), ou "".</summary>
        string JeuDuSon();
        /// <summary>Force utilisée pour ce jeu (la sienne s'il en a une, sinon la force générale).</summary>
        int Force(string jeu);
        string MettreForce(string jeu, int force);
        /// <summary>La personne commence à parler : les mesures qui prennent du temps démarrent maintenant, la réponse attend moins.</summary>
        void Preparer();
        /// <summary>Programme (hors jeu, et hors de ceux que « sauf » écarte) qui prend le plus de processeur ou de disque
        /// pendant une seconde ou plus, ou null.</summary>
        ProgrammeActif Genant(Predicate<string> sauf);
        /// <summary>Fait passer ce programme derrière le jeu (priorité réduite, rien n'est fermé).</summary>
        bool Ralentir(string nom);
        void Retablir(string nom);
        /// <summary>Ce programme est encore derrière le jeu (il revient à sa place à la fin de la partie).</summary>
        bool EncoreRalenti(string nom);
        // mesures : -1 si Velox ne sait pas
        double TempGpu();
        double TempCpu();
        double SeuilCpu();
        double UsageGpu();
        double RamPourcent();
        double Fps();
        double Ping();
    }

    internal sealed class ReponseVoix
    {
        /// <summary>Réponse affichée et dite, déjà dans la langue de Velox.</summary>
        public string Texte = "";
        /// <summary>Quelque chose a été réparé ou changé.</summary>
        public bool Repare;
        /// <summary>Velox a compris mais n'a pas pu faire ce qui était demandé.</summary>
        public bool Echec;
        public IntentionVoix Sens;
        /// <summary>Réponse affichée mais pas dite (« tais-toi »).</summary>
        public bool Muette { get { return Sens == IntentionVoix.Silence; } }
    }

    internal sealed class VoixActions
    {
        private const int PileMax = 10;
        private const string CasqueAbsent = "Ton casque ne répond pas. Rallume-le ou rebranche-le : le son repart tout seul.";
        private readonly IMondeVoix monde;
        private readonly List<KeyValuePair<string, Func<string>>> pile = new List<KeyValuePair<string, Func<string>>>();
        private readonly object verrou = new object();
        // l'échange en cours : « encore », « toujours pareil » ou « répète » parlent de ce qui vient d'être dit
        private const int MemoireMs = 180000;
        private IntentionVoix sujet;
        private ReponseVoix derniere;
        private long quand;
        /// <summary>Programmes déjà passés derrière le jeu : si ça saccade encore, ce n'est pas eux, la cause est ailleurs.</summary>
        private readonly HashSet<string> ralentis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public VoixActions(IMondeVoix m) { monde = m; }

        /// <summary>Nombre de changements que « remets comme avant » peut encore défaire.</summary>
        public int Annulables { get { lock (verrou) return pile.Count; } }

        /// <summary>Phrase entendue → réponse. Lent (relevé du PC) : hors du fil de l'interface.</summary>
        public ReponseVoix Repondre(string phrase)
        {
            var sens = VoixCommandes.Comprendre(phrase);
            ReponseVoix r;
            if (derniere != null && Environment.TickCount64 - quand > MemoireMs) { sujet = IntentionVoix.Inconnu; derniere = null; }
            try { r = Faire(sens); }
            catch (Exception ex)
            {
                JournalDemarrage.Erreur("voix (" + sens + ")", ex);
                r = Rate("Je n'ai pas réussi : regarde dans Velox, rubrique Aide.");
            }
            r.Sens = sens;
            // une phrase incomprise ne fait pas oublier le sujet ; « encore » et les autres suites le gardent
            if (sens != IntentionVoix.Inconnu && sens < IntentionVoix.Encore) sujet = sens;
            if (sens != IntentionVoix.Silence) derniere = r;
            quand = Environment.TickCount64;
            return r;
        }

        private ReponseVoix Faire(IntentionVoix sens)
        {
            switch (sens)
            {
                case IntentionVoix.Bonjour: return Dire("Je t'écoute. Dis « j'entends mal les pas », « mon jeu saccade » ou « remets comme avant ».");
                case IntentionVoix.Silence: return Dire("D'accord, je me tais.");
                case IntentionVoix.Annuler: return Annuler();
                case IntentionVoix.Pas: return Pas();
                case IntentionVoix.Muet: return Constat("muet");
                case IntentionVoix.Gresille: return Constat("tic");
                case IntentionVoix.PasAllumer: return Basculer(true);
                case IntentionVoix.PasCouper: return Basculer(false);
                case IntentionVoix.PasPlusFort: return Cran(1);
                case IntentionVoix.PasMoinsFort: return Cran(-1);
                case IntentionVoix.Saccade: return Saccade();
                case IntentionVoix.Temperature: return Temperature();
                case IntentionVoix.Fps: return Images();
                case IntentionVoix.Ping: return Latence();
                case IntentionVoix.Encore: return Encore();
                case IntentionVoix.PlusFort: return Cran(1);
                case IntentionVoix.MoinsFort: return Cran(-1);
                case IntentionVoix.Pareil: return Pareil();
                case IntentionVoix.Merci: return Dire(derniere != null && derniere.Repare ? "Parfait, je laisse comme ça." : "Avec plaisir.");
                case IntentionVoix.Repeter: return derniere != null ? new ReponseVoix { Texte = derniere.Texte, Echec = derniere.Echec } : Dire("Je n'ai encore rien dit.");
            }
            return Incompris();
        }

        private static ReponseVoix Incompris() { return Rate("Je n'ai pas compris. Dis par exemple « j'entends mal les pas » ou « mon jeu saccade »."); }

        /// <summary>« Encore » : un cran de plus dans le même sens, ou une nouvelle recherche.</summary>
        private ReponseVoix Encore()
        {
            switch (sujet)
            {
                case IntentionVoix.PasMoinsFort: case IntentionVoix.Gresille: return Cran(-1);
                case IntentionVoix.Pas: case IntentionVoix.PasPlusFort: case IntentionVoix.PasAllumer: return Cran(1);
                case IntentionVoix.Saccade: case IntentionVoix.Temperature: case IntentionVoix.Fps: case IntentionVoix.Ping: case IntentionVoix.Annuler: return Faire(sujet);
            }
            return Incompris();
        }

        /// <summary>« Toujours pareil » : la cause suivante du même problème.</summary>
        private ReponseVoix Pareil()
        {
            switch (sujet)
            {
                case IntentionVoix.Pas: case IntentionVoix.PasPlusFort: case IntentionVoix.PasAllumer: return Pas();
                case IntentionVoix.PasMoinsFort: return Cran(-1);
                case IntentionVoix.Saccade: case IntentionVoix.Muet: case IntentionVoix.Gresille: return Faire(sujet);
            }
            return Dire("D'accord. Dis-moi ce qui ne va pas.");
        }

        /// <summary>Phrases que Velox dira souvent : leur son est fabriqué d'avance, elles partent sans attendre.</summary>
        internal static List<string> Courantes()
        {
            var l = new List<string>
            {
                Langue.T("Je t'écoute. Dis « j'entends mal les pas », « mon jeu saccade » ou « remets comme avant »."), Langue.T("C'est remis comme avant."), Langue.T("Parfait, je laisse comme ça."), Langue.T("Avec plaisir."),
                Langue.T("Je ne vois rien d'anormal en ce moment. Redis-le-moi juste au moment où ça saccade."), Incompris().Texte, Langue.T("C'est normal en jeu."), Langue.T("C'est déjà au maximum."), Langue.T("Pas boostés est coupé."),
                Langue.T("Tout marche et la force est déjà au maximum. Vérifie dans le menu audio du jeu que la sortie est Velox Studio."), Langue.T("Trouvé : le moteur du son s'était arrêté. Je l'ai relancé."), Langue.T("Trouvé : Windows avait changé la sortie du son. Je l'ai remise sur Velox."), Langue.T(CasqueAbsent)
            };
            for (int i = 0; i < MoteurSon.Niveaux.Length; i++)
            {
                l.Add(Langue.F("Trouvé : Pas boostés était coupé. Je l'ai rallumé, force {0}.", NomForce(i)));
                if (i == 0) continue;
                l.Add(Langue.F("Tout marche, mais la force était sur {0}. Je l'ai montée sur {1}.", NomForce(i - 1), NomForce(i)));
                l.Add(Langue.F("C'est monté, de {0} à {1}.", NomForce(i - 1), NomForce(i)));
                l.Add(Langue.F("C'est baissé, de {0} à {1}.", NomForce(i), NomForce(i - 1)));
            }
            return l;
        }

        // ---------------------------------------------------------------- réponses

        private static ReponseVoix Dire(string texte, params object[] v) { return new ReponseVoix { Texte = v.Length == 0 ? Langue.T(texte) : Langue.F(texte, v) }; }
        private static ReponseVoix Rate(string texte, params object[] v) { var r = Dire(texte, v); r.Echec = true; return r; }
        private ReponseVoix Fait(string cle, Func<string> defaire, string texte, params object[] v)
        {
            lock (verrou) { pile.Add(new KeyValuePair<string, Func<string>>(cle, defaire)); if (pile.Count > PileMax) pile.RemoveAt(0); }
            var r = Dire(texte, v); r.Repare = true; return r;
        }

        /// <summary>Raison qui interdit de toucher au son, ou null.</summary>
        private ReponseVoix Interdit(bool son)
        {
            if (monde.Simulation) return Rate("Velox est en mode simulation : je ne change rien.");
            if (son && monde.Tournoi) return Rate("Le mode tournoi est allumé : le réglage du son est verrouillé.");
            return null;
        }

        private int Force() { return monde.Force(monde.JeuDuSon()); }

        private ReponseVoix Annuler()
        {
            if (monde.Simulation) return Rate("Velox est en mode simulation : je ne change rien.");
            KeyValuePair<string, Func<string>> d;
            lock (verrou)
            {
                if (pile.Count == 0) return Dire("Je n'ai rien changé : il n'y a rien à annuler.");
                d = pile[pile.Count - 1];
            }
            if (d.Key == "son" && monde.Tournoi) return Interdit(true);
            string err = d.Value();
            if (err == null)
            {
                lock (verrou) pile.Remove(d);
                return Rate("Ce réglage a changé depuis, sans moi : je n'y touche pas.");
            }
            if (err != "") return Rate("Je n'ai pas pu revenir en arrière : {0}", Langue.T(err));
            lock (verrou) pile.Remove(d);
            return Dire("C'est remis comme avant.");
        }

        // ---------------------------------------------------------------- le son

        private static string NomForce(int rang) { return Langue.T(MoteurSon.Niveaux[rang].Item1); }

        private static int Rang(int force)
        {
            int rang = 0;
            for (int i = 1; i < MoteurSon.Niveaux.Length; i++)
                if (Math.Abs(MoteurSon.Niveaux[i].Item2 - force) < Math.Abs(MoteurSon.Niveaux[rang].Item2 - force)) rang = i;
            return rang;
        }

        /// <summary>Ce qui empêche Pas boostés et que Velox ne peut pas réparer en pleine partie, ou null.</summary>
        private static ReponseVoix SansPas(ReleveAide r)
        {
            if (!r.Premium) return Rate("Pas boostés fait partie de Premium. Ouvre Velox après ta partie pour l'essayer.");
            if (r.Cables == 0) return Rate("Il manque VB-Cable, et il faut redémarrer le PC pour l'installer. Fais-le après ta partie, dans le Studio son.");
            if (r.AttenteCasque) return Rate(CasqueAbsent);
            return null;
        }

        private ReponseVoix Pas()
        {
            var r = monde.Relever();
            var non = SansPas(r);
            if (non != null) return non;
            non = Interdit(true);
            if (non != null) return non;
            if (!r.PasActif) return Allumer("Trouvé : Pas boostés était coupé. Je l'ai rallumé, force {0}.", () => monde.BasculerPas(false));
            // allumé, mais le jeu ne passe plus par Velox : moteur arrêté ou sortie de Windows changée. Le rallumer remet les
            // deux ; il n'y a rien à « annuler », revenir en arrière remettrait la panne
            if (!r.MoteurLance || r.MoteurErreur != "") return Relancer("Trouvé : le moteur du son s'était arrêté. Je l'ai relancé.");
            if (!r.DefautEstCable) return Relancer("Trouvé : Windows avait changé la sortie du son. Je l'ai remise sur Velox.");
            if (r.StudioAilleurs) return Rate("Une autre sortie porte le nom Velox Studio, et ton jeu joue peut-être dessus. Ouvre l'Aide de Velox après ta partie, un bouton le répare.");
            if (r.MoteurMarche && !r.MoteurTraite && r.PasJeuxSeulement)
                return r.JeuxNonReconnus.Count > 0
                    ? Rate("Je ne reconnais pas ton jeu, {0}, donc je ne traite pas son son. Coupe « Seulement en jeu » dans le Studio son.", r.JeuxNonReconnus[0])
                    : Dire("Aucun jeu n'est lancé. Rappelle-moi pendant ta partie.");
            int rang = Rang(Force());
            if (rang < MoteurSon.Niveaux.Length - 1) return Changer(rang + 1, "Tout marche, mais la force était sur {0}. Je l'ai montée sur {1}.");
            return Dire("Tout marche et la force est déjà au maximum. Vérifie dans le menu audio du jeu que la sortie est Velox Studio.");
        }

        private ReponseVoix Allumer(string texte, Func<string> defaire)
        {
            string err = monde.BasculerPas(true);
            if (err != "") return Rate("Je n'ai pas pu allumer Pas boostés : {0}", Langue.T(err));
            return Fait("son", defaire, texte, NomForce(Rang(Force())));
        }

        private ReponseVoix Relancer(string texte)
        {
            string err = monde.BasculerPas(true);
            if (err != "") return Rate("Je n'ai pas pu relancer le son : {0}", Langue.T(err));
            var r = Dire(texte); r.Repare = true; return r;
        }

        private ReponseVoix Basculer(bool allumer)
        {
            var r = monde.Relever();
            var non = SansPas(r) ?? Interdit(true);
            if (non != null) return non;
            if (r.PasActif == allumer) return Dire(allumer ? "Pas boostés est déjà allumé." : "Pas boostés est déjà coupé.");
            if (allumer) return Allumer("Pas boostés est allumé, force {0}.", () => monde.BasculerPas(false));
            string err = monde.BasculerPas(false);
            if (err != "") return Rate("Je n'ai pas pu couper Pas boostés : {0}", Langue.T(err));
            return Fait("son", () => monde.BasculerPas(true), "Pas boostés est coupé.");
        }

        private ReponseVoix Cran(int sens)
        {
            var r = monde.Relever();
            var non = SansPas(r) ?? Interdit(true);
            if (non != null) return non;
            if (!r.PasActif) return sens > 0 ? Allumer("Pas boostés était coupé. Je l'ai allumé, force {0}.", () => monde.BasculerPas(false)) : Dire("Pas boostés est déjà coupé.");
            int rang = Rang(Force()), nouveau = rang + sens;
            if (nouveau < 0) return Dire("C'est déjà au plus léger. Dis « coupe les pas » pour l'éteindre.");
            if (nouveau >= MoteurSon.Niveaux.Length) return Dire("C'est déjà au maximum.");
            return Changer(nouveau, sens > 0 ? "C'est monté, de {0} à {1}." : "C'est baissé, de {0} à {1}.");
        }

        private ReponseVoix Changer(int rang, string texte)
        {
            string jeu = monde.JeuDuSon(); int avant = monde.Force(jeu), mise = MoteurSon.Niveaux[rang].Item2;
            string err = monde.MettreForce(jeu, mise);
            if (err != "") return Rate("Je n'ai pas pu changer la force : {0}", Langue.T(err));
            // défait dans le réglage du même jeu, et seulement s'il est resté tel que Velox l'a mis : le Studio son ou le réglage
            // automatique ont pu le changer entre-temps, et c'est leur réglage qui compte
            return Fait("son", () => monde.Force(jeu) != mise ? null : monde.MettreForce(jeu, avant), texte, NomForce(Rang(avant)), NomForce(rang));
        }

        /// <summary>« Je n'ai plus de son », « ça grésille » : les règles de l'Aide, et la réparation si elle est possible en jeu.</summary>
        private ReponseVoix Constat(string symptome)
        {
            var r = monde.Relever();
            if (r.AttenteCasque) return Rate(CasqueAbsent);
            if (symptome == "muet")
            {
                if (r.Sorties.Count == 0) return Rate("Windows ne voit plus aucun casque. Rebranche-le, ou essaie une autre prise.");
                bool cable = r.DefautEstCable && r.Cables > 0;
                if (cable && r.Premium && (!r.PasActif || !r.MoteurLance || r.MoteurErreur != ""))
                {
                    var non = Interdit(true);
                    if (non != null) return non;
                    return !r.PasActif ? Allumer("Trouvé : le son partait dans le câble alors que Pas boostés était coupé. Je l'ai rallumé, force {0}.", () => monde.BasculerPas(false))
                        : Relancer("Trouvé : le moteur du son s'était arrêté. Je l'ai relancé.");
                }
                if (cable && !r.PasActif) return Rate("Le son part dans le câble VB-Cable. Remets ton casque comme sortie dans les réglages de son de Windows.");
                return Rate("De mon côté tout est branché. Regarde le bouton muet du casque, puis la sortie choisie dans le jeu.");
            }
            if (!r.Premium || !r.PasActif) return Rate("Pas boostés est coupé, donc le grésillement ne vient pas de lui. Essaie une autre prise pour ton casque.");
            // le style Puissant et les forces hautes remontent aussi de petits bruits brefs
            int rang = Rang(Force());
            if (rang == 0) return Rate("La force est déjà au plus léger. Lance un enregistrement long dans le Studio son : on verra d'où ça vient.");
            return Interdit(true) ?? Changer(rang - 1, "Une force haute remonte aussi de petits bruits. Je l'ai baissée, de {0} à {1}. Redis-le-moi si ça continue.");
        }

        // ---------------------------------------------------------------- les saccades

        /// <summary>Programmes que la voix ne ralentit jamais : la voix des coéquipiers, l'enregistrement, l'anti-triche.</summary>
        internal static bool Intouchable(string nom)
        {
            string l = ActiviteProgrammes.NomLisible(nom), f = ActiviteProgrammes.Famille(nom);
            return f == "antivirus" || f == "windowsupdate" || f == "windows" || f == "indexation" || l == "Discord" || l.StartsWith("OBS", StringComparison.Ordinal)
                || ActiviteProgrammes.Ignore(nom) || Autopilote.EstAntiTriche(nom);
        }

        private ReponseVoix Saccade()
        {
            double gpu = monde.TempGpu(), cpu = monde.TempCpu();
            if (gpu >= 88) return Rate("Ta carte graphique est à {0} degrés : elle ralentit pour refroidir. Baisse les graphismes ou aère ton PC.", Entier(gpu));
            if (cpu >= monde.SeuilCpu()) return Rate("Ton processeur est à {0} degrés : il ralentit pour refroidir. Aère ton PC et vérifie son ventilateur.", Entier(cpu));
            ralentis.RemoveWhere(n => !monde.EncoreRalenti(n));   // partie finie : il est revenu à sa place, il peut gêner de nouveau
            var g = monde.Genant(ralentis.Contains);
            if (g != null)
            {
                string nom = ActiviteProgrammes.NomLisible(g.Nom);
                if (Intouchable(g.Nom)) return Rate("C'est {0} qui travaille en même temps que ton jeu. Je n'y touche pas : ça devrait passer dans quelques minutes.", nom);
                var non = Interdit(false);
                if (non != null) return non;
                string cible = g.Nom;
                if (monde.Ralentir(cible))
                {
                    ralentis.Add(cible);
                    return Fait("priorite", () => { monde.Retablir(cible); ralentis.Remove(cible); return ""; }, "Trouvé : {0} travaillait en même temps que ton jeu. Je l'ai fait passer derrière, sans le fermer.", nom);
                }
                return Rate("C'est {0} qui travaille en même temps que ton jeu. Windows ne me laisse pas le ralentir : ferme-le si tu peux.", nom);
            }
            double ram = monde.RamPourcent();
            if (ram >= 92) return Rate("Ta mémoire est pleine à {0} %. Ferme ton navigateur ou les programmes dont tu ne te sers pas.", Entier(ram));
            double usage = monde.UsageGpu();
            if (usage >= 97) return Rate("Ta carte graphique est à fond. Baisse la résolution ou les ombres dans le jeu, c'est ce qui aide le plus.");
            double ping = monde.Ping();
            if (ping >= 100) return Rate("Ton PC va bien, mais ta connexion est lente : {0} millisecondes. Un câble réseau aide beaucoup.", Entier(ping));
            return Dire("Je ne vois rien d'anormal en ce moment. Redis-le-moi juste au moment où ça saccade.");
        }

        // ---------------------------------------------------------------- les mesures

        private static string Entier(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture); }

        private ReponseVoix Temperature()
        {
            double g = monde.TempGpu(), c = monde.TempCpu();
            if (g <= 0 && c <= 0) return Rate("Je n'arrive pas à lire les températures sur ce PC.");
            bool chaud = g >= 88 || c >= monde.SeuilCpu();
            string fin = " " + Langue.T(chaud ? "C'est trop chaud." : "C'est normal en jeu.");
            var r = g > 0 && c > 0 ? Dire("Carte graphique {0} degrés, processeur {1} degrés.", Entier(g), Entier(c)) : g > 0 ? Dire("Ta carte graphique est à {0} degrés.", Entier(g)) : Dire("Ton processeur est à {0} degrés.", Entier(c));
            r.Texte += fin;
            return r;
        }

        private ReponseVoix Images()
        {
            double v = monde.Fps();
            return v > 0 ? Dire("Tu es à {0} images par seconde.", Entier(v)) : Rate("Je ne compte pas les images en ce moment. Allume les FPS en direct dans le QG Gamer.");
        }

        private ReponseVoix Latence()
        {
            double v = monde.Ping();
            if (v < 0) return Rate("Aucun serveur ne me répond : vérifie ta connexion.");
            return Dire(v <= 60 ? "Ton ping est de {0} millisecondes, c'est bon." : v <= 100 ? "Ton ping est de {0} millisecondes, c'est moyen." : "Ton ping est de {0} millisecondes, c'est trop pour bien jouer.", Entier(v));
        }
    }
}
