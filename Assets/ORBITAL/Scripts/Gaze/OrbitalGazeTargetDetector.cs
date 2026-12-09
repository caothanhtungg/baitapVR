using System;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Gaze
{
    /// <summary>
    /// Immutable snapshot produced by <see cref="OrbitalGazeTargetDetector"/> for a single center-eye raycast.
    /// Carries stable target identity (<see cref="OrbitalGazeTarget"/>) and resolved component references
    /// without performing any activation, selection, or dwell timing.
    /// </summary>
    public readonly struct OrbitalDetectedGazeTarget
    {
        public static OrbitalDetectedGazeTarget None => default;

        public OrbitalGazeTarget Target { get; }
        public Collider Collider { get; }
        public GameObject TargetGameObject { get; }
        public Button UIButton { get; }
        public IOrbitalGazeInteractable GameplayInteractable { get; }
        public bool HasHitSurface { get; }
        public float HitDistance { get; }
        public Vector3 HitPoint { get; }

        public bool IsValidTarget => Target.IsValid;
        public OrbitalGazeTargetCategory Category => Target.Category;
        public int TargetId => Target.TargetId;

        public OrbitalDetectedGazeTarget(
            OrbitalGazeTarget target,
            Collider collider,
            GameObject targetGameObject,
            Button uiButton,
            IOrbitalGazeInteractable gameplayInteractable,
            bool hasHitSurface,
            float hitDistance,
            Vector3 hitPoint)
        {
            Target = target;
            Collider = collider;
            TargetGameObject = targetGameObject;
            UIButton = uiButton;
            GameplayInteractable = gameplayInteractable;
            HasHitSurface = hasHitSurface;
            HitDistance = hitDistance;
            HitPoint = hitPoint;
        }
    }

    /// <summary>
    /// Detects gaze targets along the center-eye camera forward ray and presents visual reticle feedback.
    ///
    /// Strict separation of responsibilities:
    /// - Performs ONLY raycasting, target classification, transition notifications, and reticle presentation.
    /// - NEVER manages dwell timing, suppression timers, re-entry latching, EventSystem selection,
    ///   UI button invocation, OrbitalInputRouter activations, or Cardboard XR APIs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalGazeTargetDetector : MonoBehaviour
    {
        private const int DefaultUILayer = 5;       // Unity built-in "UI" layer
        private const int DefaultGameplayLayer = 0; // Unity built-in "Default" layer

        [Header("Center-Eye Raycast")]
        [SerializeField] private Camera centerEyeCamera;
        [SerializeField, Min(0.5f)] private float maxRayDistance = 20f;
        [SerializeField] private LayerMask uiLayerMask = 1 << DefaultUILayer;
        [SerializeField] private LayerMask gameplayLayerMask = 1 << DefaultGameplayLayer;
        [SerializeField] private LayerMask occluderLayerMask = 0;
        [SerializeField] private QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Collide;

        [Header("Reticle Presentation")]
        [SerializeField] private Transform reticleTransform;
        [SerializeField] private Image progressRing;
        [SerializeField] private Image centerDot;
        [SerializeField] private Color idleDotColor = Color.white;
        [SerializeField] private Color hoverDotColor = new Color(1f, 0.85f, 0.25f, 1f);
        [SerializeField, Min(0.35f)] private float defaultReticleDistance = 2.5f;
        [SerializeField, Min(0.01f)] private float surfaceOffset = 0.08f;
        [SerializeField, Min(0.1f)] private float minReticleDistance = 0.35f;
        [SerializeField, Min(0.0001f)] private float reticleScalePerMeter = 0.00085f;

        private OrbitalDetectedGazeTarget _currentDetection;
        private bool _isReticleVisible = true;
        private bool _isDwellSuppressedFeedback;
        private float _externalDwellProgress;

        public Camera CenterEyeCamera => centerEyeCamera;
        public float MaxRayDistance => maxRayDistance;
        public LayerMask UILayerMask => uiLayerMask;
        public LayerMask GameplayLayerMask => gameplayLayerMask;
        public LayerMask OccluderLayerMask => occluderLayerMask;
        public LayerMask EffectiveRaycastMask => uiLayerMask | gameplayLayerMask | occluderLayerMask;

        public OrbitalDetectedGazeTarget CurrentDetection => _currentDetection;
        public OrbitalGazeTarget CurrentTarget => _currentDetection.Target;
        public bool HasValidTarget => _currentDetection.IsValidTarget;
        public bool IsReticleVisible => _isReticleVisible;
        public bool IsDwellSuppressedFeedback => _isDwellSuppressedFeedback;
        public float CurrentReticleProgress => progressRing != null ? progressRing.fillAmount : _externalDwellProgress;

        /// <summary>
        /// Fired once when gaze enters a valid target that differs from the previous target.
        /// Never fired repeatedly while remaining on the same target.
        /// </summary>
        public event Action<OrbitalDetectedGazeTarget> OnTargetEntered;

        /// <summary>
        /// Fired once whenever the detected <see cref="OrbitalGazeTarget"/> identity or category changes
        /// (None -> A, A -> B, or A -> None).
        /// </summary>
        public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;

        /// <summary>
        /// Fired once when gaze exits a previously valid target (A -> B or A -> None).
        /// </summary>
        public event Action<OrbitalDetectedGazeTarget> OnTargetExited;

        /// <summary>
        /// Fired on each detection pass with the latest snapshot (including updated hit point/distance).
        /// </summary>
        public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

        private void Awake()
        {
            ApplyReticleProgress(0f);
            ApplyReticleVisibility(_isReticleVisible);
            ApplyReticleDotColor(hasValidTarget: false);
        }

        private void OnDisable()
        {
            ClearCurrentDetection();
            ApplyReticleProgress(0f);
        }

        private void Update()
        {
            DetectOnce();
        }

        /// <summary>
        /// Configures camera, masks, distance, and reticle elements programmatically (useful for tests or dynamic setup).
        /// </summary>
        public void Configure(
            Camera targetCamera,
            LayerMask uiMask,
            LayerMask gameplayMask,
            float maxDistance = 20f,
            Transform reticle = null,
            Image ring = null,
            Image dot = null,
            LayerMask occluderMask = default)
        {
            centerEyeCamera = targetCamera;
            uiLayerMask = uiMask;
            gameplayLayerMask = gameplayMask;
            occluderLayerMask = occluderMask;
            maxRayDistance = Mathf.Max(0.5f, maxDistance);

            if (reticle != null) reticleTransform = reticle;
            if (ring != null) progressRing = ring;
            if (dot != null) centerDot = dot;

            ApplyReticleProgress(_externalDwellProgress);
            ApplyReticleVisibility(_isReticleVisible);
            ApplyReticleDotColor(_currentDetection.IsValidTarget);
        }

        /// <summary>
        /// Sets the visual progress ring value externally (for example, from <see cref="OrbitalDwellController"/>).
        /// This component never computes or advances Dwell progress on its own.
        /// </summary>
        public void SetDwellProgress(float normalizedProgress)
        {
            float clamped = float.IsNaN(normalizedProgress) ? 0f : Mathf.Clamp01(normalizedProgress);
            _externalDwellProgress = _isDwellSuppressedFeedback ? 0f : clamped;
            ApplyReticleProgress(_externalDwellProgress);
        }

        /// <summary>
        /// Updates visual suppression feedback: clears the progress ring while keeping the reticle dot
        /// visible and responsive to detected targets.
        /// </summary>
        public void SetDwellSuppressedFeedback(bool isSuppressed)
        {
            _isDwellSuppressedFeedback = isSuppressed;
            if (_isDwellSuppressedFeedback)
            {
                _externalDwellProgress = 0f;
                ApplyReticleProgress(0f);
            }
        }

        /// <summary>
        /// Shows or hides the visual reticle root without altering target detection state.
        /// </summary>
        public void SetReticleVisible(bool visible)
        {
            _isReticleVisible = visible;
            ApplyReticleVisibility(_isReticleVisible);
        }

        /// <summary>
        /// Performs a single deterministic center-eye raycast, updates reticle placement/color,
        /// and emits transition events only when the detected target changes.
        /// </summary>
        public OrbitalDetectedGazeTarget DetectOnce()
        {
            OrbitalDetectedGazeTarget next = PerformRaycastDetection();
            ApplyDetectionTransition(next);
            UpdateReticleVisuals(next);
            OnTargetUpdated?.Invoke(next);
            return next;
        }

        /// <summary>
        /// Resets current detected target cleanly (emitting exit/change if a valid target was held).
        /// </summary>
        public void ClearCurrentDetection()
        {
            if (_currentDetection.IsValidTarget || _currentDetection.HasHitSurface)
            {
                ApplyDetectionTransition(OrbitalDetectedGazeTarget.None);
            }
            ApplyReticleDotColor(hasValidTarget: false);
        }

        /// <summary>
        /// Pure collider classifier respecting configured UI and Gameplay layer masks.
        /// Does NOT invoke UI clicks, selection, or interactable callbacks.
        /// </summary>
        public OrbitalDetectedGazeTarget ClassifyHit(Collider hitCollider, float distance, Vector3 point)
        {
            if (hitCollider == null)
            {
                return OrbitalDetectedGazeTarget.None;
            }

            int layerBit = 1 << hitCollider.gameObject.layer;

            // 1. UI target classification (requires layer in uiLayerMask AND an active, interactable Button).
            // Non-button UI colliders (such as Panel background colliders) return Category = None
            // while retaining HasHitSurface = true so reticle depth rests cleanly on the UI plane.
            if ((uiLayerMask.value & layerBit) != 0)
            {
                if (hitCollider.TryGetComponent<Button>(out Button uiButton) &&
                    uiButton != null &&
                    uiButton.isActiveAndEnabled &&
                    uiButton.interactable)
                {
                    var target = new OrbitalGazeTarget(
                        uiButton.gameObject.GetInstanceID(),
                        OrbitalGazeTargetCategory.UIButton);

                    return new OrbitalDetectedGazeTarget(
                        target,
                        hitCollider,
                        uiButton.gameObject,
                        uiButton,
                        gameplayInteractable: null,
                        hasHitSurface: true,
                        hitDistance: distance,
                        hitPoint: point);
                }

                return new OrbitalDetectedGazeTarget(
                    OrbitalGazeTarget.None,
                    hitCollider,
                    hitCollider.gameObject,
                    uiButton: null,
                    gameplayInteractable: null,
                    hasHitSurface: true,
                    hitDistance: distance,
                    hitPoint: point);
            }

            // 2. Gameplay3D target classification (requires layer in gameplayLayerMask AND explicit IOrbitalGazeInteractable).
            // Arbitrary environment colliders (Floor, Pillars, Walls) return Category = None.
            if ((gameplayLayerMask.value & layerBit) != 0)
            {
                if (hitCollider.TryGetComponent<IOrbitalGazeInteractable>(out IOrbitalGazeInteractable interactable) &&
                    interactable != null)
                {
                    bool componentActive = !(interactable is Behaviour b) || b.isActiveAndEnabled;
                    if (componentActive)
                    {
                        var target = new OrbitalGazeTarget(
                            hitCollider.gameObject.GetInstanceID(),
                            OrbitalGazeTargetCategory.Gameplay3D);

                        return new OrbitalDetectedGazeTarget(
                            target,
                            hitCollider,
                            hitCollider.gameObject,
                            uiButton: null,
                            gameplayInteractable: interactable,
                            hasHitSurface: true,
                            hitDistance: distance,
                            hitPoint: point);
                    }
                }
            }

            // Surface hit (occluder or non-interactable geometry) -> Target = None, surface depth preserved.
            return new OrbitalDetectedGazeTarget(
                OrbitalGazeTarget.None,
                hitCollider,
                hitCollider.gameObject,
                uiButton: null,
                gameplayInteractable: null,
                hasHitSurface: true,
                hitDistance: distance,
                hitPoint: point);
        }

        private OrbitalDetectedGazeTarget PerformRaycastDetection()
        {
            if (centerEyeCamera == null)
            {
                return OrbitalDetectedGazeTarget.None;
            }

            int mask = EffectiveRaycastMask.value;
            if (mask == 0)
            {
                return OrbitalDetectedGazeTarget.None;
            }

            Transform camTransform = centerEyeCamera.transform;
            var ray = new Ray(camTransform.position, camTransform.forward);

            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, mask, triggerInteraction))
            {
                return ClassifyHit(hit.collider, hit.distance, hit.point);
            }

            return OrbitalDetectedGazeTarget.None;
        }

        private void ApplyDetectionTransition(OrbitalDetectedGazeTarget next)
        {
            OrbitalDetectedGazeTarget previous = _currentDetection;
            _currentDetection = next;

            if (previous.Target == next.Target)
            {
                return;
            }

            if (previous.IsValidTarget)
            {
                OnTargetExited?.Invoke(previous);
            }

            OnTargetChanged?.Invoke(previous, next);

            if (next.IsValidTarget)
            {
                OnTargetEntered?.Invoke(next);
            }
        }

        private void UpdateReticleVisuals(OrbitalDetectedGazeTarget detection)
        {
            ApplyReticleVisibility(_isReticleVisible);
            ApplyReticleDotColor(detection.IsValidTarget);

            if (reticleTransform == null || centerEyeCamera == null)
            {
                return;
            }

            float rawDistance = detection.HasHitSurface ? detection.HitDistance : defaultReticleDistance;
            float safeDist = Mathf.Clamp(rawDistance - surfaceOffset, minReticleDistance, maxRayDistance);

            Transform camTransform = centerEyeCamera.transform;
            if (reticleTransform.parent == camTransform)
            {
                reticleTransform.localPosition = new Vector3(0f, 0f, safeDist);
                reticleTransform.localRotation = Quaternion.identity;
            }
            else
            {
                reticleTransform.position = camTransform.position + camTransform.forward * safeDist;
                reticleTransform.rotation = camTransform.rotation;
            }

            reticleTransform.localScale = Vector3.one * (safeDist * reticleScalePerMeter);
        }

        private void ApplyReticleProgress(float normalizedProgress)
        {
            if (progressRing != null)
            {
                progressRing.fillAmount = normalizedProgress;
            }
        }

        private void ApplyReticleVisibility(bool visible)
        {
            if (reticleTransform != null && reticleTransform.gameObject.activeSelf != visible)
            {
                reticleTransform.gameObject.SetActive(visible);
            }
        }

        private void ApplyReticleDotColor(bool hasValidTarget)
        {
            if (centerDot != null)
            {
                centerDot.color = hasValidTarget ? hoverDotColor : idleDotColor;
            }
        }
    }
}
