using System;
using ORBITAL.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.Gaze
{
    /// <summary>
    /// Outcome status for a single gaze Dwell activation attempt performed by <see cref="OrbitalGazeCoordinator"/>.
    /// </summary>
    public enum OrbitalGazeActivationStatus
    {
        None = 0,
        Succeeded = 1,
        BlockedByContext = 2,
        MissingEventSystem = 3,
        TargetUnavailable = 4,
        HandlerRejected = 5,
        ExceptionThrown = 6,
        ReentrantBlocked = 7
    }

    /// <summary>
    /// Immutable diagnostic result produced whenever <see cref="OrbitalGazeCoordinator"/> processes a Dwell activation.
    /// </summary>
    public readonly struct OrbitalGazeActivationResult
    {
        public static OrbitalGazeActivationResult None => default;

        public OrbitalGazeTarget Target { get; }
        public OrbitalGazeActivationStatus Status { get; }
        public string FailureReason { get; }
        public bool Succeeded => Status == OrbitalGazeActivationStatus.Succeeded;

        public OrbitalGazeActivationResult(
            OrbitalGazeTarget target,
            OrbitalGazeActivationStatus status,
            string failureReason = null)
        {
            Target = target;
            Status = status;
            FailureReason = failureReason ?? string.Empty;
        }
    }

    /// <summary>
    /// Minimal target-detection and reticle-feedback contract consumed by <see cref="OrbitalGazeCoordinator"/>.
    /// Allows runtime wiring to <see cref="OrbitalGazeTargetDetector"/> (via internal adapter without modifying it)
    /// as well as deterministic test doubles in EditMode tests.
    /// </summary>
    public interface IOrbitalGazeTargetSource
    {
        OrbitalDetectedGazeTarget CurrentDetection { get; }
        event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
        event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

        void SetDwellProgress(float normalizedProgress);
        void SetDwellSuppressedFeedback(bool isSuppressed);
        void SetReticleVisible(bool visible);
    }

    /// <summary>
    /// Coordinates <see cref="IOrbitalInputService"/> (<see cref="OrbitalInputRouter"/>),
    /// <see cref="OrbitalGazeTargetDetector"/>, and <see cref="OrbitalDwellController"/> to deliver
    /// context-aware, suppression-safe, non-duplicating gaze Dwell activation.
    ///
    /// Strict responsibility rules:
    /// - Never implements a second dwell timer or a competing suppression timer.
    /// - Never invokes direct Button click callbacks or manipulates EventSystem selection.
    /// - Routes UI Dwell activation exclusively via <see cref="ExecuteEvents.submitHandler"/> with valid <see cref="BaseEventData"/>.
    /// - Routes Gameplay3D Dwell activation exclusively via <see cref="IOrbitalGazeInteractable.OnGazeActivate"/>.
    /// - Physical UI navigation/submit stays owned by Unity's InputSystemUIInputModule.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalGazeCoordinator : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalGazeTargetDetector targetDetector;
        [SerializeField] private EventSystem targetEventSystem;

        [Header("Dwell Configuration")]
        [SerializeField] private bool syncDwellDurationFromInputService = true;
        [SerializeField, Range(0.5f, 5.0f)] private float fallbackDwellDurationSeconds = OrbitalDwellConfig.DefaultDwellDurationSeconds;
        [SerializeField, Min(0f)] private float latchDisengagementSeconds = OrbitalDwellConfig.DefaultLatchDisengagementSeconds;
        [SerializeField] private bool releaseLatchOnDifferentTarget = true;
        [SerializeField] private OrbitalVRDwellPolicy vrContextPolicy = OrbitalVRDwellPolicy.None;

        private IOrbitalInputService _inputService;
        private IOrbitalGazeTargetSource _targetSource;
        private OrbitalDwellController _dwellController;
        private OrbitalDetectedGazeTarget _latestDetection;
        private OrbitalGazeActivationResult _lastActivationResult;

        private bool _isSubscribedToInput;
        private bool _isSubscribedToTargetSource;
        private bool _isActivating;
        private bool _isActiveLifecycle;
        private int _activeHoveredGameplayTargetId;
        private IOrbitalGazeInteractable _activeHoveredGameplayInteractable;

        public IOrbitalInputService InputService => _inputService;
        public OrbitalGazeTargetDetector TargetDetector => targetDetector;
        public EventSystem TargetEventSystem => targetEventSystem;
        public OrbitalDwellController DwellController => _dwellController;
        public OrbitalDetectedGazeTarget CurrentDetection => _latestDetection;
        public OrbitalGazeTarget CurrentTarget => _dwellController != null ? _dwellController.CurrentTarget : OrbitalGazeTarget.None;
        public float CurrentProgress => _dwellController != null ? _dwellController.NormalizedProgress : 0f;
        public bool HasTriggeredThisHover => _dwellController != null && _dwellController.HasTriggeredThisHover;
        public bool IsSubscribedToInput => _isSubscribedToInput;
        public bool IsSubscribedToTargetSource => _isSubscribedToTargetSource;
        public bool IsReady => _inputService != null && _targetSource != null && _dwellController != null;
        public bool HasHoveredGameplayTarget =>
            _activeHoveredGameplayTargetId != 0 && !IsNullOrDestroyed(_activeHoveredGameplayInteractable);
        public OrbitalGazeActivationResult LastActivationResult => _lastActivationResult;

        /// <summary>
        /// Raised after every Dwell activation attempt (both succeeded and failed) for diagnostics and testing.
        /// </summary>
        public event Action<OrbitalGazeActivationResult> OnActivationAttempted;

        private void Awake()
        {
            EnsureDwellController();
            ResolveSerializedDependencies();
        }

        private void OnEnable()
        {
            _isActiveLifecycle = true;
            EnsureDwellController();
            ResolveSerializedDependencies();
            SubscribeAll();
            SyncAllFromDependencies();
        }

        private void OnDisable()
        {
            _isActiveLifecycle = false;
            UnsubscribeAll();
            ResetTransientState();
        }

        private void OnDestroy()
        {
            _isActiveLifecycle = false;
            UnsubscribeAll();
            ResetTransientState();
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>
        /// Explicitly wires serialized scene components for runtime or test initialization.
        /// </summary>
        public void Configure(
            OrbitalInputRouter router,
            OrbitalGazeTargetDetector detector,
            EventSystem eventSystem = null,
            OrbitalDwellConfig? dwellConfig = null,
            bool? syncDurationFromInput = null)
        {
            inputRouter = router;
            targetDetector = detector;

            IOrbitalGazeTargetSource source = detector != null ? new DetectorTargetSourceAdapter(detector) : null;
            Configure((IOrbitalInputService)router, source, eventSystem, dwellConfig, syncDurationFromInput);
        }

        /// <summary>
        /// Explicitly wires abstract input and target-source contracts (ideal for EditMode fakes/test doubles).
        /// Safely unsubscribes previous dependencies before attaching new ones.
        /// </summary>
        public void Configure(
            IOrbitalInputService inputService,
            IOrbitalGazeTargetSource targetSource,
            EventSystem eventSystem = null,
            OrbitalDwellConfig? dwellConfig = null,
            bool? syncDurationFromInput = null)
        {
            _isActiveLifecycle = false;
            UnsubscribeAll();
            ResetTransientState();

            _inputService = inputService;
            _targetSource = targetSource;
            targetEventSystem = eventSystem;

            if (syncDurationFromInput.HasValue)
            {
                syncDwellDurationFromInputService = syncDurationFromInput.Value;
            }

            if (dwellConfig.HasValue)
            {
                OrbitalDwellConfig cfg = dwellConfig.Value;
                fallbackDwellDurationSeconds = cfg.DwellDurationSeconds;
                latchDisengagementSeconds = cfg.LatchDisengagementSeconds;
                releaseLatchOnDifferentTarget = cfg.ReleaseLatchOnDifferentTarget;
                vrContextPolicy = cfg.VRContextPolicy;
                _dwellController = new OrbitalDwellController(cfg);
            }
            else
            {
                _dwellController = CreateDwellControllerFromSerializedSettings();
            }

            if (isActiveAndEnabled)
            {
                _isActiveLifecycle = true;
                SubscribeAll();
                SyncAllFromDependencies();
            }
        }

        /// <summary>
        /// Advances coordinator synchronization and delegates dwell timing to <see cref="OrbitalDwellController"/>.
        /// Called automatically from <see cref="Update"/> using <see cref="Time.deltaTime"/> and callable directly
        /// in EditMode tests for deterministic frame stepping.
        /// </summary>
        public OrbitalDwellUpdateResult Tick(float deltaTimeSeconds)
        {
            if (_dwellController == null)
            {
                EnsureDwellController();
            }

            if (_inputService == null || _targetSource == null || _dwellController == null)
            {
                _targetSource?.SetDwellProgress(0f);
                return default;
            }

            // Defend against Unity-destroyed serialized references while keeping interface doubles intact.
            if (IsDestroyedUnityObject(_inputService) || IsDestroyedUnityObject(_targetSource))
            {
                UnsubscribeAll();
                _inputService = IsDestroyedUnityObject(_inputService) ? null : _inputService;
                _targetSource = IsDestroyedUnityObject(_targetSource) ? null : _targetSource;
                ResetTransientState();
                return default;
            }

            OrbitalInputContext currentContext = _inputService.CurrentContext;
            bool isDwellEnabled = _inputService.IsGazeDwellEnabled;
            // Reading IsGazeDwellSuppressed evaluates OrbitalInputRouter's zero-polling timestamp expiry.
            bool isSuppressed = _inputService.IsGazeDwellSuppressed;

            _dwellController.SetContext(currentContext);
            _dwellController.SetDwellEnabled(isDwellEnabled);
            _dwellController.SetSuppressed(isSuppressed);

            if (syncDwellDurationFromInputService)
            {
                float serviceDuration = _inputService.GazeDwellDuration;
                if (!float.IsNaN(serviceDuration) &&
                    !float.IsInfinity(serviceDuration) &&
                    serviceDuration > 0f &&
                    Mathf.Abs(_dwellController.DwellDurationSeconds - serviceDuration) > 0.0001f)
                {
                    _dwellController.SetDwellDuration(serviceDuration);
                }
            }

            // Keep latest detection synced defensively (never triggers activation directly).
            OrbitalDetectedGazeTarget currentSourceDetection = _targetSource.CurrentDetection;
            if (currentSourceDetection.Target != _latestDetection.Target)
            {
                _latestDetection = currentSourceDetection;
                _dwellController.SetTarget(currentSourceDetection.Target);
            }
            else
            {
                _latestDetection = currentSourceDetection;
            }

            SyncGameplayHoverState();

            // Suppression clears visual dwell progress without hiding the reticle or blocking target detection.
            _targetSource.SetDwellSuppressedFeedback(isSuppressed);

            OrbitalDwellUpdateResult dwellResult = _dwellController.Update(deltaTimeSeconds);

            // Present progress externally; clear ring immediately upon completion so reticle never stalls at 100%.
            _targetSource.SetDwellProgress(dwellResult.Activated ? 0f : dwellResult.Progress);

            if (dwellResult.Activated)
            {
                OrbitalGazeActivationResult activationResult =
                    TryExecuteActivation(dwellResult.ActivatedTarget, currentContext);

                _lastActivationResult = activationResult;

                if (!activationResult.Succeeded)
                {
                    RecoverFromFailedActivation(currentContext, isDwellEnabled, isSuppressed);
                }

                OnActivationAttempted?.Invoke(activationResult);
            }

            return dwellResult;
        }

        private void EnsureDwellController()
        {
            if (_dwellController == null)
            {
                _dwellController = CreateDwellControllerFromSerializedSettings();
            }
        }

        private OrbitalDwellController CreateDwellControllerFromSerializedSettings()
        {
            float safeDuration = (!float.IsNaN(fallbackDwellDurationSeconds) &&
                                  !float.IsInfinity(fallbackDwellDurationSeconds) &&
                                  fallbackDwellDurationSeconds > 0f)
                ? fallbackDwellDurationSeconds
                : OrbitalDwellConfig.DefaultDwellDurationSeconds;

            float safeDisengage = (!float.IsNaN(latchDisengagementSeconds) &&
                                   !float.IsInfinity(latchDisengagementSeconds) &&
                                   latchDisengagementSeconds >= 0f)
                ? latchDisengagementSeconds
                : OrbitalDwellConfig.DefaultLatchDisengagementSeconds;

            var config = new OrbitalDwellConfig(
                safeDuration,
                safeDisengage,
                releaseLatchOnDifferentTarget,
                vrContextPolicy);

            return new OrbitalDwellController(config);
        }

        private void ResolveSerializedDependencies()
        {
            if (_inputService == null)
            {
                if (inputRouter == null)
                {
                    inputRouter = GetComponent<OrbitalInputRouter>();
                    if (inputRouter == null)
                    {
                        inputRouter = OrbitalInputRouter.ActiveInstance;
                    }
                }

                if (inputRouter != null)
                {
                    _inputService = inputRouter;
                }
            }

            if (_targetSource == null)
            {
                if (targetDetector == null)
                {
                    targetDetector = GetComponent<OrbitalGazeTargetDetector>();
                }

                if (targetDetector != null)
                {
                    _targetSource = new DetectorTargetSourceAdapter(targetDetector);
                }
            }

            if (targetEventSystem == null)
            {
                targetEventSystem = EventSystem.current;
            }
        }

        private void SubscribeAll()
        {
            if (_inputService != null && !IsDestroyedUnityObject(_inputService) && !_isSubscribedToInput)
            {
                _inputService.OnContextChanged += HandleContextChanged;
                _inputService.OnGazeDwellSuppressionChanged += HandleSuppressionChanged;
                _inputService.OnUISubmit += HandlePhysicalUISubmit;
                _inputService.OnGameplayInteract += HandlePhysicalGameplayInteract;
                _isSubscribedToInput = true;
            }

            if (_targetSource != null && !IsDestroyedUnityObject(_targetSource) && !_isSubscribedToTargetSource)
            {
                _targetSource.OnTargetChanged += HandleTargetChanged;
                _targetSource.OnTargetUpdated += HandleTargetUpdated;
                _isSubscribedToTargetSource = true;
            }
        }

        private void UnsubscribeAll()
        {
            if (_isSubscribedToInput)
            {
                if (_inputService != null && !IsDestroyedUnityObject(_inputService))
                {
                    _inputService.OnContextChanged -= HandleContextChanged;
                    _inputService.OnGazeDwellSuppressionChanged -= HandleSuppressionChanged;
                    _inputService.OnUISubmit -= HandlePhysicalUISubmit;
                    _inputService.OnGameplayInteract -= HandlePhysicalGameplayInteract;
                }
                _isSubscribedToInput = false;
            }

            if (_isSubscribedToTargetSource)
            {
                if (_targetSource != null && !IsDestroyedUnityObject(_targetSource))
                {
                    _targetSource.OnTargetChanged -= HandleTargetChanged;
                    _targetSource.OnTargetUpdated -= HandleTargetUpdated;
                }
                _isSubscribedToTargetSource = false;
            }
        }

        private void SyncAllFromDependencies()
        {
            if (_dwellController == null)
            {
                return;
            }

            if (_inputService != null && !IsDestroyedUnityObject(_inputService))
            {
                _dwellController.SetContext(_inputService.CurrentContext);
                _dwellController.SetDwellEnabled(_inputService.IsGazeDwellEnabled);

                bool suppressed = _inputService.IsGazeDwellSuppressed;
                _dwellController.SetSuppressed(suppressed);

                if (syncDwellDurationFromInputService)
                {
                    float serviceDuration = _inputService.GazeDwellDuration;
                    if (!float.IsNaN(serviceDuration) && !float.IsInfinity(serviceDuration) && serviceDuration > 0f)
                    {
                        _dwellController.SetDwellDuration(serviceDuration);
                    }
                }

                if (_targetSource != null && !IsDestroyedUnityObject(_targetSource))
                {
                    _targetSource.SetDwellSuppressedFeedback(suppressed);
                }
            }

            if (_targetSource != null && !IsDestroyedUnityObject(_targetSource))
            {
                _latestDetection = _targetSource.CurrentDetection;
                _dwellController.SetTarget(_latestDetection.Target);
                _targetSource.SetDwellProgress(_dwellController.NormalizedProgress);
            }

            SyncGameplayHoverState();
        }

        private void ResetTransientState()
        {
            ExitActiveHoveredGameplayTarget();
            _isActivating = false;
            _latestDetection = OrbitalDetectedGazeTarget.None;
            _dwellController?.Reset();

            if (_targetSource != null && !IsDestroyedUnityObject(_targetSource))
            {
                _targetSource.SetDwellSuppressedFeedback(false);
                _targetSource.SetDwellProgress(0f);
            }
        }

        /// <summary>
        /// Clears pending Dwell progress, active target tracking, re-entry latch,
        /// and hovered Gameplay interactable state prior to VR exit / scene transitions.
        /// </summary>
        public void ResetTransientStateForExit()
        {
            ResetTransientState();
        }

        // ---------------- Event Handlers ----------------

        private void HandleTargetChanged(OrbitalDetectedGazeTarget previous, OrbitalDetectedGazeTarget next)
        {
            _latestDetection = next;

            if (_dwellController != null)
            {
                _dwellController.SetTarget(next.Target);
                _targetSource?.SetDwellProgress(_dwellController.NormalizedProgress);
            }
            else
            {
                _targetSource?.SetDwellProgress(0f);
            }

            SyncGameplayHoverState();
        }

        private void HandleTargetUpdated(OrbitalDetectedGazeTarget detection)
        {
            if (detection.Target != _latestDetection.Target)
            {
                HandleTargetChanged(_latestDetection, detection);
                return;
            }

            // Refresh latest hit metadata/component snapshot without resetting dwell or bypassing Dwell Controller.
            _latestDetection = detection;
            SyncGameplayHoverState();
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext current)
        {
            if (_dwellController == null)
            {
                return;
            }

            _dwellController.SetContext(current);
            _targetSource?.SetDwellProgress(_dwellController.NormalizedProgress);
            SyncGameplayHoverState();
        }

        private void HandleSuppressionChanged(bool isSuppressed)
        {
            _dwellController?.SetSuppressed(isSuppressed);

            if (_targetSource != null && !IsDestroyedUnityObject(_targetSource))
            {
                _targetSource.SetDwellSuppressedFeedback(isSuppressed);
                if (isSuppressed)
                {
                    _targetSource.SetDwellProgress(0f);
                }
            }
        }

        private void HandlePhysicalUISubmit()
        {
            if (_dwellController == null)
            {
                return;
            }

            if (_latestDetection.IsValidTarget &&
                _latestDetection.Category == OrbitalGazeTargetCategory.UIButton)
            {
                _dwellController.NotifyPhysicalUISubmit(_latestDetection.TargetId);
            }
            else if (!_latestDetection.IsValidTarget)
            {
                _dwellController.NotifyPhysicalUISubmit(null);
            }

            _targetSource?.SetDwellProgress(0f);
        }

        private void HandlePhysicalGameplayInteract()
        {
            if (_dwellController == null)
            {
                return;
            }

            if (_latestDetection.IsValidTarget &&
                _latestDetection.Category == OrbitalGazeTargetCategory.Gameplay3D)
            {
                _dwellController.NotifyPhysicalGameplayInteract(_latestDetection.TargetId);
            }
            else if (!_latestDetection.IsValidTarget)
            {
                _dwellController.NotifyPhysicalGameplayInteract(null);
            }

            _targetSource?.SetDwellProgress(0f);
        }

        // ---------------- Activation Execution ----------------

        private OrbitalGazeActivationResult TryExecuteActivation(
            OrbitalGazeTarget activatedTarget,
            OrbitalInputContext currentContext)
        {
            if (_isActivating)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.ReentrantBlocked,
                    "Reentrant activation attempt blocked.");
            }

            _isActivating = true;
            try
            {
                if (!activatedTarget.IsValid ||
                    !_latestDetection.IsValidTarget ||
                    _latestDetection.Target != activatedTarget)
                {
                    return new OrbitalGazeActivationResult(
                        activatedTarget,
                        OrbitalGazeActivationStatus.TargetUnavailable,
                        "Detected target is no longer valid or changed before execution.");
                }

                switch (activatedTarget.Category)
                {
                    case OrbitalGazeTargetCategory.UIButton:
                        return TryExecuteUIActivation(activatedTarget, currentContext);

                    case OrbitalGazeTargetCategory.Gameplay3D:
                        return TryExecuteGameplayActivation(activatedTarget, currentContext);

                    default:
                        return new OrbitalGazeActivationResult(
                            activatedTarget,
                            OrbitalGazeActivationStatus.TargetUnavailable,
                            "Unsupported target category.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OrbitalGazeCoordinator] Activation failed with exception: {ex.Message}", this);
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.ExceptionThrown,
                    ex.Message);
            }
            finally
            {
                _isActivating = false;
            }
        }

        private OrbitalGazeActivationResult TryExecuteUIActivation(
            OrbitalGazeTarget activatedTarget,
            OrbitalInputContext currentContext)
        {
            bool contextPermitted =
                currentContext == OrbitalInputContext.UI ||
                (currentContext == OrbitalInputContext.VR &&
                 (_dwellController.VRContextPolicy & OrbitalVRDwellPolicy.AllowUIButton) != 0);

            if (!contextPermitted)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.BlockedByContext,
                    $"UIButton activation blocked in context '{currentContext}'.");
            }

            Button uiButton = _latestDetection.UIButton;
            if (uiButton == null ||
                uiButton.gameObject == null ||
                !uiButton.isActiveAndEnabled ||
                !uiButton.interactable)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.TargetUnavailable,
                    "UI Button is null, disabled, or non-interactable.");
            }

            EventSystem eventSystem = targetEventSystem != null ? targetEventSystem : EventSystem.current;
            if (eventSystem == null)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.MissingEventSystem,
                    "No active EventSystem available to construct BaseEventData for UI Submit.");
            }

            var submitData = new BaseEventData(eventSystem);
            bool executed = ExecuteEvents.Execute<ISubmitHandler>(
                uiButton.gameObject,
                submitData,
                ExecuteEvents.submitHandler);

            if (!executed)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.HandlerRejected,
                    "ExecuteEvents.submitHandler reported no active ISubmitHandler on UI target.");
            }

            return new OrbitalGazeActivationResult(
                activatedTarget,
                OrbitalGazeActivationStatus.Succeeded);
        }

        private OrbitalGazeActivationResult TryExecuteGameplayActivation(
            OrbitalGazeTarget activatedTarget,
            OrbitalInputContext currentContext)
        {
            bool contextPermitted =
                currentContext == OrbitalInputContext.Gameplay ||
                (currentContext == OrbitalInputContext.VR &&
                 (_dwellController.VRContextPolicy & OrbitalVRDwellPolicy.AllowGameplay3D) != 0);

            if (!contextPermitted)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.BlockedByContext,
                    $"Gameplay3D activation blocked in context '{currentContext}'.");
            }

            IOrbitalGazeInteractable interactable = _latestDetection.GameplayInteractable;
            if (interactable == null)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.TargetUnavailable,
                    "Target does not implement IOrbitalGazeInteractable.");
            }

            if (interactable is UnityEngine.Object unityObj && unityObj == null)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.TargetUnavailable,
                    "Gameplay interactable Unity object has been destroyed.");
            }

            if (interactable is Behaviour behaviour && !behaviour.isActiveAndEnabled)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.TargetUnavailable,
                    "Gameplay interactable Behaviour is disabled.");
            }

            GameObject targetGo = _latestDetection.TargetGameObject;
            if (targetGo != null && !targetGo.activeInHierarchy)
            {
                return new OrbitalGazeActivationResult(
                    activatedTarget,
                    OrbitalGazeActivationStatus.TargetUnavailable,
                    "Gameplay target GameObject is inactive.");
            }

            interactable.OnGazeActivate();

            return new OrbitalGazeActivationResult(
                activatedTarget,
                OrbitalGazeActivationStatus.Succeeded);
        }

        /// <summary>
        /// Ensures a failed activation never leaves the coordinator or dwell controller in a permanently locked state.
        /// Clears latch and resets progress cleanly while preserving active context, suppression, and target tracking.
        /// </summary>
        private void RecoverFromFailedActivation(
            OrbitalInputContext currentContext,
            bool isDwellEnabled,
            bool isSuppressed)
        {
            if (_dwellController == null)
            {
                return;
            }

            _dwellController.Reset();
            _dwellController.SetContext(currentContext);
            _dwellController.SetDwellEnabled(isDwellEnabled);
            _dwellController.SetSuppressed(isSuppressed);
            _dwellController.SetTarget(_latestDetection.Target);
            _targetSource?.SetDwellProgress(0f);
        }

        // ---------------- Gameplay Hover Enter/Exit Forwarding ----------------

        private void SyncGameplayHoverState()
        {
            int desiredId = 0;
            IOrbitalGazeInteractable desiredInteractable = null;

            if (CanResolveGameplayHover(_latestDetection, out IOrbitalGazeInteractable candidate))
            {
                desiredId = _latestDetection.TargetId;
                desiredInteractable = candidate;
            }

            if (_activeHoveredGameplayTargetId == desiredId &&
                ReferenceEquals(_activeHoveredGameplayInteractable, desiredInteractable))
            {
                return;
            }

            // Always invoke OnGazeExit on the previous target before calling OnGazeEnter on a new target.
            ExitActiveHoveredGameplayTarget();

            // Re-verify after Exit callbacks in case external OnGazeExit listeners modified context or destroyed objects.
            if (desiredId != 0 &&
                CanResolveGameplayHover(_latestDetection, out IOrbitalGazeInteractable verifiedCandidate) &&
                _latestDetection.TargetId == desiredId &&
                ReferenceEquals(verifiedCandidate, desiredInteractable))
            {
                _activeHoveredGameplayTargetId = desiredId;
                _activeHoveredGameplayInteractable = verifiedCandidate;
                SafeInvokeGazeEnter(verifiedCandidate);
            }
        }

        private void ExitActiveHoveredGameplayTarget()
        {
            if (_activeHoveredGameplayTargetId == 0 && ReferenceEquals(_activeHoveredGameplayInteractable, null))
            {
                return;
            }

            IOrbitalGazeInteractable previous = _activeHoveredGameplayInteractable;
            _activeHoveredGameplayTargetId = 0;
            _activeHoveredGameplayInteractable = null;

            SafeInvokeGazeExit(previous);
        }

        private bool CanResolveGameplayHover(
            OrbitalDetectedGazeTarget detection,
            out IOrbitalGazeInteractable interactable)
        {
            interactable = null;

            if (!_isActiveLifecycle ||
                _inputService == null ||
                IsDestroyedUnityObject(_inputService) ||
                _dwellController == null)
            {
                return false;
            }

            if (!detection.IsValidTarget ||
                detection.Category != OrbitalGazeTargetCategory.Gameplay3D)
            {
                return false;
            }

            if (!_dwellController.IsCategoryPermittedInContext(
                    _inputService.CurrentContext,
                    OrbitalGazeTargetCategory.Gameplay3D))
            {
                return false;
            }

            interactable = detection.GameplayInteractable;
            if (IsNullOrDestroyed(interactable))
            {
                interactable = null;
                return false;
            }

            if (interactable is Behaviour behaviour && !behaviour.isActiveAndEnabled)
            {
                interactable = null;
                return false;
            }

            GameObject targetGo = detection.TargetGameObject;
            if (!ReferenceEquals(targetGo, null) && (targetGo == null || !targetGo.activeInHierarchy))
            {
                interactable = null;
                return false;
            }

            Collider col = detection.Collider;
            if (!ReferenceEquals(col, null) && col == null)
            {
                interactable = null;
                return false;
            }

            return true;
        }

        private void SafeInvokeGazeEnter(IOrbitalGazeInteractable interactable)
        {
            if (IsNullOrDestroyed(interactable))
            {
                return;
            }

            try
            {
                interactable.OnGazeEnter();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OrbitalGazeCoordinator] OnGazeEnter failed with exception: {ex.Message}", this);
            }
        }

        private void SafeInvokeGazeExit(IOrbitalGazeInteractable interactable)
        {
            if (IsNullOrDestroyed(interactable))
            {
                return;
            }

            try
            {
                interactable.OnGazeExit();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OrbitalGazeCoordinator] OnGazeExit failed with exception: {ex.Message}", this);
            }
        }

        private static bool IsNullOrDestroyed(object instance)
        {
            if (instance == null)
            {
                return true;
            }

            return instance is UnityEngine.Object unityObj && unityObj == null;
        }

        private static bool IsDestroyedUnityObject(object instance)
        {
            if (instance is DetectorTargetSourceAdapter adapter)
            {
                return adapter.IsDestroyed;
            }

            return instance is UnityEngine.Object unityObj && unityObj == null;
        }

        /// <summary>
        /// Thin adapter bridging sealed <see cref="OrbitalGazeTargetDetector"/> to <see cref="IOrbitalGazeTargetSource"/>
        /// without modifying the detector component.
        /// </summary>
        private sealed class DetectorTargetSourceAdapter : IOrbitalGazeTargetSource
        {
            private readonly OrbitalGazeTargetDetector _detector;

            public DetectorTargetSourceAdapter(OrbitalGazeTargetDetector detector)
            {
                _detector = detector;
            }

            public bool IsDestroyed => _detector == null;

            public OrbitalDetectedGazeTarget CurrentDetection =>
                _detector != null ? _detector.CurrentDetection : OrbitalDetectedGazeTarget.None;

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged
            {
                add { if (_detector != null) _detector.OnTargetChanged += value; }
                remove { if (_detector != null) _detector.OnTargetChanged -= value; }
            }

            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated
            {
                add { if (_detector != null) _detector.OnTargetUpdated += value; }
                remove { if (_detector != null) _detector.OnTargetUpdated -= value; }
            }

            public void SetDwellProgress(float normalizedProgress)
            {
                if (_detector != null) _detector.SetDwellProgress(normalizedProgress);
            }

            public void SetDwellSuppressedFeedback(bool isSuppressed)
            {
                if (_detector != null) _detector.SetDwellSuppressedFeedback(isSuppressed);
            }

            public void SetReticleVisible(bool visible)
            {
                if (_detector != null) _detector.SetReticleVisible(visible);
            }
        }

#if UNITY_EDITOR
        // EditMode lifecycle forwarders (avoiding [ExecuteAlways] on runtime MonoBehaviour).
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
