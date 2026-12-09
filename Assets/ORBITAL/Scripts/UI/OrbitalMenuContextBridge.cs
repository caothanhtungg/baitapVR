using System;
using System.Collections.Generic;
using ORBITAL.Input;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Dedicated UI bridge connecting <c>VRMenuCanvas</c> controls and Gameplay return controls
    /// to <see cref="OrbitalInputContextDirector"/> without calling <c>SetContext</c> directly
    /// from UI buttons or altering Cardboard XR startup behavior.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-20)]
    public sealed class OrbitalMenuContextBridge : MonoBehaviour
    {
        [Header("Context & Input Dependencies")]
        [SerializeField] private OrbitalInputContextDirector contextDirector;
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalUIModuleBinder uiModuleBinder;

        [Header("Menu Controls")]
        [SerializeField] private Button gameplayEntryButton;
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private OrbitalMenuReturnInteractable returnControl;
        [SerializeField] private bool snapMenuInFrontOfObserver;
        [SerializeField] private Transform observerRigTransform;

        private static readonly Vector3 DefaultMenuPosition = new Vector3(0f, 2.05f, 1.80f);
        private static readonly Vector3 MenuEyeRelativeOffset = new Vector3(0f, 0.45f, 3.80f);

        public void SetObserverAnchoring(bool snapEnabled, Transform rig)
        {
            snapMenuInFrontOfObserver = snapEnabled;
            observerRigTransform = rig;
        }

        public void ResetMenuPoseToDefault()
        {
            transform.position = DefaultMenuPosition;
            transform.rotation = Quaternion.identity;
        }

        [Header("Gameplay Return Shortcuts")]
        [SerializeField] private bool returnOnGameplayBack = true;
        [SerializeField] private bool returnOnGameplayPause = true;

        private IOrbitalInputContextController _contextController;
        private IOrbitalInputService _inputService;

        private Button _subscribedEntryButton;
        private IOrbitalInputContextController _subscribedController;
        private IOrbitalInputService _subscribedInputService;
        private OrbitalMenuReturnInteractable _subscribedReturnControl;
        private readonly List<Func<bool>> _gameplayBackInterceptors = new List<Func<bool>>();

        private bool _isTransitioning;

        public OrbitalInputContextDirector ContextDirector => contextDirector;
        public Button GameplayEntryButton => gameplayEntryButton;
        public GameObject MenuRoot => menuRoot;
        public OrbitalMenuReturnInteractable ReturnControl => returnControl;

        public int GameplayEnteredCount { get; private set; }
        public int ReturnedToUICount { get; private set; }
        public bool IsSubscribedToEntryButton => _subscribedEntryButton != null;
        public bool IsSubscribedToReturnControl => _subscribedReturnControl != null;
        public bool IsSubscribedToRouter => _subscribedInputService != null;

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
            SyncUIVisibilityFromController();
        }

        private void Start()
        {
            ResolveDependencies();
            if (isActiveAndEnabled && !IsFullySubscribed())
            {
                Subscribe();
            }
            SyncUIVisibilityFromController();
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
        /// Explicitly injects scene or EditMode test dependencies while preventing duplicate callbacks.
        /// </summary>
        public void Configure(
            IOrbitalInputContextController controller,
            IOrbitalInputService inputService,
            Button entryButton,
            GameObject menuContainer = null,
            OrbitalMenuReturnInteractable gameplayReturnControl = null,
            bool enableGameplayBack = true,
            bool enableGameplayPause = true,
            OrbitalUIModuleBinder binder = null)
        {
            Unsubscribe();

            _contextController = controller;
            contextDirector = controller as OrbitalInputContextDirector;

            _inputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            uiModuleBinder = binder;

            gameplayEntryButton = entryButton;
            menuRoot = menuContainer;
            returnControl = gameplayReturnControl;
            returnOnGameplayBack = enableGameplayBack;
            returnOnGameplayPause = enableGameplayPause;

            if (isActiveAndEnabled)
            {
                Subscribe();
                SyncUIVisibilityFromController();
            }
        }

        /// <summary>
        /// Requests transition from <see cref="OrbitalInputContext.UI"/> into
        /// <see cref="OrbitalInputContext.Gameplay"/> through <see cref="IOrbitalInputContextController"/>.
        /// Repeated calls outside <see cref="OrbitalInputContext.UI"/> are rejected without duplicate transitions.
        /// </summary>
        public bool RequestEnterGameplay()
        {
            if (!isActiveAndEnabled || _isTransitioning)
            {
                return false;
            }

            IOrbitalInputContextController controller = ResolveController();
            if (controller == null || controller.CurrentContext != OrbitalInputContext.UI)
            {
                return false;
            }

            _isTransitioning = true;
            bool transitioned;
            try
            {
                transitioned = controller.EnterGameplay();
            }
            finally
            {
                _isTransitioning = false;
            }

            if (transitioned)
            {
                GameplayEnteredCount++;
                SyncUIVisibilityFromController();
            }

            return transitioned;
        }

        /// <summary>
        /// Requests return from <see cref="OrbitalInputContext.Gameplay"/> back to
        /// <see cref="OrbitalInputContext.UI"/> through <see cref="IOrbitalInputContextController"/>.
        /// Repeated calls already in <see cref="OrbitalInputContext.UI"/> or outside Gameplay are ignored.
        /// </summary>
        public bool RequestEnterUI()
        {
            if (!isActiveAndEnabled || _isTransitioning)
            {
                return false;
            }

            IOrbitalInputContextController controller = ResolveController();
            if (controller == null || controller.CurrentContext != OrbitalInputContext.Gameplay)
            {
                return false;
            }

            _isTransitioning = true;
            bool transitioned;
            try
            {
                transitioned = controller.EnterUI();
            }
            finally
            {
                _isTransitioning = false;
            }

            if (transitioned)
            {
                ReturnedToUICount++;
                SyncUIVisibilityFromController();
            }

            return transitioned;
        }

        public void SyncUIVisibilityFromController()
        {
            IOrbitalInputContextController controller = ResolveController();
            if (controller == null)
            {
                return;
            }

            OrbitalInputContext current = controller.CurrentContext;
            bool showMenu = current == OrbitalInputContext.UI ||
                            (controller.IsMenuOpen && current != OrbitalInputContext.Gameplay);
            bool showReturnControl = current == OrbitalInputContext.Gameplay;
            bool wasMenuVisible = menuRoot != null && menuRoot.activeSelf;

            if (menuRoot != null && menuRoot.activeSelf != showMenu)
            {
                menuRoot.SetActive(showMenu);
            }

            if (snapMenuInFrontOfObserver && showMenu && !wasMenuVisible && ORBITAL.SolarSystem.OrbitalObserverFrame.HasActiveCamera())
            {
                ORBITAL.SolarSystem.OrbitalObserverFrame.PlaceInFrontOfCurrentObserver(
                    transform,
                    observerRigTransform,
                    MenuEyeRelativeOffset,
                    pitchTowardEye: false);
            }

            if (returnControl != null && returnControl.gameObject.activeSelf != showReturnControl)
            {
                returnControl.gameObject.SetActive(showReturnControl);
            }

            if (showMenu && current == OrbitalInputContext.UI && uiModuleBinder != null && uiModuleBinder.IsBound)
            {
                // Re-sync EventSystem selection after menuRoot becomes active in hierarchy so the
                // previously selected UI button (or defaultSelectedOnUI) is restored cleanly.
                uiModuleBinder.SyncContextGating();
            }
        }

        private void ResolveDependencies()
        {
            if (contextDirector == null && _contextController == null)
            {
                contextDirector = GetComponent<OrbitalInputContextDirector>();
                if (contextDirector == null)
                {
                    contextDirector = FindFirstObjectByType<OrbitalInputContextDirector>();
                }
            }

            if (_contextController == null && contextDirector != null)
            {
                _contextController = contextDirector;
            }

            if (inputRouter == null && _inputService == null)
            {
                inputRouter = contextDirector != null && contextDirector.InputRouter != null
                    ? contextDirector.InputRouter
                    : OrbitalInputRouter.ActiveInstance;
            }

            if (_inputService == null && inputRouter != null)
            {
                _inputService = inputRouter;
            }

            if (uiModuleBinder == null)
            {
                if (contextDirector != null)
                {
                    uiModuleBinder = contextDirector.GetComponent<OrbitalUIModuleBinder>();
                }

                if (uiModuleBinder == null)
                {
                    uiModuleBinder = FindFirstObjectByType<OrbitalUIModuleBinder>();
                }
            }
        }

        private IOrbitalInputContextController ResolveController()
        {
            if (_contextController is UnityEngine.Object unityController && unityController == null)
            {
                _contextController = null;
            }

            if (_contextController == null && contextDirector != null)
            {
                _contextController = contextDirector;
            }

            return _contextController;
        }

        private IOrbitalInputService ResolveInputService()
        {
            if (_inputService is UnityEngine.Object unityService && unityService == null)
            {
                _inputService = null;
            }

            if (_inputService == null && inputRouter != null)
            {
                _inputService = inputRouter;
            }

            return _inputService;
        }

        private bool IsFullySubscribed()
        {
            bool buttonOk = gameplayEntryButton == null || _subscribedEntryButton == gameplayEntryButton;
            bool returnOk = returnControl == null || _subscribedReturnControl == returnControl;
            bool controllerOk = ResolveController() == null || ReferenceEquals(_subscribedController, ResolveController());
            bool inputOk = ResolveInputService() == null || ReferenceEquals(_subscribedInputService, ResolveInputService());
            return buttonOk && returnOk && controllerOk && inputOk;
        }

        private void Subscribe()
        {
            if (gameplayEntryButton != null && !ReferenceEquals(_subscribedEntryButton, gameplayEntryButton))
            {
                UnsubscribeEntryButton();
                gameplayEntryButton.onClick.AddListener(HandleGameplayEntryButtonClicked);
                _subscribedEntryButton = gameplayEntryButton;
            }

            if (returnControl != null && !ReferenceEquals(_subscribedReturnControl, returnControl))
            {
                UnsubscribeReturnControl();
                returnControl.OnReturnRequested += HandleReturnControlActivated;
                _subscribedReturnControl = returnControl;
            }

            IOrbitalInputContextController controller = ResolveController();
            if (controller != null && !ReferenceEquals(_subscribedController, controller))
            {
                UnsubscribeController();
                controller.OnLifecycleTransition += HandleLifecycleTransition;
                _subscribedController = controller;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && !ReferenceEquals(_subscribedInputService, inputService))
            {
                UnsubscribeInputService();
                inputService.OnGameplayBack += HandleGameplayBack;
                inputService.OnGameplayPause += HandleGameplayPause;
                _subscribedInputService = inputService;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeEntryButton();
            UnsubscribeReturnControl();
            UnsubscribeController();
            UnsubscribeInputService();
        }

        private void UnsubscribeEntryButton()
        {
            if (_subscribedEntryButton != null)
            {
                _subscribedEntryButton.onClick.RemoveListener(HandleGameplayEntryButtonClicked);
                _subscribedEntryButton = null;
            }
        }

        private void UnsubscribeReturnControl()
        {
            if (_subscribedReturnControl != null)
            {
                _subscribedReturnControl.OnReturnRequested -= HandleReturnControlActivated;
                _subscribedReturnControl = null;
            }
        }

        private void UnsubscribeController()
        {
            if (_subscribedController != null)
            {
                if (!(_subscribedController is UnityEngine.Object unityObj && unityObj == null))
                {
                    _subscribedController.OnLifecycleTransition -= HandleLifecycleTransition;
                }
                _subscribedController = null;
            }
        }

        private void UnsubscribeInputService()
        {
            if (_subscribedInputService != null)
            {
                if (!(_subscribedInputService is UnityEngine.Object unityObj && unityObj == null))
                {
                    _subscribedInputService.OnGameplayBack -= HandleGameplayBack;
                    _subscribedInputService.OnGameplayPause -= HandleGameplayPause;
                }
                _subscribedInputService = null;
            }
        }

        private void HandleGameplayEntryButtonClicked()
        {
            RequestEnterGameplay();
        }

        private void HandleReturnControlActivated()
        {
            RequestEnterUI();
        }

        /// <summary>
        /// Registers an optional Gameplay Back interceptor (such as Space Journey or Solar System Creator)
        /// that returns <c>true</c> when it consumes the Back action so the VR Menu is not opened instead.
        /// </summary>
        public void SetGameplayBackInterceptor(Func<bool> interceptor)
        {
            AddGameplayBackInterceptor(interceptor);
        }

        public void ClearGameplayBackInterceptor(Func<bool> interceptor)
        {
            RemoveGameplayBackInterceptor(interceptor);
        }

        public void AddGameplayBackInterceptor(Func<bool> interceptor)
        {
            if (interceptor != null && !_gameplayBackInterceptors.Contains(interceptor))
            {
                _gameplayBackInterceptors.Add(interceptor);
            }
        }

        public void RemoveGameplayBackInterceptor(Func<bool> interceptor)
        {
            if (interceptor != null)
            {
                _gameplayBackInterceptors.Remove(interceptor);
            }
        }

        private void HandleGameplayBack()
        {
            if (!returnOnGameplayBack)
            {
                return;
            }

            for (int i = _gameplayBackInterceptors.Count - 1; i >= 0; i--)
            {
                Func<bool> interceptor = _gameplayBackInterceptors[i];
                if (interceptor != null && interceptor.Invoke())
                {
                    return;
                }
            }

            RequestEnterUI();
        }

        private void HandleGameplayPause()
        {
            if (!returnOnGameplayPause)
            {
                return;
            }

            RequestEnterUI();
        }

        private void HandleLifecycleTransition(OrbitalContextTransitionInfo info)
        {
            SyncUIVisibilityFromController();
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
