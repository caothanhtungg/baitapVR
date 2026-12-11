using System;
using System.Collections;
using System.Collections.Generic;
using Google.XR.Cardboard;
using ORBITAL.Preferences;
using UnityEngine;
using UnityEngine.XR.Management;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Explicit runtime lifecycle states for the centralized Google Cardboard XR session.
    /// Stereo rendering only begins when transitioning into <see cref="Starting"/> / <see cref="Running"/>
    /// (after <see cref="ConfiguringViewer"/> has succeeded).
    /// </summary>
    public enum OrbitalXRSessionState
    {
        Uninitialized = 0,
        Initializing = 1,
        Initialized = 2,
        ConfiguringViewer = 3,
        Starting = 4,
        Running = 5,
        Stopping = 6,
        Failed = 7
    }

    /// <summary>
    /// Minimal injectable abstraction over Unity XR Management 4.6.1 and Google Cardboard XR Plugin 1.36.0.
    /// Allows deterministic EditMode/PlayMode unit testing without faking platform globals or modifying third-party packages.
    /// </summary>
    public interface IOrbitalCardboardXRBackend
    {
        bool IsPlatformSupported { get; }
        bool HasXRManager { get; }
        bool HasAnyActiveLoader { get; }
        bool IsInitializationComplete { get; }
        bool IsActiveLoaderCardboard { get; }
        string ActiveLoaderName { get; }

        IEnumerator InitializeLoader();
        void StartSubsystems();
        void StopSubsystems();
        void DeinitializeLoader();

        bool HasDeviceParams();
        bool HasNewDeviceParams();
        void SaveDeviceParams(string uri);
        void ReloadDeviceParams();
        void ScanDeviceParams();
        void UpdateScreenParams();
        void Recenter();

        bool IsGearButtonPressed { get; }
        bool IsCloseButtonPressed { get; }
    }

    /// <summary>
    /// Read-only event contract for observing Google Cardboard overlay close-button (<c>X</c>)
    /// presses during an active owned Cardboard XR session without duplicating polling loops.
    /// </summary>
    public interface IOrbitalCardboardCloseButtonSource
    {
        bool IsCardboardSessionActiveForClose { get; }
        event Action OnCloseButtonPressed;
    }

    /// <summary>
    /// Contract for scene-scoped XR clients (such as <c>VRModeManager</c> and <see cref="OrbitalVRBridge"/>)
    /// that register with the persistent <see cref="OrbitalXRSessionManager"/> on scene enable
    /// and unregister cleanly on disable/destroy so no stale references remain across scene transitions.
    /// </summary>
    public interface IOrbitalXRSessionClient
    {
        string ClientName { get; }
        void OnXRSessionRunningStateChanged(bool isRunning);
    }

    /// <summary>
    /// Read/control contract for observing and explicitly requesting Cardboard XR session operations.
    /// </summary>
    public interface IOrbitalXRSessionService : IVRSessionStateSource
    {
        OrbitalXRSessionState State { get; }
        bool IsInitialized { get; }
        bool IsRunning { get; }
        bool IsTransitioning { get; }
        bool IsOwnedSessionActive { get; }
        bool IsQrScanPending { get; }
        bool IsSafeToRetryStart { get; }
        int RegisteredClientCount { get; }
        OrbitalViewerProfileSource CurrentViewerProfileSource { get; }
        string LastUserMessage { get; }
        string LastTechnicalError { get; }

        event Action<OrbitalXRSessionState, OrbitalXRSessionState> OnStateChanged;
        event Action<string> OnStatusMessageChanged;
        event Action<string> OnUserError;
        event Action<bool> OnQrScanCompleted;

        bool RegisterClient(IOrbitalXRSessionClient client);
        bool UnregisterClient(IOrbitalXRSessionClient client);
        bool IsClientRegistered(IOrbitalXRSessionClient client);

        bool RequestStartSession();
        bool RequestStopSession();
        bool RequestToggleSession();
        bool RequestQrCodeScan();
        bool RequestRecenter();
    }

    /// <summary>
    /// Production XR backend calling the exact verified APIs of Unity XR Plug-in Management 4.6.1
    /// and Google Cardboard XR Plugin 1.36.0.
    /// </summary>
    internal sealed class GoogleCardboardXRBackend : IOrbitalCardboardXRBackend
    {
        public bool IsPlatformSupported
        {
            get
            {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
                return true;
#else
                return false;
#endif
            }
        }

        private static XRManagerSettings Manager =>
            XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;

        public bool HasXRManager => Manager != null;

        public bool HasAnyActiveLoader => Manager != null && Manager.activeLoader != null;

        public bool IsInitializationComplete => Manager != null && Manager.isInitializationComplete;

        public bool IsActiveLoaderCardboard =>
            Manager != null && Manager.activeLoader is Google.XR.Cardboard.XRLoader;

        public string ActiveLoaderName =>
            Manager != null && Manager.activeLoader != null
                ? Manager.activeLoader.GetType().FullName
                : string.Empty;

        public IEnumerator InitializeLoader()
        {
            XRManagerSettings manager = Manager;
            if (manager == null)
            {
                yield break;
            }

            yield return manager.InitializeLoader();
        }

        public void StartSubsystems()
        {
            Manager?.StartSubsystems();
            OrbitalCardboardViewportScaler.ApplyFixedDiagonalViewportIfNeeded(force: true);
            OrbitalCardboardViewportScaler.ApplyHeadTrackerSmoothing();
        }

        public void StopSubsystems()
        {
            OrbitalCardboardViewportScaler.ResetAppliedCache();
            Manager?.StopSubsystems();
        }

        public void DeinitializeLoader()
        {
            OrbitalCardboardViewportScaler.ResetAppliedCache();
            Manager?.DeinitializeLoader();
        }

        public bool HasDeviceParams() => Api.HasDeviceParams();

        public bool HasNewDeviceParams() => Api.HasNewDeviceParams();

        public void SaveDeviceParams(string uri) => Api.SaveDeviceParams(uri);

        public void ReloadDeviceParams()
        {
            Api.ReloadDeviceParams();
            OrbitalCardboardViewportScaler.ApplyHeadTrackerSmoothing();
        }

        public void ScanDeviceParams() => Api.ScanDeviceParams();

        public void UpdateScreenParams()
        {
            Api.UpdateScreenParams();
            OrbitalCardboardViewportScaler.ApplyFixedDiagonalViewportIfNeeded(force: false);
        }

        public void Recenter() => Api.Recenter();

        public bool IsGearButtonPressed => Api.IsGearButtonPressed;

        public bool IsCloseButtonPressed => Api.IsCloseButtonPressed;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Unity Editor Play-Mode simulation backend enabling full PreFlight -> MainVRScene -> PreFlight
    /// testing on PC with Xbox controller or keyboard when Google Cardboard native SDK is unavailable.
    /// Completely compiled out of player builds.
    /// </summary>
    internal sealed class EditorSimulatedCardboardXRBackend : IOrbitalCardboardXRBackend
    {
        private bool _hasActiveLoader;
        private bool _isInitialized;
        private bool _hasDeviceParams = true;

        public bool IsPlatformSupported => true;
        public bool HasXRManager => true;
        public bool HasAnyActiveLoader => _hasActiveLoader;
        public bool IsInitializationComplete => _isInitialized;
        public bool IsActiveLoaderCardboard => _hasActiveLoader;
        public string ActiveLoaderName => _hasActiveLoader ? "ORBITAL.EditorSimulatedCardboardXRLoader" : string.Empty;

        public IEnumerator InitializeLoader()
        {
            _hasActiveLoader = true;
            _isInitialized = true;
            yield break;
        }

        public void StartSubsystems() { }

        public void StopSubsystems() { }

        public void DeinitializeLoader()
        {
            _hasActiveLoader = false;
            _isInitialized = false;
        }

        public bool HasDeviceParams() => _hasDeviceParams;

        public bool HasNewDeviceParams() => false;

        public void SaveDeviceParams(string uri)
        {
            if (!string.IsNullOrEmpty(uri))
            {
                _hasDeviceParams = true;
            }
        }

        public void ReloadDeviceParams() { }

        public void ScanDeviceParams()
        {
            _hasDeviceParams = true;
        }

        public void UpdateScreenParams() { }

        public void Recenter() { }

        public bool IsGearButtonPressed => false;
        public bool IsCloseButtonPressed => false;
    }
#endif

    /// <summary>
    /// High-clarity Android Direct Dual-Camera Stereo backend bypassing Google Cardboard native
    /// barrel-distortion resampling while preserving the centralized VR session state machine.
    /// </summary>
    internal sealed class DirectSharpStereoXRBackend : IOrbitalCardboardXRBackend
    {
        private bool _hasActiveLoader;
        private bool _isInitialized;

        public bool IsPlatformSupported => true;
        public bool HasXRManager => true;
        public bool HasAnyActiveLoader => _hasActiveLoader;
        public bool IsInitializationComplete => _isInitialized;
        public bool IsActiveLoaderCardboard => _hasActiveLoader;
        public string ActiveLoaderName => _hasActiveLoader ? "ORBITAL.DirectSharpStereoXR" : string.Empty;

        public IEnumerator InitializeLoader()
        {
            _hasActiveLoader = true;
            _isInitialized = true;
            yield break;
        }

        public void StartSubsystems()
        {
            OrbitalCardboardViewportScaler.ApplySmoothRuntimeDisplaySettings();
        }

        public void StopSubsystems() { }

        public void DeinitializeLoader()
        {
            _hasActiveLoader = false;
            _isInitialized = false;
        }

        public bool HasDeviceParams() => true;
        public bool HasNewDeviceParams() => false;
        public void SaveDeviceParams(string uri) { }
        public void ReloadDeviceParams() { }
        public void ScanDeviceParams() { }
        public void UpdateScreenParams() { }

        public void Recenter()
        {
            ORBITAL.VR.OrbitalDirectStereoVRController.RequestRecenter();
        }

        public bool IsGearButtonPressed => false;
        public bool IsCloseButtonPressed => false;
    }

    /// <summary>
    /// Sole runtime owner of the Google Cardboard XR session lifecycle:
    /// <c>InitializeLoader() → Initialized → ConfiguringViewer → Starting (StartSubsystems) → Running</c>.
    ///
    /// Architectural guarantees:
    /// - Never initializes Cardboard XR automatically on Awake/OnEnable/Start or application resume.
    /// - Never invokes <see cref="Api.ScanDeviceParams"/> automatically unless the user explicitly requested
    ///   one-time QR setup and explicitly initiated VR entry.
    /// - Keeps the application in normal 2D presentation throughout <see cref="OrbitalXRSessionState.ConfiguringViewer"/>
    ///   because <c>Cardboard.XRLoader.Initialize()</c> does not start <c>XRDisplaySubsystem</c> until
    ///   <c>StartSubsystems()</c> is explicitly called after viewer configuration succeeds.
    /// - Never uses <c>XRGeneralSettings.Quit()</c> for manual shutdown.
    /// - Stops subsystems before deinitializing the loader and cleans up only resources owned by this manager.
    /// - Persists only its own dedicated root GameObject across scene transitions (never <c>OrbitalInputSystem</c>).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-60)]
    public sealed class OrbitalXRSessionManager : MonoBehaviour, IOrbitalXRSessionService, IOrbitalCardboardCloseButtonSource
    {
        private const string UserMsgUnsupportedPlatform =
            "Chế độ VR Google Cardboard chỉ hoạt động trên thiết bị Android/iOS.";

        private const string UserMsgMissingXRManager =
            "Không tìm thấy cấu hình khởi động kính VR trong ứng dụng.";

        private const string UserMsgExternalLoaderActive =
            "Một chế độ VR khác đang hoạt động nên không thể khởi tạo thêm Google Cardboard.";

        private const string UserMsgInitFailed =
            "Không thể khởi tạo kính VR. Vui lòng thử lại.";

        private const string UserMsgUnexpectedLoader =
            "Trình nạp VR được khởi tạo không đúng Google Cardboard. Đã dừng an toàn để tránh xung đột.";

        private const string UserMsgUnrecoverableCleanupFailure =
            "Không thể dọn dẹp an toàn trình nạp VR trước đó để thử lại. Vui lòng khởi động lại ứng dụng.";

        private const string UserMsgStartFailed =
            "Không thể khởi động hệ thống hiển thị và cảm biến kính VR.";

        private const string UserMsgPreparingViewer =
            "Đang chuẩn bị kính VR...";

        private const string UserMsgUsingSavedProfile =
            "Đang sử dụng cấu hình kính đã lưu.";

        private const string UserMsgApplyingGenericProfile =
            "Đang áp dụng cấu hình Cardboard phổ thông...";

        private const string UserMsgReplacingCustomQrWithGeneric =
            "Đang thay cấu hình mã QR trước đó bằng cấu hình Cardboard phổ thông theo lựa chọn của bạn...";

        private const string UserMsgMissingSavedFallbackGeneric =
            "Chưa có cấu hình kính đã lưu. Đang chuyển sang cấu hình Cardboard phổ thông.";

        private const string UserMsgOpeningQrScanner =
            "Đang mở trình quét mã QR...";

        private const string UserMsgQrUpdatedSuccess =
            "Đã cập nhật cấu hình kính từ mã QR. Các lần sau sẽ tự động dùng cấu hình đã lưu.";

        private const string UserMsgQrPreservedExisting =
            "Không phát hiện mã QR mới. Đang giữ nguyên cấu hình kính đã lưu.";

        private const string UserMsgQrSkippedFallback =
            "Đã bỏ qua quét mã QR. Đang sử dụng cấu hình Cardboard phổ thông.";

        private const string UserMsgQrFallbackGeneric =
            "Không thể quét mã QR. Đang chuyển sang cấu hình phổ thông.";

        private const string UserMsgViewerPrepared =
            "Đã chuẩn bị kính VR.";

        private const string UserMsgViewerConfigFailed =
            "Không thể khởi tạo kính VR. Vui lòng thử lại.";

        private const string UserMsgStoppingAfterQr =
            "Đang chờ đóng trình quét mã QR để tắt chế độ VR...";

        private const string UserMsgQrRequiresRunningSession =
            "Cần bật chế độ VR Google Cardboard trước khi quét mã QR kính VR.";

        private const string UserMsgRecenterRequiresRunningSession =
            "Chế độ VR Cardboard chưa chạy nên không thể căn chỉnh lại góc nhìn.";

        private static OrbitalXRSessionManager _instance;

        [Header("Persistence")]
        [SerializeField] private bool persistAcrossScenes = true;

        [Header("Android Rendering Mode")]
        [SerializeField] private bool useDirectSharpStereoOnAndroid = true;

        [Header("QR Configuration Timeouts")]
        [SerializeField, Range(1f, 30f)] private float qrActivityLaunchTimeoutSeconds = 5f;
        [SerializeField, Range(5f, 300f)] private float qrActivityReturnTimeoutSeconds = 120f;

        private IOrbitalCardboardXRBackend _backend;
        private IOrbitalCardboardViewerParamService _viewerParamService;
        private OrbitalViewerProfilePreferenceStore _preferenceStore;
        private OrbitalViewerProfileProvenanceStore _provenanceStore;
        private Func<double> _timeProvider;

        private readonly List<IOrbitalXRSessionClient> _registeredClients =
            new List<IOrbitalXRSessionClient>();
        private OrbitalXRSessionState _state = OrbitalXRSessionState.Uninitialized;
        private Coroutine _startCoroutine;
        private int _nextSessionId;
        private int _activeSessionId;
        private int _activeCoroutineSessionId;
        private int _initializingOwnerSessionId;
        private int _lifecycleEpoch;
        private bool _ownsActiveLoader;
        private bool _ownsStartedSubsystems;
        private bool _isProcessingLifecycle;
        private bool _isQrScanPending;
        private bool _pendingStopAfterQr;
        private bool _qrScanStartedDuringConfig;
        private bool _qrPauseObserved;
        private bool _qrResumeObserved;
        private bool _qrHadParamsBeforeScan;
        private double _qrPendingStartedTime = -1d;
        private double _qrPendingPausedTime = -1d;
        private bool _viewerConfigSucceeded;
        private string _viewerConfigTechnicalError = string.Empty;
        private bool _hasUnrecoverableError;
        private bool _isDuplicateInstance;
        private bool _lastNotifiedRunningState;
        private bool _hasNotifiedRunningState;
        private bool _hasPendingStoppedNotification;
        private bool _wasCloseButtonPressed;
#if UNITY_EDITOR
        private bool _simulateCardboardInEditor = true;
        private IEnumerator _manualStartRoutineForTests;
        private int _manualStartRoutineSessionId;
        private bool _useManualCoroutineSteppingForTests;
#endif

        public static OrbitalXRSessionManager Instance => _instance;

        public OrbitalXRSessionState State => _state;

        public bool IsInitialized =>
            _state == OrbitalXRSessionState.Initialized ||
            _state == OrbitalXRSessionState.ConfiguringViewer ||
            _state == OrbitalXRSessionState.Starting ||
            _state == OrbitalXRSessionState.Running ||
            _state == OrbitalXRSessionState.Stopping;

        public bool IsRunning => _state == OrbitalXRSessionState.Running;

        public bool IsCardboardActive => IsRunning;

        public bool IsTransitioning =>
            _state == OrbitalXRSessionState.Initializing ||
            _state == OrbitalXRSessionState.Initialized ||
            _state == OrbitalXRSessionState.ConfiguringViewer ||
            _state == OrbitalXRSessionState.Starting ||
            _state == OrbitalXRSessionState.Stopping;

        public bool IsOwnedSessionActive => _ownsActiveLoader || _ownsStartedSubsystems;

        public bool IsQrScanPending => _isQrScanPending;

        public bool IsStopPending => _pendingStopAfterQr;

        public bool IsProcessingLifecycle => _isProcessingLifecycle;

        public bool IsDuplicateInstance => _isDuplicateInstance;

        public bool IsSafeToRetryStart =>
            !_isDuplicateInstance &&
            !_isProcessingLifecycle &&
            !IsTransitioning &&
            !_isQrScanPending &&
            !_pendingStopAfterQr &&
            !_hasUnrecoverableError &&
            (_state == OrbitalXRSessionState.Uninitialized || _state == OrbitalXRSessionState.Failed) &&
            !Backend.HasAnyActiveLoader;

        public OrbitalViewerProfileSource CurrentViewerProfileSource => ProvenanceStore.GetSource();

        public int RegisteredClientCount
        {
            get
            {
                PruneDestroyedClients();
                return _registeredClients.Count;
            }
        }

        public string LastUserMessage { get; private set; } = string.Empty;

        public string LastTechnicalError { get; private set; } = string.Empty;

        public event Action<OrbitalXRSessionState, OrbitalXRSessionState> OnStateChanged;
        public event Action<bool> OnCardboardStateChanged;
        public event Action<string> OnStatusMessageChanged;
        public event Action<string> OnUserError;

        /// <summary>
        /// Raised after returning from an explicitly requested Cardboard QR scan activity
        /// (either during <see cref="OrbitalXRSessionState.ConfiguringViewer"/> or via in-VR Gear button).
        /// Argument is <c>true</c> only when Cardboard verified new parameters via <c>Api.HasNewDeviceParams()</c>.
        /// </summary>
        public event Action<bool> OnQrScanCompleted;

        /// <summary>
        /// Raised once per edge-detected press of the Google Cardboard overlay close (<c>X</c>)
        /// button while an owned Cardboard XR session is actively running.
        /// Consumers (such as <see cref="OrbitalCardboardCloseButtonHandler"/>) route this to
        /// centralized scene exit rather than stopping XR in place.
        /// </summary>
        public event Action OnCloseButtonPressed;

        public bool IsCardboardSessionActiveForClose =>
            !_isDuplicateInstance &&
            _state == OrbitalXRSessionState.Running &&
            _ownsActiveLoader &&
            !_isProcessingLifecycle &&
            !_pendingStopAfterQr &&
            Backend.IsPlatformSupported &&
            Backend.IsActiveLoaderCardboard;

        private IOrbitalCardboardXRBackend Backend
        {
            get
            {
                if (_backend != null)
                {
                    return _backend;
                }

#if UNITY_EDITOR
                if (Application.isPlaying && _simulateCardboardInEditor)
                {
                    _backend = new EditorSimulatedCardboardXRBackend();
                    return _backend;
                }
#elif UNITY_ANDROID
                if (Application.isPlaying && useDirectSharpStereoOnAndroid)
                {
                    _backend = new DirectSharpStereoXRBackend();
                    return _backend;
                }
#endif
                _backend = new GoogleCardboardXRBackend();
                return _backend;
            }
        }

        private IOrbitalCardboardViewerParamService ViewerParamService
        {
            get
            {
                if (_viewerParamService != null)
                {
                    return _viewerParamService;
                }

                // Resolve Backend first so Editor Play-Mode simulation routes viewer params
                // through EditorSimulatedCardboardXRBackend instead of native mobile JNI calls.
                IOrbitalCardboardXRBackend activeBackend = Backend;
                _viewerParamService = activeBackend != null && !(activeBackend is GoogleCardboardXRBackend)
                    ? (IOrbitalCardboardViewerParamService)new BackendViewerParamServiceAdapter(activeBackend)
                    : new GoogleCardboardViewerParamService();
                return _viewerParamService;
            }
        }

        private OrbitalViewerProfilePreferenceStore PreferenceStore =>
            _preferenceStore ?? (_preferenceStore = new OrbitalViewerProfilePreferenceStore());

        private OrbitalViewerProfileProvenanceStore ProvenanceStore =>
            _provenanceStore ?? (_provenanceStore = new OrbitalViewerProfileProvenanceStore());

        private double GetNow()
        {
            if (_timeProvider == null)
            {
                _timeProvider = DefaultTimeProvider;
            }

            return _timeProvider();
        }

        private static double DefaultTimeProvider() => Time.unscaledTimeAsDouble;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                _isDuplicateInstance = true;
                Debug.LogWarning(
                    $"[OrbitalXRSessionManager] Duplicate instance detected on '{gameObject.name}'. Disabling/destroying duplicate without touching active XR session.",
                    this);

                if (Application.isPlaying)
                {
                    enabled = false;
                    Destroy(gameObject);
                }
                else
                {
                    enabled = false;
                }
                return;
            }

            _instance = this;
            OrbitalCardboardViewportScaler.ApplySmoothRuntimeDisplaySettings();

            if (persistAcrossScenes && Application.isPlaying)
            {
                if (transform.parent == null)
                {
                    DontDestroyOnLoad(gameObject);
                }
                else
                {
                    Debug.LogWarning(
                        "[OrbitalXRSessionManager] persistAcrossScenes is enabled but object is not a root GameObject. Keep OrbitalXRSessionManager on its own dedicated root GameObject.",
                        this);
                }
            }
        }

        private void Update()
        {
            if (_isDuplicateInstance)
            {
                return;
            }

            if (_state == OrbitalXRSessionState.Stopping && _pendingStopAfterQr && _isQrScanPending && !_qrScanStartedDuringConfig)
            {
                CheckRunningQrDeferredStopTimeout();
                return;
            }

            if (_state != OrbitalXRSessionState.Running || !_ownsActiveLoader)
            {
                _wasCloseButtonPressed = false;
                return;
            }

            IOrbitalCardboardXRBackend backend = Backend;
            if (!backend.IsPlatformSupported || !backend.IsActiveLoaderCardboard)
            {
                _wasCloseButtonPressed = false;
                return;
            }

            if (backend.IsGearButtonPressed)
            {
                RequestQrCodeScan();
            }

            bool closePressed = backend.IsCloseButtonPressed;
            if (closePressed && !_wasCloseButtonPressed && !_isProcessingLifecycle && !_pendingStopAfterQr)
            {
                _wasCloseButtonPressed = true;
                OnCloseButtonPressed?.Invoke();
                return;
            }

            _wasCloseButtonPressed = closePressed;

            IOrbitalCardboardViewerParamService viewerParams = ViewerParamService;
            if (viewerParams.HasNewDeviceParams())
            {
                viewerParams.ReloadDeviceParams();
            }

            backend.UpdateScreenParams();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            HandleApplicationPause(pauseStatus);
        }

        private void OnApplicationQuit()
        {
            HandleShutdownCleanup("OnApplicationQuit");
        }

        private void OnDestroy()
        {
            if (!_isDuplicateInstance)
            {
                HandleShutdownCleanup("OnDestroy");
                if (_instance == this)
                {
                    _instance = null;
                }
            }

            ClearAllEventSubscribers();
        }

        /// <summary>
        /// Registers a scene-scoped XR client without duplicating entries across scene reloads.
        /// Immediately synchronizes the client with the current running state.
        /// </summary>
        public bool RegisterClient(IOrbitalXRSessionClient client)
        {
            if (_isDuplicateInstance || client == null)
            {
                return false;
            }

            if (client is UnityEngine.Object unityObj && unityObj == null)
            {
                return false;
            }

            PruneDestroyedClients();

            if (_registeredClients.Contains(client))
            {
                return false;
            }

            _registeredClients.Add(client);
            client.OnXRSessionRunningStateChanged(IsRunning);
            return true;
        }

        /// <summary>
        /// Unregisters a scene-scoped XR client safely on disable, destroy, or scene unload.
        /// </summary>
        public bool UnregisterClient(IOrbitalXRSessionClient client)
        {
            if (client == null)
            {
                return false;
            }

            PruneDestroyedClients();
            return _registeredClients.Remove(client);
        }

        /// <summary>
        /// Checks whether a live client is currently registered with this manager.
        /// </summary>
        public bool IsClientRegistered(IOrbitalXRSessionClient client)
        {
            if (client == null)
            {
                return false;
            }

            PruneDestroyedClients();
            return _registeredClients.Contains(client);
        }

        /// <summary>
        /// Explicitly requests initialization, viewer configuration, and startup of the Google Cardboard XR session.
        /// Repeated or re-entrant requests are safely ignored.
        /// </summary>
        public bool RequestStartSession()
        {
            if (_isDuplicateInstance)
            {
                return false;
            }

            if (!CanStartSessionNow(out string rejectionReason))
            {
                if (!string.IsNullOrEmpty(rejectionReason))
                {
                    Debug.Log($"[OrbitalXRSessionManager] Start request ignored: {rejectionReason}", this);
                }
                return false;
            }

            IOrbitalCardboardXRBackend backend = Backend;
            if (!backend.IsPlatformSupported)
            {
                LastTechnicalError = "Cardboard XR session start requested on unsupported platform (Editor/Desktop).";
                EmitUserMessage(UserMsgUnsupportedPlatform, isError: false);
                return false;
            }

            if (!enabled || !gameObject.activeInHierarchy)
            {
                LastTechnicalError = "Cannot start Cardboard XR coroutine while OrbitalXRSessionManager is inactive or disabled.";
                EmitUserMessage(UserMsgInitFailed, isError: true);
                return false;
            }

#if UNITY_EDITOR
            if (_useManualCoroutineSteppingForTests)
            {
                int expectedSessionId = _nextSessionId + 1;
                IEnumerator routine = StartSessionRoutine();
                if (routine != null && routine.MoveNext())
                {
                    if (_activeSessionId == expectedSessionId && IsTransitioning)
                    {
                        _manualStartRoutineForTests = routine;
                        _manualStartRoutineSessionId = expectedSessionId;
                    }
                }
                return true;
            }
#endif
            int runtimeExpectedSessionId = _nextSessionId + 1;
            Coroutine startedCoroutine = StartCoroutine(StartSessionRoutine());
            if (_activeSessionId == runtimeExpectedSessionId && IsTransitioning)
            {
                _startCoroutine = startedCoroutine;
                _activeCoroutineSessionId = runtimeExpectedSessionId;
            }
            return true;
        }

        /// <summary>
        /// Explicitly stops Cardboard XR subsystems and deinitializes the Cardboard XR loader owned by this manager.
        /// Defers loader deinitialization safely when an external Cardboard QR capture Activity is active/pending,
        /// uses <c>DeinitializeLoader()</c> as the single authoritative stop+deinitialize cleanup path, and restores
        /// internal lifecycle flags before emitting final <see cref="OrbitalXRSessionState.Uninitialized"/> events.
        /// Never calls <c>XRGeneralSettings.Quit()</c>.
        /// </summary>
        public bool RequestStopSession()
        {
            return RequestStopSessionInternal(forceImmediateDuringShutdown: false);
        }

        private bool RequestStopSessionInternal(bool forceImmediateDuringShutdown)
        {
            if (_isDuplicateInstance || _isProcessingLifecycle)
            {
                return false;
            }

            if (_pendingStopAfterQr)
            {
                if (!forceImmediateDuringShutdown)
                {
                    return false;
                }
            }
            else if (_state == OrbitalXRSessionState.Stopping)
            {
                return false;
            }

            IOrbitalCardboardXRBackend backend = Backend;
            bool hasInFlightInitializingLoader = IsInFlightInitializingLoaderOwnedByCurrentSession(backend);

            if (_state == OrbitalXRSessionState.Uninitialized &&
                !_ownsActiveLoader &&
                !_ownsStartedSubsystems &&
                !_pendingStopAfterQr &&
                _activeSessionId == 0 &&
                !hasInFlightInitializingLoader)
            {
                return false;
            }

            // Never deinitialize the XR loader while an external Cardboard QR capture Activity is still pending/open.
            // Remember the stop request, prevent subsystem startup or duplicate requests, and honor cleanup
            // immediately after OnApplicationPause(false) finishes processing the QR result and provenance.
            if (!forceImmediateDuringShutdown && _isQrScanPending && _ownsActiveLoader)
            {
                _isProcessingLifecycle = true;
                try
                {
                    _wasCloseButtonPressed = false;
                    _pendingStopAfterQr = true;
                    LastUserMessage = UserMsgStoppingAfterQr;
                    TransitionTo(OrbitalXRSessionState.Stopping);
                    OnStatusMessageChanged?.Invoke(LastUserMessage);
                    return true;
                }
                finally
                {
                    _isProcessingLifecycle = false;
                }
            }

            _isProcessingLifecycle = true;
            bool shouldEmitStatusAndClients = false;
            OrbitalXRSessionState preStopState = _state;
            int stopEpoch = 0;

            try
            {
                // If InitializeLoader() already populated activeLoader during Initializing before reaching
                // the post-init step, claim ownership before cancelling so activeLoader is never orphaned.
                if (hasInFlightInitializingLoader)
                {
                    _ownsActiveLoader = true;
                }

                bool abortedConfigQr = _isQrScanPending && _qrScanStartedDuringConfig;
                InvalidateActiveSessionTokens();
                CancelPendingStartCoroutine();
                ResetPendingQrFlags();
                _pendingStopAfterQr = false;
                _wasCloseButtonPressed = false;

                if (abortedConfigQr)
                {
                    PreferenceStore.ConsumePendingQrSetupRequest();
                }

                if (!_ownsActiveLoader && !_ownsStartedSubsystems)
                {
                    // Never stop or deinitialize external XR loaders that this manager does not own.
                    LastUserMessage = string.Empty;
                    _lifecycleEpoch++;
                    stopEpoch = _lifecycleEpoch;
                    preStopState = _state;
                    _state = OrbitalXRSessionState.Uninitialized;
                    _hasPendingStoppedNotification = !_hasNotifiedRunningState || _lastNotifiedRunningState;
                    shouldEmitStatusAndClients = false;
                }
                else
                {
                    TransitionTo(OrbitalXRSessionState.Stopping);
                    ExecuteAuthoritativeCleanup(backend);

                    LastUserMessage = "Đã tắt chế độ VR Google Cardboard.";
                    _lifecycleEpoch++;
                    stopEpoch = _lifecycleEpoch;
                    preStopState = OrbitalXRSessionState.Stopping;
                    _state = OrbitalXRSessionState.Uninitialized;
                    _hasPendingStoppedNotification = !_hasNotifiedRunningState || _lastNotifiedRunningState;
                    shouldEmitStatusAndClients = true;
                }
            }
            finally
            {
                // Always restore internal processing flags BEFORE emitting final Uninitialized events
                // so subscribers observe a consistent state and can safely trigger another operation.
                _isProcessingLifecycle = false;
            }

            DispatchFinalStopNotifications(preStopState, shouldEmitStatusAndClients, stopEpoch);
            return true;
        }

        /// <summary>
        /// Convenience toggle: requests stop when running, or requests start when uninitialized/failed.
        /// Ignores requests while a transition (including <see cref="OrbitalXRSessionState.ConfiguringViewer"/>) is in progress.
        /// </summary>
        public bool RequestToggleSession()
        {
            if (IsTransitioning || _isProcessingLifecycle || _pendingStopAfterQr)
            {
                return false;
            }

            return _state == OrbitalXRSessionState.Running
                ? RequestStopSession()
                : RequestStartSession();
        }

        /// <summary>
        /// Explicitly launches optional Google Cardboard viewer QR scanning (<see cref="Api.ScanDeviceParams"/>)
        /// while the VR session is already running (e.g., via the Cardboard Gear button).
        /// Never triggers XR initialization and never launches duplicate scans while one is pending.
        /// </summary>
        public bool RequestQrCodeScan()
        {
            if (_isDuplicateInstance || _pendingStopAfterQr)
            {
                return false;
            }

            if (_state != OrbitalXRSessionState.Running || !_ownsActiveLoader || !Backend.IsActiveLoaderCardboard)
            {
                LastTechnicalError = $"QR scan rejected: session state is {_state}, ownsLoader={_ownsActiveLoader}.";
                EmitUserMessage(UserMsgQrRequiresRunningSession, isError: false);
                return false;
            }

            if (_isQrScanPending)
            {
                return false;
            }

            try
            {
                _isQrScanPending = true;
                _qrScanStartedDuringConfig = false;
                _qrPauseObserved = false;
                _qrResumeObserved = false;
                _qrPendingStartedTime = GetNow();
                _qrPendingPausedTime = -1d;
                ViewerParamService.StartQrScan();
#if UNITY_EDITOR
                if (Backend is EditorSimulatedCardboardXRBackend)
                {
                    ResetPendingQrFlags();
                    ProcessRunningQrResultAndNotify(ViewerParamService, Backend, skipScreenParams: false);
                    return true;
                }
#endif
                EmitUserMessage(UserMsgOpeningQrScanner, isError: false);
                return true;
            }
            catch (Exception ex)
            {
                ResetPendingQrFlags();
                LastTechnicalError = $"ScanDeviceParams threw exception: {ex.Message}";
                EmitUserMessage("Không thể mở trình quét mã QR kính VR trên thiết bị này.", isError: true);
                Debug.LogError($"[OrbitalXRSessionManager] {LastTechnicalError}\n{ex}", this);
                return false;
            }
        }

        /// <summary>
        /// Explicitly requests Cardboard head-tracker recentering (<see cref="Api.Recenter"/>).
        /// Allowed strictly when the Cardboard XR session is <see cref="OrbitalXRSessionState.Running"/>
        /// and owned by this manager (rejected during <see cref="OrbitalXRSessionState.ConfiguringViewer"/> and all other states).
        /// </summary>
        public bool RequestRecenter()
        {
            if (_isDuplicateInstance)
            {
                return false;
            }

            if (_state != OrbitalXRSessionState.Running || !_ownsActiveLoader || !Backend.IsActiveLoaderCardboard)
            {
                LastTechnicalError = $"Recenter rejected: session state is {_state}, ownsLoader={_ownsActiveLoader}.";
                EmitUserMessage(UserMsgRecenterRequiresRunningSession, isError: false);
                return false;
            }

            try
            {
                Backend.Recenter();
                EmitUserMessage("Đã căn chỉnh lại góc nhìn Google Cardboard.", isError: false);
                return true;
            }
            catch (Exception ex)
            {
                LastTechnicalError = $"Api.Recenter threw exception: {ex.Message}";
                EmitUserMessage("Không thể căn chỉnh lại góc nhìn Google Cardboard.", isError: true);
                Debug.LogError($"[OrbitalXRSessionManager] {LastTechnicalError}\n{ex}", this);
                return false;
            }
        }

        internal IEnumerator StartSessionRoutine()
        {
            if (!CanStartSessionNow(out _))
            {
                yield break;
            }

            IOrbitalCardboardXRBackend backend = Backend;
            if (!backend.IsPlatformSupported)
            {
                LastTechnicalError = "Cardboard XR session start requested on unsupported platform.";
                EmitUserMessage(UserMsgUnsupportedPlatform, isError: false);
                yield break;
            }

            if (!backend.HasXRManager)
            {
                EnterFailedState(UserMsgMissingXRManager, "XRGeneralSettings.Instance or Manager is null.");
                yield break;
            }

            if (backend.HasAnyActiveLoader && !_ownsActiveLoader)
            {
                _hasUnrecoverableError = true;
                EnterFailedState(
                    UserMsgExternalLoaderActive,
                    $"Refusing to initialize Cardboard XR because another active loader already exists: '{backend.ActiveLoaderName}'.");
                yield break;
            }

            // Deliver any deferred stop(false) client notification before a new session enters Initializing.
            FlushPendingStoppedRunningNotificationIfNeeded();

            int sessionId = ++_nextSessionId;
            _activeSessionId = sessionId;
            _initializingOwnerSessionId = sessionId;
            _lifecycleEpoch++;

            LastTechnicalError = string.Empty;
            EmitUserMessage(UserMsgPreparingViewer, isError: false);
            TransitionTo(OrbitalXRSessionState.Initializing);

            // A subscriber to OnStateChanged(Initializing) could theoretically request stop synchronously.
            if (sessionId != _activeSessionId)
            {
                ClearSessionCoroutineHandles(sessionId);
                yield break;
            }

            IEnumerator initRoutine;
            try
            {
                initRoutine = backend.InitializeLoader();
            }
            catch (Exception ex)
            {
                if (sessionId == _activeSessionId)
                {
                    _initializingOwnerSessionId = 0;
                    _activeSessionId = 0;
                    ClearSessionCoroutineHandles(sessionId);
                    EnterFailedState(UserMsgInitFailed, $"InitializeLoader threw before yielding: {ex.Message}");
                }
                yield break;
            }

            if (initRoutine != null)
            {
                while (true)
                {
                    bool hadAnyLoaderBeforeStep = backend.HasAnyActiveLoader;
                    bool hasNext;
                    try
                    {
                        hasNext = initRoutine.MoveNext();
                    }
                    catch (Exception ex)
                    {
                        if (sessionId == _activeSessionId)
                        {
                            _initializingOwnerSessionId = 0;
                            _activeSessionId = 0;
                            ClearSessionCoroutineHandles(sessionId);
                            EnterFailedState(UserMsgInitFailed, $"InitializeLoader threw while running: {ex.Message}");
                        }
                        yield break;
                    }

                    // Claim loader ownership as soon as our active Initializing session acquires it.
                    if (sessionId == _activeSessionId &&
                        _state == OrbitalXRSessionState.Initializing &&
                        !_ownsActiveLoader &&
                        backend.HasAnyActiveLoader)
                    {
                        _ownsActiveLoader = true;
                    }

                    // If cancelled or superseded while awaiting InitializeLoader(), handle late loader safely without touching newer sessions.
                    if (sessionId != _activeSessionId)
                    {
                        if (_activeSessionId == 0 && !_ownsActiveLoader && !hadAnyLoaderBeforeStep && backend.HasAnyActiveLoader)
                        {
                            CleanupCancelledLateLoader(backend);
                        }
                        yield break;
                    }

                    if (!hasNext)
                    {
                        break;
                    }

                    yield return initRoutine.Current;

                    // Re-verify session identity immediately after yielding before stepping initRoutine again.
                    if (sessionId != _activeSessionId)
                    {
                        yield break;
                    }
                }
            }

            // Re-verify session identity and cancellation state before evaluating init result.
            if (sessionId != _activeSessionId || _state != OrbitalXRSessionState.Initializing)
            {
                if (sessionId == _activeSessionId)
                {
                    ClearSessionCoroutineHandles(sessionId);
                    _initializingOwnerSessionId = 0;
                    _activeSessionId = 0;
                }
                yield break;
            }

            _initializingOwnerSessionId = 0;

            if (!backend.IsInitializationComplete || !backend.HasAnyActiveLoader)
            {
                if (backend.HasAnyActiveLoader && _ownsActiveLoader)
                {
                    CleanupOwnedLoaderAfterStartupFailure(backend);
                }

                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                EnterFailedState(
                    UserMsgInitFailed,
                    $"InitializeLoader completed without an active loader (isInitializationComplete={backend.IsInitializationComplete}, hasActiveLoader={backend.HasAnyActiveLoader}).");
                yield break;
            }

            _ownsActiveLoader = true;

            if (!backend.IsActiveLoaderCardboard)
            {
                string wrongLoader = backend.ActiveLoaderName;
                bool cleanupFailed = !CleanupOwnedLoaderAfterStartupFailure(backend);
                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                EnterFailedState(
                    cleanupFailed ? UserMsgUnrecoverableCleanupFailure : UserMsgUnexpectedLoader,
                    $"Initialized loader '{wrongLoader}' is not Google.XR.Cardboard.XRLoader (cleanupFailed={cleanupFailed}).");
                yield break;
            }

            TransitionTo(OrbitalXRSessionState.Initialized);
            if (sessionId != _activeSessionId)
            {
                yield break;
            }

            // Dedicated 2D-safe viewer configuration stage: strictly AFTER InitializeLoader()
            // and strictly BEFORE StartSubsystems() so stereo rendering is not active yet.
            TransitionTo(OrbitalXRSessionState.ConfiguringViewer);
            if (sessionId != _activeSessionId)
            {
                yield break;
            }

            IEnumerator configRoutine = ConfigureViewerParametersRoutine(ViewerParamService, sessionId);
            while (configRoutine.MoveNext())
            {
                if (sessionId != _activeSessionId)
                {
                    yield break;
                }

                yield return configRoutine.Current;

                if (sessionId != _activeSessionId)
                {
                    yield break;
                }
            }

            if (sessionId != _activeSessionId)
            {
                yield break;
            }

            // If shutdown was requested during ConfiguringViewer without a deferred QR completion path, abort cleanly.
            if (_state != OrbitalXRSessionState.ConfiguringViewer)
            {
                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                yield break;
            }

            if (!_viewerConfigSucceeded)
            {
                bool cleanedCleanly = CleanupOwnedLoaderAfterStartupFailure(backend);
                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                EnterFailedState(
                    cleanedCleanly ? UserMsgViewerConfigFailed : UserMsgUnrecoverableCleanupFailure,
                    string.IsNullOrEmpty(_viewerConfigTechnicalError)
                        ? $"Viewer parameter configuration failed before StartSubsystems (cleanedCleanly={cleanedCleanly})."
                        : $"{_viewerConfigTechnicalError} (cleanedCleanly={cleanedCleanly})");
                yield break;
            }

            // Never start XR subsystems if a stop request was queued.
            if (_pendingStopAfterQr)
            {
                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                CompleteDeferredStopNow();
                yield break;
            }

            EmitUserMessage(UserMsgViewerPrepared, isError: false);
            TransitionTo(OrbitalXRSessionState.Starting);
            if (sessionId != _activeSessionId)
            {
                yield break;
            }

            try
            {
                backend.StartSubsystems();
                _ownsStartedSubsystems = true;
            }
            catch (Exception ex)
            {
                _ownsStartedSubsystems = false;
                bool cleanedCleanly = CleanupOwnedLoaderAfterStartupFailure(backend);
                ClearSessionCoroutineHandles(sessionId);
                _activeSessionId = 0;
                EnterFailedState(
                    cleanedCleanly ? UserMsgStartFailed : UserMsgUnrecoverableCleanupFailure,
                    $"StartSubsystems threw exception: {ex.Message} (cleanedCleanly={cleanedCleanly})");
                yield break;
            }

            // If Cardboard reported new parameters right before/during start, reload once.
            IOrbitalCardboardViewerParamService postStartViewerParams = ViewerParamService;
            if (postStartViewerParams.HasNewDeviceParams())
            {
                postStartViewerParams.ReloadDeviceParams();
            }

            // Clear internal coroutine/transition bookkeeping BEFORE emitting Running so subscribers observe consistent flags.
            ClearSessionCoroutineHandles(sessionId);
            _activeSessionId = 0;
            _lifecycleEpoch++;
            int runningEpoch = _lifecycleEpoch;

            LastUserMessage = "Đã khởi động chế độ VR Google Cardboard.";
            OnStatusMessageChanged?.Invoke(LastUserMessage);
            if (_lifecycleEpoch != runningEpoch)
            {
                yield break;
            }

            TransitionTo(OrbitalXRSessionState.Running);
            if (_lifecycleEpoch != runningEpoch || _state != OrbitalXRSessionState.Running)
            {
                yield break;
            }

            NotifyRunningStateIfChanged(true);
        }

        /// <summary>
        /// Resolves Cardboard viewer parameters according to the user's saved <see cref="OrbitalViewerProfilePolicy"/>
        /// while the XR Loader is initialized and subsystems have NOT started yet (normal 2D mode).
        /// </summary>
        private IEnumerator ConfigureViewerParametersRoutine(IOrbitalCardboardViewerParamService viewerParams, int sessionId)
        {
            _viewerConfigSucceeded = false;
            _viewerConfigTechnicalError = string.Empty;

            if (viewerParams == null)
            {
                _viewerConfigTechnicalError = "Viewer parameter service is null during ConfiguringViewer.";
                yield break;
            }

            OrbitalViewerProfilePolicy policy = PreferenceStore.GetPolicy();
            OrbitalViewerProfileSource currentSource = ProvenanceStore.GetSource();

            switch (policy)
            {
                case OrbitalViewerProfilePolicy.GenericCardboard:
                {
                    if (currentSource == OrbitalViewerProfileSource.CustomQR)
                    {
                        Debug.Log(
                            "[OrbitalXRSessionManager] Explicit GenericCardboard policy selected; replacing previous CustomQR profile.",
                            this);
                        EmitUserMessage(UserMsgReplacingCustomQrWithGeneric, isError: false);
                    }
                    else
                    {
                        EmitUserMessage(UserMsgApplyingGenericProfile, isError: false);
                    }

                    _viewerConfigSucceeded = TryApplyGenericProfile(
                        viewerParams,
                        OrbitalViewerProfileSource.GenericCardboard,
                        UserMsgApplyingGenericProfile,
                        out _viewerConfigTechnicalError);
                    if (_viewerConfigSucceeded)
                    {
                        PreferenceStore.ConsumeExplicitGenericCardboardRequest();
                    }
                    yield break;
                }

                case OrbitalViewerProfilePolicy.ScanQrOnVrEntry:
                {
                    IEnumerator qrRoutine = ResolveQrScanOnEntryRoutine(viewerParams, currentSource, sessionId);
                    while (qrRoutine.MoveNext())
                    {
                        if (sessionId != _activeSessionId)
                        {
                            yield break;
                        }

                        yield return qrRoutine.Current;

                        if (sessionId != _activeSessionId)
                        {
                            yield break;
                        }
                    }
                    yield break;
                }

                case OrbitalViewerProfilePolicy.UseSavedProfile:
                default:
                {
                    bool hasExistingParams;
                    try
                    {
                        hasExistingParams = viewerParams.HasDeviceParams();
                    }
                    catch (Exception ex)
                    {
                        _viewerConfigTechnicalError = $"HasDeviceParams threw exception: {ex.Message}";
                        yield break;
                    }

                    if (hasExistingParams)
                    {
                        try
                        {
                            if (viewerParams.HasNewDeviceParams())
                            {
                                viewerParams.ReloadDeviceParams();
                            }
                        }
                        catch (Exception ex)
                        {
                            _viewerConfigTechnicalError = $"ReloadDeviceParams threw exception: {ex.Message}";
                            yield break;
                        }

                        // Preserve existing viewer parameters and provenance untouched.
                        EmitUserMessage(UserMsgUsingSavedProfile, isError: false);
                        _viewerConfigSucceeded = true;
                        yield break;
                    }

                    // No usable saved parameters found: apply safe offline generic Cardboard fallback.
                    EmitUserMessage(UserMsgMissingSavedFallbackGeneric, isError: false);
                    _viewerConfigSucceeded = TryApplyGenericProfile(
                        viewerParams,
                        OrbitalViewerProfileSource.GenericFallback,
                        UserMsgMissingSavedFallbackGeneric,
                        out _viewerConfigTechnicalError);
                    yield break;
                }
            }
        }

        private IEnumerator ResolveQrScanOnEntryRoutine(
            IOrbitalCardboardViewerParamService viewerParams,
            OrbitalViewerProfileSource previousSource,
            int sessionId)
        {
            bool hadParamsBeforeScan;
            try
            {
                hadParamsBeforeScan = viewerParams.HasDeviceParams();
            }
            catch (Exception ex)
            {
                PreferenceStore.ConsumePendingQrSetupRequest();
                _viewerConfigTechnicalError = $"HasDeviceParams before QR scan threw exception: {ex.Message}";
                yield break;
            }

            EmitUserMessage(UserMsgOpeningQrScanner, isError: false);

            _isQrScanPending = true;
            _qrScanStartedDuringConfig = true;
            _qrPauseObserved = false;
            _qrResumeObserved = false;
            _qrHadParamsBeforeScan = hadParamsBeforeScan;
            _qrPendingStartedTime = GetNow();
            _qrPendingPausedTime = -1d;

            bool scanLaunchFailed = false;
            try
            {
                viewerParams.StartQrScan();
            }
            catch (Exception ex)
            {
                scanLaunchFailed = true;
                ResetPendingQrFlags();
                Debug.LogWarning(
                    $"[OrbitalXRSessionManager] StartQrScan threw exception; falling back safely: {ex.Message}",
                    this);
            }

            if (!scanLaunchFailed)
            {
#if UNITY_EDITOR
                if (Backend is EditorSimulatedCardboardXRBackend)
                {
                    // In PC Editor simulation there is no native mobile QR scanner Activity;
                    // mark complete after one frame so VR entry proceeds cleanly without waiting 5s.
                    _qrPauseObserved = true;
                    _qrResumeObserved = true;
                    yield return null;
                }
#endif
                double launchStartTime = _qrPendingStartedTime;
                double pauseStartTime = -1d;

                while (!_qrResumeObserved)
                {
                    if (sessionId != _activeSessionId)
                    {
                        yield break;
                    }

                    bool isWaitingInConfig = _state == OrbitalXRSessionState.ConfiguringViewer;
                    bool isWaitingForDeferredStop = _state == OrbitalXRSessionState.Stopping && _pendingStopAfterQr && _qrScanStartedDuringConfig;
                    if (!isWaitingInConfig && !isWaitingForDeferredStop)
                    {
                        ResetPendingQrFlags();
                        PreferenceStore.ConsumePendingQrSetupRequest();
                        yield break;
                    }

                    double now = GetNow();
                    if (!_qrPauseObserved)
                    {
                        if ((now - launchStartTime) >= qrActivityLaunchTimeoutSeconds)
                        {
                            Debug.LogWarning(
                                "[OrbitalXRSessionManager] QR Activity did not pause Unity within launch timeout; proceeding with safe parameter verification/fallback.",
                                this);
                            break;
                        }
                    }
                    else
                    {
                        if (pauseStartTime < 0d)
                        {
                            pauseStartTime = now;
                        }

                        if ((now - pauseStartTime) >= qrActivityReturnTimeoutSeconds)
                        {
                            Debug.LogWarning(
                                "[OrbitalXRSessionManager] QR Activity did not report resume within return timeout; proceeding with safe parameter verification/fallback.",
                                this);
                            break;
                        }
                    }

                    yield return null;

                    if (sessionId != _activeSessionId)
                    {
                        yield break;
                    }
                }
            }

            if (sessionId != _activeSessionId)
            {
                yield break;
            }

            bool isDeferredStopPending = _pendingStopAfterQr && _state == OrbitalXRSessionState.Stopping;
            if (_state != OrbitalXRSessionState.ConfiguringViewer && !isDeferredStopPending)
            {
                ResetPendingQrFlags();
                PreferenceStore.ConsumePendingQrSetupRequest();
                yield break;
            }

            ResetPendingQrFlags();

            bool configSucceeded = EvaluateAndApplyConfigQrResult(viewerParams, hadParamsBeforeScan);
            if (isDeferredStopPending || _pendingStopAfterQr)
            {
                InvalidateActiveSessionTokens();
                ClearSessionCoroutineHandles(sessionId);
                CompleteDeferredStopNow();
                yield break;
            }

            _viewerConfigSucceeded = configSucceeded;
        }

        private bool EvaluateAndApplyConfigQrResult(
            IOrbitalCardboardViewerParamService viewerParams,
            bool hadParamsBeforeScan)
        {
            if (viewerParams == null)
            {
                PreferenceStore.ConsumePendingQrSetupRequest();
                _viewerConfigTechnicalError = "Viewer parameter service is null after QR scan.";
                OnQrScanCompleted?.Invoke(false);
                return false;
            }

            bool hasNewParams;
            bool hasParamsAfterScan;
            try
            {
                hasNewParams = viewerParams.HasNewDeviceParams();
                hasParamsAfterScan = viewerParams.HasDeviceParams();
            }
            catch (Exception ex)
            {
                PreferenceStore.ConsumePendingQrSetupRequest();
                _viewerConfigTechnicalError = $"Post-QR device parameter check threw exception: {ex.Message}";
                OnQrScanCompleted?.Invoke(false);
                return false;
            }

            // Outcome 1: Verified new QR profile saved (Cardboard incremented changed count).
            if (hasNewParams)
            {
                try
                {
                    viewerParams.ReloadDeviceParams();
                }
                catch (Exception ex)
                {
                    PreferenceStore.ConsumePendingQrSetupRequest();
                    _viewerConfigTechnicalError = $"ReloadDeviceParams after QR scan threw exception: {ex.Message}";
                    OnQrScanCompleted?.Invoke(false);
                    return false;
                }

                ProvenanceStore.SetSource(OrbitalViewerProfileSource.CustomQR);
                PreferenceStore.ConsumePendingQrSetupRequest();
                PreferenceStore.ConsumeExplicitGenericCardboardRequest();
                EmitUserMessage(UserMsgQrUpdatedSuccess, isError: false);
                OnQrScanCompleted?.Invoke(true);
                return true;
            }

            // Outcome 2: No new QR saved, but a pre-existing saved profile was already present and remains intact
            // (e.g., user pressed Back, tapped SKIP, denied Camera permission, or lacked Google Play Services).
            if (hadParamsBeforeScan && hasParamsAfterScan)
            {
                try
                {
                    viewerParams.ReloadDeviceParams();
                }
                catch (Exception ex)
                {
                    PreferenceStore.ConsumePendingQrSetupRequest();
                    _viewerConfigTechnicalError = $"ReloadDeviceParams while preserving profile threw exception: {ex.Message}";
                    OnQrScanCompleted?.Invoke(false);
                    return false;
                }

                // Preserve existing provenance untouched (e.g., CustomQR or UnknownOrPreviouslySaved),
                // and consume the pending QR request so next session does not automatically reopen the scanner.
                PreferenceStore.ConsumePendingQrSetupRequest();
                EmitUserMessage(UserMsgQrPreservedExisting, isError: false);
                OnQrScanCompleted?.Invoke(false);
                return true;
            }

            // Outcome 3: Cardboard QrCodeCaptureActivity SKIP on a fresh device wrote V1 defaults natively
            // WITHOUT incrementing deviceParamsChangedCount (HasNewDeviceParams == false, HasDeviceParams == true).
            // Must NEVER be marked as CustomQR.
            if (!hadParamsBeforeScan && hasParamsAfterScan)
            {
                try
                {
                    viewerParams.ReloadDeviceParams();
                }
                catch (Exception ex)
                {
                    PreferenceStore.ConsumePendingQrSetupRequest();
                    _viewerConfigTechnicalError = $"ReloadDeviceParams after QR skip threw exception: {ex.Message}";
                    OnQrScanCompleted?.Invoke(false);
                    return false;
                }

                ProvenanceStore.SetSource(OrbitalViewerProfileSource.GenericFallback);
                PreferenceStore.ConsumePendingQrSetupRequest();
                EmitUserMessage(UserMsgQrSkippedFallback, isError: false);
                OnQrScanCompleted?.Invoke(false);
                return true;
            }

            // Outcome 4: No usable parameters remain after QR attempt (cancelled Back, denied Camera permission,
            // missing Google Play Services, invalid QR without save, or scan Activity failed to open/timed out).
            // Apply safe offline generic Cardboard fallback and consume the pending QR request.
            EmitUserMessage(UserMsgQrFallbackGeneric, isError: false);
            bool applied = TryApplyGenericProfile(
                viewerParams,
                OrbitalViewerProfileSource.GenericFallback,
                UserMsgQrFallbackGeneric,
                out _viewerConfigTechnicalError);
            PreferenceStore.ConsumePendingQrSetupRequest();
            OnQrScanCompleted?.Invoke(false);
            return applied;
        }

        private bool TryApplyGenericProfile(
            IOrbitalCardboardViewerParamService viewerParams,
            OrbitalViewerProfileSource targetProvenance,
            string successMessage,
            out string technicalError)
        {
            technicalError = string.Empty;

            try
            {
                viewerParams.SaveGenericCardboardParams();
            }
            catch (Exception ex)
            {
                technicalError = $"SaveGenericCardboardParams threw exception: {ex.Message}";
                return false;
            }

            bool confirmedSaved;
            try
            {
                confirmedSaved = viewerParams.HasDeviceParams();
            }
            catch (Exception ex)
            {
                technicalError = $"HasDeviceParams verification after generic save threw exception: {ex.Message}";
                return false;
            }

            if (!confirmedSaved)
            {
                technicalError = "Api.SaveDeviceParams(\"https://g.co/cardboard\") completed but Api.HasDeviceParams() returned false.";
                return false;
            }

            try
            {
                viewerParams.ReloadDeviceParams();
            }
            catch (Exception ex)
            {
                technicalError = $"ReloadDeviceParams after generic save threw exception: {ex.Message}";
                return false;
            }

            ProvenanceStore.SetSource(targetProvenance);
            EmitUserMessage(successMessage, isError: false);
            return true;
        }

        private bool CleanupOwnedLoaderAfterStartupFailure(IOrbitalCardboardXRBackend backend)
        {
            if (!_ownsActiveLoader)
            {
                return !backend.HasAnyActiveLoader && !_hasUnrecoverableError;
            }

            bool deinitThrew = false;
            try
            {
                backend.DeinitializeLoader();
            }
            catch (Exception deinitEx)
            {
                deinitThrew = true;
                Debug.LogError(
                    $"[OrbitalXRSessionManager] Cleanup after startup/configuration failure threw: {deinitEx}",
                    this);
            }
            finally
            {
                if (!deinitThrew && !backend.HasAnyActiveLoader)
                {
                    _ownsActiveLoader = false;
                }
                else
                {
                    _hasUnrecoverableError = true;
                }
            }

            return !deinitThrew && !backend.HasAnyActiveLoader;
        }

        private bool CanStartSessionNow(out string reason)
        {
            if (_hasUnrecoverableError)
            {
                reason = "XR loader cleanup failed previously; retry is unsafe.";
                return false;
            }

            if (_isProcessingLifecycle)
            {
                reason = "Lifecycle transition already executing.";
                return false;
            }

            if (_pendingStopAfterQr)
            {
                reason = "Deferred XR stop after QR scan is still completing.";
                return false;
            }

            if (_startCoroutine != null || IsTransitioning)
            {
                reason = $"Session is currently transitioning ({_state}).";
                return false;
            }

#if UNITY_EDITOR
            if (_manualStartRoutineForTests != null)
            {
                reason = $"Session is currently transitioning ({_state}).";
                return false;
            }
#endif

            if (_state == OrbitalXRSessionState.Running || _state == OrbitalXRSessionState.Initialized)
            {
                reason = $"Session is already {_state}.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        private bool IsInFlightInitializingLoaderOwnedByCurrentSession(IOrbitalCardboardXRBackend backend)
        {
            if (_ownsActiveLoader)
            {
                return false;
            }

            if (_state != OrbitalXRSessionState.Initializing ||
                _initializingOwnerSessionId == 0 ||
                _initializingOwnerSessionId != _activeSessionId)
            {
                return false;
            }

            return backend != null && backend.HasAnyActiveLoader;
        }

        private void ExecuteAuthoritativeCleanup(IOrbitalCardboardXRBackend backend)
        {
            // Authoritative cleanup path:
            // UnityEngine.XR.Management.XRManagerSettings.DeinitializeLoader() already invokes StopSubsystems()
            // internally before activeLoader.Deinitialize(). Never call backend.StopSubsystems() redundantly beforehand.
            if (_ownsActiveLoader)
            {
                try
                {
                    if (backend.HasAnyActiveLoader || backend.IsInitializationComplete)
                    {
                        backend.DeinitializeLoader();
                    }
                }
                catch (Exception ex)
                {
                    LastTechnicalError = $"DeinitializeLoader threw exception: {ex.Message}";
                    _hasUnrecoverableError = true;
                    Debug.LogError($"[OrbitalXRSessionManager] {LastTechnicalError}\n{ex}", this);
                }
                finally
                {
                    _ownsStartedSubsystems = false;
                    if (!backend.HasAnyActiveLoader)
                    {
                        _ownsActiveLoader = false;
                    }
                    else
                    {
                        _hasUnrecoverableError = true;
                    }
                }
            }
            else if (_ownsStartedSubsystems)
            {
                try
                {
                    backend.StopSubsystems();
                }
                catch (Exception ex)
                {
                    LastTechnicalError = $"StopSubsystems threw exception: {ex.Message}";
                    Debug.LogError($"[OrbitalXRSessionManager] {LastTechnicalError}\n{ex}", this);
                }
                finally
                {
                    _ownsStartedSubsystems = false;
                }
            }

            if (!_hasUnrecoverableError && !_ownsStartedSubsystems && !_ownsActiveLoader && !backend.HasAnyActiveLoader)
            {
                _hasUnrecoverableError = false;
            }
        }

        private void CleanupCancelledLateLoader(IOrbitalCardboardXRBackend backend)
        {
            if (backend == null || (!backend.HasAnyActiveLoader && !backend.IsInitializationComplete))
            {
                return;
            }

            try
            {
                backend.DeinitializeLoader();
            }
            catch (Exception ex)
            {
                LastTechnicalError = $"Late cancelled InitializeLoader cleanup threw exception: {ex.Message}";
                _hasUnrecoverableError = true;
                Debug.LogError($"[OrbitalXRSessionManager] {LastTechnicalError}\n{ex}", this);
            }
            finally
            {
                if (backend.HasAnyActiveLoader)
                {
                    _hasUnrecoverableError = true;
                }
            }
        }

        private void CompleteDeferredStopNow()
        {
            _isProcessingLifecycle = true;
            OrbitalXRSessionState preStopState = _state;
            int stopEpoch = 0;

            try
            {
                InvalidateActiveSessionTokens();
                CancelPendingStartCoroutine();
                ResetPendingQrFlags();
                _pendingStopAfterQr = false;

                if (_ownsActiveLoader || _ownsStartedSubsystems)
                {
                    TransitionTo(OrbitalXRSessionState.Stopping);
                    ExecuteAuthoritativeCleanup(Backend);
                }

                LastUserMessage = "Đã tắt chế độ VR Google Cardboard.";
                _lifecycleEpoch++;
                stopEpoch = _lifecycleEpoch;
                preStopState = _state;
                _state = OrbitalXRSessionState.Uninitialized;
                _hasPendingStoppedNotification = !_hasNotifiedRunningState || _lastNotifiedRunningState;
            }
            finally
            {
                _isProcessingLifecycle = false;
            }

            DispatchFinalStopNotifications(preStopState, shouldEmitStatus: true, stopEpoch);
        }

        private void DispatchFinalStopNotifications(
            OrbitalXRSessionState preStopState,
            bool shouldEmitStatus,
            int stopEpoch)
        {
            if (preStopState != OrbitalXRSessionState.Uninitialized)
            {
                OnStateChanged?.Invoke(preStopState, OrbitalXRSessionState.Uninitialized);
            }

            if (stopEpoch != _lifecycleEpoch)
            {
                // A subscriber already started or transitioned into a new session cleanly.
                FlushPendingStoppedRunningNotificationIfNeeded();
                return;
            }

            if (shouldEmitStatus && !string.IsNullOrEmpty(LastUserMessage))
            {
                OnStatusMessageChanged?.Invoke(LastUserMessage);
            }

            if (stopEpoch != _lifecycleEpoch)
            {
                FlushPendingStoppedRunningNotificationIfNeeded();
                return;
            }

            FlushPendingStoppedRunningNotificationIfNeeded();
        }

        private void FlushPendingStoppedRunningNotificationIfNeeded()
        {
            if (!_hasPendingStoppedNotification)
            {
                return;
            }

            _hasPendingStoppedNotification = false;
            NotifyRunningStateIfChanged(false);
        }

        private void HandleApplicationPause(bool pauseStatus)
        {
            if (_isDuplicateInstance)
            {
                return;
            }

            // Record pause/resume whenever a QR scan is pending (both ConfiguringViewer and Running,
            // including when a stop request is deferred awaiting QR completion). Never deinitialize while paused.
            if (_isQrScanPending && _ownsActiveLoader)
            {
                if (_qrScanStartedDuringConfig)
                {
                    if (pauseStatus)
                    {
                        _qrPauseObserved = true;
                        _qrPendingPausedTime = GetNow();
                        return;
                    }

                    _qrResumeObserved = true;

                    if (_pendingStopAfterQr && _state == OrbitalXRSessionState.Stopping)
                    {
                        int interruptedSessionId = _activeSessionId;
                        InvalidateActiveSessionTokens();
                        ClearSessionCoroutineHandles(interruptedSessionId);
                        CancelPendingStartCoroutine();
                        ResetPendingQrFlags();

                        try
                        {
                            EvaluateAndApplyConfigQrResult(ViewerParamService, _qrHadParamsBeforeScan);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning(
                                $"[OrbitalXRSessionManager] Deferred post-QR evaluation threw exception: {ex.Message}",
                                this);
                            PreferenceStore.ConsumePendingQrSetupRequest();
                            OnQrScanCompleted?.Invoke(false);
                        }

                        CompleteDeferredStopNow();
                    }
                    return;
                }

                if (pauseStatus)
                {
                    _qrPauseObserved = true;
                    _qrPendingPausedTime = GetNow();
                    return;
                }

                // In-VR Gear button QR activity returning to Unity.
                bool shouldHonorDeferredStop = _pendingStopAfterQr || _state == OrbitalXRSessionState.Stopping;
                ResetPendingQrFlags();

                try
                {
                    ProcessRunningQrResultAndNotify(ViewerParamService, Backend, skipScreenParams: shouldHonorDeferredStop);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning(
                        $"[OrbitalXRSessionManager] In-VR QR resume processing threw exception: {ex.Message}",
                        this);
                    OnQrScanCompleted?.Invoke(false);
                }

                if (shouldHonorDeferredStop && (_pendingStopAfterQr || _state == OrbitalXRSessionState.Stopping))
                {
                    CompleteDeferredStopNow();
                }
                return;
            }

            // Never initialize or start XR merely because the application pauses or resumes.
            if (pauseStatus)
            {
                return;
            }

            if (_state != OrbitalXRSessionState.Running || !_ownsActiveLoader)
            {
                if (_isQrScanPending && !_qrScanStartedDuringConfig)
                {
                    ResetPendingQrFlags();
                    OnQrScanCompleted?.Invoke(false);
                }
                return;
            }

            IOrbitalCardboardXRBackend backend = Backend;
            if (!backend.IsActiveLoaderCardboard)
            {
                return;
            }

            ProcessRunningQrResultAndNotify(ViewerParamService, backend, skipScreenParams: false, emitIfNoQrPending: false);
        }

        private void ProcessRunningQrResultAndNotify(
            IOrbitalCardboardViewerParamService viewerParams,
            IOrbitalCardboardXRBackend backend,
            bool skipScreenParams,
            bool emitIfNoQrPending = true)
        {
            if (backend == null || !backend.IsActiveLoaderCardboard)
            {
                if (emitIfNoQrPending)
                {
                    OnQrScanCompleted?.Invoke(false);
                }
                return;
            }

            bool hasNewParams = false;
            if (viewerParams != null)
            {
                hasNewParams = viewerParams.HasNewDeviceParams();
                if (hasNewParams)
                {
                    viewerParams.ReloadDeviceParams();
                }
            }

            if (!skipScreenParams)
            {
                backend.UpdateScreenParams();
            }

            if (!emitIfNoQrPending)
            {
                return;
            }

            if (hasNewParams)
            {
                ProvenanceStore.SetSource(OrbitalViewerProfileSource.CustomQR);
                PreferenceStore.ConsumePendingQrSetupRequest();
                PreferenceStore.ConsumeExplicitGenericCardboardRequest();
                EmitUserMessage(UserMsgQrUpdatedSuccess, isError: false);
            }
            else
            {
                EmitUserMessage(UserMsgQrPreservedExisting, isError: false);
            }

            OnQrScanCompleted?.Invoke(hasNewParams);
        }

        private void CheckRunningQrDeferredStopTimeout()
        {
            if (!_isQrScanPending || _qrScanStartedDuringConfig || !_pendingStopAfterQr)
            {
                return;
            }

            double now = GetNow();
            bool launchTimedOut = !_qrPauseObserved && _qrPendingStartedTime >= 0d &&
                                  (now - _qrPendingStartedTime) >= qrActivityLaunchTimeoutSeconds;
            bool returnTimedOut = _qrPauseObserved && _qrPendingPausedTime >= 0d &&
                                  (now - _qrPendingPausedTime) >= qrActivityReturnTimeoutSeconds;

            if (!launchTimedOut && !returnTimedOut)
            {
                return;
            }

            Debug.LogWarning(
                launchTimedOut
                    ? "[OrbitalXRSessionManager] In-VR QR Activity did not pause Unity within launch timeout before deferred stop; completing safe shutdown."
                    : "[OrbitalXRSessionManager] In-VR QR Activity did not report resume within return timeout before deferred stop; completing safe shutdown.",
                this);

            ResetPendingQrFlags();
            try
            {
                ProcessRunningQrResultAndNotify(ViewerParamService, Backend, skipScreenParams: true);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OrbitalXRSessionManager] Post-timeout QR processing threw exception: {ex.Message}", this);
                OnQrScanCompleted?.Invoke(false);
            }

            CompleteDeferredStopNow();
        }

        private void HandleShutdownCleanup(string source)
        {
            bool hasPendingRoutine = _startCoroutine != null || _activeSessionId != 0;
#if UNITY_EDITOR
            hasPendingRoutine = hasPendingRoutine || _manualStartRoutineForTests != null;
#endif
            if (!_ownsActiveLoader && !_ownsStartedSubsystems && !_pendingStopAfterQr && !hasPendingRoutine)
            {
                return;
            }

            Debug.Log($"[OrbitalXRSessionManager] Cleaning up owned Cardboard XR session during {source}.", this);
            RequestStopSessionInternal(forceImmediateDuringShutdown: true);
        }

        private void InvalidateActiveSessionTokens()
        {
            _activeSessionId = 0;
            _initializingOwnerSessionId = 0;
        }

        private void ClearSessionCoroutineHandles(int sessionId)
        {
            if (_activeCoroutineSessionId == sessionId)
            {
                _startCoroutine = null;
                _activeCoroutineSessionId = 0;
            }
#if UNITY_EDITOR
            if (_manualStartRoutineSessionId == sessionId)
            {
                _manualStartRoutineForTests = null;
                _manualStartRoutineSessionId = 0;
            }
#endif
        }

        private void CancelPendingStartCoroutine()
        {
            if (_startCoroutine != null)
            {
                StopCoroutine(_startCoroutine);
                _startCoroutine = null;
            }
            _activeCoroutineSessionId = 0;
#if UNITY_EDITOR
            _manualStartRoutineForTests = null;
            _manualStartRoutineSessionId = 0;
#endif
        }

        private void ResetPendingQrFlags()
        {
            _isQrScanPending = false;
            _qrScanStartedDuringConfig = false;
            _qrPauseObserved = false;
            _qrResumeObserved = false;
            _qrPendingStartedTime = -1d;
            _qrPendingPausedTime = -1d;
        }

        private void EnterFailedState(string vietnameseUserMessage, string technicalError)
        {
            _isProcessingLifecycle = false;
            _pendingStopAfterQr = false;
            _lifecycleEpoch++;
            int failedEpoch = _lifecycleEpoch;
            LastTechnicalError = technicalError;
            LastUserMessage = vietnameseUserMessage;
            TransitionTo(OrbitalXRSessionState.Failed);
            if (failedEpoch != _lifecycleEpoch)
            {
                return;
            }
            NotifyRunningStateIfChanged(false);
            if (failedEpoch != _lifecycleEpoch)
            {
                return;
            }
            EmitUserMessage(vietnameseUserMessage, isError: true);
            Debug.LogError($"[OrbitalXRSessionManager] {technicalError}", this);
        }

        private void EmitUserMessage(string vietnameseMessage, bool isError)
        {
            LastUserMessage = vietnameseMessage;
            OnStatusMessageChanged?.Invoke(vietnameseMessage);
            if (isError)
            {
                OnUserError?.Invoke(vietnameseMessage);
            }
        }

        private void TransitionTo(OrbitalXRSessionState nextState)
        {
            if (_state == nextState)
            {
                return;
            }

            OrbitalXRSessionState previous = _state;
            _state = nextState;
            OnStateChanged?.Invoke(previous, nextState);
        }

        private void NotifyRunningStateIfChanged(bool isRunning)
        {
            if (_hasNotifiedRunningState && _lastNotifiedRunningState == isRunning)
            {
                return;
            }

            _hasNotifiedRunningState = true;
            _lastNotifiedRunningState = isRunning;
            NotifyRegisteredClients(isRunning);
            OnCardboardStateChanged?.Invoke(isRunning);
        }

        private void NotifyRegisteredClients(bool isRunning)
        {
            PruneDestroyedClients();
            for (int i = _registeredClients.Count - 1; i >= 0; i--)
            {
                if (i >= _registeredClients.Count)
                {
                    continue;
                }

                IOrbitalXRSessionClient client = _registeredClients[i];
                if (client == null || (client is UnityEngine.Object unityObj && unityObj == null))
                {
                    _registeredClients.RemoveAt(i);
                    continue;
                }

                client.OnXRSessionRunningStateChanged(isRunning);
            }
        }

        private void PruneDestroyedClients()
        {
            for (int i = _registeredClients.Count - 1; i >= 0; i--)
            {
                IOrbitalXRSessionClient client = _registeredClients[i];
                if (client == null || (client is UnityEngine.Object unityObj && unityObj == null))
                {
                    _registeredClients.RemoveAt(i);
                }
            }
        }

        private void ClearAllEventSubscribers()
        {
            _registeredClients.Clear();
            OnStateChanged = null;
            OnCardboardStateChanged = null;
            OnStatusMessageChanged = null;
            OnUserError = null;
            OnQrScanCompleted = null;
            OnCloseButtonPressed = null;
            _wasCloseButtonPressed = false;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only dependency injection hook for deterministic EditMode and Play Mode validation.
        /// Stripped from Android/iOS player builds.
        /// </summary>
        public void ConfigureForEditorTests(
            IOrbitalCardboardXRBackend backend,
            IOrbitalCardboardViewerParamService viewerParamService = null,
            OrbitalViewerProfilePreferenceStore preferenceStore = null,
            OrbitalViewerProfileProvenanceStore provenanceStore = null,
            Func<double> timeProvider = null,
            float? launchTimeoutSeconds = null,
            float? returnTimeoutSeconds = null)
        {
            ConfigureForEditModeTests(
                backend,
                persist: persistAcrossScenes,
                viewerParamService: viewerParamService,
                preferenceStore: preferenceStore,
                provenanceStore: provenanceStore,
                timeProvider: timeProvider,
                launchTimeoutSeconds: launchTimeoutSeconds,
                returnTimeoutSeconds: returnTimeoutSeconds);
        }

        public void ResetToProductionDefaultsForEditorTests() => ResetToProductionDefaultsForTests();

        public void SetSimulateCardboardInEditorForTests(bool enable)
        {
            _simulateCardboardInEditor = enable;
            if (_backend is EditorSimulatedCardboardXRBackend && !enable)
            {
                _backend = null;
                _viewerParamService = null;
            }
        }

        public void SimulateApplicationPauseForEditorTests(bool paused) => HandleApplicationPause(paused);

        internal void ConfigureForEditModeTests(
            IOrbitalCardboardXRBackend backend,
            bool persist = false,
            IOrbitalCardboardViewerParamService viewerParamService = null,
            OrbitalViewerProfilePreferenceStore preferenceStore = null,
            OrbitalViewerProfileProvenanceStore provenanceStore = null,
            Func<double> timeProvider = null,
            float? launchTimeoutSeconds = null,
            float? returnTimeoutSeconds = null,
            bool manualCoroutineSteppingForTests = false)
        {
            _backend = backend;
            _viewerParamService = viewerParamService;
            _preferenceStore = preferenceStore;
            _provenanceStore = provenanceStore;
            _timeProvider = timeProvider;
            _useManualCoroutineSteppingForTests = manualCoroutineSteppingForTests;
            _manualStartRoutineForTests = null;
            persistAcrossScenes = persist;

            if (launchTimeoutSeconds.HasValue)
            {
                qrActivityLaunchTimeoutSeconds = launchTimeoutSeconds.Value;
            }

            if (returnTimeoutSeconds.HasValue)
            {
                qrActivityReturnTimeoutSeconds = returnTimeoutSeconds.Value;
            }
        }

        internal bool StepStartRoutineOnceForTests()
        {
            if (_manualStartRoutineForTests == null)
            {
                return false;
            }

            IEnumerator current = _manualStartRoutineForTests;
            int currentSessionId = _manualStartRoutineSessionId;
            bool hasMore = current.MoveNext();
            if (!hasMore &&
                _manualStartRoutineSessionId == currentSessionId &&
                ReferenceEquals(_manualStartRoutineForTests, current))
            {
                _manualStartRoutineForTests = null;
                _manualStartRoutineSessionId = 0;
            }
            return hasMore;
        }

        internal void StepStartRoutineToCompletionForTests(int maxSteps = 50)
        {
            IEnumerator targetRoutine = _manualStartRoutineForTests;
            int targetSessionId = _manualStartRoutineSessionId;
            int steps = 0;
            while (targetRoutine != null &&
                   _manualStartRoutineSessionId == targetSessionId &&
                   ReferenceEquals(_manualStartRoutineForTests, targetRoutine))
            {
                steps++;
                if (steps >= maxSteps)
                {
                    throw new InvalidOperationException("Manual start routine exceeded step limit.");
                }

                if (!targetRoutine.MoveNext())
                {
                    if (_manualStartRoutineSessionId == targetSessionId &&
                        ReferenceEquals(_manualStartRoutineForTests, targetRoutine))
                    {
                        _manualStartRoutineForTests = null;
                        _manualStartRoutineSessionId = 0;
                    }
                    break;
                }
            }
        }

        internal void ResetToProductionDefaultsForTests()
        {
            RequestStopSessionInternal(forceImmediateDuringShutdown: true);
            _backend = null;
            _viewerParamService = null;
            _preferenceStore = null;
            _provenanceStore = null;
            _timeProvider = null;
            _hasUnrecoverableError = false;
            _pendingStopAfterQr = false;
            _hasPendingStoppedNotification = false;
            _wasCloseButtonPressed = false;
            _useManualCoroutineSteppingForTests = false;
            _manualStartRoutineForTests = null;
            _manualStartRoutineSessionId = 0;
            InvalidateActiveSessionTokens();
            qrActivityLaunchTimeoutSeconds = 5f;
            qrActivityReturnTimeoutSeconds = 120f;
            LastTechnicalError = string.Empty;
            LastUserMessage = string.Empty;
        }

        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeUpdateForEditModeTests() => Update();
        internal void InvokeOnApplicationPauseForEditModeTests(bool paused) => HandleApplicationPause(paused);
        internal void InvokeOnApplicationQuitForEditModeTests() => OnApplicationQuit();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();

        public int GetStateChangedSubscriberCountForEditorTests() =>
            OnStateChanged != null ? OnStateChanged.GetInvocationList().Length : 0;

        public int GetStatusMessageSubscriberCountForEditorTests() =>
            OnStatusMessageChanged != null ? OnStatusMessageChanged.GetInvocationList().Length : 0;

        public int GetUserErrorSubscriberCountForEditorTests() =>
            OnUserError != null ? OnUserError.GetInvocationList().Length : 0;

        internal int GetStateChangedSubscriberCountForTests() =>
            GetStateChangedSubscriberCountForEditorTests();

        internal int GetCardboardStateSubscriberCountForTests() =>
            OnCardboardStateChanged != null ? OnCardboardStateChanged.GetInvocationList().Length : 0;

        internal int GetCloseButtonSubscriberCountForTests() =>
            OnCloseButtonPressed != null ? OnCloseButtonPressed.GetInvocationList().Length : 0;
#endif
    }
}
