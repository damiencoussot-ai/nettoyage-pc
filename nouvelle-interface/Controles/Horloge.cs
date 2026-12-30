// Velox 5 - horloge des animations : une seule minuterie pour toute la fenêtre.
// Elle s'arrête quand la fenêtre est réduite ou en arrière-plan (rien ne tourne pour rien),
// et quand plus aucune animation n'en a besoin.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    public static class Horloge
    {
        private static readonly List<Func<long, bool>> animations = new List<Func<long, bool>>();
        private static readonly List<Action<long>> ambiances = new List<Action<long>>();
        private static readonly Stopwatch montre = Stopwatch.StartNew();
        private static DispatcherTimer minuteur;
        private static bool enPause;
        /// <summary>Fenêtre principale : les images suivent alors l'écran (60, 144 Hz...) au lieu d'une minuterie fixe.</summary>
        public static Avalonia.Controls.TopLevel Fenetre;
        private static int generation;
        private static bool demande;
        private static long derniereAmbiance = -1000;
        /// <summary>Cadence des ambiances : descend toute seule sur un PC où elles coûtent trop.</summary>
        internal static readonly RythmeAmbiance Rythme = new RythmeAmbiance(Environment.ProcessorCount);
        private static DispatcherTimer lente;

        public static long Maintenant { get { return montre.ElapsedMilliseconds; } }

        /// <summary>Animation ponctuelle : appelée à chaque image tant qu'elle renvoie true.</summary>
        public static void Lancer(Func<long, bool> pas)
        {
            if (!Habillage.Animations) { pas(long.MaxValue / 4); return; }
            animations.Add(pas);
            Demarrer();
        }

        /// <summary>Animation d'ambiance (anneau qui tourne, halo) : tourne tant que la fenêtre est au premier plan.</summary>
        public static void Ambiance(Action<long> pas)
        {
            ambiances.Add(pas);
            if (Habillage.Animations) Demarrer();
        }

        public static void RetirerAmbiance(Action<long> pas) { ambiances.Remove(pas); }

        /// <summary>Fenêtre réduite ou en arrière-plan : les ambiances s'arrêtent (les animations en cours se terminent).</summary>
        public static void Pause(bool pause)
        {
            enPause = pause; Rythme.Oublier();
            // une image demandée pendant que la fenêtre était réduite peut ne jamais arriver : on en redemande une
            if (!pause) { demande = false; generation++; Demarrer(); }
        }

        private static bool Utile { get { return animations.Count > 0 || (!enPause && ambiances.Count > 0 && Habillage.Animations); } }

        private static void Demarrer()
        {
            if (Fenetre != null)
            {
                if (demande || !Utile) return;
                // plus que des ambiances, et ralenties : une minuterie, sans réveiller Velox à chaque image de l'écran
                if (Rythme.Niveau > 0 && animations.Count == 0) { Attendre(); return; }
                demande = true;
                int g = generation;
                try { Fenetre.RequestAnimationFrame(t => Image(g)); return; }
                catch { demande = false; Fenetre = null; }   // repli : minuterie
            }
            if (minuteur == null)
            {
                minuteur = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
                minuteur.Tick += (s, e) => Tic();
            }
            if (!minuteur.IsEnabled) minuteur.Start();
        }

        private static void Attendre()
        {
            if (lente == null)
            {
                lente = new DispatcherTimer(DispatcherPriority.Render);
                lente.Tick += (s, e) =>
                {
                    if (Fenetre == null || demande || !Utile || animations.Count > 0) { lente.Stop(); if (Utile) Demarrer(); return; }
                    Tic();
                };
            }
            var ecart = TimeSpan.FromMilliseconds(Rythme.Ecart);
            if (lente.Interval != ecart) lente.Interval = ecart;
            if (!lente.IsEnabled) lente.Start();
        }

        /// <summary>Une image de l'écran : avance les animations, puis en redemande une si besoin.</summary>
        private static void Image(int g)
        {
            if (g != generation) return;
            demande = false;
            Tic();
            if (Utile) Demarrer();
        }

        private static void Tic()
        {
            long t = Maintenant;
            for (int i = animations.Count - 1; i >= 0; i--)
            {
                bool continuer;
                try { continuer = animations[i](t); } catch { continuer = false; }
                if (!continuer) animations.RemoveAt(i);
            }
            // ambiances : 60 images par seconde au plus, même sur un écran 144 ou 240 Hz (l'œil n'y gagne rien, le PC si), et moins
            // sur un PC qui les dessine sans carte graphique
            if (!enPause && ambiances.Count > 0 && Habillage.Animations && t - derniereAmbiance >= Rythme.Ecart - (Rythme.Niveau > 0 ? 6 : 0))
            {
                derniereAmbiance = t;
                if (Rythme.Image(t, () => Environment.CpuUsage.TotalTime.TotalMilliseconds, animations.Count == 0))
                {
                    JournalDemarrage.Noter("Interface : ambiances à " + new[] { 60, 30, 15 }[Rythme.Niveau] + " images par seconde au plus.");
                    if (lente != null) lente.Interval = TimeSpan.FromMilliseconds(Rythme.Ecart);
                }
                foreach (var a in ambiances.ToArray()) { try { a(t); } catch { } }
            }
            if (minuteur != null && !Utile) minuteur.Stop();
        }
    }
}
