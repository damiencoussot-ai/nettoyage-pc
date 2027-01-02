// Velox 5 - à l'ouverture : nouveautés de la version qui vient d'être installée, puis recherche d'une nouvelle
// version (source officielle GitHub) avec « Installer maintenant » / « Plus tard ». Refaite toutes les 6 heures si la
// fenêtre reste ouverte. Désactivable (réglage « vérifier les mises à jour automatiquement » partagé avec la version 4).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace NettoyagePC.Nouveau
{
    internal static class MisesAJourAuto5
    {
        private static bool proposee, installation;
        private static DispatcherTimer minuteur;

        /// <summary>Appelé quand la fenêtre principale s'ouvre (pas dans l'aperçu, ni pendant les essais).</summary>
        public static void AuDemarrage(FenetrePrincipale f, bool profilCree)
        {
            bool nouveautes = false;
            try { nouveautes = MontrerMajRatee(f); } catch (Exception ex) { JournalDemarrage.Erreur("mise à jour non installée (version 5)", ex); }
            // 5.7 : annonce du nouveau nom (une fois), puis 5.5 : annonce du nouveau look
            try { if (!nouveautes) nouveautes = AnnonceVelox5.SiBesoin(f, profilCree); } catch (Exception ex) { JournalDemarrage.Erreur("annonce du nouveau nom (version 5)", ex); }
            // 5.5 : annonce du nouveau look (une fois), à la place des nouveautés habituelles
            try { if (!nouveautes) nouveautes = Annonce5.SiBesoin(f, profilCree); } catch (Exception ex) { JournalDemarrage.Erreur("annonce du nouveau look (version 5)", ex); }
            try { if (!nouveautes) nouveautes = profilCree && MontrerNouveautes(f); } catch (Exception ex) { JournalDemarrage.Erreur("nouveautés (version 5)", ex); }
            try { ResumeAOuverture(f); } catch (Exception ex) { JournalDemarrage.Erreur("résumé de la semaine (version 5)", ex); }
            try { if (!nouveautes && profilCree) nouveautes = RapportErreurs5.SiBesoin(f); } catch (Exception ex) { JournalDemarrage.Erreur("rapport d'erreurs (version 5)", ex); }
            try { if (!nouveautes && profilCree) nouveautes = DemanderAvis(f); } catch (Exception ex) { JournalDemarrage.Erreur("demande d'avis (version 5)", ex); }
            Parametres p;
            try { p = Parametres.Lire(); } catch { p = new Parametres(); }
            if (!p.VerifAuto) return;
            // juste après une mise à jour, inutile de chercher tout de suite : la prochaine ouverture le fera
            if (!nouveautes) Chercher(f);
            minuteur = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
            minuteur.Tick += (s, e) => Chercher(f);
            minuteur.Start();
        }

        // ------------------------------------------------------------------ mise à jour lancée, mais pas installée

        private static string FichierMaj { get { return Chemins.Fichier("maj-lancee.txt"); } }
        /// <summary>Version que l'installateur n'a pas pu mettre en place ici : plus proposée à l'ouverture ("" : aucune).</summary>
        private static string ratee = "";

        /// <summary>Ce que dit le fichier « version » ou « version|vue » écrit au lancement de l'installateur : la version
        /// demandée est-elle toujours plus récente que celle qui tourne, et faut-il encore le dire ?</summary>
        internal static string VersionRatee(string contenu, string actuelle, out bool aDire)
        {
            var m = Regex.Match((contenu ?? "").Trim(), @"^(\d+(?:\.\d+){1,3})(\|vue)?$");
            aDire = m.Success && !m.Groups[2].Success && MisesAJour.Comparer(m.Groups[1].Value, actuelle) > 0;
            return m.Success && MisesAJour.Comparer(m.Groups[1].Value, actuelle) > 0 ? m.Groups[1].Value : "";
        }

        /// <summary>L'installateur garde l'ancienne version si la nouvelle ne démarre pas : sans ce message, Velox se rouvrait
        /// comme si de rien n'était, puis proposait encore la même mise à jour.</summary>
        private static bool MontrerMajRatee(FenetrePrincipale f)
        {
            if (!File.Exists(FichierMaj)) return false;
            bool aDire; ratee = VersionRatee(File.ReadAllText(FichierMaj), Appli.Version, out aDire);
            if (ratee == "") { File.Delete(FichierMaj); return false; }
            if (!aDire) return false;
            JournalDemarrage.Noter("Mise à jour " + ratee + " non installée : version " + Appli.Version + " gardée.");
            FichierSur.EcrireInterface(FichierMaj, ratee + "|vue");
            f.Demander(Langue.F("Velox {0} n'a pas pu s'installer", ratee),
                Langue.F("La nouvelle version n'a pas passé son contrôle de démarrage, ou un autre programme a bloqué l'installation. Velox {0} est toujours là, avec tes réglages, ton historique et Premium.\n\nVelox ne te proposera plus cette version à l'ouverture. Tu peux réessayer dans la rubrique Mises à jour.", Appli.Version),
                "Compris", null, r => { });
            return true;
        }

        /// <summary>
        /// Une seule fois, après 14 jours d'utilisation : « Velox te plaît ? » avec le serveur Discord pour donner son avis.
        /// Jamais pendant une autre annonce ; « Non merci » ne redemande jamais.
        /// </summary>
        private static bool DemanderAvis(FenetrePrincipale f)
        {
            var p = Parametres.Lire();
            if (p.AvisDemande) return false;
            DateTime premiere;
            if (!DateTime.TryParseExact(p.PremiereUtilisation ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out premiere))
            { f.EnregistrerReglage(r => r.PremiereUtilisation = DateTime.Now.ToString("yyyy-MM-dd")); return false; }
            if ((DateTime.Now - premiere).TotalDays < 14) return false;
            f.EnregistrerReglage(r => r.AvisDemande = true);
            f.Demander(Langue.T("Velox te plaît ?"),
                Langue.T("Tu utilises Velox depuis deux semaines. Ton avis compte vraiment : dis-nous ce que tu aimes et ce qui manque dans le salon #avis du serveur Discord officiel. Ça aide aussi d'autres joueurs à découvrir Velox.\n\nCette question ne reviendra pas."),
                "Donner mon avis", "Non merci", oui => { if (oui) { try { Programmes.Ouvrir(Boutique.UrlDiscord); } catch { } } });
            return true;
        }

        /// <summary>Une fois par semaine, à l'ouverture : le résumé de la semaine dans la barre du bas (sans fenêtre qui gêne).</summary>
        private static void ResumeAOuverture(FenetrePrincipale f)
        {
            var p = Parametres.Lire();
            DateTime der;
            string aujourdhui = DateTime.Now.ToString("yyyy-MM-dd");
            if (!DateTime.TryParseExact(p.ResumeSemaine ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out der))
            { f.EnregistrerReglage(r => r.ResumeSemaine = aujourdhui); return; }   // premier lancement : le premier résumé dans une semaine
            if ((DateTime.Now - der).TotalDays < 7) return;
            f.EnregistrerReglage(r => r.ResumeSemaine = aujourdhui);
            Task.Run(() => ResumeSemaine.Calculer()).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.IsFaulted || t.Result == null) return;
                // après le message « Prêt » du bilan
                DispatcherTimer.RunOnce(() => f.Statut(t.Result.Texte), TimeSpan.FromSeconds(4));
            }));
        }

        public static void MontrerResume(FenetrePrincipale f)
        {
            Task.Run(() => ResumeSemaine.Calculer()).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (!t.IsFaulted && t.Result != null) f.Demander(t.Result.Titre, t.Result.Texte, "Compris", null, r => { });
            }));
        }

        /// <summary>Nouveautés des versions installées depuis la dernière ouverture (une seule fois).</summary>
        private static bool MontrerNouveautes(FenetrePrincipale f)
        {
            var p = Parametres.Lire();
            string avant = p.DerniereVersionLancee ?? "";
            if (avant == Appli.Version) return false;
            p.DerniereVersionLancee = Appli.Version;
            p.Ecrire();
            if (avant == "" || MisesAJour.Comparer(avant, Appli.Version) >= 0) return false;
            var versions = JournalVersions.Liste.Where(x => MisesAJour.Comparer(x.Key, avant) > 0 && MisesAJour.Comparer(x.Key, Appli.Version) <= 0).ToList();
            if (versions.Count == 0) return false;
            var lignes = new List<string>();
            foreach (var v in versions.Take(3))
            {
                if (versions.Count > 1) lignes.Add(Langue.T("Version") + " " + v.Key);
                lignes.AddRange(v.Value.Select(l => "•  " + Langue.T(l)));
                lignes.Add("");
            }
            f.Demander(Langue.F("Velox {0} est installé : voici les nouveautés", Appli.Version), string.Join("\n", lignes).Trim(), "Super", null, r => { });
            return true;
        }

        private static void Chercher(FenetrePrincipale f)
        {
            if (proposee || installation) return;
            Task.Run(() => { try { return MisesAJour.Verifier(); } catch { return null; } }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                var v = t.Result == null ? null : t.Result.FirstOrDefault();
                if (v == null || v.UrlSetup == "" || v.UrlHash == "" || MisesAJour.Comparer(v.Version, Appli.Version) <= 0 || (ratee != "" && MisesAJour.Comparer(v.Version, ratee) == 0) || proposee || installation) return;
                proposee = true;   // une seule question par ouverture (« Plus tard »)
                var integre = JournalVersions.Liste.FirstOrDefault(x => x.Key == v.Version);
                var points = integre.Value != null ? integre.Value.Select(Langue.T).ToList()
                    : Regex.Split(v.Notes ?? "", "\r?\n").Select(n => n.Trim()).Where(n => n.StartsWith("-")).Select(n => n.TrimStart('-', ' ')).ToList();
                string texte = (points.Count > 0 ? string.Join("\n", points.Take(4).Select(x => "•  " + x)) + "\n\n" : "")
                    + Langue.T("L'application se ferme puis se rouvre toute seule (moins d'une minute). Ton historique, tes réglages et Premium sont conservés.");
                f.Demander(Langue.F("Velox {0} est disponible", v.Version), texte, "Installer maintenant", "Plus tard", oui => { if (oui) Installer(f, v, null); });
            }));
        }

        /// <summary>
        /// Téléchargement depuis la page officielle, contrôle de l'empreinte SHA256 (obligatoire), puis installation silencieuse
        /// avec l'autorisation de Windows ; l'application se ferme et l'installateur la rouvre. echec : appelé si rien n'est installé.
        /// </summary>
        public static void Installer(FenetrePrincipale F, VersionPubliee v, Action echec)
        {
            if (v == null || installation) return;
            if (F.Moteur.EnCours) { F.Demander("Une action est en cours", "Attends qu'elle se termine avant de mettre à jour.", "Compris", null, r => { }); if (echec != null) echec(); return; }
            installation = true;
            F.Statut(Langue.F("Téléchargement de la version {0}…", v.Version));
            string err = null, empreinte = null;
            Task.Run(() =>
            {
                string fichier;
                try { string h; fichier = MisesAJour.Telecharger(v, out h); empreinte = h; } catch (Exception ex) { err = ex.Message; return false; }
                // le gardien garde le programme ouvert : il se relancera avec la nouvelle version
                try { Gardien.Arreter(); } catch { }
                // seule une copie placée dans Program Files et revérifiée là-bas est lancée (autorisation de Windows)
                bool ok = Elevation.Commande(90, "installer-maj", fichier, empreinte);
                if (!ok) { err = Langue.T("l'autorisation de Windows a été refusée, ou le fichier n'a pas passé la vérification de sécurité."); try { Gardien.DemarrerSiBesoin(); } catch { } }
                try { File.Delete(fichier); Directory.Delete(Path.GetDirectoryName(fichier)); } catch { }
                return ok;
            }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                if (t.Result) { try { FichierSur.EcrireInterface(FichierMaj, v.Version); } catch { } F.Statut("Installation de la mise à jour…"); F.Close(); return; }
                installation = false;
                if (echec != null) echec();
                F.Statut("Mise à jour non installée.", true);
                F.Demander("Mise à jour non installée", err ?? "", "Compris", null, r => { }, true);
            }));
        }
    }
}
