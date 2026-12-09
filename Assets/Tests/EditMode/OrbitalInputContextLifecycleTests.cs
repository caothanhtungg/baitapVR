using System;
using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Isolated EditMode tests for <see cref="OrbitalInputContextController"/>,
    /// <see cref="OrbitalInputContextDirector"/>, and their integration with
    /// <see cref="OrbitalInputRouter"/>, <see cref="OrbitalUIModuleBinder"/>,
    /// <see cref="OrbitalVRBridge"/>, and <see cref="OrbitalGazeCoordinator"/>.
    /// </summary>
    public sealed class OrbitalInputContextLifecycleTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private sealed class FakeVRModeLifecycleTarget : MonoBehaviour, IVRModeToggleTarget, IVRSessionStateSource
        {
            public int ToggleCalls;
            public bool IsCardboardActive { get; private set; }
            public event Action<bool> OnCardboardStateChanged;

            public void ToggleCardboardVR() => ToggleCalls++;

            public void SimulateCardboardSessionChanged(bool isActive)
            {
                IsCardboardActive = isActive;
                OnCardboardStateChanged?.Invoke(isActive);
            }
        }

        private sealed class FakeEditorHeadTarget : MonoBehaviour, IEditorHeadRecenterTarget
        {
            public int ResetCalls;
            public void ResetHeadRotation() => ResetCalls++;
        }

        private sealed class FakeGazeTargetSource : IOrbitalGazeTargetSource
        {
            public OrbitalDetectedGazeTarget CurrentDetection { get; private set; }
            public float LastDwellProgress { get; private set; }
            public bool IsSuppressedFeedback { get; private set; }
            public bool IsReticleVisible { get; private set; } = true;

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

            public void SetDwellProgress(float normalizedProgress) => LastDwellProgress = normalizedProgress;
            public void SetDwellSuppressedFeedback(bool isSuppressed) => IsSuppressedFeedback = isSuppressed;
            public void SetReticleVisible(bool visible) => IsReticleVisible = visible;

            public void SetTarget(OrbitalDetectedGazeTarget next)
            {
                OrbitalDetectedGazeTarget prev = CurrentDetection;
                CurrentDetection = next;
                if (prev.Target != next.Target)
                {
                    OnTargetChanged?.Invoke(prev, next);
                }
                OnTargetUpdated?.Invoke(next);
            }
        }

        private sealed class FakeGazeInteractable : MonoBehaviour, IOrbitalGazeInteractable
        {
            public int EnterCount;
            public int ExitCount;
            public int ActivateCount;

            public void OnGazeEnter() => EnterCount++;
            public void OnGazeExit() => ExitCount++;
            public void OnGazeActivate() => ActivateCount++;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalVRBridge> _createdBridges = new List<OrbitalVRBridge>();
        private readonly List<OrbitalUIModuleBinder> _createdBinders = new List<OrbitalUIModuleBinder>();
        private readonly List<OrbitalGazeCoordinator> _createdCoordinators = new List<OrbitalGazeCoordinator>();
        private readonly List<OrbitalInputContextDirector> _createdDirectors = new List<OrbitalInputContextDirector>();
        private readonly List<OrbitalInputRouter> _createdRouters = new List<OrbitalInputRouter>();
        private InputActionAsset _gameControlsAsset;
        private double _mockTime;

        public override void Setup()
        {
            base.Setup();
            _mockTime = 500.0;
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null);
        }

        public override void TearDown()
        {
            for (int i = _createdCoordinators.Count - 1; i >= 0; i--)
            {
                if (_createdCoordinators[i] != null)
                {
                    _createdCoordinators[i].InvokeOnDisableForEditModeTests();
                    _createdCoordinators[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdCoordinators.Clear();

            for (int i = _createdBridges.Count - 1; i >= 0; i--)
            {
                if (_createdBridges[i] != null)
                {
                    _createdBridges[i].InvokeOnDisableForEditModeTests();
                    _createdBridges[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdBridges.Clear();

            for (int i = _createdDirectors.Count - 1; i >= 0; i--)
            {
                if (_createdDirectors[i] != null)
                {
                    _createdDirectors[i].InvokeOnDisableForEditModeTests();
                    _createdDirectors[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdDirectors.Clear();

            for (int i = _createdBinders.Count - 1; i >= 0; i--)
            {
                if (_createdBinders[i] != null)
                {
                    _createdBinders[i].InvokeOnDisableForEditModeTests();
                    _createdBinders[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdBinders.Clear();

            for (int i = _createdRouters.Count - 1; i >= 0; i--)
            {
                if (_createdRouters[i] != null)
                {
                    _createdRouters[i].InvokeOnDisableForEditModeTests();
                    _createdRouters[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdRouters.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            base.TearDown();
        }

        private void AdvanceTime(double seconds)
        {
            _mockTime += seconds;
            currentTime += seconds;
        }

        private (
            OrbitalInputRouter router,
            OrbitalInputContextDirector director,
            OrbitalVRBridge bridge,
            FakeVRModeLifecycleTarget vrTarget,
            FakeEditorHeadTarget headTarget)
            CreateCoreFixture(bool menuOpen = true, bool autoEnterVRWhenMenuClosed = false)
        {
            var go = new GameObject("Test_ContextLifecycle");
            go.SetActive(false);
            _createdObjects.Add(go);

            var router = go.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(router);
            Assert.That(router.Initialize(_gameControlsAsset, () => _mockTime), Is.True);

            var director = go.AddComponent<OrbitalInputContextDirector>();
            _createdDirectors.Add(director);
            director.Configure(router, menuOpen, autoEnterVRWhenMenuClosed);

            var vrTarget = go.AddComponent<FakeVRModeLifecycleTarget>();
            var headTarget = go.AddComponent<FakeEditorHeadTarget>();

            var bridge = go.AddComponent<OrbitalVRBridge>();
            _createdBridges.Add(bridge);
            bridge.Configure(router, vrTarget, headTarget, () => _mockTime, director);

            go.SetActive(true);
            router.InvokeAwakeForEditModeTests();
            router.InvokeOnEnableForEditModeTests();
            director.InvokeAwakeForEditModeTests();
            director.InvokeOnEnableForEditModeTests();
            bridge.InvokeAwakeForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();

            return (router, director, bridge, vrTarget, headTarget);
        }

        [Test]
        public void InitialContext_IsUI_AndLegacyPlayerMapRemainsDisabled()
        {
            var (router, director, _, _, _) = CreateCoreFixture();

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(director.IsMenuOpen, Is.True);
            Assert.That(director.BaseApplicationContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.True);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Player"), Is.False);
            Assert.That(router.IsRecenterAvailable, Is.False);
            Assert.That(router.IsToggleVRAvailable, Is.True);
        }

        [Test]
        public void Transitions_UIToGameplayToUI_GateGameplayAndUIFunctionalityCleanly()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();

            var (router, director, _, _, _) = CreateCoreFixture();

            // Attach EventSystem + InputSystemUIInputModule + OrbitalUIModuleBinder to verify UI binding preservation.
            var esGo = new GameObject("Test_EventSystem");
            esGo.SetActive(false);
            _createdObjects.Add(esGo);
            var es = esGo.AddComponent<EventSystem>();
            var uiMod = esGo.AddComponent<InputSystemUIInputModule>();
            var binder = esGo.AddComponent<OrbitalUIModuleBinder>();
            _createdBinders.Add(binder);

            var btnGo = new GameObject("Test_Button", typeof(RectTransform), typeof(Button));
            _createdObjects.Add(btnGo);

            binder.Configure(router, es, uiMod, btnGo);
            esGo.SetActive(true);
            binder.InvokeAwakeForEditModeTests();
            binder.InvokeOnEnableForEditModeTests();

            int uiNavCount = 0;
            int uiSubmitCount = 0;
            int gameplayInteractCount = 0;
            router.OnUINavigate += _ => uiNavCount++;
            router.OnUISubmit += () => uiSubmitCount++;
            router.OnGameplayInteract += () => gameplayInteractCount++;

            // 1. UI context: UI works, Gameplay unavailable, Recenter unavailable
            PressAndRelease(keyboard.rightArrowKey);
            PressAndRelease(gamepad.buttonSouth);
            PressAndRelease(keyboard.rKey);
            Assert.That(uiNavCount, Is.EqualTo(1));
            Assert.That(uiSubmitCount, Is.EqualTo(1));
            Assert.That(gameplayInteractCount, Is.EqualTo(0));
            Assert.That(router.IsRecenterAvailable, Is.False);
            Assert.That(binder.IsBound, Is.True);
            Assert.That(uiMod.actionsAsset, Is.SameAs(router.RuntimeActionsAsset));

            // 2. UI -> Gameplay
            Assert.That(director.EnterGameplay(), Is.True);
            AdvanceTime(0.05);

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(director.IsMenuOpen, Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.True);
            Assert.That(router.IsRuntimeMapEnabledForTests("Player"), Is.False);

            PressAndRelease(keyboard.rightArrowKey);
            PressAndRelease(gamepad.buttonSouth);
            PressAndRelease(keyboard.eKey);
            Assert.That(uiNavCount, Is.EqualTo(1), "UI/Navigate must not fire in Gameplay context.");
            Assert.That(uiSubmitCount, Is.EqualTo(1), "UI/Submit must not fire in Gameplay context.");
            Assert.That(gameplayInteractCount, Is.EqualTo(2), "Gameplay/Interact must fire in Gameplay context.");

            // 3. Gameplay -> UI restores UI navigation and Submit cleanly
            Assert.That(director.EnterUI(), Is.True);
            AdvanceTime(0.05);

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(director.IsMenuOpen, Is.True);
            Assert.That(uiMod.actionsAsset, Is.SameAs(router.RuntimeActionsAsset));

            PressAndRelease(keyboard.leftArrowKey);
            PressAndRelease(keyboard.enterKey);
            PressAndRelease(keyboard.eKey);
            Assert.That(uiNavCount, Is.EqualTo(2));
            Assert.That(uiSubmitCount, Is.EqualTo(2));
            Assert.That(gameplayInteractCount, Is.EqualTo(2), "Gameplay/Interact must be blocked again in UI context.");
        }

        [Test]
        public void Transitions_VRAndCardboardSession_PreserveMenuOrRestoreExactPreviousContext()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();

            var (router, director, bridge, vrTarget, headTarget) = CreateCoreFixture(
                menuOpen: true,
                autoEnterVRWhenMenuClosed: false);

            int toggleRequestCount = 0;
            int uiSubmitCount = 0;
            router.OnToggleVRRequested += () => toggleRequestCount++;
            router.OnUISubmit += () => uiSubmitCount++;

            // A. With MainVRScene default policy (menu open), Cardboard session becoming active keeps UI intact.
            vrTarget.SimulateCardboardSessionChanged(true);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI),
                "Active menu UI navigation must not be broken when Cardboard XR runs behind menu.");
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(uiSubmitCount, Is.EqualTo(1));

            // B. Explicit UI -> VR -> UI transition
            Assert.That(director.EnterVR(), Is.True);
            AdvanceTime(0.05);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.VR));
            Assert.That(director.PreviousContextBeforeVR, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsRecenterAvailable, Is.True);
            Assert.That(router.IsToggleVRAvailable, Is.True);

            // Recenter works in VR; UI submit blocked
            PressAndRelease(keyboard.rKey);
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(1));
            Assert.That(bridge.ForwardedRecenterCount, Is.EqualTo(1));
            Assert.That(uiSubmitCount, Is.EqualTo(1));

            // ToggleVR still works in VR (Hold >= 0.6s on Keyboard V)
            Press(keyboard.vKey);
            AdvanceTime(0.65);
            InputSystem.Update();
            Release(keyboard.vKey);
            Assert.That(toggleRequestCount, Is.EqualTo(1));
            Assert.That(vrTarget.ToggleCalls, Is.EqualTo(1));

            // ExitVR restores UI
            Assert.That(director.ExitVR(), Is.True);
            AdvanceTime(0.05);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsRecenterAvailable, Is.False);
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(uiSubmitCount, Is.EqualTo(2));

            // C. When menu is closed and auto-VR policy is enabled: Gameplay -> Cardboard VR -> Gameplay restore
            vrTarget.SimulateCardboardSessionChanged(false);
            director.AllowAutoEnterVRWhenMenuClosed = true;
            Assert.That(director.EnterGameplay(), Is.True);
            AdvanceTime(0.05);

            vrTarget.SimulateCardboardSessionChanged(true);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.VR));
            Assert.That(director.PreviousContextBeforeVR, Is.EqualTo(OrbitalInputContext.Gameplay));

            vrTarget.SimulateCardboardSessionChanged(false);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay),
                "Leaving Cardboard VR must restore Gameplay as the exact previous non-VR context.");
        }

        [Test]
        public void RepeatedTransitionsAndEnableDisableCycles_NeverEmitDuplicateCallbacks()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();

            var (router, director, bridge, vrTarget, headTarget) = CreateCoreFixture();

            var routerHistory = new List<(OrbitalInputContext prev, OrbitalInputContext next)>();
            var directorHistory = new List<OrbitalContextTransitionInfo>();
            router.OnContextChanged += (p, n) => routerHistory.Add((p, n));
            director.OnLifecycleTransition += info => directorHistory.Add(info);

            // Repeated EnterUI is a no-op
            Assert.That(director.EnterUI(), Is.False);
            Assert.That(director.ExitVR(), Is.False);

            // Gameplay twice -> only 1 transition
            Assert.That(director.EnterGameplay(), Is.True);
            Assert.That(director.EnterGameplay(), Is.False);

            // VR twice -> only 1 transition, preserves pre-VR Gameplay
            Assert.That(director.EnterVR(), Is.True);
            Assert.That(director.EnterVR(), Is.False);
            Assert.That(director.PreviousContextBeforeVR, Is.EqualTo(OrbitalInputContext.Gameplay));

            // ExitVR twice -> only 1 transition
            Assert.That(director.ExitVR(), Is.True);
            Assert.That(director.ExitVR(), Is.False);

            // Suspend twice / Resume twice -> only 1 each
            Assert.That(director.SuspendToNone(), Is.True);
            Assert.That(director.SuspendToNone(), Is.False);
            Assert.That(director.ResumeFromSuspend(), Is.True);
            Assert.That(director.ResumeFromSuspend(), Is.False);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // Return to UI twice
            Assert.That(director.EnterUI(), Is.True);
            Assert.That(director.EnterUI(), Is.False);

            Assert.That(routerHistory.Count, Is.EqualTo(6));
            Assert.That(directorHistory.Count, Is.EqualTo(6));

            // Repeated Disable/Enable cycles must not duplicate subscriptions
            for (int i = 0; i < 3; i++)
            {
                bridge.InvokeOnDisableForEditModeTests();
                director.InvokeOnDisableForEditModeTests();
                director.InvokeOnEnableForEditModeTests();
                bridge.InvokeOnEnableForEditModeTests();
            }

            director.EnterVR();
            AdvanceTime(0.05);
            PressAndRelease(keyboard.rKey);
            AdvanceTime(0.30);
            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);

            Assert.That(headTarget.ResetCalls, Is.EqualTo(1));
            Assert.That(vrTarget.ToggleCalls, Is.EqualTo(1));
            Assert.That(directorHistory.Count, Is.EqualTo(7));
        }

        [Test]
        public void DisableAndDestroy_LeaveZeroStaleSubscriptions()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var (router, director, bridge, vrTarget, headTarget) = CreateCoreFixture(
                menuOpen: false,
                autoEnterVRWhenMenuClosed: true);

            int lifecycleEventsAfterTeardown = 0;
            director.InvokeOnDisableForEditModeTests();
            director.InvokeOnDestroyForEditModeTests();
            bridge.InvokeOnDisableForEditModeTests();
            bridge.InvokeOnDestroyForEditModeTests();

            director.OnLifecycleTransition += _ => lifecycleEventsAfterTeardown++;

            // Disabled/destroyed director & bridge must ignore router changes, VR session changes, and Recenter.
            router.SetContext(OrbitalInputContext.Gameplay);
            vrTarget.SimulateCardboardSessionChanged(true);
            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.05);
            PressAndRelease(keyboard.rKey);

            Assert.That(lifecycleEventsAfterTeardown, Is.EqualTo(0));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.VR));
            Assert.That(headTarget.ResetCalls, Is.EqualTo(0));
            Assert.That(bridge.IsSubscribed, Is.False);
        }

        [Test]
        public void GazeVisibilityAndDwellActivation_NeverAlterRouterContext_AndSuppressionRemainsIntact()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var (router, director, _, _, _) = CreateCoreFixture();

            var source = new FakeGazeTargetSource();
            var coordGo = new GameObject("Test_GazeCoordinator");
            coordGo.SetActive(false);
            _createdObjects.Add(coordGo);

            var interactableGo = new GameObject("Test_DemoCube");
            _createdObjects.Add(interactableGo);
            var collider = interactableGo.AddComponent<BoxCollider>();
            var interactable = interactableGo.AddComponent<FakeGazeInteractable>();

            var coord = coordGo.AddComponent<OrbitalGazeCoordinator>();
            _createdCoordinators.Add(coord);
            coord.Configure(router, source, EventSystem.current);
            coordGo.SetActive(true);
            coord.InvokeAwakeForEditModeTests();
            coord.InvokeOnEnableForEditModeTests();

            var cubeTarget = new OrbitalDetectedGazeTarget(
                new OrbitalGazeTarget(interactableGo.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D),
                collider,
                interactableGo,
                uiButton: null,
                gameplayInteractable: interactable,
                hasHitSurface: true,
                hitDistance: 2f,
                hitPoint: Vector3.zero);

            // 1. In UI context, gazing at Gameplay3D target must NOT change context to Gameplay or activate target.
            source.SetTarget(cubeTarget);
            coord.Tick(2.0f);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(interactable.EnterCount, Is.EqualTo(0));
            Assert.That(interactable.ActivateCount, Is.EqualTo(0));

            // 2. Explicit EnterGameplay activates Gameplay3D hover & dwell WITHOUT altering context upon Dwell completion.
            Assert.That(director.EnterGameplay(), Is.True);
            AdvanceTime(0.05);
            coord.Tick(0.1f);
            Assert.That(interactable.EnterCount, Is.EqualTo(1));

            coord.Tick(1.5f);
            Assert.That(interactable.ActivateCount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay),
                "Dwell activation must never change Router context.");

            // Holding gaze stays latched (no repeat activation)
            coord.Tick(2.0f);
            Assert.That(interactable.ActivateCount, Is.EqualTo(1));

            // Look away to release latch, then suppress via physical Gameplay/Interact
            source.SetTarget(OrbitalDetectedGazeTarget.None);
            coord.Tick(0.35f);
            Assert.That(interactable.ExitCount, Is.EqualTo(1));

            source.SetTarget(cubeTarget);
            coord.Tick(0.5f);
            PressAndRelease(gamepad.buttonSouth); // Gameplay/Interact -> triggers 1.75s suppression & latches current target
            coord.Tick(0.1f);
            Assert.That(router.IsGazeDwellSuppressed, Is.True);
            Assert.That(source.IsSuppressedFeedback, Is.True);

            // Advance past 1.75s suppression while holding gaze -> latch still prevents duplicate activation
            AdvanceTime(2.0);
            coord.Tick(2.0f);
            Assert.That(router.IsGazeDwellSuppressed, Is.False);
            Assert.That(interactable.ActivateCount, Is.EqualTo(1));

            // Transition Gameplay -> VR -> UI cleanly exits Gameplay hover and returns to UI context
            Assert.That(director.EnterVR(), Is.True);
            coord.Tick(0.1f);
            Assert.That(interactable.ExitCount, Is.EqualTo(2));

            Assert.That(director.ExitVR(), Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(director.EnterUI(), Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
        }
    }
}
