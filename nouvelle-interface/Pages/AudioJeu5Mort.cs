// Velox - Studio son, « Réécouter ma mort » (Premium). Pendant la partie, une touche met de côté les 30 dernières secondes
// (src/Noyau/AnneauMort.cs, dans le moteur Pas boostés) ; ici, après la partie, on les réécoute sans et avec Velox, et on
// voit de quel côté venait le son (src/Noyau/ReecouteMort.cs).
//
// Rien pendant la partie, exprès : ni côté, ni son, ni signal tant que le jeu est au premier plan. Velox resté visible sur
// un deuxième écran ne montre que le nombre de morts gardées. Ce n'est pas une aide en direct.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal sealed partial class AudioJeu5
    {
        /// <summary>(captures) analyse montrée pour les morts d'exemple.</summary>
        public static AnalyseMort ExempleAnalyseMort;
        /// <summary>La réécoute part de là, sauf autre choix : les huit secondes avant la mort.</summary>
        private const double AvantMortS = 8;

        private Control moduleMort;
        private StackPanel zoneMort;
        private string signatureMort;
        private string mortChoisie = "", mortChargee = "";
        // mort ouverte : ses deux sons (≈ 23 Mo, rendus quand la page se ferme) et ce qu'on en dit
        private float[] sonMortSans, sonMortAvec; private int feMort; private float kMortSans = 1, kMortAvec = 1;
        private AnalyseMort analyseMort; private string erreurMort = "";
        private double departMort;
        // son 3D de cette mort : celui de la partie, ou un autre choix pour comparer (voies gardées)
        private int profilMort = -1; private bool calculMort;
        private FriseMort5 friseMort; private Border bMortSans, bMortAvec, bMortStop;
        private int lectureMort;                 // 0 rien, 1 sans, 2 avec
        private int generationMort; private long debutLectureMort; private DispatcherTimer minuterieMort;

        private Control ConstruireMort()
        {
            zoneMort = new StackPanel { Spacing = 10 };
            moduleMort = Studio.Module("Réécouter ma mort", zoneMort);
            moduleMort.IsVisible = false;
            return moduleMort;
        }

        private void PremierPlanMort(object o, EventArgs e) { if (Releve != null) MajMort(Releve); }

        /// <summary>Vrai si rien ne doit être montré : un jeu tourne et Velox n'est pas la fenêtre utilisée.</summary>
        internal static bool CacherMort(bool jeu, bool veloxDevant) { return jeu && !veloxDevant; }

        private void MajMort(ReleveAudioJeu v)
        {
            if (moduleMort == null) return;
            var m = v.Moteur ?? new ReglagesMoteurSon();
            var et = v.MoteurEtat ?? new MoteurSon.EtatMoteur();
            var morts = v.Morts ?? new List<MortGardee>();
            moduleMort.IsVisible = v.Cables.Count > 0 || morts.Count > 0;
            bool cache = CacherMort(v.Jeu != null || (et.Marche && et.JeuCle != ""), exemple ? ExempleAnalyseMort != null : F.IsActive);
            if (cache && lectureMort != 0) ArreterMort();
            if (!morts.Any(x => x.Base == mortChoisie)) { if (lectureMort != 0) ArreterMort(); mortChoisie = morts.Count > 0 ? morts[0].Base : ""; }
            if (!cache && mortChoisie != "" && mortChargee != mortChoisie) ChargerMort(morts.First(x => x.Base == mortChoisie));
            string echec = v.EchecMort == null ? "" : QuandPartie(v.EchecMort.Value, DateTime.Now);
            string sig = string.Join("|", m.Mort, m.Actif, m.ToucheMort, cache, mortChoisie, mortChargee, analyseMort != null, erreurMort, string.Join(";", morts.Select(x => x.Base)), profilMort, calculMort, echec, DateTime.Now.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            if (sig == signatureMort) return;
            signatureMort = sig;
            zoneMort.Children.Clear();
            friseMort = null; bMortSans = bMortAvec = bMortStop = null;
            string touche = ReecouteMort.NomTouche(m.ToucheMort);
            zoneMort.Children.Add(Studio.T(m.Mort
                ? Langue.F("Tu viens de mourir ? Appuie sur {0} : Velox garde les 30 dernières secondes. Après ta partie, réécoute-les ici, sans et avec Velox. Rien ne s'affiche pendant que tu joues.", touche)
                : Langue.T("Coupé : la touche ne garde plus rien."), 13, Studio.Discret));
            // « Velox Studio » peut rester branché sans Pas boostés : le jeu a du son, mais la touche ne garde rien
            if (m.Mort && !m.Actif) zoneMort.Children.Add(Studio.T(Langue.T("Pas boostés est coupé : la touche ne garde rien tant qu'il n'est pas rallumé."), 13, Studio.Ambre));
            var reglages = new WrapPanel();
            var actif = Pastille(Langue.T("Garder mes morts"), Studio.Violet, false, Interrupteur(m.Mort), () => ReglerMort(!m.Mort, null));
            actif.Margin = new Thickness(0, 0, 10, 8);
            AutomationProperties.SetName(actif, Langue.T("Garder mes morts") + " : " + Langue.T(m.Mort ? "activé" : "coupé"));
            reglages.Children.Add(actif);
            if (m.Mort)
                reglages.Children.Add(Segment(ReecouteMort.Touches.Select(t => Tuple.Create(ReecouteMort.NomTouche(t), t == m.ToucheMort, (Action)(() => ReglerMort(null, t)), Langue.T("La touche est seulement lue : ton jeu la reçoit aussi. Choisis-en une qui n'y sert à rien.")))));
            zoneMort.Children.Add(reglages);
            if (echec != "") zoneMort.Children.Add(Studio.T(Langue.F("{0} : ta touche a bien été vue, mais cette mort n'a pas pu être enregistrée. Coupe puis rallume Pas boostés, et réessaie.", echec), 13, Studio.Ambre));
            if (morts.Count == 0) { zoneMort.Children.Add(Studio.T(Langue.T("Aucune mort gardée pour l'instant. Il faut Pas boostés allumé et un jeu reconnu par Velox."), 12.5, Studio.Faible)); return; }
            if (cache)
            {
                zoneMort.Children.Add(Studio.T((morts.Count == 1 ? Langue.T("1 mort gardée.") : Langue.F("{0} morts gardées.", morts.Count)) + " " + Langue.T("Reviens dans Velox après ta partie pour les réécouter."), 13, Studio.Texte));
                return;
            }
            var maintenant = DateTime.Now;
            var choix = new WrapPanel();
            foreach (var x in morts)
            {
                var mm = x; string jeu = NomJeuCle(x.Jeu);
                string quand = QuandPartie(x.Quand, maintenant);
                if (x.Quand.Date < maintenant.Date.AddDays(-1)) quand += " " + x.Quand.ToString("HH:mm", CultureInfo.InvariantCulture);
                var b = Puce(quand, () => ChoisirMort(mm.Base));
                ToolTip.SetTip(b, (jeu != "" ? jeu : x.Jeu) + (x.Reglage != "" ? " · " + x.Reglage : ""));
                Marquer(b, x.Base == mortChoisie, Studio.Violet);
                choix.Children.Add(b);
            }
            zoneMort.Children.Add(choix);
            if (erreurMort != "") { zoneMort.Children.Add(Studio.T(Langue.T(erreurMort), 13, Studio.Ambre)); zoneMort.Children.Add(new WrapPanel { Children = { BoutonEffacerMort() } }); return; }
            if (analyseMort == null) { zoneMort.Children.Add(Studio.T(Langue.T("Lecture en cours…"), 13, Studio.Discret)); return; }
            string detail; Color couleur; string titre = TexteMort(analyseMort, out detail, out couleur);
            zoneMort.Children.Add(Studio.T(titre, 20, couleur, true, Studio.Titre));
            zoneMort.Children.Add(Studio.T(detail, 13, Studio.Texte));
            string autre = TexteAutreCote(analyseMort);
            if (autre != "") zoneMort.Children.Add(Studio.T(autre, 13, Studio.Texte));
            string voies = TexteVoies(morts.FirstOrDefault(x => x.Base == mortChoisie));
            if (voies != "") zoneMort.Children.Add(Studio.T(voies, 13, Studio.Discret));
            friseMort = new FriseMort5();
            friseMort.Montrer(analyseMort, departMort);
            friseMort.Choisi += s => { departMort = s; if (lectureMort != 0) JouerMort(lectureMort); };
            AutomationProperties.SetName(friseMort, Langue.T(analyseMort.ArriereConnu ? "Les dernières secondes : gauche en haut, droite au milieu, derrière en bas" : "Les dernières secondes : gauche en haut, droite en bas"));
            ToolTip.SetTip(friseMort, Langue.T("Clique pour choisir d'où part la réécoute."));
            zoneMort.Children.Add(friseMort);
            bMortSans = Studio.Bouton("▶ " + Langue.T("Sans Velox"), false, () => JouerMort(1));
            bMortAvec = BoutonE("▶ " + Langue.T("Avec Velox"), () => JouerMort(2));
            bMortStop = Studio.Bouton(Langue.T("Arrêter"), false, ArreterMort);
            zoneMort.Children.Add(new WrapPanel { Children = { bMortSans, bMortAvec, bMortStop, BoutonEffacerMort() } });
            MarquerMort();
            AjouterSon3DMort(morts.FirstOrDefault(x => x.Base == mortChoisie));
            zoneMort.Children.Add(Studio.T(Langue.T(analyseMort.ArriereConnu ? "Velox reconnaît la gauche, la droite et derrière. Devant, il ne dit rien : tes propres tirs et tes pas en viennent aussi."
                : "Sur cette mort, Velox distingue la gauche de la droite, pas devant de derrière : il faut un jeu en 5.1 ou 7.1 et une mort gardée depuis la 5.37.") + " " + Langue.F("Les deux sont joués au même volume. Un coéquipier qui tire compte aussi. Tout reste sur ton PC : les {0} dernières morts, puis les plus anciennes s'effacent.", ReecouteMort.Max), 12, Studio.Faible));
        }

        /// <summary>Le son 3D de cette mort : ce qui jouait vraiment, et la même mort avec chaque choix si ses voies sont gardées.</summary>
        private void AjouterSon3DMort(MortGardee x)
        {
            string dit = TexteSon3DMort(x);
            if (dit != "") zoneMort.Children.Add(Studio.T(dit, 13, x.Son3D > 0 ? Studio.Vert : Studio.Discret));
            if (x == null || !x.VoiesGardees) return;
            zoneMort.Children.Add(Studio.T(Langue.T("Compare sur cette mort (ton réglage de jeu ne change pas) :"), 13, Studio.Texte));
            int vu = profilMort >= 0 ? profilMort : Math.Max(0, x.Son3D);
            zoneMort.Children.Add(new WrapPanel { Children = { Segment(Enumerable.Range(0, Son3D.Noms.Length).Select(p => Tuple.Create(Son3D.Noms[p], p == vu, (Action)(() => EcouterSon3DMort(p)), "")).ToArray()) } });
            if (calculMort) zoneMort.Children.Add(Studio.T(Langue.T("Préparation du son…"), 12.5, Studio.Discret));
        }

        internal static string TexteSon3DMort(MortGardee x)
        {
            if (x == null || x.Son3D < 0) return "";
            return x.Son3D == 0 ? Langue.T("Le son 3D n'agissait pas pendant cette mort.") : Langue.F("Le son 3D agissait bien pendant cette mort : {0}.", Langue.T(Son3D.Noms[Math.Min(x.Son3D, Son3D.Dernier)]));
        }

        /// <summary>Recalcule « Avec Velox » avec ce son 3D, puis le joue.</summary>
        private void EcouterSon3DMort(int profil)
        {
            if (exemple || analyseMort == null || sonMortSans == null || calculMort) return;
            ArreterMort();
            string nom = mortChoisie; int gen = generationMort; var sans = sonMortSans;
            calculMort = true; profilMort = profil; MajMort(Releve ?? new ReleveAudioJeu());
            Task.Run(() =>
            {
                int fe, canaux; var v = ReecouteMort.LireWavVoies(ReecouteMort.CheminVoies(nom), out fe, out canaux);
                var a = ReecouteMort.AvecSon3D(v, canaux, fe, profil);
                float ks, ka; ReecouteMort.MemeVolume(sans, a, out ks, out ka);
                return Tuple.Create(a, ks, ka);
            }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                calculMort = false;
                if (gen != generationMort) { signatureMort = null; return; }   // autre mort, ou page fermée
                if (t.IsFaulted)
                {
                    JournalDemarrage.Erreur("réécouter ma mort (son 3D)", t.Exception.InnerException ?? t.Exception);
                    profilMort = -1; F.Statut(Langue.T("Cette mort ne peut plus être comparée : ses voies ont été effacées."), true);
                }
                else { sonMortAvec = t.Result.Item1; kMortSans = t.Result.Item2; kMortAvec = t.Result.Item3; }
                MajMort(Releve ?? new ReleveAudioJeu());
                if (!t.IsFaulted) JouerMort(2);
            }));
        }

        private Border BoutonEffacerMort() { return Studio.Bouton(Langue.T("Effacer cette mort"), false, EffacerMort); }

        /// <summary>5.1 ou 7.1 : ce que le jeu a vraiment envoyé autour du joueur pendant ces secondes. "" en stéréo.</summary>
        internal static string TexteVoies(MortGardee m)
        {
            if (m == null || m.AutourDuJoueur == null) return "";
            string nom = m.Voies.Length == 8 ? "7.1" : "5.1";
            return m.AutourDuJoueur == true ? Langue.F("{0} : ton jeu a bien envoyé du son sur les côtés ou derrière toi.", nom)
                : Langue.F("{0} : ton jeu n'a rien envoyé sur les côtés ni derrière. Regarde son réglage audio (mode casque ou stéréo).", nom);
        }

        /// <summary>Un son net venait de derrière, et le plus fort venait d'un autre côté : les deux sont dits. "" sinon.</summary>
        internal static string TexteAutreCote(AnalyseMort a)
        {
            if (!a.Derriere || (a.Verdict != -1 && a.Verdict != 1) || a.Verdict == a.CoteDerriere) return "";
            return Langue.T(a.Verdict < 0 ? "Le son le plus fort sur un côté venait de la gauche." : "Le son le plus fort sur un côté venait de la droite.");
        }

        /// <summary>Ce que Velox dit de cette mort : seulement ce qui s'entend (un côté, les deux, ou rien de net).</summary>
        internal static string TexteMort(AnalyseMort a, out string detail, out Color couleur)
        {
            string avant = Langue.T(a.SilenceVu ? "ta mort" : "la touche");
            if (a.Derriere)
            {
                couleur = FriseMort5.CouleurDerriere;
                detail = Langue.F("Le premier son net derrière toi arrive {0} s avant {1}.", a.DerriereAvant.ToString("0.0", Langue.Culture), avant);
                return Langue.T(a.CoteDerriere < 0 ? "Juste avant, un son venait de derrière toi, à gauche." : a.CoteDerriere > 0 ? "Juste avant, un son venait de derrière toi, à droite." : "Juste avant, un son venait de derrière toi.");
            }
            if (a.Verdict == -1 || a.Verdict == 1)
            {
                couleur = a.Verdict < 0 ? FriseMort5.CouleurGauche : FriseMort5.CouleurDroite;
                detail = Langue.F("Le premier son net de ce côté arrive {0} s avant {1}.", a.PremierAvant.ToString("0.0", Langue.Culture), avant);
                return Langue.T(a.Verdict < 0 ? "Juste avant, ça venait de la gauche." : "Juste avant, ça venait de la droite.");
            }
            couleur = Studio.Texte;
            if (a.Verdict == 2)
            {
                detail = Langue.F("Dans les {0} s avant {1}, aucun côté ne domine.", ((int)ReecouteMort.VerdictS).ToString(CultureInfo.InvariantCulture), avant);
                return Langue.T("Juste avant, ça venait des deux côtés.");
            }
            detail = Langue.T(a.ArriereConnu ? "Derrière toi non plus : le danger était devant toi, couvert par tes propres tirs, ou il n'a pas fait de bruit."
                : "Le danger était devant toi, derrière toi, ou il n'a pas fait de bruit.");
            return Langue.T("Rien de net sur un côté.");
        }

        // ------------------------------------------------------------------ choisir, charger

        private void ChoisirMort(string nom)
        {
            if (nom == mortChoisie) return;
            ArreterMort();
            mortChoisie = nom; MajMort(Releve ?? new ReleveAudioJeu());
        }

        private void ChargerMort(MortGardee x)
        {
            mortChargee = x.Base; profilMort = -1; sonMortSans = sonMortAvec = null; analyseMort = null; erreurMort = "";
            if (exemple) { analyseMort = ExempleAnalyseMort; departMort = analyseMort == null ? 0 : Math.Max(0, analyseMort.Fin - AvantMortS); return; }
            int gen = ++generationMort;
            Task.Run(() =>
            {
                int fe, fe2; var s = ReecouteMort.LireWav(ReecouteMort.Chemin(x.Base, false), out fe); var a = ReecouteMort.LireWav(ReecouteMort.Chemin(x.Base, true), out fe2);
                float ks, ka; ReecouteMort.MemeVolume(s, a, out ks, out ka);
                return Tuple.Create(s, a, fe, ks, ka, ReecouteMort.Analyser(s, fe, x.Touche, x.Autour, x.Voies.Length));
            }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (gen != generationMort) return;   // une autre mort choisie entre-temps, ou page fermée
                if (t.IsFaulted) { erreurMort = "Cette mort est illisible : tu peux l'effacer."; JournalDemarrage.Erreur("réécouter ma mort", t.Exception.InnerException ?? t.Exception); }
                else
                {
                    var r = t.Result;
                    sonMortSans = r.Item1; sonMortAvec = r.Item2; feMort = r.Item3; kMortSans = r.Item4; kMortAvec = r.Item5; analyseMort = r.Item6;
                    departMort = Math.Max(0, analyseMort.Fin - AvantMortS);
                }
                MajMort(Releve ?? new ReleveAudioJeu());
            }));
        }

        // ------------------------------------------------------------------ écouter

        private void JouerMort(int quoi)
        {
            if (exemple || analyseMort == null || sonMortSans == null) return;
            if (!OperatingSystem.IsWindows()) { F.Statut(Langue.T("Windows uniquement."), true); return; }
            var son = quoi == 1 ? sonMortSans : sonMortAvec; float k = quoi == 1 ? kMortSans : kMortAvec;
            // jusqu'à une seconde après la mort : la suite n'apprend rien
            var bout = Extrait(son, feMort, departMort, Math.Min(analyseMort.Duree, analyseMort.Fin + 1), k);
            if (bout.Length == 0) return;
            ArreterTests();   // un test d'écoute en cours s'arrête proprement (égaliseur remis)
            double depart = departMort;
            int gen = ++generationLecture;
            System.Threading.Interlocked.Exchange(ref debutLectureMort, 0);
            JouerTest(bout, 2, t => { if (gen == generationLecture) System.Threading.Interlocked.Exchange(ref debutLectureMort, t); }, () => { if (gen == generationLecture) FinirLectureMort(); }, feMort);
            lectureMort = quoi; MarquerMort();
            if (minuterieMort == null)
            {
                minuterieMort = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };   // 30 et non 33 : pas de 15,6 ms
                minuterieMort.Tick += (o, e) =>
                {
                    long d = System.Threading.Interlocked.Read(ref debutLectureMort);
                    if (lectureTest == null) { FinirLectureMort(); return; }   // un test d'écoute a été lancé puis arrêté
                    if (friseMort != null) friseMort.Lire(d == 0 ? -1 : departLecture + (Environment.TickCount64 - d) / 1000.0);
                };
            }
            departLecture = depart;
            minuterieMort.Start();
        }

        private double departLecture; private volatile int generationLecture;

        /// <summary>Un morceau du son (secondes), au volume demandé, avec 10 ms de fondu aux deux bouts (pas de claquement).</summary>
        internal static float[] Extrait(float[] son, int fe, double debut, double fin, float gain)
        {
            int total = son.Length / 2, a = Math.Max(0, Math.Min(total, (int)(debut * fe))), b = Math.Max(a, Math.Min(total, (int)(fin * fe))), n = b - a, f = Math.Max(1, Math.Min(n / 2, fe / 100));
            var r = new float[2 * n];
            for (int i = 0; i < n; i++)
            {
                float k = gain * Math.Min(1f, Math.Min(i, n - 1 - i) / (float)f);
                r[2 * i] = son[2 * (a + i)] * k; r[2 * i + 1] = son[2 * (a + i) + 1] * k;
            }
            return r;
        }

        private void ArreterMort()
        {
            if (lectureMort == 0) return;
            ArreterTest(); FinirLectureMort();
        }

        private void FinirLectureMort()
        {
            generationLecture++; lectureMort = 0;
            if (minuterieMort != null) minuterieMort.Stop();
            if (friseMort != null) friseMort.Lire(-1);
            MarquerMort();
        }

        private void MarquerMort()
        {
            if (bMortSans == null) return;
            bMortSans.BorderBrush = Studio.P(lectureMort == 1 ? Studio.Texte : Studio.Bord);
            bMortAvec.BorderBrush = Studio.P(Studio.Texte, lectureMort == 2 ? 255 : 0);
            bMortStop.IsVisible = lectureMort != 0;
        }

        /// <summary>La page se ferme : lecture arrêtée, sons rendus.</summary>
        private void FermerMort()
        {
            ArreterMort();
            generationMort++; sonMortSans = sonMortAvec = null; analyseMort = null; mortChargee = ""; signatureMort = null;
        }

        // ------------------------------------------------------------------ régler, effacer

        private void ReglerMort(bool? actif, int? touche)
        {
            if (exemple) return;
            if (simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            try
            {
                var m = MoteurSon.LirePourModifier();
                if (actif.HasValue) m.Mort = actif.Value;
                if (touche.HasValue) m.ToucheMort = touche.Value;
                MoteurSon.Ecrire(m);
                if (Releve != null) Releve.Moteur = m;
                MajMort(Releve ?? new ReleveAudioJeu());
            }
            catch (Exception ex) { F.Statut(Langue.T(ex.Message), true); }
        }

        private void EffacerMort()
        {
            if (exemple || mortChoisie == "") return;
            if (simulation) { F.Statut(Langue.T("Simulation : rien n'est modifié."), true); return; }
            string nom = mortChoisie;
            ArreterMort();
            if (!ReecouteMort.Effacer(nom)) { F.Statut(Langue.T("Cette mort n'a pas pu être effacée : réessaie dans un instant."), true); return; }
            if (Releve != null) Releve.Morts = Releve.Morts.Where(x => x.Base != nom).ToList();
            MajMort(Releve ?? new ReleveAudioJeu());
        }
    }
}
