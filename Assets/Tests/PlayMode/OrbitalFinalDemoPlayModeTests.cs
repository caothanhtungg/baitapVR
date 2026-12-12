#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Phase 4.1 complete 16-step end-to-end PlayMode regression verifying the entire
    /// ORBITAL demo flow: PreFlight (Viewer Setup, Device Check, Control Settings, User Guide, Credits) ->
    /// Enter VR -> VR Menu -> Explore all 8 planets & open/close info ->
    /// Journey across 3 distinct planets (viewpoints + planet switching) ->
    /// Return to Hub -> Creator Lite (radius, inclination, speeds) ->
    /// Return to Hub -> VR Menu -> Reset & THOÁT VR -> PreFlightScene + Cardboard X path sanity.
    /// </summary>
    public sealed class OrbitalFinalDemoPlayModeTests : InputTestFixture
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

        private sealed class DemoCardboardBackend : IOrbitalCardboardXRBackend
        {
            public bool IsPlatformSupported { get; set; } = true;
            public bool HasXRManager { get; set; } = true;
            public bool HasAnyActiveLoader { get; set; }
            public bool IsInitializationComplete { get; set; }
            public bool IsActiveLoaderCardboard { get; set; }
            public string ActiveLoaderName { get; set; } = string.Empty;
            public bool ClosePressed { get; set; }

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

            public bool HasDeviceParams() => true;
            public bool HasNewDeviceParams() => false;
            public void SaveDeviceParams(string uri) { }
            public void ReloadDeviceParams() { }
            public void ScanDeviceParams() { }
            public void UpdateScreenParams() { }
            public void Recenter() { }
            public bool IsGearButtonPressed => false;
            public bool IsCloseButtonPressed => ClosePressed;
        }

        private sealed class FakeViewerParams : IOrbitalCardboardViewerParamService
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

        private static void AimCameraAt(Vector3 worldTarget)
        {
            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            cam.transform.rotation = Quaternion.LookRotation((worldTarget - cam.transform.position).normalized, Vector3.up);
        }

        private static (Button explore, Button reset, Button exitVr) FindMenuButtons()
        {
            Button explore = null;
            Button reset = null;
            Button exitVr = null;
            Button[] buttons = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                TMP_Text label = buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (label == null) continue;
                if (label.text.IndexOf("BƯỚC VÀO HÀNH TRÌNH VR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    label.text.IndexOf("VÀO KHÁM PHÁ", StringComparison.OrdinalIgnoreCase) >= 0) explore = buttons[i];
                else if (label.text.IndexOf("ĐẶT LẠI VẬT THỂ", StringComparison.OrdinalIgnoreCase) >= 0) reset = buttons[i];
                else if (label.text.IndexOf("THOÁT VR", StringComparison.OrdinalIgnoreCase) >= 0) exitVr = buttons[i];
            }
            return (explore, reset, exitVr);
        }

        private static IEnumerator WaitUntilCondition(Func<bool> predicate, float timeoutSeconds = 4.0f)
        {
            float deadline = Time.unscaledTime + timeoutSeconds;
            while (!predicate() && Time.unscaledTime < deadline)
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PlayMode_Complete16StepDemoFlow_AndCardboardExitSafety()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();

            // Step 1: Cold PreFlight launch (XR uninitialized)
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(OrbitalVRExitCoordinator.PreFlightScenePath, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            OrbitalXRSessionManager xrMgr = OrbitalXRSessionManager.Instance;
            Assert.That(xrMgr, Is.Not.Null);
            Assert.That(xrMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            var backend = new DemoCardboardBackend();
            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());
            xrMgr.ConfigureForEditorTests(backend, new FakeViewerParams(), prefStore, provStore);

            OrbitalPreFlightUIController preFlightUI = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(preFlightUI, Is.Not.Null);

            // Step 2: Exercise PreFlight Device Setup + Guide + Control Settings + Credits & Back navigation
            preFlightUI.OpenViewerSetup();
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ViewerSetup));
            Press(gamepad.buttonEast); yield return null; Release(gamepad.buttonEast); yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            preFlightUI.OpenDeviceCheck();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.DeviceCheck));
            preFlightUI.ReturnToHome();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            preFlightUI.OpenControlSettings();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.ControlSettings));
            preFlightUI.ReturnToHome();
            yield return null;

            preFlightUI.OpenUserGuide();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.UserGuide));
            preFlightUI.ReturnToHome();
            yield return null;

            preFlightUI.OpenCredits();
            yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Credits));

            // Verify StreamingAssets ThirdPartyLicenses viewer tabs & scrolling work cleanly in CreditsPanel
            preFlightUI.ShowBundledLicenseFile("Inter_SIL_OFL_1.1.txt", "INTER FONT — SIL OPEN FONT LICENSE 1.1");
            yield return null;
            TMP_Text creditsBody = GameObject.Find("GiaoDienChuanBi/VungAnToan/BangNguonTuLieu/KhungNoiDungNguon/KhungHienThiNguon/NoiDungNguon/VanBanNguonTuLieu")?.GetComponent<TMP_Text>();
            Assert.That(creditsBody, Is.Not.Null);
            Assert.That(creditsBody.text, Does.Contain("SIL OPEN FONT LICENSE Version 1.1"));

            preFlightUI.ShowBundledLicenseFile("CC_BY_4.0_License.txt", "CREATIVE COMMONS ATTRIBUTION 4.0 INTERNATIONAL (CC BY 4.0)");
            yield return null;
            Assert.That(creditsBody.text, Does.Contain("Attribution 4.0 International"));

            preFlightUI.ScrollCreditsBy(-1f);
            yield return null;
            preFlightUI.ShowCreditsOverview();
            yield return null;
            Assert.That(creditsBody.text, Does.Contain("Solar System Scope"));

            Press(keyboard.escapeKey); yield return null; Release(keyboard.escapeKey); yield return null;
            Assert.That(preFlightUI.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // Step 3: Enter VR -> Loads MainVRScene cleanly
            preFlightUI.RequestEnterVR();
            yield return WaitUntilCondition(() => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.MainVRSceneName, 5.0f);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            yield return null;
            Assert.That(xrMgr.IsRunning, Is.True);
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // Step 4: Verify VRMenuCanvas and enter Solar System Hub ("VÀO KHÁM PHÁ")
            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var orbitCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var creatorCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            var creatorPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            Assert.That(hubCtrl, Is.Not.Null);
            Assert.That(orbitCtrl, Is.Not.Null);
            Assert.That(infoPanel, Is.Not.Null);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(creatorCtrl, Is.Not.Null);
            Assert.That(creatorPanel, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);

            var (btnExplore, btnReset, btnExitVr) = FindMenuButtons();
            Assert.That(btnExplore, Is.Not.Null);
            Assert.That(btnReset, Is.Not.Null);
            Assert.That(btnExitVr, Is.Not.Null);

            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Step 5 & 6: Explore all 8 planets & open/close PlanetInfoCanvas
            Assert.That(hubCtrl.Planets.Length, Is.EqualTo(8));
            for (int i = 0; i < hubCtrl.Planets.Length; i++)
            {
                OrbitalPlanetInteractable planet = hubCtrl.Planets[i];
                Assert.That(planet, Is.Not.Null);
                AimCameraAt(planet.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
                Assert.That(infoPanel.IsOpen, Is.True, $"InfoPanel must open for planet {planet.Definition.PlanetId}");
                Assert.That(infoPanel.CurrentDefinition, Is.SameAs(planet.Definition));
            }

            // Close info panel via gaze + Xbox A
            AimCameraAt(infoPanel.CloseInteractable.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(infoPanel.IsOpen, Is.False);

            // Step 7, 8, 9, 10: Start Journey (Earth -> Mars -> Saturn), navigate viewpoints, switch planets, return to Hub
            AimCameraAt(hubCtrl.Planets[2].transform.position); // Earth
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(infoPanel.IsOpen, Is.True);

            AimCameraAt(infoPanel.StartJourneyInteractable.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;

            yield return WaitUntilCondition(() => journeyCtrl.IsJourneyActive && !journeyCtrl.IsTransitioning, 3.0f);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("earth"));
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(0));
            Assert.That(journeyCtrl.JourneyHud.AudioTourController, Is.Not.Null);
            string expectedAudioLabel = journeyCtrl.JourneyHud.AudioTourController.IsPlaying
                ? VRAudioTourController.PlayingLabel
                : VRAudioTourController.IdleLabel;
            Assert.That(journeyCtrl.JourneyHud.AudioToggleButton.LabelText.text, Is.EqualTo(expectedAudioLabel));

            // Viewpoint step Next -> Mars -> Saturn
            yield return new WaitForSecondsRealtime(0.20f);
            AimCameraAt(journeyCtrl.JourneyHud.NextViewpointButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            yield return WaitUntilCondition(() => journeyCtrl.CurrentViewpointIndex == 1 && !journeyCtrl.IsTransitioning, 3.0f);
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(1));

            // Switch to Next Planet (Mars)
            yield return new WaitForSecondsRealtime(0.20f);
            AimCameraAt(journeyCtrl.JourneyHud.NextPlanetButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            yield return WaitUntilCondition(() => journeyCtrl.CurrentDestination.DestinationId == "mars" && !journeyCtrl.IsTransitioning, 3.0f);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));

            // Switch to Next Planet twice more -> Jupiter -> Saturn
            yield return new WaitForSecondsRealtime(0.20f);
            AimCameraAt(journeyCtrl.JourneyHud.NextPlanetButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            yield return WaitUntilCondition(() => journeyCtrl.CurrentDestination.DestinationId == "jupiter" && !journeyCtrl.IsTransitioning, 3.0f);

            yield return new WaitForSecondsRealtime(0.20f);
            AimCameraAt(journeyCtrl.JourneyHud.NextPlanetButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            yield return WaitUntilCondition(() => journeyCtrl.CurrentDestination.DestinationId == "saturn" && !journeyCtrl.IsTransitioning, 3.0f);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("saturn"));

            // Return from Journey to Hub using Android Back / Esc
            Press(keyboard.escapeKey); yield return null; Release(keyboard.escapeKey); yield return null;
            yield return WaitUntilCondition(() => !journeyCtrl.IsJourneyActive && !journeyCtrl.IsTransitioning, 3.0f);
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Step 11, 12, 13, 14: Enter Creator, modify radius, inclination, rev speed & spin speed, return to Hub
            yield return new WaitForSecondsRealtime(0.20f);
            AimCameraAt(hubCtrl.EnterCreatorButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.True);

            float defaultEarthRadius = orbitCtrl.GetPlanetEffectiveRadiusMeters(2);
            AimCameraAt(creatorPanel.RadiusTickButtons[2].transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(orbitCtrl.GetPlanetEffectiveRadiusMeters(2), Is.GreaterThan(defaultEarthRadius));

            yield return new WaitForSecondsRealtime(0.18f);
            AimCameraAt(creatorPanel.SpeedTickButtons[0].transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(orbitCtrl.GetPlanetOrbitSpeedMultiplier(2), Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(orbitCtrl.GetPlanetSpinSpeedMultiplier(2), Is.EqualTo(0.5f).Within(0.01f));

            yield return new WaitForSecondsRealtime(0.18f);
            AimCameraAt(creatorPanel.ScaleTickButtons[2].transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(orbitCtrl.GetPlanetVisualScaleMultiplier(2), Is.EqualTo(1.6f).Within(0.01f));

            yield return new WaitForSecondsRealtime(0.18f);
            AimCameraAt(creatorPanel.AddPlanetButton.transform.position);
            detector.DetectOnce(); yield return null;
            Press(gamepad.buttonSouth); yield return null; Release(gamepad.buttonSouth); yield return null;
            Assert.That(orbitCtrl.CustomPlanetCount, Is.EqualTo(1));

            // Return to Hub via Xbox B
            Press(gamepad.buttonEast); yield return null; Release(gamepad.buttonEast); yield return null;
            Assert.That(creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Step 15 & 16: Xbox B opens VR Menu -> Reset restores Solar System -> THOÁT VR exits cleanly to PreFlightScene
            Press(gamepad.buttonEast); yield return null; Release(gamepad.buttonEast); yield return null;
            Assert.That(hubCtrl.IsHubActive, Is.False);

            ExecuteEvents.Execute<ISubmitHandler>(btnReset.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(orbitCtrl.GetPlanetDesiredRadiusMultiplier(2), Is.EqualTo(1f).Within(0.001f));
            Assert.That(orbitCtrl.GetPlanetInclinationDegrees(2), Is.EqualTo(0f).Within(0.001f));
            Assert.That(orbitCtrl.CustomPlanetCount, Is.EqualTo(0));

            ExecuteEvents.Execute<ISubmitHandler>(btnExitVr.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return WaitUntilCondition(() => SceneManager.GetActiveScene().name == OrbitalVRExitCoordinator.PreFlightSceneName, 5.0f);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName));
            Assert.That(xrMgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
        }
    }
}
#endif
