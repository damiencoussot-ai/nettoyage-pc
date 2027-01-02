// Velox - moteur audio « Pas boostés » en direct (Windows) : câble virtuel capté, son traité, joué sur le casque.
// Tourne dans un processus à part (« Velox.exe --moteur-son »), un seul à la fois, indépendant de la fenêtre :
// fermer Velox ne coupe pas le son. Si ce processus s'arrêtait, le gardien (ou Velox à son ouverture) le relance ; et
// couper « Pas boostés », comme désinstaller Velox, remet la sortie par défaut d'avant.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace NettoyagePC
{
    internal static partial class MoteurSon
    {
        private const string NomVerrou = @"Local\VeloxMoteurSon";
        /// <summary>Signal d'arrêt (l'installateur le donne avant une mise à jour) : le moteur s'arrête sans rien changer à
        /// ses réglages ; Velox le relance à son prochain lancement.</summary>
        public const string NomArret = @"Local\VeloxMoteurSon-Arret";
        private static readonly Regex NomSortieCable = new Regex(@"^CABLE(-[A-D])? Input$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NomEntreeCable = new Regex(@"^CABLE(-[A-D])? Output$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private const string CleEntrees = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture";

        // ------------------------------------------------------------------ appareils

        /// <summary>Nom d'une entrée (capture) de Windows, lu dans le registre ("" si inconnu).</summary>
        public static string NomEntree(string id)
        {
            var m = Regex.Match(id ?? "", @"\{([0-9a-fA-F-]{36})\}$");
            if (!m.Success || !Natif.EstWindows) return "";
            try { return Registre.Texte(CleEntrees + @"\{" + m.Groups[1].Value.ToLowerInvariant() + @"}\Properties", "{a45c254e-df1c-4efd-8020-67d146a850e0},2"); }
            catch { return ""; }
        }

        /// <summary>Entrées actives (identifiants complets).</summary>
        public static List<string> Entrees()
        {
            var l = new List<string>();
            if (!Natif.EstWindows) return l;
            IMMDeviceEnumerator e = null; IMMDeviceCollection c = null;
            try
            {
                e = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (e.EnumAudioEndpoints(1, 1, out c) != 0 || c == null) return l;   // entrées (eCapture), actives
                int n; if (c.GetCount(out n) != 0) return l;
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d = null;
                    try { string id; if (c.Item(i, out d) == 0 && d != null && d.GetId(out id) == 0 && AudioWindows.IdEntreeValide(id)) l.Add(id); }
                    catch { }
                    finally { AudioWindows.Liberer(d); }
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("liste des entrées audio", ex); }
            finally { AudioWindows.Liberer(c); AudioWindows.Liberer(e); }
            return l;
        }

        /// <summary>
        /// Rang d'une sortie du câble (la plus petite d'abord). Sous Windows 10 et 11, VB-Cable crée DEUX sorties qui mènent à la
        /// même entrée : « CABLE Input » (haut-parleurs, réglable en 5.1 ou 7.1 par « Configurer ») et « CABLE In 16 Ch »
        /// (sortie ligne, sans « Configurer »). Velox doit prendre la première : la seconde, nommée « Velox Studio », ne peut
        /// pas être mise en 7.1. « forme » : AudioWindows.Forme ; « origine » : le nom d'avant Velox ("" si inconnu).
        /// </summary>
        internal static int RangCable(int forme, string origine)
        {
            string n = NomSeul(origine);
            if (forme == 1 || NomSortieCable.IsMatch(n)) return 0;
            return forme == 2 || n.IndexOf("16", StringComparison.Ordinal) >= 0 ? 2 : 1;
        }

        /// <summary>Câbles virtuels VB-Audio (VB-Cable, et ses variantes A à D) présents et actifs, appariés sortie / entrée.
        /// Un câble à deux sorties y est deux fois, la sortie réglable en 7.1 d'abord (RangCable).</summary>
        public static List<CableVirtuel> Cables(List<SortieWindows> sorties = null)
        {
            var l = new List<CableVirtuel>();
            if (!Natif.EstWindows) return l;
            sorties = sorties ?? AudioWindows.Lister();
            var entrees = Entrees().Select(id => Tuple.Create(id, NomEntree(id))).ToList();
            foreach (var s in sorties)
            {
                string suffixe;
                if (!EstCable(s.Nom, out suffixe)) continue;
                var en = entrees.FirstOrDefault(x => NomEntreeCable.Match(x.Item2) is Match me && me.Success && string.Equals(me.Groups[1].Value, suffixe, StringComparison.OrdinalIgnoreCase));
                if (en != null) l.Add(new CableVirtuel { Nom = "VB-Cable" + suffixe.ToUpperInvariant(), Sortie = s.Id, Entree = en.Item1 });
            }
            if (l.Count < 2) return l;
            var origines = NomStudio.Origines();
            string o;
            return l.OrderBy(c => RangCable(AudioWindows.Forme(c.Sortie), origines.TryGetValue(c.Sortie, out o) ? o : sorties.First(s => s.Id == c.Sortie).Nom)).ToList();
        }

        /// <summary>
        /// (égaliseur en mode Auto) La sortie par défaut est le câble de « Pas boostés » : le son finit sur le casque, c'est
        /// lui que l'égaliseur doit viser. Renvoie le guid du casque, ou le guid donné tel quel.
        /// </summary>
        public static string DefautEffectif(string guidDefaut)
        {
            try
            {
                if (!Natif.EstWindows || guidDefaut == "") return guidDefaut;
                var r = Lire();
                if (!r.Actif || r.Destination == "") return guidDefaut;
                string suffixe;
                return EstCable(AudioJeu.NomSortie(guidDefaut), out suffixe) ? AudioWindows.GuidDe(r.Destination) : guidDefaut;
            }
            catch { return guidDefaut; }
        }

        private static readonly Regex PiloteCable = new Regex(@"^VB-Audio (Virtual Cable|Cable ([A-D]))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Vrai si cette sortie (« Nom (pilote) ») est un câble VB-Cable : d'après son nom (« CABLE Input », « CABLE-A
        /// Input »), ou d'après son pilote si elle a été renommée (« Velox Studio (VB-Audio Virtual Cable) »). « suffixe » :
        /// "" ou « -A » à « -D », pour l'apparier à son entrée « CABLE… Output ».
        /// </summary>
        public static bool EstCable(string libelle, out string suffixe)
        {
            suffixe = "";
            var m = NomSortieCable.Match(NomSeul(libelle));
            if (m.Success) { suffixe = m.Groups[1].Value; return true; }
            string l = (libelle ?? "").Trim();
            int i = l.LastIndexOf(" (", StringComparison.Ordinal);
            if (i < 0 || !l.EndsWith(")")) return false;
            var p = PiloteCable.Match(l.Substring(i + 2, l.Length - i - 3));
            if (!p.Success) return false;
            if (p.Groups[2].Success) suffixe = "-" + p.Groups[2].Value.ToUpperInvariant();
            return true;
        }

        public static bool EstCable(string libelle) { string s; return EstCable(libelle, out s); }

        /// <summary>Vrai pour une sortie virtuelle d'un autre logiciel (Voicemeeter) : muette s'il n'est pas lancé, donc
        /// placée après les vraies sorties quand Velox en remet une (RetourCasque.Ordre).</summary>
        internal static Func<string, bool> EstVirtuelle(IList<SortieWindows> sorties)
        {
            return id => { var s = sorties == null ? null : sorties.FirstOrDefault(x => x.Id == id); return s != null && AudioJeu.EstVoicemeeter(s.Nom); };
        }

        /// <summary>« CABLE Input (VB-Audio Virtual Cable) » → « CABLE Input ».</summary>
        private static string NomSeul(string libelle)
        {
            string n = (libelle ?? "").Trim();
            int i = n.IndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? n.Substring(0, i) : n;
        }

        // ------------------------------------------------------------------ état (écrit par le moteur, lu par la page)

        internal sealed class EtatMoteur
        {
            public bool Marche, Jeu; public int LatenceMs, Canaux; public double Reduction, ReductionArme; public string Erreur = "";
            /// <summary>Réécoute en cours : 0 non, 1 « sans Velox », 2 pause, 3 « avec Velox » ; secondes restantes de l'étape.</summary>
            public int Reecoute, ReecouteSecondes;
            /// <summary>Secondes de son gardées pour la réécoute (jusqu'à 10).</summary>
            public int Memoire;
            /// <summary>Jeu reconnu en cours (clé : « cod », « valorant »…), "" si aucun.</summary>
            public string JeuCle = "";
            /// <summary>Enregistrement long : secondes faites et durée prévue (0 : aucun en cours), marqueurs F9 et F10.</summary>
            public int LongSecondes, LongMax, LongTics, LongEnnemis;
            /// <summary>Casque absent (débranché, éteint, en veille) : le moteur l'attend et repart tout seul à son retour.</summary>
            public bool AttenteCasque;
            /// <summary>Le câble est en 5.1 ou 7.1, mais le jeu ne joue que devant (VoiesDuJeu).</summary>
            public bool DevantSeulement;
            /// <summary>Le casque est lui-même réglé en 5.1 ou 7.1 dans Windows : Velox lui donne toutes les voies, sans son 3D.</summary>
            public bool CasqueMultivoies;
            /// <summary>Le jeu a joué sur les côtés ou derrière, et Velox réunit les voies pour un casque stéréo.</summary>
            public bool AutourEntendu;
        }

        public static bool EnMarche()
        {
            if (!Natif.EstWindows) return false;
            try { Mutex m; if (Mutex.TryOpenExisting(NomVerrou, out m)) { m.Dispose(); return true; } } catch { }
            return false;
        }

        public static EtatMoteur LireEtat()
        {
            var e = new EtatMoteur();
            try
            {
                // d'abord la mémoire partagée (écrite deux fois par seconde par le moteur), sinon le fichier (écrit au
                // plus toutes les 5 s : périmé après 12 s)
                bool connue;
                string l = EtatPartage.Lire(out connue);
                if (l != null) return LireLigneEtat(l);
                if (connue) { e.Marche = false; return e; }   // moteur qui écrivait en mémoire, silencieux depuis 4 s : arrêté
                if (!File.Exists(FichierEtat) || (DateTime.UtcNow - File.GetLastWriteTimeUtc(FichierEtat)).TotalMilliseconds > EtatPartage.PerimeFichierMs) { e.Marche = false; return e; }
                return LireLigneEtat(FichierPartage.Lire(FichierEtat));
            }
            catch { }
            return e;
        }

        /// <summary>Lit une ligne d'état écrite par le moteur (les champs ajoutés au fil des versions sont facultatifs).</summary>
        internal static EtatMoteur LireLigneEtat(string ligne)
        {
            var e = new EtatMoteur();
            try
            {
                var p = (ligne ?? "").Split('|');
                if (p.Length < 5) return e;
                var c = CultureInfo.InvariantCulture;
                e.Marche = p[0] == "marche"; e.LatenceMs = int.Parse(p[1], c); e.Reduction = double.Parse(p[2], c); e.Jeu = p[3] == "1"; e.Erreur = p[4].Length > 300 ? p[4].Substring(0, 300) : p[4];
                int nc; double ra;
                if (p.Length >= 7 && int.TryParse(p[5], NumberStyles.Integer, c, out nc) && double.TryParse(p[6], NumberStyles.Float, c, out ra)) { e.Canaux = Math.Max(0, Math.Min(16, nc)); e.ReductionArme = ra; }
                int re, rs, me;
                if (p.Length >= 11 && int.TryParse(p[7], NumberStyles.Integer, c, out re) && int.TryParse(p[8], NumberStyles.Integer, c, out rs) && int.TryParse(p[9], NumberStyles.Integer, c, out me))
                { e.Reecoute = Math.Max(0, Math.Min(3, re)); e.ReecouteSecondes = Math.Max(0, Math.Min(30, rs)); e.Memoire = Math.Max(0, Math.Min(10, me)); e.JeuCle = Regex.IsMatch(p[10], "^[a-z0-9]{1,24}$") ? p[10] : ""; }
                int ls, lm, lt, le;
                if (p.Length >= 15 && int.TryParse(p[11], NumberStyles.Integer, c, out ls) && int.TryParse(p[12], NumberStyles.Integer, c, out lm)
                    && int.TryParse(p[13], NumberStyles.Integer, c, out lt) && int.TryParse(p[14], NumberStyles.Integer, c, out le))
                { e.LongMax = Math.Max(0, Math.Min(3600, lm)); e.LongSecondes = Math.Max(0, Math.Min(e.LongMax, ls)); e.LongTics = Math.Max(0, lt); e.LongEnnemis = Math.Max(0, le); }
                if (p.Length >= 16) e.AttenteCasque = p[15] == "1";
                if (p.Length >= 17) { e.DevantSeulement = p[16] == "2"; e.CasqueMultivoies = p[16] == "3"; e.AutourEntendu = p[16] == "1"; }
            }
            catch { }
            return e;
        }

        private static string LigneEtat(bool marche, int latence, double reduction, bool jeu, string erreur, int canaux = 0, double reductionArme = 0,
            int reecoute = 0, int reecouteSecondes = 0, int memoire = 0, string jeuCle = "", int longSec = 0, int longMax = 0, int longTics = 0, int longEnnemis = 0,
            bool attenteCasque = false, int voies = 0)
        {
            var c = CultureInfo.InvariantCulture;
            return (marche ? "marche" : "arret") + "|" + latence.ToString(c) + "|" + reduction.ToString("F1", c) + "|" + (jeu ? "1" : "0") + "|" + (erreur ?? "").Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ') + "|" + canaux.ToString(c) + "|" + reductionArme.ToString("F1", c)
                + "|" + reecoute.ToString(c) + "|" + reecouteSecondes.ToString(c) + "|" + memoire.ToString(c) + "|" + (jeuCle ?? "")
                + "|" + longSec.ToString(c) + "|" + longMax.ToString(c) + "|" + longTics.ToString(c) + "|" + longEnnemis.ToString(c)
                + "|" + (attenteCasque ? "1" : "0") + "|" + voies.ToString(c);
        }

        /// <summary>Écrit l'état d'un coup (fichier temporaire puis remplacement) : la page ne lit jamais une ligne à moitié écrite.</summary>
        /// (Avant, un remplacement refusé finissait en écriture directe : la page pouvait lire une ligne coupée et croire le
        /// moteur arrêté. La page lit maintenant sans gêner le remplacement ; un état manqué est réécrit 0,5 s plus tard.)
        private static void EcrireLigneEtat(string ligne)
        {
            // mémoire partagée à chaque fois (rien sur le disque) ; fichier seulement quand l'état change vraiment, et au
            // plus toutes les 5 s sinon (avant : deux écritures par seconde pendant toute la partie)
            bool memoire = EtatPartage.Publier(ligne);
            long t = Environment.TickCount64;
            if (memoire && !EtatPartage.EcrireFichier(ligneFichier, ligne, t - instantFichier)) return;
            try { FichierPartage.Remplacer(FichierEtat, ligne); ligneFichier = ligne; instantFichier = t; } catch { }
        }

        private static string ligneFichier;
        private static long instantFichier;

        private static void EcrireEtat(bool marche, int latence, double reduction, bool jeu, string erreur, int canaux = 0, double reductionArme = 0,
            int reecoute = 0, int reecouteSecondes = 0, int memoire = 0, string jeuCle = "")
        {
            EcrireLigneEtat(LigneEtat(marche, latence, reduction, jeu, erreur, canaux, reductionArme, reecoute, reecouteSecondes, memoire, jeuCle));
        }

        // ------------------------------------------------------------------ allumer, couper, surveiller (côté Velox)

        /// <summary>
        /// Allume « Pas boostés » : le casque (sortie par défaut actuelle) devient la destination, le câble devient la sortie
        /// par défaut de Windows (noté dans l'Historique), et le moteur démarre. "" si c'est fait, sinon la raison.
        /// </summary>
        public static string Allumer(int force, bool jeuxSeulement)
        {
            if (!Natif.EstWindows) return "Windows uniquement.";
            var sorties = AudioWindows.Lister();
            var cables = Cables(sorties);
            if (cables.Count == 0) return "VB-Cable n'est pas installé : installe-le (gratuit), redémarre, puis réessaie.";
            var cable = cables[0];
            var r = LireExact();
            if (r == null) return ReglagesIllisibles;
            bool relaisAvant = r.Relais;   // « Velox Studio » gardé branché : le moteur tourne déjà, il se remet à traiter
            string defaut = AudioWindows.ParDefaut();
            // le son d'un écran (HDMI / DisplayPort) mis par défaut par Windows ne remplace pas le casque d'avant s'il est là
            string casque = RetourCasque.ChoisirCasque(defaut, r.Destination, sorties.Select(x => x.Id).ToList(), cables.Select(x => x.Sortie).ToList(), AudioWindows.EstEcran);
            if (casque == "") return "Mets d'abord ton casque comme sortie par défaut de Windows, puis allume « Pas boostés ».";
            if (casque != defaut && defaut != "" && !cables.Any(x => x.Sortie == defaut))
                JournalDemarrage.Noter("Pas boostés : la sortie par défaut était le son d'un écran (" + AudioJeu.NomSortie(AudioWindows.GuidDe(defaut)) + ") : le casque d'avant est gardé.");
            if (AudioJeu.EstVoicemeeter(AudioJeu.NomSortie(AudioWindows.GuidDe(casque))))
                return "Ta sortie par défaut est Voicemeeter : « Pas boostés » doit jouer directement sur ton casque. Mets ton casque par défaut, ou garde Voicemeeter sans « Pas boostés ».";
            r.Source = cable.Entree; r.Destination = casque; r.Force = force; r.JeuxSeulement = jeuxSeulement; r.Actif = true; r.Relais = false;
            if (defaut != cable.Sortie) r.DefautAvant = casque != defaut && !cables.Any(x => x.Sortie == defaut) ? casque : defaut;
            Ecrire(r);
            string err = Demarrer();
            if (err != "") { r.Actif = false; r.Relais = relaisAvant; Ecrire(r); return err; }
            if (defaut != cable.Sortie)
            {
                err = AudioWindows.DefinirParDefaut(cable.Sortie);
                if (err != "") { Couper(false, relaisAvant); return "Windows a refusé de mettre le câble par défaut : " + err; }
            }
            return "";
        }

        /// <summary>Coupe « Pas boostés » : le moteur s'arrête et, si le câble est toujours la sortie par défaut, le casque
        /// le redevient (sinon le son n'arriverait plus nulle part). « garderRelais » : le câble s'appelle « Velox Studio » et
        /// un jeu peut être réglé dessus ; le moteur reste en marche et transmet son son au casque sans le modifier.</summary>
        public static string Couper(bool remettreSortie = true, bool garderRelais = false)
        {
            // fichier illisible un instant : on n'écrit pas les réglages par défaut par-dessus (le casque et la sortie à
            // remettre seraient perdus). Écriture refusée : le moteur tournerait encore, c'est dit (c'était passé sous silence).
            var r = LireExact();
            if (r == null) return ReglagesIllisibles;
            r.Actif = false; r.Relais = garderRelais && r.Source != "" && r.Destination != "";
            try { Ecrire(r); } catch { return ReglagesIllisibles; }
            if (r.Relais) { string ed = Demarrer(); if (ed != "") JournalDemarrage.Noter("Velox Studio : le relais n'a pas démarré (" + ed + ")."); }
            else for (int i = 0; i < 30 && EnMarche(); i++) Thread.Sleep(50);
            if (!remettreSortie || !Natif.EstWindows) return "";
            string defaut = AudioWindows.ParDefaut();
            var sorties = AudioWindows.Lister();
            var cables = Cables(sorties);
            if (!cables.Any(c => c.Sortie == defaut)) return "";
            // casque absent (débranché, éteint) : une sortie branchée est remise, jamais une sortie disparue
            string retour = RetourCasque.SortieDeRetour(r.Destination, r.DefautAvant, sorties.Select(x => x.Id).ToList(), cables.Select(c => c.Sortie).ToList(), AudioWindows.EstEcran, EstVirtuelle(sorties));
            if (retour == "") return "Choisis ton casque comme sortie par défaut de Windows : le câble ne mène plus nulle part.";
            if (retour != r.Destination) JournalDemarrage.Noter("Pas boostés coupé : le casque n'est pas branché, « " + AudioJeu.NomSortie(AudioWindows.GuidDe(retour)) + " » redevient la sortie par défaut.");
            return AudioWindows.DefinirParDefaut(retour);
        }

        /// <summary>Vrai si un câble porte le nom « Velox Studio » : un jeu peut être réglé dessus.</summary>
        internal static bool CableNomme(IEnumerable<CableVirtuel> cables)
        {
            foreach (var c in cables ?? new List<CableVirtuel>()) { try { if (NomStudio.EstNomme(c.Sortie)) return true; } catch { } }
            return false;
        }

        /// <summary>Le nom « Velox Studio » vient d'être donné à cette sortie du câble. Si Windows jouait sur l'autre sortie du
        /// même câble, il passe sur celle-ci : VB-Audio précise que les deux ne s'utilisent pas en même temps.</summary>
        public static void SuivreNom(string sortie)
        {
            try
            {
                var cables = Cables(); string defaut = AudioWindows.ParDefaut();
                if (!AutreSortieDuCable(cables, defaut, sortie)) return;
                string err = AudioWindows.DefinirParDefaut(sortie);
                JournalDemarrage.Noter("Velox Studio : la sortie par défaut passe sur la sortie du câble réglable en 7.1" + (err == "" ? "." : " : " + err));
            }
            catch (Exception ex) { JournalDemarrage.Erreur("Velox Studio (sortie par défaut)", ex); }
        }

        /// <summary>Vrai si « a » et « b » sont deux sorties différentes du même câble.</summary>
        internal static bool AutreSortieDuCable(List<CableVirtuel> cables, string a, string b)
        {
            var ca = cables.FirstOrDefault(c => c.Sortie == a); var cb = cables.FirstOrDefault(c => c.Sortie == b);
            return a != b && ca != null && cb != null && ca.Entree == cb.Entree;
        }

        /// <summary>Le nom « Velox Studio » est retiré du câble : le relais n'a plus de raison de rester en marche. Sans effet
        /// si « Pas boostés » est allumé.</summary>
        public static void ArreterRelais()
        {
            try
            {
                var r = LireExact();
                if (r == null || !r.Relais) return;
                r.Relais = false;
                Ecrire(r);
            }
            catch (Exception ex) { JournalDemarrage.Erreur("Velox Studio (arrêt du relais)", ex); }
        }

        /// <summary>Lance le moteur (processus à part) s'il ne tourne pas. "" si c'est fait.</summary>
        public static string Demarrer()
        {
            if (!Natif.EstWindows) return "Windows uniquement.";
            if (EnMarche()) return "";
            if (Appli.Controle) return "Contrôle de l'installation en cours.";
            try
            {
                var psi = new ProcessStartInfo(Chemins.Exe, "--moteur-son") { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { }
                for (int i = 0; i < 40 && !EnMarche(); i++) Thread.Sleep(50);
                return EnMarche() ? "" : "Le moteur audio n'a pas démarré.";
            }
            catch (Exception ex) { return "Le moteur audio n'a pas démarré : " + ex.Message; }
        }

        /// <summary>
        /// (gardien, ouverture de la page) « Pas boostés » allumé mais moteur arrêté : relancé. Câble disparu (désinstallé) :
        /// « Pas boostés » est coupé et le casque remis par défaut.
        /// </summary>
        public static void Surveiller()
        {
            try
            {
                if (!Natif.EstWindows || Appli.Controle) return;
                var r = Lire();
                if (!r.Actif)
                {
                    // « Pas boostés » coupé, « Velox Studio » gardé branché : le relais est relancé s'il s'est arrêté (PC
                    // redémarré…). Il ne modifie pas le son : il ne dépend pas de Premium.
                    if (r.Relais && !EnMarche() && Cables().Count > 0) Demarrer();
                    return;
                }
                // Premium arrêté (fin de l'essai, abonnement arrêté, clé retirée) : « Pas boostés » en fait partie. Il était
                // relancé quand même à chaque ouverture de Velox, et la page verrouillée n'offrait aucun moyen de le couper
                if (CouperSansPremium(Licence.Premium, Licence.Illisible, r))
                {
                    string err = Couper(true, CableNomme(Cables()));   // un jeu réglé sur « Velox Studio » garde son son
                    JournalDemarrage.Noter("Premium n'est plus actif : « Pas boostés » coupé" + (err == "" ? ", casque remis par défaut." : " (" + err + ")."));
                    return;
                }
                if (Cables().Count == 0) { Couper(true); return; }
                if (!EnMarche() && Demarrer() != "")
                {
                    // le moteur ne démarre pas : le son partirait dans le câble sans arriver nulle part. Le casque est remis.
                    JournalDemarrage.Erreur("moteur audio", new InvalidOperationException("le moteur ne démarre pas : « Pas boostés » coupé, casque remis par défaut"));
                    Couper(true);
                    return;
                }
                // moteur en marche mais bloqué sur une erreur depuis plus de 20 s : même sécurité. Sauf casque absent
                // (débranché, éteint, casque sans fil en veille) : le moteur l'attend et repart tout seul à son retour
                // (avant, « Pas boostés » était coupé ici et il fallait le rallumer à la main)
                var et = LireEtat();
                if (et.Erreur != "" && !et.Marche && !et.AttenteCasque) { if (erreurDepuis == DateTime.MinValue) erreurDepuis = DateTime.UtcNow; else if ((DateTime.UtcNow - erreurDepuis).TotalSeconds > 20) { erreurDepuis = DateTime.MinValue; Couper(true); } }
                else erreurDepuis = DateTime.MinValue;
            }
            catch (Exception ex) { JournalDemarrage.Erreur("moteur audio (surveillance)", ex); }
        }

        private static DateTime erreurDepuis = DateTime.MinValue;

        /// <summary>« Pas boostés » doit être coupé : il est allumé et Premium n'est plus actif. Jamais quand la licence
        /// n'a pas pu être lue (fichier retenu un instant) : ce ne serait pas une vraie fin de Premium.</summary>
        internal static bool CouperSansPremium(bool premium, bool licenceIllisible, ReglagesMoteurSon r)
        {
            return !premium && !licenceIllisible && r != null && r.Actif;
        }

        /// <summary>(désinstallation) moteur arrêté, sortie par défaut remise.</summary>
        public static void Retirer()
        {
            try { if (Lire().Tourne) Couper(true); } catch { }
            try { if (File.Exists(FichierEtat)) File.Delete(FichierEtat); } catch { }
        }

        // ------------------------------------------------------------------ le moteur lui-même (processus à part)

        private const int AUDCLNT_STREAMFLAGS_EVENTCALLBACK = 0x00040000, AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = unchecked((int)0x80000000),
            AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000, AUDCLNT_BUFFERFLAGS_SILENT = 0x2, AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY = 0x1, CLSCTX_ALL = 0x17;
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        private static readonly Guid IID_IAudioRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
        private static readonly Guid FormatFlottant = new Guid("00000003-0000-0010-8000-00aa00389b71");
        private static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

        /// <summary>
        /// Volume de Windows sur le câble (touches de volume, curseur de la barre des tâches : le câble est la sortie par
        /// défaut) : il baisse le son AVANT Velox. Sans correction, à 30 % de volume le jeu arrive ~20 dB trop bas, rien ne
        /// dépasse le seuil du compresseur, tout est remonté pareil et les pas ne ressortent pas. Velox remonte donc l'entrée
        /// de ce que le volume a retiré (au plus 40 dB), traite au niveau plein, puis remet le volume à la sortie : le
        /// volume de Windows reste le volume d'écoute, sans affaiblir le traitement. Gains (entrée, sortie) pour ce volume.
        /// </summary>
        internal static void CompensationVolume(float db, out float entree, out float sortie)
        {
            if (float.IsNaN(db) || db >= 0) { entree = 1; sortie = 1; return; }
            float d = Math.Max(-40f, db);
            entree = (float)Math.Pow(10, -d / 20.0);
            // le câble a déjà retiré « db » ; +(-d) puis +d : au total on entend exactement « db » (avec db au lieu de d,
            // un volume sous -40 dB était entendu 20 dB plus bas que ce que Windows affiche)
            sortie = (float)Math.Pow(10, d / 20.0);
        }

        private sealed class Flux
        {
            public IMMDevice Appareil; public IAudioClient Client; public IAudioCaptureClient Capture; public IAudioRenderClient Rendu;
            /// <summary>(capture) volume de Windows sur la sortie du câble, et l'appareil qui le porte.</summary>
            public IMMDevice SortieCable; public IAudioEndpointVolume Volume;
            public int Images;
            /// <summary>Réserve visée dans le tampon du casque : agrandie si le son manque, réduite doucement au calme.</summary>
            public ReserveAdaptative Reserve;
            public bool Amorce;
            /// <summary>Remplissage moyen du tampon du casque juste avant d'écrire (images), et le paquet ré-échantillonné.</summary>
            public Remplissage Niveau = new Remplissage();
            public float[] Etire = new float[0];
            /// <summary>(relevé, enregistrement long) tampon du casque trouvé vide (craquement possible), et son jeté faute de
            /// place : comptés depuis l'ouverture.</summary>
            public int Manques, Pertes;
            /// <summary>(casque) câble en 5.1 / 7.1, casque stéréo : Velox réunit les voies lui-même (voir ReunirStereo).</summary>
            public bool EnStereo; public float[] Stereo = new float[0]; public float GainStereo = 1;
            /// <summary>Son 3D pour casque (voir Son3D) et profil voulu en ce moment (0 : coupé, ou aucun jeu en cours).</summary>
            public Son3D Relief; public int Relief3D;
            public void Fermer()
            {
                try { if (Client != null) Client.Stop(); } catch { }
                AudioWindows.Liberer(Capture); AudioWindows.Liberer(Rendu); AudioWindows.Liberer(Client); AudioWindows.Liberer(Appareil);
                AudioWindows.Liberer(Volume); AudioWindows.Liberer(SortieCable);
                Capture = null; Rendu = null; Client = null; Appareil = null; Volume = null; SortieCable = null;
            }
        }

        /// <summary>« --moteur-son » : tourne tant que « Pas boostés » est allumé. Code 0 à l'arrêt normal.</summary>
        public static int Executer()
        {
            if (!Natif.EstWindows) { Console.Out.WriteLine("Windows uniquement."); return 2; }
            bool seul;
            using (var verrou = new Mutex(true, NomVerrou, out seul))
            {
                if (!seul) return 0;   // déjà en marche
                EventWaitHandle arret = null;
                try { arret = new EventWaitHandle(false, EventResetMode.ManualReset, NomArret); } catch { }
                try { Boucle(arret); }
                catch (Exception ex) { JournalDemarrage.Erreur("moteur audio", ex); EcrireEtat(false, 0, 0, false, ex.Message); return 1; }
                finally { try { verrou.ReleaseMutex(); } catch { } if (arret != null) arret.Dispose(); }
            }
            EcrireEtat(false, 0, 0, false, "");
            return 0;
        }

        [DllImport("avrt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr AvSetMmThreadCharacteristicsW(string tache, ref int index);
        [DllImport("avrt.dll", SetLastError = true)]
        private static extern bool AvRevertMmThreadCharacteristics(IntPtr poignee);

        /// <summary>Jeu en cours, cherché par un fil à part (parcourir les processus prend parfois des dizaines de ms : dans le
        /// fil du son, cela ferait des trous).</summary>
        private static volatile string jeuDetecte = "";

        /// <summary>
        /// Fait compiler d'avance (par .NET) le traitement du son, sur un peu de bruit qui n'est joué nulle part. Sans ça, le
        /// tout premier paquet prenait ~20 ms de calcul au lieu de 0,4 : un trou dès l'allumage, et la réserve du casque
        /// grandissait de 4 ms pour toute la session (retard ajouté en plus).
        /// </summary>
        internal static void Prechauffer()
        {
            var t = new float[480 * 2]; var dst = new float[490 * 2];
            uint x = 12345;
            foreach (int style in new[] { CompresseurPas.StyleNet, CompresseurPas.StylePuissant })
            {
                var relais = new RelaisReglage(2, 48000);
                relais.Demarrer(new CompresseurPas(65, 48000, 1, true, style));
                for (int k = 0; k < 12; k++)
                {
                    if (k == 4) relais.Changer(new CompresseurPas(100, 48000, 2, true, style));
                    for (int i = 0; i < t.Length; i++) { x = x * 1664525 + 1013904223; t[i] = ((x >> 8) / 16777216f - 0.5f) * (k % 3 == 0 && i < 96 ? 0.8f : 0.02f); }
                    relais.Traiter(t, 480);
                }
            }
            Reechantillonner(t, 480, 2, dst, 485);
            // son 3D : ses calculs vectoriels ne sont jamais compilés d'avance dans le programme publié. Sans ça, le premier son
            // venu de derrière prenait 3 ms ou plus dans le fil du son, au pire moment
            var t8 = new float[480 * 8]; float gain = 1; var son3D = new Son3D(8, 48000);
            for (int i = 0; i < t8.Length; i++) t8[i] = (i * 7919 % 1000 - 500) / 5000f;
            for (int k = 0; k < 90; k++) { son3D.Choisir(k / 30 % 2 == 0 ? Son3D.Profil1 : Son3D.Coupe); son3D.Traiter(t8, 480, dst, ref gain); }
            for (int k = 0; k < 40; k++) ReunirStereo(t8, 480, 8, dst, 48000, ref gain);
            new Remplissage().Suivre(480, 480, 576, 48000);
        }

        private static void Boucle(EventWaitHandle arret)
        {
            Thread.CurrentThread.Priority = ThreadPriority.Highest;
            // ramasse-miettes de .NET : pas de longue pause « tout arrêté » pendant que le son tourne
            try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
            try { Prechauffer(); } catch { }
            ThreadPool.QueueUserWorkItem(_ => { try { ReecouteMort.Preparer(); } catch (Exception ex) { JournalDemarrage.Erreur("réécouter ma mort (préparation)", ex); } });
            // priorité « audio pro » de Windows (MMCSS) : le fil du son passe devant le reste, même quand le jeu charge le PC
            IntPtr mmcss = IntPtr.Zero;
            try { int idx = 0; mmcss = AvSetMmThreadCharacteristicsW("Pro Audio", ref idx); } catch { }
            var fini = new ManualResetEventSlim(false);
            var chercheur = new Thread(() =>
            {
                while (!fini.IsSet) { try { jeuDetecte = JeuEnCours(); } catch { } fini.Wait(2000); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Velox jeu en cours" };
            chercheur.Start();
            DeplacementJoueur.Demarrer(fini);   // « mes pas plus discrets » : touches de déplacement et manette, lues à part
            // fichiers (réglages écrits par la page, demande de réécoute) lus par un fil à part : un fichier retenu quelques
            // dizaines de ms par l'antivirus faisait déborder la capture du câble (20 ms de réserve) dans le fil du son
            var demandes = new System.Collections.Concurrent.ConcurrentQueue<string>();
            ReglagesMoteurSon reglagesLus = null; var verrouReglages = new object();
            var veilleur = new Thread(() =>
            {
                DateTime vu = DateTime.MinValue; int tour = 0;
                try { vu = File.GetLastWriteTimeUtc(FichierReglages); } catch { }
                while (!fini.IsSet)
                {
                    try
                    {
                        DateTime d = DateTime.MinValue;
                        try { d = File.GetLastWriteTimeUtc(FichierReglages); } catch { }
                        // (fichier retenu un instant par un autre programme : relu au tour suivant, et surtout pas pris
                        // pour « coupé » : le moteur s'arrêtait)
                        if (d != vu) { var nr = LireExact(); if (nr != null) { vu = d; lock (verrouReglages) reglagesLus = nr; } }
                        // relais seul : il joue sur la sortie que tu écoutes, même si tu en as changé depuis (toutes les 2 s ; un
                        // changement d'appareil réécrit les réglages, relus au tour suivant)
                        if (++tour % 20 == 0) SuivreSortieRelais();
                        if (tour % 30 == 5) AccorderCanaux();   // 5.1 / 7.1 : toutes les voies du jeu arrivent (toutes les 3 s)
                        if (File.Exists(FichierReecoute))
                        {
                            // la demande est d'abord mise de côté d'un coup : une nouvelle demande écrite par la page entre la
                            // lecture et l'effacement était effacée sans être lue, et une lecture pendant l'écriture la gênait
                            string dem = "", prise = FichierReecoute + ".prise";
                            try { File.Move(FichierReecoute, prise, true); dem = (FichierPartage.Lire(prise) ?? "").Trim(); } catch { }
                            try { File.Delete(prise); } catch { }
                            if (dem != "") demandes.Enqueue(dem);
                        }
                    }
                    catch { }
                    fini.Wait(100);   // un réglage changé dans la page est pris en 0,1 s au plus (0,3 s avant)
                }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Velox réglages du son" };
            veilleur.Start();
            string etatEnAttente = null; bool ecritureEnCours = false; var verrouEtat = new object();
            IMMDeviceEnumerator e = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            Flux cap = null, ren = null;
            IntPtr format = IntPtr.Zero;
            var evenement = new AutoResetEvent(false);
            var montre = Stopwatch.StartNew();
            long dernierJeu = -10000, dernierEtat = 0, derniereErreur = -10000;
            var r = Lire();
            // moteur de traitement en service ; un nouveau réglage se prépare sur le son récent avant de prendre le relais
            RelaisReglage relais = null; CompresseurPas comp = null, voyantVu = null;
            int canaux = 2, fe = 48000; bool flottant = true; int bits = 32;
            bool jeu = false; string erreur = "", jeuCle = "";
            float[] tampon = new float[0];
            VoiesDuJeu voies = null; string voiesJeu = ""; int voiesNotees = 0;   // ce que le jeu en cours envoie vraiment
            int forceEnCours = -1, armeEnCours = -1, styleEnCours = -1; bool mesPasEnCours = true;
            MemoireReecoute memoire = null;
            // « Réécouter ma mort » : les 30 dernières secondes, mises de côté par une touche (fil à part)
            var veilleurMort = new VeilleurMort(); int fMort = -1, aMort = -1, sMort = -1;
            // réglage automatique (5.38) : quelques extraits du son du jeu, avant traitement, gardés par un fil à part
            var extraits = new PreneurExtraits();
            // enregistrement long avec marqueurs : préparé par un autre fil (dossier, mémoire), puis pris ici
            EnregistrementLong enrLong = null; float[] copieSans = new float[0]; bool jeuNote = false;
            long dernierVolume = -10000; float gainEntree = 1, gainSortie = 1, volumeDb = 0;
            // garde-fou : si le pilote du câble n'appliquait pas le volume de Windows, la compensation dépasserait le niveau
            // plein (un son de jeu ne dépasse pas ~1) : au 3e dépassement net (×2), elle est coupée pour la session
            int depassements = 0; bool sansCompensation = false; long derniereVariation = -10000;
            var suivi = new SuiviPartie();   // « Dernières parties » : jeu, durée, réglage, explosions tenues, retard
            var absence = new RetourCasque.Suivi(); bool casqueAttendu = false;   // casque disparu : attendu, le son repart à son retour
            try
            {
                while (true)
                {
                    if (arret != null && arret.WaitOne(0)) return;   // mise à jour : arrêt demandé par l'installateur
                    long t = montre.ElapsedMilliseconds;
                    // réglages relus quand ils changent (la page les écrit ; le fil « réglages du son » les lit) ; « coupé » : arrêt
                    ReglagesMoteurSon nr = null;
                    lock (verrouReglages) { nr = reglagesLus; reglagesLus = null; }
                    if (nr != null)
                    {
                        if (!nr.Tourne) return;
                        bool appareils = nr.Source != r.Source || nr.Destination != r.Destination;
                        r = nr;
                        if (appareils) { if (cap != null) cap.Fermer(); if (ren != null) ren.Fermer(); cap = null; ren = null; }
                    }
                    // demande de réécoute (fichier écrit par la page) : « go » la lance, « stop » l'arrête
                    string dem;
                    while (demandes.TryDequeue(out dem))
                    {
                        if (memoire == null && dem == "export") ThreadPool.QueueUserWorkItem(_ => EcrireResultatExport("vide"));
                        if (dem == "long-stop") { if (enrLong != null) enrLong.Finir(); else if (nouveauLong != null) { nouveauLong.Finir(); nouveauLong = null; } }
                        else if (dem == "long")
                        {
                            if (enrLong != null || nouveauLong != null) { }
                            else if (cap == null || ren == null || comp == null || (memoire != null && memoire.Phase != 0)) ThreadPool.QueueUserWorkItem(_ => EcrireResultatLong("vide"));
                            else
                            {
                                int ce = canaux, fx = fe, fv = forceEnCours, av = armeEnCours, sv = styleEnCours, lat = derniereLatence; string jc = jeuCle;
                                ThreadPool.QueueUserWorkItem(_ => PreparerLong(ce, fx, fv, av, sv, lat, jc));
                            }
                        }
                        if (memoire != null)
                        {
                            if (dem == "stop") memoire.Arreter();
                            else if (dem == "go") { if (enrLong == null) memoire.Lancer(); }   // la réécoute remplacerait le son enregistré
                            else if (dem == "export")
                            {
                                // copie en mémoire ici (quelques ms) ; les fichiers sont écrits par un autre fil : un disque lent ou
                                // l'antivirus ne doivent pas couper le son du casque
                                float[] sans, avec; int ce = memoire.Canaux, fx = memoire.Frequence;
                                if (!memoire.Copier(out sans, out avec)) ThreadPool.QueueUserWorkItem(_ => EcrireResultatExport("vide"));
                                else ThreadPool.QueueUserWorkItem(_ =>
                                {
                                    try { string pf = PrefixeExport(); MemoireReecoute.EcrireWav(pf + "-sans.wav", sans, ce, fx); MemoireReecoute.EcrireWav(pf + "-avec.wav", avec, ce, fx); EcrireResultatExport("ok|" + pf); }
                                    catch (Exception ex) { JournalDemarrage.Erreur("enregistrement du son pour analyse", ex); EcrireResultatExport("erreur|" + ex.Message); }
                                });
                            }
                        }
                    }
                    if (t - dernierJeu >= 250)
                    {
                        dernierJeu = t;
                        jeuCle = jeuDetecte;
                        jeu = jeuCle != "";
                        if (forceEnCours != fMort || armeEnCours != aMort || styleEnCours != sMort) { fMort = forceEnCours; aMort = armeEnCours; sMort = styleEnCours; veilleurMort.Reglage(fMort < 0 ? "" : DecrireReglage(fMort, aMort, sMort)); }
                        veilleurMort.Suivre(r.GardeLesMorts && cap != null, r.ToucheMort, jeuCle, canaux, fe);
                        extraits.Suivre(r.Actif && cap != null, jeuCle, canaux, fe);
                    }
                    if (enrLong == null && nouveauLong != null)
                    {
                        var nl = nouveauLong; nouveauLong = null;
                        if (cap != null && ren != null && nl.Canaux == canaux && nl.Frequence == fe)
                        {
                            enrLong = nl; jeuNote = r.Traite(jeu);
                            var touches = new Thread(() => SurveillerTouches(nl)) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Velox marqueurs" };
                            touches.Start();
                        }
                        else nl.Finir();   // appareil changé entre-temps : fichiers vides fermés
                    }
                    if (enrLong != null)
                    {
                        bool j2 = r.Traite(jeu);
                        if (j2 != jeuNote) { jeuNote = j2; enrLong.Noter(j2 ? "jeu en cours (Velox agit)" : "hors jeu (son tel quel)"); }
                        if (enrLong.Fini) enrLong = null;   // le fil d'écriture finit seul et donne le résultat
                    }
                    // réglages effectifs : ceux retenus pour le jeu en cours (« un réglage par jeu »), sinon les réglages généraux
                    if (cap != null && ren != null)
                    {
                        int fv, av, sv; bool mpv; r.Effectifs(jeuCle, out fv, out av, out sv, out mpv);
                        mesPasEnCours = mpv;
                        if (relais != null && (fv != forceEnCours || av != armeEnCours || sv != styleEnCours))
                        {
                            // réglage changé (ou réglage propre au jeu qui démarre) : le nouveau moteur se prépare d'abord sur
                            // la dernière demi-seconde du son, puis prend le relais en fondu sur 30 ms (branché « à froid », il
                            // remontait le fond de +9 à +14 dB pendant ~0,1 s : un à-coup de volume à chaque changement)
                            relais.Changer(new CompresseurPas(fv, fe, av, true, sv)); forceEnCours = fv; armeEnCours = av; styleEnCours = sv;
                            if (enrLong != null) enrLong.Noter("réglage : " + DecrireReglage(fv, av, sv));
                        }
                    }
                    if (relais != null)
                    {
                        relais.MelangeCible = r.Traite(jeu) ? 1 : 0;
                        DeplacementJoueur.Definir(r.TouchesPas);   // touches choisies par le joueur (sans effet si inchangées)
                        relais.JoueurBouge = mesPasEnCours && DeplacementJoueur.Bouge;
                    }
                    comp = relais != null ? relais.Actuel : null;
                    if (jeuCle != voiesJeu || (voies != null && voies.Canaux != canaux)) { voies = null; voiesNotees = 0; voiesJeu = jeuCle; }
                    if (voies != null && voies.Etat != voiesNotees)
                    {
                        voiesNotees = voies.Etat;
                        string dit = "Moteur audio : " + jeuCle + (voiesNotees == 1 ? " joue aussi sur les côtés ou derrière" : " ne joue que devant") + " (dB : " + voies.Niveaux() + ").";
                        ThreadPool.QueueUserWorkItem(_ => JournalDemarrage.Noter(dit));   // fichier : jamais dans le fil du son
                    }
                    if (ren != null) ren.Relief3D = r.Traite(jeu) && voies != null && voies.Etat == 1 ? r.Son3D : Son3D.Coupe;   // musique, vidéos et jeu qui ne joue que devant : rien ne change (le 3D n'y ferait que changer le timbre)
                    // ouverture (ou réouverture après une erreur, une seconde plus tard)
                    if ((cap == null || ren == null) && t - derniereErreur >= 1000)
                    {
                        if (cap != null) cap.Fermer(); if (ren != null) ren.Fermer(); cap = null; ren = null;
                        if (format != IntPtr.Zero) { Marshal.FreeCoTaskMem(format); format = IntPtr.Zero; }
                        // volume de Windows relu pour la sortie qui s'ouvre : les gains de la précédente ne valent plus
                        gainEntree = 1; gainSortie = 1; volumeDb = 0; dernierVolume = -10000; depassements = 0;
                        erreur = Ouvrir(e, r, evenement, out cap, out ren, out format, out canaux, out fe, out flottant, out bits);
                        if (erreur != "")
                        {
                            derniereErreur = t; if (cap != null) cap.Fermer(); if (ren != null) ren.Fermer(); cap = null; ren = null;
                            string destAvant = r.Destination;
                            if (!SuivreAbsence(absence, r)) return;   // une autre sortie choisie pendant l'absence : coupé
                            if (absence.Absent || r.Destination != destAvant) { erreur = RetourCasque.Message; casqueAttendu = true; }
                        }
                        else
                        {
                            if (casqueAttendu)
                            {
                                // casque revenu : le son repart dessus, mêmes réglages. Si Windows lui a donné la sortie par
                                // défaut, le câble la reprend (par un autre fil : ça lance un petit processus)
                                casqueAttendu = false; absence.Absent = false;
                                JournalDemarrage.Noter("Moteur audio : casque revenu, « Pas boostés » reparti tout seul.");
                                string source = r.Source;
                                if (r.Actif) ThreadPool.QueueUserWorkItem(_ => RemettreCableSiBesoin(source));
                            }
                            int fv, av, sv; bool mpv; r.Effectifs(jeuCle, out fv, out av, out sv, out mpv);
                            if (relais == null || relais.Canaux != canaux || relais.Frequence != fe) relais = new RelaisReglage(canaux, fe);
                            relais.Demarrer(comp = new CompresseurPas(fv, fe, av, true, sv)); forceEnCours = fv; armeEnCours = av; styleEnCours = sv; mesPasEnCours = mpv;
                            relais.MelangeCible = r.Traite(jeu) ? 1 : 0;
                            relais.JoueurBouge = mpv && DeplacementJoueur.Bouge;
                            if (memoire == null || memoire.Canaux != canaux || memoire.Frequence != fe) memoire = new MemoireReecoute(canaux, fe, 10);
                            if (enrLong != null && (enrLong.Canaux != canaux || enrLong.Frequence != fe)) { enrLong.Finir(); enrLong = null; }
                            else if (enrLong != null) enrLong.Noter("appareil rouvert");
                        }
                    }
                    if (t - dernierEtat >= 500)
                    {
                        dernierEtat = t;
                        int lat = 0;
                        try { int pad; if (ren != null && ren.Client.GetCurrentPadding(out pad) == 0) lat = (int)(1000.0 * pad / fe) + 10 + (comp != null ? 2 : 0); } catch { }
                        derniereLatence = lat;
                        double red = comp != null ? comp.ReductionMax : 0; if (comp != null) comp.ReductionMax = 0;
                        double redA = comp != null ? comp.ReductionArmeMax : 0; if (comp != null) comp.ReductionArmeMax = 0;
                        var finie = suivi.Relever(DateTime.Now, r.Actif ? jeuCle : "", styleEnCours, forceEnCours, red, lat);
                        if (finie != null) ThreadPool.QueueUserWorkItem(_ => NoterPartie(finie));   // fichier : jamais dans le fil du son
                        // écrit par un fil à part (un fichier peut être retenu quelques ms par l'antivirus : pas dans le fil du son)
                        string ligne = LigneEtat(cap != null && ren != null, lat, red, r.Traite(jeu), erreur, cap != null ? canaux : 0, redA,
                            memoire != null ? memoire.Phase : 0, memoire != null ? memoire.SecondesRestantes : 0, memoire != null ? memoire.Secondes : 0, jeuCle,
                            enrLong != null ? enrLong.Secondes : 0, enrLong != null ? enrLong.SecondesMax : (nouveauLong != null ? nouveauLong.SecondesMax : 0),
                            enrLong != null ? enrLong.Tics : 0, enrLong != null ? enrLong.Ennemis : 0, absence.Absent && (cap == null || ren == null), ren != null && canaux > 2 && !ren.EnStereo ? 3 : voies != null ? voies.Etat : 0);
                        lock (verrouEtat)
                        {
                            etatEnAttente = ligne;
                            if (!ecritureEnCours)
                            {
                                ecritureEnCours = true;
                                ThreadPool.QueueUserWorkItem(_ =>
                                {
                                    while (true)
                                    {
                                        string a;
                                        lock (verrouEtat) { a = etatEnAttente; etatEnAttente = null; if (a == null) { ecritureEnCours = false; return; } }
                                        EcrireLigneEtat(a);
                                    }
                                });
                            }
                        }
                    }
                    if (cap == null || ren == null) { Thread.Sleep(100); continue; }
                    if (t - dernierVolume >= 250 && cap.Volume != null && !sansCompensation)
                    {
                        dernierVolume = t;
                        try
                        {
                            float db;
                            if (cap.Volume.GetMasterVolumeLevel(out db) == 0)
                            {
                                // volume qui vient de changer : le son déjà en route a été produit à l'ancien volume (un dépassement
                                // passager est normal) ; le garde-fou ne compte que quand le volume est stable depuis 500 ms
                                if (Math.Abs(db - volumeDb) > 0.5f) { derniereVariation = t; depassements = 0; }
                                volumeDb = db; CompensationVolume(db, out gainEntree, out gainSortie);
                            }
                        }
                        catch { gainEntree = 1; gainSortie = 1; }
                    }
                    evenement.WaitOne(100);
                    try
                    {
                        int paquet;
                        while ((paquet = PaquetSuivant(cap.Capture)) > 0)
                        {
                            IntPtr donnees; int images, drapeaux; long p1, p2;
                            int hr = cap.Capture.GetBuffer(out donnees, out images, out drapeaux, out p1, out p2);
                            if (hr != 0) throw new InvalidOperationException("capture (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ")");
                            int n = images * canaux;
                            if (tampon.Length < n) tampon = new float[n];
                            if (enrLong != null && (drapeaux & AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY) != 0) enrLong.Noter("trou capture");
                            // paquet « silencieux » : ses données ne comptent pas (avant, elles étaient copiées quand même ; et
                            // pendant un enregistrement long, un paquet après un trou n'était pas copié du tout : le paquet
                            // d'avant était rejoué, un petit accroc)
                            if ((drapeaux & AUDCLNT_BUFFERFLAGS_SILENT) != 0) Array.Clear(tampon, 0, n);
                            else if (flottant) Marshal.Copy(donnees, tampon, 0, n);
                            else for (int i = 0; i < n; i++) tampon[i] = Marshal.ReadInt16(donnees, i * 2) / 32768f;
                            cap.Capture.ReleaseBuffer(images);
                            if (gainEntree != 1)
                            {
                                float crete = 0;
                                for (int i = 0; i < n; i++) { tampon[i] *= gainEntree; float a = Math.Abs(tampon[i]); if (a > crete) crete = a; }   // le volume de Windows retiré
                                if (crete > 2f && montre.ElapsedMilliseconds - derniereVariation > 500 && ++depassements >= 3)
                                {
                                    sansCompensation = true; ThreadPool.QueueUserWorkItem(_ => JournalDemarrage.Noter("Moteur audio : le pilote du câble n'applique pas le volume de Windows, compensation coupée."));
                                    for (int i = 0; i < n; i++) tampon[i] /= gainEntree;
                                    gainEntree = 1; gainSortie = 1;
                                }
                            }
                            if (jeu && jeuCle != "" && canaux > 2) { if (voies == null || voies.Canaux != canaux) voies = new VoiesDuJeu(canaux, fe); voies.Suivre(tampon, images); }
                            AnneauMort am = null;
                            if (memoire == null || memoire.Phase == 0)
                            {
                                if (memoire != null) memoire.GarderSec(tampon, images);
                                am = veilleurMort.Anneau(canaux, fe);
                                if (am != null) am.GarderSans(tampon, images);
                                extraits.Garder(tampon, images, canaux, fe);
                                if (enrLong != null) { if (copieSans.Length < n) copieSans = new float[n]; Array.Copy(tampon, copieSans, n); }
                                relais.Traiter(tampon, images);
                                comp = relais.Actuel;
                                // voyant des pas de l'overlay : côté des pas remontés dans ce paquet (un nouveau réglage
                                // s'est préparé sur le son d'avant : ce qu'il a relevé alors n'est pas montré)
                                if (comp != voyantVu) { if (comp != null) Array.Clear(comp.PasParCote, 0, 3); voyantVu = comp; }
                                else if (comp != null) VoyantPas.Publier(comp.PasParCote, comp.SeuilVoyant);
                                if (memoire != null) memoire.GarderTraite(tampon, images);
                                if (enrLong != null) enrLong.Ajouter(copieSans, tampon, images);
                            }
                            else { relais.Garder(tampon, images); memoire.Remplir(tampon, images); }   // réécoute : le son du jeu est remplacé par l'enregistrement
                            OndeSon.Publier(tampon, images, canaux, fe);   // pour le relief du Studio son (rien si personne ne le regarde)
                            if (am != null) am.GarderVoies(tampon, images);
                            if (gainSortie != 1) for (int i = 0; i < n; i++) tampon[i] *= gainSortie;   // et remis : c'est le volume d'écoute
                            int manques = ren.Manques, pertes = ren.Pertes;
                            Jouer(ren, tampon, images, canaux, fe, flottant);
                            // la mort gardée est ce que le casque vient de recevoir, son 3D compris (volume d'écoute retiré)
                            if (am != null)
                            {
                                veilleurMort.Relief = ren.EnStereo && ren.Relief != null ? ren.Relief3D : Son3D.Coupe;
                                if (ren.EnStereo && gainSortie > 0.01f) am.GarderEcoute(ren.Stereo, images, 0.5f / gainSortie); else am.GarderAvec(tampon, images, gainSortie > 0.01f ? 1 / gainSortie : 1);
                            }
                            if (enrLong != null)
                            {
                                if (ren.Manques != manques) enrLong.Noter("manque casque");
                                if (ren.Pertes != pertes) enrLong.Noter("son perdu casque");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        erreur = "Son interrompu (appareil débranché ?) : " + ex.Message;
                        derniereErreur = montre.ElapsedMilliseconds;
                        cap.Fermer(); ren.Fermer(); cap = null; ren = null;
                    }
                }
            }
            finally
            {
                fini.Set();
                extraits.Arreter();
                veilleurMort.Arreter();   // une mort en attente est écrite avant de quitter
                // enregistrement long en cours : les fichiers sont fermés proprement avant de quitter
                if (enrLong != null) { enrLong.Finir(); enrLong.Attendre(3000); }
                try { NoterPartie(suivi.Finir(DateTime.Now)); } catch { }   // moteur arrêté en pleine partie
                if (cap != null) cap.Fermer(); if (ren != null) ren.Fermer();
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                AudioWindows.Liberer(e);
                evenement.Dispose();
                if (mmcss != IntPtr.Zero) { try { AvRevertMmThreadCharacteristics(mmcss); } catch { } }
                // dernière écriture de l'état en attente, avant celle de l'arrêt (sinon elle pourrait passer après)
                for (int i = 0; i < 40; i++) { lock (verrouEtat) { if (!ecritureEnCours) break; } Thread.Sleep(25); }
            }
        }

        /// <summary>
        /// Écrit le son traité sur le casque. Réserve visée : 12 ms dans le tampon du casque au départ (le retard ajouté
        /// est surtout là). Si le tampon se vide (PC chargé : un craquement), la réserve grandit de 4 ms, jusqu'à 40 ms au
        /// plus : chaque PC trouve ainsi le plus petit retard sans craquements. Au calme, elle redescend (voir
        /// ReserveAdaptative). Les horloges du câble et du casque ne
        /// battent jamais exactement au même rythme : le remplissage MOYEN du tampon est suivi, et s'il s'écarte de la
        /// réserve, chaque paquet est très légèrement accéléré ou ralenti (1 à 2 %, inaudible) jusqu'à y revenir. Avant, le
        /// surplus était sauté d'un coup dès qu'un paquet trouvait le tampon trop plein : avec une carte son qui ne prend
        /// pas le son au même instant que le câble le donne (GoXLR, carte USB), ça arrivait sans arrêt et chaque saut
        /// s'entendait comme un « tic ».
        /// </summary>
        private static void Jouer(Flux ren, float[] t, int images, int canaux, int fe, bool flottant)
        {
            if (ren.EnStereo)
            {
                if (ren.Stereo.Length < 2 * images) ren.Stereo = new float[2 * images + 128];
                if (ren.Relief != null) ren.Relief.Choisir(ren.Relief3D);
                if (ren.Relief != null && ren.Relief.Agit) ren.Relief.Traiter(t, images, ren.Stereo, ref ren.GainStereo);
                else ReunirStereo(t, images, canaux, ren.Stereo, fe, ref ren.GainStereo);
                t = ren.Stereo; canaux = 2;
            }
            int pad;
            if (ren.Client.GetCurrentPadding(out pad) != 0) throw new InvalidOperationException("casque indisponible");
            if (ren.Reserve == null) ren.Reserve = new ReserveAdaptative(fe);
            if (pad == 0)
            {
                // tampon vide : après le tout premier paquet, c'est un manque (craquement) ; la réserve grandit
                if (ren.Amorce) { ren.Reserve.Manque(); ren.Manques++; }
                ren.Amorce = true;
                int silence = Math.Min(ren.Images, ren.Reserve.Images);
                EcrireRendu(ren, null, silence, canaux, flottant, 0);
                pad = silence;
            }
            else ren.Reserve.Suivre(pad, images);
            int sortie = ren.Niveau.Suivre(pad, images, ren.Reserve.Images, fe);
            float[] src = t;
            if (sortie != images)
            {
                if (ren.Etire.Length < sortie * canaux) ren.Etire = new float[sortie * canaux + 64 * canaux];
                Reechantillonner(t, images, canaux, ren.Etire, sortie);
                src = ren.Etire;
            }
            if (ren.Client.GetCurrentPadding(out pad) != 0) throw new InvalidOperationException("casque indisponible");
            int restant = Math.Min(sortie, ren.Images - pad);   // tampon plein (80 ms) : seul cas où du son est encore perdu
            if (restant < sortie) ren.Pertes++;
            if (restant > 0) EcrireRendu(ren, src, restant, canaux, flottant, 0);
        }

        /// <summary>
        /// Réserve du casque (images) : 12 ms au départ, +4 ms à chaque manque (40 ms au plus). Avant, elle ne redescendait
        /// jamais : un seul moment chargé (chargement d'une carte) laissait du retard pour toute la partie. Maintenant, après
        /// une minute sans manque où le tampon n'est jamais passé sous MargeMs, elle rend 2 ms. Ce creux relevé dit que ces
        /// 2 ms n'ont servi à rien : les retirer n'aurait fait manquer aucun son. Si un manque suit quand même une baisse,
        /// l'attente double (jusqu'à 16 min) : jamais de va-et-vient qui craque.
        /// </summary>
        internal sealed class ReserveAdaptative
        {
            public const int DepartMs = 12, MaxMs = 40, HausseMs = 4, BaisseMs = 2, MargeMs = 6, AttenteS = 60, AttenteMaxS = 960;
            private readonly int fe;
            private long depuis; private int creux = int.MaxValue; private bool vientDeBaisser;
            /// <summary>Réserve visée, en images.</summary>
            public int Images { get; private set; }
            /// <summary>Durée de calme demandée avant la prochaine baisse (secondes).</summary>
            public int Attente { get; private set; }

            public ReserveAdaptative(int frequence) { fe = frequence; Images = fe * DepartMs / 1000; Attente = AttenteS; }

            /// <summary>Le tampon s'est vidé (craquement).</summary>
            public void Manque()
            {
                Images = Math.Min(fe * MaxMs / 1000, Images + fe * HausseMs / 1000);
                if (vientDeBaisser) Attente = Math.Min(AttenteMaxS, Attente * 2);
                vientDeBaisser = false; depuis = 0; creux = int.MaxValue;
            }

            /// <summary>Un paquet va être écrit, le tampon contient encore « pad » images.</summary>
            public void Suivre(int pad, int images)
            {
                if (pad < creux) creux = pad;
                depuis += images;
                if (depuis < (long)Attente * fe) return;
                int depart = fe * DepartMs / 1000;
                vientDeBaisser = Images > depart && creux >= fe * MargeMs / 1000;
                if (vientDeBaisser) Images = Math.Max(depart, Images - fe * BaisseMs / 1000);
                depuis = 0; creux = int.MaxValue;
            }
        }

        /// <summary>
        /// Suivi du remplissage du tampon du casque. Le casque prend le son par paquets (10 ms en général) à son propre
        /// rythme : juste avant d'écrire, le tampon paraît tantôt plein d'un paquet de plus, tantôt d'un de moins. Seule la
        /// moyenne (sur ~0,3 s) dit si les horloges dérivent. Renvoie le nombre d'images à écrire pour ce paquet.
        /// </summary>
        internal sealed class Remplissage
        {
            public double Moyenne = -1;

            public int Suivre(int pad, int images, int reserve, int fe)
            {
                if (images <= 1) return images;
                double a = Math.Min(1.0, images / (0.3 * fe));
                Moyenne = Moyenne < 0 ? pad : Moyenne + a * (pad - Moyenne);
                double ecart = Moyenne - reserve, zone = fe * 6 / 1000.0;
                if (Math.Abs(ecart) <= zone) return images;
                // 1 % (≈ 17 cents, inaudible sur un bruit de jeu), 2 % si l'écart dépasse 18 ms (après un manque)
                int k = Math.Max(1, (int)Math.Round(images * (Math.Abs(ecart) > 3 * zone ? 0.02 : 0.01)));
                return ecart > 0 ? images - k : images + k;
            }
        }

        /// <summary>
        /// Ré-échantillonne un paquet de « images » images en « sortie » images (interpolation cubique de Catmull-Rom).
        /// La première et la dernière image restent les mêmes : aucun saut avec le paquet d'avant ni celui d'après.
        /// </summary>
        internal static void Reechantillonner(float[] src, int images, int canaux, float[] dst, int sortie)
        {
            if (sortie <= 0) return;
            if (images <= 1 || sortie == 1)
            {
                for (int j = 0; j < sortie; j++) for (int c = 0; c < canaux; c++) dst[j * canaux + c] = images > 0 ? src[c] : 0;
                return;
            }
            double pas = (images - 1) / (double)(sortie - 1);
            for (int j = 0; j < sortie; j++)
            {
                double x = j * pas;
                int i = Math.Min(images - 2, (int)x);
                double f = x - i;
                int i0 = Math.Max(0, i - 1), i2 = i + 1, i3 = Math.Min(images - 1, i + 2);
                for (int c = 0; c < canaux; c++)
                {
                    double p0 = src[i0 * canaux + c], p1 = src[i * canaux + c], p2 = src[i2 * canaux + c], p3 = src[i3 * canaux + c];
                    dst[j * canaux + c] = (float)(p1 + 0.5 * f * (p2 - p0 + f * (2 * p0 - 5 * p1 + 4 * p2 - p3 + f * (3 * (p1 - p2) + p3 - p0))));
                }
            }
        }

        private static void EcrireRendu(Flux ren, float[] t, int images, int canaux, bool flottant, int debut)
        {
            IntPtr dest;
            int hr = ren.Rendu.GetBuffer(images, out dest);
            if (hr != 0) throw new InvalidOperationException("rendu (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ")");
            if (t == null) { ren.Rendu.ReleaseBuffer(images, AUDCLNT_BUFFERFLAGS_SILENT); return; }
            int n = images * canaux;
            if (flottant) Marshal.Copy(t, debut * canaux, dest, n);
            else for (int i = 0; i < n; i++) Marshal.WriteInt16(dest, i * 2, (short)Math.Round(Math.Max(-1, Math.Min(1, t[debut * canaux + i])) * 32767));
            ren.Rendu.ReleaseBuffer(images, 0);
        }

        /// <summary>
        /// (son pas ouvert) Le casque est-il absent ? Si oui, il est attendu : rien n'est coupé. Revenu sous un autre
        /// identifiant (autre port USB) : il devient la destination. Une autre sortie choisie par défaut pendant l'absence
        /// (les haut-parleurs…) : « Pas boostés » est coupé (réglages notés « coupé ») et le moteur doit s'arrêter : faux.
        /// </summary>
        private static bool SuivreAbsence(RetourCasque.Suivi absence, ReglagesMoteurSon r)
        {
            try
            {
                var sorties = AudioWindows.Lister();
                bool avant = absence.Absent;
                var cables = Cables(sorties).Select(c => c.Sortie).ToList();
                string nouveau, dest = r.Destination;
                var action = absence.Tour(dest, () => AudioJeu.NomSortie(AudioWindows.GuidDe(dest)), sorties, cables, AudioWindows.ParDefaut(), out nouveau);
                if (absence.Absent && !avant) JournalDemarrage.Noter("Moteur audio : casque absent (" + (absence.NomCasque != "" ? absence.NomCasque : "sans nom") + "), attendu.");
                if (action == RetourCasque.Action.Adopter)
                {
                    var f = LireExact();
                    if (f == null || !f.Tourne) { absence.Absent = true; return true; }   // illisible un instant : vu au tour suivant
                    f.Destination = nouveau;
                    Ecrire(f);
                    r.Destination = nouveau;
                    JournalDemarrage.Noter("Moteur audio : casque revenu sous un autre identifiant (autre port ?), repris.");
                }
                else if (action == RetourCasque.Action.Abandonner)
                {
                    var f = LireExact();
                    if (f == null) return true;
                    if (!f.Actif && f.Relais) return true;   // relais seul : il suit la sortie choisie (SuivreSortieRelais)
                    f.Actif = false; f.Relais = CableNomme(Cables(sorties));
                    Ecrire(f);
                    JournalDemarrage.Noter("Moteur audio : une autre sortie a été choisie pendant l'absence du casque, « Pas boostés » coupé.");
                    if (f.Relais) { r.Actif = false; r.Relais = true; return true; }   // le jeu réglé sur « Velox Studio » garde son son
                    return false;
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("moteur audio (casque absent)", ex); }
            return true;
        }

        /// <summary>(relais seul) La sortie écoutée a changé depuis que « Pas boostés » est coupé : le relais joue dessus.</summary>
        private static void SuivreSortieRelais()
        {
            var r = LireExact();
            if (r == null || r.Actif || !r.Relais) return;
            var sorties = AudioWindows.Lister();
            string voulue = RetourCasque.SortieDuRelais(r.Destination, AudioWindows.ParDefaut(), sorties.Select(x => x.Id).ToList(),
                sorties.Where(x => EstCable(x.Nom)).Select(x => x.Id).ToList(), AudioWindows.EstEcran, EstVirtuelle(sorties));
            if (voulue == r.Destination) return;
            // relu juste avant d'écrire : « Pas boostés » a pu être rallumé pendant ce relevé
            r = LireExact();
            if (r == null || r.Actif || !r.Relais) return;
            r.Destination = voulue;
            Ecrire(r);
            JournalDemarrage.Noter("Velox Studio : le relais suit ta nouvelle sortie (" + AudioJeu.NomSortie(AudioWindows.GuidDe(voulue)) + ").");
        }

        /// <summary>Au retour du casque : si une autre sortie que le câble est devenue la sortie par défaut (Windows la donne
        /// parfois au casque revenu), le câble la reprend.</summary>
        private static void RemettreCableSiBesoin(string source)
        {
            try
            {
                var sorties = AudioWindows.Lister();
                var cables = Cables(sorties);
                if (cables.Count == 0) return;
                if (!RetourCasque.RemettreCable(AudioWindows.ParDefaut(), cables.Select(c => c.Sortie).ToList())) return;
                var cable = cables.FirstOrDefault(c => c.Entree == source) ?? cables[0];
                string err = AudioWindows.DefinirParDefaut(cable.Sortie);
                if (err != "") JournalDemarrage.Noter("Moteur audio : câble pas remis par défaut au retour du casque : " + err);
            }
            catch (Exception ex) { JournalDemarrage.Erreur("moteur audio (retour du casque)", ex); }
        }

        /// <summary>Ouvre la capture du câble (mode partagé, à l'évènement) et la lecture sur le casque, au même format
        /// (Windows convertit fréquence et canaux pour le casque). "" si c'est fait.</summary>
        private static string Ouvrir(IMMDeviceEnumerator e, ReglagesMoteurSon r, AutoResetEvent evenement, out Flux cap, out Flux ren,
            out IntPtr format, out int canaux, out int fe, out bool flottant, out int bits)
        {
            cap = new Flux(); ren = new Flux(); format = IntPtr.Zero; canaux = 2; fe = 48000; flottant = true; bits = 32;
            if (r.Source == "" || r.Destination == "") return "Câble ou casque non choisi.";
            object o; Guid iid;
            if (e.GetDevice(r.Source, out cap.Appareil) != 0 || cap.Appareil == null) return "Le câble virtuel n'est plus là.";
            if (e.GetDevice(r.Destination, out ren.Appareil) != 0 || ren.Appareil == null) return "Le casque n'est plus branché.";
            iid = IID_IAudioClient;
            if (cap.Appareil.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || !(o is IAudioClient)) return "Capture du câble impossible.";
            cap.Client = (IAudioClient)o;
            iid = IID_IAudioClient;
            if (ren.Appareil.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || !(o is IAudioClient)) return "Lecture sur le casque impossible.";
            ren.Client = (IAudioClient)o;
            if (cap.Client.GetMixFormat(out format) != 0 || format == IntPtr.Zero) return "Format du câble illisible.";
            int tag = Marshal.ReadInt16(format, 0) & 0xFFFF;
            canaux = Marshal.ReadInt16(format, 2); fe = Marshal.ReadInt32(format, 4); bits = Marshal.ReadInt16(format, 14);
            flottant = tag == 3;
            if (tag == 0xFFFE && Marshal.ReadInt16(format, 16) >= 22) { var g = new byte[16]; Marshal.Copy(format + 24, g, 0, 16); flottant = new Guid(g) == FormatFlottant; }
            if (canaux < 1 || canaux > 16 || fe < 8000 || (flottant ? bits != 32 : bits != 16)) return "Format du câble non pris en charge (règle-le sur « 16 bits, 48000 Hz » dans les propriétés de CABLE Output).";
            // capture : tampon de 20 ms, réveil à chaque paquet
            if (cap.Client.Initialize(0, AUDCLNT_STREAMFLAGS_EVENTCALLBACK, 200000, 0, format, IntPtr.Zero) != 0) return "Windows refuse la capture du câble.";
            if (cap.Client.SetEventHandle(evenement.SafeWaitHandle.DangerousGetHandle()) != 0) return "Windows refuse la capture du câble.";
            iid = IID_IAudioCaptureClient;
            if (cap.Client.GetService(ref iid, out o) != 0 || !(o is IAudioCaptureClient)) return "Capture du câble impossible.";
            cap.Capture = (IAudioCaptureClient)o;
            // casque : même format que le câble, Windows convertit la fréquence ; tampon de 80 ms. Les voies d'un 7.1 vers un
            // casque stéréo, c'est Velox qui les réunit : Windows baisse tout de 13 dB et brouille la gauche et la droite
            ren.EnStereo = canaux > 2 && CanauxDuClient(ren.Client) == 2;
            IntPtr formatCasque = ren.EnStereo ? FormatEtendu(2, fe, bits, bits, flottant ? FormatFlottant : FormatEntier) : format;
            int hr = ren.Client.Initialize(0, AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 800000, 0, formatCasque, IntPtr.Zero);
            if (ren.EnStereo) Marshal.FreeCoTaskMem(formatCasque);
            if (ren.EnStereo && Son3D.Possible(canaux)) ren.Relief = new Son3D(canaux, fe);   // prêt d'avance : ses filtres prennent quelques ms à 96 kHz
            if (hr != 0) return "Windows refuse la lecture sur le casque (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ").";
            if (ren.Client.GetBufferSize(out ren.Images) != 0 || ren.Images <= 0) return "Lecture sur le casque impossible.";
            iid = IID_IAudioRenderClient;
            if (ren.Client.GetService(ref iid, out o) != 0 || !(o is IAudioRenderClient)) return "Lecture sur le casque impossible.";
            ren.Rendu = (IAudioRenderClient)o;
            if (ren.Client.Start() != 0 || cap.Client.Start() != 0) return "Le son n'a pas pu démarrer.";
            // volume de Windows sur la sortie du câble (compensé par le moteur) ; sans lui, le traitement se fait tel quel
            try
            {
                // câble à deux sorties : celle que Windows utilise, dont les touches de volume changent le niveau
                var c = SortieUtilisee(Cables(), r.Source, AudioWindows.ParDefaut());
                if (c != null && e.GetDevice(c.Sortie, out cap.SortieCable) == 0 && cap.SortieCable != null)
                {
                    iid = IID_IAudioEndpointVolume;
                    if (cap.SortieCable.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) == 0 && o is IAudioEndpointVolume v) cap.Volume = v;
                }
            }
            catch { }
            return "";
        }

        /// <summary>Enregistrement long préparé par un autre fil, pris par le fil du son à son prochain tour.</summary>
        private static volatile EnregistrementLong nouveauLong;
        private static volatile int derniereLatence;
        /// <summary>Durée de l'enregistrement long (secondes).</summary>
        internal const int DureeLong = 300;

        private static void PreparerLong(int canaux, int fe, int force, int arme, int style, int latence, string jeuCle)
        {
            try
            {
                string pf = PrefixeExport();
                string dossier = Path.Combine(Path.GetDirectoryName(pf), "Velox-long-" + Path.GetFileName(pf).Substring("Velox-son-".Length));
                var enr = new EnregistrementLong(dossier, canaux, fe, DureeLong);
                enr.Contexte = "Réglage au début : " + DecrireReglage(force, arme, style) + "\r\nRetard du casque : " + latence + " ms"
                    + (jeuCle != "" ? "\r\nJeu : " + jeuCle : "");
                enr.QuandFini = res => EcrireResultatLong(res.StartsWith("ok|", StringComparison.Ordinal) ? res + "|" + enr.Tics + "|" + enr.Ennemis : res);
                nouveauLong = enr;
            }
            catch (Exception ex) { JournalDemarrage.Erreur("enregistrement long", ex); EcrireResultatLong("erreur|" + ex.Message.Replace('|', ' ')); }
        }

        internal static string DecrireReglage(int force, int arme, int style)
        {
            string nom = "";
            foreach (var n in Niveaux) if (n.Item2 == force) nom = n.Item1;
            return (style == 1 ? "Puissant" : "Net") + " " + (nom != "" ? nom : force.ToString(CultureInfo.InvariantCulture)) + " (force " + force.ToString(CultureInfo.InvariantCulture)
                + "), ton arme " + arme.ToString(CultureInfo.InvariantCulture);
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int touche);

        /// <summary>
        /// Touches des marqueurs, lues 200 fois par seconde tant que l'enregistrement long tourne : F9 = « tic », F10 =
        /// « ennemi raté ». La touche est seulement lue (pas prise) : elle marche en plein jeu, et le jeu la reçoit aussi.
        /// </summary>
        private static void SurveillerTouches(EnregistrementLong enr)
        {
            bool a9 = true, a10 = true;   // touche déjà enfoncée au départ : pas comptée
            while (!enr.Fini)
            {
                try
                {
                    bool b9 = (GetAsyncKeyState(0x78) & 0x8000) != 0, b10 = (GetAsyncKeyState(0x79) & 0x8000) != 0;
                    if (b9 && !a9) enr.Noter("tic");
                    if (b10 && !a10) enr.Noter("ennemi");
                    a9 = b9; a10 = b10;
                }
                catch { return; }
                Thread.Sleep(5);
            }
        }

        private static void EcrireResultatLong(string texte)
        {
            try { string tmp = FichierLong + ".tmp"; File.WriteAllText(tmp, texte); File.Move(tmp, FichierLong, true); } catch { }
        }

        private static void EcrireResultatExport(string texte)
        {
            try { string tmp = FichierExport + ".tmp"; File.WriteAllText(tmp, texte); File.Move(tmp, FichierExport, true); } catch { }
        }

        /// <summary>Début du nom des fichiers d'analyse (Bureau) : « Velox-son-AAAA-MM-JJ-HHmmss ».</summary>
        internal static string PrefixeExport()
        {
            string bureau = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(bureau) || !Directory.Exists(bureau)) bureau = Chemins.Donnees;
            Directory.CreateDirectory(bureau);
            return Path.Combine(bureau, "Velox-son-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture));
        }

        /// <summary>Clé du jeu reconnu qui tourne (« cod », « valorant »…), "" si aucun.</summary>
        private static string JeuEnCours()
        {
            string cle = "";
            try
            {
                foreach (var p in InstantaneProcessus.Programmes())
                {
                    var j = AudioJeu.JeuDe(p.Nom + ".exe");
                    if (j != null) { cle = j.Cle; break; }
                }
            }
            catch { }
            return cle;
        }
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notif);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notif);
        [PreserveSig] int GetChannelCount(out int nombre);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid contexte);
        [PreserveSig] int SetMasterVolumeLevelScalar(float niveau, ref Guid contexte);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float niveau);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(int images, out IntPtr donnees);
        [PreserveSig] int ReleaseBuffer(int images, int drapeaux);
    }
}
