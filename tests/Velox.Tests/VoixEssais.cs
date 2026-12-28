// « Velox te parle » (6.0) : ce que Velox comprend, y compris avec les fautes que fait vraiment la reconnaissance vocale.
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class VoixEssais
    {
        [Theory]
        // écrit par la reconnaissance vocale pendant les essais (voix de synthèse françaises), fautes comprises
        [InlineData("Velox, j'entends mal les pas.", IntentionVoix.Pas)]
        [InlineData("j'entends mal les pas", IntentionVoix.Pas)]
        [InlineData("lox mon jeu sacade", IntentionVoix.Saccade)]
        [InlineData("mon jeu sacae.", IntentionVoix.Saccade)]
        [InlineData("Volox mon jeu saccade", IntentionVoix.Saccade)]
        [InlineData("remet comme avant.", IntentionVoix.Annuler)]
        [InlineData("Vlox, c'est quoi ma température", IntentionVoix.Temperature)]
        [InlineData("T lox, s'est quoi ma température", IntentionVoix.Temperature)]
        [InlineData("m les pas plus forts", IntentionVoix.PasPlusFort)]
        [InlineData("les pas plus forts.", IntentionVoix.PasPlusFort)]
        // autres façons de le dire
        [InlineData("Velox je n'entends pas les ennemis derrière moi", IntentionVoix.Pas)]
        [InlineData("les pas sont trop forts", IntentionVoix.PasMoinsFort)]
        [InlineData("baisse les pas", IntentionVoix.PasMoinsFort)]
        [InlineData("coupe pas boostés", IntentionVoix.PasCouper)]
        [InlineData("coupe le son des pas", IntentionVoix.PasCouper)]
        [InlineData("allume pas boostés", IntentionVoix.PasAllumer)]
        [InlineData("je n'ai plus de son", IntentionVoix.Muet)]
        [InlineData("j'entends plus rien", IntentionVoix.Muet)]
        [InlineData("le son grésille", IntentionVoix.Gresille)]
        [InlineData("mon jeu lag", IntentionVoix.Saccade)]
        [InlineData("ça rame", IntentionVoix.Saccade)]
        [InlineData("j'ai plus de fps", IntentionVoix.Saccade)]
        [InlineData("combien de fps", IntentionVoix.Fps)]
        [InlineData("j'ai combien de ping", IntentionVoix.Ping)]
        [InlineData("mon PC chauffe", IntentionVoix.Temperature)]
        [InlineData("tais-toi", IntentionVoix.Silence)]
        [InlineData("Velox", IntentionVoix.Bonjour)]
        [InlineData("my game stutters", IntentionVoix.Saccade)]
        [InlineData("I can't hear footsteps", IntentionVoix.Pas)]
        [InlineData("no oigo los pasos", IntentionVoix.Pas)]
        [InlineData("undo", IntentionVoix.Annuler)]
        // ce qui ne le concerne pas : jamais d'action au hasard
        [InlineData("", IntentionVoix.Inconnu)]
        [InlineData("il est au deuxième étage", IntentionVoix.Inconnu)]
        [InlineData("je ne sais pas", IntentionVoix.Inconnu)]
        [InlineData("passe à gauche", IntentionVoix.Inconnu)]
        [InlineData("on se retrouve dehors", IntentionVoix.Inconnu)]
        internal void Comprend(string phrase, IntentionVoix attendu) { Assert.Equal(attendu, VoixCommandes.Comprendre(phrase)); }

        [Theory]
        [InlineData("Velox mon jeu saccade", true, "mon jeu saccade")]
        [InlineData("Vlox, c'est quoi ma température", true, "c est quoi ma temperature")]
        [InlineData("ok Velux remet comme avant", true, "remet comme avant")]
        [InlineData("Celox coupe mon égaliseur", true, "coupe mon egaliseur")]
        [InlineData("je prends le vélo", false, "je prends le velo")]
        [InlineData("il y a deux gars derrière toi", false, "il y a deux gars derriere toi")]
        [InlineData("on relance le relax", false, "on relance le relax")]
        public void ReconnaitSonNom(string phrase, bool appelle, string reste)
        {
            string r; Assert.Equal(appelle, VoixCommandes.Appelle(phrase, out r)); Assert.Equal(reste, r);
        }
    }
}
