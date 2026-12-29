// Velox - son 3D pour casque. En 5.1 ou 7.1, chaque voie du jeu reçoit le son qu'elle aurait en arrivant de sa place autour de
// la tête (devant, côté, derrière), au lieu d'être additionnée à gauche ou à droite : un pas derrière à gauche ne sonne plus
// comme un pas devant à gauche. Se place après « Pas boostés » : les pas sont remontés voie par voie, puis placés.
//
// Mesures de têtes (réponses de 384 points à 48 kHz, une oreille mesurée et l'autre en miroir pour que la face reste au milieu,
// timbre moyen corrigé) :
// - profil 1 : tête artificielle KEMAR, © 1994 MIT Media Laboratory (Bill Gardner et Keith Martin), libre d'usage si les auteurs
//   sont cités ;
// - profil 2 : sujet 1008 de la base LISTEN (IRCAM, 2002), publique et libre d'usage ;
// - accentué : profil 1, avec la différence entre devant et derrière grossie (deux fois au plus).
// Même volume moyen que ReunirStereo pour des pas venant de tous les côtés (mesuré le 29/12/2026).
using System;
using System.Numerics;

namespace NettoyagePC
{
    internal sealed class Son3D
    {
        /// <summary>Choix : 0 coupé, 1 et 2 les profils, 3 le profil accentué.</summary>
        public const int Coupe = 0, Profil1 = 1, Profil2 = 2, Accentue = 3, Dernier = 3;
        public static readonly string[] Noms = { "Coupé", "Profil 1", "Profil 2", "Accentué" };
        /// <summary>Peut agir : 5.1 ou 7.1 (en stéréo, l'arrière est déjà perdu).</summary>
        public static bool Possible(int canaux) { return canaux == 6 || canaux == 8; }

        private const int Points = 384, FeTable = 48000, FonduMs = 30;
        /// <summary>Filtres d'un profil : la face, puis avant, côté et arrière. Les deux oreilles sont en miroir : une paire est filtrée
        /// en somme (gauche + droite) et en différence (gauche − droite), soit deux calculs au lieu de quatre.</summary>
        private readonly float[][][] filtres = new float[Dernier + 1][][];
        private readonly int canaux, fe, longueur;
        private readonly float[][] passe;        // derniers sons (centre, somme et différence de chaque paire), puis le paquet en cours
        private readonly int[] silence;          // images muettes d'affilée : une voie vide ne coûte rien
        private int actuel, cible;               // profil entendu, profil demandé
        private float part;                      // fondu du profil entendu vers le profil demandé (0 à 1)
        private float[] a = new float[0], b = new float[0], bande = new float[0];

        public Son3D(int canaux, int fe)
        {
            if (!Possible(canaux)) throw new ArgumentException("5.1 ou 7.1 seulement");
            this.canaux = canaux; this.fe = fe; longueur = Math.Max(16, (int)Math.Ceiling(Points * (double)fe / FeTable));
            passe = new float[canaux][]; silence = new int[canaux];
            for (int c = 0; c < canaux; c++) { passe[c] = new float[longueur - 1]; silence[c] = longueur; }
            for (int p = Profil1; p <= Dernier; p++) filtres[p] = Charger(p);
        }

        /// <summary>Le son 3D est entendu, ou en train de partir ou d'arriver ; sinon ReunirStereo suffit.</summary>
        public bool Agit { get { return actuel != Coupe || cible != Coupe; } }

        /// <summary>Change de profil : le son glisse en 30 ms, sans claquement. Un fondu en cours se termine d'abord ; le moteur
        /// redemande le choix à chaque paquet.</summary>
        public void Choisir(int profil)
        {
            if (cible != actuel) return;
            cible = Math.Max(Coupe, Math.Min(Dernier, profil));
        }

        /// <summary>Réunit les voies en stéréo. « gain » : limiteur partagé avec ReunirStereo.</summary>
        public void Traiter(float[] src, int images, float[] dst, ref float gain)
        {
            int n = images, h = longueur - 1;
            if (a.Length < 2 * n) { a = new float[2 * n]; b = new float[2 * n]; }
            if (bande.Length < n) bande = new float[n];
            for (int c = 0; c < canaux; c++)
            {
                if (c == 3) continue;   // caisson : laissé de côté, comme dans ReunirStereo
                if (passe[c].Length < h + n) Array.Resize(ref passe[c], h + n);
                var x = passe[c]; bool muet = true;
                if (c == 2) for (int i = 0, k = c; i < n; i++, k += canaux) { float v = src[k]; x[h + i] = v; if (v != 0) muet = false; }
                else
                {
                    int g = c & ~1, d = g + 1; float signe = c == g ? 1 : -1;
                    for (int i = 0, k = 0; i < n; i++, k += canaux) { float v = src[k + g] + signe * src[k + d]; x[h + i] = v; if (v != 0) muet = false; }
                }
                silence[c] = muet ? Math.Min(silence[c] + n, 1 << 28) : 0;
            }
            Melanger(actuel, src, n, a);
            if (cible != actuel)
            {
                Melanger(cible, src, n, b);
                float pas = 1000f / (FonduMs * (float)fe);
                for (int i = 0; i < n; i++)
                {
                    part = Math.Min(1, part + pas);
                    a[2 * i] += (b[2 * i] - a[2 * i]) * part; a[2 * i + 1] += (b[2 * i + 1] - a[2 * i + 1]) * part;
                }
                if (part >= 1) { actuel = cible; part = 0; }
            }
            for (int c = 0; c < canaux; c++) if (c != 3) Array.Copy(passe[c], n, passe[c], 0, h);
            // éteint : le passé ne doit pas ressortir au prochain allumage
            if (!Agit) for (int c = 0; c < canaux; c++) { Array.Clear(passe[c], 0, passe[c].Length); silence[c] = longueur; }
            MoteurSon.Limiter(a, n, dst, fe, ref gain);
        }

        private void Melanger(int profil, float[] src, int n, float[] r)
        {
            if (profil == Coupe) { for (int i = 0; i < n; i++) MoteurSon.SommeStereo(src, i * canaux, canaux, out r[2 * i], out r[2 * i + 1]); return; }
            Array.Clear(r, 0, 2 * n);
            var f = filtres[profil];
            if (Filtrer(2, f[0], n)) for (int i = 0; i < n; i++) { r[2 * i] += bande[i]; r[2 * i + 1] += bande[i]; }
            // paires gauche / droite dans l'ordre de Windows : 0-1 avant, 4-5 arrière, 6-7 côtés
            for (int c = 0; c < canaux; c += 2)
            {
                if (c == 2) continue;
                int place = c == 0 ? 1 : c == 4 ? 5 : 3;
                if (Filtrer(c, f[place], n)) for (int i = 0; i < n; i++) { r[2 * i] += bande[i]; r[2 * i + 1] += bande[i]; }
                if (Filtrer(c + 1, f[place + 1], n)) for (int i = 0; i < n; i++) { r[2 * i] += bande[i]; r[2 * i + 1] -= bande[i]; }
            }
        }

