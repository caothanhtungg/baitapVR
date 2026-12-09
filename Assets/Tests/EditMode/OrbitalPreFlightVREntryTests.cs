using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using ORBITAL.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// End-to-end EditMode tests for Prompt 08F4D-D:
    /// Actual UI button/controller path (VÀO CHẾ ĐỘ VR) → OrbitalPreFlightUIController →
    /// OrbitalPreFlightVREntryCoordinator → OrbitalXRSessionManager → Viewer Config → Running →
    /// IOrbitalSceneTransitionService (MainVRScene.unity), plus failure, recovery, and duplicate guards.
    /// </summary>
    public sealed class OrbitalPreFlightVREntryTests
    {
        private sealed class InMemoryStorage : IOrbitalPreferenceStorage
        {
            public readonly Dictionary<string, int> Ints = new Dictionary<string, int>();
            public bool HasKey(string key) => Ints.ContainsKey(key);
            public int GetInt(string key, int defaultValue) => Ints.TryGetValue(key, out int v) ? v : defaultValue;
            public void SetInt(string key, int value) => Ints[key] = value;
            public void DeleteKey(string key) => Ints.Remove(key);
            public void Save() { }
        }

        private sealed class FakeXRBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;
            public bool IsGearButtonPressed { get; set; }
            public bool IsCloseButtonPressed { get; set; }

            public bool InitShouldSucceed { get; set; } = true;
            public bool StartSubsystemsShouldThrow { get; set; }
            public bool DeinitializeLoaderShouldThrow { get; set; }
            public int InitYieldFrames { get; set; } = 1;

            public readonly List<string> CallLog;
            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }

            public FakeXRBackend(List<string> callLog)
            {
                CallLog = callLog;
            }

            public IEnumerator InitializeLoader()
            {
                InitializeLoaderCalls++;
                CallLog.Add("InitializeLoader");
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

            public void StartSubsystems()
            {
                StartSubsystemsCalls++;
                CallLog.Add("StartSubsystems");
                if (StartSubsystemsShouldThrow)
                {
                    throw new InvalidOperationException("Simulated StartSubsystems exception.");
                }
            }

            public void StopSubsystems()
            {
                StopSubsystemsCalls++;
                CallLog.Add("StopSubsystems");
            }

            public void DeinitializeLoader()
            {
                DeinitializeLoaderCalls++;
                CallLog.Add("DeinitializeLoader");
                if (DeinitializeLoaderShouldThrow)
                {
                    throw new InvalidOperationException("Simulated DeinitializeLoader exception.");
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
        }

        private sealed class FakeViewerParamService : IOrbitalCardboardViewerParamService
        {
            public bool DeviceParamsExist { get; set; }
            public bool NewDeviceParamsAvailable { get; set; }
            public bool GenericSaveSucceeds { get; set; } = true;
            public bool ThrowOnGenericSave { get; set; }

            public readonly List<string> CallLog;
            public int SaveGenericCalls { get; private set; }
            public int ReloadCalls { get; private set; }
            public int StartQrScanCalls { get; private set; }

            public FakeViewerParamService(List<string> callLog)
            {
                CallLog = callLog;
            }

            public bool HasDeviceParams()
            {
                CallLog.Add("HasDeviceParams");
                return DeviceParamsExist;
            }

            public void SaveGenericCardboardParams()
            {
                SaveGenericCalls++;
                CallLog.Add("SaveGenericCardboardParams");
                if (ThrowOnGenericSave)
                {
                    throw new InvalidOperationException("Simulated generic save failure.");
                }

                if (GenericSaveSucceeds)
                {
                    DeviceParamsExist = true;
                }
            }

            public void ReloadDeviceParams()
            {
                ReloadCalls++;
                CallLog.Add("ReloadDeviceParams");
                NewDeviceParamsAvailable = false;
            }

            public void StartQrScan()
            {
                StartQrScanCalls++;
                CallLog.Add("StartQrScan");
            }

            public bool HasNewDeviceParams() => NewDeviceParamsAvailable;
        }

        private sealed class FakeSceneTransitionService : IOrbitalSceneTransitionService
        {
            public bool IsLoadingScene { get; set; }
            public bool LoadShouldSucceed { get; set; } = true;
            public readonly List<string> LoadedScenes = new List<string>();
            private readonly List<string> _sharedCallLog;

            public FakeSceneTransitionService(List<string> sharedCallLog)
            {
                _sharedCallLog = sharedCallLog;
            }

            public bool LoadScene(string scenePathOrName)
            {
                if (!LoadShouldSucceed)
                {
                    return false;
                }

                LoadedScenes.Add(scenePathOrName);
                _sharedCallLog.Add("LoadScene:" + scenePathOrName);
                return true;
            }
        }

        private sealed class Harness
        {
            public OrbitalXRSessionManager Manager;
            public OrbitalPreFlightUIController UI;
            public OrbitalPreFlightVREntryCoordinator Coordinator;
            public OrbitalViewerSetupPanelController ViewerSetup;
            public FakeXRBackend Backend;
            public FakeViewerParamService ViewerParams;
            public FakeSceneTransitionService SceneService;
            public OrbitalViewerProfilePreferenceStore PreferenceStore;
            public OrbitalViewerProfileProvenanceStore ProvenanceStore;
            public Button BtnEnterVR;
            public Button BtnViewerSetup;
            public Button BtnOptionGeneric;
            public Button BtnOptionScanQr;
            public Button BtnSaveViewer;
            public EventSystem EventSystem;
            public List<string> CallLog;
            public List<OrbitalXRSessionState> States;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalXRSessionManager> _createdManagers = new List<OrbitalXRSessionManager>();
        private readonly List<OrbitalPreFlightUIController> _createdUI = new List<OrbitalPreFlightUIController>();
        private readonly List<OrbitalPreFlightVREntryCoordinator> _createdCoordinators = new List<OrbitalPreFlightVREntryCoordinator>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdCoordinators.Count - 1; i >= 0; i--)
            {
                if (_createdCoordinators[i] != null) _createdCoordinators[i].InvokeOnDestroyForEditModeTests();
            }
            _createdCoordinators.Clear();

            for (int i = _createdUI.Count - 1; i >= 0; i--)
            {
                if (_createdUI[i] != null) _createdUI[i].InvokeOnDestroyForEditModeTests();
            }
            _createdUI.Clear();

            for (int i = _createdManagers.Count - 1; i >= 0; i--)
            {
                if (_createdManagers[i] != null) _createdManagers[i].InvokeOnDestroyForEditModeTests();
            }
            _createdManagers.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null) UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private Button CreateButton(string name, out GameObject badge)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            _createdObjects.Add(go);
            badge = new GameObject("SelectedBadge");
            badge.transform.SetParent(go.transform, false);
            return go.GetComponent<Button>();
        }

        private Harness CreateHarness(
            OrbitalViewerProfilePolicy? initialPolicy = null,
            OrbitalViewerProfileSource? initialSource = null,
            bool deviceParamsExist = false)
        {
            var callLog = new List<string>();
            var prefStorage = new InMemoryStorage();
            var provStorage = new InMemoryStorage();
            var prefStore = new OrbitalViewerProfilePreferenceStore(prefStorage);
            var provStore = new OrbitalViewerProfileProvenanceStore(provStorage);

            if (initialPolicy.HasValue) prefStore.SetPolicy(initialPolicy.Value);
            if (initialSource.HasValue) provStore.SetSource(initialSource.Value);

            var esGo = new GameObject("Test_EventSystem", typeof(EventSystem));
            _createdObjects.Add(esGo);
            var es = esGo.GetComponent<EventSystem>();

            var mgrGo = new GameObject("Test_PersistentXRManager");
            _createdObjects.Add(mgrGo);
            var mgr = mgrGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(mgr);

            var backend = new FakeXRBackend(callLog);
            var viewerParams = new FakeViewerParamService(callLog) { DeviceParamsExist = deviceParamsExist };
            var sceneService = new FakeSceneTransitionService(callLog);

            mgr.ConfigureForEditModeTests(
                backend,
                persist: false,
                viewerParamService: viewerParams,
                preferenceStore: prefStore,
                provenanceStore: provStore,
                manualCoroutineSteppingForTests: true);
            mgr.InvokeAwakeForEditModeTests();

            var canvasGo = new GameObject("Test_PreFlightCanvas");
            _createdObjects.Add(canvasGo);
            var coordinator = canvasGo.AddComponent<OrbitalPreFlightVREntryCoordinator>();
            _createdCoordinators.Add(coordinator);
            coordinator.ConfigureForEditorTests(mgr, sceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            coordinator.InvokeAwakeForEditModeTests();
            coordinator.InvokeOnEnableForEditModeTests();

            var btnEnter = CreateButton("BtnEnterVR", out _);
            var btnViewerSetup = CreateButton("BtnViewerSetup", out _);
            var btnOptSaved = CreateButton("BtnOptSaved", out var badgeSaved);
            var btnOptGeneric = CreateButton("BtnOptGeneric", out var badgeGeneric);
            var btnOptQr = CreateButton("BtnOptQr", out var badgeQr);
            var btnSave = CreateButton("BtnSave", out _);
            var btnBack = CreateButton("BtnBack", out _);

            var viewerSetup = canvasGo.AddComponent<OrbitalViewerSetupPanelController>();
            viewerSetup.ConfigureForEditModeTests(
                btnOptSaved, badgeSaved,
                btnOptGeneric, badgeGeneric,
                btnOptQr, badgeQr,
                btnSave, btnBack,
                prefStore);

            var ui = canvasGo.AddComponent<OrbitalPreFlightUIController>();
            _createdUI.Add(ui);
            ui.SetViewerPreferenceStore(prefStore);
            ui.ConfigureForEditModeTests(es, btnEnter, btnViewerSetup, coordinator);

            var states = new List<OrbitalXRSessionState>();
            mgr.OnStateChanged += (_, next) => states.Add(next);

            return new Harness
            {
                Manager = mgr,
                UI = ui,
                Coordinator = coordinator,
                ViewerSetup = viewerSetup,
                Backend = backend,
                ViewerParams = viewerParams,
                SceneService = sceneService,
                PreferenceStore = prefStore,
                ProvenanceStore = provStore,
                BtnEnterVR = btnEnter,
                BtnViewerSetup = btnViewerSetup,
                BtnOptionGeneric = btnOptGeneric,
                BtnOptionScanQr = btnOptQr,
                BtnSaveViewer = btnSave,
                EventSystem = es,
                CallLog = callLog,
                States = states
            };
        }

        [Test]
        public void Test01_InitialPreFlightState_DoesNotInitializeXR_OrLoadMainVRScene()
        {
            var h = CreateHarness();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
            Assert.That(h.BtnEnterVR.interactable, Is.True);
        }

        [Test]
        public void Test02_OpeningViewerSetup_DoesNotInitializeXR()
        {
            var h = CreateHarness();
            h.BtnViewerSetup.onClick.Invoke();
            h.ViewerSetup.RefreshFromSavedPreference();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
        }

        [Test]
        public void Test03_SavingViewerPolicy_DoesNotInitializeXR()
        {
            var h = CreateHarness();
            h.BtnOptionGeneric.onClick.Invoke();
            h.BtnSaveViewer.onClick.Invoke();

            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
        }

        [Test]
        public void Test04_PressingEnterVRButton_RequestsInitOnce_AndLocksButtonUntilDone()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);

            h.BtnEnterVR.onClick.Invoke();

            Assert.That(h.Coordinator.VREntryRequestCount, Is.EqualTo(1));
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(h.BtnEnterVR.interactable, Is.False, "VÀO CHẾ ĐỘ VR must lock while in progress.");
            Assert.That(h.BtnViewerSetup.interactable, Is.False, "Viewer Setup must lock during VR transition.");

            // Duplicate press while in progress is ignored
            h.BtnEnterVR.onClick.Invoke();
            h.UI.RequestEnterVR();
            Assert.That(h.Coordinator.VREntryRequestCount, Is.EqualTo(1));
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test05_SavedViewerPolicy_IsPassedAcrossAllThreePolicies()
        {
            // Policy A: UseSavedProfile (existing params preserved)
            var hA = CreateHarness(OrbitalViewerProfilePolicy.UseSavedProfile, OrbitalViewerProfileSource.CustomQR, deviceParamsExist: true);
            hA.BtnEnterVR.onClick.Invoke();
            hA.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(hA.ViewerParams.SaveGenericCalls, Is.EqualTo(0));
            Assert.That(hA.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(hA.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalPreFlightVREntryCoordinator.MainVRScenePath }));
            TearDown();

            // Policy B: GenericCardboard (explicitly saved)
            var hB = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            hB.BtnEnterVR.onClick.Invoke();
            hB.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(hB.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(hB.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.GenericCardboard));
            Assert.That(hB.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalPreFlightVREntryCoordinator.MainVRScenePath }));
            TearDown();

            // Policy C: ScanQrOnVrEntry
            var hC = CreateHarness(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            hC.BtnEnterVR.onClick.Invoke();
            hC.Manager.StepStartRoutineOnceForTests(); // Initialize completes -> enters ConfiguringViewer -> StartQrScan
            Assert.That(hC.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            hC.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            hC.ViewerParams.DeviceParamsExist = true;
            hC.ViewerParams.NewDeviceParamsAvailable = true;
            hC.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            hC.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(hC.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(hC.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalPreFlightVREntryCoordinator.MainVRScenePath }));
        }

        [Test]
        public void Test06_ConfiguringViewer_OccursBeforeStarting_AndRunning()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.States, Is.EqualTo(new[]
            {
                OrbitalXRSessionState.Initializing,
                OrbitalXRSessionState.Initialized,
                OrbitalXRSessionState.ConfiguringViewer,
                OrbitalXRSessionState.Starting,
                OrbitalXRSessionState.Running
            }));

            int idxSave = h.CallLog.IndexOf("SaveGenericCardboardParams");
            int idxStart = h.CallLog.IndexOf("StartSubsystems");
            int idxLoad = h.CallLog.IndexOf("LoadScene:" + OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            Assert.That(idxSave, Is.GreaterThan(0));
            Assert.That(idxStart, Is.GreaterThan(idxSave));
            Assert.That(idxLoad, Is.GreaterThan(idxStart));
        }

        [Test]
        public void Test07_MainVRScene_IsNotLoadedDuringInitializing()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.Backend.InitYieldFrames = 2;

            h.BtnEnterVR.onClick.Invoke();
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);

            h.Manager.StepStartRoutineOnceForTests();
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
        }

        [Test]
        public void Test08_MainVRScene_IsNotLoadedDuringConfiguringViewer_WithPendingQrScan()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            h.BtnEnterVR.onClick.Invoke();

            h.Manager.StepStartRoutineOnceForTests(); // finishes InitializeLoader -> ConfiguringViewer
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.Manager.IsQrScanPending, Is.True);
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty,
                "MainVRScene must NEVER load while ConfiguringViewer or QR scan is pending.");
        }

        [Test]
        public void Test09_MainVRScene_IsLoadedExactlyOnce_AfterRunning()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Coordinator.HasEnteredMainVRScene, Is.True);
            Assert.That(h.Coordinator.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));
        }

        [Test]
        public void Test10_QrPauseResume_DoesNotTriggerDuplicateInitialization_AndLoadsOnceOnComplete()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineOnceForTests(); // ConfiguringViewer

            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            Assert.That(h.Manager.StepStartRoutineOnceForTests(), Is.True);
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);

            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));
        }

        [Test]
        public void Test11_InitializationFailure_DoesNotLoadMainVRScene_AndAllowsSafeRetry()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.Backend.InitShouldSucceed = false;

            LogAssert.Expect(LogType.Error, new Regex("InitializeLoader completed without an active loader"));
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
            Assert.That(h.Coordinator.IsVREntryInProgress, Is.False);
            Assert.That(h.Coordinator.IsRetryAllowed, Is.True);
            Assert.That(h.BtnEnterVR.interactable, Is.True, "Button should re-enable after cleanly recoverable failure.");
            Assert.That(h.BtnViewerSetup.interactable, Is.True);
            Assert.That(h.Coordinator.CurrentStatusTone, Is.EqualTo(OrbitalPreFlightStatusTone.Error));
            Assert.That(h.Coordinator.CurrentStatusMessage, Does.Not.Contain("Exception"));
        }

        [Test]
        public void Test12_ViewerConfigurationFailure_DoesNotLoadMainVRScene_DeinitializesLoader_PreservesCustomQr()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.GenericCardboard,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);
            h.ViewerParams.ThrowOnGenericSave = true;

            LogAssert.Expect(LogType.Error, new Regex("SaveGenericCardboardParams threw exception"));
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR),
                "Existing CustomQR provenance must be preserved if configuration fails.");
            Assert.That(h.Coordinator.IsRetryAllowed, Is.True);
            Assert.That(h.BtnViewerSetup.interactable, Is.True);
        }

        [Test]
        public void Test13_SubsystemStartupFailure_DoesNotLeaveFalseRunningState_AndDoesNotLoadMainVRScene()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.UseSavedProfile, deviceParamsExist: true);
            h.Backend.StartSubsystemsShouldThrow = true;

            LogAssert.Expect(LogType.Error, new Regex("StartSubsystems threw exception"));
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(h.Manager.IsRunning, Is.False);
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes, Is.Empty);
            Assert.That(h.Coordinator.HasEnteredMainVRScene, Is.False);
            Assert.That(h.Coordinator.IsRetryAllowed, Is.True);
        }

        [Test]
        public void Test14_RetryAfterRecoverableFailure_Succeeds_WhileUnrecoverableCleanupLocksRetry()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.Backend.InitShouldSucceed = false;

            // Recoverable failure first
            LogAssert.Expect(LogType.Error, new Regex("InitializeLoader completed without an active loader"));
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.BtnEnterVR.interactable, Is.True);

            // User retries and succeeds cleanly
            h.Backend.InitShouldSucceed = true;
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));
            TearDown();

            // Unrecoverable cleanup failure scenario locks retry button safely
            var h2 = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h2.ViewerParams.GenericSaveSucceeds = false;
            h2.Backend.DeinitializeLoaderShouldThrow = true;

            LogAssert.Expect(LogType.Error, new Regex("Cleanup after startup/configuration failure threw"));
            LogAssert.Expect(LogType.Error, new Regex("Viewer parameter configuration failed|returned false"));
            h2.BtnEnterVR.onClick.Invoke();
            h2.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h2.Manager.IsSafeToRetryStart, Is.False);
            Assert.That(h2.Coordinator.IsRetryAllowed, Is.False);
            Assert.That(h2.BtnEnterVR.interactable, Is.False, "Retry must remain locked when cleanup left loader dirty.");
            Assert.That(h2.BtnViewerSetup.interactable, Is.True, "User can still inspect/adjust Viewer Setup.");
            Assert.That(h2.Coordinator.RequestEnterVR(), Is.False);
            Assert.That(h2.Backend.InitializeLoaderCalls, Is.EqualTo(1));

            // Allow TearDown OnDestroy to clean up cleanly without repeating the simulated exception
            h2.Backend.DeinitializeLoaderShouldThrow = false;
        }

        [Test]
        public void Test15_RepeatedPhysicalSubmitRequests_DoNotCreateDuplicateSceneLoads()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);

            h.BtnEnterVR.onClick.Invoke();
            h.Coordinator.RequestEnterVR();
            h.UI.RequestEnterVR();
            h.Manager.StepStartRoutineToCompletionForTests();

            // Even calling RequestEnterVR directly after Running must never trigger a second load
            Assert.That(h.Coordinator.RequestEnterVR(), Is.False);
            Assert.That(h.UI.IsVREntryBusy, Is.True);
            Assert.That(h.Coordinator.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));
        }

        [Test]
        public void Test16_CoordinatorUnsubscribesCleanlyOnDisableDestroy_AndReloadDoesNotDuplicateSubscriptions()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            Assert.That(h.Coordinator.IsSubscribedToSession, Is.True);
            Assert.That(h.Manager.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(2)); // test recorder + coordinator

            // Disable simulates scene unload
            h.Coordinator.InvokeOnDisableForEditModeTests();
            Assert.That(h.Coordinator.IsSubscribedToSession, Is.False);
            Assert.That(h.Manager.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(1)); // only test recorder left
            Assert.That(h.Manager.GetStatusMessageSubscriberCountForEditorTests(), Is.EqualTo(0));
            Assert.That(h.Manager.GetUserErrorSubscriberCountForEditorTests(), Is.EqualTo(0));

            // Repeated Enable/Disable simulates PreFlightScene reload multiple times
            h.Coordinator.InvokeOnEnableForEditModeTests();
            h.Coordinator.InvokeOnEnableForEditModeTests();
            Assert.That(h.Manager.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(2));
            Assert.That(h.Manager.GetStatusMessageSubscriberCountForEditorTests(), Is.EqualTo(1));
            Assert.That(h.Manager.GetUserErrorSubscriberCountForEditorTests(), Is.EqualTo(1));

            h.Coordinator.InvokeOnDestroyForEditModeTests();
            Assert.That(h.Manager.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(1));
        }

        [Test]
        public void Test17_CoordinatorResolvesPrimaryManager_WhenSerializedReferenceIsDuplicateInstance()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);

            var dupGo = new GameObject("Test_Duplicate_XRManager");
            _createdObjects.Add(dupGo);
            var duplicate = dupGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(duplicate);
            duplicate.ConfigureForEditModeTests(
                new FakeXRBackend(h.CallLog),
                persist: false,
                viewerParamService: h.ViewerParams,
                preferenceStore: h.PreferenceStore,
                provenanceStore: h.ProvenanceStore,
                manualCoroutineSteppingForTests: true);

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            duplicate.InvokeAwakeForEditModeTests();
            Assert.That(duplicate.IsDuplicateInstance, Is.True);

            var reloadedCanvas = new GameObject("Test_ReloadedPreFlightCanvas");
            _createdObjects.Add(reloadedCanvas);
            var reloadedCoordinator = reloadedCanvas.AddComponent<OrbitalPreFlightVREntryCoordinator>();
            _createdCoordinators.Add(reloadedCoordinator);

            // Simulate scene reload where serialized xrSessionManager pointed to the newly loaded duplicate.
            h.Coordinator.InvokeOnDestroyForEditModeTests();
            reloadedCoordinator.SetSerializedSessionForEditModeTests(duplicate, h.SceneService);

            Assert.That(reloadedCoordinator.IsSubscribedToSession, Is.True);
            Assert.That(duplicate.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(0));
            Assert.That(h.Manager.GetStateChangedSubscriberCountForEditorTests(), Is.EqualTo(2)); // test recorder + reloadedCoordinator

            Assert.That(reloadedCoordinator.RequestEnterVR(), Is.True);
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.SceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalPreFlightVREntryCoordinator.MainVRScenePath }));
        }

        [Test]
        public void Test18_FirstVrEntryWithNoSavedProfile_UsesGenericFallbackWithoutQrScan_AndReusesSavedNextTime()
        {
            var h = CreateHarness(initialPolicy: null, initialSource: null, deviceParamsExist: false);

            Assert.That(h.PreferenceStore.HasSavedPolicy, Is.False);
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);

            // First VR entry on fresh install
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));

            // Simulate exit & return to PreFlightScene -> second entry reuses saved profile
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ResetCoordinatorStateForEditorTests();
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);

            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(2));
        }

        [Test]
        public void Test19_ExplicitQrSetupViaViewerSetup_RunsQrOnce_ThenSecondAndThirdEntriesReuseCustomQr()
        {
            var h = CreateHarness(initialPolicy: null, initialSource: null, deviceParamsExist: false);

            // User explicitly selects QR setup in Viewer Setup panel & saves
            h.BtnOptionScanQr.onClick.Invoke();
            h.BtnSaveViewer.onClick.Invoke();
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.True);
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(0), "Selecting/saving QR must not init XR yet.");

            // Session 1: scans QR once and saves CustomQR
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineOnceForTests(); // ConfiguringViewer + StartQrScan
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(1));

            // Session 2: return to PreFlight and enter VR again -> no QR scan
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);
            h.ViewerSetup.RefreshFromSavedPreference();
            Assert.That(h.ViewerSetup.SavedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(0));
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(2));

            // Session 3: return again and enter VR -> still no QR scan
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);

            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(0));
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.SceneService.LoadedScenes.Count, Is.EqualTo(3));
        }

        [Test]
        public void Test20_CancelQrPreservesCustomQr_GenericOnceAppliedDoesNotOverwriteNextCustomQr()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.GenericCardboard,
                initialSource: null,
                deviceParamsExist: false);

            // Session 1: Explicit GenericCardboard applies once and settles back to UseSavedProfile
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.GenericCardboard));
            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            // Session 2: User explicitly queues QR reconfiguration, completes it cleanly
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);
            h.BtnOptionScanQr.onClick.Invoke();
            h.BtnSaveViewer.onClick.Invoke();

            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineOnceForTests();
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            h.Manager.StepStartRoutineToCompletionForTests();
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            // Session 3: User opens QR reconfiguration again, but CANCELS -> CustomQR preserved and pending request consumed
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);
            h.BtnOptionScanQr.onClick.Invoke();
            h.BtnSaveViewer.onClick.Invoke();

            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineOnceForTests();
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(2));
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.NewDeviceParamsAvailable = false; // User pressed Back / Cancel
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);

            // Session 4: Ordinary VR entry preserves CustomQR with neither QR scan nor generic overwrite
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            h.Coordinator.ConfigureForEditorTests(h.Manager, h.SceneService, OrbitalPreFlightVREntryCoordinator.MainVRScenePath);
            h.UI.ConfigureForEditModeTests(h.EventSystem, h.BtnEnterVR, h.BtnViewerSetup, h.Coordinator);
            h.BtnEnterVR.onClick.Invoke();
            h.Manager.StepStartRoutineToCompletionForTests();

            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(2));
            Assert.That(h.ViewerParams.SaveGenericCalls, Is.EqualTo(1));
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
        }
    }
}
