// Velox 6.0 - « Velox te parle » : le micro. Il n'est ouvert que pendant que la touche est enfoncée (réglage de base) ou, si la
// personne a choisi « dire Velox », tant que Velox écoute. Micro par défaut de Windows, 16 kHz, une voie (Windows
// convertit). Le son reste en mémoire le temps d'être compris : jamais enregistré, jamais envoyé.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace NettoyagePC
{
    internal sealed class VoixMicro : IDisposable
    {
        private const int Tampons = 8, Images = VoixReconnaissance.Frequence / 20;   // 8 tampons de 50 ms
        private const uint WAVE_MAPPER = 0xFFFFFFFF, CALLBACK_EVENT = 0x50000, WHDR_DONE = 1;

        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct FORMAT { public ushort Etiquette, Voies; public uint Frequence, OctetsSeconde; public ushort Bloc, Bits, Taille; }
        [StructLayout(LayoutKind.Sequential)] private struct ENTETE { public IntPtr Donnees; public uint Longueur, Recus; public IntPtr Libre; public uint Drapeaux, Boucles; public IntPtr Suivant, Reserve; }
        [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr h, uint appareil, ref FORMAT f, IntPtr rappel, IntPtr instance, uint drapeaux);
        [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr h, IntPtr e, int taille);
        [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr h, IntPtr e, int taille);
        [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr h, IntPtr e, int taille);
        [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr h);

        private readonly Action<float[]> recu;
        private readonly AutoResetEvent signal = new AutoResetEvent(false);
        private IntPtr micro;
        private IntPtr memoire;
        private Thread fil;
        private volatile bool fini;
        private static readonly int TailleEntete = Marshal.SizeOf<ENTETE>();

        /// <summary>« recu » reçoit le son par morceaux de 50 ms, sur un fil à part.</summary>
        public VoixMicro(Action<float[]> recu) { this.recu = recu; }

        /// <summary>Ouvre le micro : "" si c'est fait, sinon la raison.</summary>
        public string Ouvrir()
        {
            if (!Natif.EstWindows) return "Windows uniquement.";
            var f = new FORMAT { Etiquette = 1, Voies = 1, Frequence = VoixReconnaissance.Frequence, OctetsSeconde = VoixReconnaissance.Frequence * 2, Bloc = 2, Bits = 16 };
            int code = waveInOpen(out micro, WAVE_MAPPER, ref f, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (code != 0) { micro = IntPtr.Zero; return code == 2 || code == 6 ? "Aucun micro n'est branché." : code == 4 ? "Le micro est pris par un autre programme." : "Windows refuse l'accès au micro : autorise-le dans Paramètres, Confidentialité, Microphone."; }
            int pas = TailleEntete + Images * 2;
            memoire = Marshal.AllocHGlobal(pas * Tampons);
            for (int i = 0; i < Tampons; i++)
            {
                IntPtr e = memoire + i * pas;
                Marshal.StructureToPtr(new ENTETE { Donnees = e + TailleEntete, Longueur = Images * 2 }, e, false);
                if (waveInPrepareHeader(micro, e, TailleEntete) != 0 || waveInAddBuffer(micro, e, TailleEntete) != 0) { Dispose(); return "Le micro n'a pas pu démarrer."; }
            }
            if (waveInStart(micro) != 0) { Dispose(); return "Le micro n'a pas pu démarrer."; }
            fil = new Thread(Boucle) { IsBackground = true, Name = "Velox micro" };
            fil.Start();
            return "";
        }

        private void Boucle()
        {
            int pas = TailleEntete + Images * 2, i = 0;
            var brut = new short[Images];
            while (!fini)
            {
                signal.WaitOne(100);
                while (!fini)
                {
                    IntPtr e = memoire + i * pas;
                    var h = Marshal.PtrToStructure<ENTETE>(e);
                    if ((h.Drapeaux & WHDR_DONE) == 0) break;
                    int n = Math.Min(Images, (int)h.Recus / 2);
                    Marshal.Copy(h.Donnees, brut, 0, n);
                    var son = new float[n];
                    for (int k = 0; k < n; k++) son[k] = brut[k] / 32768f;
                    waveInAddBuffer(micro, e, TailleEntete);
                    i = (i + 1) % Tampons;
                    try { if (n > 0) recu(son); } catch (Exception ex) { JournalDemarrage.Erreur("voix (micro)", ex); }
                }
            }
        }

        /// <summary>Ferme le micro. Ne pas appeler depuis « recu ».</summary>
        public void Dispose()
        {
            fini = true; signal.Set();
            if (fil != null) { fil.Join(); fil = null; }   // plus personne ne lit les tampons : ils peuvent être rendus
            if (micro != IntPtr.Zero)
            {
                waveInReset(micro);
                if (memoire != IntPtr.Zero) for (int i = 0; i < Tampons; i++) waveInUnprepareHeader(micro, memoire + i * (TailleEntete + Images * 2), TailleEntete);
                waveInClose(micro); micro = IntPtr.Zero;
            }
            if (memoire != IntPtr.Zero) { Marshal.FreeHGlobal(memoire); memoire = IntPtr.Zero; }
        }
    }

    /// <summary>Découpe le son du micro en phrases (« dire Velox ») : le niveau doit dépasser nettement le bruit de la pièce, et
    /// une phrase finit après un silence. Sans Windows : essayé dans tests/Velox.Tests/VoixEssais.cs.</summary>
    internal sealed class DecoupeurVoix
    {
        private const double SeuilMin = 0.006;            // environ -44 dB : en dessous, jamais de la voix
        private const int MorceauxAvant = 8;              // 400 ms gardés avant le début (le « Ve » de Velox est faible)
        private const int MorceauxSilence = 14;           // 700 ms de silence : la phrase est finie
        private const int MorceauxMin = 5, MorceauxMax = 160;   // de 250 ms à 8 s
        private readonly Queue<float[]> avant = new Queue<float[]>();
        private readonly List<float[]> phrase = new List<float[]>();
        private double bruit = 0.003;
        private int silence, parle, suite;

        /// <summary>Numéro de la phrase en cours, et ce qui y a été dit jusqu'ici (nombre de morceaux de voix).</summary>
        public int Numero { get; private set; }
        public int Parle { get { return parle; } }
        /// <summary>La personne vient de se taire 300 ms : la phrase est peut-être finie, elle peut déjà être comprise.</summary>
        public bool EnPause { get { return phrase.Count > 0 && silence == 6 && parle >= MorceauxMin; } }
        public float[] JusquIci() { return Coller(phrase); }

        public bool EnPhrase { get { return phrase.Count > 0; } }

        /// <summary>Ajoute un morceau de 50 ms. Renvoie la phrase entière quand elle vient de finir, sinon null.</summary>
        public float[] Ajouter(float[] m)
        {
            double n = Niveau(m);
            bool voix = n > Math.Max(SeuilMin, bruit * 3);
            if (phrase.Count == 0)
            {
                // le bruit de fond est suivi seulement hors des phrases : vite vers le bas, lentement vers le haut
                bruit += (n - bruit) * (n < bruit ? 0.3 : 0.02);
                avant.Enqueue(m);
                while (avant.Count > MorceauxAvant) avant.Dequeue();
                suite = voix ? suite + 1 : 0;
                if (suite < 2) return null;   // un seul morceau fort : un clic de souris, une touche
                phrase.AddRange(avant); avant.Clear(); parle = suite; silence = 0; suite = 0; Numero++;
                return null;
            }
            phrase.Add(m);
            if (voix) { parle++; silence = 0; } else silence++;
            if (silence < MorceauxSilence && phrase.Count < MorceauxMax) return null;
            var r = parle >= MorceauxMin ? Coller(phrase) : null;
            if (phrase.Count >= MorceauxMax) bruit = Math.Max(bruit, n);   // 8 s sans silence : c'est du bruit, il devient le fond
            phrase.Clear();
            return r;
        }

        public void Vider() { phrase.Clear(); avant.Clear(); suite = 0; }

        internal static double Niveau(float[] m)
        {
            double s = 0;
            for (int i = 0; i < m.Length; i++) s += m[i] * (double)m[i];
            return m.Length == 0 ? 0 : Math.Sqrt(s / m.Length);
        }

        internal static float[] Coller(List<float[]> l)
        {
            int n = 0; foreach (var x in l) n += x.Length;
            var r = new float[n]; int p = 0;
            foreach (var x in l) { Array.Copy(x, 0, r, p, x.Length); p += x.Length; }
            return r;
        }
    }
}
