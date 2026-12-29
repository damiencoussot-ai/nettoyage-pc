// Lecture sûre des polices (PolicesSures.cs) : le fichier est lu en entier même quand le ramasse-miettes passe sans arrêt.
// Avant, Windows fermait Velox (0xc0000005) : un retour du défaut arrête tout l'essai sous Windows.
using System;
using System.Linq;
using System.Threading;
using NettoyagePC.Nouveau;
using SkiaSharp;
using Xunit;

namespace Velox.Tests
{
    public class PolicesSuresEssais
    {
        [Fact]
        public void LectureEntierePendantLeRamasseMiettes()
        {
            bool fin = false;
            var fil = new Thread(() => { while (!Volatile.Read(ref fin)) { GC.Collect(); GC.WaitForPendingFinalizers(); } }) { IsBackground = true };
            fil.Start();
            try
            {
                int lues = 0;
                foreach (var nom in SKFontManager.Default.GetFontFamilies().OrderBy(x => x == "Bahnschrift" || x.StartsWith("Segoe") ? 0 : 1).Take(12))
                    using (var p = SKFontManager.Default.MatchFamily(nom, new SKFontStyle(600, 5, SKFontStyleSlant.Upright)))
                    {
                        var une = p == null ? null : PolicesSures.Lire(p);
                        if (une == null) continue;
                        for (int i = 0; i < 40; i++) Assert.True(une.AsSpan().SequenceEqual(PolicesSures.Lire(p)), nom);
                        lues++;
                    }
                Assert.True(lues > 0, "aucune police lue");
            }
            finally { Volatile.Write(ref fin, true); fil.Join(); }
        }
    }
}
