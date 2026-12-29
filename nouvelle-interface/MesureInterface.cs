// Velox 5 - mesure de la fluidité (--mesurer-interface FICHIER [--gamer] [--reel]) : temps d'ouverture de chaque rubrique et
// processeur utilisé quand rien ne bouge à part les animations d'ambiance. Rendu sans écran, rien n'est modifié sur le PC.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    public static class MesureInterface
    {
        private static void Image() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }

        /// <summary>Processeur utilisé (en % d'un cœur) par la page affichée, animations comprises, pendant « duree » ms.</summary>
        private static double Repos(int duree)
        {
            var p = Process.GetCurrentProcess();
            var montre = Stopwatch.StartNew();
            double avant = p.TotalProcessorTime.TotalMilliseconds;
            // vraie boucle de la fenêtre (minuteries et rendu compris), arrêtée au bout de « duree »
            var boucle = new DispatcherFrame();
            DispatcherTimer.RunOnce(() => boucle.Continue = false, TimeSpan.FromMilliseconds(duree));
            Dispatcher.UIThread.PushFrame(boucle);
            p.Refresh();
            return (p.TotalProcessorTime.TotalMilliseconds - avant) / montre.ElapsedMilliseconds * 100;
        }

        public static int Executer(string fichier, bool gamer, bool reel)
        {
            var sortie = new StringBuilder();
            try
            {
                JournalDemarrage.Preparer();
                var chrono = Stopwatch.StartNew();
                AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).AvecPolicesSures().SetupWithoutStarting();
                try { Licence.Charger(); } catch { }
                Langue.Choisir("fr");
                Habillage.Gamer = gamer;
                Habillage.ChoisirStyle("arrondi"); Habillage.P = Palette.Pour(true); Habillage.ChoisirCouleur("aurore");
                Habillage.Animations = false;   // temps d'ouverture seuls, sans attendre les fondus
                ISourceBilan source = reel ? new SourceBilanPc() : (ISourceBilan)new BilanExemple();
                var f = new FenetrePrincipale(source) { Pseudo = "" };
                f.Show(); Image();
                sortie.AppendLine("fenêtre : " + chrono.ElapsedMilliseconds + " ms");
                sortie.AppendLine("rubrique : 1re ouverture / médiane des 7 suivantes / la plus lente des suivantes (ms)");
                double somme1 = 0, sommeM = 0;
                foreach (var r in f.Rubriques.ToList())
                {
                    var t = new List<double>();
                    for (int k = 0; k < 8; k++)
                    {
                        var c = Stopwatch.StartNew();
                        f.Afficher(r.Cle, false); Image();
                        t.Add(c.Elapsed.TotalMilliseconds);
                    }
                    var suite = t.Skip(1).OrderBy(x => x).ToList();
                    somme1 += t[0]; sommeM += suite[3];
                    sortie.AppendLine("  " + r.Cle.PadRight(12) + t[0].ToString("F0").PadLeft(6) + suite[3].ToString("F1").PadLeft(8) + suite[6].ToString("F0").PadLeft(6));
                }
                sortie.AppendLine("  total       " + somme1.ToString("F0").PadLeft(6) + sommeM.ToString("F1").PadLeft(8));
                Habillage.Animations = true;
                f.Afficher("Accueil", false);
                f.ChangerTheme(true);   // reconstruite avec les animations
                sortie.AppendLine("processeur au repos, page affichée (% d'un cœur, dessin compris) :");
                Repos(reel ? 15000 : 3000);   // le compilateur de .NET et les lectures du PC lancées par les rubriques finissent avant les mesures
                foreach (var cle in new[] { "Nettoyer", "Audio", "Accueil" })
                {
                    f.Afficher(cle, false); Repos(1500);   // fin des animations d'arrivée
                    sortie.AppendLine("  " + cle.PadRight(12) + Repos(3000).ToString("F1").PadLeft(6));
                }
                Horloge.Pause(true); Repos(500);
                sortie.AppendLine("  en arrière-plan" + Repos(2000).ToString("F1").PadLeft(5));
                f.Close();
                File.WriteAllText(fichier, sortie.ToString());
                Console.Write(sortie);
                return 0;
            }
            catch (Exception ex) { try { File.WriteAllText(fichier, sortie + "ERREUR : " + ex); } catch { } return 1; }
        }
    }
}
