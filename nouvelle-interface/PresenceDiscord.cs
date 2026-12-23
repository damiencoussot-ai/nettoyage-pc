// Velox 5.33 - statut Discord (« Joue à Velox »), comme les autres logiciels de jeu.
// Velox parle seulement à l'application Discord ouverte sur CE PC (tube nommé local « discord-ipc-N ») :
// rien ne part vers l'éditeur. Discord affiche alors sur le profil « Optimise son PC avec Velox », le palier
// de la planète et deux boutons : « Rejoindre le Discord » (le serveur officiel, où l'on télécharge Velox) et
// « Télécharger Velox ». Discord ne montre jamais ces boutons à la personne elle-même, seulement à ceux qui
// regardent son profil, et un clic sur la carte « Joue à Velox » elle-même n'ouvre aucun lien. Désactivable dans Réglages. Pendant un jeu, le statut
// est retiré pour laisser Discord afficher le jeu.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NettoyagePC.Nouveau.Planete;

namespace NettoyagePC.Nouveau
{
    internal static class PresenceDiscord
    {
        public const string Lien = "https://github.com/damiencoussot-ai/nettoyage-pc/releases/latest";
        public const string Image = "https://raw.githubusercontent.com/damiencoussot-ai/nettoyage-pc/main/docs/img/logo-velox-512.png";
        private static Thread fil;
        private static NamedPipeClientStream tube;
        private static string montre;          // dernière activité envoyée (null : rien d'affiché)
        private static string appli;           // « Application ID » de l'application Discord de Velox
        private static DateTime appliLue = DateTime.MinValue;
        private static readonly long debut = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        /// <summary>Dernier état, pour la page Réglages : « affiché », « Discord fermé », « jeu en cours »…</summary>
        public static string Etat = "";

        public static void Demarrer()
        {
            if (!Natif.EstWindows || fil != null) return;
            fil = new Thread(Boucle) { IsBackground = true, Name = "Statut Discord", Priority = ThreadPriority.BelowNormal };
            fil.Start();
        }

        private static void Boucle()
        {
            Thread.Sleep(8000);   // laisser Velox s'ouvrir d'abord
            while (true)
            {
                int pause = 20000;
                try
                {
                    if (Parametres.Lire().SansStatutDiscord) { Effacer(); Fermer(); Etat = "désactivé"; pause = 30000; }
                    else if (string.IsNullOrEmpty(Appli())) { Etat = "indisponible"; pause = 600000; }
                    else if (tube == null && !Connecter()) { Etat = "Discord fermé"; pause = 60000; }
                    else if (ModeJeuAuto.JeuEnCours() != null) { Effacer(); Etat = "jeu en cours"; }
                    else { Montrer(Activite()); Etat = "affiché"; }
                }
                catch (Exception ex) { Fermer(); Etat = "Discord fermé"; JournalDemarrage.Noter("statut Discord : " + ex.Message); pause = 60000; }
                Thread.Sleep(pause);
            }
        }

        /// <summary>L'identifiant public de l'application Discord de Velox, donné par le service de l'éditeur (gardé 7 jours).</summary>
        private static string Appli()
        {
            if (appli != null && (DateTime.Now - appliLue).TotalHours < 24) return appli;
            string fichier = Path.Combine(Chemins.Local, "statut-discord.json");
            try
            {
                var d = Json.LireFichier(fichier) as Dictionary<string, object>;
                DateTime quand;
                if (d != null && DateTime.TryParse(Json.Texte(d, "lu", ""), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out quand) && (DateTime.Now - quand).TotalDays < 7)
                { appli = Json.Texte(d, "app", ""); appliLue = DateTime.Now; return appli; }
            }
            catch { }
            try
            {
                using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("NettoyagePC/" + NettoyagePC.Appli.Version);
                    var d = Json.Lire(http.GetStringAsync(Boutique.ServeurLicences + "/v1/presence").GetAwaiter().GetResult()) as Dictionary<string, object>;
                    string id = d == null ? "" : Json.Texte(d, "app", "");
                    appli = System.Text.RegularExpressions.Regex.IsMatch(id, @"^\d{17,20}$") ? id : "";
                    appliLue = DateTime.Now;
                    FichierSur.Ecrire(fichier, Json.Ecrire(new Dictionary<string, object> { { "app", appli }, { "lu", DateTime.Now.ToString("o") } }));
                }
            }
            catch { appli = ""; appliLue = DateTime.Now.AddHours(-23); }   // réessaie dans une heure
            return appli;
        }

