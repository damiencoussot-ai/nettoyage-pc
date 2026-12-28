// Velox 6.0 - « Velox te parle » : fichiers téléchargés à la première utilisation (rien n'est ajouté à l'installateur).
//   écoute : modèle « Canary 180M Flash » de NVIDIA (licence CC-BY 4.0), converti pour sherpa-onnx
//   parole : programme Piper (licence MIT ; il contient espeak-ng, GPL : il reste un programme à part, jamais lié à Velox)
//            et une voix française : « siwis » (CC-BY 4.0) ou « upmc » (CC-BY-SA 4.0)
// Adresses et empreintes SHA256 figées ici : un fichier différent est refusé. Une fois installé, tout marche sans Internet.
using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ICSharpCode.SharpZipLib.BZip2;

namespace NettoyagePC
{
    internal sealed class PaquetVoix
    {
        public string Cle = "", Adresse = "", Empreinte = "";
        public long Taille;
        /// <summary>Fichiers gardés (nom dans l'archive → nom sur le disque) ; null : archive zip gardée en entier.</summary>
        public Dictionary<string, string> Fichiers;
        /// <summary>Un fichier qui doit exister une fois installé.</summary>
        public string Preuve = "";
    }

    internal static class VoixInstallation
    {
        private const string K2 = "https://github.com/k2-fsa/sherpa-onnx/releases/download/";

        public static readonly PaquetVoix Ecoute = new PaquetVoix
        {
            Cle = "ecoute", Adresse = K2 + "asr-models/sherpa-onnx-nemo-canary-180m-flash-en-es-de-fr-int8.tar.bz2", Taille = 153692328,
            Empreinte = "7A38ED8B13F014AD632B09FF8D22E0C6F1359DD046AF9235D281DFAE841B9AB9", Preuve = "encoder.int8.onnx",
            Fichiers = new Dictionary<string, string> { { "encoder.int8.onnx", "encoder.int8.onnx" }, { "decoder.int8.onnx", "decoder.int8.onnx" }, { "tokens.txt", "tokens.txt" } }
        };
        public static readonly PaquetVoix Piper = new PaquetVoix
        {
            Cle = "piper", Adresse = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip", Taille = 22477236,
            Empreinte = "F3C58906402B24F3A96D92145F58ACBA6D86C9B5DB896D207F78DC80811EFCEA", Preuve = Path.Combine("piper", "piper.exe")
        };
        public static readonly PaquetVoix Claire = Voix("claire", "siwis", 67207459, "375909AA30842B3A4EFA10B1BEB1D761AF792960AE6873B4D53889F96C66195B");
        public static readonly PaquetVoix Grave = Voix("grave", "upmc", 80422639, "E9830A331A16F6CC5EF3116A287065E015D3495C3F56B974889A266DA7F89A7F");

        private static PaquetVoix Voix(string cle, string nom, long taille, string empreinte)
        {
            string f = "fr_FR-" + nom + "-medium.onnx";
            return new PaquetVoix
            {
                Cle = cle, Adresse = K2 + "tts-models/vits-piper-fr_FR-" + nom + "-medium.tar.bz2", Taille = taille, Empreinte = empreinte, Preuve = "voix.onnx",
                Fichiers = new Dictionary<string, string> { { f, "voix.onnx" }, { f + ".json", "voix.onnx.json" }, { "MODEL_CARD", "LICENCE-DE-LA-VOIX.txt" } }
            };
        }

        /// <summary>Dossier des fichiers de voix (modifiable pour les essais automatiques).</summary>
        internal static string Racine = Path.Combine(Chemins.Local, "voix");
        public static string Dossier(PaquetVoix p) { return Path.Combine(Racine, p.Cle); }

        /// <summary>Installé en entier : le témoin, écrit en dernier, porte l'empreinte de cette version du paquet.</summary>
        public static bool Present(PaquetVoix p)
        {
            try
            {
                string t = Path.Combine(Dossier(p), "installe.txt");
                return File.Exists(t) && File.ReadAllText(t).Trim() == p.Empreinte && File.Exists(Path.Combine(Dossier(p), p.Preuve));
            }
            catch { return false; }
        }

        /// <summary>Ce qu'il faut pour écouter et parler avec cette voix. La voix téléchargée ne parle que français : dans une
        /// autre langue, Velox parle avec la voix de Windows.</summary>
        public static List<PaquetVoix> Necessaires(bool grave, string langue)
        {
            var l = new List<PaquetVoix> { Ecoute };
            if (langue == "fr") { l.Add(Piper); l.Add(grave ? Grave : Claire); }
            return l;
        }

