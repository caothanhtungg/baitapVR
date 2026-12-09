#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Journey;
using ORBITAL.Preferences;
using ORBITAL.SolarSystem;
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
    /// End-to-end PlayMode integration tests for Phase 3.1 Solar System Creator Lite (<c>KIẾN TẠO HỆ MẶT TRỜI</c>).
    /// Verifies VR Menu -> Hub -> Creator -> Planet switching -> Orbit radius/inclination/speed adjustments ->
    /// Xbox B back to Hub -> Re-entry -> Return button -> InfoPanel & Space Journey compatibility ->
    /// Fresh relaunch restoring NASA defaults (zero persistence) -> Safe Exit to PreFlightScene.
    /// </summary>
    public sealed class OrbitalSolarSystemCreatorPlayModeTests : InputTestFixture
    {
        private const string VietnameseFontName = "Inter-Vietnamese SDF";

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
            public bool IsCloseButtonPressed => false;
        }

        private sealed class FakePlayModeViewerParams : IOrbitalCardboardViewerParamService
        {
            public bool HasDeviceParams() => true;
            public void SaveGenericCardboardParams() { }
            public void ReloadDeviceParams() { }
            public void StartQrScan() { }
            public bool HasNewDeviceParams() => false;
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

        private static IEnumerator EnterMainVrSceneClean()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(OrbitalVRExitCoordinator.PreFlightScenePath, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
            {
                yield return null;
            }
            yield return null;

            OrbitalXRSessionManager mgr = OrbitalXRSessionManager.Instance;
            Assert.That(mgr, Is.Not.Null);

            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            mgr.ConfigureForEditorTests(new PlayModeCardboardBackend(), new FakePlayModeViewerParams(), prefStore, provStore);

            OrbitalPreFlightUIController uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(uiCtrl, Is.Not.Null);
            uiCtrl.RequestEnterVR();

            int frames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.MainVRSceneName && frames++ < 180)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            yield return null;
        }

        private static (Button exploreBtn, Button exitVrBtn) FindMenuButtons()
        {
            Button explore = null;
            Button exitVr = null;
            Button[] buttons = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                TMP_Text label = buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (label == null) continue;
                if (label.text.IndexOf("VÀO KHÁM PHÁ", StringComparison.OrdinalIgnoreCase) >= 0) explore = buttons[i];
                else if (label.text.IndexOf("THOÁT VR", StringComparison.OrdinalIgnoreCase) >= 0) exitVr = buttons[i];
            }
            return (explore, exitVr);
        }

        private static void AimCameraAt(Vector3 worldTarget)
        {
            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            cam.transform.rotation = Quaternion.LookRotation((worldTarget - cam.transform.position).normalized, Vector3.up);
        }

        [UnityTest]
        public IEnumerator PlayMode_CreatorLite_FullFlow_AdjustOrbitsSpeeds_XboxBBack_JourneyCompat_FreshResetAndSafeExit()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            yield return EnterMainVrSceneClean();

            OrbitalXRSessionManager xrMgr = OrbitalXRSessionManager.Instance;
            Assert.That(xrMgr, Is.Not.Null);
            Assert.That(xrMgr.IsRunning, Is.True);

            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var orbitCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            var creatorCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            var creatorPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            var inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);

            Assert.That(hubCtrl, Is.Not.Null);
            Assert.That(orbitCtrl, Is.Not.Null);
            Assert.That(creatorCtrl, Is.Not.Null);
            Assert.That(creatorPanel, Is.Not.Null);
            Assert.That(infoPanel, Is.Not.Null);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);
            Assert.That(inputRouter, Is.Not.Null);
            Assert.That(director, Is.Not.Null);

            Assert.That(creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(creatorPanel.IsOpen, Is.False);

            // Enter Gameplay Hub
            var (btnExplore, btnExitVr) = FindMenuButtons();
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Check WorldSpace Canvases & Inter-Vietnamese SDF fonts
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Assert.That(allCanvases[i].renderMode, Is.EqualTo(RenderMode.WorldSpace));
            }
            TMP_Text[] creatorTexts = creatorPanel.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < creatorTexts.Length; i++)
            {
                Assert.That(creatorTexts[i].font, Is.Not.Null);
                Assert.That(creatorTexts[i].font.name, Is.EqualTo(VietnameseFontName));
            }

            // 1. Aim Gaze at "KIẾN TẠO HỆ MẶT TRỜI" button on HubHudCanvas -> Xbox A enters Creator
            OrbitalGazeActionButton enterBtn = hubCtrl.EnterCreatorButton;
            Assert.That(enterBtn, Is.Not.Null);
            AimCameraAt(enterBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Assert.That(detector.CurrentDetection.TargetGameObject, Is.SameAs(enterBtn.gameObject));

            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;

            Assert.That(creatorCtrl.IsCreatorActive, Is.True);
            Assert.That(creatorPanel.IsOpen, Is.True);
            Assert.That(hubCtrl.HubHudCanvasRoot.activeSelf, Is.False);
            Assert.That(xrMgr.IsRunning, Is.True);

            // 2. Use Gaze Dwell to switch selected planet cleanly (to Earth index 2 if not already, test Mars index 3 -> back to Earth)
            inputRouter.SetGazeDwellDuration(0.25f);
            inputRouter.ClearDwellSuppression();
            OrbitalGazeActionButton marsBtn = creatorPanel.PlanetButtons[3];
            float dwellStart = Time.unscaledTime;
            while (creatorCtrl.SelectedPlanetIndex != 3 && Time.unscaledTime - dwellStart < 2.5f)
            {
                AimCameraAt(marsBtn.transform.position);
                detector.DetectOnce();
                yield return null;
            }
            Assert.That(creatorCtrl.SelectedPlanetIndex, Is.EqualTo(3));

            // 3. Adjust Orbit Radius (+3 taps via Xbox A) & Inclination (+3 taps via Xbox A) for Mars
            Transform marsVisual = hubCtrl.Planets[3].transform.Find("TrucNghieng/KhoiHinhAnh");
            Assert.That(marsVisual, Is.Not.Null);
            Vector3 marsOrigScale = marsVisual.localScale;
            float baseMarsRadius = orbitCtrl.GetPlanetEffectiveRadiusMeters(3);

            for (int tap = 0; tap < 3; tap++)
            {
                if (tap > 0) yield return new WaitForSecondsRealtime(0.18f);
                AimCameraAt(creatorPanel.RadiusPlusButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return null;
            }
            Assert.That(orbitCtrl.GetPlanetEffectiveRadiusMeters(3), Is.GreaterThan(baseMarsRadius + 0.3f));
            Assert.That(orbitCtrl.GetOrbitPathLine(3).GetPosition(0).magnitude, Is.EqualTo(orbitCtrl.GetPlanetEffectiveRadiusMeters(3)).Within(0.001f));

            for (int tap = 0; tap < 3; tap++)
            {
                yield return new WaitForSecondsRealtime(0.18f);
                AimCameraAt(creatorPanel.InclinationPlusButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return null;
            }
            Assert.That(orbitCtrl.GetPlanetInclinationDegrees(3), Is.EqualTo(9f).Within(0.01f));
            Assert.That(orbitCtrl.GetCurrentOrbitLocalPosition(3).y, Is.Not.EqualTo(0f));

            // 4. Lower Revolution Speed down to 0.00x (4 taps of -0.25x) -> verify Mars orbit freezes across frames!
            for (int tap = 0; tap < 4; tap++)
            {
                if (tap > 0) yield return new WaitForSecondsRealtime(0.18f);
                AimCameraAt(creatorPanel.OrbitSpeedMinusButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return null;
            }
            Assert.That(orbitCtrl.GetPlanetOrbitSpeedMultiplier(3), Is.EqualTo(0f).Within(0.001f));

            // Also pause axial spin (4 taps of -0.25x => 0x) & verify Mars VisualMesh stops spinning while Earth keeps spinning
            for (int tap = 0; tap < 4; tap++)
            {
                if (tap > 0) yield return new WaitForSecondsRealtime(0.18f);
                AimCameraAt(creatorPanel.SpinSpeedMinusButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return null;
            }
            Assert.That(orbitCtrl.GetPlanetSpinSpeedMultiplier(3), Is.EqualTo(0f).Within(0.001f));

            float frozenAngle = orbitCtrl.GetCurrentOrbitAngle(3);
            float frozenSpinY = marsVisual.localEulerAngles.y;
            float earthAngleBefore = orbitCtrl.GetCurrentOrbitAngle(2);
            for (int f = 0; f < 6; f++)
            {
                yield return null;
            }
            Assert.That(orbitCtrl.GetCurrentOrbitAngle(3), Is.EqualTo(frozenAngle).Within(0.0001f));
            Assert.That(Mathf.DeltaAngle(frozenSpinY, marsVisual.localEulerAngles.y), Is.EqualTo(0f).Within(0.01f));
            Assert.That(orbitCtrl.GetCurrentOrbitAngle(2), Is.Not.EqualTo(earthAngleBefore));
            Assert.That(marsVisual.localScale, Is.EqualTo(marsOrigScale));

            // 5. Press Xbox B (buttonEast) inside Creator -> returns to Solar System Hub (NOT VR Menu!)
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;

            Assert.That(creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(creatorPanel.IsOpen, Is.False);
            Assert.That(hubCtrl.HubHudCanvasRoot.activeSelf, Is.True);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // 5b. Re-enter Creator via Keyboard E -> test Android Back (Escape) returns to Hub -> re-enter -> test "QUAY LẠI HỆ MẶT TRỜI" button
            AimCameraAt(enterBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(keyboard.eKey);
            yield return null;
            Release(keyboard.eKey);
            yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.True);

            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            yield return new WaitForSecondsRealtime(0.18f);
            AimCameraAt(enterBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.True);

            AimCameraAt(creatorPanel.ReturnHubButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(hubCtrl.HubHudCanvasRoot.activeSelf, Is.True);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // 6. Verify Normal Hub Selection & Space Journey STILL work after Creator edits
            OrbitalPlanetInteractable earth = hubCtrl.Planets[2];
            AimCameraAt(earth.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;
            Assert.That(infoPanel.IsOpen, Is.True);

            AimCameraAt(infoPanel.StartJourneyInteractable.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            float tWait = Time.unscaledTime;
            while (journeyCtrl.IsTransitioning && Time.unscaledTime - tWait < 4f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.True);

            // Exit Journey cleanly via button
            AimCameraAt(journeyCtrl.JourneyHud.ReturnHubButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            tWait = Time.unscaledTime;
            while (journeyCtrl.IsTransitioning && Time.unscaledTime - tWait < 4f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Check no duplicate singletons
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // 7. Exit to PreFlight via Menu -> Re-enter MainVRScene cleanly -> verify zero persistence (defaults restored!)
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            ExecuteEvents.Execute<ISubmitHandler>(btnExitVr.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);

            int exitFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.PreFlightSceneName && exitFrames++ < 180)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName));
            Assert.That(xrMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));

            // Clean reload simulates fresh launch -> verify defaults restored (no persistence)
            var preCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(preCtrl, Is.Not.Null);
            preCtrl.RequestEnterVR();
            int reloadFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.MainVRSceneName && reloadFrames++ < 180)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            yield return null;

            var reloadedOrbit = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            Assert.That(reloadedOrbit.GetPlanetDesiredRadiusMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(reloadedOrbit.GetPlanetInclinationDegrees(3), Is.EqualTo(0f).Within(0.001f));
            Assert.That(reloadedOrbit.GetPlanetOrbitSpeedMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(reloadedOrbit.GetPlanetSpinSpeedMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
        }
    }
}
#endif
