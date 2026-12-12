using System;
using ORBITAL.Gaze;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// World Space Vietnamese educational information panel displayed inside <c>MainVRScene</c>
    /// when the user selects one of the eight planets. Uses <c>Inter-Vietnamese SDF</c>
    /// and binds gaze + controller close controls cleanly without heap churn.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalPlanetInfoPanel : MonoBehaviour
    {
        [Header("Root & Accent")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Image headerAccentBar;

        [Header("Required Vietnamese Educational Fields")]
        [SerializeField] private TMP_Text vietnameseNameText;
        [SerializeField] private TMP_Text internationalNameText;
        [SerializeField] private TMP_Text planetTypeText;
        [SerializeField] private TMP_Text meanDiameterText;
        [SerializeField] private TMP_Text meanDistanceText;
        [SerializeField] private TMP_Text orbitalPeriodText;
        [SerializeField] private TMP_Text rotationPeriodText;
        [SerializeField] private TMP_Text shortIntroductionText;
        [SerializeField] private TMP_Text factsText;
        [SerializeField] private TMP_Text footerNoticeText;

        [Header("Close Control")]
        [SerializeField] private OrbitalPlanetPanelCloseInteractable closeInteractable;
        [SerializeField] private Button optionalPointerCloseButton;

        [Header("Journey Action Control")]
        [SerializeField] private OrbitalGazeActionButton startJourneyInteractable;
        [SerializeField] private Button optionalPointerStartJourneyButton;

        [Header("Earth Surface Mode Control (Daymap / Nightmap)")]
        [SerializeField] private OrbitalGazeActionButton earthSurfaceModeInteractable;
        [SerializeField] private Button optionalPointerEarthSurfaceButton;

        private OrbitalPlanetPanelCloseInteractable _subscribedCloseInteractable;
        private Button _subscribedCloseButton;
        private OrbitalGazeActionButton _subscribedStartJourneyInteractable;
        private Button _subscribedStartJourneyButton;
        private OrbitalGazeActionButton _subscribedEarthSurfaceInteractable;
        private Button _subscribedEarthSurfaceButton;
        private bool _isEarthSurfaceNightMap;
        private ORBITAL.UI.VRUIAnimator _panelAnimator;

        public OrbitalPlanetDefinition CurrentDefinition { get; private set; }
        public bool IsOpen
        {
            get
            {
                ResolveAnimator();
                if (_panelAnimator != null && Application.isPlaying)
                {
                    return _panelAnimator.IsVisible;
                }
                return panelRoot != null ? panelRoot.activeSelf : gameObject.activeSelf;
            }
        }

        public TMP_Text VietnameseNameText => vietnameseNameText;
        public TMP_Text InternationalNameText => internationalNameText;
        public TMP_Text PlanetTypeText => planetTypeText;
        public TMP_Text MeanDiameterText => meanDiameterText;
        public TMP_Text MeanDistanceText => meanDistanceText;
        public TMP_Text OrbitalPeriodText => orbitalPeriodText;
        public TMP_Text RotationPeriodText => rotationPeriodText;
        public TMP_Text ShortIntroductionText => shortIntroductionText;
        public TMP_Text FactsText => factsText;
        public TMP_Text FooterNoticeText => footerNoticeText;
        public OrbitalPlanetPanelCloseInteractable CloseInteractable => closeInteractable;
        public OrbitalGazeActionButton StartJourneyInteractable => startJourneyInteractable;
        public OrbitalGazeActionButton EarthSurfaceModeInteractable => earthSurfaceModeInteractable;
        public bool IsEarthSurfaceNightMap => _isEarthSurfaceNightMap;

        public event Action OnCloseRequested;
        public event Action<OrbitalPlanetDefinition> OnStartJourneyRequested;
        public event Action OnEarthSurfaceModeToggleRequested;

        private void Awake()
        {
            if (panelRoot == null)
            {
                panelRoot = gameObject;
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnCloseRequested = null;
            OnStartJourneyRequested = null;
            OnEarthSurfaceModeToggleRequested = null;
        }

        public void ConfigureReferences(
            GameObject rootObj,
            Image accentBar,
            TMP_Text viName,
            TMP_Text intlName,
            TMP_Text typeText,
            TMP_Text diameterText,
            TMP_Text distanceText,
            TMP_Text orbitPeriod,
            TMP_Text spinPeriod,
            TMP_Text introText,
            TMP_Text factsBody,
            TMP_Text footerText,
            OrbitalPlanetPanelCloseInteractable closeTarget,
            Button optionalButton = null)
        {
            Unsubscribe();

            panelRoot = rootObj != null ? rootObj : gameObject;
            headerAccentBar = accentBar;
            vietnameseNameText = viName;
            internationalNameText = intlName;
            planetTypeText = typeText;
            meanDiameterText = diameterText;
            meanDistanceText = distanceText;
            orbitalPeriodText = orbitPeriod;
            rotationPeriodText = spinPeriod;
            shortIntroductionText = introText;
            factsText = factsBody;
            footerNoticeText = footerText;
            closeInteractable = closeTarget;
            optionalPointerCloseButton = optionalButton;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void ConfigureJourneyControl(
            OrbitalGazeActionButton startJourneyTarget,
            Button optionalPointerButton = null)
        {
            UnsubscribeStartJourneyControls();
            startJourneyInteractable = startJourneyTarget;
            optionalPointerStartJourneyButton = optionalPointerButton;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void ConfigureSurfaceModeControl(
            OrbitalGazeActionButton surfaceModeTarget,
            Button optionalPointerButton = null)
        {
            UnsubscribeEarthSurfaceControls();
            earthSurfaceModeInteractable = surfaceModeTarget;
            optionalPointerEarthSurfaceButton = optionalPointerButton;
            UpdateEarthSurfaceMode(_isEarthSurfaceNightMap);

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void UpdateEarthSurfaceMode(bool isNightMap)
        {
            _isEarthSurfaceNightMap = isNightMap;
            if (earthSurfaceModeInteractable != null)
            {
                earthSurfaceModeInteractable.SetLabel(isNightMap
                    ? "BỀ MẶT: BAN ĐÊM\n(Nightmap)"
                    : "BỀ MẶT: BAN NGÀY\n(Daymap)");
                earthSurfaceModeInteractable.SetSelected(isNightMap);
            }
        }

        /// <summary>
        /// Displays all nine Vietnamese educational fields for <paramref name="definition"/> and opens the panel.
        /// </summary>
        public void ShowPlanet(OrbitalPlanetDefinition definition, string scaleDisclaimerVi = null)
        {
            if (definition == null)
            {
                return;
            }

            CurrentDefinition = definition;

            if (headerAccentBar != null)
            {
                headerAccentBar.color = definition.AccentColor;
            }

            SetTextSafe(vietnameseNameText, definition.VietnameseName);
            SetTextSafe(internationalNameText, $"Tên quốc tế: {definition.InternationalName} (Hành tinh thứ {definition.OrderFromSun})");
            SetTextSafe(planetTypeText, $"Loại hành tinh: {definition.ClassificationVietnamese}");
            SetTextSafe(meanDiameterText, $"Đường kính trung bình: {definition.MeanDiameterDisplay}");
            SetTextSafe(meanDistanceText, $"Khoảng cách tới Mặt Trời: {definition.MeanDistanceDisplay}");
            SetTextSafe(orbitalPeriodText, $"Chu kỳ quỹ đạo: {definition.OrbitalPeriodDisplay}");
            SetTextSafe(rotationPeriodText, $"Chu kỳ tự quay: {definition.RotationPeriodDisplay}");
            SetTextSafe(shortIntroductionText, definition.ShortIntroductionVietnamese);

            string[] facts = definition.InterestingFactsVietnamese;
            string f0 = facts.Length > 0 ? facts[0] : string.Empty;
            string f1 = facts.Length > 1 ? facts[1] : string.Empty;
            string f2 = facts.Length > 2 ? facts[2] : string.Empty;
            SetTextSafe(
                factsText,
                $"Điểm thú vị:\n• {f0}\n• {f1}\n• {f2}");

            string sourceText = definition.DataSourceReferences.Length > 0
                ? $"Nguồn: {definition.DataSourceReferences[0]}"
                : "Nguồn: NASA Solar System Exploration";
            string disclaimer = string.IsNullOrWhiteSpace(scaleDisclaimerVi)
                ? OrbitalSolarSystemCatalog.DefaultScaleDisclaimerVietnamese
                : scaleDisclaimerVi;
            SetTextSafe(footerNoticeText, $"{disclaimer}\n{sourceText}");

            bool isEarth = string.Equals(definition.PlanetId, "earth", StringComparison.OrdinalIgnoreCase);
            if (earthSurfaceModeInteractable != null && earthSurfaceModeInteractable.gameObject.activeSelf != isEarth)
            {
                earthSurfaceModeInteractable.gameObject.SetActive(isEarth);
            }

            if (footerNoticeText != null && footerNoticeText.rectTransform != null)
            {
                footerNoticeText.fontSize = isEarth ? 15f : 16.5f;
                footerNoticeText.rectTransform.anchoredPosition = new Vector2(isEarth ? -298f : -190f, -296f);
                footerNoticeText.rectTransform.sizeDelta = new Vector2(isEarth ? 396f : 600f, 84f);
            }

            UpdateEarthSurfaceMode(_isEarthSurfaceNightMap);
            SetPanelVisible(true);
            Subscribe();
        }

        /// <summary>
        /// Hides the panel cleanly without destroying scene objects.
        /// </summary>
        public void HidePanel()
        {
            SetPanelVisible(false);
        }

        public void RequestClose()
        {
            HidePanel();
            OnCloseRequested?.Invoke();
        }

        public void RequestStartJourney()
        {
            if (CurrentDefinition == null)
            {
                return;
            }

            OnStartJourneyRequested?.Invoke(CurrentDefinition);
        }

        public void RequestEarthSurfaceModeToggle()
        {
            OnEarthSurfaceModeToggleRequested?.Invoke();
        }

        private void SetPanelVisible(bool visible)
        {
            GameObject target = panelRoot != null ? panelRoot : gameObject;
            if (target == null)
            {
                return;
            }

            ResolveAnimator();
            if (_panelAnimator != null && Application.isPlaying)
            {
                if (visible) _panelAnimator.ShowPanel();
                else _panelAnimator.HidePanel();
                return;
            }

            if (target.activeSelf != visible)
            {
                target.SetActive(visible);
            }
        }

        private void ResolveAnimator()
        {
            if (_panelAnimator == null)
            {
                GameObject target = panelRoot != null ? panelRoot : gameObject;
                if (target != null)
                {
                    _panelAnimator = target.GetComponent<ORBITAL.UI.VRUIAnimator>();
                }
            }
        }

        private void Subscribe()
        {
            if (closeInteractable != null && !ReferenceEquals(_subscribedCloseInteractable, closeInteractable))
            {
                UnsubscribeCloseInteractable();
                closeInteractable.OnCloseActivated += HandleCloseActivated;
                _subscribedCloseInteractable = closeInteractable;
            }

            if (optionalPointerCloseButton != null && !ReferenceEquals(_subscribedCloseButton, optionalPointerCloseButton))
            {
                UnsubscribeCloseButton();
                optionalPointerCloseButton.onClick.AddListener(HandleCloseActivated);
                _subscribedCloseButton = optionalPointerCloseButton;
            }

            if (startJourneyInteractable != null && !ReferenceEquals(_subscribedStartJourneyInteractable, startJourneyInteractable))
            {
                UnsubscribeStartJourneyControls();
                startJourneyInteractable.OnActivated += HandleStartJourneyActivated;
                _subscribedStartJourneyInteractable = startJourneyInteractable;
            }
            else if (startJourneyInteractable == null &&
                     optionalPointerStartJourneyButton != null &&
                     !ReferenceEquals(_subscribedStartJourneyButton, optionalPointerStartJourneyButton))
            {
                UnsubscribeStartJourneyControls();
                optionalPointerStartJourneyButton.onClick.AddListener(HandleStartJourneyActivated);
                _subscribedStartJourneyButton = optionalPointerStartJourneyButton;
            }

            if (earthSurfaceModeInteractable != null && !ReferenceEquals(_subscribedEarthSurfaceInteractable, earthSurfaceModeInteractable))
            {
                UnsubscribeEarthSurfaceControls();
                earthSurfaceModeInteractable.OnActivated += HandleEarthSurfaceActivated;
                _subscribedEarthSurfaceInteractable = earthSurfaceModeInteractable;
            }
            else if (earthSurfaceModeInteractable == null &&
                     optionalPointerEarthSurfaceButton != null &&
                     !ReferenceEquals(_subscribedEarthSurfaceButton, optionalPointerEarthSurfaceButton))
            {
                UnsubscribeEarthSurfaceControls();
                optionalPointerEarthSurfaceButton.onClick.AddListener(HandleEarthSurfaceActivated);
                _subscribedEarthSurfaceButton = optionalPointerEarthSurfaceButton;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeCloseInteractable();
            UnsubscribeCloseButton();
            UnsubscribeStartJourneyControls();
            UnsubscribeEarthSurfaceControls();
        }

        private void UnsubscribeCloseInteractable()
        {
            if (_subscribedCloseInteractable != null)
            {
                _subscribedCloseInteractable.OnCloseActivated -= HandleCloseActivated;
                _subscribedCloseInteractable = null;
            }
        }

        private void UnsubscribeCloseButton()
        {
            if (_subscribedCloseButton != null)
            {
                _subscribedCloseButton.onClick.RemoveListener(HandleCloseActivated);
                _subscribedCloseButton = null;
            }
        }

        private void UnsubscribeStartJourneyControls()
        {
            if (_subscribedStartJourneyInteractable != null)
            {
                _subscribedStartJourneyInteractable.OnActivated -= HandleStartJourneyActivated;
                _subscribedStartJourneyInteractable = null;
            }

            if (_subscribedStartJourneyButton != null)
            {
                _subscribedStartJourneyButton.onClick.RemoveListener(HandleStartJourneyActivated);
                _subscribedStartJourneyButton = null;
            }
        }

        private void UnsubscribeEarthSurfaceControls()
        {
            if (_subscribedEarthSurfaceInteractable != null)
            {
                _subscribedEarthSurfaceInteractable.OnActivated -= HandleEarthSurfaceActivated;
                _subscribedEarthSurfaceInteractable = null;
            }

            if (_subscribedEarthSurfaceButton != null)
            {
                _subscribedEarthSurfaceButton.onClick.RemoveListener(HandleEarthSurfaceActivated);
                _subscribedEarthSurfaceButton = null;
            }
        }

        private void HandleCloseActivated()
        {
            RequestClose();
        }

        private void HandleStartJourneyActivated()
        {
            RequestStartJourney();
        }

        private void HandleEarthSurfaceActivated()
        {
            RequestEarthSurfaceModeToggle();
        }

        private static void SetTextSafe(TMP_Text label, string content)
        {
            if (label != null)
            {
                label.text = content ?? string.Empty;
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
