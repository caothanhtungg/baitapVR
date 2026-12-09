using System;

namespace ORBITAL.Input
{
    /// <summary>
    /// Reason recorded for a runtime input context transition managed by
    /// <see cref="IOrbitalInputContextController"/>.
    /// </summary>
    public enum OrbitalContextTransitionReason
    {
        InitialSync = 0,
        EnterUI = 1,
        EnterGameplay = 2,
        EnterVR = 3,
        ExitVR = 4,
        VRSessionStarted = 5,
        VRSessionEnded = 6,
        Suspend = 7,
        Resume = 8,
        ExternalSync = 9
    }

    /// <summary>
    /// Snapshot describing a completed context transition.
    /// </summary>
    public readonly struct OrbitalContextTransitionInfo
    {
        public OrbitalInputContext PreviousContext { get; }
        public OrbitalInputContext NextContext { get; }
        public OrbitalContextTransitionReason Reason { get; }

        public OrbitalContextTransitionInfo(
            OrbitalInputContext previousContext,
            OrbitalInputContext nextContext,
            OrbitalContextTransitionReason reason)
        {
            PreviousContext = previousContext;
            NextContext = nextContext;
            Reason = reason;
        }
    }

    /// <summary>
    /// High-level runtime input context transition contract decoupled from scene visuals and XR SDKs.
    /// Arbitrates UI, Gameplay, VR, and None transitions while preserving previous-context restoration.
    /// </summary>
    public interface IOrbitalInputContextController
    {
        OrbitalInputContext CurrentContext { get; }
        OrbitalInputContext BaseApplicationContext { get; }
        OrbitalInputContext PreviousContextBeforeVR { get; }
        bool IsMenuOpen { get; }
        bool IsVRSessionActive { get; }
        bool IsSuspended { get; }
        bool AllowAutoEnterVRWhenMenuClosed { get; set; }

        event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;

        bool EnterUI();
        bool EnterGameplay();
        bool EnterVR();
        bool ExitVR();
        bool SuspendToNone();
        bool ResumeFromSuspend();
        void NotifyVRSessionStateChanged(bool isVRSessionActive);
    }

    /// <summary>
    /// Pure-C# state coordinator driving explicit runtime context transitions on <see cref="IOrbitalInputService"/>.
    /// Guarantees:
    /// - Keeps initial UI context intact when menu UI is active.
    /// - Restores the exact pre-VR foreground context (UI or Gameplay) when leaving VR.
    /// - Suppresses duplicate transitions and re-entrant notification loops.
    /// - Never relies on gaze target visibility or dwell activation to mutate context.
    /// </summary>
    public sealed class OrbitalInputContextController : IOrbitalInputContextController, IDisposable
    {
        private readonly IOrbitalInputService _inputService;
        private bool _isAttached;
        private bool _isApplyingContext;
        private bool _isDisposed;

        private OrbitalInputContext _baseApplicationContext;
        private OrbitalInputContext _previousContextBeforeVR;
        private OrbitalInputContext _previousContextBeforeSuspend;
        private bool _isMenuOpen;
        private bool _isVRSessionActive;
        private bool _isSuspended;

        public OrbitalInputContext CurrentContext =>
            _inputService != null ? _inputService.CurrentContext : OrbitalInputContext.None;

        public OrbitalInputContext BaseApplicationContext => _baseApplicationContext;
        public OrbitalInputContext PreviousContextBeforeVR => _previousContextBeforeVR;
        public bool IsMenuOpen => _isMenuOpen;
        public bool IsVRSessionActive => _isVRSessionActive;
        public bool IsSuspended => _isSuspended;
        public bool AllowAutoEnterVRWhenMenuClosed { get; set; }

        public event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;

        public OrbitalInputContextController(
            IOrbitalInputService inputService,
            bool initialMenuOpen = true,
            bool allowAutoEnterVRWhenMenuClosed = false)
        {
            _inputService = inputService ?? throw new ArgumentNullException(nameof(inputService));
            _isMenuOpen = initialMenuOpen;
            AllowAutoEnterVRWhenMenuClosed = allowAutoEnterVRWhenMenuClosed;

            OrbitalInputContext current = _inputService.CurrentContext;
            if (current == OrbitalInputContext.None)
            {
                _baseApplicationContext = initialMenuOpen ? OrbitalInputContext.UI : OrbitalInputContext.Gameplay;
                _previousContextBeforeVR = _baseApplicationContext;
                _previousContextBeforeSuspend = _baseApplicationContext;
            }
            else if (current == OrbitalInputContext.VR)
            {
                _baseApplicationContext = initialMenuOpen ? OrbitalInputContext.UI : OrbitalInputContext.Gameplay;
                _previousContextBeforeVR = _baseApplicationContext;
                _previousContextBeforeSuspend = OrbitalInputContext.VR;
            }
            else
            {
                _baseApplicationContext = current;
                _previousContextBeforeVR = current;
                _previousContextBeforeSuspend = current;
            }

            Attach();
        }

