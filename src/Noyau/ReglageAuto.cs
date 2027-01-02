// Velox 5.38 - « Réglage automatique » (Premium) : Velox reconnaît le jeu et le casque, essaie plusieurs réglages pendant les
// vraies parties, mesure, et garde le meilleur.
//   - les FPS : c'est l'Autopilote (Autopilote.cs), blocs de 3 minutes avec et sans ;
//   - le son : les réglages de « Pas boostés » passés après la partie sur de vrais extraits du jeu (EssaiSon.cs) ;
//   - le casque : la correction mesurée en laboratoire (Casques.cs), si Windows donne son modèle sans ambiguïté.
// Ici : ce qui est retenu (fichier reglage-auto.json) et l'application d'un résultat. Un chiffre affiché vient toujours d'une
// mesure ; un écart trop faible ne change rien ; chaque changement s'annule.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace NettoyagePC
{
    /// <summary>Résultat du son pour un jeu (clé « cod », « valorant »…).</summary>
    internal sealed class SonAuto
    {
        public string Jeu = "";
        /// <summary>« garde » (le réglage du joueur est resté), « change » (un meilleur l'a remplacé), « annule » (changement annulé).</summary>
        public string Etat = "";
        public DateTime Date;
        public int Sons, Extraits;
        /// <summary>Ce qui a été mesuré ; le premier est le réglage du joueur.</summary>
        public List<MesureSon> Mesures = new List<MesureSon>();
        /// <summary>Réglage choisi (indice dans Mesures).</summary>
        public int Choisi;
        /// <summary>Pour annuler : le réglage propre à ce jeu avant le changement (null : il n'en avait pas).</summary>
        public int[] Avant;
    }

    internal sealed class DonneesReglageAuto
    {
        public bool Actif;
        /// <summary>L'Autopilote était déjà allumé avant le réglage automatique (il le reste quand on l'éteint).</summary>
        public bool AutopiloteAvant;
        /// <summary>Sorties dont le casque a déjà été traité (calibré, ou laissé au joueur) : jamais recalibrées toutes seules.</summary>
        public List<string> Casques = new List<string>();
        public List<SonAuto> Sons = new List<SonAuto>();
    }

    internal static class ReglageAuto
    {
        private static readonly object verrou = new object();
        private static string Fichier { get { return Path.Combine(Chemins.Local, "reglage-auto.json"); } }
        private static readonly Regex Cle = new Regex("^[a-z0-9]{1,24}$");

        public static DonneesReglageAuto Lire()
        {
            var r = new DonneesReglageAuto();
            try
            {
                var d = Json.Lire(FichierPartage.Lire(Fichier)) as Dictionary<string, object>;
                if (d == null) return r;
                r.Actif = Json.Bool(d, "Actif"); r.AutopiloteAvant = Json.Bool(d, "AutopiloteAvant"); r.Casques = Json.Textes(d, "Casques").Take(20).ToList();
                foreach (var x in Json.Objets(Json.Valeur(d, "Sons")))
                {
                    var s = new SonAuto { Jeu = Json.Texte(x, "Jeu"), Etat = Json.Texte(x, "Etat"), Sons = (int)Json.Long(x, "Sons"), Extraits = (int)Json.Long(x, "Extraits"), Choisi = (int)Json.Long(x, "Choisi") };
                    DateTime q; if (DateTime.TryParse(Json.Texte(x, "Date"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out q)) s.Date = q;
                    foreach (var m in Json.Objets(Json.Valeur(x, "Mesures")))
                        s.Mesures.Add(new MesureSon { Force = (int)Json.Long(m, "Force"), Style = (int)Json.Long(m, "Style"), Relief = Json.Double(m, "Relief"), Remontee = Json.Double(m, "Remontee"), Fond = Json.Double(m, "Fond"), Tics = Json.Double(m, "Tics") });
                    var a = Json.Valeur(x, "Avant") as System.Collections.IEnumerable;
                    if (a != null && !(a is string)) { var l = a.Cast<object>().Select(o => Convert.ToInt32(o, CultureInfo.InvariantCulture)).ToArray(); if (l.Length == 2 || l.Length == 4) s.Avant = l; }
                    if (Cle.IsMatch(s.Jeu) && s.Mesures.Count > 0 && s.Choisi >= 0 && s.Choisi < s.Mesures.Count) r.Sons.Add(s);
                }
            }
            catch { }
            return r;
        }

        /// <summary>Lit, modifie, réécrit. Exception si le fichier reste retenu.</summary>
        public static void Modifier(Action<DonneesReglageAuto> f)
        {
            lock (verrou)
            {
                var r = Lire(); f(r);
                Func<double, object> nb = v => Math.Round(v, 3);
                FichierPartage.Remplacer(Fichier, Json.Ecrire(new Dictionary<string, object>
                {
                    { "Actif", r.Actif }, { "AutopiloteAvant", r.AutopiloteAvant }, { "Casques", r.Casques.Select(x => (object)x).ToList() },
                    { "Sons", r.Sons.Select(s => (object)new Dictionary<string, object>
                        {
                            { "Jeu", s.Jeu }, { "Etat", s.Etat }, { "Date", s.Date.ToString("o") }, { "Sons", s.Sons }, { "Extraits", s.Extraits }, { "Choisi", s.Choisi },
                            { "Avant", s.Avant == null ? null : (object)s.Avant.Select(x => (object)x).ToList() },
                            { "Mesures", s.Mesures.Select(m => (object)new Dictionary<string, object> { { "Force", m.Force }, { "Style", m.Style }, { "Relief", nb(m.Relief) }, { "Remontee", nb(m.Remontee) }, { "Fond", nb(m.Fond) }, { "Tics", nb(m.Tics) } }).ToList() },
                        }).ToList() },
                }));
            }
        }

        /// <summary>(moteur) Garder des extraits de ce jeu ? Seulement si le réglage automatique est allumé, que ce jeu n'a pas
        /// encore son résultat, et qu'il en manque.</summary>
        public static bool VeutDesExtraits(string jeu)
        {
            if (!Cle.IsMatch(jeu ?? "")) return false;
            var r = Lire();
            return r.Actif && r.Sons.All(s => s.Jeu != jeu) && ExtraitsSon.Lister(jeu).Count < ExtraitsSon.Max;
        }

        /// <summary>Jeu dont les extraits sont prêts à être mesurés, ou null.</summary>
        public static string JeuAMesurer()
        {
            var r = Lire();
            return !r.Actif ? null : ExtraitsSon.Jeux().FirstOrDefault(j => Cle.IsMatch(j) && r.Sons.All(s => s.Jeu != j) && ExtraitsSon.Lister(j).Count >= ExtraitsSon.Min);
        }

        /// <summary>
        /// Mesure les réglages sur les extraits de ce jeu, applique le meilleur s'il bat nettement celui du joueur, note le
        /// résultat et efface les extraits. Long (une à deux minutes) : hors du jeu, dans un fil peu prioritaire. Null si les
        /// extraits ne suffisent pas (ils sont effacés : d'autres seront pris).
        /// </summary>
        public static SonAuto Mesurer(string jeu, CancellationToken arret)
        {
            var m = MoteurSon.LirePourModifier();
            if (m.Tournoi) return null;   // mode tournoi : rien ne change le son, la mesure attend
            int force, arme, style; bool mesPas; m.Effectifs(jeu, out force, out arme, out style, out mesPas);
            var fichiers = ExtraitsSon.Lister(jeu); int sons;
            var l = EssaiSon.Mesurer(fichiers.Select(ExtraitsSon.Lire).Where(x => x != null), EssaiSon.Candidats(force, style), arme, out sons, arret);
            var r = new SonAuto { Jeu = jeu, Date = DateTime.Now, Sons = sons, Extraits = l[0].ParExtrait.Count, Mesures = l };
            if (r.Extraits < ExtraitsSon.Min) { ExtraitsSon.Effacer(jeu); return null; }
            r.Choisi = l.IndexOf(EssaiSon.Choisir(l)); r.Etat = r.Choisi == 0 ? "garde" : "change";
            arret.ThrowIfCancellationRequested();
            if (r.Choisi != 0)
            {
                // relu : le joueur a pu toucher au réglage pendant la mesure ; son choix passe avant
                m = MoteurSon.LirePourModifier();
                int f2, a2, s2; bool mp2; m.Effectifs(jeu, out f2, out a2, out s2, out mp2);
                if (f2 != force || s2 != style || m.Tournoi) return null;
                int[] v; r.Avant = m.ParJeu.TryGetValue(jeu, out v) ? v : null;
                Mettre(m, jeu, l[r.Choisi].Force, l[r.Choisi].Style);
                MoteurSon.Ecrire(m);
            }
            Modifier(d => { d.Sons.RemoveAll(s => s.Jeu == jeu); d.Sons.Insert(0, r); });
            ExtraitsSon.Effacer(jeu);
            return r;
        }

        /// <summary>Force et style pour ce jeu (« un réglage par jeu »), sinon le réglage général. Le reste ne bouge pas.</summary>
        private static void Mettre(ReglagesMoteurSon m, string jeu, int force, int style)
        {
            var p = VeloxSync.Depuis(m, jeu); p.Force = force; p.Style = style;
            VeloxSync.Appliquer(m, p, jeu);
        }

        /// <summary>Annule le changement de son fait pour ce jeu. Si le joueur a réglé autre chose depuis, son réglage reste.</summary>
        public static void Annuler(string jeu)
        {
            var s = Lire().Sons.FirstOrDefault(x => x.Jeu == jeu);
            if (s == null || s.Etat != "change") return;
            var m = MoteurSon.LirePourModifier();
            int f, a, st; bool mp; m.Effectifs(jeu, out f, out a, out st, out mp);
            if (f == s.Mesures[s.Choisi].Force && st == s.Mesures[s.Choisi].Style)
            {
                if (!m.ParJeuActif) Mettre(m, jeu, s.Mesures[0].Force, s.Mesures[0].Style);
                else if (s.Avant != null) m.ParJeu[jeu] = s.Avant;
                else m.ParJeu.Remove(jeu);
                MoteurSon.Ecrire(m);
            }
            Modifier(d => { foreach (var x in d.Sons) if (x.Jeu == jeu) x.Etat = "annule"; });
        }

        /// <summary>Oublie le résultat du son de ce jeu : de nouveaux extraits seront pris (le réglage en place ne change pas).</summary>
        public static void Recommencer(string jeu) { ExtraitsSon.Effacer(jeu); Modifier(d => d.Sons.RemoveAll(s => s.Jeu == jeu)); }

        // ------------------------------------------------------------ casque

        /// <summary>Modèle sûr pour ce nom de sortie de Windows, ou null : tous les mots du nom se retrouvent dans un seul modèle de
        /// la base, ou l'un des modèles porte exactement ce nom. Au moindre doute, c'est au joueur de choisir.</summary>
        public static CasqueAutoEq CasqueSur(List<CasqueAutoEq> liste, string sortie)
        {
            string q = Casques.RequeteDepuisSortie(sortie);
            if (q == "") return null;
            var l = Casques.Chercher(liste, q, 8);
            if (l.Count == 1) return l[0];
            var exacts = l.Where(c => Casques.RequeteDepuisSortie(c.Nom) == q).ToList();
            return exacts.Count == 1 ? exacts[0] : null;
        }

        /// <summary>Données d'exemple (captures).</summary>
        public static DonneesReglageAuto Exemple()
        {
            Func<int, int, double, double, double, MesureSon> m = (f, s, relief, fond, tics) => new MesureSon { Force = f, Style = s, Relief = relief, Fond = fond, Tics = tics };
            return new DonneesReglageAuto
            {
                Actif = true,
                Sons = { new SonAuto { Jeu = "cod", Etat = "change", Choisi = 2, Sons = 204, Extraits = 8, Date = DateTime.Today, Mesures = { m(65, 0, 1.4, 0.05, 3), m(100, 0, 2.1, 0.08, 3), m(130, 0, 2.7, 0.11, 3.8), m(65, 1, 5.2, 0.44, 2.6), m(100, 1, 5.8, 0.6, 2.6), m(130, 1, 4.9, 0.74, 1.9) } } },
            };
        }
    }
}
