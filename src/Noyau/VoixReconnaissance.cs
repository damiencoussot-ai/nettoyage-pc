// Velox 6.0 - « Velox te parle » : de la voix au texte, sur ce PC, sans Internet (modèle Canary, moteur sherpa-onnx).
// Le modèle prend environ 500 Mo de mémoire : il tourne dans un processus à part (« Velox --voix-ecoute »), lancé au premier
// appel, en priorité réduite pour ne pas gêner le jeu, et fermé après quelques minutes sans parler. S'il plante, Velox
// continue. Dialogue par les tuyaux du processus : un nombre d'échantillons puis les échantillons (16 kHz, -1 à 1) dans un
// sens, une longueur puis le texte (UTF-8) dans l'autre. Le son ne quitte pas la mémoire : rien n'est écrit sur le disque.
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace NettoyagePC
{
    internal sealed class VoixReconnaissance : IDisposable
    {
        public const string Commande = "--voix-ecoute";
        public const int Frequence = 16000;
        private const string Pret = "\u0001pret", Panne = "\u0001panne:";
        private const int SecondesMax = 30;

        /// <summary>(essais) programme publié à lancer à la place de celui de l'essai.</summary>
        internal static string ProgrammeEssai;

        private readonly object verrou = new object();
        private readonly string dossier, langue;
        private readonly int minutesRepos;
        private Process enfant;
        private bool pret, jete;
        private Timer repos;

        /// <summary>« minutesRepos » : sans phrase pendant ce temps, la mémoire est rendue (0 : jamais).</summary>
        public VoixReconnaissance(string dossierModele, string langueVoix, int minutesDeRepos = 5) { dossier = dossierModele; langue = langueVoix; minutesRepos = minutesDeRepos; }

        /// <summary>Lance le processus sans attendre (dès que la touche est enfoncée : le modèle se charge pendant que la
        /// personne parle).</summary>
        public void Prechauffer() { ThreadPool.QueueUserWorkItem(_ => { lock (verrou) { if (jete) return; try { Demarrer(); } catch (Exception ex) { JournalDemarrage.Erreur("voix (reconnaissance)", ex); Tuer(); } } }); }

        /// <summary>Texte de ce son, "" si rien n'est compris. Exception si la reconnaissance ne marche pas.</summary>
        public string Transcrire(float[] son)
        {
            lock (verrou)
            {
                try
                {
                    Demarrer();
                    string r = Echanger(son);
                    Reposer();
                    return r;
                }
                catch { Tuer(); throw; }
            }
        }

        private string Echanger(float[] son)
        {
            // un processus bloqué ne doit pas bloquer Velox : au bout de 20 s il est tué, et la lecture échoue
            using (new Timer(_ => { try { enfant.Kill(); } catch { } }, null, 20000, Timeout.Infinite))
            {
                var w = new BinaryWriter(enfant.StandardInput.BaseStream);
                w.Write(son.Length);
                var o = new byte[son.Length * 4]; Buffer.BlockCopy(son, 0, o, 0, o.Length);
                w.Write(o); w.Flush();
                return LireTexte(enfant.StandardOutput.BaseStream);
            }
        }

        private void Demarrer()
        {
            if (jete) throw new ObjectDisposedException("voix");   // voix coupée entre-temps : 500 Mo resteraient pris pour rien
            if (enfant != null && !enfant.HasExited && pret) return;
            Tuer();
            // publié : Velox.exe lui-même ; en essai (dotnet test), le programme est une bibliothèque lancée par dotnet
            string exe = ProgrammeEssai ?? Environment.ProcessPath, dll = typeof(VoixReconnaissance).Assembly.Location;
            bool parDotnet = dll != "" && !Path.GetFileNameWithoutExtension(exe).Equals("Velox", StringComparison.OrdinalIgnoreCase);
            var i = new ProcessStartInfo(parDotnet ? "dotnet" : exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            if (parDotnet) i.ArgumentList.Add(dll);
            i.ArgumentList.Add(Commande); i.ArgumentList.Add(dossier); i.ArgumentList.Add(langue);
            enfant = Process.Start(i);
            string r;
            using (new Timer(_ => { try { enfant.Kill(); } catch { } }, null, 30000, Timeout.Infinite)) r = LireTexte(enfant.StandardOutput.BaseStream);
            if (r != Pret) throw new InvalidOperationException(r.StartsWith(Panne, StringComparison.Ordinal) ? r.Substring(Panne.Length) : "la reconnaissance n'a pas démarré");
            pret = true;
            Reposer();
        }

        private void Reposer()
        {
            if (repos != null) repos.Dispose();
            repos = minutesRepos > 0 ? new Timer(_ => { lock (verrou) Tuer(); }, null, TimeSpan.FromMinutes(minutesRepos), Timeout.InfiniteTimeSpan) : null;
        }

        private void Tuer()
        {
            pret = false;
            if (enfant == null) return;
            try { if (!enfant.HasExited) enfant.Kill(); } catch { }
            enfant.Dispose(); enfant = null;
        }

        public void Dispose() { lock (verrou) { jete = true; if (repos != null) repos.Dispose(); repos = null; Tuer(); } }

        // ---------------------------------------------------------------- tuyaux

        private static string LireTexte(Stream s)
        {
            var r = new BinaryReader(s, Encoding.UTF8, true);
            int n = r.ReadInt32();
            if (n < 0 || n > 65536) throw new InvalidDataException("réponse de la reconnaissance");
            var o = r.ReadBytes(n);
            if (o.Length != n) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(o);
        }

        private static void EcrireTexte(Stream s, string t)
        {
            var o = Encoding.UTF8.GetBytes(t ?? "");
            var w = new BinaryWriter(s, Encoding.UTF8, true);
            w.Write(o.Length); w.Write(o); w.Flush(); s.Flush();
        }

        // ---------------------------------------------------------------- le processus à part

        /// <summary>« Velox --voix-ecoute dossier langue » : charge le modèle puis répond jusqu'à la fermeture du tuyau.</summary>
        public static int Executer(string[] args)
        {
            if (args.Length < 3) return 2;
            using (var entree = Console.OpenStandardInput())
            using (var sortie = Console.OpenStandardOutput())
            {
                SherpaOnnx.OfflineRecognizer moteur;
                try
                {
                    try { using (var p = Process.GetCurrentProcess()) p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    string l = args[2] == "en" || args[2] == "es" ? args[2] : "fr";
                    var c = new SherpaOnnx.OfflineRecognizerConfig();
                    c.ModelConfig.Canary.Encoder = Path.Combine(args[1], "encoder.int8.onnx");
                    c.ModelConfig.Canary.Decoder = Path.Combine(args[1], "decoder.int8.onnx");
                    c.ModelConfig.Canary.SrcLang = l; c.ModelConfig.Canary.TgtLang = l; c.ModelConfig.Canary.UsePnc = 1;
                    c.ModelConfig.Tokens = Path.Combine(args[1], "tokens.txt");
                    c.ModelConfig.NumThreads = 2; c.ModelConfig.Provider = "cpu"; c.ModelConfig.Debug = 0;
                    // un fichier absent ferait quitter le moteur sans un mot
                    foreach (string f in new[] { c.ModelConfig.Canary.Encoder, c.ModelConfig.Canary.Decoder, c.ModelConfig.Tokens })
                        if (!File.Exists(f)) throw new FileNotFoundException(Path.GetFileName(f));
                    moteur = new SherpaOnnx.OfflineRecognizer(c);
                }
                catch (Exception ex) { EcrireTexte(sortie, Panne + ex.GetType().Name + " " + ex.Message); return 3; }
                using (moteur)
                {
                    EcrireTexte(sortie, Pret);
                    var r = new BinaryReader(entree);
                    while (true)
                    {
                        int n;
                        try { n = r.ReadInt32(); } catch (EndOfStreamException) { return 0; }   // Velox s'est fermé
                        if (n <= 0 || n > SecondesMax * Frequence) return 4;
                        var o = r.ReadBytes(n * 4);
                        if (o.Length != n * 4) return 0;
                        var son = new float[n]; Buffer.BlockCopy(o, 0, son, 0, o.Length);
                        using (var flux = moteur.CreateStream())
                        {
                            flux.AcceptWaveform(Frequence, son);
                            moteur.Decode(flux);
                            EcrireTexte(sortie, flux.Result.Text.Trim());
                        }
                    }
                }
            }
        }
    }
}
