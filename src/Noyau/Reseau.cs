// Velox - réseau : ping, débit, serveurs DNS (comparaison et changement réversible)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;

namespace NettoyagePC
{
    internal class ResultatPing { public string Cible = "", Nom = ""; public double Moyenne = -1, Min, Max, Gigue; public int Perte; }

    internal class CarteReseau
    {
        public string Id = "", Nom = "", Description = "";
        public int Index;
        public bool Wifi;
        public List<string> Dns = new List<string>();
        public bool DnsAutomatique = true;
        public string Passerelle = "";
    }

    internal class ServeurDns
    {
        public string Nom = "", Ip1 = "", Ip2 = "", Description = "";
        public double Temps = -1;   // ms (médiane)
        public bool Actuel;
    }

    internal static class Reseau
    {
        private static readonly Regex Ipv4 = new Regex(@"^(25[0-5]|2[0-4]\d|1?\d?\d)(\.(25[0-5]|2[0-4]\d|1?\d?\d)){3}$");

        public static List<CarteReseau> CartesActives()
        {
            var l = new List<CarteReseau>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var p = n.GetIPProperties();
                    var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                    if (gw == null) continue;
                    var c = new CarteReseau { Id = n.Id, Nom = n.Name, Description = n.Description, Wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, Passerelle = gw.ToString() };
                    try { c.Index = p.GetIPv4Properties().Index; } catch { }
                    c.Dns = p.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList();
                    string statique = Registre.Lire(@"HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + n.Id, "NameServer") as string;
                    c.DnsAutomatique = string.IsNullOrWhiteSpace(statique);
                    l.Add(c);
                }
            }
            catch { }
            return l;
        }

        public static ResultatPing Ping(string cible, string nom, int nombre = 10)
        {
            var r = new ResultatPing { Cible = cible, Nom = nom };
            var temps = new List<long>();
            int perdus = 0;
            try
            {
                using (var p = new Ping())
                    for (int i = 0; i < nombre; i++)
                    {
                        try { var rep = p.Send(cible, 1500); if (rep.Status == IPStatus.Success) temps.Add(rep.RoundtripTime); else perdus++; }
                        catch { perdus++; }
                        Thread.Sleep(80);
                    }
            }
            catch { perdus = nombre; }
            r.Perte = (int)Math.Round(100.0 * perdus / nombre);
            if (temps.Count > 0)
            {
                r.Moyenne = temps.Average(); r.Min = temps.Min(); r.Max = temps.Max();
                double g = 0; for (int i = 1; i < temps.Count; i++) g += Math.Abs(temps[i] - temps[i - 1]);
                r.Gigue = temps.Count > 1 ? g / (temps.Count - 1) : 0;
            }
            return r;
        }

