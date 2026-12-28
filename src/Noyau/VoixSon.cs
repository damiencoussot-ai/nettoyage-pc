// Velox 6.0 - « Velox te parle » : ce que l'affichage doit savoir du son (la voix de la personne, puis celle de Velox) pour que
// le V vibre avec elles et que les mots s'allument quand ils sont dits. Aucun son n'est gardé, seulement des niveaux.
// Sans interface ni Windows : essayé dans tests/Velox.Tests/VoixEssais.cs.
using System;
using System.Collections.Generic;

namespace NettoyagePC
{
    /// <summary>Seize niveaux, des graves aux aigus : des filtres simples, moins de 10 ms de calcul pour une phrase entière.</summary>
    internal sealed class SpectreVoix
    {
        public const int Bandes = 16, ParSeconde = 30;
        private readonly double[] coef = new double[Bandes + 1], etat = new double[Bandes + 1];

        public SpectreVoix(int fe)
        {
            for (int k = 0; k <= Bandes; k++) coef[k] = 1 - Math.Exp(-2 * Math.PI * 120 * Math.Pow(45, k / (double)Bandes) / fe);   // de 120 Hz à 5,4 kHz
        }

        /// <summary>Niveaux de ce morceau (« pas » : écart entre deux échantillons d'une même voie). Dernière case : niveau d'ensemble.</summary>
        public float[] Mesurer(float[] s, int debut, int n, int pas)
        {
            var somme = new double[Bandes + 1];
            for (int i = 0; i < n; i++)
            {
                double x = s[debut + i * pas], bas = 0;
                somme[Bandes] += x * x;
                for (int k = 0; k <= Bandes; k++)
                {
                    etat[k] += (x - etat[k]) * coef[k];
                    if (k > 0) { double b = etat[k] - bas; somme[k - 1] += b * b; }
                    bas = etat[k];
                }
            }
            var r = new float[Bandes + 1];
            for (int k = 0; k <= Bandes; k++) r[k] = n == 0 ? 0 : (float)Math.Sqrt(somme[k] / n);
            return r;
        }

        /// <summary>Une phrase entière (deux voies), 30 mesures par seconde, ramenées entre 0 et 1.</summary>
        public static float[][] Phrase(float[] stereo, int fe)
        {
            var f = new SpectreVoix(fe);
            int images = stereo.Length / 2, bloc = Math.Max(1, fe / ParSeconde);
            var r = new List<float[]>();
            for (int i = 0; i < images; i += bloc) r.Add(f.Mesurer(stereo, 2 * i, Math.Min(bloc, images - i), 2));
            float maxB = 1e-6f, maxN = 1e-6f;
            foreach (var m in r) { maxN = Math.Max(maxN, m[Bandes]); for (int k = 0; k < Bandes; k++) maxB = Math.Max(maxB, m[k]); }
            foreach (var m in r) { m[Bandes] /= maxN; for (int k = 0; k < Bandes; k++) m[k] = (float)Math.Pow(m[k] / maxB, 0.45); }
            return r.ToArray();
        }
    }

    /// <summary>Le son en cours, écrit par le fil du micro ou de la parole, lu à chaque image par l'affichage.</summary>
    internal sealed class SonVoix
    {
        private readonly object verrou = new object();
        private readonly SpectreVoix micro = new SpectreVoix(VoixReconnaissance.Frequence);
        private float[] niveaux = new float[SpectreVoix.Bandes + 1];
        private float[][] phrase;
        private long debut;
        private int de, a = -1;

        public void Vider() { lock (verrou) { phrase = null; a = -1; niveaux = new float[SpectreVoix.Bandes + 1]; } }

        /// <summary>Un morceau du micro (50 ms).</summary>
        public void Micro(float[] m)
        {
            var n = micro.Mesurer(m, 0, m.Length, 1);
            for (int k = 0; k < n.Length; k++) n[k] = (float)Math.Min(1, Math.Pow(n[k] * (k == SpectreVoix.Bandes ? 9 : 26), k == SpectreVoix.Bandes ? 0.7 : 0.5));
            lock (verrou) { phrase = null; a = -1; niveaux = n; }
        }

        /// <summary>Velox commence à dire les lettres « premiere » à « derniere » de sa réponse.</summary>
        public void Parole(float[][] mesures, int premiere, int derniere, long maintenant) { lock (verrou) { phrase = mesures; debut = maintenant; de = premiere; a = derniere; } }

        /// <summary>Niveaux à cet instant, et nombre de lettres de la réponse déjà dites (-1 : Velox ne parle pas).</summary>
        public double Lire(float[] sortie, long maintenant, out double lettres)
        {
            lock (verrou)
            {
                lettres = -1;
                if (phrase == null) { Array.Copy(niveaux, sortie, SpectreVoix.Bandes); return niveaux[SpectreVoix.Bandes]; }
                double p = Math.Max(0, (maintenant - debut) / 1000.0 * SpectreVoix.ParSeconde);
                int i = (int)p; double f = p - i;
                lettres = de + (a - de) * Math.Min(1, phrase.Length == 0 ? 1 : p / phrase.Length);
                double n = 0;
                for (int k = 0; k <= SpectreVoix.Bandes; k++)
                {
                    double x = i < phrase.Length ? phrase[i][k] : 0, y = i + 1 < phrase.Length ? phrase[i + 1][k] : 0;
                    n = x + (y - x) * f;
                    if (k < SpectreVoix.Bandes) sortie[k] = (float)n;
                }
                return n;
            }
        }
    }

    /// <summary>Touche maintenue : repère le moment où la personne a sans doute fini, pour comprendre sa phrase avant même qu'elle
    /// lâche la touche. Si elle reprend, le travail est refait : jamais une phrase coupée.</summary>
    internal sealed class EcouteAnticipee
    {
        private const int Silence = 6, ParleMin = 5, EssaisMax = 3;   // morceaux de 50 ms
        private double max;
        private int parle, silence, essais;
        private bool nouveau;

        /// <summary>Niveau d'un morceau de 50 ms. Vrai : c'est le moment de comprendre ce qui a été dit jusqu'ici.</summary>
        public bool Ajouter(double niveau)
        {
            max = Math.Max(max, niveau);
            if (niveau > Math.Max(0.004, max * 0.12)) { parle++; silence = 0; nouveau = true; return false; }
            silence++;
            if (!nouveau || parle < ParleMin || silence != Silence || essais >= EssaisMax) return false;
            essais++; nouveau = false;
            return true;
        }

        /// <summary>Rien n'a été dit depuis le dernier « c'est le moment » : le texte déjà compris est le bon.</summary>
        public bool AJour { get { return essais > 0 && !nouveau; } }
        /// <summary>La personne se tait depuis 150 ms : pas de fin de mot à attendre.</summary>
        public bool Calme { get { return silence >= 3; } }
    }
}
