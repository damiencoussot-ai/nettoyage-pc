// Velox - « Preuve en FPS » (Premium) : mesure des images par seconde réelles d'un jeu avec PresentMon
// (outil libre d'Intel, github.com/GameTechDev/PresentMon), avant / après un réglage.
// PresentMon est téléchargé depuis sa page GitHub officielle, vérifié (empreinte SHA256 publiée par GitHub, ou signature
// numérique d'Intel), puis copié dans le dossier protégé de Velox (Program Files) où il est revérifié avant chaque
// mesure. Il ne lit que le rythme des images affichées : rien d'autre n'est enregistré.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal class MesureFps
    {
        public string Date = "", Jeu = "", Libelle = "";
        public int Secondes, Images;
        public double Moyenne, Bas1, Bas01, Saccades;

        public Dictionary<string, object> VersJson()
        {
            return new Dictionary<string, object> { { "Date", Date }, { "Jeu", Jeu }, { "Libelle", Libelle }, { "Secondes", Secondes }, { "Images", Images }, { "Moyenne", Math.Round(Moyenne, 1) }, { "Bas1", Math.Round(Bas1, 1) }, { "Bas01", Math.Round(Bas01, 1) }, { "Saccades", Saccades } };
        }
        public static MesureFps DepuisJson(Dictionary<string, object> d)
        {
            return new MesureFps { Date = Json.Texte(d, "Date"), Jeu = Json.Texte(d, "Jeu"), Libelle = Json.Texte(d, "Libelle"), Secondes = (int)Json.Long(d, "Secondes"), Images = (int)Json.Long(d, "Images"), Moyenne = Json.Double(d, "Moyenne"), Bas1 = Json.Double(d, "Bas1"), Bas01 = Json.Double(d, "Bas01"), Saccades = Json.Double(d, "Saccades") };
        }
    }

    /// <summary>Fenêtre ouverte qu'on peut mesurer (★ : jeu reconnu).</summary>
    internal class CibleJeu { public string Processus = "", Libelle = ""; public bool Jeu; public override string ToString() { return Libelle; } }

    internal static class Fps
    {
        private const string Depot = "GameTechDev/PresentMon";
        private static readonly Regex NomOfficiel = new Regex(@"^PresentMon-\d+(\.\d+){1,3}-x64\.exe$", RegexOptions.IgnoreCase);
        public static string DossierOutils { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Velox", "outils"); } }
        public static string Exe { get { return Path.Combine(DossierOutils, "PresentMon.exe"); } }
        public static string Csv { get { return Path.Combine(DossierOutils, "mesures", "derniere.csv"); } }
        private static string FichierHistorique { get { return Path.Combine(Chemins.Local, "fps.json"); } }

        public static bool OutilPresent { get { try { return File.Exists(Exe); } catch { return false; } } }

        // ------------------------------------------------------------ Téléchargement (droits normaux)
        private static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var w = new WebClient { Encoding = Encoding.UTF8 };
            w.Headers[HttpRequestHeader.UserAgent] = "NettoyagePC/" + Appli.Version;
            w.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return w;
        }

        private static bool UrlOfficielle(string u)
        {
            Uri uri;
            return Uri.TryCreate(u, UriKind.Absolute, out uri) && uri.Scheme == "https" && Regex.IsMatch(uri.Host, @"(^|\.)(github\.com|githubusercontent\.com)$", RegexOptions.IgnoreCase);
        }

        /// <summary>Fichiers officiels de PresentMon (nom, adresse, empreinte SHA256 publiée par GitHub ou vide), le plus récent d'abord.</summary>
        public static List<Tuple<string, string, string>> Officiels()
        {
            string json;
            using (var w = Client()) json = w.DownloadString("https://api.github.com/repos/" + Depot + "/releases?per_page=10");
            var l = new List<Tuple<string, string, string>>();
            foreach (var r in Json.Objets(Json.Lire(json)))
            {
                if (Json.Bool(r, "draft") || Json.Bool(r, "prerelease")) continue;
                foreach (var a in Json.Objets(Json.Valeur(r, "assets")))
                {
                    string nom = Json.Texte(a, "name"), url = Json.Texte(a, "browser_download_url"), dg = Json.Texte(a, "digest");
                    if (!NomOfficiel.IsMatch(nom) || !UrlOfficielle(url)) continue;
                    var m = Regex.Match(dg, "^sha256:([0-9a-fA-F]{64})$");
                    l.Add(Tuple.Create(nom, url, m.Success ? m.Groups[1].Value.ToUpperInvariant() : ""));
                }
            }
            return l;
        }

        /// <summary>Télécharge la dernière version de PresentMon et la vérifie. Renvoie le fichier (dossier temporaire) et son empreinte.</summary>
        public static string Telecharger(out string empreinte, out string version)
        {
            empreinte = null; version = "";
            var o = Officiels().FirstOrDefault();
            if (o == null) throw new InvalidOperationException(Langue.T("la page officielle de PresentMon ne propose pas de version pour ce PC."));
            version = Regex.Match(o.Item1, @"\d+(\.\d+){1,3}").Value;
            string dossier = Path.Combine(Path.GetTempPath(), "NettoyagePC-presentmon-" + Guid.NewGuid().ToString("N").Substring(0, 10));
            Directory.CreateDirectory(dossier);
            string f = Path.Combine(dossier, o.Item1);
            using (var w = Client()) w.DownloadFile(o.Item2, f);
            string h = Moteur.Empreinte(f);
            bool ok = o.Item3 != "" ? h == o.Item3 : SigneParIntel(f);
            if (!ok)
            {
                try { File.Delete(f); } catch { }
                throw new InvalidOperationException(Langue.T("le fichier téléchargé ne correspond pas à la version officielle (téléchargement corrompu ou modifié). Rien n'a été installé."));
            }
            empreinte = h;
            return f;
        }

        // ------------------------------------------------------------ Signature numérique (Authenticode)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WINTRUST_FILE_INFO { public uint cbStruct; [MarshalAs(UnmanagedType.LPWStr)] public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        private struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice; public IntPtr pFile;
            public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, IntPtr donnees);

        /// <summary>Signature numérique valide d'Intel Corporation.</summary>
        public static bool SigneParIntel(string fichier)
        {
            return SignePar(fichier, new Regex(@"(^|,\s*)O=Intel Corporation(,|$)", RegexOptions.IgnoreCase));
        }

        /// <summary>Signature numérique (Authenticode) valide, vérifiée par Windows, et signataire reconnu par « signataire »
        /// (appliqué au sujet du certificat : « CN=…, O=…, C=… »).</summary>
        public static bool SignePar(string fichier, Regex signataire)
        {
            if (!Natif.EstWindows) return false;
            IntPtr pFichier = IntPtr.Zero, pDonnees = IntPtr.Zero;
            try
            {
                var fi = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = fichier };
                pFichier = Marshal.AllocHGlobal(Marshal.SizeOf(fi)); Marshal.StructureToPtr(fi, pFichier, false);
                var d = new WINTRUST_DATA { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)), dwUIChoice = 2, fdwRevocationChecks = 0, dwUnionChoice = 1, pFile = pFichier, dwProvFlags = 0x1000 };
                pDonnees = Marshal.AllocHGlobal(Marshal.SizeOf(d)); Marshal.StructureToPtr(d, pDonnees, false);
                if (WinVerifyTrust(IntPtr.Zero, new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), pDonnees) != 0) return false;
                var c = X509Certificate.CreateFromSignedFile(fichier);
                return signataire.IsMatch(c.Subject ?? "");
            }
            catch { return false; }
            finally
            {
                if (pDonnees != IntPtr.Zero) { Marshal.DestroyStructure(pDonnees, typeof(WINTRUST_DATA)); Marshal.FreeHGlobal(pDonnees); }
                if (pFichier != IntPtr.Zero) { Marshal.DestroyStructure(pFichier, typeof(WINTRUST_FILE_INFO)); Marshal.FreeHGlobal(pFichier); }
            }
        }

        // ------------------------------------------------------------ Mesure (autorisation administrateur)
        /// <summary>
        /// mesurer-fps source|- empreinte processus.exe secondes délai : installe PresentMon dans Program Files si besoin
        /// (copie revérifiée : empreinte identique à un fichier officiel publié sur GitHub, ou signature d'Intel), puis mesure.
        /// </summary>
        public static int MesurerEnAdmin(string[] args)
        {
            if (args.Length < 6) return 3;
            string source = args[1], empreinte = (args[2] ?? "").ToUpperInvariant(), processus = args[3];
            int secondes, delai;
            if (!Regex.IsMatch(empreinte, "^[A-F0-9]{64}$") || !Regex.IsMatch(processus, @"^[\w .()+\-]{1,100}\.exe$") || processus.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return 3;
            if (!int.TryParse(args[4], out secondes) || secondes < 5 || secondes > 600 || !int.TryParse(args[5], out delai) || delai < 0 || delai > 60) return 3;
            int inst = InstallerEnAdmin(source, empreinte);
            if (inst != 0) return inst;
            string dossierCsv = Path.GetDirectoryName(Csv);
            Directory.CreateDirectory(dossierCsv);
            if (File.Exists(Csv)) File.Delete(Csv);
            var psi = new ProcessStartInfo(Exe, Elevation.Joindre(new[]
            {
                "--process_name", processus, "--output_file", Csv, "--timed", secondes.ToString(CultureInfo.InvariantCulture), "--terminate_after_timed",
                "--delay", delai.ToString(CultureInfo.InvariantCulture), "--session_name", "NettoyagePC", "--stop_existing_session", "--no_console_stats"
            })) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = DossierOutils };
            using (var p = Process.Start(psi))
            {
                if (!p.WaitForExit((secondes + delai + 45) * 1000)) { try { p.Kill(); } catch { } }
            }
            return File.Exists(Csv) && new FileInfo(Csv).Length > 0 ? 0 : 5;
        }

        /// <summary>Installe PresentMon dans Program Files si besoin (copie revérifiée : officielle ou signée Intel). 0 = prêt.</summary>
        private static int InstallerEnAdmin(string source, string empreinte)
        {
            Directory.CreateDirectory(DossierOutils);
            if (!File.Exists(Exe) || Moteur.Empreinte(Exe) != empreinte)
            {
                if (source == "-" || !File.Exists(source) || !NomOfficiel.IsMatch(Path.GetFileName(source))) return 3;
                string tmp = Path.Combine(DossierOutils, "PresentMon.nouveau");
                if (File.Exists(tmp)) File.Delete(tmp);
                File.Copy(source, tmp);
                bool officiel = false;
                if (Moteur.Empreinte(tmp) == empreinte)
                {
                    try { officiel = Officiels().Any(o => o.Item3 == empreinte); } catch { }
                    if (!officiel) officiel = SigneParIntel(tmp);
                }
                if (!officiel) { try { File.Delete(tmp); } catch { } return 4; }
                if (File.Exists(Exe)) File.Delete(Exe);
                File.Move(tmp, Exe);
                if (Moteur.Empreinte(Exe) != empreinte) { try { File.Delete(Exe); } catch { } return 4; }
            }
            return 0;
        }

        // ------------------------------------------------------------ FPS en direct (overlay, 5.11)
        // Une seule autorisation de Windows au démarrage : un petit processus administrateur de Velox fait tourner PresentMon
        // tant que Velox garde le « témoin » (un mutex nommé). Dès que Velox le lâche ou se ferme, tout s'arrête tout seul.
        // PresentMon écrit ses mesures sur sa sortie (une ligne par image, tout de suite) ; le processus administrateur les
        // recopie dans un fichier que Velox peut lire en même temps (un fichier écrit par PresentMon lui-même est verrouillé).
        public static string CsvDirect { get { return Path.Combine(DossierOutils, "mesures", "direct.csv"); } }
        private const string Temoin = @"Local\VeloxFpsDirect";
        private const string SessionDirect = "NettoyagePC-direct";
        private static System.Threading.Mutex temoin;
        private static Process aideDirect;
        private static long positionDirect; private static string resteDirect = ""; private static int[] colonnesDirect; private static int videsDirect;

        /// <summary>Les FPS en direct tournent (le processus administrateur est vivant).</summary>
        public static bool DirectActif
        {
            get
            {
                if (temoin == null) return false;
                try { var a = aideDirect; if (a != null && a.HasExited) { ArreterDirect(); return false; } } catch { }
                return true;
            }
        }

        private static bool TemoinPresent()
        {
            try { System.Threading.Mutex m; if (System.Threading.Mutex.TryOpenExisting(Temoin, out m)) { m.Dispose(); return true; } return false; }
            catch (UnauthorizedAccessException) { return true; }   // il existe, mais appartient à un autre compte : Velox tourne
            catch { return false; }
        }

        /// <summary>Arrête la session de mesure de Windows laissée par PresentMon (elle survit à son arrêt forcé).</summary>
        private static void ArreterSessionDirect()
        {
            try
            {
                var psi = new ProcessStartInfo(Exe, Elevation.Joindre(new[] { "--terminate_existing_session", "--session_name", SessionDirect })) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = DossierOutils };
                using (var p = Process.Start(psi)) { if (!p.WaitForExit(10000)) { try { p.Kill(); } catch { } } }
            }
            catch { }
        }

        /// <summary>fps-direct source|- empreinte : (administrateur) fait tourner PresentMon tant que le témoin existe.</summary>
        public static int DirectEnAdmin(string[] args)
        {
            if (args.Length < 3) return 3;
            string source = args[1], empreinte = (args[2] ?? "").ToUpperInvariant();
            if (!Regex.IsMatch(empreinte, "^[A-F0-9]{64}$")) return 3;
            int inst = InstallerEnAdmin(source, empreinte);
            if (inst != 0) return inst;
            Directory.CreateDirectory(Path.GetDirectoryName(CsvDirect));
            var attente = DateTime.Now.AddSeconds(20);
            while (!TemoinPresent() && DateTime.Now < attente) System.Threading.Thread.Sleep(250);
            var fin = DateTime.Now.AddHours(8);   // jamais plus de 8 heures d'affilée
            int echecs = 0;
            try
            {
                while (TemoinPresent() && DateTime.Now < fin)
                {
                    var debut = DateTime.Now;
                    var recu = new StringBuilder();
                    string entete = null; long ecrit = 0;
                    var psi = new ProcessStartInfo(Exe, Elevation.Joindre(new[] { "--output_stdout", "--session_name", SessionDirect, "--stop_existing_session", "--no_console_stats" }))
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = DossierOutils };
                    using (var p = Process.Start(psi))
                    using (var fs = new FileStream(CsvDirect, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete))
                    {
                        p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (recu) recu.Append(e.Data).Append('\n'); };
                        p.BeginOutputReadLine();
                        while (!p.HasExited && TemoinPresent() && DateTime.Now < fin)
                        {
                            p.WaitForExit(250);
                            string t;
                            lock (recu) { t = recu.ToString(); recu.Clear(); }
                            if (t.Length == 0) continue;
                            if (entete == null)
                            {
                                foreach (string l in t.Split('\n')) if (l.TrimStart('\uFEFF').StartsWith("Application,", StringComparison.OrdinalIgnoreCase)) { entete = l.TrimStart('\uFEFF') + "\n"; break; }
                            }
                            // le fichier ne grossit jamais beaucoup : au-delà de 8 Mo il repart de zéro (avec sa ligne d'en-tête)
                            if (ecrit > 8 * 1024 * 1024)
                            {
                                fs.SetLength(0); fs.Position = 0; ecrit = 0;
                                if (entete != null) { var o = Encoding.UTF8.GetBytes(entete); fs.Write(o, 0, o.Length); ecrit = o.Length; }
                            }
                            var octets = Encoding.UTF8.GetBytes(t);
                            fs.Write(octets, 0, octets.Length); fs.Flush();
                            ecrit += octets.Length;
                        }
                        if (!p.HasExited) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
                    }
                    ArreterSessionDirect();
                    // PresentMon qui s'arrête tout de suite, trois fois de suite : on abandonne (jamais de relance en boucle)
                    if ((DateTime.Now - debut).TotalSeconds < 5 && TemoinPresent()) { if (++echecs >= 3) return 5; System.Threading.Thread.Sleep(1000); }
                    else echecs = 0;
                }
            }
            finally { try { if (File.Exists(CsvDirect)) File.Delete(CsvDirect); } catch { } }
            return 0;
        }

        /// <summary>Démarre les FPS en direct (télécharge PresentMon si besoin, puis une autorisation de Windows). Renvoie "" ou l'erreur.</summary>
        public static string DemarrerDirect(Action<string> etat)
        {
            if (DirectActif) return "";
            if (!Natif.EstWindows) return Langue.T("Disponible seulement sous Windows.");
            try
            {
                string source = "-", empreinte, version;
                bool telecharger = !OutilPresent;
                if (telecharger) { etat(Langue.T("Téléchargement et vérification de PresentMon...")); source = Telecharger(out empreinte, out version); }
                else empreinte = Moteur.Empreinte(Exe);
                if (empreinte == null) return Langue.T("PresentMon est illisible : réessaie.");
                etat(Langue.T("Windows demande ton autorisation pour compter les images : clique sur « Oui »."));
                temoin = new System.Threading.Mutex(false, Temoin);
                positionDirect = 0; resteDirect = ""; colonnesDirect = null; videsDirect = 0;
                try
                {
                    var psi = new ProcessStartInfo(Chemins.Exe, "--commande " + Elevation.Joindre(new[] { "fps-direct", source, empreinte }.Concat(Elevation.ArgumentsUtilisateur())))
                    { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Chemins.Ici };
                    var p = Process.Start(psi);
                    aideDirect = p;
                    // s'il s'arrête tout de suite, c'est un refus (PresentMon non vérifié…) : on le dit
                    if (p != null && p.WaitForExit(telecharger ? 15000 : 6000))
                    {
                        int code = 1; try { code = p.ExitCode; } catch { }
                        ArreterDirect();
                        return code == 4 ? Langue.T("PresentMon n'a pas pu être vérifié comme version officielle : rien n'a été installé.") : Langue.F("Les FPS en direct n'ont pas pu démarrer (code {0}).", code);
                    }
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { ArreterDirect(); return Langue.T("FPS en direct annulés : l'autorisation de Windows a été refusée."); }
                return "";
            }
            catch (Exception ex) { ArreterDirect(); return Langue.T("FPS en direct impossibles : ") + ex.Message; }
        }

        /// <summary>Arrête les FPS en direct : le processus administrateur s'arrête tout seul dans la seconde.</summary>
        public static void ArreterDirect()
        {
            var m = temoin; temoin = null;
            try { if (m != null) m.Dispose(); } catch { }
            var a = aideDirect; aideDirect = null;
            try { if (a != null) a.Dispose(); } catch { }
        }

        /// <summary>Durées (ms) des images de l'application retenue par le dernier LireDirect (vide si aucune), et son numéro de processus.</summary>
        public static List<double> ImagesDirect = new List<double>();
        public static int PidDirect;

        /// <summary>
        /// Images par seconde affichées depuis le dernier appel (une fois par seconde environ) : le programme au premier
        /// plan s'il affiche des images, sinon celui qui en affiche le plus. -1 = rien de mesuré. « application » reçoit son nom.
        /// </summary>

        public static double LireDirect(string fichier, int pidPremierPlan, out string application)
        {
            application = "";
            ImagesDirect = new List<double>(); PidDirect = 0;
            try
            {
                if (!File.Exists(fichier)) { positionDirect = 0; resteDirect = ""; colonnesDirect = null; return -1; }
                string nouveau;
                using (var fs = new FileStream(fichier, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length < positionDirect) { positionDirect = 0; resteDirect = ""; colonnesDirect = null; }   // nouvelle tranche : le fichier repart de zéro
                    if (fs.Length - positionDirect > 4 * 1024 * 1024) { positionDirect = fs.Length - 512 * 1024; resteDirect = ""; }   // en retard : on saute au présent
                    fs.Seek(positionDirect, SeekOrigin.Begin);
                    var tampon = new byte[fs.Length - positionDirect];
                    int lu = fs.Read(tampon, 0, tampon.Length);
                    positionDirect += lu;
                    nouveau = resteDirect + Encoding.UTF8.GetString(tampon, 0, lu);
                }
                int dernier = nouveau.LastIndexOf('\n');
                if (dernier < 0) { resteDirect = nouveau; return videsDirect++ >= 3 ? -1 : -2; }
                resteDirect = nouveau.Substring(dernier + 1);
                var somme = new Dictionary<string, double>(); var nombre = new Dictionary<string, int>(); var noms = new Dictionary<string, string>();
                var durees = new Dictionary<string, List<double>>();
                foreach (string brute in nouveau.Substring(0, dernier).Split('\n'))
                {
                    string l = brute.TrimEnd('\r');
                    if (l.Length == 0) continue;
                    var c = l.Split(',');
                    if (colonnesDirect == null || c[0].TrimStart('\uFEFF').Equals("Application", StringComparison.OrdinalIgnoreCase))
                    {
                        var entete = c.Select(x => x.Trim().TrimStart('\uFEFF')).ToList();
                        int it = -1;
                        foreach (var n in new[] { "MsBetweenPresents", "FrameTime", "MsBetweenDisplayChange" }) { it = entete.FindIndex(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)); if (it >= 0) break; }
                        if (it >= 0) colonnesDirect = new[] { it, entete.IndexOf("Application"), entete.IndexOf("ProcessID"), entete.IndexOf("SwapChainAddress") };
                        if (it >= 0) continue;
                        if (colonnesDirect == null) continue;
                    }
                    int iT = colonnesDirect[0], iA = colonnesDirect[1], iP = colonnesDirect[2], iC = colonnesDirect[3];
                    if (c.Length <= iT) continue;
                    double ms;
                    if (!double.TryParse(c[iT], NumberStyles.Float, CultureInfo.InvariantCulture, out ms) || ms <= 0 || ms > 5000) continue;
                    string app = iA >= 0 && iA < c.Length ? c[iA] : "";
                    if (app.Equals("dwm.exe", StringComparison.OrdinalIgnoreCase) || app.Equals("Velox.exe", StringComparison.OrdinalIgnoreCase)) continue;   // le bureau et Velox lui-même
                    string cle = (iP >= 0 && iP < c.Length ? c[iP] : "") + "|" + (iC >= 0 && iC < c.Length ? c[iC] : "");
                    double s; somme.TryGetValue(cle, out s); somme[cle] = s + ms;
                    int k; nombre.TryGetValue(cle, out k); nombre[cle] = k + 1;
                    noms[cle] = app;
                    List<double> ld; if (!durees.TryGetValue(cle, out ld)) durees[cle] = ld = new List<double>();
                    ld.Add(ms);
                }
                if (nombre.Count == 0) return videsDirect++ >= 3 ? -1 : -2;
                videsDirect = 0;
                string choix = null;
                if (pidPremierPlan > 0)
                {
                    string prefixe = pidPremierPlan.ToString(CultureInfo.InvariantCulture) + "|";
                    choix = nombre.Where(kv => kv.Key.StartsWith(prefixe, StringComparison.Ordinal)).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault();
                }
                if (choix == null) choix = nombre.OrderByDescending(kv => kv.Value).First().Key;
                if (nombre[choix] < 2 || somme[choix] <= 0) return -2;
                application = noms[choix];
                ImagesDirect = durees[choix];
                int pidChoisi; if (int.TryParse(choix.Split('|')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out pidChoisi)) PidDirect = pidChoisi;
                return 1000.0 * nombre[choix] / somme[choix];
            }
            catch { return -1; }
        }

        // ------------------------------------------------------------ Résultats
        /// <summary>Calcule les images par seconde à partir du fichier de PresentMon (la chaîne d'affichage la plus active du jeu).</summary>
        public static MesureFps Analyser(string fichier)
        {
            var lignes = File.ReadAllLines(fichier);
            if (lignes.Length < 3) return null;
            var entete = lignes[0].Split(',').Select(x => x.Trim().TrimStart('\uFEFF')).ToList();
            int iTemps = -1;
            foreach (var n in new[] { "MsBetweenPresents", "FrameTime", "MsBetweenDisplayChange" })
            {
                iTemps = entete.FindIndex(x => x.Equals(n, StringComparison.OrdinalIgnoreCase));
                if (iTemps >= 0) break;
            }
            int iApp = entete.IndexOf("Application"), iChaine = entete.IndexOf("SwapChainAddress"), iPid = entete.IndexOf("ProcessID");
            if (iTemps < 0) return null;
            var parChaine = new Dictionary<string, List<double>>();
            string nomJeu = "";
            foreach (var l in lignes.Skip(1))
            {
                var c = l.Split(',');
                if (c.Length <= iTemps) continue;
                double ms;
                if (!double.TryParse(c[iTemps], NumberStyles.Float, CultureInfo.InvariantCulture, out ms) || ms <= 0 || ms > 5000) continue;
                string cle = (iPid >= 0 && iPid < c.Length ? c[iPid] : "") + "|" + (iChaine >= 0 && iChaine < c.Length ? c[iChaine] : "");
                List<double> v; if (!parChaine.TryGetValue(cle, out v)) { v = new List<double>(); parChaine[cle] = v; }
                v.Add(ms);
                if (nomJeu == "" && iApp >= 0 && iApp < c.Length) nomJeu = c[iApp];
            }
            if (parChaine.Count == 0) return null;
            var t = parChaine.OrderByDescending(kv => kv.Value.Count).First().Value;
            if (t.Count < 20) return null;
            double total = t.Sum();
            var tri = t.OrderByDescending(x => x).ToList();
            Func<double, double> bas = part => { int n = Math.Max(1, (int)Math.Ceiling(tri.Count * part)); return 1000.0 / tri.Take(n).Average(); };
            var med = t.OrderBy(x => x).ElementAt(t.Count / 2);
            return new MesureFps
            {
                Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Jeu = Path.GetFileNameWithoutExtension(nomJeu), Images = t.Count, Secondes = (int)Math.Round(total / 1000),
                Moyenne = 1000.0 * t.Count / total, Bas1 = bas(0.01), Bas01 = bas(0.001), Saccades = t.Count(x => x > Math.Max(2.5 * med, med + 12))
            };
        }

        public static List<MesureFps> Historique()
        {
            return Json.Objets(Json.LireFichier(FichierHistorique)).Select(MesureFps.DepuisJson).OrderByDescending(m => m.Date).ToList();
        }

        public static void Enregistrer(List<MesureFps> l)
        {
            try { Directory.CreateDirectory(Chemins.Local); FichierPartage.Remplacer(FichierHistorique, Json.Ecrire(l.OrderByDescending(m => m.Date).Take(300).Select(m => (object)m.VersJson()).ToArray())); }
            catch (Exception ex) { JournalDemarrage.Erreur("historique des FPS", ex); }
        }

        private static readonly HashSet<string> Ignorer = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp", "Taskmgr", "Velox", "NettoyagePC", "steamwebhelper", "msedgewebview2" };

        /// <summary>Fenêtres ouvertes (les jeux reconnus d'abord) : ce qu'on peut mesurer.</summary>
        public static List<CibleJeu> FenetresOuvertes()
        {
            var l = new List<CibleJeu>();
            HashSet<string> exesJeux;
            try { exesJeux = new HashSet<string>(DetectionJeux.Lister().Where(j => j.Exe != "").Select(j => Path.GetFileName(j.Exe)), StringComparer.OrdinalIgnoreCase); } catch { exesJeux = new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
            int moi = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == moi || p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle) || Ignorer.Contains(p.ProcessName)) continue;
                    string chemin = ""; try { chemin = p.MainModule.FileName; } catch { }
                    string exe = p.ProcessName + ".exe";
                    bool jeu = exesJeux.Contains(exe) || Regex.IsMatch(chemin, @"steamapps\\common|Epic Games|XboxGames|Riot Games|Ubisoft Game Launcher\\games|EA Games|GOG Galaxy\\Games|Battle\.net", RegexOptions.IgnoreCase);
                    if (l.Any(c => c.Processus.Equals(exe, StringComparison.OrdinalIgnoreCase))) continue;
                    l.Add(new CibleJeu { Processus = exe, Jeu = jeu, Libelle = (jeu ? "★ " : "") + p.MainWindowTitle.Trim() + "  (" + exe + ")" });
                }
                catch { }
                finally { p.Dispose(); }
            }
            return l.OrderByDescending(c => c.Jeu).ThenBy(c => c.Libelle).ToList();
        }

        /// <summary>
        /// Mesure complète (bloquante, hors du fil de l'interface) : téléchargement vérifié de PresentMon s'il manque, autorisation
        /// de Windows, mesure, analyse. etat : message à afficher ; debut : la mesure démarre (pour le compte à rebours).
        /// </summary>
        public static MesureFps Mesurer(CibleJeu c, int secondes, int delai, string libelle, Action<string> etat, Action debut, out string erreur)
        {
            erreur = null; MesureFps m = null;
            bool telecharger = !OutilPresent;
            try
            {
                string source = "-", empreinte, version;
                if (telecharger) { etat("Téléchargement et vérification de PresentMon..."); source = Telecharger(out empreinte, out version); }
                else empreinte = Moteur.Empreinte(Exe);
                if (empreinte == null) throw new InvalidOperationException(Langue.T("PresentMon est illisible : réessaie."));
                etat("Windows demande ton autorisation pour la mesure : clique sur « Oui ».");
                debut();
                int code = Elevation.CommandeAttendre(secondes + delai + 90, "mesurer-fps", source, empreinte, c.Processus, secondes.ToString(), delai.ToString());
                if (telecharger && source != "-") try { Directory.Delete(Path.GetDirectoryName(source), true); } catch { }
                if (code == -1) erreur = Langue.T("Mesure annulée : l'autorisation de Windows a été refusée.");
                else if (code == 4) erreur = Langue.T("PresentMon n'a pas pu être vérifié comme version officielle : rien n'a été installé.");
                else if (code == 5) erreur = Langue.T("Aucune image mesurée : le jeu était-il bien ouvert et au premier plan pendant la mesure ?");
                else if (code != 0) erreur = Langue.F("La mesure n'a pas pu se faire (code {0}).", code);
                else
                {
                    m = Analyser(Csv);
                    if (m == null) erreur = Langue.T("Pas assez d'images mesurées : reste dans le jeu pendant toute la mesure.");
                    else { m.Libelle = libelle; m.Jeu = c.Processus.Substring(0, c.Processus.Length - 4); }
                }
            }
            catch (Exception ex) { erreur = Langue.T("Mesure impossible : ") + ex.Message; m = null; }
            return m;
        }

        /// <summary>Comparaison avec la mesure précédente du même jeu. niveau : 0 pas de comparaison, 1 baisse, 2 gain, 3 égalité.</summary>
        public static string Comparaison(List<MesureFps> historique, MesureFps m, out int niveau)
        {
            var avant = historique.Where(x => x != m && x.Jeu == m.Jeu && string.CompareOrdinal(x.Date, m.Date) < 0).OrderByDescending(x => x.Date).FirstOrDefault();
            if (avant == null) { niveau = 0; return Langue.T("Fais une autre mesure après ton réglage pour voir la différence."); }
            Func<double, double, string> pct = (a, b) => { double d = a > 0 ? (b - a) / a * 100 : 0; return (d >= 0 ? "+" : "") + d.ToString("0", Appli.Fr) + " %"; };
            double gain = avant.Moyenne > 0 ? (m.Moyenne - avant.Moyenne) / avant.Moyenne : 0;
            niveau = gain >= 0.03 ? 2 : gain <= -0.03 ? 1 : 3;
            return Langue.F("Par rapport à « {0} » : {1} de FPS moyen, {2} sur les 1 % les plus lents, {3} sur les 0,1 %.", avant.Libelle, pct(avant.Moyenne, m.Moyenne), pct(avant.Bas1, m.Bas1), pct(avant.Bas01, m.Bas01))
                + (Math.Abs(gain) < 0.03 ? "  " + Langue.T("(différence trop faible pour être sûre : refais la mesure au même endroit)") : "");
        }
    }
}
