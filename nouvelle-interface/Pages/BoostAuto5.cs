// Velox 5 - BOOST automatique (Premium, 5.25) vu depuis la fenêtre : le gardien lance le mode jeu automatique dès qu'un
// jeu s'ouvre (vérifié toutes les 5 secondes) et remet tout comme avant à sa fermeture. Ici, seulement ce qui se voit dans
// Velox : le bouton BOOST suit l'état réel (« Stop boost » pendant la partie), « Stop boost » coupe le boost lancé tout seul
// (sans qu'il revienne avant la fermeture du jeu), et le rapport de session attend dans Velox après la partie.
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class BoostAuto5
    {
        private static DispatcherTimer veille;
        private static bool etatVu, enLecture;
        private static DateTime? debutVu;

        /// <summary>Le boost en cours a été lancé tout seul (pas par le bouton BOOST).</summary>
        public static bool EnCoursAuto
        {
            get { try { return ModeJeuAuto.Actif && !File.Exists(Chemins.Fichier("modejeu.json")); } catch { return false; } }
        }

        /// <summary>Mode jeu automatique réglé et possible (Premium et gardien allumé).</summary>
        public static bool Disponible(ReglagesGardien r) { return Licence.Premium && r != null && r.Actif && r.ModeJeuAuto; }

        public static void Demarrer(FenetrePrincipale f)
        {
            if (veille != null || f.Source.Immediat || !OperatingSystem.IsWindows()) return;
            etatVu = ModeJeuAuto.Actif;
            debutVu = etatVu ? DebutSession() : null;
            veille = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            veille.Tick += (s, e) => Veiller(f);
            veille.Start();
            f.Closed += (s, e) => { if (veille != null) veille.Stop(); };
        }

        private static void Veiller(FenetrePrincipale f)
        {
            if (enLecture) return;
            enLecture = true;
            Task.Run(() => { bool a = ModeJeuAuto.Actif; return Tuple.Create(a, a ? DebutSession() : null); }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                enLecture = false;
                if (t.IsFaulted || t.Result.Item1 == etatVu) return;
                bool avant = etatVu; var debut = debutVu;
                etatVu = t.Result.Item1; debutVu = t.Result.Item2;
                if (etatVu) SessionJeu5.Nouvelle();   // partie lancée : les mesures (overlay, rapport) repartent de zéro
                Rafraichir(f);
                if (avant && !etatVu && debut.HasValue) Rapport(f, debut.Value);
            }));
        }

        /// <summary>« Stop boost » sur un boost lancé tout seul : tout revient comme avant, sans relance pendant ce jeu.</summary>
        public static void Arreter(FenetrePrincipale f, Action apres)
        {
            Task.Run(() => ModeJeuAuto.CouperALaMain()).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                etatVu = false; debutVu = null;
                Rafraichir(f);
                if (!t.IsFaulted && t.Result != null) Rapport(f, t.Result.Debut);
                if (apres != null) apres();
            }));
        }

        private static DateTime? DebutSession()
        {
            var s = ModeJeuAuto.DebutSession();
            return s == DateTime.MinValue ? (DateTime?)null : s;
        }

        private static void Rapport(FenetrePrincipale f, DateTime debut)
        {
            // une vraie partie : durée, températures, FPS de la Boîte noire
            if (!Habillage.Gamer || (DateTime.Now - debut).TotalMinutes < 1) return;
            try { SessionJeu5.Rapport(f, debut); } catch (Exception ex) { JournalDemarrage.Erreur("rapport du boost automatique", ex); }
        }

        /// <summary>Le bouton BOOST de l'accueil suit l'état réel.</summary>
        private static void Rafraichir(FenetrePrincipale f)
        {
            if (f.PageActive == "Accueil") { try { f.Afficher("Accueil", false); } catch { } }
        }
    }
}
