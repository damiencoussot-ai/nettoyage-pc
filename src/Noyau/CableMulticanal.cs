// Velox - 5.1 et 7.1 à travers VB-Cable. Le câble transmet voie par voie : si le jeu joue en 7.1 dans « Velox Studio » et que
// l'entrée du câble (« CABLE Output », que Velox capte) est restée en stéréo, seules les voies avant gauche et avant droite
// arrivent ; un ennemi derrière ou sur le côté disparaît. Velox règle donc l'entrée sur le même nombre de voies que la sortie.
// Le réglage passe par IPolicyConfig (interface de Windows non documentée), dans un processus à part comme le changement de
// sortie par défaut : une erreur n'arrête jamais le moteur du son.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace NettoyagePC
{
    internal static partial class MoteurSon
    {
        public const string CommandeCanaux = "--canaux-cable";

        /// <summary>Nombre de voies à donner à l'entrée du câble, 0 s'il n'y a rien à changer (déjà pareil, ou illisible).</summary>
        internal static int CanauxVoulus(int sortie, int entree)
        {
            return (sortie == 2 || sortie == 6 || sortie == 8) && entree > 0 && entree != sortie ? sortie : 0;
        }

        /// <summary>La sortie du câble par laquelle passe le son : celle de Windows par défaut si c'en est une, sinon la première.</summary>
        internal static CableVirtuel SortieUtilisee(IEnumerable<CableVirtuel> cables, string entree, string defaut)
        {
            var l = cables.Where(c => c.Entree == entree).ToList();
            return l.FirstOrDefault(c => c.Sortie == defaut) ?? l.FirstOrDefault();
        }

        /// <summary>Nombre de voies de cet appareil (sortie ou entrée) en mode partagé, 0 si illisible.</summary>
        internal static int CanauxDe(string id)
        {
            if (!Natif.EstWindows || string.IsNullOrEmpty(id)) return 0;
            IMMDeviceEnumerator e = null; IMMDevice d = null; object o = null; IntPtr f = IntPtr.Zero;
            try
            {
                e = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (e.GetDevice(id, out d) != 0 || d == null) return 0;
                Guid iid = IID_IAudioClient;
                if (d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0 || !(o is IAudioClient c)) return 0;
                return c.GetMixFormat(out f) == 0 && f != IntPtr.Zero ? Marshal.ReadInt16(f, 2) : 0;
            }
            catch { return 0; }
            finally { if (f != IntPtr.Zero) Marshal.FreeCoTaskMem(f); AudioWindows.Liberer(o); AudioWindows.Liberer(d); AudioWindows.Liberer(e); }
        }

        /// <summary>Images prêtes à lire. Une erreur (Windows ferme la capture quand le format de l'entrée change, 0x88890004) doit
        /// être signalée : prise pour « rien à lire », le jeu resterait muet pour toujours au lieu de repartir une seconde après.</summary>
        internal static int PaquetSuivant(IAudioCaptureClient capture)
        {
            int paquet, hr = capture.GetNextPacketSize(out paquet);
            if (hr != 0) throw new InvalidOperationException("capture (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ")");
            return paquet;
        }

        private static string accordRefuse = "";

        /// <summary>(moteur, hors du fil du son) L'entrée du câble prend le nombre de voies de sa sortie. Le changement ferme la
        /// capture ; le moteur la rouvre une seconde après. Un refus n'est pas redemandé tant que rien ne change.</summary>
        private static void AccorderCanaux()
        {
            var r = LireExact();
            if (r == null || !r.Tourne || r.Source == "") return;
            var c = SortieUtilisee(Cables(), r.Source, AudioWindows.ParDefaut());
            if (c == null) return;
            int s = CanauxDe(c.Sortie), en = CanauxDe(r.Source), n = CanauxVoulus(s, en);
            string cas = c.Sortie + "|" + s + "|" + en;
            if (n == 0 || cas == accordRefuse) return;
            string err = AudioWindows.LancerCommande(CommandeCanaux + " " + r.Source + " " + n.ToString(CultureInfo.InvariantCulture));
            if (err == "" && CanauxDe(r.Source) != n) err = "Windows n'a pas pris en compte le changement.";
            if (err != "") accordRefuse = cas;
            JournalDemarrage.Noter("Moteur audio : le câble reçoit " + s + " voies, Velox en captait " + en + (err == "" ? " : réglé sur " + n + "." : " ; réglage refusé : " + err));
        }

        /// <summary>(processus à part) « --canaux-cable ID N » : règle l'entrée d'un câble VB-Cable sur N voies. Code 0 si c'est fait.</summary>
        public static int CanauxEnProcessus(string[] args)
        {
            int n;
            if (args.Length < 3 || !AudioWindows.IdEntreeValide(args[1]) || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out n) || (n != 2 && n != 6 && n != 8)) return 3;
            if (!Natif.EstWindows) return 2;
            if (!Cables().Any(c => c.Entree == args[1])) { Console.Out.WriteLine("Cette entrée n'est pas celle d'un câble VB-Cable."); return 3; }
            string err = RegleCanaux(args[1], n);
            if (err != "") { Console.Out.WriteLine(err); return 5; }
            return 0;
        }

        /// <summary>Change le nombre de voies d'un appareil, sans toucher à sa fréquence ni à son nombre de bits. "" si c'est fait.</summary>
        internal static string RegleCanaux(string id, int canaux)
        {
            IPolicyConfig p = null; IntPtr actuel = IntPtr.Zero, appareil = IntPtr.Zero, mixage = IntPtr.Zero, place = Marshal.AllocCoTaskMem(IntPtr.Size);
            try
            {
                p = (IPolicyConfig)new PolicyConfigCom();
                Marshal.WriteIntPtr(place, IntPtr.Zero);
                int hr = p.GetDeviceFormat(id, 0, place);
                actuel = Marshal.ReadIntPtr(place);
                if (hr != 0 || actuel == IntPtr.Zero) return "Format de l'appareil illisible (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ").";
                int fe = Marshal.ReadInt32(actuel, 4), bits = Marshal.ReadInt16(actuel, 14), tag = Marshal.ReadInt16(actuel, 0) & 0xFFFF;
                bool etendu = tag == 0xFFFE && Marshal.ReadInt16(actuel, 16) >= 22;
                int utiles = etendu ? Marshal.ReadInt16(actuel, 18) : bits;
                var type = FormatEntier;
                if (etendu) { var g = new byte[16]; Marshal.Copy(actuel + 24, g, 0, 16); type = new Guid(g); } else if (tag == 3) type = FormatFlottant;
                appareil = FormatEtendu(canaux, fe, bits, utiles, type); mixage = FormatEtendu(canaux, fe, 32, 32, FormatFlottant);
                hr = p.SetDeviceFormat(id, appareil, mixage);
                return hr == 0 ? "" : "Windows a refusé le format à " + canaux + " voies (code " + hr.ToString("X8", CultureInfo.InvariantCulture) + ").";
            }
            catch (Exception ex) { return ex.Message; }
            finally
            {
                foreach (var m in new[] { actuel, appareil, mixage, place }) if (m != IntPtr.Zero) Marshal.FreeCoTaskMem(m);
                AudioWindows.Liberer(p);
            }
        }

        private static readonly Guid FormatEntier = new Guid("00000001-0000-0010-8000-00aa00389b71");

        /// <summary>WAVEFORMATEXTENSIBLE (à rendre par FreeCoTaskMem) ; voies dans l'ordre de Windows.</summary>
        private static IntPtr FormatEtendu(int canaux, int fe, int bits, int utiles, Guid type)
        {
            IntPtr f = Marshal.AllocCoTaskMem(40);
            int bloc = canaux * bits / 8;
            Marshal.WriteInt16(f, 0, unchecked((short)0xFFFE)); Marshal.WriteInt16(f, 2, (short)canaux);
            Marshal.WriteInt32(f, 4, fe); Marshal.WriteInt32(f, 8, fe * bloc);
            Marshal.WriteInt16(f, 12, (short)bloc); Marshal.WriteInt16(f, 14, (short)bits);
            Marshal.WriteInt16(f, 16, 22); Marshal.WriteInt16(f, 18, (short)utiles);
            Marshal.WriteInt32(f, 20, canaux == 8 ? 0x63F : canaux == 6 ? 0x3F : 0x3);
            Marshal.Copy(type.ToByteArray(), 0, f + 24, 16);
            return f;
        }
    }
}
