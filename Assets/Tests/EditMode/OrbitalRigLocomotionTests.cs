using NUnit.Framework;
using ORBITAL.SolarSystem;
using UnityEngine;

namespace ORBITAL.Tests.EditMode
{
    public sealed class OrbitalRigLocomotionTests
    {
        [Test]
        public void OrbitalObserverFrame_PlaceRelativeToObserver_RespectsYawAndPitchOption()
        {
            var targetGo = new GameObject("PanelTarget");
            try
            {
                var eyePos = new Vector3(1.5f, 1.60f, 18.0f);
                Quaternion yawEast = Quaternion.LookRotation(Vector3.right, Vector3.up);
                var offset = new Vector3(0f, -0.50f, 3.0f);

                OrbitalObserverFrame.PlaceRelativeToObserver(targetGo.transform, eyePos, yawEast, offset, pitchTowardEye: false);
                Assert.That(Vector3.Distance(targetGo.transform.position, new Vector3(4.5f, 1.10f, 18.0f)), Is.LessThan(0.001f));
                Assert.That(Quaternion.Angle(targetGo.transform.rotation, yawEast), Is.LessThan(0.1f));

                OrbitalObserverFrame.PlaceRelativeToObserver(targetGo.transform, eyePos, yawEast, offset, pitchTowardEye: true);
                Vector3 expectedForward = (targetGo.transform.position - eyePos).normalized;
                Assert.That(Vector3.Dot(targetGo.transform.forward, expectedForward), Is.GreaterThan(0.999f));
            }
            finally
            {
                Object.DestroyImmediate(targetGo);
            }
        }

        [Test]
        public void OrbitalObserverFrame_ProjectHorizontalForward_HandlesSteepLookPitchCleanly()
        {
            var camGo = new GameObject("CamPitchTest");
            try
            {
                // Facing South (yaw 180) then pitching 89 degrees upward -> horizontal forward remains South.
                camGo.transform.rotation = Quaternion.Euler(-89f, 180f, 0f);
                Vector3 projected = OrbitalObserverFrame.ProjectHorizontalForward(camGo.transform, Vector3.forward);
                Assert.That(projected.y, Is.EqualTo(0f).Within(0.0001f));
                Assert.That(Vector3.Dot(projected, Vector3.back), Is.GreaterThan(0.99f));
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void LocomotionController_TeleportAndReset_EnforceSunKeepOutAnd360ArenaBehindNeptune()
        {
            var rigGo = new GameObject("TestPlayerRig", typeof(CharacterController), typeof(OrbitalRigLocomotionController));
            try
            {
                var loco = rigGo.GetComponent<OrbitalRigLocomotionController>();

                // Behind Neptune at (0, 0, 18.5): inside 12.2m radius around (0, 8.95) -> allowed cleanly at Y = 0
                Vector3 behindNeptune = new Vector3(0f, 4.0f, 18.5f);
                loco.TeleportRig(behindNeptune);
                Assert.That(loco.transform.position.x, Is.EqualTo(0f).Within(0.01f));
                Assert.That(loco.transform.position.y, Is.EqualTo(0f).Within(0.001f));
                Assert.That(loco.transform.position.z, Is.EqualTo(18.5f).Within(0.01f));

                // Inside Sun core at (0.2, 0, 8.95) -> pushed outside SunKeepOutRadius (1.15m)
                loco.TeleportRig(new Vector3(0.2f, 0f, 8.95f));
                Vector2 sunCenter = loco.ArenaCenterXZ;
                float distFromSun = Vector2.Distance(new Vector2(loco.transform.position.x, loco.transform.position.z), sunCenter);
                Assert.That(distFromSun, Is.EqualTo(loco.SunKeepOutRadius).Within(0.02f));

                // Far beyond outer arena -> clamped to MaxArenaRadius (12.2m)
                loco.TeleportRig(new Vector3(25f, 0f, 30f));
                float clampedOuter = Vector2.Distance(new Vector2(loco.transform.position.x, loco.transform.position.z), sunCenter);
                Assert.That(clampedOuter, Is.EqualTo(loco.MaxArenaRadius).Within(0.02f));

                // Reset restores (0, 0, -2.0)
                loco.ResetToInitialPosition();
                Assert.That(Vector3.Distance(loco.transform.position, loco.InitialRigPosition), Is.LessThan(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(rigGo);
            }
        }
    }
}
