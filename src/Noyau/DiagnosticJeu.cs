// Velox - diagnostic complet du PC pour jouer, noté sur 100 (gratuit). Il reprend le bilan de l'accueil (Windows, disque,
// sécurité, pilote graphique, mémoire vive) et ajoute ce qui compte en jeu : le réseau (ping vers la région de jeu la
// plus rapide, pertes, Wi-Fi), le son (où il sort, casque, Pas boostés) et la chaleur de la carte graphique. Chaque point
// à corriger a son bouton (même format que le bilan de l'accueil). Rien n'est modifié pendant le diagnostic.
using System;
using System.Collections.Generic;
using System.Linq;

namespace NettoyagePC
{
    internal sealed class DonneesDiagJeu
    {
        public DonneesBilan Bilan;
        /// <summary>Meilleur ping mesuré (null : non mesuré).</summary>
        public ResultatPing Ping;
        public string RegionPing = "";
        public EtatWifi Wifi;
        /// <summary>Constats du test de la sortie du son (Aide > Tester ma sortie).</summary>
        public List<ConstatAide> Son = new List<ConstatAide>();
        public double TemperatureGpu = -1;
    }

    /// <summary>Un groupe du diagnostic (Système, Réseau, Son, Carte graphique), sa note et ses points.</summary>
    internal sealed class GroupeDiagnostic
    {
        public string Nom = "";
        public List<PointBilanPc> Points = new List<PointBilanPc>();
        public int Score { get { return BilanPc.Score(Points.Select(p => p.Etat)); } }
    }

    internal static class DiagnosticJeu
    {
        public static List<GroupeDiagnostic> Groupes(DonneesDiagJeu d)
        {
            var l = new List<GroupeDiagnostic>();
            Func<string, GroupeDiagnostic> G = nom => { var g = new GroupeDiagnostic { Nom = nom }; l.Add(g); return g; };
            Action<GroupeDiagnostic, string, string, string, string> P = (g, etat, texte, bouton, cible) => g.Points.Add(new PointBilanPc { Etat = etat, Texte = texte, Bouton = bouton, Cible = cible });

            // ---- système : le bilan de l'accueil
            var sys = G("Système");
            if (d.Bilan != null) sys.Points.AddRange(BilanPc.Points(d.Bilan));

            // ---- réseau
            var res = G("Réseau");
            var p = d.Ping;
            if (p == null) { }
            else if (p.Moyenne < 0) P(res, "probleme", "Aucun serveur de jeu n'a répondu : vérifie ta connexion Internet ou ton pare-feu.", "Ouvrir Réseau", "page:Reseau");
            else
            {
                int ms = (int)Math.Round(p.Min);
                string verdict = Reseau.VerdictJeu(p.Min, p.Gigue, p.Perte);
                if (p.Perte >= 20) P(res, "probleme", "Connexion instable : " + p.Perte + " % des essais perdus vers " + d.RegionPing + ". Branche un câble réseau ou rapproche-toi de la box.", "Ouvrir Réseau", "page:Reseau");
                else if (p.Min > 100) P(res, "attention", "Ping de " + ms + " ms vers " + d.RegionPing + " : " + verdict + ".", "Mesurer les régions", "page:Reseau");
                else if (p.Gigue > 15 || p.Perte > 0) P(res, "attention", "Ping de " + ms + " ms vers " + d.RegionPing + ", mais irrégulier (±" + Math.Round(p.Gigue) + " ms) : des à-coups en jeu sont possibles.", "Ouvrir Réseau", "page:Reseau");
                else P(res, "ok", "Ping de " + ms + " ms vers " + d.RegionPing + " : " + verdict + ".", null, null);
            }
            var w = d.Wifi;
            if (w != null && w.Disponible && w.Connecte)
            {
                if (w.Signal >= 0 && w.Signal < 50) P(res, "attention", "En Wi-Fi avec un signal faible (" + w.Signal + " %) : un câble réseau donne un ping plus bas et plus stable.", "Analyser le Wi-Fi", "page:Reseau");
                else if (w.Signal >= 0 && w.Bande > 0 && w.Bande < 5 && w.BandeRapideDisponible) P(res, "attention", "En Wi-Fi 2,4 GHz alors que ta box propose le 5 GHz, plus rapide et moins encombré.", "Analyser le Wi-Fi", "page:Reseau");
                else if (w.Signal >= 0) P(res, "ok", "Wi-Fi correct (" + w.Signal + " %). Un câble réseau reste le meilleur choix pour jouer.", null, null);
            }

            // ---- son
            var son = G("Son");
            foreach (var c in d.Son ?? new List<ConstatAide>())
            {
                string etat = c.Niveau == ConstatAide.Probleme ? "probleme" : c.Niveau == ConstatAide.Conseil ? "attention" : "ok";
                string cible = c.Action == Depannage.ActionStudio || c.Action == Depannage.ActionPasAllumer ? "page:Audio"
                    : c.Action == Depannage.ActionSonWindows ? "uri:ms-settings:sound" : c.Action != "" ? "page:Assistance" : null;
                P(son, etat, c.Titre + (c.Detail != "" ? " : " + c.Detail : ""), cible == null ? null : c.Bouton != "" ? c.Bouton : "Voir", cible);
            }

            // ---- carte graphique (chaleur au repos : trop chaude avant même de jouer = poussière ou ventilation)
            var gpu = G("Carte graphique");
            if (d.TemperatureGpu >= 75) P(gpu, "probleme", "Carte graphique à " + Math.Round(d.TemperatureGpu) + " °C sans jeu lancé : dépoussière le PC et vérifie que ses ventilateurs tournent.", null, null);
            else if (d.TemperatureGpu >= 60) P(gpu, "attention", "Carte graphique à " + Math.Round(d.TemperatureGpu) + " °C sans jeu lancé : un peu chaude au repos.", null, null);
            else if (d.TemperatureGpu > 0) P(gpu, "ok", "Carte graphique à " + Math.Round(d.TemperatureGpu) + " °C au repos.", null, null);

            l.RemoveAll(g => g.Points.Count == 0);
            return l;
        }

        /// <summary>Note globale sur 100 (même barème que l'accueil : −20 par problème, −7 par point à améliorer).</summary>
        public static int Score(IEnumerable<GroupeDiagnostic> groupes)
        {
            return BilanPc.Score(groupes.SelectMany(g => g.Points).Select(p => p.Etat));
        }

        /// <summary>Collecte (Windows) : bilan, ping vers la région retenue pour l'overlay, Wi-Fi, son, chaleur du GPU.</summary>
        public static DonneesDiagJeu Collecter(string regionPing)
        {
            var d = new DonneesDiagJeu();
            try { d.Bilan = BilanPc.Collecter(); } catch { }
            try
            {
                string code = Reseau.RegionOverlay(regionPing);
                d.RegionPing = Reseau.RegionsJeu.First(r => r[2] == code)[0];
                d.Ping = Reseau.PingTcp(Reseau.HoteRegion(code), d.RegionPing, 8);
            }
            catch { }
            try { d.Wifi = Wifi.Lire(); } catch { }
            try { d.Son = TestSortie.Analyser(TestSortie.Relever(false), true).Constats; } catch { }
            try { d.TemperatureGpu = NettoyagePC.TemperatureGpu.Lire(); } catch { }
            return d;
        }
    }
}
