// Velox - Studio son : réparations demandées depuis la rubrique Aide. L'Aide ouvre le Studio son ; dès que le relevé
// de l'audio est arrivé, l'action se lance avec les mêmes questions et confirmations que le bouton du Studio son.
using System.Linq;

namespace NettoyagePC.Nouveau
{
    internal sealed partial class AudioJeu5
    {
        private static string actionAide;

        /// <summary>Ouvre le Studio son et lance une réparation proposée par l'Aide (clés de Depannage).</summary>
        public static void Reparer(FenetrePrincipale f, string action)
        {
            actionAide = action == Depannage.ActionStudio ? null : action;
            f.Afficher("Audio", true);
        }

        private void FaireActionAide()
        {
            var v = Releve;
            if (actionAide == null || v == null || exemple || !deverrouille) return;
            string a = actionAide; actionAide = null;
            switch (a)
            {
                case Depannage.ActionPasAllumer:
                    if (v.Cables.Count > 0 && !(v.Moteur ?? new ReglagesMoteurSon()).Actif) BasculerPas(true);
                    else if (v.Cables.Count == 0) InstallerCable(v);
                    break;
                case Depannage.ActionCableInstaller: if (v.Cables.Count == 0) InstallerCable(v); break;
                case Depannage.ActionApoInstaller: if (!v.Etat.Present) InstallerApo(v.NomDefaut); break;
                case Depannage.ActionApoBrancher: OuvrirConfigurator(); break;
                case Depannage.ActionNommer:
                    var s = SortieStudio(v);
                    if (s != null) NommerStudio(s);
                    break;
            }
        }
    }
}
