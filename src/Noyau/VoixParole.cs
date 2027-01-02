// Velox 6.0 - « Velox te parle » : la voix de Velox. En français, le programme Piper (à part, téléchargé) fabrique le son en
// deux dixièmes de seconde environ ; ailleurs, ou s'il manque, c'est la voix de Windows. Le son est joué droit dans le
// casque (MoteurSon.JouerSur), sans passer par Pas boostés. Les phrases déjà dites sont gardées en WAV et ressortent tout de suite.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NettoyagePC
{
    internal sealed class VoixParole : IDisposable
    {
        private const int CacheMax = 250;
        private readonly object verrou = new object();
        private readonly PaquetVoix voix;
        private readonly string langue;
        private Process piper;
        private Timer repos;
        private bool jete;
        private CancellationTokenSource lecture = new CancellationTokenSource();

        /// <summary>« voix » : VoixInstallation.Claire ou Grave ; null : voix de Windows.</summary>
        public VoixParole(PaquetVoix voix, string langue) { this.voix = voix; this.langue = langue; }

        private static string Cache { get { return Path.Combine(VoixInstallation.Racine, "phrases"); } }

        /// <summary>Texte tel qu'il doit être prononcé : la voix lit « boostés » à la française et bute sur les sigles.</summary>
        internal static string Prononcer(string t)
        {
            return t.Replace("Pas boostés", "Pas boustés").Replace("FPS", "F P S").Replace("VB-Cable", "V B Câble").Replace("QG Gamer", "Q G Gameur").Replace("%", "pour cent")
                .Replace("«", "").Replace("»", "").Replace("  ", " ").Trim();
        }

        /// <summary>Début d'une phrase de la réponse : ses niveaux, sa première et sa dernière lettre.</summary>
        internal delegate void DebutPhrase(float[][] niveaux, int premiere, int derniere);

        /// <summary>Découpe une réponse en phrases (début et fin de chacune) : la première est dite pendant que la suivante se
        /// fabrique, et une phrase fixe est retrouvée même quand celle d'à côté change.</summary>
        internal static List<KeyValuePair<int, int>> Phrases(string t)
        {
            var l = new List<KeyValuePair<int, int>>(); int de = 0;
            for (int i = 0; i < t.Length; i++)
                if (i == t.Length - 1 || ((t[i] == '.' || t[i] == '!' || t[i] == '?') && t[i + 1] == ' ' && i - de >= 8))
                { if (t.Substring(de, i + 1 - de).Trim() != "") l.Add(new KeyValuePair<int, int>(de, i + 1)); de = i + 1; }
            return l;
        }

        /// <summary>Dit ce texte dans le casque et attend la fin (ou Arreter). « volume » : 0 à 100. "" si c'est fait.</summary>
        public string Dire(string texte, int volume, DebutPhrase debut = null)
        {
            CancellationToken stop;
            lock (lecture) { if (lecture.IsCancellationRequested) lecture = new CancellationTokenSource(); stop = lecture.Token; }
            string sortie = null;
            var phrases = Phrases(texte);
            Func<int, Task<Pret>> preparer = i => i >= phrases.Count ? null : Task.Run(() => Preparer(texte.Substring(phrases[i].Key, phrases[i].Value - phrases[i].Key).Trim(), volume));
            var suivante = preparer(0);
            for (int i = 0; i < phrases.Count; i++)
            {
                var p = suivante.Result;
                if (p.Erreur != "" || stop.IsCancellationRequested) return p.Erreur;
                suivante = preparer(i + 1);
                if (sortie == null) sortie = MoteurSon.SortieCasque();
                int de = phrases[i].Key, a = phrases[i].Value;
                string err = MoteurSon.JouerSur(sortie, p.Son, 2, p.Frequence, stop, _ => { if (debut != null) debut(p.Niveaux, de, a); });
                if (err != "" || stop.IsCancellationRequested) return err;
            }
            return "";
        }

        private sealed class Pret { public string Erreur; public float[] Son; public int Frequence; public float[][] Niveaux; }

        private Pret Preparer(string phrase, int volume)
        {
            var p = new Pret();
            p.Erreur = Fabriquer(phrase, out p.Son, out p.Frequence);
            if (p.Erreur != "") return p;
            Regler(p.Son, volume);
            p.Niveaux = SpectreVoix.Phrase(p.Son, p.Frequence);
            return p;
        }

        /// <summary>Lance Piper sans attendre (la personne commence à parler : la voix sera chargée quand il faudra répondre).</summary>
        public void Prechauffer()
        {
            if (voix != null) ThreadPool.QueueUserWorkItem(_ => { lock (verrou) { if (jete) return; try { Lancer(); Reposer(); } catch (Exception ex) { JournalDemarrage.Erreur("voix (Piper)", ex); TuerPiper(); } } });
        }

        /// <summary>Fabrique d'avance le son des réponses courantes, une phrase à la fois (une vraie réponse passe entre deux).</summary>
        public void Garder(IEnumerable<string> textes)
        {
            if (voix == null) return;
            foreach (string t in textes)
                foreach (var p in Phrases(t))
                {
                    lock (verrou)
                    {
                        if (jete) return;
                        string dit = Prononcer(t.Substring(p.Key, p.Value - p.Key).Trim()), f = Fichier(dit);
                        if (File.Exists(f)) continue;
                        try { Directory.CreateDirectory(Cache); ParPiper(dit, f + ".tmp"); File.Move(f + ".tmp", f, true); }
                        catch (Exception ex) { JournalDemarrage.Erreur("voix (phrases d'avance)", ex); TuerPiper(); return; }
                    }
                    Thread.Sleep(50);
                }
        }

        /// <summary>Se taire tout de suite.</summary>
        public void Arreter() { lock (lecture) lecture.Cancel(); }

        /// <summary>Même niveau pour toutes les phrases (crête à -3 dB au volume 100) : aucune ne surprend en pleine partie.</summary>
        internal static void Regler(float[] s, int volume)
        {
            float max = 0;
            foreach (float v in s) max = Math.Max(max, Math.Abs(v));
            if (max < 1e-4f) return;
            float k = 0.7f / max * Math.Max(0, Math.Min(100, volume)) / 100f;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
        }

        internal string Fabriquer(string texte, out float[] stereo, out int fe)
        {
            stereo = null; fe = 0;
            lock (verrou)
            {
                try
                {
                    Directory.CreateDirectory(Cache);
                    string dit = voix != null ? Prononcer(texte) : texte;
                    string f = Fichier(dit);
                    if (File.Exists(f)) { try { File.SetLastWriteTimeUtc(f, DateTime.UtcNow); } catch { } }   // les plus vieilles partent d'abord
                    else
                    {
                        string essai = f + ".tmp";
                        bool fait = false;
                        if (voix != null)
                            try { ParPiper(dit, essai); fait = true; }
                            catch (Exception ex) { JournalDemarrage.Erreur("voix (Piper)", ex); TuerPiper(); }
                        if (!fait)
                        {
                            // voix de Windows en secours : pas gardée sous le nom de la voix choisie
                            if (voix != null) f = Path.Combine(Cache, "secours.wav");
                            ParWindows(texte, essai);
                        }
                        File.Move(essai, f, true);
                        Alleger();
                    }
                    stereo = LireWav(f, out fe);
                    return "";
                }
                catch (Exception ex) { JournalDemarrage.Erreur("voix (parole)", ex); return "Velox n'arrive pas à parler : la réponse est écrite à l'écran."; }
            }
        }

        private string Fichier(string dit) { return Path.Combine(Cache, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((voix != null ? voix.Cle : "windows-" + langue) + "|" + dit)), 0, 12).ToLowerInvariant() + ".wav"); }

        private static void Alleger()
        {
            foreach (var x in new DirectoryInfo(Cache).GetFiles("*.wav").OrderByDescending(x => x.LastWriteTimeUtc).Skip(CacheMax)) try { x.Delete(); } catch { }
        }

        // ---------------------------------------------------------------- Piper

        internal static string Programme { get { return Path.Combine(VoixInstallation.Dossier(VoixInstallation.Piper), "piper", OperatingSystem.IsWindows() ? "piper.exe" : "piper"); } }

        /// <summary>(essais) Piper varie un peu à chaque phrase : sans ce hasard, l'essai entend toujours le même son.</summary>
        internal static bool SansHasard;

        /// <summary>Piper reste ouvert deux minutes entre deux phrases : charger la voix prend plus de temps que parler.</summary>
        private void Lancer()
        {
            if (piper != null && !piper.HasExited) return;
            TuerPiper();
            var i = new ProcessStartInfo(Programme) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(Programme), StandardInputEncoding = new UTF8Encoding(false) };
            i.ArgumentList.Add("--model"); i.ArgumentList.Add(Path.Combine(VoixInstallation.Dossier(voix), "voix.onnx"));
            i.ArgumentList.Add("--json-input"); i.ArgumentList.Add("--quiet");
            // la voix grave est le deuxième locuteur du modèle « upmc » ; le modèle « siwis » n'en a qu'un et refuse l'option
            if (voix == VoixInstallation.Grave) { i.ArgumentList.Add("--speaker"); i.ArgumentList.Add("1"); }
            if (SansHasard) foreach (var a in new[] { "--noise_scale", "0", "--noise_w", "0" }) i.ArgumentList.Add(a);
            piper = Process.Start(i);
            try { piper.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        }

        private void Reposer()
        {
            if (repos != null) repos.Dispose();
            repos = new Timer(_ => { lock (verrou) TuerPiper(); }, null, TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
        }

        private void ParPiper(string texte, string f)
        {
            Lancer();
            using (new Timer(_ => { try { piper.Kill(); } catch { } }, null, 15000, Timeout.Infinite))
            {
                piper.StandardInput.WriteLine(Json.Ecrire(new Dictionary<string, object> { { "text", texte }, { "output_file", f } }).Replace("\r", "").Replace("\n", " "));
                piper.StandardInput.Flush();
                // il écrit le nom du fichier quand il est fini
                if (piper.StandardOutput.ReadLine() == null) throw new InvalidOperationException("Piper s'est arrêté");
            }
            if (!File.Exists(f) || new FileInfo(f).Length <= 44) throw new InvalidOperationException("Piper n'a rien écrit");
            Reposer();
        }

        private void TuerPiper()
        {
            if (piper == null) return;
            try { if (!piper.HasExited) piper.Kill(); } catch { }
            piper.Dispose(); piper = null;
        }

        // ---------------------------------------------------------------- voix de Windows

        private void ParWindows(string texte, string f)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            dynamic v = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)), flux = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpFileStream", true));
            try
            {
                var voixLangue = v.GetVoices("Language=" + (langue == "en" ? "409" : langue == "es" ? "C0A" : "40C"), "");
                if (voixLangue.Count > 0) v.Voice = voixLangue.Item(0);
                flux.Format.Type = 22;   // 22 kHz, 16 bits, une voie
                flux.Open(f, 3, false);  // 3 : nouveau fichier
                v.AudioOutputStream = flux;
                v.Speak(texte, 0);
                flux.Close();
            }
            finally { AudioWindows.Liberer((object)flux); AudioWindows.Liberer((object)v); }
        }

        /// <summary>WAV 16 bits (une ou deux voies) en deux voies flottantes.</summary>
        internal static float[] LireWav(string f, out int fe)
        {
            var o = File.ReadAllBytes(f);
            int voies = 0, bits = 0; fe = 0;
            if (o.Length < 44 || Encoding.ASCII.GetString(o, 0, 4) != "RIFF") throw new InvalidDataException("WAV");
            for (int p = 12; p + 8 <= o.Length;)
            {
                string nom = Encoding.ASCII.GetString(o, p, 4); long n = BitConverter.ToUInt32(o, p + 4); p += 8;
                if (nom == "fmt ") { voies = BitConverter.ToInt16(o, p + 2); fe = BitConverter.ToInt32(o, p + 4); bits = BitConverter.ToInt16(o, p + 14); }
                else if (nom == "data")
                {
                    if (bits != 16 || voies < 1 || voies > 2) break;
                    int images = (int)Math.Min(n, o.Length - p) / (2 * voies);
                    var s = new float[images * 2];
                    for (int i = 0; i < images; i++)
                        for (int c = 0; c < 2; c++) s[2 * i + c] = BitConverter.ToInt16(o, p + 2 * (i * voies + Math.Min(c, voies - 1))) / 32768f;
                    return s;
                }
                p = (int)Math.Min(o.Length, p + n + (n & 1));
            }
            throw new InvalidDataException("WAV");
        }

        public void Dispose() { Arreter(); lock (verrou) { jete = true; if (repos != null) repos.Dispose(); repos = null; TuerPiper(); } }
    }
}
