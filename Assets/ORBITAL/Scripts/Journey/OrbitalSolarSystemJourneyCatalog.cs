using System;
using UnityEngine;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Ordered master registry of all eight Space Journey destinations (`Sao Thủy` through `Sao Hải Vương`).
    /// Drives reuse across one single scene without creating separate Unity scenes per planet.
    /// </summary>
    [CreateAssetMenu(
        fileName = "OrbitalSolarSystemJourneyCatalog",
        menuName = "ORBITAL/Journey/Destination Catalog",
        order = 21)]
    public sealed class OrbitalSolarSystemJourneyCatalog : ScriptableObject
    {
        [SerializeField] private OrbitalJourneyDestination[] destinations = Array.Empty<OrbitalJourneyDestination>();

        public OrbitalJourneyDestination[] Destinations => destinations ?? Array.Empty<OrbitalJourneyDestination>();
        public int Count => destinations != null ? destinations.Length : 0;

        public void Configure(OrbitalJourneyDestination[] orderedDestinations)
        {
            destinations = orderedDestinations ?? Array.Empty<OrbitalJourneyDestination>();
        }

        public int IndexOfPlanetId(string planetId)
        {
            if (destinations == null || string.IsNullOrEmpty(planetId))
            {
                return -1;
            }

            for (int i = 0; i < destinations.Length; i++)
            {
                OrbitalJourneyDestination dest = destinations[i];
                if (dest != null && string.Equals(dest.DestinationId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        public OrbitalJourneyDestination GetByPlanetId(string planetId)
        {
            int idx = IndexOfPlanetId(planetId);
            return idx >= 0 ? destinations[idx] : null;
        }

        public OrbitalJourneyDestination GetWrapped(int index)
        {
            if (destinations == null || destinations.Length == 0)
            {
                return null;
            }

            int wrapped = ((index % destinations.Length) + destinations.Length) % destinations.Length;
            return destinations[wrapped];
        }

        public bool ValidateCatalog(out string report)
        {
            if (destinations == null || destinations.Length != 8)
            {
                report = $"Expected 8 destinations, found {(destinations == null ? 0 : destinations.Length)}.";
                return false;
            }

            for (int i = 0; i < destinations.Length; i++)
            {
                OrbitalJourneyDestination dest = destinations[i];
                if (dest == null || dest.PlanetDefinition == null)
                {
                    report = $"Missing destination or planetDefinition at index {i}.";
                    return false;
                }

                if (dest.ViewpointCount != 3)
                {
                    report = $"Destination {dest.DestinationId} expected 3 viewpoints, found {dest.ViewpointCount}.";
                    return false;
                }

                for (int v = 0; v < 3; v++)
                {
                    OrbitalJourneyViewpoint vp = dest.Viewpoints[v];
                    if (vp == null ||
                        string.IsNullOrWhiteSpace(vp.TitleVietnamese) ||
                        string.IsNullOrWhiteSpace(vp.SummaryVietnamese) ||
                        vp.SubtitleLinesVietnamese.Length == 0)
                    {
                        report = $"Destination {dest.DestinationId} viewpoint {v} is incomplete.";
                        return false;
                    }
                }
            }

            report = "OK (8 destinations, 24 viewpoints validated)";
            return true;
        }
    }
}
