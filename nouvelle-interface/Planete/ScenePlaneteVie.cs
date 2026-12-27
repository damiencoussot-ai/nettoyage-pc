// Velox - ce qui fait vivre la planète au jour le jour : les paliers qu'elle gagne (rivières, fleurs, village, lune,
// anneaux, halo), les créatures qu'on caresse et qu'on apprivoise, les infobulles au survol, la visite de
// découverte, le menu du clic droit, les saisons et la vraie météo.
using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace NettoyagePC.Nouveau.Planete
{
    internal sealed partial class ScenePlanete
    {
        // ------------------------------------------------------------------ état
        private int palierVu;
        private float infoDepuis; private string infoTexte; private float infoX, infoY;
        private int visiteEtape; private float visiteAttente;
        private readonly List<(float X, float Y)> zonesNuages = new List<(float, float)>();
        private readonly List<float[]> neige = new List<float[]>();
        private float lune1X = float.NaN, lune1Y, lune2X = float.NaN, lune2Y;
        /// <summary>Clic droit → « Masquer pendant 1 heure » : la planète hôte se cache jusqu'à cette heure.</summary>
        public DateTime MasqueJusque = DateTime.MinValue;

        /// <summary>Zone de l'écran principal dans la fenêtre (plusieurs écrans : le ciel couvre tout, la planète reste ici).</summary>
        public SKRect Zone = SKRect.Empty;
        private float ZG => Zone.IsEmpty ? 0 : Zone.Left;
        private float ZH => Zone.IsEmpty ? 0 : Zone.Top;
        private float ZL => Zone.IsEmpty ? W : Zone.Width;
        private float ZT => Zone.IsEmpty ? H : Zone.Height;

        /// <summary>0 hiver, 1 printemps, 2 été, 3 automne (inversé dans l'hémisphère sud quand la ville est connue).</summary>
        private int Saison
        {
            get
            {
                int m = Maintenant.Month, s = m == 12 || m <= 2 ? 0 : m <= 5 ? 1 : m <= 8 ? 2 : 3;
                return Etat.MeteoOk && Etat.MeteoLatitude < 0 ? (s + 2) % 4 : s;
            }
        }

        private (float, float, float) FeuilleSaison((float, float, float) f, float k)
        {
            switch (Saison)
            {
                case 0: return Mix(f, (205, 222, 232), .5f);
                case 1: return k < .3f ? (240, 165, 205) : Mix(f, (140, 225, 120), .25f);
                case 3: return Mix(f, k > .5f ? (226, 142, 58) : (190, 88, 48), .75f);
                default: return f;
            }
        }

        // ------------------------------------------------------------------ thèmes (Premium) et créatures rares
        private string themeVu = "classique";
        public static readonly (string Id, string Nom)[] Themes = { ("classique", "Classique"), ("desert", "Désert"), ("glace", "Glace"), ("ocean", "Océan"), ("volcan", "Volcan") };
        private void AppliquerTheme(string t)
        {
            themeVu = t;
            switch (t)
            {
                case "desert": Ocean = (58, 150, 175); Sol = (214, 172, 104); Atmo = (150, 214, 255); Feuille = (128, 176, 84); Feuille2 = (96, 140, 62); break;
                case "glace": Ocean = (36, 92, 152); Sol = (222, 234, 246); Atmo = (176, 224, 255); Feuille = (172, 214, 226); Feuille2 = (120, 172, 194); break;
                case "ocean": Ocean = (16, 112, 176); Sol = (86, 196, 160); Atmo = (96, 232, 232); Feuille = (90, 214, 170); Feuille2 = (40, 160, 140); break;
                case "volcan": Ocean = (66, 30, 36); Sol = (76, 64, 66); Atmo = (205, 140, 255); Feuille = (226, 96, 44); Feuille2 = (166, 62, 32); break;
                default: Ocean = (29, 79, 143); Sol = (63, 156, 99); Atmo = (111, 196, 255); Feuille = (95, 199, 127); Feuille2 = (47, 143, 91); break;
            }
            disque?.Dispose(); disque = null;
        }

        /// <summary>Premium : chaque jour, quelques créatures sont dorées (rares).</summary>
        private bool Rare(string nom)
        {
            if (!Etat.Premium || string.IsNullOrEmpty(nom)) return false;
            int h = 7; foreach (char ch in (nom.ToLowerInvariant() + Maintenant.ToString("yyyyMMdd"))) h = h * 31 + ch;
            return (uint)h % 5 == 0;
        }

        // ------------------------------------------------------------------ simulation
        private void AvancerVie(float dt)
        {
            var e = Etat;
            if ((e.Position ?? "centre") != positionVue || (e.Taille ?? "moyenne") != tailleVue) Replacer();   // réglage changé dans Velox
            AvancerFetes(dt);
            string theme = e.Premium ? (e.Theme ?? "classique") : "classique";
            if (theme != themeVu) AppliquerTheme(theme);
            foreach (var cr in creatures.Values) if (!cr.Parti && cr.Sx != 0 && Rare(cr.Nom) && rng.NextDouble() < dt * 1.2) effets.Add(new[] { 2f, cr.Sx + Rnd(-6, 6), cr.Sy - 8, Rnd(-20, 20), Rnd(-40, -10), Rnd(.4f, .8f) });
            // bilan de la semaine (une fois)
            if (e.BilanSemaine && !Demo && bulle == null && visiteEtape <= 0)
            {
                e.BilanSemaine = false;
                try { Croissance.BilanVu(); } catch { }
                OuvrirBulle(CX - 140, CY - R * 1.05f, T_("Ta semaine"),
                    string.Format(T_("{0} d'énergie gagnée, {1} mission(s) faite(s), note moyenne {2}/100 sur {3} jour(s). Palier {4} : {5}."), (e.SemaineGain >= 0 ? "+" : "") + e.SemaineGain, e.SemaineMissions, e.SemaineNote, e.SemaineJours, e.Palier, T_(e.NomPalier)));
            }
            // un palier de plus : fête
            if (e.Ok)
            {
                if (palierVu == 0) palierVu = e.Palier;
                else if (e.Palier > palierVu)
                {
                    palierVu = e.Palier; PluieEtoiles(); flash = Math.Max(flash, .18f);
                    var pal = Croissance.Paliers[Math.Max(1, Math.Min(Croissance.Paliers.Length, e.Palier)) - 1];
                    OuvrirBulle(CX - 140, CY - R * 1.05f, string.Format(T_("Ta planète a grandi : palier {0} !"), e.Palier), T_(pal.Apparition));
                }
                else if (e.Palier < palierVu) palierVu = e.Palier;
            }

            // caresse au survol : la souris posée sur une créature
            foreach (var cr in creatures.Values) if (cr.Recharge > 0) cr.Recharge -= dt;
            if (!float.IsNaN(sourisX) && bulle == null)
            {
                var cr = creatures.Values.FirstOrDefault(k => !k.Parti && k.Sx != 0 && (k.Sx - sourisX) * (k.Sx - sourisX) + (k.Sy - sourisY) * (k.Sy - sourisY) < (k.Rayon + 6) * (k.Rayon + 6));
                if (cr != null && cr.Recharge <= 0) { cr.Caresse += dt; if (cr.Caresse >= .7f) Caresser(cr); }
                foreach (var k in creatures.Values) if (k != cr) k.Caresse = 0;
                // les créatures apprivoisées viennent vers la souris quand elle passe près de la planète
                float dx = sourisX - CX, dy = sourisY - CY;
                if (dx * dx + dy * dy < R * R * 5)
                {
                    float am = (float)Math.Atan2(dy, dx);
                    foreach (var k in creatures.Values)
                        if (!k.Parti && Apprivoisee(k.Nom)) { float d = EcartAngle(am - rot, k.A); if (Math.Abs(d) > .06f) { k.Dir = d < 0 ? -1 : 1; k.A += Math.Sign(d) * .09f * dt; } }
                }
            }

            // infobulle : la souris immobile sur quelque chose
            if (!float.IsNaN(sourisX)) infoDepuis += dt; else { infoDepuis = 0; infoTexte = null; }

            // visite de découverte (une seule fois, au premier lancement)
            if (!Demo && e.Ok && !e.VisiteFaite && visiteEtape == 0 && bulle == null) { visiteAttente += dt; if (visiteAttente > 4) VisiteEtape(1); }
            if (visiteEtape > 0 && bulle == null) { visiteEtape = -1; try { Croissance.Visite(true); } catch { } e.VisiteFaite = true; }

            // vraie météo
            if (e.MeteoOk && !e.Modeste)
            {
                int code = e.MeteoCode;
                bool pluieReelle = (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || code >= 95;
                bool neigeReelle = (code >= 71 && code <= 77) || code == 85 || code == 86;
                float force = code >= 63 && code <= 67 || code == 82 || code >= 95 ? 22 : code >= 61 || code == 81 ? 12 : 6;
                if (pluieReelle && zonesNuages.Count > 0 && rng.NextDouble() < dt * force)
                {
                    var nuage = zonesNuages[rng.Next(zonesNuages.Count)];   // un même nuage pour x et y
                    float a = (float)Math.Atan2(nuage.Y - CY, nuage.X - CX);
                    pluie.Add(new[] { a + Rnd(-.08f, .08f), 1.26f, Rnd(.25f, .4f) });
                }
                if (neigeReelle && rng.NextDouble() < dt * 10) neige.Add(new[] { Rnd(0, TAU), 1.4f, Rnd(.05f, .09f), Rnd(0, 6) });
                if (code >= 95 && rng.NextDouble() < dt * .12) Eclair(Rnd(0, TAU), 1.25f);
            }
        }

        private static string Heure(float h) { int m = (int)Math.Round(h * 60); return (m / 60 % 24) + " h " + (m % 60).ToString("00"); }

        private bool Apprivoisee(string nom) { return Etat.Affection.TryGetValue(nom, out int n) && n >= Croissance.CaressesPourApprivoiser; }
        private string Surnom(string nom) { return Etat.Surnoms.TryGetValue(nom, out var s) ? s : null; }

        private void Caresser(Creature cr)
        {
            cr.Caresse = 0; cr.Recharge = 2.5f; cr.Saut = 1;
            for (int i = 0; i < 3; i++) effets.Add(new[] { 1f, cr.Sx + Rnd(-8, 8), cr.Sy - 10, 0, 0, 1.2f + i * .2f });
            bool avant = Apprivoisee(cr.Nom);
            if (Demo) { Etat.Affection.TryGetValue(cr.Nom, out int n); Etat.Affection[cr.Nom] = n + 1; }
            else { try { Croissance.Caresser(cr.Nom); Croissance.Remplir(Etat); } catch { } }
            if (!avant && Apprivoisee(cr.Nom))
            {
                string s = Surnom(cr.Nom) ?? Joli(cr.Nom);
                OuvrirBulle(cr.Sx, cr.Sy, string.Format(T_("{0} est apprivoisé !"), s),
                    string.Format(T_("La créature de {0} te fait confiance : elle viendra vers ta souris, et elle te préviendra quand son programme se met à trop manger."), Joli(cr.Nom)), cr.Nom);
            }
        }

        // ------------------------------------------------------------------ dessin des paliers
        /// <summary>Dans le disque de la planète (tourne avec elle) : rivières (palier 2), fleurs (palier 3).</summary>
        private void DessinerPalierDisque(SKCanvas d, float m, float malade)
        {
            int palier = Etat.Palier;
            if (palier < 2 || vMort > .5f) return;
            var r = new Random(5);
            using (var p = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round })
            {
                p.Color = Rgb(Mix(themeVu == "volcan" ? (255, 128, 40) : (110, 190, 255), (120, 130, 140), malade), 1, .85f);   // lave sur le volcan
                p.StrokeWidth = Math.Max(1.2f, R * .011f);
                foreach (var t in terres.Take(5))
                {
                    float x = m + (float)Math.Cos(t.A) * t.D * R, y = m + (float)Math.Sin(t.A) * t.D * R, a = (float)(r.NextDouble() * TAU), l = t.S * R * .9f;
                    using (var path = new SKPath())
                    {
                        path.MoveTo(x, y);
                        path.CubicTo(x + (float)Math.Cos(a + .8) * l * .4f, y + (float)Math.Sin(a + .8) * l * .4f, x + (float)Math.Cos(a - .6) * l * .7f, y + (float)Math.Sin(a - .6) * l * .7f, x + (float)Math.Cos(a) * l, y + (float)Math.Sin(a) * l);
                        d.DrawPath(path, p);
                    }
                }
                if (palier < 3) return;
                p.Style = SKPaintStyle.Fill;
                var couleurs = new[] { C(255, 150, 200), C(255, 230, 110), C(255, 255, 255), C(200, 150, 255) };
                foreach (var t in terres)
                    for (int i = 0; i < 16; i++)
                    {
                        float x = m + (float)Math.Cos(t.A) * t.D * R + (float)(r.NextDouble() - .5) * t.S * R * 1.2f, y = m + (float)Math.Sin(t.A) * t.D * R + (float)(r.NextDouble() - .5) * t.S * R * 1.2f;
                        p.Color = couleurs[r.Next(couleurs.Length)].WithAlpha((byte)(malade > .5f ? 90 : 210)); d.DrawCircle(x, y, Math.Max(1, R * .006f), p);
                    }
            }
        }

        /// <summary>Calottes de neige aux pôles en hiver (fixes : elles ne tournent pas avec la planète).</summary>
        private void DessinerCalottes(SKCanvas c)
        {
            if (Saison != 0 || vMort > .5f || themeVu == "volcan" || themeVu == "desert") return;
            // petites calottes au bord adouci (pas de grand disque blanc)
            foreach (var (y, r) in new[] { (CY - R * 1.1f, R * .3f), (CY + R * 1.13f, R * .24f) })
                using (var sh = SKShader.CreateRadialGradient(new SKPoint(CX, y), r, new[] { C(240, 246, 255, .8f), C(240, 246, 255, .8f), C(240, 246, 255, 0) }, new[] { 0f, .72f, 1f }, SKShaderTileMode.Clamp))
                { plein.Shader = sh; c.DrawCircle(CX, y, r, plein); plein.Shader = null; }
        }

        // ------------------------------------------------------------------ fêtes (réglage « Fêtes » de l'onglet Fond d'écran)
        /// <summary>« noel » (18 au 26 décembre), « nouvelan » (31 décembre au soir et 1er janvier), « halloween » (25 au 31 octobre), sinon null.</summary>
        private string Fete
        {
            get
            {
                if (!Etat.Fetes) return null;
                var m = Maintenant;
                if (m.Month == 12 && m.Day == 31 && m.Hour >= 20 || m.Month == 1 && m.Day == 1) return "nouvelan";
                if (m.Month == 12 && m.Day >= 18 && m.Day <= 26) return "noel";
                if (m.Month == 10 && m.Day >= 25) return "halloween";
                return null;
            }
        }
        private readonly List<float[]> feux = new List<float[]>();   // x, y, vx, vy, vie, teinte

        private void AvancerFetes(float dt)
        {
            string f = Fete;
            if (f == "nouvelan" && !Etat.Modeste)
            {
                // feu d'artifice : plus intense autour de minuit
                var m = Maintenant; bool minuit = m.Month == 1 && m.Hour == 0 || m.Month == 12 && m.Hour == 23 && m.Minute >= 55;
                if (rng.NextDouble() < dt * (minuit ? 2.2 : .5))
                {
                    float x = Rnd(ZG + ZL * .1f, ZG + ZL * .9f), y = Rnd(ZH + ZT * .08f, ZH + ZT * .4f), teinte = Rnd(0, 360);
                    if ((x - CX) * (x - CX) + (y - CY) * (y - CY) > R * R * 1.6f)
                        for (int i = 0; i < 46; i++) { float a = i / 46f * TAU, v = Rnd(60, 150); feux.Add(new[] { x, y, (float)Math.Cos(a) * v, (float)Math.Sin(a) * v, Rnd(1.1f, 1.8f), teinte + Rnd(-20, 20) }); }
                }
            }
            if (f == "noel" && !Etat.MeteoOk && !Etat.Modeste && rng.NextDouble() < dt * 6) neige.Add(new[] { Rnd(0, TAU), 1.4f, Rnd(.05f, .09f), Rnd(0, 6) });
            for (int i = feux.Count - 1; i >= 0; i--)
            {
                var p = feux[i]; p[0] += p[2] * dt; p[1] += p[3] * dt; p[3] += 60 * dt; p[2] *= 1 - dt * .8f; p[4] -= dt;
                if (p[4] <= 0) feux.RemoveAt(i);
            }
            if (feux.Count > 900) feux.RemoveRange(0, feux.Count - 900);
        }

        private void DessinerFetes(SKCanvas c)
        {
            string f = Fete;
            if (f == null || vMort > .5f) return;
            float z = R / 260;
            if (f == "noel")
            {
                // guirlande lumineuse sur le haut de la planète
                trait.Shader = null; trait.Color = C(40, 60, 40, .8f); trait.StrokeWidth = 1.2f;
                using (var fil = new SKPath())
                {
                    for (int i = 0; i <= 40; i++) { float a = -2.6f + i / 40f * 2.1f, r = R * (1.035f + .015f * (float)Math.Sin(i * .8f)); float x = CX + (float)Math.Cos(a) * r, y = CY + (float)Math.Sin(a) * r; if (i == 0) fil.MoveTo(x, y); else fil.LineTo(x, y); }
                    c.DrawPath(fil, trait);
                }
                var couleurs = new[] { C(255, 80, 80), C(255, 210, 90), C(110, 220, 120), C(110, 170, 255) };
                for (int i = 0; i < 18; i++)
                {
                    float a = -2.6f + (i + .5f) / 18f * 2.1f, r = R * 1.045f, x = CX + (float)Math.Cos(a) * r, y = CY + (float)Math.Sin(a) * r;
                    float k = .55f + .45f * (float)Math.Sin(T * 3 + i * 1.7f);
                    var col = couleurs[i % 4];
                    plein.Color = col.WithAlpha((byte)(60 * k)); c.DrawCircle(x, y, 7 * z + 3, plein);
                    plein.Color = col.WithAlpha((byte)(150 + 105 * k)); c.DrawCircle(x, y, 2.4f * z + 1.2f, plein);
                }
            }
            else if (f == "halloween")
            {
                // citrouilles sur le bord, visages allumés la nuit
                for (int i = 0; i < 5; i++)
                {
                    float a = .5f + i * .32f + rot, L = Lumiere(a), r = (8 + i % 2 * 3) * z;
                    SurBord(c, a, R - 1);
                    plein.Color = Rgb((235, 120, 30), L); c.DrawOval(0, -r, r * 1.25f, r, plein);
                    plein.Color = Rgb((60, 110, 40), L); c.DrawRect(-1.2f * z, -r * 2.1f, 2.4f * z, r * .4f, plein);
                    if (jour < .2f) { plein.Color = C(255, 220, 90, .95f); c.DrawCircle(-r * .4f, -r * 1.1f, r * .15f, plein); c.DrawCircle(r * .4f, -r * 1.1f, r * .15f, plein); c.DrawRect(-r * .45f, -r * .7f, r * .9f, r * .14f, plein); }
                    c.Restore();
                }
            }
            if (feux.Count > 0)
                foreach (var p in feux)
                {
                    float k = Clamp(p[4] / 1.2f, 0, 1);
                    plein.Color = SKColor.FromHsl((p[5] % 360 + 360) % 360, 90, 65).WithAlpha((byte)(255 * k));
                    c.DrawCircle(p[0], p[1], 1.8f, plein);
                }
        }

        /// <summary>Palier 4 : un village sur le bord de la planète ; ses fenêtres s'allument la nuit.</summary>
        private void DessinerVillage(SKCanvas c)
        {
            if (Etat.Palier < 4 || vMort > .5f) return;
            float z = R / 260;
            int maisons = Etat.Palier >= 9 ? 12 : 6;
            for (int i = 0; i < maisons; i++)
            {
                float a = 2.1f + (i < 6 ? i : i - 13) * .055f + rot, L = Lumiere(a), h = (10 + (i * 7 % 5)) * z, w = 9 * z;
                SurBord(c, a, R - 1);
                plein.Color = Rgb(Mix((214, 190, 160), (150, 120, 100), i % 2 * .5f), L); c.DrawRect(-w / 2, -h, w, h, plein);
                using (var toit = new SKPath()) { toit.MoveTo(-w * .65f, -h); toit.LineTo(0, -h - 6 * z); toit.LineTo(w * .65f, -h); toit.Close(); plein.Color = Rgb((176, 70, 60), L); c.DrawPath(toit, plein); }
                bool nuit = L < .55f || jour < -.1f;
                plein.Color = nuit ? C(255, 214, 120, .95f) : Rgb((70, 90, 120), L);
                c.DrawRect(-w * .25f, -h * .62f, w * .22f, h * .22f, plein);
                if (nuit) { plein.Color = C(255, 200, 100, Etat.Palier >= 9 ? .26f : .18f); c.DrawCircle(0, -h * .5f, w, plein); }
                c.Restore();
            }
            if (Etat.Palier >= 12)
            {
                // le phare : tour blanche et rouge ; la nuit, son faisceau balaie le ciel
                float a = 1.55f + rot, L = Lumiere(a), h = 22 * z;
                bool nuit = L < .55f || jour < -.1f;
                SurBord(c, a, R - 1);
                if (nuit && !Etat.Modeste)
                {
                    float b = (float)Math.Sin(T * .9f) * 1.1f;
                    using (var faisceau = new SKPath())
                    {
                        faisceau.MoveTo(0, -h); faisceau.LineTo((float)Math.Sin(b - .09f) * R * .9f, -h - (float)Math.Cos(b - .09f) * R * .9f); faisceau.LineTo((float)Math.Sin(b + .09f) * R * .9f, -h - (float)Math.Cos(b + .09f) * R * .9f); faisceau.Close();
                        using (var sh = SKShader.CreateRadialGradient(new SKPoint(0, -h), R * .9f, new[] { C(255, 236, 170, .35f), C(255, 236, 170, 0) }, null, SKShaderTileMode.Clamp))
                        { plein.Shader = sh; c.DrawPath(faisceau, plein); plein.Shader = null; }
                    }
                }
                plein.Color = Rgb((236, 236, 240), L); c.DrawRect(-3 * z, -h, 6 * z, h, plein);
                plein.Color = Rgb((200, 60, 60), L); c.DrawRect(-3 * z, -h * .66f, 6 * z, h * .16f, plein); c.DrawRect(-3 * z, -h * .3f, 6 * z, h * .16f, plein);
                plein.Color = nuit ? C(255, 236, 160) : Rgb((90, 100, 120), L); c.DrawRect(-2.2f * z, -h - 4 * z, 4.4f * z, 4 * z, plein);
                c.Restore();
            }
        }

        // ------------------------------------------------------------------ paliers 8 et plus (elle s'améliore toute seule)
        /// <summary>Comète (8), satellite (11), nébuleuse (15), montgolfières (16), étoile compagne (17), ceinture
        /// d'astéroïdes (18), arc-en-ciel (19), éclat mythique (20), puis une couronne d'étoiles d'or (21 et plus).
        /// « devant » : ce qui passe devant la planète.</summary>
        private void DessinerPaliersPlus(SKCanvas c, bool devant)
        {
            int pal = Etat.Palier;
            if (pal < 8 || vMort > .5f) return;
            float z = R / 260;
            if (!devant)
            {
                if (pal >= 15 && !Etat.Modeste)
                {
                    // nébuleuse : deux nuages de couleur, derrière la planète
                    float k = .5f + .5f * (float)Math.Sin(T * .15f);
                    foreach (var (dx, dy, rr, col) in new[] { (-1.6f, -.7f, 1.5f, C(170, 90, 255, .16f + .05f * k)), (1.5f, .5f, 1.3f, C(60, 200, 255, .13f + .05f * (1 - k))) })
                        using (var sh = SKShader.CreateRadialGradient(new SKPoint(CX + dx * R, CY + dy * R), rr * R, new[] { col, col.WithAlpha(0) }, null, SKShaderTileMode.Clamp))
                        { plein.Shader = sh; c.DrawCircle(CX + dx * R, CY + dy * R, rr * R, plein); plein.Shader = null; }
                }
                if (pal >= 17)
                {
                    // étoile compagne, au loin
                    float x = ZG + ZL * .86f, y = ZH + ZT * .16f, k = .85f + .15f * (float)Math.Sin(T * 2.3f);
                    using (var sh = SKShader.CreateRadialGradient(new SKPoint(x, y), 26 * z, new[] { C(170, 210, 255, .9f * k), C(120, 170, 255, 0) }, null, SKShaderTileMode.Clamp))
                    { plein.Shader = sh; c.DrawCircle(x, y, 26 * z, plein); plein.Shader = null; }
                    plein.Color = C(240, 248, 255); c.DrawCircle(x, y, 3.2f * z, plein);
                }
                if (pal >= 19 && jour > .2f)
                {
                    // arc-en-ciel au-dessus de la planète, le jour
                    trait.Shader = null; trait.StrokeCap = SKStrokeCap.Butt; trait.StrokeWidth = R * .035f;
                    var couleurs = new[] { C(255, 80, 80), C(255, 160, 60), C(255, 230, 90), C(110, 220, 120), C(90, 170, 255), C(150, 110, 255) };
                    for (int i = 0; i < couleurs.Length; i++)
                    {
                        float rr = R * (1.62f - i * .035f);
                        trait.Color = couleurs[i].WithAlpha((byte)(70 * Math.Min(1, jour)));
                        c.DrawArc(new SKRect(CX - rr, CY - rr, CX + rr, CY + rr), 200, 140, false, trait);
                    }
                }
                if (pal >= 8)
                {
                    // comète : passe toutes les ~40 s, en diagonale, derrière la planète
                    float u = (T % 40) / 9f;
                    if (u < 1)
                    {
                        float x = ZG + ZL * (1.05f - u * 1.1f), y = ZH + ZT * (.05f + u * .35f);
                        using (var sh = SKShader.CreateLinearGradient(new SKPoint(x, y), new SKPoint(x + 110 * z, y - 36 * z), new[] { C(220, 240, 255, .8f), C(220, 240, 255, 0) }, null, SKShaderTileMode.Clamp))
                        { trait.Shader = sh; trait.StrokeWidth = 3 * z; trait.StrokeCap = SKStrokeCap.Round; c.DrawLine(x, y, x + 110 * z, y - 36 * z, trait); trait.Shader = null; }
                        plein.Color = C(240, 250, 255); c.DrawCircle(x, y, 2.6f * z, plein);
                    }
                }
            }
            // satellite (11) : petite orbite inclinée, devant ou derrière selon sa position
            if (pal >= 11)
            {
                float o = T * .22f, x = CX + (float)Math.Cos(o) * R * 1.3f, y = CY + (float)Math.Sin(o) * R * .38f - (float)Math.Cos(o) * R * .25f;
                if ((Math.Sin(o) > 0) == devant)
                {
                    plein.Color = C(200, 205, 215); c.DrawRect(x - 3 * z, y - 2 * z, 6 * z, 4 * z, plein);
                    plein.Color = C(70, 110, 200); c.DrawRect(x - 11 * z, y - 1.5f * z, 7 * z, 3 * z, plein); c.DrawRect(x + 4 * z, y - 1.5f * z, 7 * z, 3 * z, plein);
                    if ((T * 1.5f) % 1 < .25f) { plein.Color = C(255, 90, 90); c.DrawCircle(x, y - 3 * z, 1.4f * z, plein); }
                }
            }
            // ceinture d'astéroïdes (18)
            if (pal >= 18)
            {
                plein.Color = C(150, 140, 130, .9f);
                for (int i = 0; i < 70; i++)
                {
                    float a = i / 70f * TAU + T * .02f + (i % 3) * .01f, rx = R * (2.05f + (i % 5) * .025f), ry = rx * .16f;
                    float x = CX + (float)Math.Cos(a) * rx, y = CY + (float)Math.Sin(a) * ry + R * .1f;
                    if ((Math.Sin(a) > 0) != devant) continue;
                    c.DrawCircle(x, y, (1 + i % 3 * .7f) * z, plein);
                }
            }
            if (!devant) return;
            // montgolfières (16)
            if (pal >= 16)
                for (int i = 0; i < 3; i++)
                {
                    float a = -2.4f + i * 1.9f + (float)Math.Sin(T * .05f + i) * .2f, d = R * (1.32f + .06f * i), x = CX + (float)Math.Cos(a) * d, y = CY + (float)Math.Sin(a) * d + (float)Math.Sin(T * .7f + i * 2) * 4 * z;
                    var col = new[] { C(240, 90, 90), C(255, 200, 80), C(110, 180, 255) }[i];
                    plein.Color = col; c.DrawOval(x, y, 7 * z, 8.5f * z, plein);
                    plein.Color = C(255, 255, 255, .35f); c.DrawOval(x - 2 * z, y - 2 * z, 2 * z, 4 * z, plein);
                    trait.Shader = null; trait.Color = C(120, 90, 60); trait.StrokeWidth = .8f * z; c.DrawLine(x - 4 * z, y + 6 * z, x - 2 * z, y + 12 * z, trait); c.DrawLine(x + 4 * z, y + 6 * z, x + 2 * z, y + 12 * z, trait);
                    plein.Color = C(130, 90, 55); c.DrawRect(x - 2.5f * z, y + 11 * z, 5 * z, 3.5f * z, plein);
                }
            // planète mythique (20) : des éclats d'or qui scintillent sur l'atmosphère
            if (pal >= 20)
                for (int i = 0; i < 14; i++)
                {
                    float a = i / 14f * TAU + T * .05f, k = (float)Math.Max(0, Math.Sin(T * 2.1f + i * 1.9f)), d = R * 1.06f;
                    plein.Color = C(255, 220, 120, .9f * k); c.DrawCircle(CX + (float)Math.Cos(a) * d, CY + (float)Math.Sin(a) * d, (1 + 1.6f * k) * z, plein);
                }
            // planète de légende (21 et plus) : une couronne d'étoiles d'or au-dessus d'elle, une de plus à chaque palier
            if (pal > Croissance.PaliersNommes)
            {
                int n = Math.Min(24, pal - Croissance.PaliersNommes);
                for (int i = 0; i < n; i++)
                {
                    float a = -(float)Math.PI / 2 + (i - (n - 1) / 2f) * .13f, d = R * 1.5f, x = CX + (float)Math.Cos(a) * d, y = CY + (float)Math.Sin(a) * d;
                    float k = .8f + .2f * (float)Math.Sin(T * 2 + i);
                    Etoile(c, x, y, 5 * z * k, C(255, 214, 110, .95f));
                }
            }
        }

        private void Etoile(SKCanvas c, float x, float y, float r, SKColor col)
        {
            using (var p = new SKPath())
            {
                for (int i = 0; i < 10; i++) { float a = -(float)Math.PI / 2 + i * (float)Math.PI / 5, rr = i % 2 == 0 ? r : r * .45f; float px = x + (float)Math.Cos(a) * rr, py = y + (float)Math.Sin(a) * rr; if (i == 0) p.MoveTo(px, py); else p.LineTo(px, py); }
                p.Close(); plein.Color = col; c.DrawPath(p, plein);
            }
        }

        /// <summary>Paliers 5 à 7 : lune(s), anneaux, halo. « devant » : la moitié qui passe devant la planète.</summary>
        private void DessinerOrbites(SKCanvas c, bool devant)
        {
            int palier = Etat.Palier;
            if (palier < 5 || vMort > .5f) return;
            if (palier >= 7 && !devant)
            {
                float k = .16f + .05f * (float)Math.Sin(T * .8f);
                using (var sh = SKShader.CreateRadialGradient(new SKPoint(CX, CY), R * 1.7f, new[] { C(255, 210, 110, 0), C(255, 210, 110, k), C(255, 210, 110, 0) }, new[] { .55f, .68f, 1f }, SKShaderTileMode.Clamp))
                { plein.Shader = sh; c.DrawCircle(CX, CY, R * 1.7f, plein); plein.Shader = null; }
            }
            if (palier >= 6)
            {
                c.Save(); c.Translate(CX, CY); c.RotateRadians(-.22f);
                trait.Shader = null; trait.StrokeCap = SKStrokeCap.Butt;
                var bandes = new[] { (1.42f, .045f, .35f), (1.55f, .07f, .5f), (1.7f, .04f, .3f), (1.82f, .025f, .2f) };
                foreach (var (rx, ep, al) in bandes)
                {
                    float a = rx * R, b = a * .23f;
                    trait.StrokeWidth = R * ep; trait.Color = C(232, 214, 180, al);
                    using (var arc = new SKPath()) { arc.AddArc(new SKRect(-a, -b, a, b), devant ? 0 : 180, 180); c.DrawPath(arc, trait); }
                }
                c.Restore();
            }
            // lune (palier 5) et deuxième lune (palier 7)
            float om = T * .06f + 1.3f, x = CX + (float)Math.Cos(om) * R * 1.85f, y = CY + (float)Math.Sin(om) * R * .42f - R * .08f;
            if ((Math.Sin(om) > 0) == devant) { Lune(c, x, y, R * .12f, (214, 218, 230)); lune1X = x; lune1Y = y; }
            if (palier >= 7)
            {
                float o2 = -T * .1f, x2 = CX + (float)Math.Cos(o2) * R * 1.5f, y2 = CY + (float)Math.Sin(o2) * R * .3f + R * .05f;
                if ((Math.Sin(o2) > 0) == devant) { Lune(c, x2, y2, R * .07f, (255, 200, 150)); lune2X = x2; lune2Y = y2; }
            }
            if (palier >= 14)
            {
                float o3 = T * .045f + 3.1f, x3 = CX + (float)Math.Cos(o3) * R * 2.25f, y3 = CY + (float)Math.Sin(o3) * R * .55f - R * .15f;
                if ((Math.Sin(o3) > 0) == devant) Lune(c, x3, y3, R * .055f, (170, 220, 255));
            }
        }

        private void Lune(SKCanvas c, float x, float y, float r, (float, float, float) teinte)
        {
            plein.Color = Rgb(teinte); c.DrawCircle(x, y, r, plein);
            plein.Color = Rgb(Mix(teinte, (90, 95, 110), .5f), 1, .6f); c.DrawCircle(x - r * .3f, y - r * .2f, r * .22f, plein); c.DrawCircle(x + r * .35f, y + r * .3f, r * .15f, plein);
            // côté nuit, à l'opposé du soleil
            float sx = (float)Math.Cos(soleilA), sy = (float)Math.Sin(soleilA);
            using (var sh = SKShader.CreateLinearGradient(new SKPoint(x + sx * r, y + sy * r), new SKPoint(x - sx * r, y - sy * r), new[] { C(0, 0, 0, 0), C(0, 0, 0, 0), C(3, 5, 18, .7f) }, new[] { 0f, .5f, 1f }, SKShaderTileMode.Clamp))
            { plein.Shader = sh; c.DrawCircle(x, y, r, plein); plein.Shader = null; }
        }

        private void DessinerNeige(SKCanvas c)
        {
            float dt = dtImage;
            plein.Color = C(245, 248, 255, .9f);
            for (int i = neige.Count - 1; i >= 0; i--)
            {
                var f = neige[i]; f[1] -= f[2] * dt; f[3] += dt;
                if (f[1] <= 1.01f) { neige.RemoveAt(i); continue; }
                float a = f[0] + (float)Math.Sin(f[3] * 2) * .01f, x = CX + (float)Math.Cos(a) * R * f[1], y = CY + (float)Math.Sin(a) * R * f[1];
                c.DrawCircle(x, y, 1.6f, plein);
            }
            if (neige.Count > 600) neige.RemoveRange(0, neige.Count - 600);
        }

        // ------------------------------------------------------------------ infobulles
        private void MajInfo(float x, float y)
        {
            string t = InfoA(x, y);
            if (t != infoTexte) { infoTexte = t; infoDepuis = 0; }
            infoX = x; infoY = y;
        }

        private string InfoA(float x, float y)
        {
            if (bulle != null && bulle.Cadre.Contains(x, y)) return null;
            if (PanneauVisible && rPanneau.Contains(x, y)) return null;
            if (!PanneauVisible && rPastille.Contains(x, y)) return T_("Clic : ton palier et tes missions · clic droit : menu");
            var v = Viser(x, y);
            var e = Etat;
            switch (v.Type)
            {
                case "creature":
                    var cr = v.Creature; string mem = cr.Mem >= 1024 ? (cr.Mem / 1024).ToString("0.0") + " Go" : Math.Round(cr.Mem) + " Mo";
                    string s = Surnom(cr.Nom);
                    return (s != null ? s + " (" + Joli(cr.Nom) + ")" : Joli(cr.Nom)) + " · " + mem + " · " + (Rare(cr.Nom) ? T_("créature rare du jour") + " · " : "") + (Apprivoisee(cr.Nom) ? T_("apprivoisé") : T_("laisse la souris pour caresser"));
                case "gardien": return T_("Le Témoin · clique pour lui parler");
                case "fleur": return T_("Une promesse vérifiée · clique pour la relire");
                case "dechet": return string.Format(T_("Déchets = fichiers inutiles ({0} Go) · clique pour nettoyer"), e.TempGo.ToString("0.0"));
            }
            foreach (var n in zonesNuages) if ((n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y) < 900) return string.Format(T_("Nuages = mémoire utilisée ({0} %)"), Math.Round(e.Ram));
            if (!float.IsNaN(lune1X) && (lune1X - x) * (lune1X - x) + (lune1Y - y) * (lune1Y - y) < R * R * .02f) return T_("Ta lune · gagnée au palier 5");
            float sxl = CX + (float)Math.Cos(soleilA) * R * 2.3f, syl = CY + (float)Math.Sin(soleilA) * R * 2.3f;
            if (jour > -.25f && (sxl - x) * (sxl - x) + (syl - y) * (syl - y) < R * R * .06f) return string.Format(T_("Le soleil suit l'heure réelle : lever {0}, coucher {1}"), Heure(leverH), Heure(coucherH));
            if (v.Type == "planete") return string.Format(T_("Ta planète · palier {0} : {1} · note {2}/100 · forêt = place sur le disque"), e.Palier, T_(e.NomPalier), e.Sante);
            if (v.Type == "atmo") return T_("Atmosphère : bleue quand ton PC va bien, orange quand il souffre · vent = processeur");
            return null;
        }

        private void DessinerInfobulle(SKCanvas c)
        {
            if (infoTexte == null || infoDepuis < .45f || bulle != null || float.IsNaN(sourisX)) return;
            float a = Clamp((infoDepuis - .45f) * 5, 0, 1);
            texte.Typeface = police; texte.TextSize = 12.5f;
            float lw = texte.MeasureText(infoTexte), x = Clamp(infoX + 16, 6, W - lw - 30), y = Clamp(infoY + 22, 6, H - 34);
            var r = new SKRect(x, y, x + lw + 22, y + 28);
            Rond(c, r, 9, C(9, 15, 36, .9f * a), C(160, 190, 255, .25f * a));
            Ecrire(c, infoTexte, x + 11, y + 18.5f, 12.5f, C(234, 242, 255, a));
        }

        // ------------------------------------------------------------------ visite de découverte et menu
        private void VisiteEtape(int n)
        {
            visiteEtape = n;
            if (n == 1)
            {
                OuvrirBulle(CX - 140, CY - R * 1.05f, T_("Voici ta planète (1/3)"), T_("C'est ton PC en miniature : quand il va bien, elle est belle. Sa note est la même que dans Velox."));
                bulle.Boutons.Add((T_("Suivant"), 2, _ => VisiteEtape(2)));
            }
            else if (n == 2)
            {
                var cr = creatures.Values.FirstOrDefault(k => !k.Parti && k.Sx != 0);
                OuvrirBulle(cr?.Sx ?? CX, cr?.Sy ?? CY, T_("Chaque créature est un programme (2/3)"), T_("Laisse ta souris dessus pour la caresser : à force, elle s'apprivoise. Clique dessus pour voir ce qu'il consomme, ou le fermer."));
                bulle.Boutons.Add((T_("Suivant"), 2, _ => VisiteEtape(3)));
            }
            else
            {
                var p = PanneauVisible ? rPanneau : rPastille;
                OuvrirBulle(p.Left - 300, p.Top - 10, T_("Elle grandit avec toi (3/3)"), T_("Tes bonnes habitudes lui donnent de l'énergie : rivières, village, lune… Clique ici pour ton palier et tes missions du jour ; clic droit pour la masquer ou la régler."));
                bulle.Boutons.Add((T_("C'est parti"), 2, _ => { bulle = null; }));
            }
        }

        /// <summary>Crée une belle image de la planète (palier, note) dans Images\Velox et l'ouvre dans l'Explorateur.</summary>
        private void Partager()
        {
            if (Demo) { bulle.Texte = T_("Démo : l'image serait enregistrée dans Images\\Velox."); bulle.Boutons.Clear(); return; }
            var etat = Etat; bulle.Texte = T_("Ta planète pose pour la photo…"); bulle.Boutons.Clear();
            System.Threading.Tasks.Task.Run(() =>
            {
                string msg;
                try { var f = PartagePlanete.Creer(etat); PartagePlanete.Montrer(f); msg = string.Format(T_("Image enregistrée : {0}. Glisse-la dans Discord, Insta ou TikTok !"), System.IO.Path.GetFileName(f)); }
                catch (Exception ex) { msg = T_("Impossible de créer l'image : ") + ex.Message; }
                System.Threading.Interlocked.Exchange(ref resultatFermeture, Tuple.Create(bulle?.Cible, msg));
            });
        }

        /// <summary>(captures) position à l'écran de la créature d'un programme.</summary>
        public (float X, float Y)? PositionCreature(string nom) { return creatures.TryGetValue(nom, out var c) && c.Sx != 0 ? (c.Sx, c.Sy) : ((float, float)?)null; }

        /// <summary>Vrai si ce point est sur la pastille (ou le panneau) : le clic droit y ouvre le menu de la planète.</summary>
        public bool SurPastille(float x, float y) { return PanneauVisible ? rPanneau.Contains(x, y) : rPastille.Contains(x, y); }

        public void MenuPastille()
        {
            var p = PanneauVisible ? rPanneau : rPastille;
            OuvrirBulle(p.Left - 300, p.Top, T_("Ta planète"), string.Format(T_("Palier {0} : {1}."), Etat.Palier, T_(Etat.NomPalier)));
            bulle.Boutons.Add((T_("Partager ma planète"), 2, _ => { Partager(); }));
            bulle.Boutons.Add((T_("Ouvrir Velox"), 0, _ => { Demander(() => Actions?.OuvrirVelox(null, null)); bulle = null; }));
            bulle.Boutons.Add((T_("Masquer pendant 1 heure"), 0, _ => { MasqueJusque = DateTime.Now.AddHours(1); bulle = null; }));
            bulle.Boutons.Add((T_("Réglages de la planète"), 0, _ => { Demander(() => Actions?.OuvrirVelox(null, "planete")); bulle = null; }));
            bulle.Boutons.Add((T_("Revoir la visite"), 0, _ => VisiteEtape(1)));
        }
    }
}
