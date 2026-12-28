// Velox 5.39 - « Velox prévient » (Premium) : compare tes parties dans le temps, jeu par jeu, et prévient quand ça se dégrade.
//  - FPS : une ligne par partie suivie par la Boîte noire (FPS en direct allumés) ;
//  - chaleur : une ligne par partie, relevée une fois par minute par le gardien (rien n'est lu en plus pendant une image).
// Chaque ligne retient le pilote graphique, la version de Windows et l'écran du moment : on ne compare que ce qui se compare.
// Un pilote n'est mis en cause que s'il y a assez de parties AVANT et APRÈS lui, et que l'écart dépasse les variations
// habituelles d'une partie à l'autre. Tout reste sur le PC ; rien n'est modifié ici.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace NettoyagePC
{
    /// <summary>Une partie : sa valeur (FPS moyens, ou température médiane de la carte graphique) et le PC à ce moment-là.</summary>
    internal class PartieSuivie
    {
        public string Jeu = "", Carte = "", Pilote = "", Windows = "", Ecran = "";
        public DateTime Debut, Fin;
        public double Valeur;
        /// <summary>Utilisation moyenne de la carte graphique (chaleur seulement), -1 si inconnue.</summary>
        public double Charge = -1;

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object> { { "Jeu", Jeu }, { "Debut", Debut.ToString("o") }, { "Fin", Fin.ToString("o") }, { "Valeur", Math.Round(Valeur, 1) }, { "Charge", Math.Round(Charge) }, { "Carte", Carte }, { "Pilote", Pilote }, { "Windows", Windows }, { "Ecran", Ecran } };
        }

        public static PartieSuivie DepuisJson(Dictionary<string, object> d)
        {
            var p = new PartieSuivie { Jeu = Json.Texte(d, "Jeu"), Valeur = Json.Double(d, "Valeur"), Charge = Json.Double(d, "Charge", -1), Carte = Json.Texte(d, "Carte"), Pilote = Json.Texte(d, "Pilote"), Windows = Json.Texte(d, "Windows"), Ecran = Json.Texte(d, "Ecran") };
            DateTime.TryParse(Json.Texte(d, "Debut"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out p.Debut);
            DateTime.TryParse(Json.Texte(d, "Fin"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out p.Fin);
            return p;
        }
    }

    /// <summary>Avant / après, pour un jeu et une mesure.</summary>
    internal class ComparaisonVigie
    {
        /// <summary>« fps » ou « chaleur ».</summary>
        public string Mesure = "";
        /// <summary>« pilote » : avant / après un changement de pilote. « temps » : cette semaine contre les semaines d'avant, même pilote.</summary>
        public string Repere = "";
        /// <summary>« pire », « mieux », « pareil » ou « attente » (pas encore assez de parties).</summary>
        public string Etat = "";
        public string Jeu = "", Carte = "", PiloteAvant = "", PiloteApres = "";
        public double Avant, Apres;
        public int NbAvant, NbApres;
        /// <summary>Dernière partie d'avant et première partie d'après : le changement est entre les deux.</summary>
        public DateTime FinAvant, DebutApres;
        /// <summary>Windows a changé lui aussi entre les deux (« 25H2 (26200.1) → … »), sinon vide.</summary>
        public string WindowsAussi = "";
        public List<Tuple<DateTime, double>> Points = new List<Tuple<DateTime, double>>();
        public string Cle { get { return Mesure + "|" + Repere + "|" + Jeu.ToLowerInvariant() + "|" + PiloteApres; } }
        public double Ecart { get { return Math.Abs(Math.Round(Apres) - Math.Round(Avant)); } }
    }

    internal static class Vigie
    {
        // Seuils. Une partie n'est jamais la copie d'une autre (carte, mode, nombre de joueurs) : sous 8 % de FPS ou 5 °C, on ne dit rien.
        public const int PartiesMin = 3;
        internal const int PartiesMax = 10, MinutesMin = 5, JoursGardes = 180;
        internal const double BaisseFps = 0.08, FpsMin = 4, HausseChaleur = 5, EcartCharge = 10, Separation = 0.9;

        private static string FichierFps { get { return Path.Combine(Chemins.Local, "vigie-fps.json"); } }
        private static string FichierChaleur { get { return Path.Combine(Chemins.Local, "vigie-chaleur.json"); } }
        private static string FichierIgnorees { get { return Path.Combine(Chemins.Local, "vigie-ignorees.json"); } }

        // ------------------------------------------------------------ Historique
        // Deux fichiers, chacun écrit par un seul programme : la fenêtre de Velox (FPS) et le gardien (chaleur).
        private static List<PartieSuivie> Lire(string fichier)
        {
            try { return Json.Objets(Json.LireFichier(fichier)).Select(PartieSuivie.DepuisJson).Where(p => p.Jeu != "" && p.Valeur > 0 && p.Debut > DateTime.MinValue).OrderBy(p => p.Debut).ToList(); }
            catch { return new List<PartieSuivie>(); }
        }

        private static readonly object verrou = new object();
        private static void Ajouter(string fichier, PartieSuivie p)
        {
            try
            {
                Situer(p);
                lock (verrou)
                {
                    var l = Lire(fichier);
                    l.Add(p);
                    var limite = DateTime.Now.AddDays(-JoursGardes);
                    FichierPartage.Remplacer(fichier, Json.Ecrire(l.Where(x => x.Debut >= limite).Skip(Math.Max(0, l.Count - 600)).Select(x => (object)x.VersJson()).ToList()));
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("historique des parties", ex); }
        }

        /// <summary>Note le pilote, la version de Windows et l'écran du moment (à la fin de la partie, jamais pendant).</summary>
        private static void Situer(PartieSuivie p)
        {
            var c = PiloteGraphique.Principale();
            if (c != null) { p.Carte = c.Nom; p.Pilote = c.VersionPilote; }
            const string cle = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string build = Registre.Texte(cle, "CurrentBuild");
            if (build != "") p.Windows = (Registre.Texte(cle, "DisplayVersion") + " (" + build + "." + Registre.Texte(cle, "UBR") + ")").Trim();
            try { var e = Potentiel.Ecrans().FirstOrDefault(x => x.Principal); if (e != null) p.Ecran = e.Largeur + "x" + e.Hauteur + "@" + e.Hz; } catch { }
        }

        /// <summary>(Fenêtre de Velox) une partie vient d'être enregistrée par la Boîte noire.</summary>
        public static void NoterFps(SessionBoite s)
        {
            if (s == null || s.FpsMoyen <= 0 || s.Duree.TotalMinutes < MinutesMin) return;
            Ajouter(FichierFps, new PartieSuivie { Jeu = s.Jeu, Debut = s.Debut, Fin = s.Fin, Valeur = s.FpsMoyen });
        }

        /// <summary>(Gardien) une partie vient de finir : température médiane de la carte graphique.</summary>
        public static void NoterChaleur(PartieSuivie p) { if (p != null) Ajouter(FichierChaleur, p); }

        /// <summary>Date du dernier ajout : le gardien ne refait la comparaison que s'il y a du nouveau.</summary>
        public static DateTime DernierAjout()
        {
            Func<string, DateTime> date = f => { try { return File.Exists(f) ? File.GetLastWriteTimeUtc(f) : DateTime.MinValue; } catch { return DateTime.MinValue; } };
            var a = date(FichierFps); var b = date(FichierChaleur);
            return a > b ? a : b;
        }

        /// <summary>Parties de la Boîte noire d'avant la 5.39 : reprises seulement si les photos quotidiennes du PC, la veille ou le jour
        /// même et après, donnent le même pilote (sinon on ne sait pas avec lequel la partie a été jouée).</summary>
        internal static List<PartieSuivie> Anciennes(List<SessionBoite> parties, List<Tuple<DateTime, string>> pilotes, DateTime avant)
        {
            var l = new List<PartieSuivie>();
            foreach (var s in parties.Where(x => x.Debut < avant && x.FpsMoyen > 0 && x.Duree.TotalMinutes >= MinutesMin))
            {
                var av = pilotes.LastOrDefault(x => x.Item1 <= s.Debut.Date); var ap = pilotes.FirstOrDefault(x => x.Item1 > s.Debut.Date);
                if (av == null || ap == null || av.Item2 == "" || av.Item2 != ap.Item2) continue;
                l.Add(new PartieSuivie { Jeu = s.Jeu, Debut = s.Debut, Fin = s.Fin, Valeur = s.FpsMoyen, Pilote = av.Item2 });
            }
            return l;
        }

        private static List<PartieSuivie> LireFps(string carte)
        {
            var l = Lire(FichierFps);
            try
            {
                if (string.IsNullOrEmpty(carte)) return l;
                var pilotes = Instantanes.Lire().Select(i => Tuple.Create(i.Item1, Json.Textes(i.Item2, "Pilotes").Where(t => t.StartsWith(carte + " : ", StringComparison.OrdinalIgnoreCase)).Select(t => t.Substring(carte.Length + 3).Trim()).FirstOrDefault() ?? "")).ToList();
                l.AddRange(Anciennes(BoiteNoire.Parties(), pilotes, l.Count > 0 ? l[0].Debut : DateTime.MaxValue));
            }
            catch { }
            return l.OrderBy(p => p.Debut).ToList();
        }

        // ------------------------------------------------------------ Comparaison (sans rien lire : essayée sur des parties fabriquées)
        internal static double Mediane(IEnumerable<double> v)
        {
            var t = v.OrderBy(x => x).ToList();
            return t.Count == 0 ? 0 : t.Count % 2 == 1 ? t[t.Count / 2] : (t[t.Count / 2 - 1] + t[t.Count / 2]) / 2;
        }

        /// <summary>Part des couples (avant, après) où « après » est plus bas : 1 = toutes les parties d'après sont sous toutes celles
        /// d'avant, 0,5 = mélangées. Avec 3 parties de chaque côté, il faut une séparation complète pour dépasser 0,9.</summary>
        internal static double PartPlusBas(List<double> avant, List<double> apres)
        {
            double n = 0;
            foreach (var a in avant) foreach (var b in apres) n += b < a ? 1 : b == a ? 0.5 : 0;
            return n / Math.Max(1, avant.Count * apres.Count);
        }

        private static ComparaisonVigie Comparer(string mesure, string repere, List<PartieSuivie> avant, List<PartieSuivie> apres)
        {
            avant = avant.Skip(Math.Max(0, avant.Count - PartiesMax)).ToList();
            apres = apres.Skip(Math.Max(0, apres.Count - PartiesMax)).ToList();
            var der = apres[apres.Count - 1];
            var c = new ComparaisonVigie
            {
                Mesure = mesure, Repere = repere, Jeu = der.Jeu, Carte = der.Carte, NbAvant = avant.Count, NbApres = apres.Count,
                PiloteAvant = avant.Count > 0 ? avant[avant.Count - 1].Pilote : "", PiloteApres = der.Pilote,
                Avant = Mediane(avant.Select(p => p.Valeur)), Apres = Mediane(apres.Select(p => p.Valeur)),
                FinAvant = avant.Count > 0 ? avant[avant.Count - 1].Fin : DateTime.MinValue, DebutApres = apres[0].Debut,
                Points = avant.Concat(apres).Select(p => Tuple.Create(p.Debut, p.Valeur)).ToList(),
            };
            if (avant.Count > 0)
            {
                string wa = avant[avant.Count - 1].Windows, wb = apres[0].Windows;
                if (wa != "" && wb != "" && wa != wb) c.WindowsAussi = wa + " → " + wb;
            }
            if (avant.Count < PartiesMin || apres.Count < PartiesMin) { c.Etat = "attente"; return c; }
            double bas = PartPlusBas(avant.Select(p => p.Valeur).ToList(), apres.Select(p => p.Valeur).ToList());
            double d = c.Apres - c.Avant;
            c.Etat = "pareil";
            if (mesure == "fps")
            {
                if (Math.Abs(d) >= Math.Max(FpsMin, c.Avant * BaisseFps)) c.Etat = d < 0 && bas >= Separation ? "pire" : d > 0 && 1 - bas >= Separation ? "mieux" : "pareil";
            }
            else
            {
                // carte plus chaude parce qu'elle travaille plus : ce n'est pas la même chose, on ne compare pas
                var ca = avant.Where(p => p.Charge >= 0).Select(p => p.Charge).ToList(); var cb = apres.Where(p => p.Charge >= 0).Select(p => p.Charge).ToList();
                if (ca.Count > 0 && cb.Count > 0 && Math.Abs(Mediane(ca) - Mediane(cb)) > EcartCharge) return null;
                if (Math.Abs(d) >= HausseChaleur) c.Etat = d > 0 && 1 - bas >= Separation ? "pire" : d < 0 && bas >= Separation ? "mieux" : "pareil";
            }
            return c;
        }

        /// <summary>Toutes les comparaisons possibles pour une mesure. piloteActuel : version installée en ce moment ("" : inconnue).</summary>
        internal static List<ComparaisonVigie> Comparer(string mesure, List<PartieSuivie> parties, string piloteActuel, DateTime maintenant)
        {
            var r = new List<ComparaisonVigie>();
            foreach (var g in parties.Where(p => p.Pilote != "" && p.Debut >= maintenant.AddDays(-60) && p.Debut <= maintenant).GroupBy(p => p.Jeu, StringComparer.OrdinalIgnoreCase))
            {
                var tout = g.OrderBy(p => p.Debut).ToList();
                var der = tout[tout.Count - 1];
                if (der.Debut < maintenant.AddDays(-21)) continue;   // jeu plus joué
                if (!string.IsNullOrEmpty(piloteActuel) && der.Pilote != piloteActuel) continue;   // pilote changé depuis : à rejouer d'abord
                // même carte graphique, même définition et même fréquence d'écran que la dernière partie
                tout = tout.Where(p => (p.Carte == "" || der.Carte == "" || p.Carte == der.Carte) && (p.Ecran == "" || der.Ecran == "" || p.Ecran == der.Ecran)).ToList();
                int i = tout.Count; while (i > 0 && tout[i - 1].Pilote == der.Pilote) i--;
                var apres = tout.Skip(i).ToList();
                ComparaisonVigie pilote = null;
                if (i > 0)
                {
                    int j = i; while (j > 0 && tout[j - 1].Pilote == tout[i - 1].Pilote) j--;
                    // les premières parties après le changement, pas celles d'un mois plus tard (la poussière n'est pas le pilote)
                    pilote = Comparer(mesure, "pilote", tout.Skip(j).Take(i - j).ToList(), apres.Where(p => p.Debut <= apres[0].Debut.AddDays(21)).ToList());
                    if (pilote != null) r.Add(pilote);
                }
                var recentes = apres.Where(p => p.Debut >= maintenant.AddDays(-7)).ToList();
                var reference = apres.Where(p => p.Debut < maintenant.AddDays(-7) && p.Debut >= maintenant.AddDays(-35)).ToList();
                if (recentes.Count >= PartiesMin && reference.Count >= PartiesMin)
                {
                    var t = Comparer(mesure, "temps", reference, recentes);
                    if (t != null) r.Add(t);
                }
                else if (pilote == null) r.Add(new ComparaisonVigie { Mesure = mesure, Repere = "temps", Etat = "attente", Jeu = der.Jeu, Carte = der.Carte, PiloteApres = der.Pilote, NbAvant = reference.Count, NbApres = recentes.Count, Points = apres.Select(p => Tuple.Create(p.Debut, p.Valeur)).ToList() });
            }
            return r.OrderBy(c => c.Etat == "pire" ? 0 : c.Etat == "mieux" ? 1 : c.Etat == "pareil" ? 2 : 3).ThenByDescending(c => c.Avant > 0 ? c.Ecart / c.Avant : 0).ToList();
        }

        /// <summary>Lit l'historique et compare (quelques millisecondes ; jamais pendant une partie).</summary>
        public static List<ComparaisonVigie> Analyser()
        {
            var c = PiloteGraphique.Principale();
            string pilote = c == null ? "" : c.VersionPilote;
            return Comparer("fps", LireFps(c == null ? "" : c.Nom), pilote, DateTime.Now).Concat(Comparer("chaleur", Lire(FichierChaleur), pilote, DateTime.Now)).ToList();
        }

        // ------------------------------------------------------------ Alertes ignorées
        public static HashSet<string> Ignorees()
        {
            try { return new HashSet<string>(Json.Textes(Json.LireFichier(FichierIgnorees) as Dictionary<string, object>, "Cles")); } catch { return new HashSet<string>(); }
        }

        public static void Ignorer(ComparaisonVigie c)
        {
            try { var l = Ignorees(); l.Add(c.Cle); FichierPartage.Remplacer(FichierIgnorees, Json.Ecrire(new Dictionary<string, object> { { "Cles", l.Skip(Math.Max(0, l.Count - 100)).ToArray() } })); }
            catch (Exception ex) { JournalDemarrage.Erreur("alerte ignorée", ex); }
        }

        // ------------------------------------------------------------ Textes
        public static string NomJeu(string exe)
        {
            string n = BoiteNoire.NomJeu(exe);
            try { var j = AudioJeu.JeuDe(n + ".exe"); if (j != null && !string.IsNullOrWhiteSpace(j.Nom)) return j.Nom; } catch { }
            return n;
        }

        public static string Valeur(string mesure, double v) { return Math.Round(v).ToString("0", Appli.Fr) + (mesure == "fps" ? " FPS" : " °C"); }

        /// <summary>Le constat, avec les chiffres mesurés. Dit « depuis », jamais « à cause de ».</summary>
        public static string Titre(ComparaisonVigie c)
        {
            string jeu = NomJeu(c.Jeu), av = Valeur(c.Mesure, c.Avant), ap = Valeur(c.Mesure, c.Apres);
            if (c.Repere == "pilote")
            {
                string v = PiloteGraphique.Affichee(c.Carte, c.PiloteApres);
                return c.Mesure == "fps" ? Langue.F("Depuis le pilote {0}, {1} tourne à {2} au lieu de {3}", v, jeu, ap, av) : Langue.F("Depuis le pilote {0}, ta carte graphique est à {2} au lieu de {3} sur {1}", v, jeu, ap, av);
            }
            return c.Mesure == "fps" ? Langue.F("{0} tourne à {1} cette semaine, contre {2} avant", jeu, ap, av) : Langue.F("Ta carte graphique est à {1} cette semaine sur {0}, contre {2} avant", jeu, ap, av);
        }

        /// <summary>D'où viennent les chiffres.</summary>
        public static string Preuve(ComparaisonVigie c)
        {
            return c.Repere == "pilote" ? Langue.F("Mesuré sur {0} parties avant le changement de pilote et {1} après, même écran, même carte.", c.NbAvant, c.NbApres)
                : Langue.F("Mesuré sur {0} parties ces 7 derniers jours et {1} les 4 semaines d'avant, avec le même pilote et le même écran.", c.NbApres, c.NbAvant);
        }

        /// <summary>Ce qui peut aussi expliquer l'écart, et quoi faire.</summary>
        public static string Conseil(ComparaisonVigie c)
        {
            if (c.Mesure == "fps")
                return Langue.T(c.Repere == "pilote" ? "Une mise à jour du jeu ou un réglage graphique changé dans le jeu peut aussi l'expliquer. Si tu n'as rien changé, essaie de revenir au pilote d'avant : Velox comparera de nouveau."
                    : "Le pilote n'a pas changé. Cherche plutôt une mise à jour du jeu, un réglage graphique changé dans le jeu ou un programme ouvert à côté.");
            return Langue.T(c.Repere == "pilote" ? "La température de la pièce compte aussi. Si elle n'a pas changé, essaie de revenir au pilote d'avant : Velox comparera de nouveau."
                : "Si ta pièce n'est pas plus chaude, dépoussière les ventilateurs et les filtres (PC éteint et débranché) et vérifie que l'air circule autour du PC.");
        }

        /// <summary>Réglages changés par Velox entre les deux périodes et encore annulables (jeu, alimentation, carte graphique).</summary>
        internal static List<Modif> ReglagesEntre(List<Modif> historique, ComparaisonVigie c)
        {
            return historique.Where(m =>
            {
                DateTime d;
                if (m.Annule || (m.Type != "registre" && m.Type != "alimentation")) return false;
                if (!DateTime.TryParseExact(m.Date, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d < c.FinAvant || d > c.DebutApres) return false;
                string cle = m.D("Cle");
                return m.Type == "alimentation" || cle.Contains("GameBar") || cle.Contains("GameDVR") || cle.Contains("DirectX") || cle.Contains("GraphicsDrivers");
            }).ToList();
        }

        /// <summary>(captures) deux alertes, une bonne nouvelle et une comparaison en attente.</summary>
        public static List<ComparaisonVigie> Exemple()
        {
            var j = DateTime.Today.AddHours(21);
            Func<int, int, double, double, List<Tuple<DateTime, double>>> pts = (avant, apres, a, b) => Enumerable.Range(0, avant + apres).Select(i => Tuple.Create(j.AddDays(-(avant + apres - i) * 2), (i < avant ? a : b) + Math.Sin(i * 2.3) * 2)).ToList();
            const string carte = "NVIDIA GeForce RTX 4070";
            return new List<ComparaisonVigie>
            {
                new ComparaisonVigie { Mesure = "fps", Repere = "pilote", Etat = "pire", Jeu = "cod.exe", Carte = carte, PiloteAvant = "32.0.16.1047", PiloteApres = "32.0.16.2147", Avant = 142, Apres = 121, NbAvant = 7, NbApres = 5, FinAvant = j.AddDays(-12), DebutApres = j.AddDays(-10), WindowsAussi = "25H2 (26200.7462) → 25H2 (26200.7623)", Points = pts(7, 5, 142, 121) },
                new ComparaisonVigie { Mesure = "chaleur", Repere = "temps", Etat = "pire", Jeu = "Cyberpunk2077.exe", Carte = carte, PiloteApres = "32.0.16.2147", Avant = 69, Apres = 76, NbAvant = 6, NbApres = 4, FinAvant = j.AddDays(-9), DebutApres = j.AddDays(-7), Points = pts(6, 4, 69, 76) },
                new ComparaisonVigie { Mesure = "fps", Repere = "pilote", Etat = "mieux", Jeu = "cs2.exe", Carte = carte, PiloteAvant = "32.0.16.1047", PiloteApres = "32.0.16.2147", Avant = 288, Apres = 315, NbAvant = 5, NbApres = 4 },
                new ComparaisonVigie { Mesure = "chaleur", Repere = "pilote", Etat = "attente", Jeu = "cs2.exe", Carte = carte, PiloteAvant = "32.0.16.1047", PiloteApres = "32.0.16.2147", NbAvant = 5, NbApres = 1 },
            };
        }
    }

    /// <summary>Relevé de chaleur d'une partie, une fois par minute (gardien). Rien n'est écrit pendant la partie.</summary>
    internal class SuiviChaleur
    {
        internal const int RelevesMin = 10;   // environ 10 minutes de jeu
        private string jeu = "";
        private DateTime debut, dernier;
        private readonly List<double> temperatures = new List<double>(), charges = new List<double>();

        /// <summary>À appeler chaque minute. exe : jeu ouvert, ou null. Renvoie la partie qui vient de finir (assez longue), sinon null.</summary>
        public PartieSuivie Minute(string exe, double temperature, double charge, DateTime maintenant)
        {
            PartieSuivie finie = null;
            if (jeu != "" && !jeu.Equals(exe ?? "", StringComparison.OrdinalIgnoreCase))
            {
                if (temperatures.Count >= RelevesMin)
                    finie = new PartieSuivie { Jeu = jeu, Debut = debut, Fin = dernier, Valeur = Vigie.Mediane(temperatures), Charge = charges.Count > 0 ? charges.Average() : -1 };
                jeu = "";
            }
            if (string.IsNullOrEmpty(exe)) return finie;
            if (jeu == "") { jeu = exe; debut = maintenant; temperatures.Clear(); charges.Clear(); }
            dernier = maintenant;
            if (temperature > 0 && temperature < 130) temperatures.Add(temperature);
            if (charge >= 0) charges.Add(charge);
            return finie;
        }
    }
}
