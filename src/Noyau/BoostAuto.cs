// Velox - BOOST automatique (profil Gamer, 5.25) : quand un jeu se lance, le mode jeu automatique démarre tout seul
// (alimentation « Performances élevées », et ce que le profil du jeu demande) ; quand le jeu est fermé, tout revient
// comme avant. La fenêtre de Velox (même réduite) regarde toutes les 5 secondes ; le gardien Premium fait de même,
// Velox fermé, une fois par minute. Rien n'est fermé, et rien ne demande l'autorisation administrateur pendant le jeu
// (une fenêtre de Windows par-dessus le jeu au lancement serait pire que pas de boost du tout).
// Ce fichier ne contient que la décision (sans Windows) : elle est essayée par les essais automatiques.
using System;

namespace NettoyagePC
{
    internal enum ActionBoost { Rien, Demarrer, Terminer }

    /// <summary>
    /// Suivi d'un tour à l'autre : démarre le boost quand un jeu apparaît, le termine quand le jeu a disparu depuis
    /// plusieurs tours (le temps d'un relancement du jeu par son lanceur, d'un écran de chargement sans fenêtre…).
    /// </summary>
    internal sealed class SuiviBoost
    {
        /// <summary>Tours sans jeu avant de terminer : 3 tours de 5 secondes dans la fenêtre de Velox.</summary>
        public readonly int ToursAvantFin;
        public int ToursSansJeu { get; private set; }
        /// <summary>Jeu dont le boost a été coupé à la main (« Stop boost ») : pas relancé tant que ce jeu tourne.</summary>
        public string CoupeALaMain { get; private set; } = "";

        public SuiviBoost(int toursAvantFin = 3) { ToursAvantFin = Math.Max(1, toursAvantFin); }

        /// <param name="exeJeu">programme du jeu ouvert (« cod.exe »), null s'il n'y en a pas</param>
        /// <param name="autoActif">le mode jeu automatique est en cours (lancé ici ou par le gardien)</param>
        /// <param name="boostManuel">un BOOST lancé à la main est en cours : on n'y touche pas</param>
        public ActionBoost Suivre(string exeJeu, bool autoActif, bool boostManuel)
        {
            if (string.IsNullOrEmpty(exeJeu))
            {
                if (++ToursSansJeu < ToursAvantFin) return ActionBoost.Rien;
                ToursSansJeu = 0;
                CoupeALaMain = "";   // jeu bien fermé : la prochaine partie aura son boost
                return autoActif ? ActionBoost.Terminer : ActionBoost.Rien;
            }
            ToursSansJeu = 0;
            if (autoActif || boostManuel) return ActionBoost.Rien;
            if (CoupeALaMain.Equals(exeJeu, StringComparison.OrdinalIgnoreCase)) return ActionBoost.Rien;
            return ActionBoost.Demarrer;
        }

        /// <summary>« Stop boost » pendant la partie : le boost ne revient pas pour ce jeu tant qu'il n'est pas fermé.</summary>
        public void CoupeParLaPersonne(string exeJeu) { CoupeALaMain = exeJeu ?? ""; ToursSansJeu = 0; }
    }
}
