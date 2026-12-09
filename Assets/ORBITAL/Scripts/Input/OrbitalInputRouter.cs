using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: InternalsVisibleTo("ORBITAL.Tests.EditMode")]

namespace ORBITAL.Input
{
    /// <summary>
    /// Central input coordination service for ORBITAL.
    /// Owns a cloned runtime instance of <see cref="InputActionAsset"/> (GameControls.inputactions),
    /// arbitrates mutually exclusive UI vs Gameplay contexts, emits VR comfort/lifecycle requests
    /// without invoking Cardboard APIs directly, tracks physical peripherals safely, and manages
    /// zero-polling Gaze Dwell suppression.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class OrbitalInputRouter : MonoBehaviour, IOrbitalInputService
    {
        private const string UIMapName = "UI";
        private const string GameplayMapName = "Gameplay";
        private const string VRMapName = "VR";

        private const float MinDwellSeconds = 0.5f;
        private const float MaxDwellSeconds = 5.0f;
        private const float MinSuppressionSeconds = 0.0f;
        private const float MaxSuppressionSeconds = 10.0f;

        // Active-instance guard (NOT an auto-spawning global singleton).
        // Future systems should receive IOrbitalInputService via Inspector reference or injection.
        private static OrbitalInputRouter _activeInstance;

        [Header("Input Asset")]
        [SerializeField] private InputActionAsset inputActionsAsset;

        [Header("Initial Context")]
        [SerializeField] private OrbitalInputContext initialContext = OrbitalInputContext.UI;
        [SerializeField] private bool enableVRActionsOnStart = true;

        [Header("Gaze & Dwell Coordination")]
        [SerializeField] private bool gazeDwellEnabled = true;
        [SerializeField, Range(MinDwellSeconds, MaxDwellSeconds)] private float gazeDwellDuration = 1.5f;
        [SerializeField, Range(MinSuppressionSeconds, MaxSuppressionSeconds)] private float physicalSuppressionDuration = 1.75f;

        private InputActionAsset _runtimeActions;
        private InputActionMap _uiMap;
        private InputActionMap _gameplayMap;
        private InputActionMap _vrMap;

        // Cached UI actions
        private InputAction _uiNavigate;
        private InputAction _uiSubmit;
        private InputAction _uiCancel;
        private InputAction _uiPoint;
        private InputAction _uiClick;
        private InputAction _uiScroll;

        // Cached Gameplay actions
        private InputAction _gameplayInteract;
        private InputAction _gameplayBack;
        private InputAction _gameplayPause;

        // Cached VR actions
        private InputAction _vrRecenter;
        private InputAction _vrToggleVR;

        private Func<double> _timeProvider;
        private OrbitalInputContext _currentContext = OrbitalInputContext.None;
        private PhysicalInputDeviceType _activePhysicalDevice = PhysicalInputDeviceType.None;
        private bool _vrActionsEnabled;
        private bool _isInitialized;
        private bool _defaultsApplied;
        private bool _isSubscribed;
        private bool _isDeviceListenerRegistered;
        private bool _isDuplicateGuardTriggered;

        private double _dwellSuppressedUntil = double.NegativeInfinity;
        private bool _lastReportedSuppressionState;
        private int _lastContextSwitchFrame = -1;
        private double _lastContextSwitchTime = double.NegativeInfinity;

        /// <summary>
        /// Exposes the currently active router instance for diagnostic/guard inspection only.
        /// Prefer injecting <see cref="IOrbitalInputService"/> directly into consumer components.
        /// </summary>
        public static OrbitalInputRouter ActiveInstance => _activeInstance;

        public OrbitalInputContext CurrentContext => _currentContext;
        public PhysicalInputDeviceType ActivePhysicalDevice => _activePhysicalDevice;
        public bool IsInitialized => _isInitialized;

        /// <summary>
        /// Read-only access to the single runtime-cloned <see cref="InputActionAsset"/> owned by this router.
        /// Consumers must never clone this asset or independently toggle its Action Maps.
        /// </summary>
        public InputActionAsset RuntimeActionsAsset => _runtimeActions;

        public bool IsGamepadConnected { get; private set; }
        public bool IsKeyboardConnected { get; private set; }
        public bool IsMouseConnected { get; private set; }
        public bool IsTouchscreenConnected { get; private set; }
        public string ActiveGamepadName { get; private set; } = string.Empty;

        public bool IsGazeTargetingAllowed => true;
        public bool IsGazeDwellEnabled => gazeDwellEnabled;
        public float GazeDwellDuration => gazeDwellDuration;
        public float PhysicalSuppressionDuration => physicalSuppressionDuration;
        public bool AreVRActionsEnabled => _vrActionsEnabled;
        public bool IsToggleVRAvailable =>
            _vrActionsEnabled &&
            (_currentContext == OrbitalInputContext.UI || _currentContext == OrbitalInputContext.VR);
        public bool IsRecenterAvailable =>
            _vrActionsEnabled &&
            _currentContext == OrbitalInputContext.VR;

        public bool IsGazeDwellSuppressed
        {
            get
            {
                bool suppressed = GetNow() < _dwellSuppressedUntil;
                if (!suppressed && _lastReportedSuppressionState)
                {
                    _lastReportedSuppressionState = false;
                    OnGazeDwellSuppressionChanged?.Invoke(false);
                }
                return suppressed;
            }
        }

        public bool ShouldAllowGazeDwell => gazeDwellEnabled && !IsGazeDwellSuppressed;

        public float RemainingDwellSuppressionSeconds
        {
            get
            {
                double remaining = _dwellSuppressedUntil - GetNow();
                return remaining > 0.0 ? (float)remaining : 0f;
            }
        }

        public event Action<OrbitalInputContext, OrbitalInputContext> OnContextChanged;
        public event Action OnInitialized;
        public event Action<PhysicalInputDeviceType> OnActivePhysicalDeviceChanged;
        public event Action OnConnectedDevicesChanged;
        public event Action<bool> OnGazeDwellSuppressionChanged;

        public event Action<Vector2> OnUINavigate;
        public event Action OnUISubmit;
        public event Action OnUICancel;
        public event Action<Vector2> OnUIPoint;
        public event Action OnUIClick;
        public event Action<Vector2> OnUIScroll;

        public event Action OnGameplayInteract;
        public event Action OnGameplayBack;
        public event Action OnGameplayPause;

        public event Action OnRecenterRequested;
        public event Action OnToggleVRRequested;

        private void Awake()
        {
            EnsureTimeProvider();
            ApplyInitialDefaultsIfNeeded();

            if (!_isInitialized && inputActionsAsset != null)
            {
                InitializeRuntimeActions(inputActionsAsset);
            }
        }

        private void OnEnable()
        {
            EnsureTimeProvider();
            ApplyInitialDefaultsIfNeeded();

            if (_activeInstance != null && _activeInstance != this)
            {
                _isDuplicateGuardTriggered = true;
                Debug.LogError(
                    $"[OrbitalInputRouter] Duplicate active router detected on '{name}'. " +
                    $"Only one active OrbitalInputRouter is allowed (existing: '{_activeInstance.name}'). Disabling duplicate.",
                    this);
                enabled = false;
                return;
            }

            _isDuplicateGuardTriggered = false;
            _activeInstance = this;

            if (!_isInitialized)
            {
                if (inputActionsAsset == null)
                {
                    Debug.LogError(
                        $"[OrbitalInputRouter] Missing InputActionAsset reference on '{name}'. " +
                        "Assign 'Assets/VRProject/Input/GameControls.inputactions' or call Initialize().",
                        this);
                    return;
                }

                if (!InitializeRuntimeActions(inputActionsAsset))
                {
                    return;
                }
            }

            RegisterDeviceListener();
            RefreshConnectedDevices(notify: false);
            SubscribeActions();
            ApplyActiveActionMaps();
        }

        private void OnDisable()
        {
            UnsubscribeActions();
            UnregisterDeviceListener();
            DisableAllActionMaps();

            if (_activeInstance == this && !_isDuplicateGuardTriggered)
            {
                _activeInstance = null;
            }
        }

        private void OnDestroy()
        {
            UnsubscribeActions();
            UnregisterDeviceListener();
            DisableAllActionMaps();

            if (_activeInstance == this)
            {
                _activeInstance = null;
            }

            if (_runtimeActions != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeActions);
                }
                else
                {
                    DestroyImmediate(_runtimeActions);
                }
                _runtimeActions = null;
            }

