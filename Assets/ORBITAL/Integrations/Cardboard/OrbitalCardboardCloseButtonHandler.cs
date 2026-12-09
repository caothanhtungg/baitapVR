using System;
using ORBITAL.UI;
using UnityEngine;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Scene-scoped close-button handler in <c>MainVRScene</c> that listens to the single
    /// authoritative Cardboard close-button event emitted by <see cref="IOrbitalCardboardCloseButtonSource"/>
    /// (<see cref="OrbitalXRSessionManager.OnCloseButtonPressed"/>) and delegates VR exit strictly to
    /// the centralized <see cref="IOrbitalVRExitHandler"/> (<see cref="OrbitalVRExitCoordinator"/>).
    ///
    /// Guarantees:
    /// - Adds no duplicate <c>Api.IsCloseButtonPressed</c> polling loop.
    /// - Never manipulates <c>XRLoader</c>, <c>StopSubsystems()</c>, <c>DeinitializeLoader()</c>,
    ///   <c>VRModeManager.ToggleCardboardVR()</c>, <c>Application.Quit()</c>, or <c>SceneManager</c> directly.
    /// - Routes Cardboard <c>X</c> events only while the Cardboard VR session is active and not already stopping.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-5)]
    public sealed class OrbitalCardboardCloseButtonHandler : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private OrbitalXRSessionManager sessionManager;
        [SerializeField] private MonoBehaviour exitHandler;

        private IOrbitalCardboardCloseButtonSource _injectedCloseSource;
        private IOrbitalVRExitHandler _injectedExitHandler;
        private IOrbitalCardboardCloseButtonSource _subscribedCloseSource;
        private bool _warnedMissingExitHandler;

        public OrbitalXRSessionManager SessionManager => sessionManager;
        public bool IsSubscribedToCloseSource => _subscribedCloseSource != null;
        public int CloseEventsObservedCount { get; private set; }
        public int CloseExitRequestedCount { get; private set; }
        public int IgnoredCloseEventsCount { get; private set; }

        public event Action OnCloseExitRequested;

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
            if (isActiveAndEnabled && _subscribedCloseSource == null)
            {
                Subscribe();
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnCloseExitRequested = null;
        }

        /// <summary>
        /// Injects deterministic close-button source and exit handler dependencies without
        /// creating duplicate subscriptions.
        /// </summary>
        public void Configure(
            IOrbitalCardboardCloseButtonSource closeButtonSource,
            IOrbitalVRExitHandler handler)
        {
            Unsubscribe();
            _warnedMissingExitHandler = false;

            _injectedCloseSource = closeButtonSource;
            sessionManager = closeButtonSource as OrbitalXRSessionManager;

            _injectedExitHandler = handler;
            exitHandler = handler as MonoBehaviour;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void ResolveDependencies()
        {
            if (_injectedCloseSource == null && (sessionManager == null || sessionManager.IsDuplicateInstance))
            {
                OrbitalXRSessionManager live = OrbitalXRSessionManager.Instance;
                if (live != null && !live.IsDuplicateInstance)
                {
                    sessionManager = live;
                }
                else
                {
                    OrbitalXRSessionManager[] candidates =
                        FindObjectsByType<OrbitalXRSessionManager>(FindObjectsSortMode.None);
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (candidates[i] != null && !candidates[i].IsDuplicateInstance)
                        {
                            sessionManager = candidates[i];
                            break;
                        }
                    }
                }
            }

            if (_injectedExitHandler == null && exitHandler == null)
            {
                IOrbitalVRExitHandler localHandler = GetComponent<IOrbitalVRExitHandler>();
                if (localHandler is MonoBehaviour mb)
                {
                    exitHandler = mb;
                }
                else
                {
                    OrbitalVRExitCoordinator coordinator = FindFirstObjectByType<OrbitalVRExitCoordinator>();
                    if (coordinator != null)
                    {
                        exitHandler = coordinator;
                    }
                }
            }
        }

        private IOrbitalCardboardCloseButtonSource ResolveCloseButtonSource()
        {
            if (_injectedCloseSource != null)
            {
                if (_injectedCloseSource is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedCloseSource = null;
                }
                else
                {
                    return _injectedCloseSource;
                }
            }

            if (sessionManager == null || sessionManager.IsDuplicateInstance)
            {
                OrbitalXRSessionManager live = OrbitalXRSessionManager.Instance;
                if (live != null && !live.IsDuplicateInstance)
                {
                    sessionManager = live;
                }
                else
                {
                    OrbitalXRSessionManager[] candidates =
                        FindObjectsByType<OrbitalXRSessionManager>(FindObjectsSortMode.None);
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (candidates[i] != null && !candidates[i].IsDuplicateInstance)
                        {
                            sessionManager = candidates[i];
                            break;
                        }
                    }
                }
            }

            return sessionManager;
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
                IOrbitalVRExitHandler local = GetComponent<IOrbitalVRExitHandler>();
                if (local is MonoBehaviour localMb)
                {
                    exitHandler = localMb;
                }
            }

            return exitHandler as IOrbitalVRExitHandler;
        }

        private void Subscribe()
        {
            IOrbitalCardboardCloseButtonSource source = ResolveCloseButtonSource();
            if (source == null)
            {
                return;
            }

            if (ReferenceEquals(_subscribedCloseSource, source))
            {
                return;
            }

            Unsubscribe();
            source.OnCloseButtonPressed += HandleCloseButtonPressed;
            _subscribedCloseSource = source;
        }

        private void Unsubscribe()
        {
            if (_subscribedCloseSource == null)
            {
                return;
            }

            if (!(_subscribedCloseSource is UnityEngine.Object unityObj && unityObj == null))
            {
                _subscribedCloseSource.OnCloseButtonPressed -= HandleCloseButtonPressed;
            }

            _subscribedCloseSource = null;
        }

        private void HandleCloseButtonPressed()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            CloseEventsObservedCount++;

            IOrbitalCardboardCloseButtonSource source = ResolveCloseButtonSource();
            if (source == null || !source.IsCardboardSessionActiveForClose)
            {
                IgnoredCloseEventsCount++;
                return;
            }

            IOrbitalVRExitHandler handler = ResolveExitHandler();
            if (handler == null || (handler is UnityEngine.Object unityHandler && unityHandler == null))
            {
                if (!_warnedMissingExitHandler)
                {
                    _warnedMissingExitHandler = true;
                    Debug.LogWarning(
                        "[OrbitalCardboardCloseButtonHandler] Missing IOrbitalVRExitHandler / OrbitalVRExitCoordinator reference.",
                        this);
                }
                return;
            }

            if (handler.IsExitInProgress || handler.HasTriggeredPreFlightLoad)
            {
                IgnoredCloseEventsCount++;
                return;
            }

            CloseExitRequestedCount++;
            OnCloseExitRequested?.Invoke();
            handler.RequestExitToPreFlight();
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
