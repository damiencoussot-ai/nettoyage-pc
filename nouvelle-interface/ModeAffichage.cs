// Velox - façon dont les images de Velox arrivent à l'écran (Avalonia sous Windows). « --composition MODE » en force une, pour
// comparer leur coût sur un même PC (tâche « Planète » de GitHub).
using System;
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

        public static AppBuilder AvecAffichage(this AppBuilder b, string mode)
        {
            switch (mode)
            {
                case "classique": return b.With(new Win32PlatformOptions { CompositionMode = new[] { Win32CompositionMode.RedirectionSurface } });
                case "directe": return b.With(new Win32PlatformOptions { CompositionMode = new[] { Win32CompositionMode.DirectComposition, Win32CompositionMode.RedirectionSurface } });
                case "logiciel": return b.With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.Software }, CompositionMode = new[] { Win32CompositionMode.RedirectionSurface } });
            }
            return b;
        }
    }
}
