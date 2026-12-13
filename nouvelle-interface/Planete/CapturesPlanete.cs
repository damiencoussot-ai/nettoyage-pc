// Velox 5 - Planète vivante : captures PNG sans écran (fabrication Linux et Windows, aperçus du site).
// La scène est dessinée dans une image en mémoire, avec des états d'exemple : rien n'est mesuré ni modifié.
using System;
using System.IO;
using System.Text;
using SkiaSharp;

namespace NettoyagePC.Nouveau.Planete
{
    internal static class CapturesPlanete
    {
        public static int Faire(string dossier, StringBuilder rapport)
        {
            int erreurs = 0;
            Directory.CreateDirectory(dossier);
            void Une(string nom, int w, int h, Action<EtatPlanete> regler, Action<ScenePlanete> avant = null, bool panneau = true, DateTime? heure = null, Action<ScenePlanete> debut = null)
            {
                try
                {
                    var e = EtatPlanete.Exemple(); regler?.Invoke(e);
                    var s = new ScenePlanete { Demo = true, Etat = e, PanneauVisible = panneau, HeureFigee = true, Maintenant = heure ?? new DateTime(2026, 12, 13, 16, 0, 0) };
                    s.Dimensionner(w, h);
                    debut?.Invoke(s);
                    var chrono = System.Diagnostics.Stopwatch.StartNew();
                    using (var surface = SKSurface.Create(new SKImageInfo(w, h)))
                    {
                        // 4 secondes de vie (les créatures apparaissent, les nuages se forment), puis l'image
                        for (int i = 0; i < 120; i++) { s.Avancer(1 / 30f); if (i % 30 == 0) s.Dessiner(surface.Canvas); }
                        avant?.Invoke(s);
                        s.Avancer(1 / 30f); s.Dessiner(surface.Canvas);
                        var t = chrono.Elapsed.TotalMilliseconds;
                        var c2 = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < 30; i++) s.Image(surface.Canvas, 1 / 30f);
                        double ms = c2.Elapsed.TotalMilliseconds / 30;
                        using (var img = surface.Snapshot()) using (var data = img.Encode(SKEncodedImageFormat.Png, 90)) using (var f = File.Create(Path.Combine(dossier, nom + ".png"))) data.SaveTo(f);
                        rapport?.AppendLine("Planète " + nom + " : " + w + "×" + h + ", " + ms.ToString("0.0") + " ms par image (processeur seul, sans carte graphique)");
                    }
                }
                catch (Exception ex) { erreurs++; rapport?.AppendLine("ERREUR : planète " + nom + " : " + ex); }
            }
            Une("planete-1-normale", 1920, 1080, null);
            Une("planete-2-tempete", 1920, 1080, e => { e.Disque = 95; e.Ram = 93; e.Cpu = 88; e.TempGo = 6; e.JoursAllume = 12; e.TemoinAttend = true; e.TemoinRaison = "question"; e.Programmes.Insert(0, new ProgrammePlanete { Nom = "Cyberpunk2077", MemoireMo = 7800, Cpu = 48 }); });
            Une("planete-3-eteinte", 1920, 1080, e => { e.Vitalite = 5; e.Morte = true; e.Disque = 96; e.Ram = 90; });
            Une("planete-4-bulle", 1920, 1080, null, s => s.BulleExemple());
            Une("planete-5-reduite-1366", 1366, 768, null, null, false);
            // épurée (ce que l'on voit par défaut sur le bureau), nuit réelle, aurores (PC en pleine forme), souris près de la planète
            Une("planete-6-nuit-aurore-souris", 1920, 1080, e => { e.Disque = 52; e.Ram = 38; e.Cpu = 6; e.TempGo = .2; e.JoursAllume = .8; e.Vitalite = 92; },
                s => { s.Survoler(1920 * .5f + 360, 1080 * .53f - 250); s.PluieEtoiles(); for (int i = 0; i < 25; i++) s.Avancer(1 / 30f); }, false, new DateTime(2026, 12, 13, 23, 10, 0), s => s.Survoler(1920 * .5f + 360, 1080 * .53f - 250));
            Une("planete-7-eclipse-redemarrage", 1920, 1080, null, s => s.EclipseMaintenant(.5f), false, new DateTime(2026, 12, 13, 9, 0, 0));
            return erreurs;
        }
    }
}
