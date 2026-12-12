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

        [Header("VR Planet Exhibit Placard (Optional Curved Layout)")]
        [SerializeField] private TMP_Text exhibitSubtitleText;
        [SerializeField] private TMP_Text audioIndicatorText;
        [SerializeField] private TMP_Text diameterValueText;
        [SerializeField] private TMP_Text diameterSubText;
        [SerializeField] private TMP_Text distanceValueText;
        [SerializeField] private TMP_Text orbitalPeriodValueText;
        [SerializeField] private TMP_Text moonsValueText;
        [SerializeField] private TMP_Text[] factCardTexts = Array.Empty<TMP_Text>();
        [SerializeField] private OrbitalGazeActionButton openCreatorDockButton;
        [SerializeField] private OrbitalGazeActionButton openVrSettingsDockButton;
        [SerializeField] private GameObject placardBodyRoot;
        [SerializeField] private OrbitalGazeActionButton togglePlacardVisibilityButton;
        [SerializeField] private GameObject subtitlePillRoot;
        [SerializeField] private ORBITAL.UI.VRExhibitPanelToggle exhibitPanelToggle;
        [SerializeField] private ORBITAL.UI.VRAudioTourController audioTourController;
        [SerializeField] private ORBITAL.UI.VRAutoSubtitleManager autoSubtitleManager;

        private bool _isSubscribed;
        private bool _isEarthSurfaceNightMap;
        private bool _isPlacardCollapsed;
        private bool _isNarrating;
        private OrbitalGazeActionButton[] _allButtons;

        public event Action OnOpenCreatorRequested;
        public event Action OnOpenVrSettingsRequested;

        public bool IsPlacardCollapsed => exhibitPanelToggle != null ? exhibitPanelToggle.IsCollapsed : _isPlacardCollapsed;
        public OrbitalGazeActionButton TogglePlacardVisibilityButton => togglePlacardVisibilityButton;
        public ORBITAL.UI.VRExhibitPanelToggle ExhibitPanelToggle => exhibitPanelToggle;
        public ORBITAL.UI.VRAudioTourController AudioTourController => audioTourController;
        public ORBITAL.UI.VRAutoSubtitleManager AutoSubtitleManager => autoSubtitleManager;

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
            if (exhibitPanelToggle != null)
            {
                exhibitPanelToggle.SetCollapsedImmediate(false);
            }
            else if (_isPlacardCollapsed)
            {
                SetPlacardCollapsed(false);
            }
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
            OnOpenCreatorRequested = null;
            OnOpenVrSettingsRequested = null;
        }

        public void ConfigureExhibitPlacard(
            TMP_Text subtitleBanner,
            TMP_Text audioIndicator,
            TMP_Text diameterVal,
            TMP_Text diameterSub,
            TMP_Text distanceVal,
            TMP_Text orbitalPeriodVal,
            TMP_Text moonsVal,
            TMP_Text[] factCards,
            OrbitalGazeActionButton creatorDockBtn,
            OrbitalGazeActionButton vrSettingsDockBtn,
            GameObject placardBody = null,
            OrbitalGazeActionButton togglePlacardBtn = null,
            GameObject subtitlePill = null)
        {
            UnsubscribeButtons();
            exhibitSubtitleText = subtitleBanner;
            audioIndicatorText = audioIndicator;
            diameterValueText = diameterVal;
            diameterSubText = diameterSub;
            distanceValueText = distanceVal;
            orbitalPeriodValueText = orbitalPeriodVal;
            moonsValueText = moonsVal;
            factCardTexts = factCards ?? Array.Empty<TMP_Text>();
            openCreatorDockButton = creatorDockBtn;
            openVrSettingsDockButton = vrSettingsDockBtn;
            placardBodyRoot = placardBody;
            togglePlacardVisibilityButton = togglePlacardBtn;
            subtitlePillRoot = subtitlePill;
            RebuildButtonCache();
            if (isActiveAndEnabled)
            {
                SubscribeButtons();
            }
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

        public void ConfigureExhibitPanelToggle(ORBITAL.UI.VRExhibitPanelToggle panelToggle)
        {
            UnsubscribeButtons();
            exhibitPanelToggle = panelToggle;
            RebuildButtonCache();
            if (isActiveAndEnabled)
            {
                SubscribeButtons();
            }
        }

        public void ConfigureAudioTourController(ORBITAL.UI.VRAudioTourController controller)
        {
            UnsubscribeButtons();
            audioTourController = controller;
            RebuildButtonCache();
            if (isActiveAndEnabled)
            {
                SubscribeButtons();
            }
        }

        public void ConfigureAutoSubtitleManager(ORBITAL.UI.VRAutoSubtitleManager manager)
        {
            autoSubtitleManager = manager;
            SyncSubtitlePillVisibility();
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

            bool isExhibitPlacard = diameterValueText != null;
            var planet = destination.PlanetDefinition;
            if (isExhibitPlacard && planet != null)
            {
                SetTextSafe(
                    destinationTitleText,
                    $"ĐIỂM DỪNG {planet.OrderFromSun}: {planet.VietnameseName.ToUpperInvariant()}");
                SetTextSafe(exhibitSubtitleText, planet.ShortIntroductionVietnamese);
                PopulateExhibitColumns(destination, planet);
                UpdatePrevNextPlanetLabels(planet.OrderFromSun);
                UpdateMoonButtonLabel(destination, viewpointIndex);
            }
            else
            {
                SetTextSafe(destinationTitleText, destination.JourneyTitleVietnamese);
            }

            int safeTotalDest = Mathf.Max(1, totalDestinations);
            int safeTotalVp = Mathf.Max(1, destination.ViewpointCount);
            SetTextSafe(
                viewpointCounterText,
                $"Hành tinh {destinationIndex + 1}/{safeTotalDest} • Góc nhìn {viewpointIndex + 1}/{safeTotalVp}");

            SetTextSafe(viewpointHeadingText, $"{viewpoint.TopicBadgeVietnamese}: {viewpoint.TitleVietnamese}");
            SetTextSafe(narrationSummaryText, viewpoint.SummaryVietnamese);
            if (autoSubtitleManager == null)
            {
                SetTextSafe(subtitleText, $"Phụ đề: {viewpoint.GetSubtitleAt(0)}");
            }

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

            if (!isExhibitPlacard)
            {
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
            }

            UpdateEarthSurfaceMode(_isEarthSurfaceNightMap);
        }

        public void SetSubtitleLine(string line)
        {
            if (autoSubtitleManager == null)
            {
                SetTextSafe(subtitleText, string.IsNullOrWhiteSpace(line) ? string.Empty : $"Phụ đề: {line}");
            }
            SyncSubtitlePillVisibility();
        }

        public void UpdateAudioState(bool hasAudioClip, bool isAudioPlaying)
        {
            _isNarrating = isAudioPlaying;
            if (audioTourController != null)
            {
                SyncSubtitlePillVisibility();
                return;
            }

            if (audioIndicatorText != null)
            {
                audioIndicatorText.text = (hasAudioClip && isAudioPlaying)
                    ? "ĐANG PHÁT THUYẾT MINH • GIỌNG ĐỌC AI"
                    : (isAudioPlaying ? "ĐANG HIỆN THUYẾT MINH • PHỤ ĐỀ" : "THUYẾT MINH ĐANG TẮT");
            }

            if (audioToggleButton != null)
            {
                if (subtitlePillRoot != null)
                {
                    audioToggleButton.SetInteractable(true);
                    audioToggleButton.SetSelected(isAudioPlaying);
                    audioToggleButton.SetLabel("THUYẾT MINH");
                }
                else
                {
                    audioToggleButton.SetInteractable(hasAudioClip);
                    audioToggleButton.SetSelected(hasAudioClip && isAudioPlaying);
                    if (!hasAudioClip)
                    {
                        audioToggleButton.SetLabel("NGHE THUYẾT MINH");
                    }
                    else
                    {
                        audioToggleButton.SetLabel(isAudioPlaying ? "TẠM DỪNG THUYẾT MINH" : "NGHE THUYẾT MINH");
                    }
                }
            }

            SyncSubtitlePillVisibility();
        }

        private void SyncSubtitlePillVisibility()
        {
            if (subtitlePillRoot != null)
            {
                if (audioTourController != null || autoSubtitleManager != null)
                {
                    if (!subtitlePillRoot.activeSelf)
                    {
                        subtitlePillRoot.SetActive(true);
                    }
                    return;
                }

                bool hasSubtitle = subtitleText != null && !string.IsNullOrWhiteSpace(subtitleText.text);
                subtitlePillRoot.SetActive(_isNarrating && hasSubtitle);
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

                // Audio toggle stays interactable-managed by clip availability when VRAudioTourController is absent.
                if (ReferenceEquals(btn, audioToggleButton))
                {
                    if (audioTourController != null)
                    {
                        bool lockedByCollapse = enabled &&
                            exhibitPanelToggle != null &&
                            exhibitPanelToggle.IsCollapsed &&
                            exhibitPanelToggle.FullExhibitRect != null &&
                            btn.transform.IsChildOf(exhibitPanelToggle.FullExhibitRect);
                        if (!lockedByCollapse)
                        {
                            btn.SetInteractable(enabled);
                        }
                    }
                    continue;
                }

                // Collapsed full exhibit buttons must stay non-interactable while in Sightseeing Mode.
                if (enabled &&
                    exhibitPanelToggle != null &&
                    exhibitPanelToggle.IsCollapsed &&
                    exhibitPanelToggle.FullExhibitRect != null &&
                    btn.transform.IsChildOf(exhibitPanelToggle.FullExhibitRect))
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
            if (audioToggleButton != null && audioTourController == null) audioToggleButton.OnActivated += HandleAudioToggleClicked;
            if (earthSurfaceModeButton != null) earthSurfaceModeButton.OnActivated += HandleEarthSurfaceModeClicked;
            if (openCreatorDockButton != null) openCreatorDockButton.OnActivated += HandleOpenCreatorDockClicked;
            if (openVrSettingsDockButton != null) openVrSettingsDockButton.OnActivated += HandleOpenVrSettingsDockClicked;
            if (togglePlacardVisibilityButton != null && exhibitPanelToggle == null)
            {
                togglePlacardVisibilityButton.OnActivated += HandleTogglePlacardVisibilityClicked;
            }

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
            if (openCreatorDockButton != null) openCreatorDockButton.OnActivated -= HandleOpenCreatorDockClicked;
            if (openVrSettingsDockButton != null) openVrSettingsDockButton.OnActivated -= HandleOpenVrSettingsDockClicked;
            if (togglePlacardVisibilityButton != null) togglePlacardVisibilityButton.OnActivated -= HandleTogglePlacardVisibilityClicked;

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
                earthSurfaceModeButton,
                openCreatorDockButton,
                openVrSettingsDockButton,
                togglePlacardVisibilityButton
            };
        }

        private void PopulateExhibitColumns(OrbitalJourneyDestination destination, ORBITAL.SolarSystem.OrbitalPlanetDefinition planet)
        {
            SetTextSafe(diameterValueText, $"Đường kính: {planet.MeanDiameterDisplay}");
            if (diameterSubText != null)
            {
                double ratio = planet.MeanDiameterKm > 0 ? planet.MeanDiameterKm / 12742.0 : 1.0;
                diameterSubText.text = string.Equals(planet.PlanetId, "earth", StringComparison.OrdinalIgnoreCase)
                    ? "Hành tinh chuẩn (1.0x)"
                    : $"{ratio:0.0} lần Trái Đất";
            }

            SetTextSafe(distanceValueText, $"Khoảng cách:\n{planet.MeanDistanceDisplay}");
            SetTextSafe(orbitalPeriodValueText, $"Chu kỳ:\n{planet.OrbitalPeriodDisplay}");
            SetTextSafe(moonsValueText, $"Vệ tinh:\n{GetShortMoonSummary(destination)}");

            if (factCardTexts != null)
            {
                string[] facts = planet.InterestingFactsVietnamese;
                for (int i = 0; i < factCardTexts.Length; i++)
                {
                    if (factCardTexts[i] == null) continue;
                    string fact = (facts != null && i < facts.Length && !string.IsNullOrWhiteSpace(facts[i]))
                        ? $"• {facts[i]}"
                        : string.Empty;
                    factCardTexts[i].text = fact;
                }
            }
        }

        private void UpdatePrevNextPlanetLabels(int orderFromSun)
        {
            if (previousPlanetButton != null)
            {
                previousPlanetButton.SetLabel("TRƯỚC");
            }
            if (nextPlanetButton != null)
            {
                nextPlanetButton.SetLabel("TIẾP");
            }
        }

        private void UpdateMoonButtonLabel(OrbitalJourneyDestination destination, int viewpointIndex)
        {
            if (nextViewpointButton == null) return;
            if (destination.CompanionMoons != null && destination.CompanionMoons.Length > 0)
            {
                string moonName = destination.CompanionMoons[0].MoonNameVietnamese;
                nextViewpointButton.SetLabel($"VỆ TINH {moonName.ToUpperInvariant()}");
            }
            else
            {
                nextViewpointButton.SetLabel($"GÓC NHÌN ({viewpointIndex + 1}/3)");
            }
        }

        private static string GetShortMoonSummary(OrbitalJourneyDestination destination)
        {
            string id = destination.DestinationId != null ? destination.DestinationId.ToLowerInvariant() : string.Empty;
            switch (id)
            {
                case "mercury":
                case "venus":
                    return "0 vệ tinh";
                case "earth":
                    return "1 vệ tinh (Mặt Trăng)";
                case "mars":
                    return "2 vệ tinh (Phobos, Deimos)";
                case "jupiter":
                    return "95 vệ tinh";
                case "saturn":
                    return "146 vệ tinh";
                case "uranus":
                    return "28 vệ tinh";
                case "neptune":
                    return "16 vệ tinh";
                default:
                    return destination.CompanionMoons.Length > 0
                        ? $"{destination.CompanionMoons.Length} vệ tinh"
                        : "Đang cập nhật";
            }
        }

        private void HandleTogglePlacardVisibilityClicked()
        {
            SetPlacardCollapsed(!_isPlacardCollapsed);
        }

        private void SetPlacardCollapsed(bool collapsed)
        {
            _isPlacardCollapsed = collapsed;
            if (placardBodyRoot != null)
            {
                placardBodyRoot.SetActive(!_isPlacardCollapsed);
            }
            if (togglePlacardVisibilityButton != null)
            {
                togglePlacardVisibilityButton.SetLabel(_isPlacardCollapsed ? "HIỆN BẢNG" : "ẨN BẢNG");
                togglePlacardVisibilityButton.SetSelected(_isPlacardCollapsed);
            }
        }

        private void HandleOpenCreatorDockClicked()
        {
            OnOpenCreatorRequested?.Invoke();
            OnReturnToHubRequested?.Invoke();
            var creator = FindFirstObjectByType<ORBITAL.SolarSystem.OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            creator?.EnterCreatorMode(0);
        }

        private void HandleOpenVrSettingsDockClicked()
        {
            OnOpenVrSettingsRequested?.Invoke();
            var stereo = ORBITAL.VR.OrbitalDirectStereoVRController.ActiveInstance;
            if (stereo != null)
            {
                stereo.SetCalibrationOpen(!stereo.IsCalibrationOpen);
            }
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
