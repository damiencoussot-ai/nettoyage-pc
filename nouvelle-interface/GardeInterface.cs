// Velox - une erreur imprévue dans un bouton, un minuteur ou une page ne ferme plus Velox.
// Avant : la moindre erreur dans l'interface (une police illisible, un fichier retenu…) arrêtait tout le programme, avec
// l'overlay, les raccourcis et la voix en pleine partie. Maintenant elle est notée dans le journal et Velox continue.
// Garde-fous : seulement une fois la fenêtre ouverte (au démarrage, un arrêt net vaut mieux qu'un Velox invisible), et pas
// sans fin : des erreurs en rafale (dessin d'une image impossible à chaque fois) arrêtent Velox comme avant.
using System;
using System.Collections.Generic;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class GardeInterface
    {
        internal const int Maximum = 25, FenetreMs = 10000;
        private static readonly Queue<long> recentes = new Queue<long>();
        private static bool posee;

        /// <summary>À appeler une fois la fenêtre ouverte (jamais pour l'auto-contrôle ni les captures, qui doivent voir les erreurs).</summary>
        public static void Poser(Action<string> dire)
        {
            if (posee) return;
            posee = true;
            Dispatcher.UIThread.UnhandledException += (s, e) =>
            {
                if (e.Handled) return;
                bool garder = Tolerer(Environment.TickCount64);
                JournalDemarrage.Erreur(garder ? "interface (Velox continue)" : "interface (trop d'erreurs d'affilée, Velox s'arrête)", e.Exception);
                if (!garder) return;
                e.Handled = true;
                try { dire(Langue.T("Une erreur s'est produite :") + " " + e.Exception.Message); } catch { }
            };
        }

        /// <summary>Vrai tant qu'il n'y a pas eu trop d'erreurs d'affilée.</summary>
        internal static bool Tolerer(long maintenant)
        {
            while (recentes.Count > 0 && maintenant - recentes.Peek() > FenetreMs) recentes.Dequeue();
            recentes.Enqueue(maintenant);
            return recentes.Count <= Maximum;
        }

        internal static void Oublier() { recentes.Clear(); }
    }
}