        /// <summary>Télécharge et installe ce qui manque. « progres » reçoit le pourcentage de l'ensemble. "" si tout est prêt.</summary>
        public static string Installer(List<PaquetVoix> paquets, Action<int> progres, CancellationToken stop)
        {
            var manque = paquets.Where(p => !Present(p)).ToList();
            double total = manque.Sum(p => (double)p.Taille), fait = 0;
            try
            {
                Directory.CreateDirectory(Racine);
                foreach (var p in manque)
                {
                    // 90 % pour le téléchargement, le reste pour la vérification et la décompression
                    double avant = fait;
                    Un(p, part => { if (progres != null) progres((int)Math.Min(99, 100 * (avant + p.Taille * part) / total)); }, stop);
                    fait += p.Taille;
                }
                if (progres != null) progres(100);
                return "";
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return "Téléchargement annulé."; }
            catch (HttpRequestException) { return "Pas de connexion à GitHub : vérifie Internet, puis réessaie."; }
            catch (TaskCanceledException) { return "GitHub met trop de temps à répondre : réessaie."; }
            catch (InvalidDataException ex) { JournalDemarrage.Erreur("installation de la voix", ex); return "Un fichier de voix téléchargé n'est pas celui attendu : rien n'a été installé. Réessaie."; }
            catch (Exception ex) { JournalDemarrage.Erreur("installation de la voix", ex); return ex.Message; }
        }

        private static void Un(PaquetVoix p, Action<double> part, CancellationToken stop)
        {
            string archive = Path.Combine(Racine, p.Cle + ".telechargement"), neuf = Path.Combine(Racine, p.Cle + ".nouveau");
            try
            {
                for (int essai = 0; ; essai++)
                {
                    try { Telecharger(p, archive, x => part(x * 0.9), stop); break; }
                    catch (Exception ex) when (essai == 0 && !stop.IsCancellationRequested && (ex is HttpRequestException || ex is IOException || ex is TaskCanceledException)) { Thread.Sleep(1500); }
                }
                if (!string.Equals(Moteur.Empreinte(archive), p.Empreinte, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("empreinte de " + p.Cle);
                stop.ThrowIfCancellationRequested();
                part(0.92);
                if (Directory.Exists(neuf)) Directory.Delete(neuf, true);
                Directory.CreateDirectory(neuf);
                Extraire(p, archive, neuf, stop);
                File.WriteAllText(Path.Combine(neuf, "installe.txt"), p.Empreinte);
                string final = Dossier(p);
                if (Directory.Exists(final)) Directory.Delete(final, true);
                Directory.Move(neuf, final);
                part(1);
            }
            finally
            {
                try { File.Delete(archive); } catch { }
                try { if (Directory.Exists(neuf)) Directory.Delete(neuf, true); } catch { }
            }
        }

        internal static void Extraire(PaquetVoix p, string archive, string dossier, CancellationToken stop)
        {
            if (p.Fichiers == null) ZipFile.ExtractToDirectory(archive, dossier);   // (refuse tout chemin qui sortirait du dossier)
            else
                using (var f = File.OpenRead(archive))
                using (var bz = new BZip2InputStream(f))
                using (var tar = new TarReader(bz))
                {
                    TarEntry e;
                    while ((e = tar.GetNextEntry()) != null)
                    {
                        stop.ThrowIfCancellationRequested();
                        // seulement les fichiers prévus, sous le nom prévu : aucun chemin de l'archive n'est suivi
                        string nom;
                        if (e.DataStream == null || !p.Fichiers.TryGetValue(e.Name.Substring(e.Name.LastIndexOf('/') + 1), out nom)) continue;
                        e.ExtractToFile(Path.Combine(dossier, nom), true);
                    }
                }
            if (!File.Exists(Path.Combine(dossier, p.Preuve))) throw new InvalidDataException("contenu de " + p.Cle);
            if (p == Claire || p == Grave) RendreLisible(Path.Combine(dossier, p.Preuve));
        }

        /// <summary>Le modèle annonce la version 9 du format ONNX, que Piper refuse (« max supported IR version: 8 »), alors qu'il
        /// n'utilise rien de nouveau : seul ce numéro (deuxième octet du fichier) est remis à 8.</summary>
        internal static void RendreLisible(string modele)
        {
            using (var f = new FileStream(modele, FileMode.Open, FileAccess.ReadWrite))
            {
                if (f.ReadByte() != 8 || f.ReadByte() != 9) return;
                f.Position = 1; f.WriteByte(8);
            }
        }

        private static void Telecharger(PaquetVoix p, string f, Action<double> part, CancellationToken stop)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Velox/" + Appli.Version);
                using (var rep = client.GetAsync(p.Adresse, HttpCompletionOption.ResponseHeadersRead, stop).GetAwaiter().GetResult())
                {
                    rep.EnsureSuccessStatusCode();
                    using (var lecture = rep.Content.ReadAsStreamAsync(stop).GetAwaiter().GetResult())
                    using (var ecriture = new FileStream(f, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var tampon = new byte[1 << 17];
                        long lu = 0; int n, dernier = -1;
                        while ((n = lecture.ReadAsync(tampon, 0, tampon.Length, stop).GetAwaiter().GetResult()) > 0)
                        {
                            lu += n;
                            if (lu > p.Taille) throw new InvalidDataException("taille de " + p.Cle);
                            ecriture.Write(tampon, 0, n);
                            int pc = (int)(lu * 100 / p.Taille);
                            if (pc != dernier) { dernier = pc; part(lu / (double)p.Taille); }
                        }
                        if (lu != p.Taille) throw new IOException("téléchargement interrompu (" + p.Cle + ")");
                    }
                }
            }
        }

        /// <summary>Efface tous les fichiers de voix (environ 300 Mo). "" si c'est fait.</summary>
        public static string Retirer()
        {
            try { if (Directory.Exists(Racine)) Directory.Delete(Racine, true); return ""; }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
