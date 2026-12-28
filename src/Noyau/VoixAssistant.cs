// Velox 6.0 - « Velox te parle » : le chef d'orchestre. Touche maintenue (ou nom entendu) → micro → texte → action → réponse
// dite et affichée. Tout se passe hors du fil de l'interface ; l'affichage suit l'événement « Change ».
// La touche est seulement lue (GetAsyncKeyState), comme pour « Réécouter ma mort » : elle n'est pas prise au jeu, rien n'est
// envoyé au jeu, rien n'est lu dans sa mémoire.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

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
        private const int EcouteMaxMs = 10000, SuiteMs = 6000, Images = VoixReconnaissance.Frequence;

        private readonly ReglagesVoix reglages;
        private readonly VoixActions actions;
        private readonly VoixReconnaissance reconnaissance;
        private readonly VoixParole parole;
        private readonly Thread fil;
        private readonly AutoResetEvent travail = new AutoResetEvent(false);
        private readonly Queue<float[]> phrases = new Queue<float[]>();
        private volatile bool fini, parleEnCours;

        /// <summary>État, phrase entendue (« » si aucune) et réponse. Appelé sur un fil à part.</summary>
        public event Action<EtatVoix, string, ReponseVoix> Change;
        /// <summary>Niveau du micro ou de la voix, de 0 à 1 (animation).</summary>
        public volatile float Niveau;

        public VoixAssistant(ReglagesVoix r, IMondeVoix monde, string langue)
        {
            reglages = r;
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

        public void Demarrer() { fil.Start(); Dire(EtatVoix.Pret, "", null); }

        private void Dire(EtatVoix e, string phrase, ReponseVoix r) { var c = Change; if (c != null) try { c(e, phrase, r); } catch (Exception ex) { JournalDemarrage.Erreur("voix (affichage)", ex); } }

        // ---------------------------------------------------------------- touche maintenue

        private void SurTouche()
        {
            bool avant = Enfoncee();   // déjà enfoncée à l'ouverture : on attend qu'elle soit relâchée
            while (!fini)
            {
                bool e = Enfoncee();
                if (e && !avant) Ecouter();
                avant = Enfoncee();
                Thread.Sleep(20);
            }
        }

        private bool Enfoncee() { return Natif.EstWindows && (GetAsyncKeyState(reglages.Touche) & 0x8000) != 0; }

        private void Ecouter()
        {
            parole.Arreter();   // la touche coupe aussi la parole à Velox
            var son = new List<float[]>();
            using (var micro = new VoixMicro(m => { lock (son) son.Add(m); Niveau = (float)Math.Min(1, DecoupeurVoix.Niveau(m) * 8); }))
            {
                string err = micro.Ouvrir();
                if (err != "") { Repondre("", new ReponseVoix { Texte = Langue.T(err), Echec = true }); return; }
                reconnaissance.Prechauffer();
                Dire(EtatVoix.Ecoute, "", null);
                long debut = Environment.TickCount64;
                while (!fini && Enfoncee() && Environment.TickCount64 - debut < EcouteMaxMs) Thread.Sleep(15);
                Thread.Sleep(200);   // la fin du dernier mot
            }
            Niveau = 0;
            float[] tout; lock (son) tout = DecoupeurVoix.Coller(son);
            // appui bref (moins d'une demi-seconde) : une touche effleurée, pas une question
            if (fini || tout.Length < Images / 2 + Images / 5) { Dire(EtatVoix.Pret, "", null); return; }
            Dire(EtatVoix.Reflechit, "", null);
            if (son.Max(m => DecoupeurVoix.Niveau(m)) < 0.002) { Repondre("", new ReponseVoix { Texte = Langue.T("Ton micro ne m'envoie aucun son. Vérifie qu'il n'est pas coupé et que Windows l'autorise."), Echec = true }); return; }
            Traiter(tout, true);
        }

        // ---------------------------------------------------------------- « dire Velox »

        private void SurNom()
        {
            var d = new DecoupeurVoix();
            long suiteJusqua = 0;
            VoixMicro micro = null;
            reconnaissance.Prechauffer();
            try
            {
                while (!fini)
                {
                    if (micro == null)
                    {
                        micro = new VoixMicro(m =>
                        {
                            if (parleEnCours) { d.Vider(); return; }   // Velox ne s'écoute pas parler (enceintes)
                            var p = d.Ajouter(m);
                            Niveau = d.EnPhrase ? (float)Math.Min(1, DecoupeurVoix.Niveau(m) * 8) : 0;
                            if (p != null) { lock (phrases) { if (phrases.Count < 3) phrases.Enqueue(p); } travail.Set(); }
                        });
                        string err = micro.Ouvrir();
                        if (err != "")
                        {
                            micro.Dispose(); micro = null;
                            Dire(EtatVoix.Coupe, "", new ReponseVoix { Texte = Langue.T(err), Echec = true });
                            for (int i = 0; i < 100 && !fini; i++) Thread.Sleep(100);   // micro débranché : nouvel essai toutes les 10 s
                            continue;
                        }
                        Dire(EtatVoix.Pret, "", null);
                    }
                    travail.WaitOne(500);
                    float[] son = null;
                    lock (phrases) if (phrases.Count > 0) son = phrases.Dequeue();
                    if (son == null) continue;
                    if (Traiter(son, Environment.TickCount64 < suiteJusqua)) suiteJusqua = Environment.TickCount64 + SuiteMs;
                    else suiteJusqua = 0;
                    lock (phrases) if (phrases.Count > 0) travail.Set();
                }
            }
            finally { if (micro != null) micro.Dispose(); }
        }

        // ---------------------------------------------------------------- commun

        /// <summary>Comprend et répond. « pourVelox » : la phrase lui est adressée d'office (touche, ou juste après son nom).
        /// Renvoie vrai si la personne a dit seulement « Velox » : la phrase suivante est pour lui.</summary>
        private bool Traiter(float[] son, bool pourVelox)
        {
            string texte;
            try { texte = reconnaissance.Transcrire(son); }
            catch (Exception ex)
            {
                JournalDemarrage.Erreur("voix (reconnaissance)", ex);
                if (pourVelox) Repondre("", new ReponseVoix { Texte = Langue.T("La reconnaissance de la voix ne marche pas. Ouvre « Velox te parle » dans l'Aide pour la réinstaller."), Echec = true });
                return false;
            }
            string reste; bool nom = VoixCommandes.Appelle(texte, out reste);
            if (!nom && !pourVelox) return false;   // une conversation : ni affichée, ni gardée
            if (texte == "") { Repondre("", new ReponseVoix { Texte = Langue.T("Je n'ai rien entendu. Garde la touche enfoncée pendant que tu parles."), Echec = true }); return false; }
            Dire(EtatVoix.Reflechit, texte, null);
            Repondre(texte, actions.Repondre(texte));
            return nom && reste == "";
        }

        private void Repondre(string phrase, ReponseVoix r)
        {
            Dire(EtatVoix.Parle, phrase, r);
            if (!r.Muette && reglages.Volume > 0 && !fini)
            {
                if (reglages.Mode == ReglagesVoix.ParNom) Parler(r.Texte);
                // touche : la parole tourne à part, un nouvel appui la coupe aussitôt
                else { ThreadPool.QueueUserWorkItem(_ => { Parler(r.Texte); if (!parleEnCours && !fini) Dire(EtatVoix.Pret, "", null); }); return; }
            }
            Dire(EtatVoix.Pret, "", null);
        }

        private void Parler(string texte)
        {
            parleEnCours = true;
            try { string err = parole.Dire(texte, reglages.Volume); if (err != "") JournalDemarrage.Noter("voix : " + err); }
            finally { parleEnCours = false; }
        }

        /// <summary>« Essayer la voix » de la page Voix.</summary>
        public void DireTexte(string texte) { ThreadPool.QueueUserWorkItem(_ => Parler(texte)); }

        /// <summary>Phrase écrite au lieu d'être dite (essai depuis la page Voix) : même chemin, même réponse.</summary>
        public ReponseVoix Demander(string phrase) { return actions.Repondre(phrase); }

        public void Dispose()
        {
            fini = true; travail.Set();
            parole.Arreter();
            if (fil.IsAlive) fil.Join(3000);
            parole.Dispose(); reconnaissance.Dispose();
        }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    }
}
