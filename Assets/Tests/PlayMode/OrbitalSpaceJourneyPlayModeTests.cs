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
    /// End-to-end PlayMode integration test for ORBITAL Phase 2.1 Space Journey (<c>HÀNH TRÌNH VŨ TRỤ</c>).
    /// Verifies Hub -> Earth InfoPanel -> "BẮT ĐẦU HÀNH TRÌNH" -> Fade transition -> Viewpoint navigation ->
    /// Prop on-demand switching -> Planet wrapping -> Xbox B return to Hub -> Re-entry -> Return button ->
    /// Menu -> "THOÁT VR" safe XR shutdown back to PreFlightScene.
    /// </summary>
    public sealed class OrbitalSpaceJourneyPlayModeTests : InputTestFixture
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
                if (label.text.IndexOf("BƯỚC VÀO HÀNH TRÌNH VR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    label.text.IndexOf("VÀO KHÁM PHÁ", StringComparison.OrdinalIgnoreCase) >= 0) explore = buttons[i];
                else if (label.text.IndexOf("THOÁT VR", StringComparison.OrdinalIgnoreCase) >= 0) exitVr = buttons[i];
            }
            return (explore, exitVr);
        }

        private static OrbitalPlanetInteractable FindPlanet(OrbitalSolarSystemHubController hubCtrl, string planetId)
        {
            foreach (OrbitalPlanetInteractable p in hubCtrl.Planets)
            {
                if (p != null && p.Definition != null && string.Equals(p.Definition.PlanetId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    return p;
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

        private static IEnumerator WaitUntilTransitionCompletes(OrbitalJourneyController journeyCtrl)
        {
            float start = Time.unscaledTime;
            while (journeyCtrl.IsTransitioning && Time.unscaledTime - start < 4.0f)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsTransitioning, Is.False, "Journey transition timed out.");
        }

        [UnityTest]
        public IEnumerator PlayMode_SpaceJourney_FullLoop_SelectStartFadeExploreSwitchReturnAndSafeExit()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            OrbitalXRSessionManager xrMgr = OrbitalXRSessionManager.Instance;
            Assert.That(xrMgr, Is.Not.Null);
            Assert.That(xrMgr.IsRunning, Is.True);

            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            var inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            var director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);

            Assert.That(hubCtrl, Is.Not.Null);
            Assert.That(infoPanel, Is.Not.Null);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(journeyCtrl.JourneyHud, Is.Not.Null);
            Assert.That(journeyCtrl.TransitionController, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);
            Assert.That(inputRouter, Is.Not.Null);
            Assert.That(director, Is.Not.Null);

            // Initially in VR Menu -> Journey stays cleanly inactive
            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(journeyCtrl.JourneyContentRoot.activeSelf, Is.False);

            // Enter Gameplay Hub
            var (btnExplore, btnExitVr) = FindMenuButtons();
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // 1. Select Earth via Gaze + Xbox A -> open InfoPanel -> aim at "BẮT ĐẦU HÀNH TRÌNH" -> trigger Xbox A
            OrbitalPlanetInteractable earth = FindPlanet(hubCtrl, "earth");
            Assert.That(earth, Is.Not.Null);
            AimCameraAt(earth.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;
            Assert.That(infoPanel.IsOpen, Is.True);

            OrbitalGazeActionButton startJourneyBtn = infoPanel.StartJourneyInteractable;
            Assert.That(startJourneyBtn, Is.Not.Null);
            AimCameraAt(startJourneyBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Assert.That(detector.CurrentDetection.TargetGameObject, Is.SameAs(startJourneyBtn.gameObject));

            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            Assert.That(journeyCtrl.IsJourneyActive, Is.True);
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("earth"));
            Assert.That(xrMgr.IsRunning, Is.True, "XR session must remain active during Hub -> Journey transition.");

            // Check WorldSpace Canvas compliance & Inter-Vietnamese SDF fonts on active Journey HUD
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Assert.That(allCanvases[i].renderMode, Is.EqualTo(RenderMode.WorldSpace));
            }
            TMP_Text[] journeyTexts = journeyCtrl.JourneyHud.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < journeyTexts.Length; i++)
            {
                Assert.That(journeyTexts[i].font, Is.Not.Null);
                Assert.That(journeyTexts[i].font.name, Is.EqualTo(VietnameseFontName));
            }

            // 2. Use Gaze Dwell on Topic 3 ("KHÁM PHÁ KHOA HỌC") -> verifies Dwell works in Journey + activates ISS
            inputRouter.SetGazeDwellDuration(0.25f);
            inputRouter.ClearDwellSuppression();
            OrbitalGazeActionButton topicScience = journeyCtrl.JourneyHud.TopicScienceButton;
            float dwellStart = Time.unscaledTime;
            while (journeyCtrl.CurrentViewpointIndex != 2 && Time.unscaledTime - dwellStart < 3.0f)
            {
                AimCameraAt(topicScience.transform.position);
                detector.DetectOnce();
                yield return null;
            }
            yield return WaitUntilTransitionCompletes(journeyCtrl);
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(2));
            Assert.That(journeyCtrl.JourneyHud.PropBadgeText.text, Does.Contain("ISS"));

            // 3. Click Next Planet via Xbox A -> Earth -> Mars (no duplicate Journey objects)
            OrbitalGazeActionButton nextPlanetBtn = journeyCtrl.JourneyHud.NextPlanetButton;
            AimCameraAt(nextPlanetBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return WaitUntilTransitionCompletes(journeyCtrl);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(0));

            // 4. Press Xbox B (buttonEast) inside Journey -> returns to Solar System Hub, NOT directly to VR Menu
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(xrMgr.IsRunning, Is.True);

            // 5. Re-enter Journey on Saturn -> click "QUAY LẠI HỆ MẶT TRỜI" -> verify clean return & singletons
            OrbitalPlanetInteractable saturn = FindPlanet(hubCtrl, "saturn");
            AimCameraAt(saturn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return null;

            AimCameraAt(startJourneyBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return WaitUntilTransitionCompletes(journeyCtrl);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("saturn"));

            OrbitalGazeActionButton returnHubBtn = journeyCtrl.JourneyHud.ReturnHubButton;
            AimCameraAt(returnHubBtn.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalJourneyController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            // 6. Xbox B in Hub -> opens VR Menu -> "THOÁT VR" exits cleanly to PreFlightScene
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
            Assert.That(xrMgr.IsRunning, Is.False);
        }

        [UnityTest]
        public IEnumerator PlayMode_SightseeingModeToggle_HidesExhibitPlacard_PreservesSubtitlesAndDock_ThenRestores()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            var (btnExplore, _) = FindMenuButtons();
            Assert.That(btnExplore, Is.Not.Null);
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);

            Assert.That(journeyCtrl.StartJourney("saturn"), Is.True);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            OrbitalJourneyHUD hud = journeyCtrl.JourneyHud;
            Assert.That(hud, Is.Not.Null);
            VRExhibitPanelToggle panelToggle = hud.ExhibitPanelToggle;
            Assert.That(panelToggle, Is.Not.Null);
            Assert.That(panelToggle.CollapseSound, Is.Not.Null, "Collapse Sci-Fi SFX clip must be wired.");
            Assert.That(panelToggle.ExpandSound, Is.Not.Null, "Expand Sci-Fi SFX clip must be wired.");
            Assert.That(panelToggle.IsCollapsed, Is.False);
            Assert.That(panelToggle.FullExhibitPanel.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(panelToggle.CollapsedShowButton.alpha, Is.EqualTo(0f).Within(0.01f));

            // 1. Trigger "ẨN BẢNG" via Gaze/Controller activate
            AimCameraAt(panelToggle.HideGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.35f);

            Assert.That(panelToggle.IsCollapsed, Is.True);
            Assert.That(hud.IsPlacardCollapsed, Is.True);
            Assert.That(panelToggle.FullExhibitPanel.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(panelToggle.FullExhibitPanel.blocksRaycasts, Is.False);
            Assert.That(panelToggle.FullExhibitPanel.interactable, Is.False);
            Assert.That(panelToggle.FullExhibitRect.localScale.x, Is.EqualTo(0.92f).Within(0.01f));

            Assert.That(panelToggle.CollapsedShowButton.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(panelToggle.CollapsedShowButton.blocksRaycasts, Is.True);
            Assert.That(panelToggle.CollapsedShowButton.interactable, Is.True);
            Assert.That(panelToggle.CollapsedShowRect.localScale.x, Is.EqualTo(1f).Within(0.01f));

            // Lower Dock and Subtitle Bar must remain outside the collapsed panel and active
            Assert.That(hud.ReturnHubButton.gameObject.activeInHierarchy, Is.True);
            Assert.That(hud.ReturnHubButton.Interactable, Is.True);
            Assert.That(hud.SubtitleText.transform.IsChildOf(panelToggle.FullExhibitRect), Is.False);
            Assert.That(hud.ReturnHubButton.transform.IsChildOf(panelToggle.FullExhibitRect), Is.False);

            // 2. Trigger "HIỆN BẢNG" via Gaze/Controller activate
            AimCameraAt(panelToggle.ShowGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.35f);

            Assert.That(panelToggle.IsCollapsed, Is.False);
            Assert.That(hud.IsPlacardCollapsed, Is.False);
            Assert.That(panelToggle.FullExhibitPanel.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(panelToggle.FullExhibitPanel.blocksRaycasts, Is.True);
            Assert.That(panelToggle.FullExhibitPanel.interactable, Is.True);
            Assert.That(panelToggle.FullExhibitRect.localScale.x, Is.EqualTo(1f).Within(0.01f));
            Assert.That(panelToggle.CollapsedShowButton.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(panelToggle.CollapsedShowButton.blocksRaycasts, Is.False);
        }

        [UnityTest]
        public IEnumerator PlayMode_AudioTourController_PlayPause_StatusPillFade_AndPlanetSwitchReset()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            var (btnExplore, _) = FindMenuButtons();
            Assert.That(btnExplore, Is.Not.Null);
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);

            Assert.That(journeyCtrl.StartJourney("earth"), Is.True);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            OrbitalJourneyHUD hud = journeyCtrl.JourneyHud;
            Assert.That(hud, Is.Not.Null);
            VRAudioTourController audioTour = hud.AudioTourController;
            Assert.That(audioTour, Is.Not.Null);
            Assert.That(audioTour.PlayIconSprite, Is.Not.Null);
            Assert.That(audioTour.PauseIconSprite, Is.Not.Null);
            Assert.That(audioTour.ProgressFill, Is.Not.Null);
            Assert.That(audioTour.ProgressFill.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(audioTour.StatusPill, Is.Not.Null);
            Assert.That(audioTour.SubtitleCanvasGroup, Is.Not.Null);

            // Ensure playing state regardless of PlayerPrefs
            if (!audioTour.IsPlaying)
            {
                AimCameraAt(audioTour.PlayPauseGazeButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
            }

            yield return new WaitForSecondsRealtime(0.40f);
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Playing));
            Assert.That(audioTour.ButtonLabel.text, Is.EqualTo(VRAudioTourController.PlayingLabel));
            Assert.That(audioTour.ButtonIcon.sprite, Is.SameAs(audioTour.PauseIconSprite));
            Assert.That(audioTour.StatusPill.alpha, Is.EqualTo(1f).Within(0.05f));
            Assert.That(audioTour.SubtitleCanvasGroup.alpha, Is.EqualTo(1f).Within(0.05f));
            Assert.That(audioTour.StatusPillText.text, Does.StartWith("ĐANG PHÁT • "));
            Assert.That(audioTour.ProgressFill.fillAmount, Is.GreaterThan(0.01f));

            // 1. Pause via Gaze + Xbox A -> fades out statusPill & subtitles
            AimCameraAt(audioTour.PlayPauseGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.40f);
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Paused));
            Assert.That(audioTour.ButtonLabel.text, Is.EqualTo(VRAudioTourController.IdleLabel));
            Assert.That(audioTour.ButtonIcon.sprite, Is.SameAs(audioTour.PlayIconSprite));
            Assert.That(audioTour.StatusPill.alpha, Is.EqualTo(0f).Within(0.05f));
            Assert.That(audioTour.SubtitleCanvasGroup.alpha, Is.EqualTo(0f).Within(0.05f));

            // 2. Resume via Gaze + Xbox A
            AimCameraAt(audioTour.PlayPauseGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.40f);
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Playing));
            Assert.That(audioTour.StatusPill.alpha, Is.EqualTo(1f).Within(0.05f));

            // 3. Switch to Mars -> cleanly resets narration and loads Mars subtitle track
            AimCameraAt(hud.NextPlanetButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));
            Assert.That(audioTour.SubtitleText.text, Does.StartWith("Phụ đề:"));
        }

        [UnityTest]
        public IEnumerator PlayMode_AutoSubtitleManager_StaysVisibleDuringSightseeingMode_AndFadesOutOnPause()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            yield return EnterMainVrSceneClean();

            var (btnExplore, _) = FindMenuButtons();
            Assert.That(btnExplore, Is.Not.Null);
            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;

            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(detector, Is.Not.Null);

            Assert.That(journeyCtrl.StartJourney("saturn"), Is.True);
            yield return WaitUntilTransitionCompletes(journeyCtrl);

            OrbitalJourneyHUD hud = journeyCtrl.JourneyHud;
            Assert.That(hud, Is.Not.Null);
            VRAutoSubtitleManager subMgr = hud.AutoSubtitleManager;
            VRAudioTourController audioTour = hud.AudioTourController;
            VRExhibitPanelToggle panelToggle = hud.ExhibitPanelToggle;
            Assert.That(subMgr, Is.Not.Null);
            Assert.That(audioTour, Is.Not.Null);
            Assert.That(panelToggle, Is.Not.Null);

            Assert.That(subMgr.SubtitleCanvasGroup.blocksRaycasts, Is.False);
            Assert.That(subMgr.SubtitleCanvasGroup.interactable, Is.False);
            Assert.That(subMgr.SpeakerIcon, Is.Not.Null);
            Assert.That(subMgr.LineProgressBar, Is.Not.Null);
            Assert.That(subMgr.LineProgressBar.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));

            if (!audioTour.IsPlaying)
            {
                AimCameraAt(audioTour.PlayPauseGazeButton.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
            }

            yield return new WaitForSecondsRealtime(0.35f);
            Assert.That(subMgr.IsSpeaking, Is.True);
            Assert.That(subMgr.SubtitleCanvasGroup.alpha, Is.EqualTo(1f).Within(0.05f));
            Assert.That(subMgr.LineProgressBar.fillAmount, Is.GreaterThan(0.01f));
            Assert.That(subMgr.SubtitleText.text, Does.StartWith("Phụ đề:"));

            // 1. Activate "ẨN BẢNG" (Sightseeing Mode): placard hides while subtitles remain visible
            AimCameraAt(panelToggle.HideGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.30f);
            Assert.That(panelToggle.IsCollapsed, Is.True);
            Assert.That(panelToggle.FullExhibitPanel.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(subMgr.IsSpeaking, Is.True);
            Assert.That(subMgr.SubtitleCanvasGroup.alpha, Is.EqualTo(1f).Within(0.05f));

            // 2. Restore panel then Pause Audio Guide -> subtitles fade smoothly out to 0 over 0.30s
            AimCameraAt(panelToggle.ShowGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);
            yield return new WaitForSecondsRealtime(0.30f);

            AimCameraAt(audioTour.PlayPauseGazeButton.transform.position);
            detector.DetectOnce();
            yield return null;
            Press(gamepad.buttonSouth);
            yield return null;
            Release(gamepad.buttonSouth);

            yield return new WaitForSecondsRealtime(0.40f);
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Paused));
            Assert.That(subMgr.IsSpeaking, Is.False);
            Assert.That(subMgr.SubtitleCanvasGroup.alpha, Is.EqualTo(0f).Within(0.05f));
        }

        [UnityTest]
        public IEnumerator PlayMode_StartJourneyFromSaturnInfoPanel_ShowsExhibitPlacardFullScaleAndPlaysVoiceAudio()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            int prevAudioGuide = PlayerPrefs.GetInt("ORBITAL.Museum.AudioGuideEnabled", 1);
            PlayerPrefs.SetInt("ORBITAL.Museum.AudioGuideEnabled", 1);

            try
            {
                yield return EnterMainVrSceneClean();

                var (btnExplore, _) = FindMenuButtons();
                Assert.That(btnExplore, Is.Not.Null);
                ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                yield return null;

                var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
                var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
                var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
                var detector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
                Assert.That(hubCtrl, Is.Not.Null);
                Assert.That(infoPanel, Is.Not.Null);
                Assert.That(journeyCtrl, Is.Not.Null);
                Assert.That(detector, Is.Not.Null);

                OrbitalPlanetInteractable saturn = FindPlanet(hubCtrl, "saturn");
                Assert.That(saturn, Is.Not.Null);
                AimCameraAt(saturn.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return null;
                Assert.That(infoPanel.IsOpen, Is.True);

                OrbitalGazeActionButton startJourneyBtn = infoPanel.StartJourneyInteractable;
                Assert.That(startJourneyBtn, Is.Not.Null);
                AimCameraAt(startJourneyBtn.transform.position);
                detector.DetectOnce();
                yield return null;
                Press(gamepad.buttonSouth);
                yield return null;
                Release(gamepad.buttonSouth);
                yield return WaitUntilTransitionCompletes(journeyCtrl);

                Assert.That(journeyCtrl.IsJourneyActive, Is.True);
                Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("saturn"));

                OrbitalJourneyHUD hud = journeyCtrl.JourneyHud;
                Assert.That(hud, Is.Not.Null);
                Assert.That(hud.gameObject.activeInHierarchy, Is.True);

                GameObject hudRoot = hud.HudRoot != null ? hud.HudRoot : hud.gameObject;
                Assert.That(hudRoot.transform.lossyScale.x, Is.InRange(0.0019f, 0.003f), "Journey HUD must be at visible World-Space VR scale, never double-scaled.");

                VRLazyFollowPanel lazyFollow = hud.GetComponent<VRLazyFollowPanel>();
                Assert.That(lazyFollow, Is.Not.Null);
                Assert.That(lazyFollow.CanvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));

                VRExhibitPanelToggle panelToggle = hud.ExhibitPanelToggle;
                Assert.That(panelToggle, Is.Not.Null);
                Assert.That(panelToggle.IsCollapsed, Is.False);
                Assert.That(panelToggle.FullExhibitRect, Is.Not.Null);
                Assert.That(panelToggle.FullExhibitRect.gameObject.activeInHierarchy, Is.True);
                Assert.That(panelToggle.FullExhibitPanel.alpha, Is.EqualTo(1f).Within(0.01f));
                float placardWorldWidthMeters = panelToggle.FullExhibitRect.lossyScale.x * panelToggle.FullExhibitRect.sizeDelta.x;
                Assert.That(placardWorldWidthMeters, Is.GreaterThanOrEqualTo(1.5f), "Saturn ExhibitPlacardFrame must render at full ~1.76m museum scale.");

                VRAudioTourController audioTour = hud.AudioTourController;
                Assert.That(audioTour, Is.Not.Null);
                Assert.That(audioTour.CurrentClip, Is.Not.Null);
                Assert.That(audioTour.IsPlaying, Is.True);
                Assert.That(audioTour.AudioSource, Is.Not.Null);
                Assert.That(audioTour.AudioSource.clip, Is.SameAs(audioTour.CurrentClip));
                Assert.That(audioTour.AudioSource.isPlaying, Is.True);
            }
            finally
            {
                PlayerPrefs.SetInt("ORBITAL.Museum.AudioGuideEnabled", prevAudioGuide);
            }
        }
    }
}
#endif
