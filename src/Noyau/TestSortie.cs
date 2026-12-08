// Velox - Aide : « Tester ma sortie ». En quelques secondes : où part le son (le jeu, la sortie par défaut de Windows,
// Velox s'il est sur le chemin, le casque ou les enceintes au bout), si le casque est détecté, ce qui se passe quand on le
// débranche, et l'ordre dans lequel Velox choisit une sortie quand il doit en remettre une (RetourCasque.Ordre).
// Plus un test en direct : la personne débranche son casque pendant le décompte, Velox note ce qu'il voit.
// Ici : le relevé (Windows) et les décisions (sans Windows, vérifiées par tests/Velox.Tests/TestSortie.cs).
// Rien n'est modifié sur le PC : lecture seule, en dehors du son de test joué à la demande.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NettoyagePC
{
    /// <summary>Une sortie active de Windows, telle que le test la voit.</summary>
    internal sealed class SortieTest
    {
        public string Id = "", Nom = "";
        /// <summary>Son d'un écran (HDMI / DisplayPort), câble VB-Cable, sortie virtuelle d'un autre logiciel (Voicemeeter).</summary>
        public bool Ecran, Cable, Virtuelle;
        /// <summary>Une vraie sortie : un casque, des enceintes (ni câble, ni sortie virtuelle).</summary>
        public bool Reelle { get { return !Cable && !Virtuelle; } }
    }

    /// <summary>Ce que le test relève (lecture seule).</summary>
    internal sealed class ReleveSortie
    {
        public bool Windows = true, Premium = true;
        /// <summary>Sorties actives, dans l'ordre de Windows.</summary>
        public List<SortieTest> Sorties = new List<SortieTest>();
        /// <summary>Identifiant de la sortie par défaut ("" : aucune).</summary>
        public string Defaut = "";
        // Pas boostés
        public bool PasActif, MoteurLance, AttenteCasque;
        public string Destination = "", DefautAvant = "";
        /// <summary>Nom du casque de Pas boostés quand il n'est pas branché (Windows garde le nom d'un appareil absent).</summary>
        public string NomCasqueAbsent = "";
        // Voicemeeter (relevé seulement s'il est la sortie par défaut)
        public bool VmInstalle, VmLance;
        public string VmNom = "";
        /// <summary>Appareils de ses sorties physiques : « A1 : System (GoXLR) ».</summary>
        public List<string> VmAppareils = new List<string>();
    }

    /// <summary>Une ligne de l'ordre de priorité.</summary>
    internal sealed class LigneOrdre
    {
        public int Rang;
        public string Nom = "", Raison = "";
        /// <summary>Le casque de Pas boostés, absent en ce moment (montré pour mémoire, sans rang).</summary>
        public bool Absente;
    }

    /// <summary>Le résultat du test.</summary>
    internal sealed class BilanSortie
    {
        /// <summary>Le chemin du son, étape par étape : « Jeu », « Velox Studio », « Velox · Pas boostés », « Casque (…) ».</summary>
        public List<string> Chemin = new List<string>();
        /// <summary>Casque ou enceintes où le son finit ("" : nulle part).</summary>
        public string Fin = "";
        /// <summary>Pas boostés est allumé et son casque n'est pas branché.</summary>
        public bool CasqueAbsent;
        public string NomCasque = "";
        public List<LigneOrdre> Ordre = new List<LigneOrdre>();
        /// <summary>Sorties jamais choisies, avec la raison.</summary>
        public List<string> Jamais = new List<string>();
        /// <summary>Ce qui se passe si le casque est débranché, phrase par phrase.</summary>
        public List<string> Debranchement = new List<string>();
        public List<ConstatAide> Constats = new List<ConstatAide>();
    }

    /// <summary>Photo des sorties à un instant (test de débranchement en direct).</summary>
    internal sealed class InstantSortie
    {
        public Dictionary<string, string> Sorties = new Dictionary<string, string>();
        public string Defaut = "";
        public bool AttenteCasque;
    }

    internal static class TestSortie
    {
        /// <summary>Durée maximale du test de débranchement, et temps gardé après le retour du casque (le moteur rouvre le
        /// son une fois par seconde : il lui faut un peu de temps pour repartir).</summary>
        public const int DureeTest = 30, ApresRetour = 5;

        // ---------------------------------------------------------------- analyse (sans Windows)

        public static BilanSortie Analyser(ReleveSortie r) { return Analyser(r, true); }

        /// <summary>« traduire » faux : textes en français, pour le rapport.</summary>
        public static BilanSortie Analyser(ReleveSortie r, bool traduire)
        {
            Func<string, string> T = s => traduire ? Langue.T(s) : s;
            Func<string, object[], string> F = (s, v) => traduire ? Langue.F(s, v) : string.Format(CultureInfo.InvariantCulture, s, v);
            Func<int, string, string, string, ConstatAide> C = (niveau, titre, detail, action) => new ConstatAide
            {
                Niveau = niveau, Titre = titre, Detail = detail, Action = action ?? "",
                Bouton = action == Depannage.ActionSonWindows ? T("Ouvrir les réglages Son de Windows") : action == Depannage.ActionPasAllumer ? T("Allumer Pas boostés") : action == Depannage.ActionStudio ? T("Ouvrir le Studio son") : "",
            };
            var b = new BilanSortie();
            r = r ?? new ReleveSortie();
            var sorties = r.Sorties ?? new List<SortieTest>();
            Func<string, SortieTest> S = id => string.IsNullOrEmpty(id) ? null : sorties.FirstOrDefault(x => x.Id == id);
            Func<string, string> Nom = id => { var s = S(id); return s != null ? s.Nom : ""; };
            var ids = sorties.Select(x => x.Id).ToList();
            var cables = sorties.Where(x => x.Cable).Select(x => x.Id).ToList();
            Func<string, bool> ecran = id => { var s = S(id); return s != null && s.Ecran; };
            Func<string, bool> virtuelle = id => { var s = S(id); return s != null && s.Virtuelle; };
            var def = S(r.Defaut);
            var reelles = sorties.Where(x => x.Reelle).ToList();

            if (!r.Windows)
            {
                b.Constats.Add(C(ConstatAide.Conseil, T("Vérifications réservées à Windows"), T("Velox ne peut relever le son et ses fonctions que sous Windows."), ""));
                return b;
            }

            // ---- le chemin du son, et où il finit
            b.Chemin.Add(T("Jeu"));
            var casque = S(r.Destination);
            if (sorties.Count == 0) b.Chemin.Add(T("aucune sortie"));
            else if (def == null) b.Chemin.Add(T("aucune sortie par défaut"));
            else if (def.Cable && r.PasActif)
            {
                b.Chemin.Add(def.Nom);
                b.Chemin.Add(T("Velox · Pas boostés"));
                if (casque != null) { b.Chemin.Add(casque.Nom); b.Fin = casque.Nom; }
                else b.Chemin.Add(T("casque absent"));
            }
            else if (def.Cable) { b.Chemin.Add(def.Nom); b.Chemin.Add(T("nulle part (Pas boostés coupé)")); }
            else if (def.Virtuelle)
            {
                b.Chemin.Add(def.Nom);
                var app = r.VmAppareils ?? new List<string>();
                if (r.VmLance && app.Count > 0) { b.Chemin.Add(string.Join(" + ", app)); b.Fin = string.Join(" + ", app); }
                else if (r.VmInstalle && !r.VmLance) b.Chemin.Add(T("nulle part (Voicemeeter fermé)"));
                else if (r.VmLance) b.Chemin.Add(T("aucun appareil choisi dans Voicemeeter"));
            }
            else { b.Chemin.Add(def.Nom); b.Fin = def.Nom; }

            if (r.PasActif)
            {
                b.CasqueAbsent = !string.IsNullOrEmpty(r.Destination) && casque == null;
                b.NomCasque = casque != null ? casque.Nom : (r.NomCasqueAbsent ?? "");
            }
            else b.NomCasque = b.Fin;

            // ---- l'ordre de priorité : la sortie que Velox remet en coupant Pas boostés (ou casque absent)
            // Pas boostés coupé : celle qu'il prendrait comme casque en s'allumant (le son d'un écran ne remplace pas le
            // casque d'avant), puis le même ordre.
            string tete = r.PasActif ? r.Destination : RetourCasque.ChoisirCasque(r.Defaut, r.Destination, ids, cables, ecran);
            if (!r.PasActif && virtuelle(tete)) tete = "";
            var ordre = RetourCasque.Ordre(tete, r.PasActif ? r.DefautAvant : "", ids, cables, ecran, virtuelle);
            if (b.CasqueAbsent)
                b.Ordre.Add(new LigneOrdre { Nom = b.NomCasque != "" ? b.NomCasque : T("ton casque"), Raison = T("ton casque : absent en ce moment, Velox l'attend"), Absente = true });
            int n = 0;
            foreach (var o in ordre)
            {
                string raison;
                switch (o.Raison)
                {
                    case RetourCasque.Rang.Casque: raison = r.PasActif ? T("ton casque : Pas boostés joue dessus") : T("ta sortie actuelle : Pas boostés la prendrait comme casque"); break;
                    case RetourCasque.Rang.Avant: raison = T("ta sortie d'avant Pas boostés"); break;
                    case RetourCasque.Rang.Autre: raison = T("une autre vraie sortie (ordre de Windows)"); break;
                    case RetourCasque.Rang.Virtuelle: raison = T("sortie virtuelle (Voicemeeter) : muette s'il est fermé"); break;
                    default: raison = T("son d'un écran : souvent sans haut-parleurs, en dernier"); break;
                }
                b.Ordre.Add(new LigneOrdre { Rang = ++n, Nom = Nom(o.Id), Raison = raison });
            }
            foreach (var c in sorties.Where(x => x.Cable))
                b.Jamais.Add(F("« {0} » : le câble de Velox, jamais remis (sans Pas boostés, il ne mène nulle part)", new object[] { c.Nom }));
            if (!r.PasActif && !string.IsNullOrEmpty(r.Defaut) && virtuelle(r.Defaut))
                b.Jamais.Add(F("« {0} » : jamais pris comme casque de Pas boostés (il doit jouer directement sur ton casque)", new object[] { Nom(r.Defaut) }));

            // ---- si le casque est débranché
            if (r.PasActif)
            {
                b.Debranchement.Add(T("Le son s'arrête : le jeu joue toujours dans le câble, et Velox attend ton casque (« CASQUE ABSENT » dans le Studio son)."));
                b.Debranchement.Add(T("Rebranché, même sur un autre port USB : Pas boostés repart tout seul, avec tes réglages."));
                b.Debranchement.Add(F("Si tu choisis une autre sortie dans Windows et la gardes {0} secondes, Velox comprend que tu es passé à autre chose : Pas boostés se coupe.", new object[] { RetourCasque.ToursAvantAbandon }));
                var suivante = ordre.FirstOrDefault(o => o.Id != r.Destination);
                b.Debranchement.Add(suivante != null
                    ? F("Si tu coupes Pas boostés pendant l'absence : « {0} » devient la sortie de Windows.", new object[] { Nom(suivante.Id) })
                    : T("Si tu coupes Pas boostés pendant l'absence : aucune autre sortie n'est branchée, Velox te demandera d'en choisir une."));
                string voulu = RetourCasque.NomComparable(b.NomCasque);
                if (voulu != "" && sorties.Count(x => !x.Cable && RetourCasque.NomComparable(x.Nom) == voulu) >= (casque != null ? 2 : 1))
                    b.Debranchement.Add(T("Une autre sortie porte le même nom que ton casque : à son retour, Velox ne devine pas laquelle est la bonne, il attend la sienne."));
            }
            else if (def != null && def.Virtuelle)
            {
                b.Debranchement.Add(T("Velox ne change pas la sortie de Windows : elle reste sur Voicemeeter."));
                b.Debranchement.Add(T("Voicemeeter perd l'appareil débranché : plus de son jusqu'à son retour. S'il ne le reprend pas tout seul, dans Voicemeeter : Menu > Restart Audio Engine."));
            }
            else if (def != null && !def.Cable)
            {
                b.Debranchement.Add(T("Pas boostés est coupé : Velox ne touche à rien, Windows choisit lui-même une autre sortie."));
                var autres = reelles.Where(x => x.Id != def.Id).Select(x => x.Nom).ToList();
                b.Debranchement.Add(autres.Count > 0 ? F("Branchées en ce moment : {0}.", new object[] { string.Join(", ", autres.Select(x => "« " + x + " »")) }) : T("Aucune autre sortie n'est branchée : plus de son jusqu'au retour du casque."));
                b.Debranchement.Add(T("Certains jeux restent muets tant qu'ils n'ont pas suivi la nouvelle sortie : relance le jeu si besoin."));
            }

            // ---- constats
            if (sorties.Count == 0)
                b.Constats.Add(C(ConstatAide.Probleme, T("Windows ne voit aucune sortie de son"), T("Casque ou haut-parleurs débranchés ou éteints ? Rebranche-les (essaie un autre port USB), puis vérifie la liste de Windows."), Depannage.ActionSonWindows));
            else if (def == null)
                b.Constats.Add(C(ConstatAide.Probleme, T("Aucune sortie par défaut"), T("Windows n'a pas de sortie par défaut : choisis ton casque dans ses réglages Son."), Depannage.ActionSonWindows));
            else if (def.Cable && !r.PasActif)
                b.Constats.Add(C(ConstatAide.Probleme, T("Le son part dans VB-Cable, mais Pas boostés est coupé"), T("La sortie par défaut de Windows est le câble : sans Pas boostés, personne ne joue ce son sur ton casque. Rallume Pas boostés, ou choisis ton casque comme sortie par défaut dans Windows."), r.Premium ? Depannage.ActionPasAllumer : Depannage.ActionSonWindows));
            if (r.PasActif && b.CasqueAbsent)
                b.Constats.Add(C(ConstatAide.Probleme, T("Velox attend ton casque"), T("Il est débranché, éteint ou en veille : Pas boostés repart tout seul dès qu'il revient (même sur un autre port USB). Vérifie le câble ou rallume le casque."), ""));
            else if (r.PasActif && !r.MoteurLance)
                b.Constats.Add(C(ConstatAide.Probleme, T("Pas boostés est allumé, mais son moteur ne tourne pas"), T("Ouvre le Studio son : Velox le relance. S'il s'arrête encore, demande de l'aide sur Discord."), Depannage.ActionStudio));
            if (r.PasActif && def != null && !def.Cable)
                b.Constats.Add(C(ConstatAide.Probleme, T("Le son de Windows ne passe plus par Velox"), F("La sortie par défaut est « {0} » au lieu du câble : le jeu contourne Pas boostés. Dans le Studio son, coupe puis rallume Pas boostés pour remettre le câble.", new object[] { def.Nom }), Depannage.ActionStudio));
            if (def != null && def.Virtuelle && r.VmInstalle && !r.VmLance)
                b.Constats.Add(C(ConstatAide.Probleme, T("Voicemeeter est fermé"), F("La sortie par défaut est « {0} » : sans Voicemeeter lancé, le son n'arrive nulle part. Lance Voicemeeter, ou choisis ton casque comme sortie par défaut.", new object[] { def.Nom }), Depannage.ActionSonWindows));
            // le son finit sur un écran alors qu'un casque ou des enceintes sont là
            string fin = r.PasActif ? (casque != null ? casque.Id : "") : (def != null && def.Reelle ? def.Id : "");
            if (fin != "" && ecran(fin) && reelles.Any(x => !x.Ecran))
                b.Constats.Add(C(ConstatAide.Conseil, T("Le son part vers ton écran"), F("« {0} » est le son d'un écran (HDMI ou DisplayPort), souvent sans haut-parleurs. Choisis ton casque : {1}.", new object[] { Nom(fin), string.Join(", ", reelles.Where(x => !x.Ecran).Select(x => "« " + x.Nom + " »")) }), r.PasActif ? Depannage.ActionStudio : Depannage.ActionSonWindows));
            if (reelles.Count(x => !x.Ecran) >= 2)
                b.Constats.Add(C(ConstatAide.Conseil, F("{0} casques ou enceintes branchés", new object[] { reelles.Count(x => !x.Ecran) }), T("Quand Velox doit remettre une sortie, il suit l'ordre ci-dessous : ton casque d'abord, puis ta sortie d'avant, puis les autres."), ""));
            if (!b.Constats.Any(c => c.Niveau == ConstatAide.Probleme))
                b.Constats.Insert(0, C(ConstatAide.Bon, T("Ta sortie de son est en place"), b.Fin != "" ? F("Le son sort sur « {0} ».", new object[] { b.Fin }) : T("Tout ce que Velox peut vérifier est en ordre."), ""));
            b.Constats = b.Constats.OrderBy(c => c.Niveau == ConstatAide.Probleme ? 0 : c.Niveau == ConstatAide.Bon ? 1 : 2).ToList();   // problèmes, puis ce qui va, puis les conseils
            return b;
        }

        /// <summary>Le test, en texte (rapport pour Discord, fichier des journaux). Toujours en français.</summary>
        public static string Texte(ReleveSortie r)
        {
            var b = Analyser(r, false);
            var sb = new StringBuilder();
            sb.AppendLine("Test de la sortie :");
            sb.AppendLine("- Chemin du son : " + string.Join(" → ", b.Chemin));
            sb.AppendLine("- Casque : " + (b.CasqueAbsent ? "ABSENT (" + (b.NomCasque != "" ? b.NomCasque : "?") + "), Velox l'attend" : b.Fin != "" ? b.Fin : "aucun"));
            sb.AppendLine("- Ordre de retour : " + (b.Ordre.Count == 0 ? "aucune sortie" : string.Join(" ; ", b.Ordre.Select(o => (o.Absente ? "(absent) " : o.Rang + ". ") + o.Nom))));
            foreach (var c in b.Constats.Where(c => c.Niveau != ConstatAide.Bon))
                sb.AppendLine("- [" + (c.Niveau == ConstatAide.Probleme ? "problème" : "conseil") + "] " + c.Titre);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- test de débranchement en direct

        /// <summary>Ce qui a changé entre deux photos (« secondes » : instant du test), en phrases.</summary>
        public static List<string> Comparer(InstantSortie avant, InstantSortie apres, int secondes)
        {
            var l = new List<string>();
            if (avant == null || apres == null) return l;
            string t = secondes.ToString(CultureInfo.InvariantCulture);
            foreach (var kv in avant.Sorties.Where(kv => !apres.Sorties.ContainsKey(kv.Key)))
                l.Add(Langue.F("{0} s : « {1} » a disparu (débranché ou éteint).", t, kv.Value));
            foreach (var kv in apres.Sorties.Where(kv => !avant.Sorties.ContainsKey(kv.Key)))
                l.Add(Langue.F("{0} s : « {1} » est apparu (branché).", t, kv.Value));
            if (avant.Defaut != apres.Defaut)
                l.Add(Langue.F("{0} s : sortie par défaut de Windows : « {1} ».", t, NomDans(apres, apres.Defaut)));
            if (!avant.AttenteCasque && apres.AttenteCasque) l.Add(Langue.F("{0} s : Pas boostés attend le casque.", t));
            if (avant.AttenteCasque && !apres.AttenteCasque) l.Add(Langue.F("{0} s : Pas boostés a retrouvé le casque.", t));
            return l;
        }

        private static string NomDans(InstantSortie i, string id)
        {
            string n;
            return !string.IsNullOrEmpty(id) && i.Sorties.TryGetValue(id, out n) ? n : Langue.T("aucune");
        }

        /// <summary>Le casque suivi est-il branché dans cette photo ? Par son identifiant, ou par son nom (autre port USB).</summary>
        public static bool Present(InstantSortie i, string id, string nom)
        {
            if (i == null) return false;
            if (!string.IsNullOrEmpty(id) && i.Sorties.ContainsKey(id)) return true;
            string voulu = RetourCasque.NomComparable(nom);
            return voulu != "" && i.Sorties.Values.Any(n => RetourCasque.NomComparable(n) == voulu);
        }

        /// <summary>
        /// Verdict du test de débranchement. « disparu » : le casque a manqué au moins une fois. « cables » : sorties des
        /// câbles. Niveau ConstatAide (Bon, Conseil, Probleme) et texte.
        /// </summary>
        public static ConstatAide Conclure(InstantSortie fin, string idCasque, string nomCasque, bool disparu, bool pasActif, ICollection<string> cables)
        {
            cables = cables ?? new List<string>();
            Func<int, string, string, ConstatAide> C = (n, t, d) => new ConstatAide { Niveau = n, Titre = Langue.T(t), Detail = d };
            if (!disparu)
                return C(ConstatAide.Conseil, "Ton casque n'a pas été débranché pendant le test", Langue.T("Relance le test, puis débranche (ou éteins) ton casque pendant le décompte et rebranche-le."));
            if (!Present(fin, idCasque, nomCasque))
                return C(ConstatAide.Probleme, "Ton casque n'est pas revenu", Langue.T(pasActif ? "Rebranche-le ou rallume-le : Pas boostés repartira tout seul dès qu'il sera là." : "Rebranche-le ou rallume-le, puis vérifie la sortie par défaut de Windows."));
            if (pasActif)
            {
                if (fin.AttenteCasque)
                    return C(ConstatAide.Probleme, "Le casque est revenu, mais Pas boostés l'attend encore", Langue.T("Attends quelques secondes et refais le test. Si ça dure, coupe puis rallume Pas boostés dans le Studio son."));
                if (!cables.Contains(fin.Defaut))
                    return C(ConstatAide.Probleme, "Le casque est revenu, mais le son ne passe plus par Velox", Langue.F("La sortie par défaut est « {0} » au lieu du câble. Dans le Studio son, coupe puis rallume Pas boostés.", NomDans(fin, fin.Defaut)));
                return C(ConstatAide.Bon, "Pas boostés a repris tout seul", Langue.T("Le casque est revenu et le son repasse par Velox, sans rien rallumer."));
            }
            string voulu = RetourCasque.NomComparable(nomCasque);
            bool defautCasque = fin.Defaut == idCasque || (voulu != "" && RetourCasque.NomComparable(NomDans(fin, fin.Defaut)) == voulu);
            return defautCasque
                ? C(ConstatAide.Bon, "Windows a remis ton casque par défaut", Langue.T("Le son repart sur ton casque."))
                : C(ConstatAide.Conseil, "Windows n'a pas remis ton casque par défaut", Langue.F("La sortie par défaut est « {0} ». Choisis ton casque dans les réglages Son de Windows.", NomDans(fin, fin.Defaut)));
        }

        // ---------------------------------------------------------------- son de test

        /// <summary>Bip à gauche puis bip à droite (stéréo entrelacée, « fe » Hz) : on entend la sortie et ses deux côtés.</summary>
        public static float[] SonDeTest(int fe)
        {
            int bip = (int)(0.35 * fe), pause = (int)(0.15 * fe), fondu = Math.Max(1, (int)(0.01 * fe));
            int n = bip * 2 + pause;
            var t = new float[n * 2];
            for (int k = 0; k < 2; k++)
            {
                double f = k == 0 ? 660 : 880;
                int debut = k == 0 ? 0 : bip + pause;
                for (int i = 0; i < bip; i++)
                {
                    double env = Math.Min(1, Math.Min(i, bip - 1 - i) / (double)fondu);
                    t[(debut + i) * 2 + k] = (float)(0.25 * env * Math.Sin(2 * Math.PI * f * i / fe));
                }
            }
            return t;
        }

        // ---------------------------------------------------------------- relevé (Windows, hors du fil de l'interface)

        /// <summary>Relève les sorties et Pas boostés. « voicemeeter » : lire aussi Voicemeeter s'il est la sortie par défaut.</summary>
        public static ReleveSortie Relever(bool voicemeeter)
        {
            var r = new ReleveSortie { Windows = Natif.EstWindows };
            try { r.Premium = Licence.Premium; } catch { }
            if (!r.Windows) return r;
            var fen = AudioWindows.Lister();
            var cables = MoteurSon.Cables(fen);
            foreach (var w in fen)
            {
                bool cable = cables.Any(c => c.Sortie == w.Id) || MoteurSon.EstCable(w.Nom);
                r.Sorties.Add(new SortieTest { Id = w.Id, Nom = w.Nom, Cable = cable, Virtuelle = !cable && AudioJeu.EstVoicemeeter(w.Nom), Ecran = AudioWindows.EstEcran(w.Id) });
            }
            r.Defaut = AudioWindows.ParDefaut();
            var m = MoteurSon.Lire();
            r.PasActif = m.Actif; r.Destination = m.Destination ?? ""; r.DefautAvant = m.DefautAvant ?? "";
            if (r.PasActif)
            {
                r.MoteurLance = MoteurSon.EnMarche();
                r.AttenteCasque = MoteurSon.LireEtat().AttenteCasque;
                if (r.Destination != "" && !r.Sorties.Any(x => x.Id == r.Destination))
                    try { r.NomCasqueAbsent = AudioJeu.NomSortie(AudioWindows.GuidDe(r.Destination)); } catch { }
            }
            var d = r.Sorties.FirstOrDefault(x => x.Id == r.Defaut);
            if (voicemeeter && d != null && d.Virtuelle)
            {
                try
                {
                    r.VmInstalle = Voicemeeter.Dossier() != null;
                    var e = r.VmInstalle ? Voicemeeter.Lire() : null;
                    if (e != null)
                    {
                        r.VmLance = e.Lance; r.VmNom = e.Nom;
                        r.VmAppareils = e.Bus.Where(x => x.Physique && !string.IsNullOrWhiteSpace(x.Appareil) && !x.Muet).Select(x => x.Nom + " : " + x.Appareil).ToList();
                    }
                }
                catch (Exception ex) { JournalDemarrage.Erreur("test de la sortie (Voicemeeter)", ex); }
            }
            return r;
        }

        /// <summary>Photo rapide des sorties (test de débranchement, deux fois par seconde).</summary>
        public static InstantSortie Photo()
        {
            var i = new InstantSortie();
            if (!Natif.EstWindows) return i;
            foreach (var w in AudioWindows.Lister()) i.Sorties[w.Id] = w.Nom;
            i.Defaut = AudioWindows.ParDefaut();
            try { i.AttenteCasque = MoteurSon.Lire().Actif && MoteurSon.LireEtat().AttenteCasque; } catch { }
            return i;
        }

        // ---------------------------------------------------------------- fichier des journaux (à joindre au message Discord)

        /// <summary>Nombre de lignes du journal de Velox gardées dans le fichier (les plus récentes).</summary>
        public const int LignesJournal = 400;

        /// <summary>
        /// Contenu du fichier : le rapport (déjà anonyme), le test de la sortie, puis la fin du journal de Velox, anonymisée
        /// (nom d'utilisateur, nom du PC, e-mails et dossiers personnels masqués), lignes coupées à 700 caractères.
        /// </summary>
        public static string ContenuJournaux(string rapport, string testSortie, IEnumerable<string> journal)
        {
            var sb = new StringBuilder();
            sb.AppendLine(rapport ?? "");
            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(testSortie)) { sb.AppendLine(testSortie.TrimEnd()); sb.AppendLine(); }
            var lignes = (journal ?? Enumerable.Empty<string>()).ToList();
            lignes = lignes.Skip(Math.Max(0, lignes.Count - LignesJournal)).ToList();
            sb.AppendLine("Journal de Velox (" + lignes.Count + " dernières lignes) :");
            foreach (var l in lignes) sb.AppendLine(l.Length > 700 ? l.Substring(0, 700) + "…" : l);
            return RapportBug.Anonymiser(sb.ToString());
        }

        /// <summary>Fin du journal de Velox (ancien fichier compris).</summary>
        public static List<string> FinJournal()
        {
            var l = new List<string>();
            foreach (var f in new[] { JournalDemarrage.Fichier + ".ancien", JournalDemarrage.Fichier })
                try { if (File.Exists(f)) l.AddRange(FichierPartage.Lire(f).Replace("\r", "").Split('\n').Where(x => x.Length > 0)); } catch { }
            return l.Skip(Math.Max(0, l.Count - LignesJournal)).ToList();
        }

        /// <summary>Écrit le fichier sur le Bureau (« Velox-journaux-AAAA-MM-JJ-HHmmss.txt ») et renvoie son chemin.</summary>
        public static string EnregistrerJournaux(string rapport, string testSortie)
        {
            string bureau = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(bureau) || !Directory.Exists(bureau)) bureau = Chemins.Donnees;
            Directory.CreateDirectory(bureau);
            string chemin = Path.Combine(bureau, "Velox-journaux-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
            File.WriteAllText(chemin, ContenuJournaux(rapport, testSortie, FinJournal()), new UTF8Encoding(true));
            return chemin;
        }
    }
}
