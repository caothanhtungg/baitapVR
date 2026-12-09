using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Isolated EditMode unit tests for <see cref="OrbitalGazeTargetDetector"/>.
    /// Tests raycast classification, stable identity, transition events, layer filtering,
    /// external reticle progress updates, and reticle visibility under external Dwell suppression.
    /// </summary>
    public sealed class OrbitalGazeTargetDetectorTests
    {
        private const int UILayer = 5;
        private const int DefaultLayer = 0;
        private const int IgnoreRaycastLayer = 2;

        private sealed class FakeGameplayTarget : MonoBehaviour, IOrbitalGazeInteractable
        {
            public int EnterCount;
            public int ExitCount;
            public int ActivateCount;

            public void OnGazeEnter() => EnterCount++;
            public void OnGazeExit() => ExitCount++;
            public void OnGazeActivate() => ActivateCount++;
        }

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
            Physics.SyncTransforms();
        }

        private (Camera cam, OrbitalGazeTargetDetector detector, Transform reticle, Image progressRing, Image dot)
            CreateDetectorRig(Vector3 camPos, Vector3 lookDirection)
        {
            var camGo = new GameObject("Test_CenterEyeCamera");
            _createdObjects.Add(camGo);
            camGo.transform.position = camPos;
            camGo.transform.forward = lookDirection.normalized;
            var cam = camGo.AddComponent<Camera>();

            var reticleGo = new GameObject("Test_ReticleCanvas");
            _createdObjects.Add(reticleGo);
            reticleGo.transform.SetParent(camGo.transform, false);

            var ringGo = new GameObject("ProgressRing");
            _createdObjects.Add(ringGo);
            ringGo.transform.SetParent(reticleGo.transform, false);
            var ring = ringGo.AddComponent<Image>();
            ring.type = Image.Type.Filled;
            ring.fillAmount = 0f;

            var dotGo = new GameObject("Dot");
            _createdObjects.Add(dotGo);
            dotGo.transform.SetParent(reticleGo.transform, false);
            var dot = dotGo.AddComponent<Image>();

            var detector = camGo.AddComponent<OrbitalGazeTargetDetector>();
            detector.Configure(
                targetCamera: cam,
                uiMask: 1 << UILayer,
                gameplayMask: 1 << DefaultLayer,
                maxDistance: 20f,
                reticle: reticleGo.transform,
                ring: ring,
                dot: dot);

            Physics.SyncTransforms();
            return (cam, detector, reticleGo.transform, ring, dot);
        }

        private GameObject CreateUIButtonTarget(string name, Vector3 position, bool interactable = true, int layer = UILayer)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            go.layer = layer;
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one;
            var btn = go.AddComponent<Button>();
            btn.interactable = interactable;
            Physics.SyncTransforms();
            return go;
        }

        private (GameObject go, FakeGameplayTarget interactable) CreateGameplayTarget(string name, Vector3 position, int layer = DefaultLayer)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            go.layer = layer;
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one;
            var interactable = go.AddComponent<FakeGameplayTarget>();
            Physics.SyncTransforms();
            return (go, interactable);
        }

        private GameObject CreatePlainCollider(string name, Vector3 position, int layer)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            go.layer = layer;
            go.transform.position = position;
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one;
            Physics.SyncTransforms();
            return go;
        }

        // 1. Target category classification
        [Test]
        public void TargetClassification_DistinguishesUIButton_Gameplay3D_AndNonInteractableColliders()
        {
            var (_, detector, _, _, _) = CreateDetectorRig(new Vector3(500f, 500f, 500f), Vector3.forward);

            var uiBtnGo = CreateUIButtonTarget("Test_Btn", new Vector3(500f, 500f, 505f));
            var dUI = detector.DetectOnce();
            Assert.That(dUI.IsValidTarget, Is.True);
            Assert.That(dUI.Category, Is.EqualTo(OrbitalGazeTargetCategory.UIButton));
            Assert.That(dUI.UIButton, Is.Not.Null);
            Assert.That(dUI.GameplayInteractable, Is.Null);

            // Non-interactable UI Button must NOT be classified as a valid button
            uiBtnGo.GetComponent<Button>().interactable = false;
            var dDisabledBtn = detector.DetectOnce();
            Assert.That(dDisabledBtn.IsValidTarget, Is.False);
            Assert.That(dDisabledBtn.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));
            Assert.That(dDisabledBtn.HasHitSurface, Is.True);
            Object.DestroyImmediate(uiBtnGo);

            // Plain UI Panel collider (Layer 5, no Button) must NOT be classified as a valid button
            var panelGo = CreatePlainCollider("Test_Panel", new Vector3(500f, 500f, 505f), UILayer);
            var dPanel = detector.DetectOnce();
            Assert.That(dPanel.IsValidTarget, Is.False);
            Assert.That(dPanel.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));
            Assert.That(dPanel.HasHitSurface, Is.True);
            Object.DestroyImmediate(panelGo);

            // Plain environment collider (Layer 0, no IOrbitalGazeInteractable) -> None
            var wallGo = CreatePlainCollider("Test_Pillar", new Vector3(500f, 500f, 505f), DefaultLayer);
            var dWall = detector.DetectOnce();
            Assert.That(dWall.IsValidTarget, Is.False);
            Assert.That(dWall.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));
            Object.DestroyImmediate(wallGo);

            // Gameplay3D target with IOrbitalGazeInteractable -> Gameplay3D (and detector never invokes OnGazeActivate)
            var (planetGo, fakeTarget) = CreateGameplayTarget("Test_Planet", new Vector3(500f, 500f, 505f));
            var dPlanet = detector.DetectOnce();
            Assert.That(dPlanet.IsValidTarget, Is.True);
            Assert.That(dPlanet.Category, Is.EqualTo(OrbitalGazeTargetCategory.Gameplay3D));
            Assert.That(dPlanet.GameplayInteractable, Is.SameAs(fakeTarget));
            Assert.That(fakeTarget.ActivateCount, Is.EqualTo(0), "Detector must never activate targets.");
            Object.DestroyImmediate(planetGo);
        }

        // 2. Invalid or missing target / camera handling
        [Test]
        public void MissingCameraOrEmptySpace_ReturnsNoneSafelyWithoutExceptions()
        {
            var go = new GameObject("Test_NoCamDetector");
            _createdObjects.Add(go);
            var detector = go.AddComponent<OrbitalGazeTargetDetector>();

            // Missing camera -> returns None safely
            var dNoCam = detector.DetectOnce();
            Assert.That(dNoCam.IsValidTarget, Is.False);
            Assert.That(dNoCam.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));

            // Valid camera pointing at empty space -> returns None safely
            var (_, rigDetector, _, _, _) = CreateDetectorRig(new Vector3(900f, 900f, 900f), Vector3.up);
            var dEmpty = rigDetector.DetectOnce();
            Assert.That(dEmpty.IsValidTarget, Is.False);
            Assert.That(dEmpty.HasHitSurface, Is.False);
            Assert.That(dEmpty.TargetId, Is.EqualTo(0));
        }

        // 3 & 4. Stable target identity and no repeated enter/change events for same target
        [Test]
        public void SameTargetAcrossMultipleUpdates_KeepsStableIdentity_AndDoesNotRepeatEnterOrChangeEvents()
        {
            var (_, detector, _, _, _) = CreateDetectorRig(new Vector3(600f, 600f, 600f), Vector3.forward);
            var btnGo = CreateUIButtonTarget("Test_StableBtn", new Vector3(600f, 600f, 604f));

            int enterCount = 0;
            int changeCount = 0;
            int exitCount = 0;
            int updateCount = 0;

            detector.OnTargetEntered += _ => enterCount++;
            detector.OnTargetChanged += (_, _) => changeCount++;
            detector.OnTargetExited += _ => exitCount++;
            detector.OnTargetUpdated += _ => updateCount++;

            var d1 = detector.DetectOnce();
            var d2 = detector.DetectOnce();
            var d3 = detector.DetectOnce();

            Assert.That(d1.TargetId, Is.EqualTo(btnGo.GetInstanceID()));
            Assert.That(d2.Target, Is.EqualTo(d1.Target));
            Assert.That(d3.Target, Is.EqualTo(d1.Target));
            Assert.That(enterCount, Is.EqualTo(1), "OnTargetEntered must fire once while target remains unchanged.");
            Assert.That(changeCount, Is.EqualTo(1), "OnTargetChanged must fire once while target remains unchanged.");
            Assert.That(exitCount, Is.EqualTo(0));
            Assert.That(updateCount, Is.EqualTo(3), "OnTargetUpdated should fire each detection tick.");
        }

        // 5 & 6. Target-change and Target-exit behavior
        [Test]
        public void TargetChangeAndTargetExit_FireExpectedTransitionEventsInOrder()
        {
            var (cam, detector, _, _, _) = CreateDetectorRig(new Vector3(700f, 700f, 700f), Vector3.forward);
            var targetA = CreateUIButtonTarget("Test_TargetA", new Vector3(700f, 700f, 705f));
            var (targetB, _) = CreateGameplayTarget("Test_TargetB", new Vector3(705f, 700f, 700f));

            var events = new List<string>();
            detector.OnTargetExited += prev => events.Add("EXIT:" + prev.TargetId);
            detector.OnTargetChanged += (prev, next) => events.Add("CHANGE:" + prev.TargetId + "->" + next.TargetId);
            detector.OnTargetEntered += next => events.Add("ENTER:" + next.TargetId);

            // None -> A
            detector.DetectOnce();

            // A -> B
            cam.transform.forward = Vector3.right;
            Physics.SyncTransforms();
            detector.DetectOnce();

            // B -> None (look straight up into empty space)
            cam.transform.forward = Vector3.up;
            Physics.SyncTransforms();
            detector.DetectOnce();

            int idA = targetA.GetInstanceID();
            int idB = targetB.GetInstanceID();
            Assert.That(events, Is.EqualTo(new[]
            {
                $"CHANGE:0->{idA}",
                $"ENTER:{idA}",
                $"EXIT:{idA}",
                $"CHANGE:{idA}->{idB}",
                $"ENTER:{idB}",
                $"EXIT:{idB}",
                $"CHANGE:{idB}->0"
            }));
        }

        // 7. Layer filtering (and UI panel occlusion)
        [Test]
        public void LayerFiltering_IgnoresUnmatchedLayers_AndRespectsUIPanelOcclusion()
        {
            var (_, detector, _, _, _) = CreateDetectorRig(new Vector3(800f, 800f, 800f), Vector3.forward);

            // Button placed on IgnoreRaycastLayer (not in uiLayerMask) -> ignored
            var wrongLayerBtn = CreateUIButtonTarget("Test_WrongLayerBtn", new Vector3(800f, 800f, 803f), layer: IgnoreRaycastLayer);
            Assert.That(detector.DetectOnce().IsValidTarget, Is.False);
            Object.DestroyImmediate(wrongLayerBtn);

            // Gameplay target placed on UILayer (not in gameplayLayerMask) -> ignored
            var (wrongLayerPlanet, _) = CreateGameplayTarget("Test_WrongLayerPlanet", new Vector3(800f, 800f, 803f), layer: UILayer);
            Assert.That(detector.DetectOnce().IsValidTarget, Is.False);
            Object.DestroyImmediate(wrongLayerPlanet);

            // UI Panel (Layer 5, non-button) in front of Gameplay3D target (Layer 0) occludes ray cleanly
            CreatePlainCollider("Test_OccludingPanel", new Vector3(800f, 800f, 803f), UILayer);
            CreateGameplayTarget("Test_OccludedPlanet", new Vector3(800f, 800f, 806f), DefaultLayer);

            var occluded = detector.DetectOnce();
            Assert.That(occluded.IsValidTarget, Is.False, "UI Panel in front must prevent ray hitting Gameplay target behind it.");
            Assert.That(occluded.HasHitSurface, Is.True);
            Assert.That(occluded.HitDistance, Is.LessThan(4f));
        }

        // 8 & 9. External reticle progress (no internal timer) & reticle stays visible during external Dwell suppression
        [Test]
        public void Reticle_AcceptsExternalProgressWithoutInternalTimer_AndRemainsVisibleDuringSuppression()
        {
            var (_, detector, reticle, ring, dot) = CreateDetectorRig(new Vector3(1000f, 1000f, 1000f), Vector3.forward);
            CreateUIButtonTarget("Test_ReticleBtn", new Vector3(1000f, 1000f, 1004f));

            // Multiple DetectOnce() passes must NOT advance progressRing internally
            for (int i = 0; i < 5; i++)
            {
                detector.DetectOnce();
            }
            Assert.That(ring.fillAmount, Is.EqualTo(0f), "Detector must not have an internal dwell timer.");
            Assert.That(reticle.gameObject.activeSelf, Is.True);

            // External coordinator updates progress cleanly (clamped to [0, 1])
            detector.SetDwellProgress(0.65f);
            Assert.That(ring.fillAmount, Is.EqualTo(0.65f).Within(0.0001f));
            detector.SetDwellProgress(2.5f);
            Assert.That(ring.fillAmount, Is.EqualTo(1.0f));
            detector.SetDwellProgress(-1.0f);
            Assert.That(ring.fillAmount, Is.EqualTo(0.0f));

            // External Dwell suppression clears progress ring while keeping reticle visible & tracking valid target
            detector.SetDwellProgress(0.5f);
            detector.SetDwellSuppressedFeedback(true);
            var suppressedHit = detector.DetectOnce();

            Assert.That(suppressedHit.IsValidTarget, Is.True, "Target detection must stay active during Dwell suppression.");
            Assert.That(reticle.gameObject.activeSelf, Is.True, "Reticle must remain visible during Dwell suppression.");
            Assert.That(ring.fillAmount, Is.EqualTo(0f), "Progress ring should stay cleared while suppressed.");
            Assert.That(dot.color, Is.Not.EqualTo(Color.white), "Reticle dot should still show hover feedback on valid target.");
        }
    }
}
