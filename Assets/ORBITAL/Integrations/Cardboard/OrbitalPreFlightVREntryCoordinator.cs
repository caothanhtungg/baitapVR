using System;
using ORBITAL.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Minimal injectable scene-transition contract allowing deterministic EditMode tests
    /// without loading scenes while running real asynchronous <see cref="SceneManager"/> transitions at runtime.
    /// </summary>
    public interface IOrbitalSceneTransitionService
    {
        bool IsLoadingScene { get; }
        bool LoadScene(string scenePathOrName);
    }

    internal sealed class UnitySceneTransitionService : IOrbitalSceneTransitionService
    {
        private bool _isLoadingScene;

        public bool IsLoadingScene => _isLoadingScene;

        public bool LoadScene(string scenePathOrName)
        {
            if (_isLoadingScene || string.IsNullOrEmpty(scenePathOrName))
            {
                return false;
            }

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(scenePathOrName, LoadSceneMode.Single);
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
    /// Connects the Pre-flight Home <c>VÀO CHẾ ĐỘ VR</c> trigger in <c>PreFlightScene</c>
    /// strictly to the centralized <see cref="OrbitalXRSessionManager"/> lifecycle and
    /// transitions to <c>MainVRScene.unity</c> ONLY after XR reaches <see cref="OrbitalXRSessionState.Running"/>
    /// (with zero pending QR scans).
    ///
    /// Guarantees:
    /// - Never calls Google Cardboard or Unity XR Management APIs directly.
    /// - Never creates a duplicate <see cref="OrbitalXRSessionManager"/>, camera, EventSystem, or router.
    /// - Keeps PreFlightScene in 2D during <c>Initializing</c> and <c>ConfiguringViewer</c> (including QR pause/resume).
    /// - Keeps user safely in PreFlightScene on any failure and re-enables retry only when <c>IsSafeToRetryStart</c> is true.
    /// - Unsubscribes cleanly from session events on disable/destroy to prevent duplicate delegates across scene reloads.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalPreFlightVREntryCoordinator : MonoBehaviour, IOrbitalPreFlightVREntryHandler
    {
        public const string MainVRScenePath = "Assets/Scenes/KhongGianVR.unity";
        public const string MainVRSceneName = "KhongGianVR";

        private const string MsgIdleHint =
            "Chọn VÀO CHẾ ĐỘ VR để bắt đầu chuẩn bị kính Cardboard.";
        private const string MsgPreparingVR =
            "Đang chuẩn bị kính VR...";
        private const string MsgStartingSubsystems =
            "Đã chuẩn bị kính VR. Đang khởi động chế độ VR...";
        private const string MsgEnteringMainVRScene =
            "Đã chuẩn bị kính VR. Đang mở không gian VR...";
        private const string MsgMissingSessionManager =
            "Không tìm thấy bộ quản lý kính VR. Vui lòng khởi động lại ứng dụng.";
        private const string MsgStartupCancelled =
            "Đã hủy quá trình vào chế độ VR. Bạn có thể chọn lại cấu hình hoặc thử lại.";
        private const string MsgRetryableFailureFallback =
            "Không thể khởi tạo kính VR. Vui lòng kiểm tra cấu hình kính hoặc thử lại.";
        private const string MsgUnrecoverableRetryLimit =
            "Không thể dọn dẹp an toàn trình nạp VR trước đó để thử lại. Vui lòng khởi động lại ứng dụng.";
        private const string MsgSceneLoadFailed =
            "Không thể mở không gian VR chính trong cấu hình hiện tại.";

        [Header("XR Session & Scene Target")]
        [SerializeField] private OrbitalXRSessionManager xrSessionManager;
        [SerializeField] private string targetVRScenePath = MainVRScenePath;

        private IOrbitalXRSessionService _injectedSessionService;
        private IOrbitalXRSessionService _subscribedSessionService;
        private IOrbitalSceneTransitionService _sceneTransitionService;
        private bool _isVREntryInProgress;
        private bool _hasTriggeredSceneLoad;

        public bool IsVREntryInProgress => _isVREntryInProgress;
        public bool IsRetryAllowed { get; private set; } = true;
        public bool HasEnteredMainVRScene => _hasTriggeredSceneLoad;
        public int VREntryRequestCount { get; private set; }
        public int SceneLoadTriggerCount { get; private set; }
        public string CurrentStatusMessage { get; private set; } = MsgIdleHint;
        public OrbitalPreFlightStatusTone CurrentStatusTone { get; private set; } = OrbitalPreFlightStatusTone.Neutral;
        public bool IsSubscribedToSession => _subscribedSessionService != null;

        public event Action<bool, string, OrbitalPreFlightStatusTone> OnVREntryStatusChanged;

        private IOrbitalSceneTransitionService SceneTransitionService =>
            _sceneTransitionService ?? (_sceneTransitionService = new UnitySceneTransitionService());

        private void Awake()
        {
            ResolveSessionService();
        }

        private void OnEnable()
        {
            IOrbitalXRSessionService session = ResolveSessionService();
            EnsureSubscribedToSession(session);
            SynchronizeInitialState();
        }

        private void OnDisable()
        {
            UnsubscribeFromSession();
            _isVREntryInProgress = false;
        }

        private void OnDestroy()
        {
            UnsubscribeFromSession();
            _isVREntryInProgress = false;
            OnVREntryStatusChanged = null;
        }

        /// <summary>
        /// Explicitly initiates VR entry via <see cref="OrbitalXRSessionManager.RequestStartSession"/>.
        /// Subscribes to session state events strictly before requesting initialization and rejects
        /// duplicate/re-entrant attempts while an entry or scene load is already active.
        /// </summary>
        public bool RequestEnterVR()
        {
            if (!enabled || !gameObject.activeInHierarchy)
            {
                return false;
            }

            if (_isVREntryInProgress || _hasTriggeredSceneLoad)
            {
                return false;
            }

            IOrbitalXRSessionService session = ResolveSessionService();
            if (session == null)
            {
                IsRetryAllowed = false;
                SetStatus(MsgMissingSessionManager, OrbitalPreFlightStatusTone.Error);
                return false;
            }

            if (session.IsTransitioning || session.IsQrScanPending)
            {
                return false;
            }

            if (session.State == OrbitalXRSessionState.Running && session.IsRunning)
            {
                EnsureSubscribedToSession(session);
                VREntryRequestCount++;
                return TriggerMainVRSceneLoadOnce();
            }

            if (!session.IsSafeToRetryStart)
            {
                IsRetryAllowed = false;
                SetStatus(
                    SanitizeUserMessage(session.LastUserMessage, MsgUnrecoverableRetryLimit),
                    OrbitalPreFlightStatusTone.Error);
                return false;
            }

            // Subscribe strictly BEFORE invoking RequestStartSession so even synchronous transitions
            // (or immediate pre-yield failures) are observed deterministically.
            EnsureSubscribedToSession(session);

            VREntryRequestCount++;
            _isVREntryInProgress = true;
            IsRetryAllowed = false;
            SetStatus(MsgPreparingVR, OrbitalPreFlightStatusTone.InProgress);

            bool accepted = session.RequestStartSession();
            if (!accepted)
            {
                HandleImmediateNonTransitioningResult(session);
                return session.IsRunning || session.IsTransitioning;
            }

            SynchronizePostRequestState(session);
            return true;
        }

        private void HandleSessionStateChanged(OrbitalXRSessionState previous, OrbitalXRSessionState next)
        {
            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();

            switch (next)
            {
                case OrbitalXRSessionState.Initializing:
                case OrbitalXRSessionState.Initialized:
                case OrbitalXRSessionState.ConfiguringViewer:
                    // Stay strictly in 2D PreFlightScene; never load MainVRScene yet.
                    break;

                case OrbitalXRSessionState.Starting:
                    if (_isVREntryInProgress)
                    {
                        SetStatus(MsgStartingSubsystems, OrbitalPreFlightStatusTone.InProgress);
                    }
                    break;

                case OrbitalXRSessionState.Running:
                    if (_isVREntryInProgress && !_hasTriggeredSceneLoad &&
                        session != null && session.IsRunning && !session.IsQrScanPending)
                    {
                        TriggerMainVRSceneLoadOnce();
                    }
                    break;

                case OrbitalXRSessionState.Failed:
                    if (_isVREntryInProgress)
                    {
                        _isVREntryInProgress = false;
                        bool safeToRetry = session != null && session.IsSafeToRetryStart;
                        IsRetryAllowed = safeToRetry;
                        string fallback = safeToRetry ? MsgRetryableFailureFallback : MsgUnrecoverableRetryLimit;
                        string userMessage = SanitizeUserMessage(session?.LastUserMessage, fallback);
                        SetStatus(userMessage, OrbitalPreFlightStatusTone.Error);
                    }
                    break;

                case OrbitalXRSessionState.Uninitialized:
                    if (_isVREntryInProgress && !_hasTriggeredSceneLoad)
                    {
                        _isVREntryInProgress = false;
                        bool safeToRetry = session == null || session.IsSafeToRetryStart;
                        IsRetryAllowed = safeToRetry;
                        string userMessage = session != null && !string.IsNullOrEmpty(session.LastUserMessage)
                            ? SanitizeUserMessage(session.LastUserMessage, MsgStartupCancelled)
                            : MsgStartupCancelled;
                        SetStatus(userMessage, safeToRetry ? OrbitalPreFlightStatusTone.Warning : OrbitalPreFlightStatusTone.Error);
                    }
                    break;
            }
        }

        private void HandleSessionStatusMessageChanged(string vietnameseMessage)
        {
            if (!_isVREntryInProgress || _hasTriggeredSceneLoad || string.IsNullOrEmpty(vietnameseMessage))
            {
                return;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            OrbitalPreFlightStatusTone tone = session != null && session.State == OrbitalXRSessionState.Failed
                ? OrbitalPreFlightStatusTone.Error
                : OrbitalPreFlightStatusTone.InProgress;

            SetStatus(SanitizeUserMessage(vietnameseMessage, CurrentStatusMessage), tone);
        }

        private void HandleSessionUserError(string vietnameseError)
        {
            if (_hasTriggeredSceneLoad)
            {
                return;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            bool safeToRetry = session == null || session.IsSafeToRetryStart;
            _isVREntryInProgress = false;
            IsRetryAllowed = safeToRetry;
            string fallback = safeToRetry ? MsgRetryableFailureFallback : MsgUnrecoverableRetryLimit;
            SetStatus(SanitizeUserMessage(vietnameseError, fallback), OrbitalPreFlightStatusTone.Error);
        }

        private void HandleImmediateNonTransitioningResult(IOrbitalXRSessionService session)
        {
            if (_hasTriggeredSceneLoad)
            {
                return;
            }

            if (session.IsRunning && !session.IsQrScanPending)
            {
                TriggerMainVRSceneLoadOnce();
                return;
            }

            if (session.IsTransitioning)
            {
                return;
            }

            _isVREntryInProgress = false;
            bool safeToRetry = session.IsSafeToRetryStart;
            IsRetryAllowed = safeToRetry;
            OrbitalPreFlightStatusTone tone = session.State == OrbitalXRSessionState.Failed || !safeToRetry
                ? OrbitalPreFlightStatusTone.Error
                : OrbitalPreFlightStatusTone.Warning;
            string fallback = safeToRetry ? MsgRetryableFailureFallback : MsgUnrecoverableRetryLimit;
            SetStatus(SanitizeUserMessage(session.LastUserMessage, fallback), tone);
        }

        private void SynchronizePostRequestState(IOrbitalXRSessionService session)
        {
            if (session == null || _hasTriggeredSceneLoad)
            {
                return;
            }

            if (session.State == OrbitalXRSessionState.Running && session.IsRunning && !session.IsQrScanPending)
            {
                TriggerMainVRSceneLoadOnce();
            }
            else if (session.State == OrbitalXRSessionState.Failed)
            {
                HandleImmediateNonTransitioningResult(session);
            }
        }

        private void SynchronizeInitialState()
        {
            IOrbitalXRSessionService session = ResolveSessionService();
            _isVREntryInProgress = false;
            _hasTriggeredSceneLoad = false;
            IsRetryAllowed = session == null || session.IsSafeToRetryStart;
            SetStatus(MsgIdleHint, OrbitalPreFlightStatusTone.Neutral);
        }

        private bool TriggerMainVRSceneLoadOnce()
        {
            if (_hasTriggeredSceneLoad)
            {
                return false;
            }

            IOrbitalXRSessionService session = _subscribedSessionService ?? ResolveSessionService();
            if (session == null || session.State != OrbitalXRSessionState.Running || !session.IsRunning || session.IsQrScanPending)
            {
                return false;
            }

            _isVREntryInProgress = false;
            IsRetryAllowed = false;
            _hasTriggeredSceneLoad = true;
            SetStatus(MsgEnteringMainVRScene, OrbitalPreFlightStatusTone.Success);

            string sceneTarget = string.IsNullOrEmpty(targetVRScenePath) ? MainVRScenePath : targetVRScenePath;
            bool loadStarted = SceneTransitionService.LoadScene(sceneTarget);
            if (!loadStarted)
            {
                _hasTriggeredSceneLoad = false;
                IsRetryAllowed = session.IsSafeToRetryStart;
                SetStatus(MsgSceneLoadFailed, OrbitalPreFlightStatusTone.Error);
                return false;
            }

            SceneLoadTriggerCount++;
            return true;
        }

        private void SetStatus(string message, OrbitalPreFlightStatusTone tone)
        {
            CurrentStatusMessage = message ?? string.Empty;
            CurrentStatusTone = tone;
            OnVREntryStatusChanged?.Invoke(_isVREntryInProgress, CurrentStatusMessage, CurrentStatusTone);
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
            if (Application.isPlaying && liveSingleton != null && !liveSingleton.IsDuplicateInstance)
            {
                xrSessionManager = liveSingleton;
                return xrSessionManager;
            }

            if (xrSessionManager == null || xrSessionManager.IsDuplicateInstance)
            {
                xrSessionManager = liveSingleton != null && !liveSingleton.IsDuplicateInstance
                    ? liveSingleton
                    : null;

                if (xrSessionManager == null)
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
            }

            return xrSessionManager;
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
            _subscribedSessionService.OnStatusMessageChanged += HandleSessionStatusMessageChanged;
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
                _subscribedSessionService.OnStatusMessageChanged -= HandleSessionStatusMessageChanged;
                _subscribedSessionService.OnUserError -= HandleSessionUserError;
            }

            _subscribedSessionService = null;
        }

        private static string SanitizeUserMessage(string candidate, string fallback)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return fallback;
            }

            // Never leak raw English exception identifiers or stack traces directly to users.
            if (candidate.Contains("Exception") ||
                candidate.Contains("NullReference") ||
                candidate.Contains("at Assets/"))
            {
                return fallback;
            }

            return candidate;
        }

#if UNITY_EDITOR
        public void ConfigureForEditorTests(
            IOrbitalXRSessionService sessionService,
            IOrbitalSceneTransitionService sceneTransitionService = null,
            string scenePath = null)
        {
            UnsubscribeFromSession();
            _injectedSessionService = sessionService;
            xrSessionManager = sessionService as OrbitalXRSessionManager;
            _sceneTransitionService = sceneTransitionService;
            if (!string.IsNullOrEmpty(scenePath))
            {
                targetVRScenePath = scenePath;
            }

            _isVREntryInProgress = false;
            _hasTriggeredSceneLoad = false;
            IsRetryAllowed = sessionService == null || sessionService.IsSafeToRetryStart;
            CurrentStatusMessage = MsgIdleHint;
            CurrentStatusTone = OrbitalPreFlightStatusTone.Neutral;

            if (enabled && gameObject.activeInHierarchy)
            {
                EnsureSubscribedToSession(ResolveSessionService());
                SetStatus(MsgIdleHint, OrbitalPreFlightStatusTone.Neutral);
            }
        }

        public void ResetCoordinatorStateForEditorTests()
        {
            _injectedSessionService = null;
            xrSessionManager = OrbitalXRSessionManager.Instance;
            _sceneTransitionService = null;
            targetVRScenePath = MainVRScenePath;
            _isVREntryInProgress = false;
            _hasTriggeredSceneLoad = false;
            IsRetryAllowed = true;
            VREntryRequestCount = 0;
            SceneLoadTriggerCount = 0;
            EnsureSubscribedToSession(ResolveSessionService());
            SetStatus(MsgIdleHint, OrbitalPreFlightStatusTone.Neutral);
        }

        internal void SetSerializedSessionForEditModeTests(
            OrbitalXRSessionManager manager,
            IOrbitalSceneTransitionService sceneTransitionService = null)
        {
            UnsubscribeFromSession();
            _injectedSessionService = null;
            xrSessionManager = manager;
            _sceneTransitionService = sceneTransitionService;
            EnsureSubscribedToSession(ResolveSessionService());
        }

        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
