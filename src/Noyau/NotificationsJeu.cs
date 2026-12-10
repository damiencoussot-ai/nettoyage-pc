// Velox - notifications de Windows en sourdine pendant le jeu (mode jeu automatique) : la bascule « Notifications » des
// Paramètres de Windows (HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications, valeur ToastEnabled) passe à 0
// au début de la partie et reprend sa valeur d'avant à la fin, seulement si personne ne l'a changée entre-temps. Rien
// d'autre n'est touché (ni le mode « Ne pas déranger », ni les réglages de chaque application).
// Limite : Discord affiche ses propres fenêtres de notification, que Windows ne contrôle pas : elles ne sont pas coupées.
using System;

namespace NettoyagePC
{
    internal static class NotificationsJeu
    {
        private const string Cle = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
        private const string Valeur = "ToastEnabled";
        /// <summary>Valeur notée quand la bascule n'existait pas (Windows la considère alors allumée).</summary>
        public const string Absente = "absente";

        /// <summary>(essais) lecture et écriture remplacées : null = valeur absente.</summary>
        internal static Func<int?> LireEssai;
        internal static Action<int?> EcrireEssai;

        private static int? Lire()
        {
            if (LireEssai != null) return LireEssai();
            if (!OperatingSystem.IsWindows()) return 0;
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Cle))
            {
                object v = k == null ? null : k.GetValue(Valeur);
                return v is int i ? i : (int?)null;
            }
        }

        private static void Ecrire(int? v)
        {
            if (EcrireEssai != null) { EcrireEssai(v); return; }
            if (!OperatingSystem.IsWindows()) return;
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Cle))
            {
                if (v.HasValue) k.SetValue(Valeur, v.Value, Microsoft.Win32.RegistryValueKind.DWord);
                else k.DeleteValue(Valeur, false);
            }
        }

        /// <summary>Met les notifications en sourdine. Renvoie la valeur d'avant à garder ("1" ou « absente »), ou ""
        /// si elles étaient déjà coupées (rien à remettre) ou si Windows a refusé.</summary>
        public static string Couper()
        {
            try
            {
                int? avant = Lire();
                if (avant == 0) return "";
                Ecrire(0);
                return avant.HasValue ? avant.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : Absente;
            }
            catch { return ""; }
        }

        /// <summary>Remet la valeur d'avant, seulement si la bascule est encore coupée (le joueur ne l'a pas rallumée ni
        /// changée pendant la partie). Vrai si c'est remis.</summary>
        public static bool Remettre(string avant)
        {
            if (string.IsNullOrEmpty(avant)) return false;
            try
            {
                if (Lire() != 0) return false;
                int v;
                if (avant == Absente) Ecrire(null);
                else if (int.TryParse(avant, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) && v != 0) Ecrire(v);
                else return false;
                return true;
            }
            catch { return false; }
        }
    }
}
