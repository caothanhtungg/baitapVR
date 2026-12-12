#if UNITY_EDITOR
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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.PlayMode
{
    /// <summary>
    /// Real PlayMode integration tests verifying Prompt 08F4-E2B1 end-to-end across actual
    /// <c>PreFlightScene</c> and <c>MainVRScene</c> transitions, persistent <see cref="OrbitalXRSessionManager"/>,
    /// <c>EventSystem</c> uniqueness, legacy <c>GazeInteractor</c> protection, async shutdown gating,
    /// failure recovery, and held Submit/Interact release barriers using <see cref="InputTestFixture"/>.
    /// </summary>
    public sealed class OrbitalVRExitPlayModeTests : InputTestFixture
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

        private sealed class PlayModeCardboardBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;

            public bool InitShouldSucceed { get; set; } = true;
            public int InitYieldFrames { get; set; } = 1;
            public bool ThrowOnDeinitialize { get; set; }

            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int DirectStopSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }

            public IEnumerator InitializeLoader()
            {
                InitializeLoaderCalls++;
                for (int i = 0; i < InitYieldFrames; i++)
                {
                    yield return null;
                }

                if (InitShouldSucceed)
                {
                    IsInitializationComplete = true;
                    HasAnyActiveLoader = true;
                    IsActiveLoaderCardboard = true;
                    ActiveLoaderName = "Google.XR.Cardboard.XRLoader";
                }
            }

            public void StartSubsystems() => StartSubsystemsCalls++;

            public void StopSubsystems()
            {
                DirectStopSubsystemsCalls++;
                if (IsInitializationComplete)
                {
                    StopSubsystemsCalls++;
                }
            }

            public void DeinitializeLoader()
            {
                DeinitializeLoaderCalls++;
                if (ThrowOnDeinitialize)
                {
                    throw new InvalidOperationException("Simulated PlayMode DeinitializeLoader failure.");
                }

                if (IsInitializationComplete)
                {
                    StopSubsystemsCalls++;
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
            public void Recenter() { }
            public bool IsGearButtonPressed => false;
            public bool IsCloseButtonPressed { get; set; }
        }

        private sealed class FakePlayModeViewerParams : IOrbitalCardboardViewerParamService
        {
            public bool DeviceParamsExist { get; set; } = true;
            public bool NewDeviceParamsAvailable { get; set; }
            public bool HasDeviceParams() => DeviceParamsExist;
            public void SaveGenericCardboardParams() => DeviceParamsExist = true;
            public void ReloadDeviceParams() => NewDeviceParamsAvailable = false;
            public void StartQrScan() { }
            public bool HasNewDeviceParams() => NewDeviceParamsAvailable;
        }

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            OrbitalSceneReturnInputGuard.Reset();
        }

        [UnityTearDown]
        public IEnumerator TearDownPlayMode()
        {
            OrbitalSceneReturnInputGuard.Reset();

            var managers = UnityEngine.Object.FindObjectsByType<OrbitalXRSessionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < managers.Length; i++)
            {
                if (managers[i] != null)
                {
                    if (!managers[i].IsDuplicateInstance)
                    {
                        managers[i].ResetToProductionDefaultsForEditorTests();
                    }
                    UnityEngine.Object.Destroy(managers[i].gameObject);
                }
            }

            yield return null;
            base.TearDown();
        }

        private static IEnumerator LoadSceneAndWait(string scenePath, string expectedSceneName)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null, "LoadSceneAsync returned null for " + scenePath);
            while (!op.isDone)
            {
                yield return null;
            }

            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(expectedSceneName));
        }

        private static (OrbitalXRSessionManager mgr, PlayModeCardboardBackend backend, FakePlayModeViewerParams viewerParams, OrbitalViewerProfileProvenanceStore provStore)
            ConfigurePreFlightXRManager(
                OrbitalViewerProfilePolicy policy = OrbitalViewerProfilePolicy.UseSavedProfile,
                bool deviceParamsExist = true)
        {
            OrbitalXRSessionManager mgr = OrbitalXRSessionManager.Instance;
            Assert.That(mgr, Is.Not.Null, "PreFlightScene must provide OrbitalXRSessionManager.Instance.");

            var backend = new PlayModeCardboardBackend();
            var viewerParams = new FakePlayModeViewerParams { DeviceParamsExist = deviceParamsExist };
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            prefStore.SetPolicy(policy);

            mgr.ConfigureForEditorTests(
                backend,
                viewerParamService: viewerParams,
                preferenceStore: prefStore,
                provenanceStore: provStore);

            return (mgr, backend, viewerParams, provStore);
        }

        private static IEnumerator WaitUntilCondition(Func<bool> predicate, string failureMessage, int maxFrames = 180)
        {
            int frames = 0;
            float deadline = Time.realtimeSinceStartup + 4.0f;
            while (!predicate() && (frames++ < maxFrames || Time.realtimeSinceStartup < deadline))
            {
                yield return null;
            }

            Assert.That(predicate(), Is.True, failureMessage);
        }

        [UnityTest]
        public IEnumerator PlayMode_FullRoundTrip_PreFlightToMainVRToPreFlight_PreservesManager_SingleEventSystem_AndOperationalUI()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);

            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();
            var entryCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightVREntryCoordinator>();
            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(entryCoord, Is.Not.Null);
            Assert.That(uiCtrl, Is.Not.Null);

            // Enter VR from PreFlight -> wait until XR Running triggers real transition to MainVRScene
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene after XR reached Running.");
            yield return null;

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primaryMgr));
            Assert.That(primaryMgr.IsRunning, Is.True);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));

            MonoBehaviour legacyGaze = null;
            var allBehaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allBehaviours.Length; i++)
            {
                if (allBehaviours[i] != null && allBehaviours[i].GetType().FullName == "VRProject.GazeInteractor")
                {
                    legacyGaze = allBehaviours[i];
                    break;
                }
            }
            Assert.That(legacyGaze, Is.Not.Null);
            Assert.That(legacyGaze.enabled, Is.False);

            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            Assert.That(exitCoord, Is.Not.Null, "MainVRScene OrbitalInputSystem must have OrbitalVRExitCoordinator attached.");

            // Returning to PreFlightScene instantiates its scene OrbitalXRSessionManager which logs duplicate warning and destroys itself cleanly
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            Assert.That(exitCoord.RequestExitToPreFlight(), Is.True);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected exit coordinator to load PreFlightScene after verified XR stop.");
            yield return null; // Allow duplicate Destroy() and UI Update() to run

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primaryMgr));
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(primaryMgr.IsRunning, Is.False);
            Assert.That(primaryMgr.IsSafeToRetryStart, Is.True);
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.DirectStopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalXRSessionManager>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // PreFlightScene UI and entry coordinator remain operational after return
            var returnedUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            var returnedEntry = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightVREntryCoordinator>();
            Assert.That(returnedUI, Is.Not.Null);
            Assert.That(returnedEntry, Is.Not.Null);
            Assert.That(returnedUI.IsVREntryBusy, Is.False);
            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.False);
            Assert.That(returnedEntry.IsRetryAllowed, Is.True);
            Assert.That(returnedEntry.IsSubscribedToSession, Is.True);
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);

            returnedUI.OpenViewerSetup();
            Assert.That(returnedUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));
            yield return null;
            returnedUI.ReturnToHome();
            Assert.That(returnedUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
        }

        [UnityTest]
        public IEnumerator PlayMode_ExitWhenXRUninitialized_SucceedsAndPreFlightRejectsSelfReload()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            // Load MainVRScene directly with XR still Uninitialized (e.g., 2D entry/edge test)
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.MainVRScenePath, OrbitalVRExitCoordinator.MainVRSceneName);
            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primaryMgr));
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));

            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            Assert.That(exitCoord, Is.Not.Null);

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            Assert.That(exitCoord.RequestExitToPreFlight(), Is.True);
            // Duplicate call during exit transition rejected idempotently
            Assert.That(exitCoord.RequestExitToPreFlight(), Is.False);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected transition back to PreFlightScene from Uninitialized MainVRScene.");
            yield return null;

            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // If an OrbitalVRExitCoordinator were somehow active on PreFlightScene, it must refuse to reload PreFlightScene
            var preFlightGuardGo = new GameObject("PlayMode_PreFlightGuardTest");
            var preFlightCoord = preFlightGuardGo.AddComponent<OrbitalVRExitCoordinator>();
            yield return null;

            LogAssert.Expect(LogType.Warning, new Regex("ManHinhChuanBi is already active"));
            Assert.That(preFlightCoord.RequestExitToPreFlight(), Is.False);
            Assert.That(preFlightCoord.SceneLoadTriggerCount, Is.EqualTo(0));
            UnityEngine.Object.Destroy(preFlightGuardGo);
        }

        [UnityTest]
        public IEnumerator PlayMode_ExitDuringPendingQrScan_WaitsInMainVRSceneUntilResume_ThenTransitionsOnce()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, viewerParams, provStore) = ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            Assert.That(primaryMgr.RequestQrCodeScan(), Is.True);
            Assert.That(primaryMgr.IsQrScanPending, Is.True);

            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            Assert.That(exitCoord.RequestExitToPreFlight(), Is.True);
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(exitCoord.SceneLoadTriggerCount, Is.EqualTo(0));

            // Wait several real frames -> MainVRScene MUST stay active and loader must NOT deinit prematurely
            yield return null;
            yield return null;
            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // Resume with scanned custom QR parameters
            primaryMgr.SimulateApplicationPauseForEditorTests(true);
            yield return null;

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            primaryMgr.SimulateApplicationPauseForEditorTests(false);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected PreFlightScene load ONLY after QR resume completed XR shutdown.");
            yield return null;

            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PlayMode_ExitShutdownFailure_PreservesMainVRScene_AndReportsError()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            backend.ThrowOnDeinitialize = true;
            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            string errorMsg = null;
            exitCoord.OnExitError += msg => errorMsg = msg;

            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));
            exitCoord.RequestExitToPreFlight();

            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(exitCoord.HasTriggeredPreFlightLoad, Is.False);
            Assert.That(exitCoord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(string.IsNullOrEmpty(errorMsg), Is.False);
            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primaryMgr));

            // Allow clean teardown by clearing failure throw
            backend.ThrowOnDeinitialize = false;
        }

        [UnityTest]
        public IEnumerator PlayMode_HeldSubmitAcrossReturn_CannotTriggerPreFlightUIUntilReleased()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            // Press and continuously hold Space (both UI/Submit and Gameplay/Interact) while exiting back to PreFlightScene
            Press(keyboard.spaceKey);
            yield return null;

            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            Assert.That(exitCoord.RequestExitToPreFlight(), Is.True);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected return to PreFlightScene.");

            // Hold Space for several frames inside PreFlightScene
            yield return null;
            yield return null;
            yield return null;

            var returnedUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(returnedUI, Is.Not.Null);
            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.True);
            Assert.That(EventSystem.current.sendNavigationEvents, Is.False);
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.Null);
            Assert.That(returnedUI.EnterVRRequestCount, Is.EqualTo(0));
            Assert.That(returnedUI.PanelTransitionCount, Is.EqualTo(0));

            // Verify calling button actions directly while held key is still active is blocked
            returnedUI.OpenViewerSetup();
            returnedUI.RequestEnterVR();
            Assert.That(returnedUI.PanelTransitionCount, Is.EqualTo(0));
            Assert.That(returnedUI.EnterVRRequestCount, Is.EqualTo(0));

            // Physically release Space -> barrier clears cleanly on next Update
            Release(keyboard.spaceKey);
            yield return null;
            yield return null;

            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.False);
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.Not.Null);

            // Fresh interaction works after release
            returnedUI.OpenViewerSetup();
            Assert.That(returnedUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));
            Assert.That(returnedUI.PanelTransitionCount, Is.EqualTo(1));
        }

        private static (OrbitalVRMenuExitController menuExitCtrl, OrbitalVRExitCoordinator exitCoord, Button btnExitVR, Button btnEnterGameplay, Button btnStandardMode, Button btnGazeMode, Button btnToggleVR, Button btnResetObjects, TMP_Text exitLabel, TMP_Text exitFeedback)
            ResolveMainVRMenuExitUI()
        {
            var menuExitCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalVRMenuExitController>();
            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>();
            Assert.That(menuExitCtrl, Is.Not.Null, "MainVRScene VRMenuCanvas must have OrbitalVRMenuExitController attached.");
            Assert.That(exitCoord, Is.Not.Null, "MainVRScene OrbitalInputSystem must have OrbitalVRExitCoordinator attached.");
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalVRExitCoordinator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalVRMenuExitController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            var menuBridge = UnityEngine.Object.FindFirstObjectByType<ORBITAL.UI.OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            Transform panel = menuExitCtrl.transform.Find("KhungMenuVR");
            Assert.That(panel, Is.Not.Null, "BangMenuVR/KhungMenuVR must exist.");

            Button btnExit = menuExitCtrl.ExitButton;
            Button btnGameplay = menuBridge != null ? menuBridge.GameplayEntryButton : null;
            Button[] allButtons = panel.GetComponentsInChildren<Button>(true);
            Button btnStd = allButtons.Length > 0 ? allButtons[0] : btnGameplay;
            Button btnGaze = allButtons.Length > 1 ? allButtons[1] : btnGameplay;
            Button btnToggle = allButtons.Length > 2 ? allButtons[2] : btnGameplay;
            Button btnReset = allButtons.Length > 3 ? allButtons[3] : btnGameplay;
            TMP_Text exitLbl = btnExit != null ? btnExit.GetComponentInChildren<TMP_Text>(true) : null;
            TMP_Text exitFeedback = menuExitCtrl.ExitFeedbackText;

            Assert.That(btnExit, Is.Not.Null, "BtnExitVR must exist under VRMenuCanvas/Panel.");
            Assert.That(btnGameplay, Is.Not.Null);
            Assert.That(btnStd, Is.Not.Null);
            Assert.That(btnGaze, Is.Not.Null);
            Assert.That(btnToggle, Is.Not.Null);
            Assert.That(btnReset, Is.Not.Null);
            Assert.That(exitLbl, Is.Not.Null);
            Assert.That(exitFeedback, Is.Not.Null);

            return (menuExitCtrl, exitCoord, btnExit, btnGameplay, btnStd, btnGaze, btnToggle, btnReset, exitLbl, exitFeedback);
        }

        [UnityTest]
        public IEnumerator PlayMode_VRMenuExitButton_ExistsWithExpectedLabel_LocksControls_AndReturnsToPreFlight()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (menuExitCtrl, exitCoord, btnExit, _, _, _, _, _, exitLabel, _) = ResolveMainVRMenuExitUI();
            Assert.That(btnExit.gameObject.layer, Is.EqualTo(5), "BtnExitVR must sit on UI layer for Gaze raycast detection.");
            Assert.That(btnExit.GetComponent<BoxCollider>(), Is.Not.Null, "BtnExitVR must have BoxCollider for Gaze Dwell.");
            Assert.That(exitLabel.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));
            Assert.That(btnExit.interactable, Is.True);

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            bool submitted = ExecuteEvents.Execute<ISubmitHandler>(
                btnExit.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);

            Assert.That(submitted, Is.True);
            Assert.That(menuExitCtrl.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(btnExit.interactable, Is.False);
            Assert.That(menuExitCtrl.AreAllOtherMenuButtonsLocked, Is.True);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected BtnExitVR to return cleanly to PreFlightScene.");
            yield return null;

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primaryMgr));
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PlayMode_VRMenuExitButton_RepeatedClicksWhilePendingStop_TriggersOnce_AndBlocksOtherControls()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, viewerParams, _) = ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (menuExitCtrl, exitCoord, btnExit, btnGameplay, btnStd, btnGaze, btnToggle, btnReset, exitLabel, exitFeedback) =
                ResolveMainVRMenuExitUI();
            var menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();

            // Keep XR stop pending in WaitingForShutdownVerification across multiple frames
            Assert.That(primaryMgr.RequestQrCodeScan(), Is.True);

            ExecuteEvents.Execute<ISubmitHandler>(btnExit.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(menuExitCtrl.IsMenuLockedForExit, Is.True);
            Assert.That(btnExit.interactable, Is.False);
            Assert.That(menuExitCtrl.AreAllOtherMenuButtonsLocked, Is.True);
            Assert.That(btnGameplay.interactable, Is.False);
            Assert.That(btnStd.interactable, Is.False);
            Assert.That(btnGaze.interactable, Is.False);
            Assert.That(btnToggle.interactable, Is.False);
            Assert.That(btnReset.interactable, Is.False);
            Assert.That(exitLabel.text, Is.EqualTo(OrbitalVRMenuExitController.ExitingButtonText));
            Assert.That(string.IsNullOrEmpty(exitFeedback.text), Is.False);

            // Repeated clicks and attempts to activate other controls must all be blocked
            for (int f = 0; f < 3; f++)
            {
                ExecuteEvents.Execute<ISubmitHandler>(btnExit.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                ExecuteEvents.Execute<IPointerClickHandler>(btnExit.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                btnExit.onClick.Invoke();
                menuExitCtrl.HandleExitButtonClicked();

                ExecuteEvents.Execute<ISubmitHandler>(btnGameplay.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                ExecuteEvents.Execute<IPointerClickHandler>(btnToggle.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                yield return null;
            }

            Assert.That(menuExitCtrl.ExitAttemptCount, Is.EqualTo(1));
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(exitCoord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(menuBridge.GameplayEnteredCount, Is.EqualTo(0));
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.None));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            primaryMgr.SimulateApplicationPauseForEditorTests(true);
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            primaryMgr.SimulateApplicationPauseForEditorTests(false);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected transition to PreFlightScene once after deferred stop verification.");
        }

        [UnityTest]
        public IEnumerator PlayMode_VRMenuExitButton_ShutdownFailure_PreservesMainVRScene_ShowsVietnameseError_AndRestoresMenu()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (menuExitCtrl, exitCoord, btnExit, btnGameplay, btnStd, btnGaze, btnToggle, btnReset, exitLabel, exitFeedback) =
                ResolveMainVRMenuExitUI();
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var gazeCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeCoordinator>();
            var menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();

            backend.ThrowOnDeinitialize = true;
            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));

            ExecuteEvents.Execute<ISubmitHandler>(btnExit.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(exitCoord.HasTriggeredPreFlightLoad, Is.False);
            Assert.That(menuExitCtrl.IsMenuLockedForExit, Is.False);
            Assert.That(menuExitCtrl.LastFeedbackWasError, Is.True);
            Assert.That(string.IsNullOrEmpty(exitFeedback.text), Is.False);
            Assert.That(exitLabel.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));

            Assert.That(btnExit.interactable, Is.True);
            Assert.That(btnGameplay.interactable, Is.True);
            Assert.That(btnStd.interactable, Is.True);
            Assert.That(btnGaze.interactable, Is.True);
            Assert.That(btnToggle.interactable, Is.True);
            Assert.That(btnReset.interactable, Is.True);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(gazeCoord.enabled, Is.True);

            // Menu buttons function normally again after failure recovery
            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(menuBridge.GameplayEnteredCount, Is.EqualTo(1));
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // Allow clean teardown
            backend.ThrowOnDeinitialize = false;
            Assert.That(primaryMgr.RequestStopSession(), Is.True);
        }

        [UnityTest]
        public IEnumerator PlayMode_VRMenuExitButton_NormalGazeDwellWorks_AndHeldSubmitAcrossBtnExitReturnProtectsPreFlight()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            // Part A: Normal menu Gaze Dwell & real physics-raycast Dwell activation on BtnExitVR
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (menuExitCtrl, exitCoord, btnExit, _, btnStd, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            var gazeDetector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>();
            var gazeCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeCoordinator>();
            Camera mainCam = gazeDetector.CenterEyeCamera != null ? gazeDetector.CenterEyeCamera : Camera.main;
            Assert.That(mainCam, Is.Not.Null);

            // Verify normal menu gaze detection hits BtnStandardMode
            mainCam.transform.LookAt(btnStd.transform.position);
            yield return WaitUntilCondition(
                () => gazeDetector.CurrentDetection.UIButton == btnStd && gazeCoord.CurrentTarget.TargetId == btnStd.gameObject.GetInstanceID(),
                "Expected OrbitalGazeTargetDetector to detect BtnStandardMode during normal menu usage.");

            // Aim camera directly at BtnExitVR's real BoxCollider and complete Dwell activation naturally
            mainCam.transform.LookAt(btnExit.transform.position);
            yield return WaitUntilCondition(
                () => gazeDetector.CurrentDetection.UIButton == btnExit,
                "Expected OrbitalGazeTargetDetector to detect BtnExitVR.");

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            float dwellStart = Time.unscaledTime;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.PreFlightSceneName &&
                   Time.unscaledTime - dwellStart < 4.5f)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName),
                "Expected real Gaze Dwell on BtnExitVR to complete (~1.75s) and transition to PreFlightScene.");
            yield return null;

            // Part B: Re-enter MainVRScene and verify held Space across BtnExitVR return protects PreFlight UI
            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected second transition to MainVRScene.");
            yield return null;

            var (_, _, btnExit2, _, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            EventSystem.current.SetSelectedGameObject(btnExit2.gameObject);
            Press(keyboard.spaceKey);
            yield return null;

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            ExecuteEvents.Execute<ISubmitHandler>(btnExit2.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected BtnExitVR return to PreFlightScene while Space is held.");
            yield return null;
            yield return null;

            var returnedUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.True);
            Assert.That(returnedUI.EnterVRRequestCount, Is.EqualTo(0));
            Assert.That(returnedUI.PanelTransitionCount, Is.EqualTo(0));

            Release(keyboard.spaceKey);
            yield return null;
            yield return null;

            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.False);
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);
        }

        [UnityTest]
        public IEnumerator PlayMode_AndroidBack_Escape_ContextAware_GameplayToMenu_And_MenuToPreFlight()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalVRBackInputController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalInputRouter>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            var (_, exitCoord, btnExit, btnGameplay, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            var menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var backCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBackInputController>();

            // Enter Gameplay context explicitly
            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(menuBridge.MenuRoot.activeSelf, Is.False);

            // 1. Android Back (<Keyboard>/escape) in Gameplay -> returns ONLY to Menu UI and keeps VR active
            Press(keyboard.escapeKey);
            for (int i = 0; i < 3; i++)
            {
                yield return null;
            }

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(menuBridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(menuBridge.MenuRoot.activeSelf, Is.True);
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.True);
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(0));
            Assert.That(primaryMgr.IsRunning, Is.True);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));

            // Releasing stays in Menu UI cleanly without exiting
            Release(keyboard.escapeKey);
            yield return null;
            yield return null;
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.False);
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(0));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));

            // 2. Pressing Android Back (<Keyboard>/escape) a second time in Menu UI -> centralized VR exit
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected second Android Back press in Menu UI to exit to PreFlightScene.");
            yield return null;

            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PlayMode_XboxB_ContextAware_HeldAcrossGameplayToMenu_ThenSecondPressExitsToPreFlight()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (_, exitCoord, _, btnGameplay, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            var menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var backCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBackInputController>();

            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // Hold Xbox B across multiple frames: must ONLY transition Gameplay -> Menu UI once
            Press(gamepad.buttonEast);
            for (int f = 0; f < 4; f++)
            {
                yield return null;
            }

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(menuBridge.ReturnedToUICount, Is.EqualTo(1));
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.True);
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(0));
            Assert.That(primaryMgr.IsRunning, Is.True);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));

            Release(gamepad.buttonEast);
            yield return null;
            yield return null;
            Assert.That(backCtrl.IsAwaitingBackReleaseBeforeExit, Is.False);
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(0));

            // Second Xbox B press while held across exit protects PreFlight UI until released
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            Press(gamepad.buttonEast);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected second Xbox B press in Menu UI to exit to PreFlightScene.");
            yield return null;
            yield return null;

            var returnedUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.True);
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);

            Release(gamepad.buttonEast);
            yield return null;
            yield return null;
            Assert.That(returnedUI.IsAwaitingReturnInputRelease, Is.False);
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);
        }

        [UnityTest]
        public IEnumerator PlayMode_XboxB_RepeatedPressesDuringPendingStop_TriggersOnce_AndShutdownFailureRestoresMenu()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            // Part A: Pending QR stop + repeated B & Android Back presses -> single exit
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, viewerParams, _) = ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var (menuExitCtrl, exitCoord, btnExit, _, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            Assert.That(primaryMgr.RequestQrCodeScan(), Is.True);

            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(menuExitCtrl.IsMenuLockedForExit, Is.True);

            for (int i = 0; i < 3; i++)
            {
                Press(gamepad.buttonEast);
                yield return null;
                Release(gamepad.buttonEast);
                Press(keyboard.escapeKey);
                yield return null;
                Release(keyboard.escapeKey);
            }

            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(exitCoord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));

            primaryMgr.SimulateApplicationPauseForEditorTests(true);
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            primaryMgr.SimulateApplicationPauseForEditorTests(false);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected pending stop after QR to transition cleanly once.");
            yield return null;

            // Part B: Re-enter MainVRScene and simulate shutdown failure on Xbox B press
            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected second entry to MainVRScene.");
            yield return null;

            var (menuExitCtrl2, exitCoord2, btnExit2, btnGameplay2, btnStd2, btnGaze2, btnToggle2, btnReset2, exitLabel2, exitFeedback2) =
                ResolveMainVRMenuExitUI();
            var director2 = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var menuBridge2 = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();

            backend.ThrowOnDeinitialize = true;
            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));

            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(exitCoord2.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(menuExitCtrl2.IsMenuLockedForExit, Is.False);
            Assert.That(btnExit2.interactable, Is.True);
            Assert.That(btnGameplay2.interactable, Is.True);
            Assert.That(btnStd2.interactable, Is.True);
            Assert.That(btnGaze2.interactable, Is.True);
            Assert.That(btnToggle2.interactable, Is.True);
            Assert.That(btnReset2.interactable, Is.True);
            Assert.That(exitLabel2.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));
            Assert.That(string.IsNullOrEmpty(exitFeedback2.text), Is.False);
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);

            // Xbox A Submit works cleanly after failure restoration, and Start returns Gameplay -> Menu
            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay2.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(menuBridge2.GameplayEnteredCount, Is.EqualTo(1));
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            Press(gamepad.startButton);
            yield return null;
            Release(gamepad.startButton);
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            backend.ThrowOnDeinitialize = false;
            Assert.That(primaryMgr.RequestStopSession(), Is.True);
        }

        [UnityTest]
        public IEnumerator PlayMode_PreFlightScene_AndroidBack_And_XboxB_PreserveCancellation_AndDoNotExit()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);

            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            prefStore.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);

            var uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            uiCtrl.SetViewerPreferenceStore(prefStore);
            yield return null;

            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // 1. Open ViewerSetup, stage unsaved policy, press Android Back (<Keyboard>/escape) -> discards & returns Home
            uiCtrl.OpenViewerSetup();
            yield return null;
            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));

            uiCtrl.ViewerSetupController.SelectScanQrOnVrEntry();
            Assert.That(uiCtrl.ViewerSetupController.HasUnsavedChanges, Is.True);

            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            yield return null;

            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
            Assert.That(prefStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

            // 2. Open DeviceCheck, press Xbox B (<Gamepad>/buttonEast) -> returns Home
            uiCtrl.OpenDeviceCheck();
            yield return null;
            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.DeviceCheck));

            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;

            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // 3. Android Back and Xbox B on Home preserve Home safely without launching VR or quitting
            int transitionsBefore = uiCtrl.PanelTransitionCount;
            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName));
            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
            Assert.That(uiCtrl.PanelTransitionCount, Is.EqualTo(transitionsBefore));
            Assert.That(uiCtrl.EnterVRRequestCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator PlayMode_CardboardCloseButton_InActiveGameplayVR_ExitsSafely_AndReturnsToPreFlightScene()
        {
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, _, _) = ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var closeHandlers = UnityEngine.Object.FindObjectsByType<OrbitalCardboardCloseButtonHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(closeHandlers.Length, Is.EqualTo(1), "MainVRScene must contain exactly one OrbitalCardboardCloseButtonHandler.");
            OrbitalCardboardCloseButtonHandler closeHandler = closeHandlers[0];
            Assert.That(closeHandler.IsSubscribedToCloseSource, Is.True);

            var (_, exitCoord, _, btnGameplay, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();
            var vrBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBridge>();
            var backCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBackInputController>();

            // Switch to Gameplay so close X proves direct exit works even while exploring (without Menu UI / Back)
            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(menuBridge.MenuRoot.activeSelf, Is.False);

            // Simulate physical Cardboard X press (even held across frames) via real OrbitalXRSessionManager.Update()
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            int toggleCountBeforeClose = vrBridge.ForwardedToggleVRCount;
            backend.IsCloseButtonPressed = true;
            for (int f = 0; f < 3; f++)
            {
                if (vrBridge != null)
                {
                    Assert.That(vrBridge.ForwardedToggleVRCount, Is.EqualTo(toggleCountBeforeClose));
                }
                if (backCtrl != null)
                {
                    Assert.That(backCtrl.GameplayBackObservedCount, Is.EqualTo(0));
                    Assert.That(backCtrl.UIExitRequestedCount, Is.EqualTo(0));
                }
                yield return null;
            }
            backend.IsCloseButtonPressed = false;

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected Cardboard close X button to exit safely and load PreFlightScene.");
            yield return null;

            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(vrBridge == null || vrBridge.ForwardedToggleVRCount == 0, Is.True);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, Is.EqualTo(1));

            var preFlightUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(preFlightUI, Is.Not.Null);
            preFlightUI.OpenDeviceCheck();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.DeviceCheck));
            preFlightUI.ReturnToHome();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
        }

        [UnityTest]
        public IEnumerator PlayMode_CardboardCloseButton_IgnoresDuplicateOrPendingStop_AndShutdownFailureRestoresMainVRMenu()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            // Part A: Pending QR stop deferral ignores duplicate Cardboard X events and loads PreFlight once on resume
            yield return LoadSceneAndWait(OrbitalVRExitCoordinator.PreFlightScenePath, OrbitalVRExitCoordinator.PreFlightSceneName);
            var (primaryMgr, backend, viewerParams, _) = ConfigurePreFlightXRManager();

            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected transition to MainVRScene.");
            yield return null;

            var closeHandler = UnityEngine.Object.FindFirstObjectByType<OrbitalCardboardCloseButtonHandler>();
            var (menuExitCtrl, exitCoord, _, _, _, _, _, _, _, _) = ResolveMainVRMenuExitUI();
            var vrBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBridge>();
            var backCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalVRBackInputController>();

            Assert.That(primaryMgr.RequestQrCodeScan(), Is.True);

            backend.IsCloseButtonPressed = true;
            yield return null;
            Assert.That(exitCoord.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(closeHandler.CloseExitRequestedCount, Is.EqualTo(1));
            Assert.That(menuExitCtrl.IsMenuLockedForExit, Is.True);

            // Repeated close presses while stopping must be completely ignored
            for (int i = 0; i < 3; i++)
            {
                backend.IsCloseButtonPressed = false;
                yield return null;
                backend.IsCloseButtonPressed = true;
                yield return null;
            }
            backend.IsCloseButtonPressed = false;

            Assert.That(exitCoord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(exitCoord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(closeHandler.CloseExitRequestedCount, Is.EqualTo(1));
            Assert.That(vrBridge.ForwardedToggleVRCount, Is.EqualTo(0));
            Assert.That(backCtrl.GameplayBackObservedCount, Is.EqualTo(0));
            Assert.That(backCtrl.UIExitRequestedCount, Is.EqualTo(0));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));

            primaryMgr.SimulateApplicationPauseForEditorTests(true);
            yield return null;
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            primaryMgr.SimulateApplicationPauseForEditorTests(false);

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName,
                "Expected Cardboard X exit after QR deferral to return cleanly once to PreFlightScene.");
            yield return null;

            // Part B: Re-enter MainVRScene, fail XR shutdown on Cardboard X press -> MainVRScene stays active & Menu restores
            UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>().RequestEnterVR();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName,
                "Expected second entry to MainVRScene.");
            yield return null;

            var (menuExitCtrl2, exitCoord2, btnExit2, btnGameplay2, btnStd2, btnGaze2, btnToggle2, btnReset2, exitLabel2, exitFeedback2) =
                ResolveMainVRMenuExitUI();
            var director2 = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>();
            var menuBridge2 = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>();

            backend.ThrowOnDeinitialize = true;
            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));

            backend.IsCloseButtonPressed = true;
            yield return null;
            backend.IsCloseButtonPressed = false;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            Assert.That(exitCoord2.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(menuExitCtrl2.IsMenuLockedForExit, Is.False);
            Assert.That(btnExit2.interactable, Is.True);
            Assert.That(btnGameplay2.interactable, Is.True);
            Assert.That(btnStd2.interactable, Is.True);
            Assert.That(btnGaze2.interactable, Is.True);
            Assert.That(btnToggle2.interactable, Is.True);
            Assert.That(btnReset2.interactable, Is.True);
            Assert.That(exitLabel2.text, Is.EqualTo(OrbitalVRMenuExitController.DefaultExitButtonText));
            Assert.That(string.IsNullOrEmpty(exitFeedback2.text), Is.False);
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(EventSystem.current.sendNavigationEvents, Is.True);

            // Existing Gameplay + Xbox B return still works cleanly after close failure restoration
            ExecuteEvents.Execute<ISubmitHandler>(btnGameplay2.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(menuBridge2.GameplayEnteredCount, Is.EqualTo(1));
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            Assert.That(director2.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            backend.ThrowOnDeinitialize = false;
            Assert.That(primaryMgr.RequestStopSession(), Is.True);
        }
    }
}
#endif
