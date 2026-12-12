using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.UI;
using UnityEngine;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRExhibitPanelToggleTests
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
        public void InitialState_FullPanelVisibleAndInteractive_CollapsedButtonHiddenAndDisabled()
        {
            var rig = BuildToggleRig(duration: 0f);

            Assert.That(rig.toggle.IsCollapsed, Is.False);
            Assert.That(rig.fullGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.fullGroup.interactable, Is.True);
            Assert.That(rig.fullGroup.blocksRaycasts, Is.True);
            Assert.That(rig.fullRect.localScale.x, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.fullActiveCollider.enabled, Is.True);
            Assert.That(rig.fullPreDisabledCollider.enabled, Is.False);

            Assert.That(rig.collapsedGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.collapsedGroup.interactable, Is.False);
            Assert.That(rig.collapsedGroup.blocksRaycasts, Is.False);
            Assert.That(rig.collapsedRect.localScale.x, Is.EqualTo(0.9f).Within(0.001f));
            Assert.That(rig.showCollider.enabled, Is.False);
        }

        [Test]
        public void CollapseTransition_FadesAndScalesFullPanel_DisablesColliders_AndShowsCollapsedButton()
        {
            var rig = BuildToggleRig(duration: 0.2f);
            bool? stateEvent = null;
            rig.toggle.OnCollapsedStateChanged += collapsed => stateEvent = collapsed;

            // Step easing curve mid-way (collapsing = true, t = 0.5 -> EaseOutCubic = 0.875)
            rig.toggle.ApplyTransitionStep(collapsing: true, normalizedT: 0.5f);
            Assert.That(rig.fullGroup.alpha, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(rig.fullRect.localScale.x, Is.GreaterThan(0.92f).And.LessThan(1f));
            Assert.That(rig.collapsedGroup.alpha, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(rig.collapsedRect.localScale.x, Is.GreaterThan(0.9f).And.LessThan(1f));

            // Instant completion check via duration = 0 -> verifies lockouts & collider enable/disable
            rig.toggle.SetCollapsedImmediate(false);
            rig.toggle.Configure(
                rig.fullGroup, rig.fullRect,
                rig.collapsedGroup, rig.collapsedRect,
                rig.hideButton, rig.showButton,
                rig.lazyFollow, duration: 0f);
            rig.toggle.HidePanel();

            Assert.That(stateEvent, Is.True);
            Assert.That(rig.toggle.IsCollapsed, Is.True);
            Assert.That(rig.fullGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.fullGroup.interactable, Is.False);
            Assert.That(rig.fullGroup.blocksRaycasts, Is.False);
            Assert.That(rig.fullRect.localScale.x, Is.EqualTo(0.92f).Within(0.001f));
            Assert.That(rig.fullActiveCollider.enabled, Is.False);
            Assert.That(rig.fullPreDisabledCollider.enabled, Is.False);

            Assert.That(rig.collapsedGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.collapsedGroup.interactable, Is.True);
            Assert.That(rig.collapsedGroup.blocksRaycasts, Is.True);
            Assert.That(rig.collapsedRect.localScale.x, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.showCollider.enabled, Is.True);

            // Sibling Subtitle / Dock must stay unaffected
            Assert.That(rig.subtitleDockGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.subtitleDockGroup.blocksRaycasts, Is.True);
        }

        [Test]
        public void ExpandTransition_HidesCollapsedButton_SnapsLazyFollowToCamera_AndRestoresFullPanel()
        {
            var rig = BuildToggleRig(duration: 0f);
            rig.toggle.HidePanel();
            Assert.That(rig.toggle.IsCollapsed, Is.True);

            // Rotate camera 90 degrees while sightseeing so panel should snap in front upon ShowPanel()
            rig.camGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            // Step easing curve mid-way first
            rig.toggle.ApplyTransitionStep(collapsing: false, normalizedT: 0.5f);
            Assert.That(rig.fullGroup.alpha, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(rig.fullRect.localScale.x, Is.GreaterThan(0.92f).And.LessThan(1f));
            Assert.That(rig.collapsedGroup.alpha, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(rig.collapsedRect.localScale.x, Is.GreaterThan(0.9f).And.LessThan(1f));

            rig.toggle.ShowPanel();

            Assert.That(rig.toggle.IsCollapsed, Is.False);
            Assert.That(rig.collapsedGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.collapsedGroup.interactable, Is.False);
            Assert.That(rig.collapsedGroup.blocksRaycasts, Is.False);
            Assert.That(rig.showCollider.enabled, Is.False);

            Assert.That(rig.fullGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.fullGroup.interactable, Is.True);
            Assert.That(rig.fullGroup.blocksRaycasts, Is.True);
            Assert.That(rig.fullRect.localScale.x, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rig.fullActiveCollider.enabled, Is.True);
            Assert.That(rig.fullPreDisabledCollider.enabled, Is.False, "Pre-disabled collider must stay disabled on expand.");

            // LazyFollowPanel must have snapped to camera's +90° rotated forward direction
            Vector3 toRootFlat = rig.lazyFollow.transform.position - rig.camGo.transform.position;
            toRootFlat.y = 0f;
            Assert.That(Vector3.Dot(toRootFlat.normalized, Vector3.right), Is.GreaterThan(0.99f));
        }

        [Test]
        public void GazeButtons_TriggerHideAndShow_WithoutDoubleToggling()
        {
            var rig = BuildToggleRig(duration: 0f);
            int eventCount = 0;
            bool latestCollapsed = false;
            rig.toggle.OnCollapsedStateChanged += collapsed =>
            {
                eventCount++;
                latestCollapsed = collapsed;
            };

            rig.hideButton.OnGazeActivate();
            Assert.That(eventCount, Is.EqualTo(1));
            Assert.That(latestCollapsed, Is.True);
            Assert.That(rig.toggle.IsCollapsed, Is.True);

            // Re-activating hide while already collapsed is a no-op
            rig.hideButton.OnGazeActivate();
            Assert.That(eventCount, Is.EqualTo(1));

            rig.showButton.OnGazeActivate();
            Assert.That(eventCount, Is.EqualTo(2));
            Assert.That(latestCollapsed, Is.False);
            Assert.That(rig.toggle.IsCollapsed, Is.False);
        }

        private (
            GameObject camGo,
            VRLazyFollowPanel lazyFollow,
            VRExhibitPanelToggle toggle,
            CanvasGroup fullGroup,
            RectTransform fullRect,
            CanvasGroup collapsedGroup,
            RectTransform collapsedRect,
            OrbitalGazeActionButton hideButton,
            OrbitalGazeActionButton showButton,
            BoxCollider fullActiveCollider,
            BoxCollider fullPreDisabledCollider,
            BoxCollider showCollider,
            CanvasGroup subtitleDockGroup) BuildToggleRig(float duration)
        {
            GameObject camGo = CreateTracked("TestCam");
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);

            GameObject rootGo = CreateTracked("TestJourneyHudRoot");
            rootGo.AddComponent<Canvas>();
            VRLazyFollowPanel lazyFollow = rootGo.AddComponent<VRLazyFollowPanel>();
            lazyFollow.SetCameraOverride(camGo.transform);
            lazyFollow.HorizontalOffsetAngle = 0f;
            lazyFollow.SnapToTarget();

            GameObject fullGo = CreateTracked("FullExhibitPanel");
            RectTransform fullRect = fullGo.AddComponent<RectTransform>();
            fullRect.SetParent(rootGo.transform, false);
            CanvasGroup fullGroup = fullGo.AddComponent<CanvasGroup>();

            GameObject hideBtnGo = CreateTracked("HideBtn");
            hideBtnGo.AddComponent<RectTransform>().SetParent(fullRect, false);
            BoxCollider fullActiveCol = hideBtnGo.AddComponent<BoxCollider>();
            fullActiveCol.enabled = true;
            OrbitalGazeActionButton hideBtn = hideBtnGo.AddComponent<OrbitalGazeActionButton>();

            GameObject disabledBtnGo = CreateTracked("EarthOnlyBtn");
            disabledBtnGo.AddComponent<RectTransform>().SetParent(fullRect, false);
            BoxCollider fullDisabledCol = disabledBtnGo.AddComponent<BoxCollider>();
            fullDisabledCol.enabled = false;

            GameObject collapsedGo = CreateTracked("CollapsedShowBtn");
            RectTransform collapsedRect = collapsedGo.AddComponent<RectTransform>();
            collapsedRect.SetParent(rootGo.transform, false);
            CanvasGroup collapsedGroup = collapsedGo.AddComponent<CanvasGroup>();
            BoxCollider showCol = collapsedGo.AddComponent<BoxCollider>();
            OrbitalGazeActionButton showBtn = collapsedGo.AddComponent<OrbitalGazeActionButton>();

            GameObject siblingGo = CreateTracked("SubtitleAndDock");
            siblingGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            CanvasGroup siblingGroup = siblingGo.AddComponent<CanvasGroup>();
            siblingGroup.alpha = 1f;
            siblingGroup.blocksRaycasts = true;

            VRExhibitPanelToggle toggle = rootGo.AddComponent<VRExhibitPanelToggle>();
            toggle.Configure(
                fullGroup, fullRect,
                collapsedGroup, collapsedRect,
                hideBtn, showBtn,
                lazyFollow, duration: duration);
            toggle.SetCollapsedImmediate(false);
            toggle.InvokeOnEnableForEditModeTests();

            return (
                camGo, lazyFollow, toggle,
                fullGroup, fullRect,
                collapsedGroup, collapsedRect,
                hideBtn, showBtn,
                fullActiveCol, fullDisabledCol, showCol,
                siblingGroup);
        }

        private GameObject CreateTracked(string name)
        {
            GameObject go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
