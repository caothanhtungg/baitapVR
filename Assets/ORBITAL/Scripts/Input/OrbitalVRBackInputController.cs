using System;
using ORBITAL.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ORBITAL.Input
{
    /// <summary>
    /// Context-aware Back/Cancel router for <c>MainVRScene</c>.
    ///
    /// Verified Unity 6.3 + Input System 1.20.1 event paths:
    /// - Android System Back (<c>KeyEvent.KEYCODE_BACK</c> in <c>UnityPlayerActivity</c>,
    ///   <c>activeInputHandler = 1</c>, <c>predictiveBackSupport = false</c>) is delivered by Unity's
    ///   Android input backend to Input System's <c>&lt;Keyboard&gt;/escape</c> (<c>Key.Escape</c>,
    ///   usages <c>Back</c> and <c>Cancel</c>), bound in <c>GameControls.inputactions</c> to both
    ///   <c>Gameplay/Back</c> and <c>UI/Cancel</c>.
    /// - Xbox / Android Gamepad B (<c>KEYCODE_BUTTON_B</c>) arrives via <c>&lt;Gamepad&gt;/buttonEast</c>,
    ///   likewise bound to both <c>Gameplay/Back</c> and <c>UI/Cancel</c>.
    ///
    /// Behavior in <c>MainVRScene</c>:
    /// - In <see cref="OrbitalInputContext.Gameplay"/>: <see cref="OrbitalMenuContextBridge"/> handles
    ///   <see cref="IOrbitalInputService.OnGameplayBack"/> to return to the VR Menu (<see cref="OrbitalInputContext.UI"/>);
    ///   this component does NOT exit VR and arms a release barrier until the physical Back/B key is released.
    /// - In <see cref="OrbitalInputContext.UI"/> (VR Menu active): once any Gameplay-return press has been
    ///   physically released, <see cref="IOrbitalInputService.OnUICancel"/> delegates strictly to the single
    ///   centralized <see cref="IOrbitalVRExitHandler"/> (<c>OrbitalVRExitCoordinator.RequestExitToPreFlight()</c>).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public sealed class OrbitalVRBackInputController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalInputContextDirector contextDirector;
        [SerializeField] private MonoBehaviour exitHandler;

        private IOrbitalInputService _injectedInputService;
        private IOrbitalInputContextController _injectedContextController;
        private IOrbitalVRExitHandler _injectedExitHandler;

        private IOrbitalInputService _subscribedInputService;
        private bool _isSubscribedToInputSystemUpdate;
        private bool _awaitingBackReleaseBeforeExit;
        private bool _observedPhysicalBackHeld;
        private bool _pendingCancelExitRequest;
        private IOrbitalVRExitHandler _pendingExitHandler;
        private bool _warnedMissingExitHandler;

        public OrbitalInputRouter InputRouter => inputRouter;
        public OrbitalInputContextDirector ContextDirector => contextDirector;

        public bool IsSubscribedToInputService => _subscribedInputService != null;
        public bool IsSubscribedToInputSystemUpdate => _isSubscribedToInputSystemUpdate;
        public bool IsAwaitingBackReleaseBeforeExit => _awaitingBackReleaseBeforeExit;
        public int GameplayBackObservedCount { get; private set; }
        public int UIExitRequestedCount { get; private set; }
        public int SuppressedCancelCount { get; private set; }

        public event Action OnUIExitRequestedByBack;

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
        }

        private void Start()
        {
            ResolveDependencies();
            if (isActiveAndEnabled && _subscribedInputService == null)
            {
                Subscribe();
            }
        }

        private void Update()
        {
            RefreshBackReleaseBarrier(fromUpdateLoop: true);
            ExecutePendingCancelExit();
        }

        private void OnDisable()
        {
            Unsubscribe();
            ClearReleaseBarrierState();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            ClearReleaseBarrierState();
            OnUIExitRequestedByBack = null;
        }

        /// <summary>
        /// Explicitly injects scene or deterministic test dependencies while preventing duplicate subscriptions.
        /// </summary>
        public void Configure(
            IOrbitalInputService inputService,
            IOrbitalVRExitHandler handler,
            IOrbitalInputContextController contextController = null)
        {
            Unsubscribe();
            ClearReleaseBarrierState();
            _warnedMissingExitHandler = false;

            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;

            _injectedContextController = contextController;
            contextDirector = contextController as OrbitalInputContextDirector;

            _injectedExitHandler = handler;
            exitHandler = handler as MonoBehaviour;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void ResolveDependencies()
        {
            if (inputRouter == null && _injectedInputService == null)
            {
                inputRouter = GetComponent<OrbitalInputRouter>();
                if (inputRouter == null)
                {
                    inputRouter = OrbitalInputRouter.ActiveInstance;
                }
            }

            if (contextDirector == null && _injectedContextController == null)
            {
                contextDirector = GetComponent<OrbitalInputContextDirector>();
                if (contextDirector == null)
                {
                    contextDirector = FindFirstObjectByType<OrbitalInputContextDirector>();
                }
            }

            if (exitHandler == null && _injectedExitHandler == null)
            {
                var foundHandler = GetComponent<IOrbitalVRExitHandler>();
                if (foundHandler is MonoBehaviour mb)
                {
                    exitHandler = mb;
                }
            }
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
                inputRouter = GetComponent<OrbitalInputRouter>();
                if (inputRouter == null)
                {
                    inputRouter = OrbitalInputRouter.ActiveInstance;
                }
            }

            return inputRouter;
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

            return contextDirector;
        }

        private IOrbitalVRExitHandler ResolveExitHandler()
        {
            if (_injectedExitHandler != null)
            {
                if (_injectedExitHandler is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedExitHandler = null;
                }
                else
                {
                    return _injectedExitHandler;
                }
            }

            if (exitHandler == null)
            {
                var local = GetComponent<IOrbitalVRExitHandler>();
                if (local is MonoBehaviour localMb)
                {
                    exitHandler = localMb;
                }
            }

            return exitHandler as IOrbitalVRExitHandler;
        }

        private void Subscribe()
        {
            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && !ReferenceEquals(_subscribedInputService, inputService))
            {
                UnsubscribeInputService();
                inputService.OnGameplayBack += HandleGameplayBack;
                inputService.OnUICancel += HandleUICancel;
                inputService.OnContextChanged += HandleContextChanged;
                _subscribedInputService = inputService;
            }

            if (!_isSubscribedToInputSystemUpdate)
            {
                InputSystem.onAfterUpdate += HandleInputSystemAfterUpdate;
                _isSubscribedToInputSystemUpdate = true;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeInputService();

            if (_isSubscribedToInputSystemUpdate)
            {
                InputSystem.onAfterUpdate -= HandleInputSystemAfterUpdate;
                _isSubscribedToInputSystemUpdate = false;
            }
        }

        private void UnsubscribeInputService()
        {
            if (_subscribedInputService == null)
            {
                return;
            }

            if (!(_subscribedInputService is UnityEngine.Object unityObj && unityObj == null))
            {
                _subscribedInputService.OnGameplayBack -= HandleGameplayBack;
                _subscribedInputService.OnUICancel -= HandleUICancel;
                _subscribedInputService.OnContextChanged -= HandleContextChanged;
            }

            _subscribedInputService = null;
        }

        private void HandleGameplayBack()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            GameplayBackObservedCount++;
            ArmBackReleaseBarrier();
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext next)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            // Catch Gameplay -> UI transitions caused while Back/B is held even if subscriber order varies
            // or a transition happens externally during a held press.
            if (previous == OrbitalInputContext.Gameplay &&
                next == OrbitalInputContext.UI &&
                IsAnyBackInputPressedNow())
            {
                ArmBackReleaseBarrier();
            }
        }

        private void HandleUICancel()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService == null || inputService.CurrentContext != OrbitalInputContext.UI)
            {
                SuppressedCancelCount++;
                return;
            }

            IOrbitalInputContextController contextController = ResolveContextController();
            if (contextController != null &&
                (contextController.IsSuspended || contextController.CurrentContext != OrbitalInputContext.UI))
            {
                SuppressedCancelCount++;
                return;
            }

            if (_awaitingBackReleaseBeforeExit)
            {
                if (IsAnyBackInputPressedNow())
                {
                    _observedPhysicalBackHeld = true;
                }
                SuppressedCancelCount++;
                return;
            }

            IOrbitalVRExitHandler handler = ResolveExitHandler();
            if (handler == null)
            {
                if (!_warnedMissingExitHandler)
                {
                    _warnedMissingExitHandler = true;
                    Debug.LogWarning(
                        "[OrbitalVRBackInputController] Missing IOrbitalVRExitHandler / OrbitalVRExitCoordinator reference.",
                        this);
                }
                return;
            }

            if (handler.IsExitInProgress || handler.HasTriggeredPreFlightLoad)
            {
                SuppressedCancelCount++;
                return;
            }

            // Also require physical release before retrying if an initiated exit fails while Back/B stays held.
            ArmBackReleaseBarrier();

            // Defer RequestExitToPreFlight() outside InputAction.performed when driven by OrbitalInputRouter
            // because SuspendToNone() disables the UI InputActionMap immediately, which would re-entrantly
            // fire InputSystemUIInputModule.OnSubmitCancelCallback with an invalid canceled control index.
            if (inputService is OrbitalInputRouter)
            {
                _pendingCancelExitRequest = true;
                _pendingExitHandler = handler;
                return;
            }

            ExecuteCancelExit(handler);
        }

        private void HandleInputSystemAfterUpdate()
        {
            if (this == null || !isActiveAndEnabled)
            {
                return;
            }

            RefreshBackReleaseBarrier(fromUpdateLoop: false);
            ExecutePendingCancelExit();
        }

        private void ExecutePendingCancelExit()
        {
            if (!_pendingCancelExitRequest || !isActiveAndEnabled)
            {
                return;
            }

            IOrbitalVRExitHandler handler = _pendingExitHandler ?? ResolveExitHandler();
            _pendingCancelExitRequest = false;
            _pendingExitHandler = null;

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService == null || inputService.CurrentContext != OrbitalInputContext.UI)
            {
                SuppressedCancelCount++;
                return;
            }

            IOrbitalInputContextController contextController = ResolveContextController();
            if (contextController != null &&
                (contextController.IsSuspended || contextController.CurrentContext != OrbitalInputContext.UI))
            {
                SuppressedCancelCount++;
                return;
            }

            if (handler == null ||
                (handler is UnityEngine.Object unityHandler && unityHandler == null) ||
                handler.IsExitInProgress ||
                handler.HasTriggeredPreFlightLoad)
            {
                SuppressedCancelCount++;
                return;
            }

            ExecuteCancelExit(handler);
        }

        private void ExecuteCancelExit(IOrbitalVRExitHandler handler)
        {
            UIExitRequestedCount++;
            OnUIExitRequestedByBack?.Invoke();
            handler.RequestExitToPreFlight();
        }

        private void ArmBackReleaseBarrier()
        {
            _awaitingBackReleaseBeforeExit = true;
            if (IsAnyBackInputPressedNow())
            {
                _observedPhysicalBackHeld = true;
            }
        }

        private void RefreshBackReleaseBarrier(bool fromUpdateLoop)
        {
            if (!_awaitingBackReleaseBeforeExit)
            {
                return;
            }

            if (IsAnyBackInputPressedNow())
            {
                _observedPhysicalBackHeld = true;
                return;
            }

            // For physical Input System devices, any frame/update where no Back/Cancel key is down clears
            // the barrier. For pure mock IOrbitalInputService callers without Update(), require an explicit
            // Update() step (or released physical key) before unlocking UI Cancel.
            if (_observedPhysicalBackHeld || fromUpdateLoop)
            {
                _awaitingBackReleaseBeforeExit = false;
                _observedPhysicalBackHeld = false;
            }
        }

        private void ClearReleaseBarrierState()
        {
            _awaitingBackReleaseBeforeExit = false;
            _observedPhysicalBackHeld = false;
            _pendingCancelExitRequest = false;
            _pendingExitHandler = null;
        }

        private bool IsAnyBackInputPressedNow()
        {
            return OrbitalSceneReturnInputGuard.IsAnyBackOrCancelInputPressed();
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeUpdateForEditModeTests() => Update();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
