// Velox - mode streamer (Premium) : le joueur entend « Pas boostés » dans son casque, le stream reçoit le son du jeu
// normal. Le jeu joue dans le câble virtuel (sortie par défaut) et Velox renvoie le son traité vers le casque : il suffit
// que le logiciel de stream capte le câble (ou « Par défaut »), jamais le casque. Velox lit la collection de scènes d'OBS
// (lecture seule, rien n'est modifié dans OBS) et dit si le stream entend le son traité.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    /// <summary>Une source « audio du bureau » d'OBS (wasapi_output_capture) et l'appareil qu'elle capte.</summary>
    internal sealed class CaptureObs
    {
        public string Source = "", Appareil = "default";
    }

    internal sealed class DonneesStreamer
    {
        public bool ObsInstalle, ObsOuvert, PasActif;
        public string Collection = "", Casque = "", NomCable = "CABLE Input";
        public List<CaptureObs> Captures = new List<CaptureObs>();
        public List<string> Cables = new List<string>();                                    // guids des sorties « CABLE Input »
        public Dictionary<string, string> Noms = new Dictionary<string, string>();          // guid → nom de la sortie
    }

    internal static class ModeStreamer
    {
        private static readonly Regex RegexGuid = new Regex(@"\{([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\}\s*$");

        /// <summary>Guid d'un identifiant d'appareil Windows (« {0.0.0.00000000}.{guid} ») ou "".</summary>
        internal static string Guid(string id)
        {
            var m = RegexGuid.Match(id ?? "");
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "";
        }

        /// <summary>Sources « audio du bureau » d'une collection de scènes OBS (texte JSON). Doublons retirés.</summary>
        public static List<CaptureObs> LireCollection(string json)
        {
            var l = new List<CaptureObs>();
            Parcourir(Json.Lire(json), l, 0);
            return l.GroupBy(c => c.Source + "\n" + c.Appareil).Select(g => g.First()).ToList();
        }

        private static void Parcourir(object o, List<CaptureObs> l, int profondeur)
        {
            if (o == null || profondeur > 12) return;
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                object id;
                if (d.TryGetValue("id", out id) && string.Equals(Convert.ToString(id, CultureInfo.InvariantCulture), "wasapi_output_capture", StringComparison.Ordinal))
                {
                    var c = new CaptureObs { Source = Json.Texte(d, "name") };
                    object s;
                    if (d.TryGetValue("settings", out s) && s is Dictionary<string, object> reglages)
                    {
                        string dev = Json.Texte(reglages, "device_id");
                        if (dev != "") c.Appareil = dev;
                    }
                    if (c.Source == "") c.Source = "Audio du bureau";
                    l.Add(c);
                    return;
                }
                foreach (var v in d.Values) Parcourir(v, l, profondeur + 1);
                return;
            }
            var t = o as IList;
            if (t != null && !(o is string)) foreach (var v in t) Parcourir(v, l, profondeur + 1);
        }

        /// <summary>Dossier des collections de scènes d'OBS Studio, ou "".</summary>
        private static string DossierObs()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");
        }

        /// <summary>Collection en cours : celle nommée dans user.ini (OBS 31) ou global.ini, sinon la plus récente.</summary>
        internal static string FichierCollection(string dossierObs)
        {
            string scenes = Path.Combine(dossierObs, "basic", "scenes");
            if (!Directory.Exists(scenes)) return "";
            foreach (var ini in new[] { "user.ini", "global.ini" })
            {
                try
                {
                    string chemin = Path.Combine(dossierObs, ini);
                    if (!File.Exists(chemin)) continue;
                    foreach (var ligne in File.ReadAllLines(chemin))
                    {
                        if (!ligne.StartsWith("SceneCollectionFile=", StringComparison.Ordinal)) continue;
                        string f = Path.Combine(scenes, ligne.Substring(20).Trim() + ".json");
                        if (File.Exists(f)) return f;
                    }
                }
                catch { }
            }
            try
            {
                return new DirectoryInfo(scenes).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).FirstOrDefault() ?? "";
            }
            catch { return ""; }
        }

        public static DonneesStreamer Collecter()
        {
            var d = new DonneesStreamer();
            try
            {
                var r = MoteurSon.Lire();
                d.PasActif = r.Actif && r.Destination != "";
                d.Casque = AudioWindows.GuidDe(r.Destination);
            }
            catch { }
            try
            {
                var sorties = AudioWindows.Lister();
                foreach (var s in sorties) { string g = AudioWindows.GuidDe(s.Id); if (g != "") d.Noms[g] = s.Nom; }
                var cables = MoteurSon.Cables(sorties);
                d.Cables = cables.Select(c => AudioWindows.GuidDe(c.Sortie)).Where(g => g != "").ToList();
                var premier = sorties.FirstOrDefault(s => d.Cables.Count > 0 && AudioWindows.GuidDe(s.Id) == d.Cables[0]);
                if (premier != null) d.NomCable = premier.Nom;
            }
            catch (Exception ex) { JournalDemarrage.Erreur("mode streamer : sorties", ex); }
            try
            {
                string dossier = DossierObs();
                d.ObsInstalle = Directory.Exists(dossier);
                string f = d.ObsInstalle ? FichierCollection(dossier) : "";
                if (f != "")
                {
                    d.Collection = Path.GetFileNameWithoutExtension(f);
                    d.Captures = LireCollection(File.ReadAllText(f));
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("mode streamer : OBS", ex); }
            try { var l = Process.GetProcessesByName("obs64"); d.ObsOuvert = l.Length > 0; foreach (var p in l) p.Dispose(); } catch { }
            return d;
        }

        private static string Nom(DonneesStreamer d, string guid)
        {
            string n;
            return guid != "" && d.Noms.TryGetValue(guid, out n) ? n : "un appareil débranché";
        }

        /// <summary>Points du mode streamer : « ok », « attention » ou « probleme », comme le bilan du PC.</summary>
        public static List<PointBilanPc> Analyser(DonneesStreamer d)
        {
            var l = new List<PointBilanPc>();
            Action<string, string, string, string> P = (etat, texte, bouton, cible) => l.Add(new PointBilanPc { Etat = etat, Texte = texte, Bouton = bouton, Cible = cible });
            if (d.PasActif)
                P("ok", Langue.F("Pas boostés est allumé : toi, tu entends les pas remontés dans « {0} ».", Nom(d, d.Casque)), null, null);
            else
                P("attention", "Pas boostés est coupé : ton stream et toi entendez le même son. Allume-le pour entendre les pas sans changer le son du stream.", "Allumer Pas boostés", "page:Audio");
            if (!d.ObsInstalle)
            {
                P("attention", Langue.F("OBS Studio n'est pas trouvé sur ce PC. Dans ton logiciel de stream (Streamlabs, Twitch Studio…), choisis « {0} » comme audio du bureau, jamais ton casque.", d.NomCable), null, null);
                return l;
            }
            if (d.Captures.Count == 0)
            {
                P("attention", Langue.F("OBS (collection « {0} ») ne capte pas le son du bureau. Si tu captes le jeu par « Capture audio d'application », c'est bon : le stream reçoit le son du jeu sans Pas boostés.", d.Collection), null, null);
                return l;
            }
            foreach (var c in d.Captures)
            {
                string g = Guid(c.Appareil);
                bool defaut = string.Equals(c.Appareil, "default", StringComparison.OrdinalIgnoreCase) || c.Appareil == "";
                if (defaut)
                    P("ok", d.PasActif ? Langue.F("« {0} » capte la sortie par défaut, le câble : ton stream reçoit le son du jeu sans Pas boostés.", c.Source)
                                       : Langue.F("« {0} » capte la sortie par défaut.", c.Source), null, null);
                else if (g != "" && d.Cables.Contains(g))
                    P("ok", Langue.F("« {0} » capte le câble : ton stream reçoit le son du jeu sans Pas boostés.", c.Source), null, null);
                else if (g != "" && g == d.Casque && d.PasActif)
                    P("probleme", Langue.F("« {0} » capte ton casque : ton stream entend le son traité par Pas boostés. Dans OBS : Paramètres > Audio > Audio du bureau, choisis « Par défaut » ou « {1} ».", c.Source, d.NomCable), null, null);
                else if (d.PasActif)
                    P("attention", Langue.F("« {0} » capte « {1} » : quand Pas boostés est allumé, le son du jeu ne passe pas par là. Choisis « Par défaut » ou « {2} ».", c.Source, Nom(d, g), d.NomCable), null, null);
                else
                    P("ok", Langue.F("« {0} » capte « {1} ».", c.Source, Nom(d, g)), null, null);
            }
            if (d.ObsOuvert && l.Any(p => p.Etat != "ok"))
                P("attention", "OBS est ouvert : si tu viens de changer son audio et que rien ne bouge ici, ferme OBS (il enregistre en quittant) puis clique sur « Revérifier ».", null, null);
            return l;
        }
    }
}
