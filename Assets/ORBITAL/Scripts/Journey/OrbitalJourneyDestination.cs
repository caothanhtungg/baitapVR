using System;
using ORBITAL.SolarSystem;
using UnityEngine;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Lightweight companion moon preset activated strictly for a destination that actually has moons.
    /// Reuses a pooled sphere mesh and compressed moon textures without fabricating nonexistent moons.
    /// </summary>
    [Serializable]
    public sealed class OrbitalJourneyMoonSpec
    {
        [SerializeField] private string moonNameVietnamese = string.Empty;
        [SerializeField] private Material moonMaterial;
        [SerializeField] private Vector3 offsetFromEye = new Vector3(-0.98f, 0.56f, 2.95f);
        [SerializeField, Min(0.08f)] private float diameterMeters = 0.28f;
        [SerializeField] private float spinDegPerSec = 10f;

        [Header("Optional Elliptical Orbit Around Planet")]
        [SerializeField] private bool orbitAroundPlanet;
        [SerializeField, Min(0.2f)] private float orbitSemiMajorAxisMeters = 1.58f;
        [SerializeField, Range(0f, 0.85f)] private float orbitEccentricity = 0.32f;
        [SerializeField] private Vector3 orbitPlaneEulerAngles = new Vector3(-30f, 180f, -20f);
        [SerializeField] private float orbitStartAngleDegrees = 35f;
        [SerializeField] private float orbitAngularSpeedDegPerSec = 26f;

        public string MoonNameVietnamese => moonNameVietnamese;
        public Material MoonMaterial => moonMaterial;
        public Vector3 OffsetFromEye => offsetFromEye;
        public float DiameterMeters => Mathf.Max(0.08f, diameterMeters);
        public float SpinDegPerSec => spinDegPerSec;
        public bool OrbitAroundPlanet => orbitAroundPlanet;
        public float OrbitSemiMajorAxisMeters => Mathf.Max(0.2f, orbitSemiMajorAxisMeters);
        public float OrbitEccentricity => Mathf.Clamp(orbitEccentricity, 0f, 0.85f);
        public Vector3 OrbitPlaneEulerAngles => orbitPlaneEulerAngles;
        public float OrbitStartAngleDegrees => orbitStartAngleDegrees;
        public float OrbitAngularSpeedDegPerSec => orbitAngularSpeedDegPerSec;

        public void Configure(
            string nameVi,
            Material material,
            Vector3 offset,
            float diameter = 0.28f,
            float spinSpeed = 10f)
        {
            moonNameVietnamese = nameVi ?? string.Empty;
            moonMaterial = material;
            offsetFromEye = offset;
            diameterMeters = Mathf.Max(0.08f, diameter);
            spinDegPerSec = spinSpeed;
            orbitAroundPlanet = false;
        }

        public void ConfigureEllipticalOrbit(
            float semiMajorAxisMeters,
            float eccentricity,
            Vector3 planeEulerAngles,
            float startAngleDegrees,
            float angularSpeedDegPerSec)
        {
            orbitAroundPlanet = true;
            orbitSemiMajorAxisMeters = Mathf.Max(0.2f, semiMajorAxisMeters);
            orbitEccentricity = Mathf.Clamp(eccentricity, 0f, 0.85f);
            orbitPlaneEulerAngles = planeEulerAngles;
            orbitStartAngleDegrees = startAngleDegrees;
            orbitAngularSpeedDegPerSec = angularSpeedDegPerSec;
        }
    }

    /// <summary>
    /// Reusable ScriptableObject defining a complete Space Journey destination for one Solar System planet.
    /// Combines planet identity from <see cref="OrbitalPlanetDefinition"/> with 3 educational viewpoints,
    /// Vietnamese narration/subtitles, optional moon specs, and an optional on-demand 3D spacecraft/rover prop.
    /// </summary>
    [CreateAssetMenu(
        fileName = "JourneyDestination",
        menuName = "ORBITAL/Journey/Destination",
        order = 20)]
    public sealed class OrbitalJourneyDestination : ScriptableObject
    {
        [Header("Planet Link & Title")]
        [SerializeField] private OrbitalPlanetDefinition planetDefinition;
        [SerializeField] private string destinationId = string.Empty;
        [SerializeField] private string journeyTitleVietnamese = string.Empty;
        [SerializeField, TextArea(2, 4)] private string arrivalIntroVietnamese = string.Empty;

        [Header("Diorama & Optional Materials")]
        [SerializeField] private Material alternatePlanetMaterial;
        [SerializeField] private bool hasCloudLayer;
        [SerializeField, Min(0.6f)] private float basePlanetDiameterMeters = 1.48f;
        [SerializeField, Min(1.0f)] private float saturnRingDiameterMeters = 2.65f;

        [Header("Optional On-Demand Prop (Activated Only When Viewed)")]
        [SerializeField] private GameObject optionalPropPrefab;
        [SerializeField] private string propId = string.Empty;
        [SerializeField] private string propCaptionVietnamese = string.Empty;
        [SerializeField, Min(0.2f)] private float propNormalizedSizeMeters = 0.72f;

        [Header("Companion Moons (Scientifically Accurate)")]
        [SerializeField] private OrbitalJourneyMoonSpec[] companionMoons = Array.Empty<OrbitalJourneyMoonSpec>();

        [Header("Three Observation Viewpoints")]
        [SerializeField] private OrbitalJourneyViewpoint[] viewpoints = Array.Empty<OrbitalJourneyViewpoint>();

        public OrbitalPlanetDefinition PlanetDefinition => planetDefinition;
        public string DestinationId => !string.IsNullOrEmpty(destinationId)
            ? destinationId
            : (planetDefinition != null ? planetDefinition.PlanetId : string.Empty);
        public string JourneyTitleVietnamese => !string.IsNullOrEmpty(journeyTitleVietnamese)
            ? journeyTitleVietnamese
            : (planetDefinition != null ? $"Hành trình tới {planetDefinition.VietnameseName}" : string.Empty);
        public string ArrivalIntroVietnamese => arrivalIntroVietnamese;
        public Material AlternatePlanetMaterial => alternatePlanetMaterial;
        public bool HasCloudLayer => hasCloudLayer;
        public float BasePlanetDiameterMeters => Mathf.Max(0.6f, basePlanetDiameterMeters);
        public float SaturnRingDiameterMeters => Mathf.Max(1.0f, saturnRingDiameterMeters);
        public GameObject OptionalPropPrefab => optionalPropPrefab;
        public string PropId => propId;
        public string PropCaptionVietnamese => propCaptionVietnamese;
        public float PropNormalizedSizeMeters => Mathf.Max(0.2f, propNormalizedSizeMeters);
        public OrbitalJourneyMoonSpec[] CompanionMoons => companionMoons ?? Array.Empty<OrbitalJourneyMoonSpec>();
        public OrbitalJourneyViewpoint[] Viewpoints => viewpoints ?? Array.Empty<OrbitalJourneyViewpoint>();
        public int ViewpointCount => viewpoints != null ? viewpoints.Length : 0;

        public void Configure(
            OrbitalPlanetDefinition definition,
            string id,
            string titleVi,
            string arrivalIntroVi,
            OrbitalJourneyViewpoint[] destinationViewpoints,
            float basePlanetDiameter = 1.48f,
            float ringDiameter = 2.65f,
            Material altPlanetMaterial = null,
            bool cloudLayer = false,
            GameObject propPrefab = null,
            string propKey = "",
            string propCaptionVi = "",
            float propSizeMeters = 0.72f,
            OrbitalJourneyMoonSpec[] moons = null)
        {
            planetDefinition = definition;
            destinationId = id ?? (definition != null ? definition.PlanetId : string.Empty);
            journeyTitleVietnamese = titleVi ?? string.Empty;
            arrivalIntroVietnamese = arrivalIntroVi ?? string.Empty;
            alternatePlanetMaterial = altPlanetMaterial;
            hasCloudLayer = cloudLayer;
            basePlanetDiameterMeters = Mathf.Max(0.6f, basePlanetDiameter);
            saturnRingDiameterMeters = Mathf.Max(1.0f, ringDiameter);
            optionalPropPrefab = propPrefab;
            propId = propKey ?? string.Empty;
            propCaptionVietnamese = propCaptionVi ?? string.Empty;
            propNormalizedSizeMeters = Mathf.Max(0.2f, propSizeMeters);
            companionMoons = moons ?? Array.Empty<OrbitalJourneyMoonSpec>();
            viewpoints = destinationViewpoints ?? Array.Empty<OrbitalJourneyViewpoint>();
        }

        public OrbitalJourneyViewpoint GetViewpoint(int index)
        {
            if (viewpoints == null || viewpoints.Length == 0)
            {
                return null;
            }

            int wrapped = ((index % viewpoints.Length) + viewpoints.Length) % viewpoints.Length;
            return viewpoints[wrapped];
        }

        public int FindViewpointIndex(OrbitalJourneyViewpointType type)
        {
            if (viewpoints == null)
            {
                return -1;
            }

            for (int i = 0; i < viewpoints.Length; i++)
            {
                if (viewpoints[i] != null && viewpoints[i].ViewpointType == type)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
