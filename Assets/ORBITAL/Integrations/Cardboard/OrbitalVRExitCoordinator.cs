using System;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Observable lifecycle states for <see cref="OrbitalVRExitCoordinator"/>.
    /// </summary>
    public enum OrbitalVRExitState
    {
        Idle = 0,
        StoppingXR = 1,
        WaitingForShutdownVerification = 2,
        TransitioningToPreFlight = 3,
        Failed = 4
    }

    /// <summary>
    /// Minimal injectable scene query and transition service for safe exit from <c>MainVRScene</c>
    /// back to <c>PreFlightScene</c>. Allows deterministic EditMode verification while running real
    /// <see cref="SceneManager"/> and <see cref="SceneUtility"/> checks at runtime and in PlayMode.
    /// </summary>
    public interface IOrbitalExitSceneService
    {
        string ActiveSceneName { get; }
        string ActiveScenePath { get; }
        bool IsLoadingScene { get; }

        bool CanLoadSceneInBuildSettings(string scenePathOrName, out int validatedBuildIndex);
        bool LoadSceneSingle(string scenePathOrName);
    }

    internal sealed class UnityExitSceneService : IOrbitalExitSceneService
    {
        private bool _isLoadingScene;

        public string ActiveSceneName => SceneManager.GetActiveScene().name;
        public string ActiveScenePath => SceneManager.GetActiveScene().path;
        public bool IsLoadingScene => _isLoadingScene;

        public bool CanLoadSceneInBuildSettings(string scenePathOrName, out int validatedBuildIndex)
        {
            validatedBuildIndex = -1;
            if (string.IsNullOrEmpty(scenePathOrName))
            {
                return false;
            }

            validatedBuildIndex = SceneUtility.GetBuildIndexByScenePath(scenePathOrName);
            if (validatedBuildIndex >= 0)
            {
                return true;
            }

            int totalScenes = SceneManager.sceneCountInBuildSettings;
            for (int i = 0; i < totalScenes; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                string fileNameNoExt = System.IO.Path.GetFileNameWithoutExtension(path);
                if (string.Equals(path, scenePathOrName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileNameNoExt, scenePathOrName, StringComparison.OrdinalIgnoreCase))
                {
                    validatedBuildIndex = i;
                    return true;
                }
            }

            return false;
        }

        public bool LoadSceneSingle(string scenePathOrName)
        {
            if (_isLoadingScene || !CanLoadSceneInBuildSettings(scenePathOrName, out int validatedBuildIndex))
            {
                return false;
            }

            string validatedPath = SceneUtility.GetScenePathByBuildIndex(validatedBuildIndex);
            string target = !string.IsNullOrEmpty(validatedPath) ? validatedPath : scenePathOrName;

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(target, LoadSceneMode.Single);
            if (loadOp == null)
            {
                return false;
            }

            _isLoadingScene = true;
            loadOp.completed += _ => _isLoadingScene = false;
            return true;
        }
    }

    /// <summary>
    /// Centralized, idempotent coordinator in <c>MainVRScene</c> that safely shuts down the active
    /// <see cref="OrbitalXRSessionManager"/> session, resets transient input and gaze dwell state,
    /// verifies via supported public APIs that XR has reached <see cref="OrbitalXRSessionState.Uninitialized"/>
    /// with no active XRLoader/subsystems remaining, and loads <c>PreFlightScene.unity</c> exactly once.
    ///
    /// Guarantees:
    /// - Never manipulates <c>XRLoader</c> or Cardboard SDK APIs directly.
    /// - Never creates, disables, or destroys the persistent <see cref="OrbitalXRSessionManager"/>.
    /// - Never reloads <c>PreFlightScene</c> if it is already the active scene.
    /// - Never force-loads <c>PreFlightScene</c> if XR shutdown fails or times out.
    /// - Does not enable the disabled legacy <c>GazeInteractor</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalVRExitCoordinator : MonoBehaviour, IOrbitalVRExitHandler
    {
        public const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        public const string PreFlightSceneName = "ManHinhChuanBi";
        public const string MainVRScenePath = "Assets/Scenes/KhongGianVR.unity";
        public const string MainVRSceneName = "KhongGianVR";

        private const string MsgStoppingVR =
            "Đang tắt chế độ VR và trở về màn hình chuẩn bị...";
        private const string MsgWaitingVerification =
            "Đang chờ hệ thống VR dừng an toàn hoàn toàn...";
        private const string MsgReturningToPreFlight =
            "Đã tắt kính VR an toàn. Đang quay lại màn hình chuẩn bị...";
        private const string MsgMissingSessionManager =
            "Không tìm thấy bộ quản lý kính VR để dừng phiên VR an toàn. Vẫn giữ nguyên màn hình hiện tại.";
        private const string MsgMissingPreFlightInBuildSettings =
            "Không tìm thấy ManHinhChuanBi trong cấu hình Build Settings để quay lại.";
        private const string MsgShutdownFailed =
            "Không thể tắt an toàn chế độ VR Google Cardboard. Vẫn giữ nguyên màn hình hiện tại.";
        private const string MsgShutdownTimeout =
            "Quá thời gian chờ hệ thống VR dừng an toàn. Vẫn giữ nguyên màn hình hiện tại.";
        private const string MsgSceneLoadFailed =
            "Không thể mở lại màn hình chuẩn bị (ManHinhChuanBi) trong cấu hình hiện tại.";

        [Header("XR Session & Exit Scene Target")]
        [SerializeField] private OrbitalXRSessionManager xrSessionManager;
        [SerializeField] private string targetPreFlightScenePath = PreFlightScenePath;

        [Header("Scene Input & Gaze References")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalInputContextDirector inputContextDirector;
        [SerializeField] private OrbitalGazeCoordinator gazeCoordinator;

        [Header("Shutdown Safety Timeout")]
        [SerializeField, Range(0f, 60f)] private float shutdownVerificationTimeoutSeconds = 15f;

        private IOrbitalXRSessionService _injectedSessionService;
        private IOrbitalXRSessionService _subscribedSessionService;
        private IOrbitalExitSceneService _sceneService;
        private IOrbitalInputService _injectedInputService;
        private IOrbitalInputContextController _injectedContextController;
        private OrbitalGazeCoordinator _injectedGazeCoordinator;
        private Func<double> _timeProvider;

        private bool _isExecutingStopCall;
        private bool _wasSuspendedBeforeExit;
        private OrbitalInputContext _previousInputContextBeforeExit = OrbitalInputContext.None;
        private bool _didSuspendContextForExit;
        private bool _didSetDirectInputContextNone;
        private bool _hadEnabledGazeBeforeExit;
        private bool _didDisableGazeForExit;
        private double _waitStartedTime = -1d;
        private string _observedSessionUserError = string.Empty;

        public OrbitalVRExitState ExitState { get; private set; } = OrbitalVRExitState.Idle;
        public bool IsExitInProgress { get; private set; }
        public bool HasTriggeredPreFlightLoad { get; private set; }
        public int ExitRequestCount { get; private set; }
        public int SceneLoadTriggerCount { get; private set; }
        public string LastStatusMessage { get; private set; } = string.Empty;
        public string LastTechnicalError { get; private set; } = string.Empty;
        public bool IsExitFailed => ExitState == OrbitalVRExitState.Failed;
        public string CurrentStatusMessage => LastStatusMessage;
        public bool IsSubscribedToSession => _subscribedSessionService != null;

        public event Action<OrbitalVRExitState> OnExitStateChanged;
        public event Action<string> OnStatusMessageChanged;
        public event Action<string> OnExitError;
        public event Action OnReturnedToPreFlight;
        public event Action<bool, string, bool> OnExitStatusChanged;

        private IOrbitalExitSceneService ExitSceneService =>
            _sceneService ?? (_sceneService = new UnityExitSceneService());

        private void Awake()
        {
            ResolveDependencies();
        }

        private void Update()
        {
            if (ExitState != OrbitalVRExitState.WaitingForShutdownVerification || !IsExitInProgress)
            {
                return;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            if (session == null)
            {
                FailExitAndPreserveScene(
                    MsgMissingSessionManager,
                    "XR session service became unavailable while waiting for shutdown verification.");
                return;
            }

            if (IsSessionVerifiedStopped(session))
            {
                CompleteVerifiedShutdown(session);
                return;
            }

            if (HasShutdownFailed(session))
            {
                FailExitAndPreserveScene(
                    ResolveUserShutdownError(session),
                    ResolveTechnicalError(session, "XR session reported shutdown failure while waiting for Uninitialized."));
                return;
            }

            // While an external Cardboard QR Activity stop deferral is active, OrbitalXRSessionManager owns
            // the longer Android Activity launch/return timeouts before transitioning out of Stopping.
            if (IsWaitingForQrDeferral(session))
            {
                return;
            }

            if (shutdownVerificationTimeoutSeconds > 0f && _waitStartedTime >= 0d)
            {
                double elapsed = GetNow() - _waitStartedTime;
                if (elapsed >= shutdownVerificationTimeoutSeconds)
                {
                    FailExitAndPreserveScene(
                        MsgShutdownTimeout,
                        $"Timed out after {elapsed:F2}s waiting for XR session '{session.State}' to reach verified Uninitialized.");
                }
            }
        }

        private void OnDisable()
        {
            CleanupOnTeardown();
        }

        private void OnDestroy()
        {
            CleanupOnTeardown();
            OnExitStateChanged = null;
            OnStatusMessageChanged = null;
            OnExitError = null;
            OnReturnedToPreFlight = null;
            OnExitStatusChanged = null;
        }

        /// <summary>
        /// Requests a centralized, safe exit from <c>MainVRScene</c> to <c>PreFlightScene</c>.
        /// Stops any active/initializing Cardboard XR session, cleans up input and dwell state,
        /// waits for verified <see cref="OrbitalXRSessionState.Uninitialized"/> with no active XRLoader,
        /// and transitions to <c>PreFlightScene.unity</c> at most once.
        /// </summary>
        public bool RequestExitToPreFlight()
        {
            if (!enabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            if (IsExitInProgress || HasTriggeredPreFlightLoad)
            {
                return false;
            }

            IOrbitalExitSceneService sceneService = ExitSceneService;
            if (sceneService.IsLoadingScene)
            {
                return false;
            }

            string activeSceneName = sceneService.ActiveSceneName;
            string activeScenePath = sceneService.ActiveScenePath;
            string targetScene = ResolveTargetPreFlightScenePath();

            if (IsPreFlightScene(activeSceneName, activeScenePath))
            {
                Debug.LogWarning(
                    "[OrbitalVRExitCoordinator] Exit request ignored: ManHinhChuanBi is already active; never reloading.",
                    this);
                return false;
            }

            if (!IsMainVRScene(activeSceneName, activeScenePath))
            {
                Debug.LogWarning(
                    $"[OrbitalVRExitCoordinator] Exit request rejected: active scene '{activeSceneName}' ({activeScenePath}) is not KhongGianVR.",
                    this);
                return false;
            }

            if (!sceneService.CanLoadSceneInBuildSettings(targetScene, out _))
            {
                ReportPreCallRejection(
                    MsgMissingPreFlightInBuildSettings,
                    $"Target PreFlight scene '{targetScene}' is missing or disabled in Build Settings.");
                return false;
            }

            IOrbitalXRSessionService session = ResolveSessionService();
            if (session == null)
            {
                ReportPreCallRejection(
                    MsgMissingSessionManager,
                    "No persistent OrbitalXRSessionManager / IOrbitalXRSessionService available for safe exit.");
                return false;
            }

            ExitRequestCount++;
            IsExitInProgress = true;
            _waitStartedTime = -1d;
            _observedSessionUserError = string.Empty;
            LastTechnicalError = string.Empty;

            SetExitState(OrbitalVRExitState.StoppingXR, MsgStoppingVR);
            BeginInputAndGazeCleanup();

            // Subscribe strictly BEFORE invoking RequestStopSession so synchronous or delayed transitions
            // are captured reliably without polling.
            EnsureSubscribedToSession(session);

            _isExecutingStopCall = true;
            try
            {
                session.RequestStopSession();
            }
            catch (Exception ex)
            {
                _isExecutingStopCall = false;
                FailExitAndPreserveScene(
                    MsgShutdownFailed,
                    $"RequestStopSession threw exception: {ex.Message}");
                return false;
            }
            finally
            {
                _isExecutingStopCall = false;
            }

            EvaluateShutdownAfterStopRequest(session);
            return true;
        }

        private void EvaluateShutdownAfterStopRequest(IOrbitalXRSessionService session)
        {
            if (HasTriggeredPreFlightLoad || !IsExitInProgress)
            {
                return;
            }

            if (IsSessionVerifiedStopped(session))
            {
                CompleteVerifiedShutdown(session);
                return;
            }

            if (HasShutdownFailed(session))
            {
                FailExitAndPreserveScene(
                    ResolveUserShutdownError(session),
                    ResolveTechnicalError(session, "XR session failed to stop cleanly before leaving KhongGianVR."));
                return;
            }

            _waitStartedTime = GetNow();
            SetExitState(OrbitalVRExitState.WaitingForShutdownVerification, MsgWaitingVerification);
        }

        private void HandleSessionStateChanged(OrbitalXRSessionState previous, OrbitalXRSessionState next)
        {
            if (_isExecutingStopCall || !IsExitInProgress || HasTriggeredPreFlightLoad)
            {
                return;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            if (session == null)
            {
                return;
            }

            if (next == OrbitalXRSessionState.Uninitialized)
            {
                if (IsSessionVerifiedStopped(session))
                {
                    CompleteVerifiedShutdown(session);
                }
                else
                {
                    FailExitAndPreserveScene(
                        ResolveUserShutdownError(session),
                        ResolveTechnicalError(session, "XR entered Uninitialized but active XRLoader or unrecoverable error state remained."));
                }
                return;
            }

            if (next == OrbitalXRSessionState.Failed)
            {
                FailExitAndPreserveScene(
                    ResolveUserShutdownError(session),
                    ResolveTechnicalError(session, "XR session transitioned to Failed while exiting VR."));
            }
        }

        private void HandleSessionUserError(string vietnameseError)
        {
            if (!string.IsNullOrEmpty(vietnameseError))
            {
                _observedSessionUserError = vietnameseError;
            }

            if (_isExecutingStopCall || !IsExitInProgress || HasTriggeredPreFlightLoad)
            {
                return;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            if (session != null && (session.State == OrbitalXRSessionState.Failed || !session.IsSafeToRetryStart))
            {
                FailExitAndPreserveScene(
                    ResolveUserShutdownError(session),
                    ResolveTechnicalError(session, "XR session emitted user error during VR exit."));
            }
        }

        private void CompleteVerifiedShutdown(IOrbitalXRSessionService session)
        {
            if (HasTriggeredPreFlightLoad || !IsExitInProgress)
            {
                return;
            }

            if (!IsSessionVerifiedStopped(session))
            {
                FailExitAndPreserveScene(
                    ResolveUserShutdownError(session),
                    ResolveTechnicalError(session, "XR stop verification check failed prior to scene transition."));
                return;
            }

            string targetScene = ResolveTargetPreFlightScenePath();
            IOrbitalExitSceneService sceneService = ExitSceneService;

            if (IsPreFlightScene(sceneService.ActiveSceneName, sceneService.ActiveScenePath))
            {
                IsExitInProgress = false;
                SetExitState(OrbitalVRExitState.Idle, string.Empty);
                return;
            }

            if (!sceneService.CanLoadSceneInBuildSettings(targetScene, out _))
            {
                FailExitAndPreserveScene(
                    MsgMissingPreFlightInBuildSettings,
                    $"PreFlight scene '{targetScene}' missing in Build Settings at transition time.");
                return;
            }

            HasTriggeredPreFlightLoad = true;
            IsExitInProgress = false;
            _waitStartedTime = -1d;
            SetExitState(OrbitalVRExitState.TransitioningToPreFlight, MsgReturningToPreFlight);

            // Prevent any held Submit, Interact, or Click from activating PreFlight controls after return.
            OrbitalSceneReturnInputGuard.ArmForReturnTransition();

            bool loadStarted = sceneService.LoadSceneSingle(targetScene);
            if (!loadStarted)
            {
                OrbitalSceneReturnInputGuard.Reset();
                HasTriggeredPreFlightLoad = false;
                FailExitAndPreserveScene(
                    MsgSceneLoadFailed,
                    $"LoadSceneSingle('{targetScene}') returned false after XR shutdown.");
                return;
            }

            SceneLoadTriggerCount++;
            OnReturnedToPreFlight?.Invoke();
        }

        private void FailExitAndPreserveScene(string vietnameseUserMessage, string technicalError)
        {
            IsExitInProgress = false;
            HasTriggeredPreFlightLoad = false;
            _waitStartedTime = -1d;
            LastTechnicalError = technicalError ?? string.Empty;

            RestoreInputAndGazeOnFailure();

            string safeUserMessage = SanitizeVietnameseMessage(vietnameseUserMessage, MsgShutdownFailed);
            SetExitState(OrbitalVRExitState.Failed, safeUserMessage);
            OnExitError?.Invoke(safeUserMessage);
            Debug.LogError($"[OrbitalVRExitCoordinator] {LastTechnicalError}", this);
        }

        private void ReportPreCallRejection(string vietnameseUserMessage, string technicalError)
        {
            LastTechnicalError = technicalError ?? string.Empty;
            string safeUserMessage = SanitizeVietnameseMessage(vietnameseUserMessage, MsgShutdownFailed);
            SetExitState(OrbitalVRExitState.Failed, safeUserMessage);
            OnExitError?.Invoke(safeUserMessage);
            Debug.LogError($"[OrbitalVRExitCoordinator] {LastTechnicalError}", this);
        }

        private void BeginInputAndGazeCleanup()
        {
            _didSuspendContextForExit = false;
            _didSetDirectInputContextNone = false;
            _didDisableGazeForExit = false;

            OrbitalGazeCoordinator resolvedGaze = ResolveGazeCoordinator();
            if (resolvedGaze != null)
            {
                resolvedGaze.ResetTransientStateForExit();
                _hadEnabledGazeBeforeExit = resolvedGaze.enabled;
                if (resolvedGaze.enabled)
                {
                    resolvedGaze.enabled = false;
                    _didDisableGazeForExit = true;
                }
            }

            IOrbitalInputContextController controller = ResolveContextController();
            if (controller != null)
            {
                _wasSuspendedBeforeExit = controller.IsSuspended;
                controller.SuspendToNone();
                _didSuspendContextForExit = true;
                return;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null)
            {
                _previousInputContextBeforeExit = inputService.CurrentContext;
                if (inputService.CurrentContext != OrbitalInputContext.None)
                {
                    inputService.SetContext(OrbitalInputContext.None);
                    _didSetDirectInputContextNone = true;
                }
            }
        }

        private void RestoreInputAndGazeOnFailure()
        {
            if (_didSuspendContextForExit)
            {
                _didSuspendContextForExit = false;
                IOrbitalInputContextController controller = ResolveContextController();
                if (controller != null && !_wasSuspendedBeforeExit)
                {
                    controller.ResumeFromSuspend();
                }
            }
            else if (_didSetDirectInputContextNone)
            {
                _didSetDirectInputContextNone = false;
                IOrbitalInputService inputService = ResolveInputService();
                if (inputService != null &&
                    inputService.CurrentContext == OrbitalInputContext.None &&
                    _previousInputContextBeforeExit != OrbitalInputContext.None)
                {
                    inputService.SetContext(_previousInputContextBeforeExit);
                }
            }

            if (_didDisableGazeForExit)
            {
                _didDisableGazeForExit = false;
                OrbitalGazeCoordinator resolvedGaze = ResolveGazeCoordinator();
                if (resolvedGaze != null && _hadEnabledGazeBeforeExit)
                {
                    resolvedGaze.enabled = true;
                }
            }
        }

        private void SetExitState(OrbitalVRExitState nextState, string statusMessage)
        {
            ExitState = nextState;
            LastStatusMessage = statusMessage ?? string.Empty;
            OnExitStateChanged?.Invoke(nextState);
            if (!string.IsNullOrEmpty(LastStatusMessage))
            {
                OnStatusMessageChanged?.Invoke(LastStatusMessage);
            }

            bool isBusyOrLeaving =
                nextState == OrbitalVRExitState.StoppingXR ||
                nextState == OrbitalVRExitState.WaitingForShutdownVerification ||
                nextState == OrbitalVRExitState.TransitioningToPreFlight;
            bool isError = nextState == OrbitalVRExitState.Failed;
            OnExitStatusChanged?.Invoke(isBusyOrLeaving, LastStatusMessage, isError);
        }

        private static bool IsSessionVerifiedStopped(IOrbitalXRSessionService session)
        {
            if (session == null)
            {
                return false;
            }

            if (session is OrbitalXRSessionManager concreteManager)
            {
                if (concreteManager.IsDuplicateInstance ||
                    concreteManager.IsStopPending ||
                    concreteManager.IsProcessingLifecycle)
                {
                    return false;
                }
            }

            return session.State == OrbitalXRSessionState.Uninitialized &&
                   !session.IsInitialized &&
                   !session.IsRunning &&
                   !session.IsTransitioning &&
                   !session.IsOwnedSessionActive &&
                   !session.IsQrScanPending &&
                   session.IsSafeToRetryStart;
        }

        private bool HasShutdownFailed(IOrbitalXRSessionService session)
        {
            if (session == null)
            {
                return true;
            }

            if (session.State == OrbitalXRSessionState.Failed)
            {
                return true;
            }

            if (session.State == OrbitalXRSessionState.Uninitialized && !IsSessionVerifiedStopped(session))
            {
                return true;
            }

            return false;
        }

        private static bool IsWaitingForQrDeferral(IOrbitalXRSessionService session)
        {
            if (session == null)
            {
                return false;
            }

            if (session.IsQrScanPending)
            {
                return true;
            }

            return session is OrbitalXRSessionManager concrete && concrete.IsStopPending;
        }

        private string ResolveUserShutdownError(IOrbitalXRSessionService session)
        {
            if (!string.IsNullOrEmpty(_observedSessionUserError))
            {
                return SanitizeVietnameseMessage(_observedSessionUserError, MsgShutdownFailed);
            }

            if (session != null && !string.IsNullOrEmpty(session.LastUserMessage))
            {
                return SanitizeVietnameseMessage(session.LastUserMessage, MsgShutdownFailed);
            }

            return MsgShutdownFailed;
        }

        private static string ResolveTechnicalError(IOrbitalXRSessionService session, string fallback)
        {
            if (session != null && !string.IsNullOrEmpty(session.LastTechnicalError))
            {
                return session.LastTechnicalError;
            }

            return fallback;
        }

        private static string SanitizeVietnameseMessage(string candidate, string fallback)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return fallback;
            }

            if (candidate.Contains("Exception") ||
                candidate.Contains("NullReference") ||
                candidate.Contains("at Assets/"))
            {
                return fallback;
            }

            return candidate;
        }

        private string ResolveTargetPreFlightScenePath()
        {
            return string.IsNullOrEmpty(targetPreFlightScenePath)
                ? PreFlightScenePath
                : targetPreFlightScenePath;
        }

        private static bool IsMainVRScene(string sceneName, string scenePath)
        {
            return string.Equals(sceneName, MainVRSceneName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(scenePath, MainVRScenePath, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPreFlightScene(string sceneName, string scenePath)
        {
            return string.Equals(sceneName, PreFlightSceneName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(scenePath, PreFlightScenePath, StringComparison.OrdinalIgnoreCase);
        }

        private void ResolveDependencies()
        {
            if (xrSessionManager == null || xrSessionManager.IsDuplicateInstance)
            {
                OrbitalXRSessionManager live = OrbitalXRSessionManager.Instance;
                if (live != null && !live.IsDuplicateInstance)
                {
                    xrSessionManager = live;
                }
            }

            if (inputRouter == null)
            {
                inputRouter = GetComponent<OrbitalInputRouter>();
                if (inputRouter == null)
                {
                    inputRouter = OrbitalInputRouter.ActiveInstance;
                }
            }

            if (inputContextDirector == null)
            {
                inputContextDirector = GetComponent<OrbitalInputContextDirector>();
            }

            if (gazeCoordinator == null)
            {
                gazeCoordinator = GetComponent<OrbitalGazeCoordinator>();
            }
        }

        private IOrbitalXRSessionService ResolveSessionService()
        {
            if (_injectedSessionService != null)
            {
                if (_injectedSessionService is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedSessionService = null;
                }
                else
                {
                    return _injectedSessionService;
                }
            }

            OrbitalXRSessionManager liveSingleton = OrbitalXRSessionManager.Instance;
            if (liveSingleton != null && !liveSingleton.IsDuplicateInstance)
            {
                xrSessionManager = liveSingleton;
                return xrSessionManager;
            }

            if (xrSessionManager == null || xrSessionManager.IsDuplicateInstance)
            {
                OrbitalXRSessionManager[] candidates = FindObjectsByType<OrbitalXRSessionManager>(FindObjectsSortMode.None);
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (candidates[i] != null && !candidates[i].IsDuplicateInstance)
                    {
                        xrSessionManager = candidates[i];
                        break;
                    }
                }
            }

            return xrSessionManager;
        }

        private IOrbitalInputContextController ResolveContextController()
        {
            if (_injectedContextController != null)
            {
                if (_injectedContextController is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedContextController = null;
                }
                else
                {
                    return _injectedContextController;
                }
            }

            if (inputContextDirector == null)
            {
                inputContextDirector = GetComponent<OrbitalInputContextDirector>();
            }

            return inputContextDirector;
        }

        private IOrbitalInputService ResolveInputService()
        {
            if (_injectedInputService != null)
            {
                if (_injectedInputService is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedInputService = null;
                }
                else
                {
                    return _injectedInputService;
                }
            }

            if (inputRouter == null)
            {
                inputRouter = GetComponent<OrbitalInputRouter>() ?? OrbitalInputRouter.ActiveInstance;
            }

            return inputRouter;
        }

        private OrbitalGazeCoordinator ResolveGazeCoordinator()
        {
            if (_injectedGazeCoordinator != null)
            {
                return _injectedGazeCoordinator;
            }

            if (gazeCoordinator == null)
            {
                gazeCoordinator = GetComponent<OrbitalGazeCoordinator>();
            }

            return gazeCoordinator;
        }

        private void EnsureSubscribedToSession(IOrbitalXRSessionService session)
        {
            if (session == null || ReferenceEquals(_subscribedSessionService, session))
            {
                return;
            }

            UnsubscribeFromSession();
            _subscribedSessionService = session;
            _subscribedSessionService.OnStateChanged += HandleSessionStateChanged;
            _subscribedSessionService.OnUserError += HandleSessionUserError;
        }

        private void UnsubscribeFromSession()
        {
            if (_subscribedSessionService == null)
            {
                return;
            }

            if (!(_subscribedSessionService is UnityEngine.Object unityObj && unityObj == null))
            {
                _subscribedSessionService.OnStateChanged -= HandleSessionStateChanged;
                _subscribedSessionService.OnUserError -= HandleSessionUserError;
            }

            _subscribedSessionService = null;
        }

        private void CleanupOnTeardown()
        {
            StopAllCoroutines();
            UnsubscribeFromSession();
            _isExecutingStopCall = false;
            _waitStartedTime = -1d;
            IsExitInProgress = false;
        }

        private double GetNow()
        {
            if (_timeProvider == null)
            {
                _timeProvider = DefaultTimeProvider;
            }

            return _timeProvider();
        }

        private static double DefaultTimeProvider() => Time.unscaledTimeAsDouble;

#if UNITY_EDITOR
        public void ConfigureForEditorTests(
            IOrbitalXRSessionService sessionService,
            IOrbitalExitSceneService sceneService = null,
            IOrbitalInputService inputService = null,
            IOrbitalInputContextController contextController = null,
            OrbitalGazeCoordinator gaze = null,
            string scenePath = null,
            Func<double> timeProvider = null,
            float shutdownTimeoutSeconds = 15f)
        {
            UnsubscribeFromSession();
            _injectedSessionService = sessionService;
            xrSessionManager = sessionService as OrbitalXRSessionManager;
            _sceneService = sceneService;
            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            _injectedContextController = contextController;
            inputContextDirector = contextController as OrbitalInputContextDirector;
            _injectedGazeCoordinator = gaze;
            gazeCoordinator = gaze;
            _timeProvider = timeProvider;
            shutdownVerificationTimeoutSeconds = shutdownTimeoutSeconds;

            if (!string.IsNullOrEmpty(scenePath))
            {
                targetPreFlightScenePath = scenePath;
            }

            ExitState = OrbitalVRExitState.Idle;
            IsExitInProgress = false;
            HasTriggeredPreFlightLoad = false;
            ExitRequestCount = 0;
            SceneLoadTriggerCount = 0;
            LastStatusMessage = string.Empty;
            LastTechnicalError = string.Empty;
            _waitStartedTime = -1d;
            _observedSessionUserError = string.Empty;
            _didSuspendContextForExit = false;
            _didSetDirectInputContextNone = false;
            _didDisableGazeForExit = false;
        }

        public void InvokeAwakeForEditModeTests() => Awake();
        public void InvokeUpdateForEditModeTests() => Update();
        public void InvokeOnDisableForEditModeTests() => OnDisable();
        public void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
