using System;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Immutable educational definition asset for a Solar System planet.
    /// Separates scientifically accurate astronomical values (NASA Solar System Exploration / NSSDCA)
    /// from illustrative compressed 3D display proportions used for comfortable Cardboard VR viewing.
    /// </summary>
    [CreateAssetMenu(fileName = "PlanetDefinition", menuName = "ORBITAL/Solar System/Planet Definition")]
    public sealed class OrbitalPlanetDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string planetId = string.Empty;
        [SerializeField] private string vietnameseName = string.Empty;
        [SerializeField] private string internationalName = string.Empty;
        [SerializeField, Range(1, 8)] private int orderFromSun = 1;
        [SerializeField] private string classificationVietnamese = string.Empty;

        [Header("Scientific Measurements (NASA NSSDCA / NASA Science)")]
        [SerializeField] private double meanDiameterKm;
        [SerializeField] private string meanDiameterDisplay = string.Empty;
        [SerializeField] private double meanDistanceFromSunKm;
        [SerializeField] private string meanDistanceDisplay = string.Empty;
        [SerializeField] private string orbitalPeriodDisplay = string.Empty;
        [SerializeField] private string rotationPeriodDisplay = string.Empty;

        [Header("Vietnamese Educational Content")]
        [SerializeField, TextArea(2, 4)] private string shortIntroductionVietnamese = string.Empty;
        [SerializeField, TextArea(2, 3)] private string[] interestingFactsVietnamese = new string[3];
        [SerializeField] private string[] dataSourceReferences = Array.Empty<string>();

        [Header("Visual & Compressed Model Layout (Not To Real Scale)")]
        [SerializeField] private Material planetMaterial;
        [SerializeField] private Material ringMaterial;
        [SerializeField] private Color accentColor = Color.white;
        [SerializeField] private Color hoverEmissionColor = new Color(0.25f, 0.45f, 0.7f, 1f);
        [SerializeField, Min(0.1f)] private float visualDiameterMeters = 0.5f;
        [SerializeField, Min(0.2f)] private float gazeColliderRadiusMeters = 0.36f;
        [SerializeField, Min(0.5f)] private float compressedOrbitRadiusMeters = 2.5f;
        [SerializeField, Range(0f, 360f)] private float initialOrbitAngleDegrees;
        [SerializeField] private float orbitAngularSpeedDegPerSec = 3f;
        [SerializeField] private float axialTiltDegrees;
        [SerializeField] private float axialSpinDegPerSec = 15f;
        [SerializeField] private bool hasPlanetaryRings;
        [SerializeField] private float ringInnerRadiusRatio = 1.28f;
        [SerializeField] private float ringOuterRadiusRatio = 2.15f;

        public string PlanetId => planetId;
        public string VietnameseName => vietnameseName;
        public string InternationalName => internationalName;
        public int OrderFromSun => orderFromSun;
        public string ClassificationVietnamese => classificationVietnamese;

        public double MeanDiameterKm => meanDiameterKm;
        public string MeanDiameterDisplay => meanDiameterDisplay;
        public double MeanDistanceFromSunKm => meanDistanceFromSunKm;
        public string MeanDistanceDisplay => meanDistanceDisplay;
        public string OrbitalPeriodDisplay => orbitalPeriodDisplay;
        public string RotationPeriodDisplay => rotationPeriodDisplay;

        public string ShortIntroductionVietnamese => shortIntroductionVietnamese;
        public IReadOnlyListFactsWrapper Facts => new IReadOnlyListFactsWrapper(interestingFactsVietnamese);
        public string[] InterestingFactsVietnamese => interestingFactsVietnamese ?? Array.Empty<string>();
        public string[] DataSourceReferences => dataSourceReferences ?? Array.Empty<string>();

        public Material PlanetMaterial => planetMaterial;
        public Material RingMaterial => ringMaterial;
        public Color AccentColor => accentColor;
        public Color HoverEmissionColor => hoverEmissionColor;
        public float VisualDiameterMeters => visualDiameterMeters;
        public float GazeColliderRadiusMeters => gazeColliderRadiusMeters;
        public float CompressedOrbitRadiusMeters => compressedOrbitRadiusMeters;
        public float InitialOrbitAngleDegrees => initialOrbitAngleDegrees;
        public float OrbitAngularSpeedDegPerSec => orbitAngularSpeedDegPerSec;
        public float AxialTiltDegrees => axialTiltDegrees;
        public float AxialSpinDegPerSec => axialSpinDegPerSec;
        public bool HasPlanetaryRings => hasPlanetaryRings;
        public float RingInnerRadiusRatio => ringInnerRadiusRatio;
        public float RingOuterRadiusRatio => ringOuterRadiusRatio;

        /// <summary>
        /// Zero-allocation value wrapper avoiding exposing mutable array lengths cleanly.
        /// </summary>
        public readonly struct IReadOnlyListFactsWrapper
        {
            private readonly string[] _items;
            public IReadOnlyListFactsWrapper(string[] items) => _items = items;
            public int Count => _items != null ? _items.Length : 0;
            public string this[int index] => _items != null && index >= 0 && index < _items.Length ? _items[index] : string.Empty;
        }

        /// <summary>
        /// Populates all fields cleanly from editor builders or isolated unit tests.
        /// </summary>
        public void ConfigureData(
            string id,
            string viName,
            string intlName,
            int order,
            string classificationVi,
            double diameterKm,
            string diameterDisplay,
            double distanceKm,
            string distanceDisplay,
            string orbitalPeriod,
            string rotationPeriod,
            string introVi,
            string[] factsVi,
            string[] sources,
            Material surfaceMat,
            Material optionalRingMat,
            Color tint,
            Color hoverTint,
            float visualDiameter,
            float colliderRadius,
            float orbitRadius,
            float startAngleDeg,
            float orbitSpeedDegPerSec,
            float tiltDeg,
            float spinDegPerSec,
            bool rings = false,
            float ringInnerRatio = 1.28f,
            float ringOuterRatio = 2.15f)
        {
            planetId = id ?? string.Empty;
            vietnameseName = viName ?? string.Empty;
            internationalName = intlName ?? string.Empty;
            orderFromSun = Mathf.Clamp(order, 1, 8);
            classificationVietnamese = classificationVi ?? string.Empty;

            meanDiameterKm = diameterKm;
            meanDiameterDisplay = diameterDisplay ?? string.Empty;
            meanDistanceFromSunKm = distanceKm;
            meanDistanceDisplay = distanceDisplay ?? string.Empty;
            orbitalPeriodDisplay = orbitalPeriod ?? string.Empty;
            rotationPeriodDisplay = rotationPeriod ?? string.Empty;

            shortIntroductionVietnamese = introVi ?? string.Empty;
            interestingFactsVietnamese = factsVi != null ? (string[])factsVi.Clone() : Array.Empty<string>();
            dataSourceReferences = sources != null ? (string[])sources.Clone() : Array.Empty<string>();

            planetMaterial = surfaceMat;
            ringMaterial = optionalRingMat;
            accentColor = tint;
            hoverEmissionColor = hoverTint;
            visualDiameterMeters = Mathf.Max(0.1f, visualDiameter);
            gazeColliderRadiusMeters = Mathf.Max(0.15f, colliderRadius);
            compressedOrbitRadiusMeters = Mathf.Max(0.5f, orbitRadius);
            initialOrbitAngleDegrees = Mathf.Repeat(startAngleDeg, 360f);
            orbitAngularSpeedDegPerSec = orbitSpeedDegPerSec;
            axialTiltDegrees = tiltDeg;
            axialSpinDegPerSec = spinDegPerSec;
            hasPlanetaryRings = rings;
            ringInnerRadiusRatio = ringInnerRatio;
            ringOuterRadiusRatio = ringOuterRatio;
        }
    }
}
