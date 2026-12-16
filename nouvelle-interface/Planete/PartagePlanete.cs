// Velox - « Partager ma planète » : une belle image (1600×900) de la planète de l'utilisateur, avec son palier et sa
// note, enregistrée dans Images\Velox, prête à glisser dans Discord, Insta ou TikTok. Aucune donnée ne part : c'est
// l'utilisateur qui choisit où l'envoyer. Les noms des programmes ne sont pas écrits sur l'image.
using System;
using System.Diagnostics;
using System.IO;
using SkiaSharp;

namespace NettoyagePC.Nouveau.Planete
{
    internal static class PartagePlanete
    {
        public static string Dossier { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Velox"); } }

        /// <summary>Dessine la planète hors écran et l'enregistre en PNG. Renvoie le chemin du fichier.</summary>
        public static string Creer(EtatPlanete etat, string dossier = null)
        {
            dossier = dossier ?? Dossier;
            Directory.CreateDirectory(dossier);
            const int w = 1600, h = 900;
            var s = new ScenePlanete { Demo = true, Etat = etat, PanneauVisible = false, Partage = true };
            s.Dimensionner(w, h);
            using (var surface = SKSurface.Create(new SKImageInfo(w, h)))
            {
                var c = surface.Canvas;
                for (int i = 0; i < 90; i++) { s.Avancer(1 / 30f); if (i % 30 == 0) s.Dessiner(c); }
                s.Dessiner(c);
                Bandeau(c, etat, w, h);
                string f = Path.Combine(dossier, "ma-planete-velox-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
                using (var img = surface.Snapshot()) using (var data = img.Encode(SKEncodedImageFormat.Png, 90)) using (var fs = File.Create(f)) data.SaveTo(fs);
                return f;
            }
        }

        private static void Bandeau(SKCanvas c, EtatPlanete e, int w, int h)
        {
            using (var fond = new SKPaint { IsAntialias = true })
            using (var t = new SKPaint { IsAntialias = true, Color = new SKColor(234, 242, 255) })
            {
                using (var sh = SKShader.CreateLinearGradient(new SKPoint(0, h - 170), new SKPoint(0, h), new[] { new SKColor(5, 8, 23, 0), new SKColor(5, 8, 23, 235) }, null, SKShaderTileMode.Clamp))
                { fond.Shader = sh; c.DrawRect(0, h - 170, w, 170, fond); }
                var gras = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;
                var normal = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;
                t.Typeface = gras; t.TextSize = 44;
                c.DrawText(Langue.T("Ma planète Velox"), 56, h - 86, t);
                t.Typeface = normal; t.TextSize = 24; t.Color = new SKColor(255, 214, 120);
                string ligne = string.Format(Langue.T("Palier {0} : {1}"), e.Palier, Langue.T(e.NomPalier)) + "   ·   " + string.Format(Langue.T("Note de mon PC : {0}/100"), e.Sante)
                    + (e.Serie >= 2 ? "   ·   " + string.Format(Langue.T("{0} jours en forme"), e.Serie) : "");
                c.DrawText(ligne, 58, h - 46, t);
                t.Color = new SKColor(157, 176, 207); t.TextSize = 20; t.TextAlign = SKTextAlign.Right;
                c.DrawText("damiencoussot-ai.github.io/nettoyage-pc", w - 56, h - 46, t);
            }
        }

        /// <summary>5.32 : code à coller sur Discord (/planete) : « VLP1-palier-énergie-série-vitalité-contrôle ».
        /// Rien de personnel : seulement les chiffres de la planète. Même contrôle que le bot (FNV-1a de « velox|planete|… »).</summary>
        public static string Code(EtatPlanete e)
        {
            var paliers = Croissance.Paliers;
            int palier = Math.Max(1, Math.Min(paliers.Length, e.Palier));
            long bas = (long)Math.Ceiling(paliers[palier - 1].Seuil);
            long haut = palier < paliers.Length ? (long)Math.Ceiling(paliers[palier].Seuil) - 1 : 999999;
            long energie = Math.Max(bas, Math.Min(haut, (long)Math.Floor(e.Energie)));
            int serie = Math.Max(0, Math.Min(9999, e.Serie));
            int vitalite = (int)Math.Max(0, Math.Min(100, Math.Round(e.Vitalite)));
            string corps = string.Join("-", palier, energie, serie, vitalite);
            return "VLP1-" + corps + "-" + Succes.Controle("planete|" + corps);
        }

        /// <summary>Ouvre l'Explorateur sur l'image (sélectionnée).</summary>
        public static void Montrer(string fichier)
        {
            if (!Natif.EstWindows) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + fichier + "\"") { UseShellExecute = false })?.Dispose(); } catch { }
        }
    }
}
