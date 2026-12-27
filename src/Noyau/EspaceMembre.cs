// Velox - espace membre (rubrique Premium) : ce qui se calcule sans fenêtre. Les réglages de son montrés à l'abonné, et les
// crêtes de la démo « Entends la différence » dessinées pour les autres.
using System;
using System.Collections.Generic;

namespace NettoyagePC
{
    /// <summary>Une ligne de « Tes réglages de son » : un jeu ("" : tous les autres) et le réglage de Pas boostés utilisé.</summary>
    internal sealed class ReglageMembre
    {
        public string Jeu = "", Nom = "";
        public ReglagePartage Reglage;
    }

    internal static class EspaceMembre
    {
        /// <summary>Les jeux qui ont leur propre réglage (ordre de la liste des jeux), puis le réglage général.</summary>
        public static List<ReglageMembre> Reglages(ReglagesMoteurSon m)
        {
            var l = new List<ReglageMembre>();
            foreach (var j in AudioJeu.Jeux)
                if (m.ReglageDuJeu(j.Cle) != null) l.Add(new ReglageMembre { Jeu = j.Cle, Nom = j.Nom, Reglage = VeloxSync.Depuis(m, j.Cle) });
            l.Add(new ReglageMembre { Nom = l.Count == 0 ? "Tous tes jeux" : "Tous les autres jeux", Reglage = VeloxSync.Depuis(m, "") });
            return l;
        }

        /// <summary>Crête (0 à 1) de chacune des « n » tranches d'un son stéréo entrelacé.</summary>
        public static float[] Cretes(float[] son, int n)
        {
            var r = new float[n];
            if (son == null) return r;
            int images = son.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int a = (int)((long)i * images / n) * 2, b = (int)((long)(i + 1) * images / n) * 2;
                float m = 0;
                for (int k = a; k < b; k++) { float v = Math.Abs(son[k]); if (v > m) m = v; }
                r[i] = m;
            }
            return r;
        }

        /// <summary>Ce qu'on entend à cet instant de la démo (secondes) : 0 des pas, 1 ta rafale, 2 l'explosion.</summary>
        public static int Moment(double t)
        {
            return t >= DemoPas.Explosion ? 2 : t >= DemoPas.DebutRafale && t < DemoPas.FinRafale + 0.05 ? 1 : 0;
        }
    }
}
