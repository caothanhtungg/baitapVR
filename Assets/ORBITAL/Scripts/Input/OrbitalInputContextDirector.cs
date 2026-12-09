using System;
using UnityEngine;

namespace ORBITAL.Input
{
    /// <summary>
    /// Scene MonoBehaviour hosting <see cref="OrbitalInputContextController"/> for <see cref="OrbitalInputRouter"/>.
    /// Owns explicit application context transitions (UI, Gameplay, VR, None) with clean Enable/Disable/Destroy
    /// lifecycle safety, without touching Cardboard APIs, creating duplicate routers, or reading gaze state.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-35)]
    public sealed class OrbitalInputContextDirector : MonoBehaviour, IOrbitalInputContextController
    {
        [Header("Dependencies")]
        [SerializeField] private OrbitalInputRouter inputRouter;

        [Header("Initial Application State")]
        [SerializeField] private bool initialMenuOpen = true;
        [SerializeField] private bool allowAutoEnterVRWhenMenuClosed = false;

        private OrbitalInputContextController _controller;
        private IOrbitalInputService _configuredService;
        private bool _isSubscribed;

        public OrbitalInputRouter InputRouter => inputRouter;
        public OrbitalInputContextController Controller => _controller;

        public OrbitalInputContext CurrentContext =>
            _controller != null ? _controller.CurrentContext :
            (_configuredService != null ? _configuredService.CurrentContext :
            (inputRouter != null ? inputRouter.CurrentContext : OrbitalInputContext.None));

        public OrbitalInputContext BaseApplicationContext =>
            _controller != null ? _controller.BaseApplicationContext :
            (initialMenuOpen ? OrbitalInputContext.UI : OrbitalInputContext.Gameplay);

        public OrbitalInputContext PreviousContextBeforeVR =>
            _controller != null ? _controller.PreviousContextBeforeVR : OrbitalInputContext.UI;

        public bool IsMenuOpen => _controller != null ? _controller.IsMenuOpen : initialMenuOpen;
        public bool IsVRSessionActive => _controller != null && _controller.IsVRSessionActive;
        public bool IsSuspended => _controller != null && _controller.IsSuspended;

        public bool AllowAutoEnterVRWhenMenuClosed
        {
            get => _controller != null ? _controller.AllowAutoEnterVRWhenMenuClosed : allowAutoEnterVRWhenMenuClosed;
            set
            {
                allowAutoEnterVRWhenMenuClosed = value;
                if (_controller != null)
                {
                    _controller.AllowAutoEnterVRWhenMenuClosed = value;
                }
            }
        }

        public event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;

        private void Awake()
        {
            ResolveRouter();
        }

        private void OnEnable()
        {
            AttachController();
        }

        private void OnDisable()
        {
            DetachController();
        }

        private void OnDestroy()
        {
            TeardownController();
        }

        /// <summary>
        /// Explicitly injects an <see cref="IOrbitalInputService"/> (for example in EditMode unit tests)
        /// without requiring a duplicate <see cref="OrbitalInputRouter"/> instance.
        /// </summary>
        public void Configure(
            IOrbitalInputService inputService,
            bool menuOpen = true,
            bool autoEnterVRWhenMenuClosed = false)
        {
            TeardownController();

            _configuredService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            initialMenuOpen = menuOpen;
            allowAutoEnterVRWhenMenuClosed = autoEnterVRWhenMenuClosed;

            if (isActiveAndEnabled)
            {
                AttachController();
            }
        }

        public bool EnterUI()
        {
            return EnsureAttachedForCall() && _controller.EnterUI();
        }

        public bool EnterGameplay()
        {
            return EnsureAttachedForCall() && _controller.EnterGameplay();
        }

        public bool EnterVR()
        {
            return EnsureAttachedForCall() && _controller.EnterVR();
        }

        public bool ExitVR()
        {
            return EnsureAttachedForCall() && _controller.ExitVR();
        }

        public bool SuspendToNone()
        {
            return EnsureAttachedForCall() && _controller.SuspendToNone();
        }

        public bool ResumeFromSuspend()
        {
            return EnsureAttachedForCall() && _controller.ResumeFromSuspend();
        }

        public void NotifyVRSessionStateChanged(bool isVRSessionActive)
        {
            if (EnsureAttachedForCall())
            {
                _controller.NotifyVRSessionStateChanged(isVRSessionActive);
            }
        }

        private void ResolveRouter()
        {
            if (_configuredService != null)
            {
                if (_configuredService is UnityEngine.Object unityObj && unityObj == null)
                {
                    _configuredService = null;
                }
                else
                {
                    return;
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
        }

        private IOrbitalInputService ResolveService()
        {
            ResolveRouter();
            return _configuredService ?? inputRouter;
        }

        private bool EnsureAttachedForCall()
        {
            if (!isActiveAndEnabled)
            {
                return false;
            }

            if (_controller == null || !_isSubscribed)
            {
                AttachController();
            }

            return _controller != null && _isSubscribed;
        }

        private void AttachController()
        {
            IOrbitalInputService service = ResolveService();
            if (service == null)
            {
                return;
            }

            if (_controller == null)
            {
                _controller = new OrbitalInputContextController(
                    service,
                    initialMenuOpen,
                    allowAutoEnterVRWhenMenuClosed);
            }
            else
            {
                _controller.AllowAutoEnterVRWhenMenuClosed = allowAutoEnterVRWhenMenuClosed;
                _controller.Attach();
            }

            if (!_isSubscribed)
            {
                _controller.OnLifecycleTransition += ForwardLifecycleTransition;
                _isSubscribed = true;
            }
        }

        private void DetachController()
        {
            if (_controller == null)
            {
                _isSubscribed = false;
                return;
            }

            if (_isSubscribed)
            {
                _controller.OnLifecycleTransition -= ForwardLifecycleTransition;
                _isSubscribed = false;
            }

            _controller.Detach();
        }

        private void TeardownController()
        {
            DetachController();
            if (_controller != null)
            {
                _controller.Dispose();
                _controller = null;
            }
        }

        private void ForwardLifecycleTransition(OrbitalContextTransitionInfo info)
        {
            OnLifecycleTransition?.Invoke(info);
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
