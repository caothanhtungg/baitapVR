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
    /// End-to-end PlayMode integration tests verifying ORBITAL Phase 1 Solar System Exploration Hub
    /// across real <c>PreFlightScene</c> -> <c>MainVRScene</c> -> <c>SolarSystemHubRoot</c> ->
    /// Gaze Dwell / Xbox A / Xbox B / VR Menu / <c>THOÁT VR</c> exit back to <c>PreFlightScene</c>.
    /// </summary>
    public sealed class OrbitalSolarSystemPlayModeTests : InputTestFixture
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

            public int InitializeLoaderCalls { get; private set; }
            public int StartSubsystemsCalls { get; private set; }
            public int StopSubsystemsCalls { get; private set; }
            public int DeinitializeLoaderCalls { get; private set; }

            public IEnumerator InitializeLoader()
            {
                InitializeLoaderCalls++;
                yield return null;
                IsInitializationComplete = true;
                HasAnyActiveLoader = true;
                IsActiveLoaderCardboard = true;
                ActiveLoaderName = "Google.XR.Cardboard.XRLoader";
            }

            public void StartSubsystems() => StartSubsystemsCalls++;
            public void StopSubsystems()
            {
                if (IsInitializationComplete)
                {
                    StopSubsystemsCalls++;
                }
            }

            public void DeinitializeLoader()
            {
                DeinitializeLoaderCalls++;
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

        private static IEnumerator EnterMainVrSceneClean(OrbitalViewerProfilePolicy policy = OrbitalViewerProfilePolicy.UseSavedProfile)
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

            var backend = new PlayModeCardboardBackend();
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            prefStore.SetPolicy(policy);
            mgr.ConfigureForEditorTests(backend, new FakePlayModeViewerParams(), prefStore, provStore);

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
                if (label == null)
                {
                    continue;
                }

                if (label.text.IndexOf("BƯỚC VÀO HÀNH TRÌNH VR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    label.text.IndexOf("VÀO KHÁM PHÁ", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    explore = buttons[i];
                }
                else if (label.text.IndexOf("THOÁT VR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    exitVr = buttons[i];
                }
            }

            return (explore, exitVr);
        }

        private static OrbitalPlanetInteractable FindPlanet(OrbitalSolarSystemHubController hubCtrl, string planetId)
        {
            OrbitalPlanetInteractable[] planets = hubCtrl.Planets;
            for (int i = 0; i < planets.Length; i++)
            {
                if (planets[i] != null &&
                    planets[i].Definition != null &&
                    string.Equals(planets[i].Definition.PlanetId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    return planets[i];
                }
            }

            return null;
        }

        private static void AimCameraAt(Vector3 worldTarget)
        {
            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            cam.transform.rotation = Quaternion.LookRotation((worldTarget - cam.transform.position).normalized, Vector3.up);
        }

        [UnityTest]
        public IEnumerator PlayMode_SolarSystemHub_EndToEnd_ExploreSelectSwitchCloseAndMenuExitToPreFlight()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            OrbitalXRSessionManager primaryMgr = OrbitalXRSessionManager.Instance;
            Assert.That(primaryMgr, Is.Not.Null);
            Assert.That(primaryMgr.IsRunning, Is.True);

            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var orbitCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            var coordinator = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeCoordinator>(FindObjectsInactive.Include);
            var inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);
            var exitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>(FindObjectsInactive.Include);

            Assert.That(hubCtrl, Is.Not.Null);
            Assert.That(orbitCtrl, Is.Not.Null);
            Assert.That(infoPanel, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(inputRouter, Is.Not.Null);
            Assert.That(director, Is.Not.Null);
            Assert.That(exitCoord, Is.Not.Null);

            // Initially in VR Menu (UI) -> SolarSystemHubRoot stays cleanly hidden until Gameplay entered
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(orbitCtrl.EntryCount, Is.EqualTo(8));
            Assert.That(hubCtrl.Planets.Length, Is.EqualTo(8));

            GameObject demoInteractables = GameObject.Find("DoiTuongMauCu") ?? GameObject.Find("DemoInteractables");
            Assert.That(demoInteractables, Is.Null, "Legacy DemoInteractables must remain inactive during MainVRScene.");

            var (btnExplore, btnExitVr) = FindMenuButtons();
            Assert.That(btnExplore, Is.Not.Null);
            Assert.That(btnExitVr, Is.Not.Null);

            // 1. Click "VÀO KHÁM PHÁ" -> enters Gameplay and reveals Solar System Exploration Hub
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(infoPanel.IsOpen, Is.False);
            Assert.That(orbitCtrl.IsPaused, Is.False);

            // Validate required Hub child hierarchy & WorldSpace VR canvas compliance & Vietnamese font
            Transform hubTr = hubCtrl.HubContentRoot.transform;
            Assert.That(hubTr.Find("MatTroi"), Is.Not.Null);
            Assert.That(hubTr.Find("HeCacHanhTinh"), Is.Not.Null);
            Assert.That(hubTr.Find("CacDuongQuyDao"), Is.Not.Null);
            Assert.That(hubTr.Find("CacDuongQuyDao").childCount, Is.EqualTo(8));
            Assert.That(hubTr.Find("VomBauTroiSao"), Is.Not.Null);
            Assert.That(hubTr.Find("AnhSangHeMatTroi"), Is.Not.Null);
            Assert.That(hubTr.Find("CumGiaoDienTuongTac"), Is.Not.Null);

            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Assert.That(allCanvases[i].renderMode, Is.EqualTo(RenderMode.WorldSpace),
                    $"Canvas '{allCanvases[i].name}' in MainVRScene must be WorldSpace for Cardboard VR.");
            }

            TMP_Text[] hubLabels = hubTr.Find("CumGiaoDienTuongTac").GetComponentsInChildren<TMP_Text>(true);
            Assert.That(hubLabels.Length, Is.GreaterThanOrEqualTo(12));
            for (int i = 0; i < hubLabels.Length; i++)
            {
                Assert.That(hubLabels[i].font, Is.Not.Null);
                Assert.That(hubLabels[i].font.name, Is.EqualTo(VietnameseFontName));
            }

            // 2. Aim gaze at Earth -> verify hover + press Xbox A (buttonSouth) -> opens InfoPanel immediately & suppresses Dwell
            OrbitalPlanetInteractable earth = FindPlanet(hubCtrl, "earth");
            Assert.That(earth, Is.Not.Null);

            AimCameraAt(earth.transform.position);
            detector.DetectOnce();
            yield return null;

            Assert.That(detector.CurrentDetection.IsValidTarget, Is.True);
            Assert.That(detector.CurrentDetection.Category, Is.EqualTo(OrbitalGazeTargetCategory.Gameplay3D));
            Assert.That(earth.IsHovered, Is.True);

            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;

            Assert.That(hubCtrl.SelectedPlanet, Is.SameAs(earth));
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Trái Đất"));
            Assert.That(infoPanel.InternationalNameText.text, Does.Contain("Earth").And.Contain("3"));
            Assert.That(infoPanel.MeanDiameterText.text, Does.Contain("12.742,0 km"));
            Assert.That(infoPanel.FactsText.text, Does.Contain("70%"));
            Assert.That(inputRouter.IsGazeDwellSuppressed, Is.True);

            // 3. Switch gaze to Saturn -> Dwell must remain suppressed until cleared, then Dwell completes selection to Saturn
            OrbitalPlanetInteractable saturn = FindPlanet(hubCtrl, "saturn");
            Assert.That(saturn, Is.Not.Null);

            AimCameraAt(saturn.transform.position);
            detector.DetectOnce();
            yield return null;

            Assert.That(saturn.IsHovered, Is.True);
            Assert.That(earth.IsHovered, Is.False);
            Assert.That(coordinator.CurrentProgress, Is.EqualTo(0f));

            // Accelerate dwell duration cleanly for fast PlayMode test and clear physical suppression
            inputRouter.SetGazeDwellDuration(0.25f);
            inputRouter.ClearDwellSuppression();

            float startTime = Time.unscaledTime;
            while (hubCtrl.SelectedPlanet != saturn && Time.unscaledTime - startTime < 2.0f)
            {
                AimCameraAt(saturn.transform.position);
                detector.DetectOnce();
                yield return null;
            }

            Assert.That(hubCtrl.SelectedPlanet, Is.SameAs(saturn), "Gaze Dwell on Saturn should complete selection cleanly.");
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Sao Thổ"));
            Assert.That(earth.IsSelected, Is.False);
            Assert.That(saturn.IsSelected, Is.True);

            // 4. Aim at "ĐÓNG THÔNG TIN" close control on PlanetInfoCanvas & trigger Xbox A -> panel closes cleanly
            OrbitalPlanetPanelCloseInteractable closeInteractable = infoPanel.CloseInteractable;
            Assert.That(closeInteractable, Is.Not.Null);
            AimCameraAt(closeInteractable.transform.position);
            detector.DetectOnce();
            yield return null;

            Assert.That(detector.CurrentDetection.Category, Is.EqualTo(OrbitalGazeTargetCategory.Gameplay3D));
            Assert.That(detector.CurrentDetection.TargetGameObject, Is.SameAs(closeInteractable.gameObject));

            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;

            Assert.That(infoPanel.IsOpen, Is.False);
            Assert.That(hubCtrl.SelectedPlanet, Is.Null);
            Assert.That(saturn.IsSelected, Is.False);

            // 5. Press Xbox B (buttonEast) -> returns to VR Menu cleanly, hides Hub, pauses orbits, keeps XR Running
            float orbitAngleOnPause = orbitCtrl.GetCurrentOrbitAngle(4);
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(orbitCtrl.IsPaused, Is.True);
            Assert.That(primaryMgr.IsRunning, Is.True);

            // Wait several frames while paused -> paused orbit angle must remain frozen
            for (int f = 0; f < 6; f++)
            {
                yield return null;
            }
            Assert.That(orbitCtrl.GetCurrentOrbitAngle(4), Is.EqualTo(orbitAngleOnPause).Within(0.0001f));

            // 6. Re-enter Gameplay ("VÀO KHÁM PHÁ") -> restores Hub with ZERO duplicate systems and resumes orbits
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(orbitCtrl.IsPaused, Is.False);
            Assert.That(infoPanel.IsOpen, Is.False);
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            for (int f = 0; f < 5; f++)
            {
                yield return null;
            }
            Assert.That(orbitCtrl.GetCurrentOrbitAngle(4), Is.GreaterThan(orbitAngleOnPause));

            // Select Jupiter cleanly after re-entry
            OrbitalPlanetInteractable jupiter = FindPlanet(hubCtrl, "jupiter");
            AimCameraAt(jupiter.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Sao Mộc"));

            // 7. Return to Menu (Xbox B), then trigger "THOÁT VR" -> safe XR shutdown & PreFlightScene return works end-to-end
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(infoPanel.IsOpen, Is.False);

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            ExecuteEvents.Execute<ISubmitHandler>(btnExitVr.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);

            int exitFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.PreFlightSceneName && exitFrames++ < 180)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName));
            Assert.That(primaryMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(primaryMgr.IsRunning, Is.False);
        }

        [UnityTest]
        public IEnumerator MainVRScene_MoonEllipticalOrbitsAndEarthDayNightToggle_WorkEndToEnd()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var orbitCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);
            var surfaceCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalEarthSurfaceController>(FindObjectsInactive.Include);
            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var journeyHud = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyHUD>(FindObjectsInactive.Include);

            Assert.That(surfaceCtrl, Is.Not.Null);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(journeyHud, Is.Not.Null);

            var (btnExplore, btnExitVr) = FindMenuButtons();
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(hubCtrl.Planets.Length, Is.EqualTo(8));
            Assert.That(orbitCtrl.EntryCount, Is.EqualTo(8));
            Assert.That(hubCtrl.HubContentRoot.transform.Find("CacDuongQuyDao").childCount, Is.EqualTo(8));

            // Verify Hub Earth Moon_Earth elliptical rig & moving around Earth on elliptical orbit
            OrbitalPlanetInteractable earth = FindPlanet(hubCtrl, "earth");
            Assert.That(earth, Is.Not.Null);
            var hubMoonRig = earth.GetComponentInChildren<OrbitalSatelliteEllipseRig>(true);
            Assert.That(hubMoonRig, Is.Not.Null, "Earth must host Moon_Earth elliptical rig in Solar System Hub.");
            Assert.That(hubMoonRig.OrbitPathLine, Is.Not.Null);
            Assert.That(hubMoonRig.OrbitPathLine.loop, Is.True);
            Assert.That(hubMoonRig.Eccentricity, Is.GreaterThanOrEqualTo(0.25f));

            float initialHubMoonPhase = hubMoonRig.CurrentPhaseDegrees;
            Vector3 initialHubMoonLocal = hubMoonRig.SatelliteTransform.localPosition;
            for (int f = 0; f < 10; f++)
            {
                yield return null;
            }
            Assert.That(hubMoonRig.CurrentPhaseDegrees, Is.Not.EqualTo(initialHubMoonPhase));
            Assert.That(Vector3.Distance(hubMoonRig.SatelliteTransform.localPosition, initialHubMoonLocal), Is.GreaterThan(0.005f));

            // Select Saturn -> Earth Daymap/Nightmap toggle must be hidden
            OrbitalPlanetInteractable saturn = FindPlanet(hubCtrl, "saturn");
            hubCtrl.SelectPlanet(saturn);
            yield return null;
            Assert.That(infoPanel.EarthSurfaceModeInteractable, Is.Not.Null);
            Assert.That(infoPanel.EarthSurfaceModeInteractable.gameObject.activeSelf, Is.False);

            // Select Earth -> Earth Daymap/Nightmap toggle visible, starts in Daymap
            hubCtrl.SelectPlanet(earth);
            yield return null;
            Assert.That(infoPanel.EarthSurfaceModeInteractable.gameObject.activeSelf, Is.True);
            Assert.That(surfaceCtrl.IsNightMap, Is.False);
            Assert.That(infoPanel.EarthSurfaceModeInteractable.GetComponentInChildren<TMP_Text>().text, Does.Contain("Daymap"));

            // Toggle on PlanetInfoPanel -> switches Hub Earth to Mat_Planet_Earth_Night
            infoPanel.EarthSurfaceModeInteractable.OnGazeActivate();
            yield return null;
            Assert.That(surfaceCtrl.IsNightMap, Is.True);
            Renderer hubEarthRenderer = earth.transform.Find("TrucNghieng/KhoiHinhAnh").GetComponent<Renderer>();
            Assert.That(hubEarthRenderer.sharedMaterial, Is.SameAs(surfaceCtrl.EarthNightMaterial));
            Assert.That(infoPanel.EarthSurfaceModeInteractable.GetComponentInChildren<TMP_Text>().text, Does.Contain("Nightmap"));

            // Enter Space Journey from PlanetInfoPanel -> Earth diorama inherits Nightmap & Moon orbits Earth elliptically
            infoPanel.StartJourneyInteractable.OnGazeActivate();
            float enterStart = Time.unscaledTime;
            while ((!journeyCtrl.IsJourneyActive || journeyCtrl.IsTransitioning) && Time.unscaledTime - enterStart < 4.0f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.True);
            Assert.That(journeyCtrl.IsTransitioning, Is.False);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("earth"));
            Assert.That(journeyHud.EarthSurfaceModeButton, Is.Not.Null);
            Assert.That(journeyHud.EarthSurfaceModeButton.gameObject.activeSelf, Is.True);
            Assert.That(journeyHud.EarthSurfaceModeButton.GetComponentInChildren<TMP_Text>().text, Does.Contain("Nightmap"));

            Transform journeyTr = journeyCtrl.JourneyContentRoot.transform;
            MeshRenderer journeyEarthRenderer = journeyTr.Find("GocMoHinhHanhTrinh/TrucNghiengHanhTinh/HanhTinhHanhTrinh").GetComponent<MeshRenderer>();
            Assert.That(journeyEarthRenderer.sharedMaterial, Is.SameAs(surfaceCtrl.EarthNightMaterial));

            MeshRenderer journeyMoon = journeyTr.Find("CumVeTinhHanhTrinh/VeTinhMau_0").GetComponent<MeshRenderer>();
            GameObject journeyMoonOrbitLine = journeyTr.Find("CumVeTinhHanhTrinh/QuyDaoElipMatTrang").gameObject;
            Assert.That(journeyMoon.gameObject.activeSelf, Is.True);
            Assert.That(journeyMoonOrbitLine.activeSelf, Is.True);

            Vector3 jMoonStartPos = journeyMoon.transform.position;
            for (int f = 0; f < 10; f++)
            {
                yield return null;
            }
            Assert.That(Vector3.Distance(journeyMoon.transform.position, jMoonStartPos), Is.GreaterThan(0.01f),
                "Earth companion Moon must revolve around Earth in Space Journey rather than standing still.");

            // Toggle Daymap/Nightmap live inside Space Journey HUD -> returns Earth to Daymap everywhere
            journeyHud.EarthSurfaceModeButton.OnGazeActivate();
            yield return null;
            Assert.That(surfaceCtrl.IsNightMap, Is.False);
            Assert.That(journeyEarthRenderer.sharedMaterial, Is.SameAs(surfaceCtrl.EarthDayMaterial));
            Assert.That(hubEarthRenderer.sharedMaterial, Is.SameAs(surfaceCtrl.EarthDayMaterial));
            Assert.That(journeyHud.EarthSurfaceModeButton.GetComponentInChildren<TMP_Text>().text, Does.Contain("Daymap"));

            // Navigate to Mars in Journey -> Earth surface toggle hides cleanly & Journey Moon orbit guide hides
            journeyHud.NextPlanetButton.OnGazeActivate();
            float nextPlanetStart = Time.unscaledTime;
            while ((journeyCtrl.IsTransitioning || journeyCtrl.CurrentDestination.DestinationId != "mars") && Time.unscaledTime - nextPlanetStart < 4.0f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsTransitioning, Is.False);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));
            Assert.That(journeyHud.EarthSurfaceModeButton.gameObject.activeSelf, Is.False);
            Assert.That(journeyMoonOrbitLine.activeSelf, Is.False);

            // Exit Journey -> Return to Menu -> Exit VR cleanly
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            float exitJourneyStart = Time.unscaledTime;
            while ((journeyCtrl.IsJourneyActive || journeyCtrl.IsTransitioning) && Time.unscaledTime - exitJourneyStart < 4.0f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);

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
        }
    }
}
#endif