        /// <summary>Une voie dans un filtre (rangé à l'envers : un simple produit) ; faux si la voie est muette.</summary>
        private bool Filtrer(int c, float[] f, int n)
        {
            if (silence[c] >= longueur - 1 + n) return false;
            var x = passe[c]; int l = f.Length, w = Vector<float>.Count, fin = l - l % w, fin4 = l - l % (4 * w);
            for (int i = 0; i < n; i++)
            {
                // quatre sommes à la fois : le processeur n'attend pas le résultat de la précédente
                Vector<float> s = Vector<float>.Zero, s1 = s, s2 = s, s3 = s; int k = 0;
                for (; k < fin4; k += 4 * w)
                {
                    s += new Vector<float>(f, k) * new Vector<float>(x, i + k); s1 += new Vector<float>(f, k + w) * new Vector<float>(x, i + k + w);
                    s2 += new Vector<float>(f, k + 2 * w) * new Vector<float>(x, i + k + 2 * w); s3 += new Vector<float>(f, k + 3 * w) * new Vector<float>(x, i + k + 3 * w);
                }
                s += s1 + s2 + s3;
                for (; k < fin; k += w) s += new Vector<float>(f, k) * new Vector<float>(x, i + k);
                float v = Vector.Dot(s, Vector<float>.One);
                for (; k < l; k++) v += f[k] * x[i + k];
                bande[i] = v;
            }
            return true;
        }

        private float[][] Charger(int profil)
        {
            var o = Convert.FromBase64String(Tables[profil - 1]); var r = new float[7][];
            for (int j = 0; j < 7; j++)
            {
                var h = new double[Points]; for (int i = 0; i < Points; i++) h[i] = BitConverter.ToInt16(o, 2 * (j * Points + i)) / 32767.0 * 4;
                r[j] = new float[longueur];
                for (int i = 0; i < longueur; i++) r[j][longueur - 1 - i] = (float)(fe == FeTable ? h[i] : Lire(h, i * (double)FeTable / fe) * FeTable / fe);
            }
            for (int j = 1; j < 7; j += 2) for (int i = 0; i < longueur; i++) { float m = r[j][i], o2 = r[j + 1][i]; r[j][i] = (m + o2) / 2; r[j + 1][i] = (m - o2) / 2; }
            return r;
        }

        /// <summary>Le filtre entre deux points (sinus cardinal fenêtré), pour un casque qui n'est pas à 48 kHz.</summary>
        private double Lire(double[] h, double t)
        {
            double coupe = Math.Min(1, fe / (double)FeTable), s = 0; int m = (int)Math.Ceiling(16 / coupe), c = (int)Math.Floor(t);
            for (int k = Math.Max(0, c - m + 1); k <= Math.Min(h.Length - 1, c + m); k++)
            {
                double u = t - k, z = Math.PI * u * coupe;
                s += h[k] * coupe * (Math.Abs(z) < 1e-9 ? 1 : Math.Sin(z) / z) * (0.5 + 0.5 * Math.Cos(Math.PI * u / (m + 1)));
            }
            return s;
        }

