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

    /// <summary>5.33 : une page de l'album des créatures (un programme vu sur la planète).</summary>
    internal sealed class FicheCreature
    {
        public string Nom, Premier = "", Dernier = "", JourDore = "";
        public int Jours, Dore; public bool Monstre;
        /// <summary>Vue au moins 30 jours différents.</summary>
        public bool Legendaire { get { return Jours >= Croissance.JoursLegende; } }
        public FicheCreature Copie() { return (FicheCreature)MemberwiseClone(); }
    }

    internal static class Croissance
    {
        /// <summary>20 paliers qui changent la planète, puis des paliers « de légende » sans fin (une étoile d'or de plus
        /// dans sa couronne à chaque fois). Elle grandit aussi toute seule : chaque heure où le PC va bien lui donne de l'énergie.</summary>
        public static readonly Palier[] Paliers = CreerPaliers();
        public const int PaliersNommes = 20;
        private static Palier[] CreerPaliers()
        {
            var l = new List<Palier>
            {
                new Palier { Numero = 1, Seuil = 0,    Nom = "Jeune planète",      Apparition = "Une petite planète qui ne demande qu'à grandir." },
                new Palier { Numero = 2, Seuil = 40,   Nom = "Rivières",           Apparition = "Des rivières coulent sur tes continents." },
                new Palier { Numero = 3, Seuil = 120,  Nom = "Prairies fleuries",  Apparition = "Des fleurs couvrent tes prairies." },
                new Palier { Numero = 4, Seuil = 250,  Nom = "Village",            Apparition = "Un village s'est installé : ses fenêtres s'allument la nuit." },
                new Palier { Numero = 5, Seuil = 450,  Nom = "Lune",               Apparition = "Ta planète a maintenant sa propre lune." },
                new Palier { Numero = 6, Seuil = 750,  Nom = "Anneaux",            Apparition = "Des anneaux entourent ta planète." },
                new Palier { Numero = 7, Seuil = 1200, Nom = "Planète légendaire", Apparition = "Halo doré et deuxième lune : ta planète est légendaire." },
                new Palier { Numero = 8, Seuil = 1500, Nom = "Comète",             Apparition = "Une comète traverse ton ciel de temps en temps." },
                new Palier { Numero = 9, Seuil = 1850, Nom = "Cité lumineuse",     Apparition = "Ton village devient une petite ville, toute illuminée la nuit." },
                new Palier { Numero = 10, Seuil = 2250, Nom = "Forêt ancienne",    Apparition = "Tes arbres ont grandi : une vraie forêt ancienne." },
                new Palier { Numero = 11, Seuil = 2700, Nom = "Satellite",         Apparition = "Un petit satellite tourne autour de ta planète." },
                new Palier { Numero = 12, Seuil = 3200, Nom = "Phare",             Apparition = "Un phare veille sur la côte : son faisceau tourne la nuit." },
                new Palier { Numero = 13, Seuil = 3750, Nom = "Aurores éternelles", Apparition = "Les aurores dansent maintenant chaque nuit." },
                new Palier { Numero = 14, Seuil = 4350, Nom = "Troisième lune",    Apparition = "Une troisième lune rejoint les deux autres." },
                new Palier { Numero = 15, Seuil = 5000, Nom = "Nébuleuse",         Apparition = "Une nébuleuse colorée s'allume derrière ta planète." },
                new Palier { Numero = 16, Seuil = 5700, Nom = "Montgolfières",     Apparition = "Des montgolfières flottent autour de ta planète." },
                new Palier { Numero = 17, Seuil = 6450, Nom = "Étoile compagne",   Apparition = "Une petite étoile compagne brille au loin." },
                new Palier { Numero = 18, Seuil = 7250, Nom = "Ceinture d'astéroïdes", Apparition = "Une ceinture d'astéroïdes tourne autour de ta planète." },
                new Palier { Numero = 19, Seuil = 8100, Nom = "Arc-en-ciel",       Apparition = "Un arc-en-ciel apparaît le jour, au-dessus de ta planète." },
                new Palier { Numero = 20, Seuil = 9000, Nom = "Planète mythique",  Apparition = "Ta planète scintille d'or et d'arc-en-ciel : elle est mythique." },
            };
            // ensuite : des paliers de légende, tous les 1 000 points d'énergie (assez pour des années)
            for (int n = PaliersNommes + 1; n <= 99; n++)
                l.Add(new Palier { Numero = n, Seuil = 9000 + (n - PaliersNommes) * 1000, Nom = "Planète de légende", Apparition = "Une nouvelle étoile d'or rejoint la couronne de ta planète." });
            return l.ToArray();
        }
        public const int CaressesPourApprivoiser = 5;
        /// <summary>Album : une créature vue ce nombre de jours différents devient « légendaire ».</summary>
        public const int JoursLegende = 30;
        public static readonly int[] CapsAlbum = { 10, 25, 50, 100, 200 };
        private const int AlbumMax = 400, NouvellesRecompensees = 3;
        private static readonly string[] Surnoms = { "Pixel", "Biscuit", "Nougat", "Câline", "Bulle", "Praline", "Moustique", "Caramel", "Plume", "Gribouille", "Noisette", "Zigzag", "Mochi", "Pépite", "Tapioca", "Frimousse" };

        /// <summary>Vrai dans la planète en fond d'écran : elle seule enregistre. Dans la page de Velox, tout est en lecture.</summary>
        public static bool Ecrivain
        {
            get { return ecrivain; }
            set { lock (verrou) { if (ecrivain != value) { ecrivain = value; cache = null; } } }   // relu au changement
        }
        private static bool ecrivain;

        private sealed class Progres
        {
            public double Energie; public int Palier = 1, Serie, NoteMatin = -1; public bool Visite;
            public string Jour = "", JourRedemarrage = "", JourNettoyage = "", JourMissions = "", HeurePassive = "";
            public DateTime Demarrage = DateTime.MinValue, NettoyageVu = DateTime.MinValue, PalierMonte = DateTime.MinValue;
            public int Tenues = -1, Moities = -1, Ratees = -1;
            public List<string> Gains = new List<string>();   // « aaaa-mm-jj|points|texte », le plus récent en premier
            public List<Mission> Missions = new List<Mission>();
            public List<string> Journal = new List<string>();   // « aaaa-mm-jj|note|énergie gagnée|missions », 14 jours
            public string SemaineVue = "";
            public Dictionary<string, int> Affection = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Noms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, FicheCreature> Album = new Dictionary<string, FicheCreature>(StringComparer.OrdinalIgnoreCase);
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
                        p.Jour = Json.Texte(d, "jour"); p.JourRedemarrage = Json.Texte(d, "jourRedemarrage"); p.JourNettoyage = Json.Texte(d, "jourNettoyage"); p.JourMissions = Json.Texte(d, "jourMissions"); p.HeurePassive = Json.Texte(d, "heurePassive");
                        p.Demarrage = Date(Json.Texte(d, "demarrage")); p.NettoyageVu = Date(Json.Texte(d, "nettoyageVu")); p.PalierMonte = Date(Json.Texte(d, "palierMonte"));
                        p.Tenues = (int)Json.Long(d, "tenues", -1); p.Moities = (int)Json.Long(d, "moities", -1); p.Ratees = (int)Json.Long(d, "ratees", -1);
                        p.Gains = Json.Textes(d, "gains").Where(x => !string.IsNullOrEmpty(x)).Take(8).ToList();
                        p.Journal = Json.Textes(d, "journal").Where(x => x.Split('|').Length == 4).ToList(); p.SemaineVue = Json.Texte(d, "semaineVue");
                        p.Missions = Json.Textes(d, "missions").Select(x => x.Split('|')).Where(x => x.Length == 3).Select(x => new Mission { Id = x[0], Texte = x[1], Faite = x[2] == "1" }).ToList();
                        foreach (var x in Json.Textes(d, "album"))
                        {
                            var t = x.Split('|');   // nom|premier|dernier|jours|doré|jour doré|monstre
                            if (t.Length < 7 || t[0] == "" || !int.TryParse(t[3], out int j) || !int.TryParse(t[4], out int o)) continue;
                            p.Album[t[0]] = new FicheCreature { Nom = t[0], Premier = t[1], Dernier = t[2], Jours = Math.Max(1, j), Dore = Math.Max(0, o), JourDore = t[5], Monstre = t[6] == "1" };
                        }
                        foreach (var x in Json.Textes(d, "affection")) { var t = x.Split('|'); if (t.Length >= 2 && int.TryParse(t[1], out int n)) { p.Affection[t[0]] = n; if (t.Length >= 3 && t[2] != "") p.Noms[t[0]] = t[2]; } }
                    }
                }
                catch { }
                if (FichierPartage.Illisible(Fichier)) return cache ?? p;   // retenu un instant : ne pas garder (puis réécrire) une planète repartie de zéro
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
                { "jour", p.Jour }, { "jourRedemarrage", p.JourRedemarrage }, { "jourNettoyage", p.JourNettoyage }, { "jourMissions", p.JourMissions }, { "heurePassive", p.HeurePassive },
                { "demarrage", p.Demarrage.ToString("o") }, { "nettoyageVu", p.NettoyageVu.ToString("o") }, { "palierMonte", p.PalierMonte.ToString("o") },
                { "tenues", p.Tenues }, { "moities", p.Moities }, { "ratees", p.Ratees }, { "gains", p.Gains.Cast<object>().ToList() },
                { "journal", p.Journal.Cast<object>().ToList() }, { "semaineVue", p.SemaineVue },
                { "missions", p.Missions.Select(m => (object)(m.Id + "|" + m.Texte.Replace("|", " ") + "|" + (m.Faite ? "1" : "0"))).ToList() },
                { "album", p.Album.Values.Select(f => (object)string.Join("|", f.Nom, f.Premier, f.Dernier, f.Jours, f.Dore, f.JourDore, f.Monstre ? "1" : "0")).ToList() },
                { "affection", p.Affection.Select(a => (object)(a.Key + "|" + a.Value + "|" + (p.Noms.TryGetValue(a.Key, out var n) ? n : ""))).ToList() },
            };
            try { Directory.CreateDirectory(Chemins.Local); sale = !FichierSur.Ecrire(Fichier, Json.Ecrire(d)); } catch (Exception ex) { JournalDemarrage.Erreur("planète : progrès", ex); }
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

        private static void Gagner(Progres p, double points, string texte, bool montrer = true)
        {
            p.Energie = Math.Max(0, p.Energie + points);
            if (points != 0) Noter(p, gain: points);
            sale = true;
            if (!montrer) return;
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

        /// <summary>Les missions faisables maintenant, d'après l'état réel du PC.</summary>
        private static List<Mission> MissionsPossibles(EtatPlanete e)
        {
            var l = new List<Mission>();
            if (e.JoursAllume >= 2) l.Add(new Mission { Id = "redemarrer", Texte = "Redémarre ton PC (« Redémarrer », pas « Arrêter »)" });
            if (e.TempGo >= .5) l.Add(new Mission { Id = "nettoyer", Texte = "Fais un nettoyage avec Velox" });
            if (e.Programmes.Any(x => x.MemoireMo > 2500 || x.Cpu > 35)) l.Add(new Mission { Id = "gourmand", Texte = "Ferme un programme qui dévore ta mémoire (depuis la planète)" });
            if (e.Sante < 80 && e.NoteVelox >= 0) l.Add(new Mission { Id = "note", Texte = "Fais monter la note de ton PC (corrige un point dans Velox)" });
            try { if (Temoin.MoteurTemoin.Reglages.Actif) l.Add(new Mission { Id = "temoin", Texte = "Réponds à la question du soir du Témoin" }); } catch { }
            // toujours faisables : elles changent d'un jour à l'autre
            var jeu = new List<Mission>
            {
                new Mission { Id = "caresse", Texte = "Caresse une créature (laisse ta souris dessus)" },
                new Mission { Id = "tourner", Texte = "Fais tourner ta planète (glisse-la avec la souris)" },
                new Mission { Id = "regarder", Texte = "Clique sur une créature pour voir ce qu'elle consomme" },
            };
            int decale = DateTime.Today.DayOfYear % jeu.Count;
            l.AddRange(jeu.Skip(decale).Concat(jeu.Take(decale)));
            return l;
        }

        /// <summary>Choisit les missions du jour (3, toujours faisables aujourd'hui).</summary>
        private static void ChoisirMissions(Progres p, EtatPlanete e) { p.Missions = MissionsPossibles(e).Take(3).ToList(); }

        /// <summary>Dans la journée : une mission devenue impossible (plus de monstre, plus rien à nettoyer…) est remplacée
        /// par une autre, au lieu de rester bloquée jusqu'au lendemain.</summary>
        private static void ActualiserMissions(Progres p, EtatPlanete e)
        {
            var possibles = MissionsPossibles(e);
            for (int i = 0; i < p.Missions.Count; i++)
            {
                var m = p.Missions[i];
                if (m.Faite || possibles.Any(x => x.Id == m.Id)) continue;
                var autre = possibles.FirstOrDefault(x => !p.Missions.Any(y => y.Id == x.Id));
                if (autre != null) { p.Missions[i] = autre; sale = true; }
            }
            if (p.Missions.Count < 3)
                foreach (var x in possibles) { if (p.Missions.Count >= 3) break; if (!p.Missions.Any(y => y.Id == x.Id)) { p.Missions.Add(x); sale = true; } }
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
                else if (e.Ok) ActualiserMissions(p, e);

                // 1 bis. elle grandit toute seule : chaque heure où le PC va bien donne un peu d'énergie
                string heure = DateTime.Now.ToString("yyyy-MM-dd HH");
                if (e.Ok && p.HeurePassive != heure)
                {
                    if (p.HeurePassive != "" && !e.Morte && e.Sante >= 60) Gagner(p, e.Sante >= 85 ? 3 : 2, "Une heure en forme", false);
                    p.HeurePassive = heure; sale = true;
                }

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

        // ------------------------------------------------------------------ actions venues de la fenêtre de Velox
        // Seule la planète en fond d'écran écrit le fichier. Une caresse ou une mission faite dans la page de Velox est
        // notée dans un petit fichier d'événements, que la planète applique dans les secondes qui suivent (avant, elle
        // était perdue : la mission revenait « à faire » au bout de 20 secondes).
        private static string FichierEvenements { get { return Path.Combine(Chemins.Local, "planete-evenements.txt"); } }
        private static void Transmettre(string ligne)
        {
            if (Ecrivain) return;
            try { lock (verrou) { Directory.CreateDirectory(Chemins.Local); File.AppendAllText(FichierEvenements, ligne.Replace("\n", " ") + "\n"); cacheLu = DateTime.Now; } }   // (le cache modifié reste affiché)
            catch { }
        }

        /// <summary>Planète en fond d'écran : applique les actions faites dans la fenêtre de Velox.</summary>
        public static void AppliquerEvenements()
        {
            if (!Ecrivain) return;
            string[] lignes;
            try
            {
                if (!File.Exists(FichierEvenements)) return;
                string tmp = FichierEvenements + ".lu";
                File.Move(FichierEvenements, tmp, true);   // pris d'un coup : rien n'est appliqué deux fois
                lignes = File.ReadAllLines(tmp); File.Delete(tmp);
            }
            catch { return; }
            foreach (var l in lignes.Take(200))
            {
                var t = l.Split('|');
                try
                {
                    switch (t[0])
                    {
                        case "caresse": if (t.Length > 1) Caresser(t[1]); break;
                        case "renommer": if (t.Length > 1) Renommer(t[1]); break;
                        case "ferme": ProgrammeFerme(); break;
                        case "mission": if (t.Length > 1) Mission(t[1]); break;
                        case "visite": Visite(t.Length > 1 && t[1] == "1"); break;
                        case "bilan": BilanVu(); break;
                    }
                }
                catch { }
            }
        }

        /// <summary>Une mission « de jeu » faite sur la planète (tourner, regarder).</summary>
        public static void Mission(string id)
        {
            lock (verrou)
            {
                var p = Lire();
                if (!p.Missions.Any(x => x.Id == id && !x.Faite)) return;
                if (!Ecrivain) { Transmettre("mission|" + id); var m = p.Missions.First(x => x.Id == id); m.Faite = true; return; }
                Accomplir(p, id); MajPalier(p); if (sale) Ecrire(p);
            }
        }

        /// <summary>Une caresse sur la créature d'un programme. Renvoie son affection (et lui donne un nom quand elle est apprivoisée).</summary>
        public static int Caresser(string programme)
        {
            if (string.IsNullOrEmpty(programme)) return 0;
            lock (verrou)
            {
                var p = Lire();
                Transmettre("caresse|" + programme);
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
                Transmettre("renommer|" + programme);
                int i = (Array.IndexOf(Surnoms, ancien) + 1 + Surnoms.Length) % Surnoms.Length;
                p.Noms[programme] = Surnoms[i]; sale = true; Ecrire(p);
                return Surnoms[i];
            }
        }

        /// <summary>5.33 : une créature passe sur la planète. Elle entre dans l'album (ou y gagne un jour de plus).
        /// Seule la planète qui écrit le note ; rien ne change si elle a déjà été notée aujourd'hui.</summary>
        public static void Voir(string programme, bool doree, bool monstre)
        {
            if (string.IsNullOrWhiteSpace(programme) || programme.Contains("|")) return;
            lock (verrou)
            {
                if (!Ecrivain) return;
                var p = Lire();
                string jour = DateTime.Today.ToString("yyyy-MM-dd");
                bool change = false;
                if (!p.Album.TryGetValue(programme, out var f))
                {
                    if (p.Album.Count >= AlbumMax)
                    {
                        // album plein : la page la moins vue laisse sa place
                        var moins = p.Album.Values.Where(x => !p.Noms.ContainsKey(x.Nom)).OrderBy(x => x.Jours).ThenBy(x => x.Dernier, StringComparer.Ordinal).FirstOrDefault();
                        if (moins == null) return;
                        p.Album.Remove(moins.Nom);
                    }
                    f = new FicheCreature { Nom = programme, Premier = jour, Dernier = jour, Jours = 1 };
                    p.Album[programme] = f; change = true;
                    // un peu d'énergie pour les 3 premières découvertes du jour, et un bonus à chaque cap de l'album
                    if (p.Album.Values.Count(x => x.Premier == jour) <= NouvellesRecompensees) Gagner(p, 1, "Nouvelle créature dans l'album");
                    if (CapsAlbum.Contains(p.Album.Count)) Gagner(p, 10, "Nouveau cap de l'album des créatures");
                }
                else if (f.Dernier != jour)
                {
                    f.Dernier = jour; f.Jours = Math.Min(9999, f.Jours + 1); change = true;
                    if (f.Jours == JoursLegende) Gagner(p, 5, "Créature légendaire dans l'album");
                }
                if (doree && f.JourDore != jour)
                {
                    if (f.Dore == 0) Gagner(p, 2, "Créature dorée dans l'album");
                    f.Dore = Math.Min(9999, f.Dore + 1); f.JourDore = jour; change = true;
                }
                if (monstre && !f.Monstre) { f.Monstre = true; change = true; }
                if (!change) return;
                sale = true; MajPalier(p); Ecrire(p);
            }
        }

        /// <summary>Un programme fermé depuis la planète (mission « gourmand »).</summary>
        public static void ProgrammeFerme() { Transmettre("ferme"); lock (verrou) { var p = Lire(); Accomplir(p, "gourmand"); MajPalier(p); if (sale) Ecrire(p); } }

        /// <summary>Visite de découverte terminée (ou à revoir).</summary>
        public static void Visite(bool faite) { Transmettre("visite|" + (faite ? "1" : "0")); lock (verrou) { var p = Lire(); p.Visite = faite; sale = true; Ecrire(p); } }

        /// <summary>Clé de la semaine à résumer : le dimanche à partir de 18 h, ou le lundi (celle qui vient de finir).</summary>
        private static string CleSemaine()
        {
            var n = DateTime.Now;
            if (n.DayOfWeek == DayOfWeek.Sunday && n.Hour >= 18) return n.Date.ToString("yyyy-MM-dd");
            if (n.DayOfWeek == DayOfWeek.Monday) return n.Date.AddDays(-1).ToString("yyyy-MM-dd");
            return null;
        }

        /// <summary>Le bilan de la semaine a été montré.</summary>
        public static void BilanVu() { Transmettre("bilan"); lock (verrou) { var p = Lire(); p.SemaineVue = CleSemaine() ?? p.SemaineVue; sale = true; Ecrire(p); } }

        /// <summary>Résumé de la journée (pour le Témoin, le soir) : missions faites, énergie gagnée, palier.</summary>
        public sealed class Journee { public int Faites, Total, Palier; public double Gain, Energie, SeuilSuivant; public string NomPalier, NomSuivant; }
        public static Journee Aujourdhui()
        {
            lock (verrou)
            {
                var p = Lire();
                string jour = DateTime.Today.ToString("yyyy-MM-dd");
                var l = p.Journal.FirstOrDefault(x => x.StartsWith(jour + "|"))?.Split('|');
                var pal = Paliers[Math.Max(1, Math.Min(Paliers.Length, p.Palier)) - 1];
                var suivant = pal.Numero < Paliers.Length ? Paliers[pal.Numero] : null;
                bool missionsDuJour = p.JourMissions == jour;
                return new Journee
                {
                    Faites = missionsDuJour ? p.Missions.Count(m => m.Faite) : 0, Total = missionsDuJour ? p.Missions.Count : 0,
                    Gain = l != null && double.TryParse(l[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var g) ? g : 0,
                    Palier = pal.Numero, NomPalier = pal.Nom, Energie = p.Energie, SeuilSuivant = suivant?.Seuil ?? pal.Seuil, NomSuivant = suivant?.Nom,
                };
            }
        }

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
                e.Album = p.Album.Values.Select(f => f.Copie()).ToList();
            }
        }
    }
}