            ClearCachedActionReferences();
            _isInitialized = false;
        }

        /// <summary>
        /// Explicitly initializes or re-initializes the router with an InputActionAsset and optional time provider
        /// (useful for deterministic EditMode/PlayMode validation or runtime dependency injection).
        /// </summary>
        public bool Initialize(InputActionAsset asset, Func<double> customTimeProvider = null)
        {
            if (customTimeProvider != null)
            {
                _timeProvider = customTimeProvider;
            }
            else
            {
                EnsureTimeProvider();
            }

            ApplyInitialDefaultsIfNeeded();

            if (asset == null)
            {
                Debug.LogError("[OrbitalInputRouter] Initialize called with a null InputActionAsset.", this);
                return false;
            }

            bool wasActive = isActiveAndEnabled && _activeInstance == this;
            if (wasActive)
            {
                UnsubscribeActions();
                DisableAllActionMaps();
            }

            if (_runtimeActions != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeActions);
                }
                else
                {
                    DestroyImmediate(_runtimeActions);
                }
                _runtimeActions = null;
            }

            inputActionsAsset = asset;
            bool ok = InitializeRuntimeActions(asset);
            if (!ok)
            {
                return false;
            }

            if (isActiveAndEnabled && (_activeInstance == null || _activeInstance == this))
            {
                _activeInstance = this;
                RegisterDeviceListener();
                RefreshConnectedDevices(notify: false);
                SubscribeActions();
                ApplyActiveActionMaps();
            }

            return true;
        }

        /// <summary>
        /// Explicitly switches between mutually exclusive foreground contexts (UI, Gameplay, or None).
        /// Disables the previous context before enabling the new context and records a same-frame guard
        /// to prevent carry-over confirmation triggers.
        /// </summary>
        public void SetContext(OrbitalInputContext context)
        {
            ApplyInitialDefaultsIfNeeded();
            OrbitalInputContext previous = _currentContext;
            if (previous == context)
            {
                if (_isInitialized && isActiveAndEnabled)
                {
                    ApplyActiveActionMaps();
                }
                return;
            }

            _currentContext = context;
            _lastContextSwitchFrame = Time.frameCount;
            _lastContextSwitchTime = GetNow();

            if (_isInitialized && isActiveAndEnabled)
            {
                ApplyActiveActionMaps();
            }

            OnContextChanged?.Invoke(previous, _currentContext);
        }

        /// <summary>
        /// Enables or disables VR-level comfort/lifecycle actions (Recenter, ToggleVR) independently
        /// of the UI/Gameplay context.
        /// </summary>
        public void SetVRActionsEnabled(bool isEnabled)
        {
            ApplyInitialDefaultsIfNeeded();
            if (_vrActionsEnabled == isEnabled)
            {
                return;
            }

            _vrActionsEnabled = isEnabled;
            if (_isInitialized && isActiveAndEnabled)
            {
                ApplyVRActionMapState();
            }
        }

        public void SetGazeDwellEnabled(bool isEnabled)
        {
            gazeDwellEnabled = isEnabled;
        }

        public void SetGazeDwellDuration(float seconds)
        {
            gazeDwellDuration = Mathf.Clamp(seconds, MinDwellSeconds, MaxDwellSeconds);
        }

        public void SetPhysicalSuppressionDuration(float seconds)
        {
            physicalSuppressionDuration = Mathf.Clamp(seconds, MinSuppressionSeconds, MaxSuppressionSeconds);
        }

        /// <summary>
        /// Clears any active physical-input Dwell suppression immediately.
        /// </summary>
        public void ClearDwellSuppression()
        {
            _dwellSuppressedUntil = double.NegativeInfinity;
            if (_lastReportedSuppressionState)
            {
                _lastReportedSuppressionState = false;
                OnGazeDwellSuppressionChanged?.Invoke(false);
            }
        }

        /// <summary>
        /// Allows external physical input bridges (for example, UI EventSystem modules) to report
        /// a physical interaction so Gaze Dwell suppression stays synchronized without polling.
        /// </summary>
        public void NotifyPhysicalInteraction(PhysicalInputDeviceType deviceType)
        {
            if (deviceType == PhysicalInputDeviceType.None)
            {
                return;
            }

            SetActivePhysicalDevice(deviceType);

            if (physicalSuppressionDuration <= 0f)
            {
                return;
            }

            bool wasSuppressed = GetNow() < _dwellSuppressedUntil;
            _dwellSuppressedUntil = GetNow() + physicalSuppressionDuration;

            if (!wasSuppressed || !_lastReportedSuppressionState)
            {
                _lastReportedSuppressionState = true;
                OnGazeDwellSuppressionChanged?.Invoke(true);
            }
        }

        private bool InitializeRuntimeActions(InputActionAsset sourceAsset)
        {
            ClearCachedActionReferences();
            _isInitialized = false;

            if (_runtimeActions != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeActions);
                }
                else
                {
                    DestroyImmediate(_runtimeActions);
                }
                _runtimeActions = null;
            }

            // Clone at runtime so enabling/disabling maps never mutates the shared project asset.
            _runtimeActions = Instantiate(sourceAsset);
            _runtimeActions.name = sourceAsset.name + " (Runtime)";

            _uiMap = _runtimeActions.FindActionMap(UIMapName, throwIfNotFound: false);
            _gameplayMap = _runtimeActions.FindActionMap(GameplayMapName, throwIfNotFound: false);
            _vrMap = _runtimeActions.FindActionMap(VRMapName, throwIfNotFound: false);

            if (_uiMap == null || _gameplayMap == null || _vrMap == null)
            {
                Debug.LogError(
                    $"[OrbitalInputRouter] Required Action Maps missing in '{sourceAsset.name}'. " +
                    $"Found: UI={_uiMap != null}, Gameplay={_gameplayMap != null}, VR={_vrMap != null}.",
                    this);
                return false;
            }

            _uiNavigate = FindRequiredAction(_uiMap, "Navigate");
            _uiSubmit = FindRequiredAction(_uiMap, "Submit");
            _uiCancel = FindRequiredAction(_uiMap, "Cancel");
            _uiPoint = FindRequiredAction(_uiMap, "Point");
            _uiClick = FindRequiredAction(_uiMap, "Click");
            _uiScroll = FindRequiredAction(_uiMap, "Scroll");

            _gameplayInteract = FindRequiredAction(_gameplayMap, "Interact");
            _gameplayBack = FindRequiredAction(_gameplayMap, "Back");
            _gameplayPause = FindRequiredAction(_gameplayMap, "Pause");

            _vrRecenter = FindRequiredAction(_vrMap, "Recenter");
            _vrToggleVR = FindRequiredAction(_vrMap, "ToggleVR");

            bool allFound =
                _uiNavigate != null && _uiSubmit != null && _uiCancel != null &&
                _uiPoint != null && _uiClick != null && _uiScroll != null &&
                _gameplayInteract != null && _gameplayBack != null && _gameplayPause != null &&
                _vrRecenter != null && _vrToggleVR != null;

            if (!allFound)
            {
                return false;
            }

            // Ensure all maps start disabled (including legacy Player map, which this router never enables).
            DisableAllActionMaps();
            _isInitialized = true;
            OnInitialized?.Invoke();
            return true;
        }

        private InputAction FindRequiredAction(InputActionMap map, string actionName)
        {
            InputAction action = map.FindAction(actionName, throwIfNotFound: false);
            if (action == null)
            {
                Debug.LogError(
                    $"[OrbitalInputRouter] Required action '{map.name}/{actionName}' not found in InputActionAsset.",
                    this);
            }
            return action;
        }

        private void ClearCachedActionReferences()
        {
            _uiMap = null;
            _gameplayMap = null;
            _vrMap = null;

            _uiNavigate = null;
            _uiSubmit = null;
            _uiCancel = null;
            _uiPoint = null;
            _uiClick = null;
            _uiScroll = null;

            _gameplayInteract = null;
            _gameplayBack = null;
            _gameplayPause = null;

            _vrRecenter = null;
            _vrToggleVR = null;
        }

        /// <summary>
        /// Returns true if any activation action owned by this router (UI Submit, UI Click, or Gameplay Interact)
        /// is currently pressed on the active frame.
        /// </summary>
        public bool HasPressedActivationInput()
        {
            if (!_isInitialized)
            {
                return false;
            }

            return (_uiSubmit != null && _uiSubmit.IsPressed()) ||
                   (_gameplayInteract != null && _gameplayInteract.IsPressed()) ||
                   (_uiClick != null && _uiClick.IsPressed());
        }

        /// <summary>
        /// Allows same-assembly integration helpers (such as <see cref="UI.OrbitalUIModuleBinder"/>)
        /// to ask the router to re-enforce its authoritative Action Map enable/disable state
        /// after binding an external Unity module to the router's runtime actions.
        /// </summary>
        internal void ReapplyActiveActionMaps()
        {
            if (_isInitialized && isActiveAndEnabled)
            {
                ApplyActiveActionMaps();
            }
        }

        private void ApplyActiveActionMaps()
        {
            if (!_isInitialized)
            {
                return;
            }

            // Always disable inactive map BEFORE enabling the target map so overlapping physical keys
            // (e.g., Xbox A / Space / Xbox B / Escape) cannot fire in both maps.
            switch (_currentContext)
            {
                case OrbitalInputContext.UI:
                    _gameplayMap?.Disable();
                    _uiMap?.Enable();
                    break;

                case OrbitalInputContext.Gameplay:
                    _uiMap?.Disable();
                    _gameplayMap?.Enable();
                    break;

                case OrbitalInputContext.VR:
                    _uiMap?.Disable();
                    _gameplayMap?.Disable();
                    break;

                case OrbitalInputContext.None:
                default:
                    _uiMap?.Disable();
                    _gameplayMap?.Disable();
                    break;
            }

            ApplyVRActionMapState();
        }

        private void ApplyVRActionMapState()
        {
            if (_vrToggleVR == null || _vrRecenter == null)
            {
                return;
            }

            // Enable/disable ToggleVR and Recenter individually inside the existing VR Action Map
            // (retaining GameControls.inputactions schema unchanged):
            // - ToggleVR is available in UI and VR contexts (with Hold interaction intact).
            // - Recenter is available ONLY in VR context (blocked in UI, Gameplay, and None).
            if (IsToggleVRAvailable)
            {
                _vrToggleVR.Enable();
            }
            else
            {
                _vrToggleVR.Disable();
            }

            if (IsRecenterAvailable)
            {
                _vrRecenter.Enable();
            }
            else
            {
                _vrRecenter.Disable();
            }
        }

        private void DisableAllActionMaps()
        {
            if (_runtimeActions == null)
            {
                return;
            }

            foreach (InputActionMap map in _runtimeActions.actionMaps)
            {
                map.Disable();
            }
        }

        private void SubscribeActions()
        {
            if (!_isInitialized || _isSubscribed)
            {
                return;
            }

            _uiNavigate.performed += HandleUINavigate;
            _uiSubmit.performed += HandleUISubmit;
            _uiCancel.performed += HandleUICancel;
            _uiPoint.performed += HandleUIPoint;
            _uiClick.performed += HandleUIClick;
            _uiScroll.performed += HandleUIScroll;

            _gameplayInteract.performed += HandleGameplayInteract;
            _gameplayBack.performed += HandleGameplayBack;
            _gameplayPause.performed += HandleGameplayPause;

            _vrRecenter.performed += HandleVRRecenter;
            _vrToggleVR.performed += HandleVRToggleVR;

            _isSubscribed = true;
        }

        private void UnsubscribeActions()
        {
            if (!_isSubscribed)
            {
                return;
            }

            if (_uiNavigate != null) _uiNavigate.performed -= HandleUINavigate;
            if (_uiSubmit != null) _uiSubmit.performed -= HandleUISubmit;
            if (_uiCancel != null) _uiCancel.performed -= HandleUICancel;
            if (_uiPoint != null) _uiPoint.performed -= HandleUIPoint;
            if (_uiClick != null) _uiClick.performed -= HandleUIClick;
            if (_uiScroll != null) _uiScroll.performed -= HandleUIScroll;

            if (_gameplayInteract != null) _gameplayInteract.performed -= HandleGameplayInteract;
            if (_gameplayBack != null) _gameplayBack.performed -= HandleGameplayBack;
            if (_gameplayPause != null) _gameplayPause.performed -= HandleGameplayPause;

            if (_vrRecenter != null) _vrRecenter.performed -= HandleVRRecenter;
            if (_vrToggleVR != null) _vrToggleVR.performed -= HandleVRToggleVR;

            _isSubscribed = false;
        }

        private void RegisterDeviceListener()
        {
            if (_isDeviceListenerRegistered)
            {
                return;
            }

            InputSystem.onDeviceChange += HandleDeviceChange;
            _isDeviceListenerRegistered = true;
        }

        private void UnregisterDeviceListener()
        {
            if (!_isDeviceListenerRegistered)
            {
                return;
            }

            InputSystem.onDeviceChange -= HandleDeviceChange;
            _isDeviceListenerRegistered = false;
        }

        private void HandleDeviceChange(InputDevice device, InputDeviceChange change)
        {
            switch (change)
            {
                case InputDeviceChange.Added:
                case InputDeviceChange.Removed:
                case InputDeviceChange.Disconnected:
                case InputDeviceChange.Reconnected:
                case InputDeviceChange.Enabled:
                case InputDeviceChange.Disabled:
                    RefreshConnectedDevices(notify: true);
                    break;
            }
        }

        private void RefreshConnectedDevices(bool notify)
        {
            bool hasGamepad = false;
            bool hasKeyboard = false;
            bool hasMouse = false;
            bool hasTouchscreen = false;
            string gamepadName = string.Empty;

            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                InputDevice d = devices[i];
                if (d == null || !d.enabled)
                {
                    continue;
                }

                if (d is Gamepad gp)
                {
                    hasGamepad = true;
                    if (string.IsNullOrEmpty(gamepadName))
                    {
                        gamepadName = !string.IsNullOrEmpty(gp.displayName) ? gp.displayName : gp.name;
                    }
                }
                else if (d is Keyboard)
                {
                    hasKeyboard = true;
                }
                else if (d is Mouse)
                {
                    hasMouse = true;
                }
                else if (d is Touchscreen)
                {
                    hasTouchscreen = true;
                }
            }

            IsGamepadConnected = hasGamepad;
            IsKeyboardConnected = hasKeyboard;
            IsMouseConnected = hasMouse;
            IsTouchscreenConnected = hasTouchscreen;
            ActiveGamepadName = gamepadName;

            // If the previously active physical device is no longer connected, fall back cleanly to None.
            // Never automatically switch CurrentContext when a device connects or disconnects.
            if (!IsDeviceCategoryConnected(_activePhysicalDevice))
            {
                SetActivePhysicalDevice(PhysicalInputDeviceType.None);
            }

            if (notify)
            {
                OnConnectedDevicesChanged?.Invoke();
            }
        }

        private bool IsDeviceCategoryConnected(PhysicalInputDeviceType deviceType)
        {
            return deviceType switch
            {
                PhysicalInputDeviceType.Gamepad => IsGamepadConnected,
                PhysicalInputDeviceType.Keyboard => IsKeyboardConnected,
                PhysicalInputDeviceType.Mouse => IsMouseConnected,
                PhysicalInputDeviceType.Touchscreen => IsTouchscreenConnected,
                _ => true
            };
        }

        private void SetActivePhysicalDevice(PhysicalInputDeviceType deviceType)
        {
            if (_activePhysicalDevice == deviceType)
            {
                return;
            }

            _activePhysicalDevice = deviceType;
            OnActivePhysicalDeviceChanged?.Invoke(_activePhysicalDevice);
        }

        private bool IsBlockedByRecentContextSwitch()
        {
            // Prevent same-frame/same-instant carry-over when a button press switches context
            // (e.g., Xbox A closing UI into Gameplay must not immediately trigger Gameplay/Interact).
            return Time.frameCount == _lastContextSwitchFrame &&
                   Math.Abs(GetNow() - _lastContextSwitchTime) < 0.0001;
        }

        private static PhysicalInputDeviceType ClassifyDevice(InputAction.CallbackContext context)
        {
            InputDevice device = context.control?.device;
            if (device is Gamepad) return PhysicalInputDeviceType.Gamepad;
            if (device is Keyboard) return PhysicalInputDeviceType.Keyboard;
            if (device is Mouse) return PhysicalInputDeviceType.Mouse;
            if (device is Touchscreen) return PhysicalInputDeviceType.Touchscreen;
            return PhysicalInputDeviceType.None;
        }

        private void ApplyInitialDefaultsIfNeeded()
        {
            if (_defaultsApplied)
            {
                return;
            }

            _defaultsApplied = true;
            _currentContext = initialContext;
            _vrActionsEnabled = enableVRActionsOnStart;
        }

        private void EnsureTimeProvider()
        {
            if (_timeProvider == null)
            {
                _timeProvider = DefaultTimeProvider;
            }
        }

        private double GetNow()
        {
            EnsureTimeProvider();
            return _timeProvider();
        }

        private static double DefaultTimeProvider() => Time.unscaledTimeAsDouble;

        // ---------------- UI Action Handlers ----------------

        private void HandleUINavigate(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI) return;
            Vector2 value = context.ReadValue<Vector2>();
            if (value.sqrMagnitude < 0.0001f) return;

            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnUINavigate?.Invoke(value);
        }

        private void HandleUISubmit(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnUISubmit?.Invoke();
        }

        private void HandleUICancel(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnUICancel?.Invoke();
        }

        private void HandleUIPoint(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI) return;
            // Passive pointer movement does NOT suppress Gaze Dwell so accidental mouse nudges do not break Dwell.
            OnUIPoint?.Invoke(context.ReadValue<Vector2>());
        }

        private void HandleUIClick(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI || IsBlockedByRecentContextSwitch()) return;
            if (!context.ReadValueAsButton()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnUIClick?.Invoke();
        }

        private void HandleUIScroll(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.UI) return;
            Vector2 value = context.ReadValue<Vector2>();
            if (value.sqrMagnitude < 0.0001f) return;

            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnUIScroll?.Invoke(value);
        }

        // ---------------- Gameplay Action Handlers ----------------

        private void HandleGameplayInteract(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.Gameplay || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnGameplayInteract?.Invoke();
        }

        private void HandleGameplayBack(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.Gameplay || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnGameplayBack?.Invoke();
        }

        private void HandleGameplayPause(InputAction.CallbackContext context)
        {
            if (_currentContext != OrbitalInputContext.Gameplay || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnGameplayPause?.Invoke();
        }

        // ---------------- VR Action Handlers (Request-Only) ----------------

        private void HandleVRRecenter(InputAction.CallbackContext context)
        {
            if (!IsRecenterAvailable || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnRecenterRequested?.Invoke();
        }

        private void HandleVRToggleVR(InputAction.CallbackContext context)
        {
            if (!IsToggleVRAvailable || IsBlockedByRecentContextSwitch()) return;
            NotifyPhysicalInteraction(ClassifyDevice(context));
            OnToggleVRRequested?.Invoke();
        }

#if UNITY_EDITOR
        // Unity EditMode does not invoke MonoBehaviour lifecycle callbacks on non-[ExecuteAlways] components.
        // These internal forwarders allow EditMode tests to execute the exact production lifecycle paths
        // without adding [ExecuteAlways] to a runtime input router.
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();

        internal bool IsRuntimeMapEnabledForTests(string mapName)
        {
            InputActionMap map = _runtimeActions?.FindActionMap(mapName, throwIfNotFound: false);
            return map != null && map.enabled;
        }

        internal bool IsRuntimeActionEnabledForTests(string mapName, string actionName)
        {
            InputAction action = _runtimeActions?.FindActionMap(mapName, throwIfNotFound: false)?
                .FindAction(actionName, throwIfNotFound: false);
            return action != null && action.enabled;
        }
#endif
    }
}
