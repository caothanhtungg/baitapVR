using System;
using ORBITAL.Gaze;
using TMPro;
using UnityEngine;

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

        private bool _isSubscribed;

        public GameObject PanelRoot => panelRoot;
        public bool IsOpen => panelRoot != null ? panelRoot.activeSelf : gameObject.activeSelf;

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

        public event Action<int> OnPlanetSelectedRequested;
        public event Action<int> OnRadiusStepRequested;
        public event Action<int> OnInclinationStepRequested;
        public event Action<int> OnOrbitSpeedStepRequested;
        public event Action<int> OnSpinSpeedStepRequested;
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
            OnReturnToHubRequested = null;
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

        public void UpdateDisplay(
            int selectedIndex,
            OrbitalPlanetDefinition def,
            float desiredRadiusMultiplier,
            float effectiveRadiusMeters,
            float inclinationDeg,
            float orbitSpeedMultiplier,
            float spinSpeedMultiplier)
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
            if (target != null && target.activeSelf != visible)
            {
                target.SetActive(visible);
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

            _isSubscribed = false;
        }

        private void HandlePlanetButtonClicked(OrbitalGazeActionButton clickedButton)
        {
            if (planetButtons == null)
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

        private void HandleRadiusMinus() => OnRadiusStepRequested?.Invoke(-1);
        private void HandleRadiusPlus() => OnRadiusStepRequested?.Invoke(+1);
        private void HandleInclinationMinus() => OnInclinationStepRequested?.Invoke(-1);
        private void HandleInclinationPlus() => OnInclinationStepRequested?.Invoke(+1);
        private void HandleOrbitSpeedMinus() => OnOrbitSpeedStepRequested?.Invoke(-1);
        private void HandleOrbitSpeedPlus() => OnOrbitSpeedStepRequested?.Invoke(+1);
        private void HandleSpinSpeedMinus() => OnSpinSpeedStepRequested?.Invoke(-1);
        private void HandleSpinSpeedPlus() => OnSpinSpeedStepRequested?.Invoke(+1);
        private void HandleReturnHubClicked() => OnReturnToHubRequested?.Invoke();

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
