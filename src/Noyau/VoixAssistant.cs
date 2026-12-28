// Velox 6.0 - « Velox te parle » : le chef d'orchestre. Touche maintenue (ou nom entendu) → micro → texte → action → réponse
// dite et affichée. Tout se passe hors du fil de l'interface ; l'affichage suit l'événement « Change ».
// La touche est seulement lue (GetAsyncKeyState), comme pour « Réécouter ma mort » : elle n'est pas prise au jeu, rien n'est
// envoyé au jeu, rien n'est lu dans sa mémoire.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace NettoyagePC
{
    /// <summary>Réglages de la voix (Documents\Velox\voix.json).</summary>
    internal sealed class ReglagesVoix
    {
        public const string Coupe = "coupe", ParTouche = "touche", ParNom = "nom";
        /// <summary>Coupée tant que la personne ne l'a pas allumée : le micro n'est jamais ouvert sans son accord.</summary>
        public string Mode = Coupe;
        public int Touche = ToucheDeBase;
        public bool Grave;
        /// <summary>Volume de la voix, 0 à 100 ; 0 : réponses écrites seulement.</summary>
        public int Volume = 70;

        public const int ToucheDeBase = 0x72;   // F3
        /// <summary>Touches proposées : code de Windows et nom. Ni F8 à F11 (marqueurs et « Réécouter ma mort »), ni F12 (captures).</summary>
        public static readonly KeyValuePair<int, string>[] Touches =
        {
            new KeyValuePair<int, string>(0x70, "F1"), new KeyValuePair<int, string>(0x71, "F2"), new KeyValuePair<int, string>(0x72, "F3"), new KeyValuePair<int, string>(0x73, "F4"),
            new KeyValuePair<int, string>(0x74, "F5"), new KeyValuePair<int, string>(0x75, "F6"), new KeyValuePair<int, string>(0x76, "F7"),
            new KeyValuePair<int, string>(0x05, "Souris 4"), new KeyValuePair<int, string>(0x06, "Souris 5")
        };
        public static string NomTouche(int vk) { return Langue.T(Touches.Where(t => t.Key == vk).Select(t => t.Value).FirstOrDefault() ?? "F3"); }

        private static string Fichier { get { return Chemins.Fichier("voix.json"); } }

        public static ReglagesVoix Lire()
        {
            try { return Depuis(Json.LireFichier(Fichier) as Dictionary<string, object>); } catch { return new ReglagesVoix(); }
        }

        internal static ReglagesVoix Depuis(Dictionary<string, object> d)
        {
            var r = new ReglagesVoix();
            if (d == null) return r;
            string m = Json.Texte(d, "Mode"); if (m == ParTouche || m == ParNom) r.Mode = m;
            int t = (int)Json.Long(d, "Touche"); if (Touches.Any(x => x.Key == t)) r.Touche = t;
            r.Grave = Json.Bool(d, "Grave");
            if (d.ContainsKey("Volume")) r.Volume = (int)Math.Max(0, Math.Min(100, Json.Long(d, "Volume")));
            return r;
        }

        internal Dictionary<string, object> VersJson() { return new Dictionary<string, object> { { "Mode", Mode }, { "Touche", Touche }, { "Grave", Grave }, { "Volume", Volume } }; }

        public void Ecrire()
        {
            try { Chemins.CreerDonnees(); FichierSur.EcrireInterface(Fichier, Json.Ecrire(VersJson())); }
            catch (Exception ex) { JournalDemarrage.Erreur("réglages de la voix", ex); }
        }
    }

    internal enum EtatVoix { Coupe, Pret, Ecoute, Reflechit, Parle }

    internal sealed class VoixAssistant : IDisposable
    {
        private const int EcouteMaxMs = 10000, SuiteMs = 7000, Images = VoixReconnaissance.Frequence;

        private readonly ReglagesVoix reglages;
        private readonly VoixActions actions;
        private readonly VoixReconnaissance reconnaissance;
        private readonly VoixParole parole;
        private readonly Thread fil;
        private readonly AutoResetEvent travail = new AutoResetEvent(false);
        private readonly Queue<Entendu> phrases = new Queue<Entendu>();
        private readonly IMondeVoix monde;
        private volatile bool fini, parleEnCours;
        private int tour;

        /// <summary>État, phrase entendue (« » si aucune) et réponse. Appelé sur un fil à part.</summary>
        public event Action<EtatVoix, string, ReponseVoix> Change;
        /// <summary>Niveaux du micro, puis de la voix de Velox (animation).</summary>
        public readonly SonVoix Son = new SonVoix();

        public VoixAssistant(ReglagesVoix r, IMondeVoix monde, string langue)
        {
            reglages = r;
            this.monde = monde;
            actions = new VoixActions(monde);
            // « dire Velox » : chaque phrase est écoutée, le modèle reste chargé
            reconnaissance = new VoixReconnaissance(VoixInstallation.Dossier(VoixInstallation.Ecoute), langue, r.Mode == ReglagesVoix.ParNom ? 0 : 5);
            var voix = r.Grave ? VoixInstallation.Grave : VoixInstallation.Claire;
            bool piper = langue == "fr" && VoixInstallation.Present(VoixInstallation.Piper) && VoixInstallation.Present(voix);
            parole = new VoixParole(piper ? voix : null, langue);
            fil = new Thread(() =>
            {
                try { if (reglages.Mode == ReglagesVoix.ParNom) SurNom(); else SurTouche(); }
                catch (Exception ex) { JournalDemarrage.Erreur("voix", ex); Dire(EtatVoix.Coupe, "", null); }
            }) { IsBackground = true, Name = "Velox voix" };
        }

        public void Demarrer()
        {
            fil.Start(); Dire(EtatVoix.Pret, "", null);
            // une seule fois : le son des réponses courantes est ensuite sur le disque
            if (reglages.Volume > 0) Task.Run(() => { for (int i = 0; i < 80 && !fini; i++) Thread.Sleep(250); if (!fini) parole.Garder(VoixActions.Courantes()); });
        }

        private void Dire(EtatVoix e, string phrase, ReponseVoix r) { var c = Change; if (c != null) try { c(e, phrase, r); } catch (Exception ex) { JournalDemarrage.Erreur("voix (affichage)", ex); } }

        // ---------------------------------------------------------------- touche maintenue

        private void SurTouche()
        {
            bool avant = Enfoncee();   // déjà enfoncée à l'ouverture : on attend qu'elle soit relâchée
            while (!fini)
            {
                bool e = Enfoncee();
                // avec Alt, c'est un raccourci (Ctrl+Alt+F6 et F7 de Pas boostés, Alt+F4), pas une question
                if (e && !avant && (GetAsyncKeyState(VK_MENU) & 0x8000) == 0)
                    try { Ecouter(); }
                    catch (Exception ex) { JournalDemarrage.Erreur("voix (écoute)", ex); Son.Vider(); Dire(EtatVoix.Pret, "", null); }   // une panne passagère ne rend pas Velox sourd
                avant = Enfoncee();
                Thread.Sleep(20);
            }
        }

        private bool Enfoncee() { return Natif.EstWindows && (GetAsyncKeyState(reglages.Touche) & 0x8000) != 0; }

        private void Ecouter()
        {
            Interlocked.Increment(ref tour); parleEnCours = false;
            parole.Arreter();   // la touche coupe aussi la parole à Velox
            Son.Vider();
            var son = new List<float[]>();
            var ecoute = new EcouteAnticipee();
            Task<string> avance = null;
            bool enCours = true;
            var micro = new VoixMicro(m =>
            {
                Son.Micro(m);
                lock (son)
                {
                    if (!enCours) return;
                    son.Add(m);
                    if (!ecoute.Ajouter(DecoupeurVoix.Niveau(m))) return;
                    // la personne s'est tue : sa phrase est comprise pendant qu'elle lâche la touche
                    var tout = DecoupeurVoix.Coller(son);
                    var t = avance = Task.Run(() => reconnaissance.Transcrire(tout));
                    t.ContinueWith(x => { bool ici; lock (son) ici = enCours; if (ici && x.Result != "") Dire(EtatVoix.Ecoute, x.Result, null); }, TaskContinuationOptions.OnlyOnRanToCompletion);
                }
            });
            string err = micro.Ouvrir();
            if (err != "") { micro.Dispose(); Repondre("", new ReponseVoix { Texte = Langue.T(err), Echec = true }); return; }
            // pendant qu'elle parle, tout ce que la réponse demandera se prépare
            reconnaissance.Prechauffer(); parole.Prechauffer(); monde.Preparer();
            Dire(EtatVoix.Ecoute, "", null);
            long debut = Environment.TickCount64;
            while (!fini && Enfoncee() && Environment.TickCount64 - debut < EcouteMaxMs) Thread.Sleep(15);
            long lachee = Environment.TickCount64;
            // la fin du dernier mot, seulement s'il n'est pas déjà fini
            while (Environment.TickCount64 - lachee < 200) { lock (son) if (ecoute.Calme) break; Thread.Sleep(15); }
            float[] entier; Task<string> pret;
            lock (son) { enCours = false; entier = DecoupeurVoix.Coller(son); pret = ecoute.AJour ? avance : null; }
            Task.Run(() => micro.Dispose());   // Windows met parfois du temps à fermer le micro
            Son.Vider();
            // appui bref (moins d'une demi-seconde) : une touche effleurée, pas une question
            if (fini || entier.Length < Images / 2 + Images / 5) { Dire(EtatVoix.Pret, "", null); return; }
            Dire(EtatVoix.Reflechit, "", null);
            if (son.Max(m => DecoupeurVoix.Niveau(m)) < 0.002) { Repondre("", new ReponseVoix { Texte = Langue.T("Ton micro ne m'envoie aucun son. Vérifie qu'il n'est pas coupé et que Windows l'autorise."), Echec = true }); return; }
            string texte = null;
            if (pret != null) try { texte = pret.Result; } catch { }   // refait juste après, avec le vrai message si ça rate encore
            if (texte == null) texte = Transcrire(entier, true);
            if (texte != null) Traiter(texte);
        }

        // ---------------------------------------------------------------- « dire Velox »

        private const int MicroMuetMs = 4000;   // un micro ouvert envoie un morceau toutes les 50 ms, même en silence
        private struct Entendu { public float[] Son; public int Numero, Parle; public bool Finie; }

        private void SurNom()
        {
            var d = new DecoupeurVoix();
            long suiteJusqua = 0; bool nomSeul = false;
            VoixMicro micro = null; long dernierSon = 0; bool prevenu = false;
            reconnaissance.Prechauffer();
            int traitee = 0, connueNumero = 0, connueParle = 0; string connue = null;
            try
            {
                while (!fini)
                {
                    // micro débranché ou endormi : Windows ne prévient pas, il n'envoie simplement plus rien
                    if (micro != null && Environment.TickCount64 - Interlocked.Read(ref dernierSon) > MicroMuetMs) { micro.Dispose(); micro = null; d.Vider(); }
                    if (micro == null)
                    {
                        Interlocked.Exchange(ref dernierSon, Environment.TickCount64);
                        micro = new VoixMicro(m =>
                        {
                            Interlocked.Exchange(ref dernierSon, Environment.TickCount64);
                            if (parleEnCours) { d.Vider(); return; }   // Velox ne s'écoute pas parler (enceintes)
                            var p = d.Ajouter(m);
                            bool pause = p == null && d.EnPause;
                            if (p == null && !pause) return;
                            lock (phrases) { if (phrases.Count < (pause ? 1 : 3)) phrases.Enqueue(new Entendu { Son = p ?? d.JusquIci(), Numero = d.Numero, Parle = d.Parle, Finie = !pause }); }
                            travail.Set();
                        });
                        string err = micro.Ouvrir();
                        if (err != "")
                        {
                            micro.Dispose(); micro = null;
                            // dit une seule fois : pas un message par-dessus le jeu toutes les 10 s
                            Dire(EtatVoix.Coupe, "", prevenu ? null : new ReponseVoix { Texte = Langue.T(err), Echec = true });
                            prevenu = true;
                            for (int i = 0; i < 100 && !fini; i++) Thread.Sleep(100);   // micro débranché : nouvel essai toutes les 10 s
                            continue;
                        }
                        prevenu = false;
                        Dire(EtatVoix.Pret, "", null);
                    }
                    travail.WaitOne(500);
                    Entendu e; bool un = false;
                    lock (phrases) { un = phrases.Count > 0; e = un ? phrases.Dequeue() : default(Entendu); if (phrases.Count > 0) travail.Set(); }
                    if (!un || e.Numero == traitee) continue;
                    bool suite = Environment.TickCount64 < suiteJusqua;
                    // déjà comprise pendant la pause, et rien n'a été dit depuis
                    string texte = e.Numero == connueNumero && e.Parle == connueParle ? connue : Transcrire(e.Son, suite && nomSeul);
                    connue = texte; connueNumero = e.Numero; connueParle = e.Parle;
                    if (texte == null) continue;
                    string reste; bool nom = VoixCommandes.Appelle(texte, out reste);
                    bool pourVelox = nom || (suite && (nomSeul || VoixCommandes.SuiteSansNom(texte)));
                    if (!pourVelox) { if (e.Finie) suiteJusqua = 0; continue; }   // une conversation : ni affichée, ni gardée
                    // simple pause : Velox ne répond que si la phrase veut déjà dire quelque chose, sinon il attend la fin
                    if (!e.Finie) { var s = VoixCommandes.Comprendre(texte); if (s == IntentionVoix.Inconnu || s == IntentionVoix.Bonjour) continue; }
                    traitee = e.Numero;
                    Traiter(texte);
                    nomSeul = nom && reste == "";
                    suiteJusqua = Environment.TickCount64 + SuiteMs;
                }
            }
            finally { if (micro != null) micro.Dispose(); }
        }

        // ---------------------------------------------------------------- commun

        /// <summary>Texte de ce son ; null si la reconnaissance ne marche pas (dit à la personne si « prevenir »).</summary>
        private string Transcrire(float[] son, bool prevenir)
        {
            try { return reconnaissance.Transcrire(son); }
            catch (Exception ex)
            {
                JournalDemarrage.Erreur("voix (reconnaissance)", ex);
                if (prevenir) Repondre("", new ReponseVoix { Texte = Langue.T("La reconnaissance de la voix ne marche pas. Ouvre « Velox te parle » dans l'Aide pour la réinstaller."), Echec = true });
                return null;
            }
        }

        private void Traiter(string texte)
        {
            if (texte == "") { Repondre("", new ReponseVoix { Texte = Langue.T("Je n'ai rien entendu. Garde la touche enfoncée pendant que tu parles."), Echec = true }); return; }
            Dire(EtatVoix.Reflechit, texte, null);
            Repondre(texte, actions.Repondre(texte));
        }

        private void Repondre(string phrase, ReponseVoix r)
        {
            Son.Vider();
            Dire(EtatVoix.Parle, phrase, r);
            if (!r.Muette && reglages.Volume > 0 && !fini)
            {
                int moi = Interlocked.Increment(ref tour);   // pris ici : un appui survenu avant que la parole démarre l'annule aussi
                if (reglages.Mode == ReglagesVoix.ParNom) Parler(r.Texte, moi);
                // touche : la parole tourne à part, un nouvel appui la coupe aussitôt
                else { ThreadPool.QueueUserWorkItem(_ => { if (Parler(r.Texte, moi) && !fini) Dire(EtatVoix.Pret, "", null); }); return; }
            }
            Dire(EtatVoix.Pret, "", null);
        }

        /// <summary>Vrai si Velox a parlé jusqu'au bout sans qu'une autre réponse commence.</summary>
        private bool Parler(string texte, int moi)
        {
            if (Volatile.Read(ref tour) != moi) return false;
            parleEnCours = true;
            try
            {
                string err = parole.Dire(texte, reglages.Volume, (niveaux, de, a) => { if (Volatile.Read(ref tour) == moi) Son.Parole(niveaux, de, a, Environment.TickCount64); });
                if (err != "") JournalDemarrage.Noter("voix : " + err);
            }
            finally { if (Volatile.Read(ref tour) == moi) parleEnCours = false; }
            return Volatile.Read(ref tour) == moi;
        }

        /// <summary>« Essayer la voix » de la page Voix.</summary>
        public void Montrer(string phrase, ReponseVoix r) { ThreadPool.QueueUserWorkItem(_ => Repondre(phrase, r)); }

        /// <summary>Phrase écrite au lieu d'être dite (essai depuis la page Voix) : même chemin, même réponse.</summary>
        public ReponseVoix Demander(string phrase) { return actions.Repondre(phrase); }

        public void Dispose()
        {
            fini = true; travail.Set();
            parole.Arreter();
            if (fil.IsAlive) fil.Join(3000);
            parole.Dispose(); reconnaissance.Dispose();
        }

        private const int VK_MENU = 0x12;
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    }
}
