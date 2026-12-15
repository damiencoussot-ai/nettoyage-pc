// Velox - la vraie météo sur la planète (facultatif). L'utilisateur choisit sa ville dans Velox ; seul ce nom part au
// service gratuit Open-Meteo (géocodage), puis seulement la latitude et la longitude, toutes les 30 minutes, pour
// la météo du moment. Sans ville choisie, rien ne sort du PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;

namespace NettoyagePC.Nouveau.Planete
{
    internal static class Meteo
    {
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private static string Fichier { get { return Path.Combine(Chemins.Local, "planete-meteo.json"); } }
        private static int enCours;
        private static DateTime echecLe = DateTime.MinValue;
        private static Dictionary<string, object> lu; private static DateTime luLe = DateTime.MinValue, fichierLe = DateTime.MinValue;

        private static string Inv(double v) { return v.ToString(CultureInfo.InvariantCulture); }

        /// <summary>Cherche une ville (Open-Meteo). Renvoie null si introuvable. Bloquant : hors du fil de l'interface.</summary>
        public static (string Nom, double Lat, double Lon)? Chercher(string ville)
        {
            if (string.IsNullOrWhiteSpace(ville)) return null;
            string url = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=" + (Langue.Culture?.TwoLetterISOLanguageName ?? "fr") + "&name=" + Uri.EscapeDataString(ville.Trim());
            var d = Json.Lire(http.GetStringAsync(url).GetAwaiter().GetResult()) as Dictionary<string, object>;
            var r = Json.Objets(Json.Valeur(d, "results"));
            if (r.Count == 0) return null;
            var x = r[0];
            string pays = Json.Texte(x, "country");
            return (Json.Texte(x, "name") + (pays != "" ? ", " + pays : ""), Json.Double(x, "latitude"), Json.Double(x, "longitude"));
        }

        /// <summary>Planète en fond d'écran : met à jour la météo du moment (au plus toutes les 30 minutes), en arrière-plan.</summary>
        public static void ActualiserSiBesoin(bool forcer = false)
        {
            var r = ReglagesPlanete.Lire();
            if (string.IsNullOrEmpty(r.Ville)) return;
            try { if (!forcer && File.Exists(Fichier) && (DateTime.Now - File.GetLastWriteTime(Fichier)).TotalMinutes < 30) return; } catch { }
            // sans Internet : une nouvelle demande toutes les 10 minutes seulement (avant : toutes les 30 secondes, avec une
            // ligne dans le journal à chaque fois, qui finissait par en chasser les vraies erreurs)
            if (!forcer && (DateTime.Now - echecLe).TotalMinutes < 10) return;
            if (Interlocked.Exchange(ref enCours, 1) == 1) return;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    string url = "https://api.open-meteo.com/v1/forecast?latitude=" + Inv(r.Latitude) + "&longitude=" + Inv(r.Longitude) + "&current=temperature_2m,weather_code,cloud_cover";
                    var d = Json.Lire(http.GetStringAsync(url).GetAwaiter().GetResult()) as Dictionary<string, object>;
                    var c = Json.Dict(d, "current");
                    if (c == null) return;
                    var m = new Dictionary<string, object>
                    {
                        { "ville", r.Ville }, { "lat", r.Latitude }, { "temp", Json.Double(c, "temperature_2m") }, { "code", Json.Long(c, "weather_code") },
                        { "nuages", Json.Long(c, "cloud_cover") }, { "date", DateTime.Now.ToString("o") },
                    };
                    Directory.CreateDirectory(Chemins.Local); FichierSur.Ecrire(Fichier, Json.Ecrire(m));
                }
                catch (Exception ex) { if ((DateTime.Now - echecLe).TotalHours >= 6) JournalDemarrage.Noter("Planète : météo indisponible (" + ex.Message + ")"); echecLe = DateTime.Now; }
                finally { Interlocked.Exchange(ref enCours, 0); }
            });
        }

        /// <summary>Copie la dernière météo (moins de 3 heures, ville toujours choisie) dans l'état affiché.</summary>
        public static void Remplir(EtatPlanete e)
        {
            try
            {
                if ((DateTime.Now - luLe).TotalSeconds > 20)
                {
                    luLe = DateTime.Now;
                    var fi = new FileInfo(Fichier);
                    if (!fi.Exists) lu = null;
                    else if (fi.LastWriteTime != fichierLe) { fichierLe = fi.LastWriteTime; lu = Json.LireFichier(Fichier) as Dictionary<string, object>; }
                }
                var d = lu;
                if (d == null || string.IsNullOrEmpty(ReglagesPlanete.LireCache().Ville) || (DateTime.Now - fichierLe).TotalHours > 3) { e.MeteoOk = false; return; }
                e.MeteoOk = true; e.MeteoVille = Json.Texte(d, "ville").Split(',')[0]; e.MeteoLatitude = Json.Double(d, "lat");
                e.MeteoTemp = Json.Double(d, "temp"); e.MeteoCode = (int)Json.Long(d, "code"); e.MeteoNuages = (int)Json.Long(d, "nuages");
                e.MeteoTexte = Texte(e.MeteoCode);
            }
            catch { e.MeteoOk = false; }
        }

        /// <summary>Code météo de l'OMM → quelques mots.</summary>
        public static string Texte(int code)
        {
            if (code == 0) return "ciel dégagé";
            if (code <= 2) return "quelques nuages";
            if (code == 3) return "couvert";
            if (code == 45 || code == 48) return "brouillard";
            if (code >= 51 && code <= 57) return "bruine";
            if (code >= 61 && code <= 67) return "pluie";
            if (code >= 71 && code <= 77) return "neige";
            if (code >= 80 && code <= 82) return "averses";
            if (code == 85 || code == 86) return "averses de neige";
            if (code >= 95) return "orage";
            return "temps variable";
        }
    }
}
