// Velox 6.0 - lecture sûre des polices. Quand un texte gras demande une graisse que la police n'a pas, Avalonia relit tout
// le fichier de la police (GlyphTypefaceImpl.TryGetStream) sans garder le flux de Skia en vie : si le ramasse-miettes
// passe pendant la copie, le flux est libéré sous les pieds de Skia et Windows ferme Velox (0xc0000005, sans rien dans
// notre journal). Arrivé le 29/12/2026 en ouvrant le Studio son ; toujours pas corrigé dans Avalonia 11.3.24.
// Même travail qu'Avalonia, mais le flux reste en vie jusqu'à la fin de la copie.
using System;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Skia;
using SkiaSharp;

namespace NettoyagePC.Nouveau
{
    internal static class PolicesSures
    {
        /// <summary>À appeler sur chaque AppBuilder, avant que le premier texte soit mesuré.</summary>
        public static AppBuilder AvecPolicesSures(this AppBuilder b)
        {
            return b.AfterPlatformServicesSetup(_ =>
            {
                var skia = AvaloniaLocator.Current.GetService<IFontManagerImpl>();
                if (skia is FontManagerImpl) AvaloniaLocator.CurrentMutable.Bind<IFontManagerImpl>().ToConstant(new GestionnairePolices(skia));
            });
        }

        /// <summary>Polices protégées et relectures sûres depuis l'ouverture (contrôles : zéro veut dire qu'Avalonia a repris la main).</summary>
        internal static int Protegees, Relectures;

        /// <summary>Tout le fichier de la police, ou null. Le flux de Skia n'est libéré qu'après la copie.</summary>
        internal static byte[] Lire(SKTypeface police)
        {
            using (var flux = police.OpenStream())
            {
                if (flux == null || flux.Length <= 0) return null;
                var octets = new byte[flux.Length];
                int lus = flux.Read(octets, octets.Length);
                GC.KeepAlive(flux); GC.KeepAlive(police);
                return lus == octets.Length ? octets : null;
            }
        }

        private sealed class GestionnairePolices : IFontManagerImpl2
        {
            private readonly IFontManagerImpl skia;
            public GestionnairePolices(IFontManagerImpl skia) { this.skia = skia; }

            public string GetDefaultFontFamilyName() { return skia.GetDefaultFontFamilyName(); }
            public string[] GetInstalledFontFamilyNames(bool checkForUpdates) { return skia.GetInstalledFontFamilyNames(checkForUpdates); }
            public bool TryMatchCharacter(int codepoint, FontStyle fontStyle, FontWeight fontWeight, FontStretch fontStretch, CultureInfo culture, out Typeface typeface)
            { return skia.TryMatchCharacter(codepoint, fontStyle, fontWeight, fontStretch, culture, out typeface); }
            public bool TryMatchCharacter(int codepoint, FontStyle fontStyle, FontWeight fontWeight, FontStretch fontStretch, CultureInfo culture, out IGlyphTypeface typeface)
            { return ((IFontManagerImpl2)skia).TryMatchCharacter(codepoint, fontStyle, fontWeight, fontStretch, culture, out typeface) && Proteger(ref typeface); }
            public bool TryGetFamilyTypefaces(string familyName, out System.Collections.Generic.IReadOnlyList<Typeface> familyTypefaces)
            { return ((IFontManagerImpl2)skia).TryGetFamilyTypefaces(familyName, out familyTypefaces); }

            public bool TryCreateGlyphTypeface(string familyName, FontStyle style, FontWeight weight, FontStretch stretch, out IGlyphTypeface glyphTypeface)
            { return skia.TryCreateGlyphTypeface(familyName, style, weight, stretch, out glyphTypeface) && Proteger(ref glyphTypeface); }
            public bool TryCreateGlyphTypeface(Stream stream, FontSimulations fontSimulations, out IGlyphTypeface glyphTypeface)
            { return skia.TryCreateGlyphTypeface(stream, fontSimulations, out glyphTypeface) && Proteger(ref glyphTypeface); }

            private static bool Proteger(ref IGlyphTypeface g)
            {
                // (la première police n'est pas libérée : elle partage celle de Skia avec la nouvelle)
                var a = g as GlyphTypefaceImpl;
                if (a != null) { g = new PoliceSure(a.SKTypeface, a.FontSimulations); Protegees++; }
                return true;
            }
        }

        /// <summary>La police d'Avalonia, avec sa propre lecture du fichier (l'interface est redéclarée exprès).</summary>
        private sealed class PoliceSure : GlyphTypefaceImpl, IGlyphTypeface2
        {
            public PoliceSure(SKTypeface police, FontSimulations simulations) : base(police, simulations) { }

            bool IGlyphTypeface2.TryGetStream(out Stream stream)
            {
                stream = null;
                try { var octets = Lire(SKTypeface); if (octets != null) { stream = new MemoryStream(octets); Relectures++; } }
                catch { }
                return stream != null;
            }
        }
    }
}
