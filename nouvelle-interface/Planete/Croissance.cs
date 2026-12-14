// Velox - la planète qui grandit. Les bonnes habitudes donnent de l'énergie (une bonne note de Velox chaque jour, une
// série de jours en forme, un nettoyage, un redémarrage, une promesse tenue au Témoin, les missions du jour) ;
// l'énergie fait passer des paliers visibles sur la planète (rivières, fleurs, village, lune, anneaux…). Une
// mauvaise note ou une promesse non tenue en reprend : la planète peut redescendre. Les créatures caressées
// s'apprivoisent et reçoivent un nom. Seule la planète en fond d'écran écrit ce fichier ; la page de Velox le lit.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed class Palier
    {
        public int Numero; public double Seuil; public string Nom, Apparition;
    }

    internal sealed class Mission
    {
        public string Id, Texte; public bool Faite;
    }

    internal static class Croissance
    {
        public static readonly Palier[] Paliers =
        {
            new Palier { Numero = 1, Seuil = 0,    Nom = "Jeune planète",      Apparition = "Une petite planète qui ne demande qu'à grandir." },
            new Palier { Numero = 2, Seuil = 40,   Nom = "Rivières",           Apparition = "Des rivières coulent sur tes continents." },
            new Palier { Numero = 3, Seuil = 120,  Nom = "Prairies fleuries",  Apparition = "Des fleurs couvrent tes prairies." },
            new Palier { Numero = 4, Seuil = 250,  Nom = "Village",            Apparition = "Un village s'est installé : ses fenêtres s'allument la nuit." },
            new Palier { Numero = 5, Seuil = 450,  Nom = "Lune",               Apparition = "Ta planète a maintenant sa propre lune." },
            new Palier { Numero = 6, Seuil = 750,  Nom = "Anneaux",            Apparition = "Des anneaux entourent ta planète." },
            new Palier { Numero = 7, Seuil = 1200, Nom = "Planète légendaire", Apparition = "Halo doré et deuxième lune : ta planète est légendaire." },
        };
        public const int CaressesPourApprivoiser = 5;
        private static readonly string[] Surnoms = { "Pixel", "Biscuit", "Nougat", "Câline", "Bulle", "Praline", "Moustique", "Caramel", "Plume", "Gribouille", "Noisette", "Zigzag", "Mochi", "Pépite", "Tapioca", "Frimousse" };

        /// <summary>Vrai dans la planète en fond d'écran : elle seule enregistre. Dans la page de Velox, tout est en lecture.</summary>
        public static bool Ecrivain;

        private sealed class Progres
        {
            public double Energie; public int Palier = 1, Serie, NoteMatin = -1; public bool Visite;
            public string Jour = "", JourRedemarrage = "", JourNettoyage = "", JourMissions = "";
            public DateTime Demarrage = DateTime.MinValue, NettoyageVu = DateTime.MinValue, PalierMonte = DateTime.MinValue;
            public int Tenues = -1, Moities = -1, Ratees = -1;
            public List<string> Gains = new List<string>();   // « aaaa-mm-jj|points|texte », le plus récent en premier
            public List<Mission> Missions = new List<Mission>();
            public List<string> Journal = new List<string>();   // « aaaa-mm-jj|note|énergie gagnée|missions », 14 jours
            public string SemaineVue = "";
            public Dictionary<string, int> Affection = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static string Fichier { get { return Path.Combine(Chemins.Local, "planete-progres.json"); } }
        private static readonly object verrou = new object();
        private static Progres cache; private static DateTime cacheLu = DateTime.MinValue; private static bool sale;

        private static Progres Lire()
        {
            lock (verrou)
            {
                // l'écrivain garde sa copie en mémoire (il est seul à écrire) ; les lecteurs relisent toutes les 20 s
                if (cache != null && (Ecrivain || (DateTime.Now - cacheLu).TotalSeconds < 20)) return cache;
                var p = new Progres();
                try
                {
                    if (Json.LireFichier(Fichier) is Dictionary<string, object> d)
                    {
                        p.Energie = Json.Double(d, "energie"); p.Palier = Math.Max(1, Math.Min(Paliers.Length, (int)Json.Long(d, "palier", 1))); p.Serie = (int)Json.Long(d, "serie");
                        p.NoteMatin = (int)Json.Long(d, "noteMatin", -1); p.Visite = Json.Bool(d, "visite");
                        p.Jour = Json.Texte(d, "jour"); p.JourRedemarrage = Json.Texte(d, "jourRedemarrage"); p.JourNettoyage = Json.Texte(d, "jourNettoyage"); p.JourMissions = Json.Texte(d, "jourMissions");
                        p.Demarrage = Date(Json.Texte(d, "demarrage")); p.NettoyageVu = Date(Json.Texte(d, "nettoyageVu")); p.PalierMonte = Date(Json.Texte(d, "palierMonte"));
                        p.Tenues = (int)Json.Long(d, "tenues", -1); p.Moities = (int)Json.Long(d, "moities", -1); p.Ratees = (int)Json.Long(d, "ratees", -1);
                        p.Gains = Json.Textes(d, "gains").Where(x => !string.IsNullOrEmpty(x)).Take(8).ToList();
                        p.Journal = Json.Textes(d, "journal").Where(x => x.Split('|').Length == 4).ToList(); p.SemaineVue = Json.Texte(d, "semaineVue");
                        p.Missions = Json.Textes(d, "missions").Select(x => x.Split('|')).Where(x => x.Length == 3).Select(x => new Mission { Id = x[0], Texte = x[1], Faite = x[2] == "1" }).ToList();
                        foreach (var x in Json.Textes(d, "affection")) { var t = x.Split('|'); if (t.Length >= 2 && int.TryParse(t[1], out int n)) { p.Affection[t[0]] = n; if (t.Length >= 3 && t[2] != "") p.Noms[t[0]] = t[2]; } }
                    }
                }
                catch { }
                cache = p; cacheLu = DateTime.Now;
                return p;
            }
        }

        private static void Ecrire(Progres p)
        {
            if (!Ecrivain) return;
            var d = new Dictionary<string, object>
            {
                { "energie", Math.Round(p.Energie, 1) }, { "palier", p.Palier }, { "serie", p.Serie }, { "noteMatin", p.NoteMatin }, { "visite", p.Visite },
                { "jour", p.Jour }, { "jourRedemarrage", p.JourRedemarrage }, { "jourNettoyage", p.JourNettoyage }, { "jourMissions", p.JourMissions },
                { "demarrage", p.Demarrage.ToString("o") }, { "nettoyageVu", p.NettoyageVu.ToString("o") }, { "palierMonte", p.PalierMonte.ToString("o") },
                { "tenues", p.Tenues }, { "moities", p.Moities }, { "ratees", p.Ratees }, { "gains", p.Gains.Cast<object>().ToList() },
                { "journal", p.Journal.Cast<object>().ToList() }, { "semaineVue", p.SemaineVue },
                { "missions", p.Missions.Select(m => (object)(m.Id + "|" + m.Texte.Replace("|", " ") + "|" + (m.Faite ? "1" : "0"))).ToList() },
                { "affection", p.Affection.Select(a => (object)(a.Key + "|" + a.Value + "|" + (p.Noms.TryGetValue(a.Key, out var n) ? n : ""))).ToList() },
            };
            try { Directory.CreateDirectory(Chemins.Local); FichierSur.Ecrire(Fichier, Json.Ecrire(d)); sale = false; } catch (Exception ex) { JournalDemarrage.Erreur("planète : progrès", ex); }
        }

        private static DateTime Date(string s) { return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.MinValue; }

        /// <summary>Ligne du jour dans le journal (créée au besoin), découpée : [jour, note, gain, missions].</summary>
        private static void Noter(Progres p, int note = -1, double gain = 0, int missions = 0)
        {
            string jour = DateTime.Today.ToString("yyyy-MM-dd");
            int i = p.Journal.FindIndex(x => x.StartsWith(jour + "|"));
            string[] c = i >= 0 ? p.Journal[i].Split('|') : new[] { jour, "-1", "0", "0" };
            if (note >= 0) c[1] = note.ToString();
            c[2] = Math.Round(double.Parse(c[2], CultureInfo.InvariantCulture) + gain).ToString(CultureInfo.InvariantCulture);
            c[3] = (int.Parse(c[3]) + missions).ToString();
            string l = string.Join("|", c);
            if (i >= 0) p.Journal[i] = l; else p.Journal.Add(l);
            if (p.Journal.Count > 14) p.Journal.RemoveRange(0, p.Journal.Count - 14);
        }

        private static void Gagner(Progres p, double points, string texte)
        {
            p.Energie = Math.Max(0, p.Energie + points);
            if (points != 0) Noter(p, gain: points);
            p.Gains.Insert(0, DateTime.Now.ToString("yyyy-MM-dd") + "|" + (points >= 0 ? "+" : "") + Math.Round(points) + "|" + texte);
            if (p.Gains.Count > 8) p.Gains.RemoveRange(8, p.Gains.Count - 8);
            sale = true;
        }

        private static void Accomplir(Progres p, string id)
        {
            var m = p.Missions.FirstOrDefault(x => x.Id == id && !x.Faite);
            if (m == null) return;
            m.Faite = true; Noter(p, missions: 1); Gagner(p, 10, "Mission accomplie");
            if (p.Missions.All(x => x.Faite)) Gagner(p, 10, "Toutes les missions du jour");
        }

        /// <summary>Choisit les missions du jour d'après l'état réel du PC (au plus 3, toujours faisables aujourd'hui).</summary>
        private static void ChoisirMissions(Progres p, EtatPlanete e)
        {
            var l = new List<Mission>();
            if (e.JoursAllume >= 2) l.Add(new Mission { Id = "redemarrer", Texte = "Redémarre ton PC" });
            if (e.TempGo >= .5) l.Add(new Mission { Id = "nettoyer", Texte = "Fais un nettoyage avec Velox" });
            if (e.Programmes.Any(x => x.MemoireMo > 2500 || x.Cpu > 35)) l.Add(new Mission { Id = "gourmand", Texte = "Ferme un programme qui dévore ta mémoire (depuis la planète)" });
            if (e.Sante < 80 && e.NoteVelox >= 0) l.Add(new Mission { Id = "note", Texte = "Fais monter la note de ton PC (corrige un point dans Velox)" });
            try { if (Temoin.MoteurTemoin.Reglages.Actif) l.Add(new Mission { Id = "temoin", Texte = "Réponds à la question du soir du Témoin" }); } catch { }
            l.Add(new Mission { Id = "caresse", Texte = "Caresse une créature (laisse ta souris dessus)" });
            p.Missions = l.Take(3).ToList();
        }

        /// <summary>Planète en fond d'écran, une fois par minute : compte les bonnes (et mauvaises) habitudes.</summary>
        public static void Avancer(EtatPlanete e)
        {
            lock (verrou)
            {
                var p = Lire();
                string jour = DateTime.Today.ToString("yyyy-MM-dd"), hier = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");

                // 1. la note du jour (une fois par jour) et la série de jours en forme
                if (e.Ok && p.Jour != jour)
                {
                    int note = e.Sante;
                    if (note >= 70) p.Serie = p.Jour == hier ? p.Serie + 1 : 1; else p.Serie = 0;
                    if (note >= 85) Gagner(p, 12, "Journée en pleine forme");
                    else if (note >= 70) Gagner(p, 8, "Bonne journée");
                    else if (note >= 50) Gagner(p, 3, "Journée correcte");
                    else if (note < 40) Gagner(p, -10, "PC en mauvais état");
                    if (p.Serie >= 3) Gagner(p, Math.Min(p.Serie, 10), "Jours en forme d'affilée");
                    p.Jour = jour; p.NoteMatin = note; Noter(p, note: note); sale = true;
                }
                if (e.Ok && p.JourMissions != jour) { ChoisirMissions(p, e); p.JourMissions = jour; sale = true; }

                // 2. un redémarrage (au plus un compté par jour)
                var demarrage = DateTime.Now.AddMilliseconds(-Environment.TickCount64);
                if (Math.Abs((demarrage - p.Demarrage).TotalMinutes) > 3)
                {
                    if (p.Demarrage != DateTime.MinValue && p.JourRedemarrage != jour) { Gagner(p, 6, "Redémarrage"); p.JourRedemarrage = jour; Accomplir(p, "redemarrer"); }
                    p.Demarrage = demarrage; sale = true;
                }

                // 3. un nettoyage (au plus un compté par jour)
                if (e.Nettoyage > p.NettoyageVu)
                {
                    if (p.NettoyageVu != DateTime.MinValue && p.JourNettoyage != jour) { Gagner(p, 15, "Nettoyage"); p.JourNettoyage = jour; Accomplir(p, "nettoyer"); }
                    p.NettoyageVu = e.Nettoyage; sale = true;
                }

                // 4. la note qui remonte dans la journée
                if (p.NoteMatin >= 0 && e.NoteVelox > p.NoteMatin) Accomplir(p, "note");

                // 5. le Témoin : promesses vérifiées, question du soir répondue
                try
                {
                    Temoin.MoteurTemoin.Charger();
                    var entrees = Temoin.MoteurTemoin.Entrees;
                    if (entrees.Any(x => x.Date.Date == DateTime.Today)) Accomplir(p, "temoin");
                    var verdicts = entrees.SelectMany(x => x.Engagements).Select(g => g.Verdict).ToList();
                    int t = verdicts.Count(v => v == "kept"), m = verdicts.Count(v => v == "partial"), r = verdicts.Count(v => v == "broken");
                    if (p.Tenues >= 0)
                    {
                        if (t > p.Tenues) Gagner(p, 20 * (t - p.Tenues), "Promesse tenue");
                        if (m > p.Moities) Gagner(p, 8 * (m - p.Moities), "Promesse tenue à moitié");
                        if (r > p.Ratees) Gagner(p, -6 * (r - p.Ratees), "Promesse pas tenue");
                    }
                    if (t != p.Tenues || m != p.Moities || r != p.Ratees) { p.Tenues = t; p.Moities = m; p.Ratees = r; sale = true; }
                }
                catch { }

                MajPalier(p);
                if (sale) Ecrire(p);
            }
            Remplir(e);
        }

        /// <summary>Palier d'après l'énergie (il ne redescend que 15 points sous son seuil : pas de va-et-vient).</summary>
        private static void MajPalier(Progres p)
        {
            int vise = Paliers.Last(x => p.Energie >= x.Seuil).Numero;
            if (vise > p.Palier)
            {
                p.Palier = vise; p.PalierMonte = DateTime.Now;
                Gagner(p, 0, "Nouveau palier");
                JournalDemarrage.Noter("Planète : palier " + vise + " atteint (" + Math.Round(p.Energie) + " d'énergie).");
            }
            else if (vise < p.Palier && p.Energie < Paliers[p.Palier - 1].Seuil - 15) { p.Palier = vise; Gagner(p, 0, "Palier perdu"); }
        }

        /// <summary>Une caresse sur la créature d'un programme. Renvoie son affection (et lui donne un nom quand elle est apprivoisée).</summary>
        public static int Caresser(string programme)
        {
            if (string.IsNullOrEmpty(programme)) return 0;
            lock (verrou)
            {
                var p = Lire();
                p.Affection.TryGetValue(programme, out int n); n = Math.Min(99, n + 1); p.Affection[programme] = n;
                if (n >= CaressesPourApprivoiser && !p.Noms.ContainsKey(programme))
                {
                    p.Noms[programme] = Surnoms[(int)((uint)Hash(programme) % (uint)Surnoms.Length)];
                    Gagner(p, 5, "Créature apprivoisée");
                }
                Accomplir(p, "caresse");
                sale = true; MajPalier(p); Ecrire(p);
                return n;
            }
        }
        private static int Hash(string s) { int h = 17; foreach (char c in s.ToLowerInvariant()) h = h * 31 + c; return h; }   // stable d'un lancement à l'autre

        /// <summary>Donne un autre nom à une créature apprivoisée.</summary>
        public static string Renommer(string programme)
        {
            lock (verrou)
            {
                var p = Lire();
                if (!p.Noms.TryGetValue(programme, out var ancien)) return null;
                int i = (Array.IndexOf(Surnoms, ancien) + 1 + Surnoms.Length) % Surnoms.Length;
                p.Noms[programme] = Surnoms[i]; sale = true; Ecrire(p);
                return Surnoms[i];
            }
        }

        /// <summary>Un programme fermé depuis la planète (mission « gourmand »).</summary>
        public static void ProgrammeFerme() { lock (verrou) { var p = Lire(); Accomplir(p, "gourmand"); MajPalier(p); if (sale) Ecrire(p); } }

        /// <summary>Visite de découverte terminée (ou à revoir).</summary>
        public static void Visite(bool faite) { lock (verrou) { var p = Lire(); p.Visite = faite; sale = true; Ecrire(p); } }

        /// <summary>Clé de la semaine à résumer : le dimanche à partir de 18 h, ou le lundi (celle qui vient de finir).</summary>
        private static string CleSemaine()
        {
            var n = DateTime.Now;
            if (n.DayOfWeek == DayOfWeek.Sunday && n.Hour >= 18) return n.Date.ToString("yyyy-MM-dd");
            if (n.DayOfWeek == DayOfWeek.Monday) return n.Date.AddDays(-1).ToString("yyyy-MM-dd");
            return null;
        }

        /// <summary>Le bilan de la semaine a été montré.</summary>
        public static void BilanVu() { lock (verrou) { var p = Lire(); p.SemaineVue = CleSemaine() ?? p.SemaineVue; sale = true; Ecrire(p); } }

        /// <summary>Copie les progrès dans l'état affiché (planète et page de Velox).</summary>
        public static void Remplir(EtatPlanete e)
        {
            lock (verrou)
            {
                var p = Lire();
                var pal = Paliers[Math.Max(1, Math.Min(Paliers.Length, p.Palier)) - 1];
                var suivant = pal.Numero < Paliers.Length ? Paliers[pal.Numero] : null;
                e.Palier = pal.Numero; e.Energie = p.Energie; e.NomPalier = pal.Nom; e.Serie = p.Serie;
                e.SeuilPalier = pal.Seuil; e.SeuilSuivant = suivant?.Seuil ?? pal.Seuil; e.NomSuivant = suivant?.Nom;
                e.PalierMonte = p.PalierMonte; e.VisiteFaite = p.Visite;
                e.Gains = p.Gains.Select(g => g.Split('|')).Where(x => x.Length == 3 && x[1] != "0" && x[1] != "+0").Take(3).Select(x => x[1] + "  " + Langue.T(x[2])).ToList();
                // les 7 derniers jours
                var semaine = p.Journal.Select(x => x.Split('|')).Where(x => DateTime.TryParse(x[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var j) && (DateTime.Today - j).TotalDays < 7).ToList();
                var notes = semaine.Select(x => int.Parse(x[1])).Where(x => x >= 0).ToList();
                e.SemaineJours = semaine.Count; e.SemaineGain = (int)semaine.Sum(x => double.Parse(x[2], CultureInfo.InvariantCulture)); e.SemaineMissions = semaine.Sum(x => int.Parse(x[3]));
                e.SemaineNote = notes.Count > 0 ? (int)Math.Round(notes.Average()) : e.Sante;
                string cle = CleSemaine();
                e.BilanSemaine = cle != null && cle != p.SemaineVue && semaine.Count >= 3;
                e.Missions = p.Missions.Select(m => new Mission { Id = m.Id, Texte = m.Texte, Faite = m.Faite }).ToList();
                e.Affection = new Dictionary<string, int>(p.Affection, StringComparer.OrdinalIgnoreCase);
                e.Surnoms = new Dictionary<string, string>(p.Noms, StringComparer.OrdinalIgnoreCase);
            }
        }
    }
}
