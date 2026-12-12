using System;
using ORBITAL.Input;

namespace ORBITAL.Gaze
{
    /// <summary>
    /// High-level categories of gaze targets evaluated by <see cref="OrbitalDwellController"/>.
    /// </summary>
    public enum OrbitalGazeTargetCategory
    {
        None = 0,
        UIButton = 1,
        Gameplay3D = 2
    }

    /// <summary>
    /// Explicit opt-in policy controlling which target categories are eligible for gaze dwell
    /// while <see cref="OrbitalInputContext.VR"/> is active. Defaults to <see cref="None"/> (all blocked).
    /// </summary>
    [Flags]
    public enum OrbitalVRDwellPolicy
    {
        None = 0,
        AllowUIButton = 1 << 0,
        AllowGameplay3D = 1 << 1
    }

    /// <summary>
    /// Immutable value type representing a detected gaze target with a stable caller-supplied identity.
    /// </summary>
    public readonly struct OrbitalGazeTarget : IEquatable<OrbitalGazeTarget>
    {
        public static OrbitalGazeTarget None => default;

        public int TargetId { get; }
        public OrbitalGazeTargetCategory Category { get; }
        public bool IsValid => TargetId != 0 && Category != OrbitalGazeTargetCategory.None;

        public OrbitalGazeTarget(int targetId, OrbitalGazeTargetCategory category)
        {
            if (targetId == 0 || category == OrbitalGazeTargetCategory.None)
            {
                TargetId = 0;
                Category = OrbitalGazeTargetCategory.None;
            }
            else
            {
                TargetId = targetId;
                Category = category;
            }
        }

        public bool Equals(OrbitalGazeTarget other) =>
            TargetId == other.TargetId && Category == other.Category;

        public override bool Equals(object obj) =>
            obj is OrbitalGazeTarget other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (TargetId * 397) ^ (int)Category;
            }
        }

        public static bool operator ==(OrbitalGazeTarget left, OrbitalGazeTarget right) => left.Equals(right);
        public static bool operator !=(OrbitalGazeTarget left, OrbitalGazeTarget right) => !left.Equals(right);
    }

    /// <summary>
    /// Configuration for <see cref="OrbitalDwellController"/>.
    /// Note: Physical-input suppression timing remains owned exclusively by <c>OrbitalInputRouter</c>
    /// (default 1.75s); this config intentionally does not introduce a competing suppression timer.
    /// </summary>
    public readonly struct OrbitalDwellConfig
    {
        public const float DefaultDwellDurationSeconds = 1.75f;
        public const float DefaultLatchDisengagementSeconds = 0.25f;

        public float DwellDurationSeconds { get; }
        public float LatchDisengagementSeconds { get; }
        public bool ReleaseLatchOnDifferentTarget { get; }
        public OrbitalVRDwellPolicy VRContextPolicy { get; }

        public static OrbitalDwellConfig Default => new OrbitalDwellConfig(
            DefaultDwellDurationSeconds,
            DefaultLatchDisengagementSeconds,
            releaseLatchOnDifferentTarget: true,
            vrContextPolicy: OrbitalVRDwellPolicy.None);

        public OrbitalDwellConfig(
            float dwellDurationSeconds,
            float latchDisengagementSeconds = DefaultLatchDisengagementSeconds,
            bool releaseLatchOnDifferentTarget = true,
            OrbitalVRDwellPolicy vrContextPolicy = OrbitalVRDwellPolicy.None)
        {
            ValidatePositiveDuration(dwellDurationSeconds, nameof(dwellDurationSeconds));
            ValidateNonNegativeDuration(latchDisengagementSeconds, nameof(latchDisengagementSeconds));

            DwellDurationSeconds = dwellDurationSeconds;
            LatchDisengagementSeconds = latchDisengagementSeconds;
            ReleaseLatchOnDifferentTarget = releaseLatchOnDifferentTarget;
            VRContextPolicy = vrContextPolicy;
        }

        internal static void ValidatePositiveDuration(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    paramName,
                    value,
                    "Dwell duration must be a finite value strictly greater than zero.");
            }
        }

        internal static void ValidateNonNegativeDuration(float value, string paramName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
            {
                throw new ArgumentOutOfRangeException(
                    paramName,
                    value,
                    "Disengagement duration must be a finite value greater than or equal to zero.");
            }
        }
    }

    /// <summary>
    /// Snapshot returned by <see cref="OrbitalDwellController.Update"/> describing current dwell state
    /// and whether a single intentional activation occurred on this update step.
    /// </summary>
    public readonly struct OrbitalDwellUpdateResult
    {
        public bool Activated { get; }
        public OrbitalGazeTarget ActivatedTarget { get; }
        public float Progress { get; }
        public bool IsEligible { get; }
        public bool IsLatched { get; }
        public bool IsSuppressed { get; }

        public OrbitalDwellUpdateResult(
            bool activated,
            OrbitalGazeTarget activatedTarget,
            float progress,
            bool isEligible,
            bool isLatched,
            bool isSuppressed)
        {
            Activated = activated;
            ActivatedTarget = activatedTarget;
            Progress = progress;
            IsEligible = isEligible;
            IsLatched = isLatched;
            IsSuppressed = isSuppressed;
        }
    }

    /// <summary>
    /// Pure C# dwell state machine for ORBITAL gaze interaction.
    /// Manages dwell timing, context eligibility, physical-input suppression resets,
    /// target transitions, and re-entry latching without referencing UnityEngine, UI,
    /// EventSystem, InputSystem, or Cardboard APIs.
    /// </summary>
    public sealed class OrbitalDwellController
    {
        private OrbitalDwellConfig _config;
        private OrbitalInputContext _context;
        private bool _isDwellEnabled;
        private bool _isSuppressed;

        private OrbitalGazeTarget _currentTarget;
        private float _elapsedSeconds;

        private bool _hasLatchedTarget;
        private int _latchedTargetId;
        private float _disengagementElapsedSeconds;

        public OrbitalDwellController()
            : this(OrbitalDwellConfig.Default)
        {
        }

        public OrbitalDwellController(OrbitalDwellConfig config)
        {
            // Defend against default(OrbitalDwellConfig) which would have 0 duration.
            OrbitalDwellConfig.ValidatePositiveDuration(config.DwellDurationSeconds, nameof(config));
            OrbitalDwellConfig.ValidateNonNegativeDuration(config.LatchDisengagementSeconds, nameof(config));

            _config = config;
            _context = OrbitalInputContext.None;
            _isDwellEnabled = true;
            _isSuppressed = false;
            _currentTarget = OrbitalGazeTarget.None;
        }

        public OrbitalDwellConfig Config => _config;
        public float DwellDurationSeconds => _config.DwellDurationSeconds;
        public float LatchDisengagementSeconds => _config.LatchDisengagementSeconds;
        public OrbitalVRDwellPolicy VRContextPolicy => _config.VRContextPolicy;

        public OrbitalInputContext CurrentContext => _context;
        public OrbitalGazeTarget CurrentTarget => _currentTarget;
        public bool IsDwellEnabled => _isDwellEnabled;
        public bool IsSuppressed => _isSuppressed;
        public float ElapsedSeconds => _elapsedSeconds;

        /// <summary>
        /// Normalized dwell progress clamped strictly to [0.0, 1.0].
        /// </summary>
        public float NormalizedProgress =>
            Clamp01(_elapsedSeconds / _config.DwellDurationSeconds);

        /// <summary>
        /// True when the currently targeted object is latched against immediate reactivation.
        /// </summary>
        public bool IsCurrentTargetLatched =>
            _hasLatchedTarget && _currentTarget.IsValid && _currentTarget.TargetId == _latchedTargetId;

        /// <summary>
        /// Explicit single-trigger-per-hover lock state for Gaze dwell.
        /// Remains true until gaze exits the current target.
        /// </summary>
        public bool HasTriggeredThisHover => IsCurrentTargetLatched;

        /// <summary>
        /// True when any target currently holds an active re-entry latch (including while disengaging).
        /// </summary>
        public bool HasActiveLatch => _hasLatchedTarget;

        /// <summary>
        /// True when the current target is allowed to accumulate dwell in the active context
        /// and is neither suppressed nor latched.
        /// </summary>
        public bool IsCurrentTargetEligible =>
            _isDwellEnabled &&
            !_isSuppressed &&
            _currentTarget.IsValid &&
            !IsCurrentTargetLatched &&
            IsCategoryPermittedInContext(_context, _currentTarget.Category);

        public void SetDwellDuration(float seconds)
        {
            OrbitalDwellConfig.ValidatePositiveDuration(seconds, nameof(seconds));
            _config = new OrbitalDwellConfig(
                seconds,
                _config.LatchDisengagementSeconds,
                _config.ReleaseLatchOnDifferentTarget,
                _config.VRContextPolicy);

            if (_elapsedSeconds > seconds)
            {
                _elapsedSeconds = seconds;
            }
        }

        public void SetVRContextPolicy(OrbitalVRDwellPolicy policy)
        {
            if (_config.VRContextPolicy == policy)
            {
                return;
            }

            _config = new OrbitalDwellConfig(
                _config.DwellDurationSeconds,
                _config.LatchDisengagementSeconds,
                _config.ReleaseLatchOnDifferentTarget,
                policy);

            if (!IsCurrentTargetEligible)
            {
                _elapsedSeconds = 0f;
            }
        }

        public void SetDwellEnabled(bool isEnabled)
        {
            if (_isDwellEnabled == isEnabled)
            {
                return;
            }

            _isDwellEnabled = isEnabled;
            if (!_isDwellEnabled)
            {
                _elapsedSeconds = 0f;
            }
        }

        public void SetContext(OrbitalInputContext context)
        {
            if (_context == context)
            {
                return;
            }

            _context = context;
            // Never carry partial dwell progress across context transitions.
            _elapsedSeconds = 0f;
        }

        /// <summary>
        /// Updates physical-input suppression state from the authoritative input service
        /// (for example, <c>IOrbitalInputService.IsGazeDwellSuppressed</c>).
        /// Does not run an independent timer and does not release an active re-entry latch.
        /// </summary>
        public void SetSuppressed(bool isSuppressed)
        {
            if (_isSuppressed == isSuppressed)
            {
                return;
            }

            _isSuppressed = isSuppressed;
            // Reset partial progress on entering suppression (and keep at 0 on exit)
            // so a previously partial dwell cannot complete immediately after suppression ends.
            _elapsedSeconds = 0f;
        }

        /// <summary>
        /// Sets the currently gazed target and category.
        /// Target detection remains independent of suppression and context eligibility.
        /// </summary>
        public void SetTarget(int targetId, OrbitalGazeTargetCategory category)
        {
            SetTarget(new OrbitalGazeTarget(targetId, category));
        }

        /// <summary>
        /// Sets the currently gazed target.
        /// Changing or leaving a target resets dwell progress.
        /// </summary>
        public void SetTarget(OrbitalGazeTarget target)
        {
            if (_currentTarget == target)
            {
                return;
            }

            _currentTarget = target;
            _elapsedSeconds = 0f;

            if (!_hasLatchedTarget)
            {
                return;
            }

            if (!target.IsValid)
            {
                // User looked away from the latched target; begin disengagement tracking.
                _disengagementElapsedSeconds = 0f;
                if (_config.LatchDisengagementSeconds <= 0f)
                {
                    ClearLatch();
                }
            }
            else if (target.TargetId == _latchedTargetId)
            {
                // User returned to the still-latched target before disengagement completed.
                _disengagementElapsedSeconds = 0f;
            }
            else if (_config.ReleaseLatchOnDifferentTarget)
            {
                // User intentionally moved to a different valid target; release previous target latch.
                ClearLatch();
            }
        }

        /// <summary>
        /// Notifies the controller that a physical UI Submit occurred.
        /// Resets dwell progress and latches the target to prevent accidental duplicate Dwell activation.
        /// </summary>
        public void NotifyPhysicalUISubmit(int? targetId = null)
        {
            LatchAfterPhysicalActivation(targetId);
        }

        /// <summary>
        /// Notifies the controller that a physical Gameplay Interact occurred.
        /// Resets dwell progress and latches the target to prevent accidental duplicate Dwell activation.
        /// </summary>
        public void NotifyPhysicalGameplayInteract(int? targetId = null)
        {
            LatchAfterPhysicalActivation(targetId);
        }

        /// <summary>
        /// Advances dwell timing and disengagement tracking using caller-supplied elapsed seconds.
        /// Reports an activation result without invoking Unity UI, EventSystem, or gameplay callbacks directly.
        /// </summary>
        public OrbitalDwellUpdateResult Update(float deltaTimeSeconds)
        {
            if (float.IsNaN(deltaTimeSeconds) || float.IsInfinity(deltaTimeSeconds) || deltaTimeSeconds < 0f)
            {
                deltaTimeSeconds = 0f;
            }

            // Track intentional disengagement when looking away from a latched target.
            if (_hasLatchedTarget && (!_currentTarget.IsValid || _currentTarget.TargetId != _latchedTargetId))
            {
                _disengagementElapsedSeconds += deltaTimeSeconds;
                if (_disengagementElapsedSeconds >= _config.LatchDisengagementSeconds)
                {
                    ClearLatch();
                }
            }

            if (!IsCurrentTargetEligible)
            {
                _elapsedSeconds = 0f;
                return new OrbitalDwellUpdateResult(
                    activated: false,
                    activatedTarget: OrbitalGazeTarget.None,
                    progress: 0f,
                    isEligible: false,
                    isLatched: IsCurrentTargetLatched,
                    isSuppressed: _isSuppressed);
            }

            _elapsedSeconds += deltaTimeSeconds;
            if (_elapsedSeconds >= _config.DwellDurationSeconds)
            {
                _elapsedSeconds = _config.DwellDurationSeconds;
                OrbitalGazeTarget activatedTarget = _currentTarget;
                LatchTarget(activatedTarget.TargetId);

                return new OrbitalDwellUpdateResult(
                    activated: true,
                    activatedTarget: activatedTarget,
                    progress: 1f,
                    isEligible: true,
                    isLatched: true,
                    isSuppressed: _isSuppressed);
            }

            return new OrbitalDwellUpdateResult(
                activated: false,
                activatedTarget: OrbitalGazeTarget.None,
                progress: NormalizedProgress,
                isEligible: true,
                isLatched: false,
                isSuppressed: _isSuppressed);
        }

        /// <summary>
        /// Safely clears transient runtime state (target, elapsed time, latch, suppression)
        /// when the hosting coordinator is disabled or reset.
        /// </summary>
        public void Reset()
        {
            _currentTarget = OrbitalGazeTarget.None;
            _elapsedSeconds = 0f;
            _isSuppressed = false;
            ClearLatch();
        }

        public bool IsCategoryPermittedInContext(OrbitalInputContext context, OrbitalGazeTargetCategory category)
        {
            if (category == OrbitalGazeTargetCategory.None)
            {
                return false;
            }

            switch (context)
            {
                case OrbitalInputContext.UI:
                    return category == OrbitalGazeTargetCategory.UIButton;

                case OrbitalInputContext.Gameplay:
                    return category == OrbitalGazeTargetCategory.Gameplay3D;

                case OrbitalInputContext.VR:
                    if (category == OrbitalGazeTargetCategory.UIButton)
                    {
                        return (_config.VRContextPolicy & OrbitalVRDwellPolicy.AllowUIButton) != 0;
                    }
                    if (category == OrbitalGazeTargetCategory.Gameplay3D)
                    {
                        return (_config.VRContextPolicy & OrbitalVRDwellPolicy.AllowGameplay3D) != 0;
                    }
                    return false;

                case OrbitalInputContext.None:
                default:
                    return false;
            }
        }

        private void LatchAfterPhysicalActivation(int? explicitTargetId)
        {
            _elapsedSeconds = 0f;

            if (explicitTargetId.HasValue && explicitTargetId.Value != 0)
            {
                LatchTarget(explicitTargetId.Value);
            }
            else if (_currentTarget.IsValid)
            {
                LatchTarget(_currentTarget.TargetId);
            }
        }

        private void LatchTarget(int targetId)
        {
            _hasLatchedTarget = true;
            _latchedTargetId = targetId;
            _disengagementElapsedSeconds = 0f;
        }

        private void ClearLatch()
        {
            _hasLatchedTarget = false;
            _latchedTargetId = 0;
            _disengagementElapsedSeconds = 0f;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }
    }
}