        /// <summary>Débit descendant en Mbit/s (téléchargement d'un fichier de test Cloudflare, 8 s au plus).</summary>
        public static double DebitDescendant(Action<double> progression = null, Func<bool> arret = null)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var req = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__down?bytes=200000000");
            req.UserAgent = "NettoyagePC/" + Appli.Version; req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            var chrono = Stopwatch.StartNew();
            long total = 0;
            using (var rep = req.GetResponse())
            using (var s = rep.GetResponseStream())
            {
                var tampon = new byte[256 * 1024];
                var debut = Stopwatch.StartNew();
                int n;
                while ((n = s.Read(tampon, 0, tampon.Length)) > 0)
                {
                    total += n;
                    if (progression != null && debut.ElapsedMilliseconds > 0) progression(total * 8.0 / 1e6 / (debut.ElapsedMilliseconds / 1000.0));
                    if (debut.ElapsedMilliseconds > 8000 || (arret != null && arret())) break;
                }
                chrono.Stop();
                return chrono.ElapsedMilliseconds > 0 ? total * 8.0 / 1e6 / (debut.ElapsedMilliseconds / 1000.0) : 0;
            }
        }

        // ------------------------------------------------------------ 5.32 : latence sous charge (« bufferbloat »)

        internal class ResultatCharge { public double Repos = -1, Telechargement = -1, Envoi = -1; public string Note = "?"; public double Hausse = -1; }

        private static double Mediane(List<double> l) { if (l.Count == 0) return -1; var t = l.OrderBy(x => x).ToList(); return t.Count % 2 == 1 ? t[t.Count / 2] : (t[t.Count / 2 - 1] + t[t.Count / 2]) / 2; }

        /// <summary>Pings répétés (toutes les 200 ms) tant que « continuer » est vrai ; médiane en ms (-1 si rien n'a répondu).</summary>
        private static double PingsPendant(string cible, Func<bool> continuer, int maxMs)
        {
            var l = new List<double>(); var chrono = Stopwatch.StartNew();
            using (var p = new Ping())
                while (continuer() && chrono.ElapsedMilliseconds < maxMs)
                {
                    try { var r = p.Send(cible, 1500); if (r.Status == IPStatus.Success) l.Add(r.RoundtripTime); } catch { }
                    Thread.Sleep(200);
                }
            return Mediane(l);
        }

        /// <summary>Note de A+ à F selon la hausse du ping quand la ligne est chargée (mêmes paliers que les tests connus).</summary>
        public static string NoteCharge(double hausse)
        {
            if (hausse < 0) return "?";
            return hausse < 5 ? "A+" : hausse < 30 ? "A" : hausse < 60 ? "B" : hausse < 200 ? "C" : hausse < 400 ? "D" : "F";
        }

        /// <summary>Ping au repos, puis pendant un téléchargement et pendant un envoi (environ 25 secondes, jusqu'à 200 Mo
        /// téléchargés depuis Cloudflare). C'est ce qui fait « ramer » en jeu quand quelqu'un regarde une vidéo à côté.</summary>
        public static ResultatCharge LatenceSousCharge(Action<string> etape = null, Func<bool> arret = null)
        {
            const string cible = "1.1.1.1";
            var r = new ResultatCharge();
            Func<bool> pasArrete = () => arret == null || !arret();
            if (etape != null) etape("repos");
            var chrono = Stopwatch.StartNew();
            r.Repos = PingsPendant(cible, () => pasArrete() && chrono.ElapsedMilliseconds < 4000, 5000);
            if (r.Repos < 0 || !pasArrete()) return r;
            foreach (bool descendant in new[] { true, false })
            {
                if (etape != null) etape(descendant ? "telechargement" : "envoi");
                bool fini = false;
                var t = new Thread(() =>
                {
                    try { if (descendant) DebitDescendant(null, () => fini || !pasArrete()); else { for (int i = 0; i < 3 && !fini && pasArrete(); i++) DebitMontant(); } }
                    catch { }
                    finally { fini = true; }
                }) { IsBackground = true };
                t.Start();
                Thread.Sleep(1000);   // la ligne se remplit
                double v = PingsPendant(cible, () => !fini && pasArrete(), 8000);
                fini = true;
                t.Join(3000);
                if (descendant) r.Telechargement = v; else r.Envoi = v;
                if (!pasArrete()) return r;
            }
            double pire = Math.Max(r.Telechargement, r.Envoi);
            if (pire >= 0) { r.Hausse = Math.Max(0, pire - r.Repos); r.Note = NoteCharge(r.Hausse); }
            return r;
        }

        /// <summary>Débit montant en Mbit/s (envoi de données de test à Cloudflare).</summary>
        public static double DebitMontant()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var donnees = new byte[8 * 1024 * 1024];
            new Random().NextBytes(donnees);
            var req = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__up");
            req.Method = "POST"; req.UserAgent = "NettoyagePC/" + Appli.Version; req.ContentType = "application/octet-stream";
            req.Timeout = 30000; req.ReadWriteTimeout = 30000; req.ContentLength = donnees.Length; req.AllowWriteStreamBuffering = false;
            var chrono = Stopwatch.StartNew();
            using (var s = req.GetRequestStream()) { for (int i = 0; i < donnees.Length; i += 65536) s.Write(donnees, i, Math.Min(65536, donnees.Length - i)); }
            using (var rep = req.GetResponse()) { }
            chrono.Stop();
            return chrono.ElapsedMilliseconds > 0 ? donnees.Length * 8.0 / 1e6 / (chrono.ElapsedMilliseconds / 1000.0) : 0;
        }

        public static List<ServeurDns> ServeursConnus()
        {
            return new List<ServeurDns>
            {
                new ServeurDns { Nom = "Cloudflare", Ip1 = "1.1.1.1", Ip2 = "1.0.0.1", Description = "Très rapide, respecte la vie privée" },
                new ServeurDns { Nom = "Google", Ip1 = "8.8.8.8", Ip2 = "8.8.4.4", Description = "Rapide et très fiable" },
                new ServeurDns { Nom = "Quad9", Ip1 = "9.9.9.9", Ip2 = "149.112.112.112", Description = "Bloque les sites malveillants connus" }
            };
        }

        /// <summary>Temps de réponse médian (ms) d'un serveur DNS, mesuré par des requêtes directes.</summary>
        public static double TempsDns(string serveur)
        {
            var domaines = new[] { "google.com", "youtube.com", "wikipedia.org", "microsoft.com", "amazon.fr", "facebook.com", "netflix.com", "lemonde.fr" };
            var t = new List<double>();
            foreach (var d in domaines) { double x = RequeteDns(serveur, d); if (x >= 0) t.Add(x); }
            if (t.Count == 0) return -1;
            t.Sort();
            return t[t.Count / 2];
        }

        private static double RequeteDns(string serveur, string domaine)
        {
            try
            {
                var paquet = new List<byte>();
                ushort id = (ushort)new Random().Next(1, 65535);
                paquet.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 });
                foreach (var p in domaine.Split('.')) { paquet.Add((byte)p.Length); paquet.AddRange(System.Text.Encoding.ASCII.GetBytes(p)); }
                paquet.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                using (var u = new UdpClient())
                {
                    u.Client.ReceiveTimeout = 2000;
                    var ep = new IPEndPoint(IPAddress.Parse(serveur), 53);
                    var chrono = Stopwatch.StartNew();
                    u.Send(paquet.ToArray(), paquet.Count, ep);
                    var de = new IPEndPoint(IPAddress.Any, 0);
                    var rep = u.Receive(ref de);
                    chrono.Stop();
                    if (rep.Length < 12 || rep[0] != (byte)(id >> 8) || rep[1] != (byte)id) return -1;
                    return chrono.Elapsed.TotalMilliseconds;
                }
            }
            catch { return -1; }
        }

        // ------------------------------------------------------------ Changement des serveurs DNS (réversible)
        /// <summary>(Avec l'autorisation administrateur) arguments : dns index ip1,ip2 | dns index auto</summary>
        public static int ChangerDnsAdmin(string[] args)
        {
            int index;
            if (args.Length < 3 || !int.TryParse(args[1], out index) || index <= 0) return 3;
            string[] ips;
            if (args[2] == "auto") ips = new string[0];
            else
            {
                ips = args[2].Split(',').Select(x => x.Trim()).Where(x => x != "").ToArray();
                if (ips.Length == 0 || ips.Length > 4 || ips.Any(x => !Ipv4.IsMatch(x))) return 3;
            }
            using (var s = new ManagementObjectSearcher("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE InterfaceIndex = " + index))
                foreach (ManagementObject o in s.Get())
                {
                    var r = o.InvokeMethod("SetDNSServerSearchOrder", new object[] { ips });
                    uint code = r == null ? 1 : Convert.ToUInt32(r);
                    Natif.ViderCacheDns();
                    return code == 0 || code == 1 ? 0 : 5;
                }
            return 4;
        }

        /// <summary>Applique un serveur DNS à toutes les cartes actives (avec historique pour l'annulation).</summary>
        public static string Appliquer(ServeurDns s)
        {
            var cartes = CartesActives().Where(c => c.Index > 0).ToList();
            if (cartes.Count == 0) return "aucune connexion réseau active trouvée";
            var erreurs = new List<string>();
            foreach (var c in cartes)
            {
                if (!Elevation.Commande(60, "dns", c.Index.ToString(), s.Ip1 + "," + s.Ip2)) { erreurs.Add(c.Nom); continue; }
                Historique.Ajouter("dns", "Serveurs DNS de « " + c.Nom + " » : " + s.Nom + " (" + s.Ip1 + ")", new Dictionary<string, object>
                {
                    { "Index", c.Index }, { "Carte", c.Id }, { "Nom", c.Nom }, { "Automatique", c.DnsAutomatique }, { "Avant", string.Join(",", c.Dns) }, { "Apres", s.Ip1 + "," + s.Ip2 }
                });
            }
            return erreurs.Count == 0 ? "" : "non modifié pour : " + string.Join(", ", erreurs) + " (autorisation refusée ?)";
        }

        public static string AnnulerDns(Modif e)
        {
            int index = (int)Json.Long(e.Donnees, "Index");
            string avant = e.D("Avant");
            bool auto = Json.Bool(e.Donnees, "Automatique", true);
            if (index <= 0) return "entrée de l'historique invalide (refusée par sécurité)";
            // la carte doit toujours être la même (son identifiant ne change pas)
            var carte = CartesActives().FirstOrDefault(c => c.Index == index);
            if (carte != null && carte.Id != e.D("Carte")) return "la connexion réseau a changé depuis : rien n'a été modifié";
            string valeur = auto || string.IsNullOrWhiteSpace(avant) ? "auto" : avant;
            if (valeur != "auto" && valeur.Split(',').Any(x => !Ipv4.IsMatch(x.Trim()))) return "entrée de l'historique invalide (refusée par sécurité)";
            return Elevation.Commande(60, "dns", index.ToString(), valeur) ? "" : "autorisation de Windows refusée";
        }

        // ------------------------------------------------------------ ping des régions de jeu (5.10)
        /// <summary>Grandes régions de centres de données (Amazon Web Services), où sont hébergés de nombreux jeux en ligne.</summary>
        public static readonly string[][] RegionsJeu =
        {
            new[] { "Paris", "Europe", "eu-west-3" }, new[] { "Francfort", "Europe", "eu-central-1" }, new[] { "Londres", "Europe", "eu-west-2" },
            new[] { "Irlande", "Europe", "eu-west-1" }, new[] { "Espagne", "Europe", "eu-south-2" }, new[] { "Milan", "Europe", "eu-south-1" },
            new[] { "Stockholm", "Europe", "eu-north-1" }, new[] { "Virginie (États-Unis Est)", "Amérique", "us-east-1" },
            new[] { "Oregon (États-Unis Ouest)", "Amérique", "us-west-2" }, new[] { "São Paulo", "Amérique", "sa-east-1" },
            new[] { "Tokyo", "Asie", "ap-northeast-1" }, new[] { "Singapour", "Asie", "ap-southeast-1" },
        };

        public static string HoteRegion(string region) { return "dynamodb." + region + ".amazonaws.com"; }

        /// <summary>Région du ping de l'overlay : celle choisie (une région connue), sinon Paris.</summary>
        public static string RegionOverlay(string choisie)
        {
            return RegionsJeu.Any(r => r[2] == choisie) ? choisie : "eu-west-3";
        }

        /// <summary>Ping de l'overlay : texte (« 23 ms », « PERTE 20 % », « — ») et niveau (0 bon, 1 moyen, 2 mauvais).</summary>
        public static string TexteOverlay(ResultatPing r, out int niveau)
        {
            niveau = 2;
            if (r == null || r.Moyenne < 0) return "—";
            if (r.Perte >= 20) return "PERTE " + r.Perte + " %";
            niveau = r.Min <= 60 && r.Perte == 0 ? 0 : r.Min <= 100 ? 1 : 2;
            return Math.Round(r.Min).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms";
        }

        /// <summary>
        /// Latence vers un serveur, mesurée par le temps d'ouverture d'une connexion (TCP 443) : un aller-retour réseau,
        /// comme un ping, mais qui passe aussi quand le serveur ne répond pas aux pings classiques. Rien n'est envoyé
        /// au serveur (la connexion est refermée aussitôt). Le premier essai (mise en route) n'est pas compté.
        /// </summary>
        public static ResultatPing PingTcp(string hote, string nom, int nombre = 6, int port = 443)
        {
            var r = new ResultatPing { Cible = hote, Nom = nom };
            var temps = new List<double>();
            int perdus = 0;
            IPAddress ip = null;
            try { ip = Dns.GetHostAddresses(hote).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? Dns.GetHostAddresses(hote).FirstOrDefault(); } catch { }
            if (ip == null) { r.Perte = 100; return r; }
            for (int i = 0; i <= nombre; i++)
            {
                try
                {
                    using (var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true })
                    {
                        var chrono = Stopwatch.StartNew();
                        var res = s.BeginConnect(new IPEndPoint(ip, port), null, null);
                        bool ok = res.AsyncWaitHandle.WaitOne(2000) && s.Connected;
                        chrono.Stop();
                        if (ok) { try { s.EndConnect(res); } catch { ok = false; } }
                        if (i == 0) continue;
                        if (ok) temps.Add(chrono.Elapsed.TotalMilliseconds); else perdus++;
                    }
                }
                catch { if (i > 0) perdus++; }
                Thread.Sleep(60);
            }
            r.Perte = (int)Math.Round(100.0 * perdus / Math.Max(1, nombre));
            if (temps.Count > 0)
            {
                // la plus petite mesure est la plus proche du vrai temps réseau ; la moyenne et la gigue disent la stabilité
                r.Moyenne = temps.Average(); r.Min = temps.Min(); r.Max = temps.Max();
                double g = 0; for (int i = 1; i < temps.Count; i++) g += Math.Abs(temps[i] - temps[i - 1]);
                r.Gigue = temps.Count > 1 ? g / (temps.Count - 1) : 0;
            }
            return r;
        }

        /// <summary>Phrase de verdict pour une latence (ms) et une gigue : ce qu'on peut jouer confortablement.</summary>
        public static string VerdictJeu(double ms, double gigue, int perte)
        {
            if (ms < 0) return "Injoignable";
            if (perte >= 20) return "Connexion instable (pertes)";
            if (ms <= 30 && gigue <= 8) return "Excellent : jeux compétitifs";
            if (ms <= 60) return "Très bon : tous les jeux en ligne";
            if (ms <= 100) return "Correct : un léger retard en compétitif";
            if (ms <= 160) return "Moyen : retard sensible";
            return "Trop loin pour jouer confortablement";
        }
    }
}