        /// <summary>Ce que les amis voient sur Discord.</summary>
        private static Dictionary<string, object> Activite()
        {
            string etat = Langue.T("Son PC est entre de bonnes mains");
            try
            {
                var e = new EtatPlanete(); Croissance.Remplir(e);
                if (e.Palier >= 1 && e.Energie > 0)
                    etat = string.Format(Langue.T("Planète palier {0} · {1}"), e.Palier, Langue.T(e.NomPalier ?? ""));
            }
            catch { }
            return new Dictionary<string, object>
            {
                { "type", 0 },
                { "details", Langue.T("Optimise son PC avec Velox") },
                { "state", etat },
                { "timestamps", new Dictionary<string, object> { { "start", debut } } },
                { "assets", new Dictionary<string, object> { { "large_image", Image }, { "large_text", "Velox " + NettoyagePC.Appli.Version } } },
                // Au plus 2 boutons, 32 caractères par texte (limite de Discord). Le serveur Discord d'abord : c'est là
                // que les amis trouvent Velox, l'aide et la clé Premium.
                { "buttons", new List<object>
                    {
                        new Dictionary<string, object> { { "label", Langue.T("Rejoindre le Discord") }, { "url", Boutique.UrlDiscord } },
                        new Dictionary<string, object> { { "label", Langue.T("Télécharger Velox") }, { "url", Lien } },
                    } },
            };
        }

        private static bool Connecter()
        {
            for (int i = 0; i < 10; i++)
            {
                var t = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                try
                {
                    t.Connect(300);
                    Ecrire(t, 0, new Dictionary<string, object> { { "v", 1 }, { "client_id", appli } });
                    string rep = Lire(t);
                    if (rep == null || !rep.Contains("READY")) { t.Dispose(); continue; }
                    tube = t; montre = null;
                    return true;
                }
                catch { try { t.Dispose(); } catch { } }
            }
            return false;
        }

        private static void Montrer(Dictionary<string, object> activite)
        {
            string json = Json.Ecrire(activite);
            if (json == montre) return;
            Commande(activite);
            montre = json;
        }

        private static void Effacer()
        {
            if (tube == null || montre == null) return;
            try { Commande(null); } catch { Fermer(); }
            montre = null;
        }

        private static void Commande(Dictionary<string, object> activite)
        {
            var args = new Dictionary<string, object> { { "pid", Environment.ProcessId } };
            if (activite != null) args["activity"] = activite;
            Ecrire(tube, 1, new Dictionary<string, object> { { "cmd", "SET_ACTIVITY" }, { "args", args }, { "nonce", Guid.NewGuid().ToString() } });
            string rep = Lire(tube);
            if (rep == null) throw new IOException("pas de réponse de Discord");
            if (rep.Contains("\"evt\":\"ERROR\"")) JournalDemarrage.Noter("statut Discord refusé : " + (rep.Length > 300 ? rep.Substring(0, 300) : rep));
        }

        private static void Fermer()
        {
            try { tube?.Dispose(); } catch { }
            tube = null; montre = null;
        }

        // Format des messages de Discord : code (4 octets) + longueur (4 octets) + JSON en UTF-8.
        private static void Ecrire(Stream s, int code, object donnees)
        {
            byte[] corps = new UTF8Encoding(false).GetBytes(Json.Ecrire(donnees));
            var tete = new byte[8];
            BitConverter.GetBytes(code).CopyTo(tete, 0);
            BitConverter.GetBytes(corps.Length).CopyTo(tete, 4);
            s.Write(tete, 0, 8); s.Write(corps, 0, corps.Length); s.Flush();
        }

        private static string Lire(Stream s)
        {
            var tete = new byte[8];
            if (!LireTout(s, tete, 8, 3000)) return null;
            int n = BitConverter.ToInt32(tete, 4);
            if (n < 0 || n > 1 << 20) return null;
            var corps = new byte[n];
            return LireTout(s, corps, n, 3000) ? Encoding.UTF8.GetString(corps) : null;
        }

        private static bool LireTout(Stream s, byte[] b, int n, int delaiMs)
        {
            int lu = 0;
            using (var cts = new CancellationTokenSource(delaiMs))
            {
                try
                {
                    while (lu < n)
                    {
                        int r = s.ReadAsync(b, lu, n - lu, cts.Token).GetAwaiter().GetResult();
                        if (r <= 0) return false;
                        lu += r;
                    }
                }
                catch { return false; }
            }
            return true;
        }
    }
}
