using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using UnityEngine;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Deterministic EditMode tests for <see cref="OrbitalXRSessionManager"/> using an injectable
    /// <see cref="IOrbitalCardboardXRBackend"/> fake (no real Android XR hardware assumed).
    /// </summary>
    public sealed class OrbitalXRSessionManagerTests
    {
        private sealed class FakeCardboardXRBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;

            public bool InitShouldSucceed { get; set; } = true;
            public bool InitReturnsCardboardLoader { get; set; } = true;
            public string InitLoaderName { get; set; } = "Google.XR.Cardboard.XRLoader";
            public int InitYieldFrames { get; set; } = 1;
            public bool AcquireLoaderBeforeFinalInitYield { get; set; }
            public bool DeinitializeLoaderShouldThrow { get; set; }

            public bool DeviceParamsExist { get; set; } = true;
            public bool NewDeviceParamsAvailable { get; set; }
            public bool IsGearButtonPressed { get; set; }
            public bool IsCloseButtonPressed { get; set; }

            public readonly List<string> CallOrder = new List<string>();
            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int DirectStopSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }
            public int SaveDeviceParamsCalls { get; private set; }
            public string LastSavedUri { get; private set; } = string.Empty;
            public int ScanDeviceParamsCalls { get; private set; }
            public int ReloadDeviceParamsCalls { get; private set; }
            public int UpdateScreenParamsCalls { get; private set; }
            public int RecenterCalls { get; private set; }

            public IEnumerator InitializeLoader()
            {
                InitializeLoaderCalls++;
                CallOrder.Add("InitializeLoader");

                for (int i = 0; i < InitYieldFrames; i++)
                {
                    if (AcquireLoaderBeforeFinalInitYield && InitShouldSucceed && i == 0)
                    {
                        IsInitializationComplete = true;
                        HasAnyActiveLoader = true;
                        IsActiveLoaderCardboard = InitReturnsCardboardLoader;
                        ActiveLoaderName = InitLoaderName;
                    }

                    yield return null;
                }

                if (InitShouldSucceed)
                {
                    IsInitializationComplete = true;
                    HasAnyActiveLoader = true;
                    IsActiveLoaderCardboard = InitReturnsCardboardLoader;
                    ActiveLoaderName = InitLoaderName;
                }
                else
                {
                    IsInitializationComplete = false;
                    HasAnyActiveLoader = false;
                    IsActiveLoaderCardboard = false;
                    ActiveLoaderName = string.Empty;
                }
            }

            public void StartSubsystems()
            {
                StartSubsystemsCalls++;
                CallOrder.Add("StartSubsystems");
            }

            public void StopSubsystems()
            {
                DirectStopSubsystemsCalls++;
                if (!IsInitializationComplete)
                {
                    return;
                }

                StopSubsystemsInternal();
            }

            private void StopSubsystemsInternal()
            {
                StopSubsystemsCalls++;
                CallOrder.Add("StopSubsystems");
            }

            public void DeinitializeLoader()
            {
                if (!IsInitializationComplete && !HasAnyActiveLoader)
                {
                    return;
                }

                // Reflect Unity XRManagerSettings.DeinitializeLoader() (4.6.1), which invokes
                // StopSubsystems() internally once before calling activeLoader.Deinitialize().
                if (IsInitializationComplete)
                {
                    StopSubsystemsInternal();
                }

                DeinitializeLoaderCalls++;
                CallOrder.Add("DeinitializeLoader");
                if (DeinitializeLoaderShouldThrow)
                {
                    throw new System.InvalidOperationException("Simulated DeinitializeLoader exception.");
                }

                HasAnyActiveLoader = false;
                IsInitializationComplete = false;
                IsActiveLoaderCardboard = false;
                ActiveLoaderName = string.Empty;
            }

            public bool HasDeviceParams() => DeviceParamsExist;

            public bool HasNewDeviceParams() => NewDeviceParamsAvailable;

            public void SaveDeviceParams(string uri)
            {
                SaveDeviceParamsCalls++;
                LastSavedUri = uri ?? string.Empty;
                CallOrder.Add("SaveDeviceParams");
                DeviceParamsExist = true;
            }

            public void ReloadDeviceParams()
            {
                ReloadDeviceParamsCalls++;
                CallOrder.Add("ReloadDeviceParams");
                NewDeviceParamsAvailable = false;
            }

            public void ScanDeviceParams()
            {
                ScanDeviceParamsCalls++;
                CallOrder.Add("ScanDeviceParams");
            }

            public void UpdateScreenParams()
            {
                UpdateScreenParamsCalls++;
            }

            public void Recenter()
            {
                RecenterCalls++;
                CallOrder.Add("Recenter");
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
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        private sealed class InMemoryPreferenceStorage : IOrbitalPreferenceStorage
        {
            private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();
            public bool HasKey(string key) => _ints.ContainsKey(key);
            public int GetInt(string key, int defaultValue) => _ints.TryGetValue(key, out int v) ? v : defaultValue;
            public void SetInt(string key, int value) => _ints[key] = value;
            public void DeleteKey(string key) => _ints.Remove(key);
            public void Save() { }
        }

        private (OrbitalXRSessionManager manager, FakeCardboardXRBackend backend) CreateManager(
            FakeCardboardXRBackend customBackend = null)
        {
            var go = new GameObject("Test_OrbitalXRSessionManager");
            _createdObjects.Add(go);

            var manager = go.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(manager);

            var backend = customBackend ?? new FakeCardboardXRBackend();
            var prefStorage = new InMemoryPreferenceStorage();
            var provStorage = new InMemoryPreferenceStorage();
            manager.ConfigureForEditModeTests(
                backend,
                persist: false,
                preferenceStore: new OrbitalViewerProfilePreferenceStore(prefStorage),
                provenanceStore: new OrbitalViewerProfileProvenanceStore(provStorage));
            manager.InvokeAwakeForEditModeTests();
            return (manager, backend);
        }

        private static void RunCoroutineToCompletion(IEnumerator routine)
        {
            Assert.That(routine, Is.Not.Null);
            int safety = 0;
            while (routine.MoveNext())
            {
                safety++;
                Assert.That(safety, Is.LessThan(100), "Coroutine exceeded step limit.");
            }
        }

        [Test]
        public void InitialState_IsUninitialized_AndNoAutomaticInitializationOccurs()
        {
            var (manager, backend) = CreateManager();

            manager.InvokeUpdateForEditModeTests();
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsRunning, Is.False);
            Assert.That(manager.IsInitialized, Is.False);
            Assert.That(manager.IsOwnedSessionActive, Is.False);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(0));
        }

        [Test]
        public void ExplicitStart_InitializesOnce_AndStartsSubsystemsOnlyAfterLoaderSuccess()
        {
            var (manager, backend) = CreateManager();
            var states = new List<OrbitalXRSessionState>();
            var activeNotifications = new List<bool>();

            manager.OnStateChanged += (_, next) => states.Add(next);
            manager.OnCardboardStateChanged += active => activeNotifications.Add(active);

            IEnumerator routine = manager.StartSessionRoutine();

            // First step enters Initializing and yields inside InitializeLoader
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0),
                "Subsystems must NOT start before InitializeLoader completes.");

            // Complete remaining steps
            RunCoroutineToCompletion(routine);

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(manager.IsRunning, Is.True);
            Assert.That(manager.IsOwnedSessionActive, Is.True);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(1));
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(0),
                "Starting XR must NEVER automatically trigger QR scanning.");
            Assert.That(backend.CallOrder, Is.EqualTo(new[] { "InitializeLoader", "StartSubsystems" }));
            Assert.That(states, Is.EqualTo(new[]
            {
                OrbitalXRSessionState.Initializing,
                OrbitalXRSessionState.Initialized,
                OrbitalXRSessionState.ConfiguringViewer,
                OrbitalXRSessionState.Starting,
                OrbitalXRSessionState.Running
            }));
            Assert.That(activeNotifications, Is.EqualTo(new[] { true }));
        }

        [Test]
        public void RepeatedStartRequests_DuringInitializingOrRunning_DoNotInitializeTwice()
        {
            var (manager, backend) = CreateManager();
            IEnumerator routine = manager.StartSessionRoutine();

            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));

            // Repeated request while Initializing must be rejected
            Assert.That(manager.RequestStartSession(), Is.False);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1));

            RunCoroutineToCompletion(routine);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));

            // Repeated request while Running must be rejected
            Assert.That(manager.RequestStartSession(), Is.False);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void FailedInitialization_EntersSafeFailedState_AndDoesNotStartSubsystems()
        {
            var backend = new FakeCardboardXRBackend { InitShouldSucceed = false };
            var (manager, _) = CreateManager(backend);
            string receivedUserError = null;
            manager.OnUserError += msg => receivedUserError = msg;

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("InitializeLoader completed without an active loader"));
            RunCoroutineToCompletion(manager.StartSessionRoutine());

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(manager.IsRunning, Is.False);
            Assert.That(manager.IsOwnedSessionActive, Is.False);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(receivedUserError, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void UnexpectedNonCardboardLoader_CleansUpAndEntersFailedState()
        {
            var backend = new FakeCardboardXRBackend
            {
                InitShouldSucceed = true,
                InitReturnsCardboardLoader = false,
                InitLoaderName = "UnityEngine.XR.OpenXR.OpenXRLoader"
            };
            var (manager, _) = CreateManager(backend);

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("is not Google.XR.Cardboard.XRLoader"));
            RunCoroutineToCompletion(manager.StartSessionRoutine());

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(manager.IsRunning, Is.False);
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
        }

        [Test]
        public void Shutdown_StopsSubsystemsBeforeDeinitializingLoader_AndIsIdempotent()
        {
            var (manager, backend) = CreateManager();
            RunCoroutineToCompletion(manager.StartSessionRoutine());
            backend.CallOrder.Clear();

            var states = new List<OrbitalXRSessionState>();
            manager.OnStateChanged += (_, next) => states.Add(next);

            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsRunning, Is.False);
            Assert.That(manager.IsOwnedSessionActive, Is.False);
            Assert.That(backend.CallOrder, Is.EqualTo(new[] { "StopSubsystems", "DeinitializeLoader" }));
            Assert.That(states, Is.EqualTo(new[]
            {
                OrbitalXRSessionState.Stopping,
                OrbitalXRSessionState.Uninitialized
            }));

            // Repeated shutdown requests are safe no-ops
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(1));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
        }

        [Test]
        public void QrScanning_NeverAutoInvoked_RejectedWhenStopped_AndHandlesResumeReturn()
        {
            var (manager, backend) = CreateManager();

            // Rejected when Uninitialized, never triggers XR init
            Assert.That(manager.RequestQrCodeScan(), Is.False);
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(0));
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(0));

            // Start session — still zero automatic QR scans
            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(0));

            // Explicit QR scan while Running succeeds
            bool? qrCompletedHasNewParams = null;
            manager.OnQrScanCompleted += hasNew => qrCompletedHasNewParams = hasNew;

            Assert.That(manager.RequestQrCodeScan(), Is.True);
            Assert.That(manager.IsQrScanPending, Is.True);
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(1));

            // Duplicate scan request while pending is ignored
            Assert.That(manager.RequestQrCodeScan(), Is.False);
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(1));

            // Simulate user cancelling/skipping QR scan (returns without new params)
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            backend.NewDeviceParamsAvailable = false;
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(manager.IsQrScanPending, Is.False);
            Assert.That(qrCompletedHasNewParams, Is.False);
            Assert.That(backend.InitializeLoaderCalls, Is.EqualTo(1), "Resume must never re-initialize XR.");

            // Simulate second explicit QR scan succeeding
            Assert.That(manager.RequestQrCodeScan(), Is.True);
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            backend.NewDeviceParamsAvailable = true;
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(manager.IsQrScanPending, Is.False);
            Assert.That(qrCompletedHasNewParams, Is.True);
            Assert.That(backend.ReloadDeviceParamsCalls, Is.EqualTo(1));
        }

        [Test]
        public void Recenter_RejectedWhenNotRunning_AllowedOnlyWhenRunning()
        {
            var (manager, backend) = CreateManager();

            // Uninitialized
            Assert.That(manager.RequestRecenter(), Is.False);
            Assert.That(backend.RecenterCalls, Is.EqualTo(0));

            // Initializing
            IEnumerator routine = manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(manager.RequestRecenter(), Is.False);
            Assert.That(backend.RecenterCalls, Is.EqualTo(0));

            // Running
            RunCoroutineToCompletion(routine);
            Assert.That(manager.RequestRecenter(), Is.True);
            Assert.That(backend.RecenterCalls, Is.EqualTo(1));

            // After shutdown
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.RequestRecenter(), Is.False);
            Assert.That(backend.RecenterCalls, Is.EqualTo(1));
        }

        [Test]
        public void ApplicationQuitAndDestroy_CleansUpOwnedSessionOnce_AndClearsEventSubscribers()
        {
            var (manager, backend) = CreateManager();
            int stateEvents = 0;
            manager.OnStateChanged += (_, _) => stateEvents++;
            manager.OnCardboardStateChanged += _ => { };

            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(manager.GetStateChangedSubscriberCountForTests(), Is.EqualTo(1));
            Assert.That(manager.GetCardboardStateSubscriberCountForTests(), Is.EqualTo(1));

            manager.InvokeOnApplicationQuitForEditModeTests();
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(1));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));

            // Subsequent OnDestroy must NOT deinitialize a second time and must clear stale subscribers
            manager.InvokeOnDestroyForEditModeTests();
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(1));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(manager.GetStateChangedSubscriberCountForTests(), Is.EqualTo(0));
            Assert.That(manager.GetCardboardStateSubscriberCountForTests(), Is.EqualTo(0));
            Assert.That(stateEvents, Is.GreaterThan(0));
        }

        [Test]
        public void DuplicateInstance_DoesNotTouchPrimaryManagersOwnedSession()
        {
            var (primary, primaryBackend) = CreateManager();
            RunCoroutineToCompletion(primary.StartSessionRoutine());

            var dupGo = new GameObject("Test_Duplicate_OrbitalXRSessionManager");
            _createdObjects.Add(dupGo);
            var duplicate = dupGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(duplicate);
            duplicate.ConfigureForEditModeTests(primaryBackend, persist: false);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Duplicate instance detected"));
            duplicate.InvokeAwakeForEditModeTests();
            duplicate.InvokeOnDestroyForEditModeTests();

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primary));
            Assert.That(primary.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(primaryBackend.StopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(primaryBackend.DeinitializeLoaderCalls, Is.EqualTo(0));
        }

        // ---------------- Phase 6 Hardening Tests (Prompt 08F4-E2A) ----------------

        private sealed class CapturingClient : IOrbitalXRSessionClient
        {
            public string ClientName => nameof(CapturingClient);
            public readonly List<bool> States = new List<bool>();
            public readonly List<bool> ProcessingFlagsObserved = new List<bool>();
            public readonly List<OrbitalXRSessionState> ManagerStatesObserved = new List<OrbitalXRSessionState>();
            private readonly OrbitalXRSessionManager _manager;

            public CapturingClient(OrbitalXRSessionManager manager)
            {
                _manager = manager;
            }

            public void OnXRSessionRunningStateChanged(bool isRunning)
            {
                States.Add(isRunning);
                ProcessingFlagsObserved.Add(_manager.IsProcessingLifecycle);
                ManagerStatesObserved.Add(_manager.State);
            }
        }

        private (OrbitalXRSessionManager manager, FakeCardboardXRBackend backend, OrbitalViewerProfilePreferenceStore prefStore, OrbitalViewerProfileProvenanceStore provStore, InMemoryPreferenceStorage prefStorage) CreateConfiguredManager(
            OrbitalViewerProfilePolicy policy = OrbitalViewerProfilePolicy.UseSavedProfile,
            OrbitalViewerProfileSource? initialSource = null,
            bool deviceParamsExist = true,
            FakeCardboardXRBackend customBackend = null,
            System.Func<double> timeProvider = null,
            bool manualStepping = false)
        {
            var go = new GameObject("Test_Hardened_OrbitalXRSessionManager");
            _createdObjects.Add(go);

            var manager = go.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(manager);

            var backend = customBackend ?? new FakeCardboardXRBackend { DeviceParamsExist = deviceParamsExist };
            backend.DeviceParamsExist = deviceParamsExist;
            var prefStorage = new InMemoryPreferenceStorage();
            var provStorage = new InMemoryPreferenceStorage();
            var prefStore = new OrbitalViewerProfilePreferenceStore(prefStorage);
            var provStore = new OrbitalViewerProfileProvenanceStore(provStorage);
            prefStore.SetPolicy(policy);
            if (initialSource.HasValue)
            {
                provStore.SetSource(initialSource.Value);
            }

            manager.ConfigureForEditModeTests(
                backend,
                persist: false,
                preferenceStore: prefStore,
                provenanceStore: provStore,
                timeProvider: timeProvider,
                manualCoroutineSteppingForTests: manualStepping);
            manager.InvokeAwakeForEditModeTests();
            return (manager, backend, prefStore, provStore, prefStorage);
        }

        [Test]
        public void QrDeferredStop_RequestedDuringPendingQr_DefersDeinitUntilResume_AndBlocksDuplicateStops()
        {
            var (manager, backend, prefStore, _, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            IEnumerator routine = manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + ScanDeviceParams
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(manager.IsQrScanPending, Is.True);

            // First stop request must defer DeinitializeLoader while QR Activity is pending
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(manager.IsStopPending, Is.True);
            Assert.That(manager.IsQrScanPending, Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));

            // Repeated stop requests while deferred stop is pending must be ignored cleanly
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(manager.RequestToggleSession(), Is.False);

            // Pausing into QR Activity must still NOT deinitialize loader
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // Stepping old coroutine while waiting must not start subsystems
            Assert.That(routine.MoveNext(), Is.True);
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(prefStore.HasPendingQrSetupRequest, Is.True);
        }

        [Test]
        public void QrDeferredStop_OnQrSuccess_SavesCustomQrFirst_ThenHonorsStopWithoutStartingSubsystems()
        {
            var (manager, backend, prefStore, provStore, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            bool? qrCompleted = null;
            manager.OnQrScanCompleted += ok => qrCompleted = ok;

            IEnumerator routine = manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + ScanDeviceParams

            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // User scans valid QR and returns to Unity
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            backend.DeviceParamsExist = true;
            backend.NewDeviceParamsAvailable = true;
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(qrCompleted, Is.True, "CustomQR scan result must be processed BEFORE honoring stop.");
            Assert.That(backend.ReloadDeviceParamsCalls, Is.EqualTo(1));
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(prefStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(manager.IsStopPending, Is.False);
            Assert.That(manager.IsQrScanPending, Is.False);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0),
                "XR subsystems must NEVER start when a stop request is pending.");

            // Stepping original routine afterwards is a safe no-op
            RunCoroutineToCompletion(routine);
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));

            // Subsequent VR entry reuses the newly saved CustomQR profile cleanly
            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(manager.CurrentViewerProfileSource, Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(backend.ScanDeviceParamsCalls, Is.EqualTo(1));
        }

        [Test]
        public void QrDeferredStop_OnQrCancellationAndRunningGearQr_PreservesProfile_AndHonorsStop()
        {
            // Part A: Cancelling during ConfiguringViewer QR with existing CustomQR
            var (manager, backend, prefStore, provStore, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                initialSource: OrbitalViewerProfileSource.CustomQR,
                deviceParamsExist: true);

            bool? qrCompleted = null;
            manager.OnQrScanCompleted += ok => qrCompleted = ok;

            IEnumerator routine = manager.StartSessionRoutine();
            Assert.That(routine.MoveNext(), Is.True); // Initializing
            Assert.That(routine.MoveNext(), Is.True); // ConfiguringViewer + Scan

            Assert.That(manager.RequestStopSession(), Is.True);
            manager.InvokeOnApplicationPauseForEditModeTests(true);
            backend.NewDeviceParamsAvailable = false; // User pressed Back / cancelled
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(qrCompleted, Is.False);
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(prefStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));

            // Part B: Stopping while in-VR Gear button QR is pending, followed by QR success on unexpected resume-without-pause
            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));

            Assert.That(manager.RequestQrCodeScan(), Is.True);
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(manager.IsStopPending, Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));

            // Simulate unexpected resume-without-pause with newly saved QR params
            backend.NewDeviceParamsAvailable = true;
            manager.InvokeOnApplicationPauseForEditModeTests(false);

            Assert.That(qrCompleted, Is.True);
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsStopPending, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(2));
        }

        [Test]
        public void RunningQrDeferredStop_WhenActivityNeverOpens_CompletesSafeShutdownAtLaunchTimeout()
        {
            double fakeTime = 10.0;
            var (manager, backend, _, _, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true,
                timeProvider: () => fakeTime);
            manager.ConfigureForEditModeTests(backend, persist: false, timeProvider: () => fakeTime, launchTimeoutSeconds: 2f);

            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(manager.RequestQrCodeScan(), Is.True);
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            fakeTime += 2.5;
            manager.InvokeUpdateForEditModeTests();

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsStopPending, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
        }

        [Test]
        public void InitializeLoaderCancellation_BeforeAndAfterLoaderAcquired_CleansUpAndAllowsNewSession()
        {
            // Case A: Stop requested while InitializeLoader yields BEFORE loader is acquired
            var backendA = new FakeCardboardXRBackend { InitYieldFrames = 2, InitShouldSucceed = true };
            var (mgrA, _, _, _, _) = CreateConfiguredManager(customBackend: backendA);

            IEnumerator rA = mgrA.StartSessionRoutine();
            Assert.That(rA.MoveNext(), Is.True); // Initializing (yield 1/2, loader not acquired)
            Assert.That(backendA.HasAnyActiveLoader, Is.False);

            Assert.That(mgrA.RequestStopSession(), Is.True);
            Assert.That(mgrA.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backendA.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(mgrA.IsSafeToRetryStart, Is.True);

            // Even if cancelled coroutine completes late and acquires a loader while no newer session owns backend, it cleans up safely
            RunCoroutineToCompletion(rA);
            Assert.That(backendA.HasAnyActiveLoader, Is.False);
            Assert.That(backendA.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(mgrA.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(mgrA.IsSafeToRetryStart, Is.True);

            // A new session starts cleanly afterwards
            RunCoroutineToCompletion(mgrA.StartSessionRoutine());
            Assert.That(mgrA.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backendA.StartSubsystemsCalls, Is.EqualTo(1));
            TearDown();

            // Case B: Loader ALREADY acquired inside InitializeLoader before final yield when cancellation arrives
            var backendB = new FakeCardboardXRBackend
            {
                InitYieldFrames = 2,
                AcquireLoaderBeforeFinalInitYield = true
            };
            var (mgrB, _, _, _, _) = CreateConfiguredManager(customBackend: backendB);

            IEnumerator rB = mgrB.StartSessionRoutine();
            Assert.That(rB.MoveNext(), Is.True); // step 1 sets HasAnyActiveLoader = true and yields
            Assert.That(mgrB.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(backendB.HasAnyActiveLoader, Is.True);
            Assert.That(mgrB.IsOwnedSessionActive, Is.True, "Loader ownership must be tracked as soon as acquired.");

            Assert.That(mgrB.RequestStopSession(), Is.True);
            Assert.That(mgrB.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backendB.HasAnyActiveLoader, Is.False, "ActiveLoader must not be orphaned after cancelled init.");
            Assert.That(backendB.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(mgrB.IsSafeToRetryStart, Is.True);

            RunCoroutineToCompletion(rB);
            Assert.That(backendB.StartSubsystemsCalls, Is.EqualTo(0));

            // New session must succeed without stale unrecoverable-error lockout
            RunCoroutineToCompletion(mgrB.StartSessionRoutine());
            Assert.That(mgrB.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backendB.StartSubsystemsCalls, Is.EqualTo(1));
        }

        [Test]
        public void InitializationFailure_WithoutLoaderOwnership_NeverDeinitializesExternalOrFailedLoader()
        {
            // Genuine init failure (never acquired loader)
            var failedBackend = new FakeCardboardXRBackend { InitShouldSucceed = false };
            var (mgrFail, _, _, _, _) = CreateConfiguredManager(customBackend: failedBackend);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("InitializeLoader completed without an active loader"));
            RunCoroutineToCompletion(mgrFail.StartSessionRoutine());

            Assert.That(mgrFail.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(mgrFail.IsOwnedSessionActive, Is.False);
            Assert.That(failedBackend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(mgrFail.RequestStopSession(), Is.True);
            Assert.That(mgrFail.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(failedBackend.DeinitializeLoaderCalls, Is.EqualTo(0));
            TearDown();

            // External pre-existing loader must NEVER be deinitialized
            var externalBackend = new FakeCardboardXRBackend
            {
                HasAnyActiveLoader = true,
                IsInitializationComplete = true,
                IsActiveLoaderCardboard = false,
                ActiveLoaderName = "External.XRLoader"
            };
            var (mgrExt, _, _, _, _) = CreateConfiguredManager(customBackend: externalBackend);
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("another active loader already exists"));
            RunCoroutineToCompletion(mgrExt.StartSessionRoutine());

            Assert.That(mgrExt.State, Is.EqualTo(OrbitalXRSessionState.Failed));
            Assert.That(externalBackend.HasAnyActiveLoader, Is.True);
            Assert.That(externalBackend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(mgrExt.RequestStopSession(), Is.True);
            Assert.That(externalBackend.HasAnyActiveLoader, Is.True);
            Assert.That(externalBackend.DeinitializeLoaderCalls, Is.EqualTo(0));
        }

        [Test]
        public void StopStatesAndCleanup_UninitializedInitializedAndRunning_NeverCallStopSubsystemsRedundantly()
        {
            var (manager, backend, _, _, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true);

            // 1. Stop when already Uninitialized -> false, 0 calls
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // 2. Stop when Initialized/Initializing-owned (before StartSubsystems runs)
            backend.InitYieldFrames = 2;
            backend.AcquireLoaderBeforeFinalInitYield = true;
            IEnumerator initOwnedRoutine = manager.StartSessionRoutine();
            Assert.That(initOwnedRoutine.MoveNext(), Is.True);
            Assert.That(manager.IsOwnedSessionActive, Is.True);
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.DirectStopSubsystemsCalls, Is.EqualTo(0),
                "StopSubsystems must NOT be called explicitly before DeinitializeLoader.");
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));

            // 3. Stop when Running -> DeinitializeLoader runs once, causing exactly 1 internal StopSubsystems (NOT 2!)
            backend.InitYieldFrames = 1;
            backend.AcquireLoaderBeforeFinalInitYield = false;
            RunCoroutineToCompletion(manager.StartSessionRoutine());
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));

            backend.CallOrder.Clear();
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.CallOrder, Is.EqualTo(new[] { "StopSubsystems", "DeinitializeLoader" }));
            Assert.That(backend.DirectStopSubsystemsCalls, Is.EqualTo(0),
                "Authoritative cleanup must rely on DeinitializeLoader() instead of calling StopSubsystems() redundantly.");
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(2),
                "1 from Initialized abort + 1 internal from Running DeinitializeLoader() (never 2 per Running stop).");
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(2));

            // Repeated stop requests are idempotent no-ops
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(manager.RequestStopSession(), Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(2));
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(2));
        }

        [Test]
        public void LifecycleEvents_DeliveredAfterFlagsRestored_AndSupportReEntrantStartRequest()
        {
            var (manager, backend, _, _, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true,
                manualStepping: true);

            var client = new CapturingClient(manager);
            manager.RegisterClient(client);

            var observedTransitions = new List<OrbitalXRSessionState>();
            bool processingFlagOnUninitialized = true;
            bool safeToRetryOnUninitialized = false;
            bool reentrantStartAccepted = false;
            bool restartTriggeredOnce = false;

            manager.OnStateChanged += (_, next) =>
            {
                observedTransitions.Add(next);
                if (next == OrbitalXRSessionState.Uninitialized)
                {
                    processingFlagOnUninitialized = manager.IsProcessingLifecycle;
                    safeToRetryOnUninitialized = manager.IsSafeToRetryStart;

                    if (!restartTriggeredOnce)
                    {
                        restartTriggeredOnce = true;
                        reentrantStartAccepted = manager.RequestStartSession();
                    }
                }
            };

            Assert.That(manager.RequestStartSession(), Is.True);
            manager.StepStartRoutineToCompletionForTests();
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));

            // Stop triggers Uninitialized callback, which immediately restarts Session 2 synchronously!
            Assert.That(manager.RequestStopSession(), Is.True);

            Assert.That(processingFlagOnUninitialized, Is.False);
            Assert.That(safeToRetryOnUninitialized, Is.True);
            Assert.That(reentrantStartAccepted, Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));

            manager.StepStartRoutineToCompletionForTests();
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(observedTransitions, Is.EqualTo(new[]
            {
                OrbitalXRSessionState.Initializing,
                OrbitalXRSessionState.Initialized,
                OrbitalXRSessionState.ConfiguringViewer,
                OrbitalXRSessionState.Starting,
                OrbitalXRSessionState.Running,
                OrbitalXRSessionState.Stopping,
                OrbitalXRSessionState.Uninitialized,
                OrbitalXRSessionState.Initializing,
                OrbitalXRSessionState.Initialized,
                OrbitalXRSessionState.ConfiguringViewer,
                OrbitalXRSessionState.Starting,
                OrbitalXRSessionState.Running
            }));
            Assert.That(client.States, Is.EqualTo(new[] { false, true, false, true }));
            Assert.That(client.ProcessingFlagsObserved, Has.All.False);
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(2));
        }

        [Test]
        public void StaleCoroutine_CannotModifyOrStopNewerSession()
        {
            var (manager, backend, _, provStore, _) = CreateConfiguredManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true);
            backend.InitYieldFrames = 2;

            // Start Session 1 manually and cancel it while Initializing
            IEnumerator staleRoutine1 = manager.StartSessionRoutine();
            Assert.That(staleRoutine1.MoveNext(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));

            // Immediately start Session 2
            IEnumerator routine2 = manager.StartSessionRoutine();
            Assert.That(routine2.MoveNext(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));

            // Step stale routine1 while Session 2 is active -> must have zero effect on Session 2!
            RunCoroutineToCompletion(staleRoutine1);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // Complete Session 2 cleanly
            RunCoroutineToCompletion(routine2);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(1));

            // Step stale routine1 yet again while Running -> zero effect on Running session
            RunCoroutineToCompletion(staleRoutine1);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.UnknownOrPreviouslySaved));
        }
    }
}