        public void Attach()
        {
            if (_isDisposed || _isAttached)
            {
                return;
            }

            _inputService.OnContextChanged += HandleServiceContextChanged;
            _isAttached = true;
        }

        public void Detach()
        {
            if (!_isAttached)
            {
                return;
            }

            _inputService.OnContextChanged -= HandleServiceContextChanged;
            _isAttached = false;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            Detach();
            OnLifecycleTransition = null;
            _isDisposed = true;
        }

        /// <summary>
        /// Transitions into menu interaction (<see cref="OrbitalInputContext.UI"/>).
        /// Marks the menu open so an active Cardboard XR session will not disrupt menu navigation.
        /// </summary>
        public bool EnterUI()
        {
            if (_isDisposed)
            {
                return false;
            }

            _isMenuOpen = true;
            _isSuspended = false;
            _baseApplicationContext = OrbitalInputContext.UI;
            _previousContextBeforeVR = OrbitalInputContext.UI;

            return ApplyTargetContext(OrbitalInputContext.UI, OrbitalContextTransitionReason.EnterUI);
        }

        /// <summary>
        /// Transitions into active 3D gameplay (<see cref="OrbitalInputContext.Gameplay"/>).
        /// Must be called only by an explicit gameplay entry flow, never by gaze detection.
        /// </summary>
        public bool EnterGameplay()
        {
            if (_isDisposed)
            {
                return false;
            }

            _isMenuOpen = false;
            _isSuspended = false;
            _baseApplicationContext = OrbitalInputContext.Gameplay;
            _previousContextBeforeVR = OrbitalInputContext.Gameplay;

            return ApplyTargetContext(OrbitalInputContext.Gameplay, OrbitalContextTransitionReason.EnterGameplay);
        }

        /// <summary>
        /// Explicitly enters VR-specific controls (<see cref="OrbitalInputContext.VR"/>),
        /// recording the non-VR context to restore upon exit.
        /// </summary>
        public bool EnterVR()
        {
            return EnterVRWithReason(OrbitalContextTransitionReason.EnterVR);
        }

        /// <summary>
        /// Exits <see cref="OrbitalInputContext.VR"/> and restores the previous non-VR application context
        /// (<see cref="OrbitalInputContext.UI"/> or <see cref="OrbitalInputContext.Gameplay"/>).
        /// </summary>
        public bool ExitVR()
        {
            return ExitVRWithReason(OrbitalContextTransitionReason.ExitVR);
        }

        /// <summary>
        /// Temporarily suspends input routing to <see cref="OrbitalInputContext.None"/> while remembering
        /// the current context for <see cref="ResumeFromSuspend"/>.
        /// </summary>
        public bool SuspendToNone()
        {
            if (_isDisposed || _isSuspended)
            {
                return false;
            }

            OrbitalInputContext current = CurrentContext;
            _previousContextBeforeSuspend = current != OrbitalInputContext.None
                ? current
                : ResolveSafeFallbackContext();
            _isSuspended = true;

            return ApplyTargetContext(OrbitalInputContext.None, OrbitalContextTransitionReason.Suspend);
        }

        /// <summary>
        /// Restores the context active immediately before <see cref="SuspendToNone"/>.
        /// </summary>
        public bool ResumeFromSuspend()
        {
            if (_isDisposed || !_isSuspended)
            {
                return false;
            }

            _isSuspended = false;
            OrbitalInputContext target = _previousContextBeforeSuspend != OrbitalInputContext.None
                ? _previousContextBeforeSuspend
                : ResolveSafeFallbackContext();

            return ApplyTargetContext(target, OrbitalContextTransitionReason.Resume);
        }

        /// <summary>
        /// Processes Cardboard/XR session activation notifications without hijacking active menus
        /// or breaking existing UI/Gameplay ownership unless explicitly permitted when no menu is open.
        /// </summary>
        public void NotifyVRSessionStateChanged(bool isVRSessionActive)
        {
            if (_isDisposed || _isVRSessionActive == isVRSessionActive)
            {
                return;
            }

            _isVRSessionActive = isVRSessionActive;

            if (isVRSessionActive)
            {
                // Never override active menu UI or Gameplay unless explicitly configured AND no menu is open.
                if (AllowAutoEnterVRWhenMenuClosed && !_isMenuOpen && !_isSuspended)
                {
                    EnterVRWithReason(OrbitalContextTransitionReason.VRSessionStarted);
                }
                return;
            }

            // Leaving active Cardboard VR must restore the pre-VR application context if currently in VR.
            if (CurrentContext == OrbitalInputContext.VR)
            {
                ExitVRWithReason(OrbitalContextTransitionReason.VRSessionEnded);
            }
            else if (_isSuspended && _previousContextBeforeSuspend == OrbitalInputContext.VR)
            {
                _previousContextBeforeSuspend = ResolveSafeFallbackContext();
            }
        }

