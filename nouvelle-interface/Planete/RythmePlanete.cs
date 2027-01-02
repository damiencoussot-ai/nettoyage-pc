// Velox 5 - Planète vivante : combien d'images par seconde, et quand s'arrêter.
// Le frein : chaque image a un coût mesuré (processeur, carte graphique) ; la planète choisit directement la cadence qui
// tient dans son budget. Sur un PC qui peine, le profil automatique passe aussi au dessin allégé de « PC modeste ».
// La vue : si d'autres fenêtres couvrent l'écran de la planète, personne ne la voit, elle ne dessine plus rien.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed class RythmePlanete
    {
        internal static readonly int[] Marches = { 60, 45, 30, 20, 15, 10, 6 };
        /// <summary>Au repos, elle bouge si lentement (quelques pixels par seconde) que 30 images par seconde suffisent.</summary>
        public const int Repos = 30;
        /// <summary>En dessous, le PC peine : dessin allégé (profil automatique).</summary>
        public const int SeuilAllege = 20;
        public const double BudgetGpu = 12;
        /// <summary>Part du processeur entier au-delà de laquelle elle gêne vraiment le PC.</summary>
        public const double PartMax = 3.5;

        private readonly int max, coeurs; private readonly bool auto;
        /// <summary>Cadence la plus haute que le budget permet.</summary>
        public int Plafond { get; private set; }
        public bool Allege { get; private set; }
        public double Cpu { get; private set; } = -1;
        public double Gpu { get; private set; } = -1;
        // une mesure isolée ne prouve rien (un pic d'une autre tâche suffit) : on ralentit à la deuxième de suite. Une remontée
        // qui n'a pas tenu fait attendre deux fois plus longtemps la suivante, sinon la cadence oscille sans fin.
        private const int AttenteMax = 64;
        private int lourdes, bonnes, attente = 1; private bool remontee;

        public RythmePlanete(int max, int coeurs, bool auto, bool dejaAllege = false)
        {
            this.max = max; this.coeurs = Math.Max(1, coeurs); this.auto = auto;
            Plafond = max; Allege = auto && dejaAllege;
        }

        /// <summary>Ce qu'elle peut prendre pour dépasser la cadence de repos : un cœur le temps que la souris
        /// la touche, et jamais plus de PartMax. (Un demi-cœur la bridait à 30 ou 45 sur un PC à 24 fils.) Jusqu'à 30
        /// images par seconde, seul PartMax compte : la limite en cœurs bridait à 10 ou 15 images, dessin allégé, un PC à
        /// 24 fils où la planète prenait 1 % du processeur.</summary>
        public double BudgetCpu { get { return Math.Min(PartMax, 100.0 / coeurs); } }

        /// <summary>Part du budget que prendrait cette marche (1 = tout le budget).</summary>
        private double Charge(int marche, double cpu, double gpu, double ips)
        {
            return Math.Max(cpu / (marche > Repos ? BudgetCpu : PartMax), gpu >= 0 ? gpu / BudgetGpu : 0) / ips * marche;
        }

        /// <summary>Images par seconde à dessiner maintenant.</summary>
        public int Cadence(bool touche, bool batterie)
        {
            int f = Math.Min(Plafond, touche ? 60 : Repos);
            return batterie ? Math.Min(15, f) : f;
        }

        /// <summary>Une mesure : part du processeur et de la carte graphique (-1 : inconnue) avec « ips » images par seconde
        /// réellement dessinées. Vrai si quelque chose a changé.</summary>
        public bool Mesurer(double cpu, double gpu, double ips)
        {
            Cpu = cpu; if (gpu >= 0) Gpu = gpu;
            if (ips < 1) return false;
            int avant = Plafond; bool allegeAvant = Allege;
            var marches = Marches.Where(m => m <= max).ToArray();
            int tient = marches.FirstOrDefault(m => Charge(m, cpu, gpu, ips) <= 1);
            if (tient == 0) tient = marches[marches.Length - 1];
            if (tient < Plafond)                                        // trop lourd, deux fois de suite : la bonne cadence tout de suite
            {
                bonnes = 0;
                if (++lourdes < 2) return false;
                if (remontee) attente = Math.Min(AttenteMax, attente * 2);
                Plafond = tient; lourdes = 0; remontee = false;
            }
            else
            {
                lourdes = 0;
                int suivante = marches.Where(m => m > Plafond).DefaultIfEmpty(0).Min();
                if (suivante == 0 || Charge(suivante, cpu, gpu, ips) > .75) bonnes = 0;
                else if (++bonnes >= attente) { Plafond = suivante; bonnes = 0; remontee = true; }   // ça va mieux : une marche à la fois, avec de la marge
            }
            if (auto && Plafond < SeuilAllege) Allege = true;           // (gardé : sinon elle changerait d'aspect sans arrêt)
            return Plafond != avant || Allege != allegeAvant;
        }
    }

    /// <summary>Ce que la planète a mesuré sur ce PC : montré dans Velox, et repris au démarrage suivant (sept jours) pour ne
    /// pas recommencer trop fort sur un PC qui peine.</summary>
    internal static class BilanRythme
    {
        private static string Fichier { get { return Path.Combine(Chemins.Local, "planete-rythme.json"); } }
        public sealed class Etat { public bool Allege; public int Ips; public double Cpu = -1, Gpu = -1; public DateTime Le; }

        /// <summary>Règles du jugement : un bilan fait avec d'autres règles ne compte plus (les premiers essais de la 5.35 disaient « ce
        /// PC peine » à des PC puissants ; jusqu'à la 5.39, le temps de processeur compté par Windows était faux).</summary>
        private const int Version = 3;

        public static void Ecrire(Etat e)
        {
            try
            {
                Directory.CreateDirectory(Chemins.Local);
                FichierSur.Ecrire(Fichier, Json.Ecrire(new Dictionary<string, object> { { "v", Version }, { "allege", e.Allege }, { "ips", e.Ips }, { "cpu", Math.Round(e.Cpu, 2) }, { "gpu", Math.Round(e.Gpu, 1) }, { "le", DateTime.Now.ToString("o") } }));
            }
            catch { }
        }
        /// <summary>Dernier bilan, ou null (absent, illisible, plus de sept jours).</summary>
        public static Etat Lire()
        {
            try
            {
                if (!File.Exists(Fichier) || !(Json.LireFichier(Fichier) is Dictionary<string, object> d) || Json.Long(d, "v") != Version) return null;
                DateTime le;
                if (!DateTime.TryParse(Json.Texte(d, "le"), null, System.Globalization.DateTimeStyles.RoundtripKind, out le) || (DateTime.Now - le).TotalDays > 7) return null;
                return new Etat { Allege = Json.Bool(d, "allege"), Ips = (int)Json.Long(d, "ips"), Cpu = Json.Double(d, "cpu"), Gpu = Json.Double(d, "gpu"), Le = le };
            }
            catch { return null; }
        }
        /// <summary>Profil changé : la planète juge ce PC de nouveau.</summary>
        public static void Oublier() { try { File.Delete(Fichier); } catch { } }
    }

    internal static class VuePlaneteLibre
    {
        private delegate bool ParFenetre(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] private static extern bool EnumWindows(ParFenetre proc, IntPtr p);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribut, out Bureau.RECT r, int taille);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribut, out int v, int taille);

        /// <summary>Sous cette part de l'écran encore visible (joints entre deux fenêtres, coins arrondis), rien ne se voit.</summary>
        internal const double Negligeable = .02;

        /// <summary>L'écran principal (hors barre des tâches) est-il caché par une ou plusieurs fenêtres ordinaires ?</summary>
        public static bool Couverte()
        {
            try
            {
                var zone = new Bureau.RECT();
                if (!Bureau.SystemParametersInfo(0x30, 0, ref zone, 0)) return false;   // SPI_GETWORKAREA
                var fenetres = new List<Bureau.RECT>();
                EnumWindows((h, _) =>
                {
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    long style = GetWindowLongPtr(h, Bureau.GWL_STYLE).ToInt64(), ex = GetWindowLongPtr(h, Bureau.GWL_EXSTYLE).ToInt64();
                    if (!Opaque(style, ex) || FenetreCouverte5.Bureau(Bureau.Classe(h))) return true;
                    int cachee; if (DwmGetWindowAttribute(h, 14, out cachee, 4) == 0 && cachee != 0) return true;   // DWMWA_CLOAKED : autre bureau virtuel, application en veille
                    Bureau.RECT r;
                    if (DwmGetWindowAttribute(h, 9, out r, 16) == 0) fenetres.Add(r);   // DWMWA_EXTENDED_FRAME_BOUNDS : sans l'ombre
                    return true;
                }, IntPtr.Zero);
                return Reste(zone, fenetres) < Negligeable;
            }
            catch { return false; }
        }

        /// <summary>Une fenêtre ordinaire (avec un cadre), jamais une surcouche transparente. Dans le doute : non, la planète continue.</summary>
        internal static bool Opaque(long style, long etendu)
        {
            return (style & (Bureau.WS_CAPTION | Bureau.WS_THICKFRAME)) != 0 && (etendu & (0x20 | Bureau.WS_EX_LAYERED)) == 0;   // WS_EX_TRANSPARENT
        }

        /// <summary>Part de la zone (0 à 1) que les fenêtres laissent voir.</summary>
        internal static double Reste(Bureau.RECT zone, IEnumerable<Bureau.RECT> fenetres)
        {
            double total = Aire(zone);
            if (total <= 0) return 0;
            var libres = new List<Bureau.RECT> { zone };
            foreach (var f in fenetres)
            {
                var suite = new List<Bureau.RECT>();
                foreach (var l in libres)
                {
                    int g = Math.Max(l.Left, f.Left), h = Math.Max(l.Top, f.Top), d = Math.Min(l.Right, f.Right), b = Math.Min(l.Bottom, f.Bottom);
                    if (g >= d || h >= b) { suite.Add(l); continue; }
                    if (h > l.Top) suite.Add(R(l.Left, l.Top, l.Right, h));
                    if (b < l.Bottom) suite.Add(R(l.Left, b, l.Right, l.Bottom));
                    if (g > l.Left) suite.Add(R(l.Left, h, g, b));
                    if (d < l.Right) suite.Add(R(d, h, l.Right, b));
                }
                libres = suite;
                if (libres.Count == 0) return 0;
            }
            return libres.Sum(Aire) / total;
        }
        private static double Aire(Bureau.RECT r) { return Math.Max(0.0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top); }
        private static Bureau.RECT R(int g, int h, int d, int b) { return new Bureau.RECT { Left = g, Top = h, Right = d, Bottom = b }; }
    }
}
