using System;
using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Isolated EditMode integration tests verifying <see cref="OrbitalMenuContextBridge"/>,
    /// <see cref="OrbitalMenuReturnInteractable"/>, <see cref="OrbitalInputContextDirector"/>,
    /// <see cref="OrbitalUIModuleBinder"/>, and <see cref="OrbitalGazeCoordinator"/> together.
    /// </summary>
    public sealed class OrbitalMenuContextIntegrationTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private sealed class SpyContextController : IOrbitalInputContextController, IDisposable
        {
            private readonly OrbitalInputContextController _inner;

            public SpyContextController(IOrbitalInputService service, bool initialMenuOpen = true)
            {
                _inner = new OrbitalInputContextController(service, initialMenuOpen, allowAutoEnterVRWhenMenuClosed: false);
                _inner.OnLifecycleTransition += info => OnLifecycleTransition?.Invoke(info);
            }

            public int EnterUICalls { get; private set; }
            public int EnterGameplayCalls { get; private set; }
            public int EnterVRCalls { get; private set; }
            public int ExitVRCalls { get; private set; }

            public OrbitalInputContext CurrentContext => _inner.CurrentContext;
            public OrbitalInputContext BaseApplicationContext => _inner.BaseApplicationContext;
            public OrbitalInputContext PreviousContextBeforeVR => _inner.PreviousContextBeforeVR;
            public bool IsMenuOpen => _inner.IsMenuOpen;
            public bool IsVRSessionActive => _inner.IsVRSessionActive;
            public bool IsSuspended => _inner.IsSuspended;

            public bool AllowAutoEnterVRWhenMenuClosed
            {
                get => _inner.AllowAutoEnterVRWhenMenuClosed;
                set => _inner.AllowAutoEnterVRWhenMenuClosed = value;
            }

            public event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;

            public bool EnterUI()
            {
                EnterUICalls++;
                return _inner.EnterUI();
            }

            public bool EnterGameplay()
            {
                EnterGameplayCalls++;
                return _inner.EnterGameplay();
            }

            public bool EnterVR()
            {
                EnterVRCalls++;
                return _inner.EnterVR();
            }

            public bool ExitVR()
            {
                ExitVRCalls++;
                return _inner.ExitVR();
            }

            public bool SuspendToNone() => _inner.SuspendToNone();
            public bool ResumeFromSuspend() => _inner.ResumeFromSuspend();
            public void NotifyVRSessionStateChanged(bool isVRSessionActive) => _inner.NotifyVRSessionStateChanged(isVRSessionActive);
            public void Dispose() => _inner.Dispose();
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

        private sealed class FakeGameplayInteractable : MonoBehaviour, IOrbitalGazeInteractable
        {
            public int EnterCount;
            public int ExitCount;
            public int ActivateCount;

            public void OnGazeEnter() => EnterCount++;
            public void OnGazeExit() => ExitCount++;
            public void OnGazeActivate() => ActivateCount++;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalMenuContextBridge> _createdBridges = new List<OrbitalMenuContextBridge>();
        private readonly List<OrbitalMenuReturnInteractable> _createdReturnControls = new List<OrbitalMenuReturnInteractable>();
        private readonly List<OrbitalGazeCoordinator> _createdCoordinators = new List<OrbitalGazeCoordinator>();
        private readonly List<OrbitalInputContextDirector> _createdDirectors = new List<OrbitalInputContextDirector>();
        private readonly List<OrbitalUIModuleBinder> _createdBinders = new List<OrbitalUIModuleBinder>();
        private readonly List<OrbitalInputRouter> _createdRouters = new List<OrbitalInputRouter>();
        private readonly List<IDisposable> _disposables = new List<IDisposable>();

        private InputActionAsset _gameControlsAsset;
        private double _mockTime;

        public override void Setup()
        {
            base.Setup();
            _mockTime = 600.0;
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null);
        }

        public override void TearDown()
        {
            for (int i = _createdBridges.Count - 1; i >= 0; i--)
            {
                if (_createdBridges[i] != null)
                {
                    _createdBridges[i].InvokeOnDisableForEditModeTests();
                    _createdBridges[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdBridges.Clear();

            for (int i = _createdReturnControls.Count - 1; i >= 0; i--)
            {
                if (_createdReturnControls[i] != null)
                {
                    _createdReturnControls[i].InvokeOnDisableForEditModeTests();
                    _createdReturnControls[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdReturnControls.Clear();

            for (int i = _createdCoordinators.Count - 1; i >= 0; i--)
            {
                if (_createdCoordinators[i] != null)
                {
                    _createdCoordinators[i].InvokeOnDisableForEditModeTests();
                    _createdCoordinators[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdCoordinators.Clear();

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

            for (int i = _disposables.Count - 1; i >= 0; i--)
            {
                _disposables[i]?.Dispose();
            }
            _disposables.Clear();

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

        private OrbitalInputRouter CreateInitializedRouter(out EventSystem eventSystem, out OrbitalUIModuleBinder binder)
        {
            var routerGo = TrackObject(new GameObject("Test_MenuRouter"));
            routerGo.SetActive(false);
            var router = routerGo.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(router);
            Assert.That(router.Initialize(_gameControlsAsset, () => _mockTime), Is.True);
            routerGo.SetActive(true);
            router.InvokeAwakeForEditModeTests();
            router.InvokeOnEnableForEditModeTests();

            var esGo = TrackObject(new GameObject("Test_EventSystem"));
            esGo.SetActive(false);
            eventSystem = esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();

            binder = routerGo.AddComponent<OrbitalUIModuleBinder>();
            _createdBinders.Add(binder);
            esGo.SetActive(true);
            binder.Configure(router, eventSystem, module);
            binder.InvokeAwakeForEditModeTests();
            binder.InvokeOnEnableForEditModeTests();

            return router;
        }

        private void CreateMenuFixture(
            out GameObject menuPanel,
            out Button entryButton,
            out Button secondaryButton,
            out OrbitalMenuReturnInteractable returnControl,
            out BoxCollider returnCollider)
        {
            var canvasGo = TrackObject(new GameObject("Test_MenuCanvas", typeof(Canvas)));
            canvasGo.layer = 5;

            menuPanel = TrackObject(new GameObject("Panel", typeof(RectTransform)));
            menuPanel.layer = 5;
            menuPanel.transform.SetParent(canvasGo.transform, false);

            var entryGo = TrackObject(new GameObject("BtnEnterGameplay", typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider)));
            entryGo.layer = 5;
            entryGo.transform.SetParent(menuPanel.transform, false);
            entryButton = entryGo.GetComponent<Button>();

            var otherGo = TrackObject(new GameObject("BtnGazeMode", typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider)));
            otherGo.layer = 5;
            otherGo.transform.SetParent(menuPanel.transform, false);
            secondaryButton = otherGo.GetComponent<Button>();

            var returnGo = TrackObject(new GameObject("GameplayReturnControl", typeof(RectTransform), typeof(Image), typeof(BoxCollider), typeof(OrbitalMenuReturnInteractable)));
            returnGo.layer = 0;
            returnGo.transform.SetParent(canvasGo.transform, false);
            returnCollider = returnGo.GetComponent<BoxCollider>();
            returnControl = returnGo.GetComponent<OrbitalMenuReturnInteractable>();
            _createdReturnControls.Add(returnControl);
            returnControl.InvokeAwakeForEditModeTests();
            returnControl.InvokeOnEnableForEditModeTests();
        }

        private OrbitalMenuContextBridge CreateBridge(
            IOrbitalInputContextController controller,
            IOrbitalInputService inputService,
            Button entryButton,
            GameObject menuPanel,
            OrbitalMenuReturnInteractable returnControl,
            OrbitalUIModuleBinder binder = null)
        {
            var bridgeGo = TrackObject(new GameObject("Test_MenuBridge"));
            var bridge = bridgeGo.AddComponent<OrbitalMenuContextBridge>();
            _createdBridges.Add(bridge);
            bridge.InvokeAwakeForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();
            bridge.Configure(controller, inputService, entryButton, menuPanel, returnControl, enableGameplayBack: true, enableGameplayPause: true, binder: binder);
            return bridge;
        }

        private OrbitalGazeCoordinator CreateCoordinator(
            OrbitalInputRouter router,
            FakeGazeTargetSource source,
            EventSystem eventSystem)
        {
            var coordGo = TrackObject(new GameObject("Test_Coordinator"));
            var coord = coordGo.AddComponent<OrbitalGazeCoordinator>();
            _createdCoordinators.Add(coord);
            coord.InvokeAwakeForEditModeTests();
            coord.InvokeOnEnableForEditModeTests();
            coord.Configure(router, source, eventSystem, new OrbitalDwellConfig(1.5f, 0.25f, true), true);
            return coord;
        }

        private GameObject TrackObject(GameObject go)
        {
            _createdObjects.Add(go);
            return go;
        }

        private static OrbitalDetectedGazeTarget MakeUIDetection(Button button)
        {
            return new OrbitalDetectedGazeTarget(
                new OrbitalGazeTarget(button.gameObject.GetInstanceID(), OrbitalGazeTargetCategory.UIButton),
                button.GetComponent<Collider>(),
                button.gameObject,
                button,
                null,
                true,
                2.0f,
                Vector3.zero);
        }

        private static OrbitalDetectedGazeTarget MakeGameplayDetection(
            GameObject go,
            Collider col,
            IOrbitalGazeInteractable interactable)
        {
            return new OrbitalDetectedGazeTarget(
                new OrbitalGazeTarget(go.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D),
                col,
                go,
                null,
                interactable,
                true,
                2.0f,
                Vector3.zero);
        }

        private void AdvanceCoord(OrbitalGazeCoordinator coordinator, float totalSeconds, float stepSeconds = 0.25f)
        {
            float elapsed = 0f;
            while (elapsed < totalSeconds)
            {
                float dt = Mathf.Min(stepSeconds, totalSeconds - elapsed);
                _mockTime += dt;
                coordinator.Tick(dt);
                elapsed += dt;
            }
        }

        [Test]
        public void MenuEntryButton_CallsEnterGameplayExactlyOnce_AndSyncsVisibilityAndMaps()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out _);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out Button secondaryBtn, out OrbitalMenuReturnInteractable returnCtrl, out _);
            int secondaryClicks = 0;
            secondaryBtn.onClick.AddListener(() => secondaryClicks++);

            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, entryBtn, panel, returnCtrl);

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(returnCtrl.gameObject.activeSelf, Is.False);

            // Ordinary menu buttons do not alter context or enter VR.
            secondaryBtn.onClick.Invoke();
            Assert.That(secondaryClicks, Is.EqualTo(1));
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(0));
            Assert.That(spy.EnterVRCalls, Is.EqualTo(0));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            // Entry button calls EnterGameplay exactly once.
            ExecuteEvents.Execute<ISubmitHandler>(entryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);

            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(1));
            Assert.That(spy.EnterVRCalls, Is.EqualTo(0));
            Assert.That(bridge.GameplayEnteredCount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(panel.activeSelf, Is.False);
            Assert.That(returnCtrl.gameObject.activeSelf, Is.True);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.True);
        }

        [Test]
        public void ReturnToMenu_ViaReturnControlAndGameplayBack_CallsEnterUIExactlyOnceEachCycle()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out _);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out _, out OrbitalMenuReturnInteractable returnCtrl, out _);
            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, entryBtn, panel, returnCtrl);

            // Cycle 1: Menu -> Gameplay via entry button, Gameplay -> Menu via ReturnControl dwell activation.
            entryBtn.onClick.Invoke();
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            returnCtrl.OnGazeActivate();
            Assert.That(spy.EnterUICalls, Is.EqualTo(1));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(panel.activeSelf, Is.True);
            Assert.That(returnCtrl.gameObject.activeSelf, Is.False);

            // Cycle 2: Menu -> Gameplay via entry button, Gameplay -> Menu via physical Gameplay/Back (Escape).
            entryBtn.onClick.Invoke();
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            AdvanceTime(0.05);
            PressAndRelease(keyboard.escapeKey);

            Assert.That(spy.EnterUICalls, Is.EqualTo(2));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(2));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(es.sendNavigationEvents, Is.True);
        }

        [Test]
        public void RepeatedSubmitAndReturnCalls_NeverTriggerDuplicateTransitions()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out _);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out _, out OrbitalMenuReturnInteractable returnCtrl, out _);
            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, entryBtn, panel, returnCtrl);

            // Repeated Submit on entry button must only execute EnterGameplay once.
            ExecuteEvents.Execute<ISubmitHandler>(entryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            ExecuteEvents.Execute<ISubmitHandler>(entryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            entryBtn.onClick.Invoke();
            bridge.RequestEnterGameplay();

            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(1));
            Assert.That(bridge.GameplayEnteredCount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // Repeated Return activation must only execute EnterUI once.
            returnCtrl.OnGazeActivate();
            returnCtrl.OnGazeActivate();
            bridge.RequestEnterUI();

            Assert.That(spy.EnterUICalls, Is.EqualTo(1));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
        }

        [Test]
        public void AfterReturningToMenu_UIRemainsFunctional_AndGameplay3DIsBlocked()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out OrbitalUIModuleBinder binder);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out Button secondaryBtn, out OrbitalMenuReturnInteractable returnCtrl, out BoxCollider returnCol);
            int secondaryClicks = 0;
            secondaryBtn.onClick.AddListener(() => secondaryClicks++);

            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, entryBtn, panel, returnCtrl, binder);
            var fakeSource = new FakeGazeTargetSource();
            OrbitalGazeCoordinator coordinator = CreateCoordinator(router, fakeSource, es);

            var gameplayTargetGo = TrackObject(new GameObject("Test_Cube", typeof(BoxCollider)));
            var gameplayTarget = gameplayTargetGo.AddComponent<FakeGameplayInteractable>();
            var gameplayDetection = MakeGameplayDetection(gameplayTargetGo, gameplayTargetGo.GetComponent<BoxCollider>(), gameplayTarget);

            // Enter Gameplay with entryBtn selected -> selection is remembered before Panel hides.
            es.SetSelectedGameObject(entryBtn.gameObject);
            ExecuteEvents.Execute<ISubmitHandler>(entryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(es.currentSelectedGameObject, Is.Null);

            fakeSource.SetTarget(gameplayDetection);
            coordinator.Tick(0.1f);
            Assert.That(gameplayTarget.EnterCount, Is.EqualTo(1));

            AdvanceCoord(coordinator, 1.55f);
            Assert.That(gameplayTarget.ActivateCount, Is.EqualTo(1));
            Assert.That(coordinator.LastActivationResult.Status, Is.EqualTo(OrbitalGazeActivationStatus.Succeeded));

            // Return to Menu via GameplayReturnControl gaze Dwell!
            var returnDetection = MakeGameplayDetection(returnCtrl.gameObject, returnCol, returnCtrl);
            fakeSource.SetTarget(returnDetection);
            AdvanceCoord(coordinator, 1.55f);
            Assert.That(gameplayTarget.ExitCount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(panel.activeSelf, Is.True);

            // Gameplay3D target is now blocked again in UI context!
            fakeSource.SetTarget(gameplayDetection);
            AdvanceCoord(coordinator, 1.65f);
            Assert.That(gameplayTarget.ActivateCount, Is.EqualTo(1));
            Assert.That(coordinator.HasHoveredGameplayTarget, Is.False);

            // UI navigation & Submit + selection restoration work automatically after returning!
            Assert.That(binder.IsBound, Is.True);
            Assert.That(es.sendNavigationEvents, Is.True);
            Assert.That(es.currentSelectedGameObject, Is.EqualTo(entryBtn.gameObject));
            es.SetSelectedGameObject(secondaryBtn.gameObject);
            ExecuteEvents.Execute<ISubmitHandler>(secondaryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(secondaryClicks, Is.EqualTo(1));
        }

        [Test]
        public void GazeDwellActivation_FollowsSameTransitionPathAsPhysicalSubmit_PreservingSuppressionAndLatch()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out _);
            var dirGo = TrackObject(new GameObject("Test_Director"));
            var director = dirGo.AddComponent<OrbitalInputContextDirector>();
            _createdDirectors.Add(director);
            director.InvokeAwakeForEditModeTests();
            director.InvokeOnEnableForEditModeTests();
            director.Configure(router, menuOpen: true, autoEnterVRWhenMenuClosed: false);

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out _, out OrbitalMenuReturnInteractable returnCtrl, out _);
            OrbitalMenuContextBridge bridge = CreateBridge(director, router, entryBtn, panel, returnCtrl);

            var fakeSource = new FakeGazeTargetSource();
            OrbitalGazeCoordinator coordinator = CreateCoordinator(router, fakeSource, es);
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            // Look at entryBtn while pressing Gamepad ButtonSouth physically.
            fakeSource.SetTarget(MakeUIDetection(entryBtn));
            AdvanceTime(0.05);
            PressAndRelease(gamepad.buttonSouth);

            // Simulate EventSystem Submit delivering to entryBtn (or Coordinator + InputModule convergence).
            ExecuteEvents.Execute<ISubmitHandler>(entryBtn.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(router.IsGazeDwellSuppressed, Is.True);
            Assert.That(bridge.GameplayEnteredCount, Is.EqualTo(1));

            // Suppression prevents Dwell in Gameplay until duration expires cleanly.
            var cubeGo = TrackObject(new GameObject("Test_CubeSupp", typeof(BoxCollider)));
            var cube = cubeGo.AddComponent<FakeGameplayInteractable>();
            fakeSource.SetTarget(MakeGameplayDetection(cubeGo, cubeGo.GetComponent<BoxCollider>(), cube));
            AdvanceCoord(coordinator, 1.50f);
            Assert.That(cube.ActivateCount, Is.EqualTo(0), "Physical suppression must delay Dwell even across menu entry.");

            // Return to Menu and let suppression expire.
            bridge.RequestEnterUI();
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            _mockTime += 2.0;
            coordinator.Tick(0.05f);
            Assert.That(router.IsGazeDwellSuppressed, Is.False);

            // Now Gaze Dwell alone on entryBtn activates via ISubmitHandler -> Button.onClick -> EnterGameplay().
            fakeSource.SetTarget(MakeUIDetection(entryBtn));
            AdvanceCoord(coordinator, 1.55f);

            Assert.That(coordinator.LastActivationResult.Status, Is.EqualTo(OrbitalGazeActivationStatus.Succeeded));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(bridge.GameplayEnteredCount, Is.EqualTo(2));
            Assert.That(coordinator.DwellController.HasActiveLatch, Is.True);
            Assert.That(coordinator.DwellController.IsCurrentTargetLatched, Is.True);
        }

        [Test]
        public void DisableAndDestroy_LeaveZeroStaleCallbacks()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out _, out _);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            CreateMenuFixture(out GameObject panel, out Button entryBtn, out _, out OrbitalMenuReturnInteractable returnCtrl, out _);
            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, entryBtn, panel, returnCtrl);

            // Multiple Enable/Disable cycles must never duplicate listeners.
            bridge.InvokeOnDisableForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();
            bridge.InvokeOnDisableForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();

            entryBtn.onClick.Invoke();
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(1));

            // Disable + Destroy bridge & return control.
            bridge.InvokeOnDisableForEditModeTests();
            bridge.InvokeOnDestroyForEditModeTests();
            returnCtrl.InvokeOnDisableForEditModeTests();
            returnCtrl.InvokeOnDestroyForEditModeTests();

            Assert.That(bridge.IsSubscribedToEntryButton, Is.False);
            Assert.That(bridge.IsSubscribedToReturnControl, Is.False);
            Assert.That(bridge.IsSubscribedToRouter, Is.False);

            // Pressing Escape (Gameplay/Back) or invoking returnControl / entryBtn leaves zero callbacks & exceptions.
            AdvanceTime(0.05);
            PressAndRelease(keyboard.escapeKey);

            returnCtrl.OnGazeActivate();
            entryBtn.onClick.Invoke();

            Assert.That(spy.EnterUICalls, Is.EqualTo(0));
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(1));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(0));
        }

        [Test]
        public void ModeButtons_KeepOriginalModeCallbacks_AndNeverEnterGameplay_WhileBtnEnterGameplayEntersOnce()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out OrbitalUIModuleBinder binder);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);

            CreateMenuFixture(out GameObject panel, out Button btnEnterGameplay, out Button btnGazeMode, out OrbitalMenuReturnInteractable returnCtrl, out _);
            var stdGo = TrackObject(new GameObject("BtnStandardMode", typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider)));
            stdGo.layer = 5;
            stdGo.transform.SetParent(panel.transform, false);
            Button btnStandardMode = stdGo.GetComponent<Button>();

            int gazeModeCalls = 0;
            int standardModeCalls = 0;
            btnGazeMode.onClick.AddListener(() =>
            {
                gazeModeCalls++;
                router.SetGazeDwellEnabled(true);
            });
            btnStandardMode.onClick.AddListener(() =>
            {
                standardModeCalls++;
                router.SetGazeDwellEnabled(false);
            });

            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, btnEnterGameplay, panel, returnCtrl, binder);

            // 1. Standard Mode button triggers original mode callback without leaving UI context.
            ExecuteEvents.Execute<ISubmitHandler>(btnStandardMode.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(standardModeCalls, Is.EqualTo(1));
            Assert.That(router.IsGazeDwellEnabled, Is.False);
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(0));
            Assert.That(spy.EnterVRCalls, Is.EqualTo(0));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            // 2. Gaze Mode button triggers original Gaze Mode callback without calling EnterGameplay().
            ExecuteEvents.Execute<ISubmitHandler>(btnGazeMode.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(gazeModeCalls, Is.EqualTo(1));
            Assert.That(router.IsGazeDwellEnabled, Is.True);
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(0));
            Assert.That(spy.EnterVRCalls, Is.EqualTo(0));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(panel.activeSelf, Is.True);

            // 3. Dedicated BtnEnterGameplay calls EnterGameplay() exactly once without invoking mode callbacks.
            ExecuteEvents.Execute<ISubmitHandler>(btnEnterGameplay.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(spy.EnterGameplayCalls, Is.EqualTo(1));
            Assert.That(gazeModeCalls, Is.EqualTo(1));
            Assert.That(standardModeCalls, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(panel.activeSelf, Is.False);
            Assert.That(returnCtrl.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void BackAndPauseShortcuts_ReturnToMenuOnceWithoutDuplicateTransitions()
        {
            OrbitalInputRouter router = CreateInitializedRouter(out EventSystem es, out OrbitalUIModuleBinder binder);
            var spy = new SpyContextController(router, initialMenuOpen: true);
            _disposables.Add(spy);

            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            CreateMenuFixture(out GameObject panel, out Button btnEnterGameplay, out _, out OrbitalMenuReturnInteractable returnCtrl, out _);
            OrbitalMenuContextBridge bridge = CreateBridge(spy, router, btnEnterGameplay, panel, returnCtrl, binder);

            // Enter Gameplay via BtnEnterGameplay -> return via Pause (P), then press Back (Escape) while in UI (no duplicate).
            es.SetSelectedGameObject(btnEnterGameplay.gameObject);
            ExecuteEvents.Execute<ISubmitHandler>(btnEnterGameplay.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            AdvanceTime(0.05);
            PressAndRelease(keyboard.pKey);
            AdvanceTime(0.05);
            PressAndRelease(keyboard.escapeKey);

            Assert.That(spy.EnterUICalls, Is.EqualTo(1));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(es.sendNavigationEvents, Is.True);
            Assert.That(es.currentSelectedGameObject, Is.EqualTo(btnEnterGameplay.gameObject));

            // Second cycle: Enter Gameplay -> return via Xbox Start (Gameplay/Pause), then Xbox B (no duplicate).
            ExecuteEvents.Execute<ISubmitHandler>(btnEnterGameplay.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            AdvanceTime(0.05);
            PressAndRelease(gamepad.startButton);
            AdvanceTime(0.05);
            PressAndRelease(gamepad.buttonEast);

            Assert.That(spy.EnterUICalls, Is.EqualTo(2));
            Assert.That(bridge.ReturnedToUICount, Is.EqualTo(2));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(es.currentSelectedGameObject, Is.EqualTo(btnEnterGameplay.gameObject));
        }
    }
}
