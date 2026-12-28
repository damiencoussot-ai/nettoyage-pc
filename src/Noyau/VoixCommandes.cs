// Velox 6.0 - « Velox te parle » : ce que veut dire une phrase dite à la voix (ou écrite).
// Aucune intelligence artificielle ici : des règles fixes, donc la même phrase donne toujours la même action, sans Internet
// et en moins d'une milliseconde. La reconnaissance se trompe sur des lettres (« sacade », « remet », « Vlox ») : les règles
// travaillent sur des débuts de mots, sans accents, et le nom « Velox » est reconnu à deux lettres près.
// Sans interface ni Windows : essayé dans tests/Velox.Tests/VoixEssais.cs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace NettoyagePC
{
    internal enum IntentionVoix
    {
        Inconnu, Pas, Saccade, Muet, Gresille, Temperature, Fps, Ping, PasPlusFort, PasMoinsFort, PasAllumer, PasCouper, Annuler, Silence, Bonjour
    }

    internal static class VoixCommandes
    {
        /// <summary>Une règle : tous les groupes doivent être présents ; un groupe est présent si l'un de ses débuts de mots l'est.
        /// « =mot » : le mot exact ; « deux mots » : les deux à la suite.</summary>
        private sealed class Regle
        {
            public IntentionVoix Sens; public string[][] Groupes;
            public Regle(IntentionVoix s, params string[] groupes) { Sens = s; Groupes = groupes.Select(g => g.Split('|')).ToArray(); }
        }

        private const string LesPas = "=pas|pabou|pavou|pawbo|pattes bou|=footstep|=footsteps|=steps|=pasos|boost|=ennemi|=ennemis|=enemies|=enemigos";

        // l'ordre compte : la première règle vraie gagne, de la plus précise à la plus large
        private static readonly Regle[] Regles =
        {
            new Regle(IntentionVoix.Annuler, "annul|comme avant|en arriere|remet comme|=undo|go back|como antes|deshaz|deshacer|cancela"),
            new Regle(IntentionVoix.Silence, "tais toi|=silence|=chut|je me tais|laisse moi|be quiet|shut up|callate|=silencio"),
            new Regle(IntentionVoix.Temperature, "temperat|=degre|=degres|chauff|=chaud|=chaude|=hot|=calor|calient|overheat"),
            new Regle(IntentionVoix.Ping, "=ping|latenc"),
            new Regle(IntentionVoix.Fps, "combien|=quel|=quels|=quelle|=how|cuantos|donne", "=fps|=ps|=images|=frames|=ips|f postes"),
            // « je n'entends plus rien » avant « j'entends mal les pas »
            new Regle(IntentionVoix.Muet, "plus de son|plus aucun son|pas de son|aucun son|plus rien|entends rien|=muet|no sound|no audio|hear nothing|hear anything|sin sonido|no hay sonido|oigo nada"),
            new Regle(IntentionVoix.Gresille, "gresil|gressil|crepit|=tic|craqu|crackl|=son|=sound|=sonido", "gresil|gressil|crepit|=tic|craqu|crackl|saccad|sacad|se coupe|hach|se corta"),
            new Regle(IntentionVoix.PasCouper, "coup|etein|eteign|desactiv|=arrete|turn off|disable|apaga", LesPas),
            new Regle(IntentionVoix.PasMoinsFort, "moins fort|trop fort|baiss|quieter|lower|too loud|menos fuerte|=baja", LesPas),
            new Regle(IntentionVoix.PasPlusFort, "plus fort|mont|augment|louder|raise|mas fuerte|=sube", LesPas),
            new Regle(IntentionVoix.PasAllumer, "allum|activ|=mets|=lance|turn on|enable|enciend", LesPas),
            new Regle(IntentionVoix.Saccade, "sacc|saca|s acca|sa cade|=ram|=rame|=ramer|=lag|=lague|=laggue|=lags|laggy|=lent|=lente|ralent|=freeze|freez|=fps|fluid|=bloque|stutter|=slow|=lento|=tirones|trabado"),
            new Regle(IntentionVoix.Pas, "entend|=hear|=oigo|=oir|=ecoute|derriere|behind|detras", LesPas),
            new Regle(IntentionVoix.Pas, "=pas", "=mal|=rien|=fort|=faible|=faibles"),
            new Regle(IntentionVoix.Bonjour, "bonjour|=salut|bonsoir|=hello|=hola|aide moi|que peux tu|tu peux faire|tu sais faire|help me|what can you"),
        };

        /// <summary>Vrai si ce mot est « Velox » tel que la reconnaissance peut l'écrire (« vlox », « velux », « celox »).</summary>
        internal static bool EstLeNom(string mot)
        {
            if (string.IsNullOrEmpty(mot) || mot.Length < 4 || mot.Length > 7) return false;
            if (mot == "velox") return true;
            // il faut le son de la fin (« ox », « ux », « oks ») : « velo » ou « vieux » ne réveillent pas Velox
            bool fin = mot.EndsWith("ox", StringComparison.Ordinal) || mot.EndsWith("oxe", StringComparison.Ordinal) || mot.EndsWith("lux", StringComparison.Ordinal) || mot.EndsWith("ocs", StringComparison.Ordinal) || mot.EndsWith("oks", StringComparison.Ordinal);
            return fin && mot.Contains("l") && Distance(mot, "velox") <= 2;
        }

        internal static int Distance(string a, string b)
        {
            var d = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) d[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int diag = d[0]; d[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int haut = d[j];
                    d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), diag + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diag = haut;
                }
            }
            return d[b.Length];
        }

        private static string[] Mots(string texte) { return Depannage.Normaliser(texte).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }

        /// <summary>La phrase s'adresse à Velox : son nom est l'un des trois premiers mots (« hé Velox », « ok Velox »).
        /// « reste » : la phrase sans le nom et ce qui le précède.</summary>
        public static bool Appelle(string texte, out string reste)
        {
            var m = Mots(texte);
            for (int i = 0; i < Math.Min(3, m.Length); i++)
                if (EstLeNom(m[i])) { reste = string.Join(" ", m.Skip(i + 1)); return true; }
            reste = string.Join(" ", m);
            return false;
        }

        public static IntentionVoix Comprendre(string texte)
        {
            string reste; bool nom = Appelle(texte, out reste);
            if (reste == "") return nom ? IntentionVoix.Bonjour : IntentionVoix.Inconnu;
            var mots = reste.Split(' ');
            string phrase = " " + reste + " ";
            foreach (var r in Regles)
                if (r.Groupes.All(g => g.Any(x => Present(x, mots, phrase)))) return r.Sens;
            return IntentionVoix.Inconnu;
        }

        private static bool Present(string motif, string[] mots, string phrase)
        {
            if (motif[0] == '=') { string m = motif.Substring(1); return mots.Contains(m); }
            if (motif.IndexOf(' ') >= 0) return phrase.Contains(" " + motif);
            return mots.Any(x => x.StartsWith(motif, StringComparison.Ordinal));
        }
    }
}