        private static readonly string[] Tables =
        {
            "//8BAAAA//8AAAMA+v8JAPT/DQD3/wAACgDn/yEA3P8eAPD/PwISBu/8x/sBBIb8if4SCC0CKAHnCL4Hy/st+9gEqP8/94H81QGG/s/7n/+IAVT/sv6DAA0BN/9f/4UALP+Q/iEAnwBN/3L/FADM/8" +
            "n/Vf+a/ur+Nf/f/g//n/96/0H/7f9sAA4A9v86ACMA6v/6/xQA5//Q/9H/uP+w/77/1P/o/+b/7P/+/wYABwAJABUABwDx/+X/2//m/+X/0v/O/9P/3v/g/+v/9f/4/wUA///f/+D/9P/2//3/AAD3" +
            "/+//7P/t/+n/7//0/+L/0//Z/+z//f8EAAAA/v8BAPj/7f/3/wYABAD9/wEACAAEAAQACgAGAAEABgAIAAAACgAYABcAFQAVABsAHwAkACoAJgAlACkAKQAmACIAHgAYABgAGwAmADQAOQA1ACcACg" +
            "D0//T/+P///w0AGAAcACYAMgA1ACkADwDw/+X/8P/z//H///8VACIAJgAoACgAJwAhABcAEgATABAADwAWAA8AAwD///D/8P8IABAAFwAdAB4AHwD7/93/6P/v/wYAKgAmACMAKgAnACcAHAAPAAAA" +
            "8f8OADAAMQAtABMA8f/8/wYA6/8JAEMATQBnAHUATQAxABsA/v/v/+f/6f/6/xoAQQA+ABUAAwAAAP7/FAAgABQACQD9//P/8f/2//D/8/8BAPz/+/8DAP7//P/7//z/EwAxADQAJQAQAP7/+P///w" +
            "AA+//8////CAAWACAAFgAGAA4AFAATABgACwD5//L/7//3/wQABAADAAgACwAAAP3/AwD3/wAAGAAXABcAGgANAPH/7P/+/wAAAAD7//n//f/x//T/9P/w/wYADwAOAA4A///1/+3/5P/1/wkAAgD/" +
            "/wgA///7/wkACwAFAAEA///9//j/+P8BAAQA///+/wIA/v/4//3/AwABAP///v/7//j//f8AAP///////////v///wAA//8AAAAAAAD//wAAAAAAAAAAAAAAAAAA///9/wkA7/8TAO//BwAIAN3/Og" +
            "Cw/1wAr//KBAIJDfr5+MABAP3QBKYHQQC5CUwO7/+09j8AIgNK+CD5yP4N/5/9UP2pAKUAIv4k/yUBegA//qj/6P/9/QT/8wCMALH/CQAgAAAAWv9q/ef8hf71/o7+TP/y/77/3/+GAIwAKwBLAEgA" +
            "FQAOAD0APwAJAO7/2f/C/8L/4/8QADIACQDr//f/8P/z/wIADAAEAPX/4v/T//r/9f/W/8b/tf+t/7z/1v/l//v/CQD3/+P/+v8XABwAJwAVAPT/7f/s/+r/6f/z/+X/u/+p/8H/5f8DAAsABAD6/+" +
            "z/5//w/wkAFAAIAAIA//8EAAgAEQAZAAsA/v8AAAoAGQAuADQAKAAfAB0AIQAvADkANgAuACgAJAAfACAAJwAqACsAKQAeABoAHQAiACwANgA8AEUAQAAkAAMA7//k/+H/8P8IABsALgA3ADcALwAV" +
            "APD/2//l//P/9f/7/wkAGgAwADkAMQAoACAAFwAQAAwABwAPABoADAAIAAcA9P/+/wgACgAbABsADADo/97/BAAMACgASAAsAC4AOgAqABwA5f/O/+T/5/8uAGcARAA5ACcA///r/9P/6f8cACsAPQ" +
            "BbAGgAZABEABIA9v/l/+L/9f8EAB8ARgBMADAAEwAIAAUAFAAfAAoA6v/h/+7/+v8MABoACwD+////+P/q/+7/8v/z/wgACQD2/xEAKwARAAQAAADu//v/CQD///j/9P8EABkAGQAQAAUABwATABYA" +
            "EgAOAAUA9v/y/wYACgAAAAYABgAFAAoAAgD7//z/AwARABgAGQAVAA4A/v/q//P/BQD4//P//f/+//H/4v/z/wEAAwANABIACQD2/+//7f/n//D/BAALAPn/+f8IAP//+/8JAAsAAQD//wMA/f/2//" +
            "7/AwD8//b/9//8/wAAAgADAP7/+f/6//v//P/7//z//v/+/wAAAQD+//3//v///wAAAAD/////AAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAEA//8AAAAA/v8FAPn/CQD4" +
            "/wQAAAAAAAYAWQCGAjEBs/2YAIsAIv7GAeUC9wCaAhkFjQII/v3/EAJ//s38WP88AHb+U/7L/wsAX/9j/zoAJgCn/xsAMQCE/5T/JwDv/5j/0P/i/9L/u/9n/z3/bf9k/zH/V/+N/27/Wf+F/5j/i/" +
            "+r/9T/z//L/9v/2P/F/77/v/+9/8b/4/8EABEACwAJAAwACAAEAAgABAD5//H/6P/k/+X/4f/d/9n/2v/b/+D/6f/u//j//v/1/+3/7//w//D/9P/2//L/7//u/+r/6v/w/+//5//i/+j/7f/u//D/" +
            "8v/3//v/+v/7/wAAAAD7//b/9//4//j//v8FAAYABAAGAAcACAAQABUAFQAWABkAHgAgACEAHAATABAAEAATABkAIwArADEAKwAZAAoAAgD+//v/9P/z//v/CgAbACsAMAAjABAABgAFAAYAAwD//w" +
            "MAEwAiACMAIgAmACcAIgAbABUAEgARABAAEQAVAA4AAwABAPv//P/8//f//v8DAAoAEQAJAP3/9/8AAAYABgAVACIAKwAyADMAOgAoAA8AEAD6//r/IwAVAAcAKAAvAB0ADwAWABkAFAA0AEsAPwA2" +
            "ACwAEAD2/+v/4//h/+z/CwAqACcAHgAiAB4AFgAUABIABwD/////AgD///b//v////P///8RABQAFgAQAAkAFAAjAC0ALgAXAP3///8KAA0AAwD3//3/DQAfACAAEQANAAkAAwANAA4ABAAAAPv/+P" +
            "/8//n/+//+//3/DAASAAQA+////wIACAATABIACwAIAAYA/f/4/wIABQAJAA0ACQAEAPT/9f/7/+z/9P8PABEAAQD+//n/5v/s/wEACAAOAA8ACQABAAEACQAAAPj/BQAHAPj/9v8DAAYA/f8AAAYA" +
            "+v/3/wIAAwD5//r/AQD+//r///8CAP3//v8BAAAA/v8AAAEAAAD//wAAAAAAAAAAAAAAAAAAAADk/zMAtf9YAKr/NgDe//cByA2y/ufrOAA7C1QBjP/PDV4Pa/iX9z0I+QZO/dL7sv5y+6L8eAEV/+" +
            "b6Pvvx/1oAG/1j/7YBRADG/iT/6v9z/iX+bP73/sr/1v5v/hr/hf+A/5b/QgCh/yH/jv++/9n/dAC3ABwAsf/6/2cAZgAcAMz/i/9i/1P/u/8VABkA+v/T/wEAKQBCAGEAZQBEABEA6P/V/97//v8I" +
            "ANz/sf++/93/6//7/yQAGwD4/+//4P/n/w8AJgARAPP/0f/E/9X/+/8aAA4A5f+p/5P/yP8FAB8ACADt/83/vf/h/xIAKQAeAPr/2v/N//D/IQAtABkABADy//n/GwA6ADwAKQAbABEAFAAwAEcAQg" +
            "AsACAAGgAbACcAMAA0ACsAIAAmADMAOAA8ADcALwApACcALgA4ADsANAAuACkAGwAUAB4AIgAVAAgA///y/+v/8/8BAAoADgANAAwADAAIAAcADwALAPv/8//z//7/GQAsACsAIwAkACcAJgAgABoA" +
            "GQALAAEABQAFABgAFwDt/9b/5v///x8AOgA3ADwAUABFABUA2f/K//n/IwA6ADwAFwAQACwAIwAWACQAOAAnAP//DQAsAB4AEQALAPP/+v85AFQAPQAjAAYA9f/u//3/JQAnABgAGgD5/+H//P8CAA" +
            "YAGQARAA0ADQAEAAIA9P/q//b///8OABAAAQALAAMA7/8IAAwA9v///wYACwAbABMA9//r//P/+f/w/+r/8f8AABAACAD7/wEABwALAA4ACwAMAA0ABQD+/wIABQAEAAcA/P/1/wcABQD4/wYACQAE" +
            "AAcACwANAA0ADAAFAPn/9/8AAPv/8v/4/wMAAwDy//H//v/5//H/7f/t//X/+P////7/8v/0/wMABgD9//7/AgACAAIA/f/9////+f/1//z/AQABAAIAAgD9//n/9//2//n//f/+//v//f/+//z//f" +
            "////3//v////////8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD//wAAAAD//wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAD//wEAAgACAP7/AwAAAPz/AAAqAH8A" +
            "TQAoAMEAlgA7AKsAoABVAHcArABmAfICtQNFAowASwBSAJv/Cf8V/+3+qv7Y/hr/Mv8r/zz/bP9y/4D/rP+v/4//h/+r/6j/fv99/4f/lf+c/5H/o/+x/6r/qP+w/8b/yv/F/8v/xf/L/9j/3v/l/+" +
            "D/4P/f/9j/3v/e/9v/0v/R/+X/9f/+/wIABAAJAAgAAQD5//b/+P/1/+7/6f/i/9//4f/e/9v/3//n/+//8f/w/+//7P/u/+z/6v/p/+b/6P/q/+n/6P/i/+T/7P/y//j/+f/6//7/AQAEAAcACAAG" +
            "AAIAAQABAAIABgAIAAgACQALAA8AEQANAAkABQADAAMABAAFAAgADgAZACIAJAAbAAsA/v/2//T/9v/4//z/BAAQAB0AJgAnACMAGwAXABcAGAAYABQAEQARABEAEQAQAA8ADQALAAwADgAPAA4ACQ" +
            "AGAAQABAAEAAQACQAPABQAFgAVABQAFQAZAB0AHQAZABcAFQAWABcAGwAgACMAJgApACoAKAAjABwAFAATABQAFQAYABQADwAMAAQAAgAGAAgACwALAAwADAAJAAgABAD9//v//v8GAAwADgAOAAwA" +
            "DQAPABAAEAAOABEAHgApACcAHwAfACMAIgAdABUADAAMAA0ACwAMABEAEwAVABkAHAAXAAYA+/8BAAYABQD///z/BgAUABgAFgARAAUAAgABAP3//f/7//7/AQAEAAAA+f8NABAA/P8JABsADgD3/x" +
            "EAJwD0/+//FQAQAPP/9/8fABEA6v8DABMA9v/0/xcACwDs//z/BwDz//H/BwAKAPP/8f8SAB0A+P/0/wkA8v/1/w8AAwD8/wIAAQD+//3/AAAAAP///v/9/wAA/v/+////AAABAP///v8AAAAA//8A" +
            "AAAAAAAAAAAAAAAAAAAA//8BAP7/AgD9////CADv/xQA5/8YAOn/CQD//8cA3AVsAZn4JABjBVH+b/2vBikJbwAhAY8HcAI4/Lf+owAj/W/8zP7R/RL9bf5k/4X/sP6q/9gASP+J/kH/Wv+B/lj+3f" +
            "4M/8b/iP8R/6H/zv+a/4L/vP/G/6j//P/9/97/JQBSAAwA5P8KABsA+P/6//f/5v/k/8T/y//q//7/DQAKACAAIwAeACMAEgAAAO//6//c/8z/0f/V/73/sP/A/9P/0P/U//T/AgD//wcA+v/q//T/" +
            "DQAOAAgAAQDt/+X/5f/m/9//1v/S/9T/4//t/+n/6f/q/+b/4P/i/+3/9//3//f/9f/0//n/AwAKAAsAEQAVABQAFwAaABoAGAAaAB4AIAAoAC0AKAAmACkAKAAkACQAJgAoACcAKQAtACsAIQAaAB" +
            "kAFQASABcAIAAnACsALAAiABAA+P/s//P//P8AAAYAEAAZAB4AHQAZABQACwACAAIACwAVABwAIQAgABwAGgAUAAwABgAGAA4AGQAdABEABQD///n//f8BAP7/CwAQAPb/5v/r////JABBAEMAQABI" +
            "ADcACwD6//v/+f8RACQAHwAyAD8ANAAoACAAFQAHAA4AFgAbADgAPQAgACMAJwAJAP//BwAGAA8AHAAcABQADAASABgABQD9//r/7P/x//z/AQD/////AgD//wAA/P8HABYADwAOABsAEAAFAB0AFw" +
            "D+/w4ACAD8/wUAAgD+/wgAEQAFAAIADAAIAAgABQD9/wIAAAADAAYA/P///wYABQAKAA4ABQD7/wIAAAD7/wQA/P/1/wIAAQACAAoAAgD/////AwAEAAAAAgAAAAIAEQASAAEA/P////f/AAAOAAYA" +
            "///6//b/+v/2//b/+//5//z/BAD7//L//P8HAAoABAABAP7/9P/z//v////9/wEABQD7//j//v/+//v//P8DAP//+f/+////+v/9/wEA///9///////+////AAAAAP//AAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAA//8AAAAAAAAAAAAA//8AAAAA//8CAP3/BAD8/wMA/f8BAAQA+P8QABEApAGQAv/+vP2JAAcBeP9vAHsEDAXuAO7/rgHiAF3/p/9h/zz+qv6M/0T/+f5D/9D/1v9m/8P/NgDR/1n/fP+v" +
            "/4D/cv+p//b/JwAIAPf//P/e/8D/r/+s/5L/c/+J/43/h/+r/8j/xv+r/6v/zP/l/+f/2f/W/83/wv/R/+b/+f/5//f//P/1//T///////T/7f/q/+D/3f/i/+H/3P/Z/9r/4v/j/+T/7P/t/+v/6P" +
            "/f/9z/4f/i/+H/3//d/9//5//1/wIABQD9/+3/4f/f/+b/7f/x/+7/6//p/+v/8//8/wAAAAD7//f/+/8CAAkADAAKAAgABgAKAA8AFAAXABMADwAMAA4AEwAUABcAGgAcABsAFQAPAAsACgANAA8A" +
            "CwABAP3/BQASAB4AIQAdABUAEQARAAwA///2//r/DQAgACYAIwAiACYAKQAkABkADgAIAAUABgAFAAIAAQABAP//AAABAAMAAAD6//z//v8BAAsAFAAbACQAJAAaABEADQAUACAAKgAvACoALgA6AD" +
            "UAJAAYAA4ADAARAA8ADAANABUAIgAnACcAKQAiACQAIAARABYADgD6//z/9P/t//v/BwAUAB0AHwAhABgACAD9//j/+P/3//7/BgAHAAQABgAKAAwAHAAnAB4AHAAfABYAEgATAAsABQAJABEAGgAc" +
            "ABwAEgAEAAgAEAATAAgABAAEAAEADgASAA0ADAAIAAgAAQD/////9//4//7/AQABAAEABQAEAAMAAgACAAEABAAHAA0AEAACAAAA+//2/wsACgAEAAgAAAAEAAcA//8CAAUA///+/wcAAQD6/wAACQ" +
            "ADAP3/DAAMAP3/AwAJAPr/8f///wUACAAFAAQA/v/t//X/AQD6//z/BAABAPn//f8AAPz///8BAP///////wAAAAD//wAAAAD//wAAAAAAAAAAAAAAAAAA",
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD1/wcA8/8uAIEA4ADgAGMBWgEuAbr9ZPz6BaQCwP2eDZMGdfr0BI0CHfma+or+5gE7AIT+Lf4SABEC8QBm/+r/mADm/ub+FgEGAsMA7f/OAaMBl/5c/g" +
            "//d/1m/Vn+D/9LALz/ef9WABUBFQCy/47/0//V/3cAewArAKD/tf8JAN7/H/8+/83/+v9OAJoAAQBm/6j+AgDh/3D/BQBZ/5//kwAXADH/mP7x/vL/iP8L/xz/If+a/8n/fv+g/7L/uP8cAFIA8//D" +
            "//P/AwC1/8r/uf/C/7r/0P/n/+H/vv/W//r/4//n/+X/8//3/+3/DgDx/wkA6P8kAPr/4//s/wwA2v/1/9r/8v/f/+//8f/l/9T/BQAAAOz/4v8AAPr/6v/R/+3/4f/U/9r/7P/h/+D/4f8DAOX/7v" +
            "/u/wkA/f8aAB0AIwAHABUAHgAVAAUA7v8KAO7/9//r/+D/zv/j//T/+v/o//P/8v/6//X/8f/9//z/7/8BAA4A6f/u/+v/6P/i/+b/9f/v/9//9v/x/+//yP/k/+H/8v8EABgA9f/t/9f/FwAQABwA" +
            "CgAJAOn/EQDz/xgA0////9//FwD3/woA3P/v/9r/+P/1/9f/w//b/97/7P/o//r/7P/5////HQD5//7/6v8UAAIADQAbAAcABwATADIADAAZAAIAIgAYACIAFQAuAB0ADADa//3/6P8QAAsADwDx/9" +
            "D/8P/t/w8A8v8bAPD/BQAIAA0AEgATACkAKAAqACQAHAACAA0AMQAyADIA7v///+n/GgA9ADgAEQD1/xYAJQBGAAgALgAJABoADAAVAAsADAAdACMAFQARAAgACAAbAA0ACAAGAAIAAAD//wIA//8N" +
            "AAUA/f8HAAgABgAFAAQABQAEAAMAAwADAAMAAwACAAIAAwADAAIAAgACAAIAAgABAAEAAQABAAEAAQABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAO3/FA" +
            "Ds/1QABQFZAXABLgKMAQsBkPp/+7oMsfy1Bl0ZHfck/gALU/Wr9mz+ewDiAdr+2v0s/cYC8ADQ/mwAKf6R/2YCWgHsAScB//5c/6kB6fx1+9X+iv7C/sT/wf1u/1sADAC7ABQBCv9e//gAnACu/8f/" +
            "a//6/4EA7v/v/6z/6/5e/0EB3wBR/8b/+/9p/zL+vv4FANP/DQBRAOT/KAAaANn/of57/sr/NgCg/4D/S/+l/9v/x/+w/+X/jf/l/3YAYQDo/+P/DQDk/9z/tv+L/1L/lf+8/5D/Tv+R/9//xv+s/7" +
            "f////P/+7/7v/0//X/7/8UAAoA4P/d/wMA6//P//T/6//Y/9b/8//4/+P/6f8JAAUABQAAAA8A8f/b//7//v/0/8X//P/s/9j/wv/2/+f/1f/s/wcA7f8FAPD/KQD8/wEAHgAiAAYAFwApABwA+v8Y" +
            "AAoAAADn//f/FgDv/+n/+v/w/+H/3//+/9//7f/g//j/6v/b//v/9f/W/+D/7//9/9T/1//u//X/AgACACEA7f8LAP//HQDk/9r/4v8GAOP/FQDp/w0A0P8PAPj/HgDz/xQA/P8IAOD/GwDg/wYA0v" +
            "/6/9T/4//S/+b/xv/U/+D/9P/M/93/9//8/xEAAQAiAAoADAAZADMABQAIABAAEgAKAA8ABgAVAP3/JgAXACEA+P8kACcAHQASAB0AIQD8//v/5v/4/+v/+f8EAPT/1//y//D/GAD+/xMABAACAAgA" +
            "NwAhACIAHABAADcANwATAB4AEQAyACgALwD3/wMA8/8VACgAJgARAAUA+P8yACkALAAfAB0AGwAUAAMAGAAGAAsACgAPAP7/+f8KAB0ACgACABgACwANAP3/FAAIAAwA/v8GAAYABQAEAAMABQAFAA" +
            "UABAAFAAUABAADAAMAAwADAAIAAgACAAIAAgACAAEAAQABAAEAAQABAAEAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD9" +
            "//7//P8WAEEAaQCJAKoA6gCtAE//uP5+ArgB5//yBNUD5/85AmoCRv9v/bn+zwBPAAn/TP9G/1YAwQDW/w0AHQFHAEEATwEpAaAASv9f/80AFAAS//f+Hf8d/0L/Df8K/+X+1v87AEMApP+G/+P/+P" +
            "/R/zEAQADQ/8H/AgAYALX/F/9X//b/x//N/y8A9f8XAPP/sP9e/6j/qv9y/67/tP+J/6X/5P+5/6r/g//f/73/1P/i/3P/ov+h/6T/yv+o/3//of+N/9//wv+a/7r/vf/B/+j/6v/r/9//7v/3/xIA" +
            "3P/Y/97/9f/z/+7/5P/k/+3/+f8JAPH/8//k/wcA5v/y/9X/9f/E//P/2P/o/+v/7P/5/wQAAAD6////+v8EAPv/7v/1/+n/BADy/+b/1P8AAOD/+f/k//b//f/x/xcABgAHAAQABAANAO//+P/s//" +
            "P/9//m/wUA3v/y/+j/+v/p/wUA9f8FAOn/DQDq/wUAy//t/9X/9P/K/wQAyP8NAML/9/+x/9X/uP8LAOj/EADe/+z/zP8PAPX/IwDt/wYA///3/xMA/P8JAPn/DAD+/xUA7P/5//b/9//y/+D/2//0" +
            "/9L/AQDo//f/8v/t//f/+//5////7//s//b/DADs/wEAAQD4/xUA+v/7/wYA9P8CAAwABgAeACAAKQAVAOf/3//s/wIA9f8WAA0ABwDu//7/BgAPABAAIQACAAcAIwAGACwA6f8vAAwANAABAP7/6f" +
            "8QABMAHgDm/+3/6v/0/wMANgAWAB4ABgAOACAAJQAZAA0AEgAVAAgAGwASABcACAAXAP//GAAkAB8AJAD//x0AAAAfAO3/9f/8/xQA8P/7/wMABQADAAIABAAHAAYABAADAAMABAACAAEAAQACAAIA" +
            "AQABAAEAAgABAAEAAQABAAEAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA5f8gAMr/SACVAO8BxgEIAggBAwIT/pb1hwQqClsRQQhe/PYEv/n7+IUHpQFz/rn6APwPAQ" +
            "f/+P+Q/qcAkQD4/Ub/6P55/sr9x/9+AK//if4J/joA5wDP/vb+7v66/uf/OwDhAPr/Xv8y/yEAoP9Y/67/av9T//D/MAD//wYAh/8EAB0ACAB//9X/1P+j/4j/x/+z/7D/uf/v/7//ov+2/+H/y//l" +
            "/9P/AwC5////8v/1/5T/lP/C/7P/2//g/wkABgAcAC4ABgDN/9L/8v/Q/4b/lP+T/8L/h//D/8f/qv+H/8D/2P8YAOb/0P/C//b/5P/1/7r/rf/O/xkA7//g/97/8P/1/9f/5f/S/9f/0v/U/+D/5v" +
            "8EAPT/zf/T/wQABgDI/93/9v/z/9H/6P/n/+T/4f/4/+3/4f/S/w0A9v////L/DwD+/+b/HQDz/yEA5v8pAAsABgDy/wgACQDk/+b//f/u/9n/2P/r/9v/1P/l//3/+P/1/wMA7f/y/+b/BgD1//D/" +
            "7f/8/+P/+f/z/w4A4f/2/xQAGQAKABwAGQAiABAAMQAaABIA8v8ZAPv/+v/c/+//5P/T/9X/0f/Z/9P/7P/5/+j/1P/2/9r/8f/c/+v/9v/h//v/+f8QAN//CgDw//f/+f8eABQACwAZABEANwACAC" +
            "UADgAiAPz/FwAGABIA7/8QAAEAFQANABcA//8LAAcAHQAGAAwA9v8YAP7/BAD0/xkA6P8fAAUAMwANABsADwAcAP//DwAOAB4ACgA4AAsADgASABwAKgAAADQAFAA1ABEALwAfACYAFgA7ABgAGAAQ" +
            "ABwADAAWAP//JgDi/woA6f8LAO7/AgD+/ygAFQAfACgAJgAeADAAHwAsAPr/GQD8/xoADwAbABgA+f8VABEADAALAAoACQAHAAUABAAEAAQAAwADAAMABAAEAAQABAAEAAQAAwADAAIAAgACAAEAAQ" +
            "ABAAEAAQABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHAPP/FAD1/zIAIQBKAGgA" +
            "gABYAEMAXQCZAKIAIAGYAdoBNgI1At8BNQG4AJAA4f+w/2cAFwDX/0AA+P92/8z/uv9U/3D/vP+s/7r/GADv/+r/BQC8/3P/jP+F/7j/oP+f/5r/xP/E/wMAzP+m/8j/z//I/+n/sP/D/87//P/u/+" +
            "X/0v+//8//zv/N/7D/xP+w/+z/0f/b/8X/uf/T/9T/z//Q/6j/z//R/+v/uP/O/7f/8P8xAA4A4f/s/8v/4f/H/6D/lP93/+j/2P+4/5//xf/N/+f/xP/O/7b/yv/R//X/wv/s/7z//v/h/+b/yv/h" +
            "/7//CgDY/wkAzv8AANT/DgDR//v/1P8DANv////j/+v/5//e/+H/6f/g/+7/3//1/+P/6f/y/+//BQD5//z/+/8EAPf/DADr//f/6f8AANr/AgDd//3/4P8PAOv/BADk/wIA5P8CAO///v/2//P/9f" +
            "/+/+j/7P/p/+b/2v/j/8X/7P/a/+3/8P/k/9r/2v/b/9z/6f/j//D/7P/s/+f/AgAEABEABQATAPb/AgD6/xEA6v8TAOr/DgAEAPv/EwD0/xQAAQAFAAAA+f/+////BgAAAAsA6P/+//L/8f/e/+X/" +
            "zP/p/9f/7P/b//v/0/8WANj/IADR/yMA0/8mAOn/JAD+/0IA/P9OAPP/NQDm/yYA8f8aAPX/HAAFABEA9v8SAAIAFgACABUA9/8YAAoAEAASAAsA/P8KAPb/CQD3/wQAAgAEAPr/BQD7/wUABQAZAA" +
            "8AIgDn/yMADgAjABcAGwALAB8AEwAPAA4A/f8bAA0AEwAJAA0ABgAKAAcABgAGAAUAAwACAAMAAwADAAIAAgADAAMAAgACAAIAAgACAAIAAQABAAEAAQABAAEAAQABAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA9v8GAPP/RAC7AD4B8AB3ATQBzgHo+0/8cwkbB2YA7AVUBqr/+P2LAysEgv0e/F38//6pAK3+bvxM/Cb/9v8+/xQAkP8o/uP/rAGCAKX+7f" +
            "4aAL4AUQA2/wb/Jf/D/xkAOgCV//L+Zf9tACkAfP+Z/8T/NgAAAB8A9/+v/6z/JABEAOf/qP/f/+j/7v+w/7z/jv+q/7n/6f+e/6X/sf/u/7j/5v+5/9z/xv/y/wEA4v/J/8D/xf/W/8T/8f/d/87/" +
            "zf8LAAQA0P/T/93/6v+//+L/3f/X/7//6//h/+D/wf/o/8v/1v/v/+L/7v/Z/wwAFwDy/8z/7v8dAOz/5P/c/+T/3f8EAOv/v/+r/9z/7v/I/8T/wv/l/9v/zP/c/8f/w//G//P/3v/J/8n/3v/N/9" +
            "z/0//Y/8X/5P/1/wAA2P/b/wgADAD4/xwAEQAbABcAKQAdAAEA9v////n/3f/i/9j/3P/J/+7/5v/c/9f/8f/q//P/zP8AAO7/+v/q/xgA0f8NAOX/DgDY//n/6P8hAOL/GgDw/yQA5/8pAP//HADw" +
            "/xAA+/8TAOD/FwDx/wkA3/8eAOr/BwDW/xQAxf8HAM//8//M/9P/1P/Q/7//1P/k/9z/2f/f/+T/9P/d/wMA/v8SAAoAJQAeAA0AAAAVAAwAEQAcAA8AFQAkACAAJAAZABcAHgAaAAwAEgAbABwA/f" +
            "8XAPT/9P/O/+X/6v8JAOj/GQAFAAEA8v8CAPr/CQATABAAFgARAAUALQAOACoAHQAsABMAKQALABUA8/8lABoANAAMABkAAAAFACAAJgAnABgAKAAeAC0AEwAfABoAEgD2//r/+P/+/wUAHwAEAAQA" +
            "BQASAAwADwAEAB4A9P8iAAwA+/8MAAkABQAEAAUABwAGAAQABQAFAAUABAADAAMAAwADAAIAAgACAAIAAgABAAEAAQABAAEAAQABAAEAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD4/wcABQBIAJMAsAC/ANwA7QDA/yD9UwEdBG0CnAI8A5cDPgGr/Y7/ugBi/s3+X/9C/67/r/8v/+3/JACI/+D/kAA9AKX/JQCC" +
            "ADAApf+3/+T/GgC9/9r/BQCj/77/BwDx/7X/rv/C/9b//v+l//r//v/r/57/HQDS/+L/yv/1/+D/+f+z/9//2f/B/7//s//I/7r/0//n/9X/2P/j/9//2v/H/9T/yP/S/77/3f++/9f/tf/m/6//6P" +
            "/F//7/xv8AANT/8f/U/9//2P/W/7P/3/+7/+D/uP/u/7n/5v/B//H/x//i/9b/9P/a/+r/4P/1/+z/8v/q/wEA1////9L/7/+3/+f/vv/L/8X/1v/K/87/xP/X/8f/yP/G/8//2v/P/8v/5v/D/9v/" +
            "0P/h/+P/4P8EAPP/AgD1/xEAAQALAPj/FAD0/wUA+v/8//T/8v/9/+T/3f/c/+H/4P/s/9P/4v/s/+P/9//z//j/9P8bAO7/DgDh/wgA7v/6/+r//f/g//T/9v/i/+n/6v/u//P/7//u//X/5v/z/+" +
            "3/9f/u//7/9f8RAPj/+f/9//L/8f/x////7//x/wAA5/8JAN//+v/q//n/2//5/9v/9f/W//3/1v8KAOf/BQD2//7/8f8VAPH/CwD7/xQA//8cAPX/MQD7/zkA/P8xAPP/EgDy//3/6v8SAPT/DQDi" +
            "/xMA4v8HAPf/DQAJAAgAAwAWAAkAEAAcACQAGwAUABkAFgAFAAgAEgAHACMAAgASAOH/FwDv/ywAAQAfAAEADwARACUACAArAAgAJwD8/wsAAgAlAAMAFwDx/xAA/P8FAP//BwAOABAABwD//xEABg" +
            "AGAAQABAAEAAMAAgACAAIAAwACAAIAAwADAAMAAgACAAIAAgABAAEAAQABAAEAAQABAAEAAQABAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
            "//8CAP////8AAAQA+P8NAO7/EwDy/wEAEADc/zIAyv8tAOn/2AIsB6D6zfsWBl/5cP/oCl3/PgJDDGgGGPlG+3YFDv2a9br96AHs/bD8EQF4ASX/c/8DAdoAs/6m/x0B5f7D/uAA3ABF/8X/HwCQ/6" +
            "P/zv75/cP+8/6G/vr+pP9t/2b/QQCXAAkAJABxADIA8/8OABUA3//P/83/m/+T/6H/wP/Z/9L/3f/8/wQABwAJABwADQD9//X/5f/0//L/2//b/93/4//g/+v/9P/3/wgA+//T/97/9f/1/wIAAwD3" +
            "//b/8v/w/+n/8v/3/+L/0//b/+//AgAJAAMAAQAEAPb/6P/2/wYAAgD+/wMACQADAAUACgACAP3/BgAFAPv/CgAZABYAFgAVABsAIAAmACsAIwAjACgAJAAhAB4AGwAWABgAHAAoADcAOgA1ACIA/v" +
            "/q/+3/8v/+/xMAIAAmADIAPAA6ACkACQDo/97/6//s/+z/BQAgAC0AMAAtACkAJgAdAA8ACQAKAAgADAAVAAsAAAD//+v/7/8NABEAGwAiACEAIQDx/9L/5v/q/w0AOQArAC0ANgApACYAEgACAPb/" +
            "6f8SADUAMQAyABMA6v/+/wAA2f8MAFAAUgB8AIEARQAwABMA6//f/9X/4f///yUAUgBGABEABAD9//L/EQAcAA8AEQAFAPf/9f/4//H/+f8JAPv/+/8EAPr/+//7//r/GAA5ADcAJAAOAPf/8//7//" +
            "f/9P/7/wEADQAaACEAEgADABEAEwAOABYABgD1//T/7//4/wcABAAHAA4ADQD9//v/AQDy/wMAHgAXABoAHgAKAOz/6v/9//z//v/6//n/AADu//T/8f/s/w0AEwAPABEA/P/0/+z/4P/3/w4AAAAD" +
            "AA8A/f/7/wsABwACAAEA/f/6//X/9v8DAAUAAAAAAAQA/f/2//7/AgAAAAAA///7//r///8AAP//AAAAAAAA//8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA///8/w0A6P8cAOf/CgANAMz/Vw" +
            "CM/4UAjv8/BhgL3/bD97gBXfphCZ4JXP1+DswQNfw99JH9VgCo+Pn5s/x2/8IAD/6yALIAVf7A/90A+/8y/v7/zf8q/jwAtAH5AFYANQDA/6L/cf7E+8v7K/7A/qr+jP8HADAAegDBAH4ANgB5AGIA" +
            "IgApAFYAYwAzAAkAxv+Y/5X/vP/5/yQA6//S/+3/5v/8/xYAJAApABwA9//c/xIACgDn/9H/pv+f/7z/1//n/wMADQDy/9v/9P8WACEAMQASAOz/6//m/+X/6//3/+X/sv+c/7f/6P8TABoACgD6/+" +
            "b/3v/p/wsAHgAUAAoAAQAFAAsAFAAcAAgA9//4/wEAFwA0ADkAKQAdABYAGwAvADsAOAAwACcAIAAbAB0AKAAtAC8AKgAaABYAGwAhADAAOwBAAEwAQwAcAPX/2//S/9n/8f8RACwAQwBJAEAALwAJ" +
            "ANn/xf/X//D/+v8FABQAKwBEAEUAMAAgABMACAABAP3//P8QACMAEQAMAAYA6//+/wcABwAhABoACADf/9L/BwASAD0AYAAvADgAPgAdABUAy/+y/+D/5v9JAIoATABIACIA5P/Z/7L/1f8sAD4AWA" +
            "B5AHQAcgBIAPb/2P/L/8r/8P8IACwAYgBjADYACgD1//L/DgAeAAIA4P/c//P/BQAbACgAEAABAP7/6//b/+X/6//1/xcADwD1/xwAMwARAAUA8//b//z/CgD5//n/8v8HACYAHQAOAAAAAQAVABcA" +
            "DgALAAMA9P/y/wcACgACAAwABwAGAAwA/P/2//v/BQAYAB8AHQAYAA8A+f/g/+7/BQD2//b////8//H/3f/w/wIACQAWABYACADz/+r/5v/i//P/DAATAP3/+v8IAPr/+v8JAAcAAQD//wAA+f/0//" +
            "//BAD9//f/9f/7/wIABAAEAP3/+P/6//v//f/9//7/AAAAAAEAAQD///////8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAEA//8BAAEA/f8HAPb/DAD1" +
            "/wUAAQD+/woAcQA9Ay0B2PzzAPv/lP0vA9ACzQAiBJUF7gE4/TH/VgHw/ZH8+f4BAAj/9f6g//v/3P+N/ywAFwCw/1wAOQCA/+j/bgASANH/7f/O/8//j//8/uP+MP8h//3+PP99/23/a/+T/6D/pP" +
            "/U//X/6//s//X/5v/Q/8L/vP+4/8X/5/8NABcACgADAAMA/f/4//3//P/1//L/5v/k/+n/5//k/9//3//f/+X/8P/2/wIACAD6//D/8v/y//T/+f/5//X/8v/u/+f/6f/w/+7/5P/d/+T/7P/w//H/" +
            "8v/6////+//7////AAD7//X/9P/2//j/AQAIAAgABQAFAAUABwASABYAFwAXABkAHwAiACIAGwAQAAwADQAQABoAJgAwADcALAASAAAA9v/1//b/8P/y////EgAoADgAOAAlAAsA/f/8/wEAAAD//w" +
            "cAHAAuACsAJAAlACUAHgASAAkACQANAA8AEQAWAA0AAQD///b/+f/6//P///8GAA4AGQALAPz/9v8AAAgACgAbACkANAA7ADYAOgAgAAIABQDm//D/KQAQAAkANQAvACAADwALABMAFwA+AFUARQA9" +
            "ACsABQDq/97/1f/e//D/FgA+ADMAIgAjABcAEQAPAAgAAAD+////BQACAPf/AQABAPD/AAARABIAGgANAAEAFQAnADMANQATAPX/+v8FAAwAAQDw//z/EwAnACQACwAIAAUAAAAOAAsAAAAEAP3/+f" +
            "8AAPf//P8CAP//EQAUAP//+P/7////DAAYABMADgAJAAUA+f/y/wAABAAMABEABwACAO3/8P/5/+b/9v8YABYABgAAAPP/3//u/wMACwAYABUACgAAAP3/BgD8//X/BgAHAPb/9f8BAAUA//8CAAMA" +
            "9//3/wIAAQD6//z/AQD///7/AQABAP//AAAAAAAA//8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADk/zIAtv9WAKz/NQDf/+sBeA25/lzsNwD6CkwBj/9+DQUPl/jI9w0I0QZd/ev7uv6M+7b8cAEb/w" +
            "T7Wvvx/1gALP1n/6wBQgDN/in/6/98/jD+df79/sz/3f54/iD/iP+D/5j/QQCk/yb/kP/A/9r/cgCzABsAsv/6/2UAYwAbAM3/jf9m/1b/vP8VABgA+v/U/wEAKABBAF8AYwBCABEA6f/W/9///v8I" +
            "AN3/s/+//97/7P/7/yMAGgD4/+//4f/n/w8AJQARAPP/0//G/9X/+/8aAA0A5f+r/5b/yf8FAB4ACADt/8//vv/i/xIAKAAdAPr/2v/P//D/IQAsABgABADy//n/GgA4ADsAKAAbABAAFAAvAEYAQA" +
            "ArAB8AGQAaACYALwAzACoAHwAmADIANwA6ADYALgAoACYALQA3ADkAMwAtACgAGgATAB0AIQAVAAgA///y/+z/8/8BAAoADQANAAwADAAIAAcADgALAPv/8//0////GAArACoAIgAjACYAJQAgABkA" +
            "GAALAAEABAAFABcAFwDu/9f/5v///x4AOQA2ADoATgBEABUA2v/L//n/IgA5ADsAFwAQACsAIgAVACMANwAmAP//DQArAB4AEAAKAPP/+v83AFIAPAAiAAYA9f/u//3/JAAmABgAGgD5/+L//P8CAA" +
            "YAGAARAA0ADQADAAIA9P/q//b///8NAA8AAQALAAMA7/8IAAwA9////wYACgAaABIA+P/r//P/+f/w/+r/8f8AAA8ABwD7/wEABwALAA0ACwALAAwABQD+/wEABQAEAAcA/P/1/wcABQD5/wYACQAE" +
            "AAcACwANAA0ADAAFAPn/+P8AAPz/8//4/wMAAwDy//H//v/5//L/7f/u//X/+P////7/8v/1/wMABgD9//7/AgACAAIA/f/9////+f/1//z/AQABAAIAAgD9//n/9//2//n//f/+//v//f/+//z//f" +
            "////3//v////////8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD//wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAD//wEAAgACAP7/AwAAAPz/AAApAHwA" +
            "SwAoAL0AkwA5AKcAnQBTAHUAqABeAeECoAM4AogASgBRAJ3/D/8a//P+sv7f/iD/N/8w/0H/b/91/4P/rv+x/5H/if+t/6r/gf+A/4r/mP+f/5T/pf+z/6z/qv+x/8f/y//G/8z/x//M/9j/3//m/+" +
            "H/4f/g/9n/3v/f/9v/1P/S/+X/9v/+/wEABAAJAAcAAQD5//f/+f/1/+7/6f/i/+D/4v/e/9z/4P/n/+//8f/x/+//7f/u/+z/6v/q/+f/6f/r/+r/6P/j/+X/7P/z//n/+f/6//7/AQAEAAYACAAG" +
            "AAIAAQABAAIABgAIAAgACQAKAA4AEAANAAgABQADAAMABAAFAAgADgAYACIAIwAaAAoA/v/3//T/9v/4//z/BAAPAB0AJQAmACIAGwAXABYAGAAYABQAEQAQABAAEQAQAA4ADAALAAwADgAPAA4ACQ" +
            "AGAAQABAAEAAQACQAPABMAFQAVABQAFQAYAB0AHAAZABYAFAAVABcAGgAfACIAJQAoACkAJwAiABsAEwATABQAFQAYABQADwALAAQAAgAGAAgACwAKAAwADAAIAAgABAD9//v//v8GAAsADQAOAAsA" +
            "DAAPAA8ADwAOABEAHQAoACYAHgAeACIAIQAdABQADAAMAA0ACgAMABEAEwAUABkAGwAWAAYA+/8BAAYABQD///z/BgAUABgAFgARAAUAAgABAP3//f/8//7/AQAEAAAA+f8NAA8A/P8IABoADgD3/x" +
            "EAJgD0//D/FQAQAPP/9/8eABAA6/8DABMA9v/0/xYACwDt//z/BwD0//H/BgAKAPT/8f8SABwA+P/0/wkA8//1/w4AAwD8/wIAAQD+//7/AAAAAAAA/v/9/wAA///+////AAABAP///v8AAAAA//8A" +
            "AAAAAAAAAAAAAAAAAAAA//8BAP7/AQD+////BQD1/w0A7/8QAO//BwD9/5UAWASLAbn6uf/CBBP/8vxwBUII4f9RAKYHxAO//EL/TgIY/hH8Jv/W/rj8sv1y/1f/af5m/4UAVP+T/j3/X/9X/hX+s/" +
            "7M/iz/Rv8n/5b/7f/a/83/HwAsAO7/HQAwAAYAHABFABEA4f8CABwA+v/4//7/6//h/8//0f/f/+r/7v/r////BAAAAAYA///z/+b/6P/e/9H/0//Z/8f/u//J/9n/1P/W//P/AAD7/wMAAADy//X/" +
            "CgANAAUAAQD0/+r/6f/s/+T/2//X/9f/4f/p/+f/5v/n/+T/3//j/+z/8v/x//L/8v/z//f///8HAAkADwAVABYAGQAdAB4AGwAdACAAIgAnACsAKAAlACgAKAAkACMAJQAlACQAJgApACcAHwAaAB" +
            "oAFgASABYAHQAhACUAJwAiABQAAgD3//r//////wIACgARABUAGAAYABUADwAIAAcADQATABcAGgAbABkAGQAXABIADQANABEAGQAcABMACQAEAP7///8CAAAABwALAPn/6//w////FwAuADUANAA+" +
            "ADYAFwAIAAkAAwAMABwAGwAmADMAMAAnACUAHwASABMAGQAbACwAMQAcABwAIwAOAAMACwAMAAwAFgAbABMADAASABgACQABAAAA9f/y//r/AAD8//r////9/////v8GABEADQAMABgAEgAHABgAGA" +
            "AEAAwADQADAAQABwAEAAYADwAIAAIACwAKAAYABAAAAAEA//8BAAMA/P/9/wMABAAHAAsABgD+/wIAAwD9/wMA///4////AQABAAYABAAAAP//BAAFAAEAAgABAAEADAAPAAIA/v8BAPv///8LAAcA" +
            "/v/7//r/+//4//j/+//5//r/AAD8//T/+v8EAAYAAQABAAAA9//1//z/AAD9////AwD9//r///8BAP3//f8CAAAA/P///wAA/f/+/wAAAAD//wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAA//8AAAAA//8BAP7/AwD9/wIA/v8BAAIA+/8LAA4ANQEDAn//T/57ABMBb/8YALUDIgStADQANgJrAYH/7P81ALz+eP6K/4D/5f4b/6//qv9b/8D/KgDI/0j/bP+h" +
            "/2X/RP99/73/4//p////FAAFAO//7P/w/9P/qv+v/63/m/+p/8L/wf+o/6n/xP/Z/9r/0f/R/8j/u//F/9n/6P/l/+X/7f/v//L//v8CAPj/8v/y/+z/5//p/+b/4P/c/97/4v/i/+L/6P/q/+j/5v" +
            "/i/97/3//g/+D/3f/c/93/4v/u//n//v/5/+//5v/l/+r/7v/w/+7/6//q/+3/9P/8///////8//r//f8CAAcACQAIAAYABgAJAA4AEgAUABIADwAOAA8AEwATABUAFwAZABkAFQARAA0ACwANAA8A" +
            "CwADAP//BQAOABcAGwAZABQAEQASAA8ABQD8//3/CgAXAB0AHQAeACIAJgAkAB4AFgAOAAoACQAIAAQAAgAAAP//AAACAAQAAgD9//3///8AAAcADgATABoAHQAYABEAEAAVAB4AJgArACgALAA3AD" +
            "UAKQAgABkAFAAUABMADwANABEAGgAfACEAJAAgACAAHgAUABYADwD+//z/9//x//f/AwANABMAGQAeABgADgAGAAEA/v/7//7/BAADAAAABAAJAAsAFwAjAB4AHAAfABoAFAAVAA8ABwAIABAAFgAX" +
            "ABkAEwAJAAsAEgAUAAoABgAFAAEACQAOAAsACAAGAAcAAgABAAEA+v/5//7/AQAAAAAAAwADAAIAAwAEAAIABAAGAAsADQAEAAEA/v/6/wgACgAFAAYAAwAEAAYAAgADAAQAAAD+/wUAAgD7////Bw" +
            "ACAPz/CQAMAP7/AQAJAP7/9P///wYABAACAAQAAADy//f/AgD9//v/AQABAPv//f8BAP7//v8AAAAA/////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        };
    }
}
