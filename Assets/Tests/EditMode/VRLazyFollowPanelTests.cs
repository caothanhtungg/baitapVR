using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.UI;
using UnityEngine;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRLazyFollowPanelTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        [Test]
        public void InspectorDefaults_MatchSpecification()
        {
            var (_, panel) = CreatePanelWithCamera(Vector3.zero, Quaternion.identity);

            Assert.That(panel.FollowDistance, Is.EqualTo(2.3f).Within(0.001f));
            Assert.That(panel.HeightOffset, Is.EqualTo(-0.1f).Within(0.001f));
            Assert.That(panel.DeadzoneAngle, Is.EqualTo(30f).Within(0.001f));
            Assert.That(panel.HorizontalOffsetAngle, Is.EqualTo(25f).Within(0.001f));
            Assert.That(panel.RotationSmoothSpeed, Is.EqualTo(4f).Within(0.001f));
            Assert.That(panel.EnableLazyFollow, Is.True);
            Assert.That(panel.EnableBackfaceCulling, Is.True);
        }

        [Test]
        public void SnapToTarget_PlacesPanelAtFixedOrbitDistance_RightOffset_AndUpright()
        {
            var (camGo, panel) = CreatePanelWithCamera(new Vector3(1f, 1.6f, -2f), Quaternion.Euler(18f, 0f, 12f));
            panel.SnapToTarget();

            Vector3 offset = panel.transform.position - camGo.transform.position;
            Vector3 flatOffset = new Vector3(offset.x, 0f, offset.z);
            Vector3 camFlatFwd = Vector3.forward;
            float signedYaw = Vector3.SignedAngle(camFlatFwd, flatOffset.normalized, Vector3.up);

            Assert.That(flatOffset.magnitude, Is.EqualTo(2.3f).Within(0.005f));
            Assert.That(signedYaw, Is.EqualTo(25f).Within(0.05f));
            Assert.That(panel.transform.position.y, Is.EqualTo(camGo.transform.position.y - 0.1f).Within(0.005f));
            Assert.That(Mathf.Abs(Vector3.Dot(panel.transform.right, Vector3.up)), Is.LessThan(0.001f), "Panel Z-roll must be zero.");
            Assert.That(Vector3.Dot(panel.transform.up, Vector3.up), Is.GreaterThan(0.9999f), "Panel must stay upright.");
            Assert.That(panel.CurrentBackfaceDot, Is.LessThan(-0.99f));
            Assert.That(panel.CanvasGroup.alpha, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void HeadRotationWithinDeadzone_KeepsPanelStationary_AndIgnoresPitchRollJitter()
        {
            var (camGo, panel) = CreatePanelWithCamera(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            panel.HorizontalOffsetAngle = 0f;
            panel.SnapToTarget();
            Vector3 anchoredPos = panel.transform.position;

            camGo.transform.rotation = Quaternion.Euler(35f, 20f, -25f);
            for (int i = 0; i < 30; i++)
            {
                panel.Tick(1f / 60f);
            }
            Assert.That(panel.IsFollowing, Is.False);
            Assert.That(Vector3.Distance(panel.transform.position, anchoredPos), Is.LessThan(0.0001f));

            camGo.transform.rotation = Quaternion.Euler(-35f, -20f, 25f);
            for (int i = 0; i < 30; i++)
            {
                panel.Tick(1f / 60f);
            }
            Assert.That(panel.IsFollowing, Is.False);
            Assert.That(Vector3.Distance(panel.transform.position, anchoredPos), Is.LessThan(0.0001f));
        }

        [Test]
        public void HeadRotationBeyondDeadzone_GlidesAlong2_3mArc_AndBillboardsUpright()
        {
            var (camGo, panel) = CreatePanelWithCamera(new Vector3(0f, 1.6f, 0f), Quaternion.identity);
            panel.SnapToTarget();

            camGo.transform.rotation = Quaternion.Euler(10f, 120f, 14f);
            panel.Tick(1f / 60f);
            Assert.That(panel.IsFollowing, Is.True, "Rotating 120 degrees must exceed the 30 degree deadzone.");

            for (int i = 0; i < 240; i++)
            {
                panel.Tick(1f / 60f);
                Vector3 toPanel = panel.transform.position - camGo.transform.position;
                float flatRadius = new Vector2(toPanel.x, toPanel.z).magnitude;
                Assert.That(flatRadius, Is.EqualTo(2.3f).Within(0.03f), "Panel must glide along the 2.3m circular arc.");
                Assert.That(Mathf.Abs(Vector3.Dot(panel.transform.right, Vector3.up)), Is.LessThan(0.001f), "Panel must maintain zero Z-roll during billboard.");
            }

            Vector3 newFlatForward = Quaternion.AngleAxis(120f, Vector3.up) * Vector3.forward;
            Vector3 expectedOffset = Quaternion.AngleAxis(25f, Vector3.up) * newFlatForward * 2.3f;
            Vector3 expectedPos = new Vector3(expectedOffset.x, 1.6f - 0.1f, expectedOffset.z);

            Assert.That(panel.IsFollowing, Is.False);
            Assert.That(Vector3.Distance(panel.transform.position, expectedPos), Is.LessThan(0.02f));
            Assert.That(panel.CurrentBackfaceDot, Is.LessThan(-0.99f));
        }

        [Test]
        public void ViewedFromBehind_HidesBackface_DisablesRaycastingAndChildColliders_ThenRestoresInFront()
        {
            var (camGo, panel) = CreatePanelWithCamera(Vector3.zero, Quaternion.identity);
            panel.SnapToTarget();
            panel.EnableLazyFollow = false;
            panel.EnableBillboarding = false;

            GameObject activeBtnGo = CreateTrackedObject("ActiveButton");
            activeBtnGo.transform.SetParent(panel.transform, false);
            BoxCollider activeCollider = activeBtnGo.AddComponent<BoxCollider>();
            activeCollider.enabled = true;

            GameObject disabledBtnGo = CreateTrackedObject("DisabledButton");
            disabledBtnGo.transform.SetParent(panel.transform, false);
            BoxCollider preDisabledCollider = disabledBtnGo.AddComponent<BoxCollider>();
            preDisabledCollider.enabled = false;

            // Unity World-Space Canvas front faces -transform.forward, so +transform.forward is the behind/backface side.
            camGo.transform.position = panel.transform.position + panel.transform.forward * 2.0f;
            panel.Tick(1f / 60f);

            Assert.That(panel.CurrentBackfaceDot, Is.GreaterThan(0.95f));
            Assert.That(panel.IsBackfaceHidden, Is.True);
            Assert.That(panel.CanvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(panel.CanvasGroup.blocksRaycasts, Is.False);
            Assert.That(panel.CanvasGroup.interactable, Is.False);
            Assert.That(activeCollider.enabled, Is.False);
            Assert.That(preDisabledCollider.enabled, Is.False);

            // Return camera strictly in front of the Canvas.
            camGo.transform.position = panel.transform.position - panel.transform.forward * 2.0f;
            for (int i = 0; i < 20; i++)
            {
                panel.Tick(0.05f);
            }

            Assert.That(panel.CurrentBackfaceDot, Is.LessThan(-0.95f));
            Assert.That(panel.IsBackfaceHidden, Is.False);
            Assert.That(panel.CanvasGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(panel.CanvasGroup.blocksRaycasts, Is.True);
            Assert.That(panel.CanvasGroup.interactable, Is.True);
            Assert.That(activeCollider.enabled, Is.True);
            Assert.That(preDisabledCollider.enabled, Is.False, "Colliders that were already disabled must remain disabled.");
        }

        private (GameObject camGo, VRLazyFollowPanel panel) CreatePanelWithCamera(Vector3 camPos, Quaternion camRot)
        {
            GameObject camGo = CreateTrackedObject("TestVRCamera");
            camGo.transform.SetPositionAndRotation(camPos, camRot);

            GameObject panelGo = CreateTrackedObject("TestLazyFollowPanel");
            panelGo.AddComponent<Canvas>();
            VRLazyFollowPanel panel = panelGo.AddComponent<VRLazyFollowPanel>();
            panel.InvokeAwakeForEditModeTests();
            panel.SetCameraOverride(camGo.transform);

            return (camGo, panel);
        }

        private GameObject CreateTrackedObject(string name)
        {
            GameObject go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
