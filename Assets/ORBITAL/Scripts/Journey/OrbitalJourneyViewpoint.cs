using System;
using UnityEngine;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Standard three-stage educational viewpoint categories reused across every planet destination.
    /// </summary>
    public enum OrbitalJourneyViewpointType
    {
        Overview = 0,
        HighlightFeature = 1,
        ScientificDiscovery = 2
    }

    /// <summary>
    /// Data-driven configuration for a single fixed orbital observation viewpoint inside a planet journey.
    /// Framed strictly relative to the stationary Cardboard observer so 3DoF head tracking stays undisturbed.
    /// </summary>
    [Serializable]
    public sealed class OrbitalJourneyViewpoint
    {
        [Header("Identity & Vietnamese Copy")]
        [SerializeField] private OrbitalJourneyViewpointType viewpointType = OrbitalJourneyViewpointType.Overview;
        [SerializeField] private string viewpointId = string.Empty;
        [SerializeField] private string titleVietnamese = string.Empty;
        [SerializeField] private string topicBadgeVietnamese = "TOÀN CẢNH";
        [SerializeField, TextArea(2, 5)] private string summaryVietnamese = string.Empty;
        [SerializeField, TextArea(2, 4)] private string[] subtitleLinesVietnamese = Array.Empty<string>();
        [SerializeField, Min(1.5f)] private float subtitleSegmentSeconds = 5.0f;

        [Header("Optional Narration Audio (Never Fallback to BGM)")]
        [SerializeField] private AudioClip optionalNarrationClip;

        [Header("Stationary Diorama Framing Relative to Eye")]
        [SerializeField] private Vector3 planetOffsetFromEye = new Vector3(0f, 0.42f, 3.35f);
        [SerializeField] private Vector3 planetLocalEulerAngles = new Vector3(0f, 180f, 0f);
        [SerializeField, Min(0.35f)] private float dioramaScaleMultiplier = 1.0f;
        [SerializeField] private bool showCloudsLayer = true;
        [SerializeField] private bool useAlternatePlanetMaterial;
        [SerializeField] private bool showPlanetaryRings = true;
        [SerializeField] private bool showCompanionMoons = true;

        [Header("Optional On-Demand Prop Framing")]
        [SerializeField] private bool showDestinationProp;
        [SerializeField] private Vector3 propOffsetFromEye = new Vector3(0.95f, 0.24f, 2.75f);
        [SerializeField] private Vector3 propEulerAngles = new Vector3(8f, -38f, 4f);
        [SerializeField, Min(0.25f)] private float propScaleMultiplier = 1.0f;

        public OrbitalJourneyViewpointType ViewpointType => viewpointType;
        public string ViewpointId => viewpointId;
        public string TitleVietnamese => titleVietnamese;
        public string TopicBadgeVietnamese => topicBadgeVietnamese;
        public string SummaryVietnamese => summaryVietnamese;
        public string[] SubtitleLinesVietnamese => subtitleLinesVietnamese ?? Array.Empty<string>();
        public float SubtitleSegmentSeconds => Mathf.Max(1.5f, subtitleSegmentSeconds);
        public AudioClip OptionalNarrationClip => optionalNarrationClip;

        public Vector3 PlanetOffsetFromEye => planetOffsetFromEye;
        public Vector3 PlanetLocalEulerAngles => planetLocalEulerAngles;
        public float DioramaScaleMultiplier => Mathf.Max(0.35f, dioramaScaleMultiplier);
        public bool ShowCloudsLayer => showCloudsLayer;
        public bool UseAlternatePlanetMaterial => useAlternatePlanetMaterial;
        public bool ShowPlanetaryRings => showPlanetaryRings;
        public bool ShowCompanionMoons => showCompanionMoons;

        public bool ShowDestinationProp => showDestinationProp;
        public Vector3 PropOffsetFromEye => propOffsetFromEye;
        public Vector3 PropEulerAngles => propEulerAngles;
        public float PropScaleMultiplier => Mathf.Max(0.25f, propScaleMultiplier);

        public void Configure(
            OrbitalJourneyViewpointType type,
            string id,
            string titleVi,
            string badgeVi,
            string summaryVi,
            string[] subtitlesVi,
            Vector3 planetOffset,
            Vector3 planetEuler,
            float scaleMultiplier = 1.0f,
            bool cloudsVisible = true,
            bool useAltMaterial = false,
            bool ringsVisible = true,
            bool moonsVisible = true,
            bool propVisible = false,
            Vector3 propOffset = default,
            Vector3 propEuler = default,
            float propScale = 1.0f,
            float subtitleSeconds = 5.0f,
            AudioClip narrationClip = null)
        {
            viewpointType = type;
            viewpointId = id ?? string.Empty;
            titleVietnamese = titleVi ?? string.Empty;
            topicBadgeVietnamese = string.IsNullOrWhiteSpace(badgeVi) ? GetDefaultBadge(type) : badgeVi;
            summaryVietnamese = summaryVi ?? string.Empty;
            subtitleLinesVietnamese = subtitlesVi ?? Array.Empty<string>();
            subtitleSegmentSeconds = Mathf.Max(1.5f, subtitleSeconds);
            optionalNarrationClip = narrationClip;

            planetOffsetFromEye = planetOffset;
            planetLocalEulerAngles = planetEuler;
            dioramaScaleMultiplier = Mathf.Max(0.35f, scaleMultiplier);
            showCloudsLayer = cloudsVisible;
            useAlternatePlanetMaterial = useAltMaterial;
            showPlanetaryRings = ringsVisible;
            showCompanionMoons = moonsVisible;

            showDestinationProp = propVisible;
            propOffsetFromEye = propOffset == default ? new Vector3(0.95f, 0.24f, 2.75f) : propOffset;
            propEulerAngles = propEuler == default ? new Vector3(8f, -38f, 4f) : propEuler;
            propScaleMultiplier = Mathf.Max(0.25f, propScale);
        }

        public string GetSubtitleAt(int index)
        {
            if (subtitleLinesVietnamese == null || subtitleLinesVietnamese.Length == 0)
            {
                return summaryVietnamese ?? string.Empty;
            }

            int safeIndex = Mathf.Clamp(index, 0, subtitleLinesVietnamese.Length - 1);
            return subtitleLinesVietnamese[safeIndex] ?? string.Empty;
        }

        public static string GetDefaultBadge(OrbitalJourneyViewpointType type)
        {
            switch (type)
            {
                case OrbitalJourneyViewpointType.Overview:
                    return "TOÀN CẢNH";
                case OrbitalJourneyViewpointType.HighlightFeature:
                    return "ĐẶC ĐIỂM NỔI BẬT";
                case OrbitalJourneyViewpointType.ScientificDiscovery:
                    return "KHÁM PHÁ KHOA HỌC";
                default:
                    return "KHÁM PHÁ";
            }
        }
    }
}
