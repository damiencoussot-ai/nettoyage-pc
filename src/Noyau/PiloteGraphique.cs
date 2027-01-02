// Velox 5.39 - pilote de la carte graphique : version installée (lue en quelques millisecondes, sans WMI) et retour au
// pilote précédent. Le retour est celui de Windows : la fonction DiRollbackDriver, la même que le bouton « Version
// précédente » du Gestionnaire de périphériques. Windows garde au plus un ancien pilote ; s'il n'en a pas, rien ne change.
// Jamais lancé tout seul : seulement après un clic et l'autorisation de Windows.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NettoyagePC
{
    internal static class PiloteGraphique
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid classe, string enumerateur, IntPtr parent, uint drapeaux);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr liste, uint index, ref SP_DEVINFO_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr liste, ref SP_DEVINFO_DATA d, StringBuilder id, int taille, out int requis);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr liste, ref SP_DEVINFO_DATA d, uint propriete, out uint type, byte[] tampon, int taille, out int requis);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr liste);
        [DllImport("newdev.dll", SetLastError = true)]
        private static extern bool DiRollbackDriver(IntPtr liste, ref SP_DEVINFO_DATA d, IntPtr parent, uint drapeaux, out bool redemarrer);

        private const uint DIGCF_PRESENT = 2, SPDRP_DRIVER = 9, ROLLBACK_FLAG_NO_UI = 1;
        private const int ERROR_ACCESS_DENIED = 5, ERROR_NO_MORE_ITEMS = 259;
        private const string CleClasse = @"HKLM\SYSTEM\CurrentControlSet\Control\Class\";

        /// <summary>Résultat de la commande « pilote-retour » (code de sortie du programme administrateur).</summary>
        public const int Fait = 0, FaitRedemarrer = 10, AucunAncien = 11, DejaChange = 12, Refuse = 13;

        /// <summary>Appelle « agir » pour chaque carte graphique branchée ; s'arrête dès qu'il renvoie vrai.</summary>
        internal static void Parcourir(Func<IntPtr, SP_DEVINFO_DATA, CarteGraphique, bool> agir)
        {
            if (!Natif.EstWindows) return;
            var classe = new Guid("4d36e968-e325-11ce-bfc1-08002be10318");   // cartes graphiques
            IntPtr liste = SetupDiGetClassDevsW(ref classe, null, IntPtr.Zero, DIGCF_PRESENT);
            if (liste == new IntPtr(-1)) return;
            try
            {
                var d = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                for (uint i = 0; SetupDiEnumDeviceInfo(liste, i, ref d); i++)
                {
                    int requis; uint type;
                    var id = new StringBuilder(512);
                    if (!SetupDiGetDeviceInstanceIdW(liste, ref d, id, id.Capacity, out requis)) continue;
                    var tampon = new byte[1024];
                    if (!SetupDiGetDeviceRegistryPropertyW(liste, ref d, SPDRP_DRIVER, out type, tampon, tampon.Length, out requis)) continue;
                    string cle = Encoding.Unicode.GetString(tampon, 0, Math.Max(0, Math.Min(requis, tampon.Length))).TrimEnd('\0');
                    if (!Regex.IsMatch(cle, @"^\{[0-9a-fA-F-]{36}\}\\\d{4}$")) continue;
                    var c = new CarteGraphique { PnpId = id.ToString(), Nom = Registre.Texte(CleClasse + cle, "DriverDesc"), VersionPilote = Registre.Texte(CleClasse + cle, "DriverVersion") };
                    if (agir(liste, d, c)) return;
                }
            }
            finally { SetupDiDestroyDeviceInfoList(liste); }
        }

        /// <summary>Carte graphique principale (la carte dédiée avant la puce du processeur) et la version de son pilote ; null si aucune.</summary>
        public static CarteGraphique Principale()
        {
            var l = new List<CarteGraphique>();
            try { Parcourir((h, d, c) => { if (c.PnpId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) && c.VersionPilote != "") l.Add(c); return false; }); }
            catch (Exception ex) { JournalDemarrage.Erreur("lecture du pilote graphique", ex); }
            return l.OrderBy(c => c.Integree ? 1 : 0).ThenBy(c => c.Marque == "NVIDIA" || c.Marque == "AMD" ? 0 : 1).FirstOrDefault();
        }

        /// <summary>Version à afficher : celle que donne le fabricant quand on sait la retrouver (NVIDIA, Intel), sinon celle de Windows.</summary>
        public static string Affichee(string marque, string version)
        {
            string p = DernierPilote.VersionPublique(new CarteGraphique { Nom = marque ?? "", VersionPilote = version ?? "" });
            return p != "" ? p : version ?? "";
        }

        /// <summary>Arguments de la commande administrateur, ou null si la carte n'est pas une carte qu'on sait désigner.</summary>
        public static string[] Commande(CarteGraphique c)
        {
            return c == null || !IdValide(c.PnpId) || !VersionValide(c.VersionPilote) ? null : new[] { "pilote-retour", c.PnpId, c.VersionPilote };
        }

        internal static bool IdValide(string id) { return Regex.IsMatch(id ?? "", @"^PCI\\VEN_[0-9A-F]{4}&[0-9A-Z_&]{1,120}\\[0-9A-Z&.]{1,120}$", RegexOptions.IgnoreCase); }
        internal static bool VersionValide(string v) { return Regex.IsMatch(v ?? "", @"^\d{1,5}(\.\d{1,5}){1,3}$"); }

        /// <summary>pilote-retour ID version : (administrateur) remet le pilote précédent gardé par Windows, seulement si la carte est
        /// toujours là avec la version que la personne a vue à l'écran. Un point de restauration est demandé avant.</summary>
        public static int RetourEnAdmin(string[] args)
        {
            if (args.Length < 3 || !IdValide(args[1]) || !VersionValide(args[2])) return 3;
            int resultat = DejaChange;
            Parcourir((liste, d, c) =>
            {
                if (!c.PnpId.Equals(args[1], StringComparison.OrdinalIgnoreCase)) return false;
                if (c.VersionPilote != args[2]) return true;   // le pilote a changé entre-temps : on ne touche à rien
                PointDeRestauration();
                resultat = Retour(liste, d);
                return true;
            });
            return resultat;
        }

        internal static int Retour(IntPtr liste, SP_DEVINFO_DATA d)
        {
            bool redemarrer;   // toujours demandé : sans lui, Windows pourrait redémarrer tout seul
            if (DiRollbackDriver(liste, ref d, IntPtr.Zero, ROLLBACK_FLAG_NO_UI, out redemarrer)) return redemarrer ? FaitRedemarrer : Fait;
            int e = Marshal.GetLastWin32Error();
            JournalDemarrage.Noter("Retour au pilote précédent : Windows a répondu " + e + (e == ERROR_ACCESS_DENIED ? " (accès refusé)" : ""));
            return e == ERROR_NO_MORE_ITEMS ? AucunAncien : Refuse;
        }

        // Une précaution en plus : si Windows ne peut pas créer le point (protection coupée, un autre a moins de 24 h), on continue.
        private static void PointDeRestauration()
        {
            try
            {
                using (var cls = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null))
                {
                    var p = cls.GetMethodParameters("CreateRestorePoint");
                    p["Description"] = "Velox - avant le retour au pilote précédent";
                    p["RestorePointType"] = 10;   // installation d'un pilote
                    p["EventType"] = 100;
                    cls.InvokeMethod("CreateRestorePoint", p, null);
                }
            }
            catch (Exception ex) { JournalDemarrage.Noter("Point de restauration non créé : " + ex.Message); }
        }
    }
}
