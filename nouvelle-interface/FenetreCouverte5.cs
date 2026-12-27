// Velox 5 - Velox laissé ouvert sous un jeu en plein écran : personne ne le voit, la page se met au repos comme si la
// fenêtre était réduite (avant, le Studio son gardait l'écoute du spectre et son dessin pendant toute la partie).
// Windows prévient à chaque changement de fenêtre au premier plan : le retour est immédiat.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class FenetreCouverte5
    {
        [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left, Top, Right, Bottom; }
        private delegate void Rappel(IntPtr crochet, uint evenement, IntPtr fenetre, int objet, int enfant, uint fil, uint heure);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, Rappel rappel, uint processus, uint fil, uint options);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr crochet);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Taille; public RECT Ecran, Travail; public uint Options; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);

        private delegate bool ParEcran(IntPtr ecran, IntPtr dc, IntPtr zone, IntPtr donnees);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr zone, ParEcran rappel, IntPtr donnees);

        private const uint PremierPlan = 3;   // EVENT_SYSTEM_FOREGROUND
        private const int StyleEtendu = -20, Transparente = 0x20, EnCouches = 0x80000;
        /// <summary>Un jeu qui se lance change plusieurs fois de taille, une capture d'écran ne fait que passer : on attend.</summary>
        internal const int DelaiMs = 3000;

        private static Rappel rappel;   // gardé : Windows l'appelle tant que le crochet existe
        private static IntPtr crochet;
        private static DispatcherTimer delai;
        private static int essais;

        public static void Surveiller(FenetrePrincipale f)
        {
            if (!OperatingSystem.IsWindows() || crochet != IntPtr.Zero) return;
            delai = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DelaiMs) };
            delai.Tick += (s, e) =>
            {
                bool oui = Reposable(f.PageActive) && Couverte(f);
                f.Couvrir(oui);
                // recouverte : on vérifie de temps en temps que le jeu n'est pas passé en fenêtre (sans changement de premier plan) ;
                // jeu pas encore en plein écran (chargement) : on regarde encore quelques fois, puis on arrête
                if (f.IsActive || (!oui && ++essais >= 20)) delai.Stop();
            };
            rappel = (c, ev, h, o, en, fil, t) =>
            {
                try
                {
                    // changement de fenêtre : Velox redevient visible tout de suite ; le repos, lui, attend le délai
                    if (!Couverte(f)) f.Couvrir(false);
                    essais = 0; delai.Stop();
                    if (!f.IsActive && f.IsVisible && f.WindowState != WindowState.Minimized) delai.Start();
                }
                catch (Exception ex) { JournalDemarrage.Erreur("fenêtre couverte", ex); }
            };
            crochet = SetWinEventHook(PremierPlan, PremierPlan, IntPtr.Zero, rappel, 0, 0, 0);
            f.Activated += (s, e) => { delai.Stop(); f.Couvrir(false); };
            f.Closed += (s, e) => { delai.Stop(); if (crochet != IntPtr.Zero) { UnhookWinEvent(crochet); crochet = IntPtr.Zero; } };
        }

        /// <summary>Pages qui travaillent en continu. Les autres ne coûtent rien et peuvent avoir une recherche en cours (doublons…),
        /// qu'une vidéo en plein écran ne doit pas arrêter.</summary>
        internal static bool Reposable(string page) { return page == "Audio" || page == "Accueil" || page == "FondEcran"; }

        /// <summary>La fenêtre au premier plan occupe tout l'écran où se trouve Velox, et on ne voit pas à travers.</summary>
        private static bool Couverte(FenetrePrincipale f)
        {
            var p = f.TryGetPlatformHandle();
            IntPtr devant = GetForegroundWindow();
            if (p == null || devant == IntPtr.Zero || devant == p.Handle || !IsWindowVisible(devant)) return false;
            uint pid; GetWindowThreadProcessId(devant, out pid);
            if (pid == (uint)Environment.ProcessId) return false;   // l'overlay ou une bulle de Velox
            long style = GetWindowLongPtr(devant, StyleEtendu).ToInt64();
            if ((style & (Transparente | EnCouches)) != 0) return false;
            var classe = new StringBuilder(128); GetClassName(devant, classe, 128);
            if (Bureau(classe.ToString())) return false;
            RECT jeu, velox;
            if (!GetWindowRect(devant, out jeu) || !GetWindowRect(p.Handle, out velox)) return false;
            var ecrans = new List<RECT>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, dc, z, d) =>
            {
                var i = new MONITORINFO { Taille = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(m, ref i)) ecrans.Add(i.Ecran);
                return true;
            }, IntPtr.Zero);
            return Recouverte(jeu, velox, ecrans);
        }

        /// <summary>Une fenêtre agrandie déborde de quelques pixels de son écran : ce liseré ne compte pas comme visible à côté.</summary>
        private const int Lisere = 24;

        /// <summary>Le jeu remplit chaque écran où l'on verrait Velox. Ce qui dépasse hors des écrans (fenêtre agrandie, ou plus
        /// grande que l'écran) ne se voit pas : sans cela, Velox agrandi ne se mettait jamais au repos.</summary>
        internal static bool Recouverte(RECT jeu, RECT velox, IEnumerable<RECT> ecrans)
        {
            bool vu = false;
            foreach (var e in ecrans)
            {
                int large = Math.Min(e.Right, velox.Right) - Math.Max(e.Left, velox.Left), haut = Math.Min(e.Bottom, velox.Bottom) - Math.Max(e.Top, velox.Top);
                if (large <= Lisere || haut <= Lisere) continue;
                if (!Contient(jeu, e)) return false;
                vu = true;
            }
            return vu;
        }

        /// <summary>Le bureau, la barre des tâches et les écrans de Windows (Alt+Tab, vue des tâches, capture) ne sont pas un jeu.</summary>
        internal static bool Bureau(string classe)
        {
            return classe == "Progman" || classe == "WorkerW" || classe == "Shell_TrayWnd" || classe == "Shell_SecondaryTrayWnd"
                || classe == "XamlExplorerHostIslandWindow" || classe == "MultitaskingViewFrame" || classe == "ForegroundStaging"
                || classe == "Windows.UI.Core.CoreWindow" || classe.StartsWith("SnipOverlay", StringComparison.Ordinal);
        }

        internal static bool Contient(RECT a, RECT b) { return a.Left <= b.Left && a.Top <= b.Top && a.Right >= b.Right && a.Bottom >= b.Bottom; }
    }
}
