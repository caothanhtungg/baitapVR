using System;
using ORBITAL.Gaze;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Journey
{
    /// <summary>
    /// World Space Vietnamese HUD for the Space Journey experience (<c>HÀNH TRÌNH VŨ TRỤ</c>).
    /// Renders destination headers, topic tabs, concise narrative cards, narration subtitles,
    /// optional audio status/toggle, and Gaze/Controller navigation controls using Inter-Vietnamese SDF.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalJourneyHUD : MonoBehaviour
    {
        [Header("Root & Accent")]
        [SerializeField] private GameObject hudRoot;
        [SerializeField] private Image headerAccentBar;

        [Header("Vietnamese Educational Display")]
        [SerializeField] private TMP_Text destinationTitleText;
        [SerializeField] private TMP_Text viewpointCounterText;
        [SerializeField] private TMP_Text viewpointHeadingText;
        [SerializeField] private TMP_Text narrationSummaryText;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private TMP_Text propBadgeText;
        [SerializeField] private TMP_Text controlsHintText;

        [Header("Topic Selector Controls")]
        [SerializeField] private OrbitalGazeActionButton topicOverviewButton;
        [SerializeField] private OrbitalGazeActionButton topicFeatureButton;
        [SerializeField] private OrbitalGazeActionButton topicScienceButton;

        [Header("Navigation & Audio Controls")]
        [SerializeField] private OrbitalGazeActionButton previousPlanetButton;
        [SerializeField] private OrbitalGazeActionButton previousViewpointButton;
        [SerializeField] private OrbitalGazeActionButton nextViewpointButton;
        [SerializeField] private OrbitalGazeActionButton nextPlanetButton;
        [SerializeField] private OrbitalGazeActionButton returnHubButton;
        [SerializeField] private OrbitalGazeActionButton audioToggleButton;

        [Header("Earth Surface Mode Control (Daymap / Nightmap)")]
        [SerializeField] private OrbitalGazeActionButton earthSurfaceModeButton;

        private bool _isSubscribed;
        private bool _isEarthSurfaceNightMap;
        private OrbitalGazeActionButton[] _allButtons;

        public GameObject HudRoot => hudRoot;
        public TMP_Text DestinationTitleText => destinationTitleText;
        public TMP_Text ViewpointCounterText => viewpointCounterText;
        public TMP_Text ViewpointHeadingText => viewpointHeadingText;
        public TMP_Text NarrationSummaryText => narrationSummaryText;
        public TMP_Text SubtitleText => subtitleText;
        public TMP_Text PropBadgeText => propBadgeText;
        public TMP_Text ControlsHintText => controlsHintText;

        public OrbitalGazeActionButton TopicOverviewButton => topicOverviewButton;
        public OrbitalGazeActionButton TopicFeatureButton => topicFeatureButton;
        public OrbitalGazeActionButton TopicScienceButton => topicScienceButton;
        public OrbitalGazeActionButton PreviousPlanetButton => previousPlanetButton;
        public OrbitalGazeActionButton PreviousViewpointButton => previousViewpointButton;
        public OrbitalGazeActionButton NextViewpointButton => nextViewpointButton;
        public OrbitalGazeActionButton NextPlanetButton => nextPlanetButton;
        public OrbitalGazeActionButton ReturnHubButton => returnHubButton;
        public OrbitalGazeActionButton AudioToggleButton => audioToggleButton;
        public OrbitalGazeActionButton EarthSurfaceModeButton => earthSurfaceModeButton;
        public bool IsEarthSurfaceNightMap => _isEarthSurfaceNightMap;

        public event Action<int> OnTopicSelected;
        public event Action OnPreviousViewpointRequested;
        public event Action OnNextViewpointRequested;
        public event Action OnPreviousPlanetRequested;
        public event Action OnNextPlanetRequested;
        public event Action OnReturnToHubRequested;
        public event Action OnToggleAudioRequested;
        public event Action OnEarthSurfaceModeToggleRequested;

        private void Awake()
        {
            if (hudRoot == null)
            {
                hudRoot = gameObject;
            }
            RebuildButtonCache();
        }

        private void OnEnable()
        {
            SubscribeButtons();
        }

        private void OnDisable()
        {
            UnsubscribeButtons();
        }

        private void OnDestroy()
        {
            UnsubscribeButtons();
            OnTopicSelected = null;
            OnPreviousViewpointRequested = null;
            OnNextViewpointRequested = null;
            OnPreviousPlanetRequested = null;
            OnNextPlanetRequested = null;
            OnReturnToHubRequested = null;
            OnToggleAudioRequested = null;
            OnEarthSurfaceModeToggleRequested = null;
        }

        public void ConfigureSurfaceModeControl(OrbitalGazeActionButton btnEarthSurfaceMode)
        {
            UnsubscribeButtons();
            earthSurfaceModeButton = btnEarthSurfaceMode;
            RebuildButtonCache();
            UpdateEarthSurfaceMode(_isEarthSurfaceNightMap);
            if (isActiveAndEnabled)
            {
                SubscribeButtons();
            }
        }

        public void UpdateEarthSurfaceMode(bool isNightMap)
        {
            _isEarthSurfaceNightMap = isNightMap;
            if (earthSurfaceModeButton != null)
            {
                earthSurfaceModeButton.SetLabel(isNightMap
                    ? "BAN ĐÊM (Nightmap)"
                    : "BAN NGÀY (Daymap)");
                earthSurfaceModeButton.SetSelected(isNightMap);
            }
        }

        public void ConfigureReferences(
            GameObject root,
            Image accentBar,
            TMP_Text destTitle,
            TMP_Text vpCounter,
            TMP_Text vpHeading,
            TMP_Text summary,
            TMP_Text subtitle,
            TMP_Text propBadge,
            TMP_Text controlsHint,
            OrbitalGazeActionButton btnTopicOverview,
            OrbitalGazeActionButton btnTopicFeature,
            OrbitalGazeActionButton btnTopicScience,
            OrbitalGazeActionButton btnPrevPlanet,
            OrbitalGazeActionButton btnPrevViewpoint,
            OrbitalGazeActionButton btnNextViewpoint,
            OrbitalGazeActionButton btnNextPlanet,
            OrbitalGazeActionButton btnReturnHub,
            OrbitalGazeActionButton btnAudioToggle = null)
        {
            UnsubscribeButtons();

            hudRoot = root != null ? root : gameObject;
            headerAccentBar = accentBar;
            destinationTitleText = destTitle;
            viewpointCounterText = vpCounter;
            viewpointHeadingText = vpHeading;
            narrationSummaryText = summary;
            subtitleText = subtitle;
            propBadgeText = propBadge;
            controlsHintText = controlsHint;

            topicOverviewButton = btnTopicOverview;
            topicFeatureButton = btnTopicFeature;
            topicScienceButton = btnTopicScience;
            previousPlanetButton = btnPrevPlanet;
            previousViewpointButton = btnPrevViewpoint;
            nextViewpointButton = btnNextViewpoint;
            nextPlanetButton = btnNextPlanet;
            returnHubButton = btnReturnHub;
            audioToggleButton = btnAudioToggle;

            RebuildButtonCache();
            if (isActiveAndEnabled)
            {
                SubscribeButtons();
            }
        }

        public void ShowViewpoint(
            OrbitalJourneyDestination destination,
            int destinationIndex,
            int totalDestinations,
            OrbitalJourneyViewpoint viewpoint,
            int viewpointIndex,
            bool hasAudioClip,
            bool isAudioPlaying)
        {
            if (destination == null || viewpoint == null)
            {
                return;
            }

            if (headerAccentBar != null && destination.PlanetDefinition != null)
            {
                headerAccentBar.color = destination.PlanetDefinition.AccentColor;
            }

            SetTextSafe(destinationTitleText, destination.JourneyTitleVietnamese);
            int safeTotalDest = Mathf.Max(1, totalDestinations);
            int safeTotalVp = Mathf.Max(1, destination.ViewpointCount);
            SetTextSafe(
                viewpointCounterText,
                $"Hành tinh {destinationIndex + 1}/{safeTotalDest} • Góc nhìn {viewpointIndex + 1}/{safeTotalVp}");

            SetTextSafe(viewpointHeadingText, $"{viewpoint.TopicBadgeVietnamese}: {viewpoint.TitleVietnamese}");
            SetTextSafe(narrationSummaryText, viewpoint.SummaryVietnamese);
            SetTextSafe(subtitleText, $"Phụ đề: {viewpoint.GetSubtitleAt(0)}");

            UpdatePropBadge(destination, viewpoint);
            SetTextSafe(
                controlsHintText,
                "Giữ ánh nhìn hoặc nhấn A / E trên nút • Nhấn B / Back để về Hệ Mặt Trời");

            UpdateTopicSelectionVisuals(viewpointIndex);
            UpdateAudioState(hasAudioClip, isAudioPlaying);

            bool isEarth = string.Equals(destination.DestinationId, "earth", StringComparison.OrdinalIgnoreCase);
            if (earthSurfaceModeButton != null && earthSurfaceModeButton.gameObject.activeSelf != isEarth)
            {
                earthSurfaceModeButton.gameObject.SetActive(isEarth);
            }

            if (destinationTitleText != null)
            {
                destinationTitleText.fontSize = isEarth ? 29f : 32f;
                if (destinationTitleText.rectTransform != null)
                {
                    destinationTitleText.rectTransform.anchoredPosition = new Vector2(isEarth ? -336f : -248f, 224f);
                    destinationTitleText.rectTransform.sizeDelta = new Vector2(isEarth ? 430f : 604f, 46f);
                }
            }

            if (viewpointCounterText != null)
            {
                viewpointCounterText.fontSize = isEarth ? 17.5f : 18.5f;
                if (viewpointCounterText.rectTransform != null)
                {
                    viewpointCounterText.rectTransform.anchoredPosition = new Vector2(isEarth ? 236f : 212f, 224f);
                    viewpointCounterText.rectTransform.sizeDelta = new Vector2(isEarth ? 272f : 316f, 44f);
                }
            }

            UpdateEarthSurfaceMode(_isEarthSurfaceNightMap);
        }

        public void SetSubtitleLine(string line)
        {
            SetTextSafe(subtitleText, string.IsNullOrWhiteSpace(line) ? string.Empty : $"Phụ đề: {line}");
        }

        public void UpdateAudioState(bool hasAudioClip, bool isAudioPlaying)
        {
            if (audioToggleButton == null)
            {
                return;
            }

            audioToggleButton.SetInteractable(hasAudioClip);
            audioToggleButton.SetSelected(hasAudioClip && isAudioPlaying);
            if (!hasAudioClip)
            {
                audioToggleButton.SetLabel("Phụ đề bật");
            }
            else
            {
                audioToggleButton.SetLabel(isAudioPlaying ? "Tạm dừng lời" : "Nghe thuyết minh");
            }
        }

        public void SetInteractiveButtonsEnabled(bool enabled)
        {
            RebuildButtonCache();
            for (int i = 0; i < _allButtons.Length; i++)
            {
                OrbitalGazeActionButton btn = _allButtons[i];
                if (btn == null)
                {
                    continue;
                }

                // Audio toggle stays interactable-managed by clip availability.
                if (ReferenceEquals(btn, audioToggleButton))
                {
                    continue;
                }

                btn.SetInteractable(enabled);
            }
        }

        private void UpdateTopicSelectionVisuals(int activeIndex)
        {
            if (topicOverviewButton != null) topicOverviewButton.SetSelected(activeIndex == 0);
            if (topicFeatureButton != null) topicFeatureButton.SetSelected(activeIndex == 1);
            if (topicScienceButton != null) topicScienceButton.SetSelected(activeIndex == 2);
        }

        private void UpdatePropBadge(OrbitalJourneyDestination destination, OrbitalJourneyViewpoint viewpoint)
        {
            if (propBadgeText == null)
            {
                return;
            }

            if (viewpoint.ShowDestinationProp && !string.IsNullOrWhiteSpace(destination.PropCaptionVietnamese))
            {
                SetTextSafe(propBadgeText, $"Khám phá 3D: {destination.PropCaptionVietnamese}");
                return;
            }

            if (viewpoint.ShowCompanionMoons && destination.CompanionMoons.Length > 0)
            {
                if (destination.CompanionMoons.Length == 1)
                {
                    SetTextSafe(propBadgeText, $"Vệ tinh quan sát: {destination.CompanionMoons[0].MoonNameVietnamese}");
                }
                else
                {
                    SetTextSafe(
                        propBadgeText,
                        $"Vệ tinh quan sát: {destination.CompanionMoons[0].MoonNameVietnamese}, {destination.CompanionMoons[1].MoonNameVietnamese}");
                }
                return;
            }

            if (destination.PlanetDefinition != null)
            {
                SetTextSafe(
                    propBadgeText,
                    $"{destination.PlanetDefinition.ClassificationVietnamese} • Đường kính: {destination.PlanetDefinition.MeanDiameterDisplay}");
            }
            else
            {
                SetTextSafe(propBadgeText, string.Empty);
            }
        }

        private void SubscribeButtons()
        {
            if (_isSubscribed)
            {
                return;
            }

            if (topicOverviewButton != null) topicOverviewButton.OnActivated += HandleTopicOverviewClicked;
            if (topicFeatureButton != null) topicFeatureButton.OnActivated += HandleTopicFeatureClicked;
            if (topicScienceButton != null) topicScienceButton.OnActivated += HandleTopicScienceClicked;
            if (previousPlanetButton != null) previousPlanetButton.OnActivated += HandlePreviousPlanetClicked;
            if (previousViewpointButton != null) previousViewpointButton.OnActivated += HandlePreviousViewpointClicked;
            if (nextViewpointButton != null) nextViewpointButton.OnActivated += HandleNextViewpointClicked;
            if (nextPlanetButton != null) nextPlanetButton.OnActivated += HandleNextPlanetClicked;
            if (returnHubButton != null) returnHubButton.OnActivated += HandleReturnHubClicked;
            if (audioToggleButton != null) audioToggleButton.OnActivated += HandleAudioToggleClicked;
            if (earthSurfaceModeButton != null) earthSurfaceModeButton.OnActivated += HandleEarthSurfaceModeClicked;

            _isSubscribed = true;
        }

        private void UnsubscribeButtons()
        {
            if (!_isSubscribed)
            {
                return;
            }

            if (topicOverviewButton != null) topicOverviewButton.OnActivated -= HandleTopicOverviewClicked;
            if (topicFeatureButton != null) topicFeatureButton.OnActivated -= HandleTopicFeatureClicked;
            if (topicScienceButton != null) topicScienceButton.OnActivated -= HandleTopicScienceClicked;
            if (previousPlanetButton != null) previousPlanetButton.OnActivated -= HandlePreviousPlanetClicked;
            if (previousViewpointButton != null) previousViewpointButton.OnActivated -= HandlePreviousViewpointClicked;
            if (nextViewpointButton != null) nextViewpointButton.OnActivated -= HandleNextViewpointClicked;
            if (nextPlanetButton != null) nextPlanetButton.OnActivated -= HandleNextPlanetClicked;
            if (returnHubButton != null) returnHubButton.OnActivated -= HandleReturnHubClicked;
            if (audioToggleButton != null) audioToggleButton.OnActivated -= HandleAudioToggleClicked;
            if (earthSurfaceModeButton != null) earthSurfaceModeButton.OnActivated -= HandleEarthSurfaceModeClicked;

            _isSubscribed = false;
        }

        private void RebuildButtonCache()
        {
            _allButtons = new[]
            {
                topicOverviewButton,
                topicFeatureButton,
                topicScienceButton,
                previousPlanetButton,
                previousViewpointButton,
                nextViewpointButton,
                nextPlanetButton,
                returnHubButton,
                audioToggleButton,
                earthSurfaceModeButton
            };
        }

        private void HandleTopicOverviewClicked() => OnTopicSelected?.Invoke(0);
        private void HandleTopicFeatureClicked() => OnTopicSelected?.Invoke(1);
        private void HandleTopicScienceClicked() => OnTopicSelected?.Invoke(2);
        private void HandlePreviousPlanetClicked() => OnPreviousPlanetRequested?.Invoke();
        private void HandlePreviousViewpointClicked() => OnPreviousViewpointRequested?.Invoke();
        private void HandleNextViewpointClicked() => OnNextViewpointRequested?.Invoke();
        private void HandleNextPlanetClicked() => OnNextPlanetRequested?.Invoke();
        private void HandleReturnHubClicked() => OnReturnToHubRequested?.Invoke();
        private void HandleAudioToggleClicked() => OnToggleAudioRequested?.Invoke();
        private void HandleEarthSurfaceModeClicked() => OnEarthSurfaceModeToggleRequested?.Invoke();

        private static void SetTextSafe(TMP_Text label, string text)
        {
            if (label != null)
            {
                label.text = text ?? string.Empty;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
