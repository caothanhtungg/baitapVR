using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using UnityEngine;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode tests for Prompt 08F4D-C:
    /// <c>InitializeLoader() → Initialized → ConfiguringViewer → Starting (StartSubsystems) → Running</c>,
    /// viewer-policy resolution, QR pause/resume/cancel/SKIP/missing-GMS/timeout handling,
    /// viewer-profile provenance isolation, and safe failure/shutdown recovery.
    /// </summary>
    public sealed class OrbitalViewerConfigIntegrationTests
    {
        private sealed class InMemoryStorage : IOrbitalPreferenceStorage
        {
            public readonly Dictionary<string, int> Ints = new Dictionary<string, int>();
            public int SaveCalls { get; private set; }

            public bool HasKey(string key) => Ints.ContainsKey(key);
            public int GetInt(string key, int defaultValue) => Ints.TryGetValue(key, out int v) ? v : defaultValue;
            public void SetInt(string key, int value) => Ints[key] = value;
            public void DeleteKey(string key) => Ints.Remove(key);
            public void Save() => SaveCalls++;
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
            public int InitYieldFrames { get; set; } = 1;

            public readonly List<string> CallLog;
            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }
            public int RecenterCalls { get; private set; }

            public FakeXRBackend(List<string> sharedCallLog)
            {
                CallLog = sharedCallLog;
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
                HasAnyActiveLoader = false;
                IsInitializationComplete = false;
                IsActiveLoaderCardboard = false;
                ActiveLoaderName = string.Empty;
            }

            public bool HasDeviceParams() => false;
            public bool HasNewDeviceParams() => false;
            public void SaveDeviceParams(string uri) => CallLog.Add("Backend.SaveDeviceParams");
            public void ReloadDeviceParams() => CallLog.Add("Backend.ReloadDeviceParams");
            public void ScanDeviceParams() => CallLog.Add("Backend.ScanDeviceParams");
            public void UpdateScreenParams() { }

            public void Recenter()
            {
                RecenterCalls++;
                CallLog.Add("Recenter");
            }
        }

        private sealed class FakeViewerParamService : IOrbitalCardboardViewerParamService
        {
            public bool DeviceParamsExist { get; set; }
            public bool NewDeviceParamsAvailable { get; set; }
            public bool GenericSaveSucceeds { get; set; } = true;
            public bool ThrowOnGenericSave { get; set; }
            public bool ThrowOnStartQrScan { get; set; }

            public readonly List<string> CallLog;
            public int HasDeviceParamsCalls { get; private set; }
            public int SaveGenericCardboardParamsCalls { get; private set; }
            public int ReloadDeviceParamsCalls { get; private set; }
            public int StartQrScanCalls { get; private set; }
            public int HasNewDeviceParamsCalls { get; private set; }

            public FakeViewerParamService(List<string> sharedCallLog)
            {
                CallLog = sharedCallLog;
            }

            public bool HasDeviceParams()
            {
                HasDeviceParamsCalls++;
                CallLog.Add("HasDeviceParams");
                return DeviceParamsExist;
            }

            public void SaveGenericCardboardParams()
            {
                SaveGenericCardboardParamsCalls++;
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
                ReloadDeviceParamsCalls++;
                CallLog.Add("ReloadDeviceParams");
                NewDeviceParamsAvailable = false;
            }

            public void StartQrScan()
            {
                StartQrScanCalls++;
                CallLog.Add("StartQrScan");
                if (ThrowOnStartQrScan)
                {
                    throw new InvalidOperationException("Simulated QR activity launch error.");
                }
            }

            public bool HasNewDeviceParams()
            {
                HasNewDeviceParamsCalls++;
                return NewDeviceParamsAvailable;
            }
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalXRSessionManager> _createdManagers = new List<OrbitalXRSessionManager>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdManagers.Count - 1; i >= 0; i--)
            {
                if (_createdManagers[i] != null)
                {
                    _createdManagers[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdManagers.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        private sealed class Harness
        {
            public OrbitalXRSessionManager Manager;
            public FakeXRBackend Backend;
            public FakeViewerParamService ViewerParams;
            public InMemoryStorage PrefStorage;
            public InMemoryStorage ProvStorage;
            public OrbitalViewerProfilePreferenceStore PreferenceStore;
            public OrbitalViewerProfileProvenanceStore ProvenanceStore;
            public List<string> CallLog;
            public List<OrbitalXRSessionState> States;
            public List<string> Messages;
            public double FakeTime;
        }

        private Harness CreateHarness(
            OrbitalViewerProfilePolicy? initialPolicy = null,
            OrbitalViewerProfileSource? initialSource = null,
            bool deviceParamsExist = false,
            float launchTimeout = 5f,
            float returnTimeout = 120f)
        {
            var go = new GameObject("Test_ViewerConfig_XRManager");
            _createdObjects.Add(go);

            var manager = go.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(manager);

            var callLog = new List<string>();
            var backend = new FakeXRBackend(callLog);
            var viewerParams = new FakeViewerParamService(callLog) { DeviceParamsExist = deviceParamsExist };
            var prefStorage = new InMemoryStorage();
            var provStorage = new InMemoryStorage();
            var prefStore = new OrbitalViewerProfilePreferenceStore(prefStorage);
            var provStore = new OrbitalViewerProfileProvenanceStore(provStorage);

            if (initialPolicy.HasValue)
            {
                prefStore.SetPolicy(initialPolicy.Value);
            }

            if (initialSource.HasValue)
            {
                provStore.SetSource(initialSource.Value);
            }

            var harness = new Harness
            {
                Manager = manager,
                Backend = backend,
                ViewerParams = viewerParams,
                PrefStorage = prefStorage,
                ProvStorage = provStorage,
                PreferenceStore = prefStore,
                ProvenanceStore = provStore,
                CallLog = callLog,
                States = new List<OrbitalXRSessionState>(),
                Messages = new List<string>(),
                FakeTime = 10.0
            };

            manager.ConfigureForEditModeTests(
                backend,
                persist: false,
                viewerParamService: viewerParams,
                preferenceStore: prefStore,
                provenanceStore: provStore,
                timeProvider: () => harness.FakeTime,
                launchTimeoutSeconds: launchTimeout,
                returnTimeoutSeconds: returnTimeout);

            manager.OnStateChanged += (_, next) => harness.States.Add(next);
            manager.OnStatusMessageChanged += msg => harness.Messages.Add(msg);
            manager.InvokeAwakeForEditModeTests();
            return harness;
        }

        private static void RunToCompletion(IEnumerator routine, int maxSteps = 50)
        {
            int steps = 0;
            while (routine.MoveNext())
            {
                steps++;
                Assert.That(steps, Is.LessThan(maxSteps), "Coroutine exceeded expected step count.");
            }
        }

        [Test]
        public void Test01_ConfiguringViewer_OccursAfterInitializeLoader_AndBeforeStartSubsystems()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            IEnumerator routine = h.Manager.StartSessionRoutine();

            // Step 1: enters Initializing and yields inside InitializeLoader
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));

            RunToCompletion(routine);

            Assert.That(h.States, Is.EqualTo(new[]
            {
                OrbitalXRSessionState.Initializing,
                OrbitalXRSessionState.Initialized,
                OrbitalXRSessionState.ConfiguringViewer,
                OrbitalXRSessionState.Starting,
                OrbitalXRSessionState.Running
            }));

            int idxInit = h.CallLog.IndexOf("InitializeLoader");
            int idxSave = h.CallLog.IndexOf("SaveGenericCardboardParams");
            int idxReload = h.CallLog.IndexOf("ReloadDeviceParams");
            int idxStart = h.CallLog.IndexOf("StartSubsystems");

            Assert.That(idxInit, Is.GreaterThanOrEqualTo(0));
            Assert.That(idxSave, Is.GreaterThan(idxInit), "Viewer config must run AFTER InitializeLoader.");
            Assert.That(idxReload, Is.GreaterThan(idxSave), "Reload must run AFTER SaveGenericCardboardParams.");
            Assert.That(idxStart, Is.GreaterThan(idxReload), "StartSubsystems must run ONLY AFTER viewer config succeeds.");
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test02_StartSubsystems_NotCalled_WhenViewerConfigurationFails_AndShutdownRemainsSafe()
        {
            var h = CreateHarness(OrbitalViewerProfilePolicy.GenericCardboard);
            h.ViewerParams.GenericSaveSucceeds = false;

            LogAssert.Expect(LogType.Error, new Regex("Api\\.HasDeviceParams\\(\\) returned false"));
            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0), "Subsystems must never start on viewer config failure.");
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1), "Owned loader must be deinitialized cleanly on failure.");
            Assert.That(h.Backend.StopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.UnknownOrPreviouslySaved));
            Assert.That(h.Manager.LastUserMessage, Is.EqualTo("Không thể khởi tạo kính VR. Vui lòng thử lại."));

            // Shutdown after configuration failure must be safe and idempotent (no duplicate DeinitializeLoader)
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.Manager.RequestStopSession(), Is.False);
        }

        [Test]
        public void Test03_UseSavedProfile_PreservesExistingParametersAndCustomQrProvenance()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.UseSavedProfile,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);

            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.HasDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0),
                "UseSavedProfile must NEVER overwrite existing custom viewer parameters.");
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.Messages, Has.Member("Đang sử dụng cấu hình kính đã lưu."));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test04_UseSavedProfile_FallsBackToGenericWhenNoParamsExist_AndReportsVietnamese()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: false);

            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
            Assert.That(h.Messages, Has.Some.Contains("cấu hình Cardboard phổ thông"));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test05_GenericCardboard_AppliesExactlyOnce_AndNotSilentWhenReplacingCustomQr()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.GenericCardboard,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);

            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericCardboard));
            Assert.That(h.Messages, Has.Some.Contains("mã QR trước đó"),
                "Replacing a known CustomQR profile with GenericCardboard must not be silent.");
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test06_ScanQrOnVrEntry_SuccessfulQrScan_MarksCustomQr_Reloads_AndStartsSubsystemsOnce()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            bool? qrEventResult = null;
            h.Manager.OnQrScanCompleted += ok => qrEventResult = ok;

            IEnumerator routine = h.Manager.StartSessionRoutine();

            // Step 1: Initializing
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));

            // Step 2: enters ConfiguringViewer, launches QR scan, yields awaiting pause/resume
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.Manager.IsQrScanPending, Is.True);
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));

            // Simulate Android QR Activity pause (must NOT deinit loader or start subsystems)
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));

            // Simulate user scanning a valid QR code and returning to Unity
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);

            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Manager.IsQrScanPending, Is.False);
            Assert.That(qrEventResult, Is.True);
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False,
                "Successful QR scan must consume the one-time QR request.");
            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test07_ScanQrOnVrEntry_QrSkipOnFreshDevice_DoesNotMarkCustomQr()
        {
            // Cardboard 1.36.0 SKIP on a fresh device writes V1 params natively WITHOUT incrementing changed count:
            // hadParamsBefore == false, HasNewDeviceParams() == false, HasDeviceParams() == true.
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            bool? qrEventResult = null;
            h.Manager.OnQrScanCompleted += ok => qrEventResult = ok;

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + StartQrScan

            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;        // Cardboard SKIP wrote V1 defaults natively
            h.ViewerParams.NewDeviceParamsAvailable = false; // Changed count NOT incremented
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);

            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(qrEventResult, Is.False);
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback),
                "QR SKIP must NEVER be misclassified as CustomQR.");
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False,
                "Skipped QR scan must consume the one-time QR request.");
            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test08_ScanQrOnVrEntry_QrCancellationWithExistingProfile_PreservesExistingCustomQr()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);

            bool? qrEventResult = null;
            h.Manager.OnQrScanCompleted += ok => qrEventResult = ok;

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(routine.MoveNext(), Is.True);

            // Simulate Android Back cancellation (no new params, prior params remain)
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.NewDeviceParamsAvailable = false;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);

            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(qrEventResult, Is.False);
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0),
                "Cancelling QR scan must preserve existing profile without overwriting.");
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False,
                "Cancelled QR scan must consume the pending QR request.");
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));

            // Subsequent VR entry must reuse existing CustomQR without reopening QR scanner
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
        }

        [Test]
        public void Test09_ScanQrOnVrEntry_MissingGmsOrDeniedCameraOnFreshDevice_AppliesSafeGenericFallback()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            bool? qrEventResult = null;
            h.Manager.OnQrScanCompleted += ok => qrEventResult = ok;

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(routine.MoveNext(), Is.True);

            // Simulate denied camera permission or missing GMS returning with no device params
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = false;
            h.ViewerParams.NewDeviceParamsAvailable = false;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);

            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(qrEventResult, Is.False);
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(h.Messages, Has.Member("Không thể quét mã QR. Đang chuyển sang cấu hình phổ thông."));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));

            // Next session uses generic fallback without re-triggering QR
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
        }

        [Test]
        public void Test10_ScanQrOnVrEntry_ActivityNeverOpensOrTimesOut_DoesNotStickAndFallsBackSafely()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false,
                launchTimeout: 3f);

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + StartQrScan
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));

            // Advance fake clock past launch timeout without OnApplicationPause ever arriving
            h.FakeTime += 4.0;
            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Manager.IsQrScanPending, Is.False);
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test11_InvalidStoredPolicy_FallsBackSafelyToUseSavedProfile()
        {
            var h = CreateHarness(deviceParamsExist: true);
            h.PrefStorage.SetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, 1);
            h.PrefStorage.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, 999);

            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(h.Messages, Has.Member("Đang sử dụng cấu hình kính đã lưu."));
        }

        [Test]
        public void Test12_DuplicateVrEntryRequests_DuringConfiguringViewer_DoNotStartDuplicateScans()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + StartQrScan
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));

            // Duplicate start/toggle/scan calls must all be rejected cleanly
            Assert.That(h.Manager.RequestStartSession(), Is.False);
            Assert.That(h.Manager.RequestToggleSession(), Is.False);
            Assert.That(h.Manager.RequestQrCodeScan(), Is.False);
            Assert.That(h.Backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));

            // Complete scan cleanly
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            RunToCompletion(routine);

            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test13_UseSavedProfile_ReloadsWhenNewParamsFlagged()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true);
            h.ViewerParams.NewDeviceParamsAvailable = true;

            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
        }

        [Test]
        public void Test14_Recenter_RejectedDuringConfiguringViewer_AllowedOnlyWhenRunning()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: true);

            // Uninitialized
            Assert.That(h.Manager.RequestRecenter(), Is.False);

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(h.Manager.RequestRecenter(), Is.False);

            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.Manager.RequestRecenter(), Is.False,
                "Recenter must be rejected while ConfiguringViewer.");
            Assert.That(h.Backend.RecenterCalls, Is.EqualTo(0));

            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            RunToCompletion(routine);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Manager.RequestRecenter(), Is.True);
            Assert.That(h.Backend.RecenterCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test15_EditingSavedPolicy_DoesNotModifyProfileProvenance_AndInvalidProvenanceFallsBack()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.UseSavedProfile,
                initialSource: OrbitalViewerProfileSource.CustomQR);

            // User changes future policy selection multiple times in Pre-flight
            h.PreferenceStore.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            h.PreferenceStore.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            h.PreferenceStore.ResetToDefault();
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR),
                "Changing or resetting future policy preference must NEVER erase verified viewer provenance.");

            // Corrupted or outdated provenance schema must fall back safely
            h.ProvStorage.SetInt(OrbitalViewerProfileProvenanceStore.SourceKey, 777);
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.UnknownOrPreviouslySaved));

            h.ProvStorage.SetInt(OrbitalViewerProfileProvenanceStore.SourceKey, (int)OrbitalViewerProfileSource.CustomQR);
            h.ProvStorage.SetInt(OrbitalViewerProfileProvenanceStore.SchemaVersionKey, 99);
            Assert.That(h.ProvenanceStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.UnknownOrPreviouslySaved));
        }

        [Test]
        public void Test16_RequestStopSession_DuringPendingQrInConfiguringViewer_DefersUntilResume_ThenDeinitializesWithoutStartingSubsystems()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            IEnumerator routine = h.Manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + StartQrScan
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(h.Manager.IsQrScanPending, Is.True);

            // Phase 2 hardening (08F4-E2A): Never deinitialize Cardboard loader while QR Activity is still pending.
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(h.Manager.IsStopPending, Is.True);
            Assert.That(h.Manager.IsQrScanPending, Is.True);
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(h.Backend.StopSubsystemsCalls, Is.EqualTo(0));

            // Repeated stop request while pending is ignored
            Assert.That(h.Manager.RequestStopSession(), Is.False);

            // QR Activity pause & cancel return: processes provenance/fallback first, then completes deferred stop
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            h.ViewerParams.NewDeviceParamsAvailable = false;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(h.Manager.IsStopPending, Is.False);
            Assert.That(h.Manager.IsQrScanPending, Is.False);
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(h.Backend.StopSubsystemsCalls, Is.EqualTo(0),
                "Subsystems were never started during ConfiguringViewer, so StopSubsystems must not be called.");
            Assert.That(h.Backend.DeinitializeLoaderCalls, Is.EqualTo(1));

            // Stepping the cancelled routine afterwards must exit cleanly without starting subsystems
            RunToCompletion(routine);
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
        }

        [Test]
        public void Test17_ScanQrOnVrEntry_StartQrScanThrows_FallsBackSafelyToGeneric()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);
            h.ViewerParams.ThrowOnStartQrScan = true;

            LogAssert.Expect(LogType.Warning, new Regex("StartQrScan threw exception"));
            RunToCompletion(h.Manager.StartSessionRoutine());

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Manager.IsQrScanPending, Is.False);
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericFallback));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test18_ProvenanceStore_RealPlayerPrefsRoundTrip_AndCleanup()
        {
            try
            {
                var storeA = new OrbitalViewerProfileProvenanceStore();
                storeA.Reset();
                Assert.That(storeA.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.UnknownOrPreviouslySaved));

                storeA.SetSource(OrbitalViewerProfileSource.CustomQR);
                var storeB = new OrbitalViewerProfileProvenanceStore();
                Assert.That(storeB.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

                storeB.SetSource(OrbitalViewerProfileSource.GenericCardboard);
                Assert.That(new OrbitalViewerProfileProvenanceStore().GetSource(),
                    Is.EqualTo(OrbitalViewerProfileSource.GenericCardboard));
            }
            finally
            {
                new OrbitalViewerProfileProvenanceStore().Reset();
            }
        }

        [Test]
        public void Test19_ExplicitQrSetupOnce_SecondAndThirdEntriesReuseCustomQrWithoutRescanning()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            // Session 1: explicit QR setup
            IEnumerator routine1 = h.Manager.StartSessionRoutine();
            Assert.That(routine1.MoveNext(), Is.True);
            Assert.That(routine1.MoveNext(), Is.True);
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));

            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            RunToCompletion(routine1);

            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);

            // Session 2: must reuse CustomQR without launching QR scanner
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            // Session 3: must also reuse CustomQR without launching QR scanner
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.Manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(0));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(h.Backend.StartSubsystemsCalls, Is.EqualTo(3));
        }

        [Test]
        public void Test20_ExplicitReconfiguration_CanLaunchQrScanAgainOnce_AndThenStopsReopening()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.UseSavedProfile,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);

            // Session 1: ordinary entry uses saved CustomQR without QR
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(0));
            Assert.That(h.Manager.RequestStopSession(), Is.True);

            // User explicitly reconfigures via one-time QR request
            h.PreferenceStore.RequestOneTimeQrSetup();
            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.True);

            IEnumerator reconfigRoutine = h.Manager.StartSessionRoutine();
            Assert.That(reconfigRoutine.MoveNext(), Is.True);
            Assert.That(reconfigRoutine.MoveNext(), Is.True);
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));

            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.ViewerParams.DeviceParamsExist = true;
            h.ViewerParams.NewDeviceParamsAvailable = true;
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            RunToCompletion(reconfigRoutine);

            Assert.That(h.PreferenceStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            // Subsequent session does not scan again
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.StartQrScanCalls, Is.EqualTo(1));
        }

        [Test]
        public void Test21_GenericCardboard_AppliesOnce_AndSubsequentEntriesReuseWithoutOverwritingFutureCustomQr()
        {
            var h = CreateHarness(
                initialPolicy: OrbitalViewerProfilePolicy.GenericCardboard,
                deviceParamsExist: false);

            // Explicit generic request saves once and consumes policy back to UseSavedProfile
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.GenericCardboard));
            Assert.That(h.PreferenceStore.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            // Next session reuses without calling SaveGenericCardboardParams again
            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));

            // If user later acquires a CustomQR via in-VR Gear scan, next ordinary session preserves CustomQR
            h.ViewerParams.NewDeviceParamsAvailable = true;
            Assert.That(h.Manager.RequestQrCodeScan(), Is.True);
            h.Manager.InvokeOnApplicationPauseForEditModeTests(true);
            h.Manager.InvokeOnApplicationPauseForEditModeTests(false);
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));

            Assert.That(h.Manager.RequestStopSession(), Is.True);
            RunToCompletion(h.Manager.StartSessionRoutine());
            Assert.That(h.ViewerParams.SaveGenericCardboardParamsCalls, Is.EqualTo(1));
            Assert.That(h.Manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
        }
    }
}
