using System;
using ORBITAL.Input;
using ORBITAL.Integrations.Cardboard;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VRProject
{
    public enum ControlMode
    {
        StandardControl,
        GazeImmersion
    }

    /// <summary>
    /// Coordinates switching between Standard Control (Xbox + Keyboard) and Gaze Immersion (Dwell),
    /// updates World Space UI status, and delegates Cardboard VR session operations to the single
    /// authoritative <see cref="OrbitalXRSessionManager"/>.
    ///
    /// Lifecycle rules:
    /// - Never initializes, starts, stops, or deinitializes any XRLoader directly.
    /// - Never calls Cardboard <c>Api.ScanDeviceParams()</c> automatically on startup.
    /// - Restores non-VR camera FOV/aspect whenever the centralized XR session stops.
    /// </summary>
    public class VRModeManager : MonoBehaviour, IVRModeToggleTarget, IVRSessionStateSource, IOrbitalXRSessionClient
    {
        [Header("Mode Configuration")]
        [SerializeField] private ControlMode initialMode = ControlMode.GazeImmersion;
        [SerializeField] private InputActionAsset inputActions;

        [Header("XR Session")]
        [SerializeField] private OrbitalXRSessionManager xrSessionManager;

        [Header("Controllers")]
        [SerializeField] private StandardPlayerController playerController;
        [SerializeField] private GazeInteractor gazeInteractor;
        [SerializeField] private EditorHeadSimulator editorHeadSimulator;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private ORBITAL.SolarSystem.OrbitalRigLocomotionController locomotionController;
        [SerializeField] private ORBITAL.UI.OrbitalMenuContextBridge menuContextBridge;

        [Header("World Space UI")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Image standardButtonBg;
        [SerializeField] private Image gazeButtonBg;
        [SerializeField] private Image vrToggleButtonBg;
        [SerializeField] private TMP_Text vrToggleLabel;

        [Header("Demo Targets")]
        [SerializeField] private GazeInteractableObject[] demoObjects;

        private static readonly Color ActiveButtonColor = new Color(0.18f, 0.65f, 0.38f, 1f);
        private static readonly Color InactiveButtonColor = new Color(0.22f, 0.25f, 0.31f, 1f);

        private ControlMode _currentMode;
        private InputAction _switchModeAction;
        private InputAction _toggleVRAction;
        private IOrbitalInputService _inputService;
        private IOrbitalXRSessionService _registeredSessionService;
        private float _defaultFov = 60f;
        private bool _hasAppliedMode;
        private bool _hasReportedCardboardState;
        private bool _lastReportedCardboardActive;

        public ControlMode CurrentMode => _currentMode;
        public bool IsCardboardActive => IsCardboardRunning;
        public string ClientName => nameof(VRModeManager);
        public OrbitalXRSessionManager XRSessionManager => ResolveXRSessionManager();
        public IOrbitalXRSessionService RegisteredXRSessionService => _registeredSessionService;
        public event Action<ControlMode> OnControlModeChanged;
        public event Action<bool> OnCardboardStateChanged;

        public void SetInputService(IOrbitalInputService inputService)
        {
            _inputService = inputService;
            if (_inputService != null && _hasAppliedMode)
            {
                _inputService.SetGazeDwellEnabled(_currentMode != ControlMode.StandardControl);
            }
        }

        private bool IsCardboardRunning
        {
            get
            {
                IOrbitalXRSessionService service = ResolveXRSessionService();
                return service != null && service.IsRunning;
            }
        }

        private void Awake()
        {
            if (mainCamera == null)
                mainCamera = Camera.main;

            if (mainCamera != null)
                _defaultFov = mainCamera.fieldOfView;

            ResolveXRSessionManager();

            if (inputActions != null)
            {
                InputActionMap playerMap = inputActions.FindActionMap("Player", throwIfNotFound: false);
                if (playerMap != null)
                {
                    _switchModeAction = playerMap.FindAction("SwitchMode", throwIfNotFound: false);
                    _toggleVRAction = playerMap.FindAction("ToggleVR", throwIfNotFound: false);
                }
            }
        }

        private void OnEnable()
        {
            _switchModeAction?.Enable();
            _toggleVRAction?.Enable();
            SubscribeToXRSession();
        }

        private void OnDisable()
        {
            _switchModeAction?.Disable();
            _toggleVRAction?.Disable();
            UnsubscribeFromXRSession();
        }

        private void OnDestroy()
        {
            UnsubscribeFromXRSession();
        }

        private void Start()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            SubscribeToXRSession();
            ApplyMode(initialMode);
            RefreshVRStatusLabel();
            NotifyCardboardStateChanged(forceInitial: true);
        }

        private void Update()
        {
            if (_switchModeAction != null && _switchModeAction.WasPressedThisFrame())
                ToggleControlMode();

            if (_toggleVRAction != null && _toggleVRAction.WasPressedThisFrame())
                ToggleCardboardVR();
        }

        public void SetStandardMode() => ApplyMode(ControlMode.StandardControl);
        public void SetGazeMode() => ApplyMode(ControlMode.GazeImmersion);

        public void ToggleControlMode()
        {
            ControlMode next = _currentMode == ControlMode.StandardControl
                ? ControlMode.GazeImmersion
                : ControlMode.StandardControl;
            ApplyMode(next);
        }

        public void ResetDemoObjects()
        {
            if (demoObjects != null)
            {
                foreach (var obj in demoObjects)
                {
                    if (obj != null)
                        obj.ResetState();
                }
            }

            ORBITAL.SolarSystem.OrbitalSolarSystemOrbitController orbitCtrl =
                FindFirstObjectByType<ORBITAL.SolarSystem.OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            if (orbitCtrl != null)
            {
                orbitCtrl.ResetAllCreatorOverrides();
                orbitCtrl.ResetToInitialAngles();
            }

            ORBITAL.SolarSystem.OrbitalEarthSurfaceController surfaceCtrl =
                FindFirstObjectByType<ORBITAL.SolarSystem.OrbitalEarthSurfaceController>(FindObjectsInactive.Include);
            if (surfaceCtrl != null)
            {
                surfaceCtrl.ResetToDayMap();
            }

            ORBITAL.SolarSystem.OrbitalRigLocomotionController resolvedLocomotion = locomotionController != null
                ? locomotionController
                : FindFirstObjectByType<ORBITAL.SolarSystem.OrbitalRigLocomotionController>(FindObjectsInactive.Include);
            if (resolvedLocomotion != null)
            {
                resolvedLocomotion.ResetToInitialPosition();
            }

#if UNITY_EDITOR
            if (editorHeadSimulator != null)
            {
                editorHeadSimulator.ResetHeadRotation();
            }
#endif

            ORBITAL.UI.OrbitalMenuContextBridge resolvedMenuBridge = menuContextBridge != null
                ? menuContextBridge
                : FindFirstObjectByType<ORBITAL.UI.OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            if (resolvedMenuBridge != null)
            {
                resolvedMenuBridge.ResetMenuPoseToDefault();
            }

            if (statusText != null)
            {
                statusText.text =
                    "ĐÃ ĐẶT LẠI HỆ MẶT TRỜI VỀ MẶC ĐỊNH\n" +
                    "Bán kính, độ nghiêng và tốc độ quỹ đạo đã khôi phục cấu hình ban đầu.\n" +
                    "Nhấn VÀO KHÁM PHÁ để tiếp tục quan sát.";
            }
        }

        /// <summary>
        /// Explicitly requests toggling the Google Cardboard VR session via <see cref="OrbitalXRSessionManager"/>.
        /// Never creates a second XR lifecycle owner.
        /// </summary>
        public void ToggleCardboardVR()
        {
#if UNITY_EDITOR
            Debug.Log("[VRModeManager] Đang chạy mô phỏng VR trên PC trong Unity Editor. Dùng R hoặc Xbox Y để căn góc nhìn; bấm Esc / Xbox B / nút THOÁT VR để quay lại PreFlight.");
#else
            IOrbitalXRSessionService sessionService = ResolveXRSessionService();
            if (sessionService == null)
            {
                Debug.LogError("[VRModeManager] OrbitalXRSessionManager is missing; cannot toggle Cardboard VR session.", this);
                return;
            }

            sessionService.RequestToggleSession();
#endif
        }

        /// <summary>
        /// Explicit, optional request to launch Google Cardboard viewer QR scanning.
        /// Requires an already running Cardboard XR session; never called automatically on startup.
        /// </summary>
        public bool RequestViewerQrCodeScan()
        {
            IOrbitalXRSessionService sessionService = ResolveXRSessionService();
            if (sessionService == null)
            {
                Debug.LogWarning("[VRModeManager] OrbitalXRSessionManager is missing; cannot start optional QR scan.", this);
                return false;
            }

            return sessionService.RequestQrCodeScan();
        }

        private void ApplyMode(ControlMode mode)
        {
            _currentMode = mode;
            _hasAppliedMode = true;
            bool isStandard = mode == ControlMode.StandardControl;

            if (playerController != null)
                playerController.SetMode(isStandard);

            if (gazeInteractor != null)
                gazeInteractor.SetDwellEnabled(!isStandard);

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null)
            {
                // Keep Router Dwell preference synchronized without mutating UI/Gameplay/VR context ownership.
                inputService.SetGazeDwellEnabled(!isStandard);
            }

#if UNITY_EDITOR
            if (isStandard && editorHeadSimulator != null)
                editorHeadSimulator.ResetHeadRotation();
#endif

            if (standardButtonBg != null)
                standardButtonBg.color = isStandard ? ActiveButtonColor : InactiveButtonColor;

            if (gazeButtonBg != null)
                gazeButtonBg.color = !isStandard ? ActiveButtonColor : InactiveButtonColor;

            if (statusText != null)
            {
                statusText.text = isStandard
                    ? "CHẾ ĐỘ ĐIỀU KHIỂN THỦ CÔNG (TẮT DWELL)\nTắt kích hoạt tự động khi nhìn — chọn bằng tay cầm hoặc phím cứng\nChọn: Xbox A / E / Space • Quay lại: Xbox B / Esc / Back • VR: Start / P"
                    : "CHẾ ĐỘ NHÌN & GIỮ (GAZE DWELL 1,5s)\nNhìn cố định vào hành tinh hoặc nút để chọn • Nhấn phím cứng sẽ tạm hoãn Dwell\nChọn: Xbox A / E / Space • Quay lại: Xbox B / Esc / Back • Căn góc nhìn: Y / R";
            }

            OnControlModeChanged?.Invoke(_currentMode);
        }

        private IOrbitalInputService ResolveInputService()
        {
            if (_inputService is UnityEngine.Object unityObj && unityObj == null)
            {
                _inputService = null;
            }

            return _inputService ?? OrbitalInputRouter.ActiveInstance;
        }

        private OrbitalXRSessionManager ResolveXRSessionManager()
        {
            if (xrSessionManager == null)
            {
                xrSessionManager = OrbitalXRSessionManager.Instance;
            }

            return xrSessionManager;
        }

        private IOrbitalXRSessionService ResolveXRSessionService()
        {
            if (_registeredSessionService is UnityEngine.Object unityObj && unityObj == null)
            {
                _registeredSessionService = null;
            }

            return _registeredSessionService ?? ResolveXRSessionManager();
        }

        private void SubscribeToXRSession()
        {
            IOrbitalXRSessionService service = ResolveXRSessionManager();
            if (service == null || ReferenceEquals(_registeredSessionService, service))
            {
                return;
            }

            UnsubscribeFromXRSession();
            _registeredSessionService = service;
            _registeredSessionService.RegisterClient(this);
        }

        private void UnsubscribeFromXRSession()
        {
            if (_registeredSessionService != null)
            {
                if (!(_registeredSessionService is UnityEngine.Object unityObj && unityObj == null))
                {
                    _registeredSessionService.UnregisterClient(this);
                }

                _registeredSessionService = null;
            }
        }

        public void OnXRSessionRunningStateChanged(bool isActive)
        {
            HandleXRSessionStateChanged(isActive);
        }

        private void HandleXRSessionStateChanged(bool isActive)
        {
            if (!isActive && mainCamera != null)
            {
                mainCamera.ResetAspect();
                mainCamera.fieldOfView = _defaultFov;
            }

            RefreshVRStatusLabel();
            NotifyCardboardStateChanged();
        }

        private void NotifyCardboardStateChanged(bool forceInitial = false)
        {
            bool active = IsCardboardRunning;
            if (!forceInitial && _hasReportedCardboardState && _lastReportedCardboardActive == active)
            {
                return;
            }

            _hasReportedCardboardState = true;
            _lastReportedCardboardActive = active;
            OnCardboardStateChanged?.Invoke(active);
        }

        private void RefreshVRStatusLabel()
        {
            bool running = IsCardboardRunning;
            if (vrToggleLabel != null)
            {
#if UNITY_EDITOR
                vrToggleLabel.text = "MÔ PHỎNG VR PC\n(R / Y: Căn góc nhìn)";
#else
                vrToggleLabel.text = running ? "CHẾ ĐỘ VR: ĐANG BẬT (V)" : "CHẾ ĐỘ VR: ĐANG TẮT (V)";
#endif
            }
            if (vrToggleButtonBg != null)
                vrToggleButtonBg.color = running ? ActiveButtonColor : InactiveButtonColor;
        }
    }
}
