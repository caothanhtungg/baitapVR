using ORBITAL.Gaze;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Lazy-follow World Space positioning for the compact <c>HubHudCanvas</c>
    /// (<c>LƯU Ý TỈ LỆ</c> + <c>KIẾN TẠO HỆ MẶT TRỜI</c> button).
    /// Stays calm and stationary while the user looks around or reads in place, and glides smoothly
    /// back into view only after walking far away or turning well past comfort bounds (paused while gazing at HUD).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalLazyFollowHud : MonoBehaviour
    {
        [Header("Observer & Gaze Guard")]
        [SerializeField] private Transform observerRigTransform;
        [SerializeField] private OrbitalGazeTargetDetector gazeDetector;

        [Header("Relative Placement & Lazy-Follow Thresholds")]
        [SerializeField] private Vector3 eyeRelativeOffset = new Vector3(0f, 0.90f, 4.02f);
        [SerializeField] private float distanceTriggerMeters = 2.2f;
        [SerializeField] private float angleTriggerDegrees = 52f;
        [SerializeField] private float triggerHoldSeconds = 0.25f;
        [SerializeField] private float followSmoothSpeed = 4.2f;

        private Vector3 _anchoredEyePos;
        private Vector3 _targetWorldPos;
        private Quaternion _targetWorldRot = Quaternion.identity;
        private float _outOfBoundsTimer;
        private bool _hasTarget;

        private void OnEnable()
        {
            SnapImmediate();
        }

        private void LateUpdate()
        {
            if (!_hasTarget)
            {
                SnapImmediate();
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (dt <= 0f)
            {
                return;
            }

            OrbitalObserverFrame.ResolveObserverPose(
                observerRigTransform,
                OrbitalObserverFrame.DefaultEyePosition,
                out Vector3 eyePos,
                out Quaternion eyeYaw);

            bool isGazingAtSelf = IsGazingAtThisHud();
            if (!isGazingAtSelf && ShouldRetarget(eyePos, eyeYaw))
            {
                _outOfBoundsTimer += dt;
                if (_outOfBoundsTimer >= triggerHoldSeconds)
                {
                    UpdateTargetPose(eyePos, eyeYaw);
                    _outOfBoundsTimer = 0f;
                }
            }
            else
            {
                _outOfBoundsTimer = 0f;
            }

            float posSq = (transform.position - _targetWorldPos).sqrMagnitude;
            if (posSq > 0.00001f || Quaternion.Angle(transform.rotation, _targetWorldRot) > 0.05f)
            {
                float t = 1f - Mathf.Exp(-followSmoothSpeed * dt);
                transform.position = Vector3.Lerp(transform.position, _targetWorldPos, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, _targetWorldRot, t);
            }
        }

        public void Configure(Transform rigOrEye, OrbitalGazeTargetDetector detector)
        {
            observerRigTransform = rigOrEye;
            gazeDetector = detector;
            if (isActiveAndEnabled)
            {
                SnapImmediate();
            }
        }

        public void SnapImmediate()
        {
            OrbitalObserverFrame.ResolveObserverPose(
                observerRigTransform,
                OrbitalObserverFrame.DefaultEyePosition,
                out Vector3 eyePos,
                out Quaternion eyeYaw);

            UpdateTargetPose(eyePos, eyeYaw);
            transform.position = _targetWorldPos;
            transform.rotation = _targetWorldRot;
            _outOfBoundsTimer = 0f;
            _hasTarget = true;
        }

        private void UpdateTargetPose(Vector3 eyePos, Quaternion eyeYaw)
        {
            _anchoredEyePos = eyePos;
            _targetWorldPos = eyePos + eyeYaw * eyeRelativeOffset;
            Vector3 lookVec = _targetWorldPos - eyePos;
            _targetWorldRot = lookVec.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(lookVec.normalized, Vector3.up)
                : eyeYaw;
        }

        private bool ShouldRetarget(Vector3 eyePos, Quaternion eyeYaw)
        {
            float dx = eyePos.x - _anchoredEyePos.x;
            float dz = eyePos.z - _anchoredEyePos.z;
            if ((dx * dx + dz * dz) >= distanceTriggerMeters * distanceTriggerMeters)
            {
                return true;
            }

            Vector3 toHud = _targetWorldPos - eyePos;
            toHud.y = 0f;
            if (toHud.sqrMagnitude < 0.01f)
            {
                return false;
            }

            Vector3 viewForward = eyeYaw * Vector3.forward;
            viewForward.y = 0f;
            float angle = Vector3.Angle(viewForward, toHud.normalized);
            return angle >= angleTriggerDegrees;
        }

        private bool IsGazingAtThisHud()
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
    }
}
