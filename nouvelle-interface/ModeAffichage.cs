// Velox - façon dont les images de Velox arrivent à l'écran (Avalonia sous Windows). « --composition MODE » en force une (« carte » : le choix d'Avalonia), pour
// comparer leur coût sur un même PC (tâche « Planète » de GitHub).
// PC sans carte graphique utilisable (pilote absent, machine virtuelle) : Windows la remplace par un calcul au processeur, bien plus
// cher que le dessin direct (accueil au repos sous Windows 11 : 52 % d'un cœur au lieu de 21, et 112 au lieu de 16 sur un PC ARM).
// La fenêtre de Velox passe alors en dessin direct. Pas la planète : dessinée ainsi, elle n'apparaît pas derrière les icônes.
using System;
using System.Runtime.InteropServices;
using Avalonia;

namespace NettoyagePC.Nouveau
{
    internal static class ModeAffichage
    {
        /// <summary>Mode demandé sur la ligne de commande (« defaut » sinon).</summary>
        public static string Demande(string[] args)
        {
            int i = args == null ? -1 : Array.IndexOf(args, "--composition");
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : "defaut";
        }

        /// <summary>Pour la fenêtre de Velox : le mode demandé, sinon celui qui convient à ce PC.</summary>
        public static string PourFenetre(string[] args)
        {
            string mode = Demande(args);
            if (mode != "defaut" || !OperatingSystem.IsWindows() || !SansCarte()) return mode;
            JournalDemarrage.Noter("Affichage : aucune carte graphique utilisable, dessin par le processeur.");
            return "logiciel";
        }

        [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(in Guid iid, out IntPtr fabrique);

        /// <summary>Vrai si Windows ne propose que son affichage de secours. En cas de doute (erreur, liste vide) : faux.</summary>
        internal static unsafe bool SansCarte()
        {
            IntPtr fabrique = IntPtr.Zero;
            try
            {
                if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out fabrique) < 0 || fabrique == IntPtr.Zero) return false;
                int secours = 0;
                for (uint i = 0; i < 32; i++)
                {
                    IntPtr carte;
                    if (((delegate* unmanaged[Stdcall]<IntPtr, uint, out IntPtr, int>)(*(IntPtr**)fabrique)[12])(fabrique, i, out carte) < 0) break;   // IDXGIFactory1::EnumAdapters1
                    try
                    {
                        DescriptionCarte d;
                        if (((delegate* unmanaged[Stdcall]<IntPtr, DescriptionCarte*, int>)(*(IntPtr**)carte)[10])(carte, &d) < 0) return false;   // IDXGIAdapter1::GetDesc1
                        if (!DeSecours(d.Fabricant, d.Modele, d.Drapeaux)) return false;
                        secours++;
                    }
                    finally { Marshal.Release(carte); }
                }
                return secours > 0;
            }
            catch { return false; }
            finally { if (fabrique != IntPtr.Zero) Marshal.Release(fabrique); }
        }

        /// <summary>« Microsoft Basic Render Driver » (1414:008C), ou carte que Windows dit logicielle.</summary>
        internal static bool DeSecours(uint fabricant, uint modele, uint drapeaux) { return (drapeaux & 2) != 0 || (fabricant == 0x1414 && modele == 0x8C); }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct DescriptionCarte   // DXGI_ADAPTER_DESC1
        {
            public fixed char Nom[128];
            public uint Fabricant, Modele, SousSysteme, Revision;
            public nuint MemoireVideo, MemoireReservee, MemoirePartagee;
            public long Identifiant;
            public uint Drapeaux;
        }

        public static AppBuilder AvecAffichage(this AppBuilder b, string mode)
        {
            switch (mode)
            {
                case "classique": return b.With(new Win32PlatformOptions { CompositionMode = new[] { Win32CompositionMode.RedirectionSurface } });
                case "logiciel": return b.With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.Software }, CompositionMode = new[] { Win32CompositionMode.RedirectionSurface } });
            }
            return b;
        }
    }
}
