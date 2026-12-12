using System.Collections.Generic;
using ORBITAL.Gaze;
using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Comfort-first World-Space Canvas controller for Cardboard &amp; Gaze VR:
    /// maintains a fixed orbital radius and optional horizontal angle offset near eye level,
    /// holds steady inside a horizontal yaw deadzone (ignoring pitch/roll head jitter),
    /// glides smoothly along the arc when the deadzone is exceeded, billboards upright (zero Z-roll),
    /// and fades/disables interaction from behind so text never appears mirrored.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class VRLazyFollowPanel : MonoBehaviour
    {
        private const float DirectionEpsilonSq = 0.0001f;
        private const float UpDownProjectionThresholdSq = 0.0004f;
        private const float SettleAngleDegrees = 0.75f;
        private const float SettleDistanceMeters = 0.015f;
        private const float SettleHeightMeters = 0.015f;

        [Header("Orbit Placement")]
        [SerializeField] private float followDistance = 2.3f;
        [SerializeField] private float heightOffset = -0.1f;
        [SerializeField] private float horizontalOffsetAngle = 25f;

        [Header("Deadzone & Smoothing")]
        [SerializeField] private float deadzoneAngle = 30f;
        [SerializeField] private float distanceDeadzone = 0.75f;
        [SerializeField] private float positionSmoothSpeed = 4.5f;
        [SerializeField] private float rotationSmoothSpeed = 4f;
        [SerializeField] private bool enableLazyFollow = true;
        [SerializeField] private bool enableBillboarding = true;
        [SerializeField] private bool snapOnEnable = true;

        [Header("Backface Prevention (No Mirrored Text)")]
        [SerializeField] private bool enableBackfaceCulling = true;
        [SerializeField] private float backfaceFadeStartDot = -0.25f;
        [SerializeField] private float backfaceFadeEndDot = -0.02f;
        [SerializeField] private float backfaceFadeSpeed = 12f;
        [SerializeField] private bool disableChildCollidersOnBackface = true;

        [Header("Optional References")]
        [SerializeField] private Transform cameraOverride;
        [SerializeField] private OrbitalGazeTargetDetector gazeDetector;
        [SerializeField] private CanvasGroup canvasGroup;

        private Transform _cachedCameraTransform;
        private List<Collider> _disabledByBackface;
        private bool _isFollowing;
        private bool _isBackfaceHidden;

        public float FollowDistance
        {
            get => followDistance;
            set => followDistance = Mathf.Max(0.25f, value);
        }

        public float HeightOffset
        {
            get => heightOffset;
            set => heightOffset = value;
        }

        public float HorizontalOffsetAngle
        {
            get => horizontalOffsetAngle;
            set => horizontalOffsetAngle = value;
        }

        public float DeadzoneAngle
        {
            get => deadzoneAngle;
            set => deadzoneAngle = Mathf.Clamp(value, 0f, 180f);
        }

        public float DistanceDeadzone
        {
            get => distanceDeadzone;
            set => distanceDeadzone = Mathf.Max(0.05f, value);
        }

        public float PositionSmoothSpeed
        {
            get => positionSmoothSpeed;
            set => positionSmoothSpeed = Mathf.Max(0.01f, value);
        }

        public float RotationSmoothSpeed
        {
            get => rotationSmoothSpeed;
            set => rotationSmoothSpeed = Mathf.Max(0.01f, value);
        }

        public bool EnableLazyFollow
        {
            get => enableLazyFollow;
            set
            {
                enableLazyFollow = value;
                if (!value)
                {
                    _isFollowing = false;
                }
            }
        }

        public bool EnableBillboarding
        {
            get => enableBillboarding;
            set => enableBillboarding = value;
        }

        public bool EnableBackfaceCulling
        {
            get => enableBackfaceCulling;
            set
            {
                enableBackfaceCulling = value;
                if (!value)
                {
                    RestoreBackfaceVisibilityImmediate();
                }
            }
        }

        public bool SnapOnEnable
        {
            get => snapOnEnable;
            set => snapOnEnable = value;
        }

        public bool IsFollowing => _isFollowing;
        public bool IsBackfaceHidden => _isBackfaceHidden;
        public float CurrentHorizontalAngle { get; private set; }
        public float CurrentBackfaceDot { get; private set; } = -1f;
        public CanvasGroup CanvasGroup => canvasGroup != null ? canvasGroup : (canvasGroup = GetComponent<CanvasGroup>());

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (snapOnEnable && (enableLazyFollow || enableBillboarding))
            {
                SnapToTarget();
            }
            else
            {
                SyncToCurrentPose();
            }
        }

        private void OnDisable()
        {
            _isFollowing = false;
            RestoreDisabledChildColliders();
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }
            _isBackfaceHidden = false;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f)
            {
                return;
            }

            Tick(dt);
        }

        public void Configure(
            float distance,
            float height,
            float horizontalOffsetDeg,
            float deadzoneDeg,
            float posSpeed,
            float rotSpeed,
            bool lazyFollow,
            bool billboarding = true,
            bool backfaceCulling = true,
            OrbitalGazeTargetDetector detector = null)
        {
            EnsureInitialized();
            followDistance = Mathf.Max(0.25f, distance);
            heightOffset = height;
            horizontalOffsetAngle = horizontalOffsetDeg;
            deadzoneAngle = Mathf.Clamp(deadzoneDeg, 0f, 180f);
            positionSmoothSpeed = Mathf.Max(0.01f, posSpeed);
            rotationSmoothSpeed = Mathf.Max(0.01f, rotSpeed);
            enableLazyFollow = lazyFollow;
            enableBillboarding = billboarding;
            enableBackfaceCulling = backfaceCulling;
            if (detector != null)
            {
                gazeDetector = detector;
            }

            if (!enableBackfaceCulling)
            {
                RestoreBackfaceVisibilityImmediate();
            }
        }

        public void SetCameraOverride(Transform camTransform)
        {
            cameraOverride = camTransform;
            if (camTransform != null)
            {
                _cachedCameraTransform = camTransform;
            }
        }

        /// <summary>
        /// Immediately repositions and rotates this World-Space Canvas to face away from the camera's
        /// current gaze direction (<c>transform.position - cam.position</c>, Z-roll locked to 0)
        /// so text always opens readable and never mirrored.
        /// </summary>
        public void SnapToViewImmediate()
        {
            EnsureInitialized();
            Transform cam = ResolveCameraTransform();
            if (cam == null)
            {
                return;
            }

            Vector3 camPos = cam.position;
            Vector3 camFlatForward = ProjectHorizontalForward(cam);
            Vector3 desiredFlatDir = Quaternion.AngleAxis(horizontalOffsetAngle, Vector3.up) * camFlatForward;

            Vector3 targetPos = new Vector3(camPos.x, camPos.y + heightOffset, camPos.z) +
                                desiredFlatDir * Mathf.Max(0.25f, followDistance);
            transform.position = targetPos;

            Vector3 flatFromCam = targetPos - camPos;
            flatFromCam.y = 0f;
            if (flatFromCam.sqrMagnitude > DirectionEpsilonSq)
            {
                transform.rotation = Quaternion.LookRotation(flatFromCam.normalized, Vector3.up);
            }

            _isFollowing = false;
            CurrentHorizontalAngle = Vector3.Angle(camFlatForward, desiredFlatDir);
            UpdateBackfaceVisibility(camPos, 1f, immediate: true);
        }

        public void SnapToTarget() => SnapToViewImmediate();

        public void SyncToCurrentPose()
        {
            EnsureInitialized();
            _isFollowing = false;
            Transform cam = ResolveCameraTransform();
            if (cam == null)
            {
                RestoreBackfaceVisibilityImmediate();
                return;
            }

            Vector3 camPos = cam.position;
            Vector3 toPanelFlat = transform.position - camPos;
            toPanelFlat.y = 0f;
            if (toPanelFlat.sqrMagnitude > DirectionEpsilonSq)
            {
                Vector3 camFlatForward = ProjectHorizontalForward(cam);
                CurrentHorizontalAngle = Vector3.Angle(camFlatForward, toPanelFlat.normalized);
            }

            UpdateBackfaceVisibility(camPos, 1f, immediate: true);
        }

        public void Tick(float deltaTime)
        {
            EnsureInitialized();
            if (deltaTime <= 0f)
            {
                return;
            }

            Transform cam = ResolveCameraTransform();
            if (cam == null)
            {
                return;
            }

            Vector3 camPos = cam.position;
            Vector3 camFlatForward = ProjectHorizontalForward(cam);
            float orbitRadius = Mathf.Max(0.25f, followDistance);
            float targetY = camPos.y + heightOffset;
            Vector3 desiredFlatDir = Quaternion.AngleAxis(horizontalOffsetAngle, Vector3.up) * camFlatForward;
            Vector3 targetPos = new Vector3(camPos.x, targetY, camPos.z) + desiredFlatDir * orbitRadius;

            Vector3 toPanelFlat = new Vector3(transform.position.x - camPos.x, 0f, transform.position.z - camPos.z);
            float currentDist = toPanelFlat.magnitude;
            Vector3 currentFlatDir = currentDist > 0.001f ? (toPanelFlat / currentDist) : desiredFlatDir;
            CurrentHorizontalAngle = Vector3.Angle(camFlatForward, currentFlatDir);

            if (enableLazyFollow)
            {
                bool isGazingAtSelf = IsGazingAtThisPanel();
                if (!_isFollowing)
                {
                    bool exceededAngle = CurrentHorizontalAngle > deadzoneAngle;
                    bool exceededDistance = Mathf.Abs(currentDist - orbitRadius) > distanceDeadzone;
                    if (!isGazingAtSelf && (exceededAngle || exceededDistance))
                    {
                        _isFollowing = true;
                    }
                }

                if (_isFollowing)
                {
                    float posT = 1f - Mathf.Exp(-Mathf.Max(0.01f, positionSmoothSpeed) * deltaTime);
                    float yawDelta = Vector3.SignedAngle(currentFlatDir, desiredFlatDir, Vector3.up);
                    Vector3 nextFlatDir = (Quaternion.AngleAxis(yawDelta * posT, Vector3.up) * currentFlatDir).normalized;
                    float startDist = currentDist > 0.001f ? currentDist : orbitRadius;
                    float nextDist = Mathf.Lerp(startDist, orbitRadius, posT);
                    float nextY = Mathf.Lerp(transform.position.y, targetY, posT);

                    Vector3 nextPos = new Vector3(camPos.x, nextY, camPos.z) + nextFlatDir * nextDist;
                    transform.position = Vector3.Lerp(transform.position, nextPos, 1f);

                    float remainingYaw = Vector3.Angle(nextFlatDir, desiredFlatDir);
                    if (remainingYaw <= SettleAngleDegrees &&
                        Mathf.Abs(nextDist - orbitRadius) <= SettleDistanceMeters &&
                        Mathf.Abs(nextY - targetY) <= SettleHeightMeters)
                    {
                        transform.position = targetPos;
                        _isFollowing = false;
                        CurrentHorizontalAngle = Vector3.Angle(camFlatForward, desiredFlatDir);
                    }
                }
            }

            if (enableBillboarding)
            {
                Vector3 lookFromCam = transform.position - camPos;
                lookFromCam.y = 0f;
                if (lookFromCam.sqrMagnitude > DirectionEpsilonSq)
                {
                    // In Unity World-Space Canvas, -transform.forward is the front readable face,
                    // while +transform.up = Vector3.up enforces upright orientation with zero Z-roll.
                    Quaternion targetRot = Quaternion.LookRotation(lookFromCam.normalized, Vector3.up);
                    float rotT = 1f - Mathf.Exp(-Mathf.Max(0.01f, rotationSmoothSpeed) * deltaTime);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotT);
                }
            }

            UpdateBackfaceVisibility(camPos, deltaTime, immediate: false);
        }

        private void EnsureInitialized()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            if (_disabledByBackface == null)
            {
                _disabledByBackface = new List<Collider>(16);
            }
        }

        private Transform ResolveCameraTransform()
        {
            if (cameraOverride != null)
            {
                return cameraOverride;
            }

            if (_cachedCameraTransform != null && _cachedCameraTransform.gameObject.activeInHierarchy)
            {
                return _cachedCameraTransform;
            }

            Camera mainCam = Camera.main;
            _cachedCameraTransform = mainCam != null ? mainCam.transform : null;
            return _cachedCameraTransform;
        }

        private static Vector3 ProjectHorizontalForward(Transform source)
        {
            Vector3 forward = source.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < UpDownProjectionThresholdSq)
            {
                forward = Vector3.Dot(source.forward, Vector3.up) < 0f ? source.up : -source.up;
                forward.y = 0f;
            }

            return forward.sqrMagnitude > UpDownProjectionThresholdSq
                ? forward.normalized
                : Vector3.forward;
        }

        private bool IsGazingAtThisPanel()
        {
            if (gazeDetector == null)
            {
                return false;
            }

            GameObject target = gazeDetector.CurrentDetection.TargetGameObject;
            if (target == null)
            {
                return false;
            }

            Transform t = target.transform;
            return t == transform || t.IsChildOf(transform);
        }

        private void UpdateBackfaceVisibility(Vector3 camPos, float dt, bool immediate)
        {
            if (canvasGroup == null)
            {
                return;
            }

            if (!enableBackfaceCulling)
            {
                CurrentBackfaceDot = -1f;
                RestoreBackfaceVisibilityImmediate();
                return;
            }

            Vector3 toCamera = camPos - transform.position;
            Vector3 dirToCam = toCamera.sqrMagnitude > DirectionEpsilonSq
                ? toCamera.normalized
                : -transform.forward;

            // Unity World-Space Canvas readable front faces -transform.forward:
            // front-view dot < 0 (straight-on = -1), behind/backface dot >= 0 (+1 directly behind).
            float dot = Vector3.Dot(transform.forward, dirToCam);
            CurrentBackfaceDot = dot;

            float targetAlpha;
            if (Mathf.Approximately(backfaceFadeStartDot, backfaceFadeEndDot))
            {
                targetAlpha = dot < backfaceFadeEndDot ? 1f : 0f;
            }
            else
            {
                targetAlpha = Mathf.InverseLerp(backfaceFadeEndDot, backfaceFadeStartDot, dot);
            }

            if (immediate || dot >= 0f)
            {
                canvasGroup.alpha = targetAlpha;
            }
            else
            {
                canvasGroup.alpha = Mathf.MoveTowards(
                    canvasGroup.alpha,
                    targetAlpha,
                    Mathf.Max(0.01f, backfaceFadeSpeed) * dt);
            }

            bool shouldHide = dot >= backfaceFadeEndDot || canvasGroup.alpha <= 0.05f;
            ApplyBackfaceHiddenState(shouldHide);
        }

        private void ApplyBackfaceHiddenState(bool hidden)
        {
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = !hidden;
                canvasGroup.interactable = !hidden;
            }

            if (hidden == _isBackfaceHidden)
            {
                return;
            }

            _isBackfaceHidden = hidden;
            if (!disableChildCollidersOnBackface)
            {
                return;
            }

            if (hidden)
            {
                _disabledByBackface.Clear();
                Collider[] colliders = GetComponentsInChildren<Collider>(includeInactive: true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider col = colliders[i];
                    if (col != null && col.enabled)
                    {
                        col.enabled = false;
                        _disabledByBackface.Add(col);
                    }
                }
            }
            else
            {
                RestoreDisabledChildColliders();
            }
        }

        private void RestoreBackfaceVisibilityImmediate()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.blocksRaycasts = true;
                canvasGroup.interactable = true;
            }

            _isBackfaceHidden = false;
            RestoreDisabledChildColliders();
        }

        private void RestoreDisabledChildColliders()
        {
            if (_disabledByBackface == null || _disabledByBackface.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _disabledByBackface.Count; i++)
            {
                Collider col = _disabledByBackface[i];
                if (col != null)
                {
                    col.enabled = true;
                }
            }

            _disabledByBackface.Clear();
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
#endif
    }
}
