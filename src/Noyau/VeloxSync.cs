// Velox Sync : partage des réglages de « Pas boostés ».
// 1. Code « VLX-XXXX-XXXX-XXXX » : force, ton arme, style, « mes pas plus discrets », avec une somme de contrôle. Il se
//    colle sur Discord ; rien d'autre n'y est mis (ni casque, ni PC, ni nom).
// 2. Classement par jeu : un code publié avec un nom (« Réglage de Damien ») sur le service de l'éditeur (le même que les
//    licences : Boutique.ServeurLicences, adresses /v1/presets). Chaque import compte une voix ; les plus importés sont
//    en tête. Publier et regarder : pour tous. Appliquer un réglage : Pas boostés, donc Premium.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal sealed class ReglagePartage
    {
        public int Force, Arme, Style;
        public bool MesPas;
        public override bool Equals(object o) { var r = o as ReglagePartage; return r != null && r.Force == Force && r.Arme == Arme && r.Style == Style && r.MesPas == MesPas; }
        public override int GetHashCode() { return Force * 1000 + Arme * 100 + Style * 10 + (MesPas ? 1 : 0); }
    }

    /// <summary>Un réglage du classement.</summary>
    internal sealed class PresetPartage
    {
        public string Code = "", Nom = "", Jeu = "";
        public int Imports;
    }

    internal static class VeloxSync
    {
        // alphabet de Crockford : ni I, L, O, U (pas de confusion à la lecture ni de mot gênant)
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const byte Version = 1;
        public static readonly Regex FormeCode = new Regex(@"^VLX(-[0-9A-HJKMNP-TV-Z]{4}){3}$");
        public static readonly Regex CleJeu = new Regex("^[a-z0-9]{1,24}$");

        /// <summary>Code à partager pour ce réglage.</summary>
        public static string Coder(ReglagePartage r)
        {
            var o = new byte[7];
            o[0] = Version;
            o[1] = (byte)Math.Max(0, Math.Min(130, r.Force));
            o[2] = (byte)Math.Max(0, Math.Min(2, r.Arme));
            o[3] = (byte)(r.Style == CompresseurPas.StyleNet ? 0 : 1);
            o[4] = (byte)(r.MesPas ? 1 : 0);
            var h = Somme(o, 5);
            o[5] = h[0]; o[6] = h[1];
            // 56 bits en 12 caractères de 5 bits (les 4 derniers bits à zéro)
            var sb = new StringBuilder();
            ulong v = 0; for (int i = 0; i < 7; i++) v = (v << 8) | o[i];
            v <<= 4;
            for (int i = 11; i >= 0; i--) sb.Append(Alphabet[(int)((v >> (5 * i)) & 31)]);
            string s = sb.ToString();
            return "VLX-" + s.Substring(0, 4) + "-" + s.Substring(4, 4) + "-" + s.Substring(8, 4);
        }

        /// <summary>Remet un code tapé à la main dans sa forme (majuscules, tirets, O pris pour 0, I et L pour 1).</summary>
        public static string Normaliser(string code)
        {
            if (code == null) return "";
            var c = new StringBuilder();
            foreach (char x in code.Trim().ToUpperInvariant())
            {
                char y = x == 'O' ? '0' : (x == 'I' || x == 'L') ? '1' : x;
                if (Alphabet.IndexOf(y) >= 0) c.Append(y);
            }
            string s = c.ToString();
            if (s.StartsWith("V1X") || s.StartsWith("VLX")) s = s.Substring(3);   // (« VLX » tapé avec un L devenu 1)
            if (s.Length != 12) return "";
            return "VLX-" + s.Substring(0, 4) + "-" + s.Substring(4, 4) + "-" + s.Substring(8, 4);
        }

        /// <summary>Réglage d'un code, ou null s'il est mal tapé (somme de contrôle fausse, valeurs hors bornes).</summary>
        public static ReglagePartage Decoder(string code)
        {
            string n = Normaliser(code);
            if (!FormeCode.IsMatch(n)) return null;
            string s = n.Replace("VLX-", "").Replace("-", "");
            ulong v = 0;
            foreach (char x in s) v = (v << 5) | (ulong)Alphabet.IndexOf(x);
            if ((v & 0xF) != 0) return null;
            v >>= 4;
            var o = new byte[7];
            for (int i = 6; i >= 0; i--) { o[i] = (byte)(v & 0xFF); v >>= 8; }
            var h = Somme(o, 5);
            if (o[0] != Version || o[5] != h[0] || o[6] != h[1] || o[1] > 130 || o[2] > 2 || o[3] > 1 || o[4] > 1) return null;
            return new ReglagePartage { Force = o[1], Arme = o[2], Style = o[3], MesPas = o[4] == 1 };
        }

        private static byte[] Somme(byte[] o, int n)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Encoding.ASCII.GetBytes("velox-sync:" + Convert.ToBase64String(o, 0, n)));
        }

        /// <summary>Réglage partagé à partir des réglages de Pas boostés (ceux du jeu s'il en a, sinon les généraux).</summary>
        public static ReglagePartage Depuis(ReglagesMoteurSon m, string jeu)
        {
            int f, a, st; bool mp; m.Effectifs(jeu ?? "", out f, out a, out st, out mp);
            return new ReglagePartage { Force = f, Arme = a, Style = st, MesPas = mp };
        }

        /// <summary>Met ce réglage dans les réglages de Pas boostés : pour ce jeu (avec « un réglage par jeu »), sinon le
        /// réglage général. À écrire ensuite (MoteurSon.Ecrire : refusé en mode tournoi).</summary>
        public static void Appliquer(ReglagesMoteurSon m, ReglagePartage r, string jeu)
        {
            if (m.ParJeuActif && !string.IsNullOrEmpty(jeu) && CleJeu.IsMatch(jeu))
                m.ParJeu[jeu] = new[] { r.Force, r.Arme, r.Style, r.MesPas ? 1 : 0 };
            else { m.Force = r.Force; m.Arme = r.Arme; m.Style = r.Style; m.MesPas = r.MesPas; }
        }

        /// <summary>Nom affiché dans le classement : 3 à 32 caractères, lettres, chiffres, espaces et ponctuation simple.</summary>
        public static string NomPropre(string nom)
        {
            if (nom == null) return "";
            var sb = new StringBuilder();
            foreach (char c in nom.Trim())
                if (char.IsLetterOrDigit(c) || " -_'.!#&()".IndexOf(c) >= 0) sb.Append(c);
            string s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            if (s.Length > 32) s = s.Substring(0, 32).Trim();
            return s.Length >= 3 ? s : "";
        }

        // ------------------------------------------------------------ service (classement)

        private static string Service { get { string s = Boutique.ServeurLicences; return s == "" ? "" : s + "/v1/presets"; } }

        private static string Envoyer(string methode, string adresse, string corps, out int statut)
        {
            statut = 0;
            var req = (HttpWebRequest)WebRequest.Create(adresse);
            req.Method = methode; req.Accept = "application/json"; req.Timeout = 8000; req.ReadWriteTimeout = 8000;
            req.UserAgent = "Velox/" + Appli.Version;
            if (corps != null)
            {
                req.ContentType = "application/json";
                var o = Encoding.UTF8.GetBytes(corps);
                using (var s = req.GetRequestStream()) s.Write(o, 0, o.Length);
            }
            HttpWebResponse rep;
            try { rep = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex) when (ex.Response is HttpWebResponse) { rep = (HttpWebResponse)ex.Response; }
            using (rep)
            using (var lecteur = new StreamReader(rep.GetResponseStream(), Encoding.UTF8))
            {
                statut = (int)rep.StatusCode;
                return lecteur.ReadToEnd();
            }
        }

        /// <summary>Les réglages les plus importés pour ce jeu (20 au plus). Exception si le service ne répond pas.</summary>
        public static List<PresetPartage> Classement(string jeu)
        {
            if (Service == "" || !CleJeu.IsMatch(jeu ?? "")) return new List<PresetPartage>();
            int st; string t = Envoyer("GET", Service + "?jeu=" + Uri.EscapeDataString(jeu), null, out st);
            if (st != 200) throw new InvalidOperationException("Le classement ne répond pas pour le moment (code " + st + ").");
            return LireClassement(t, jeu);
        }

        internal static List<PresetPartage> LireClassement(string json, string jeu)
        {
            var l = new List<PresetPartage>();
            var d = Json.Lire(json) as Dictionary<string, object>;
            object o;
            if (d == null || !d.TryGetValue("presets", out o) || !(o is System.Collections.IEnumerable en)) return l;
            foreach (var x in en)
            {
                var p = x as Dictionary<string, object>;
                if (p == null) continue;
                string code = Normaliser(Json.Texte(p, "code")), nom = NomPropre(Json.Texte(p, "nom"));
                if (Decoder(code) == null || nom == "") continue;   // rien d'illisible ni d'inattendu n'est montré
                l.Add(new PresetPartage { Code = code, Nom = nom, Jeu = jeu, Imports = (int)Math.Max(0, Math.Min(int.MaxValue, Json.Long(p, "imports"))) });
                if (l.Count >= 20) break;
            }
            return l.OrderByDescending(p => p.Imports).ToList();
        }

        /// <summary>Publie ce réglage dans le classement du jeu. "" si c'est fait, sinon le message à montrer.</summary>
        public static string Publier(string code, string jeu, string nom)
        {
            code = Normaliser(code); nom = NomPropre(nom);
            if (Decoder(code) == null) return "Ce code n'est pas valable.";
            if (!CleJeu.IsMatch(jeu ?? "")) return "Choisis d'abord le jeu.";
            if (nom == "") return "Donne un nom à ton réglage (3 à 32 lettres ou chiffres).";
            if (Service == "") return "Le classement n'est pas disponible dans cette version.";
            int st;
            string corps = Json.Ecrire(new Dictionary<string, object> { { "code", code }, { "jeu", jeu }, { "nom", nom } });
            Envoyer("POST", Service, corps, out st);
            if (st == 200 || st == 201) return "";
            if (st == 429) return "Trop de réglages publiés aujourd'hui depuis cette connexion : réessaie demain.";
            if (st == 409) return "Ce réglage est déjà dans le classement de ce jeu.";
            return "Le classement ne répond pas pour le moment (code " + st + ").";
        }

        /// <summary>Compte un import (une voix pour ce réglage) ; sans conséquence si le service ne répond pas.</summary>
        public static void CompterImport(string code, string jeu)
        {
            code = Normaliser(code);
            if (Service == "" || Decoder(code) == null || !CleJeu.IsMatch(jeu ?? "")) return;
            try { int st; Envoyer("POST", Service + "/import", Json.Ecrire(new Dictionary<string, object> { { "code", code }, { "jeu", jeu } }), out st); } catch { }
        }
    }
}
