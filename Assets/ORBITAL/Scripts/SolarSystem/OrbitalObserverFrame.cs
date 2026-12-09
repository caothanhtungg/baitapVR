using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Resolves the observer's horizontal eye frame (<c>eyePosition</c> + horizontal <c>yaw</c> rotation)
    /// and positions World Space UI panels or Journey dioramas cleanly in front of the player
    /// regardless of where they have walked in the 360° Solar System arena.
    /// </summary>
    public static class OrbitalObserverFrame
    {
        public static readonly Vector3 DefaultEyePosition = new Vector3(0f, 1.60f, -2.0f);
        public const float DefaultEyeHeightMeters = 1.60f;

        public static bool HasActiveCamera() => Camera.main != null;

        public static Vector3 ProjectHorizontalForward(Transform source, Vector3 fallbackForward)
        {
            if (source == null)
            {
                return fallbackForward;
            }

            Vector3 forward = source.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0004f)
            {
                // When looking nearly straight up or down, derive horizontal facing from local up vector.
                forward = Vector3.Dot(source.forward, Vector3.up) < 0f ? source.up : -source.up;
                forward.y = 0f;
            }

            return forward.sqrMagnitude > 0.0004f ? forward.normalized : fallbackForward;
        }

        public static bool ResolveObserverPose(
            Transform preferredEyeOrRig,
            Vector3 fallbackEyePos,
            out Vector3 eyePosition,
            out Quaternion horizontalYaw)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                Transform camTf = mainCam.transform;
                if (preferredEyeOrRig == null || camTf == preferredEyeOrRig || camTf.IsChildOf(preferredEyeOrRig))
                {
                    eyePosition = camTf.position;
                    Vector3 flatForward = ProjectHorizontalForward(camTf, Vector3.forward);
                    horizontalYaw = Quaternion.LookRotation(flatForward, Vector3.up);
                    return true;
                }
            }

            if (preferredEyeOrRig != null)
            {
                eyePosition = preferredEyeOrRig.position + Vector3.up * DefaultEyeHeightMeters;
                Vector3 flatForward = ProjectHorizontalForward(preferredEyeOrRig, Vector3.forward);
                horizontalYaw = Quaternion.LookRotation(flatForward, Vector3.up);
                return true;
            }

            eyePosition = fallbackEyePos == Vector3.zero ? DefaultEyePosition : fallbackEyePos;
            horizontalYaw = Quaternion.identity;
            return false;
        }

        public static void PlaceRelativeToObserver(
            Transform target,
            Vector3 eyePosition,
            Quaternion horizontalYaw,
            Vector3 eyeRelativeOffset,
            bool pitchTowardEye)
        {
            if (target == null)
            {
                return;
            }

            Vector3 worldPos = eyePosition + horizontalYaw * eyeRelativeOffset;
            target.position = worldPos;

            if (pitchTowardEye)
            {
                Vector3 lookDir = worldPos - eyePosition;
                if (lookDir.sqrMagnitude > 0.0001f)
                {
                    target.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    return;
                }
            }

            target.rotation = horizontalYaw;
        }

        public static void PlaceInFrontOfCurrentObserver(
            Transform target,
            Transform preferredEyeOrRig,
            Vector3 eyeRelativeOffset,
            bool pitchTowardEye,
            Vector3? fallbackEyePos = null)
        {
            if (target == null)
            {
                return;
            }

            ResolveObserverPose(
                preferredEyeOrRig,
                fallbackEyePos ?? DefaultEyePosition,
                out Vector3 eyePos,
                out Quaternion yaw);
            PlaceRelativeToObserver(target, eyePos, yaw, eyeRelativeOffset, pitchTowardEye);
        }
    }
}
