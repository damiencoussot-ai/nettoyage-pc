using System;

namespace NettoyagePC
{
    /// <summary>Dit si un programme attendu est bloqué : presque aucun temps processeur pendant « calme », ou « maximum » dépassé.</summary>
    internal sealed class VeilleActivite
    {
        private static readonly TimeSpan Bruit = TimeSpan.FromSeconds(2);   // un programme immobile consomme quand même un peu
        private readonly TimeSpan calme, maximum;
        private TimeSpan dernierTravail, tempsAuDernierTravail;

        public VeilleActivite(TimeSpan calme, TimeSpan maximum) { this.calme = calme; this.maximum = maximum; }

        public bool Bloque(TimeSpan ecoule, TimeSpan processeur)
        {
            // un des programmes suivis s'est fermé (temps en baisse) : c'est aussi de l'activité
            if (processeur - tempsAuDernierTravail >= Bruit || processeur < tempsAuDernierTravail) { dernierTravail = ecoule; tempsAuDernierTravail = processeur; }
            return ecoule - dernierTravail >= calme || ecoule >= maximum;
        }
    }
}
