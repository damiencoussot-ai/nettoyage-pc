// Velox - son 3D pour casque. En 5.1 ou 7.1, chaque voie du jeu reçoit le son qu'elle aurait en arrivant de sa place autour de
// la tête (devant, côté, derrière), au lieu d'être additionnée à gauche ou à droite : un pas derrière à gauche ne sonne plus
// comme un pas devant à gauche. Se place après « Pas boostés » : les pas sont remontés voie par voie, puis placés.
//
// L'avant et la face ne sont pas touchés : COD y met tes tirs et presque tout le reste, 6 à 10 dB au-dessus de l'arrière. La
// première version les filtrait aussi : +2 à +5 dB sur la zone des pas devant, -2 à -13 dB derrière, et damien entendait mieux
// sans (29/12/2026). Les côtés et l'arrière gardent donc le niveau de « Coupé » dans la zone des pas (1,5 à 8 kHz). Ce qui les
// distingue : un timbre d'arrière (relatif à l'avant, borné) et l'autre oreille, qui reçoit le son un peu plus tard et plus bas.
//
// Mesures de têtes (réponses de 384 points à 48 kHz, une oreille mesurée et l'autre en miroir pour que la face reste au milieu,
// timbre moyen corrigé) :
// - profil 1 : tête artificielle KEMAR, © 1994 MIT Media Laboratory (Bill Gardner et Keith Martin), libre d'usage si les auteurs
//   sont cités ;
// - profil 2 : sujet 1008 de la base LISTEN (IRCAM, 2002), publique et libre d'usage ;
// - accentué : profil 1, avec la différence entre devant et derrière grossie (deux fois au plus).
// L'autre oreille ne reçoit que le haut du son (au-dessus de 500 à 1200 Hz) et 10 dB plus bas au moins. Jusqu'au 30/12/2026 elle
// recevait aussi les graves : les deux arrières de COD sont presque le même son, ils s'additionnaient. Mesuré sur une vraie mort de
// damien, qui trouvait le son bizarre : +3 dB de graves, et un écart gauche / droite de 5 dB au lieu de 8. Un écho essayé ce jour-là
// sur « accentué » l'abaissait encore : retiré.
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
        /// <summary>Filtres d'un profil : côté, puis arrière. Les deux oreilles sont en miroir : une paire est filtrée
        /// en somme (gauche + droite) et en différence (gauche − droite), soit deux calculs au lieu de quatre. Faits par direction-pas/source/filtres_v4.py (dossier du projet).</summary>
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
            // place prévue pour des paquets de 20 ms (toute la réserve de la capture) : rien à agrandir dans le fil du son
            int place = fe / 50 + 1; a = new float[2 * place]; b = new float[2 * place]; bande = new float[place];
            passe = new float[canaux][]; silence = new int[canaux];
            for (int c = 0; c < canaux; c++) { passe[c] = new float[longueur - 1 + (c > 3 ? place : 0)]; silence[c] = longueur; }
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
                if (c <= 3) continue;   // avant et face : gardés tels quels ; caisson : laissé de côté, comme dans ReunirStereo
                if (passe[c].Length < h + n) Array.Resize(ref passe[c], h + n);
                var x = passe[c]; bool muet = true;
                int g = c & ~1, d = g + 1; float signe = c == g ? 1 : -1;
                for (int i = 0, k = 0; i < n; i++, k += canaux) { float v = src[k + g] + signe * src[k + d]; x[h + i] = v; if (v != 0) muet = false; }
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
            for (int c = 0; c < canaux; c++) if (c > 3) Array.Copy(passe[c], n, passe[c], 0, h);
            // éteint : le passé ne doit pas ressortir au prochain allumage
            if (!Agit) for (int c = 0; c < canaux; c++) { Array.Clear(passe[c], 0, passe[c].Length); silence[c] = longueur; }
            MoteurSon.Limiter(a, n, dst, fe, ref gain);
        }

        private void Melanger(int profil, float[] src, int n, float[] r)
        {
            if (profil == Coupe) { for (int i = 0; i < n; i++) MoteurSon.SommeStereo(src, i * canaux, canaux, out r[2 * i], out r[2 * i + 1]); return; }
            var f = filtres[profil];
            for (int i = 0, k = 0; i < n; i++, k += canaux) { float m = 0.7071f * src[k + 2]; r[2 * i] = src[k] + m; r[2 * i + 1] = src[k + 1] + m; }
            // paires gauche / droite dans l'ordre de Windows : 4-5 arrière, 6-7 côtés. En 5.1 la paire 4-5 est la seule autour de
            // la tête et porte à la fois les côtés et l'arrière : filtre arrière exprès, c'est derrière qu'on ne voit pas l'ennemi
            for (int c = 4; c < canaux; c += 2)
            {
                int place = c == 6 ? 0 : 2;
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
            var o = Convert.FromBase64String(Tables[profil - 1]); var r = new float[4][];
            for (int j = 0; j < 4; j++)
            {
                var h = new double[Points]; for (int i = 0; i < Points; i++) h[i] = BitConverter.ToInt16(o, 2 * (j * Points + i)) / 32767.0 * 4;
                r[j] = new float[longueur];
                for (int i = 0; i < longueur; i++) r[j][longueur - 1 - i] = (float)(fe == FeTable ? h[i] : Lire(h, i * (double)FeTable / fe) * FeTable / fe);
            }
            for (int j = 0; j < 4; j += 2) for (int i = 0; i < longueur; i++) { float m = r[j][i], o2 = r[j + 1][i]; r[j][i] = (m + o2) / 2; r[j + 1][i] = (m - o2) / 2; }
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
            "AAAAAAAAAAAAAAAAAAAAAFMo5veV+1//NQKaA4oDTQJ9AOP+JP5W/gr/tv8cAEgATAAnAOj/v//O//P/5f+I/xL/z/7Y/g//U/+m/wsAXwB4AF4ASgBrAKsA0QDAAI8AWgAhANz/n/+S/8D///8aAAwA9//1" +
            "///////5/wIAFwAgAAgA5P/Z//H/FAAoACkAKgAuACgAFQAEAAcAGQAhAA8A7//Y/9H/0f/S/9b/4v/u/+3/3//T/9f/6f/7/wQABQAEAAMAAAD+/wQAEQAfACQAHQAQAAYAAwAGAAsADQAMAAYA/f/z/+3/" +
            "7f/0//3/AQD9//b/8f/z//r/AQAIAA4AEQAOAAcAAwAGAA8AFwAXABAACQAEAP//+//7//7/AgD///b/7f/q/+7/8//2//f/+P/4//b/8//0//3/BwAMAAwACAAGAAcACAAKAA0AEAAPAAoAAgD9//z/AAAC" +
            "AAIA/v/6//X/8v/x//P/+P/7//z/+v/3//b/+v8AAAYACgAKAAkABwAFAAUABwAKAAwACwAGAAAA/f/9////AAD///7/+//3//P/8//2//v//v/+//v/+v/8//7/AgAGAAoADQALAAcABQAFAAkACwALAAgA" +
            "BQABAP3/+//7//3////9//n/9P/z//T/9//6//z//v/9//v/+f/6////BAAIAAgABwAFAAQABAAFAAcACQAJAAYAAQD9//z//f/+/////v/7//j/9v/2//j//P///wEAAQD///7///8DAAYACAAJAAkABwAF" +
            "AAMABAAGAAgABwADAP///f/8//z//P/9//3//P/5//b/9v/4//v//v////7//v/+////AAADAAcACAAHAAUAAwADAAQABQAGAAUAAwABAP7//P/8//7////+//z/+v/5//n/+v/9////AAAAAP///////wEA" +
            "BAAGAAcABgAEAAMAAwADAAQABQAEAAMAAAD9//z//f/+//7//v/9//z//P/8//3//v8AAAAAAAAAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB+A+EA6v8F/77+AP9A/y3/Df8z/4v/z//b/9T/CABpAKwAsgCRAHQAeAB+AGUAPwAgAA0ACAACAPb/+/8NAB4AJwAaAP7/6f/c/87/wf+y/6f/" +
            "qf+q/6X/pv+y/8z/7P8BAA0AGAAjACoALgAuAC8ANAA1AC8AKAAkACMAJQAjAB8AGQASAAgA/f/0/+3/6//o/+T/3//c/9v/3f/h/+b/6//x//T/9v/3//n///8FAAkACgAMAAwADAALAAwADQAQABAADgAL" +
            "AAgABwAGAAYABQAEAAIA///9//z//P/+/////v/8//r/+f/4//n/+v/8//3//f/8//r/+P/5//v//f/+//7//v//////AAABAAMABQAGAAYABQAGAAcACAAJAAkACAAHAAUAAwADAAIAAgABAAAA/v/7//r/" +
            "+f/4//j/+P/4//j/9//3//j/+v/7//3///8AAAEAAgADAAQABgAHAAgACAAIAAgACAAHAAcABgAFAAQAAgABAP///v/9//z/+//6//n/+f/5//r/+v/7//z//P/8//3//f///wEAAgADAAQABAAEAAQABAAE" +
            "AAUABQAEAAMAAgACAAIAAQAAAP///v/+//3//f/9//7////+//7//f/9//7///8AAAEAAQABAAAAAAAAAAAAAQABAAEAAQAAAAAAAAAAAAAAAAAAAAAA////////AAABAAEAAQABAAAAAAABAAEAAgACAAIA" +
            "AgABAAAAAAAAAP///////////v/+//3//f/+//7//v/+//7//v//////AAABAAIAAgACAAIAAgADAAMAAwAEAAMAAwACAAIAAQABAAEAAAD//////v/9//3//f/9//3//f/9//3//v/+//////8AAAAAAAAA" +
            "AAAAAQABAAEAAQABAAAAAAAAAAAAAAAAAAAAAAAAAKMjE/bRBKsIWANR/2UAdAHP/rf7Pfz0/tf/if4N/qr/ZwGLAdsAnQCFANL//P7l/jr/Bf9k/mz+af9pALIAqQDrAE4BVQEPAdwAtABLALf/Yv9g/1r/" +
            "Jv8J/zj/gf+p/8X/AgBHAF8AVABbAHYAdwBYAEUAUQBXAEMAMgBAAFIASAAuACMAIQAQAPH/2v/P/7r/nf+Q/5n/o/+g/6H/uP/W/+f/8/8HACAAKwAsADIAPgBAADQAKgAqACcAGQAKAAUAAQD1/+X/3//d" +
            "/9b/yv/F/8r/zP/J/8z/2P/l/+v/8v8CABIAHAAiACwAOAA9ADsAOwA+ADwAMgApACQAHQAQAAIA+v/0/+r/3v/Z/9n/1v/S/9P/2v/f/+L/5//y//z/AQAHABAAGQAdAB4AIgAmACUAIAAcABoAFAALAAIA" +
            "/P/2/+3/5f/h/9//2//X/9j/2//d/97/4//r//L/9//9/wYADwAUABgAHgAkACUAIwAjACMAIAAaABQAEQALAAMA/P/4//X/7//p/+j/6P/n/+b/5//r/+3/7//z//r/AAAEAAgADwAVABgAGQAcAB4AHQAZ" +
            "ABYAEwAOAAgAAgD9//j/8f/s/+r/6P/k/+H/4v/m/+f/6P/s//L/9//6////BQALAA4AEAAVABgAGQAYABgAGQAWABIADQALAAgAAgD8//j/9P/w/+3/6//q/+n/6P/q/+7/8v/0//j//f8DAAgADAAQABMA" +
            "FQAWABcAGAAWABMAEAAOAAoABQABAP3/+f/0//H/7v/t/+v/6f/q/+v/7f/v//L/9v/6//3/AQAGAAoADQAPABIAFAAUABQAEwASAA8ADAAJAAYAAgD+//r/9//0//H/7//u/+7/7v/u//D/8//1//j/+///" +
            "/wMABgAJAAwADwAQABEAEgASABEADwANAAsACAAEAAEA/v/6//f/9P/z//L/8f/x//L/8//1//f/+f/8//7///8BAAIAAwADAAMAAwADAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAA8wh0+/P+XADg/jr+Ff4T/6L/iP1v/2AAqgBYAKYAvAB5ATcBxgCXAHcAFQD5/9b//P/1/83/tf84ADEAVgAHABIA9P/8/6D/sv+G/3n/Z/9g/43/pf/A/8L/CQARAEQAPABeAFgAbQBCAFEAPAA7" +
            "ACMAGgAPABgAAQD///7/AAD4//H/5v/t/+T/3//d/+H/3P/j/+H/7v/2//v/+/8IAAwAEQASAA4AFQAPAAoABgAIAAAAAAD2//z/+P/5//T//P/4//7/+v8AAAAABwAAAAkABwANAAkADAALABEACgALAAkA" +
            "CQAGAAEA/v/9//n/8//z//D/7//s/+z/7P/w/+7/8f/0//n/+/8AAAEACQAKAA4ADwAUABQAFgATABYAEwARAA0ADAAHAAUA///8//n/9//x//H/7v/u/+z/7P/t//D/8P/z//b/+v/9/wAABAAHAAsACgAO" +
            "AA4AEQAPABAADwAPAAsACgAHAAYAAQD///z/+v/4//b/9P/0//P/9P/z//b/9v/5//r//P///wAAAgAEAAUABwAHAAgACQAJAAgACAAHAAcABQADAAEAAQD///z/+//7//n/+f/4//n/+v/5//v//P////7/" +
            "AgAAAAUAAwAGAAQACAAGAAYABQAFAAUAAgACAAAAAAD9//3/+//8//r/+v/5//r/+v/7//v/+/////7/AQABAAQAAwAGAAYABwAIAAcABwAHAAcABQAFAAIAAgD/////+//8//n/+f/3//n/9v/5//j/+v/6" +
            "//z//f/+/wEAAQAEAAQABgAGAAgABwAJAAgACAAHAAcABQAEAAIAAQD///7//P/7//r/+f/4//j/+P/5//n/+v/7//z//f/+/wAAAgADAAQABQAGAAYABwAHAAcABwAGAAUABAADAAIAAAD///7//f/8//z/" +
            "/P/8//z//P/9//3//v/+//////8AAAAAAAAAAAEA",
            "AAAAAAAAAAAAAAAAAAAAAEsgEQG6/c78V//GAlcEYwPyALP+Mf6I//0ADQFfAHYA/AAyAPn9b/z7/Hz+Lf8R/1j/QgDfAJ4AFwAbAKkAGAH2AHgAGgARACgAIgASACwAaQCDAEkA2/+F/3L/kP+r/6f/mf+l" +
            "/8j/3f/d/+7/KwByAIwAcQBMAEUAVgBkAGEAVQBJADkAGQDu/8r/xf/Z/+n/3v+9/5//lf+b/6X/s//I/+P/9P/y/+f/6/8GACwARQBIAD4ANAAtACUAHgAgACoALwAjAAYA6f/b/9//5//p/+P/3P/V/83/" +
            "xv/I/9n/8v8EAAcAAAD9/wUAFgAmADIAOAA7ADYAKAAbABcAHgAlACIAEQD8/+z/4v/e/93/3//i/+L/2v/P/8r/0//l//f/AQADAAMABQAKABEAGgAnADEAMgAoABoAEQARABUAFgAQAAYA+f/t/+L/3P/e" +
            "/+T/6f/n/9//2P/Y/+L/7v/6/wIACAALAAoACgAOABkAJQArACcAHQAUAA8ADgAOAA0ACwAGAPz/7v/k/+L/5//u//D/7f/o/+b/5//r//L//f8HAAwACgAHAAcADgAXAB4AIAAeABkAEgAMAAkACQAMAAoA" +
            "AwD4/+3/5//n/+r/7f/v/+3/6v/m/+X/6v/z//7/BgAIAAYABAAFAAoAEwAbAB8AHgAYABAACQAGAAgACwAKAAQA+v/x/+v/6f/q/+7/8f/y/+//6//q/+7/9/8AAAcACgAKAAkACQAMABEAFwAaABkAFAAN" +
            "AAcABQAGAAcABQAAAPn/8f/s/+r/7P/x//T/9P/x/+7/7v/y//n/AQAHAAkACQAIAAcACQAOABQAFwAVABAACgAFAAQABAAFAAQAAQD7//T/7//t//D/9P/2//X/8//w//D/9P/5/wAABQAIAAcABgAFAAgA" +
            "DAARABQAEgAOAAkABQADAAQABQAFAAIA/P/2//L/8v/1//f/+f/5//j/9//4//r//f8AAAIAAwACAAEAAQABAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADxAsf/sAAi/0YAYv5AAJ7+k//X/gkALv8VANf////1/0UAHQARADEAQgBnAGgAdAB4AJ8AgQCFAEkAVAAnAC0A5v/i/8H/yP+w/6L/nv+b/6f/n/+i/5r/" +
            "sP+5/8v/2P/u/wEAHAAkADQAOgBLAEsAVABKAEkAPwA3AC0AIQAYAA0ABwD3//D/5v/h/9j/2v/Y/9r/2f/d/9//6P/u//b/+/8DAAgACwAJAAgACQALAAwACgAKAAcACAAFAAQAAAACAAEAAAD7//n/+P/6" +
            "//v//v8BAAQABgAHAAcABgAJAAkACwAJAAkABgAFAAMAAQAAAP7//f/5//b/8//w/+//7v/w//D/8//z//X/+f/7////AgAHAAkADAAMAA4AEAASABQAEgASABAADgALAAcABgACAAAA+//3//P/8f/w/+7/" +
            "7v/t/+//7//x//L/9f/5//z/AAACAAUACAAKAA0ADgAQABEAEQAPAA4ADAAKAAgABQADAAAA/v/7//n/9//2//X/9P/0//T/9P/1//f/+v/8//7/AAABAAMABAAGAAcACAAIAAkACAAHAAYABgAFAAQAAwAB" +
            "AP///v/8//v/+//6//r/+v/6//r/+//8//7///8AAAEAAgACAAMABAAFAAUABgAFAAUAAwADAAIAAQAAAP///v/8//v/+v/6//r/+//7//z//P/9//3//v8AAAEAAgAEAAQABQAGAAcABwAHAAcABgAFAAMA" +
            "AgAAAP///v/9//z/+//5//n/+P/5//n/+f/6//v//P/9//7/AAACAAMABAAFAAYABwAHAAcACAAHAAcABQAEAAMAAgABAP/////9//z/+v/6//n/+f/6//r/+v/7//v//P/9////AAABAAIAAgACAAMAAwAD" +
            "AAMAAgACAAEAAQABAAAAAAAAAAAAAAAAAAAAAAAAAPcm2PbL/aQDHAY9BYUCqv/q/cP9yP7F/6f/cv5D/S39Kv5G/7n/jP9F/zP/WP+2/10AIgGMAVcB2gC4ABsBgwFbAakA7f+E/1r/Nf8U/xb/LP8k//z+" +
            "/P5Z/+D/KgAVAOr//f9OAJgAtAC3AMEAywDAAKkAowCsAJwAVwD7/7//tv++/67/iP9p/2X/dv+L/6P/u//P/9X/1v/i/wEAJQA5ADgALgArADQAQgBKAEIALQAWAAcAAwACAPz/7//g/9T/zf/M/9P/3P/f" +
            "/9f/zv/R/+L/9f/7//f/9f/9/woAFQAdACMAKAApACUAJgAuADcANgApABoAFQAWABYADgABAPT/6//k/+H/4P/g/93/1//U/9f/4f/s//P/9v/4//7/BwATAB0AIQAgAB4AHgAhACEAHgAYAA8ABgD9//f/" +
            "9P/w/+n/3//X/9b/2//f/9//3v/h/+f/7//4/wAACQAQABMAFgAbACMAKAAnACIAHgAcABsAGAASAAsABAD8//b/8v/v/+z/6P/j/+H/4//m/+r/7v/x//T/+P/+/wYADAAQABEAEgAVABkAGgAZABYAEwAP" +
            "AAsACAAFAAIA/P/1/+//7f/u/+3/6f/m/+b/6P/r/+7/8f/2//r//P8AAAYADQASABQAFAAVABgAGgAaABgAFAAQAAwABwADAAAA+//1//D/6//q/+r/6//q/+r/6v/t//P/+P/9/wAAAwAHAAsADwATABUA" +
            "FQAUABMAEQAQAA8ADAAHAAEA/f/7//n/9v/y/+//7f/t/+3/7v/w//L/8//1//j//P8CAAUABwAJAAsADgARABIAEwASABAADgANAAsACQAGAAIA/v/6//j/9v/0//L/7//u/+7/8P/y//P/9f/3//r//f8B" +
            "AAQACAAKAAwADQAOABAAEQARAA4ACwAJAAgABQACAP7/+//4//X/8//y//L/8v/y//L/9P/3//r//P/+////AQADAAQABAAEAAQABAADAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAA0Aki+ov+7//b/wz/PP7Z/qj/E/+t/nz/LABzALQAZwD8/3UAJwE1AfcAqwBOAD4AggCrAIwANwDe/6//nv+d/6f/i/9N/y//Lv83/3j/zP/f/8//2f/4/ywAZwB1AFkARwBKAE8ATwBNAE0ARQAl" +
            "AAQA+f/9/wUA/v/Z/7j/vf/U/9//4//j/+f/8f/7/wIADwAcACAAFwAHAAQAEQAaABEAAgD2//H/9v/6//X/7//t/+r/6f/r//H/+v/+//3//P///wcAEwAZABQADwAQABMAFgAXABIADAAKAAcAAwABAAEA" +
            "///7//P/7v/w//P/9P/w/+r/6f/u//L/8//0//b/+P/7//7/AQAHAAwADQANAA0AEQAWABcAFAARABAADgAOAAsABwADAAAA+//3//X/8//y/+//7f/s/+z/7v/x//P/9P/2//r//f8BAAUABwAKAAwADQAO" +
            "ABAAEQARAA4ACwAKAAkABwAEAAAA/P/7//r/+P/2//X/9f/1//X/9P/2//n/+//7//3//v8BAAQABQAGAAcACAAIAAgACAAHAAcABQADAAEAAQAAAP7//f/7//v/+//6//v/+//7//z//P/9////AAABAAIA" +
            "AgADAAQABQAGAAYABQAEAAQABAADAAIAAQD///7//v/8//v/+//6//n/+f/5//r/+//8//z//v///wEAAgAEAAUABwAHAAcABwAIAAgACAAGAAQAAwACAAEA///9//z/+v/5//j/+P/4//j/+P/4//n/+//9" +
            "//7///8BAAIAAwAFAAYABwAIAAcABwAHAAcABwAGAAQAAwABAAAA///+//3/+//6//r/+v/5//n/+f/6//r/+//8//3///8AAAEAAQADAAQABgAGAAYABgAGAAYABgAFAAQAAwACAAAAAAD///7//f/8//z/" +
            "/P/8//z//f/9//3//v//////AAAAAAAAAAABAAEA",
            "AAAAAAAAAAAAAAAAAAAAAA4oa/dL+23/owIyBAAEhgKOAOH+Af4F/q3+i/86AIQAbwAqAOv/0f/Z/+T/0f+Q/y3/z/6e/rT+Dv+M/wUAWAB8AIAAfQCMALAA2ADrANAAhAAbALX/df9q/5D/zP8AABcADwD2" +
            "/+L/4v/6/xsAMwA0ABwA+//i/+H/+/8jAEcAVwBOADQAGgAMABAAHgAoACEABgDf/7v/qf+u/8X/3v/s/+n/2v/J/8X/0v/t/wkAGQAZAAsA+//0//z/EQAnADQALwAdAAYA9v/1/wAADgAUAA0A+//l/9f/" +
            "1//k//b/AwAEAPv/7v/o/+3///8UACMAJwAeABEACAAJABQAIwAsACkAGwAHAPf/8f/2////BQACAPb/5v/a/9j/4P/u//n//f/3/+3/5//q//b/BwAUABkAFAALAAMAAgAJABQAHAAbABEAAwD2//H/9f/9" +
            "/wMAAwD6/+7/5P/i/+j/9P/+/wEA/v/3//L/9P/+/wwAFwAcABgAEAAIAAYACgASABgAFwAPAAMA+P/0//b//P8BAAAA+f/v/+b/5f/q//P//P8AAP3/+P/0//b//v8JABMAFwAUAA0ABgAFAAgADwAUABMA" +
            "DAABAPf/8//1//r///////n/8P/p/+j/7v/3////AwABAPv/9//3//7/CAARABUAEgAMAAUAAwAGAAwAEQARAAsAAQD4//P/9P/5//3//f/5//H/6//q/+7/9////wMAAwD+//v/+/8AAAkAEQAUABIADAAG" +
            "AAMABQAKAA4ADgAKAAEA+v/1//b/+v/+////+//1/+//7v/x//j///8DAAIA///7//v/AAAHAA4AEQAPAAoABAACAAMABwALAAsABwD///j/9f/1//n//f/9//v/9f/x/+//8//5////AwACAAAA/f/9/wEA" +
            "BwANABAADgAKAAUAAwAEAAgACwALAAcAAAD7//j/+P/7//7////9//r/9//3//r//f8AAAEAAQAAAP////8AAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB4A9QA3v8D/8v+Gv9d/0L/F/8x/33/tv+6/7j/+v9sALgAvwCcAH8AgAB/AGAAOQAdAAwABAD5/+7/+P8RACYAMQAnAA0A9//k/9D/wf+z/6f/" +
            "o/+c/5P/lP+i/77/4/8BABQAIwAsAC8AMgA0ADYAOgA5ADIAKgAjAB4AHwAgACAAHQAUAAgA/P/x/+r/5//l/+P/3//Z/9X/1v/c/+X/7v/1//n/+//8//3/AQAHAA0AEAARAA4ACwAJAAkACwAOABAADgAK" +
            "AAUAAQAAAAEAAwAEAAIA///8//r/+//+/wAAAgABAP///P/6//v//P///wEAAAD9//r/9//2//j/+//9//7//P/7//r/+//9/wEABAAGAAYABQAFAAYACQALAA0ADAAKAAgABQAEAAQABAAEAAMA///8//j/" +
            "9v/2//b/9//3//b/9f/0//T/9v/5//3///8AAAEAAQACAAUACAAKAAwACwAKAAkACQAIAAgACAAHAAUAAgD///3//P/7//v/+v/4//f/9v/2//f/+f/7//z//f/9//3//v8AAAIABQAGAAcABgAFAAUABQAG" +
            "AAcABgAFAAMAAQAAAP////////7//f/7//v/+v/7//3//v///////v/9//7/AAACAAMABAADAAIAAQAAAAEAAgACAAIAAQAAAP///v/+//////////7//v/9//3//v8AAAEAAgABAAEAAAABAAIABAAEAAUA" +
            "BAADAAIAAAAAAAAAAAAAAP///v/8//v/+//8//3//f/9//z//P/9//7///8BAAIAAgACAAIAAgADAAQABQAGAAYABAADAAIAAgACAAEAAQAAAP7//f/8//v//P/8//z//P/8//z//P/9//7///8AAAEAAQAB" +
            "AAEAAQABAAEAAQABAAEAAAAAAAAAAAAAAAAAAAAAAM8ijfXqBfcJBgSr/9IAugF7/tb6T/tE/j//1v1s/Xf/tgEYAmcBJwEXAUYAKP/T/g//vf7k/cn98f5KAMsAzwAtAdEBBgKwAU4BCAGCAK//Dv/m/uH+" +
            "pf5v/qD+HP96/67/+/9oAKoApwCbALIAvgCXAGEAVABiAFUANwA4AFkAZQBIACsAKQAmAAEAzv+v/5z/ff9d/1j/a/95/3r/jv++/+3/BgAZADgAWABjAGAAYwBrAGMASwA5ADQAKwATAPv/8f/r/9n/w/+5" +
            "/7n/sf+j/5//qf+y/7T/u//Q/+f/9v8CABgAMgBBAEgAUQBeAGMAXABUAFIASwA7ACcAGwAQAP7/6f/b/9T/y/++/7f/u/+//8D/xP/Q/9//6v/y/wAAEQAeACQALAA3AD4APQA7ADsAOQAvACIAGAAPAAIA" +
            "8f/k/9z/1P/J/8L/wf/C/8L/wv/J/9P/2//i/+3/+/8HABAAGQAkAC4AMwA1ADgAOQA1AC4AKAAjABoADQACAPr/8//p/+H/3P/a/9f/1f/X/9z/3//i/+f/8P/5////BgAQABoAIAAlACoALwAwAC0AKgAn" +
            "ACEAGAAOAAcA///0/+n/4v/e/9n/1P/S/9P/1f/X/9v/4v/p/+//9v///wgADgAUABoAHwAjACQAJAAkACMAHwAaABUADwAIAAEA+v/z/+z/5v/i/+D/3f/b/9z/3//j/+j/7v/1//3/BAALABMAGgAfACEA" +
            "JAAmACYAIwAgABwAFwAQAAkAAwD9//b/7//p/+b/4v/f/93/3//g/+L/5f/q//D/9v/7/wIACQAOABIAFwAbAB4AHgAdAB0AGwAXABEADQAIAAIA+//2//H/7f/o/+X/5P/k/+T/5P/n/+z/8P/0//n/AAAF" +
            "AAoADwAUABgAGgAbABwAHQAbABgAFQARAA0ABwABAP3/+P/z/+7/6//q/+j/6P/p/+z/7v/x//X/+f/8////AQAEAAUABgAGAAYABQAFAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAvQhf+1L/uAD2/ib+Bf7+/mH/MP0w/0YApQBYALEA6QDFAYMB/gC9AJAAGgDj/67/0//N/5//iv8lAD4AdAAhAC0AGAAhALP/rv91/2D/Qf8u/17/hv+s/7P/BgAjAGkAZACEAIEAmQBkAGIAQwA/" +
            "ACAACQD3/wQA8f/t/+v/8//z/+3/3f/m/+P/3v/V/9f/1//h/93/6//5/wYABwATABsAJwAnAB4AIgAcABUACQAEAPv/+//q/+z/6f/t/+f/7f/r//f/9f/5//v/BwAEAAwACQATABQAFgASABoAFgAXABEA" +
            "DwAOAAkAAQD8//j/8v/t/+b/5v/k/+P/4P/k/+b/6//s//L/+f8AAAIACgAPABYAGAAbABwAIQAdAB0AGQAZABMADwAHAAUA///5//P/8P/r/+n/5P/k/+X/5f/l/+n/7f/y//X/+f8AAAUACQAMABEAEwAX" +
            "ABUAFwAXABcAEwARAA0ADAAGAAIA/f/7//b/8v/x/+//7v/t/+z/7//w//T/9P/5//z///8CAAUACAAKAAsADQANAA4ADQAMAAwACwAIAAYAAwACAP7//P/5//f/9v/0//L/9P/0//X/9v/3//v//f8AAAAA" +
            "BgAFAAoACAAMAAoADQAKAAsACQAHAAUAAgABAP7//f/5//r/9//3//X/9f/1//b/9v/4//r/+v/+//7/AwADAAYABwAKAAoADAANAAwADAALAAkABwAHAAIAAQD9//3/+P/4//T/9f/z//T/8v/1//X/9//4" +
            "//v//f///wIAAwAHAAgACgAKAA0ADAANAAsACwAJAAgABQAEAAEAAAD9//v/+f/4//b/9f/1//X/9f/2//b/+f/6//z//v8AAAIABAAGAAgACQAKAAoACgAKAAkACAAHAAUABAACAAAA/v/9//v/+v/5//n/" +
            "+f/5//r/+//8//z//f/+////AAAAAAEAAQABAAEA",
        };
    }
}
