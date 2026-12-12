using System;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.VR;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Coordinates the curved 3-panel VR Space Museum Main Tour Hub ("Bảo tàng Vũ trụ - Nhóm 4")
    /// inside <c>KhongGianVR</c>:
    /// - Left Panel: Automatic Tour, 9-Stop Celestial List (Sun + 8 planets), Audio Guide toggle.
    /// - Center Panel: Interactive Solar System Mini-Map, "TRẠM ĐÓN KHÁCH (START DECK)", and primary CTA.
    /// - Right Panel: Inline Device &amp; Cardboard Settings, Gaze &amp; Controller Guide, Solar System Workshop.
    /// - Bottom HUD Bar: Gaze 1.5s status &amp; safe VR Exit button (delegated to <see cref="OrbitalVRMenuExitController"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalMuseumHubController : MonoBehaviour
    {
        private const string PrefKeyAudioGuide = "ORBITAL.Museum.AudioGuideEnabled";

        [Header("Core ORBITAL References")]
        [SerializeField] private OrbitalMenuContextBridge menuContextBridge;
        [SerializeField] private OrbitalJourneyController journeyController;
        [SerializeField] private OrbitalAutoTourController autoTourController;
        [SerializeField] private OrbitalSolarSystemHubController solarSystemHubController;
        [SerializeField] private OrbitalSolarSystemCreatorController creatorController;
        [SerializeField] private OrbitalVRMenuExitController exitController;

        [Header("Left Panel - Museum Tour Guide")]
        [SerializeField] private Button autoTourButton;
        [SerializeField] private Button stopListButton;
        [SerializeField] private Button audioGuideButton;
        [SerializeField] private TMP_Text audioGuideStateLabel;

        [Header("Center Panel - Exhibition Overview")]
        [SerializeField] private GameObject centerOverviewContent;
        [SerializeField] private Button enterJourneyButton;
        [SerializeField] private Transform miniMapSpinRoot;

        [Header("Right Panel - Exhibit Settings & Controls")]
        [SerializeField] private Button deviceSettingsButton;
        [SerializeField] private Button controlsGuideButton;
        [SerializeField] private Button workshopButton;

        [Header("Inline Sub-Overlays (Inside Center Frame)")]
        [SerializeField] private GameObject stopListOverlay;
        [SerializeField] private Button closeStopListButton;
        [SerializeField] private Button[] stopItemButtons = Array.Empty<Button>();
        [SerializeField] private string[] stopItemIds =
        {
            "sun", "mercury", "venus", "earth", "mars", "jupiter", "saturn", "uranus", "neptune"
        };

        [SerializeField] private GameObject deviceSettingsOverlay;
        [SerializeField] private Button closeDeviceSettingsButton;
        [SerializeField] private Button toggleStereoButton;
        [SerializeField] private TMP_Text toggleStereoLabel;
        [SerializeField] private Button toggleCalibrationBarButton;
        [SerializeField] private TMP_Text toggleCalibrationBarLabel;
        [SerializeField] private Button recenterViewButton;
        [SerializeField] private Button resetObjectsButton;

        [SerializeField] private GameObject controlsGuideOverlay;
        [SerializeField] private Button closeControlsGuideButton;

        private bool _audioGuideEnabled = true;
        private bool _isSubscribed;

        public bool IsAudioGuideEnabled => _audioGuideEnabled;

        private void Awake()
        {
            _audioGuideEnabled = PlayerPrefs.GetInt(PrefKeyAudioGuide, 1) != 0;
            ResolveDependencies();
            CloseAllOverlaysImmediate();
            ApplyAudioGuideState();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
            CloseAllOverlaysImmediate();
            SyncDeviceSettingsLabels();
            ApplyAudioGuideState();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (miniMapSpinRoot != null && centerOverviewContent != null && centerOverviewContent.activeInHierarchy)
            {
                miniMapSpinRoot.Rotate(0f, 0f, -8f * Time.unscaledDeltaTime, Space.Self);
            }
        }

        public void ConfigureReferences(
            OrbitalMenuContextBridge bridge,
            OrbitalJourneyController journey,
            OrbitalAutoTourController autoTour,
            OrbitalSolarSystemHubController solarHub,
            OrbitalSolarSystemCreatorController creator,
            OrbitalVRMenuExitController exitCtrl)
        {
            menuContextBridge = bridge;
            journeyController = journey;
            autoTourController = autoTour;
            solarSystemHubController = solarHub;
            creatorController = creator;
            exitController = exitCtrl;
        }

        public void ConfigureLeftPanel(Button autoBtn, Button stopsBtn, Button audioBtn, TMP_Text audioStateTxt)
        {
            Unsubscribe();
            autoTourButton = autoBtn;
            stopListButton = stopsBtn;
            audioGuideButton = audioBtn;
            audioGuideStateLabel = audioStateTxt;
            if (isActiveAndEnabled) Subscribe();
        }

        public void ConfigureCenterPanel(GameObject overviewContent, Button enterBtn, Transform miniMapRoot)
        {
            centerOverviewContent = overviewContent;
            enterJourneyButton = enterBtn;
            miniMapSpinRoot = miniMapRoot;
        }

        public void ConfigureRightPanel(Button deviceBtn, Button controlsBtn, Button workshopBtn)
        {
            Unsubscribe();
            deviceSettingsButton = deviceBtn;
            controlsGuideButton = controlsBtn;
            workshopButton = workshopBtn;
            if (isActiveAndEnabled) Subscribe();
        }

        public void ConfigureStopListOverlay(GameObject overlayRoot, Button closeBtn, Button[] itemButtons, string[] itemIds)
        {
            Unsubscribe();
            stopListOverlay = overlayRoot;
            closeStopListButton = closeBtn;
            stopItemButtons = itemButtons ?? Array.Empty<Button>();
            if (itemIds != null && itemIds.Length > 0)
            {
                stopItemIds = itemIds;
            }
            if (isActiveAndEnabled) Subscribe();
        }

        public void ConfigureDeviceSettingsOverlay(
            GameObject overlayRoot,
            Button closeBtn,
            Button stereoBtn,
            TMP_Text stereoLabel,
            Button calBarBtn,
            TMP_Text calBarLabel,
            Button recenterBtn,
            Button resetObjBtn = null)
        {
            Unsubscribe();
            deviceSettingsOverlay = overlayRoot;
            closeDeviceSettingsButton = closeBtn;
            toggleStereoButton = stereoBtn;
            toggleStereoLabel = stereoLabel;
            toggleCalibrationBarButton = calBarBtn;
            toggleCalibrationBarLabel = calBarLabel;
            recenterViewButton = recenterBtn;
            resetObjectsButton = resetObjBtn;
            if (isActiveAndEnabled) Subscribe();
        }

        public void ConfigureControlsGuideOverlay(GameObject overlayRoot, Button closeBtn)
        {
            Unsubscribe();
            controlsGuideOverlay = overlayRoot;
            closeControlsGuideButton = closeBtn;
            if (isActiveAndEnabled) Subscribe();
        }

        private void ResolveDependencies()
        {
            if (menuContextBridge == null) menuContextBridge = FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            if (journeyController == null) journeyController = FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            if (autoTourController == null) autoTourController = FindFirstObjectByType<OrbitalAutoTourController>(FindObjectsInactive.Include);
            if (solarSystemHubController == null) solarSystemHubController = FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            if (creatorController == null) creatorController = FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            if (exitController == null) exitController = FindFirstObjectByType<OrbitalVRMenuExitController>(FindObjectsInactive.Include);
        }

        private void Subscribe()
        {
            if (_isSubscribed) return;

            if (autoTourButton != null) autoTourButton.onClick.AddListener(HandleAutoTourClicked);
            if (stopListButton != null) stopListButton.onClick.AddListener(HandleStopListClicked);
            if (audioGuideButton != null) audioGuideButton.onClick.AddListener(HandleAudioGuideClicked);

            if (deviceSettingsButton != null) deviceSettingsButton.onClick.AddListener(HandleDeviceSettingsClicked);
            if (controlsGuideButton != null) controlsGuideButton.onClick.AddListener(HandleControlsGuideClicked);
            if (workshopButton != null) workshopButton.onClick.AddListener(HandleWorkshopClicked);

            if (closeStopListButton != null) closeStopListButton.onClick.AddListener(CloseAllOverlays);
            if (closeDeviceSettingsButton != null) closeDeviceSettingsButton.onClick.AddListener(CloseAllOverlays);
            if (closeControlsGuideButton != null) closeControlsGuideButton.onClick.AddListener(CloseAllOverlays);

            if (toggleStereoButton != null) toggleStereoButton.onClick.AddListener(HandleToggleStereoClicked);
            if (toggleCalibrationBarButton != null) toggleCalibrationBarButton.onClick.AddListener(HandleToggleCalibrationBarClicked);
            if (recenterViewButton != null) recenterViewButton.onClick.AddListener(HandleRecenterClicked);
            if (resetObjectsButton != null) resetObjectsButton.onClick.AddListener(HandleResetObjectsClicked);

            if (stopItemButtons != null)
            {
                for (int i = 0; i < stopItemButtons.Length; i++)
                {
                    Button btn = stopItemButtons[i];
                    if (btn == null) continue;
                    int index = i;
                    btn.onClick.AddListener(() => HandleStopItemSelected(index));
                }
            }

            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed) return;

            if (autoTourButton != null) autoTourButton.onClick.RemoveListener(HandleAutoTourClicked);
            if (stopListButton != null) stopListButton.onClick.RemoveListener(HandleStopListClicked);
            if (audioGuideButton != null) audioGuideButton.onClick.RemoveListener(HandleAudioGuideClicked);

            if (deviceSettingsButton != null) deviceSettingsButton.onClick.RemoveListener(HandleDeviceSettingsClicked);
            if (controlsGuideButton != null) controlsGuideButton.onClick.RemoveListener(HandleControlsGuideClicked);
            if (workshopButton != null) workshopButton.onClick.RemoveListener(HandleWorkshopClicked);

            if (closeStopListButton != null) closeStopListButton.onClick.RemoveListener(CloseAllOverlays);
            if (closeDeviceSettingsButton != null) closeDeviceSettingsButton.onClick.RemoveListener(CloseAllOverlays);
            if (closeControlsGuideButton != null) closeControlsGuideButton.onClick.RemoveListener(CloseAllOverlays);

            if (toggleStereoButton != null) toggleStereoButton.onClick.RemoveListener(HandleToggleStereoClicked);
            if (toggleCalibrationBarButton != null) toggleCalibrationBarButton.onClick.RemoveListener(HandleToggleCalibrationBarClicked);
            if (recenterViewButton != null) recenterViewButton.onClick.RemoveListener(HandleRecenterClicked);
            if (resetObjectsButton != null) resetObjectsButton.onClick.RemoveListener(HandleResetObjectsClicked);

            if (stopItemButtons != null)
            {
                for (int i = 0; i < stopItemButtons.Length; i++)
                {
                    if (stopItemButtons[i] != null)
                    {
                        stopItemButtons[i].onClick.RemoveAllListeners();
                    }
                }
            }

            _isSubscribed = false;
        }

        private void HandleAutoTourClicked()
        {
            if (IsExitLocked()) return;
            CloseAllOverlays();
            EnterGameplayContext();
            autoTourController?.StartAutoTour("mercury");
        }

        private void HandleStopListClicked()
        {
            if (IsExitLocked()) return;
            bool opening = !IsOverlayOpen(stopListOverlay);
            CloseAllOverlays();
            if (opening && stopListOverlay != null)
            {
                if (centerOverviewContent != null) centerOverviewContent.SetActive(false);
                SetOverlayVisible(stopListOverlay, true, immediate: false);
                SelectButtonForGamepad(closeStopListButton);
            }
        }

        private void HandleAudioGuideClicked()
        {
            if (IsExitLocked()) return;
            _audioGuideEnabled = !_audioGuideEnabled;
            PlayerPrefs.SetInt(PrefKeyAudioGuide, _audioGuideEnabled ? 1 : 0);
            PlayerPrefs.Save();
            ApplyAudioGuideState();
        }

        private void HandleDeviceSettingsClicked()
        {
            if (IsExitLocked()) return;
            bool opening = !IsOverlayOpen(deviceSettingsOverlay);
            CloseAllOverlays();
            if (opening && deviceSettingsOverlay != null)
            {
                if (centerOverviewContent != null) centerOverviewContent.SetActive(false);
                SetOverlayVisible(deviceSettingsOverlay, true, immediate: false);
                SyncDeviceSettingsLabels();
                SelectButtonForGamepad(closeDeviceSettingsButton);
            }
        }

        private void HandleControlsGuideClicked()
        {
            if (IsExitLocked()) return;
            bool opening = !IsOverlayOpen(controlsGuideOverlay);
            CloseAllOverlays();
            if (opening && controlsGuideOverlay != null)
            {
                if (centerOverviewContent != null) centerOverviewContent.SetActive(false);
                SetOverlayVisible(controlsGuideOverlay, true, immediate: false);
                SelectButtonForGamepad(closeControlsGuideButton);
            }
        }

        private void HandleWorkshopClicked()
        {
            if (IsExitLocked()) return;
            CloseAllOverlays();
            EnterGameplayContext();
            creatorController?.EnterCreatorMode(0);
        }

        private void HandleStopItemSelected(int index)
        {
            if (IsExitLocked()) return;
            string id = (stopItemIds != null && index >= 0 && index < stopItemIds.Length) ? stopItemIds[index] : "earth";
            CloseAllOverlays();
            EnterGameplayContext();

            if (string.Equals(id, "sun", StringComparison.OrdinalIgnoreCase))
            {
                // Mặt Trời is the central star in the Hub; enter Hub free view cleanly.
                solarSystemHubController?.ClearSelectionAndClosePanel();
                return;
            }

            if (journeyController != null)
            {
                journeyController.StartJourney(id);
            }
            else
            {
                solarSystemHubController?.SelectPlanetById(id);
            }
        }

        private void HandleToggleStereoClicked()
        {
            OrbitalDirectStereoVRController stereo = OrbitalDirectStereoVRController.ActiveInstance;
            if (stereo != null)
            {
                stereo.SetStereoMode(!stereo.IsStereoMode);
            }
            SyncDeviceSettingsLabels();
        }

        private void HandleToggleCalibrationBarClicked()
        {
            OrbitalDirectStereoVRController stereo = OrbitalDirectStereoVRController.ActiveInstance;
            if (stereo != null)
            {
                stereo.SetCalibrationOpen(!stereo.IsCalibrationOpen);
            }
            SyncDeviceSettingsLabels();
        }

        private void HandleRecenterClicked()
        {
            OrbitalDirectStereoVRController.RequestRecenter();
        }

        private void HandleResetObjectsClicked()
        {
            ResolveDependencies();
            if (solarSystemHubController != null && solarSystemHubController.OrbitController != null)
            {
                solarSystemHubController.OrbitController.ResetAllCreatorOverrides();
                solarSystemHubController.OrbitController.ResetToInitialAngles();
            }
            var locomotion = FindFirstObjectByType<OrbitalRigLocomotionController>(FindObjectsInactive.Include);
            locomotion?.ResetToInitialPosition();
            OrbitalDirectStereoVRController.RequestRecenter();
        }

        public void CloseAllOverlays()
        {
            CloseAllOverlaysInternal(immediate: false);
        }

        private void CloseAllOverlaysImmediate()
        {
            CloseAllOverlaysInternal(immediate: true);
        }

        private void CloseAllOverlaysInternal(bool immediate)
        {
            SetOverlayVisible(stopListOverlay, false, immediate);
            SetOverlayVisible(deviceSettingsOverlay, false, immediate);
            SetOverlayVisible(controlsGuideOverlay, false, immediate);
            if (centerOverviewContent != null) centerOverviewContent.SetActive(true);
        }

        private static bool IsOverlayOpen(GameObject overlay)
        {
            if (overlay == null) return false;
            var anim = overlay.GetComponent<VRUIAnimator>();
            if (anim != null && Application.isPlaying) return anim.IsVisible;
            return overlay.activeSelf;
        }

        private static void SetOverlayVisible(GameObject overlay, bool visible, bool immediate)
        {
            if (overlay == null) return;
            var anim = overlay.GetComponent<VRUIAnimator>();
            if (anim != null && Application.isPlaying)
            {
                if (immediate)
                {
                    if (visible) anim.ShowPanelImmediate();
                    else anim.HidePanelImmediate();
                }
                else
                {
                    if (visible) anim.ShowPanel();
                    else anim.HidePanel();
                }
                return;
            }

            if (overlay.activeSelf != visible)
            {
                overlay.SetActive(visible);
            }
        }

        private void EnterGameplayContext()
        {
            if (menuContextBridge != null && menuContextBridge.GameplayEntryButton != null)
            {
                menuContextBridge.GameplayEntryButton.onClick.Invoke();
            }
        }

        private void ApplyAudioGuideState()
        {
            if (audioGuideStateLabel != null)
            {
                audioGuideStateLabel.text = _audioGuideEnabled ? "THUYẾT MINH: ĐANG BẬT" : "THUYẾT MINH: ĐANG TẮT";
                audioGuideStateLabel.color = _audioGuideEnabled
                    ? new Color(0.22f, 0.92f, 0.68f, 1f)
                    : new Color(0.70f, 0.78f, 0.88f, 0.85f);
            }

            if (journeyController != null)
            {
                AudioSource[] sources = journeyController.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i] != null)
                    {
                        sources[i].mute = !_audioGuideEnabled;
                    }
                }
            }
        }

        private void SyncDeviceSettingsLabels()
        {
            OrbitalDirectStereoVRController stereo = OrbitalDirectStereoVRController.ActiveInstance;
            if (toggleStereoLabel != null)
            {
                bool isStereo = stereo == null || stereo.IsStereoMode;
                toggleStereoLabel.text = isStereo ? "CHẾ ĐỘ KÍNH: 2 MẮT VR" : "CHẾ ĐỘ KÍNH: 1 MẮT (MONO)";
            }

            if (toggleCalibrationBarLabel != null)
            {
                bool isOpen = stereo != null && stereo.IsCalibrationOpen;
                toggleCalibrationBarLabel.text = isOpen ? "ẨN THANH CHỈNH VR" : "MỞ THANH CHỈNH VR";
            }
        }

        private bool IsExitLocked()
        {
            return exitController != null && exitController.IsMenuLockedForExit;
        }

        private static void SelectButtonForGamepad(Button btn)
        {
            if (btn != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(btn.gameObject);
            }
        }
    }
}
