using System.Collections.Generic;
using ORBITAL.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Binds Unity's existing <see cref="InputSystemUIInputModule"/> to the single runtime-cloned
    /// <see cref="InputActionAsset"/> owned by <see cref="OrbitalInputRouter"/> and synchronizes
    /// <see cref="EventSystem.sendNavigationEvents"/> and UI selection with the router's active context.
    ///
    /// Ownership rules:
    /// - Never clones <see cref="InputActionAsset"/> and never enables/disables Action Maps directly.
    /// - Explicitly maps GameControls' UI actions (including Scroll -> scrollWheel).
    /// - Destroys all dynamically created <see cref="InputActionReference"/> objects on rebind or destroy.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-40)]
    public sealed class OrbitalUIModuleBinder : MonoBehaviour
    {
        private const string UIMapName = "UI";
        private const string NavigateActionName = "Navigate";
        private const string SubmitActionName = "Submit";
        private const string CancelActionName = "Cancel";
        private const string PointActionName = "Point";
        private const string ClickActionName = "Click";
        private const string ScrollActionName = "Scroll";
        private const string MiddleClickActionName = "MiddleClick";
        private const string RightClickActionName = "RightClick";

        [Header("Dependencies")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private EventSystem targetEventSystem;
        [SerializeField] private InputSystemUIInputModule uiInputModule;

        [Header("VR UI Focus")]
        [SerializeField] private GameObject defaultSelectedOnUI;
        [SerializeField] private bool deselectOnBackgroundClick = false;
        [SerializeField] private bool clearSelectionOutsideUI = true;

        private readonly List<InputActionReference> _createdReferences = new List<InputActionReference>(8);
        private bool _isSubscribedToRouter;
        private bool _isBound;
        private InputActionAsset _boundRuntimeAsset;
        private GameObject _lastSelectedInUI;

        public bool IsBound => _isBound;
        public OrbitalInputRouter InputRouter => inputRouter;
        public EventSystem TargetEventSystem => targetEventSystem;
        public InputSystemUIInputModule UIInputModule => uiInputModule;
        public int CreatedReferenceCount => _createdReferences.Count;

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeToRouter();
            TryBindAndSync();
        }

        private void Start()
        {
            // Fallback in case EventSystem or Router initialized after OnEnable due to custom scene ordering.
            if (!_isBound)
            {
                ResolveDependencies();
                SubscribeToRouter();
                TryBindAndSync();
            }
            else
            {
                SyncContextGating();
            }
        }

        private void OnDisable()
        {
            UnsubscribeFromRouter();
            UnbindAndReleaseReferences();
        }

        private void OnDestroy()
        {
            UnsubscribeFromRouter();
            UnbindAndReleaseReferences();
        }

        /// <summary>
        /// Explicitly injects dependencies for programmatic setup or isolated EditMode/PlayMode tests.
        /// </summary>
        public void Configure(
            OrbitalInputRouter router,
            EventSystem eventSystem,
            InputSystemUIInputModule module,
            GameObject defaultSelected = null)
        {
            if (_isSubscribedToRouter)
            {
                UnsubscribeFromRouter();
            }

            if (_isBound)
            {
                UnbindAndReleaseReferences();
            }

            inputRouter = router;
            targetEventSystem = eventSystem;
            uiInputModule = module;
            defaultSelectedOnUI = defaultSelected;

            if (isActiveAndEnabled)
            {
                SubscribeToRouter();
                TryBindAndSync();
            }
        }

        /// <summary>
        /// Attempts to bind the <see cref="InputSystemUIInputModule"/> to the router's single runtime clone.
        /// Safe to call repeatedly; cleanly releases any prior dynamic <see cref="InputActionReference"/> objects.
        /// </summary>
        public bool TryBindAndSync()
        {
            ResolveDependencies();

            if (inputRouter == null)
            {
                Debug.LogError("[OrbitalUIModuleBinder] Missing OrbitalInputRouter reference.", this);
                return false;
            }

            if (targetEventSystem == null || uiInputModule == null)
            {
                Debug.LogError(
                    "[OrbitalUIModuleBinder] Missing EventSystem or InputSystemUIInputModule reference.",
                    this);
                return false;
            }

            if (!inputRouter.IsInitialized || inputRouter.RuntimeActionsAsset == null)
            {
                // Router not yet initialized; OnInitialized callback will trigger binding automatically.
                return false;
            }

            InputActionAsset runtimeAsset = inputRouter.RuntimeActionsAsset;
            if (_isBound && _boundRuntimeAsset == runtimeAsset)
            {
                SyncContextGating();
                return true;
            }

            // Release any previous references before binding to a new runtime asset.
            UnbindAndReleaseReferences();

            InputActionMap uiMap = runtimeAsset.FindActionMap(UIMapName, throwIfNotFound: false);
            if (uiMap == null)
            {
                Debug.LogError(
                    $"[OrbitalUIModuleBinder] Required '{UIMapName}' Action Map not found in runtime asset '{runtimeAsset.name}'.",
                    this);
                return false;
            }

            InputAction navigateAction = FindRequiredUIAction(uiMap, NavigateActionName);
            InputAction submitAction = FindRequiredUIAction(uiMap, SubmitActionName);
            InputAction cancelAction = FindRequiredUIAction(uiMap, CancelActionName);
            InputAction pointAction = FindRequiredUIAction(uiMap, PointActionName);
            InputAction clickAction = FindRequiredUIAction(uiMap, ClickActionName);
            InputAction scrollAction = FindRequiredUIAction(uiMap, ScrollActionName);

            if (navigateAction == null || submitAction == null || cancelAction == null ||
                pointAction == null || clickAction == null || scrollAction == null)
            {
                return false;
            }

            InputAction middleClickAction = uiMap.FindAction(MiddleClickActionName, throwIfNotFound: false);
            InputAction rightClickAction = uiMap.FindAction(RightClickActionName, throwIfNotFound: false);

            // Clear old inline DefaultInputActions or stale references without triggering extra asset creation.
            uiInputModule.UnassignActions();

            // Assign the router's runtime-cloned asset first while all individual references are null,
            // so UpdateReferenceForNewAsset does not create untracked InputActionReference instances.
            uiInputModule.actionsAsset = runtimeAsset;

            // Explicitly assign tracked InputActionReferences to the router's runtime clone actions,
            // including explicit mapping from GameControls 'UI/Scroll' to module 'scrollWheel'.
            uiInputModule.move = CreateTrackedReference(navigateAction);
            uiInputModule.submit = CreateTrackedReference(submitAction);
            uiInputModule.cancel = CreateTrackedReference(cancelAction);
            uiInputModule.point = CreateTrackedReference(pointAction);
            uiInputModule.leftClick = CreateTrackedReference(clickAction);
            uiInputModule.scrollWheel = CreateTrackedReference(scrollAction);
            uiInputModule.middleClick = middleClickAction != null ? CreateTrackedReference(middleClickAction) : null;
            uiInputModule.rightClick = rightClickAction != null ? CreateTrackedReference(rightClickAction) : null;
            uiInputModule.trackedDevicePosition = null;
            uiInputModule.trackedDeviceOrientation = null;
            uiInputModule.deselectOnBackgroundClick = deselectOnBackgroundClick;

            _boundRuntimeAsset = runtimeAsset;
            _isBound = true;

            // SwapAction inside InputSystemUIInputModule eagerly enables newly assigned actions when active.
            // Ask OrbitalInputRouter (sole owner of Action Map state) to re-enforce authoritative map states.
            inputRouter.ReapplyActiveActionMaps();

            SyncContextGating();
            return true;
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

            if (targetEventSystem == null)
            {
                targetEventSystem = EventSystem.current;
                if (targetEventSystem == null)
                {
                    targetEventSystem = FindFirstObjectByType<EventSystem>();
                }
            }

            if (uiInputModule == null && targetEventSystem != null)
            {
                uiInputModule = targetEventSystem.GetComponent<InputSystemUIInputModule>();
            }
        }

        private void SubscribeToRouter()
        {
            if (inputRouter == null || _isSubscribedToRouter)
            {
                return;
            }

            inputRouter.OnInitialized += HandleRouterInitialized;
            inputRouter.OnContextChanged += HandleContextChanged;
            _isSubscribedToRouter = true;
        }

        private void UnsubscribeFromRouter()
        {
            if (!_isSubscribedToRouter)
            {
                return;
            }

            if (inputRouter != null)
            {
                inputRouter.OnInitialized -= HandleRouterInitialized;
                inputRouter.OnContextChanged -= HandleContextChanged;
            }

            _isSubscribedToRouter = false;
        }

        private void HandleRouterInitialized()
        {
            TryBindAndSync();
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext current)
        {
            SyncContextGating();
        }

        /// <summary>
        /// Synchronizes <see cref="EventSystem.sendNavigationEvents"/> and selection state with
        /// <see cref="OrbitalInputRouter.CurrentContext"/>. Never enables or disables Action Maps directly.
        /// </summary>
        public void SyncContextGating()
        {
            if (inputRouter == null || targetEventSystem == null)
            {
                return;
            }

            bool isUIContext = inputRouter.CurrentContext == OrbitalInputContext.UI;
            targetEventSystem.sendNavigationEvents = isUIContext;

            if (!isUIContext)
            {
                if (clearSelectionOutsideUI && targetEventSystem.currentSelectedGameObject != null)
                {
                    _lastSelectedInUI = targetEventSystem.currentSelectedGameObject;
                    targetEventSystem.SetSelectedGameObject(null);
                }
            }
            else if (targetEventSystem.currentSelectedGameObject == null)
            {
                GameObject toSelect = ResolveRestoreSelection();
                if (toSelect != null)
                {
                    targetEventSystem.SetSelectedGameObject(toSelect);
                }
            }
        }

        private GameObject ResolveRestoreSelection()
        {
            if (_lastSelectedInUI != null && _lastSelectedInUI.activeInHierarchy)
            {
                return _lastSelectedInUI;
            }

            if (defaultSelectedOnUI != null && defaultSelectedOnUI.activeInHierarchy)
            {
                return defaultSelectedOnUI;
            }

            if (targetEventSystem != null &&
                targetEventSystem.firstSelectedGameObject != null &&
                targetEventSystem.firstSelectedGameObject.activeInHierarchy)
            {
                return targetEventSystem.firstSelectedGameObject;
            }

            return null;
        }

        private InputAction FindRequiredUIAction(InputActionMap uiMap, string actionName)
        {
            InputAction action = uiMap.FindAction(actionName, throwIfNotFound: false);
            if (action == null)
            {
                Debug.LogError(
                    $"[OrbitalUIModuleBinder] Required UI action '{uiMap.name}/{actionName}' not found in runtime asset.",
                    this);
            }
            return action;
        }

        private InputActionReference CreateTrackedReference(InputAction action)
        {
            InputActionReference reference = InputActionReference.Create(action);
            reference.hideFlags = HideFlags.DontSave;
            _createdReferences.Add(reference);
            return reference;
        }

        private void UnbindAndReleaseReferences()
        {
            if (uiInputModule != null && _isBound)
            {
                uiInputModule.move = null;
                uiInputModule.submit = null;
                uiInputModule.cancel = null;
                uiInputModule.point = null;
                uiInputModule.leftClick = null;
                uiInputModule.scrollWheel = null;
                uiInputModule.middleClick = null;
                uiInputModule.rightClick = null;
                uiInputModule.trackedDevicePosition = null;
                uiInputModule.trackedDeviceOrientation = null;
                uiInputModule.actionsAsset = null;
            }

            for (int i = _createdReferences.Count - 1; i >= 0; i--)
            {
                InputActionReference reference = _createdReferences[i];
                if (reference != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(reference);
                    }
                    else
                    {
                        DestroyImmediate(reference);
                    }
                }
            }

            _createdReferences.Clear();
            _boundRuntimeAsset = null;
            _isBound = false;

            if (inputRouter != null)
            {
                inputRouter.ReapplyActiveActionMaps();
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
        internal IReadOnlyList<InputActionReference> CreatedReferencesForTests => _createdReferences;
#endif
    }
}
