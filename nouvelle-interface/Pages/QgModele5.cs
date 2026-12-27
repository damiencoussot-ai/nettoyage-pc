// Velox 5 - QG Gamer, les décisions sans dessin (5.36) : quel jeu JOUER lance, ce que dit le haut de la page (avant la
// partie, mode jeu prêt, partie en cours) et la seule chose à régler avant de jouer. Vérifié par tests/Velox.Tests/Qg.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NettoyagePC.Nouveau
{
    internal static class QgModele5
    {
        internal enum Moment
        {
            /// <summary>Mode jeu éteint : JOUER.</summary>
            Avant,
            /// <summary>Mode jeu allumé, aucun jeu ouvert.</summary>
            Pret,
            /// <summary>Mode jeu allumé et jeu ouvert.</summary>
            EnPartie,
        }

        internal static Moment Ou(bool modeJeu, bool jeuOuvert) { return !modeJeu ? Moment.Avant : jeuOuvert ? Moment.EnPartie : Moment.Pret; }

        private static readonly Regex NomCod = new Regex(@"call of duty|warzone", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Le jeu que JOUER lance : celui choisi par la personne s'il est toujours installé, sinon Call of Duty / Warzone,
        /// sinon le seul jeu reconnu par l'audio (Valorant, CS2…), sinon le seul jeu installé. Null : à choisir.
        /// </summary>
        internal static Jeu ChoisirJeu(IEnumerable<Jeu> installes, string choisi)
        {
            var l = (installes ?? Enumerable.Empty<Jeu>()).Where(j => j != null && !string.IsNullOrEmpty(j.Lancer)).ToList();
            var voulu = string.IsNullOrEmpty(choisi) ? null : l.FirstOrDefault(j => string.Equals(j.Nom, choisi, StringComparison.OrdinalIgnoreCase));
            if (voulu != null) return voulu;
            var cod = l.Where(j => NomCod.IsMatch(j.Nom)).ToList();
            // Steam installe un seul « Call of Duty » ; un ancien épisode peut rester à côté : Warzone passe par le plus récent
            if (cod.Count > 0) return cod.FirstOrDefault(j => Regex.IsMatch(j.Nom, @"^call of duty\W*(hq)?\W*$|warzone", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) ?? (cod.Count == 1 ? cod[0] : null);
            var connus = l.Where(j => !string.IsNullOrEmpty(j.Exe) && AudioJeu.EstJeu(NomFichier(j.Exe))).ToList();
            if (connus.Count == 1) return connus[0];
            return l.Count == 1 ? l[0] : null;
        }

        /// <summary>Nom du fichier d'un chemin Windows (les essais tournent aussi sous Linux).</summary>
        private static string NomFichier(string chemin) { int i = chemin.LastIndexOfAny(new[] { '\\', '/' }); return i < 0 ? chemin : chemin.Substring(i + 1); }

        /// <summary>Ce qui est à régler avant de jouer : texte, bouton et ce qu'il ouvre (« pilotes » ou « diagnostic »).</summary>
        internal sealed class Point { public string Texte, Bouton, Ouvre; }

        /// <summary>La chose la plus importante à régler, ou null si rien de connu ne pose problème. Une mesure inconnue (−1)
        /// n'est jamais signalée.</summary>
        internal static Point ARegler(double processeur, double graphique, double memoire, int moisPilote, int indice)
        {
            Func<string, Point> diagnostic = t => new Point { Texte = t, Bouton = "Voir pourquoi", Ouvre = "diagnostic" };
            if (processeur >= 80) return diagnostic(Langue.F("Processeur chaud : {0} °C.", Math.Round(processeur)));
            if (graphique >= 85) return diagnostic(Langue.F("Carte graphique chaude : {0} °C.", Math.Round(graphique)));
            if (memoire >= 85) return diagnostic(Langue.F("Mémoire vive presque pleine : {0} %.", Math.Round(memoire)));
            if (moisPilote >= 4) return new Point { Texte = Langue.F("Pilote graphique : {0} mois.", moisPilote), Bouton = "Mettre à jour", Ouvre = "pilotes" };
            if (indice >= 0 && indice < 80) return diagnostic(Langue.F("Indice du PC : {0} / 100.", indice));
            return null;
        }

        /// <summary>« 42 min », « 1 h 05 ».</summary>
        internal static string Duree(TimeSpan d)
        {
            int m = (int)Math.Max(0, d.TotalMinutes);
            return m < 60 ? m + " min" : (m / 60) + " h " + (m % 60).ToString("00");
        }
    }
}
