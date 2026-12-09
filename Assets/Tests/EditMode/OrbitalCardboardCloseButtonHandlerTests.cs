using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Deterministic EditMode tests for Prompt 08F4-E2B2C:
    /// centralized Google Cardboard close button (<c>X</c>) routing via
    /// <see cref="IOrbitalCardboardCloseButtonSource"/> and <see cref="OrbitalCardboardCloseButtonHandler"/>
    /// to <see cref="OrbitalVRExitCoordinator"/>, ensuring zero in-place stops, zero duplicate loops,
    /// strict active-VR gating, no ToggleVR/Back/Cancel confusion, and preservation of all prior exit paths.
    /// </summary>
    public sealed class OrbitalCardboardCloseButtonHandlerTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private sealed class InMemoryStorage : IOrbitalPreferenceStorage
        {
            private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();
            public bool HasKey(string key) => _ints.ContainsKey(key);
            public int GetInt(string key, int defaultValue) => _ints.TryGetValue(key, out int v) ? v : defaultValue;
            public void SetInt(string key, int value) => _ints[key] = value;
            public void DeleteKey(string key) => _ints.Remove(key);
            public void Save() { }
        }

        private sealed class FakeCloseButtonSource : IOrbitalCardboardCloseButtonSource
        {
            public bool IsCardboardSessionActiveForClose { get; set; } = true;
            public event Action OnCloseButtonPressed;

            public void RaiseCloseButtonPressed()
            {
                OnCloseButtonPressed?.Invoke();
            }

            public int SubscriberCount => OnCloseButtonPressed != null ? OnCloseButtonPressed.GetInvocationList().Length : 0;
        }

        private sealed class FakeToggleTarget : MonoBehaviour, IVRModeToggleTarget
        {
            public int ToggleCalls { get; private set; }
            public void ToggleCardboardVR() => ToggleCalls++;
        }

        private sealed class FakeCardboardBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;
            public bool IsCloseButtonPressed { get; set; }
            public bool IsGearButtonPressed { get; set; }

            public bool ThrowOnDeinitialize { get; set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }
            public int RecenterCalls { get; private set; }

            public IEnumerator InitializeLoader()
            {
                yield return null;
                IsInitializationComplete = true;
                HasAnyActiveLoader = true;
                IsActiveLoaderCardboard = true;
                ActiveLoaderName = "Google.XR.Cardboard.XRLoader";
            }

            public void StartSubsystems() { }
            public void StopSubsystems() => StopSubsystemsCalls++;

            public void DeinitializeLoader()
            {
                DeinitializeLoaderCalls++;
                if (ThrowOnDeinitialize)
                {
                    throw new InvalidOperationException("Simulated XR shutdown failure.");
                }

                HasAnyActiveLoader = false;
                IsInitializationComplete = false;
                IsActiveLoaderCardboard = false;
                ActiveLoaderName = string.Empty;
            }

            public bool HasDeviceParams() => false;
            public bool HasNewDeviceParams() => false;
            public void SaveDeviceParams(string uri) { }
            public void ReloadDeviceParams() { }
            public void ScanDeviceParams() { }
            public void UpdateScreenParams() { }
            public void Recenter() => RecenterCalls++;
        }

        private sealed class FakeViewerParams : IOrbitalCardboardViewerParamService
        {
            public bool DeviceParamsExist { get; set; } = true;
            public bool NewDeviceParamsAvailable { get; set; }
            public bool HasDeviceParams() => DeviceParamsExist;
            public void SaveGenericCardboardParams() => DeviceParamsExist = true;
            public void ReloadDeviceParams() => NewDeviceParamsAvailable = false;
            public void StartQrScan() { }
            public bool HasNewDeviceParams() => NewDeviceParamsAvailable;
        }

        private sealed class FakeExitSceneService : IOrbitalExitSceneService
        {
            public string ActiveSceneName { get; set; } = OrbitalVRExitCoordinator.MainVRSceneName;
            public string ActiveScenePath { get; set; } = OrbitalVRExitCoordinator.MainVRScenePath;
            public bool IsLoadingScene { get; set; }
            public bool PreFlightInBuildSettings { get; set; } = true;
            public List<string> LoadedScenes { get; } = new List<string>();

            public bool CanLoadSceneInBuildSettings(string scenePathOrName, out int validatedBuildIndex)
            {
                if (PreFlightInBuildSettings &&
                    (scenePathOrName == OrbitalVRExitCoordinator.PreFlightScenePath ||
                     scenePathOrName == OrbitalVRExitCoordinator.PreFlightSceneName))
                {
                    validatedBuildIndex = 0;
                    return true;
                }

                validatedBuildIndex = -1;
                return false;
            }

            public bool LoadSceneSingle(string scenePathOrName)
            {
                if (!PreFlightInBuildSettings)
                {
                    return false;
                }

                LoadedScenes.Add(scenePathOrName);
                IsLoadingScene = true;
                return true;
            }
        }

        private sealed class FakeGazeSource : IOrbitalGazeTargetSource
        {
            private OrbitalDetectedGazeTarget _current;
            public OrbitalDetectedGazeTarget CurrentDetection => _current;
            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

            public void SetDetection(OrbitalDetectedGazeTarget next)
            {
                OrbitalDetectedGazeTarget prev = _current;
                _current = next;
                if (prev.Target != next.Target)
                {
                    OnTargetChanged?.Invoke(prev, next);
                }
                OnTargetUpdated?.Invoke(next);
            }

            public void SetDwellProgress(float normalizedProgress) { }
            public void SetDwellSuppressedFeedback(bool isSuppressed) { }
            public void SetReticleVisible(bool visible) { }
        }

        private sealed class Harness
        {
            public OrbitalXRSessionManager SessionManager;
            public FakeCardboardBackend Backend;
            public FakeViewerParams ViewerParams;
            public FakeExitSceneService SceneService;
            public OrbitalInputRouter Router;
            public OrbitalInputContextDirector Director;
            public OrbitalGazeCoordinator GazeCoordinator;
            public FakeGazeSource GazeSource;
            public EventSystem EventSystem;
            public InputSystemUIInputModule UIModule;
            public OrbitalUIModuleBinder UIModuleBinder;
            public FakeToggleTarget ToggleTarget;
            public OrbitalVRBridge VRBridge;
            public OrbitalVRExitCoordinator ExitCoordinator;
            public OrbitalVRMenuExitController MenuExitController;
            public OrbitalMenuContextBridge MenuBridge;
            public OrbitalVRBackInputController BackController;
            public OrbitalCardboardCloseButtonHandler CloseHandler;
            public GameObject PanelGo;
            public GameObject ReturnControlGo;
            public Button ExitButton;
            public TMP_Text ExitButtonLabel;
            public TMP_Text ExitFeedbackText;
            public Button BtnEnterGameplay;
            public Button BtnStandardMode;
            public Button BtnGazeMode;
        }

        private readonly List<UnityEngine.Object> _tracked = new List<UnityEngine.Object>();
        private InputActionAsset _gameControlsAsset;
        private Keyboard _keyboard;
        private Gamepad _gamepad;
        private double _nowSeconds;

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) _tracked.Add(obj);
            return obj;
        }

        private void AdvanceTime(double deltaSeconds = 0.05)
        {
            _nowSeconds += deltaSeconds;
        }

        public override void Setup()
        {
            base.Setup();
            _nowSeconds = 300.0;
            OrbitalSceneReturnInputGuard.Reset();
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null, $"Expected InputActionAsset at '{GameControlsAssetPath}'.");

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
        }

        public override void TearDown()
        {
            OrbitalSceneReturnInputGuard.Reset();

            var closeHandlers = UnityEngine.Object.FindObjectsByType<OrbitalCardboardCloseButtonHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < closeHandlers.Length; i++)
            {
                if (closeHandlers[i] != null)
                {
                    closeHandlers[i].InvokeOnDisableForEditModeTests();
                    closeHandlers[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var backCtrls = UnityEngine.Object.FindObjectsByType<OrbitalVRBackInputController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < backCtrls.Length; i++)
            {
                if (backCtrls[i] != null)
                {
                    backCtrls[i].InvokeOnDisableForEditModeTests();
                    backCtrls[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var bridges = UnityEngine.Object.FindObjectsByType<OrbitalVRBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < bridges.Length; i++)
            {
                if (bridges[i] != null)
                {
                    bridges[i].InvokeOnDisableForEditModeTests();
                    bridges[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var menuExitCtrls = UnityEngine.Object.FindObjectsByType<OrbitalVRMenuExitController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < menuExitCtrls.Length; i++)
            {
                if (menuExitCtrls[i] != null)
                {
                    menuExitCtrls[i].InvokeOnDisableForEditModeTests();
                    menuExitCtrls[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var menuBridges = UnityEngine.Object.FindObjectsByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < menuBridges.Length; i++)
            {
                if (menuBridges[i] != null)
                {
                    menuBridges[i].InvokeOnDisableForEditModeTests();
                    menuBridges[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var binders = UnityEngine.Object.FindObjectsByType<OrbitalUIModuleBinder>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < binders.Length; i++)
            {
                if (binders[i] != null)
                {
                    binders[i].InvokeOnDisableForEditModeTests();
                    binders[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var coords = UnityEngine.Object.FindObjectsByType<OrbitalVRExitCoordinator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < coords.Length; i++)
            {
                if (coords[i] != null) coords[i].InvokeOnDestroyForEditModeTests();
            }

            var gazes = UnityEngine.Object.FindObjectsByType<OrbitalGazeCoordinator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < gazes.Length; i++)
            {
                if (gazes[i] != null) gazes[i].InvokeOnDestroyForEditModeTests();
            }

            var directors = UnityEngine.Object.FindObjectsByType<OrbitalInputContextDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < directors.Length; i++)
            {
                if (directors[i] != null) directors[i].InvokeOnDestroyForEditModeTests();
            }

            var routers = UnityEngine.Object.FindObjectsByType<OrbitalInputRouter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < routers.Length; i++)
            {
                if (routers[i] != null)
                {
                    routers[i].InvokeOnDisableForEditModeTests();
                    routers[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var managers = UnityEngine.Object.FindObjectsByType<OrbitalXRSessionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < managers.Length; i++)
            {
                if (managers[i] != null)
                {
                    managers[i].InvokeOnDestroyForEditModeTests();
                    managers[i].ResetToProductionDefaultsForEditorTests();
                    UnityEngine.Object.DestroyImmediate(managers[i].gameObject);
                }
            }

            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                if (_tracked[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_tracked[i]);
                }
            }
            _tracked.Clear();

            base.TearDown();
        }

        private Harness CreateMainVRHarness(bool startXRRunning = true, bool attachCloseHandler = true)
        {
            var h = new Harness();

            var esGo = Track(new GameObject("Test_EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)));
            h.EventSystem = esGo.GetComponent<EventSystem>();
            h.UIModule = esGo.GetComponent<InputSystemUIInputModule>();

            var sessionGo = Track(new GameObject("Test_XRSessionManager"));
            h.SessionManager = sessionGo.AddComponent<OrbitalXRSessionManager>();
            h.Backend = new FakeCardboardBackend();
            h.ViewerParams = new FakeViewerParams();
            var pref = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var prov = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            pref.SetPolicy(OrbitalViewerProfilePolicy.UseSavedProfile);
            h.SessionManager.ConfigureForEditModeTests(
                h.Backend,
                persist: false,
                viewerParamService: h.ViewerParams,
                preferenceStore: pref,
                provenanceStore: prov,
                timeProvider: () => _nowSeconds,
                manualCoroutineSteppingForTests: true);
            h.SessionManager.InvokeAwakeForEditModeTests();

            if (startXRRunning)
            {
                Assert.That(h.SessionManager.RequestStartSession(), Is.True);
                h.SessionManager.StepStartRoutineToCompletionForTests();
                Assert.That(h.SessionManager.IsRunning, Is.True);
            }

            var routerGo = Track(new GameObject("Test_OrbitalInputSystem"));
            h.Router = routerGo.AddComponent<OrbitalInputRouter>();
            h.Router.Initialize(_gameControlsAsset, () => _nowSeconds);
            h.Router.InvokeOnEnableForEditModeTests();

            h.UIModuleBinder = routerGo.AddComponent<OrbitalUIModuleBinder>();
            h.UIModuleBinder.Configure(h.Router, h.EventSystem, h.UIModule);
            h.UIModuleBinder.InvokeOnEnableForEditModeTests();

            h.Director = routerGo.AddComponent<OrbitalInputContextDirector>();
            h.Director.Configure(h.Router, menuOpen: true, autoEnterVRWhenMenuClosed: false);
            h.Director.InvokeAwakeForEditModeTests();
            h.Director.InvokeOnEnableForEditModeTests();
            h.Director.EnterUI();

            h.GazeCoordinator = routerGo.AddComponent<OrbitalGazeCoordinator>();
            h.GazeSource = new FakeGazeSource();
            h.GazeCoordinator.Configure(
                h.Router,
                h.GazeSource,
                h.EventSystem,
                new OrbitalDwellConfig(1.5f),
                syncDurationFromInput: false);
            h.GazeCoordinator.InvokeAwakeForEditModeTests();
            h.GazeCoordinator.InvokeOnEnableForEditModeTests();

            var toggleGo = Track(new GameObject("Test_FakeToggleTarget"));
            h.ToggleTarget = toggleGo.AddComponent<FakeToggleTarget>();

            h.VRBridge = routerGo.AddComponent<OrbitalVRBridge>();
            h.VRBridge.Configure(
                h.Router,
                h.ToggleTarget,
                customTimeProvider: () => _nowSeconds,
                contextControllerComponent: h.Director,
                xrSessionService: h.SessionManager);
            h.VRBridge.InvokeAwakeForEditModeTests();
            h.VRBridge.InvokeOnEnableForEditModeTests();

            h.SceneService = new FakeExitSceneService();
            h.ExitCoordinator = routerGo.AddComponent<OrbitalVRExitCoordinator>();
            h.ExitCoordinator.ConfigureForEditorTests(
                h.SessionManager,
                h.SceneService,
                h.Router,
                h.Director,
                h.GazeCoordinator,
                timeProvider: () => _nowSeconds);
            h.ExitCoordinator.InvokeAwakeForEditModeTests();

            var canvasGo = Track(new GameObject("VRMenuCanvas", typeof(RectTransform), typeof(Canvas)));
            h.PanelGo = Track(new GameObject("Panel", typeof(RectTransform)));
            h.PanelGo.transform.SetParent(canvasGo.transform, false);

            h.ReturnControlGo = Track(new GameObject("GameplayReturnControl", typeof(RectTransform), typeof(BoxCollider), typeof(OrbitalMenuReturnInteractable)));
            h.ReturnControlGo.transform.SetParent(canvasGo.transform, false);
            var returnInteractable = h.ReturnControlGo.GetComponent<OrbitalMenuReturnInteractable>();

            h.BtnEnterGameplay = CreateUIButton("BtnEnterGameplay", h.PanelGo.transform, out _);
            h.BtnStandardMode = CreateUIButton("BtnStandardMode", h.PanelGo.transform, out _);
            h.BtnGazeMode = CreateUIButton("BtnGazeMode", h.PanelGo.transform, out _);
            h.ExitButton = CreateUIButton("BtnExitVR", h.PanelGo.transform, out TMP_Text exitBtnLabel);
            exitBtnLabel.text = OrbitalVRMenuExitController.DefaultExitButtonText;
            h.ExitButtonLabel = exitBtnLabel;

            var feedbackGo = Track(new GameObject("ExitStatusText", typeof(RectTransform), typeof(TextMeshProUGUI)));
            feedbackGo.layer = 5;
            feedbackGo.transform.SetParent(h.PanelGo.transform, false);
            h.ExitFeedbackText = feedbackGo.GetComponent<TextMeshProUGUI>();
            h.ExitFeedbackText.text = string.Empty;

            h.MenuBridge = canvasGo.AddComponent<OrbitalMenuContextBridge>();
            h.MenuBridge.Configure(h.Director, h.Router, h.BtnEnterGameplay, h.PanelGo, returnInteractable, true, true, h.UIModuleBinder);
            h.MenuBridge.InvokeAwakeForEditModeTests();
            h.MenuBridge.InvokeOnEnableForEditModeTests();

            h.MenuExitController = canvasGo.AddComponent<OrbitalVRMenuExitController>();
            h.MenuExitController.Configure(
                h.ExitCoordinator,
                h.ExitButton,
                h.ExitButtonLabel,
                h.ExitFeedbackText,
                h.PanelGo,
                new[] { h.BtnEnterGameplay, h.BtnStandardMode, h.BtnGazeMode },
                h.EventSystem);
            h.MenuExitController.InvokeAwakeForEditModeTests();
            h.MenuExitController.InvokeOnEnableForEditModeTests();

            h.BackController = routerGo.AddComponent<OrbitalVRBackInputController>();
            h.BackController.Configure(h.Router, h.ExitCoordinator, h.Director);
            h.BackController.InvokeAwakeForEditModeTests();
            h.BackController.InvokeOnEnableForEditModeTests();

            if (attachCloseHandler)
            {
                h.CloseHandler = routerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
                h.CloseHandler.Configure(h.SessionManager, h.ExitCoordinator);
                h.CloseHandler.InvokeAwakeForEditModeTests();
                h.CloseHandler.InvokeOnEnableForEditModeTests();
            }

            AdvanceTime();
            return h;
        }

        private Button CreateUIButton(string name, Transform parent, out TMP_Text label)
        {
            var go = Track(new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider)));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            var btn = go.GetComponent<Button>();

            var textGo = Track(new GameObject("Text (TMP)", typeof(RectTransform), typeof(TextMeshProUGUI)));
            textGo.layer = 5;
            textGo.transform.SetParent(go.transform, false);
            label = textGo.GetComponent<TextMeshProUGUI>();
            return btn;
        }

        [Test]
        public void InjectableCloseSource_InActiveVR_RequestsCentralizedExitOnce_AndNeverCallsToggleVR()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: false);

            var fakeCloseSource = new FakeCloseButtonSource { IsCardboardSessionActiveForClose = true };
            var handlerGo = Track(new GameObject("CloseHandlerHost"));
            var closeHandler = handlerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            closeHandler.Configure(fakeCloseSource, h.ExitCoordinator);
            closeHandler.InvokeAwakeForEditModeTests();
            closeHandler.InvokeOnEnableForEditModeTests();

            int eventCount = 0;
            closeHandler.OnCloseExitRequested += () => eventCount++;

            fakeCloseSource.RaiseCloseButtonPressed();

            Assert.That(eventCount, Is.EqualTo(1));
            Assert.That(closeHandler.CloseEventsObservedCount, Is.EqualTo(1));
            Assert.That(closeHandler.CloseExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SessionManager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
            Assert.That(h.ToggleTarget.ToggleCalls, Is.EqualTo(0));
            Assert.That(h.VRBridge.ForwardedToggleVRCount, Is.EqualTo(0));
            Assert.That(h.BackController.GameplayBackObservedCount, Is.EqualTo(0));
            Assert.That(h.BackController.UIExitRequestedCount, Is.EqualTo(0));
        }

        [Test]
        public void InjectableCloseSource_And_SessionManager_OutsideActiveVR_IgnoreCloseEvents()
        {
            // 1. Injectable source reports inactive XR
            Harness h = CreateMainVRHarness(startXRRunning: false, attachCloseHandler: false);
            var fakeCloseSource = new FakeCloseButtonSource { IsCardboardSessionActiveForClose = false };
            var handlerGo = Track(new GameObject("CloseHandlerHost"));
            var closeHandler = handlerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            closeHandler.Configure(fakeCloseSource, h.ExitCoordinator);
            closeHandler.InvokeAwakeForEditModeTests();
            closeHandler.InvokeOnEnableForEditModeTests();

            fakeCloseSource.RaiseCloseButtonPressed();
            Assert.That(closeHandler.IgnoredCloseEventsCount, Is.EqualTo(1));
            Assert.That(closeHandler.CloseExitRequestedCount, Is.EqualTo(0));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // 2. Real OrbitalXRSessionManager Update() outside Running (Uninitialized / Initializing / ConfiguringViewer)
            int rawEvents = 0;
            h.SessionManager.OnCloseButtonPressed += () => rawEvents++;
            h.Backend.IsCloseButtonPressed = true;

            h.SessionManager.InvokeUpdateForEditModeTests();
            Assert.That(h.SessionManager.IsCardboardSessionActiveForClose, Is.False);
            Assert.That(rawEvents, Is.EqualTo(0));

            Assert.That(h.SessionManager.RequestStartSession(), Is.True);
            h.SessionManager.InvokeUpdateForEditModeTests(); // Initializing / ConfiguringViewer (not Running)
            Assert.That(h.SessionManager.State, Is.Not.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.SessionManager.IsCardboardSessionActiveForClose, Is.False);
            Assert.That(rawEvents, Is.EqualTo(0));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
        }

        [Test]
        public void RealXRSessionManagerUpdate_WithoutHandler_DoesNotStopXRInPlace_AndWithHandlerExitsToPreFlight()
        {
            // Part A: No handler attached -> Update() only emits event, does NOT stop XR in place
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: false);
            int emitted = 0;
            h.SessionManager.OnCloseButtonPressed += () => emitted++;

            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();
            h.SessionManager.InvokeUpdateForEditModeTests(); // held across second Update must edge-trigger once

            Assert.That(emitted, Is.EqualTo(1));
            Assert.That(h.SessionManager.IsRunning, Is.True, "Close button must never stop XR in place inside SessionManager.");
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));

            // Reset edge cleanly by releasing
            h.Backend.IsCloseButtonPressed = false;
            h.SessionManager.InvokeUpdateForEditModeTests();

            // Part B: With OrbitalCardboardCloseButtonHandler wired -> exit flows through OrbitalVRExitCoordinator
            var handlerGo = Track(new GameObject("CloseHandlerHost"));
            var closeHandler = handlerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            closeHandler.Configure(h.SessionManager, h.ExitCoordinator);
            closeHandler.InvokeAwakeForEditModeTests();
            closeHandler.InvokeOnEnableForEditModeTests();

            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();

            Assert.That(closeHandler.CloseExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SessionManager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
            Assert.That(h.ToggleTarget.ToggleCalls, Is.EqualTo(0));
            Assert.That(h.BackController.GameplayBackObservedCount, Is.EqualTo(0));
            Assert.That(h.BackController.UIExitRequestedCount, Is.EqualTo(0));
        }

        [Test]
        public void RepeatedCloseEvents_DuringShutdownOrPendingQrDeferral_NeverDuplicateExitRequests()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: true);
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();
            Assert.That(h.SessionManager.RequestQrCodeScan(), Is.True);

            // First press via Update() while Running triggers centralized exit and defers XR stop on QR
            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();

            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // Subsequent presses (holding, releasing, re-pressing, or injected source bursts) must all be ignored
            for (int i = 0; i < 3; i++)
            {
                h.Backend.IsCloseButtonPressed = false;
                h.SessionManager.InvokeUpdateForEditModeTests();
                h.Backend.IsCloseButtonPressed = true;
                h.SessionManager.InvokeUpdateForEditModeTests();
            }

            Assert.That(h.CloseHandler.CloseExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // Also verify repeated press on injectable handler while coordinator IsExitInProgress is ignored
            var fakeSource = new FakeCloseButtonSource { IsCardboardSessionActiveForClose = true };
            var tempGo = Track(new GameObject("TempCloseHandler"));
            var tempHandler = tempGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            tempHandler.Configure(fakeSource, h.ExitCoordinator);
            tempHandler.InvokeAwakeForEditModeTests();
            tempHandler.InvokeOnEnableForEditModeTests();
            fakeSource.RaiseCloseButtonPressed();
            Assert.That(tempHandler.IgnoredCloseEventsCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));

            // Finish QR deferral -> transitions cleanly once
            h.SessionManager.SimulateApplicationPauseForEditorTests(true);
            h.SessionManager.SimulateApplicationPauseForEditorTests(false);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
            Assert.That(h.ToggleTarget.ToggleCalls, Is.EqualTo(0));
            Assert.That(h.VRBridge.ForwardedToggleVRCount, Is.EqualTo(0));
        }

        [Test]
        public void ShutdownFailure_OnCardboardClose_PreservesMainVRScene_AndRestoresMenuControls()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: true);
            h.Backend.ThrowOnDeinitialize = true;

            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));

            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();

            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.EventSystem.sendNavigationEvents, Is.True);
            Assert.That(h.GazeCoordinator.enabled, Is.True);
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.False);
            Assert.That(h.ExitButton.interactable, Is.True);
            Assert.That(h.BtnEnterGameplay.interactable, Is.True);
            Assert.That(h.ExitButtonLabel.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));
            Assert.That(h.MenuExitController.LastFeedbackWasError, Is.True);
            Assert.That(string.IsNullOrEmpty(h.ExitFeedbackText.text), Is.False);
            Assert.That(h.ToggleTarget.ToggleCalls, Is.EqualTo(0));

            // After unrecoverable loader error is cleared and PreFlight is missing/restored, check pre-call failure recovery too
            h.Backend.ThrowOnDeinitialize = false;
            h.SessionManager.ResetToProductionDefaultsForEditorTests();
            h.SessionManager.ConfigureForEditModeTests(
                h.Backend,
                persist: false,
                viewerParamService: h.ViewerParams,
                preferenceStore: new OrbitalViewerProfilePreferenceStore(new InMemoryStorage()),
                provenanceStore: new OrbitalViewerProfileProvenanceStore(new InMemoryStorage()),
                timeProvider: () => _nowSeconds,
                manualCoroutineSteppingForTests: true);
            Assert.That(h.SessionManager.RequestStartSession(), Is.True);
            h.SessionManager.StepStartRoutineToCompletionForTests();
            h.SceneService.PreFlightInBuildSettings = false;

            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));
            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();
            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // Release close press, fix Build Settings, press again -> succeeds cleanly
            h.Backend.IsCloseButtonPressed = false;
            h.SessionManager.InvokeUpdateForEditModeTests();
            h.SceneService.PreFlightInBuildSettings = true;
            h.Backend.IsCloseButtonPressed = true;
            h.SessionManager.InvokeUpdateForEditModeTests();

            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void EnableDisableDestroy_CleanupPreventsDuplicateSubscriptions()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: false);
            var fakeSource = new FakeCloseButtonSource { IsCardboardSessionActiveForClose = true };

            var handlerGo = Track(new GameObject("CloseLifecycleHost"));
            var handler = handlerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            handler.Configure(fakeSource, h.ExitCoordinator);
            handler.InvokeAwakeForEditModeTests();
            handler.InvokeOnEnableForEditModeTests();
            handler.InvokeOnEnableForEditModeTests();
            handler.InvokeStartForEditModeTests();

            Assert.That(handler.IsSubscribedToCloseSource, Is.True);
            Assert.That(fakeSource.SubscriberCount, Is.EqualTo(1));

            handler.InvokeOnDisableForEditModeTests();
            Assert.That(handler.IsSubscribedToCloseSource, Is.False);
            Assert.That(fakeSource.SubscriberCount, Is.EqualTo(0));

            fakeSource.RaiseCloseButtonPressed();
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));

            handler.InvokeOnEnableForEditModeTests();
            Assert.That(fakeSource.SubscriberCount, Is.EqualTo(1));

            handler.InvokeOnDestroyForEditModeTests();
            Assert.That(handler.IsSubscribedToCloseSource, Is.False);
            Assert.That(fakeSource.SubscriberCount, Is.EqualTo(0));

            // Also verify real OrbitalXRSessionManager subscriber cleanup via closeHandler
            var realHandlerGo = Track(new GameObject("CloseRealHost"));
            h.CloseHandler = realHandlerGo.AddComponent<OrbitalCardboardCloseButtonHandler>();
            h.CloseHandler.Configure(h.SessionManager, h.ExitCoordinator);
            h.CloseHandler.InvokeAwakeForEditModeTests();
            h.CloseHandler.InvokeOnEnableForEditModeTests();
            h.CloseHandler.InvokeOnEnableForEditModeTests();
            Assert.That(h.SessionManager.GetCloseButtonSubscriberCountForTests(), Is.EqualTo(1));

            h.CloseHandler.InvokeOnDisableForEditModeTests();
            Assert.That(h.SessionManager.GetCloseButtonSubscriberCountForTests(), Is.EqualTo(0));
        }

        [Test]
        public void Regressions_XboxB_And_TouchscreenReturnBarrier_RemainIntact()
        {
            // 1. Xbox B in Gameplay -> Menu, then release, then B in Menu -> PreFlight
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: true);
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();

            Press(_gamepad.buttonEast);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Release(_gamepad.buttonEast);
            AdvanceTime();

            PressAndRelease(_gamepad.buttonEast);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.CloseHandler.CloseExitRequestedCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));

            // 2. Touchscreen primary press held during return keeps PreFlight activation barrier armed until lifted
            var touch = InputSystem.AddDevice<Touchscreen>();
            BeginTouch(1, new Vector2(20f, 20f), screen: touch);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyActivationInputPressed(), Is.True);
            EndTouch(1, new Vector2(20f, 20f), screen: touch);
            InputSystem.RemoveDevice(touch);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyActivationInputPressed(), Is.False);
        }

        [Test]
        public void Regressions_AndroidBack_And_GazeDwellExitButton_RemainIntact()
        {
            // Android Back (<Keyboard>/escape) in Gameplay -> Menu, then Gaze Dwell on BtnExitVR -> PreFlight
            Harness h = CreateMainVRHarness(startXRRunning: true, attachCloseHandler: true);
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();

            PressAndRelease(_keyboard.escapeKey);
            AdvanceTime();
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.Router.ShouldAllowGazeDwell, Is.False, "Physical Escape key must engage Gaze Dwell suppression.");

            // Once physical suppression expires, Gaze Dwell on THOÁT VR exits to PreFlight cleanly
            AdvanceTime(1.8);
            Assert.That(h.Router.ShouldAllowGazeDwell, Is.True);

            var detectorGo = Track(new GameObject("Test_GazeDetector", typeof(OrbitalGazeTargetDetector)));
            var detector = detectorGo.GetComponent<OrbitalGazeTargetDetector>();
            OrbitalDetectedGazeTarget btnTarget = detector.ClassifyHit(
                h.ExitButton.GetComponent<BoxCollider>(),
                1.8f,
                Vector3.zero);
            Assert.That(btnTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.UIButton));

            h.GazeSource.SetDetection(OrbitalDetectedGazeTarget.None);
            h.GazeCoordinator.Tick(0.2f);
            h.GazeSource.SetDetection(btnTarget);
            h.GazeCoordinator.Tick(1.6f);

            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.CloseHandler.CloseExitRequestedCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }
    }
}
