// QG Gamer refait (5.36) : le jeu lancé par JOUER, le moment montré, et la seule chose signalée avant de jouer.
using System;
using System.Collections.Generic;
using System.Linq;
using NettoyagePC;
using NettoyagePC.Nouveau;
using Xunit;

namespace Velox.Tests
{
    public class Qg
    {
        private static Jeu J(string nom, string exe = "", string lancer = "steam://rungameid/1") { return new Jeu { Nom = nom, Exe = exe, Lancer = lancer }; }
        private static string Choisi(string choix, params Jeu[] l) { var j = QgModele5.ChoisirJeu(l, choix); return j == null ? null : j.Nom; }

        [Fact]
        public void Jouer_lance_Call_of_Duty_quand_rien_n_est_choisi()
        {
            Assert.Equal("Call of Duty®", Choisi("", J("Hades"), J("Call of Duty®"), J("Valorant", @"C:\Riot\VALORANT-Win64-Shipping.exe")));
            Assert.Equal("Call of Duty", Choisi(null, J("Call of Duty: Black Ops III"), J("Call of Duty")));
            Assert.Equal("Call of Duty: Black Ops III", Choisi("", J("Hades"), J("Call of Duty: Black Ops III")));
        }

        [Fact]
        public void Jouer_lance_le_jeu_choisi_tant_qu_il_est_installe()
        {
            Assert.Equal("Hades", Choisi("hades", J("Hades"), J("Call of Duty")));
            Assert.Equal("Call of Duty", Choisi("Hades", J("Call of Duty"), J("Celeste")));
        }

        [Fact]
        public void Jouer_ne_devine_pas_entre_plusieurs_jeux()
        {
            Assert.Null(Choisi("", J("Hades"), J("Celeste")));
            Assert.Null(Choisi("", J("Call of Duty 2"), J("Call of Duty 4")));
            Assert.Equal("Counter-Strike 2", Choisi("", J("Hades"), J("Counter-Strike 2", @"D:\Jeux\cs2.exe")));
            Assert.Equal("Hades", Choisi("", J("Hades")));
        }

        [Fact]
        public void Un_jeu_sans_commande_de_lancement_n_est_jamais_choisi()
        {
            Assert.Null(Choisi("Call of Duty", J("Call of Duty", "", "")));
            Assert.Null(QgModele5.ChoisirJeu(null, "Call of Duty"));
        }

        [Fact]
        public void Le_moment_suit_le_mode_jeu_puis_le_jeu()
        {
            Assert.Equal(QgModele5.Moment.Avant, QgModele5.Ou(false, true));
            Assert.Equal(QgModele5.Moment.Pret, QgModele5.Ou(true, false));
            Assert.Equal(QgModele5.Moment.EnPartie, QgModele5.Ou(true, true));
        }

        [Fact]
        public void Une_seule_chose_a_regler_la_plus_importante()
        {
            Assert.Null(QgModele5.ARegler(-1, -1, -1, -1, -1));   // rien de mesuré : rien à dire
            Assert.Null(QgModele5.ARegler(60, 63, 41, 1, 92));
            Assert.Contains("91", QgModele5.ARegler(91, 90, 95, 12, 40).Texte);
            Assert.Equal("pilotes", QgModele5.ARegler(60, 63, 41, 5, 72).Ouvre);
            Assert.Equal("diagnostic", QgModele5.ARegler(60, 63, 41, 1, 72).Ouvre);
        }

        [Fact]
        public void Duree_lisible()
        {
            Assert.Equal("42 min", QgModele5.Duree(TimeSpan.FromMinutes(42.9)));
            Assert.Equal("1 h 05", QgModele5.Duree(TimeSpan.FromMinutes(65)));
            Assert.Equal("0 min", QgModele5.Duree(TimeSpan.FromMinutes(-3)));
        }

        [Fact]
        public void Le_jeu_choisi_est_garde_dans_les_reglages()
        {
            Assert.Equal("Hades", Parametres.Depuis(new Dictionary<string, object> { { "JeuQg", "Hades" } }).JeuQg);
            Assert.Equal("", Parametres.Depuis(new Dictionary<string, object> { { "JeuQg", new string('x', 500) } }).JeuQg);
            Assert.Equal("", Parametres.Depuis(null).JeuQg);
        }
    }
}
