// Velox - « Pas boostés » quand le casque disparaît (débranché, éteint, casque sans fil en veille) puis revient.
// Avant : au bout de ~20 s d'erreur, le gardien coupait « Pas boostés » et il fallait le rallumer à la main au retour du
// casque. Maintenant, le moteur attend le casque : dès qu'il revient (même s'il réapparaît sous un nouvel identifiant,
// branché sur un autre port USB), le son repart dessus avec les mêmes réglages, et le câble redevient la sortie par
// défaut si Windows l'a donnée au casque revenu. Si, pendant l'absence, une autre sortie devient la sortie par défaut et
// le reste (tu as choisi les haut-parleurs…), Velox comprend que tu es passé à autre chose : « Pas boostés » se coupe.
// Ici : les décisions seules (sans Windows), vérifiées par les essais (tests/Velox.Tests/RetourCasque.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal static class RetourCasque
    {
        /// <summary>Ce que le moteur fait à chaque tour (une fois par seconde) tant que le son n'est pas ouvert.</summary>
        internal enum Action
        {
            /// <summary>Le casque n'est pas absent (autre erreur), ou il faut encore l'attendre.</summary>
            Attendre,
            /// <summary>Le même casque est revenu sous un autre identifiant (autre port USB) : il devient la destination.</summary>
            Adopter,
            /// <summary>Une autre sortie (ni le câble, ni le casque) est la sortie par défaut depuis plusieurs secondes :
            /// c'est un choix, « Pas boostés » se coupe.</summary>
            Abandonner,
        }

        /// <summary>Texte de l'état du moteur pendant l'attente (affiché dans la page).</summary>
        public const string Message = "Casque absent : « Pas boostés » repart tout seul dès qu'il revient.";

        /// <summary>
        /// Tours (secondes) pendant lesquels une autre sortie doit rester la sortie par défaut avant de couper. Un casque
        /// Bluetooth qui revient fait apparaître deux sorties (« Casque » et « Mains libres ») pas toujours au même instant,
        /// et Windows peut donner la sortie par défaut à la première : ce n'est pas un choix de l'utilisateur.
        /// </summary>
        public const int ToursAvantAbandon = 5;

        /// <summary>Vrai si le casque (destination) ne fait plus partie des sorties actives de Windows.</summary>
        public static bool Absent(string destination, IEnumerable<SortieWindows> sorties)
        {
            return !string.IsNullOrEmpty(destination) && !(sorties ?? Enumerable.Empty<SortieWindows>()).Any(s => s.Id == destination);
        }

        private static readonly Regex NumeroPort = new Regex(@"(?<=\()\d+- ", RegexOptions.CultureInvariant);

        /// <summary>
        /// Nom comparable d'une sortie : Windows numérote le même casque branché sur un autre port USB (« Casque (2- Arctis
        /// 7) » au lieu de « Casque (Arctis 7) ») ; ce numéro, la casse et les espaces au bord ne comptent pas.
        /// </summary>
        internal static string NomComparable(string nom)
        {
            return NumeroPort.Replace((nom ?? "").Trim(), "").ToLowerInvariant();
        }

        /// <summary>
        /// Au retour du casque, juste après la réouverture du son : vrai si une autre sortie que le câble est devenue la
        /// sortie par défaut (Windows la donne parfois au casque revenu) : le câble doit la reprendre, sinon le jeu jouerait
        /// sans passer par Velox. (Un vrai choix de l'utilisateur pendant l'absence a déjà coupé « Pas boostés ».)
        /// </summary>
        public static bool RemettreCable(string defaut, ICollection<string> cables)
        {
            return !string.IsNullOrEmpty(defaut) && (cables == null || !cables.Contains(defaut));
        }

        /// <summary>
        /// À l'allumage de « Pas boostés » : la sortie qui devient le casque (destination). D'habitude la sortie par défaut
        /// de Windows. Mais si c'est le son d'un écran (HDMI / DisplayPort, que Windows choisit parfois tout seul quand un
        /// écran se rallume ou que le casque est rebranché) alors que le casque d'avant est encore là, c'est lui qui est
        /// gardé : sinon le son part vers l'écran (souvent sans haut-parleurs), puis dans le vide quand l'écran se met en
        /// veille et change d'identifiant. "" si aucune sortie ne convient.
        /// </summary>
        public static string ChoisirCasque(string defaut, string avant, ICollection<string> actives, ICollection<string> cables, Func<string, bool> estEcran)
        {
            actives = actives ?? new List<string>();
            cables = cables ?? new List<string>();
            Func<string, bool> ecran = id => { try { return estEcran != null && estEcran(id); } catch { return false; } };
            Func<string, bool> utilisable = id => !string.IsNullOrEmpty(id) && actives.Contains(id) && !cables.Contains(id);
            bool defautOk = utilisable(defaut), avantOk = utilisable(avant);
            if (defautOk && ecran(defaut) && avantOk && !ecran(avant)) return avant;
            if (defautOk) return defaut;
            return avantOk ? avant : "";
        }

        /// <summary>
        /// « Pas boostés » coupé, « Velox Studio » gardé branché : la sortie sur laquelle le relais joue. Celle que tu écoutes
        /// (la sortie par défaut), avec la même prudence qu'à l'allumage pour le son d'un écran ; jamais un câble (le son
        /// tournerait en rond) ni une sortie virtuelle d'un autre logiciel. Sinon, celle d'avant.
        /// </summary>
        public static string SortieDuRelais(string destination, string defaut, ICollection<string> actives, ICollection<string> cables, Func<string, bool> estEcran, Func<string, bool> estVirtuelle)
        {
            bool virtuelle; try { virtuelle = estVirtuelle != null && !string.IsNullOrEmpty(defaut) && estVirtuelle(defaut); } catch { virtuelle = false; }
            string s = ChoisirCasque(virtuelle ? "" : defaut, destination, actives, cables, estEcran);
            return s != "" ? s : destination ?? "";
        }

        /// <summary>
        /// En coupant « Pas boostés » alors que le câble est la sortie par défaut : la sortie qui la redevient. Le casque
        /// (destination) s'il est branché ; sinon la sortie d'avant ; sinon une autre vraie sortie (de préférence pas le son
        /// d'un écran). Avant, Velox remettait le casque même absent (débranché, éteint, en veille) : Windows refusait, le
        /// câble restait par défaut et le son n'arrivait plus nulle part. "" si aucune sortie ne convient.
        /// </summary>
        public static string SortieDeRetour(string destination, string defautAvant, IList<string> actives, ICollection<string> cables, Func<string, bool> estEcran, Func<string, bool> estVirtuelle = null)
        {
            var o = Ordre(destination, defautAvant, actives, cables, estEcran, estVirtuelle);
            return o.Count > 0 ? o[0].Id : "";
        }

        /// <summary>Une sortie dans l'ordre de priorité de Velox, et pourquoi elle a ce rang.</summary>
        internal sealed class Rang
        {
            public const int Casque = 0, Avant = 1, Autre = 2, Virtuelle = 3, Ecran = 4;
            public string Id = "";
            public int Raison;
        }

        /// <summary>
        /// Ordre complet dans lequel Velox choisit la sortie à remettre (SortieDeRetour prend la première) : le casque s'il
        /// est branché, puis la sortie d'avant « Pas boostés », puis les autres vraies sorties (ordre de Windows), puis les
        /// sorties virtuelles d'un autre logiciel (Voicemeeter : muettes s'il n'est pas lancé), puis le son des écrans
        /// (souvent sans haut-parleurs). Les câbles VB-Cable n'y sont jamais : ils ne mènent nulle part sans Velox.
        /// </summary>
        public static List<Rang> Ordre(string destination, string defautAvant, IList<string> actives, ICollection<string> cables, Func<string, bool> estEcran, Func<string, bool> estVirtuelle = null)
        {
            actives = actives ?? new List<string>();
            cables = cables ?? new List<string>();
            Func<string, bool> ecran = id => { try { return estEcran != null && estEcran(id); } catch { return false; } };
            Func<string, bool> virtuelle = id => { try { return estVirtuelle != null && estVirtuelle(id); } catch { return false; } };
            Func<string, bool> utilisable = id => !string.IsNullOrEmpty(id) && actives.Contains(id) && !cables.Contains(id);
            var l = new List<Rang>();
            Action<string, int> ajouter = (id, raison) => { if (utilisable(id) && !l.Any(x => x.Id == id)) l.Add(new Rang { Id = id, Raison = raison }); };
            ajouter(destination, Rang.Casque);
            ajouter(defautAvant, Rang.Avant);
            foreach (var id in actives) if (!ecran(id) && !virtuelle(id)) ajouter(id, Rang.Autre);
            foreach (var id in actives) if (!ecran(id)) ajouter(id, Rang.Virtuelle);
            foreach (var id in actives) ajouter(id, Rang.Ecran);
            return l;
        }

        /// <summary>Suivi d'une absence du casque, tour après tour (un par moteur).</summary>
        internal sealed class Suivi
        {
            /// <summary>Le casque est absent en ce moment (le moteur l'attend).</summary>
            public bool Absent;
            /// <summary>Nom du casque dans Windows (« Casque (Arctis 7 Wireless) »), noté au début de l'absence.</summary>
            public string NomCasque = "";
            private int toursAutre;

            /// <summary>
            /// Un tour d'attente. « nomCasque » : lu une fois, au début de l'absence (Windows garde le nom d'un appareil
            /// débranché). « cables » : sorties des câbles virtuels. « defaut » : sortie par défaut actuelle. « nouveau » :
            /// l'identifiant à adopter (Action.Adopter).
            /// </summary>
            public Action Tour(string destination, Func<string> nomCasque, IList<SortieWindows> sorties, ICollection<string> cables, string defaut, out string nouveau)
            {
                nouveau = "";
                sorties = sorties ?? new List<SortieWindows>();
                cables = cables ?? new List<string>();
                if (!RetourCasque.Absent(destination, sorties)) { Absent = false; toursAutre = 0; return Action.Attendre; }
                if (!Absent) { Absent = true; toursAutre = 0; NomCasque = (nomCasque != null ? nomCasque() : "") ?? ""; }
                // même nom, et un seul : c'est lui (deux casques pareils branchés : on ne devine pas, on attend le bon)
                if (!string.IsNullOrWhiteSpace(NomCasque))
                {
                    string voulu = NomComparable(NomCasque);
                    var memes = sorties.Where(x => x.Id != destination && !cables.Contains(x.Id) && NomComparable(x.Nom) == voulu).ToList();
                    if (memes.Count == 1) { nouveau = memes[0].Id; Absent = false; toursAutre = 0; return Action.Adopter; }
                }
                // une vraie sortie (ni le câble, ni le casque absent) est la sortie par défaut, et le reste : c'est un choix
                bool autre = !string.IsNullOrEmpty(defaut) && defaut != destination && !cables.Contains(defaut);
                toursAutre = autre ? toursAutre + 1 : 0;
                return toursAutre >= ToursAvantAbandon ? Action.Abandonner : Action.Attendre;
            }
        }
    }
}
