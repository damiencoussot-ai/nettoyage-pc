// Velox - singulier et pluriel : « {0} jeu(x) installé(s) » s'affiche « 1 jeu installé » ou « 5 jeux installés ».
// Les textes et les traductions gardent leurs marques entre parenthèses : (s), (x), (aux), (es), (ies), (n), et « vez/veces ».
// Chaque marque suit le nombre écrit juste avant elle (ou, s'il n'y en a pas, le premier qui vient après).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal static class Pluriels
    {
        private const string Marques = @"(?<=\p{L})\((?<m>s|x|aux|es|ies|n)\)|(?<m>vez/veces)";
        private static readonly Regex Modele = new Regex(@"\{(?<v>\d+)[^{}]*\}|" + Marques, RegexOptions.CultureInvariant);
        private static readonly Regex Fini = new Regex(@"(?<![\p{L}\d])(?<n>\d+(?:[ \u00A0\u202F]\d{3})*(?:[.,]\d+)?)|" + Marques, RegexOptions.CultureInvariant);

        /// <summary>Au singulier, le verbe et les reprises (« les », « leur ») suivent aussi.</summary>
        private static readonly string[] Singuliers =
        {
            // français
            "application ont planté ou se sont figées", "application a planté ou s'est figée",
            "application qui plantent", "application qui plante",
            "erreur en 3 mois. Elles viennent", "erreur en 3 mois. Elle vient",
            "autre jeu avec leur réglage : ouvre Velox Sync pour les voir", "autre jeu avec son réglage : ouvre Velox Sync pour le voir",
            "chose peuvent être améliorées", "chose peut être améliorée",
            "application peuvent être mises", "application peut être mise",
            "fichier vont aller", "fichier va aller",
            "(restaurables depuis", "(restaurable depuis",
            ". Restaurables depuis", ". Restaurable depuis",
            "Sélectionne-en pour les ouvrir ou les mettre à la corbeille (récupérables)", "Sélectionne-le pour l'ouvrir ou le mettre à la corbeille (récupérable)",
            "programme se lancent", "programme se lance",
            "programme seraient désactivés", "programme serait désactivé",
            "programme ne se lanceront plus au démarrage (recoche-les", "programme ne se lancera plus au démarrage (recoche-le",
            "programme au démarrage peuvent attendre que tu les ouvres. Les désactiver", "programme au démarrage peut attendre que tu l'ouvres. Le désactiver",
            "photo iraient", "photo irait",
            "photo mises", "photo mise",
            "raté marqués", "raté marqué",
            "autre groupe, traités", "autre groupe, traité",
            "réseau. Tous sont connus", "réseau. Il est connu",
            // anglais
            "error in 3 months. They come", "error in 3 months. It comes",
            "game with their own setting: open Velox Sync to see them", "game with its own setting: open Velox Sync to see it",
            "Select some to open them or move them", "Select it to open it or move it",
            "program start with", "program starts with",
            "(tick them again", "(tick it again",
            "program can wait until you open them. Turning them off", "program can wait until you open it. Turning it off",
            "network. All are known", "network. It is known",
            // espagnol
            "aplicación se cerraron o se bloquearon", "aplicación se cerró o se bloqueó",
            "aplicación que se cierran", "aplicación que se cierra",
            "error en 3 meses. Vienen", "error en 3 meses. Viene",
            "cosa se pueden", "cosa se puede",
            "archivo irán", "archivo irá",
            "(restaurables desde", "(restaurable desde",
            ". Restaurables desde", ". Restaurable desde",
            "Selecciona algunos para abrirlos o mandarlos a la papelera (recuperables)", "Selecciónalo para abrirlo o mandarlo a la papelera (recuperable)",
            "programa se inician", "programa se inicia",
            "se desactivarían {0} programa", "se desactivaría {0} programa",
            "programa ya no se iniciarán con Windows (vuelve a marcarlos", "programa ya no se iniciará con Windows (vuelve a marcarlo",
            "programa al inicio pueden esperar a que los abras. Desactivarlos", "programa al inicio puede esperar a que lo abras. Desactivarlo",
            "foto irían", "foto iría",
            "foto movidas", "foto movida",
            "red. Todos son conocidos", "red. Es conocido",
            "elemento enviados", "elemento enviado",
            "te quedan {0} día", "te queda {0} día",
            "unos {0} año", "alrededor de {0} año",
            "oído marcados", "oído marcado",
            "grupo más, tratados", "grupo más, tratado",
        };

        /// <summary>Accorde un modèle (« {0} jeu(x) ») d'après ses valeurs, avant string.Format.</summary>
        public static string Accorder(string modele, object[] valeurs)
        {
            if (valeurs == null) return modele;
            return Faire(modele, Modele, m =>
            {
                int i;
                return int.TryParse(m.Groups["v"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out i) && i < valeurs.Length ? Nombre(valeurs[i]) : null;
            }, valeurs);
        }

        /// <summary>Accorde un texte déjà rempli (« 5 jeu(x) »), d'après les nombres qui y sont écrits.</summary>
        public static string Accorder(string texte) { return Faire(texte, Fini, m => Nombre(m.Groups["n"].Value), null); }

        private static string Faire(string texte, Regex r, Func<Match, double?> nombre, object[] valeurs)
        {
            if (string.IsNullOrEmpty(texte) || (texte.IndexOf('(') < 0 && texte.IndexOf("vez/veces", StringComparison.Ordinal) < 0)) return texte;
            var trouves = r.Matches(texte);
            var marques = new List<KeyValuePair<Match, double?>>();
            double? dernier = null, premier = null;
            foreach (Match m in trouves)
            {
                if (m.Groups["m"].Success) { marques.Add(new KeyValuePair<Match, double?>(m, dernier)); continue; }
                var n = nombre(m);
                if (n == null) continue;
                dernier = n;
                if (premier == null) premier = n;
            }
            if (marques.Count == 0) return texte;
            var s = new StringBuilder();
            int ici = 0; bool singulier = false;
            foreach (var k in marques)
            {
                var m = k.Key; var n = k.Value ?? premier;
                // aucun nombre : une liste de noms (« Logiciel(s) ouvert(s) : A, B ») est au pluriel dès le deuxième
                bool un = n != null ? Un(n.Value) : !PlusieursNoms(valeurs);
                string marque = m.Groups["m"].Value;
                s.Append(texte, ici, m.Index - ici);
                ici = m.Index + m.Length;
                if (marque == "vez/veces") s.Append(un ? "vez" : "veces");
                else if (un) singulier = true;
                else Mettre(s, marque);
            }
            s.Append(texte, ici, texte.Length - ici);
            string f = s.ToString();
            if (singulier) for (int i = 0; i + 1 < Singuliers.Length; i += 2) f = f.Replace(Singuliers[i], Singuliers[i + 1]);
            return f;
        }

        private static void Mettre(StringBuilder s, string marque)
        {
            int f = s.Length - 1;
            if (marque == "aux" && f >= 1 && s[f] == 'l' && s[f - 1] == 'a') s.Length -= 2;         // brutal -> brutaux
            else if (marque == "ies" && f >= 0 && s[f] == 'y') s.Length -= 1;                      // copy -> copies
            else if (marque == "es" && f >= 1 && s[f] == 'n' && s[f - 1] == 'ó') s[f - 1] = 'o';   // misión -> misiones
            s.Append(marque);
        }

        /// <summary>En français, 0, 1 et 1,5 sont au singulier ; en anglais et en espagnol, 1 seulement.</summary>
        private static bool Un(double n) { n = Math.Abs(n); return Langue.Code == "fr" ? n < 2 : n == 1; }

        private static bool PlusieursNoms(object[] valeurs)
        {
            if (valeurs != null) foreach (var v in valeurs) if (v is string && ((string)v).Contains(", ")) return true;
            return false;
        }

        private static double? Nombre(object v)
        {
            if (v == null) return null;
            var t = v as string;
            if (t == null)
            {
                if (v is bool || v is char || v is DateTime || !(v is IConvertible)) return null;
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return null; }
            }
            double d;
            t = Regex.Replace(t, @"[\s\u00A0\u202F]", "").Replace(',', '.');
            return Regex.IsMatch(t, @"^\d+(\.\d+)?$") && double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out d) ? d : (double?)null;
        }
    }
}
