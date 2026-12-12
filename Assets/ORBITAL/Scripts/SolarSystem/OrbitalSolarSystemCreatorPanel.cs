using System;
using ORBITAL.Gaze;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// World Space Vietnamese control panel for Solar System Creator Lite (<c>KIẾN TẠO HỆ MẶT TRỜI</c>).
    /// Hosts eight existing planet selector buttons, discrete VR-friendly <c>-</c>/<c>+</c> adjustments
    /// for orbital path (radius multiplier &amp; inclination) and movement speeds (revolution &amp; axial rotation),
    /// live numeric readouts, and an educational scaled-model disclaimer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSolarSystemCreatorPanel : MonoBehaviour
    {
        [Header("Root & Header")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text selectedPlanetBannerText;
        [SerializeField] private TMP_Text scaleDisclaimerText;
        [SerializeField] private TMP_Text controlsHintText;

        [Header("Eight Planet Selectors")]
        [SerializeField] private OrbitalGazeActionButton[] planetButtons = Array.Empty<OrbitalGazeActionButton>();

        [Header("Orbital Path Controls")]
        [SerializeField] private OrbitalGazeActionButton radiusMinusButton;
        [SerializeField] private OrbitalGazeActionButton radiusPlusButton;
        [SerializeField] private TMP_Text radiusValueText;

        [SerializeField] private OrbitalGazeActionButton inclinationMinusButton;
        [SerializeField] private OrbitalGazeActionButton inclinationPlusButton;
        [SerializeField] private TMP_Text inclinationValueText;

        [Header("Speed Controls")]
        [SerializeField] private OrbitalGazeActionButton orbitSpeedMinusButton;
        [SerializeField] private OrbitalGazeActionButton orbitSpeedPlusButton;
        [SerializeField] private TMP_Text orbitSpeedValueText;

        [SerializeField] private OrbitalGazeActionButton spinSpeedMinusButton;
        [SerializeField] private OrbitalGazeActionButton spinSpeedPlusButton;
        [SerializeField] private TMP_Text spinSpeedValueText;

        [Header("Navigation")]
        [SerializeField] private OrbitalGazeActionButton returnHubButton;

        [Header("Workshop 3-Column Console Sliders & Actions (Optional)")]
        [SerializeField] private OrbitalGazeActionButton[] radiusTickButtons = Array.Empty<OrbitalGazeActionButton>();
        [SerializeField] private RectTransform radiusFillBar;
        [SerializeField] private RectTransform radiusKnob;
        [SerializeField] private OrbitalGazeActionButton[] speedTickButtons = Array.Empty<OrbitalGazeActionButton>();
        [SerializeField] private RectTransform speedFillBar;
        [SerializeField] private RectTransform speedKnob;
        [SerializeField] private OrbitalGazeActionButton[] scaleTickButtons = Array.Empty<OrbitalGazeActionButton>();
        [SerializeField] private RectTransform scaleFillBar;
        [SerializeField] private RectTransform scaleKnob;
        [SerializeField] private TMP_Text scaleValueText;
        [SerializeField] private OrbitalGazeActionButton addPlanetButton;
        [SerializeField] private OrbitalGazeActionButton resetAllButton;

        [Header("Optional uGUI Sliders (Synced Without Notify)")]
        [SerializeField] private Slider radiusSlider;
        [SerializeField] private Slider speedSlider;
        [SerializeField] private Slider scaleSlider;

        private static readonly float[] RadiusTickValues = { 0.75f, 1.0f, 1.25f, 1.50f };
        private static readonly float[] SpeedTickValues = { 0.5f, 1.0f, 2.0f, 5.0f };
        private static readonly float[] ScaleTickValues = { 0.5f, 1.0f, 1.6f, 2.2f };

        private bool _isSubscribed;
        private bool _isSyncingUI;
        private ORBITAL.UI.VRUIAnimator _panelAnimator;

        public GameObject PanelRoot => panelRoot;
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

        public TMP_Text TitleText => titleText;
        public TMP_Text SelectedPlanetBannerText => selectedPlanetBannerText;
        public TMP_Text ScaleDisclaimerText => scaleDisclaimerText;
        public TMP_Text ControlsHintText => controlsHintText;
        public OrbitalGazeActionButton[] PlanetButtons => planetButtons ?? Array.Empty<OrbitalGazeActionButton>();

        public OrbitalGazeActionButton RadiusMinusButton => radiusMinusButton;
        public OrbitalGazeActionButton RadiusPlusButton => radiusPlusButton;
        public TMP_Text RadiusValueText => radiusValueText;

        public OrbitalGazeActionButton InclinationMinusButton => inclinationMinusButton;
        public OrbitalGazeActionButton InclinationPlusButton => inclinationPlusButton;
        public TMP_Text InclinationValueText => inclinationValueText;

        public OrbitalGazeActionButton OrbitSpeedMinusButton => orbitSpeedMinusButton;
        public OrbitalGazeActionButton OrbitSpeedPlusButton => orbitSpeedPlusButton;
        public TMP_Text OrbitSpeedValueText => orbitSpeedValueText;

        public OrbitalGazeActionButton SpinSpeedMinusButton => spinSpeedMinusButton;
        public OrbitalGazeActionButton SpinSpeedPlusButton => spinSpeedPlusButton;
        public TMP_Text SpinSpeedValueText => spinSpeedValueText;

        public OrbitalGazeActionButton ReturnHubButton => returnHubButton;
        public OrbitalGazeActionButton[] RadiusTickButtons => radiusTickButtons ?? Array.Empty<OrbitalGazeActionButton>();
        public OrbitalGazeActionButton[] SpeedTickButtons => speedTickButtons ?? Array.Empty<OrbitalGazeActionButton>();
        public OrbitalGazeActionButton[] ScaleTickButtons => scaleTickButtons ?? Array.Empty<OrbitalGazeActionButton>();
        public TMP_Text ScaleValueText => scaleValueText;
        public OrbitalGazeActionButton AddPlanetButton => addPlanetButton;
        public OrbitalGazeActionButton ResetAllButton => resetAllButton;
        public Slider RadiusSlider => radiusSlider;
        public Slider SpeedSlider => speedSlider;
        public Slider ScaleSlider => scaleSlider;
        public bool IsSyncingUI => _isSyncingUI;

        public event Action<int> OnPlanetSelectedRequested;
        public event Action<int> OnRadiusStepRequested;
        public event Action<int> OnInclinationStepRequested;
        public event Action<int> OnOrbitSpeedStepRequested;
        public event Action<int> OnSpinSpeedStepRequested;
        public event Action<float> OnRadiusAbsoluteRequested;
        public event Action<float> OnSpeedAbsoluteRequested;
        public event Action<float> OnScaleAbsoluteRequested;
        public event Action OnSpawnCustomPlanetRequested;
        public event Action OnResetAllRequested;
        public event Action OnReturnToHubRequested;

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
            OnPlanetSelectedRequested = null;
            OnRadiusStepRequested = null;
            OnInclinationStepRequested = null;
            OnOrbitSpeedStepRequested = null;
            OnSpinSpeedStepRequested = null;
            OnRadiusAbsoluteRequested = null;
            OnSpeedAbsoluteRequested = null;
            OnScaleAbsoluteRequested = null;
            OnSpawnCustomPlanetRequested = null;
            OnResetAllRequested = null;
            OnReturnToHubRequested = null;
        }

        public void ConfigureWorkshopControls(
            OrbitalGazeActionButton[] radiusTicks,
            RectTransform radiusFill,
            RectTransform radiusKnobRect,
            OrbitalGazeActionButton[] speedTicks,
            RectTransform speedFill,
            RectTransform speedKnobRect,
            OrbitalGazeActionButton[] scaleTicks,
            RectTransform scaleFill,
            RectTransform scaleKnobRect,
            TMP_Text txtScaleValue,
            OrbitalGazeActionButton btnAddPlanet,
            OrbitalGazeActionButton btnResetAll)
        {
            Unsubscribe();
            radiusTickButtons = radiusTicks ?? Array.Empty<OrbitalGazeActionButton>();
            radiusFillBar = radiusFill;
            radiusKnob = radiusKnobRect;
            speedTickButtons = speedTicks ?? Array.Empty<OrbitalGazeActionButton>();
            speedFillBar = speedFill;
            speedKnob = speedKnobRect;
            scaleTickButtons = scaleTicks ?? Array.Empty<OrbitalGazeActionButton>();
            scaleFillBar = scaleFill;
            scaleKnob = scaleKnobRect;
            scaleValueText = txtScaleValue;
            addPlanetButton = btnAddPlanet;
            resetAllButton = btnResetAll;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void ConfigureReferences(
            GameObject root,
            TMP_Text panelTitle,
            TMP_Text selectedBanner,
            TMP_Text disclaimer,
            TMP_Text hint,
            OrbitalGazeActionButton[] eightPlanetButtons,
            OrbitalGazeActionButton btnRadiusMinus,
            OrbitalGazeActionButton btnRadiusPlus,
            TMP_Text txtRadiusValue,
            OrbitalGazeActionButton btnInclinationMinus,
            OrbitalGazeActionButton btnInclinationPlus,
            TMP_Text txtInclinationValue,
            OrbitalGazeActionButton btnOrbitSpeedMinus,
            OrbitalGazeActionButton btnOrbitSpeedPlus,
            TMP_Text txtOrbitSpeedValue,
            OrbitalGazeActionButton btnSpinSpeedMinus,
            OrbitalGazeActionButton btnSpinSpeedPlus,
            TMP_Text txtSpinSpeedValue,
            OrbitalGazeActionButton btnReturnHub)
        {
            Unsubscribe();

            panelRoot = root != null ? root : gameObject;
            titleText = panelTitle;
            selectedPlanetBannerText = selectedBanner;
            scaleDisclaimerText = disclaimer;
            controlsHintText = hint;
            planetButtons = eightPlanetButtons ?? Array.Empty<OrbitalGazeActionButton>();

            radiusMinusButton = btnRadiusMinus;
            radiusPlusButton = btnRadiusPlus;
            radiusValueText = txtRadiusValue;

            inclinationMinusButton = btnInclinationMinus;
            inclinationPlusButton = btnInclinationPlus;
            inclinationValueText = txtInclinationValue;

            orbitSpeedMinusButton = btnOrbitSpeedMinus;
            orbitSpeedPlusButton = btnOrbitSpeedPlus;
            orbitSpeedValueText = txtOrbitSpeedValue;

            spinSpeedMinusButton = btnSpinSpeedMinus;
            spinSpeedPlusButton = btnSpinSpeedPlus;
            spinSpeedValueText = txtSpinSpeedValue;

            returnHubButton = btnReturnHub;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void ShowPanel()
        {
            SetPanelVisible(true);
            Subscribe();
        }

        public void HidePanel()
        {
            SetPanelVisible(false);
        }

        public void ConfigureSliders(Slider radius, Slider speed, Slider scale)
        {
            Unsubscribe();
            radiusSlider = radius;
            speedSlider = speed;
            scaleSlider = scale;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void UpdateDisplay(
            int selectedIndex,
            OrbitalPlanetDefinition def,
            float desiredRadiusMultiplier,
            float effectiveRadiusMeters,
            float inclinationDeg,
            float orbitSpeedMultiplier,
            float spinSpeedMultiplier)
        {
            _isSyncingUI = true;
            try
            {
                if (planetButtons != null)
                {
                    for (int i = 0; i < planetButtons.Length; i++)
                    {
                        if (planetButtons[i] != null)
                        {
                            planetButtons[i].SetSelected(i == selectedIndex);
                        }
                    }
                }

                if (selectedPlanetBannerText != null && def != null)
                {
                    selectedPlanetBannerText.text = $"Đang tùy chỉnh: {def.VietnameseName} ({def.InternationalName} — Hành tinh thứ {def.OrderFromSun})";
                }

                if (radiusValueText != null)
                {
                    radiusValueText.text = $"{desiredRadiusMultiplier:0.00}x ({effectiveRadiusMeters:0.00} m)";
                }

                if (inclinationValueText != null)
                {
                    string sign = inclinationDeg > 0.05f ? "+" : string.Empty;
                    inclinationValueText.text = $"{sign}{inclinationDeg:0.#}°";
                }

                if (orbitSpeedValueText != null)
                {
                    orbitSpeedValueText.text = orbitSpeedMultiplier <= 0.001f
                        ? "0,00x (Tạm dừng)"
                        : $"{orbitSpeedMultiplier:0.00}x";
                }

                if (spinSpeedValueText != null)
                {
                    spinSpeedValueText.text = spinSpeedMultiplier <= 0.001f
                        ? "0,00x (Tạm dừng)"
                        : $"{spinSpeedMultiplier:0.00}x";
                }

                UpdateStepButtonStates(
                    desiredRadiusMultiplier,
                    inclinationDeg,
                    orbitSpeedMultiplier,
                    spinSpeedMultiplier);
            }
            finally
            {
                _isSyncingUI = false;
            }
        }

        public void UpdateWorkshopVisuals(
            float radiusMult,
            float speedMult,
            float scaleMult,
            int customPlanetCount,
            int maxCustomPlanets)
        {
            _isSyncingUI = true;
            try
            {
                if (scaleValueText != null)
                {
                    scaleValueText.text = $"{scaleMult:0.0#}x";
                }

                UpdateSliderVisual(radiusFillBar, radiusKnob, radiusTickButtons, RadiusTickValues, radiusMult, radiusSlider);
                UpdateSliderVisual(speedFillBar, speedKnob, speedTickButtons, SpeedTickValues, speedMult, speedSlider);
                UpdateSliderVisual(scaleFillBar, scaleKnob, scaleTickButtons, ScaleTickValues, scaleMult, scaleSlider);

                if (addPlanetButton != null)
                {
                    bool canSpawn = customPlanetCount < maxCustomPlanets;
                    addPlanetButton.SetInteractable(canSpawn);
                    if (!canSpawn)
                    {
                        addPlanetButton.SetLabel($"ĐÃ ĐẠT TỐI ĐA ({customPlanetCount}/{maxCustomPlanets})");
                    }
                    else if (customPlanetCount > 0)
                    {
                        addPlanetButton.SetLabel($"+ THÊM HÀNH TINH ({customPlanetCount}/{maxCustomPlanets})");
                    }
                    else
                    {
                        addPlanetButton.SetLabel("+ THÊM HÀNH TINH");
                    }
                }
            }
            finally
            {
                _isSyncingUI = false;
            }
        }

        private static void UpdateSliderVisual(
            RectTransform fillBar,
            RectTransform knob,
            OrbitalGazeActionButton[] ticks,
            float[] tickValues,
            float currentValue,
            Slider optionalSlider)
        {
            float normalized = EvaluatePiecewiseNormalized(tickValues, currentValue);
            const float trackWidth = 540f;
            float fillWidth = Mathf.Clamp(normalized * trackWidth, 0f, trackWidth);

            if (optionalSlider != null)
            {
                optionalSlider.SetValueWithoutNotify(currentValue);
            }
            if (fillBar != null)
            {
                fillBar.sizeDelta = new Vector2(fillWidth, fillBar.sizeDelta.y);
            }
            if (knob != null)
            {
                knob.anchoredPosition = new Vector2(-trackWidth * 0.5f + fillWidth, 0f);
            }

            if (ticks != null && tickValues != null)
            {
                int nearest = 0;
                float bestDist = float.MaxValue;
                for (int i = 0; i < tickValues.Length; i++)
                {
                    float d = Mathf.Abs(tickValues[i] - currentValue);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearest = i;
                    }
                }

                for (int i = 0; i < ticks.Length; i++)
                {
                    if (ticks[i] != null)
                    {
                        ticks[i].SetSelected(i == nearest);
                    }
                }
            }
        }

        private static float EvaluatePiecewiseNormalized(float[] ticks, float value)
        {
            if (ticks == null || ticks.Length < 2)
            {
                return 0f;
            }

            if (value <= ticks[0]) return 0f;
            if (value >= ticks[ticks.Length - 1]) return 1f;

            float segWidth = 1f / (ticks.Length - 1);
            for (int i = 0; i < ticks.Length - 1; i++)
            {
                if (value >= ticks[i] && value <= ticks[i + 1])
                {
                    float denom = Mathf.Max(0.0001f, ticks[i + 1] - ticks[i]);
                    float localT = (value - ticks[i]) / denom;
                    return (i + localT) * segWidth;
                }
            }
            return 0f;
        }

        private void UpdateStepButtonStates(
            float radiusMult,
            float incDeg,
            float orbitMult,
            float spinMult)
        {
            const float eps = 0.001f;
            if (radiusMinusButton != null) radiusMinusButton.SetInteractable(radiusMult > OrbitalSolarSystemOrbitController.MinRadiusMultiplier + eps);
            if (radiusPlusButton != null) radiusPlusButton.SetInteractable(radiusMult < OrbitalSolarSystemOrbitController.MaxRadiusMultiplier - eps);

            if (inclinationMinusButton != null) inclinationMinusButton.SetInteractable(incDeg > OrbitalSolarSystemOrbitController.MinInclinationOffsetDeg + eps);
            if (inclinationPlusButton != null) inclinationPlusButton.SetInteractable(incDeg < OrbitalSolarSystemOrbitController.MaxInclinationOffsetDeg - eps);

            if (orbitSpeedMinusButton != null) orbitSpeedMinusButton.SetInteractable(orbitMult > OrbitalSolarSystemOrbitController.MinSpeedMultiplier + eps);
            if (orbitSpeedPlusButton != null) orbitSpeedPlusButton.SetInteractable(orbitMult < OrbitalSolarSystemOrbitController.MaxSpeedMultiplier - eps);

            if (spinSpeedMinusButton != null) spinSpeedMinusButton.SetInteractable(spinMult > OrbitalSolarSystemOrbitController.MinSpeedMultiplier + eps);
            if (spinSpeedPlusButton != null) spinSpeedPlusButton.SetInteractable(spinMult < OrbitalSolarSystemOrbitController.MaxSpeedMultiplier - eps);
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
            if (_isSubscribed)
            {
                return;
            }

            if (planetButtons != null)
            {
                for (int i = 0; i < planetButtons.Length; i++)
                {
                    OrbitalGazeActionButton btn = planetButtons[i];
                    if (btn != null)
                    {
                        btn.OnButtonActivated += HandlePlanetButtonClicked;
                    }
                }
            }

            if (radiusMinusButton != null) radiusMinusButton.OnActivated += HandleRadiusMinus;
            if (radiusPlusButton != null) radiusPlusButton.OnActivated += HandleRadiusPlus;
            if (inclinationMinusButton != null) inclinationMinusButton.OnActivated += HandleInclinationMinus;
            if (inclinationPlusButton != null) inclinationPlusButton.OnActivated += HandleInclinationPlus;
            if (orbitSpeedMinusButton != null) orbitSpeedMinusButton.OnActivated += HandleOrbitSpeedMinus;
            if (orbitSpeedPlusButton != null) orbitSpeedPlusButton.OnActivated += HandleOrbitSpeedPlus;
            if (spinSpeedMinusButton != null) spinSpeedMinusButton.OnActivated += HandleSpinSpeedMinus;
            if (spinSpeedPlusButton != null) spinSpeedPlusButton.OnActivated += HandleSpinSpeedPlus;
            if (returnHubButton != null) returnHubButton.OnActivated += HandleReturnHubClicked;
            if (addPlanetButton != null) addPlanetButton.OnActivated += HandleAddPlanetClicked;
            if (resetAllButton != null) resetAllButton.OnActivated += HandleResetAllClicked;
            SubscribeTickButtons(radiusTickButtons, HandleRadiusTickClicked);
            SubscribeTickButtons(speedTickButtons, HandleSpeedTickClicked);
            SubscribeTickButtons(scaleTickButtons, HandleScaleTickClicked);
            if (radiusSlider != null) radiusSlider.onValueChanged.AddListener(HandleRadiusSliderChanged);
            if (speedSlider != null) speedSlider.onValueChanged.AddListener(HandleSpeedSliderChanged);
            if (scaleSlider != null) scaleSlider.onValueChanged.AddListener(HandleScaleSliderChanged);

            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
            {
                return;
            }

            if (planetButtons != null)
            {
                for (int i = 0; i < planetButtons.Length; i++)
                {
                    OrbitalGazeActionButton btn = planetButtons[i];
                    if (btn != null)
                    {
                        btn.OnButtonActivated -= HandlePlanetButtonClicked;
                    }
                }
            }

            if (radiusMinusButton != null) radiusMinusButton.OnActivated -= HandleRadiusMinus;
            if (radiusPlusButton != null) radiusPlusButton.OnActivated -= HandleRadiusPlus;
            if (inclinationMinusButton != null) inclinationMinusButton.OnActivated -= HandleInclinationMinus;
            if (inclinationPlusButton != null) inclinationPlusButton.OnActivated -= HandleInclinationPlus;
            if (orbitSpeedMinusButton != null) orbitSpeedMinusButton.OnActivated -= HandleOrbitSpeedMinus;
            if (orbitSpeedPlusButton != null) orbitSpeedPlusButton.OnActivated -= HandleOrbitSpeedPlus;
            if (spinSpeedMinusButton != null) spinSpeedMinusButton.OnActivated -= HandleSpinSpeedMinus;
            if (spinSpeedPlusButton != null) spinSpeedPlusButton.OnActivated -= HandleSpinSpeedPlus;
            if (returnHubButton != null) returnHubButton.OnActivated -= HandleReturnHubClicked;
            if (addPlanetButton != null) addPlanetButton.OnActivated -= HandleAddPlanetClicked;
            if (resetAllButton != null) resetAllButton.OnActivated -= HandleResetAllClicked;
            UnsubscribeTickButtons(radiusTickButtons, HandleRadiusTickClicked);
            UnsubscribeTickButtons(speedTickButtons, HandleSpeedTickClicked);
            UnsubscribeTickButtons(scaleTickButtons, HandleScaleTickClicked);
            if (radiusSlider != null) radiusSlider.onValueChanged.RemoveListener(HandleRadiusSliderChanged);
            if (speedSlider != null) speedSlider.onValueChanged.RemoveListener(HandleSpeedSliderChanged);
            if (scaleSlider != null) scaleSlider.onValueChanged.RemoveListener(HandleScaleSliderChanged);

            _isSubscribed = false;
        }

        private static void SubscribeTickButtons(OrbitalGazeActionButton[] ticks, Action<OrbitalGazeActionButton> handler)
        {
            if (ticks == null) return;
            for (int i = 0; i < ticks.Length; i++)
            {
                if (ticks[i] != null) ticks[i].OnButtonActivated += handler;
            }
        }

        private static void UnsubscribeTickButtons(OrbitalGazeActionButton[] ticks, Action<OrbitalGazeActionButton> handler)
        {
            if (ticks == null) return;
            for (int i = 0; i < ticks.Length; i++)
            {
                if (ticks[i] != null) ticks[i].OnButtonActivated -= handler;
            }
        }

        private void HandleRadiusSliderChanged(float value)
        {
            if (_isSyncingUI) return;
            OnRadiusAbsoluteRequested?.Invoke(value);
        }

        private void HandleSpeedSliderChanged(float value)
        {
            if (_isSyncingUI) return;
            OnSpeedAbsoluteRequested?.Invoke(value);
        }

        private void HandleScaleSliderChanged(float value)
        {
            if (_isSyncingUI) return;
            OnScaleAbsoluteRequested?.Invoke(value);
        }

        private void HandleRadiusTickClicked(OrbitalGazeActionButton btn)
        {
            if (_isSyncingUI) return;
            int idx = IndexOfButton(radiusTickButtons, btn);
            if (idx >= 0 && idx < RadiusTickValues.Length) OnRadiusAbsoluteRequested?.Invoke(RadiusTickValues[idx]);
        }

        private void HandleSpeedTickClicked(OrbitalGazeActionButton btn)
        {
            if (_isSyncingUI) return;
            int idx = IndexOfButton(speedTickButtons, btn);
            if (idx >= 0 && idx < SpeedTickValues.Length) OnSpeedAbsoluteRequested?.Invoke(SpeedTickValues[idx]);
        }

        private void HandleScaleTickClicked(OrbitalGazeActionButton btn)
        {
            if (_isSyncingUI) return;
            int idx = IndexOfButton(scaleTickButtons, btn);
            if (idx >= 0 && idx < ScaleTickValues.Length) OnScaleAbsoluteRequested?.Invoke(ScaleTickValues[idx]);
        }

        private static int IndexOfButton(OrbitalGazeActionButton[] buttons, OrbitalGazeActionButton target)
        {
            if (buttons == null) return -1;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (ReferenceEquals(buttons[i], target)) return i;
            }
            return -1;
        }

        private void HandleAddPlanetClicked() { if (!_isSyncingUI) OnSpawnCustomPlanetRequested?.Invoke(); }
        private void HandleResetAllClicked() { if (!_isSyncingUI) OnResetAllRequested?.Invoke(); }

        private void HandlePlanetButtonClicked(OrbitalGazeActionButton clickedButton)
        {
            if (_isSyncingUI || planetButtons == null)
            {
                return;
            }

            for (int i = 0; i < planetButtons.Length; i++)
            {
                if (ReferenceEquals(planetButtons[i], clickedButton))
                {
                    OnPlanetSelectedRequested?.Invoke(i);
                    return;
                }
            }
        }

        private void HandleRadiusMinus() { if (!_isSyncingUI) OnRadiusStepRequested?.Invoke(-1); }
        private void HandleRadiusPlus() { if (!_isSyncingUI) OnRadiusStepRequested?.Invoke(+1); }
        private void HandleInclinationMinus() { if (!_isSyncingUI) OnInclinationStepRequested?.Invoke(-1); }
        private void HandleInclinationPlus() { if (!_isSyncingUI) OnInclinationStepRequested?.Invoke(+1); }
        private void HandleOrbitSpeedMinus() { if (!_isSyncingUI) OnOrbitSpeedStepRequested?.Invoke(-1); }
        private void HandleOrbitSpeedPlus() { if (!_isSyncingUI) OnOrbitSpeedStepRequested?.Invoke(+1); }
        private void HandleSpinSpeedMinus() { if (!_isSyncingUI) OnSpinSpeedStepRequested?.Invoke(-1); }
        private void HandleSpinSpeedPlus() { if (!_isSyncingUI) OnSpinSpeedStepRequested?.Invoke(+1); }
        private void HandleReturnHubClicked() { if (!_isSyncingUI) OnReturnToHubRequested?.Invoke(); }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
