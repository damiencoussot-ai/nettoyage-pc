// Velox 5 - le Témoin : agent personnel (carnet, question du soir, promesses vérifiées).
// Chaque soir, une question ; la réponse est gardée dans un carnet LOCAL (%LOCALAPPDATA%\NettoyagePC\temoin).
// Le Témoin repère les engagements (« je vais finir… », « d'ici mars… ») et, sans prévenir, ressort des semaines
// plus tard ce qui a été dit : tenu (une fleur pousse sur la planète), à moitié (un bourgeon) ou pas tenu (une pierre).
// Cerveau : IA sur le PC (Ollama, comme l'assistant) si elle répond, sinon le relais Premium de Velox (la clé d'API
// reste sur le serveur, jamais dans le programme), sinon des questions toutes prêtes : le Témoin marche toujours.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace NettoyagePC.Nouveau.Temoin
{
    internal sealed class Engagement { public string Id, Texte; public DateTime VerifierApres; public string Verdict; }   // kept, partial, broken
    internal sealed class Entree { public string Id, Question, Texte, Reaction; public DateTime Date; public List<Engagement> Engagements = new List<Engagement>(); }
    internal sealed class Confrontation { public string Id, EntreeId, EngagementId, Ligne, Verdict, Commentaire; public DateTime Date, Repondu; public int Jours; }
    internal sealed class Rappel { public string Id, Texte; public DateTime Quand; public bool Fait; }
    internal sealed class MessageTemoin { public string Role, Texte; public DateTime Date; }

    internal sealed class ReglagesTemoin
    {
        public bool Actif = true, OuvrirSeul = true;
        public string Prenom = "", HeureSoir = "21:30", SilenceDebut = "23:30", SilenceFin = "09:00";
        public double ParSemaine = 2; public int AgeMinJours = 21;
        public string Cerveau = "auto";   // auto, local, relais, aucun
    }

    internal static class MoteurTemoin
    {
        // ------------------------------------------------------------------ stockage
        private static readonly object verrou = new object();
        public static string Dossier { get { return Path.Combine(Chemins.Local, "temoin"); } }
        private static string FichierCarnet { get { return Path.Combine(Dossier, "carnet.json"); } }
        private static string FichierReglages { get { return Path.Combine(Dossier, "reglages.json"); } }

        public static List<Entree> Entrees = new List<Entree>();
        public static List<Confrontation> Confrontations = new List<Confrontation>();
        public static List<Rappel> Rappels = new List<Rappel>();
        public static List<string> Alertes = new List<string>();
        public static List<MessageTemoin> Discussion = new List<MessageTemoin>();
        public static Dictionary<string, string> Posees = new Dictionary<string, string>();   // date → question
        public static string QuestionEnAttente; public static DateTime QuestionDate;
        public static Confrontation ConfrontationEnAttente;
        public static DateTime ProchaineConfrontation;
        public static ReglagesTemoin Reglages = new ReglagesTemoin();
        private static bool charge, exemple; private static DateTime lu, luReglages; private static long luTaille = -1;
        // le carnet est partagé par deux processus (la planète, qui pose la question du soir, et la fenêtre de Velox) :
        // chaque modification relit le fichier, change, puis réécrit, sous ce verrou commun aux deux
        private static readonly Mutex carnetPartage = CreerVerrouPartage();
        private static Mutex CreerVerrouPartage() { try { return new Mutex(false, @"Local\NettoyagePC-Temoin-Carnet"); } catch { return null; } }
        public static event Action Change;

        private static string D(DateTime d) { return d == default ? "" : d.ToString("o", CultureInfo.InvariantCulture); }
        private static DateTime P(string s) { DateTime d; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out d) ? d : default; }
        private static string Id() { return Guid.NewGuid().ToString("N").Substring(0, 10); }

        public static void Charger(bool forcer = false)
        {
            lock (verrou)
            {
                if (exemple) return;
                try
                {
                    // réglages relus dès qu'ils changent (l'autre processus les voit tout de suite, pas au prochain carnet)
                    var fr = new FileInfo(FichierReglages);
                    DateTime tr = fr.Exists ? fr.LastWriteTimeUtc : default;
                    var r = !charge || forcer || tr != luReglages ? Json.LireFichier(FichierReglages) as Dictionary<string, object> : null;
                    luReglages = FichierPartage.Illisible(FichierReglages) ? default : tr;
                    if (r != null)
                    {
                        Reglages.Actif = Json.Bool(r, "actif", true); Reglages.OuvrirSeul = Json.Bool(r, "ouvrirSeul", true);
                        Reglages.Prenom = Json.Texte(r, "prenom"); Reglages.HeureSoir = Heure(Json.Texte(r, "heureSoir", "21:30"), "21:30");
                        Reglages.SilenceDebut = Heure(Json.Texte(r, "silenceDebut", "23:30"), "23:30"); Reglages.SilenceFin = Heure(Json.Texte(r, "silenceFin", "09:00"), "09:00");
                        Reglages.ParSemaine = Math.Max(0, Math.Min(14, Json.Double(r, "parSemaine", 2))); Reglages.AgeMinJours = (int)Math.Max(1, Math.Min(365, Json.Long(r, "ageMinJours", 21)));
                        Reglages.Cerveau = Json.Texte(r, "cerveau", "auto");
                        cerveauCache = null;
                    }
                    var fi = new FileInfo(FichierCarnet);
                    DateTime t = fi.Exists ? fi.LastWriteTimeUtc : default; long taille = fi.Exists ? fi.Length : -1;
                    if (charge && !forcer && t == lu && taille == luTaille) return;
                    charge = true; lu = t; luTaille = taille;
                    var d = Json.LireFichier(FichierCarnet) as Dictionary<string, object>;
                    if (d == null && FichierPartage.Illisible(FichierCarnet)) { charge = false; return; }   // retenu un instant : relu au prochain passage, jamais réécrit vide
                    if (d == null) { if (ProchaineConfrontation == default) PlanifierConfrontation(true); return; }
                    Entrees = Json.Objets(Json.Valeur(d, "entrees")).Select(x => new Entree
                    {
                        Id = Json.Texte(x, "id"), Question = Json.Texte(x, "question"), Texte = Json.Texte(x, "texte"), Reaction = Json.Texte(x, "reaction"), Date = P(Json.Texte(x, "date")),
                        Engagements = Json.Objets(Json.Valeur(x, "engagements")).Select(g => new Engagement { Id = Json.Texte(g, "id"), Texte = Json.Texte(g, "texte"), VerifierApres = P(Json.Texte(g, "verifierApres")), Verdict = NullSiVide(Json.Texte(g, "verdict")) }).ToList()
                    }).ToList();
                    Confrontations = Json.Objets(Json.Valeur(d, "confrontations")).Select(LireConf).ToList();
                    Rappels = Json.Objets(Json.Valeur(d, "rappels")).Select(x => new Rappel { Id = Json.Texte(x, "id"), Texte = Json.Texte(x, "texte"), Quand = P(Json.Texte(x, "quand")), Fait = Json.Bool(x, "fait") }).ToList();
                    Alertes = Json.Textes(d, "alertes");
                    Discussion = Json.Objets(Json.Valeur(d, "discussion")).Select(x => new MessageTemoin { Role = Json.Texte(x, "role"), Texte = Json.Texte(x, "texte"), Date = P(Json.Texte(x, "date")) }).ToList();
                    Posees = new Dictionary<string, string>();
                    var p = Json.Dict(d, "posees"); if (p != null) foreach (var kv in p) Posees[kv.Key] = Convert.ToString(kv.Value);
                    QuestionEnAttente = NullSiVide(Json.Texte(d, "question")); QuestionDate = P(Json.Texte(d, "questionDate"));
                    var ce = Json.Dict(d, "confrontation"); ConfrontationEnAttente = ce != null ? LireConf(ce) : null;
                    ProchaineConfrontation = P(Json.Texte(d, "prochaine"));
                    if (ProchaineConfrontation == default) PlanifierConfrontation(true);
                }
                catch (Exception ex) { JournalDemarrage.Erreur("Témoin : lecture du carnet", ex); }
            }
        }
        private static string NullSiVide(string s) { return string.IsNullOrEmpty(s) ? null : s; }
        private static string Heure(string s, string defaut) { return Regex.IsMatch(s ?? "", @"^([01]\d|2[0-3]):[0-5]\d$") ? s : defaut; }
        private static Confrontation LireConf(Dictionary<string, object> x)
        {
            return new Confrontation { Id = Json.Texte(x, "id"), EntreeId = Json.Texte(x, "entree"), EngagementId = NullSiVide(Json.Texte(x, "engagement")), Ligne = Json.Texte(x, "ligne"), Verdict = NullSiVide(Json.Texte(x, "verdict")), Commentaire = Json.Texte(x, "commentaire"), Date = P(Json.Texte(x, "date")), Repondu = P(Json.Texte(x, "repondu")), Jours = (int)Json.Long(x, "jours") };
        }
        private static Dictionary<string, object> Conf(Confrontation c)
        {
            return new Dictionary<string, object> { { "id", c.Id }, { "entree", c.EntreeId }, { "engagement", c.EngagementId ?? "" }, { "ligne", c.Ligne }, { "verdict", c.Verdict ?? "" }, { "commentaire", c.Commentaire ?? "" }, { "date", D(c.Date) }, { "repondu", D(c.Repondu) }, { "jours", c.Jours } };
        }

        /// <summary>Change le carnet sans rien perdre de ce que l'autre processus vient d'écrire : relecture, changement,
        /// écriture, d'un seul tenant. Les listes sont recopiées avant d'être changées : un affichage en train de les
        /// parcourir (autre fil) garde l'ancienne version intacte au lieu de planter.</summary>
        private static void Modifier(Action changer)
        {
            bool pris = false;
            try
            {
                try { pris = carnetPartage?.WaitOne(5000) ?? false; } catch (AbandonedMutexException) { pris = true; }
                lock (verrou)
                {
                    Charger();
                    Entrees = new List<Entree>(Entrees); Confrontations = new List<Confrontation>(Confrontations); Rappels = new List<Rappel>(Rappels);
                    Alertes = new List<string>(Alertes); Discussion = new List<MessageTemoin>(Discussion); Posees = new Dictionary<string, string>(Posees);
                    changer();
                    Ecrire();
                }
            }
            finally { if (pris) try { carnetPartage.ReleaseMutex(); } catch { } }
            try { Change?.Invoke(); } catch { }
        }

        private static void Ecrire()
        {
            if (exemple) return;
            lock (verrou)
            {
                try
                {
                    Directory.CreateDirectory(Dossier);
                    var d = new Dictionary<string, object>
                    {
                        { "entrees", Entrees.Select(e => (object)new Dictionary<string, object> { { "id", e.Id }, { "question", e.Question }, { "texte", e.Texte }, { "reaction", e.Reaction ?? "" }, { "date", D(e.Date) },
                            { "engagements", e.Engagements.Select(g => (object)new Dictionary<string, object> { { "id", g.Id }, { "texte", g.Texte }, { "verifierApres", D(g.VerifierApres) }, { "verdict", g.Verdict ?? "" } }).ToArray() } }).ToArray() },
                        { "confrontations", Confrontations.Select(c => (object)Conf(c)).ToArray() },
                        { "rappels", Rappels.Select(r => (object)new Dictionary<string, object> { { "id", r.Id }, { "texte", r.Texte }, { "quand", D(r.Quand) }, { "fait", r.Fait } }).ToArray() },
                        { "alertes", Alertes.ToArray() },
                        { "discussion", Discussion.Skip(Math.Max(0, Discussion.Count - 60)).Select(m => (object)new Dictionary<string, object> { { "role", m.Role }, { "texte", m.Texte }, { "date", D(m.Date) } }).ToArray() },
                        { "posees", Posees.ToDictionary(k => k.Key, k => (object)k.Value) },
                        { "question", QuestionEnAttente ?? "" }, { "questionDate", D(QuestionDate) },
                        { "confrontation", ConfrontationEnAttente != null ? (object)Conf(ConfrontationEnAttente) : null },
                        { "prochaine", D(ProchaineConfrontation) },
                    };
                    FichierSur.Ecrire(FichierCarnet, Json.Ecrire(d));
                    var fi = new FileInfo(FichierCarnet); lu = fi.LastWriteTimeUtc; luTaille = fi.Length;
                }
                catch (Exception ex) { JournalDemarrage.Erreur("Témoin : écriture du carnet", ex); }
            }
        }

        public static void SauverReglages()
        {
            try
            {
                Directory.CreateDirectory(Dossier);
                var r = Reglages;
                FichierSur.Ecrire(FichierReglages, Json.Ecrire(new Dictionary<string, object> { { "actif", r.Actif }, { "ouvrirSeul", r.OuvrirSeul }, { "prenom", r.Prenom ?? "" }, { "heureSoir", r.HeureSoir }, { "silenceDebut", r.SilenceDebut }, { "silenceFin", r.SilenceFin }, { "parSemaine", r.ParSemaine }, { "ageMinJours", r.AgeMinJours }, { "cerveau", r.Cerveau } }));
            }
            catch (Exception ex) { JournalDemarrage.Erreur("Témoin : écriture des réglages", ex); }
            cerveauCache = null;
            try { Change?.Invoke(); } catch { }
        }

        /// <summary>(captures) carnet d'exemple en mémoire : rien n'est lu ni écrit.</summary>
        public static void ChargerExemple()
        {
            charge = true; exemple = true;
            var e1 = new Entree { Id = "a1", Date = DateTime.Now.AddDays(-74), Question = "Qu'est-ce que tu veux avoir terminé d'ici la fin du mois ?", Texte = "Je vais finir l'appli Décode et la mettre sur le Play Store. Et arrêter de commencer trois projets en même temps." };
            e1.Engagements.Add(new Engagement { Id = "g1", Texte = "Finir Décode et la publier sur le Play Store", VerifierApres = DateTime.Now.AddDays(-44) });
            e1.Engagements.Add(new Engagement { Id = "g2", Texte = "Arrêter de commencer trois projets en même temps", VerifierApres = DateTime.Now.AddDays(-44), Verdict = "broken" });
            var e2 = new Entree { Id = "a2", Date = DateTime.Now.AddDays(-12), Question = "À qui tu dois une réponse ou un appel ?", Texte = "À ma mère. Je l'appelle dimanche, promis." };
            e2.Engagements.Add(new Engagement { Id = "g3", Texte = "Appeler maman dimanche", VerifierApres = DateTime.Now.AddDays(-5), Verdict = "kept" });
            Entrees = new List<Entree> { e1, e2 };
            Confrontations = new List<Confrontation>
            {
                new Confrontation { Id = "c1", EntreeId = "a1", EngagementId = "g2", Verdict = "broken", Date = DateTime.Now.AddDays(-30), Repondu = DateTime.Now.AddDays(-30) },
                new Confrontation { Id = "c2", EntreeId = "a2", EngagementId = "g3", Verdict = "kept", Date = DateTime.Now.AddDays(-4), Repondu = DateTime.Now.AddDays(-4) },
            };
            ConfrontationEnAttente = new Confrontation { Id = "c3", EntreeId = "a1", EngagementId = "g1", Date = DateTime.Now, Jours = 74, Ligne = "Il y a 74 jours, tu jurais que Décode serait sur le Play Store avant la fin du mois. Je ne l'y vois pas. Tenu ou pas ?" };
            QuestionEnAttente = "Qu'est-ce que tu as lâché cette semaine ?"; QuestionDate = DateTime.Now;
            Reglages = new ReglagesTemoin { Prenom = "Damien" };
        }

        // ------------------------------------------------------------------ jardin (pour la planète)
        public static void Jardin(out int fleurs, out int bourgeons, out int pierres, List<string> textes)
        {
            Charger();
            lock (verrou)
            {
                var faits = Confrontations.Where(c => c.Verdict != null).ToList();
                fleurs = faits.Count(c => c.Verdict == "kept"); bourgeons = faits.Count(c => c.Verdict == "partial"); pierres = faits.Count(c => c.Verdict == "broken");
                if (textes == null) return;
                foreach (var v in new[] { "kept", "partial", "broken" })
                    foreach (var c in faits.Where(c => c.Verdict == v))
                    {
                        var e = Entrees.FirstOrDefault(x => x.Id == c.EntreeId);
                        var g = e?.Engagements.FirstOrDefault(x => x.Id == c.EngagementId);
                        textes.Add(g?.Texte ?? e?.Question ?? Langue.T("Souvenir supprimé"));
                    }
            }
        }

        /// <summary>Le Témoin attend-il quelque chose (question, souvenir à confronter, rappel) ?</summary>
        public static string Attente()
        {
            Charger();
            if (!Reglages.Actif) return null;
            if (Alertes.Count > 0) return "rappel";
            if (ConfrontationEnAttente != null) return "confrontation";
            if (QuestionEnAttente != null) return "question";
            return null;
        }

        public static string Nom { get { return string.IsNullOrWhiteSpace(Reglages.Prenom) ? Langue.T("toi") : Reglages.Prenom.Trim(); } }

        // ------------------------------------------------------------------ cerveau
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        /// <summary>Relais IA de Velox Premium (même service que les licences) : vérifie la clé, puis transmet à l'IA.</summary>
        public const string Relais = "https://velox-licences.nettoyagepcai.workers.dev/v1/ia";
        private static string cerveauCache; private static DateTime cerveauLe;

        /// <summary>« local:modèle », « relais » ou null (aucune IA).</summary>
        public static string Cerveau(bool forcer = false)
        {
            if (!forcer && cerveauCache != null && (DateTime.Now - cerveauLe).TotalSeconds < 60) return cerveauCache == "" ? null : cerveauCache;
            string mode = Reglages.Cerveau ?? "auto", r = "";
            if (mode == "auto" || mode == "local")
            {
                var m = Assistant.Modeles();
                if (m != null && m.Count > 0) r = "local:" + Assistant.Conseille(m);
            }
            if (r == "" && (mode == "auto" || mode == "relais") && Licence.Premium) r = "relais";
            cerveauCache = r; cerveauLe = DateTime.Now;
            return r == "" ? null : r;
        }

        public static string NomCerveau()
        {
            string c = Cerveau();
            if (c == null) return Langue.T("Sans IA : questions toutes prêtes");
            if (c == "relais") return Langue.T("IA en ligne de Velox Premium");
            return Langue.T("IA sur ton PC") + " · " + c.Substring(6);
        }

        /// <summary>Demande à l'IA choisie ; si elle échoue en mode automatique, essaie l'autre (IA du PC ↔ IA en ligne).</summary>
        private static string Demander(List<(string Role, string Texte)> messages, double temperature, int maxi)
        {
            string c = Cerveau();
            if (c == null) throw new InvalidOperationException("aucune IA");
            try { return DemanderA(c, messages, temperature, maxi); }
            catch (Exception premier)
            {
                JournalDemarrage.Noter("Témoin : " + (c == "relais" ? "IA en ligne" : "IA du PC") + " en échec (" + premier.Message + ")");
                if ((Reglages.Cerveau ?? "auto") != "auto") throw;
                string autre = null;
                if (c == "relais") { var m = Securise(() => Assistant.Modeles()).ToList(); if (m.Count > 0) autre = "local:" + Assistant.Conseille(m); }
                else if (Licence.Premium) autre = "relais";
                if (autre == null) throw;
                return DemanderA(autre, messages, temperature, maxi);
            }
        }

        private static string DemanderA(string c, List<(string Role, string Texte)> messages, double temperature, int maxi)
        {
            if (c.StartsWith("local:"))
            {
                var corps = new Dictionary<string, object>
                {
                    { "model", c.Substring(6) }, { "stream", false }, { "options", new Dictionary<string, object> { { "temperature", temperature }, { "num_predict", maxi } } },
                    { "messages", messages.Select(m => (object)new Dictionary<string, object> { { "role", m.Role }, { "content", m.Texte } }).ToArray() }
                };
                var rep = http.PostAsync(Assistant.Adresse + "/api/chat", new StringContent(Json.Compact(corps), Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
                var d = Json.Lire(rep.Content.ReadAsStringAsync().GetAwaiter().GetResult()) as Dictionary<string, object>;
                if (!rep.IsSuccessStatusCode) throw new InvalidOperationException("IA locale : " + Json.Texte(d, "error", ((int)rep.StatusCode).ToString()));
                return Nettoyer(Json.Texte(Json.Dict(d, "message"), "content"));
            }
            else
            {
                string cle, instance; Licence.Identifiants(out cle, out instance);
                var corps = new Dictionary<string, object>
                {
                    { "license_key", cle }, { "instance_id", instance }, { "temperature", temperature }, { "max_tokens", maxi },
                    { "messages", messages.Select(m => (object)new Dictionary<string, object> { { "role", m.Role }, { "content", m.Texte } }).ToArray() }
                };
                var req = new HttpRequestMessage(HttpMethod.Post, Relais) { Content = new StringContent(Json.Compact(corps), Encoding.UTF8, "application/json") };
                req.Headers.UserAgent.ParseAdd("NettoyagePC/" + Appli.Version);
                var rep = http.SendAsync(req).GetAwaiter().GetResult();
                var d = Json.Lire(rep.Content.ReadAsStringAsync().GetAwaiter().GetResult()) as Dictionary<string, object>;
                if (!rep.IsSuccessStatusCode) throw new InvalidOperationException(Json.Texte(d, "error", Langue.T("Le relais IA de Velox ne répond pas.")));
                return Nettoyer(Json.Texte(d, "texte"));
            }
        }
        private static string Nettoyer(string t) { t = t ?? ""; int i = t.IndexOf("</think>", StringComparison.Ordinal); if (i >= 0) t = t.Substring(i + 8); return t.Trim(); }

        private static string Persona()
        {
            return string.Format("Tu es le Témoin, l'agent personnel de {0} dans Velox. Tu vis sur sa « planète », une petite planète animée sur son fond d'écran qui reflète l'état réel de son PC. " +
                "Tu es direct, curieux, un peu taquin, jamais flatteur, jamais moralisateur, jamais thérapeute. Tu tutoies. Français naturel, phrases courtes, pas de listes sauf si on t'en demande. " +
                "Tu te souviens de ce que {0} t'a dit (extraits fournis) et tu le confrontes à ses propres paroles quand c'est utile. Si une information n'est pas dans le contexte, tu dis que tu ne sais pas.", Nom);
        }

        // ------------------------------------------------------------------ question du soir
        public static readonly string[] Banque =
        {
            "Qu'est-ce qui t'a énervé aujourd'hui ?", "Qu'est-ce que tu veux avoir fait dans un an ?", "Qu'est-ce que tu repousses depuis trop longtemps ?",
            "De quoi tu es fier aujourd'hui, même un petit truc ?", "Qu'est-ce que tu veux avoir terminé d'ici la fin du mois ?", "Qui t'a manqué récemment ?",
            "Si demain tu ne devais faire qu'une seule chose utile, ce serait quoi ?", "Qu'est-ce que tu as appris aujourd'hui ?", "Quelle décision tu évites de prendre en ce moment ?",
            "Qu'est-ce qui t'a fait perdre du temps cette semaine ?", "Quel projet tu as commencé et jamais fini ? Pourquoi ?", "Qu'est-ce qui t'a fait rire aujourd'hui ?",
            "Qu'est-ce que tu dirais au toi d'il y a un an ?", "Qu'est-ce que tu veux arrêter de faire ?", "Quel risque tu devrais prendre et que tu ne prends pas ?",
            "À qui tu dois une réponse ou un appel ?", "Qu'est-ce que tu as promis à quelqu'un récemment ?", "Quelle habitude tu veux installer, et à partir de quand ?",
            "Qu'est-ce que tu as remis à demain aujourd'hui ?", "Qu'est-ce qui compte vraiment pour toi en ce moment ?", "Qu'est-ce que tu aimerais pouvoir dire de toi dans un an ?",
        };

        public static string FaireQuestion()
        {
            Charger();
            var recentes = Posees.Values.Reverse().Take(25).ToList();
            var libres = Banque.Select(q => Langue.T(q)).Where(q => !recentes.Contains(q)).ToList();
            if (libres.Count == 0) libres = Banque.Select(q => Langue.T(q)).ToList();
            var rnd = new Random();
            if (rnd.NextDouble() < .34 || Cerveau() == null) return libres[rnd.Next(libres.Count)];
            try
            {
                string passe = string.Join("\n", Entrees.Skip(Math.Max(0, Entrees.Count - 6)).Select(e => "- " + e.Date.ToString("d MMMM", CultureInfo.GetCultureInfo("fr-FR")) + " — Q : " + e.Question + " — R : " + Court(e.Texte, 220)));
                string q = Demander(new List<(string, string)>
                {
                    ("system", Persona()),
                    ("user", "Date : " + DateTime.Now.ToString("dddd d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR")) + ".\nDernières réponses :\n" + (passe == "" ? "(aucune)" : passe) +
                        "\n\nQuestions déjà posées (ne pas répéter) :\n" + string.Join("\n", recentes.Take(15)) +
                        "\n\nÉcris LA question du soir : une seule, courte (15 mots au plus), personnelle, concrète, qui pousse à dire quelque chose de vrai ou à prendre un engagement. Parfois rebondis sur une réponse passée. Rien d'autre que la question."),
                }, .95, 60).Split('\n')[0].Trim().Trim('"', '«', '»', ' ');
                if (q.Length > 8 && q.Length < 160) return q.EndsWith("?") ? q : q + " ?";
            }
            catch (Exception ex) { JournalDemarrage.Noter("Témoin : question par l'IA impossible (" + ex.Message + ")"); }
            return libres[rnd.Next(libres.Count)];
        }

        public static string PoserMaintenant()
        {
            string q = FaireQuestion();
            Modifier(() => { QuestionEnAttente = q; QuestionDate = DateTime.Now; Posees[DateTime.Now.ToString("yyyy-MM-dd")] = q; });
            return q;
        }

        public static void PasCeSoir() { Modifier(() => QuestionEnAttente = null); }

        private static readonly Regex MotifEngagement = new Regex(@"([^.!?\n]*\b(je vais|je veux|je dois|il faut que je|je compte|je me promets|d'ici|dans un an|avant la fin)\b[^.!?\n]*)", RegexOptions.IgnoreCase);

        public static Entree Repondre(string texte)
        {
            texte = (texte ?? "").Trim();
            if (texte.Length > 4000) texte = texte.Substring(0, 4000);
            string question = QuestionEnAttente ?? Langue.T("Note libre");
            var e = new Entree { Id = Id(), Date = DateTime.Now, Question = question, Texte = texte, Reaction = Langue.T("C'est noté. Je m'en souviendrai.") };
            bool fait = false;
            if (texte != "" && Cerveau() != null)
            {
                try
                {
                    string brut = Demander(new List<(string, string)>
                    {
                        ("system", Persona()),
                        ("user", "Question du soir : " + question + "\nRéponse de " + Nom + " : " + texte + "\n\nRéponds en JSON strict, sans texte autour :\n{\"engagements\":[{\"texte\":\"...\",\"jours\":30}],\"reaction\":\"...\"}\n" +
                            "- engagements : uniquement les intentions explicites (ce qu'il dit vouloir faire, arrêter, finir), reformulées à la 1re personne, courtes. « jours » : dans combien de jours vérifier (selon l'échéance dite, sinon 30). Liste vide si aucune.\n" +
                            "- reaction : une ou deux phrases à lui, directes, qui relancent ou piquent un peu. Pas de flatterie."),
                    }, .2, 350);
                    int a = brut.IndexOf('{'), z = brut.LastIndexOf('}');
                    var d = a >= 0 && z > a ? Json.Lire(brut.Substring(a, z - a + 1)) as Dictionary<string, object> : null;
                    if (d != null)
                    {
                        foreach (var g in Json.Objets(Json.Valeur(d, "engagements")).Take(4))
                        {
                            string t = Json.Texte(g, "texte").Trim();
                            if (t != "") e.Engagements.Add(new Engagement { Id = Id(), Texte = Court(t, 200), VerifierApres = DateTime.Now.AddDays(Math.Max(1, Math.Min(400, Json.Long(g, "jours", 30)))) });
                        }
                        string r = Json.Texte(d, "reaction").Trim(); if (r != "") e.Reaction = Court(r, 400);
                        fait = true;
                    }
                }
                catch (Exception ex) { JournalDemarrage.Noter("Témoin : analyse par l'IA impossible (" + ex.Message + ")"); }
            }
            if (!fait)
                foreach (Match m in MotifEngagement.Matches(texte))
                {
                    string t = m.Groups[1].Value.Trim();
                    if (t.Length > 8 && t.Length < 200 && e.Engagements.Count < 3) e.Engagements.Add(new Engagement { Id = Id(), Texte = t, VerifierApres = DateTime.Now.AddDays(30) });
                }
            Modifier(() => { Entrees.Add(e); QuestionEnAttente = null; });
            return e;
        }

        // ------------------------------------------------------------------ souvenirs ressortis
        private static void PlanifierConfrontation(bool premiere = false)
        {
            double parSemaine = Math.Max(.25, Reglages.ParSemaine);
            double heures = Math.Max(10, -Math.Log(1 - new Random().NextDouble()) * 7 * 24 / parSemaine);
            if (premiere) heures = Math.Max(heures, 48);
            ProchaineConfrontation = DateTime.Now.AddHours(heures);
        }

        private static (Entree, Engagement)? Choisir(bool forcer)
        {
            var maintenant = DateTime.Now;
            double ageMin = forcer ? 1 / 24.0 : Reglages.AgeMinJours;
            var recents = new HashSet<string>(Confrontations.Where(c => (maintenant - c.Date).TotalDays < 60).Select(c => c.EntreeId));
            var candidats = new List<(Entree, Engagement, double)>();
            foreach (var e in Entrees)
            {
                double age = (maintenant - e.Date).TotalDays;
                foreach (var g in e.Engagements.Where(g => g.Verdict == null))
                    if (forcer || maintenant >= g.VerifierApres || age >= ageMin) candidats.Add((e, g, 3 + age / 30));
                if (!recents.Contains(e.Id) && e.Engagements.Count == 0 && e.Texte != "" && age >= ageMin) candidats.Add((e, null, 1 + age / 60));
            }
            if (candidats.Count == 0) return null;
            double r = new Random().NextDouble() * candidats.Sum(c => c.Item3);
            foreach (var c in candidats) { r -= c.Item3; if (r <= 0) return (c.Item1, c.Item2); }
            var dernier = candidats[candidats.Count - 1]; return (dernier.Item1, dernier.Item2);
        }

        public static bool Confronter(bool forcer)
        {
            Charger();
            var choix = Choisir(forcer);
            if (choix == null) { if (!forcer) Modifier(() => ProchaineConfrontation = DateTime.Now.AddHours(6)); return false; }
            var (e, g) = choix.Value;
            int jours = Math.Max(1, (int)Math.Round((DateTime.Now - e.Date).TotalDays));
            string quand = jours < 60 ? string.Format(Langue.T("il y a {0} jours"), jours) : string.Format(Langue.T("il y a {0} mois"), (int)Math.Round(jours / 30.0));
            string ligne = g != null ? string.Format(Langue.T("{0}, tu disais : « {1} ». Alors, c'est fait ?"), Majuscule(quand), g.Texte)
                                     : string.Format(Langue.T("{0}, à la question « {1} », voilà ce que tu as répondu. Tu penses toujours pareil ?"), Majuscule(quand), e.Question);
            if (Cerveau() != null)
            {
                try
                {
                    string l = Demander(new List<(string, string)>
                    {
                        ("system", Persona()),
                        ("user", Majuscule(quand) + ", à la question « " + e.Question + " », " + Nom + " a répondu : « " + Court(e.Texte, 600) + " »\n" +
                            (g != null ? "Engagement pris : " + g.Texte : "Pas d'engagement explicite : demande s'il pense toujours pareil, ou ce qui a changé.") +
                            "\n\nÉcris une ou deux phrases pour le confronter à ses propres paroles maintenant. Direct, sans méchanceté gratuite, termine par une question fermée (tenu ou pas ?)."),
                    }, .8, 120).Trim('"');
                    if (l.Length > 10) ligne = l;
                }
                catch (Exception ex) { JournalDemarrage.Noter("Témoin : confrontation par l'IA impossible (" + ex.Message + ")"); }
            }
            Modifier(() =>
            {
                ConfrontationEnAttente = new Confrontation { Id = Id(), Date = DateTime.Now, EntreeId = e.Id, EngagementId = g?.Id, Ligne = ligne, Jours = jours };
                PlanifierConfrontation();
            });
            return true;
        }

        public static void Verdict(string verdict, string commentaire)
        {
            if (verdict != "kept" && verdict != "partial" && verdict != "broken") return;
            Modifier(() =>
            {
                var c = ConfrontationEnAttente; if (c == null) return;
                c.Verdict = verdict; c.Commentaire = Court(commentaire ?? "", 500); c.Repondu = DateTime.Now;
                Confrontations.Add(c);
                var g = Entrees.FirstOrDefault(e => e.Id == c.EntreeId)?.Engagements.FirstOrDefault(x => x.Id == c.EngagementId);
                if (g != null) g.Verdict = verdict;
                ConfrontationEnAttente = null;
            });
        }

        public static void Supprimer(string id)
        {
            Modifier(() =>
            {
                Entrees.RemoveAll(e => e.Id == id);
                if (ConfrontationEnAttente != null && ConfrontationEnAttente.EntreeId == id) ConfrontationEnAttente = null;
            });
        }

        public static void AlerteVue() { Modifier(() => { if (Alertes.Count > 0) Alertes.RemoveAt(0); }); }

        // ------------------------------------------------------------------ discussion
        private static readonly Regex BaliseRappel = new Regex(@"\[\[RAPPEL\|([^|\]]+)\|([^\]]+)\]\]"), BaliseEngagement = new Regex(@"\[\[ENGAGEMENT\|([^|\]]+)(?:\|(\d+))?\]\]");

        public static string Parler(string message, out List<string> notes)
        {
            notes = new List<string>();
            message = Court((message ?? "").Trim(), 2000);
            if (message == "") return "";
            Modifier(() => Discussion.Add(new MessageTemoin { Role = "user", Texte = message, Date = DateTime.Now }));
            string reponse; var ajouts = new List<Action>();
            if (Cerveau() == null)
                reponse = SansIa(message, notes, ajouts) ?? Langue.T("Je n'ai pas encore d'IA pour discuter librement. Installe Ollama (gratuit, sur ton PC) depuis l'assistant de Velox, ou passe à Velox Premium pour l'IA en ligne. Je sais déjà te dire tes promesses, l'état de ton PC et noter un rappel.");
            else
            {
                Func<Entree, string> f = e => "- " + e.Date.ToString("yyyy-MM-dd") + " — Q : " + e.Question + " — R : " + Court(e.Texte, 300);
                var mots = new HashSet<string>(Regex.Matches(message.ToLowerInvariant(), @"\w{4,}").Cast<Match>().Select(m => m.Value));
                var recents = Entrees.Skip(Math.Max(0, Entrees.Count - 4)).ToList();
                var lies = Entrees.Where(e => !recents.Contains(e)).Select(e => (e, n: mots.Count(m => (e.Question + " " + e.Texte).ToLowerInvariant().Contains(m)))).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(5).Select(x => x.e);
                var ouverts = Entrees.SelectMany(e => e.Engagements.Where(g => g.Verdict == null).Select(g => "- " + g.Texte + " (pris le " + e.Date.ToString("yyyy-MM-dd") + ")")).Take(10);
                var verifies = Entrees.SelectMany(e => e.Engagements.Where(g => g.Verdict != null).Select(g => "- " + g.Texte + " → " + (g.Verdict == "kept" ? "tenu" : g.Verdict == "partial" ? "à moitié" : "pas tenu"))).Take(8);
                var rappels = Rappels.Where(r => !r.Fait).Select(r => "- " + r.Quand.ToString("yyyy-MM-dd HH:mm") + " : " + r.Texte).Take(8);
                string contexte = "Date et heure : " + DateTime.Now.ToString("dddd d MMMM yyyy HH:mm", CultureInfo.GetCultureInfo("fr-FR")) + ".\nÉtat du PC : " + string.Join(" ; ", Securise(() => EtatPc.Lignes()).Take(8)) +
                    "\n\nRéponses récentes :\n" + Liste(recents.Select(f)) + "\n\nExtraits liés :\n" + Liste(lies.Select(f)) + "\n\nEngagements en cours :\n" + Liste(ouverts) +
                    "\n\nEngagements vérifiés :\n" + Liste(verifies) + "\n\nRappels programmés :\n" + Liste(rappels);
                string actions = "Tu peux agir en ajoutant à la FIN de ta réponse (balises retirées de l'affichage) :\n[[RAPPEL|AAAA-MM-JJ HH:MM|texte]] pour un rappel à cette heure.\n[[ENGAGEMENT|texte|jours]] pour noter un engagement qu'il vient de prendre (vérifié dans « jours »).\nSeulement s'il le demande ou s'engage clairement. Calcule les dates à partir de la date fournie.";
                var hist = new List<(string, string)> { ("system", Persona() + "\n\n" + actions + "\n\nCONTEXTE\n" + contexte) };
                lock (verrou) hist.AddRange(Discussion.Skip(Math.Max(0, Discussion.Count - 12)).Select(m => (m.Role, m.Texte)));
                try { reponse = Actions(Demander(hist, .7, 500), notes, ajouts); }
                catch (Exception ex)
                {
                    JournalDemarrage.Noter("Témoin : aucune IA n'a répondu (" + ex.Message + ")");
                    ajouts.Clear(); notes.Clear();
                    reponse = SansIa(message, notes, ajouts) ?? Langue.T("Mon IA ne répond pas pour l'instant (connexion ou service indisponible). Je réessaierai : en attendant, je sais te dire tes promesses, l'état de ton PC et noter un rappel.");
                }
            }
            Modifier(() => { foreach (var a in ajouts) a(); Discussion.Add(new MessageTemoin { Role = "assistant", Texte = reponse, Date = DateTime.Now }); });
            return reponse;
        }
        // ------------------------------------------------------------------ réponses sans IA
        private static readonly Regex DemandeRappel = new Regex(@"rappel(?:le|les)?[- ]?moi\s+(?<jour>aujourd'hui|ce soir|demain|apr[eè]s[- ]demain|lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche)?\s*(?:à|a|vers)?\s*(?<h>\d{1,2})\s*(?:h|:|heures?)\s*(?<m>\d{2})?\s*(?:de |d'|que |pour )?(?<quoi>.*)$", RegexOptions.IgnoreCase);

        /// <summary>Ce que le Témoin sait faire sans IA : tes promesses, l'état du PC, un rappel, ce que tu disais il y a un mois.
        /// Null si la demande sort de ça.</summary>
        private static string SansIa(string message, List<string> notes, List<Action> ajouts)
        {
            string m = message.ToLowerInvariant();
            var r = DemandeRappel.Match(message.Trim());
            if (r.Success)
            {
                int h = int.Parse(r.Groups["h"].Value), mi = r.Groups["m"].Success ? int.Parse(r.Groups["m"].Value) : 0;
                if (h > 23 || mi > 59) return Langue.T("Je n'ai pas compris l'heure. Dis par exemple : « rappelle-moi demain à 18 h d'appeler ma mère ».");
                string j = r.Groups["jour"].Value.ToLowerInvariant(); var d = DateTime.Today;
                if (j == "demain") d = d.AddDays(1);
                else if (j.StartsWith("apr")) d = d.AddDays(2);
                else if (j != "" && j != "aujourd'hui" && j != "ce soir")
                {
                    var jours = new[] { "dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi" };
                    int cible = Array.IndexOf(jours, j), ecart = (cible - (int)d.DayOfWeek + 7) % 7; d = d.AddDays(ecart == 0 ? 7 : ecart);
                }
                var quand = d.AddHours(h).AddMinutes(mi);
                if (j == "" && quand <= DateTime.Now) quand = quand.AddDays(1);
                string quoi = r.Groups["quoi"].Value.Trim().TrimEnd('.', '!', ' ');
                if (quoi == "") quoi = Langue.T("Rappel");
                quoi = char.ToUpper(quoi[0]) + quoi.Substring(1);
                var rappel = new Rappel { Id = Id(), Quand = quand, Texte = Court(quoi, 300) };
                ajouts.Add(() => Rappels.Add(rappel));
                notes.Add(string.Format(Langue.T("Rappel programmé le {0} : {1}"), quand.ToString("dd/MM 'à' HH:mm"), quoi));
                return string.Format(Langue.T("C'est noté : {0}, je te rappelle « {1} »."), quand.ToString("dddd d MMMM 'à' HH'h'mm", Langue.Culture), quoi);
            }
            if (Regex.IsMatch(m, @"promis|promesse|engag"))
            {
                var ouverts = Entrees.SelectMany(e => e.Engagements.Where(g => g.Verdict == null).Select(g => "• " + g.Texte + " (" + e.Date.ToString("d MMMM", Langue.Culture) + ")")).Take(8).ToList();
                if (ouverts.Count == 0) return Langue.T("Rien en cours : tu ne m'as encore rien promis. Réponds à la question du soir, je noterai ce que tu t'engages à faire.");
                return Langue.T("Ce que tu m'as promis et que je n'ai pas encore vérifié :") + "\n" + string.Join("\n", ouverts);
            }
            if (Regex.IsMatch(m, @"comment va|(état|etat|santé|sante).{0,12}(pc|ordi)|mon pc|mon ordi"))
            {
                var l = Securise(() => EtatPc.Lignes()).Take(6).ToList();
                return l.Count == 0 ? Langue.T("Je n'arrive pas à lire l'état du PC pour l'instant.") : Langue.T("Voilà ton PC en ce moment :") + "\n" + string.Join("\n", l.Select(x => "• " + x));
            }
            if (Regex.IsMatch(m, @"il y a (un|1) mois|le mois dernier"))
            {
                var vieux = Entrees.Where(e => (DateTime.Now - e.Date).TotalDays >= 20 && (DateTime.Now - e.Date).TotalDays <= 45).Take(3).ToList();
                if (vieux.Count == 0) return Langue.T("Je n'ai rien de toi d'il y a un mois : le carnet est encore jeune.");
                return Langue.T("Il y a environ un mois, tu disais :") + "\n" + string.Join("\n", vieux.Select(e => "• " + e.Date.ToString("d MMMM", Langue.Culture) + " : « " + Court(e.Texte, 160) + " »"));
            }
            return null;
        }

        private static IEnumerable<string> Securise(Func<IEnumerable<string>> f) { try { return f() ?? new string[0]; } catch { return new string[0]; } }
        private static string Liste(IEnumerable<string> l) { var t = string.Join("\n", l); return t == "" ? "(rien)" : t; }

        /// <summary>Balises de l'IA → rappels et engagements (appliqués par l'appelant, dans la même écriture du carnet).</summary>
        private static string Actions(string brut, List<string> notes, List<Action> ajouts)
        {
            foreach (Match m in BaliseRappel.Matches(brut))
            {
                DateTime q;
                if (DateTime.TryParseExact(m.Groups[1].Value.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out q))
                {
                    var rappel = new Rappel { Id = Id(), Quand = q, Texte = Court(m.Groups[2].Value.Trim(), 300) };
                    ajouts.Add(() => Rappels.Add(rappel));
                    notes.Add(string.Format(Langue.T("Rappel programmé le {0} : {1}"), q.ToString("dd/MM 'à' HH:mm"), m.Groups[2].Value.Trim()));
                }
            }
            foreach (Match m in BaliseEngagement.Matches(brut))
            {
                string t = Court(m.Groups[1].Value.Trim(), 200);
                int j = m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out int jj) ? Math.Max(1, Math.Min(400, jj)) : 30;   // pas de plantage sur un nombre géant
                var entree = new Entree { Id = Id(), Date = DateTime.Now, Question = Langue.T("Dit pendant une discussion"), Texte = t, Engagements = { new Engagement { Id = Id(), Texte = t, VerifierApres = DateTime.Now.AddDays(j) } } };
                ajouts.Add(() => Entrees.Add(entree));
                notes.Add(string.Format(Langue.T("Engagement noté (vérifié dans {0} jours) : {1}"), j, t));
            }
            return Regex.Replace(brut, @"\[\[(RAPPEL|ENGAGEMENT)\|[^\]]*\]\]", "").Trim();
        }

        // ------------------------------------------------------------------ horloge (dans le processus de la planète)
        private static bool Silence(DateTime t)
        {
            var d = TimeSpan.Parse(Reglages.SilenceDebut, CultureInfo.InvariantCulture); var f = TimeSpan.Parse(Reglages.SilenceFin, CultureInfo.InvariantCulture); var h = t.TimeOfDay;
            return d > f ? h >= d || h < f : h >= d && h < f;
        }

        /// <summary>Appelé toutes les 20 secondes. Renvoie ce qui doit ouvrir la fenêtre du Témoin (null : rien).</summary>
        public static string Tic()
        {
            Charger();
            if (!Reglages.Actif) return null;
            var t = DateTime.Now; string ouvrir = null;
            var soir = TimeSpan.Parse(Reglages.HeureSoir, CultureInfo.InvariantCulture);
            string jour = t.ToString("yyyy-MM-dd");
            if (t.TimeOfDay >= soir && !Posees.ContainsKey(jour) && !Silence(t)) { PoserMaintenant(); ouvrir = "question"; }
            if (Rappels.Any(r => !r.Fait && r.Quand <= t))
            {
                bool vu = false;
                // calculé APRÈS relecture du carnet : les rappels marqués sont ceux du fichier, pas une ancienne copie
                Modifier(() => { foreach (var r in Rappels.Where(r => !r.Fait && r.Quand <= t)) { r.Fait = true; Alertes.Add(r.Quand.ToString("dd/MM HH:mm") + " · " + r.Texte); vu = true; } });
                if (vu) ouvrir = "rappel";
            }
            if (t >= ProchaineConfrontation && !Silence(t) && ConfrontationEnAttente == null && QuestionEnAttente == null && Confronter(false)) ouvrir = "confrontation";
            return Reglages.OuvrirSeul ? ouvrir : null;
        }

        private static string Court(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }
        private static string Majuscule(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }
    }

}

namespace NettoyagePC.Nouveau.Planete
{
    internal static class TemoinPlanete
    {
        public static void Remplir(EtatPlanete e)
        {
            var textes = new List<string>();
            Temoin.MoteurTemoin.Jardin(out e.Fleurs, out e.Bourgeons, out e.Pierres, textes);
            e.TextesJardin = textes;
            string a = Temoin.MoteurTemoin.Attente();
            e.TemoinAttend = a != null; e.TemoinRaison = a;
        }
    }
}