        private bool EnterVRWithReason(OrbitalContextTransitionReason reason)
        {
            if (_isDisposed)
            {
                return false;
            }

            OrbitalInputContext current = CurrentContext;
            if (current == OrbitalInputContext.VR && !_isSuspended)
            {
                return false;
            }

            OrbitalInputContext restoreTarget = current != OrbitalInputContext.None && current != OrbitalInputContext.VR
                ? current
                : (_isSuspended && _previousContextBeforeSuspend != OrbitalInputContext.VR && _previousContextBeforeSuspend != OrbitalInputContext.None
                    ? _previousContextBeforeSuspend
                    : ResolveSafeFallbackContext());

            _previousContextBeforeVR = restoreTarget;
            _baseApplicationContext = restoreTarget;
            _isSuspended = false;

            return ApplyTargetContext(OrbitalInputContext.VR, reason);
        }

        private bool ExitVRWithReason(OrbitalContextTransitionReason reason)
        {
            if (_isDisposed)
            {
                return false;
            }

            if (CurrentContext != OrbitalInputContext.VR)
            {
                if (_isSuspended && _previousContextBeforeSuspend == OrbitalInputContext.VR)
                {
                    _previousContextBeforeSuspend = ResolveSafeFallbackContext();
                }
                return false;
            }

            OrbitalInputContext restoreTarget = ResolveSafeFallbackContext();
            _isMenuOpen = restoreTarget == OrbitalInputContext.UI;
            _baseApplicationContext = restoreTarget;
            _isSuspended = false;

            return ApplyTargetContext(restoreTarget, reason);
        }

        private OrbitalInputContext ResolveSafeFallbackContext()
        {
            if (_previousContextBeforeVR == OrbitalInputContext.UI ||
                _previousContextBeforeVR == OrbitalInputContext.Gameplay)
            {
                return _previousContextBeforeVR;
            }

            if (_baseApplicationContext == OrbitalInputContext.UI ||
                _baseApplicationContext == OrbitalInputContext.Gameplay)
            {
                return _baseApplicationContext;
            }

            return OrbitalInputContext.UI;
        }

        private bool ApplyTargetContext(OrbitalInputContext target, OrbitalContextTransitionReason reason)
        {
            OrbitalInputContext previous = CurrentContext;
            if (previous == target)
            {
                return false;
            }

            _isApplyingContext = true;
            try
            {
                _inputService.SetContext(target);
            }
            finally
            {
                _isApplyingContext = false;
            }

            OrbitalInputContext actualNext = CurrentContext;
            if (actualNext == previous)
            {
                return false;
            }

            OnLifecycleTransition?.Invoke(new OrbitalContextTransitionInfo(previous, actualNext, reason));
            return true;
        }

        private void HandleServiceContextChanged(OrbitalInputContext previous, OrbitalInputContext current)
        {
            if (_isApplyingContext || _isDisposed)
            {
                return;
            }

            // Stay synchronized passively if an external caller invokes SetContext directly.
            if (current == OrbitalInputContext.UI)
            {
                _isMenuOpen = true;
                _isSuspended = false;
                _baseApplicationContext = OrbitalInputContext.UI;
                _previousContextBeforeVR = OrbitalInputContext.UI;
            }
            else if (current == OrbitalInputContext.Gameplay)
            {
                _isMenuOpen = false;
                _isSuspended = false;
                _baseApplicationContext = OrbitalInputContext.Gameplay;
                _previousContextBeforeVR = OrbitalInputContext.Gameplay;
            }
            else if (current == OrbitalInputContext.VR)
            {
                if (previous == OrbitalInputContext.UI || previous == OrbitalInputContext.Gameplay)
                {
                    _previousContextBeforeVR = previous;
                    _baseApplicationContext = previous;
                }
                _isSuspended = false;
            }
            else if (current == OrbitalInputContext.None)
            {
                if (previous != OrbitalInputContext.None)
                {
                    _previousContextBeforeSuspend = previous;
                }
                _isSuspended = true;
            }

            OnLifecycleTransition?.Invoke(
                new OrbitalContextTransitionInfo(previous, current, OrbitalContextTransitionReason.ExternalSync));
        }
    }
}
