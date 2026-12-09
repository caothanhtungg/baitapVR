using System;
using UnityEngine;

namespace ORBITAL.Input
{
    /// <summary>
    /// Mutually exclusive foreground input contexts managed by <see cref="OrbitalInputRouter"/>.
    /// VR-level comfort/lifecycle requests (Recenter, ToggleVR) are orthogonal and routed via the VR map.
    /// </summary>
    public enum OrbitalInputContext
    {
        /// <summary>
        /// Neither UI nor Gameplay actions are active (for example, during transitions).
        /// </summary>
        None = 0,

        /// <summary>
        /// Menu, pre-flight, settings, or modal World Space UI owns physical confirmation and navigation.
        /// </summary>
        UI = 1,

        /// <summary>
        /// Observatory exploration, journey, or builder 3D interaction owns physical confirmation.
        /// </summary>
        Gameplay = 2,

        /// <summary>
        /// Active VR immersion context where VR-only comfort actions (Recenter) and ToggleVR are enabled,
        /// while UI navigation/submission and Gameplay actions are disabled.
        /// </summary>
        VR = 3
    }

    /// <summary>
    /// High-level physical input device categories tracked without exposing Input System internals.
    /// </summary>
    public enum PhysicalInputDeviceType
    {
        None = 0,
        Gamepad = 1,
        Keyboard = 2,
        Mouse = 3,
        Touchscreen = 4
    }

    /// <summary>
    /// Public input contract consumed by future ORBITAL UI, Gaze, Observatory, and Cardboard systems.
    /// Subscribers must unsubscribe from all events in OnDisable/OnDestroy to prevent handler leaks.
    /// </summary>
    public interface IOrbitalInputService
    {
        OrbitalInputContext CurrentContext { get; }
        PhysicalInputDeviceType ActivePhysicalDevice { get; }
        bool IsInitialized { get; }

        bool IsGamepadConnected { get; }
        bool IsKeyboardConnected { get; }
        bool IsMouseConnected { get; }
        bool IsTouchscreenConnected { get; }
        string ActiveGamepadName { get; }

        /// <summary>
        /// Gaze targeting/highlighting remains available throughout the experience even when Dwell is suppressed.
        /// </summary>
        bool IsGazeTargetingAllowed { get; }

        /// <summary>
        /// Whether automatic Gaze Dwell selection is enabled in user preferences.
        /// </summary>
        bool IsGazeDwellEnabled { get; }

        /// <summary>
        /// Configured Gaze Dwell confirmation duration in seconds (independent of suppression duration).
        /// </summary>
        float GazeDwellDuration { get; }

        /// <summary>
        /// Configured duration in seconds that physical input suppresses automatic Gaze Dwell.
        /// </summary>
        float PhysicalSuppressionDuration { get; }

        /// <summary>
        /// True while automatic Gaze Dwell is temporarily suppressed following physical input.
        /// </summary>
        bool IsGazeDwellSuppressed { get; }

        /// <summary>
        /// True only when Gaze Dwell is enabled AND not currently suppressed by recent physical input.
        /// </summary>
        bool ShouldAllowGazeDwell { get; }

        /// <summary>
        /// Remaining suppression time in seconds, or 0 if not suppressed.
        /// </summary>
        float RemainingDwellSuppressionSeconds { get; }

        /// <summary>
        /// True while VR-level request routing is enabled (master switch for ToggleVR/Recenter).
        /// </summary>
        bool AreVRActionsEnabled { get; }

        /// <summary>
        /// True when ToggleVR is currently available (enabled in UI and VR contexts).
        /// </summary>
        bool IsToggleVRAvailable { get; }

        /// <summary>
        /// True when Recenter is currently available (enabled only in VR context).
        /// </summary>
        bool IsRecenterAvailable { get; }

        // Context & device state events
        event Action<OrbitalInputContext, OrbitalInputContext> OnContextChanged;
        event Action<PhysicalInputDeviceType> OnActivePhysicalDeviceChanged;
        event Action OnConnectedDevicesChanged;
        event Action<bool> OnGazeDwellSuppressionChanged;

        // UI context events
        event Action<Vector2> OnUINavigate;
        event Action OnUISubmit;
        event Action OnUICancel;
        event Action<Vector2> OnUIPoint;
        event Action OnUIClick;
        event Action<Vector2> OnUIScroll;

        // Gameplay context events
        event Action OnGameplayInteract;
        event Action OnGameplayBack;
        event Action OnGameplayPause;

        // VR context events (request-only; router never invokes Cardboard APIs directly)
        event Action OnRecenterRequested;
        event Action OnToggleVRRequested;

        void SetContext(OrbitalInputContext context);
        void SetVRActionsEnabled(bool enabled);
        void SetGazeDwellEnabled(bool enabled);
        void SetGazeDwellDuration(float seconds);
        void SetPhysicalSuppressionDuration(float seconds);
        void ClearDwellSuppression();
    }
}
