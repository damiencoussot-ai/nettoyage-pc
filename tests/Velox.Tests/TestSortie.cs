// Aide, « Tester ma sortie » (src/Noyau/TestSortie.cs) : le chemin du son, le casque détecté ou absent, l'ordre de
// priorité des sorties (le même que celui de RetourCasque.SortieDeRetour), ce qui se passe au débranchement, le test en
// direct (changements notés, verdict), le son de test et le fichier des journaux anonymisé.
using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class TestDeSortie
    {
        private const string Cable = "{0.0.0.00000000}.{00000000-0000-0000-0000-00000000000c}";
        private const string Casque = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000a1}";
        private const string HautParleurs = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000b2}";
        private const string Ecran = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000e3}";
        private const string Vm = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000f4}";

        private static SortieTest SCable() { return new SortieTest { Id = Cable, Nom = "Velox Studio (VB-Audio Virtual Cable)", Cable = true }; }
        private static SortieTest SCasque() { return new SortieTest { Id = Casque, Nom = "Casque (Arctis Nova 7)" }; }
        private static SortieTest SHp() { return new SortieTest { Id = HautParleurs, Nom = "Haut-parleurs (Realtek(R) Audio)" }; }
        private static SortieTest SEcran() { return new SortieTest { Id = Ecran, Nom = "2 - 27G2WG3 (AMD High Definition Audio Device)", Ecran = true }; }
        private static SortieTest SVm() { return new SortieTest { Id = Vm, Nom = "Voicemeeter Input (VB-Audio Voicemeeter VAIO)", Virtuelle = true }; }

        /// <summary>Pas boostés allumé, casque branché, câble par défaut : tout va bien.</summary>
        private static ReleveSortie PasAllume()
        {
            return new ReleveSortie
            {
                Sorties = new List<SortieTest> { SCable(), SCasque(), SHp(), SEcran() }, Defaut = Cable,
                PasActif = true, MoteurLance = true, Destination = Casque, DefautAvant = HautParleurs,
            };
        }

        private static bool Probleme(BilanSortie b) { return b.Constats.Any(c => c.Niveau == ConstatAide.Probleme); }

        [Fact]
        public void Pas_boostes_le_son_passe_par_Velox_jusqu_au_casque()
        {
            var b = TestSortie.Analyser(PasAllume());
            Assert.False(Probleme(b));
            Assert.Equal(new[] { "Jeu", "Velox Studio (VB-Audio Virtual Cable)", "Velox · Pas boostés", "Casque (Arctis Nova 7)" }, b.Chemin);
            Assert.Equal("Casque (Arctis Nova 7)", b.Fin);
            Assert.False(b.CasqueAbsent);
            // ordre : le casque, la sortie d'avant, les autres vraies sorties, l'écran en dernier ; jamais le câble
            Assert.Equal(new[] { "Casque (Arctis Nova 7)", "Haut-parleurs (Realtek(R) Audio)", "2 - 27G2WG3 (AMD High Definition Audio Device)" }, b.Ordre.Select(o => o.Nom));
            Assert.Equal(new[] { 1, 2, 3 }, b.Ordre.Select(o => o.Rang));
            Assert.Contains(b.Jamais, j => j.Contains("Velox Studio (VB-Audio Virtual Cable)"));
            Assert.DoesNotContain(b.Ordre, o => o.Nom.Contains("Virtual Cable"));
            // débranché : Velox attend ; coupé pendant l'absence, c'est la sortie d'avant qui revient
            Assert.Contains(b.Debranchement, d => d.Contains("attend ton casque"));
            Assert.Contains(b.Debranchement, d => d.Contains("« Haut-parleurs (Realtek(R) Audio) » devient la sortie de Windows"));
            Assert.Contains(b.Constats, c => c.Titre.Contains("casques ou enceintes branchés"));
        }

        [Fact]
        public void L_ordre_affiche_est_celui_que_Velox_applique()
        {
            // la première sortie de la liste est exactement celle que « Couper » remet
            var r = PasAllume();
            var ids = r.Sorties.Select(s => s.Id).ToList();
            var cables = new List<string> { Cable };
            System.Func<string, bool> ecran = id => id == Ecran;
            foreach (var actives in new[] { ids, ids.Where(i => i != Casque).ToList(), new List<string> { Cable, Ecran, HautParleurs }, new List<string> { Cable, Ecran } })
            {
                var o = RetourCasque.Ordre(Casque, HautParleurs, actives, cables, ecran);
                Assert.Equal(RetourCasque.SortieDeRetour(Casque, HautParleurs, actives, cables, ecran), o.Count > 0 ? o[0].Id : "");
                Assert.DoesNotContain(Cable, o.Select(x => x.Id));
                Assert.Equal(o.Count, o.Select(x => x.Id).Distinct().Count());
            }
        }

        [Fact]
        public void Une_vraie_sortie_passe_avant_Voicemeeter_et_l_ecran()
        {
            var actives = new List<string> { Cable, Ecran, Vm, HautParleurs };
            var o = RetourCasque.Ordre(Casque, "", actives, new List<string> { Cable }, id => id == Ecran, id => id == Vm);
            Assert.Equal(new[] { HautParleurs, Vm, Ecran }, o.Select(x => x.Id));
            Assert.Equal(new[] { RetourCasque.Rang.Autre, RetourCasque.Rang.Virtuelle, RetourCasque.Rang.Ecran }, o.Select(x => x.Raison));
            Assert.Equal(HautParleurs, RetourCasque.SortieDeRetour(Casque, "", actives, new List<string> { Cable }, id => id == Ecran, id => id == Vm));
            // la sortie d'avant reste prioritaire, même Voicemeeter (c'était le choix de la personne)
            Assert.Equal(Vm, RetourCasque.SortieDeRetour(Casque, Vm, actives, new List<string> { Cable }, id => id == Ecran, id => id == Vm));
        }

        [Fact]
        public void Casque_absent_Velox_l_attend_et_le_dit()
        {
            var r = PasAllume();
            r.Sorties.RemoveAll(s => s.Id == Casque);
            r.AttenteCasque = true; r.NomCasqueAbsent = "Casque (Arctis Nova 7)";
            var b = TestSortie.Analyser(r);
            Assert.True(b.CasqueAbsent);
            Assert.Equal("", b.Fin);
            Assert.Contains(b.Constats, c => c.Niveau == ConstatAide.Probleme && c.Titre == "Velox attend ton casque");
            Assert.True(b.Ordre[0].Absente);
            Assert.Equal("Casque (Arctis Nova 7)", b.Ordre[0].Nom);
            Assert.Equal(1, b.Ordre[1].Rang);
            Assert.Equal("Haut-parleurs (Realtek(R) Audio)", b.Ordre[1].Nom);
            Assert.Equal("casque absent", b.Chemin.Last());
        }

        [Fact]
        public void Cable_par_defaut_sans_Pas_boostes_le_son_ne_va_nulle_part()
        {
            var r = PasAllume(); r.PasActif = false; r.MoteurLance = false;
            var b = TestSortie.Analyser(r);
            Assert.Equal("", b.Fin);
            Assert.Contains("nulle part", b.Chemin.Last());
            Assert.Equal(Depannage.ActionPasAllumer, b.Constats[0].Action);
            r.Premium = false;
            Assert.Equal(Depannage.ActionSonWindows, TestSortie.Analyser(r).Constats[0].Action);
        }

        [Fact]
        public void Pas_boostes_contourne_quand_le_casque_est_par_defaut()
        {
            var r = PasAllume(); r.Defaut = Casque;
            var b = TestSortie.Analyser(r);
            Assert.Contains(b.Constats, c => c.Niveau == ConstatAide.Probleme && c.Titre == "Le son de Windows ne passe plus par Velox");
        }

        [Fact]
        public void Son_parti_vers_l_ecran_alors_que_le_casque_est_la()
        {
            var r = new ReleveSortie { Sorties = new List<SortieTest> { SEcran(), SCasque() }, Defaut = Ecran, Destination = Casque };
            var b = TestSortie.Analyser(r);
            Assert.Contains(b.Constats, c => c.Titre == "Le son part vers ton écran" && c.Action == Depannage.ActionSonWindows);
            // Pas boostés prendrait le casque d'avant, pas l'écran (comme à l'allumage)
            Assert.Equal("Casque (Arctis Nova 7)", b.Ordre[0].Nom);
            Assert.Contains(b.Debranchement, d => d.Contains("Windows choisit lui-même"));
        }

        [Fact]
        public void Voicemeeter_ferme_et_jamais_pris_comme_casque()
        {
            var r = new ReleveSortie { Sorties = new List<SortieTest> { SVm(), SCasque(), SCable() }, Defaut = Vm, VmInstalle = true, VmLance = false };
            var b = TestSortie.Analyser(r);
            Assert.Contains(b.Constats, c => c.Niveau == ConstatAide.Probleme && c.Titre == "Voicemeeter est fermé");
            Assert.Equal("", b.Fin);
            Assert.Contains(b.Jamais, j => j.Contains("Voicemeeter Input") && j.Contains("casque de Pas boostés"));
            Assert.Equal("Casque (Arctis Nova 7)", b.Ordre[0].Nom);
            // lancé : le son finit sur l'appareil de sa sortie A1
            r.VmLance = true; r.VmNom = "Voicemeeter Banana"; r.VmAppareils = new List<string> { "A1 : System (GoXLR)" };
            b = TestSortie.Analyser(r);
            Assert.False(Probleme(b));
            Assert.Equal("A1 : System (GoXLR)", b.Fin);
            Assert.Contains(b.Debranchement, d => d.Contains("Restart Audio Engine"));
        }

        [Fact]
        public void Deux_casques_du_meme_nom_sont_signales()
        {
            var r = PasAllume();
            r.Sorties.Add(new SortieTest { Id = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000a2}", Nom = "Casque (2- Arctis Nova 7)" });
            Assert.Contains(TestSortie.Analyser(r).Debranchement, d => d.Contains("même nom"));
            Assert.DoesNotContain(TestSortie.Analyser(PasAllume()).Debranchement, d => d.Contains("même nom"));
        }

        [Fact]
        public void Aucune_sortie()
        {
            var b = TestSortie.Analyser(new ReleveSortie());
            Assert.Equal(Depannage.ActionSonWindows, b.Constats[0].Action);
            Assert.Empty(b.Ordre);
            Assert.DoesNotContain(TestSortie.Analyser(new ReleveSortie { Windows = false }).Constats, c => c.Niveau == ConstatAide.Probleme);
        }

        [Fact]
        public void Le_rapport_donne_le_chemin_le_casque_et_l_ordre()
        {
            var t = TestSortie.Texte(PasAllume());
            Assert.Contains("Chemin du son : Jeu → Velox Studio (VB-Audio Virtual Cable) → Velox · Pas boostés → Casque (Arctis Nova 7)", t);
            Assert.Contains("Ordre de retour : 1. Casque (Arctis Nova 7) ; 2. Haut-parleurs (Realtek(R) Audio) ; 3. 2 - 27G2WG3", t);
        }

        [Fact]
        public void Chaque_bouton_a_un_texte()
        {
            var etats = new List<ReleveSortie> { PasAllume(), new ReleveSortie(), new ReleveSortie { Sorties = new List<SortieTest> { SEcran(), SCasque() }, Defaut = Ecran } };
            var r = PasAllume(); r.PasActif = false; etats.Add(r);
            r = PasAllume(); r.MoteurLance = false; etats.Add(r);
            r = PasAllume(); r.Defaut = Ecran; r.Destination = Ecran; etats.Add(r);
            etats.Add(new ReleveSortie { Sorties = new List<SortieTest> { SVm() }, Defaut = Vm, VmInstalle = true });
            foreach (var e in etats)
                foreach (var c in TestSortie.Analyser(e).Constats)
                {
                    Assert.False(string.IsNullOrWhiteSpace(c.Titre));
                    Assert.True(c.Action == "" || c.Bouton != "", c.Titre);
                }
        }

        // ---- test de débranchement en direct

        private static InstantSortie Photo(string defaut, bool attente, params SortieTest[] s)
        {
            var i = new InstantSortie { Defaut = defaut, AttenteCasque = attente };
            foreach (var x in s) i.Sorties[x.Id] = x.Nom;
            return i;
        }

        [Fact]
        public void Les_changements_sont_notes()
        {
            var avant = Photo(Cable, false, SCable(), SCasque());
            var debranche = Photo(Cable, true, SCable());
            var ev = TestSortie.Comparer(avant, debranche, 3);
            Assert.Contains("3 s : « Casque (Arctis Nova 7) » a disparu (débranché ou éteint).", ev);
            Assert.Contains("3 s : Pas boostés attend le casque.", ev);
            ev = TestSortie.Comparer(debranche, Photo(Casque, false, SCable(), SCasque()), 7);
            Assert.Contains("7 s : « Casque (Arctis Nova 7) » est apparu (branché).", ev);
            Assert.Contains("7 s : sortie par défaut de Windows : « Casque (Arctis Nova 7) ».", ev);
            Assert.Contains("7 s : Pas boostés a retrouvé le casque.", ev);
            Assert.Empty(TestSortie.Comparer(avant, avant, 1));
        }

        [Fact]
        public void Le_casque_revenu_sur_un_autre_port_est_reconnu()
        {
            var autrePort = new SortieTest { Id = "{0.0.0.00000000}.{00000000-0000-0000-0000-0000000000a9}", Nom = "Casque (2- Arctis Nova 7)" };
            Assert.True(TestSortie.Present(Photo(Cable, false, SCable(), autrePort), Casque, "Casque (Arctis Nova 7)"));
            Assert.False(TestSortie.Present(Photo(Cable, false, SCable(), SHp()), Casque, "Casque (Arctis Nova 7)"));
        }

        [Fact]
        public void Verdict_du_test_de_debranchement()
        {
            var cables = new List<string> { Cable };
            Assert.Equal(ConstatAide.Conseil, TestSortie.Conclure(Photo(Cable, false, SCable(), SCasque()), Casque, "Casque (Arctis Nova 7)", false, true, cables).Niveau);
            Assert.Equal("Ton casque n'est pas revenu", TestSortie.Conclure(Photo(Cable, true, SCable()), Casque, "Casque (Arctis Nova 7)", true, true, cables).Titre);
            Assert.Equal("Pas boostés a repris tout seul", TestSortie.Conclure(Photo(Cable, false, SCable(), SCasque()), Casque, "Casque (Arctis Nova 7)", true, true, cables).Titre);
            Assert.Equal("Le casque est revenu, mais Pas boostés l'attend encore", TestSortie.Conclure(Photo(Cable, true, SCable(), SCasque()), Casque, "Casque (Arctis Nova 7)", true, true, cables).Titre);
            Assert.Equal(ConstatAide.Probleme, TestSortie.Conclure(Photo(Casque, false, SCable(), SCasque()), Casque, "Casque (Arctis Nova 7)", true, true, cables).Niveau);
            // Pas boostés coupé : Windows remet le casque, ou pas
            Assert.Equal(ConstatAide.Bon, TestSortie.Conclure(Photo(Casque, false, SHp(), SCasque()), Casque, "Casque (Arctis Nova 7)", true, false, cables).Niveau);
            Assert.Equal(ConstatAide.Conseil, TestSortie.Conclure(Photo(HautParleurs, false, SHp(), SCasque()), Casque, "Casque (Arctis Nova 7)", true, false, cables).Niveau);
        }

        // ---- son de test et fichier des journaux

        [Fact]
        public void Le_son_de_test_bipe_a_gauche_puis_a_droite()
        {
            const int fe = 48000;
            var t = TestSortie.SonDeTest(fe);
            int n = t.Length / 2, moitie = n / 2;
            double g1 = 0, d1 = 0, g2 = 0, d2 = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < moitie) { g1 += t[2 * i] * t[2 * i]; d1 += t[2 * i + 1] * t[2 * i + 1]; }
                else { g2 += t[2 * i] * t[2 * i]; d2 += t[2 * i + 1] * t[2 * i + 1]; }
            }
            Assert.True(g1 > 100 && d1 == 0 && g2 == 0 && d2 > 100);
            Assert.True(t.Max(x => System.Math.Abs(x)) <= 0.26f);
            Assert.InRange(n / (double)fe, 0.8, 0.9);
        }

        [Fact]
        public void Le_fichier_des_journaux_est_anonyme_et_borne()
        {
            var journal = Enumerable.Range(1, 600).Select(i => "2026-12-08 21:00:00.000  ligne " + i).ToList();
            journal.Add("2026-12-08 21:00:01.000  ERREUR (x) : C:\\Users\\Gaspard\\AppData\\Local\\NettoyagePC\\a.json, contact gaspard.dupont@exemple.fr " + new string('a', 900));
            var t = TestSortie.ContenuJournaux("Velox 5.27 — rapport", "Test de la sortie :\n- Casque : X", journal);
            Assert.DoesNotContain("Gaspard", t);
            Assert.DoesNotContain("gaspard.dupont", t);
            Assert.Contains("C:\\Users\\<utilisateur>\\AppData", t);
            Assert.Contains("<e-mail>", t);
            Assert.DoesNotContain("ligne 200\r", t.Replace("\n", "\r"));
            Assert.Contains("ligne 600", t);
            Assert.Contains("(" + TestSortie.LignesJournal + " dernières lignes)", t);
            Assert.Contains("Test de la sortie", t);
            Assert.DoesNotContain(new string('a', 701), t);
        }
    }
}
