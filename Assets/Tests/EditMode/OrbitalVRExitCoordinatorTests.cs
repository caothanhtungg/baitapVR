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
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode tests for Prompt 08F4-E2B1:
    /// Centralized Safe VR Exit Pipeline (<see cref="OrbitalVRExitCoordinator"/>),
    /// Build Settings & active-scene validation, event-driven async XR shutdown verification,
    /// Gaze/Input/Held-Input release guards, failure scene preservation, and teardown safety.
    /// </summary>
    public sealed class OrbitalVRExitCoordinatorTests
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

        private sealed class RealisticCardboardBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;

            public bool InitShouldSucceed { get; set; } = true;
            public bool ThrowOnDeinitialize { get; set; }
            public bool LeaveLoaderActiveOnDeinitialize { get; set; }

            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int DirectStopSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }

            public IEnumerator InitializeLoader()
            {
                InitializeLoaderCalls++;
                yield return null;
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
                    throw new InvalidOperationException("Simulated native XR Deinitialize failure.");
                }

                if (IsInitializationComplete)
                {
                    StopSubsystemsCalls++;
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
            public bool DeviceParamsExist { get; set; }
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
            public int ValidatedBuildIndexToReturn { get; set; } = 0;
            public bool LoadShouldSucceed { get; set; } = true;

            public readonly List<string> LoadedScenes = new List<string>();
            public readonly List<string> CallLog;

            public FakeExitSceneService(List<string> callLog = null)
            {
                CallLog = callLog ?? new List<string>();
            }

            public bool CanLoadSceneInBuildSettings(string scenePathOrName, out int validatedBuildIndex)
            {
                if (PreFlightInBuildSettings &&
                    (string.Equals(scenePathOrName, OrbitalVRExitCoordinator.PreFlightScenePath, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(scenePathOrName, OrbitalVRExitCoordinator.PreFlightSceneName, StringComparison.OrdinalIgnoreCase)))
                {
                    validatedBuildIndex = ValidatedBuildIndexToReturn;
                    return true;
                }

                validatedBuildIndex = -1;
                return false;
            }

            public bool LoadSceneSingle(string scenePathOrName)
            {
                if (IsLoadingScene || !LoadShouldSucceed)
                {
                    return false;
                }

                LoadedScenes.Add(scenePathOrName);
                CallLog.Add("LoadScene:" + scenePathOrName);
                return true;
            }
        }

        /// <summary>
        /// Realistic multi-step async XR session double modeling real loader/subsystem state transitions
        /// across Stopping -> Deinitialized -> Uninitialized without skipping verification checks.
        /// </summary>
        private sealed class AsyncMockXRSessionService : IOrbitalXRSessionService
        {
            public OrbitalXRSessionState State { get; private set; } = OrbitalXRSessionState.Running;
            public bool HasActiveLoader { get; private set; } = true;
            public bool HasStartedSubsystems { get; private set; } = true;
            public bool HasUnrecoverableFailure { get; private set; }
            public bool DeferStopAsAsync { get; set; } = true;

            public int RequestStopCalls { get; private set; }
            public readonly List<string> CallLog;

            public AsyncMockXRSessionService(List<string> callLog)
            {
                CallLog = callLog;
            }

            public bool IsInitialized =>
                State == OrbitalXRSessionState.Initialized ||
                State == OrbitalXRSessionState.ConfiguringViewer ||
                State == OrbitalXRSessionState.Starting ||
                State == OrbitalXRSessionState.Running ||
                State == OrbitalXRSessionState.Stopping;

            public bool IsRunning => State == OrbitalXRSessionState.Running;
            public bool IsCardboardActive => IsRunning;
            public bool IsTransitioning =>
                State == OrbitalXRSessionState.Initializing ||
                State == OrbitalXRSessionState.Initialized ||
                State == OrbitalXRSessionState.ConfiguringViewer ||
                State == OrbitalXRSessionState.Starting ||
                State == OrbitalXRSessionState.Stopping;
            public bool IsOwnedSessionActive => HasActiveLoader || HasStartedSubsystems;
            public bool IsQrScanPending { get; set; }
            public bool IsSafeToRetryStart =>
                !IsTransitioning &&
                !IsQrScanPending &&
                !HasUnrecoverableFailure &&
                !HasActiveLoader &&
                (State == OrbitalXRSessionState.Uninitialized || State == OrbitalXRSessionState.Failed);

            public int RegisteredClientCount => 0;
            public OrbitalViewerProfileSource CurrentViewerProfileSource => OrbitalViewerProfileSource.GenericCardboard;
            public string LastUserMessage { get; set; } = string.Empty;
            public string LastTechnicalError { get; set; } = string.Empty;

            public event Action<OrbitalXRSessionState, OrbitalXRSessionState> OnStateChanged;
            public event Action<string> OnStatusMessageChanged;
            public event Action<string> OnUserError;
            public event Action<bool> OnQrScanCompleted;
            public event Action<bool> OnCardboardStateChanged;

            public bool RegisterClient(IOrbitalXRSessionClient client) => true;
            public bool UnregisterClient(IOrbitalXRSessionClient client) => true;
            public bool IsClientRegistered(IOrbitalXRSessionClient client) => false;
            public bool RequestStartSession() => false;
            public bool RequestToggleSession() => false;
            public bool RequestQrCodeScan() => false;
            public bool RequestRecenter() => false;

            public bool RequestStopSession()
            {
                RequestStopCalls++;
                CallLog.Add("RequestStopSession");

                if (DeferStopAsAsync)
                {
                    Transition(OrbitalXRSessionState.Stopping);
                    return true;
                }

                HasStartedSubsystems = false;
                HasActiveLoader = false;
                Transition(OrbitalXRSessionState.Uninitialized);
                OnCardboardStateChanged?.Invoke(false);
                return true;
            }

            public void CompleteAsyncDeinitializeStep(bool failCleanup = false)
            {
                HasStartedSubsystems = false;
                if (failCleanup)
                {
                    HasUnrecoverableFailure = true;
                    LastUserMessage = "Không thể dọn dẹp an toàn trình nạp VR.";
                    LastTechnicalError = "Async DeinitializeLoader failed.";
                    OnUserError?.Invoke(LastUserMessage);
                    Transition(OrbitalXRSessionState.Failed);
                    return;
                }

                HasActiveLoader = false;
                LastUserMessage = "Đã tắt chế độ VR Google Cardboard.";
                OnStatusMessageChanged?.Invoke(LastUserMessage);
                CallLog.Add("XRUninitialized");
                Transition(OrbitalXRSessionState.Uninitialized);
                OnCardboardStateChanged?.Invoke(false);
            }

            public void EmitPrematureUninitializedWhileLoaderActive()
            {
                HasStartedSubsystems = false;
                HasUnrecoverableFailure = true;
                LastTechnicalError = "Loader remained active after premature Uninitialized.";
                Transition(OrbitalXRSessionState.Uninitialized);
            }

            public void ClearUnusedWarnings()
            {
                OnQrScanCompleted?.Invoke(false);
            }

            private void Transition(OrbitalXRSessionState next)
            {
                if (State == next) return;
                OrbitalXRSessionState prev = State;
                State = next;
                OnStateChanged?.Invoke(prev, next);
            }
        }

        private sealed class FakeGazeTargetSource : IOrbitalGazeTargetSource
        {
            public OrbitalDetectedGazeTarget CurrentDetection { get; private set; } = OrbitalDetectedGazeTarget.None;
            public float LastProgress { get; private set; }
            public int ProgressSetCount { get; private set; }

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

            public void SetDetection(OrbitalDetectedGazeTarget target)
            {
                OrbitalDetectedGazeTarget prev = CurrentDetection;
                CurrentDetection = target;
                if (prev.Target != target.Target)
                {
                    OnTargetChanged?.Invoke(prev, target);
                }
                else
                {
                    OnTargetUpdated?.Invoke(target);
                }
            }

            public void SetDwellProgress(float normalizedProgress)
            {
                LastProgress = normalizedProgress;
                ProgressSetCount++;
            }

            public void SetDwellSuppressedFeedback(bool isSuppressed) { }
            public void SetReticleVisible(bool visible) { }
        }

        private sealed class FakeInputService : IOrbitalInputService
        {
            public OrbitalInputContext CurrentContext { get; private set; } = OrbitalInputContext.UI;
            public PhysicalInputDeviceType ActivePhysicalDevice => PhysicalInputDeviceType.None;
            public bool IsInitialized => true;
            public bool IsGamepadConnected => false;
            public bool IsKeyboardConnected => false;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => string.Empty;
            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled { get; set; } = true;
            public float GazeDwellDuration => 1.5f;
            public float PhysicalSuppressionDuration => 1.75f;
            public bool IsGazeDwellSuppressed => false;
            public bool ShouldAllowGazeDwell => IsGazeDwellEnabled;
            public float RemainingDwellSuppressionSeconds => 0f;
            public bool AreVRActionsEnabled => true;
            public bool IsToggleVRAvailable => CurrentContext == OrbitalInputContext.UI || CurrentContext == OrbitalInputContext.VR;
            public bool IsRecenterAvailable => CurrentContext == OrbitalInputContext.VR;

            public event Action<OrbitalInputContext, OrbitalInputContext> OnContextChanged;
            public event Action OnInitialized { add { } remove { } }
            public event Action<PhysicalInputDeviceType> OnActivePhysicalDeviceChanged { add { } remove { } }
            public event Action OnConnectedDevicesChanged { add { } remove { } }
            public event Action<bool> OnGazeDwellSuppressionChanged { add { } remove { } }
            public event Action<Vector2> OnUINavigate { add { } remove { } }
            public event Action OnUISubmit { add { } remove { } }
            public event Action OnUICancel { add { } remove { } }
            public event Action<Vector2> OnUIPoint { add { } remove { } }
            public event Action OnUIClick { add { } remove { } }
            public event Action<Vector2> OnUIScroll { add { } remove { } }
            public event Action OnGameplayInteract { add { } remove { } }
            public event Action OnGameplayBack { add { } remove { } }
            public event Action OnGameplayPause { add { } remove { } }
            public event Action OnRecenterRequested { add { } remove { } }
            public event Action OnToggleVRRequested { add { } remove { } }

            public void Initialize(UnityEngine.InputSystem.InputActionAsset asset) { }

            public void SetContext(OrbitalInputContext context)
            {
                if (CurrentContext == context) return;
                OrbitalInputContext prev = CurrentContext;
                CurrentContext = context;
                OnContextChanged?.Invoke(prev, context);
            }

            public void SetVRActionsEnabled(bool isEnabled) { }
            public void SetGazeDwellEnabled(bool isEnabled) => IsGazeDwellEnabled = isEnabled;
            public void SetGazeDwellDuration(float seconds) { }
            public void SetPhysicalSuppressionDuration(float seconds) { }
            public void ClearDwellSuppression() { }
            public void NotifyPhysicalInteraction(PhysicalInputDeviceType deviceType) { }
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalXRSessionManager> _managers = new List<OrbitalXRSessionManager>();
        private readonly List<OrbitalVRExitCoordinator> _exitCoordinators = new List<OrbitalVRExitCoordinator>();
        private readonly List<OrbitalGazeCoordinator> _gazeCoordinators = new List<OrbitalGazeCoordinator>();
        private readonly List<OrbitalInputContextDirector> _contextDirectors = new List<OrbitalInputContextDirector>();
        private readonly List<OrbitalPreFlightUIController> _uiControllers = new List<OrbitalPreFlightUIController>();

        [TearDown]
        public void TearDown()
        {
            OrbitalSceneReturnInputGuard.Reset();

            for (int i = _exitCoordinators.Count - 1; i >= 0; i--)
            {
                if (_exitCoordinators[i] != null) _exitCoordinators[i].InvokeOnDestroyForEditModeTests();
            }
            _exitCoordinators.Clear();

            for (int i = _uiControllers.Count - 1; i >= 0; i--)
            {
                if (_uiControllers[i] != null) _uiControllers[i].InvokeOnDestroyForEditModeTests();
            }
            _uiControllers.Clear();

            for (int i = _gazeCoordinators.Count - 1; i >= 0; i--)
            {
                if (_gazeCoordinators[i] != null) _gazeCoordinators[i].InvokeOnDestroyForEditModeTests();
            }
            _gazeCoordinators.Clear();

            for (int i = _contextDirectors.Count - 1; i >= 0; i--)
            {
                if (_contextDirectors[i] != null) _contextDirectors[i].InvokeOnDestroyForEditModeTests();
            }
            _contextDirectors.Clear();

            for (int i = _managers.Count - 1; i >= 0; i--)
            {
                if (_managers[i] != null) _managers[i].InvokeOnDestroyForEditModeTests();
            }
            _managers.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null) UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private (OrbitalXRSessionManager mgr, RealisticCardboardBackend backend, FakeViewerParams viewerParams) CreateSessionManager(
            OrbitalViewerProfilePolicy policy = OrbitalViewerProfilePolicy.UseSavedProfile,
            bool deviceParamsExist = true,
            Func<double> timeProvider = null)
        {
            var go = new GameObject("Test_Exit_XRSessionManager");
            _createdObjects.Add(go);
            var mgr = go.AddComponent<OrbitalXRSessionManager>();
            _managers.Add(mgr);

            var backend = new RealisticCardboardBackend();
            var viewerParams = new FakeViewerParams { DeviceParamsExist = deviceParamsExist };
            var pref = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var prov = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            pref.SetPolicy(policy);

            mgr.ConfigureForEditModeTests(
                backend,
                persist: false,
                viewerParamService: viewerParams,
                preferenceStore: pref,
                provenanceStore: prov,
                timeProvider: timeProvider,
                manualCoroutineSteppingForTests: true);
            mgr.InvokeAwakeForEditModeTests();
            return (mgr, backend, viewerParams);
        }

        private OrbitalVRExitCoordinator CreateExitCoordinator(
            IOrbitalXRSessionService session,
            IOrbitalExitSceneService sceneService,
            IOrbitalInputService inputService = null,
            IOrbitalInputContextController contextController = null,
            OrbitalGazeCoordinator gaze = null,
            Func<double> timeProvider = null,
            float shutdownTimeoutSeconds = 15f)
        {
            var go = new GameObject("Test_OrbitalVRExitCoordinator");
            _createdObjects.Add(go);
            var coord = go.AddComponent<OrbitalVRExitCoordinator>();
            _exitCoordinators.Add(coord);
            coord.ConfigureForEditorTests(
                session,
                sceneService,
                inputService,
                contextController,
                gaze,
                OrbitalVRExitCoordinator.PreFlightScenePath,
                timeProvider,
                shutdownTimeoutSeconds);
            coord.InvokeAwakeForEditModeTests();
            return coord;
        }

        private static void AdvanceManagerToRunning(OrbitalXRSessionManager mgr)
        {
            Assert.That(mgr.RequestStartSession(), Is.True);
            mgr.StepStartRoutineToCompletionForTests(50);
            Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Running));
        }

        [Test]
        public void BuildSettings_ContainsPreFlightAndMainVRScenes_AtExpectedIndices()
        {
            var sceneService = new UnityExitSceneService();
            Assert.That(sceneService.CanLoadSceneInBuildSettings(OrbitalVRExitCoordinator.PreFlightScenePath, out int preIdx), Is.True);
            Assert.That(preIdx, Is.EqualTo(0));
            Assert.That(EditorBuildSettings.scenes[0].enabled, Is.True);
            Assert.That(EditorBuildSettings.scenes[1].path, Is.EqualTo(OrbitalVRExitCoordinator.MainVRScenePath));
            Assert.That(EditorBuildSettings.scenes[1].enabled, Is.True);
        }

        [Test]
        public void ExitRequest_FromMainVRScene_WhenXRRunning_StopsXR_VerifiesLoaderDeinit_AndLoadsPreFlightOnce()
        {
            var (mgr, backend, _) = CreateSessionManager();
            AdvanceManagerToRunning(mgr);

            var sceneService = new FakeExitSceneService();
            var coord = CreateExitCoordinator(mgr, sceneService);

            Assert.That(coord.RequestExitToPreFlight(), Is.True);

            Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(mgr.IsRunning, Is.False);
            Assert.That(mgr.IsInitialized, Is.False);
            Assert.That(mgr.IsSafeToRetryStart, Is.True);
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.DirectStopSubsystemsCalls, Is.EqualTo(0));
            Assert.That(backend.StopSubsystemsCalls, Is.EqualTo(1));

            Assert.That(coord.ExitState, Is.EqualTo(OrbitalVRExitState.TransitioningToPreFlight));
            Assert.That(coord.HasTriggeredPreFlightLoad, Is.True);
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(sceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(mgr));
        }

        [Test]
        public void ExitRequest_WhenXRInitializedOrConfiguringViewerNotRunning_CleansUpLoader_AndLoadsPreFlightOnce()
        {
            var (mgr, backend, _) = CreateSessionManager(policy: OrbitalViewerProfilePolicy.ScanQrOnVrEntry, deviceParamsExist: false);
            Assert.That(mgr.RequestStartSession(), Is.True);
            mgr.StepStartRoutineOnceForTests(); // InitializeLoader completed -> Initialized/ConfiguringViewer with loader active
            Assert.That(backend.HasAnyActiveLoader, Is.True);
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(mgr.IsRunning, Is.False);

            var sceneService = new FakeExitSceneService();
            var coord = CreateExitCoordinator(mgr, sceneService);

            Assert.That(coord.RequestExitToPreFlight(), Is.True);

            // Note: StepStartRoutineOnceForTests enters ConfiguringViewer (with QR pending if 2 steps) or Initialized.
            // If QR scan already started, finish resume; otherwise cleanup completed immediately.
            if (mgr.IsQrScanPending)
            {
                Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(0));
                mgr.SimulateApplicationPauseForEditorTests(true);
                mgr.SimulateApplicationPauseForEditorTests(false);
            }

            Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(backend.HasAnyActiveLoader, Is.False);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(1));
            Assert.That(backend.StartSubsystemsCalls, Is.EqualTo(0));
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(sceneService.LoadedScenes, Is.EqualTo(new[] { OrbitalVRExitCoordinator.PreFlightScenePath }));
        }

        [Test]
        public void ExitRequest_WhenXRAlreadyUninitialized_AndDuplicateCalls_AreIdempotentAndLoadOnce()
        {
            var (mgr, backend, _) = CreateSessionManager();
            Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));

            var sceneService = new FakeExitSceneService();
            var coord = CreateExitCoordinator(mgr, sceneService);

            Assert.That(coord.RequestExitToPreFlight(), Is.True);
            Assert.That(coord.RequestExitToPreFlight(), Is.False);
            Assert.That(coord.RequestExitToPreFlight(), Is.False);

            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));
            Assert.That(coord.ExitRequestCount, Is.EqualTo(1));
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(sceneService.LoadedScenes.Count, Is.EqualTo(1));
        }

        [Test]
        public void AsyncShutdown_WaitOrderGate_NeverLoadsBeforeUninitialized_IgnoresDuplicateExit_AndLoadsExactlyOnce()
        {
            var callLog = new List<string>();
            var asyncSession = new AsyncMockXRSessionService(callLog);
            var sceneService = new FakeExitSceneService(callLog);
            var coord = CreateExitCoordinator(asyncSession, sceneService);

            // Request exit while XR is Running -> RequestStopSession puts session into Stopping asynchronously
            Assert.That(coord.RequestExitToPreFlight(), Is.True);
            Assert.That(asyncSession.State, Is.EqualTo(OrbitalXRSessionState.Stopping));
            Assert.That(coord.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));
            Assert.That(coord.IsExitInProgress, Is.True);
            Assert.That(coord.HasTriggeredPreFlightLoad, Is.False);
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(sceneService.LoadedScenes, Is.Empty);

            // Duplicate requests during Stopping must be rejected without extra stop calls or scene loads
            Assert.That(coord.RequestExitToPreFlight(), Is.False);
            Assert.That(coord.RequestExitToPreFlight(), Is.False);
            Assert.That(asyncSession.RequestStopCalls, Is.EqualTo(1));
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(0));

            // Async XR shutdown finishes cleanly
            asyncSession.CompleteAsyncDeinitializeStep();

            Assert.That(coord.ExitState, Is.EqualTo(OrbitalVRExitState.TransitioningToPreFlight));
            Assert.That(coord.HasTriggeredPreFlightLoad, Is.True);
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(1));
            Assert.That(callLog, Is.EqualTo(new[]
            {
                "RequestStopSession",
                "XRUninitialized",
                "LoadScene:" + OrbitalVRExitCoordinator.PreFlightScenePath
            }));
        }

        [Test]
        public void ExitRequest_FromPreFlightOrNonMainScene_OrMissingBuildSettings_IsSafelyRejected()
        {
            var (mgr, backend, _) = CreateSessionManager();
            AdvanceManagerToRunning(mgr);

            // Case A: PreFlightScene is already active -> must NEVER reload
            var preFlightActiveService = new FakeExitSceneService
            {
                ActiveSceneName = OrbitalVRExitCoordinator.PreFlightSceneName,
                ActiveScenePath = OrbitalVRExitCoordinator.PreFlightScenePath
            };
            var coordA = CreateExitCoordinator(mgr, preFlightActiveService);

            LogAssert.Expect(LogType.Warning, new Regex("ManHinhChuanBi is already active"));
            Assert.That(coordA.RequestExitToPreFlight(), Is.False);
            Assert.That(coordA.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(mgr.IsRunning, Is.True);
            Assert.That(backend.DeinitializeLoaderCalls, Is.EqualTo(0));

            // Case B: Unrelated scene active -> rejected safely
            var sampleSceneService = new FakeExitSceneService
            {
                ActiveSceneName = "SampleScene",
                ActiveScenePath = "Assets/Scenes/SampleScene.unity"
            };
            var coordB = CreateExitCoordinator(mgr, sampleSceneService);

            LogAssert.Expect(LogType.Warning, new Regex("is not KhongGianVR"));
            Assert.That(coordB.RequestExitToPreFlight(), Is.False);
            Assert.That(coordB.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(mgr.IsRunning, Is.True);

            // Case C: MainVRScene active but PreFlightScene missing from Build Settings -> fails safely before touching XR
            var missingBuildSceneService = new FakeExitSceneService { PreFlightInBuildSettings = false };
            var coordC = CreateExitCoordinator(mgr, missingBuildSceneService);
            string errorMsg = null;
            coordC.OnExitError += msg => errorMsg = msg;

            LogAssert.Expect(LogType.Error, new Regex("missing or disabled in Build Settings"));
            Assert.That(coordC.RequestExitToPreFlight(), Is.False);
            Assert.That(coordC.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(coordC.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(errorMsg, Does.Contain("ManHinhChuanBi"));
            Assert.That(mgr.IsRunning, Is.True);
        }

        [Test]
        public void ShutdownFailure_TimeoutOrPrematureUninitializedWithActiveLoader_PreservesMainVRScene_AndReportsVietnameseError()
        {
            // Case A: Real manager DeinitializeLoader throws -> Uninitialized with IsSafeToRetryStart == false
            var (mgrFail, failBackend, _) = CreateSessionManager();
            AdvanceManagerToRunning(mgrFail);
            failBackend.ThrowOnDeinitialize = true;

            var inputA = new FakeInputService();
            var directorA = new OrbitalInputContextController(inputA, initialMenuOpen: true);
            var sceneA = new FakeExitSceneService();
            var coordA = CreateExitCoordinator(mgrFail, sceneA, inputA, directorA);
            string errA = null;
            coordA.OnExitError += m => errA = m;

            LogAssert.Expect(LogType.Error, new Regex("DeinitializeLoader threw exception"));
            LogAssert.Expect(LogType.Error, new Regex("\\[OrbitalVRExitCoordinator\\]"));
            coordA.RequestExitToPreFlight();

            Assert.That(coordA.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(coordA.HasTriggeredPreFlightLoad, Is.False);
            Assert.That(coordA.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(sceneA.LoadedScenes, Is.Empty);
            Assert.That(string.IsNullOrEmpty(errA), Is.False);
            Assert.That(errA, Does.Not.Contain("Exception"));
            Assert.That(inputA.CurrentContext, Is.EqualTo(OrbitalInputContext.UI)); // Rolled back safely
            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(mgrFail));
            failBackend.ThrowOnDeinitialize = false;
            directorA.Dispose();

            // Case B: Timeout in WaitingForShutdownVerification -> NEVER force-loads PreFlightScene
            double fakeTime = 10.0;
            var callLogB = new List<string>();
            var stuckSession = new AsyncMockXRSessionService(callLogB) { DeferStopAsAsync = true };
            var sceneB = new FakeExitSceneService(callLogB);
            var coordB = CreateExitCoordinator(stuckSession, sceneB, timeProvider: () => fakeTime, shutdownTimeoutSeconds: 5f);
            string errB = null;
            coordB.OnExitError += m => errB = m;

            Assert.That(coordB.RequestExitToPreFlight(), Is.True);
            Assert.That(coordB.ExitState, Is.EqualTo(OrbitalVRExitState.WaitingForShutdownVerification));

            fakeTime += 6.0;
            LogAssert.Expect(LogType.Error, new Regex("Timed out"));
            coordB.InvokeUpdateForEditModeTests();

            Assert.That(coordB.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(coordB.HasTriggeredPreFlightLoad, Is.False);
            Assert.That(coordB.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(errB, Does.Contain("Quá thời gian"));

            // Case C: Premature Uninitialized while loader remains active -> rejected cleanly
            var callLogC = new List<string>();
            var brokenSession = new AsyncMockXRSessionService(callLogC) { DeferStopAsAsync = true };
            var sceneC = new FakeExitSceneService(callLogC);
            var coordC = CreateExitCoordinator(brokenSession, sceneC);

            Assert.That(coordC.RequestExitToPreFlight(), Is.True);
            LogAssert.Expect(LogType.Error, new Regex("Loader remained active"));
            brokenSession.EmitPrematureUninitializedWhileLoaderActive();

            Assert.That(coordC.ExitState, Is.EqualTo(OrbitalVRExitState.Failed));
            Assert.That(coordC.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(sceneC.LoadedScenes, Is.Empty);
        }

        [Test]
        public void DwellAndHeldSubmitOrInteract_AreResetBeforeExit_AndBlockedInPreFlightUntilReleased()
        {
            var (mgr, _, _) = CreateSessionManager();
            AdvanceManagerToRunning(mgr);

            // Set up MainVRScene Gaze + Gameplay interactable + Input context in Gameplay
            var input = new FakeInputService();
            input.SetContext(OrbitalInputContext.Gameplay);
            var director = new OrbitalInputContextController(input, initialMenuOpen: false);

            var targetSource = new FakeGazeTargetSource();
            var returnGo = new GameObject("GameplayReturnControl", typeof(BoxCollider), typeof(OrbitalMenuReturnInteractable));
            _createdObjects.Add(returnGo);
            var returnInteractable = returnGo.GetComponent<OrbitalMenuReturnInteractable>();
            returnInteractable.InvokeAwakeForEditModeTests();
            returnInteractable.InvokeOnEnableForEditModeTests();

            int returnActivations = 0;
            returnInteractable.OnReturnRequested += () => returnActivations++;

            var gazeGo = new GameObject("Test_GazeCoordinator");
            _createdObjects.Add(gazeGo);
            var gaze = gazeGo.AddComponent<OrbitalGazeCoordinator>();
            _gazeCoordinators.Add(gaze);
            gaze.Configure(input, targetSource, dwellConfig: new OrbitalDwellConfig(1.5f, 0.25f));
            gaze.InvokeAwakeForEditModeTests();
            gaze.InvokeOnEnableForEditModeTests();

            // Accumulate partial Gaze dwell (60% of 1.5s) on gameplay return target
            targetSource.SetDetection(new OrbitalDetectedGazeTarget(
                new OrbitalGazeTarget(returnGo.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D),
                returnGo.GetComponent<Collider>(),
                returnGo,
                uiButton: null,
                gameplayInteractable: returnInteractable,
                hasHitSurface: true,
                hitDistance: 2f,
                hitPoint: Vector3.forward));
            gaze.Tick(0.9f);
            Assert.That(gaze.CurrentProgress, Is.EqualTo(0.6f).Within(0.01f));
            Assert.That(returnInteractable.IsHovered, Is.True);

            var sceneService = new FakeExitSceneService();
            var exitCoord = CreateExitCoordinator(mgr, sceneService, input, director, gaze);

            Assert.That(exitCoord.RequestExitToPreFlight(), Is.True);

            // Dwell & target activation state cleared, context suspended to None, return guard armed
            Assert.That(gaze.CurrentProgress, Is.EqualTo(0f));
            Assert.That(gaze.CurrentTarget, Is.EqualTo(OrbitalGazeTarget.None));
            Assert.That(gaze.HasHoveredGameplayTarget, Is.False);
            Assert.That(returnInteractable.IsHovered, Is.False);
            Assert.That(returnActivations, Is.EqualTo(0));
            Assert.That(input.CurrentContext, Is.EqualTo(OrbitalInputContext.None));
            Assert.That(director.IsSuspended, Is.True);
            Assert.That(OrbitalSceneReturnInputGuard.IsArmed, Is.True);

            // Post-exit dwell tick cannot activate anything
            gaze.Tick(2.0f);
            Assert.That(returnActivations, Is.EqualTo(0));
            director.Dispose();

            // Now simulate PreFlightScene waking up while physical Submit/Interact is STILL held
            var esGo = new GameObject("PreFlight_EventSystem", typeof(EventSystem));
            _createdObjects.Add(esGo);
            var es = esGo.GetComponent<EventSystem>();
            es.sendNavigationEvents = true;

            Button CreateBtn(string name)
            {
                var bGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
                _createdObjects.Add(bGo);
                return bGo.GetComponent<Button>();
            }

            var btnEnter = CreateBtn("BtnEnterVR");
            var btnViewerSetup = CreateBtn("BtnViewerSetup");
            var uiGo = new GameObject("PreFlight_UI");
            _createdObjects.Add(uiGo);
            var ui = uiGo.AddComponent<OrbitalPreFlightUIController>();
            _uiControllers.Add(ui);

            bool heldActivation = true;
            ui.SetHeldActivationProbeForTests(() => heldActivation);
            ui.ConfigureForEditModeTests(es, btnEnter, btnViewerSetup);
            ui.InvokeOnEnableForEditModeTests();
            ui.InvokeStartForEditModeTests();

            Assert.That(ui.IsAwaitingReturnInputRelease, Is.True);
            Assert.That(es.sendNavigationEvents, Is.False);
            Assert.That(es.currentSelectedGameObject, Is.Null);

            // Attempting activations while held must be blocked completely
            ui.OpenViewerSetup();
            ui.RequestEnterVR();
            ui.InvokeUpdateForEditModeTests();
            Assert.That(ui.PanelTransitionCount, Is.EqualTo(0));
            Assert.That(ui.EnterVRRequestCount, Is.EqualTo(0));
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // User releases held button -> next Update clears barrier and restores selection cleanly
            heldActivation = false;
            ui.InvokeUpdateForEditModeTests();

            Assert.That(ui.IsAwaitingReturnInputRelease, Is.False);
            Assert.That(es.sendNavigationEvents, Is.True);
            Assert.That(es.currentSelectedGameObject, Is.SameAs(btnViewerSetup.gameObject));

            // Fresh press after release works normally
            ui.OpenViewerSetup();
            Assert.That(ui.PanelTransitionCount, Is.EqualTo(1));
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));
        }

        [Test]
        public void CoordinatorTeardown_UnsubscribesAllSessionEvents_AndPreservesPersistentXRManager()
        {
            var callLog = new List<string>();
            var asyncSession = new AsyncMockXRSessionService(callLog);
            var sceneService = new FakeExitSceneService(callLog);
            var coord = CreateExitCoordinator(asyncSession, sceneService);

            Assert.That(coord.RequestExitToPreFlight(), Is.True);
            Assert.That(coord.IsSubscribedToSession, Is.True);

            coord.InvokeOnDisableForEditModeTests();
            coord.InvokeOnDestroyForEditModeTests();

            Assert.That(coord.IsSubscribedToSession, Is.False);
            Assert.That(coord.IsExitInProgress, Is.False);

            // Completing XR shutdown after coordinator destroyed must NOT trigger scene load
            asyncSession.CompleteAsyncDeinitializeStep();
            Assert.That(coord.SceneLoadTriggerCount, Is.EqualTo(0));
            Assert.That(sceneService.LoadedScenes, Is.Empty);
        }
    }
}
