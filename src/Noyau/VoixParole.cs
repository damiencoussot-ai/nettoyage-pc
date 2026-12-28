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

namespace NettoyagePC
{
    internal sealed class VoixParole : IDisposable
    {
        private const int CacheMax = 150;
        private readonly object verrou = new object();
        private readonly PaquetVoix voix;
        private readonly string langue;
        private Process piper;
        private Timer repos;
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

        /// <summary>Dit ce texte dans le casque et attend la fin (ou Arreter). « volume » : 0 à 100. "" si c'est fait.</summary>
        public string Dire(string texte, int volume, Action debut = null)
        {
            CancellationToken stop;
            lock (lecture) { if (lecture.IsCancellationRequested) lecture = new CancellationTokenSource(); stop = lecture.Token; }
            float[] son; int fe;
            string err = Fabriquer(texte, out son, out fe);
            if (err != "" || stop.IsCancellationRequested) return err;
            Regler(son, volume);
            return MoteurSon.JouerSur(MoteurSon.SortieCasque(), son, 2, fe, stop, _ => { if (debut != null) debut(); });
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
                    string f = Path.Combine(Cache, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((voix != null ? voix.Cle : "windows-" + langue) + "|" + dit)), 0, 12).ToLowerInvariant() + ".wav");
                    if (!File.Exists(f))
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

        private static void Alleger()
        {
            foreach (var x in new DirectoryInfo(Cache).GetFiles("*.wav").OrderByDescending(x => x.LastWriteTimeUtc).Skip(CacheMax)) try { x.Delete(); } catch { }
        }

        // ---------------------------------------------------------------- Piper

        internal static string Programme { get { return Path.Combine(VoixInstallation.Dossier(VoixInstallation.Piper), "piper", OperatingSystem.IsWindows() ? "piper.exe" : "piper"); } }

        /// <summary>Piper reste ouvert deux minutes entre deux phrases : charger la voix prend plus de temps que parler.</summary>
        private void ParPiper(string texte, string f)
        {
            if (piper == null || piper.HasExited)
            {
                TuerPiper();
                var i = new ProcessStartInfo(Programme) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = Path.GetDirectoryName(Programme), StandardInputEncoding = new UTF8Encoding(false) };
                i.ArgumentList.Add("--model"); i.ArgumentList.Add(Path.Combine(VoixInstallation.Dossier(voix), "voix.onnx"));
                i.ArgumentList.Add("--json-input"); i.ArgumentList.Add("--quiet");
                // la voix grave est le deuxième locuteur du modèle « upmc » ; le modèle « siwis » n'en a qu'un et refuse l'option
                if (voix == VoixInstallation.Grave) { i.ArgumentList.Add("--speaker"); i.ArgumentList.Add("1"); }
                piper = Process.Start(i);
                try { piper.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            }
            using (new Timer(_ => { try { piper.Kill(); } catch { } }, null, 15000, Timeout.Infinite))
            {
                piper.StandardInput.WriteLine(Json.Ecrire(new Dictionary<string, object> { { "text", texte }, { "output_file", f } }).Replace("\r", "").Replace("\n", " "));
                piper.StandardInput.Flush();
                // il écrit le nom du fichier quand il est fini
                if (piper.StandardOutput.ReadLine() == null) throw new InvalidOperationException("Piper s'est arrêté");
            }
            if (!File.Exists(f) || new FileInfo(f).Length <= 44) throw new InvalidOperationException("Piper n'a rien écrit");
            if (repos != null) repos.Dispose();
            repos = new Timer(_ => { lock (verrou) TuerPiper(); }, null, TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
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

        public void Dispose() { Arreter(); lock (verrou) { if (repos != null) repos.Dispose(); repos = null; TuerPiper(); } }
    }
}
