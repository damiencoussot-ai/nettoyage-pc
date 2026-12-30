// Velox - cadence des animations d'ambiance (contour du menu, anneaux, halos). Sur un PC sans vraie carte graphique, c'est
// le processeur qui dessine : 60 images par seconde pour un contour qui tourne y coûtent trop cher. Velox mesure ce qu'il
// prend et descend à 30, puis à 15. Les animations ponctuelles (pages, boutons) gardent toujours la pleine cadence.
using System;

namespace NettoyagePC.Nouveau
{
    internal sealed class RythmeAmbiance
    {
        /// <summary>Écart entre deux images, en ms : 60, 30 ou 15 par seconde (12 : à 60 Hz elles tombent toutes les 16 ou 17 ms,
        /// parfois un peu avant ; 30 et 62 : deux et quatre pas de la minuterie de Windows, qui avance par 15,6 ms).</summary>
        public static readonly int[] Ecarts = { 12, 30, 62 };
        /// <summary>Part de tout le processeur au-delà de laquelle ces petites animations coûtent trop.</summary>
        public const double PartMax = 3.5;
        /// <summary>Et jamais plus de cette part d'un seul cœur, même sur un très gros processeur.</summary>
        public const double CoeurMax = 40;
        public const int Fenetre = 2000;

        private readonly double seuil;   // en % d'un cœur
        private long debut = -1; private double cpuDebut; private int lourdes, bonnes, attente = 2; private bool remontee;

        public RythmeAmbiance(int coeurs) { seuil = Math.Min(CoeurMax, PartMax * Math.Max(1, coeurs)); }

        public int Niveau { get; private set; }
        public int Ecart { get { return Ecarts[Niveau]; } }

        /// <summary>Une image d'ambiance à l'instant « t » (ms) ; « cpu » : temps de processeur pris par Velox depuis son lancement
        /// (ms) ; « seules » : aucune autre animation en cours. Deux mesures lourdes de suite font descendre d'une marche ; elle
        /// remonte si la marche du dessus tient largement (une recherche en cours avait pu la faire descendre à tort), et
        /// attend deux fois plus longtemps après chaque remontée qui n'a pas tenu. Vrai si la cadence a changé.</summary>
        public bool Image(long t, Func<double> cpu, bool seules)
        {
            if (!seules) { debut = -1; return false; }   // une page s'ouvre : la mesure ne dirait rien des ambiances
            if (debut < 0) { debut = t; cpuDebut = cpu(); return false; }
            if (t - debut < Fenetre) return false;
            double c = cpu(), part = (c - cpuDebut) / (t - debut) * 100;
            debut = t; cpuDebut = c;
            if (part > seuil)
            {
                bonnes = 0;
                if (++lourdes < 2 || Niveau == Ecarts.Length - 1) return false;
                if (remontee) attente = Math.Min(64, attente * 2);
                lourdes = 0; remontee = false; Niveau++;
                return true;
            }
            lourdes = 0;
            if (Niveau == 0 || part * 2 > seuil * .75) { bonnes = 0; return false; }   // la marche du dessus : deux fois plus d'images
            if (++bonnes < attente) return false;
            bonnes = 0; remontee = true; Niveau--;
            return true;
        }

        /// <summary>La fenêtre a été mise de côté : la mesure en cours est oubliée, la cadence trouvée reste.</summary>
        public void Oublier() { debut = -1; lourdes = 0; bonnes = 0; }
    }
}
