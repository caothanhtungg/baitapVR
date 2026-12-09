using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class OrbitalGazeCoordinatorTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        // ---------------- Test Doubles ----------------

        private sealed class FakeOrbitalInputService : IOrbitalInputService
        {
            private OrbitalInputContext _context = OrbitalInputContext.None;
            private bool _isSuppressed;

            public OrbitalInputContext CurrentContext => _context;
            public PhysicalInputDeviceType ActivePhysicalDevice { get; set; } = PhysicalInputDeviceType.None;
            public bool IsInitialized { get; set; } = true;
            public bool IsGamepadConnected => false;
            public bool IsKeyboardConnected => false;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => string.Empty;

            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled { get; set; } = true;
            public float GazeDwellDuration { get; set; } = 1.75f;
            public float PhysicalSuppressionDuration { get; set; } = 1.75f;
            public bool IsGazeDwellSuppressed => _isSuppressed;
            public bool ShouldAllowGazeDwell => IsGazeDwellEnabled && !_isSuppressed;
            public float RemainingDwellSuppressionSeconds => _isSuppressed ? PhysicalSuppressionDuration : 0f;

            public bool AreVRActionsEnabled { get; set; } = true;
            public bool IsToggleVRAvailable => AreVRActionsEnabled && (_context == OrbitalInputContext.UI || _context == OrbitalInputContext.VR);
            public bool IsRecenterAvailable => AreVRActionsEnabled && _context == OrbitalInputContext.VR;

            public event Action<OrbitalInputContext, OrbitalInputContext> OnContextChanged;
            public event Action<PhysicalInputDeviceType> OnActivePhysicalDeviceChanged;
            public event Action OnConnectedDevicesChanged;
            public event Action<bool> OnGazeDwellSuppressionChanged;

            public event Action<Vector2> OnUINavigate;
            public event Action OnUISubmit;
            public event Action OnUICancel;
            public event Action<Vector2> OnUIPoint;
            public event Action OnUIClick;
            public event Action<Vector2> OnUIScroll;

            public event Action OnGameplayInteract;
            public event Action OnGameplayBack;
            public event Action OnGameplayPause;

            public event Action OnRecenterRequested;
            public event Action OnToggleVRRequested;

            public int ContextSubscriberCount => OnContextChanged?.GetInvocationList().Length ?? 0;
            public int SuppressionSubscriberCount => OnGazeDwellSuppressionChanged?.GetInvocationList().Length ?? 0;
            public int UISubmitSubscriberCount => OnUISubmit?.GetInvocationList().Length ?? 0;
            public int GameplayInteractSubscriberCount => OnGameplayInteract?.GetInvocationList().Length ?? 0;

            public void SetContext(OrbitalInputContext context)
            {
                if (_context == context) return;
                OrbitalInputContext prev = _context;
                _context = context;
                OnContextChanged?.Invoke(prev, _context);
            }

            public void SetSuppressed(bool suppressed)
            {
                if (_isSuppressed == suppressed) return;
                _isSuppressed = suppressed;
                OnGazeDwellSuppressionChanged?.Invoke(_isSuppressed);
            }

            public void EmitPhysicalUISubmit(bool alsoSuppress = true)
            {
                if (alsoSuppress)
                {
                    SetSuppressed(true);
                }
                OnUISubmit?.Invoke();
            }

            public void EmitPhysicalGameplayInteract(bool alsoSuppress = true)
            {
                if (alsoSuppress)
                {
                    SetSuppressed(true);
                }
                OnGameplayInteract?.Invoke();
            }

            public void SetVRActionsEnabled(bool enabled) => AreVRActionsEnabled = enabled;
            public void SetGazeDwellEnabled(bool enabled) => IsGazeDwellEnabled = enabled;
            public void SetGazeDwellDuration(float seconds) => GazeDwellDuration = seconds;
            public void SetPhysicalSuppressionDuration(float seconds) => PhysicalSuppressionDuration = seconds;
            public void ClearDwellSuppression() => SetSuppressed(false);

            // Suppress unused-event warnings for interface events not exercised in gaze coordinator tests.
            public void TouchUnusedEvents()
            {
                OnActivePhysicalDeviceChanged?.Invoke(PhysicalInputDeviceType.None);
                OnConnectedDevicesChanged?.Invoke();
                OnUINavigate?.Invoke(Vector2.zero);
                OnUICancel?.Invoke();
                OnUIPoint?.Invoke(Vector2.zero);
                OnUIClick?.Invoke();
                OnUIScroll?.Invoke(Vector2.zero);
                OnGameplayBack?.Invoke();
                OnGameplayPause?.Invoke();
                OnRecenterRequested?.Invoke();
                OnToggleVRRequested?.Invoke();
            }
        }

        private sealed class FakeGazeTargetSource : IOrbitalGazeTargetSource
        {
            public OrbitalDetectedGazeTarget CurrentDetection { get; private set; }
            public float LastProgress { get; private set; }
            public bool IsSuppressedFeedback { get; private set; }
            public bool IsReticleVisible { get; private set; } = true;
            public int SetReticleVisibleCallCount { get; private set; }

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

            public int TargetChangedSubscriberCount => OnTargetChanged?.GetInvocationList().Length ?? 0;
            public int TargetUpdatedSubscriberCount => OnTargetUpdated?.GetInvocationList().Length ?? 0;

            public void SetDetection(OrbitalDetectedGazeTarget next)
            {
                OrbitalDetectedGazeTarget prev = CurrentDetection;
                CurrentDetection = next;
                if (prev.Target != next.Target)
                {
                    OnTargetChanged?.Invoke(prev, next);
                }
                OnTargetUpdated?.Invoke(next);
            }

            public void EmitRepeatedUpdate()
            {
                OnTargetUpdated?.Invoke(CurrentDetection);
            }

            public void SetDwellProgress(float normalizedProgress)
            {
                LastProgress = IsSuppressedFeedback ? 0f : Mathf.Clamp01(normalizedProgress);
            }

            public void SetDwellSuppressedFeedback(bool isSuppressed)
            {
                IsSuppressedFeedback = isSuppressed;
                if (isSuppressed)
                {
                    LastProgress = 0f;
                }
            }

            public void SetReticleVisible(bool visible)
            {
                SetReticleVisibleCallCount++;
                IsReticleVisible = visible;
            }
        }

        private sealed class FakeGameplayInteractable : MonoBehaviour, IOrbitalGazeInteractable
        {
            public int EnterCount;
            public int ExitCount;
            public int ActivateCount;
            public bool ThrowOnEnter;
            public bool ThrowOnExit;
            public bool ThrowOnActivate;
            public string Label;
            public List<string> CallLog;

            public void OnGazeEnter()
            {
                if (ThrowOnEnter)
                {
                    throw new InvalidOperationException("Simulated interactable enter failure.");
                }
                EnterCount++;
                CallLog?.Add($"Enter:{Label}");
            }

            public void OnGazeExit()
            {
                if (ThrowOnExit)
                {
                    throw new InvalidOperationException("Simulated interactable exit failure.");
                }
                ExitCount++;
                CallLog?.Add($"Exit:{Label}");
            }

            public void OnGazeActivate()
            {
                if (ThrowOnActivate)
                {
                    throw new InvalidOperationException("Simulated interactable failure.");
                }
                ActivateCount++;
                CallLog?.Add($"Activate:{Label}");
            }
        }

        private sealed class SubmitHandlerProbe : MonoBehaviour, ISubmitHandler
        {
            public int SubmitCount;
            public BaseEventData LastEventData;

            public void OnSubmit(BaseEventData eventData)
            {
                SubmitCount++;
                LastEventData = eventData;
            }
        }

        // ---------------- Helpers ----------------

        private GameObject Track(GameObject go)
        {
            _createdObjects.Add(go);
            return go;
        }

        private OrbitalGazeCoordinator CreateCoordinator(
            IOrbitalInputService inputService,
            IOrbitalGazeTargetSource targetSource,
            EventSystem eventSystem = null,
            OrbitalDwellConfig? config = null,
            bool syncDuration = false)
        {
            var go = Track(new GameObject("Test_OrbitalGazeCoordinator"));
            var coordinator = go.AddComponent<OrbitalGazeCoordinator>();
            coordinator.Configure(inputService, targetSource, eventSystem, config ?? new OrbitalDwellConfig(1.0f, 0.25f), syncDuration);
            coordinator.InvokeAwakeForEditModeTests();
            coordinator.InvokeOnEnableForEditModeTests();
            return coordinator;
        }

        private EventSystem CreateEventSystem()
        {
            var go = Track(new GameObject("Test_EventSystem"));
            return go.AddComponent<EventSystem>();
        }

        private (GameObject go, Button button, SubmitHandlerProbe probe, OrbitalDetectedGazeTarget detection) CreateUIButtonTarget(
            string name,
            bool interactable = true)
        {
            var go = Track(new GameObject(name));
            go.layer = 5;
            var col = go.AddComponent<BoxCollider>();
            var btn = go.AddComponent<Button>();
            btn.interactable = interactable;
            var probe = go.AddComponent<SubmitHandlerProbe>();

            var target = new OrbitalGazeTarget(go.GetInstanceID(), OrbitalGazeTargetCategory.UIButton);
            var detection = new OrbitalDetectedGazeTarget(
                target,
                col,
                go,
                btn,
                gameplayInteractable: null,
                hasHitSurface: true,
                hitDistance: 2f,
                hitPoint: Vector3.forward * 2f);

            return (go, btn, probe, detection);
        }

        private (GameObject go, FakeGameplayInteractable interactable, OrbitalDetectedGazeTarget detection) CreateGameplayTarget(
            string name)
        {
            var go = Track(new GameObject(name));
            go.layer = 0;
            var col = go.AddComponent<BoxCollider>();
            var interactable = go.AddComponent<FakeGameplayInteractable>();

            var target = new OrbitalGazeTarget(go.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D);
            var detection = new OrbitalDetectedGazeTarget(
                target,
                col,
                go,
                uiButton: null,
                gameplayInteractable: interactable,
                hasHitSurface: true,
                hitDistance: 3f,
                hitPoint: Vector3.forward * 3f);

            return (go, interactable, detection);
        }

        // ---------------- Tests (Covering All 20 Minimum Requirements) ----------------

        [Test]
        public void TargetSynchronization_UpdatesDwellTarget_WithoutActivatingOnDetectionAlone()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_Sync");
            int onClickCount = 0;
            btn.onClick.AddListener(() => onClickCount++);

            source.SetDetection(uiDetection);

            Assert.That(coordinator.CurrentTarget, Is.EqualTo(uiDetection.Target));
            Assert.That(coordinator.DwellController.CurrentTarget, Is.EqualTo(uiDetection.Target));
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(probe.SubmitCount, Is.EqualTo(0), "Detecting a target alone must not activate it.");
            Assert.That(onClickCount, Is.EqualTo(0));
        }

        [Test]
        public void TargetChange_AndTargetExit_ResetDwellAndReticleProgress()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, _, _, btnA) = CreateUIButtonTarget("Btn_A");
            var (_, _, _, btnB) = CreateUIButtonTarget("Btn_B");

            source.SetDetection(btnA);
            coordinator.Tick(0.6f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.6f).Within(0.001f));
            Assert.That(source.LastProgress, Is.EqualTo(0.6f).Within(0.001f));

            // Target change A -> B resets dwell progress.
            source.SetDetection(btnB);
            Assert.That(coordinator.CurrentTarget, Is.EqualTo(btnB.Target));
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));

            // Accumulate partial dwell on B, then exit to None.
            coordinator.Tick(0.5f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.5f).Within(0.001f));

            source.SetDetection(OrbitalDetectedGazeTarget.None);
            Assert.That(coordinator.CurrentTarget, Is.EqualTo(OrbitalGazeTarget.None));
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));
        }

        [Test]
        public void ContextPolicy_UIPermitsUIButton_AndBlocksGameplay3D()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, gameplayInteractable, gameplayDetection) = CreateGameplayTarget("Planet_BlockedInUI");
            source.SetDetection(gameplayDetection);
            coordinator.Tick(1.5f);

            Assert.That(gameplayInteractable.ActivateCount, Is.EqualTo(0), "UI context must block Gameplay3D activation.");
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_AllowedInUI");
            int clickCount = 0;
            btn.onClick.AddListener(() => clickCount++);

            source.SetDetection(uiDetection);
            coordinator.Tick(1.0f);

            Assert.That(probe.SubmitCount, Is.EqualTo(1), "UI context must permit UIButton dwell activation.");
            Assert.That(clickCount, Is.EqualTo(1));
            Assert.That(coordinator.LastActivationResult.Succeeded, Is.True);
        }

        [Test]
        public void ContextPolicy_GameplayPermitsGameplay3D_AndBlocksUIButton()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_BlockedInGameplay");
            int clickCount = 0;
            btn.onClick.AddListener(() => clickCount++);

            source.SetDetection(uiDetection);
            coordinator.Tick(1.5f);

            Assert.That(probe.SubmitCount, Is.EqualTo(0), "Gameplay context must block UIButton activation.");
            Assert.That(clickCount, Is.EqualTo(0));
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));

            var (_, gameplayInteractable, gameplayDetection) = CreateGameplayTarget("Planet_AllowedInGameplay");
            source.SetDetection(gameplayDetection);
            coordinator.Tick(1.0f);

            Assert.That(gameplayInteractable.ActivateCount, Is.EqualTo(1), "Gameplay context must permit Gameplay3D activation.");
            Assert.That(coordinator.LastActivationResult.Succeeded, Is.True);
        }

        [Test]
        public void ContextPolicy_VRAndNone_BlockBothUIAndGameplayByDefault()
        {
            var input = new FakeOrbitalInputService();
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, _, probe, uiDetection) = CreateUIButtonTarget("Btn_Blocked");
            var (_, gameplayInteractable, gameplayDetection) = CreateGameplayTarget("Planet_Blocked");

            // VR context blocks both by default.
            input.SetContext(OrbitalInputContext.VR);
            source.SetDetection(uiDetection);
            coordinator.Tick(2.0f);
            source.SetDetection(gameplayDetection);
            coordinator.Tick(2.0f);

            // None context blocks both.
            input.SetContext(OrbitalInputContext.None);
            source.SetDetection(uiDetection);
            coordinator.Tick(2.0f);
            source.SetDetection(gameplayDetection);
            coordinator.Tick(2.0f);

            Assert.That(probe.SubmitCount, Is.EqualTo(0), "VR (default) and None contexts must block UI activation.");
            Assert.That(gameplayInteractable.ActivateCount, Is.EqualTo(0), "VR (default) and None contexts must block Gameplay3D activation.");

            // Switching context away from eligible context immediately resets partial dwell progress.
            input.SetContext(OrbitalInputContext.UI);
            source.SetDetection(uiDetection);
            coordinator.Tick(0.75f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.75f).Within(0.001f));

            input.SetContext(OrbitalInputContext.VR);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));
        }

        [Test]
        public void Suppression_ResetsProgressWithoutDisablingDetectionOrHidingReticle_AndDoesNotResumePartially()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, _, probeA, btnA) = CreateUIButtonTarget("Btn_A");
            var (_, _, probeB, btnB) = CreateUIButtonTarget("Btn_B");

            source.SetDetection(btnA);
            coordinator.Tick(0.8f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.8f).Within(0.001f));

            // Suppression begins: resets progress, shows suppressed feedback, keeps reticle visible.
            input.SetSuppressed(true);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));
            Assert.That(source.IsSuppressedFeedback, Is.True);
            Assert.That(source.IsReticleVisible, Is.True);
            Assert.That(source.SetReticleVisibleCallCount, Is.EqualTo(0), "Suppression must never hide the reticle.");

            // Target detection continues working while suppressed.
            source.SetDetection(btnB);
            coordinator.Tick(1.5f);
            Assert.That(coordinator.CurrentTarget, Is.EqualTo(btnB.Target));
            Assert.That(probeB.SubmitCount, Is.EqualTo(0), "Cannot activate while suppressed.");

            // Suppression ends: must NOT resume from previous partial progress (0.8s).
            source.SetDetection(btnA);
            input.SetSuppressed(false);
            Assert.That(source.IsSuppressedFeedback, Is.False);

            coordinator.Tick(0.3f);
            Assert.That(probeA.SubmitCount, Is.EqualTo(0), "Must not immediately complete from old partial progress.");
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.3f).Within(0.001f));

            // Completing the full fresh duration activates once.
            coordinator.Tick(0.75f);
            Assert.That(probeA.SubmitCount, Is.EqualTo(1));
        }

        [Test]
        public void PhysicalUISubmit_LatchesCurrentUIButton_ResetsProgress_AndPreventsDuplicateDwellActivation()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_PhysicalSubmit");
            int clickCount = 0;
            btn.onClick.AddListener(() => clickCount++);

            source.SetDetection(uiDetection);
            coordinator.Tick(0.85f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.85f).Within(0.001f));

            // Physical UI Submit occurs (InputSystemUIInputModule owns physical activation; coordinator only latches & resets).
            input.EmitPhysicalUISubmit(alsoSuppress: true);

            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.True);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));
            Assert.That(probe.SubmitCount, Is.EqualTo(0), "Coordinator must not emit a second Submit when physical Submit occurs.");
            Assert.That(clickCount, Is.EqualTo(0));

            // Suppression expires while gaze stays on the same button: latch MUST remain held (no duplicate Dwell activation).
            input.SetSuppressed(false);
            for (int i = 0; i < 10; i++)
            {
                coordinator.Tick(0.5f);
            }

            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.True);
            Assert.That(probe.SubmitCount, Is.EqualTo(0), "Physical Submit followed by Dwell must not duplicate activation.");
            Assert.That(clickCount, Is.EqualTo(0));

            // Looking away for disengagement duration and returning allows fresh intentional Dwell.
            source.SetDetection(OrbitalDetectedGazeTarget.None);
            coordinator.Tick(0.3f);
            source.SetDetection(uiDetection);
            coordinator.Tick(1.0f);

            Assert.That(probe.SubmitCount, Is.EqualTo(1));
            Assert.That(clickCount, Is.EqualTo(1));
        }

        [Test]
        public void PhysicalGameplayInteract_LatchesCurrentGameplay3DTarget_AndPreventsDuplicateDwellActivation()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source);

            var (_, interactable, gameplayDetection) = CreateGameplayTarget("Mars_Target");
            source.SetDetection(gameplayDetection);
            coordinator.Tick(0.8f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0.8f).Within(0.001f));

            // Physical Gameplay Interact occurs.
            input.EmitPhysicalGameplayInteract(alsoSuppress: true);

            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.True);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(source.LastProgress, Is.EqualTo(0f));
            Assert.That(interactable.ActivateCount, Is.EqualTo(0));

            // End suppression while staying on Mars: Dwell must stay latched and not fire.
            input.SetSuppressed(false);
            coordinator.Tick(3.0f);
            Assert.That(interactable.ActivateCount, Is.EqualTo(0));
            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.True);
        }

        [Test]
        public void DwellActivation_ExecutesExactlyOnce_AndRepeatedTargetUpdatesCannotBypassOrDuplicate()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source);

            var (_, interactable, gameplayDetection) = CreateGameplayTarget("Jupiter_Target");
            source.SetDetection(gameplayDetection);

            // Spam repeated target updates before Dwell finishes: must never bypass Dwell Controller.
            for (int i = 0; i < 25; i++)
            {
                source.EmitRepeatedUpdate();
            }
            Assert.That(interactable.ActivateCount, Is.EqualTo(0));

            // Complete Dwell once.
            coordinator.Tick(1.0f);
            Assert.That(interactable.ActivateCount, Is.EqualTo(1));
            Assert.That(source.LastProgress, Is.EqualTo(0f), "Reticle progress should clear after activation.");

            // Repeated ticks and target updates while still gazing at the same target must not re-activate.
            for (int i = 0; i < 20; i++)
            {
                source.EmitRepeatedUpdate();
                coordinator.Tick(0.5f);
            }

            Assert.That(interactable.ActivateCount, Is.EqualTo(1));
        }

        [Test]
        public void EnableDisableCycles_DoNotDuplicateInputOrTargetSubscriptions()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            Assert.That(input.ContextSubscriberCount, Is.EqualTo(1));
            Assert.That(input.SuppressionSubscriberCount, Is.EqualTo(1));
            Assert.That(input.UISubmitSubscriberCount, Is.EqualTo(1));
            Assert.That(input.GameplayInteractSubscriberCount, Is.EqualTo(1));
            Assert.That(source.TargetChangedSubscriberCount, Is.EqualTo(1));
            Assert.That(source.TargetUpdatedSubscriberCount, Is.EqualTo(1));

            for (int i = 0; i < 4; i++)
            {
                coordinator.InvokeOnDisableForEditModeTests();
                Assert.That(coordinator.IsSubscribedToInput, Is.False);
                Assert.That(coordinator.IsSubscribedToTargetSource, Is.False);
                Assert.That(input.ContextSubscriberCount, Is.EqualTo(0));
                Assert.That(source.TargetChangedSubscriberCount, Is.EqualTo(0));

                coordinator.InvokeOnEnableForEditModeTests();
                Assert.That(coordinator.IsSubscribedToInput, Is.True);
                Assert.That(coordinator.IsSubscribedToTargetSource, Is.True);
                Assert.That(input.ContextSubscriberCount, Is.EqualTo(1));
                Assert.That(input.UISubmitSubscriberCount, Is.EqualTo(1));
                Assert.That(input.GameplayInteractSubscriberCount, Is.EqualTo(1));
                Assert.That(source.TargetChangedSubscriberCount, Is.EqualTo(1));
                Assert.That(source.TargetUpdatedSubscriberCount, Is.EqualTo(1));
            }

            coordinator.InvokeOnDestroyForEditModeTests();
            Assert.That(input.ContextSubscriberCount, Is.EqualTo(0));
            Assert.That(source.TargetChangedSubscriberCount, Is.EqualTo(0));
        }

        [Test]
        public void UIActivation_UsesExecuteEventsSubmitHandler_AndNeverModifiesEventSystemSelection()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (otherGo, _, _, _) = CreateUIButtonTarget("Btn_KeyboardFocus");
            es.SetSelectedGameObject(otherGo);
            GameObject initialSelected = es.currentSelectedGameObject;

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_GazeTarget");
            int onClickCount = 0;
            btn.onClick.AddListener(() => onClickCount++);

            source.SetDetection(uiDetection);
            coordinator.Tick(0.5f);
            Assert.That(es.currentSelectedGameObject, Is.SameAs(initialSelected),
                "Hover/dwell progress must not alter EventSystem selection.");

            coordinator.Tick(0.6f);
            Assert.That(probe.SubmitCount, Is.EqualTo(1),
                "UI activation must dispatch through ExecuteEvents.submitHandler (ISubmitHandler), not Button.onClick.Invoke().");
            Assert.That(probe.LastEventData, Is.Not.Null,
                "UI Submit must supply valid BaseEventData.");
            Assert.That(onClickCount, Is.EqualTo(1),
                "Button.OnSubmit should invoke onClick exactly once (never double-firing).");
            Assert.That(es.currentSelectedGameObject, Is.SameAs(initialSelected),
                "UI dwell activation must not call EventSystem.SetSelectedGameObject.");

            // Leaving target also must never clear EventSystem selection.
            source.SetDetection(OrbitalDetectedGazeTarget.None);
            Assert.That(es.currentSelectedGameObject, Is.SameAs(initialSelected));
        }

        [Test]
        public void GameplayActivation_RequiresIOrbitalGazeInteractable_AndRejectsArbitraryColliders()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source);

            // Craft a detection claiming Gameplay3D on an arbitrary collider WITHOUT IOrbitalGazeInteractable.
            var plainGo = Track(new GameObject("ArbitraryCollider"));
            var col = plainGo.AddComponent<BoxCollider>();
            var bogusDetection = new OrbitalDetectedGazeTarget(
                new OrbitalGazeTarget(plainGo.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D),
                col,
                plainGo,
                uiButton: null,
                gameplayInteractable: null,
                hasHitSurface: true,
                hitDistance: 3f,
                hitPoint: Vector3.forward * 3f);

            OrbitalGazeActivationResult observedResult = default;
            coordinator.OnActivationAttempted += r => observedResult = r;

            source.SetDetection(bogusDetection);
            coordinator.Tick(1.0f);

            Assert.That(observedResult.Succeeded, Is.False);
            Assert.That(observedResult.Status, Is.EqualTo(OrbitalGazeActivationStatus.TargetUnavailable));

            // Subsequent valid IOrbitalGazeInteractable still activates cleanly (not locked).
            var (_, interactable, validDetection) = CreateGameplayTarget("ValidPlanet");
            source.SetDetection(validDetection);
            coordinator.Tick(1.0f);

            Assert.That(interactable.ActivateCount, Is.EqualTo(1));
            Assert.That(observedResult.Succeeded, Is.True);
        }

        [Test]
        public void MissingOrDestroyedReferences_AndFailedActivation_FailSafelyWithoutPermanentLock()
        {
            // 1. Completely unconfigured coordinator fails safely with zero exceptions.
            var bareGo = Track(new GameObject("Bare_Coordinator"));
            var bare = bareGo.AddComponent<OrbitalGazeCoordinator>();
            bare.InvokeAwakeForEditModeTests();
            bare.InvokeOnEnableForEditModeTests();
            Assert.DoesNotThrow(() => bare.Tick(0.5f));
            Assert.That(bare.IsReady, Is.False);
            bare.InvokeOnDisableForEditModeTests();

            // 2. Failed UI activation due to missing EventSystem does not permanently lock coordinator.
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.UI);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source, eventSystem: null);

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_Recoverable");
            source.SetDetection(uiDetection);
            coordinator.Tick(1.0f);

            Assert.That(coordinator.LastActivationResult.Succeeded, Is.False);
            Assert.That(coordinator.LastActivationResult.Status, Is.EqualTo(OrbitalGazeActivationStatus.MissingEventSystem));
            Assert.That(probe.SubmitCount, Is.EqualTo(0));
            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.False,
                "Failed activation must not leave the target permanently latched.");

            // Provide EventSystem -> coordinator recovers cleanly and activates on next full dwell.
            var es = CreateEventSystem();
            coordinator.Configure(input, source, es, new OrbitalDwellConfig(1.0f, 0.25f), syncDurationFromInput: false);
            coordinator.InvokeOnEnableForEditModeTests();
            coordinator.Tick(1.0f);
            Assert.That(probe.SubmitCount, Is.EqualTo(1));
            Assert.That(coordinator.LastActivationResult.Succeeded, Is.True);

            // 3. Throwing Gameplay interactable is caught safely and does not permanently lock coordinator.
            input.SetContext(OrbitalInputContext.Gameplay);
            var (_, faultyInteractable, faultyDetection) = CreateGameplayTarget("Faulty_Target");
            faultyInteractable.ThrowOnActivate = true;

            LogAssert.Expect(LogType.Error, new Regex(".*Activation failed with exception.*"));
            source.SetDetection(faultyDetection);
            Assert.DoesNotThrow(() => coordinator.Tick(1.0f));
            Assert.That(coordinator.LastActivationResult.Status, Is.EqualTo(OrbitalGazeActivationStatus.ExceptionThrown));
            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.False);

            // Fix the fault -> coordinator activates cleanly on next dwell without lock.
            faultyInteractable.ThrowOnActivate = false;
            coordinator.Tick(1.0f);
            Assert.That(faultyInteractable.ActivateCount, Is.EqualTo(1));
            Assert.That(coordinator.LastActivationResult.Succeeded, Is.True);
        }

        [Test]
        public void RealDetectorAdapter_SynchronizesTargetAndReticleProgressCleanly()
        {
            // Place test camera and target far away from MainVRScene origin colliders.
            var origin = new Vector3(1200f, 1200f, 1200f);

            var camGo = Track(new GameObject("Test_RealDetectorCam"));
            camGo.transform.position = origin;
            camGo.transform.rotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();

            var reticleGo = Track(new GameObject("Test_Reticle"));
            reticleGo.transform.SetParent(camGo.transform, false);
            var ringGo = Track(new GameObject("Test_Ring"));
            ringGo.transform.SetParent(reticleGo.transform, false);
            var ring = ringGo.AddComponent<Image>();

            var detectorGo = Track(new GameObject("Test_RealDetector"));
            var detector = detectorGo.AddComponent<OrbitalGazeTargetDetector>();
            detector.Configure(cam, uiMask: 1 << 5, gameplayMask: 1 << 0, maxDistance: 20f, reticle: reticleGo.transform, ring: ring);

            var planetGo = Track(new GameObject("Test_RealPlanet"));
            planetGo.layer = 0;
            planetGo.transform.position = origin + Vector3.forward * 4f;
            planetGo.AddComponent<BoxCollider>();
            var planet = planetGo.AddComponent<FakeGameplayInteractable>();
            Physics.SyncTransforms();

            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);

            var coordGo = Track(new GameObject("Test_RealCoordinator"));
            var coordinator = coordGo.AddComponent<OrbitalGazeCoordinator>();
            // Wire via the real OrbitalGazeTargetDetector overload (uses internal adapter without modifying detector).
            coordinator.Configure(
                input,
                targetSource: null,
                eventSystem: null,
                dwellConfig: new OrbitalDwellConfig(1.0f, 0.25f),
                syncDurationFromInput: false);

            // Now bind using the real OrbitalInputRouter/OrbitalGazeTargetDetector overload for detector adapter check.
            var routerGo = Track(new GameObject("Test_RealRouter"));
            var router = routerGo.AddComponent<OrbitalInputRouter>();
            router.SetContext(OrbitalInputContext.Gameplay);
            router.SetGazeDwellDuration(1.0f);

            coordinator.Configure(router, detector, eventSystem: null, dwellConfig: new OrbitalDwellConfig(1.0f, 0.25f), syncDurationFromInput: true);
            coordinator.InvokeAwakeForEditModeTests();
            coordinator.InvokeOnEnableForEditModeTests();

            detector.DetectOnce();
            Assert.That(coordinator.CurrentTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.Gameplay3D));

            coordinator.Tick(0.5f);
            Assert.That(ring.fillAmount, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(planet.ActivateCount, Is.EqualTo(0));

            coordinator.Tick(0.55f);
            Assert.That(planet.ActivateCount, Is.EqualTo(1));
            Assert.That(ring.fillAmount, Is.EqualTo(0f).Within(0.001f));

            coordinator.InvokeOnDisableForEditModeTests();
            Assert.That(planet.EnterCount, Is.EqualTo(1));
            Assert.That(planet.ExitCount, Is.EqualTo(1));
        }

        private static Type ResolveProjectType(string fullName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(fullName))
                .FirstOrDefault(t => t != null);
        }

        [Test]
        public void LegacyGazeInteractableObject_ImplementsBothInterfaces_PreservesCallbacks_AndActivatesViaCoordinator()
        {
            Type legacyInterfaceType = ResolveProjectType("VRProject.IGazeInteractable");
            Type gazeObjectType = ResolveProjectType("VRProject.GazeInteractableObject");
            Assert.That(legacyInterfaceType, Is.Not.Null, "Expected VRProject.IGazeInteractable to exist.");
            Assert.That(gazeObjectType, Is.Not.Null, "Expected VRProject.GazeInteractableObject to exist.");

            Assert.That(legacyInterfaceType.IsAssignableFrom(gazeObjectType), Is.True,
                "GazeInteractableObject must preserve legacy VRProject.IGazeInteractable.");
            Assert.That(typeof(IOrbitalGazeInteractable).IsAssignableFrom(gazeObjectType), Is.True,
                "GazeInteractableObject must implement ORBITAL.Gaze.IOrbitalGazeInteractable.");

            var origin = new Vector3(1500f, 1500f, 1500f);

            var camGo = Track(new GameObject("Test_LegacyBridgeCam"));
            camGo.transform.position = origin;
            camGo.transform.rotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();

            var cubeGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            cubeGo.name = "Test_LegacyPlanet";
            cubeGo.layer = 0;
            cubeGo.transform.position = origin + Vector3.forward * 4f;
            cubeGo.transform.localScale = Vector3.one;

            var legacyComp = (MonoBehaviour)cubeGo.AddComponent(gazeObjectType);
            MethodInfo awakeMethod = gazeObjectType.GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(awakeMethod, Is.Not.Null);
            awakeMethod.Invoke(legacyComp, null);

            FieldInfo onActivatedField = gazeObjectType.GetField("onActivated", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(onActivatedField, Is.Not.Null);
            var unityEvent = (UnityEvent)onActivatedField.GetValue(legacyComp);
            if (unityEvent == null)
            {
                unityEvent = new UnityEvent();
                onActivatedField.SetValue(legacyComp, unityEvent);
            }
            int unityEventCount = 0;
            unityEvent.AddListener(() => unityEventCount++);

            var orbitalInteractable = legacyComp as IOrbitalGazeInteractable;
            Assert.That(orbitalInteractable, Is.Not.Null);

            Physics.SyncTransforms();

            var detectorGo = Track(new GameObject("Test_LegacyBridgeDetector"));
            var detector = detectorGo.AddComponent<OrbitalGazeTargetDetector>();
            detector.Configure(cam, uiMask: 1 << 5, gameplayMask: 1 << 0, maxDistance: 20f);

            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);

            var coordinator = CreateCoordinator(
                input,
                new DetectorSourceWrapperForTests(detector),
                config: new OrbitalDwellConfig(1.0f, 0.25f));

            detector.DetectOnce();
            Assert.That(detector.CurrentDetection.Category, Is.EqualTo(OrbitalGazeTargetCategory.Gameplay3D));
            Assert.That(detector.CurrentDetection.GameplayInteractable, Is.SameAs(orbitalInteractable));
            Assert.That(cubeGo.transform.localScale.x, Is.EqualTo(1.08f).Within(0.001f),
                "Coordinator should forward OnGazeEnter() hover scale to legacy GazeInteractableObject.");
            Assert.That(unityEventCount, Is.EqualTo(0), "Hover alone must not invoke activation.");

            coordinator.Tick(1.0f);
            Assert.That(unityEventCount, Is.EqualTo(1), "Dwell completion should preserve existing onActivated behavior once.");

            // Legacy interface callability check
            MethodInfo legacyActivate = legacyInterfaceType.GetMethod("OnGazeActivate");
            Assert.That(legacyActivate, Is.Not.Null);
            legacyActivate.Invoke(legacyComp, null);
            Assert.That(unityEventCount, Is.EqualTo(2));

            // Looking away restores base hover scale via OnGazeExit()
            camGo.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            detector.DetectOnce();
            Assert.That(cubeGo.transform.localScale.x, Is.EqualTo(1.0f).Within(0.001f),
                "Looking away should invoke OnGazeExit() and restore base scale.");

            coordinator.InvokeOnDisableForEditModeTests();
        }

        [Test]
        public void GameplayHoverCallbacks_FireEnterOnce_ExitBeforeEnterOnSwitch_AndExitOnLookAwayOrDisable()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source);

            var callLog = new List<string>();
            var (_, targetA, detectA) = CreateGameplayTarget("Planet_A");
            targetA.Label = "A";
            targetA.CallLog = callLog;

            var (_, targetB, detectB) = CreateGameplayTarget("Planet_B");
            targetB.Label = "B";
            targetB.CallLog = callLog;

            // Enter A once; repeated updates/ticks must not duplicate Enter.
            source.SetDetection(detectA);
            for (int i = 0; i < 6; i++)
            {
                source.EmitRepeatedUpdate();
                coordinator.Tick(0.05f);
            }
            Assert.That(targetA.EnterCount, Is.EqualTo(1));
            Assert.That(targetA.ExitCount, Is.EqualTo(0));
            Assert.That(targetA.ActivateCount, Is.EqualTo(0), "Enter/Exit callbacks must not trigger activation.");

            // Physical suppression must not trigger spurious Exit or disable hover.
            input.SetSuppressed(true);
            coordinator.Tick(0.1f);
            Assert.That(targetA.ExitCount, Is.EqualTo(0));
            input.SetSuppressed(false);

            // Switch A -> B must call Exit(A) strictly before Enter(B).
            source.SetDetection(detectB);
            Assert.That(targetA.ExitCount, Is.EqualTo(1));
            Assert.That(targetB.EnterCount, Is.EqualTo(1));
            Assert.That(callLog, Is.EqualTo(new[] { "Enter:A", "Exit:A", "Enter:B" }));

            // Looking away fires Exit(B) once.
            source.SetDetection(OrbitalDetectedGazeTarget.None);
            Assert.That(targetB.ExitCount, Is.EqualTo(1));
            Assert.That(callLog, Is.EqualTo(new[] { "Enter:A", "Exit:A", "Enter:B", "Exit:B" }));

            // Re-enter A then disable coordinator -> Exit(A) fires cleanly.
            source.SetDetection(detectA);
            Assert.That(targetA.EnterCount, Is.EqualTo(2));
            coordinator.InvokeOnDisableForEditModeTests();
            Assert.That(targetA.ExitCount, Is.EqualTo(2));
        }

        [Test]
        public void GameplayHoverCallbacks_ExitOnIneligibleContext_BlockedInVRAndNone_AndDoNotTouchUIButtons()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.VR);
            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(input, source, es);

            var (_, targetA, detectA) = CreateGameplayTarget("Planet_A");
            var (_, targetB, detectB) = CreateGameplayTarget("Planet_B");
            var (_, _, _, uiButtonDetect) = CreateUIButtonTarget("Btn_Menu");

            // VR default and None contexts do not trigger enter/exit callbacks.
            source.SetDetection(detectA);
            coordinator.Tick(0.2f);
            input.SetContext(OrbitalInputContext.None);
            coordinator.Tick(0.2f);
            input.SetContext(OrbitalInputContext.UI);
            coordinator.Tick(0.2f);

            Assert.That(targetA.EnterCount, Is.EqualTo(0));
            Assert.That(targetA.ExitCount, Is.EqualTo(0));

            // Entering Gameplay while looking at A calls Enter(A) once.
            input.SetContext(OrbitalInputContext.Gameplay);
            Assert.That(targetA.EnterCount, Is.EqualTo(1));
            Assert.That(targetA.ExitCount, Is.EqualTo(0));

            // Switching to VR exits A once.
            input.SetContext(OrbitalInputContext.VR);
            Assert.That(targetA.ExitCount, Is.EqualTo(1));

            // Returning to Gameplay and switching to UIButton calls Exit(A) once; UI receives no Gameplay callbacks.
            input.SetContext(OrbitalInputContext.Gameplay);
            Assert.That(targetA.EnterCount, Is.EqualTo(2));
            source.SetDetection(uiButtonDetect);
            Assert.That(targetA.ExitCount, Is.EqualTo(2));

            // Same-frame context change (Gameplay -> None) followed by target change (A -> B) does not duplicate Exit or Enter B.
            source.SetDetection(detectA);
            Assert.That(targetA.EnterCount, Is.EqualTo(3));

            input.SetContext(OrbitalInputContext.None);
            source.SetDetection(detectB);
            Assert.That(targetA.ExitCount, Is.EqualTo(3), "Context switch already exited A; same-frame target switch must not duplicate Exit(A).");
            Assert.That(targetB.EnterCount, Is.EqualTo(0), "B must not receive Enter in None context.");
        }

        [Test]
        public void GameplayHoverCallbacks_HandleDestroyedDisabledAndThrowingTargetsSafely()
        {
            var input = new FakeOrbitalInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var source = new FakeGazeTargetSource();
            var coordinator = CreateCoordinator(input, source);

            // 1. Disabling hovered component fires Exit cleanly once without exceptions.
            var (goA, targetA, detectA) = CreateGameplayTarget("Disableable_Target");
            source.SetDetection(detectA);
            Assert.That(targetA.EnterCount, Is.EqualTo(1));

            targetA.enabled = false;
            Assert.DoesNotThrow(() => coordinator.Tick(0.02f));
            Assert.That(targetA.ExitCount, Is.EqualTo(1));
            source.SetDetection(OrbitalDetectedGazeTarget.None);
            Assert.That(targetA.ExitCount, Is.EqualTo(1), "Must not double-exit disabled target.");

            // 2. Destroying hovered GameObject fails safely with zero MissingReferenceException.
            var (goB, targetB, detectB) = CreateGameplayTarget("Destroyable_Target");
            source.SetDetection(detectB);
            Assert.That(targetB.EnterCount, Is.EqualTo(1));

            UnityEngine.Object.DestroyImmediate(goB);
            Assert.DoesNotThrow(() => source.SetDetection(OrbitalDetectedGazeTarget.None));
            Assert.DoesNotThrow(() => coordinator.Tick(0.02f));
            Assert.That(coordinator.HasHoveredGameplayTarget, Is.False);

            // 3. Throwing OnGazeEnter / OnGazeExit is safely isolated and never locks subsequent valid targets.
            var (_, faulty, detectFaulty) = CreateGameplayTarget("ThrowingHover_Target");
            faulty.ThrowOnEnter = true;
            faulty.ThrowOnExit = true;
            LogAssert.Expect(LogType.Error, new Regex(".*OnGazeEnter failed with exception.*"));
            Assert.DoesNotThrow(() => source.SetDetection(detectFaulty));

            LogAssert.Expect(LogType.Error, new Regex(".*OnGazeExit failed with exception.*"));
            var (_, clean, detectClean) = CreateGameplayTarget("CleanRecovery_Target");
            Assert.DoesNotThrow(() => source.SetDetection(detectClean));
            Assert.That(clean.EnterCount, Is.EqualTo(1));
            Assert.That(clean.ExitCount, Is.EqualTo(0));
            coordinator.Tick(1.0f);
            Assert.That(clean.ActivateCount, Is.EqualTo(1));
        }

        [Test]
        public void VRModeManager_StandardAndGazeModes_SyncRouterDwellWithoutLeavingGameplayOrBreakingVR()
        {
            Type vrModeManagerType = ResolveProjectType("VRProject.VRModeManager");
            Assert.That(vrModeManagerType, Is.Not.Null, "Expected VRProject.VRModeManager to exist.");

            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(
                "Assets/VRProject/Input/GameControls.inputactions");
            Assert.That(asset, Is.Not.Null, "Expected GameControls.inputactions asset.");

            var routerGo = Track(new GameObject("Test_ModeRouter"));
            var router = routerGo.AddComponent<OrbitalInputRouter>();
            router.Initialize(asset);
            router.InvokeOnEnableForEditModeTests();
            router.SetContext(OrbitalInputContext.UI);

            var source = new FakeGazeTargetSource();
            var es = CreateEventSystem();
            var coordinator = CreateCoordinator(
                router,
                source,
                es,
                config: new OrbitalDwellConfig(1.0f, 0.25f),
                syncDuration: true);

            var (_, btn, probe, uiDetection) = CreateUIButtonTarget("Btn_ModeTest");
            source.SetDetection(uiDetection);

            var modeGo = Track(new GameObject("Test_VRModeManager"));
            var modeManager = (MonoBehaviour)modeGo.AddComponent(vrModeManagerType);

            MethodInfo setInputService = vrModeManagerType.GetMethod("SetInputService", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo setStandardMode = vrModeManagerType.GetMethod("SetStandardMode", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo setGazeMode = vrModeManagerType.GetMethod("SetGazeMode", BindingFlags.Instance | BindingFlags.Public);
            Assert.That(setInputService, Is.Not.Null);
            Assert.That(setStandardMode, Is.Not.Null);
            Assert.That(setGazeMode, Is.Not.Null);

            setInputService.Invoke(modeManager, new object[] { router });

            // Standard Mode must disable Gaze Dwell on Router while keeping active UI context intact.
            setStandardMode.Invoke(modeManager, null);
            Assert.That(router.IsGazeDwellEnabled, Is.False);
            Assert.That(router.ShouldAllowGazeDwell, Is.False);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            coordinator.Tick(2.0f);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));
            Assert.That(probe.SubmitCount, Is.EqualTo(0), "Dwell must not fire while Standard Mode is active.");

            // Gaze Mode re-enables Dwell and must keep UI context active when UI is active.
            setGazeMode.Invoke(modeManager, null);
            Assert.That(router.IsGazeDwellEnabled, Is.True);
            Assert.That(router.ShouldAllowGazeDwell, Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            coordinator.Tick(router.GazeDwellDuration + 0.05f);
            Assert.That(probe.SubmitCount, Is.EqualTo(1));

            // VR context continues blocking Dwell by default and preserves ToggleVR / Recenter availability.
            source.SetDetection(OrbitalDetectedGazeTarget.None);
            coordinator.Tick(0.3f);
            router.SetContext(OrbitalInputContext.VR);
            setGazeMode.Invoke(modeManager, null);
            source.SetDetection(uiDetection);
            coordinator.Tick(2.0f);

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.VR));
            Assert.That(router.IsToggleVRAvailable, Is.True);
            Assert.That(router.IsRecenterAvailable, Is.True);
            Assert.That(probe.SubmitCount, Is.EqualTo(1), "VR context must continue blocking Dwell by default.");

            coordinator.InvokeOnDisableForEditModeTests();
            router.InvokeOnDisableForEditModeTests();
            router.InvokeOnDestroyForEditModeTests();
        }

        private sealed class DetectorSourceWrapperForTests : IOrbitalGazeTargetSource
        {
            private readonly OrbitalGazeTargetDetector _detector;

            public DetectorSourceWrapperForTests(OrbitalGazeTargetDetector detector)
            {
                _detector = detector;
            }

            public OrbitalDetectedGazeTarget CurrentDetection => _detector.CurrentDetection;

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged
            {
                add => _detector.OnTargetChanged += value;
                remove => _detector.OnTargetChanged -= value;
            }

            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated
            {
                add => _detector.OnTargetUpdated += value;
                remove => _detector.OnTargetUpdated -= value;
            }

            public void SetDwellProgress(float normalizedProgress) => _detector.SetDwellProgress(normalizedProgress);
            public void SetDwellSuppressedFeedback(bool isSuppressed) => _detector.SetDwellSuppressedFeedback(isSuppressed);
            public void SetReticleVisible(bool visible) => _detector.SetReticleVisible(visible);
        }
    }
}
