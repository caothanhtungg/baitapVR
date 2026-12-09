#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using UnityEngine;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.PlayMode
{
    /// <summary>
    /// Real Unity PlayMode coroutine and MonoBehaviour lifecycle regression tests
    /// for <see cref="OrbitalXRSessionManager"/> (Prompt 08F4-E2A).
    /// Runs without modifying scenes, build settings, or Android hardware state.
    /// </summary>
    public sealed class OrbitalXRSessionPlayModeTests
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

        private sealed class PackageAccuratePlayModeBackend : IOrbitalCardboardXRBackend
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
            public int InitYieldFrames { get; set; } = 2;
            public bool AcquireLoaderBeforeFinalInitYield { get; set; }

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
                    if (AcquireLoaderBeforeFinalInitYield && InitShouldSucceed && i == 0)
                    {
                        IsInitializationComplete = true;
                        HasAnyActiveLoader = true;
                        IsActiveLoaderCardboard = true;
                        ActiveLoaderName = "Google.XR.Cardboard.XRLoader";
                    }

                    yield return null;
                }

                if (InitShouldSucceed)
                {
                    IsInitializationComplete = true;
                    HasAnyActiveLoader = true;
                    IsActiveLoaderCardboard = true;
                    ActiveLoaderName = "Google.XR.Cardboard.XRLoader";
                }
                else
                {
                    IsInitializationComplete = false;
                    HasAnyActiveLoader = false;
                    IsActiveLoaderCardboard = false;
                    ActiveLoaderName = string.Empty;
                }
            }

            public void StartSubsystems() => StartSubsystemsCalls++;

            public void StopSubsystems()
            {
                DirectStopSubsystemsCalls++;
                if (!IsInitializationComplete)
                {
                    return;
                }

                StopSubsystemsCalls++;
            }

            public void DeinitializeLoader()
            {
                if (!IsInitializationComplete && !HasAnyActiveLoader)
                {
                    return;
                }

                if (IsInitializationComplete)
                {
                    StopSubsystemsCalls++;
                }

                DeinitializeLoaderCalls++;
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

        private sealed class FakePlayModeViewerParams : IOrbitalCardboardViewerParamService
        {
            public bool DeviceParamsExist { get; set; }
            public bool NewDeviceParamsAvailable { get; set; }
            public int StartQrScanCalls { get; private set; }
            public int ReloadCalls { get; private set; }
            public int SaveGenericCalls { get; private set; }

            public bool HasDeviceParams() => DeviceParamsExist;

            public void SaveGenericCardboardParams()
            {
                SaveGenericCalls++;
                DeviceParamsExist = true;
            }

            public void ReloadDeviceParams()
            {
                ReloadCalls++;
                NewDeviceParamsAvailable = false;
            }

            public void StartQrScan() => StartQrScanCalls++;

            public bool HasNewDeviceParams() => NewDeviceParamsAvailable;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    var mgr = _createdObjects[i].GetComponent<OrbitalXRSessionManager>();
                    if (mgr != null && !mgr.IsDuplicateInstance)
                    {
                        mgr.ResetToProductionDefaultsForEditorTests();
                    }
                    UnityEngine.Object.Destroy(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
            yield return null;
        }

        private (OrbitalXRSessionManager manager, PackageAccuratePlayModeBackend backend, FakePlayModeViewerParams viewerParams, OrbitalViewerProfilePreferenceStore prefStore, OrbitalViewerProfileProvenanceStore provStore) CreatePlayModeManager(
            OrbitalViewerProfilePolicy policy = OrbitalViewerProfilePolicy.UseSavedProfile,
            bool deviceParamsExist = true,
            bool persist = false,
            Func<double> timeProvider = null,
            float launchTimeoutSeconds = 5f)
        {
            var go = new GameObject("PlayMode_OrbitalXRSessionManager");
            _createdObjects.Add(go);

            var manager = go.AddComponent<OrbitalXRSessionManager>();
            var backend = new PackageAccuratePlayModeBackend();
            var viewerParams = new FakePlayModeViewerParams { DeviceParamsExist = deviceParamsExist };
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            prefStore.SetPolicy(policy);

            manager.ConfigureForEditorTests(
                backend,
                viewerParamService: viewerParams,
                preferenceStore: prefStore,
                provenanceStore: provStore,
                timeProvider: timeProvider,
                launchTimeoutSeconds: launchTimeoutSeconds);

            if (persist)
            {
                UnityEngine.Object.DontDestroyOnLoad(go);
            }

            return (manager, backend, viewerParams, prefStore, provStore);
        }

        [UnityTest]
        public IEnumerator RealCoroutine_StopDuringQrScan_DefersDeinitUntilResume_ProcessesCustomQr_AndHonorsStop()
        {
            var (manager, backend, viewerParams, prefStore, provStore) = CreatePlayModeManager(
                policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false);

            yield return null; // Allow Awake

            Assert.That(manager.RequestStartSession(), Is.True);

            // Wait until real Unity StartCoroutine reaches ConfiguringViewer with QR pending
            int safety = 0;
            while (manager.State != OrbitalXRSessionState.ConfiguringViewer && safety++ < 20)
            {
                yield return null;
            }
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(manager.IsQrScanPending, Is.True);

            // Request stop while QR Activity is pending -> must NOT deinitialize yet
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(manager.IsStopPending, Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            manager.SimulateApplicationPauseForEditorTests(true);
            yield return null;
            yield return null;
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));

            // User scans valid QR and returns
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            manager.SimulateApplicationPauseForEditorTests(false);
            yield return null;

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsStopPending, Is.False);
            Assert.That(manager.IsQrScanPending, Is.False);
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
            Assert.That(prefStore.HasPendingQrSetupRequest, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator RealCoroutine_StopDuringAsyncInitializeLoader_CleansUpAcquiredLoader_AndAllowsCleanRestart()
        {
            var (manager, backend, _, _, _) = CreatePlayModeManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true);
            backend.InitYieldFrames = 3;
            backend.AcquireLoaderBeforeFinalInitYield = true;

            yield return null;

            Assert.That(manager.RequestStartSession(), Is.True);
            yield return null; // Frame after first yield inside InitializeLoader -> HasAnyActiveLoader == true

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Initializing));
            Assert.That(backend.HasAnyActiveLoader, Is.True);

            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(manager.IsSafeToRetryStart, Is.True);

            yield return null;
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));

            // Immediate new session reaches Running with zero duplicate StopSubsystems calls
            Assert.That(manager.RequestStartSession(), Is.True);
            int safety = 0;
            while (manager.State != OrbitalXRSessionState.Running && safety++ < 20)
            {
                yield return null;
            }

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(1));

            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(backend.DirectStopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(2)); // 1 per DeinitializeLoader
        }

        [UnityTest]
        public IEnumerator RealCoroutine_RunningQrDeferredStop_HonorsTimeoutIfActivityNeverPauses()
        {
            double fakeTime = 100.0;
            var (manager, backend, _, _, _) = CreatePlayModeManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true,
                timeProvider: () => fakeTime,
                launchTimeoutSeconds: 1.0f);

            yield return null;

            Assert.That(manager.RequestStartSession(), Is.True);
            int safety = 0;
            while (manager.State != OrbitalXRSessionState.Running && safety++ < 20)
            {
                yield return null;
            }
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));

            Assert.That(manager.RequestQrCodeScan(), Is.True);
            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            fakeTime += 1.5;
            LogAssert.Expect(LogType.Warning, new Regex("did not pause Unity within launch timeout"));
            yield return null; // PlayMode Update() triggers CheckRunningQrDeferredStopTimeout()

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(manager.IsStopPending, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RealCoroutine_ReEntrantRestartFromUninitializedCallback_SucceedsCleanly()
        {
            var (manager, backend, _, _, _) = CreatePlayModeManager(
                policy: OrbitalViewerProfilePolicy.UseSavedProfile,
                deviceParamsExist: true);

            yield return null;

            bool restarted = false;
            bool reentrantAccepted = false;
            manager.OnStateChanged += (_, next) =>
            {
                if (next == OrbitalXRSessionState.Uninitialized && !restarted)
                {
                    restarted = true;
                    reentrantAccepted = manager.RequestStartSession();
                }
            };

            Assert.That(manager.RequestStartSession(), Is.True);
            int safety = 0;
            while (manager.State != OrbitalXRSessionState.Running && safety++ < 20)
            {
                yield return null;
            }

            Assert.That(manager.RequestStopSession(), Is.True);
            Assert.That(reentrantAccepted, Is.True);

            safety = 0;
            while (manager.State != OrbitalXRSessionState.Running && safety++ < 20)
            {
                yield return null;
            }

            Assert.That(manager.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator RealCoroutine_DuplicateInstanceDuringPendingQr_DestroysDuplicateWithoutDisruptingPrimary()
        {
            var (primary, backend, viewerParams, _, provStore) = CreatePlayModeManager(
                policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry,
                deviceParamsExist: false,
                persist: true);

            yield return null;
            Assert.That(primary.RequestStartSession(), Is.True);

            int safety = 0;
            while (primary.State != OrbitalXRSessionState.ConfiguringViewer && safety++ < 20)
            {
                yield return null;
            }
            Assert.That(primary.IsQrScanPending, Is.True);

            // Spawn a duplicate OrbitalXRSessionManager during active QR scan
            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            var dupGo = new GameObject("PlayMode_Duplicate_XRSessionManager");
            _createdObjects.Add(dupGo);
            dupGo.AddComponent<OrbitalXRSessionManager>();
            yield return null;
            yield return null;

            // Primary manager and active loader remain intact and persistent
            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primary));
            Assert.That(primary.State, Is.EqualTo(OrbitalXRSessionState.ConfiguringViewer));
            Assert.That(primary.IsQrScanPending, Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            primary.SimulateApplicationPauseForEditorTests(true);
            viewerParams.DeviceParamsExist = true;
            viewerParams.NewDeviceParamsAvailable = true;
            primary.SimulateApplicationPauseForEditorTests(false);

            safety = 0;
            while (primary.State != OrbitalXRSessionState.Running && safety++ < 20)
            {
                yield return null;
            }

            Assert.That(primary.State, Is.EqualTo(OrbitalXRSessionState.Running));
            Assert.That(provStore.GetSource(), Is.EqualTo(OrbitalViewerProfileSource.CustomQR));
        }
    }
}
#endif
