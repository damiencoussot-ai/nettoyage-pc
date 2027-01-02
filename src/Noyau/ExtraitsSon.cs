// Velox 5.38 - réglage automatique : les extraits du son du jeu sur lesquels les réglages sont comparés.
// Pendant une partie avec « Pas boostés », le moteur garde de temps en temps 20 secondes du son qu'il reçoit, avant tout
// traitement et avec toutes ses voies. Ils restent sur le PC du joueur, et sont effacés dès que la mesure est faite.
//
// Le fil du son ne fait que recopier son paquet dans un tampon déjà prêt : la mémoire, le tri et le disque sont pour un autre
// fil. Rien n'est gardé si le réglage automatique est éteint, ou si ce jeu a déjà son résultat.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace NettoyagePC
{
    internal static class ExtraitsSon
    {
        /// <summary>Durée d'un extrait, et nombre d'extraits : à partir de Min on peut comparer, au-delà de Max on n'en garde plus.</summary>
        public const int Secondes = 20, Min = 6, Max = 8;
        public static string Dossier { get { return Path.Combine(Chemins.Local, "extraits-son"); } }

        public static List<string> Lister(string jeu)
        {
            try { return Directory.Exists(Dossier) ? Directory.GetFiles(Dossier, jeu + "-*.wav").OrderBy(x => x, StringComparer.Ordinal).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        /// <summary>Jeux qui ont des extraits.</summary>
        public static List<string> Jeux()
        {
            try { return Directory.Exists(Dossier) ? Directory.GetFiles(Dossier, "*.wav").Select(f => Path.GetFileName(f).Split('-')[0]).Distinct().ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        public static void Ecrire(string jeu, DateTime quand, ExtraitSon x)
        {
            Directory.CreateDirectory(Dossier);
            string f = Path.Combine(Dossier, jeu + "-" + quand.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)), temp = f + ".tmp";
            try { MemoireReecoute.EcrireWav(temp, x.Son, x.Canaux, x.Frequence); File.Move(temp, f + ".wav", true); }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }

        /// <summary>Relit un extrait ; null s'il est illisible.</summary>
        public static ExtraitSon Lire(string fichier)
        {
            try
            {
                var o = File.ReadAllBytes(fichier);
                if (o.Length < 48 || BitConverter.ToInt16(o, 34) != 16) return null;
                int c = BitConverter.ToInt16(o, 22), fe = BitConverter.ToInt32(o, 24);
                if (c < 1 || c > 16 || fe < 8000 || fe > 384000) return null;
                var t = new float[(o.Length - 44) / 2 / c * c];
                for (int i = 0; i < t.Length; i++) t[i] = BitConverter.ToInt16(o, 44 + 2 * i) / 32768f;
                return new ExtraitSon { Son = t, Canaux = c, Frequence = fe };
            }
            catch { return null; }
        }

        /// <summary>Efface les extraits d'un jeu (tous si null).</summary>
        public static void Effacer(string jeu)
        {
            try { if (Directory.Exists(Dossier)) foreach (var f in Directory.GetFiles(Dossier, jeu == null ? "*" : jeu + "-*")) { try { File.Delete(f); } catch { } } } catch { }
        }

        /// <summary>Assez de sons brefs pour servir ? (menu, chargement, silence, combat sans pause : non)</summary>
        public static bool Utile(ExtraitSon x)
        {
            bool[] t; double fort;
            return EssaiSon.SonsBrefs(EssaiSon.Niveaux(x.Son, x.Canaux, x.Frequence, 0, out t), out fort).Count >= 3;
        }
    }

    /// <summary>Dans le moteur : prend les extraits.</summary>
    internal sealed class PreneurExtraits
    {
        /// <summary>Premier extrait après deux minutes de jeu (menus, chargement), puis un toutes les deux minutes et demie.</summary>
        internal const int PremierMs = 120000, EntreMs = 150000;

        private sealed class Tampon { public float[] Son; public int Canaux, Frequence, Rempli; public volatile bool Plein; public string Jeu; }

        private volatile Tampon tampon;
        private volatile bool actif, fin; private volatile string jeu = ""; private volatile int canaux = 2, frequence = 48000;
        private readonly Func<long> horloge; private readonly Func<string, bool> voulu; private readonly Thread fil;
        private string jeuVu = ""; private long prochain; private long relu = long.MinValue / 2; private bool veut;

        public PreneurExtraits(Func<long> heure = null, Func<string, bool> veutCeJeu = null)
        {
            horloge = heure ?? (() => Environment.TickCount64); voulu = veutCeJeu ?? ReglageAuto.VeutDesExtraits;
            if (heure != null) return;   // (essais) tours faits à la main
            fil = new Thread(() => { while (!fin) { try { Tour(); } catch (Exception ex) { tampon = null; prochain = horloge() + EntreMs; JournalDemarrage.Erreur("extraits du son", ex); } Thread.Sleep(1000); } })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Velox extraits du son" };
            fil.Start();
        }

        /// <summary>(fil du son) Ce qui est en service : simples affectations.</summary>
        public void Suivre(bool allume, string jeuCle, int voies, int fe) { jeu = jeuCle ?? ""; canaux = voies; frequence = fe; actif = allume && jeu != ""; }

        /// <summary>(fil du son) Recopie ce paquet, si un extrait est en cours.</summary>
        public void Garder(float[] t, int images, int voies, int fe)
        {
            var a = tampon;
            if (a == null || a.Plein || a.Canaux != voies || a.Frequence != fe) return;
            int n = Math.Min(images * voies, a.Son.Length - a.Rempli);
            Array.Copy(t, 0, a.Son, a.Rempli, n);
            if ((a.Rempli += n) >= a.Son.Length) a.Plein = true;
        }

        /// <summary>Un tour (toutes les secondes) : préparer un extrait, ou écrire celui qui est plein. Vrai s'il en a écrit un.</summary>
        internal bool Tour()
        {
            long t = horloge(); string j = jeu;
            if (!actif || j != jeuVu) { tampon = null; jeuVu = actif ? j : ""; prochain = t + PremierMs; relu = long.MinValue / 2; return false; }
            var a = tampon;
            if (a != null)
            {
                if (a.Canaux != canaux || a.Frequence != frequence) { tampon = null; return false; }
                if (!a.Plein) return false;
                tampon = null; prochain = t + EntreMs;
                var x = new ExtraitSon { Son = a.Son, Canaux = a.Canaux, Frequence = a.Frequence };
                if (!voulu(a.Jeu) || !ExtraitsSon.Utile(x)) return false;
                ExtraitsSon.Ecrire(a.Jeu, DateTime.Now, x);
                return true;
            }
            if (t < prochain) return false;
            if (t - relu >= 30000) { relu = t; veut = voulu(j); }
            if (veut) tampon = new Tampon { Son = new float[ExtraitsSon.Secondes * frequence * canaux], Canaux = canaux, Frequence = frequence, Jeu = j };
            return false;
        }

        public void Arreter() { fin = true; tampon = null; }
    }
}
