using System;
using System.Runtime.CompilerServices;
using ORBITAL.Input;
using UnityEngine;

[assembly: InternalsVisibleTo("ORBITAL.Tests.EditMode")]

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Minimal bridge contract allowing <see cref="OrbitalVRBridge"/> (inside ORBITAL.CardboardIntegration)
    /// to forward ToggleVR requests to the existing <c>VRProject.VRModeManager</c> in Assembly-CSharp
    /// without duplicating or bypassing Cardboard XR lifecycle ownership.
    /// </summary>
    public interface IVRModeToggleTarget
    {
        void ToggleCardboardVR();
    }

    /// <summary>
    /// Minimal session-state contract allowing <see cref="OrbitalVRBridge"/> to observe
    /// real Cardboard XR session activation/deactivation transitions
    /// without duplicating XR lifecycle ownership.
    /// </summary>
    public interface IVRSessionStateSource
    {
        bool IsCardboardActive { get; }
        event Action<bool> OnCardboardStateChanged;
    }

    /// <summary>
    /// Minimal Editor-only contract allowing <see cref="OrbitalVRBridge"/> to reset simulated head rotation
    /// via the existing <c>VRProject.EditorHeadSimulator</c> without adding Assembly-CSharp dependencies.
    /// </summary>
    public interface IEditorHeadRecenterTarget
    {
        void ResetHeadRotation();
    }

    /// <summary>
    /// Dedicated Cardboard integration bridge residing outside <c>ORBITAL.Runtime</c>.
    /// Forwards <see cref="OrbitalInputRouter.OnToggleVRRequested"/> to <c>VRModeManager</c>
    /// (which delegates to <see cref="OrbitalXRSessionManager"/>) and routes
    /// <see cref="OrbitalInputRouter.OnRecenterRequested"/> safely to <see cref="OrbitalXRSessionManager.RequestRecenter"/>
    /// (on Android/iOS when the Cardboard session is running) or <c>EditorHeadSimulator</c> (in Unity Editor).
    ///
    /// Lifecycle rules:
    /// - Never initializes, starts, stops, or deinitializes any XRLoader.
    /// - Never calls Cardboard APIs directly; delegates exclusively to <see cref="OrbitalXRSessionManager"/>.
    /// - Emits Vietnamese warnings if Cardboard is unavailable or not yet running.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalVRBridge : MonoBehaviour, IOrbitalXRSessionClient
    {
        private const string WarningMissingVRModeManager =
            "Không tìm thấy bộ điều khiển chế độ VR (VRModeManager) để chuyển đổi chế độ VR.";

        private const string WarningRecenterUnavailableOutsideVR =
            "Chỉ có thể căn chỉnh lại góc nhìn khi đang ở trong chế độ VR.";

        private const string WarningCardboardNotInitialized =
            "Chế độ VR Cardboard chưa được khởi tạo nên không thể căn chỉnh lại góc nhìn.";

        private const string WarningMissingEditorHeadSimulator =
            "Không tìm thấy bộ mô phỏng góc nhìn (EditorHeadSimulator) trong Unity Editor để căn chỉnh lại góc nhìn.";

        private const string WarningUnsupportedPlatform =
            "Thiết bị hiện tại chưa hỗ trợ căn chỉnh góc nhìn Google Cardboard.";

        [Header("Dependencies")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalXRSessionManager xrSessionManager;
        [SerializeField] private MonoBehaviour vrModeManager;
        [SerializeField] private MonoBehaviour editorHeadSimulator;
        [SerializeField] private MonoBehaviour contextController;

        [Header("Recenter Safety")]
        [SerializeField, Range(0f, 2f)] private float recenterCooldownSeconds = 0.25f;

        private IVRModeToggleTarget _toggleTarget;
        private IVRSessionStateSource _vrSessionSource;
        private IOrbitalXRSessionService _xrSessionService;
        private IOrbitalXRSessionService _registeredXRSessionService;
        private IEditorHeadRecenterTarget _editorHeadTarget;
        private IOrbitalInputContextController _contextController;
        private Func<double> _timeProvider;
        private bool _isSubscribed;
        private bool _isSubscribedToVRSession;
        private double _lastRecenterTime = double.NegativeInfinity;

        public string ClientName => nameof(OrbitalVRBridge);
        public bool IsSubscribed => _isSubscribed;
        public bool IsRegisteredWithXRSession => _registeredXRSessionService != null;
        public IOrbitalXRSessionService RegisteredXRSessionService => _registeredXRSessionService;
        public int ForwardedToggleVRCount { get; private set; }
        public int ForwardedRecenterCount { get; private set; }
        public string LastStatusMessage { get; private set; } = string.Empty;

        /// <summary>
        /// Raised with a Vietnamese user-facing warning message whenever a VR request cannot be fulfilled safely.
        /// </summary>
        public event Action<string> OnUserWarning;

        /// <summary>
        /// Read-only check verifying whether the centralized Cardboard XR session is running.
        /// Never mutates XR lifecycle state or queries XRGeneralSettings directly.
        /// </summary>
        public bool IsCardboardInitializedAndActive
        {
            get
            {
                IOrbitalXRSessionService service = ResolveXRSessionService();
                return service != null && service.IsRunning;
            }
        }

        private void Awake()
        {
            EnsureTimeProvider();
            ResolveDependencies();
        }

        private void OnEnable()
        {
            EnsureTimeProvider();
            ResolveDependencies();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        /// <summary>
        /// Explicitly injects dependencies for programmatic wiring or isolated unit tests.
        /// </summary>
        public void Configure(
            OrbitalInputRouter router,
            MonoBehaviour vrModeManagerComponent,
            MonoBehaviour editorHeadSimulatorComponent = null,
            Func<double> customTimeProvider = null,
            MonoBehaviour contextControllerComponent = null,
            IOrbitalXRSessionService xrSessionService = null)
        {
            Unsubscribe();

            if (customTimeProvider != null)
            {
                _timeProvider = customTimeProvider;
            }
            else
            {
                EnsureTimeProvider();
            }

            inputRouter = router;
            vrModeManager = vrModeManagerComponent;
            editorHeadSimulator = editorHeadSimulatorComponent;
            contextController = contextControllerComponent;
            _xrSessionService = xrSessionService;
            xrSessionManager = xrSessionService as OrbitalXRSessionManager;
            ResolveDependencies();

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void ResolveDependencies()
        {
            if (inputRouter == null)
            {
                inputRouter = GetComponent<OrbitalInputRouter>();
                if (inputRouter == null)
                {
                    inputRouter = OrbitalInputRouter.ActiveInstance;
                }
            }

            if (xrSessionManager == null)
            {
                xrSessionManager = OrbitalXRSessionManager.Instance;
            }

            if (_xrSessionService is UnityEngine.Object unitySessionObj && unitySessionObj == null)
            {
                _xrSessionService = null;
            }

            if (_xrSessionService == null && xrSessionManager != null)
            {
                _xrSessionService = xrSessionManager;
            }

            _toggleTarget = vrModeManager as IVRModeToggleTarget;
            _vrSessionSource = (vrModeManager as IVRSessionStateSource) ?? _xrSessionService;
            _editorHeadTarget = editorHeadSimulator as IEditorHeadRecenterTarget;

            if (contextController == null)
            {
                contextController = GetComponent<OrbitalInputContextDirector>() as MonoBehaviour;
            }

            _contextController = contextController as IOrbitalInputContextController;
        }

        private IOrbitalXRSessionService ResolveXRSessionService()
        {
            if (_xrSessionService is UnityEngine.Object unityObj && unityObj == null)
            {
                _xrSessionService = null;
            }

            if (_xrSessionService == null)
            {
                if (xrSessionManager == null)
                {
                    xrSessionManager = OrbitalXRSessionManager.Instance;
                }
                _xrSessionService = xrSessionManager;
            }

            return _xrSessionService;
        }

        private void Subscribe()
        {
            if (inputRouter != null && !_isSubscribed)
            {
                inputRouter.OnToggleVRRequested += HandleToggleVRRequested;
                inputRouter.OnRecenterRequested += HandleRecenterRequested;
                _isSubscribed = true;
            }

            IOrbitalXRSessionService sessionService = ResolveXRSessionService();
            if (sessionService != null && !ReferenceEquals(_registeredXRSessionService, sessionService))
            {
                UnregisterFromXRSession();
                _registeredXRSessionService = sessionService;
                _registeredXRSessionService.RegisterClient(this);
            }

            if (_vrSessionSource != null && !_isSubscribedToVRSession)
            {
                _vrSessionSource.OnCardboardStateChanged += HandleVRSessionStateChanged;
                _isSubscribedToVRSession = true;
                HandleVRSessionStateChanged(_vrSessionSource.IsCardboardActive);
            }
        }

        private void Unsubscribe()
        {
            if (_isSubscribed)
            {
                if (inputRouter != null)
                {
                    inputRouter.OnToggleVRRequested -= HandleToggleVRRequested;
                    inputRouter.OnRecenterRequested -= HandleRecenterRequested;
                }

                _isSubscribed = false;
            }

            UnregisterFromXRSession();

            if (_isSubscribedToVRSession)
            {
                if (_vrSessionSource != null)
                {
                    _vrSessionSource.OnCardboardStateChanged -= HandleVRSessionStateChanged;
                }

                _isSubscribedToVRSession = false;
            }
        }

        private void UnregisterFromXRSession()
        {
            if (_registeredXRSessionService != null)
            {
                if (!(_registeredXRSessionService is UnityEngine.Object unityObj && unityObj == null))
                {
                    _registeredXRSessionService.UnregisterClient(this);
                }

                _registeredXRSessionService = null;
            }
        }

        public void OnXRSessionRunningStateChanged(bool isCardboardActive)
        {
            // When vrModeManager is not forwarding VR state directly, propagate session state to context controller.
            if (vrModeManager == null)
            {
                HandleVRSessionStateChanged(isCardboardActive);
            }
        }

        private void HandleVRSessionStateChanged(bool isCardboardActive)
        {
            ResolveDependencies();
            _contextController?.NotifyVRSessionStateChanged(isCardboardActive);
        }

        private void HandleToggleVRRequested()
        {
            ResolveDependencies();

            if (_toggleTarget == null)
            {
                EmitWarning(WarningMissingVRModeManager);
                return;
            }

            // Delegate exclusively to VRModeManager.ToggleCardboardVR() (which forwards to OrbitalXRSessionManager)
            // so XR loader initialization and shutdown remain owned by a single authority.
            _toggleTarget.ToggleCardboardVR();
            ForwardedToggleVRCount++;
            LastStatusMessage = "Đã chuyển yêu cầu bật/tắt chế độ VR tới VRModeManager.";
        }

        private void HandleRecenterRequested()
        {
            if (inputRouter != null && inputRouter.CurrentContext != OrbitalInputContext.VR)
            {
                EmitWarning(WarningRecenterUnavailableOutsideVR);
                return;
            }

            double now = GetNow();
            if (recenterCooldownSeconds > 0f && (now - _lastRecenterTime) < recenterCooldownSeconds)
            {
                return;
            }

            ResolveDependencies();

#if UNITY_EDITOR
            if (_editorHeadTarget == null)
            {
                EmitWarning(WarningMissingEditorHeadSimulator);
                return;
            }

            _editorHeadTarget.ResetHeadRotation();
            _lastRecenterTime = now;
            ForwardedRecenterCount++;
            LastStatusMessage = "Đã đặt lại góc nhìn mô phỏng trong Unity Editor.";
#elif UNITY_ANDROID || UNITY_IOS
            IOrbitalXRSessionService sessionService = ResolveXRSessionService();
            if (sessionService == null || !sessionService.IsRunning)
            {
                EmitWarning(WarningCardboardNotInitialized);
                return;
            }

            if (!sessionService.RequestRecenter())
            {
                EmitWarning(string.IsNullOrEmpty(sessionService.LastUserMessage)
                    ? WarningCardboardNotInitialized
                    : sessionService.LastUserMessage);
                return;
            }

            _lastRecenterTime = now;
            ForwardedRecenterCount++;
            LastStatusMessage = "Đã căn chỉnh lại góc nhìn Google Cardboard.";
#else
            EmitWarning(WarningUnsupportedPlatform);
#endif
        }

        private void EmitWarning(string vietnameseMessage)
        {
            LastStatusMessage = vietnameseMessage;
            Debug.LogWarning($"[OrbitalVRBridge] {vietnameseMessage}", this);
            OnUserWarning?.Invoke(vietnameseMessage);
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

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
