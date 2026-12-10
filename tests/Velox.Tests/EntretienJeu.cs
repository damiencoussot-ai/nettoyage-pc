// Entretien planifié (dimanche) : jamais pendant une partie (src/Moteur/Rapports.cs, AttendreFinDuJeu).
using System;
using NettoyagePC;
using Xunit;

namespace Velox.Tests
{
    public class EntretienJeu
    {
        [Fact]
        public void Attend_la_fin_du_jeu_ou_reporte()
        {
            try
            {
                int regards = 0; TimeSpan attendu = TimeSpan.Zero;
                Moteur.AttendreEssai = t => attendu += t;
                // pas de jeu : tout de suite
                Moteur.JeuEssai = () => false;
                Assert.True(Moteur.AttendreFinDuJeu(TimeSpan.FromMinutes(150), TimeSpan.FromMinutes(5)));
                Assert.Equal(TimeSpan.Zero, attendu);
                // partie finie au bout de 20 min : le nettoyage part après
                Moteur.JeuEssai = () => regards++ < 4;
                Assert.True(Moteur.AttendreFinDuJeu(TimeSpan.FromMinutes(150), TimeSpan.FromMinutes(5)));
                Assert.Equal(TimeSpan.FromMinutes(20), attendu);
                // partie qui dure : reporté au bout de 2 h 30
                attendu = TimeSpan.Zero; Moteur.JeuEssai = () => true;
                Assert.False(Moteur.AttendreFinDuJeu(TimeSpan.FromMinutes(150), TimeSpan.FromMinutes(5)));
                Assert.Equal(TimeSpan.FromMinutes(150), attendu);
                // les options : hebdo et complet sont des tâches planifiées, pas un nettoyage lancé à la main
                Assert.True(OptionsMoteur.Lire(new[] { "--tache", "hebdo" }).TachePlanifiee);
                Assert.True(OptionsMoteur.Lire(new[] { "--tache", "complet" }).TachePlanifiee);
                Assert.False(OptionsMoteur.Lire(new[] { "--leger" }).TachePlanifiee);
            }
            finally { Moteur.JeuEssai = null; Moteur.AttendreEssai = null; }
        }
    }
}
