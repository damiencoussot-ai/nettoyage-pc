// Essais du singulier et du pluriel (src/Noyau/Pluriels.cs) : plus aucun « 5 jeu(x) installé(s) » à l'écran.
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class PlurielsEssais
    {
        [Theory]
        [InlineData("{0} jeu(x) installé(s) : {1} au total.", 5, "482,50 Go", "5 jeux installés : 482,50 Go au total.")]
        [InlineData("{0} jeu(x) installé(s) : {1} au total.", 1, "231,40 Go", "1 jeu installé : 231,40 Go au total.")]
        [InlineData("{0} appareil(s) connecté(s) à ton réseau, dont {1} nouveau(x).", 5, 1, "5 appareils connectés à ton réseau, dont 1 nouveau.")]
        [InlineData("{0} appareil(s) connecté(s) à ton réseau, dont {1} nouveau(x).", 6, 2, "6 appareils connectés à ton réseau, dont 2 nouveaux.")]
        [InlineData("Restes de « {0} » : {1} élément(s) mis à la corbeille", "7-Zip 24", 1, "Restes de « 7-Zip 24 » : 1 élément mis à la corbeille")]
        [InlineData("libérés depuis le début ({0} nettoyage(s)){1}", 0, "", "libérés depuis le début (0 nettoyage)")]
        [InlineData("{0} arrêt(s) brutal(aux){1}", 3, "", "3 arrêts brutaux")]
        [InlineData("Ton PC va bien, mais {0} chose(s) peuvent être améliorées.{1}", 1, "", "Ton PC va bien, mais 1 chose peut être améliorée.")]
        [InlineData("Ton PC va bien, mais {0} chose(s) peuvent être améliorées.{1}", 5, "", "Ton PC va bien, mais 5 choses peuvent être améliorées.")]
        [InlineData("Logiciel(s) ouvert(s) en ce moment : {0}.{1}", "AnyDesk, TeamViewer", "", "Logiciels ouverts en ce moment : AnyDesk, TeamViewer.")]
        [InlineData("Logiciel(s) ouvert(s) en ce moment : {0}.{1}", "AnyDesk", "", "Logiciel ouvert en ce moment : AnyDesk.")]
        [InlineData("{0} fichier(s) en double{1}", "1 204", "", "1 204 fichiers en double")]
        public void Accord_en_francais(string modele, object a, object b, string attendu) { Assert.Equal(attendu, Langue.F(modele, a, b)); }

        [Fact]
        public void Un_texte_deja_rempli_s_accorde_et_le_reste_ne_change_pas()
        {
            Assert.Equal("8 programmes au démarrage.", Pluriels.Accorder("8 programme(s) au démarrage."));
            Assert.Equal("1 programme au démarrage.", Pluriels.Accorder("1 programme(s) au démarrage."));
            Assert.Equal("CABLE Input (VB-Audio Virtual Cable), Realtek(R) Audio (x)", Pluriels.Accorder("CABLE Input (VB-Audio Virtual Cable), Realtek(R) Audio (x)"));
        }

        /// <summary>Toutes les phrases de l'interface, dans les trois langues, avec 1 puis 5 : aucune marque ne reste.</summary>
        [Fact]
        public void Aucune_marque_ne_reste_dans_les_traductions()
        {
            var marque = new Regex(@"\p{L}\((s|x|aux|es|ies|n)\)|vez/veces");
            foreach (var l in File.ReadAllLines(Path.Combine(Racine(), "traductions.tsv")).Where(x => !x.StartsWith("#") && !x.StartsWith("^") && marque.IsMatch(x)))
                foreach (var c in l.Split('\t'))
                    foreach (var n in new object[] { 1, 5 })
                        Assert.DoesNotMatch(marque, Pluriels.Accorder(c, Enumerable.Repeat(n, 8).ToArray()));
        }

        private static string Racine([CallerFilePath] string ici = "") { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ici), "..", "..")); }
    }
}
