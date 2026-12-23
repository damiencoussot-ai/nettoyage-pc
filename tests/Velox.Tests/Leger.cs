// Velox léger pendant le jeu (05/12/2026) : état du moteur en mémoire au lieu du disque, activité des programmes lue en
// un seul appel au noyau.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class LegerEssais
    {
        static string Ligne(bool marche, int lat, double red, string erreur = "", string jeu = "cod", int longMax = 0, bool attente = false)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return (marche ? "marche" : "arret") + "|" + lat + "|" + red.ToString("F1", c) + "|1|" + erreur + "|2|3.0|0|0|10|" + jeu + "|0|" + longMax + "|0|0|" + (attente ? "1" : "0");
        }

        // ---- état du moteur : le fichier n'est réécrit que si ce qui compte change, ou toutes les 5 s

        [Fact]
        public void Niveaux_qui_bougent_n_ecrivent_pas_le_fichier()
        {
            string a = Ligne(true, 40, 2.3), b = Ligne(true, 53, 9.1);
            Assert.True(EtatPartage.EcrireFichier(null, a, 0));   // première écriture
            Assert.False(EtatPartage.EcrireFichier(a, b, 500));
            Assert.False(EtatPartage.EcrireFichier(a, b, 4999));
            Assert.True(EtatPartage.EcrireFichier(a, b, 5000));   // au plus tard toutes les 5 s
        }

        [Theory]
        [InlineData(false, 0, "", "cod", 0, false)]    // moteur arrêté
        [InlineData(true, 0, "Casque absent", "cod", 0, true)]   // erreur, casque absent
        [InlineData(true, 0, "", "valorant", 0, false)]  // autre jeu
        [InlineData(true, 0, "", "cod", 300, false)]   // enregistrement long lancé
        public void Changement_important_ecrit_tout_de_suite(bool marche, int lat, string erreur, string jeu, int longMax, bool attente)
        {
            string a = Ligne(true, 40, 2.3);
            Assert.True(EtatPartage.EcrireFichier(a, Ligne(marche, lat, 0, erreur, jeu, longMax, attente), 500));
        }

        [Fact]
        public void Ligne_trop_longue_coupee_sans_casser_un_caractere()
        {
            string longue = new string('é', 2000);   // 2 octets chacun
            var o = EtatPartage.Encoder(longue);
            Assert.True(o.Length <= EtatPartage.Taille - 20);
            Assert.DoesNotContain('�', Encoding.UTF8.GetString(o));
            Assert.Equal("marche|1", Encoding.UTF8.GetString(EtatPartage.Encoder("marche|1")));
        }

        [Fact]
        public void Etat_lu_par_la_page_identique()
        {
            var e = MoteurSon.LireLigneEtat(Ligne(true, 53, 2.3, "", "cod", 0, true));
            Assert.True(e.Marche); Assert.Equal(53, e.LatenceMs); Assert.Equal("cod", e.JeuCle); Assert.True(e.AttenteCasque);
        }

        // ---- activité des programmes : tampon de Windows lu sans sortir des bornes

        static IntPtr Fabriquer(params (int pid, string nom, long temps, long lus, long ecrits)[] p)
        {
            const int Pas = 512;
            IntPtr t = Marshal.AllocHGlobal(Pas * p.Length);
            for (int i = 0; i < Pas * p.Length; i++) Marshal.WriteByte(t, i, 0);
            for (int k = 0; k < p.Length; k++)
            {
                IntPtr e = IntPtr.Add(t, k * Pas);
                Marshal.WriteInt32(e, InstantaneProcessus.OffSuivant, k == p.Length - 1 ? 0 : Pas);
                Marshal.WriteInt64(e, InstantaneProcessus.OffTempsUtilisateur, p[k].temps / 2);
                Marshal.WriteInt64(e, InstantaneProcessus.OffTempsNoyau, p[k].temps - p[k].temps / 2);
                IntPtr nom = IntPtr.Add(e, 300);
                var o = Encoding.Unicode.GetBytes(p[k].nom);
                Marshal.Copy(o, 0, nom, o.Length);
                Marshal.WriteInt16(e, InstantaneProcessus.OffNomLongueur, (short)o.Length);
                Marshal.WriteIntPtr(e, InstantaneProcessus.OffNomTampon, p[k].nom == "" ? IntPtr.Zero : nom);
                Marshal.WriteIntPtr(e, InstantaneProcessus.OffPid, new IntPtr(p[k].pid));
                Marshal.WriteInt64(e, InstantaneProcessus.OffLus, p[k].lus);
                Marshal.WriteInt64(e, InstantaneProcessus.OffEcrits, p[k].ecrits);
                Marshal.WriteInt64(e, InstantaneProcessus.OffMemoire, (k + 1) * 1048576L);
            }
            return t;
        }

        [Fact]
        public void Tampon_de_Windows_lu()
        {
            IntPtr t = Fabriquer((0, "", 100, 0, 0), (4, "System", 50, 0, 0), (1234, "cod.exe", 9_000_000, 10, 20));
            try
            {
                var l = InstantaneProcessus.Analyser(t, 512 * 3);
                Assert.Equal(3, l.Count);
                Assert.Equal("Idle", l[0].Nom);
                Assert.Equal("System", l[1].Nom);
                Assert.Equal("cod", l[2].Nom); Assert.Equal(1234, l[2].Pid); Assert.Equal(9_000_000, l[2].Temps); Assert.Equal(30, l[2].Octets);
                Assert.Equal(3 * 1048576L, l[2].Memoire);
                // tampon annoncé plus court : on s'arrête avant d'en sortir
                Assert.Equal(2, InstantaneProcessus.Analyser(t, 512 * 2 + 100).Count);
            }
            finally { Marshal.FreeHGlobal(t); }
        }

        [Fact]
        public void Activite_comme_le_gestionnaire_des_taches()
        {
            var avant = new List<InstantaneProcessus.Ligne>
            {
                new InstantaneProcessus.Ligne { Pid = 0, Nom = "Idle", Temps = 0 },
                new InstantaneProcessus.Ligne { Pid = 1234, Nom = "cod", Temps = 0, Octets = 0 },
                new InstantaneProcessus.Ligne { Pid = 50, Nom = "MsMpEng", Temps = 0, Octets = 0 },
                new InstantaneProcessus.Ligne { Pid = 60, Nom = "calme", Temps = 0, Octets = 0 },
            };
            var apres = new List<InstantaneProcessus.Ligne>
            {
                new InstantaneProcessus.Ligne { Pid = 0, Nom = "Idle", Temps = 99_000_000 },
                new InstantaneProcessus.Ligne { Pid = 1234, Nom = "cod", Temps = 25_000_000, Octets = 0 },   // 2,5 s de processeur en 1 s
                new InstantaneProcessus.Ligne { Pid = 50, Nom = "MsMpEng", Temps = 0, Octets = 8L << 20 },      // 8 Mo lus en 1 s
                new InstantaneProcessus.Ligne { Pid = 60, Nom = "calme", Temps = 1000, Octets = 10 },
                new InstantaneProcessus.Ligne { Pid = 70, Nom = "nouveau", Temps = 50_000_000 },               // absent avant : ignoré
                new InstantaneProcessus.Ligne { Pid = 60, Nom = "autre", Temps = 90_000_000 },                 // numéro réutilisé : ignoré
            };
            var l = InstantaneProcessus.Comparer(avant, apres, 1000);
            Assert.Equal(2, l.Count);
            var cod = l.Find(x => x.Nom == "cod");
            Assert.Equal(250, cod.Coeur, 3);   // 2,5 cœurs
            var av = l.Find(x => x.Nom == "MsMpEng");
            Assert.Equal(8.0 * 1048576, av.Disque, 3);
            Assert.Empty(InstantaneProcessus.Comparer(null, apres, 1000));
        }

        [Fact]
        public void Liste_des_programmes_jamais_vide()
        {
            // (hors Windows : la méthode de repli) ce programme de test y est, avec sa mémoire et son temps de processeur
            var moi = InstantaneProcessus.Programmes().Find(x => x.Pid == System.Environment.ProcessId);
            Assert.False(string.IsNullOrEmpty(moi.Nom));
            Assert.True(moi.Memoire > 0);
            Assert.True(InstantaneProcessus.TempsDe(moi) > 0);
        }

        [Fact]
        public void Jeu_reconnu_pareil_la_deuxieme_fois()
        {
            for (int k = 0; k < 2; k++)
            {
                Assert.Equal("cod", AudioJeu.JeuDe("cod.exe").Cle);
                Assert.Equal("cod", AudioJeu.JeuDe("COD.EXE").Cle);
                Assert.Null(AudioJeu.JeuDe("chrome.exe"));
                Assert.Null(AudioJeu.JeuDe(null));
            }
        }

            // ---- Studio son : le relevé léger de la veille garde ce qu'il ne relit pas

        [Fact]
        public void Releve_leger_garde_cables_et_sorties()
        {
            var complet = new NettoyagePC.Nouveau.ReleveAudioJeu();
            complet.Cables.Add(new CableVirtuel { Nom = "VB-Cable" });
            complet.Windows.Add(new SortieWindows { Nom = "Casque" });
            complet.MoteurEtat = new MoteurSon.EtatMoteur { Marche = true, LatenceMs = 40 };
            var leger = new NettoyagePC.Nouveau.ReleveAudioJeu { Complet = false, Jeu = "cod.exe" };
            leger.Garder(complet);
            Assert.Single(leger.Cables); Assert.Single(leger.Windows); Assert.True(leger.MoteurEtat.Marche);
            Assert.Equal("cod.exe", leger.Jeu); Assert.False(leger.Complet);
            // un relevé complet ne reprend jamais l'ancien
            var nouveau = new NettoyagePC.Nouveau.ReleveAudioJeu();
            nouveau.Garder(complet);
            Assert.Empty(nouveau.Cables);
        }
    }
}
