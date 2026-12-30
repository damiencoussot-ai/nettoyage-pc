// Velox - gardien en temps réel (Premium) : réglages partagés entre l'interface et le gardien (icône près de l'horloge),
// lancement automatique à l'ouverture de session (clé Run de l'utilisateur, sans droits administrateur), arrêt et rechargement.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace NettoyagePC
{
    internal class ReglagesGardien
    {
        public bool Actif;
        public bool Demarrage = true, Disque = true, NettoyageAuto = true, Antivirus = true, Memoire = true, Temperature = true, Arnaque = true, Sante = true, RappelMensuel = true, NouveauxAppareils = true, ResumeSemaine = true, Vigie = true;
        public bool ModeJeuAuto, PauseOneDrive;            // mode jeu automatique : allumé de base avec le profil Gamer (5.25), sinon à activer soi-même
        public int SeuilDisque = 10;                      // % d'espace libre sur le disque de Windows
        public bool SauvegardeAuto;
        public string SauvegardeId = "", SauvegardeLibelle = "";
        public List<string> SauvegardeDossiers = new List<string> { "Documents", "Images", "Bureau" };
        public int SauvegardeJours = 1;                   // au plus une fois tous les N jours

        private static string Fichier { get { return Path.Combine(Chemins.Local, "gardien.json"); } }

        /// <summary>Vrai si la dernière lecture a échoué (fichier retenu un instant) : Lire a donné les réglages de base.</summary>
        internal static bool Illisible { get { return FichierPartage.Illisible(Fichier); } }

        public static ReglagesGardien Lire()
        {
            var r = new ReglagesGardien();
            try
            {
                var d = Json.LireFichier(Fichier) as Dictionary<string, object>;
                if (d == null) { r.ModeJeuAuto = ProfilGamer(); return r; }
                r.Actif = Json.Bool(d, "Actif");
                r.Demarrage = Json.Bool(d, "Demarrage", true); r.Disque = Json.Bool(d, "Disque", true); r.NettoyageAuto = Json.Bool(d, "NettoyageAuto", true);
                r.Antivirus = Json.Bool(d, "Antivirus", true); r.Memoire = Json.Bool(d, "Memoire", true); r.Temperature = Json.Bool(d, "Temperature", true);
                r.Arnaque = Json.Bool(d, "Arnaque", true); r.Sante = Json.Bool(d, "Sante", true);
                r.RappelMensuel = Json.Bool(d, "RappelMensuel", true); r.NouveauxAppareils = Json.Bool(d, "NouveauxAppareils", true); r.ResumeSemaine = Json.Bool(d, "ResumeSemaine", true); r.Vigie = Json.Bool(d, "Vigie", true);
                r.ModeJeuAuto = d.ContainsKey("ModeJeuAuto") ? Json.Bool(d, "ModeJeuAuto") : ProfilGamer(); r.PauseOneDrive = Json.Bool(d, "PauseOneDrive");
                long s = Json.Long(d, "SeuilDisque"); if (s >= 3 && s <= 30) r.SeuilDisque = (int)s;
                r.SauvegardeAuto = Json.Bool(d, "SauvegardeAuto");
                r.SauvegardeId = Json.Texte(d, "SauvegardeId"); r.SauvegardeLibelle = Json.Texte(d, "SauvegardeLibelle");
                var dos = Json.Valeur(d, "SauvegardeDossiers") as System.Collections.IEnumerable;
                if (dos != null && !(dos is string)) r.SauvegardeDossiers = dos.Cast<object>().Select(x => Convert.ToString(x)).Where(x => Moteur.DossiersPersonnels().ContainsKey(x)).Distinct().ToList();
                long j = Json.Long(d, "SauvegardeJours"); if (j >= 1 && j <= 30) r.SauvegardeJours = (int)j;
            }
            catch { }
            return r;
        }

        /// <summary>Profil Gamer choisi : le mode jeu automatique (le BOOST tout seul) est allumé tant qu'il n'a pas été réglé.</summary>
        private static bool ProfilGamer() { try { return Parametres.Lire().ProfilUsage == "gamer"; } catch { return false; } }

        public void Ecrire()
        {
            try
            {
                Directory.CreateDirectory(Chemins.Local);
                // (remplacé d'un coup : un PC coupé pendant l'écriture laissait un fichier vide, et le gardien oubliait ses réglages)
                FichierPartage.Remplacer(Fichier, Json.Ecrire(new Dictionary<string, object>
                {
                    { "Actif", Actif }, { "Demarrage", Demarrage }, { "Disque", Disque }, { "NettoyageAuto", NettoyageAuto }, { "Antivirus", Antivirus },
                    { "Memoire", Memoire }, { "Temperature", Temperature }, { "Arnaque", Arnaque }, { "Sante", Sante }, { "RappelMensuel", RappelMensuel }, { "NouveauxAppareils", NouveauxAppareils }, { "ResumeSemaine", ResumeSemaine }, { "Vigie", Vigie }, { "ModeJeuAuto", ModeJeuAuto }, { "PauseOneDrive", PauseOneDrive }, { "SeuilDisque", SeuilDisque }, { "SauvegardeAuto", SauvegardeAuto },
                    { "SauvegardeId", SauvegardeId }, { "SauvegardeLibelle", SauvegardeLibelle }, { "SauvegardeDossiers", SauvegardeDossiers.ToArray() }, { "SauvegardeJours", SauvegardeJours }
                }));
            }
            catch (Exception ex) { JournalDemarrage.Erreur("réglages du gardien", ex); }
        }
    }

    internal static class Gardien
    {
        public const string NomMutex = @"Local\NettoyagePC-Gardien", NomArret = @"Local\NettoyagePC-Gardien-Arret", NomRecharger = @"Local\NettoyagePC-Gardien-Recharger";
        private const string CleRun = @"Software\Microsoft\Windows\CurrentVersion\Run", ValeurRun = "Velox Gardien", AncienneValeurRun = "NettoyagePC-Gardien";
        private const string CleAppro = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        public const string FichierMarqueur = ".nettoyagepc-sauvegarde";

        public static bool EnCours
        {
            get
            {
                if (!Natif.EstWindows) return false;
                try { using (Mutex.OpenExisting(NomMutex)) return true; }
                catch (WaitHandleCannotBeOpenedException) { return false; }
                catch (UnauthorizedAccessException) { return true; }
                catch { return false; }
            }
        }

        public static bool LancementAutomatique
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(CleRun)) return k != null && (k.GetValue(ValeurRun) ?? k.GetValue(AncienneValeurRun)) != null; } catch { return false; } }
        }

        private static void Signaler(string nom)
        {
            try { EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(nom, out e)) using (e) e.Set(); } catch { }
        }

        /// <summary>Active le gardien : lancement à chaque ouverture de session, et tout de suite.</summary>
        public static string Activer()
        {
            if (!Licence.Premium) return "le gardien fait partie de Premium";
            RenommerEntree();
            try { using (var k = Registry.CurrentUser.CreateSubKey(CleRun)) k.SetValue(ValeurRun, "\"" + Chemins.Exe + "\" --gardien"); }
            catch (Exception ex) { return "impossible de programmer le lancement automatique : " + ex.Message; }
            var r = ReglagesGardien.Lire(); r.Actif = true; r.Ecrire();
            Demarrer();
            return "";
        }

        /// <summary>L'entrée du démarrage de Windows « NettoyagePC-Gardien » devient « Velox Gardien » ; si elle avait été coupée dans le
        /// Gestionnaire des tâches, elle reste coupée.</summary>
        public static void RenommerEntree()
        {
            if (!Natif.EstWindows) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(CleRun, true))
                {
                    if (k == null || k.GetValue(AncienneValeurRun) == null) return;
                    using (var a = Registry.CurrentUser.OpenSubKey(CleAppro, true))
                    {
                        var etat = a == null ? null : a.GetValue(AncienneValeurRun) as byte[];
                        if (etat != null) { a.SetValue(ValeurRun, etat, RegistryValueKind.Binary); a.DeleteValue(AncienneValeurRun, false); }
                    }
                    k.SetValue(ValeurRun, "\"" + Chemins.Exe + "\" --gardien");
                    k.DeleteValue(AncienneValeurRun, false);
                }
            }
            catch (Exception ex) { JournalDemarrage.Erreur("entrée du gardien au démarrage", ex); }
        }

        public static void Desactiver()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(CleRun, true)) if (k != null) { k.DeleteValue(ValeurRun, false); k.DeleteValue(AncienneValeurRun, false); } } catch { }
            var r = ReglagesGardien.Lire(); r.Actif = false; r.Ecrire();
            Arreter();
        }

        public static void Demarrer()
        {
            if (Appli.Controle || EnCours || !Natif.EstWindows) return;
            try { Process.Start(new ProcessStartInfo(Chemins.Exe, "--gardien") { UseShellExecute = false, WorkingDirectory = Chemins.Ici }); }
            catch (Exception ex) { JournalDemarrage.Erreur("lancement du gardien", ex); }
        }

        /// <summary>Au démarrage de l'interface : relance le gardien s'il est activé (après une mise à jour par exemple).</summary>
        public static void DemarrerSiBesoin()
        {
            try
            {
                RenommerEntree();
                if (!Licence.Premium) return;
                var r = ReglagesGardien.Lire();
                if (!r.Actif) return;
                // le chemin du programme a pu changer (version portable déplacée) : la clé Run est remise à jour
                using (var k = Registry.CurrentUser.CreateSubKey(CleRun)) { string v = "\"" + Chemins.Exe + "\" --gardien"; if ((k.GetValue(ValeurRun) as string) != v) k.SetValue(ValeurRun, v); }
                Demarrer();
            }
            catch { }
        }

        public static void Arreter() { Signaler(NomArret); }
        public static void Recharger() { Signaler(NomRecharger); }

        /// <summary>Destination de la sauvegarde automatique : le lecteur qui porte le marqueur de ce PC (clé USB rebranchée sous une autre lettre comprise).</summary>
        public static string TrouverDestination(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string systeme = Path.GetPathRoot(Chemins.Windows ?? "C:\\");
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    // le type d'abord : demander si un lecteur est prêt réveille le disque, le lecteur de CD ou le réseau
                    if (string.Equals(d.Name, systeme, StringComparison.OrdinalIgnoreCase)) continue;
                    if (d.DriveType != DriveType.Removable && d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Network) continue;
                    if (!d.IsReady) continue;
                    string m = Path.Combine(Chemins.Sauvegardes(d.RootDirectory.FullName), FichierMarqueur);
                    if (File.Exists(m) && File.ReadAllText(m).Trim() == id) return d.RootDirectory.FullName;
                }
                catch { }
            }
            return null;
        }

        /// <summary>Marque un lecteur comme destination de la sauvegarde automatique ; renvoie l'identifiant.</summary>
        public static string MarquerDestination(string racine, string idExistant)
        {
            string id = string.IsNullOrEmpty(idExistant) ? Guid.NewGuid().ToString("N") : idExistant;
            string dossier = Chemins.PreparerSauvegardes(racine);
            Directory.CreateDirectory(dossier);
            string m = Path.Combine(dossier, FichierMarqueur);
            // marqueur déjà là (même clé choisie à nouveau) : il est caché, et Windows refuse d'écrire dans un fichier caché
            try { if (File.Exists(m)) File.SetAttributes(m, FileAttributes.Normal); } catch { }
            File.WriteAllText(m, id);
            try { File.SetAttributes(m, FileAttributes.Hidden); } catch { }
            return id;
        }

        /// <summary>Dernière sauvegarde automatique (écrite par le moteur).</summary>
        public static Dictionary<string, object> DerniereSauvegarde()
        {
            try { return Json.LireFichier(Path.Combine(Chemins.Local, "sauvegarde-auto.json")) as Dictionary<string, object>; } catch { return null; }
        }
    }
}
