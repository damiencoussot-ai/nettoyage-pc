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
// - accentué : profil 1, avec la différence entre devant et derrière grossie (deux fois au plus), et l'écho d'une petite pièce
//   sur les côtés et l'arrière seulement. Sans lui, « Accentué » ne s'éloignait du profil 1 que d'environ 1 dB et damien n'entendait
//   pas de différence en jeu (30/12/2026). Des échos de moins de 35 ms se fondent dans le son : ils ne font pas un deuxième pas, ils
//   donnent l'impression que le son est hors de la tête, alors que l'avant reste sec.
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
        /// en somme (gauche + droite) et en différence (gauche − droite), soit deux calculs au lieu de quatre. Faits par direction-pas/source/filtres_v2.py (dossier du projet).</summary>
        private readonly float[][][] filtres = new float[Dernier + 1][][];
        private readonly int canaux, fe, longueur;
        private readonly float[][] passe;        // derniers sons (centre, somme et différence de chaque paire), puis le paquet en cours
        private readonly int[] silence;          // images muettes d'affilée : une voie vide ne coûte rien
        private int actuel, cible;               // profil entendu, profil demandé
        private float part;                      // fondu du profil entendu vers le profil demandé (0 à 1)
        private float[] a = new float[0], b = new float[0], bande = new float[0];
        // échos d'« accentué » : retard (ms) et niveau, vers la même oreille puis vers l'autre (retards différents : c'est ce qui sort le
        // son de la tête). « autourSon » : ce qui vient des côtés et de l'arrière dans ce paquet ; « salle » : ses 40 dernières ms
        private static readonly float[] MemeMs = { 11.3f, 19.7f, 31.1f }, MemeNiveau = { 0.21f, 0.15f, 0.10f }, AutreMs = { 7.9f, 15.1f, 25.3f }, AutreNiveau = { 0.24f, 0.17f, 0.11f };
        private readonly int[] meme = new int[3], autre = new int[3];
        private float[] autourSon = new float[0]; private readonly float[] salle; private int posSalle; private bool salleServie, salleVide = true;

        public Son3D(int canaux, int fe)
        {
            if (!Possible(canaux)) throw new ArgumentException("5.1 ou 7.1 seulement");
            this.canaux = canaux; this.fe = fe; longueur = Math.Max(16, (int)Math.Ceiling(Points * (double)fe / FeTable));
            // place prévue pour des paquets de 20 ms (toute la réserve de la capture) : rien à agrandir dans le fil du son
            int place = fe / 50 + 1; a = new float[2 * place]; b = new float[2 * place]; bande = new float[place]; autourSon = new float[2 * place];
            for (int k = 0; k < 3; k++) { meme[k] = (int)(MemeMs[k] * fe / 1000); autre[k] = (int)(AutreMs[k] * fe / 1000); }
            salle = new float[2 * (fe / 25)];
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
            if (bande.Length < n) { bande = new float[n]; autourSon = new float[2 * n]; }
            salleServie = false;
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
            // échos pas servis : le passé de la pièce ne doit pas ressortir au prochain passage sur « accentué »
            if (!salleServie && !salleVide) { Array.Clear(salle, 0, salle.Length); salleVide = true; }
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
            bool piece = profil == Accentue; var s = piece ? autourSon : r;
            if (piece) Array.Clear(s, 0, 2 * n);
            for (int c = 4; c < canaux; c += 2)
            {
                int place = c == 6 ? 0 : 2;
                if (Filtrer(c, f[place], n)) for (int i = 0; i < n; i++) { s[2 * i] += bande[i]; s[2 * i + 1] += bande[i]; }
                if (Filtrer(c + 1, f[place + 1], n)) for (int i = 0; i < n; i++) { s[2 * i] += bande[i]; s[2 * i + 1] -= bande[i]; }
            }
            if (piece) Piece(s, n, r);
        }

        /// <summary>Ajoute à « r » les côtés et l'arrière, et leurs échos.</summary>
        private void Piece(float[] s, int n, float[] r)
        {
            salleServie = true; salleVide = false;
            int l = salle.Length / 2, p = posSalle;
            for (int i = 0; i < n; i++)
            {
                float g = s[2 * i], d = s[2 * i + 1];
                salle[2 * p] = g; salle[2 * p + 1] = d;
                for (int k = 0; k < 3; k++)
                {
                    int m = p - meme[k]; if (m < 0) m += l;
                    int o = p - autre[k]; if (o < 0) o += l;
                    g += MemeNiveau[k] * salle[2 * m] + AutreNiveau[k] * salle[2 * o + 1];
                    d += MemeNiveau[k] * salle[2 * m + 1] + AutreNiveau[k] * salle[2 * o];
                }
                r[2 * i] += g; r[2 * i + 1] += d;
                if (++p == l) p = 0;
            }
            posSalle = p;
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
            "AAAAAAAAAAAAAAAAAAAAALIokPgg/Nz/sgIfBBkE4wIRAW3/nf68/l///v9aAH0AeQBOAAkA2v/j/wUA9f+W/xz/1f7b/g7/Uf+k/wsAYgCAAGkAWQB7AL4A5gDWAKQAbQAwAOX/oP+K/6//5f/6/+" +
            "X/yv/D/8j/xv++/8b/3f/o/9X/tf+v/83/+P8TAB4AJwA0ADYAKgAfACgAPwBKADoAGgACAPn/9v/y//H/+P////j/5f/T/9L/3//t//P/8//w/+//7P/s//P/AwAUABwAGQAQAAkACgAPABYAGgAa" +
            "ABUACwAAAPj/9v/7/wEAAgD7//D/6f/o/+z/8v/4//3/AAD+//j/9v/7/wcAEgAVABIADgAMAAoACAAJAA4AEwARAAgA/f/5//v//v/+//3/+//4//P/7f/s//P/+/8AAP//+//6//z///8DAAgADQ" +
            "APAAwABwAEAAUACgAOAA4ACwAHAAIA/f/7//z//v8AAP7/+f/0//L/8//3//z///8AAP///f/8//3/AAAFAAkACgAHAAMAAQADAAYACAAIAAcABAAAAPv/+f/7//7/AAD+//n/9v/2//f/+f/8/wAA" +
            "AgABAP7/+//9/wIABgAIAAcABQADAAEAAAABAAUABwAGAAIA/f/6//v//P/+///////9//r/9v/2//n//f8BAAEAAAD+//3//v8AAAMABgAIAAYAAwABAAAAAgAEAAYABAACAP///P/7//z//v8BAA" +
            "EAAAD8//r/+v/8////AQABAAEAAAD+//3///8CAAUABgAEAAEAAAAAAAEAAgAEAAQAAwAAAP3//P/9/wAAAQABAP///v/8//z//f///wIAAwACAP///v/+/wAAAwAEAAQABAACAAAA//8AAAIABAAE" +
            "AAIA///+//3//v///wAAAQAAAP7//P/8//3///8BAAIAAQD///7//v8AAAEAAwAEAAMAAQD/////AAACAAMAAgABAAAA////////AAABAAEAAAD///////8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABpBCYD2QIvAsYByAHNAXYB9QCpAJsAlABbAAcA6P8OADcAOAASAOr/5v/z/+z/" +
            "2P/F/7r/u/+5/6//s//L/+3/FQAwADsARwBXAGEAZQBeAE8ARQA0ABUA9f/d/9T/2v/e/93/3//i/+T/4//f/93/4f/l/+T/4//k/+r/9f///wgAEQAXABoAGgAYABcAGQAaABgAEgAKAAEA+//1//" +
            "D/7f/s/+r/5v/i/+D/4f/l/+j/6v/t/+//8f/z//b/+/8CAAgADAAOABAAEQAUABUAFwAYABcAFAAQAA0ACwALAAsACgAIAAQAAAD+//3//P/9//7/AAAAAAAA/////wIABAAGAAYABgAGAAYABQAE" +
            "AAUABQAEAAEA/v/7//n/+P/3//b/9f/0//T/8//z//T/9f/3//j/+f/5//r/+v/8//3///8BAAIAAwAEAAQABgAHAAgACAAJAAgABwAFAAQAAwACAAIAAQAAAAAAAAAAAAEAAQACAAIAAgACAAIAAg" +
            "ACAAIAAwACAAIAAgADAAQABAAFAAUABQAEAAIAAQAAAP/////+//3//f/8//z/+//7//v//P/8//z//P/9//7///////////////7//f/9//7//////////v/+//7//v/+/////////////v/+////" +
            "//8AAAAAAAABAAEAAQACAAIAAwADAAMAAwADAAIAAgACAAMAAgABAAAA//////////8AAAAAAAAAAAAA////////AAAAAAAAAAAAAAAAAAABAAEAAgACAAIAAgACAAIAAgACAAIAAQABAAAA//////" +
            "7//v/+//7//v/+//7//v/+//7///////////////////8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAPQjnfZOBUQJCQQDABABHAJv/0D8qfxK" +
            "/yAAxP43/sb/fgGjAfQAtgCfAOz/Ff/6/k7/GP91/nr+dv95AMgAxgAOAXgBhQFEARMB6wCAAOb/h/96/2j/Jv/7/hz/Wf92/4n/v////xQACAARAC4ANAAbAA8AIgAwACYAHwA1AFEAUQBAADsAQA" +
            "A0ABgAAwD4/+P/w/+x/7b/uv+x/6z/vP/V/+L/6f/6/xEAHAAcACMAMQA2AC4AKAAsAC4AJAAZABcAFwANAP//+f/3/+//4f/a/9v/2f/S/8//1v/e/+D/4//u//v/AwAHABEAHQAiACIAJQArACwA" +
            "JgAhACAAHQATAAkAAwD///b/7P/m/+X/4v/c/9v/3//i/+L/5P/s//T/9//7/wQADAARABMAGAAeACAAHQAcAB0AGwAUAA4ACgAHAP//+P/1//P/7v/p/+f/6f/o/+b/5//s//D/8v/2//z/AwAGAA" +
            "kADwAUABYAFgAXABgAFwATABAADwALAAUAAAD+//z/9v/x//D/7//t/+v/6//s/+3/7f/v//T/+f/7////BQALAA0AEAATABcAFwAWABUAFAASAA0ACQAGAAIA/P/4//b/9P/w/+3/7f/u/+7/7f/u" +
            "//L/9f/3//n//v8DAAUABwALAA4AEAAPABEAEwASAA8ADQAMAAsABgACAP7//P/4//T/8v/x/+//7f/t//D/8v/y//X/+f/9/wAAAwAHAAoADAAOABAAEQARAA8ADgANAAsACAAFAAMAAAD8//n/9/" +
            "/1//P/8f/x//H/8v/y//P/9v/4//r//f8BAAQABgAIAAsADQAOAA4ADgAPAA0ACwAKAAgABQACAP///f/7//j/9v/1//T/8//y//P/9P/1//f/+f/8//7/AAACAAUACAAJAAoADAANAAwADAALAAoA" +
            "CQAGAAQAAgAAAP3/+//6//j/9//2//b/9//4//j/+v/8//3//v///wAAAQABAAIAAgACAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/w0IApsBCgJLAtYBSQBi/y" +
            "YBEf7P/g3/GQDe/wEA8P7OAMwA6AAkADAAtf8eADz/8f+g//D/cP9HADgAOAGNAAEBiQALAWYArAD1/zMAl/+q/1f/pf9b/5H/Yf+0/6X/2v+8/wAA3/8FANX/BwDr/xMA5f8cAAoAOAAWAEQANQBe" +
            "ADUARQApADoAEQASAO//9v/V/9L/xP/T/8r/0P/K/+H/5v/z/+//AQACAAwABQAQABAAGAAPABYAFgAdABYAFwATABUACwAHAP///v/z//D/6v/s/+f/6f/p//D/8v/2//r/AQAHAAgADQAPABUAEg" +
            "AUABMAFwASABIADgAQAAsABwABAAIA/P/5//L/9P/x//H/7P/w//D/8//w//X/9v/8//r///8AAAcABQAJAAgADgAKAAsABwAKAAQABAD9////+v/6//X/+P/z//b/8v/2//X/9//0//n/+P/8//v/" +
            "AAABAAcABgANAA0AEgAQABQADwAUAAwADQAHAAgAAQAAAPz//v/5//r/9f/6//b/+f/1//n/+P/7//j//v/9/wIAAQAGAAYACwAJAAsACwANAAkACQAHAAcABAACAP/////6//n/9f/3//L/8//u//" +
            "P/8P/0//H/9v/3//v//P///wIABAAGAAYACQAIAAkACAAKAAkACQAHAAcABwAFAAQAAQABAP3//v/6//r/9//4//b/9//5//r/+//+/wEAAwAGAAYACgAJAAwACgANAAoACwAHAAgABAAFAAEAAAD9" +
            "//z/+v/5//j/9v/2//X/9v/2//f/9//5//r//P/+/wAAAgADAAUABgAHAAcACAAHAAgABwAGAAQABAACAAEA///+//3//P/6//r/+f/5//j/+P/5//r/+v/8//3///8AAAIABAAGAAYABwAHAAgACA" +
            "AHAAYABgAEAAMAAgABAAAA//////7//v/+//7//v//////",
            "AAAAAAAAAAAAAAAAAAAAAJAgngFC/kj9xf8zA80E4wNzASv/mf7h/00BVwGiALMAMwFjACD+g/z9/HH+Gv/5/j3/KADKAJAADwAYAKwAIwEKAZIAOAAxAEkAQwAxAEgAgwCZAFoA5v+H/2r/fv+Q/4" +
            "P/bf9y/5D/ov+g/7H/7/87AFwASQAtAC8ASgBiAGoAaQBnAF8ARwAhAAIAAAAVACUAGQD1/9P/xP/D/8f/zf/c//D/+//z/+P/4//7/x8ANwA7ADMAKwAnACIAHwAkADEAOwAyABgA/f/w//T//P/9" +
            "//b/7P/i/9b/yv/I/9T/6f/3//b/7P/m/+z/+/8LABcAHwAjACEAFgAMAAsAFQAhACEAFAABAPL/6v/n/+b/5//p/+f/3f/P/8f/zP/b/+r/8f/x/+//7//z//n/AwAQABwAHwAYAA0ABwAKABEAFQ" +
            "ATAAsAAgD3/+7/6f/q//H/9v/y/+j/3//e/+T/7//4//7/AgADAAEAAAAEAA4AGwAiACAAGAARAA8AEAASABMAFAARAAkA/f/z//H/9//9//7/+v/0//H/8P/x//b///8HAAoABwADAAIACAARABgA" +
            "HAAbABcAEgAOAAwADwASABMADQADAPr/9P/z//b/+f/6//f/8v/s/+n/7P/z//z/AQABAP7/+//7/wAABwAQABQAFAAPAAkABAACAAUACgALAAYA/f/1/+//7f/v//L/9f/0//D/6//o/+v/8v/6/w" +
            "AAAQAAAP7//v8AAAYADAAQABEADQAHAAIAAgAEAAcABwADAP7/9//y//H/8//3//r/+v/2//L/8f/0//n/AAAFAAYABQADAAIABAAJAA8AEwASAA4ACQAGAAYACAAKAAoACAADAP3/+P/3//n//f//" +
            "//3/+v/2//X/9//7/wEABQAGAAUAAgABAAMACAANABAADwALAAcABAAEAAUABwAIAAYAAQD7//f/9//5//z//f/8//r/+f/4//n//P///wEAAQAAAP////8AAAEAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACjAysBjQItAaICoQCiAswAugGIALQBaABFAaAAyQBMAKEAGAAGALv/yf+e/67/g/+l/7j/" +
            "0f/d/9z/9/8DACUAEAAgAB8ANgA1ADMANQA1AD8ANgAqABUADAACAPL/6P/a/9n/2P/U/9H/0f/Y/9z/5//p//P/+f8BAAgADgAVAB0AJgAmACkAKgAoACQAIgAfABkAEwALAAIA/f/6//b/8//y//" +
            "P/8v/v/+v/6//t//D/8f/0//X//P/+/wIAAwAKAA4AEgAQAA8ADQAOAAsADAAKAAoACAAHAAEA/v/7//r/+P/3//X/9f/z//X/9f/5//v/AQADAAYABwAJAAoACwAOAA0ADgAMAAoACAAGAAQAAQD/" +
            "//3/+v/3//P/8v/x//P/8f/z//T/9v/2//f/+v/8////AAABAAAAAQABAAEAAQAAAAAA///9//v/+f/5//f/9//0//T/8v/y//L/8v/0//X/+P/4//r//P/+/wAAAgAFAAYACQAJAAoACwALAAsACw" +
            "AKAAkABwAGAAQABAACAAIAAQAAAP//////////AAABAAEAAgACAAMABAAGAAcACQAKAAoACwALAAsACwALAAsACQAIAAYABQAEAAIAAQD///7//P/6//j/9//3//f/+P/4//j/+f/6//v//f///wEA" +
            "AgADAAMABAAEAAQABQAFAAQABAACAAEA///9//z/+//6//n/9//3//f/9//4//n/+v/7//v//P/9////AAACAAIAAwADAAMAAwADAAMAAwACAAEAAAD///7//f/8//z//P/7//v/+//7//z//f/+//" +
            "//AAABAAIAAwAEAAUABgAGAAcABwAHAAYABgAGAAYABQAEAAMAAgABAAAAAAAAAP//////////////////AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAFAndfdO/icEsgboBTwDXgCP/lX+R/82" +
            "AAwAx/6E/Vf9Qf5Q/7r/iP87/yb/SP+m/1EAHgGTAWoB+ADfAEwBvgGgAfQAOQDN/53/cP9E/zr/Qv8s//X+5v40/6//7//S/6D/rv/7/0UAYwBrAHsAjQCMAH8AgwCYAJQAWgAHANP/0P/d/9L/rv" +
            "+P/4v/mf+s/8D/1f/k/+b/4v/p/wMAIwA0ADEAJQAgACkAOABBADsAKQAUAAgABwAKAAcA/f/w/+b/4P/h/+j/8P/y/+j/3P/c/+r/+P/7//P/7f/w//r/AgAHAAwAEAAQAA0ADgAYACQAJQAcABEA" +
            "DgATABcAEgAIAP7/9//x/+7/7f/t/+n/4v/c/93/5P/t//H/8v/y//X//v8IABIAFgAWABUAFwAcAB8AHgAbABUADgAIAAQAAgAAAPr/8P/o/+b/6f/r/+n/5v/m/+n/7//0//r/AAAFAAYACAAMAB" +
            "QAGQAZABUAEgASABQAEwAPAAsABQAAAPv/+P/3//X/8P/r/+n/6v/s/+//8f/y//P/9f/6/wAABgAIAAkACgANABEAEwATABIAEQAPAAwACgAKAAgABAD+//n/+P/5//f/8//v/+7/7//w//H/8v/1" +
            "//f/+P/5//7/BAAJAAoACgALAA4AEgATABIAEAAOAAsACQAHAAQAAQD8//f/9P/y//L/8v/x/+//7//w//T/+P/7//3//v8BAAQACAALAA4ADgAOAA0ADQANAA0ADAAIAAQAAQAAAP///f/6//f/9f" +
            "/0//P/9P/1//X/9f/1//f/+v/+/wEAAgACAAQABwAJAAsADAAMAAsACgAKAAoACQAIAAUAAgD///7//f/7//n/9v/0//P/9P/1//b/9v/3//j/+//9/wAAAwAFAAYABwAJAAsADQANAAsACgAJAAkA" +
            "CAAFAAIAAAD+//v/+f/4//j/9//2//b/9v/4//r/+//8//3///8AAAEAAgACAAIAAgACAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA8xB++4wEegHyApwChP60/0" +
            "AD0P+k/rX+wf6gAND/Wf/0/pT/z/8HACYAqv+gAA0AEABQAI0AKgHlAM0AYwCjAK0AjwBGAN//5f+T/4X/Z/+I/5f/lf+G/3b/t//Q//j/1//l//L//f8cABQAQgA9AEkAMwAwAEEAOwA3AAUA+v/j" +
            "/+P/2//S/9T/zf/S/8f/2P/h//n/9//z//f/+P8SAA8AHwAZAB4AHAAWACMAHQApABcAEwAKAAQACgAAAAYA/P/7//H/8v/2//r//v/y//b/8v/8//v/+/////7/AwD7/wMAAQALAAoABAAGAAEADA" +
            "AHAAcAAQABAAIA/v////f//f/3//X/8f/v//T/8v/z/+z/8f/x//b/+f/2//7//P8CAAIACAAMAA4AEQAOABMAEQAVABQAEwARAAwACgAGAAcAAgAAAPr/9v/1//P/9f/y//X/8f/0//X/9//+////" +
            "BAABAAYACAALAA4ACwAPAAsACwAJAAcABwAEAAIA/P/6//f/9//0//P/8f/w//H/8f/0//T/+f/4//v//////wYABAAJAAgACwAMAAoADQAJAAsABgAGAAUAAgACAP3//f/6//v/+v/4//j/9//5//" +
            "n/+//8//////8AAAIAAwAHAAcACQAHAAkACQAIAAoABwAJAAUABQADAAEAAgD+//7/+v/6//n/+P/4//b/+P/3//f/9//5//v//P/+//7/AAABAAMABAAGAAcABwAHAAcABwAHAAYABAADAAIAAQD/" +
            "//7//f/8//v/+f/6//n/+v/6//r/+//8//7///8BAAIAAwAEAAUABwAHAAgABwAHAAYABgAGAAQAAwABAAAA/v/9//z/+//6//n/+P/4//n/+v/7//v//P/+////AQACAAMABAAFAAYABQAGAAYABQ" +
            "AEAAMAAwACAAEAAAD//////v/+//7//v/+////////////",
            "AAAAAAAAAAAAAAAAAAAAAGsoEvjS++X/HAO2BJEEHwMnAXD/f/5w/gf/1/97AL4AowBZABQA9P/4/wAA6/+n/0L/4P6r/r3+FP+S/w0AZACMAJQAlQCmAMwA9wALAfAAowA1AMj/fv9p/4T/t//i//" +
            "L/4//E/6v/p/+8/93/9v/5/+X/yP+0/7r/2v8KADcAUABRAEAALQAnADAAQwBRAE0AMwALAOX/0P/Q/+L/9v////b/4f/L/8L/yv/h//r/CgAJAPv/6//m//D/BwAhADEAMQAiAA8AAgACAA8AHgAl" +
            "AB4ACwDz/+L/3//p//f/AAD+//H/4f/X/9r/6f/9/wwAEAAJAP3/9v/5/wcAGQAmACgAHQANAAAA/f8DAA4AFgATAAcA9v/p/+T/6//2//7////3/+r/4v/i/+z//P8JAA4ACgABAPr/+/8EABEAGw" +
            "AdABYACgAAAPz/AQAKABEAEAAHAPr/7//q/+7/9////wAA+v/x/+n/6f/x//7/CQAOAAsAAwD9//z/AgAMABQAFgARAAcA/v/7//7/BQALAAsABAD5//D/7P/w//j///8AAPz/9f/v/+//9v8AAAoA" +
            "DgALAAUA///+/wMADAATABQADgAFAP3/+v/9/wMACAAIAAIA+f/x/+7/8v/5/wAAAgD///j/8v/x//b///8IAAwACgAEAP///f8CAAkAEAASAA4ABgD+//r//P8BAAYABgACAPn/8v/w//P/+f8AAA" +
            "MAAQD7//b/9f/5/wEACAAMAAoABQD///3/AAAGAAwADQAKAAQA/f/6//v/AAAEAAUAAgD7//X/8v/0//r/AAADAAEA/P/4//f/+/8BAAcACwAJAAUAAAD+/wEABgAKAAwACQADAP3/+v/7////AwAE" +
            "AAEA/P/2//T/9v/7/wAAAgABAP3/+f/4//v/AQAGAAkACAAEAAAA/v8AAAUACQAKAAgAAgD9//v//P8AAAMAAwABAP3/+v/6//v//v8AAAEAAAD///7//v///wAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABhBBIDvQIWAr0B0gHnAZcBGAHJALMAmgBQAPH/1f8FADgAPgAcAPr/+f8DAPX/" +
            "3f/J/73/uP+t/5z/oP+9/+X/EQAzAEYAWABoAHAAdQByAGYAWQBBABsA9f/X/8n/zP/T/9f/3P/f/97/3f/c/93/4//o/+j/6P/o/+r/8//+/wwAGQAhACQAIwAhAB8AHwAgAB4AGAAOAAAA9P/s/+" +
            "j/5v/l/+T/4v/e/9v/2//f/+b/7P/x//T/9f/2//n//v8GAA4AEwAWABYAFAAUABUAFwAZABcAEwAOAAgABQAEAAQABAADAAAA/P/5//f/+P/7////AwAEAAMAAgACAAQACAALAA0ADAAKAAcABQAD" +
            "AAMABAACAAAA+//2//P/8f/x//L/8v/x//D/7//v//H/9P/3//v//f/9//z//f/+/wEAAwAGAAcABgAFAAQABAAFAAcACAAHAAUAAwAAAP7//v/+///////+//3//f/+/wAAAwAFAAYABgAFAAUABQ" +
            "AFAAYABwAGAAUABAADAAMAAwAEAAQABAACAP///f/7//v//P/8//z//P/6//r/+v/7//3//////wAAAAAAAAEAAgADAAQAAwABAP///v/9//3//v/+//7//P/7//r/+v/7//z//v/+//7//f/9//7/" +
            "//8BAAMABAAEAAQABAAEAAUABgAHAAcABgAEAAMAAgABAAIAAQAAAP7//P/7//v//P/9//7///////7//v///wAAAQACAAMAAwADAAIAAgADAAQABAAEAAQAAgABAAEAAQABAAEAAAD///3//P/7//" +
            "v//P/9//3//f/9//3//f/+/wAAAQABAAEAAQABAAEAAQACAAIAAgABAAEAAAD/////AAAAAAAA////////////////AAAAAAAAAAAAAAAAAAAAAAAAAAAAABwjEPZiBpAKuwRjAIUBawIj/2X7vfuZ" +
            "/oP/Cf6L/Yf/wQEmAngBPAEvAWIARP/t/if/1f75/dn9/f5ZAOEA7ABRAf0BOwLtAY8BSgHDAOr/Pf8I//T+qP5g/oD+7P4+/2j/rf8VAFYAUwBKAGUAeQBYACsAJwA+ADwAJwAyAF0AcgBeAEgATQ" +
            "BOACwA+//a/8X/ov98/3D/fP+C/33/if+y/93/8/8DACIAQwBQAE8AVgBjAGAATgBBAEIAPgArABcAEAAMAPv/5f/a/9f/zP+6/7H/tf+4/7T/tf/E/9b/4P/p//z/EwAiACkAMwBDAEsASABEAEYA" +
            "RAA4ACkAIAAZAAoA9v/p/+P/2f/L/8P/w//F/8L/wv/L/9f/3v/k//D/AAALABIAGgAnADAAMgAzADcAOQAzACoAJAAfABUABgD7//X/7f/i/9n/1v/W/9L/z//S/9n/3f/g/+f/8v/8/wIACQAUAB" +
            "4AIwAlACoALQAsACcAJAAhABsAEQAIAAIA/P/z/+v/5v/j/9//2//a/93/3v/e/+H/6P/u//P/+P8BAAoAEQAWAB0AIwAmACYAJgAmACMAHQAWABEACwACAPj/8v/u/+n/4//f/97/3//f/+D/5P/p" +
            "/+3/8f/4////BQAKAA8AFQAZABsAHQAeAB8AHgAbABcAEwAOAAkABAD9//b/8P/s/+n/5f/h/+D/4f/j/+X/6f/u//T/+f///wcADQASABUAGQAcAB4AHQAbABoAFwASAA4ACQAFAP//+P/0//H/7f" +
            "/p/+b/5v/m/+b/5//r/+//8v/2//z/AgAGAAoADwATABcAGAAZABkAGQAXABMAEAANAAkAAwD+//r/9v/x/+7/7P/q/+n/6P/p/+z/7v/w//T/+f/9/wEABQAKAA4AEQASABUAFgAWABUAEwASAA8A" +
            "CwAHAAMA///7//b/9P/y/+//7v/u/+//8f/y//T/9//6//z///8BAAIAAwAEAAQABAAEAAMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAqw2vAeoBvwLdAhECZACH/x" +
            "kBq/1D/pz+0f+W/6v/wP7rABsBNwFjAG0A8P86AC//0P97/7v/J/8GACUAUgG0ACoBxgBlAcEA6gAXAEUAkv+C/xH/Xf8a/03/GP98/43/2P+//woA/P8sAPX/GwAAACwA9v8fAAwARQAnAE8AQQB0" +
            "AE8AVgAwAEAAGAAMANn/2f+5/7L/nP+s/6z/uv+1/9H/5P/9//z/DgAVACgAIAAlACQAMAAlACQAHwAoACEAGwARABMACgAAAPH/7v/l/9//0v/U/9X/2f/X/9//6v/1//z/AwAQABgAHwAfACUAJw" +
            "ApACMAIwAgAB8AFQARAAsACAD9//f/8P/u/+X/4v/e/+H/3v/h/+H/6v/s//P/9f///wMACgAKABIAFAAZABYAGgAXABkAEQAPAAgABwD8//n/8v/y/+v/6v/l/+r/5//p/+j/7v/v//T/8//7//7/" +
            "BQAFAA4AEAAZABgAHQAcACEAGQAbABMAFAAKAAYA/v/9//b/9P/u//H/7P/v/+v/8P/v//P/8f/3//j////+/wUABwANAA4AEwATABYAFAAVABIAEQANAAkABQADAP3/+v/z//P/7v/u/+j/6v/n/+" +
            "v/6P/u/+7/9P/1//v///8EAAcACgANAA8AEQAQABEAEAAQAA0ADAAKAAgABQADAAEA/P/7//b/9//z//L/7//w//D/8v/1//f/+////wMABgAMAA0AEQARABQAEgAUABAAEAAMAAsABQAFAAAA/v/5" +
            "//f/9P/z//H/7//v/+//8P/w//L/9f/3//r//f8AAAQABgAIAAsADQAOAA0ADgANAA0ACgAIAAYABAABAP7//P/6//f/9v/0//T/8//z//L/9P/2//f/+f/8//7/AQADAAYACQALAAwADQANAA0ADA" +
            "AKAAkACAAFAAMAAQAAAP7//f/8//z//P/8//3//f/+//7/",
        };
    }
}
