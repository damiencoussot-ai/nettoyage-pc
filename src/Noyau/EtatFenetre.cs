// Velox - fenêtre principale retenue d'une ouverture à l'autre (fichier fenetre.json) : taille, position, agrandie ou non,
// dernière rubrique ouverte, et ce que fait le × quand des raccourcis en jeu sont actifs (Velox reste en fond).
// Une position qui ne tombe plus sur un écran (deuxième écran débranché, résolution changée) n'est pas reprise : la
// fenêtre s'ouvre alors au centre, comme avant.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NettoyagePC
{
    internal sealed class EtatFenetre
    {
        /// <summary>Position (pixels de l'écran) et taille (unités de l'interface) de la fenêtre rétablie ; 0 : jamais retenue.</summary>
        public int X, Y;
        public double Largeur, Hauteur;
        public bool Agrandie;
        /// <summary>Dernière rubrique ouverte (« Audio », « Nettoyer »…), "" : l'accueil.</summary>
        public string Page = "";
        /// <summary>Le × laisse Velox en fond (près de l'horloge) tant que des raccourcis en jeu sont actifs. Activé de base.</summary>
        public bool FondALaFermeture = true;
        /// <summary>La bulle « Velox reste en fond » a déjà été montrée une fois.</summary>
        public bool FondExplique;

        public const double LargeurMin = 980, HauteurMin = 640, TailleMax = 16000;

        internal static string Fichier { get { return Path.Combine(Chemins.Local, "fenetre.json"); } }

        public bool TailleConnue { get { return Largeur >= LargeurMin && Hauteur >= HauteurMin; } }

        public string Json()
        {
            return NettoyagePC.Json.Ecrire(new Dictionary<string, object>
            {
                { "X", X }, { "Y", Y }, { "Largeur", Largeur }, { "Hauteur", Hauteur }, { "Agrandie", Agrandie }, { "Page", Page ?? "" },
                { "FondALaFermeture", FondALaFermeture }, { "FondExplique", FondExplique },
            });
        }

        public static EtatFenetre Lire(string json)
        {
            var e = new EtatFenetre();
            try
            {
                var d = NettoyagePC.Json.Lire(json) as Dictionary<string, object>;
                if (d == null) return e;
                e.X = (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, NettoyagePC.Json.Long(d, "X")));
                e.Y = (int)Math.Max(int.MinValue / 2, Math.Min(int.MaxValue / 2, NettoyagePC.Json.Long(d, "Y")));
                e.Largeur = NettoyagePC.Json.Double(d, "Largeur");
                e.Hauteur = NettoyagePC.Json.Double(d, "Hauteur");
                if (double.IsNaN(e.Largeur) || double.IsNaN(e.Hauteur) || e.Largeur > TailleMax || e.Hauteur > TailleMax || !e.TailleConnue) { e.Largeur = 0; e.Hauteur = 0; }
                e.Agrandie = NettoyagePC.Json.Bool(d, "Agrandie");
                string p = NettoyagePC.Json.Texte(d, "Page");
                e.Page = p.Length <= 20 && p.All(char.IsLetter) ? p : "";
                e.FondALaFermeture = NettoyagePC.Json.Bool(d, "FondALaFermeture", true);
                e.FondExplique = NettoyagePC.Json.Bool(d, "FondExplique");
            }
            catch { return new EtatFenetre(); }
            return e;
        }

        /// <summary>État enregistré (celui de base si le fichier manque ou est abîmé).</summary>
        public static EtatFenetre Lire()
        {
            try { string t = FichierPartage.Lire(Fichier); FichierPartage.NoterLecture(Fichier, true); return t == null ? new EtatFenetre() : Lire(t); }
            catch { FichierPartage.NoterLecture(Fichier, false); return new EtatFenetre(); }
        }

        public static void Ecrire(EtatFenetre e)
        {
            try { FichierPartage.Remplacer(Fichier, e.Json()); }
            catch (Exception ex) { JournalDemarrage.Erreur("fenêtre (état retenu)", ex); }
        }

        /// <summary>Modifie l'état enregistré (relu juste avant : les autres valeurs ne sont pas perdues).</summary>
        public static void Modifier(Action<EtatFenetre> modif)
        {
            var e = Lire(); modif(e); Ecrire(e);
        }

        /// <summary>
        /// La position retenue peut-elle être reprise ? Le haut de la fenêtre (l'en-tête, qui sert à la déplacer) doit tomber
        /// sur la zone de travail d'un écran branché, sur au moins 120 × 40 pixels. Zones : x, y, largeur, hauteur en pixels.
        /// </summary>
        public static bool PositionVisible(int x, int y, int largeurPx, IEnumerable<int[]> zones)
        {
            if (largeurPx <= 0 || zones == null) return false;
            foreach (var z in zones)
            {
                if (z == null || z.Length < 4) continue;
                long gauche = Math.Max(x, z[0]), droite = Math.Min((long)x + largeurPx, (long)z[0] + z[2]);
                long haut = Math.Max(y, z[1]), bas = Math.Min((long)y + 40, (long)z[1] + z[3]);
                if (droite - gauche >= 120 && bas - haut >= 40) return true;
            }
            return false;
        }
    }
}
