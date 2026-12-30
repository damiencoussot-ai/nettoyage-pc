// Velox 5 - Planète vivante : la scène (simulation + dessin SkiaSharp).
// Le PC devient une petite planète : le stockage est la forêt, la mémoire la météo, le processeur le vent,
// les programmes des créatures (un gros gourmand devient un monstre), les fichiers inutiles des déchets,
// le Témoin un gardien à lanterne, les promesses tenues des fleurs. Tout (panneau, bulles) est dessiné ici :
// la même scène sert au fond d'écran (derrière les icônes), aux captures et aux essais, sans fenêtre de plus.
// Aucune action n'est faite ici : les demandes (fermer un programme, nettoyer, ouvrir le Témoin) passent par
// IActionsPlanete, et Velox garde sa règle : rien ne se fait sans l'accord de la personne.
using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed class ProgrammePlanete { public string Nom = ""; public double MemoireMo, Cpu; }

    /// <summary>Ce que la scène montre : l'état du PC (mis à jour toutes les deux secondes par DonneesPlanete).</summary>
    internal sealed class EtatPlanete
    {
        public bool Ok;
        public double Cpu = 22, Ram = 58, Disque = 64, TempGo = 1.6, JoursAllume = 1, ReseauKo = 120;
        public double RamUtiliseeGo, RamTotaleGo, DisqueLibreGo;
        public string Lecteur = "C:";
        public List<ProgrammePlanete> Programmes = new List<ProgrammePlanete>();
        public double Vitalite = 72;
        public bool Morte;
        public DateTime Renaissance = DateTime.MinValue, Nettoyage = DateTime.MinValue;
        // le Témoin
        public bool TemoinAttend;
        public string TemoinRaison;            // "question", "rappel" ou "confrontation"
        public int Fleurs, Bourgeons, Pierres;
        public List<string> TextesJardin = new List<string>();   // même ordre que le dessin (fleurs, bourgeons, pierres)

        // la planète qui grandit (voir Croissance)
        public int Palier = 1, Serie; public double Energie, SeuilPalier, SeuilSuivant = 40;
        public string NomPalier = "Jeune planète", NomSuivant = "Rivières";
        public DateTime PalierMonte = DateTime.MinValue;
        public List<string> Gains = new List<string>();
        public List<Mission> Missions = new List<Mission>();
        public Dictionary<string, int> Affection = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Surnoms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<FicheCreature> Album = new List<FicheCreature>();   // 5.33
        public bool VisiteFaite;
        public string Theme = "classique"; public bool Premium;
        // onglet Fond d'écran
        public string Position = "centre", Taille = "moyenne"; public bool Modeste, Fetes = true, NomsToujours;
        // bilan de la semaine (montré une fois, le dimanche soir ou le lundi)
        public bool BilanSemaine; public int SemaineGain, SemaineMissions, SemaineNote, SemaineJours;
        // vraie météo (ville choisie dans Velox)
        public bool MeteoOk; public int MeteoCode, MeteoNuages; public double MeteoTemp, MeteoLatitude; public string MeteoVille, MeteoTexte;

        /// <summary>Note « État du PC » de Velox (la même que sur l'accueil), -1 si pas encore calculée.</summary>
        public int NoteVelox = -1;

        /// <summary>Santé affichée : la note de Velox quand elle est connue (un seul chiffre partout), sinon la charge du moment.</summary>
        public int Sante { get { return NoteVelox >= 0 ? NoteVelox : SanteDirecte; } }

        /// <summary>Santé tirée de la charge du moment (disque, mémoire, processeur, temporaires…), de 0 à 100.</summary>
        public int SanteDirecte
        {
            get
            {
                double p = 0;
                if (Disque > 70) p += (Disque - 70) * 1.5;
                if (Ram > 60) p += (Ram - 60) * .6;
                if (Cpu > 50) p += (Cpu - 50) * .4;
                p += Math.Min(15, TempGo * 3);
                if (JoursAllume > 3) p += Math.Min(10, (JoursAllume - 3) * 2);
                p += Math.Min(9, Programmes.Count(x => x.MemoireMo > 3000) * 3);
                return (int)Math.Round(Math.Max(0, Math.Min(100, 100 - p)));
            }
        }

        public static EtatPlanete Exemple()
        {
            var e = new EtatPlanete { Ok = true, RamUtiliseeGo = 9.3, RamTotaleGo = 16, DisqueLibreGo = 168, Fleurs = 2, Bourgeons = 1, Pierres = 1 };
            foreach (var (n, m, c) in new[] { ("chrome", 1450.0, 4.0), ("Discord", 520.0, 1.0), ("explorer", 180.0, .5), ("Spotify", 330.0, 1.2), ("Code", 760.0, 2.0), ("obs64", 410.0, 6.0), ("steam", 260.0, .4), ("NettoyagePC", 120.0, .2) })
                e.Programmes.Add(new ProgrammePlanete { Nom = n, MemoireMo = m, Cpu = c });
            e.TextesJardin.AddRange(new[] { "Finir Décode avant mars", "Appeler maman chaque dimanche", "Courir deux fois par semaine", "Arrêter de commencer des projets sans les finir" });
            e.Palier = 4; e.Energie = 318; e.SeuilPalier = 250; e.SeuilSuivant = 450; e.NomPalier = "Village"; e.NomSuivant = "Lune"; e.Serie = 4; e.VisiteFaite = true;
            e.Missions.Add(new Mission { Id = "nettoyer", Texte = "Fais un nettoyage avec Velox (1,6 Go à ramasser)" });
            e.Missions.Add(new Mission { Id = "temoin", Texte = "Réponds à la question du soir du Témoin", Faite = true });
            e.Missions.Add(new Mission { Id = "caresse", Texte = "Caresse une créature (laisse ta souris dessus)" });
            e.Affection["Spotify"] = 7; e.Surnoms["Spotify"] = "Biscuit";
            string j0 = DateTime.Today.ToString("yyyy-MM-dd");
            foreach (var (n, jours, dore, monstre, depuis) in new[] { ("Spotify", 34, 2, false, 41), ("chrome", 38, 0, true, 40), ("Discord", 21, 1, false, 33), ("Code", 12, 0, false, 18), ("obs64", 9, 0, true, 15), ("steam", 6, 0, false, 12), ("explorer", 40, 0, false, 41), ("NettoyagePC", 40, 0, false, 41), ("vlc", 2, 0, false, 9), ("Photoshop", 1, 0, true, 3) })
                e.Album.Add(new FicheCreature { Nom = n, Jours = jours, Dore = dore, Monstre = monstre, Premier = DateTime.Today.AddDays(-depuis).ToString("yyyy-MM-dd"), Dernier = j0 });
            return e;
        }
    }

    /// <summary>Ce que la planète peut demander (chaque demande reste soumise à l'accord habituel de Velox).</summary>
    internal interface IActionsPlanete
    {
        /// <summary>Ferme un programme (après la double confirmation dans la bulle), EN ARRIÈRE-PLAN : « fini » reçoit le
        /// message à afficher (appelé depuis n'importe quel fil).</summary>
        void FermerProgramme(string nom, Action<string> fini);
        void OuvrirVelox(string page, string outil);
    }

    internal sealed partial class ScenePlanete
    {
        private const float TAU = (float)(Math.PI * 2);
        private static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
        private static float Lerp(float a, float b, float k) { return a + (b - a) * k; }

        public EtatPlanete Etat = new EtatPlanete();
        public IActionsPlanete Actions;
        public bool Demo;                       // captures / démonstration : pas de vraie action
        public bool Partage;                    // image à partager : ni noms de programmes, ni pastille
        public bool Epure;                      // (captures) comme sur le bureau : noms seulement au survol
        public bool PanneauVisible;             // épuré : juste la planète et une pastille ; le panneau s'ouvre au clic
        public DateTime Maintenant = DateTime.Now;
        /// <summary>(captures) l'heure reste celle de « Maintenant » ; sinon le ciel suit la vraie heure.</summary>
        public bool HeureFigee;
        public int ImagesDessinees;
        /// <summary>Facteur d'échelle de l'écran (125 %, 150 %...) : les images en cache sont faites à la vraie résolution.</summary>
        public float Echelle = 1;
        private float dtImage = 1 / 30f;

        // dimensions (pixels logiques)
        private float W = 1920, H = 1080, R = 300, CX = 960, CY = 572;
        private float rot, spin, T;
        private readonly Random rng = new Random(7);
        private float Rnd(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        // valeurs affichées (suivent l'état en douceur)
        private float vCpu = 22, vRam = 58, vDisque = 64, vTemp = 1.6f, vJours = 1, vReseau = 120, vVitalite = 72, vMort;
        private DateTime dernierNettoyageVu = DateTime.MinValue;
        private List<ProgrammePlanete> programmesVus;
        private Tuple<string, string> resultatFermeture;

        // géographie fixe (graine déterministe : la planète garde la même forme)
        private struct Arbre { public float A, H, K, Sway; }
        private struct Dechet { public float A, S, R; public int C; }
        private struct Terre { public float A, D, S; public float[] B; }
        private struct Nuage { public float A, D, S; public float[] P; }
        private readonly Arbre[] arbres;
        private readonly Dechet[] dechets;
        private readonly Terre[] terres;
        private readonly Nuage[] nuages;
        private readonly (float A, float K)[] places;

        private sealed class Creature
        {
            public string Nom; public float A, Dir, S, Ts, Phase, Morsure, Saut, Hue; public double Mem, Cpu; public bool Monstre, Parti;
            public float Sx, Sy, Rayon, Caresse, Recharge;
        }
        private readonly Dictionary<string, Creature> creatures = new Dictionary<string, Creature>();
        private readonly HashSet<string> albumNote = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private float gardienA = -1.2f, gardienDir = 1, gardienPause; private float gardienX, gardienY, gardienR;
        private readonly List<(float X, float Y, int I, int Type)> zonesFleurs = new List<(float, float, int, int)>();
        private readonly List<(float X, float Y)> zonesDechets = new List<(float, float)>();
        private readonly List<float[]> pluie = new List<float[]>();          // a, d, v
        private readonly List<(List<SKPoint> P, float Vie)> eclairs = new List<(List<SKPoint>, float)>();
        private readonly List<float[]> oiseaux = new List<float[]>();         // a, d, v
        private readonly List<float[]> jardiniers = new List<float[]>();      // a, dir, vie, phase
        private readonly List<float[]> effets = new List<float[]>();          // type, x, y, vx, vy, vie
        private float flash;
        // souris (survol du bureau) : la lumière, les nuages et les créatures réagissent
        private float sourisX = float.NaN, sourisY = float.NaN, sourisVue, lumiereSouris;
        // moments spéciaux
        private float aurore, eclipse = -1; private bool eclipseFaite; private float pluieEtoiles;
        private SKBitmap ciel; private int cielW, cielH; private string cleCiel = "";

        // pinceaux réutilisés (aucune allocation par image pour l'essentiel)
        private readonly SKPaint plein = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        private readonly SKPaint trait = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        private readonly SKPaint texte = new SKPaint { IsAntialias = true, TextAlign = SKTextAlign.Center };
        private readonly SKTypeface police = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal) ?? SKTypeface.Default;
        private readonly SKTypeface policeGras = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;

        public ScenePlanete()
        {
            int graine = 20261213;
            Func<float> s = () => { graine = (int)((graine * 16807L) % 2147483647); return graine / 2147483647f; };
            arbres = Enumerable.Range(0, 150).Select(_ => new { a = new Arbre { A = s() * TAU, H = .6f + s() * .7f, K = s(), Sway = s() * TAU }, o = s() }).OrderBy(x => x.o).Select(x => x.a).ToArray();
            dechets = Enumerable.Range(0, 70).Select(_ => new Dechet { A = s() * TAU, S = .6f + s() * .8f, R = s() * TAU, C = (int)(s() * 3) }).ToArray();
            terres = Enumerable.Range(0, 9).Select(_ => { var t = new Terre { A = s() * TAU, D = .15f + s() * .62f, S = .14f + s() * .22f, B = new float[18] }; for (int i = 0; i < 18; i += 3) { t.B[i] = s() - .5f; t.B[i + 1] = s() - .5f; t.B[i + 2] = .4f + s() * .6f; } return t; }).ToArray();
            places = Enumerable.Range(0, 120).Select(_ => (s() * TAU, s())).ToArray();
            nuages = Enumerable.Range(0, 16).Select(_ => new { n = MakeNuage(s), o = s() }).OrderBy(x => x.o).Select(x => x.n).ToArray();
        }
        private static Nuage MakeNuage(Func<float> s)
        {
            var n = new Nuage { A = s() * TAU, D = 1.13f + s() * .17f, S = .7f + s() * .6f, P = new float[15] };
            for (int i = 0; i < 15; i += 3) { n.P[i] = s() - .5f; n.P[i + 1] = s() * .4f - .2f; n.P[i + 2] = .35f + s() * .5f; }
            return n;
        }

        // ------------------------------------------------------------------ géométrie
        public void Dimensionner(float w, float h)
        {
            if (Math.Abs(w - W) < .5f && Math.Abs(h - H) < .5f && ciel != null) return;
            W = Math.Max(200, w); H = Math.Max(200, h);
            Placer();
            ciel?.Dispose(); ciel = null; disque?.Dispose(); disque = null;
        }

        /// <summary>Après un changement d'écran (zone principale) : nouveau placement et nouvelles images en cache.</summary>
        private string positionVue = "", tailleVue = "";
        public void Replacer() { Placer(); ciel?.Dispose(); ciel = null; disque?.Dispose(); disque = null; }

        /// <summary>Centre de la planète : décalé à gauche sur un petit écran pour laisser la place au panneau.</summary>
        private void Placer()
        {
            float zw = ZL, zh = ZT;
            string taille = Etat?.Taille ?? "moyenne", pos = Etat?.Position ?? "centre";
            float k = taille == "petite" ? .2f : taille == "grande" ? .34f : .27f;
            R = Math.Min(zw, zh) * (zw > zh ? k : k + .03f);
            float fx = zw > zh ? (pos == "gauche" ? .3f : pos == "droite" ? .66f : .5f) : .5f;
            CX = ZG + Math.Max(R * 1.3f, Math.Min(zw - R * 1.3f, zw * fx)); CY = ZH + zh * .53f;
            positionVue = pos; tailleVue = taille;
            if (PanneauVisible && zw < 1500) CX = ZG + Math.Max(R * 1.45f + 90, Math.Min(CX - ZG, (zw - 342) / 2f));
        }

        // ------------------------------------------------------------------ simulation
        public void Avancer(float dt)
        {
            dt = Clamp(dt, 0, .1f);
            dtImage = Math.Max(dt, 1 / 240f);
            T += dt;
            float k = 1 - (float)Math.Exp(-dt * 1.5);
            var e = Etat;
            vCpu = Lerp(vCpu, (float)e.Cpu, k); vRam = Lerp(vRam, (float)e.Ram, k); vDisque = Lerp(vDisque, (float)e.Disque, k * .5f);
            vTemp = Lerp(vTemp, (float)e.TempGo, k * .4f); vJours = Lerp(vJours, (float)e.JoursAllume, k);
            vReseau = Lerp(vReseau, (float)e.ReseauKo, k); vVitalite = Lerp(vVitalite, (float)e.Vitalite, k);
            vMort = Lerp(vMort, e.Morte ? 1 : 0, k * .3f);
            if (!glisse) { rot += dt * (.012f + spin); spin *= (float)Math.Exp(-dt * 1.2); }
            if (!HeureFigee) Maintenant = DateTime.Now;
            if (e.Nettoyage > dernierNettoyageVu) { if (dernierNettoyageVu != DateTime.MinValue) { Jardiniers(); PluieEtoiles(); } dernierNettoyageVu = e.Nettoyage; }
            // moments spéciaux : aurores quand le PC est en pleine forme, éclipse juste après un redémarrage
            aurore = Lerp(aurore, (e.Sante >= 85 || e.Palier >= 13 && e.Sante >= 50) && !e.Morte ? 1 : 0, 1 - (float)Math.Exp(-dt * .4));
            if (!eclipseFaite && e.Ok && e.JoursAllume < .03) { eclipseFaite = true; eclipse = 0; }
            if (e.Ok && e.JoursAllume >= .03 && eclipse < 0) eclipseFaite = true;
            if (eclipse >= 0) { eclipse += dt / 14f; if (eclipse > 1) eclipse = -1; }
            if (pluieEtoiles > 0) { pluieEtoiles -= dt; if (rng.NextDouble() < dt * 9) EtoileFilante(); }
            // souris : présence lissée (la lumière glisse doucement vers elle)
            sourisVue = Lerp(sourisVue, float.IsNaN(sourisX) ? 0 : 1, 1 - (float)Math.Exp(-dt * 3));
            if (!float.IsNaN(sourisX))
            {
                foreach (var cr in creatures.Values)
                    if (!cr.Parti && cr.Saut <= 0 && (cr.Sx - sourisX) * (cr.Sx - sourisX) + (cr.Sy - sourisY) * (cr.Sy - sourisY) < 900 && rng.NextDouble() < dt * 2.5) cr.Saut = 1;
            }
            if (!ReferenceEquals(e.Programmes, programmesVus)) { programmesVus = e.Programmes; SynchroniserCreatures(); }
            // résultat d'une fermeture faite en arrière-plan : affiché dans la bulle encore ouverte sur ce programme
            var fin = System.Threading.Interlocked.Exchange(ref resultatFermeture, null);
            if (fin != null && bulle != null && bulle.Cible == fin.Item1) { bulle.Texte = fin.Item2; bulle.Boutons.Clear(); }
            AvancerCreatures(dt);
            AvancerVie(dt);
            AvancerGardien(dt);
            if (flash > 0) flash = Math.Max(0, flash - dt * 1.2f);
        }

        private void SynchroniserCreatures()
        {
            var vus = new HashSet<string>();
            foreach (var p in Etat.Programmes)
            {
                vus.Add(p.Nom);
                if (!creatures.TryGetValue(p.Nom, out var c))
                {
                    int h = 0; foreach (char ch in p.Nom) h = unchecked(h * 31 + ch);
                    c = new Creature { Nom = p.Nom, A = Rnd(0, TAU), Dir = rng.NextDouble() < .5 ? -1 : 1, Phase = Rnd(0, TAU), Hue = Math.Abs(h % 360) };
                    creatures[p.Nom] = c;
                }
                c.Mem = p.MemoireMo; c.Cpu = p.Cpu; c.Parti = false;
                c.Ts = 6 + (float)(Math.Log(1 + p.MemoireMo / 40, 2) * 3.4);
                c.Monstre = p.MemoireMo > 2500 || p.Cpu > 35;
                // 5.33 : l'album des créatures (une fois par jour et par créature, ou quand elle devient dorée ou monstre)
                if (!Demo && !Partage)
                {
                    string cle = c.Nom + "|" + Maintenant.ToString("yyyyMMdd") + "|" + (Rare(c.Nom) ? 1 : 0) + (c.Monstre ? 1 : 0);
                    if (albumNote.Add(cle)) { try { Croissance.Voir(c.Nom, Rare(c.Nom), c.Monstre); } catch { } }
                    if (albumNote.Count > 2000) albumNote.Clear();
                }
            }
            foreach (var c in creatures.Values) if (!vus.Contains(c.Nom)) c.Parti = true;
        }

        private static float EcartAngle(float a, float b) { float d = (a - b) % TAU; if (d > Math.PI) d -= TAU; if (d < -Math.PI) d += TAU; return d; }

        private void AvancerCreatures(float dt)
        {
            var liste = creatures.Values.ToList();
            var monstres = liste.Where(c => c.Monstre && !c.Parti).ToList();
            float lent = vMort > .5f ? .05f : 1 - Clamp((vDisque - 85) / 15, 0, 1) * .6f;
            foreach (var c in liste)
            {
                c.S = Lerp(c.S, c.Parti ? 0 : c.Ts, dt * 2);
                if (c.Parti && c.S < .5f) { creatures.Remove(c.Nom); continue; }
                float vitesse = (c.Monstre ? .05f : .03f + (float)c.Cpu / 400) * lent;
                if (rng.NextDouble() < dt * .08) c.Dir *= -1;
                if (c.Monstre)
                {
                    Creature proie = null; float meilleur = 9;
                    foreach (var o in liste) if (o != c && !o.Monstre) { float d = EcartAngle(o.A, c.A); if (Math.Abs(d) < Math.Abs(meilleur)) { meilleur = d; proie = o; } }
                    if (proie != null) { c.Dir = meilleur < 0 ? -1 : 1; if (Math.Abs(meilleur) < .05f && proie.Morsure <= 0) { proie.Morsure = 1; proie.Dir = -c.Dir; } }
                }
                else foreach (var m in monstres) { float d = EcartAngle(c.A, m.A); if (Math.Abs(d) < .35f) { c.Dir = d < 0 ? -1 : 1; vitesse *= 2.6f; } }
                c.Morsure = Math.Max(0, c.Morsure - dt * 1.2f);
                if (c.Saut > 0) c.Saut = Math.Max(0, c.Saut - dt * 1.6f);
                c.A += c.Dir * vitesse * dt;
            }
        }

        private void AvancerGardien(float dt)
        {
            if (Etat.TemoinAttend) { float d = EcartAngle(-(float)Math.PI / 2 - rot, gardienA); gardienA += Clamp(d, -.15f * dt, .15f * dt); return; }
            if (gardienPause > 0) { gardienPause -= dt; return; }
            gardienA += gardienDir * .018f * dt;
            if (rng.NextDouble() < dt * .05) { gardienPause = Rnd(2, 6); if (rng.NextDouble() < .5) gardienDir *= -1; }
        }

        public void Jardiniers()
        {
            jardiniers.Clear();
            for (int i = 0; i < 6; i++) jardiniers.Add(new[] { Rnd(0, TAU), rng.NextDouble() < .5 ? -1f : 1f, 40f, Rnd(0, TAU) });
        }

        // ------------------------------------------------------------------ couleurs
        private static SKColor C(int r, int g, int b, float a = 1) { return new SKColor((byte)Clamp(r, 0, 255), (byte)Clamp(g, 0, 255), (byte)Clamp(b, 0, 255), (byte)(Clamp(a, 0, 1) * 255)); }
        private static (float, float, float) Mix((float, float, float) a, (float, float, float) b, float k) { return (a.Item1 + (b.Item1 - a.Item1) * k, a.Item2 + (b.Item2 - a.Item2) * k, a.Item3 + (b.Item3 - a.Item3) * k); }
        private (float, float, float) Eteindre((float, float, float) c) { if (vMort <= 0) return c; float m = (c.Item1 + c.Item2 + c.Item3) / 3 * .8f; return Mix(c, (m, m, m), vMort); }
        private static SKColor Rgb((float, float, float) c, float l = 1, float a = 1) { return C((int)(c.Item1 * l), (int)(c.Item2 * l), (int)(c.Item3 * l), a); }
        private static readonly (float, float, float) Ronce = (74, 47, 79), Epine = (122, 59, 92), Tronc = (107, 74, 51), OceanMalade = (58, 74, 85), SolMalade = (125, 122, 74), AtmoMalade = (255, 154, 90);
        // couleurs du thème de la planète (classique ; désert, glace, océan, volcan avec Premium)
        private (float, float, float) Feuille = (95, 199, 127), Feuille2 = (47, 143, 91), Ocean = (29, 79, 143), Sol = (63, 156, 99), Atmo = (111, 196, 255);
        private static readonly (float, float, float)[] CouleursDechets = { (138, 127, 115), (160, 88, 58), (95, 107, 120) };
        private float soleilA;
        private float Lumiere(float a) { float d = (float)Math.Cos(a - soleilA); return .32f + .68f * Clamp(d * .5f + .5f, 0, 1); }

        // ------------------------------------------------------------------ dessin
        public void Dessiner(SKCanvas c)
        {
            ImagesDessinees++;
            CalculerJour();
            // la lumière se tourne doucement vers la souris quand elle passe près de la planète
            if (!float.IsNaN(sourisX))
            {
                float dx = sourisX - CX, dy = sourisY - CY, d = (float)Math.Sqrt(dx * dx + dy * dy);
                float vise = Clamp(1 - (d - R) / (R * 1.6f), 0, 1);
                lumiereSouris = Lerp(lumiereSouris, vise, .08f);
                if (lumiereSouris > .001f) soleilA += EcartAngle((float)Math.Atan2(dy, dx), soleilA) * .45f * lumiereSouris;
            }
            else lumiereSouris = Lerp(lumiereSouris, 0, .05f);
            float malade = Clamp((100 - Etat.Sante) / 80f, 0, 1) * .8f + Clamp((60 - vVitalite) / 60, 0, 1) * .3f;
            malade = Clamp(malade, 0, 1);

            DessinerCiel(c);
            DessinerJourNuit(c);
            DessinerSoleil(c);
            DessinerOiseaux(c);
            DessinerOrbites(c, false);
            DessinerPaliersPlus(c, false);
            zonesNuages.Clear();
            DessinerNuages(c, true);
            DessinerPlanete(c, malade);
            if (!Etat.Modeste) DessinerAurore(c);
            DessinerDechets(c); DessinerJardin(c); DessinerArbres(c); DessinerVillage(c); DessinerFetes(c);
            DessinerCreatures(c);
            DessinerGardien(c);
            DessinerJardiniers(c);
            DessinerNuages(c, false);
            DessinerOrbites(c, true);
            DessinerPaliersPlus(c, true);
            DessinerPluie(c);
            DessinerNeige(c);
            DessinerBrouillard(c);
            DessinerEffets(c);
            if (!Etat.Modeste) DessinerReflet(c);
            DessinerEclipse(c);
            if (flash > 0) { plein.Shader = null; plein.Color = C(220, 230, 255, flash); c.DrawRect(0, 0, W, H, plein); }
            if (Partage) return;
            if (PanneauVisible) DessinerPanneau(c); else DessinerPastille(c);
            DessinerInfobulle(c);
            if (bulle != null) DessinerBulle(c);
        }

        private DateTime toucheLe = DateTime.MinValue;
        private void Touchee() { toucheLe = DateTime.Now; }
        /// <summary>La souris touche la planète, son panneau ou une bulle (ou vient de le faire), ou elle tourne encore sur son
        /// élan : c'est le moment où 60 images par seconde se voient. Au repos, 30 suffisent (elle bouge très lentement).</summary>
        public bool Touche { get { return glisse || Math.Abs(spin) > .05f || (DateTime.Now - toucheLe).TotalSeconds < 2; } }

        /// <summary>La souris survole le bureau (NaN : elle est partie sur une fenêtre).</summary>
        public void Survoler(float x, float y) { if (!float.IsNaN(x) && (x != sourisX || y != sourisY) && Capte(x, y)) Touchee(); sourisX = x; sourisY = y; if (!float.IsNaN(x)) MajInfo(x, y); }

        /// <summary>Après un nettoyage : une pluie d'étoiles filantes pendant quelques secondes.</summary>
        public void PluieEtoiles() { pluieEtoiles = 4.5f; }
        /// <summary>(captures) lance l'éclipse du redémarrage tout de suite.</summary>
        public void EclipseMaintenant(float avancement = 0) { eclipseFaite = true; eclipse = avancement; }
        private void EtoileFilante()
        {
            float x = Rnd(W * .15f, W * 1.05f), y = Rnd(-20, H * .35f), a = (float)Math.PI * Rnd(.68f, .8f), v = Rnd(520, 820);
            effets.Add(new[] { 0f, x, y, (float)Math.Cos(a) * v, (float)Math.Sin(a) * v, Rnd(.9f, 1.5f) });
        }

        /// <summary>Simulation de dt secondes puis dessin (une image).</summary>
        public void Image(SKCanvas c, float dt) { Avancer(dt); Dessiner(c); }

        private void DessinerCiel(SKCanvas c)
        {
            // grand bureau (plusieurs écrans, 4K) : le fond étoilé est gardé à une résolution moindre (il est flou par
            // nature), ce qui économise jusqu'à 20 Mo de mémoire
            float k = W * H * Echelle * Echelle > 3500000 ? .6f : 1f;
            int w = (int)(W * Echelle * k), h = (int)(H * Echelle * k);
            // PC modeste : la couleur du jour est peinte une fois dans le ciel (refait quand la lumière a vraiment changé), au
            // lieu d'un ou deux dégradés sur tout l'écran à chaque image
            string cle = Etat.Modeste ? Math.Round(jour * 50) + (CielGris ? "g" : "") : "";
            if (ciel == null || cielW != w || cielH != h || cle != cleCiel)
            {
                cleCiel = cle;
                ciel?.Dispose();
                ciel = new SKBitmap(w, h); cielW = w; cielH = h;
                using (var cc = new SKCanvas(ciel))
                using (var p = new SKPaint { IsAntialias = true })
                {
                    cc.Scale(Echelle * k);
                    p.Shader = SKShader.CreateRadialGradient(new SKPoint(W * .3f, H * .2f), Math.Max(W, H) * .8f, new[] { C(15, 24, 56), C(7, 12, 34), C(3, 5, 15) }, new[] { 0f, .6f, 1f }, SKShaderTileMode.Clamp);
                    cc.DrawRect(0, 0, W, H, p);
                    var r = new Random(3);
                    var tons = new[] { C(90, 60, 160, .16f), C(40, 110, 170, .14f), C(160, 70, 120, .1f) };
                    foreach (var t in tons)
                    {
                        float nx = (float)r.NextDouble() * W, ny = (float)r.NextDouble() * H, nr = 260 + (float)r.NextDouble() * 300;
                        p.Shader = SKShader.CreateRadialGradient(new SKPoint(nx, ny), nr, new[] { t, SKColors.Transparent }, null, SKShaderTileMode.Clamp);
                        cc.DrawCircle(nx, ny, nr, p);
                    }
                    p.Shader = null;
                    int n = (int)(W * H / 2600);
                    for (int i = 0; i < n; i++)
                    {
                        p.Color = C(200 + r.Next(55), 210 + r.Next(45), 255, .15f + (float)r.NextDouble() * .75f);
                        float z = r.NextDouble() < .06 ? 1.6f : .4f + (float)r.NextDouble() * .7f;
                        z /= (float)Math.Sqrt(k);   // (fond réduit : les étoiles restent visibles)
                        cc.DrawRect((float)r.NextDouble() * W, (float)r.NextDouble() * H, z, z, p);
                    }
                    if (Etat.Modeste) DessinerVoile(cc);
                }
                ciel.SetImmutable();   // sans cela, SkiaSharp recopie toute l'image et la renvoie à la carte graphique à chaque dessin
            }
            // profondeur : le ciel glisse un peu à l'opposé de la souris (effet de parallaxe)
            if (!float.IsNaN(sourisX) && !Etat.Modeste)
            {
                float ox = (sourisX / Math.Max(1, W) - .5f) * -14 * sourisVue, oy = (sourisY / Math.Max(1, H) - .5f) * -10 * sourisVue;
                c.DrawBitmap(ciel, new SKRect(-12 + ox, -9 + oy, W + 12 + ox, H + 9 + oy));
            }
            else c.DrawBitmap(ciel, new SKRect(0, 0, W, H));
        }

        private float jour;
        private readonly List<SKRect> etiquettes = new List<SKRect>();
        /// <summary>Nom lisible par tous pour les programmes de Windows aux noms techniques (l'action garde le vrai nom).</summary>
        public static string Joli(string nom)
        {
            switch ((nom ?? "").ToLowerInvariant())
            {
                case "nettoyagepc": return "Velox";
                case "svchost": return T_("Services Windows");
                case "msedgewebview2": return T_("Pages web d'applis");
                case "msmpeng": return T_("Antivirus Windows");
                case "taskmgr": return T_("Gestionnaire des tâches");
                case "explorer": return T_("Explorateur");
                case "searchhost": return T_("Recherche Windows");
                case "dwm": return T_("Affichage Windows");
                case "vbcscompiler": case "msbuild": return T_("Outils de code");
                default: return nom;
            }
        }
        private float[] scintillantes;
        /// <summary>Vraie heure : ciel bleuté le jour, lueur orangée à l'aube et au crépuscule, étoiles qui scintillent la nuit, lune.</summary>
        /// <summary>Lever et coucher du soleil selon la date (durée du jour d'environ 8 h en décembre à 16 h en juin, en
        /// France ; inversé dans l'hémisphère sud). Le jour, le soleil monte à gauche, passe en haut et se couche à droite ;
        /// la nuit, il passe sous la planète et la lune est en haut.</summary>
        private float leverH, coucherH;
        private void CalculerJour()
        {
            float heure = Maintenant.Hour + Maintenant.Minute / 60f + Maintenant.Second / 3600f;
            double ete = Math.Cos((Maintenant.DayOfYear - 172) / 365.25 * 2 * Math.PI);
            if (Etat.MeteoOk && Etat.MeteoLatitude < 0) ete = -ete;
            float duree = (float)(12 + 4 * ete), midi = 12.85f;   // midi solaire en France (heure d'hiver)
            try { if (TimeZoneInfo.Local.IsDaylightSavingTime(Maintenant)) midi += 1; } catch { }
            leverH = midi - duree / 2; coucherH = midi + duree / 2;
            if (heure >= leverH && heure <= coucherH)
            {
                float u = (heure - leverH) / duree;   // 0 au lever, 1 au coucher
                soleilA = (float)(-Math.PI + Math.PI * u);
                jour = Math.Min(1, (float)Math.Sin(Math.PI * u) * 2.2f);   // grand jour une heure environ après le lever
            }
            else
            {
                float nuitDuree = 24 - duree, apres = heure > coucherH ? heure - coucherH : heure + 24 - coucherH, u = apres / nuitDuree;
                soleilA = (float)(Math.PI * u);
                jour = -Math.Min(1, Math.Min(apres, nuitDuree - apres) / 1.2f);   // nuit noire 1 h 15 après le coucher
            }
        }

        private bool CielGris { get { return Etat.MeteoOk && Etat.MeteoNuages >= 70; } }   // ciel couvert dans ta ville

        /// <summary>La couleur du ciel selon l'heure, sur tout l'écran : bleu le jour, horizon orange à l'aube, sombre la nuit.</summary>
        private void DessinerVoile(SKCanvas c)
        {
            float clair = Clamp(jour, 0, 1), crepuscule = Clamp(1 - Math.Abs(jour) / .45f, 0, 1), nuit = Clamp(-jour, 0, 1);
            bool gris = CielGris;
            if (clair > 0)
            {
                // le jour : un vrai ciel bleu (gris s'il fait couvert) qui cache les étoiles
                var haut = gris ? C(96, 112, 136, .9f * clair) : C(46, 118, 214, .9f * clair);
                var bas = gris ? C(150, 160, 176, .9f * clair) : C(140, 196, 246, .9f * clair);
                using (var sh = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, H), new[] { haut, bas }, null, SKShaderTileMode.Clamp))
                { plein.Shader = sh; c.DrawRect(0, 0, W, H, plein); plein.Shader = null; }
            }
            if (crepuscule > 0)
            {
                // aube et crépuscule : horizon orange et rose
                using (var sh = SKShader.CreateLinearGradient(new SKPoint(0, H), new SKPoint(0, H * .25f), new[] { C(255, 140, 70, .55f * crepuscule), C(240, 110, 130, .25f * crepuscule), C(120, 90, 160, 0) }, new[] { 0f, .45f, 1f }, SKShaderTileMode.Clamp))
                { plein.Shader = sh; c.DrawRect(0, 0, W, H, plein); plein.Shader = null; }
            }
            if (nuit > 0) { plein.Color = C(0, 0, 8, .35f * nuit); c.DrawRect(0, 0, W, H, plein); }
        }

        private void DessinerJourNuit(SKCanvas c)
        {
            if (!Etat.Modeste) DessinerVoile(c);   // (PC modeste : déjà dans l'image du ciel)
            float nuit = Clamp(-jour, 0, 1);
            if (nuit > 0)
            {
                if (scintillantes == null)
                {
                    var r = new Random(11); scintillantes = new float[60 * 3];
                    for (int i = 0; i < scintillantes.Length; i += 3) { scintillantes[i] = (float)r.NextDouble(); scintillantes[i + 1] = (float)r.NextDouble(); scintillantes[i + 2] = (float)r.NextDouble() * 6.3f; }
                }
                for (int i = 0; i < scintillantes.Length; i += Etat.Modeste ? 9 : 3)
                {
                    float x = scintillantes[i] * W, y = scintillantes[i + 1] * H, k = .5f + .5f * (float)Math.Sin(T * 1.7f + scintillantes[i + 2] * 3);
                    if ((x - CX) * (x - CX) + (y - CY) * (y - CY) < R * R * 2.1f) continue;
                    plein.Color = C(225, 235, 255, nuit * k * .9f); c.DrawCircle(x, y, .8f + k * 1.1f, plein);
                }
                // la lune, à l'opposé du soleil
                float la = soleilA + (float)Math.PI, lx = CX + (float)Math.Cos(la) * R * 1.95f, ly = CY + (float)Math.Sin(la) * R * 1.95f, lr = R * .085f;
                plein.Color = Fete == "halloween" ? C(255, 150, 60, .95f * nuit) : C(225, 230, 245, .92f * nuit); c.DrawCircle(lx, ly, lr, plein);   // lune orange à Halloween
                plein.Color = C(160, 168, 190, .5f * nuit); c.DrawCircle(lx - lr * .3f, ly - lr * .2f, lr * .22f, plein); c.DrawCircle(lx + lr * .35f, ly + lr * .3f, lr * .15f, plein);
            }
        }

        private const int Rideau = 90;   // colonnes du rideau de l'aurore, quatre points chacune (bord doux, bas, haut, bord doux)
        private readonly SKPoint[] rideauPoints = new SKPoint[Rideau * 4];
        private readonly SKColor[] rideauTons = new SKColor[Rideau * 4];
        private static readonly ushort[] rideauIndices = Enumerable.Range(0, (Rideau - 1) * 3).SelectMany(n => { int i = n / 3 * 4 + n % 3; return new[] { (ushort)i, (ushort)(i + 1), (ushort)(i + 4), (ushort)(i + 1), (ushort)(i + 5), (ushort)(i + 4) }; }).ToArray();

        /// <summary>Aurores boréales aux pôles quand le PC est en pleine forme (rideaux verts et violets qui ondulent).</summary>
        private void DessinerAurore(SKCanvas c)
        {
            if (aurore < .02f || vMort > .5f) return;
            // un seul dessin par rideau (triangles colorés) : 180 traits à la suite coûtaient à eux seuls un quart de l'image
            plein.Shader = null; plein.Color = SKColors.White; plein.BlendMode = SKBlendMode.Plus;
            for (int pole = 0; pole < 2; pole++)
            {
                float centre = pole == 0 ? -(float)Math.PI / 2 : (float)Math.PI / 2, largeur = pole == 0 ? .75f : .5f, force = pole == 0 ? 1 : .6f;
                // les traits d'avant se recouvraient : même lumière au total
                float recouvre = R * .022f / (2 * largeur / 89 * R * 1.08f);
                for (int i = 0; i < Rideau; i++)
                {
                    float u = i / (Rideau - 1f), a = centre + (u - .5f) * 2 * largeur;
                    float onde = .5f + .5f * (float)Math.Sin(T * .9f + u * 9 + pole * 2) * (float)Math.Sin(T * .37f + u * 4.3f);
                    float h1 = R * (1.03f + .02f * onde), h2 = R * (1.1f + .13f * onde), doux = R * .014f;
                    float bord = (float)Math.Sin(u * Math.PI);
                    float al = Math.Min(1, aurore * force * bord * (.05f + .11f * onde) * recouvre);
                    var col = Mix((90, 255, 170), (170, 110, 255), .5f + .5f * (float)Math.Sin(T * .25f + u * 3));
                    SKColor vif = Rgb(col, 1, al), rien = Rgb(col, 1, 0);
                    float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                    void Point(int k, float r, SKColor t) { rideauPoints[i * 4 + k] = new SKPoint(CX + ca * r, CY + sa * r); rideauTons[i * 4 + k] = t; }
                    Point(0, h1 - doux, rien); Point(1, h1 + doux / 2, vif); Point(2, h2 - doux / 2, vif); Point(3, h2 + doux, rien);
                }
                using (var v = SKVertices.CreateCopy(SKVertexMode.Triangles, rideauPoints, null, rideauTons, rideauIndices)) c.DrawVertices(v, SKBlendMode.Dst, plein);
            }
            plein.BlendMode = SKBlendMode.SrcOver;
        }

        /// <summary>Lueur sur l'atmosphère, du côté de la souris.</summary>
        private void DessinerReflet(SKCanvas c)
        {
            if (sourisVue < .02f || float.IsNaN(sourisX) || lumiereSouris < .02f) return;
            float a = (float)Math.Atan2(sourisY - CY, sourisX - CX), x = CX + (float)Math.Cos(a) * R * 1.02f, y = CY + (float)Math.Sin(a) * R * 1.02f;
            float k = sourisVue * lumiereSouris;
            using (var sh = SKShader.CreateRadialGradient(new SKPoint(x, y), R * .45f, new[] { C(170, 215, 255, .32f * k), C(120, 180, 255, 0) }, null, SKShaderTileMode.Clamp))
            { plein.Shader = sh; plein.BlendMode = SKBlendMode.Plus; c.DrawCircle(x, y, R * .45f, plein); plein.Shader = null; plein.BlendMode = SKBlendMode.SrcOver; }
        }

        /// <summary>Juste après un redémarrage : une lune passe devant le soleil, la planète s'assombrit, puis la lumière revient.</summary>
        private void DessinerEclipse(SKCanvas c)
        {
            if (eclipse < 0) return;
            float t = eclipse, couvert = Clamp(1 - Math.Abs(t - .5f) / .32f, 0, 1);
            float x = CX + (float)Math.Cos(soleilA) * R * 2.3f, y = CY + (float)Math.Sin(soleilA) * R * 2.3f, rs = R * .16f;
            plein.Color = C(0, 2, 10, .42f * couvert); c.DrawRect(0, 0, W, H, plein);
            if (couvert > .6f)
            {
                trait.Shader = null; trait.Color = C(255, 240, 210, (couvert - .6f) * 1.6f); trait.StrokeWidth = 3;
                c.DrawCircle(x, y, rs * 1.05f, trait);
                using (var sh = SKShader.CreateRadialGradient(new SKPoint(x, y), rs * 3, new[] { C(255, 235, 200, .35f * (couvert - .6f) * 2.5f), C(255, 235, 200, 0) }, new[] { .3f, 1f }, SKShaderTileMode.Clamp))
                { plein.Shader = sh; c.DrawCircle(x, y, rs * 3, plein); plein.Shader = null; }
            }
            float mx = x + (t - .5f) * rs * 7, my = y + (t - .5f) * rs * 1.5f;
            plein.Color = C(6, 8, 18, Clamp(t * 6, 0, 1) * Clamp((1 - t) * 6, 0, 1)); c.DrawCircle(mx, my, rs, plein);
            if (t > .08f && t < .22f) Ecrire(c, T_("Redémarrage : la planète se réveille."), CX, CY + R * 1.38f, 15, C(220, 230, 255, .85f * Clamp(1 - Math.Abs(t - .15f) / .07f, 0, 1)), false, SKTextAlign.Center);
        }

        private void DessinerSoleil(SKCanvas c)
        {
            // la nuit, le soleil est passé sous la planète : on ne le voit plus
            float vu = Clamp((jour + .25f) / .5f, 0, 1);
            if (vu <= 0) return;
            float x = CX + (float)Math.Cos(soleilA) * R * 2.3f, y = CY + (float)Math.Sin(soleilA) * R * 2.3f;
            bool rouge = jour < .45f;   // bas sur l'horizon : soleil orangé
            using (var sh = SKShader.CreateRadialGradient(new SKPoint(x, y), R * .8f, new[] { C(255, 248, 220, vu), rouge ? C(255, 170, 90, .6f * vu) : C(255, 226, 150, .55f * vu), C(255, 190, 120, 0) }, new[] { 0f, .12f, 1f }, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawCircle(x, y, R * .8f, plein); plein.Shader = null; }
            plein.Color = rouge ? C(255, 214, 150, vu) : C(255, 252, 236, vu); c.DrawCircle(x, y, R * .075f, plein);
        }

        private SKBitmap disque; private string cleDisque = "";
        private void DessinerPlanete(SKCanvas c, float malade)
        {
            var atmo = Eteindre(Mix(Atmo, AtmoMalade, malade));
            float chaleur = Clamp((vCpu - 70) / 30, 0, 1) * (.5f + .5f * (float)Math.Sin(T * 3));
            using (var sh = SKShader.CreateTwoPointConicalGradient(new SKPoint(CX, CY), R * .95f, new SKPoint(CX, CY), R * 1.42f,
                new[] { Rgb(Mix(atmo, (255, 90, 60), chaleur * .6f), 1, .38f), Rgb(atmo, 1, .12f), Rgb(atmo, 1, 0) }, new[] { 0f, .35f, 1f }, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawCircle(CX, CY, R * 1.42f, plein); plein.Shader = null; }

            // océans et continents : dessinés une fois, puis simplement tournés (plus léger à chaque image)
            string cle = Math.Round(malade * 20) + ":" + Math.Round(vMort * 20) + ":" + Math.Round(R) + ":" + Echelle + ":" + Math.Min(3, Etat.Palier);
            if (disque == null || cle != cleDisque)
            {
                cleDisque = cle; disque?.Dispose();
                int taille = (int)Math.Ceiling((R * 2 + 4) * Echelle);
                disque = new SKBitmap(taille, taille);
                using (var d = new SKCanvas(disque))
                using (var p = new SKPaint { IsAntialias = true })
                {
                    d.Scale(Echelle);
                    float m = taille / 2f / Echelle;
                    p.Color = Rgb(Eteindre(Mix(Ocean, OceanMalade, malade))); d.DrawRect(0, 0, m * 2, m * 2, p);
                    p.Color = Rgb(Eteindre(Mix(Sol, SolMalade, malade)), .9f);
                    foreach (var t in terres)
                    {
                        float x = m + (float)Math.Cos(t.A) * t.D * R, y = m + (float)Math.Sin(t.A) * t.D * R;
                        for (int i = 0; i < 18; i += 3) d.DrawCircle(x + t.B[i] * t.S * R * 1.3f, y + t.B[i + 1] * t.S * R * 1.3f, t.B[i + 2] * t.S * R * .7f, p);
                    }
                    DessinerPalierDisque(d, m, malade);
                }
                disque.SetImmutable();   // (comme le ciel : gardé par la carte graphique, plus recopié à chaque image)
            }
            c.Save();
            using (var rond = new SKPath()) { rond.AddCircle(CX, CY, R); c.ClipPath(rond, SKClipOperation.Intersect, true); }
            c.Save(); c.Translate(CX, CY); c.RotateRadians(rot); float dm = disque.Width / 2f / Echelle; c.DrawBitmap(disque, new SKRect(-dm, -dm, dm, dm)); c.Restore();
            DessinerCalottes(c);
            float sx = (float)Math.Cos(soleilA), sy = (float)Math.Sin(soleilA);
            using (var sh = SKShader.CreateLinearGradient(new SKPoint(CX + sx * R, CY + sy * R), new SKPoint(CX - sx * R, CY - sy * R),
                new[] { C(255, 240, 200, .1f), C(0, 0, 0, 0), C(2, 4, 18, .62f) }, new[] { 0f, .45f, 1f }, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawRect(CX - R, CY - R, R * 2, R * 2, plein); plein.Shader = null; }
            c.Restore();
            trait.Color = Rgb(atmo, 1, .35f); trait.StrokeWidth = 1.5f; c.DrawCircle(CX, CY, R, trait);
        }

        /// <summary>Place le repère sur la surface : l'axe -y pointe vers l'espace.</summary>
        private void SurBord(SKCanvas c, float a, float r)
        {
            c.Save();
            c.Translate(CX + (float)Math.Cos(a) * r, CY + (float)Math.Sin(a) * r);
            c.RotateRadians(a + (float)Math.PI / 2);
        }

        private void DessinerArbres(SKCanvas c)
        {
            float z = R / 260;
            int visibles = (int)Math.Round(arbres.Length * Clamp(vDisque / 100, .12f, 1));
            float etouffe = Clamp((vDisque - 82) / 18, 0, 1), vent = .03f + vCpu / 100 * .22f;
            int pas = Etat.Modeste ? 2 : 1;   // PC modeste : un arbre sur deux (la forêt garde sa forme)
            // forêt ordinaire : tous les troncs, puis tous les feuillages, placés directement (la carte graphique les reçoit en deux
            // paquets au lieu de plusieurs centaines de petits dessins, chacun avec son repère)
            if (vMort <= .5f && etouffe <= 0)
            {
                float fa = Etat.Palier >= 10 ? 1.2f : 1, haut = Etat.Palier >= 10 ? 1.25f : 1;
                for (int passe = 0; passe < 2; passe++)
                    for (int i = 0; i < visibles; i += pas)
                    {
                        var t = arbres[i]; float a = t.A + rot, L = Lumiere(a), h = 18 * t.H * z * haut;
                        float penche = a + (float)Math.Sin(T * (1 + vCpu / 40) + t.Sway) * vent;
                        float bx = CX + (float)Math.Cos(a) * (R - 1), by = CY + (float)Math.Sin(a) * (R - 1);
                        float ux = (float)Math.Cos(penche), uy = (float)Math.Sin(penche);   // vers la cime ; (-uy, ux) : sur le côté
                        if (passe == 0)
                        {
                            trait.Shader = null; trait.StrokeCap = SKStrokeCap.Butt; trait.Color = Rgb(Eteindre(Tronc), L); trait.StrokeWidth = 2.4f * z;
                            c.DrawLine(bx, by, bx + ux * h * .55f, by + uy * h * .55f, trait);
                            continue;
                        }
                        plein.Color = Rgb(Eteindre(FeuilleSaison(t.K > .5f ? Feuille : Feuille2, t.K)), L);
                        float cote = 3.5f * z * fa, petit = 4.5f * z * t.H * fa;
                        c.DrawCircle(bx + ux * h * .7f, by + uy * h * .7f, 6.5f * z * t.H * fa, plein);
                        c.DrawCircle(bx + ux * h * .55f + uy * cote, by + uy * h * .55f - ux * cote, petit, plein);
                        c.DrawCircle(bx + ux * h * .55f - uy * cote, by + uy * h * .55f + ux * cote, petit, plein);
                    }
                return;
            }
            for (int i = 0; i < visibles; i += pas)
            {
                var t = arbres[i]; float a = t.A + rot, L = Lumiere(a);
                float balance = (float)Math.Sin(T * (1 + vCpu / 40) + t.Sway) * vent;
                SurBord(c, a, R - 1); c.RotateRadians(balance);
                float h = 18 * t.H * z * (1 + etouffe * .25f) * (Etat.Palier >= 10 ? 1.25f : 1);
                if (vMort > .5f)
                {
                    trait.Color = Rgb((90, 88, 95), L); trait.StrokeWidth = 2 * z;
                    c.DrawLine(0, 0, 0, -h, trait); c.DrawLine(0, -h * .6f, 4 * z, -h * .85f, trait); c.DrawLine(0, -h * .45f, -4 * z, -h * .7f, trait);
                    c.Restore(); continue;
                }
                plein.Color = Rgb(Eteindre(Tronc), L); c.DrawRect(-1.2f * z, -h * .55f, 2.4f * z, h * .55f, plein);
                var f = Eteindre(Mix(FeuilleSaison(t.K > .5f ? Feuille : Feuille2, t.K), Ronce, etouffe * (.6f + t.K * .4f)));
                plein.Color = Rgb(f, L);
                float fa = Etat.Palier >= 10 ? 1.2f : 1;   // forêt ancienne : feuillage plus touffu
                c.DrawCircle(0, -h * .7f, 6.5f * z * t.H * fa, plein); c.DrawCircle(-3.5f * z * fa, -h * .55f, 4.5f * z * t.H * fa, plein); c.DrawCircle(3.5f * z * fa, -h * .55f, 4.5f * z * t.H * fa, plein);
                if (etouffe > 0 && t.K < etouffe + .2f)
                {
                    trait.Color = Rgb(Epine, L, .9f); trait.StrokeWidth = 1.1f * z;
                    using (var p = new SKPath())
                    {
                        for (int s = 0; s < 4; s++) { float yy = -h * (.2f + s * .2f); p.MoveTo(-7 * z, yy); p.QuadTo(0, yy - 5 * z, 7 * z, yy + z); }
                        c.DrawPath(p, trait);
                    }
                }
                c.Restore();
            }
        }

        private void DessinerDechets(SKCanvas c)
        {
            float z = R / 260; int n = (int)Math.Round(Clamp(vTemp * 14, 0, dechets.Length));
            zonesDechets.Clear();
            for (int i = 0; i < n; i++)
            {
                var d = dechets[i]; float a = d.A + rot, L = Lumiere(a);
                zonesDechets.Add((CX + (float)Math.Cos(a) * (R + 4 * z), CY + (float)Math.Sin(a) * (R + 4 * z)));
                SurBord(c, a, R + 1); c.RotateRadians(d.R * .4f - .2f);
                plein.Color = Rgb(CouleursDechets[d.C], L); c.DrawRect(-3 * z * d.S, -5 * z * d.S, 6 * z * d.S, 5 * z * d.S, plein);
                plein.Color = C(255, 255, 255, .12f * L); c.DrawRect(-3 * z * d.S, -5 * z * d.S, 6 * z * d.S, 1.2f * z, plein);
                c.Restore();
            }
        }

        private void DessinerJardin(SKCanvas c)
        {
            float z = R / 260; int idx = 0;
            zonesFleurs.Clear();
            void Poser(int n, int type)
            {
                for (int i = 0; i < n && idx < places.Length; i++, idx++)
                {
                    var pl = places[idx]; float a = pl.A + rot, L = Lumiere(a);
                    zonesFleurs.Add((CX + (float)Math.Cos(a) * (R + 8 * z), CY + (float)Math.Sin(a) * (R + 8 * z), idx, type));
                    SurBord(c, a, R);
                    if (type == 2) { plein.Color = Rgb((120, 120, 132), L); c.DrawOval(0, -2.5f * z, 5 * z, 3.5f * z, plein); c.Restore(); continue; }
                    float h = (type == 1 ? 6 : 10) * z;
                    trait.Color = Rgb((80, 160, 90), L); trait.StrokeWidth = 1.2f * z; c.DrawLine(0, 0, 0, -h, trait);
                    var col = new[] { (255f, 205f, 110f), (255f, 140f, 170f), (170f, 160f, 255f), (255f, 255f, 255f) }[(int)(pl.K * 4) % 4];
                    float eclat = .75f + .25f * (float)Math.Sin(T * 2 + pl.K * 9);
                    plein.Color = Rgb(col, L * eclat);
                    if (type == 1) { c.DrawCircle(0, -h, 2 * z, plein); c.Restore(); continue; }
                    for (int p = 0; p < 5; p++) { float pa = p / 5f * TAU + T * .2f; c.DrawCircle((float)Math.Cos(pa) * 2.6f * z, -h + (float)Math.Sin(pa) * 2.6f * z, 2 * z, plein); }
                    plein.Color = Rgb((255, 240, 160), L); c.DrawCircle(0, -h, 1.5f * z, plein);
                    c.Restore();
                }
            }
            Poser(Etat.Fleurs, 0); Poser(Etat.Bourgeons, 1); Poser(Etat.Pierres, 2);
        }

        private void DessinerCreatures(SKCanvas c)
        {
            float z = R / 260;
            texte.Typeface = police; texte.TextSize = Math.Max(10, 11 * z);
            etiquettes.Clear();
            foreach (var cr in creatures.Values.OrderByDescending(k => k.Monstre))
            {
                float a = cr.A + rot, L = Lumiere(a), s = cr.S * z, marche = T * (6 + (float)cr.Cpu / 5) + cr.Phase, ecrase = 1 - cr.Morsure * .45f;
                SurBord(c, a, R);
                if (cr.Dir < 0) c.Scale(-1, 1);
                float rebond = Math.Abs((float)Math.Sin(marche)) * s * .12f + (cr.Saut > 0 ? (float)Math.Sin(cr.Saut * Math.PI) * s * 1.2f : 0);
                c.Translate(0, -rebond);
                byte alpha = (byte)(vMort > .5f ? 115 : 255);
                trait.Color = cr.Monstre ? C(60, 10, 20, L) : C(20, 25, 40, L * .9f); trait.StrokeWidth = Math.Max(1, s * .14f);
                for (int k = -1; k <= 1; k += 2) { float sw = (float)Math.Sin(marche + (k > 0 ? 0 : Math.PI)) * s * .25f; c.DrawLine(k * s * .3f, -s * .2f, k * s * .3f + sw, 0, trait); }
                plein.Color = cr.Monstre ? C((int)(170 * L), (int)(30 * L), (int)(60 * L)).WithAlpha(alpha) : Rare(cr.Nom) ? C((int)(250 * L), (int)(205 * L), (int)(80 * L)).WithAlpha(alpha) : SKColor.FromHsl(cr.Hue, 62, 24 + 40 * L).WithAlpha(alpha);
                float souffle = 1 + .035f * (float)Math.Sin(T * 1.7f + cr.Phase);   // elles respirent
                c.DrawOval(0, -s * .62f * ecrase, s * .62f * souffle, s * .5f * ecrase * souffle, plein);
                if (cr.Monstre)
                {
                    plein.Color = C((int)(90 * L), (int)(10 * L), (int)(30 * L));
                    using (var p = new SKPath())
                    {
                        for (int k = -2; k <= 2; k++) { p.MoveTo(k * s * .2f - s * .08f, -s * 1.02f); p.LineTo(k * s * .2f, -s * 1.38f - Math.Abs((float)Math.Sin(T * 4 + k)) * s * .08f); p.LineTo(k * s * .2f + s * .08f, -s * 1.02f); p.Close(); }
                        c.DrawPath(p, plein);
                    }
                    float ouvert = .5f + .5f * (float)Math.Sin(T * 7);
                    plein.Color = C(22, 5, 10); c.DrawOval(s * .32f, -s * .45f, s * .2f, s * .07f + s * .1f * ouvert, plein);
                }
                float cligne = Math.Sin(T * .9 + cr.Phase * 3) > .985 ? .15f : 1;
                plein.Color = cr.Monstre ? C(255, 222, 90) : SKColors.White;
                c.DrawOval(s * .2f, -s * .78f * ecrase, s * .12f, s * .14f * cligne, plein); c.DrawOval(s * .42f, -s * .76f * ecrase, s * .1f, s * .12f * cligne, plein);
                // les pupilles regardent la souris quand elle est proche
                float px = 0, py = 0;
                if (!float.IsNaN(sourisX) && cr.Sx != 0)
                {
                    float ddx = sourisX - cr.Sx, ddy = sourisY - cr.Sy, dd = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (dd < 220 && dd > 1) { float ang = (float)Math.Atan2(ddy, ddx) - a - (float)Math.PI / 2; if (cr.Dir < 0) ang = (float)Math.PI - ang; px = (float)Math.Cos(ang) * s * .035f; py = (float)Math.Sin(ang) * s * .035f; }
                }
                plein.Color = C(17, 17, 17); c.DrawCircle(s * .24f + px, -s * .78f * ecrase + py, s * .05f, plein); c.DrawCircle(s * .45f + px, -s * .76f * ecrase + py, s * .045f, plein);
                c.Restore();
                cr.Sx = CX + (float)Math.Cos(a) * (R + cr.S * z * .6f); cr.Sy = CY + (float)Math.Sin(a) * (R + cr.S * z * .6f); cr.Rayon = Math.Max(14, cr.S * z * .9f);
                bool proche = !float.IsNaN(sourisX) && (cr.Sx - sourisX) * (cr.Sx - sourisX) + (cr.Sy - sourisY) * (cr.Sy - sourisY) < 90 * 90;
                if (cr.S > 3 && !Partage && (cr.Monstre || proche || Etat.NomsToujours || Demo && !Epure || Apprivoisee(cr.Nom)))
                {
                    float ca = (float)Math.Cos(a), lx = CX + ca * (R + cr.S * z * 1.6f + 12), ly = CY + (float)Math.Sin(a) * (R + cr.S * z * 1.6f + 12);
                    string nom = (Surnom(cr.Nom) ?? Joli(cr.Nom)) + (cr.Monstre ? " · " + (cr.Mem / 1024).ToString("0.0") + " Go" : "");
                    float lw = texte.MeasureText(nom), th = texte.TextSize;
                    // côté gauche : le nom s'écrit vers l'extérieur (il ne mord plus sur la planète)
                    float gauche = ca < -.2f ? lx - lw : ca < .2f ? lx - lw / 2 : lx;
                    var cadre = new SKRect(gauche - 3, ly - th, gauche + lw + 3, ly + 6);
                    // deux noms qui se chevauchent : seul le premier (les monstres passent avant) est écrit
                    if (cr.Monstre || !etiquettes.Any(r => r.IntersectsWith(cadre)))
                    {
                        etiquettes.Add(cadre);
                        texte.Color = cr.Monstre ? C(255, 150, 150, .95f) : C(220, 230, 255, .35f + .4f * L);
                        texte.TextAlign = SKTextAlign.Left;   // « gauche » est le bord gauche du nom (sinon il mordait sur la créature)
                        c.DrawText(nom, gauche, ly + 4, texte);
                        texte.TextAlign = SKTextAlign.Center;
                    }
                }
            }
        }

        private void DessinerGardien(SKCanvas c)
        {
            float z = R / 260, a = gardienA + rot, L = Lumiere(a);
            bool attend = Etat.TemoinAttend, bouge = !attend && gardienPause <= 0;
            gardienX = CX + (float)Math.Cos(a) * (R + 20 * z); gardienY = CY + (float)Math.Sin(a) * (R + 20 * z); gardienR = 22 * z;
            SurBord(c, a, R);
            if (gardienDir < 0 && !attend) c.Scale(-1, 1);
            c.Translate(0, bouge ? -Math.Abs((float)Math.Sin(T * 5)) * 1.2f * z : 0);
            float l = Math.Max(.55f, L);
            plein.Color = Rgb((40, 46, 80), l);
            using (var p = new SKPath()) { p.MoveTo(-6 * z, 0); p.QuadTo(-7 * z, -16 * z, 0, -24 * z); p.QuadTo(7 * z, -16 * z, 6 * z, 0); p.Close(); c.DrawPath(p, plein); }
            plein.Color = Rgb((28, 32, 60), l); c.DrawCircle(0, -22 * z, 5.2f * z, plein);
            plein.Color = C(255, 233, 168); c.DrawCircle(1.6f * z, -22 * z, z, plein); c.DrawCircle(-1.2f * z, -22 * z, z, plein);
            trait.Color = Rgb((120, 90, 60), L); trait.StrokeWidth = 1.2f * z; c.DrawLine(7 * z, -2 * z, 9 * z, -30 * z, trait);
            float lueur = attend ? 1 + .35f * (float)Math.Sin(T * 4) : .7f;
            using (var sh = SKShader.CreateRadialGradient(new SKPoint(9 * z, -32 * z), 22 * z * lueur, new[] { C(255, 214, 120, .85f * Clamp(lueur, 0, 1)), C(255, 200, 100, 0) }, null, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawCircle(9 * z, -32 * z, 22 * z * lueur, plein); plein.Shader = null; }
            plein.Color = C(255, 211, 107); c.DrawRect(7 * z, -35 * z, 4 * z, 5 * z, plein);
            if (attend)
            {
                texte.Typeface = policeGras; texte.TextSize = 16 * z; texte.Color = C(255, 240, 200, .95f);
                c.DrawText(Etat.TemoinRaison == "question" ? "?" : "!", 0, -36 * z - (float)Math.Sin(T * 3) * 2 * z, texte);
            }
            c.Restore();
        }

        private void DessinerJardiniers(SKCanvas c)
        {
            float z = R / 260, dt = dtImage;
            for (int i = jardiniers.Count - 1; i >= 0; i--)
            {
                var g = jardiniers[i]; g[2] -= dt; g[0] += g[1] * .06f * dt;
                if (g[2] <= 0) { jardiniers.RemoveAt(i); continue; }
                float a = g[0] + rot, L = Lumiere(a), al = Math.Min(1, g[2] / 3);
                SurBord(c, a, R); if (g[1] < 0) c.Scale(-1, 1);
                plein.Color = Rgb((110, 210, 130), L, al); c.DrawCircle(0, -9 * z, 3.4f * z, plein); c.DrawRect(-2 * z, -7 * z, 4 * z, 6 * z, plein);
                trait.Color = Rgb((200, 170, 100), L, al); trait.StrokeWidth = 1.2f * z;
                float sw = (float)Math.Sin(T * 8 + g[3]) * 3 * z; c.DrawLine(2 * z, -6 * z, 8 * z + sw, 0, trait);
                c.Restore();
            }
        }

        private void DessinerNuages(SKCanvas c, bool derriere)
        {
            int n = (int)Math.Round(Clamp((vRam - 25) / 75, 0, 1) * nuages.Length);
            if (Etat.MeteoOk) n = Math.Max(n, (int)Math.Round(Etat.MeteoNuages / 100.0 * nuages.Length * .85));   // le ciel de ta ville
            float sombre = Clamp((vRam - 55) / 40, 0, 1), z = R / 260, vent = .01f + vCpu / 100 * .08f, dt = dtImage;
            for (int i = 0; i < n; i++)
            {
                var nu = nuages[i];
                if (derriere) nuages[i].A += vent * dt * (.6f + nu.S * .4f);
                if ((i % 3 == 0) != derriere) continue;
                float a = nu.A + rot * .3f, x = CX + (float)Math.Cos(a) * R * nu.D, y = CY + (float)Math.Sin(a) * R * nu.D, L = Lumiere(a);
                if (!float.IsNaN(sourisX))
                {
                    float dx = x - sourisX, dy = y - sourisY, d2 = dx * dx + dy * dy, portee = 110 * z;
                    if (d2 < portee * portee) { float d = (float)Math.Sqrt(d2) + .01f, f = (1 - d / portee) * 34 * z * sourisVue; x += dx / d * f; y += dy / d * f; }
                }
                zonesNuages.Add((x, y));
                plein.Color = Rgb(Mix((245, 248, 255), (70, 74, 92), sombre), .55f + L * .45f, derriere ? .5f : .88f);
                for (int p = 0; p < 15; p += 3) c.DrawCircle(x + nu.P[p] * 28 * z * nu.S, y + nu.P[p + 1] * 16 * z * nu.S, nu.P[p + 2] * 13 * z * nu.S, plein);
                if (!derriere && vRam > 70 && rng.NextDouble() < dt * (vRam - 68) * .9) pluie.Add(new[] { a, nu.D - .02f, Rnd(.25f, .4f) });
                if (!derriere && vRam > 85 && rng.NextDouble() < dt * .045 * (vRam - 84) / 4) Eclair(a, nu.D);
            }
        }

        private void Eclair(float a, float d)
        {
            var pts = new List<SKPoint>(); float r = R * d;
            while (r > R) { float aa = a + Rnd(-.03f, .03f); pts.Add(new SKPoint(CX + (float)Math.Cos(aa) * r, CY + (float)Math.Sin(aa) * r)); r -= Rnd(6, 14); }
            pts.Add(new SKPoint(CX + (float)Math.Cos(a) * R, CY + (float)Math.Sin(a) * R));
            eclairs.Add((pts, .35f)); flash = .22f;
        }

        private void DessinerPluie(SKCanvas c)
        {
            float dt = dtImage;
            trait.Color = C(160, 190, 255, .55f); trait.StrokeWidth = 1;
            for (int i = pluie.Count - 1; i >= 0; i--)
            {
                var p = pluie[i]; p[1] -= p[2] * dt;
                if (p[1] <= 1.005f) { pluie.RemoveAt(i); continue; }
                float x = CX + (float)Math.Cos(p[0]) * R * p[1], y = CY + (float)Math.Sin(p[0]) * R * p[1];
                c.DrawLine(x, y, x - (float)Math.Cos(p[0]) * 7, y - (float)Math.Sin(p[0]) * 7, trait);
            }
            if (pluie.Count > 900) pluie.RemoveRange(0, pluie.Count - 900);
            for (int i = eclairs.Count - 1; i >= 0; i--)
            {
                var e = eclairs[i]; float vie = e.Vie - dt;
                if (vie <= 0) { eclairs.RemoveAt(i); continue; }
                eclairs[i] = (e.P, vie);
                trait.Color = C(235, 240, 255, vie * 2.6f); trait.StrokeWidth = 2;
                using (var p = new SKPath()) { p.MoveTo(e.P[0]); for (int k = 1; k < e.P.Count; k++) p.LineTo(e.P[k]); c.DrawPath(p, trait); }
            }
        }

        private void DessinerOiseaux(SKCanvas c)
        {
            int voulu = (int)Math.Round(Clamp((float)Math.Log(1 + vReseau / 60, 2) * 1.6f, 0, 12));
            while (oiseaux.Count < voulu) oiseaux.Add(new[] { Rnd(0, TAU), Rnd(1.45f, 1.75f), Rnd(.08f, .18f) * (rng.NextDouble() < .5 ? -1 : 1) });
            if (oiseaux.Count > voulu) oiseaux.RemoveRange(voulu, oiseaux.Count - voulu);
            trait.Color = C(200, 225, 255, .75f); trait.StrokeWidth = 1.3f;
            foreach (var o in oiseaux)
            {
                o[0] += o[2] * dtImage;
                float x = CX + (float)Math.Cos(o[0]) * R * o[1], y = CY + (float)Math.Sin(o[0]) * R * o[1], f = (float)Math.Sin(T * 9 + o[1] * 20) * 3;
                using (var p = new SKPath()) { p.MoveTo(x - 6, y - f); p.QuadTo(x - 2, y - 3, x, y); p.QuadTo(x + 2, y - 3, x + 6, y - f); c.DrawPath(p, trait); }
            }
        }

        private void DessinerBrouillard(SKCanvas c)
        {
            float k = Clamp((vJours - 3) / 7, 0, 1) * .22f;
            if (Etat.MeteoOk && (Etat.MeteoCode == 45 || Etat.MeteoCode == 48)) k = Math.Max(k, .16f);   // brouillard dans ta ville
            if (k <= 0) return;
            using (var sh = SKShader.CreateRadialGradient(new SKPoint(CX, CY), R * 1.9f, new[] { C(170, 175, 195, 0), C(170, 175, 195, 0), C(170, 175, 195, k), C(170, 175, 195, 0) }, new[] { 0f, .48f, .54f, 1f }, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawCircle(CX, CY, R * 1.9f, plein); plein.Shader = null; }   // (transparent au-delà)
        }

        private void DessinerEffets(SKCanvas c)
        {
            float dt = dtImage;
            for (int i = effets.Count - 1; i >= 0; i--)
            {
                var f = effets[i]; f[5] -= dt;
                if (f[5] <= 0) { effets.RemoveAt(i); continue; }
                if (f[0] == 0)   // étoile filante
                {
                    float tx = f[1] - f[3] * .12f, ty = f[2] - f[4] * .12f;
                    using (var sh = SKShader.CreateLinearGradient(new SKPoint(f[1], f[2]), new SKPoint(tx, ty), new[] { C(255, 250, 230, f[5]), C(255, 250, 230, 0) }, null, SKShaderTileMode.Clamp))
                    { trait.Shader = sh; trait.StrokeWidth = 2.2f; c.DrawLine(f[1], f[2], tx, ty, trait); trait.Shader = null; }
                    f[1] += f[3] * dt; f[2] += f[4] * dt;
                }
                else if (f[0] == 1)   // cœur
                {
                    f[2] -= 40 * dt; f[1] += (float)Math.Sin(f[5] * 8) * .6f;
                    plein.Color = C(255, 120, 160, Math.Min(1, f[5]));
                    using (var p = new SKPath())
                    {
                        float x = f[1], y = f[2], s = 7;
                        p.MoveTo(x, y + s * .9f); p.CubicTo(x - s * 1.4f, y - s * .2f, x - s * .6f, y - s * 1.2f, x, y - s * .35f); p.CubicTo(x + s * .6f, y - s * 1.2f, x + s * 1.4f, y - s * .2f, x, y + s * .9f);
                        c.DrawPath(p, plein);
                    }
                }
                else   // étincelle
                {
                    f[4] += 160 * dt; f[1] += f[3] * dt; f[2] += f[4] * dt;
                    plein.Color = C(255, 220, 140, f[5]); c.DrawRect(f[1], f[2], 2.5f, 2.5f, plein);
                }
            }
        }

        // ------------------------------------------------------------------ panneau (dessiné dans la scène)
        private SKRect rPanneau, rBoutonTemoin, rBoutonNettoyer, rBoutonReduire, rPastille, rDetails;
        /// <summary>Panneau épuré : les 5 barres (stockage, mémoire…) n'apparaissent qu'au clic sur « Détails ».</summary>
        public bool Details;
        public static string MotSante(int s) { return s >= 80 ? "En pleine forme" : s >= 60 ? "Ça va" : s >= 40 ? "Fatigué" : s >= 20 ? "Malade" : "En crise"; }
        private static SKColor CouleurBarre(double v) { return v < 60 ? C(111, 211, 154) : v < 82 ? C(255, 207, 107) : C(255, 122, 107); }

        public string Phrase()
        {
            var e = Etat;
            if (e.Morte) return T_("Ta planète est éteinte. Garde ton PC en forme quelques jours pour la faire renaître.");
            var gros = e.Programmes.FirstOrDefault(p => p.MemoireMo > 2500 || p.Cpu > 35);
            var ami = e.Programmes.FirstOrDefault(p => (p.MemoireMo > 2500 || p.Cpu > 35) && Apprivoisee(p.Nom));
            if (ami != null) return string.Format(T_("{0} ({1}) a très faim : il dévore {2} Go. Il te prévient !"), Surnom(ami.Nom) ?? Joli(ami.Nom), Joli(ami.Nom), (ami.MemoireMo / 1024).ToString("0.0"));
            if (e.Disque >= 88) return string.Format(T_("La forêt étouffe : le disque {0} est plein à {1} %."), e.Lecteur, Math.Round(e.Disque));
            if (e.Ram >= 85) return string.Format(T_("Tempête : la mémoire est pleine à {0} %."), Math.Round(e.Ram));
            if (gros != null) return string.Format(T_("Un monstre rôde : {0} dévore {1} Go."), Joli(gros.Nom), (gros.MemoireMo / 1024).ToString("0.0"));
            if (e.TempGo >= 3) return string.Format(T_("{0} Go de fichiers inutiles traînent. Un nettoyage s'impose."), e.TempGo.ToString("0.0"));
            if (e.Cpu >= 75) return string.Format(T_("Vent violent : le processeur tourne à {0} %."), Math.Round(e.Cpu));
            if (e.JoursAllume >= 6) return string.Format(T_("Le brouillard monte : pas de redémarrage depuis {0} jours."), Math.Floor(e.JoursAllume));
            if ((DateTime.Now - e.Renaissance).TotalDays < 1) return T_("Renaissance ! La vie repart sur ta planète.");
            return T_("Ciel dégagé. Ta planète va bien.");
        }
        private static string T_(string s) { try { return Langue.T(s); } catch { return s; } }

        /// <summary>Verre dépoli (comme Windows 11) : le ciel flouté derrière, un voile sombre, un liseré clair en haut.</summary>
        private SKImageFilter flou;
        private void Verre(SKCanvas c, SKRect r, float rayon)
        {
            if (!Etat.Modeste && ciel != null)
            {
                c.Save();
                using (var forme = new SKRoundRect(r, rayon)) c.ClipRoundRect(forme, SKClipOperation.Intersect, true);
                flou = flou ?? SKImageFilter.CreateBlur(14, 14);
                using (var p = new SKPaint { ImageFilter = flou, FilterQuality = SKFilterQuality.Low })
                {
                    float kx = ciel.Width / Math.Max(1f, W), ky = ciel.Height / Math.Max(1f, H);
                    c.DrawBitmap(ciel, new SKRect((r.Left - 20) * kx, (r.Top - 20) * ky, (r.Right + 20) * kx, (r.Bottom + 20) * ky), new SKRect(r.Left - 20, r.Top - 20, r.Right + 20, r.Bottom + 20), p);
                }
                c.Restore();
                Rond(c, r, rayon, C(9, 15, 36, .55f), C(190, 215, 255, .22f));
                trait.Color = C(255, 255, 255, .14f); trait.StrokeWidth = 1;
                c.DrawLine(r.Left + rayon, r.Top + .5f, r.Right - rayon, r.Top + .5f, trait);
            }
            else Rond(c, r, rayon, C(9, 15, 36, .82f), C(160, 190, 255, .16f));
        }

        private void Rond(SKCanvas c, SKRect r, float rayon, SKColor fond, SKColor? bord = null)
        {
            plein.Shader = null; plein.Color = fond; c.DrawRoundRect(r, rayon, rayon, plein);
            if (bord.HasValue) { trait.Color = bord.Value; trait.StrokeWidth = 1; c.DrawRoundRect(r, rayon, rayon, trait); }
        }
        private void Ecrire(SKCanvas c, string s, float x, float y, float taille, SKColor couleur, bool gras = false, SKTextAlign aligne = SKTextAlign.Left)
        {
            texte.Typeface = gras ? policeGras : police; texte.TextSize = taille; texte.Color = couleur; texte.TextAlign = aligne;
            if (string.IsNullOrEmpty(s) || texte.ContainsGlyphs(s)) { c.DrawText(s ?? "", x, y, texte); texte.TextAlign = SKTextAlign.Center; return; }
            // un symbole absent de Segoe UI (✔ ★ ▸…) : on l'écrit avec la police de secours de Windows, sinon il sort en carré vide
            var morceaux = new List<(string, SKTypeface)>(); var principale = texte.Typeface; float total = 0;
            var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
            while (e.MoveNext())
            {
                string g = (string)e.Current; texte.Typeface = principale;
                SKTypeface tf = principale;
                if (!texte.ContainsGlyphs(g)) tf = Secours(char.ConvertToUtf32(g, 0), gras) ?? principale;
                if (morceaux.Count > 0 && morceaux[morceaux.Count - 1].Item2 == tf) morceaux[morceaux.Count - 1] = (morceaux[morceaux.Count - 1].Item1 + g, tf);
                else morceaux.Add((g, tf));
            }
            texte.TextAlign = SKTextAlign.Left;
            foreach (var m in morceaux) { texte.Typeface = m.Item2; total += texte.MeasureText(m.Item1); }
            float px = aligne == SKTextAlign.Center ? x - total / 2 : aligne == SKTextAlign.Right ? x - total : x;
            foreach (var m in morceaux) { texte.Typeface = m.Item2; c.DrawText(m.Item1, px, y, texte); px += texte.MeasureText(m.Item1); }
            texte.Typeface = principale; texte.TextAlign = SKTextAlign.Center;
        }
        private readonly Dictionary<int, SKTypeface> secours = new Dictionary<int, SKTypeface>();
        private SKTypeface Secours(int code, bool gras)
        {
            int cle = gras ? -code : code;
            if (secours.TryGetValue(cle, out var tf)) return tf;
            try { tf = SKFontManager.Default.MatchCharacter("Segoe UI Symbol", gras ? SKFontStyle.Bold : SKFontStyle.Normal, null, code); } catch { tf = null; }
            secours[cle] = tf; return tf;
        }
        private List<string> Couper(string s, float largeur, float taille, bool gras = false)
        {
            texte.Typeface = gras ? policeGras : police; texte.TextSize = taille;
            var lignes = new List<string>(); string ligne = "";
            foreach (var mot in (s ?? "").Split(' '))
            {
                string essai = ligne.Length == 0 ? mot : ligne + " " + mot;
                if (texte.MeasureText(essai) > largeur && ligne.Length > 0) { lignes.Add(ligne); ligne = mot; } else ligne = essai;
            }
            if (ligne.Length > 0) lignes.Add(ligne);
            return lignes;
        }

        private void DessinerPanneau(SKCanvas c)
        {
            var e = Etat; int s = e.Sante; var col = CouleurBarre(100 - s);
            float w = 320, x = ZG + ZL - w - 22, y0 = ZH + ZT - 58;
            var lignesPhrase = Couper(Phrase(), w - 32, 13.5f);
            bool temoin = e.TemoinAttend || e.Fleurs + e.Pierres > 0;
            var missions = e.Missions ?? new List<Mission>();
            string meteo = e.MeteoOk ? string.Format(T_("Météo à {0} : {1} °C, {2}"), e.MeteoVille, Math.Round(e.MeteoTemp), T_(e.MeteoTexte ?? "")) : null;
            float hCroissance = 52 + (missions.Count > 0 ? 22 + missions.Count * 19 : 0) + 8;
            float h = 16 + 34 + 10 + lignesPhrase.Count * 18 + 8 + hCroissance + (meteo != null ? 20 : 0) + 24 + (Details ? 5 * 38 : 0) + (temoin ? 26 : 0) + 14 + 40 + 16;
            if (h > ZT - 80) h = ZT - 80;   // (petit écran)
            rPanneau = new SKRect(x, y0 - h, x + w, y0);
            Verre(c, rPanneau, 16);
            float y = rPanneau.Top + 16;
            plein.Color = col; c.DrawCircle(x + 22, y + 13, 6, plein);
            plein.Color = col.WithAlpha(46); c.DrawCircle(x + 22, y + 13, 10, plein);
            Ecrire(c, e.Morte ? T_("Planète éteinte") : T_(MotSante(s)), x + 38, y + 12, 16, C(234, 242, 255), true);
            Ecrire(c, T_("Santé de ton PC"), x + 38, y + 29, 12, C(157, 176, 207));
            Ecrire(c, s.ToString(), x + w - 54, y + 24, 28, col, true, SKTextAlign.Right);
            rBoutonReduire = new SKRect(x + w - 46, y + 4, x + w - 16, y + 34);
            plein.Color = C(255, 255, 255, .07f); c.DrawCircle(rBoutonReduire.MidX, rBoutonReduire.MidY, 15, plein);
            trait.Color = C(234, 242, 255); trait.StrokeWidth = 1.6f; c.DrawLine(rBoutonReduire.MidX - 5, rBoutonReduire.MidY, rBoutonReduire.MidX + 5, rBoutonReduire.MidY, trait);
            y += 44;
            foreach (var l in lignesPhrase) { Ecrire(c, l, x + 16, y + 13, 13.5f, C(213, 224, 247)); y += 18; }
            y += 8;
            // la planète qui grandit : palier, énergie jusqu'au suivant, missions du jour
            string titrePalier = string.Format(T_("Palier {0} · {1}"), e.Palier, T_(e.NomPalier));
            texte.Typeface = policeGras; texte.TextSize = 13;
            if (e.Serie >= 2) { string avec = titrePalier + "  ·  " + string.Format(T_("{0} jours en forme"), e.Serie); if (texte.MeasureText(avec) < w - 32) titrePalier = avec; }
            Ecrire(c, titrePalier, x + 16, y + 13, 13, C(255, 214, 120), true);
            var jauge = new SKRect(x + 16, y + 22, x + w - 16, y + 28);
            Rond(c, jauge, 3, C(255, 255, 255, .1f));
            double plage = Math.Max(1, e.SeuilSuivant - e.SeuilPalier);
            float pc = e.NomSuivant == null ? 1 : (float)Clamp((float)((e.Energie - e.SeuilPalier) / plage), 0, 1);
            if (pc > 0) Rond(c, new SKRect(jauge.Left, jauge.Top, jauge.Left + jauge.Width * pc, jauge.Bottom), 3, C(255, 196, 90));
            Ecrire(c, e.NomSuivant == null ? T_("Palier maximum atteint") : string.Format(T_("{0} / {1} d'énergie · prochain : {2}"), Math.Round(e.Energie), Math.Round(e.SeuilSuivant), T_(e.NomSuivant)), x + 16, y + 44, 11.5f, C(157, 176, 207));
            y += 52;
            if (missions.Count > 0)
            {
                Ecrire(c, T_("Missions du jour (+10 chacune)"), x + 16, y + 14, 12, C(234, 242, 255), true); y += 22;
                foreach (var m in missions)
                {
                    var lm = Couper(T_(m.Texte), w - 52, 12);
                    string tm = lm.Count > 1 ? lm[0].TrimEnd() + "…" : (lm.Count > 0 ? lm[0] : "");
                    Ecrire(c, m.Faite ? "✔" : "○", x + 18, y + 13, 12, m.Faite ? C(111, 211, 154) : C(157, 176, 207), true);
                    Ecrire(c, tm, x + 36, y + 13, 12, m.Faite ? C(140, 160, 190) : C(213, 224, 247));
                    y += 19;
                }
            }
            y += 8;
            if (meteo != null) { Ecrire(c, meteo, x + 16, y + 12, 12, C(157, 200, 255)); y += 20; }
            var lignes = new (string, string, double, string)[]
            {
                (T_("Stockage"), T_("la forêt"), e.Disque, Math.Round(e.Disque) + " %"),
                (T_("Mémoire"), T_("la météo"), e.Ram, Math.Round(e.Ram) + " %"),
                (T_("Processeur"), T_("le vent"), e.Cpu, Math.Round(e.Cpu) + " %"),
                (T_("Fichiers inutiles"), T_("les déchets"), Math.Min(100, e.TempGo / 5 * 100), e.TempGo.ToString("0.0") + " Go"),
                (T_("Vitalité"), T_("sur plusieurs jours"), e.Vitalite, Math.Round(e.Vitalite) + " / 100"),
            };
            // une seule ligne résumée ; les barres au clic
            string resume = Details ? T_("Masquer les détails") + "  ▾"
                : string.Format(T_("Détails : stockage {0} %, mémoire {1} %, processeur {2} %"), Math.Round(e.Disque), Math.Round(e.Ram), Math.Round(e.Cpu)) + "  ▸";
            rDetails = new SKRect(x + 8, y, x + w - 8, y + 24);
            float tr = 12; texte.Typeface = police; texte.TextSize = tr;   // un peu plus petit si la ligne dépasse du panneau
            float lr = texte.MeasureText(resume); if (lr > w - 32) tr = Math.Max(9, tr * (w - 34) / lr);
            Ecrire(c, resume, x + 16, y + 16, tr, C(157, 200, 255));
            y += 24;
            for (int i = 0; Details && i < lignes.Length; i++)
            {
                var (nom, sous, v, val) = lignes[i];
                Ecrire(c, nom, x + 16, y + 13, 12.5f, C(234, 242, 255), true);
                Ecrire(c, sous, x + 16, y + 27, 11, C(157, 176, 207));
                var barre = new SKRect(x + 138, y + 10, x + w - 70, y + 16);
                Rond(c, barre, 3, C(255, 255, 255, .1f));
                float pct = (float)Clamp((float)v, 0, 100) / 100;
                if (pct > 0) Rond(c, new SKRect(barre.Left, barre.Top, barre.Left + barre.Width * pct, barre.Bottom), 3, i == 4 ? CouleurBarre(100 - v) : CouleurBarre(v));
                Ecrire(c, val, x + w - 16, y + 17, 12.5f, C(234, 242, 255), false, SKTextAlign.Right);
                y += 38;
            }
            if (temoin)
            {
                string t = e.TemoinAttend ? (e.TemoinRaison == "question" ? T_("Le Témoin t'attend pour la question du soir.") : T_("Le Témoin a quelque chose à te rappeler."))
                    : Langue.F("Ton jardin : {0} fleur(s), {1} pierre(s).", e.Fleurs, e.Pierres);
                Ecrire(c, t, x + 16, y + 14, 13, C(255, 207, 107)); y += 26;
            }
            y += 6;
            float bw = (w - 32 - 8) / 2;
            rBoutonTemoin = new SKRect(x + 16, y, x + 16 + bw, y + 40);
            rBoutonNettoyer = new SKRect(rBoutonTemoin.Right + 8, y, rBoutonTemoin.Right + 8 + bw, y + 40);
            bool or = e.TemoinAttend;
            Rond(c, rBoutonTemoin, 10, or ? C(255, 207, 107) : C(31, 45, 92));
            Ecrire(c, or ? T_("Lui répondre") : T_("Le Témoin"), rBoutonTemoin.MidX, rBoutonTemoin.MidY + 4.5f, 13, or ? C(42, 28, 0) : C(234, 242, 255), true, SKTextAlign.Center);
            Rond(c, rBoutonNettoyer, 10, C(31, 45, 92));
            Ecrire(c, T_("Ouvrir Velox"), rBoutonNettoyer.MidX, rBoutonNettoyer.MidY + 4.5f, 13, C(234, 242, 255), true, SKTextAlign.Center);
        }

        private void DessinerPastille(SKCanvas c)
        {
            int s = Etat.Sante; string t = "Velox · " + s + " · " + (Etat.Morte ? T_("éteinte") : T_(MotSante(s))) + " · ★" + Etat.Palier;
            texte.Typeface = policeGras; texte.TextSize = 14; float lw = texte.MeasureText(t);
            float zd = ZG + ZL, zb = ZH + ZT;
            rPastille = new SKRect(zd - 22 - lw - 52, zb - 58 - 42, zd - 22, zb - 58);
            // jauge du palier sous le texte
            double plage = Math.Max(1, Etat.SeuilSuivant - Etat.SeuilPalier);
            float pc = Etat.NomSuivant == null ? 1 : (float)Clamp((float)((Etat.Energie - Etat.SeuilPalier) / plage), 0, 1);
            Verre(c, rPastille, 21);
            plein.Color = CouleurBarre(100 - s); c.DrawCircle(rPastille.Left + 22, rPastille.MidY, 6, plein);
            Ecrire(c, t, rPastille.Left + 38, rPastille.MidY + 5, 14, C(234, 242, 255), true);
            var jauge = new SKRect(rPastille.Left + 38, rPastille.Bottom - 8, rPastille.Right - 18, rPastille.Bottom - 5);
            Rond(c, jauge, 1.5f, C(255, 255, 255, .08f));
            if (pc > 0) Rond(c, new SKRect(jauge.Left, jauge.Top, jauge.Left + jauge.Width * pc, jauge.Bottom), 1.5f, C(255, 196, 90, .9f));
        }

        // ------------------------------------------------------------------ bulles
        private sealed class Bulle { public float X, Y; public string Titre, Texte; public List<(string Libelle, int Style, Action<Bouton> Faire)> Boutons = new List<(string, int, Action<Bouton>)>(); public SKRect Cadre, Fermer; public List<SKRect> Zones = new List<SKRect>(); public string Cible; public int Arme = -1; public DateTime ArmeLe; }
        internal sealed class Bouton { public int Index; }
        private Bulle bulle;

        private void OuvrirBulle(float x, float y, string titre, string texteBulle, string cible = null)
        {
            bulle = new Bulle { X = x, Y = y, Titre = titre, Texte = texteBulle, Cible = cible };
        }

        private void DessinerBulle(SKCanvas c)
        {
            var b = bulle; float w = 280;
            var lignes = Couper(b.Texte, w - 32, 13);
            float h = 16 + 20 + 6 + lignes.Count * 17 + (b.Boutons.Count > 0 ? 12 + b.Boutons.Count * 46 : 0) + 14;
            float x = Clamp(b.X + 16, 10, W - w - 10), y = Clamp(b.Y - h - 16, 10, H - h - 10);
            b.Cadre = new SKRect(x, y, x + w, y + h);
            Rond(c, b.Cadre, 14, C(10, 16, 38, .94f), C(160, 190, 255, .22f));
            Ecrire(c, b.Titre, x + 16, y + 30, 16, C(234, 242, 255), true);
            b.Fermer = new SKRect(x + w - 38, y + 8, x + w - 8, y + 38);
            trait.Color = C(157, 176, 207); trait.StrokeWidth = 1.6f;
            c.DrawLine(b.Fermer.MidX - 5, b.Fermer.MidY - 5, b.Fermer.MidX + 5, b.Fermer.MidY + 5, trait); c.DrawLine(b.Fermer.MidX + 5, b.Fermer.MidY - 5, b.Fermer.MidX - 5, b.Fermer.MidY + 5, trait);
            float yy = y + 48;
            foreach (var l in lignes) { Ecrire(c, l, x + 16, yy + 12, 13, C(157, 176, 207)); yy += 17; }
            yy += 12; b.Zones.Clear();
            for (int i = 0; i < b.Boutons.Count; i++)
            {
                var (lib, style, _) = b.Boutons[i];
                var r = new SKRect(x + 16, yy, x + w - 16, yy + 40); b.Zones.Add(r);
                Rond(c, r, 10, style == 2 ? C(255, 207, 107) : style == 1 ? C(90, 31, 43) : C(31, 45, 92));
                string libelle = b.Arme == i ? T_("Sûr ? Clique encore pour confirmer") : lib;
                Ecrire(c, libelle, r.MidX, r.MidY + 4.5f, 13, style == 2 ? C(42, 28, 0) : C(234, 242, 255), true, SKTextAlign.Center);
                yy += 46;
            }
            if (b.Arme >= 0 && (DateTime.Now - b.ArmeLe).TotalSeconds > 4) b.Arme = -1;
        }

        // ------------------------------------------------------------------ souris (transmise depuis le bureau)
        private bool glisse, bouge; private float basX, basY, angleDernier; private DateTime tempsDernier;
        /// <summary>Survol : vrai si la souris est sur quelque chose de cliquable (pour le curseur).</summary>
        public string Survol(float x, float y)
        {
            if (glisse) return null;
            var z = Viser(x, y);
            return z.Type switch
            {
                "creature" => z.Creature.Nom + (z.Creature.Monstre ? " · " + T_("monstre") : ""),
                "gardien" => T_("Le Témoin"),
                "fleur" => T_("Une promesse"),
                "dechet" => T_("Fichiers inutiles"),
                _ => null,
            };
        }

        private (string Type, Creature Creature, int Fleur, int TypeFleur) Viser(float x, float y)
        {
            bool Dans(float ox, float oy, float r) { return (ox - x) * (ox - x) + (oy - y) * (oy - y) < r * r; }
            if (Dans(gardienX, gardienY, gardienR + 10)) return ("gardien", null, -1, 0);
            foreach (var cr in creatures.Values) if (!cr.Parti && cr.Sx != 0 && Dans(cr.Sx, cr.Sy, cr.Rayon + 8)) return ("creature", cr, -1, 0);
            foreach (var f in zonesFleurs) if (Dans(f.X, f.Y, 12)) return ("fleur", null, f.I, f.Type);
            foreach (var d in zonesDechets) if (Dans(d.X, d.Y, 12)) return ("dechet", null, -1, 0);
            float r = (float)Math.Sqrt((x - CX) * (x - CX) + (y - CY) * (y - CY));
            return (r < R ? "planete" : r < R * 1.35f ? "atmo" : "ciel", null, -1, 0);
        }

        /// <summary>Vrai si ce point est « à la planète » (zone qui prend la souris) plutôt qu'au bureau.</summary>
        public bool Capte(float x, float y)
        {
            if (bulle != null && bulle.Cadre.Contains(x, y)) return true;
            if (PanneauVisible ? rPanneau.Contains(x, y) : rPastille.Contains(x, y)) return true;
            var v = Viser(x, y).Type;
            return v != "ciel";
        }

        public void Appui(float x, float y)
        {
            Touchee();
            basX = x; basY = y; bouge = false;
            if (bulle != null && bulle.Cadre.Contains(x, y)) return;
            if (PanneauVisible && rPanneau.Contains(x, y)) return;
            float r = (float)Math.Sqrt((x - CX) * (x - CX) + (y - CY) * (y - CY));
            if (r < R * 1.4f) { glisse = true; angleDernier = (float)Math.Atan2(y - CY, x - CX); tempsDernier = DateTime.Now; spin = 0; }
        }

        public void Deplacer(float x, float y)
        {
            if (!glisse) return;
            if (Math.Abs(x - basX) + Math.Abs(y - basY) > 6) bouge = true;
            float a = (float)Math.Atan2(y - CY, x - CX), d = EcartAngle(a, angleDernier);
            rot += d;
            double ms = Math.Max(1, (DateTime.Now - tempsDernier).TotalMilliseconds);
            spin = Clamp(d / (float)ms * 1000 * .9f, -2.5f, 2.5f) - .012f;
            angleDernier = a; tempsDernier = DateTime.Now;
        }

        public void Relacher(float x, float y)
        {
            bool etaitGlisse = glisse && bouge;
            glisse = false;
            if (etaitGlisse) { if (!Demo) try { Croissance.Mission("tourner"); Croissance.Remplir(Etat); } catch { } return; }
            Clic(x, y);
        }

        public void Clic(float x, float y)
        {
            // bulle ouverte
            if (bulle != null)
            {
                if (bulle.Fermer.Contains(x, y)) { bulle = null; return; }
                for (int i = 0; i < bulle.Zones.Count; i++) if (bulle.Zones[i].Contains(x, y)) { bulle.Boutons[i].Faire(new Bouton { Index = i }); return; }
                if (bulle.Cadre.Contains(x, y)) return;
            }
            // panneau
            if (PanneauVisible && rPanneau.Contains(x, y))
            {
                if (rBoutonReduire.Contains(x, y)) { PanneauVisible = false; Placer(); }
                else if (rDetails.Contains(x, y)) Details = !Details;
                else if (rBoutonTemoin.Contains(x, y)) Demander(() => Actions?.OuvrirVelox(null, "temoin"));
                else if (rBoutonNettoyer.Contains(x, y)) Demander(() => Actions?.OuvrirVelox(null, null));
                return;
            }
            if (!PanneauVisible && rPastille.Contains(x, y)) { PanneauVisible = true; Placer(); return; }
            var v = Viser(x, y);
            switch (v.Type)
            {
                case "creature": BulleCreature(v.Creature, x, y); return;
                case "gardien": BulleGardien(x, y); return;
                case "fleur": BulleFleur(v.Fleur, v.TypeFleur, x, y); return;
                case "dechet": BulleDechets(x, y); return;
            }
            bulle = null;
            if (v.Type == "ciel" && (x - CX) * (x - CX) + (y - CY) * (y - CY) < R * R * 4.8f) { float a = (float)Math.PI / 2 + Rnd(.1f, .4f) * (float)Math.PI * (rng.NextDouble() < .5 ? 1 : -1); effets.Add(new[] { 0f, x, y, (float)Math.Cos(a) * -420, (float)Math.Sin(a) * 420, 1.1f }); }
            else if (v.Type == "atmo" && vRam > 85) Eclair((float)Math.Atan2(y - CY, x - CX), 1.25f);
            else if (v.Type == "planete") for (int i = 0; i < 14; i++) effets.Add(new[] { 2f, x, y, Rnd(-60, 60), Rnd(-80, 10), Rnd(.5f, 1) });
        }

        private void Demander(Action a) { if (Demo) return; try { a(); } catch { } }

        private void BulleCreature(Creature cr, float x, float y)
        {
            string quoi = cr.Monstre ? T_("Un monstre : il dévore ta mémoire ou ton processeur.") : T_("Une créature tranquille.");
            string mem = cr.Mem >= 1024 ? (cr.Mem / 1024).ToString("0.0") + " Go" : Math.Round(cr.Mem) + " Mo";
            Etat.Affection.TryGetValue(cr.Nom, out int aff);
            string coeurs = new string('♥', Math.Min(aff, Croissance.CaressesPourApprivoiser)) + new string('♡', Math.Max(0, Croissance.CaressesPourApprivoiser - aff));
            string lien = Apprivoisee(cr.Nom) ? string.Format(T_("Apprivoisé : il s'appelle {0}."), Surnom(cr.Nom)) : string.Format(T_("Affection {0} : laisse ta souris dessus pour le caresser."), coeurs);
            OuvrirBulle(x, y, Surnom(cr.Nom) != null ? Surnom(cr.Nom) + " · " + Joli(cr.Nom) : Joli(cr.Nom), quoi + " " + string.Format(T_("{0} de mémoire · {1} % de processeur."), mem, cr.Cpu.ToString("0.0")) + " " + lien, cr.Nom);
            bulle.Boutons.Add((T_("Caresser"), 0, _ => Caresser(cr)));
            if (!Demo) try { Croissance.Mission("regarder"); Croissance.Remplir(Etat); } catch { }
            if (Apprivoisee(cr.Nom) && !Demo) bulle.Boutons.Add((T_("Lui donner un autre nom"), 0, _ => { try { var n = Croissance.Renommer(cr.Nom); Croissance.Remplir(Etat); if (n != null) bulle.Titre = n + " · " + Joli(cr.Nom); } catch { } }));
            if (DonneesPlanete.EstProtege(cr.Nom)) { bulle.Texte += " " + T_("Windows ou ton son en ont besoin : on le laisse tranquille."); return; }   // pas de bouton inutile
            bulle.Boutons.Add((T_("Fermer ce programme"), 1, btn =>
            {
                if (bulle.Arme != btn.Index) { bulle.Arme = btn.Index; bulle.ArmeLe = DateTime.Now; return; }
                bulle.Arme = -1;
                if (Demo) { bulle.Texte = T_("Démo : la créature est partie."); bulle.Boutons.Clear(); cr.Parti = true; Etat.Programmes.RemoveAll(p => p.Nom == cr.Nom); return; }
                if (Actions == null) return;
                bulle.Texte = string.Format(T_("Velox demande à {0} de se fermer…"), Joli(cr.Nom)); bulle.Boutons.Clear();
                string nom = cr.Nom;
                try { Actions.FermerProgramme(nom, msg => System.Threading.Interlocked.Exchange(ref resultatFermeture, Tuple.Create(nom, msg))); try { Croissance.ProgrammeFerme(); } catch { } }
                catch (Exception ex) { bulle.Texte = ex.Message; }
            }));
        }

        private void BulleGardien(float x, float y)
        {
            var e = Etat;
            string t = e.TemoinAttend
                ? (e.TemoinRaison == "question" ? T_("Il t'attend pour la question du soir.") : T_("Il a quelque chose à te rappeler…"))
                : Langue.F("Il veille sur ta planète. Ton jardin : {0} fleur(s), {1} pierre(s).", e.Fleurs, e.Pierres);
            OuvrirBulle(x, y, T_("Le Témoin"), t);
            bulle.Boutons.Add((e.TemoinAttend ? T_("Lui répondre") : T_("Lui parler"), 2, _ => { Demander(() => Actions?.OuvrirVelox(null, "temoin")); bulle = null; }));
        }

        private void BulleFleur(int index, int type, float x, float y)
        {
            string titre = type == 0 ? T_("Promesse tenue") : type == 1 ? T_("Promesse tenue à moitié") : T_("Promesse pas tenue");
            string t = index >= 0 && index < Etat.TextesJardin.Count ? "« " + Etat.TextesJardin[index] + " »" : T_("Chaque promesse vérifiée par le Témoin laisse une trace ici.");
            OuvrirBulle(x, y, titre, t);
        }

        private void BulleDechets(float x, float y)
        {
            OuvrirBulle(x, y, T_("Fichiers inutiles"), string.Format(T_("{0} Go de fichiers inutiles traînent sur ta planète. Velox te montre tout avant de nettoyer."), Etat.TempGo.ToString("0.0")));
            bulle.Boutons.Add((T_("Nettoyer avec Velox"), 2, _ => { if (Demo) { Etat.TempGo = .1; Jardiniers(); bulle.Texte = T_("Démo : les jardiniers ramassent les déchets."); bulle.Boutons.Clear(); return; } Demander(() => Actions?.OuvrirVelox("nettoyer", null)); bulle = null; }));
        }

        /// <summary>(captures) ouvre une bulle d'exemple sur la première créature.</summary>
        public void BulleExemple()
        {
            var cr = creatures.Values.FirstOrDefault(c => c.Sx > 0);
            if (cr != null) BulleCreature(cr, cr.Sx, cr.Sy);
        }
    }
}
