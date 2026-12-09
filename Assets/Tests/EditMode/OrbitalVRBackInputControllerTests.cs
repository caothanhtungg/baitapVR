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
    /// Deterministic EditMode tests for Prompt 08F4-E2B2B:
    /// context-aware Android Back (&lt;Keyboard&gt;/escape) and Xbox B (&lt;Gamepad&gt;/buttonEast)
    /// routing, double-action and held-key suppression across Gameplay -&gt; Menu transitions,
    /// PreFlight Cancel preservation, and compatibility with existing mappings and Exit UI.
    /// </summary>
    public sealed class OrbitalVRBackInputControllerTests : InputTestFixture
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

        private sealed class FakeCardboardBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;

            public bool ThrowOnDeinitialize { get; set; }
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
            public void StopSubsystems() { }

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
            public bool IsGearButtonPressed => false;
            public bool IsCloseButtonPressed => false;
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

        private sealed class FakeInputService : IOrbitalInputService
        {
            public OrbitalInputContext CurrentContext { get; private set; } = OrbitalInputContext.UI;
            public PhysicalInputDeviceType ActivePhysicalDevice { get; set; } = PhysicalInputDeviceType.Gamepad;
            public bool IsInitialized => true;
            public bool IsGamepadConnected => true;
            public bool IsKeyboardConnected => true;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => "Xbox Controller";
            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled => true;
            public float GazeDwellDuration => 1.5f;
            public float PhysicalSuppressionDuration => 1.75f;
            public bool IsGazeDwellSuppressed => false;
            public bool ShouldAllowGazeDwell => true;
            public float RemainingDwellSuppressionSeconds => 0f;
            public bool AreVRActionsEnabled => true;
            public bool IsToggleVRAvailable => CurrentContext == OrbitalInputContext.UI || CurrentContext == OrbitalInputContext.VR;
            public bool IsRecenterAvailable => CurrentContext == OrbitalInputContext.VR;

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

            public void SetContext(OrbitalInputContext context)
            {
                if (CurrentContext == context) return;
                OrbitalInputContext prev = CurrentContext;
                CurrentContext = context;
                OnContextChanged?.Invoke(prev, context);
            }

            public void SetVRActionsEnabled(bool enabled) { }
            public void SetGazeDwellEnabled(bool enabled) { }
            public void SetGazeDwellDuration(float seconds) { }
            public void SetPhysicalSuppressionDuration(float seconds) { }
            public void ClearDwellSuppression() { }

            public void RaiseGameplayBack() => OnGameplayBack?.Invoke();
            public void RaiseUICancel() => OnUICancel?.Invoke();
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
            public OrbitalVRExitCoordinator ExitCoordinator;
            public OrbitalVRMenuExitController MenuExitController;
            public OrbitalMenuContextBridge MenuBridge;
            public OrbitalVRBackInputController BackController;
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
            _nowSeconds = 200.0;
            OrbitalSceneReturnInputGuard.Reset();
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null, $"Expected InputActionAsset at '{GameControlsAssetPath}'.");

            _keyboard = InputSystem.AddDevice<Keyboard>();
            _gamepad = InputSystem.AddDevice<Gamepad>();
        }

        public override void TearDown()
        {
            OrbitalSceneReturnInputGuard.Reset();

            var backCtrls = UnityEngine.Object.FindObjectsByType<OrbitalVRBackInputController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < backCtrls.Length; i++)
            {
                if (backCtrls[i] != null)
                {
                    backCtrls[i].InvokeOnDisableForEditModeTests();
                    backCtrls[i].InvokeOnDestroyForEditModeTests();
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

        private Harness CreateMainVRHarness(bool startXRRunning = true)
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
                h.SessionManager.RequestStartSession();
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
        public void AndroidBack_And_XboxB_InGameplay_ReturnToMenu_WithoutExitingVR()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);

            // 1. Android Back (<Keyboard>/escape) in Gameplay -> Menu UI
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(h.PanelGo.activeSelf, Is.False);
            Assert.That(h.ReturnControlGo.activeSelf, Is.True);

            Press(_keyboard.escapeKey);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.MenuBridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(h.PanelGo.activeSelf, Is.True);
            Assert.That(h.ReturnControlGo.activeSelf, Is.False);
            Assert.That(h.SessionManager.IsRunning, Is.True);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));
            Release(_keyboard.escapeKey);
            AdvanceTime();

            // 2. Xbox B (<Gamepad>/buttonEast) in Gameplay -> Menu UI
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            Press(_gamepad.buttonEast);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.MenuBridge.ReturnedToUICount, Is.EqualTo(2));
            Assert.That(h.PanelGo.activeSelf, Is.True);
            Assert.That(h.ReturnControlGo.activeSelf, Is.False);
            Assert.That(h.SessionManager.IsRunning, Is.True);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));
            Release(_gamepad.buttonEast);
        }

        [Test]
        public void AndroidBack_InMenuUI_RequestsCentralizedExitOnce_AndLoadsPreFlight()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            PressAndRelease(_keyboard.escapeKey);

            Assert.That(h.BackController.UIExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SessionManager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void XboxB_InMenuUI_RequestsCentralizedExitOnce_AndLoadsPreFlight()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            PressAndRelease(_gamepad.buttonEast);

            Assert.That(h.BackController.UIExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SessionManager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void SingleAndHeld_GameplayBOrEscape_NeverCausesDoubleAction_UntilReleasedThenPressedAgain()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();

            // Press and hold Xbox B while in Gameplay
            Press(_gamepad.buttonEast);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.MenuBridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(h.BackController.IsAwaitingBackReleaseBeforeExit, Is.True);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // Keep holding across multiple updates while now in UI context: must NEVER exit VR
            for (int i = 0; i < 4; i++)
            {
                InputSystem.Update();
                h.BackController.InvokeUpdateForEditModeTests();
                Assert.That(h.BackController.IsAwaitingBackReleaseBeforeExit, Is.True);
                Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            }

            // Releasing B clears the barrier without triggering exit
            Release(_gamepad.buttonEast);
            AdvanceTime();
            Assert.That(h.BackController.IsAwaitingBackReleaseBeforeExit, Is.False);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SessionManager.IsRunning, Is.True);

            // Pressing B a second time cleanly triggers centralized exit once
            PressAndRelease(_gamepad.buttonEast);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void MockSamePressTransition_SuppressesImmediateUICancel_UntilNextUpdateCycle()
        {
            var fakeInput = new FakeInputService();
            var sessionGo = Track(new GameObject("FakeSession"));
            var session = sessionGo.AddComponent<OrbitalXRSessionManager>();
            var backend = new FakeCardboardBackend();
            session.ConfigureForEditModeTests(
                backend,
                persist: false,
                viewerParamService: new FakeViewerParams(),
                preferenceStore: new OrbitalViewerProfilePreferenceStore(new InMemoryStorage()),
                provenanceStore: new OrbitalViewerProfileProvenanceStore(new InMemoryStorage()),
                manualCoroutineSteppingForTests: true);
            session.InvokeAwakeForEditModeTests();
            session.RequestStartSession();
            session.StepStartRoutineToCompletionForTests();

            var sceneService = new FakeExitSceneService();
            var sysGo = Track(new GameObject("FakeSys"));
            var director = sysGo.AddComponent<OrbitalInputContextDirector>();
            director.Configure(fakeInput, menuOpen: true, autoEnterVRWhenMenuClosed: false);
            director.InvokeAwakeForEditModeTests();
            director.InvokeOnEnableForEditModeTests();
            director.EnterGameplay();

            var coord = sysGo.AddComponent<OrbitalVRExitCoordinator>();
            coord.ConfigureForEditorTests(session, sceneService, fakeInput, director, timeProvider: () => _nowSeconds);
            coord.InvokeAwakeForEditModeTests();

            var bridge = sysGo.AddComponent<OrbitalMenuContextBridge>();
            bridge.Configure(director, fakeInput, null);
            bridge.InvokeAwakeForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();

            var backCtrl = sysGo.AddComponent<OrbitalVRBackInputController>();
            backCtrl.Configure(fakeInput, coord, director);
            backCtrl.InvokeAwakeForEditModeTests();
            backCtrl.InvokeOnEnableForEditModeTests();

            // Simulate single back press arriving synchronously across Gameplay -> UI transition
            fakeInput.RaiseGameplayBack();
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.True);

            fakeInput.RaiseUICancel();
            Assert.That(backCtrl.SuppressedCancelCount, Is.EqualTo(1));
            Assert.That(coord.ExitRequestCount, Is.EqualTo(0));

            // Subsequent update cycle with no keys down unlocks second press cleanly
            backCtrl.InvokeUpdateForEditModeTests();
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.False);

            fakeInput.RaiseUICancel();
            Assert.That(coord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(sceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void RepeatedB_And_AndroidBack_DuringPendingShutdown_NeverDuplicateExitRequests()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);
            Assert.That(h.SessionManager.RequestQrCodeScan(), Is.True);

            PressAndRelease(_gamepad.buttonEast);
            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);

            // Repeated B, Android Back / Escape, and BtnExitVR clicks must all be ignored
            PressAndRelease(_gamepad.buttonEast);
            PressAndRelease(_keyboard.escapeKey);
            PressAndRelease(_gamepad.buttonEast);
            h.ExitButton.onClick.Invoke();

            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            h.SessionManager.SimulateApplicationPauseForEditorTests(true);
            h.SessionManager.SimulateApplicationPauseForEditorTests(false);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void ShutdownFailure_RestoresMenuNavigation_ExitButton_AndAllowsCleanBackRetry()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);
            h.SceneService.PreFlightInBuildSettings = false;

            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));
            Press(_gamepad.buttonEast);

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

            // Held B after failure must still require release before retrying
            Assert.That(h.BackController.IsAwaitingBackReleaseBeforeExit, Is.True);
            Release(_gamepad.buttonEast);
            Assert.That(h.BackController.IsAwaitingBackReleaseBeforeExit, Is.False);

            // Normal Menu navigation works again, and pressing Escape/Back retries cleanly
            h.SceneService.PreFlightInBuildSettings = true;
            AdvanceTime();
            PressAndRelease(_keyboard.escapeKey);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void PreFlightUI_AndroidBack_And_XboxB_PreserveSubPanelCancellation_AndDoNotExitOnHome()
        {
            var esGo = Track(new GameObject("PreFlight_EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)));
            var es = esGo.GetComponent<EventSystem>();
            var uiMod = esGo.GetComponent<InputSystemUIInputModule>();

            InputActionAsset cloned = Track(UnityEngine.Object.Instantiate(_gameControlsAsset));
            InputActionMap uiMap = cloned.FindActionMap("UI", false);
            InputAction cancelAction = uiMap.FindAction("Cancel", false);
            InputAction submitAction = uiMap.FindAction("Submit", false);
            InputActionReference cancelRef = Track(InputActionReference.Create(cancelAction));
            InputActionReference submitRef = Track(InputActionReference.Create(submitAction));
            uiMod.actionsAsset = cloned;
            uiMod.cancel = cancelRef;
            uiMod.submit = submitRef;
            uiMap.Enable();

            Button CreateBtn(string n) => CreateUIButton(n, esGo.transform, out _);
            var btnEnter = CreateBtn("BtnEnterVR");
            var btnSetup = CreateBtn("BtnViewerSetup");
            var setupCtrlGo = Track(new GameObject("ViewerSetupPanel", typeof(RectTransform), typeof(OrbitalViewerSetupPanelController)));
            var setupCtrl = setupCtrlGo.GetComponent<OrbitalViewerSetupPanelController>();
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            prefStore.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
            setupCtrl.SetPreferenceStore(prefStore);

            var uiGo = Track(new GameObject("PreFlightCanvas"));
            var ui = uiGo.AddComponent<OrbitalPreFlightUIController>();
            ui.SetViewerPreferenceStore(prefStore);
            ui.ConfigureForEditModeTests(es, btnEnter, btnSetup);
            ui.InvokeOnEnableForEditModeTests();

            // 1. Android Back (<Keyboard>/escape) in sub-panel -> returns to Home without changing saved policy
            ui.OpenViewerSetup();
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));
            PressAndRelease(_keyboard.escapeKey);
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
            Assert.That(prefStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

            // 2. Xbox B (<Gamepad>/buttonEast) in sub-panel -> returns to Home cleanly
            ui.OpenDeviceCheck();
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.DeviceCheck));
            PressAndRelease(_gamepad.buttonEast);
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // 3. Pressing Back or Xbox B on Home does nothing (never starts VR, never quits)
            int transitionsBefore = ui.PanelTransitionCount;
            PressAndRelease(_keyboard.escapeKey);
            PressAndRelease(_gamepad.buttonEast);
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
            Assert.That(ui.PanelTransitionCount, Is.EqualTo(transitionsBefore));
            Assert.That(ui.EnterVRRequestCount, Is.EqualTo(0));

            // 4. Held Back/B across MainVRScene return also keeps PreFlight barrier armed until released
            OrbitalSceneReturnInputGuard.ArmForReturnTransition();
            Press(_gamepad.buttonEast);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyBackOrCancelInputPressed(cancelAction), Is.True);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyActivationInputPressed(submitAction, null, cancelAction), Is.True);
            Release(_gamepad.buttonEast);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyBackOrCancelInputPressed(cancelAction), Is.False);
            Assert.That(OrbitalSceneReturnInputGuard.IsAnyActivationInputPressed(submitAction, null, cancelAction), Is.False);
        }

        [Test]
        public void ExistingMappings_XboxAYS_Start_And_KeyboardNavigation_RemainFunctional()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);

            int uiNavCount = 0;
            int uiSubmitCount = 0;
            int recenterCount = 0;
            h.Router.OnUINavigate += _ => uiNavCount++;
            h.Router.OnUISubmit += () => uiSubmitCount++;
            h.Router.OnRecenterRequested += () => recenterCount++;

            // UI Navigate (Arrows + Dpad) & Submit (Xbox A + Enter)
            PressAndRelease(_keyboard.downArrowKey);
            PressAndRelease(_gamepad.dpad.up);
            PressAndRelease(_gamepad.buttonSouth);
            PressAndRelease(_keyboard.enterKey);
            Assert.That(uiNavCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(uiSubmitCount, Is.EqualTo(2));

            // Gameplay Start (Xbox Start -> Pause -> Menu UI)
            Assert.That(h.MenuBridge.RequestEnterGameplay(), Is.True);
            AdvanceTime();
            PressAndRelease(_gamepad.startButton);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            // VR Recenter (Xbox Y & Keyboard R)
            Assert.That(h.Director.EnterVR(), Is.True);
            AdvanceTime();
            PressAndRelease(_gamepad.buttonNorth);
            PressAndRelease(_keyboard.rKey);
            Assert.That(recenterCount, Is.EqualTo(2));
        }

        [Test]
        public void EnableDisableDestroy_UnsubscribeCleanly_WithoutDuplicateExitOrLeak()
        {
            Harness h = CreateMainVRHarness(startXRRunning: true);

            h.BackController.InvokeOnDisableForEditModeTests();
            Assert.That(h.BackController.IsSubscribedToInputService, Is.False);
            Assert.That(h.BackController.IsSubscribedToInputSystemUpdate, Is.False);

            PressAndRelease(_gamepad.buttonEast);
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));

            h.BackController.InvokeOnEnableForEditModeTests();
            h.BackController.InvokeOnEnableForEditModeTests();
            Assert.That(h.BackController.IsSubscribedToInputService, Is.True);
            Assert.That(h.BackController.IsSubscribedToInputSystemUpdate, Is.True);

            PressAndRelease(_gamepad.buttonEast);
            Assert.That(h.BackController.UIExitRequestedCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));

            h.BackController.InvokeOnDestroyForEditModeTests();
            Assert.That(h.BackController.IsSubscribedToInputService, Is.False);
            Assert.That(h.BackController.IsSubscribedToInputSystemUpdate, Is.False);
        }
    }
}
