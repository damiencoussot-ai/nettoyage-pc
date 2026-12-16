// Velox 5.32 - rapport d'erreurs anonyme, FACULTATIF (désactivé par défaut).
// Seules les lignes « ERREUR (…) » du journal de démarrage sont reprises, après avoir retiré tout ce qui pourrait
// désigner la personne ou le PC : nom d'utilisateur, nom du PC, chemins personnels, adresses e-mail et IP, clés.
// Le texte montré à l'écran est EXACTEMENT celui qui est envoyé ; rien ne part sans un clic sur « Envoyer ».
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal static class RapportErreurs
    {
        public const int LignesMax = 25, TailleMax = 12000;
        private static string FichierEtat { get { return Path.Combine(Chemins.Local, "rapport-erreurs.json"); } }

        private static Dictionary<string, object> Etat()
        {
            try { return Json.LireFichier(FichierEtat) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
            catch { return new Dictionary<string, object>(); }
        }

        private static void Noter(string cle, string valeur)
        {
            var d = Etat(); d[cle] = valeur;
            try { FichierSur.Ecrire(FichierEtat, Json.Ecrire(d)); } catch { }
        }

        /// <summary>Retire du texte ce qui pourrait désigner la personne ou ce PC.</summary>
        public static string Anonymiser(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            var remplacer = new List<KeyValuePair<string, string>>();
            Action<string, string> ajouter = (v, par) => { if (!string.IsNullOrWhiteSpace(v) && v.Length >= 3) remplacer.Add(new KeyValuePair<string, string>(v, par)); };
            try { ajouter(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%PROFIL%"); } catch { }
            try { ajouter(Environment.GetEnvironmentVariable("ONEDRIVE"), "%ONEDRIVE%"); } catch { }
            try { ajouter(Environment.UserName, "<utilisateur>"); } catch { }
            try { ajouter(Environment.MachineName, "<pc>"); } catch { }
            try { ajouter(Environment.UserDomainName, "<domaine>"); } catch { }
            // les plus longs d'abord (le chemin du profil contient le nom d'utilisateur)
            foreach (var kv in remplacer.OrderByDescending(x => x.Key.Length))
                t = Regex.Replace(t, Regex.Escape(kv.Key), kv.Value.Replace("$", "$$"), RegexOptions.IgnoreCase);
            // autres profils, partages réseau, adresses, clés
            t = Regex.Replace(t, @"(?i)\b([a-z]:\\(?:users|utilisateurs|documents and settings))\\[^\\/:*?""<>|\r\n]+", "$1\\<utilisateur>");
            t = Regex.Replace(t, @"\\\\[^\\\s]+\\[^\\\s]+", @"\\<réseau>");
            t = Regex.Replace(t, @"[\w.+-]+@[\w-]+(\.[\w-]+)+", "<e-mail>");
            t = Regex.Replace(t, @"\b(?:\d{1,3}\.){3}\d{1,3}\b", "<ip>");
            t = Regex.Replace(t, @"\b(?:[0-9a-fA-F]{1,4}:){4,7}[0-9a-fA-F]{1,4}\b", "<ip>");
            t = Regex.Replace(t, @"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b", "<id>");
            t = Regex.Replace(t, @"\b[A-Z0-9]{4,}(?:-[A-Z0-9]{4,}){2,}\b", "<clé>");
            t = Regex.Replace(t, @"\bPC-[0-9A-F]{6,}\b", "<pc>");
            t = Regex.Replace(t, @"(?i)\b(sk|pk|rk|whsec|key|token)[_-][A-Za-z0-9_-]{8,}", "<clé>");
            t = Regex.Replace(t, @"(https?://[^\s?#]+)[?#][^\s]*", "$1");
            return t;
        }

        /// <summary>Erreurs du journal depuis le dernier rapport (envoyé ou ignoré), regroupées si elles se répètent.</summary>
        public static List<string> Lignes()
        {
            var r = new List<string>();
            string depuis = Json.Texte(Etat(), "jusqua", "");
            var vues = new Dictionary<string, int>();
            var ordre = new List<string>();
            try
            {
                if (!File.Exists(JournalDemarrage.Fichier)) return r;
                foreach (var l in File.ReadAllLines(JournalDemarrage.Fichier, Encoding.UTF8))
                {
                    if (l.Length < 25 || l.IndexOf("ERREUR (", StringComparison.Ordinal) < 0) continue;
                    string date = l.Substring(0, 23);
                    if (depuis != "" && string.CompareOrdinal(date, depuis) <= 0) continue;
                    string msg = l.Substring(23).Trim();
                    if (msg.Length > 700) msg = msg.Substring(0, 700) + "…";
                    if (vues.ContainsKey(msg)) vues[msg]++;
                    else { vues[msg] = 1; ordre.Add(msg); }
                }
            }
            catch { }
            foreach (var m in ordre.Skip(Math.Max(0, ordre.Count - LignesMax)))
                r.Add((vues[m] > 1 ? "[×" + vues[m] + "] " : "") + Anonymiser(m));
            return r;
        }

        /// <summary>Date de la dernière erreur du journal (pour marquer le rapport comme traité).</summary>
        private static string DerniereDate()
        {
            try
            {
                if (!File.Exists(JournalDemarrage.Fichier)) return "";
                string d = "";
                foreach (var l in File.ReadAllLines(JournalDemarrage.Fichier, Encoding.UTF8))
                    if (l.Length >= 25 && l.IndexOf("ERREUR (", StringComparison.Ordinal) >= 0) d = l.Substring(0, 23);
                return d;
            }
            catch { return ""; }
        }

        /// <summary>Le texte complet du rapport, tel qu'il sera envoyé (vide s'il n'y a aucune erreur).</summary>
        public static string Construire()
        {
            var l = Lignes();
            if (l.Count == 0) return "";
            var sb = new StringBuilder();
            sb.Append("Velox ").Append(Appli.Version).Append(" · ").Append(InfosPc.VersionWindows).Append(" (build ").Append(Natif.Build).Append(") · ").Append(Langue.Code).Append("\n\n");
            foreach (var x in l) sb.Append(x).Append('\n');
            string t = sb.ToString();
            return t.Length > TailleMax ? t.Substring(0, TailleMax) : t;
        }

        /// <summary>À l'ouverture : vrai si l'option est cochée, qu'il y a de nouvelles erreurs et qu'on n'a rien proposé depuis 24 heures.</summary>
        public static bool AProposer()
        {
            try { if (!Parametres.Lire().RapportErreurs) return false; } catch { return false; }
            DateTime der;
            if (DateTime.TryParse(Json.Texte(Etat(), "propose", ""), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out der) && (DateTime.Now - der).TotalHours < 24) return false;
            if (Lignes().Count == 0) return false;
            Noter("propose", DateTime.Now.ToString("o"));
            return true;
        }

        /// <summary>« Ne pas envoyer » : ces erreurs ne seront plus proposées.</summary>
        public static void Ignorer() { string d = DerniereDate(); if (d != "") Noter("jusqua", d); }

        /// <summary>Envoie le texte montré à la personne (rien d'autre : ni clé, ni identifiant de PC). Renvoie un message d'erreur, ou "" si c'est envoyé.</summary>
        public static string Envoyer(string texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return "Rien à envoyer.";
            string serveur = Boutique.ServeurLicences;
            if (serveur == "") return "Service indisponible.";
            try
            {
                try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch { }
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(serveur + "/v1/erreurs");
                req.Method = "POST"; req.ContentType = "application/json; charset=utf-8";
                req.UserAgent = "NettoyagePC/" + Appli.Version; req.Timeout = 10000; req.ReadWriteTimeout = 10000;
                byte[] corps = new UTF8Encoding(false).GetBytes(Json.Ecrire(new Dictionary<string, object> { { "version", Appli.Version }, { "texte", texte } }));
                using (var s = req.GetRequestStream()) s.Write(corps, 0, corps.Length);
                using (var rep = (System.Net.HttpWebResponse)req.GetResponse()) { }
                Ignorer();
                return "";
            }
            catch (System.Net.WebException ex)
            {
                var rep = ex.Response as System.Net.HttpWebResponse;
                if (rep != null && (int)rep.StatusCode == 429) return "Trop d'envois aujourd'hui : réessaie demain.";
                return "Envoi impossible : vérifie la connexion Internet.";
            }
            catch { return "Envoi impossible : vérifie la connexion Internet."; }
        }
    }
}
