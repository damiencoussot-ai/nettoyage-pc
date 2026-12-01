// « Pas boostés » quand le casque disparaît puis revient (src/Noyau/RetourCasque.cs) : attendu sans rien couper, repris
// même sous un nouvel identifiant (autre port USB), coupé seulement si une autre sortie est vraiment choisie.
using System.Collections.Generic;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class RetourCasqueEssais
    {
        const string Casque = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
        const string Cable = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
        const string HautParleurs = "{0.0.0.00000000}.{33333333-3333-3333-3333-333333333333}";
        const string CasqueAutrePort = "{0.0.0.00000000}.{44444444-4444-4444-4444-444444444444}";
        const string MainsLibres = "{0.0.0.00000000}.{55555555-5555-5555-5555-555555555555}";
        const string NomCasque = "Casque (Arctis 7 Wireless)";

        static readonly List<string> Cables = new List<string> { Cable };

        static SortieWindows S(string id, string nom) { return new SortieWindows { Id = id, Nom = nom }; }

        static List<SortieWindows> Sans() { return new List<SortieWindows> { S(Cable, "CABLE Input (VB-Audio Virtual Cable)"), S(HautParleurs, "Haut-parleurs (Realtek(R) Audio)") }; }

        static List<SortieWindows> Avec() { var l = Sans(); l.Add(S(Casque, NomCasque)); return l; }

        static RetourCasque.Action Tour(RetourCasque.Suivi s, List<SortieWindows> sorties, string defaut, out string nouveau)
        {
            return s.Tour(Casque, () => NomCasque, sorties, Cables, defaut, out nouveau);
        }

        [Fact]
        public void Casque_present_rien_a_faire()
        {
            var s = new RetourCasque.Suivi(); string n;
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, Avec(), Cable, out n));
            Assert.False(s.Absent);
            Assert.False(RetourCasque.Absent(Casque, Avec()));
            Assert.False(RetourCasque.Absent("", Sans()));   // aucun casque choisi : ce n'est pas une absence
        }

        [Fact]
        public void Casque_debranche_attendu_sans_rien_couper()
        {
            // le câble reste la sortie par défaut (cas normal) : on attend aussi longtemps qu'il faut
            var s = new RetourCasque.Suivi(); string n;
            for (int i = 0; i < 600; i++) Assert.Equal(RetourCasque.Action.Attendre, Tour(s, Sans(), Cable, out n));
            Assert.True(s.Absent);
            Assert.Equal(NomCasque, s.NomCasque);
            // le casque revient : plus absent
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, Avec(), Cable, out n));
            Assert.False(s.Absent);
        }

        [Fact]
        public void Nom_du_casque_lu_une_seule_fois()
        {
            var s = new RetourCasque.Suivi(); string n; int lectures = 0;
            for (int i = 0; i < 10; i++) s.Tour(Casque, () => { lectures++; return NomCasque; }, Sans(), Cables, Cable, out n);
            Assert.Equal(1, lectures);
        }

        [Fact]
        public void Autre_sortie_choisie_pendant_absence_coupe()
        {
            var s = new RetourCasque.Suivi(); string n;
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, Sans(), Cable, out n));
            // haut-parleurs choisis : quelques secondes de marge, puis coupé
            for (int i = 1; i < RetourCasque.ToursAvantAbandon; i++) Assert.Equal(RetourCasque.Action.Attendre, Tour(s, Sans(), HautParleurs, out n));
            Assert.Equal(RetourCasque.Action.Abandonner, Tour(s, Sans(), HautParleurs, out n));
        }

        [Fact]
        public void Sortie_par_defaut_passagere_pas_prise_pour_un_choix()
        {
            // casque Bluetooth qui revient : « Mains libres » apparaît d'abord et Windows lui donne la main 2 s
            var s = new RetourCasque.Suivi(); string n;
            Tour(s, Sans(), Cable, out n);
            var ml = Sans(); ml.Add(S(MainsLibres, "Casque à écouteurs (Arctis 7 Hands-Free)"));
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, ml, MainsLibres, out n));
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, ml, MainsLibres, out n));
            ml.Add(S(Casque, NomCasque));
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, ml, MainsLibres, out n));   // revenu : le moteur rouvre le son
            Assert.False(s.Absent);
            // et le câble reprend la sortie par défaut
            Assert.True(RetourCasque.RemettreCable(MainsLibres, Cables));
            // un retour au câble entre-temps remet le compte à zéro
            var s2 = new RetourCasque.Suivi();
            for (int i = 0; i < 20; i++) Assert.Equal(RetourCasque.Action.Attendre, Tour(s2, Sans(), i % 3 == 0 ? Cable : HautParleurs, out n));
        }

        [Fact]
        public void Casque_rebranche_sur_un_autre_port_repris()
        {
            var s = new RetourCasque.Suivi(); string n;
            Tour(s, Sans(), Cable, out n);
            var l = Sans(); l.Add(S(CasqueAutrePort, "Casque (2- Arctis 7 Wireless)"));
            // même si Windows lui a donné la sortie par défaut : c'est le casque, pas un choix
            Assert.Equal(RetourCasque.Action.Adopter, Tour(s, l, CasqueAutrePort, out n));
            Assert.Equal(CasqueAutrePort, n);
            Assert.False(s.Absent);
        }

        [Fact]
        public void Deux_casques_pareils_on_ne_devine_pas()
        {
            var s = new RetourCasque.Suivi(); string n;
            var l = Sans(); l.Add(S(CasqueAutrePort, NomCasque)); l.Add(S(MainsLibres, "Casque (3- Arctis 7 Wireless)"));
            Assert.Equal(RetourCasque.Action.Attendre, Tour(s, l, Cable, out n));
            Assert.Equal("", n);
        }

        [Fact]
        public void Le_cable_n_est_jamais_pris_pour_le_casque()
        {
            var s = new RetourCasque.Suivi(); string n;
            var r = s.Tour(Casque, () => "CABLE Input (VB-Audio Virtual Cable)", Sans(), Cables, Cable, out n);
            Assert.Equal(RetourCasque.Action.Attendre, r);
            Assert.Equal("", n);
            // casque sans nom connu : attendu, jamais adopté au hasard
            var s2 = new RetourCasque.Suivi();
            Assert.Equal(RetourCasque.Action.Attendre, s2.Tour(Casque, () => "", Sans(), Cables, Cable, out n));
            Assert.Equal(RetourCasque.Action.Attendre, s2.Tour(Casque, () => null, Sans(), Cables, Cable, out n));
        }

        [Fact]
        public void Nom_comparable()
        {
            Assert.Equal(RetourCasque.NomComparable("Casque (Arctis 7 Wireless)"), RetourCasque.NomComparable(" casque (12- Arctis 7 Wireless) "));
            Assert.NotEqual(RetourCasque.NomComparable("Casque (Arctis 7 Wireless)"), RetourCasque.NomComparable("Casque (Arctis 9 Wireless)"));
            Assert.Equal("", RetourCasque.NomComparable(null));
        }

        [Fact]
        public void Cable_remis_par_defaut_au_retour()
        {
            Assert.True(RetourCasque.RemettreCable(Casque, Cables));          // Windows a donné la main au casque revenu
            Assert.False(RetourCasque.RemettreCable(Cable, Cables));          // déjà le câble : rien à faire
            Assert.False(RetourCasque.RemettreCable("", Cables));             // illisible : on ne touche à rien
        }

        [Fact]
        public void Etat_du_moteur_attente_casque()
        {
            var e = MoteurSon.LireLigneEtat("arret|0|0.0|0|" + RetourCasque.Message + "|0|0.0|0|0|0||0|0|0|0|1");
            Assert.True(e.AttenteCasque);
            Assert.False(e.Marche);
            Assert.Equal(RetourCasque.Message, e.Erreur);
            // lignes écrites par un moteur d'avant (sans ce champ) : pas d'attente
            Assert.False(MoteurSon.LireLigneEtat("arret|0|0.0|0|Lecture sur le casque impossible.|0|0.0|0|0|0||0|0|0|0").AttenteCasque);
            Assert.False(MoteurSon.LireLigneEtat("marche|30|6.0|1||2|0.0|0|0|10|cod|0|0|0|0|0").AttenteCasque);
        }
    
        // ---- allumage : le son d'un écran mis par défaut par Windows ne remplace pas le casque d'avant
        const string Ecran = "{0.0.0.00000000}.{66666666-6666-6666-6666-666666666666}";
        static readonly List<string> Actives = new List<string> { Casque, Cable, HautParleurs, Ecran };
        static bool EstEcran(string id) { return id == Ecran; }

        [Fact]
        public void Allumage_garde_le_casque_si_un_ecran_est_par_defaut()
        {
            Assert.Equal(Casque, RetourCasque.ChoisirCasque(Ecran, Casque, Actives, Cables, EstEcran));
        }

        [Fact]
        public void Allumage_prend_la_sortie_par_defaut_normale()
        {
            Assert.Equal(HautParleurs, RetourCasque.ChoisirCasque(HautParleurs, Casque, Actives, Cables, EstEcran));   // vrai choix
            Assert.Equal(Casque, RetourCasque.ChoisirCasque(Cable, Casque, Actives, Cables, EstEcran));               // câble déjà par défaut
            Assert.Equal(Casque, RetourCasque.ChoisirCasque(Casque, "", Actives, Cables, EstEcran));
        }

        [Fact]
        public void Allumage_accepte_l_ecran_s_il_n_y_a_rien_d_autre()
        {
            Assert.Equal(Ecran, RetourCasque.ChoisirCasque(Ecran, "", Actives, Cables, EstEcran));                       // pas de casque d'avant
            Assert.Equal(Ecran, RetourCasque.ChoisirCasque(Ecran, CasqueAutrePort, Actives, Cables, EstEcran));          // casque d'avant absent
        }

        [Fact]
        public void Allumage_refuse_si_aucune_sortie_utilisable()
        {
            Assert.Equal("", RetourCasque.ChoisirCasque(Cable, "", Actives, Cables, EstEcran));
            Assert.Equal("", RetourCasque.ChoisirCasque(Cable, CasqueAutrePort, Actives, Cables, EstEcran));             // casque d'avant absent
            Assert.Equal(Ecran, RetourCasque.ChoisirCasque(Ecran, Casque, Actives, Cables, id => throw new System.Exception()));   // lecture ratée : pris pour une sortie normale
        }
    }
}
