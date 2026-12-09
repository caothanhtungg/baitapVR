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
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode tests for Prompt 08F4-E2B2A:
    /// connecting <c>THOÁT VR</c> (<see cref="OrbitalVRMenuExitController"/>) strictly
    /// to <see cref="OrbitalVRExitCoordinator"/>, button locking, repeated-click prevention,
    /// locking of all other VR menu controls, Gaze/Dwell integration, and failure recovery.
    /// </summary>
    public sealed class OrbitalVRMenuExitControllerTests : InputTestFixture
    {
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
            public bool LeaveLoaderActiveOnDeinitialize { get; set; }
            public int DeinitializeLoaderCalls { get; private set; }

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

                if (!LeaveLoaderActiveOnDeinitialize)
                {
                    HasAnyActiveLoader = false;
                    IsInitializationComplete = false;
                    IsActiveLoaderCardboard = false;
                    ActiveLoaderName = string.Empty;
                }
            }

            public bool HasDeviceParams() => false;
            public bool HasNewDeviceParams() => false;
            public void SaveDeviceParams(string uri) { }
            public void ReloadDeviceParams() { }
            public void ScanDeviceParams() { }
            public void UpdateScreenParams() { }
            public void Recenter() { }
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

        private readonly List<UnityEngine.Object> _tracked = new List<UnityEngine.Object>();
        private InputActionAsset _testInputAsset;
        private double _nowSeconds;

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
            {
                _tracked.Add(obj);
            }
            return obj;
        }

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            _nowSeconds = 100.0;
            OrbitalSceneReturnInputGuard.Reset();
            _testInputAsset = BuildInputAsset();
        }

        [TearDown]
        public void TearDownTest()
        {
            OrbitalSceneReturnInputGuard.Reset();

            var coordinators = UnityEngine.Object.FindObjectsByType<OrbitalVRExitCoordinator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < coordinators.Length; i++)
            {
                if (coordinators[i] != null)
                {
                    coordinators[i].InvokeOnDestroyForEditModeTests();
                }
            }

            var routers = UnityEngine.Object.FindObjectsByType<OrbitalInputRouter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < routers.Length; i++)
            {
                if (routers[i] != null)
                {
                    routers[i].InvokeOnDisableForEditModeTests();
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

            if (_testInputAsset != null)
            {
                UnityEngine.Object.DestroyImmediate(_testInputAsset);
                _testInputAsset = null;
            }

            base.TearDown();
        }

        private static InputActionAsset BuildInputAsset()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();

            var ui = asset.AddActionMap("UI");
            ui.AddAction("Navigate", InputActionType.PassThrough);
            ui.AddAction("Submit", InputActionType.Button, "<Keyboard>/enter");
            ui.AddAction("Cancel", InputActionType.Button, "<Keyboard>/escape");
            ui.AddAction("Point", InputActionType.PassThrough);
            ui.AddAction("Click", InputActionType.PassThrough);
            ui.AddAction("Scroll", InputActionType.PassThrough);

            var gameplay = asset.AddActionMap("Gameplay");
            gameplay.AddAction("Move", InputActionType.Value);
            gameplay.AddAction("Interact", InputActionType.Button, "<Keyboard>/e");
            gameplay.AddAction("Back", InputActionType.Button, "<Keyboard>/escape");
            gameplay.AddAction("Pause", InputActionType.Button, "<Keyboard>/p");
            gameplay.AddAction("SwitchMode", InputActionType.Button, "<Keyboard>/tab");

            var vr = asset.AddActionMap("VR");
            vr.AddAction("Recenter", InputActionType.Button, "<Keyboard>/r");
            vr.AddAction("ToggleVR", InputActionType.Button, "<Keyboard>/v");

            return asset;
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
            public OrbitalVRExitCoordinator ExitCoordinator;
            public OrbitalVRMenuExitController MenuExitController;
            public OrbitalMenuContextBridge MenuBridge;
            public GameObject PanelGo;
            public Button ExitButton;
            public TMP_Text ExitButtonLabel;
            public TMP_Text ExitFeedbackText;
            public Button BtnEnterGameplay;
            public Button BtnStandardMode;
            public Button BtnGazeMode;
            public Button BtnToggleVR;
            public Button BtnResetObjects;
            public int ModeButtonClickCount;
        }

        private Harness CreateFullHarness(bool startXRRunning = true)
        {
            var h = new Harness();

            var esGo = Track(new GameObject("Test_EventSystem", typeof(EventSystem)));
            h.EventSystem = esGo.GetComponent<EventSystem>();

            var sessionGo = Track(new GameObject("Test_XRSessionManager"));
            h.SessionManager = sessionGo.AddComponent<OrbitalXRSessionManager>();
            h.Backend = new FakeCardboardBackend();
            h.ViewerParams = new FakeViewerParams();
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            prefStore.SetPolicy(OrbitalViewerProfilePolicy.UseSavedProfile);
            h.SessionManager.ConfigureForEditModeTests(
                h.Backend,
                persist: false,
                viewerParamService: h.ViewerParams,
                preferenceStore: prefStore,
                provenanceStore: provStore,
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
            h.Router.Initialize(_testInputAsset, () => _nowSeconds);
            h.Router.InvokeOnEnableForEditModeTests();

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

            h.BtnEnterGameplay = CreateUIButton("BtnEnterGameplay", h.PanelGo.transform);
            h.BtnStandardMode = CreateUIButton("BtnStandardMode", h.PanelGo.transform);
            h.BtnGazeMode = CreateUIButton("BtnGazeMode", h.PanelGo.transform);
            h.BtnToggleVR = CreateUIButton("BtnToggleVR", h.PanelGo.transform);
            h.BtnResetObjects = CreateUIButton("BtnResetObjects", h.PanelGo.transform);

            h.BtnStandardMode.onClick.AddListener(() => h.ModeButtonClickCount++);
            h.BtnGazeMode.onClick.AddListener(() => h.ModeButtonClickCount++);
            h.BtnToggleVR.onClick.AddListener(() => h.ModeButtonClickCount++);
            h.BtnResetObjects.onClick.AddListener(() => h.ModeButtonClickCount++);

            h.ExitButton = CreateUIButton("BtnExitVR", h.PanelGo.transform, out TMP_Text exitBtnLabel);
            exitBtnLabel.text = OrbitalVRMenuExitController.DefaultExitButtonText;
            h.ExitButtonLabel = exitBtnLabel;

            var feedbackGo = Track(new GameObject("ExitStatusText", typeof(RectTransform), typeof(TextMeshProUGUI)));
            feedbackGo.layer = 5;
            feedbackGo.transform.SetParent(h.PanelGo.transform, false);
            h.ExitFeedbackText = feedbackGo.GetComponent<TextMeshProUGUI>();
            h.ExitFeedbackText.text = string.Empty;

            h.MenuBridge = canvasGo.AddComponent<OrbitalMenuContextBridge>();
            h.MenuBridge.Configure(h.Director, h.Router, h.BtnEnterGameplay, h.PanelGo, null);
            h.MenuBridge.InvokeAwakeForEditModeTests();
            h.MenuBridge.InvokeOnEnableForEditModeTests();

            h.MenuExitController = canvasGo.AddComponent<OrbitalVRMenuExitController>();
            h.MenuExitController.Configure(
                h.ExitCoordinator,
                h.ExitButton,
                h.ExitButtonLabel,
                h.ExitFeedbackText,
                h.PanelGo,
                new[] { h.BtnEnterGameplay, h.BtnStandardMode, h.BtnGazeMode, h.BtnToggleVR, h.BtnResetObjects },
                h.EventSystem);
            h.MenuExitController.InvokeAwakeForEditModeTests();
            h.MenuExitController.InvokeOnEnableForEditModeTests();

            return h;
        }

        private Button CreateUIButton(string name, Transform parent)
        {
            return CreateUIButton(name, parent, out _);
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
        public void ExitButton_InvokeClick_CallsCoordinatorOnce_LocksMenuButtons_AndReturnsToPreFlight()
        {
            Harness h = CreateFullHarness(startXRRunning: true);
            h.EventSystem.SetSelectedGameObject(h.ExitButton.gameObject);

            bool executed = ExecuteEvents.Execute<ISubmitHandler>(
                h.ExitButton.gameObject,
                new BaseEventData(h.EventSystem),
                ExecuteEvents.submitHandler);

            Assert.That(executed, Is.True);
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SessionManager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.TransitioningToPreFlight));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
            Assert.That(h.ExitButton.interactable, Is.False);
            Assert.That(h.MenuExitController.AreAllOtherMenuButtonsLocked, Is.True);
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);
        }

        [Test]
        public void ExitButton_RepeatedClicksWhilePendingStop_DoNotDuplicateShutdown_AndLockOtherControls()
        {
            Harness h = CreateFullHarness(startXRRunning: true);

            // Start QR scan so XR stop stays asynchronously pending in WaitingForShutdownVerification
            Assert.That(h.SessionManager.RequestQrCodeScan(), Is.True);
            Assert.That(h.SessionManager.IsQrScanPending, Is.True);

            h.EventSystem.SetSelectedGameObject(h.ExitButton.gameObject);
            ExecuteEvents.Execute<ISubmitHandler>(h.ExitButton.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);

            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));
            Assert.That(h.ExitButton.interactable, Is.False);
            Assert.That(h.ExitButtonLabel.text, Is.EqualTo(OrbitalVRMenuExitController.ExitingButtonText));
            Assert.That(h.MenuExitController.AreAllOtherMenuButtonsLocked, Is.True);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.None));
            Assert.That(h.GazeCoordinator.enabled, Is.False);
            Assert.That(h.PanelGo.activeSelf, Is.True, "Menu panel stays visible during shutdown feedback.");

            // Repeated click, submit, and direct listener invocation must all be rejected idempotently
            ExecuteEvents.Execute<ISubmitHandler>(h.ExitButton.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);
            ExecuteEvents.Execute<IPointerClickHandler>(h.ExitButton.gameObject, new PointerEventData(h.EventSystem), ExecuteEvents.pointerClickHandler);
            h.ExitButton.onClick.Invoke();
            h.MenuExitController.HandleExitButtonClicked();

            // Attempts on other menu buttons must not activate Gameplay or mode listeners
            ExecuteEvents.Execute<ISubmitHandler>(h.BtnEnterGameplay.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);
            ExecuteEvents.Execute<IPointerClickHandler>(h.BtnGazeMode.gameObject, new PointerEventData(h.EventSystem), ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute<ISubmitHandler>(h.BtnToggleVR.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);
            ExecuteEvents.Execute<IPointerClickHandler>(h.BtnResetObjects.gameObject, new PointerEventData(h.EventSystem), ExecuteEvents.pointerClickHandler);

            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(h.MenuBridge.GameplayEnteredCount, Is.EqualTo(0));
            Assert.That(h.ModeButtonClickCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            // Finish QR deferral -> verified Uninitialized -> loads PreFlightScene once
            h.SessionManager.SimulateApplicationPauseForEditorTests(true);
            h.SessionManager.SimulateApplicationPauseForEditorTests(false);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void GazeTargetClassification_AndDwellActivation_AreBlockedDuringExit_AndWorkNormallyBeforeAndAfterFailure()
        {
            Harness h = CreateFullHarness(startXRRunning: true);

            var detectorGo = Track(new GameObject("Test_GazeDetector", typeof(OrbitalGazeTargetDetector)));
            var detector = detectorGo.GetComponent<OrbitalGazeTargetDetector>();

            // 1. Normal menu usage: Gaze Target Detector classifies BtnEnterGameplay and BtnExitVR as UIButton
            OrbitalDetectedGazeTarget normalGameplayTarget = detector.ClassifyHit(h.BtnEnterGameplay.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            OrbitalDetectedGazeTarget normalExitTarget = detector.ClassifyHit(h.ExitButton.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            Assert.That(normalGameplayTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.UIButton));
            Assert.That(normalExitTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.UIButton));

            // Dwell 1.5s on BtnStandardMode works normally
            OrbitalDetectedGazeTarget modeTarget = detector.ClassifyHit(h.BtnStandardMode.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            h.GazeSource.SetDetection(modeTarget);
            h.GazeCoordinator.Tick(1.6f);
            Assert.That(h.ModeButtonClickCount, Is.EqualTo(1));

            // 2. Recoverable exit failure (PreFlight missing temporarily): locks & restores cleanly
            h.SceneService.PreFlightInBuildSettings = false;
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));
            ExecuteEvents.Execute<ISubmitHandler>(h.ExitButton.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);

            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.False);
            Assert.That(h.ExitButton.interactable, Is.True);
            Assert.That(h.BtnEnterGameplay.interactable, Is.True);
            Assert.That(h.BtnStandardMode.interactable, Is.True);
            Assert.That(h.BtnGazeMode.interactable, Is.True);
            Assert.That(h.BtnToggleVR.interactable, Is.True);
            Assert.That(h.BtnResetObjects.interactable, Is.True);
            Assert.That(h.ExitButtonLabel.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));
            Assert.That(string.IsNullOrEmpty(h.ExitFeedbackText.text), Is.False);
            Assert.That(h.MenuExitController.LastFeedbackWasError, Is.True);
            Assert.That(h.Director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(h.GazeCoordinator.enabled, Is.True);

            // 3. Normal Gaze Dwell works again after failure restoration
            OrbitalDetectedGazeTarget postFailureGazeBtn = detector.ClassifyHit(h.BtnGazeMode.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            Assert.That(postFailureGazeBtn.Category, Is.EqualTo(OrbitalGazeTargetCategory.UIButton));
            h.GazeSource.SetDetection(OrbitalDetectedGazeTarget.None);
            h.GazeCoordinator.Tick(0.3f);
            h.GazeSource.SetDetection(postFailureGazeBtn);
            h.GazeCoordinator.Tick(1.6f);
            Assert.That(h.ModeButtonClickCount, Is.EqualTo(2));

            // 4. Retry via Dwell on BtnExitVR while QR deferral holds WaitingForShutdownVerification:
            // Gaze target classification of locked menu buttons must be None during pending shutdown.
            h.SceneService.PreFlightInBuildSettings = true;
            Assert.That(h.SessionManager.RequestQrCodeScan(), Is.True);
            OrbitalDetectedGazeTarget exitDwellTarget = detector.ClassifyHit(h.ExitButton.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            h.GazeSource.SetDetection(OrbitalDetectedGazeTarget.None);
            h.GazeCoordinator.Tick(0.3f);
            h.GazeSource.SetDetection(exitDwellTarget);
            h.GazeCoordinator.Tick(1.6f);
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(2));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);

            OrbitalDetectedGazeTarget lockedGameplayTarget = detector.ClassifyHit(h.BtnEnterGameplay.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            OrbitalDetectedGazeTarget lockedExitTarget = detector.ClassifyHit(h.ExitButton.GetComponent<BoxCollider>(), 1.8f, Vector3.zero);
            Assert.That(lockedGameplayTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));
            Assert.That(lockedExitTarget.Category, Is.EqualTo(OrbitalGazeTargetCategory.None));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(0));

            h.SessionManager.SimulateApplicationPauseForEditorTests(true);
            h.SessionManager.SimulateApplicationPauseForEditorTests(false);
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void AsynchronousTimeoutFailure_RestoresPreviouslyEnabledButtons_AndPreservesDisabledButtons()
        {
            Harness h = CreateFullHarness(startXRRunning: true);

            // Keep one menu button already disabled prior to exit to ensure restore respects pre-exit state
            h.BtnResetObjects.interactable = false;

            Assert.That(h.SessionManager.RequestQrCodeScan(), Is.True);
            ExecuteEvents.Execute<ISubmitHandler>(h.ExitButton.gameObject, new BaseEventData(h.EventSystem), ExecuteEvents.submitHandler);

            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.True);
            Assert.That(h.ExitButton.interactable, Is.False);
            Assert.That(h.BtnEnterGameplay.interactable, Is.False);

            // Simulate QR completion with unrecoverable loader remaining active -> delayed Failed state
            h.Backend.LeaveLoaderActiveOnDeinitialize = true;
            h.SessionManager.SimulateApplicationPauseForEditorTests(true);
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\].*active XRLoader"));
            h.SessionManager.SimulateApplicationPauseForEditorTests(false);

            Assert.That(h.ExitCoordinator.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(h.MenuExitController.IsMenuLockedForExit, Is.False);
            Assert.That(h.ExitButton.interactable, Is.True);
            Assert.That(h.BtnEnterGameplay.interactable, Is.True);
            Assert.That(h.BtnStandardMode.interactable, Is.True);
            Assert.That(h.BtnResetObjects.interactable, Is.False, "Previously disabled buttons stay disabled on restore.");
            Assert.That(h.MenuExitController.LastFeedbackWasError, Is.True);
            Assert.That(string.IsNullOrEmpty(h.ExitFeedbackText.text), Is.False);
        }

        [Test]
        public void DisableEnableAndDestroy_UnsubscribeCleanly_WithoutDuplicateClickRegistrations()
        {
            Harness h = CreateFullHarness(startXRRunning: true);

            h.MenuExitController.InvokeOnDisableForEditModeTests();
            Assert.That(h.MenuExitController.IsSubscribedToExitButton, Is.False);
            Assert.That(h.MenuExitController.IsSubscribedToHandler, Is.False);

            h.MenuExitController.InvokeOnEnableForEditModeTests();
            h.MenuExitController.InvokeOnEnableForEditModeTests();
            Assert.That(h.MenuExitController.IsSubscribedToExitButton, Is.True);
            Assert.That(h.MenuExitController.IsSubscribedToHandler, Is.True);

            h.ExitButton.onClick.Invoke();
            Assert.That(h.MenuExitController.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(h.ExitCoordinator.ExitRequestCount, Is.EqualTo(1));

            h.MenuExitController.InvokeOnDestroyForEditModeTests();
            Assert.That(h.MenuExitController.IsSubscribedToExitButton, Is.False);
            Assert.That(h.MenuExitController.IsSubscribedToHandler, Is.False);
        }
    }
}
