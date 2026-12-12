#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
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
    /// Verifies unmocked Unity Editor PC playability across PreFlightScene and MainVRScene:
    /// simulated Cardboard XR session entry/exit, Xbox controller & keyboard head-look in both
    /// Gaze and Standard modes, UI-context stick isolation, quick recenter, Gameplay Enter interact,
    /// and CreditsPanel PageDown/RightStick scrolling.
    /// </summary>
    public sealed class OrbitalPCEditorControlPlayModeTests : InputTestFixture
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

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            OrbitalSceneReturnInputGuard.Reset();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        [UnityTearDown]
        public IEnumerator TearDownPlayMode()
        {
            OrbitalSceneReturnInputGuard.Reset();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            OrbitalXRSessionManager[] managers = UnityEngine.Object.FindObjectsByType<OrbitalXRSessionManager>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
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

        private static IEnumerator LoadPreFlightCleanRoutine()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(
                OrbitalVRExitCoordinator.PreFlightScenePath,
                LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
        }

        private static Button FindButtonByName(string objectName)
        {
            Button[] buttons = UnityEngine.Object.FindObjectsByType<Button>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && string.Equals(buttons[i].gameObject.name, objectName, StringComparison.Ordinal))
                {
                    return buttons[i];
                }
            }

            return null;
        }

        private static Button FindButtonByLabel(string labelSubstring)
        {
            Button[] buttons = UnityEngine.Object.FindObjectsByType<Button>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null)
                {
                    continue;
                }

                TMP_Text label = buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (label != null &&
                    !string.IsNullOrEmpty(label.text) &&
                    label.text.IndexOf(labelSubstring, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return buttons[i];
                }
            }

            return null;
        }

        private static IEnumerator WaitUnscaledSeconds(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                yield return null;
            }
        }

        private IEnumerator HoldKeyboardKeyDuration(UnityEngine.InputSystem.Controls.KeyControl key, float seconds)
        {
            Press(key);
            yield return WaitUnscaledSeconds(seconds);
            Release(key);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayMode_PreFlightSpaceBackdrop_AnimatesStarsPlanetsEmblemAndParallaxSmoothly()
        {
            yield return LoadPreFlightCleanRoutine();

            Camera cam = GameObject.Find("CameraManHinhCho")?.GetComponent<Camera>();
            Assert.That(cam, Is.Not.Null);
            Assert.That(cam.clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
            Assert.That(cam.orthographic, Is.False);
            Assert.That(cam.cullingMask, Is.Not.EqualTo(0));

            GameObject backdrop = GameObject.Find("NenVuTru3D");
            GameObject starDome = GameObject.Find("NenVuTru3D/VomBauTroiSao");
            GameObject earthBody = GameObject.Find("NenVuTru3D/CumTraiDatNen/KhoiTraiDat");
            GameObject earthClouds = GameObject.Find("NenVuTru3D/CumTraiDatNen/LopMayTraiDat");
            GameObject saturnBody = GameObject.Find("NenVuTru3D/CumSaoThoNen/KhoiSaoTho");
            GameObject saturnRings = GameObject.Find("NenVuTru3D/CumSaoThoNen/VanhDaiSaoTho");
            GameObject emblemRing = GameObject.Find("GiaoDienChuanBi/VungAnToan/BangTrangChu/VongBieuTuongORBITAL");
            ParticleSystem[] particleSystems = backdrop != null
                ? backdrop.GetComponentsInChildren<ParticleSystem>(true)
                : Array.Empty<ParticleSystem>();

            Assert.That(backdrop, Is.Not.Null);
            Assert.That(starDome, Is.Not.Null);
            Assert.That(earthBody, Is.Not.Null);
            Assert.That(earthClouds, Is.Not.Null);
            Assert.That(saturnBody, Is.Not.Null);
            Assert.That(saturnRings, Is.Not.Null);
            Assert.That(emblemRing, Is.Not.Null);
            Assert.That(particleSystems.Length, Is.GreaterThanOrEqualTo(2));

            var controller = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightBackdropController>();
            Assert.That(controller, Is.Not.Null);

            Quaternion startCamRot = cam.transform.localRotation;
            Quaternion startStarRot = starDome.transform.localRotation;
            Quaternion startEarthRot = earthBody.transform.localRotation;
            Quaternion startCloudsRot = earthClouds.transform.localRotation;
            Quaternion startSaturnRot = saturnBody.transform.localRotation;
            Quaternion startEmblemRot = emblemRing.transform.localRotation;

            // Wait >= 0.75s unscaled time so gentle celestial drift exceeds Unity Quaternion.Angle's 0.162 deg kEpsilon deadzone.
            float waited = 0f;
            int waitFrames = 0;
            while (waited < 0.75f && waitFrames++ < 400)
            {
                waited += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                yield return null;
            }

            float camDelta = Quaternion.Angle(cam.transform.localRotation, startCamRot);
            float starDelta = Quaternion.Angle(starDome.transform.localRotation, startStarRot);
            float earthDelta = Quaternion.Angle(earthBody.transform.localRotation, startEarthRot);
            float cloudsDelta = Quaternion.Angle(earthClouds.transform.localRotation, startCloudsRot);
            float saturnDelta = Quaternion.Angle(saturnBody.transform.localRotation, startSaturnRot);
            float emblemDelta = Quaternion.Angle(emblemRing.transform.localRotation, startEmblemRot);
            string diag = $"waited={waited:F3}s, frames={waitFrames}, camBefore={startCamRot.eulerAngles}, camAfter={cam.transform.localRotation.eulerAngles}, starBefore={startStarRot.eulerAngles}, starAfter={starDome.transform.localRotation.eulerAngles}, earth={earthDelta:F4}, emblem={emblemDelta:F4}";

            Assert.That(camDelta, Is.GreaterThan(0.02f), $"PreFlightCamera must gently animate cosmic drift. [{diag}]");
            Assert.That(starDelta, Is.GreaterThan(0.02f), $"StarfieldDome must continuously drift. [{diag}]");
            Assert.That(earthDelta, Is.GreaterThan(0.05f), $"Earth body must rotate slowly. [{diag}]");
            Assert.That(cloudsDelta, Is.GreaterThan(0.05f), $"Earth clouds must drift independently. [{diag}]");
            Assert.That(saturnDelta, Is.GreaterThan(0.05f), $"Saturn body must rotate gently. [{diag}]");
            Assert.That(emblemDelta, Is.GreaterThan(0.5f), $"Header orbital emblem ring must animate smoothly. [{diag}]");
        }

        [UnityTest]
        public IEnumerator PlayMode_PreFlightToMainVR_UnmockedEditorSimulation_CanLookRecenterInteractAndExitToPreFlight()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            yield return LoadPreFlightCleanRoutine();

            OrbitalXRSessionManager mgr = OrbitalXRSessionManager.Instance;
            Assert.That(mgr, Is.Not.Null);
            OrbitalPreFlightUIController uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(uiCtrl, Is.Not.Null);

            // 1. Verify CreditsPanel keyboard PageDown & Xbox RightStick scrolling
            uiCtrl.OpenCredits();
            yield return null;
            yield return null;
            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Credits));

            ScrollRect creditsScroll = UnityEngine.Object.FindFirstObjectByType<ScrollRect>(FindObjectsInactive.Include);
            Assert.That(creditsScroll, Is.Not.Null);
            float initialScrollPos = creditsScroll.verticalNormalizedPosition;

            Press(keyboard.pageDownKey);
            yield return null;
            Release(keyboard.pageDownKey);
            yield return null;
            float afterPageDown = creditsScroll.verticalNormalizedPosition;
            Assert.That(afterPageDown, Is.LessThan(initialScrollPos), "PageDown should scroll CreditsPanel downward.");

            Set(gamepad.rightStick, new Vector2(0f, 1f));
            for (int f = 0; f < 5; f++)
            {
                yield return null;
            }
            Set(gamepad.rightStick, Vector2.zero);
            yield return null;
            Assert.That(creditsScroll.verticalNormalizedPosition, Is.GreaterThan(afterPageDown),
                "Xbox Right Stick Up should smoothly scroll CreditsPanel upward.");

            uiCtrl.ReturnToHome();
            yield return null;
            Assert.That(uiCtrl.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));

            // 2. Enter MainVRScene completely unmocked using EditorSimulatedCardboardXRBackend
            Button enterVrButton = FindButtonByName("NutVaoCheDoVR");
            Assert.That(enterVrButton, Is.Not.Null);
            ExecuteEvents.Execute<ISubmitHandler>(
                enterVrButton.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);

            int enterFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.MainVRSceneName && enterFrames++ < 180)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            yield return null;

            Assert.That(mgr.IsRunning, Is.True, "Simulated Cardboard session must reach Running state in Editor Play Mode.");

            OrbitalInputRouter inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            OrbitalInputContextDirector director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);
            Assert.That(inputRouter, Is.Not.Null);
            Assert.That(director, Is.Not.Null);
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            // Verify VRMenuCanvas displays clear PC simulation status instead of Android-only error label
            bool foundPCSimLabel = false;
            TMP_Text[] texts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].text != null && texts[i].text.IndexOf("MÔ PHỎNG VR PC", StringComparison.Ordinal) >= 0)
                {
                    foundPCSimLabel = true;
                    break;
                }
            }
            Assert.That(foundPCSimLabel, Is.True, "MainVRScene UI must indicate Editor PC VR simulation mode.");

            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Quaternion startRot = cam.transform.localRotation;

            // 3. In UI context, Xbox Left Stick must remain free for UI navigation without spinning head
            Set(gamepad.leftStick, new Vector2(0.95f, 0f));
            for (int f = 0; f < 4; f++)
            {
                yield return null;
            }
            Set(gamepad.leftStick, Vector2.zero);
            yield return null;
            Assert.That(Quaternion.Angle(cam.transform.localRotation, startRot), Is.LessThan(0.1f),
                "Left Stick must not rotate head while UI menu is active.");

            // 4. Enter Gameplay -> verify Gameplay/Interact on Enter, Xbox sticks, Keyboard look, and Recenter
            Button btnExplore = FindButtonByName("NutVaoKhamPha");
            Button btnStandardMode = FindButtonByName("NutCheDoThuong") ?? FindButtonByName("NutThuyetMinhAmThanh");
            Button btnExitVr = FindButtonByName("NutThoatVR");
            Assert.That(btnExplore, Is.Not.Null);
            Assert.That(btnStandardMode, Is.Not.Null);
            Assert.That(btnExitVr, Is.Not.Null);

            ExecuteEvents.Execute<ISubmitHandler>(
                btnExplore.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);
            yield return null;
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            int gameplayInteractCount = 0;
            Action onInteract = () => gameplayInteractCount++;
            inputRouter.OnGameplayInteract += onInteract;
            try
            {
                Press(keyboard.enterKey);
                yield return null;
                Release(keyboard.enterKey);
                yield return null;
                Assert.That(gameplayInteractCount, Is.EqualTo(1), "Enter key must trigger Gameplay/Interact on PC.");
            }
            finally
            {
                inputRouter.OnGameplayInteract -= onInteract;
            }

            // Xbox Right Stick look + Xbox Y recenter
            Set(gamepad.rightStick, new Vector2(0.9f, 0.4f));
            yield return WaitUnscaledSeconds(0.12f);
            Set(gamepad.rightStick, Vector2.zero);
            yield return null;
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.GreaterThan(2f),
                "Xbox Right Stick must rotate camera in MainVRScene.");

            Press(gamepad.buttonNorth);
            yield return null;
            Release(gamepad.buttonNorth);
            yield return null;
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.LessThan(0.1f),
                "Xbox Y must recenter camera in MainVRScene.");

            OrbitalRigLocomotionController locomotion = UnityEngine.Object.FindFirstObjectByType<OrbitalRigLocomotionController>(FindObjectsInactive.Include);
            Assert.That(locomotion, Is.Not.Null, "PlayerRig must carry OrbitalRigLocomotionController.");
            Vector3 rigBeforeWalk = locomotion.transform.position;

            // Xbox Left Stick walks horizontally in Gameplay WITHOUT spinning head
            Set(gamepad.leftStick, new Vector2(0f, 0.95f));
            yield return WaitUnscaledSeconds(0.18f);
            Set(gamepad.leftStick, Vector2.zero);
            yield return null;
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.LessThan(0.1f),
                "Xbox Left Stick must walk without rotating head.");
            Assert.That(Vector3.Distance(locomotion.transform.position, rigBeforeWalk), Is.GreaterThan(0.1f),
                "Xbox Left Stick must walk PlayerRig in Gameplay.");
            Assert.That(locomotion.transform.position.y, Is.EqualTo(0f).Within(0.01f));

            // Keyboard I / L rotate head look + R recenters; Keyboard D / W walk without spinning head
            yield return HoldKeyboardKeyDuration(keyboard.lKey, 0.14f);
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.GreaterThan(2f),
                "Keyboard L key must rotate camera right in Gameplay context.");

            Press(keyboard.rKey);
            yield return null;
            Release(keyboard.rKey);
            yield return null;
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.LessThan(0.1f),
                "Keyboard R must recenter camera in MainVRScene.");

            Vector3 rigBeforeKeyWalk = locomotion.transform.position;
            yield return HoldKeyboardKeyDuration(keyboard.dKey, 0.18f);
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.LessThan(0.1f),
                "Keyboard D key must strafe-walk without rotating camera.");
            Assert.That(Vector3.Distance(locomotion.transform.position, rigBeforeKeyWalk), Is.GreaterThan(0.1f),
                "Keyboard D key must walk PlayerRig horizontally in Gameplay context.");

            // 5. Switch to Standard Control Mode -> confirm Right/I-J-K-L look and walking STILL work
            Press(gamepad.buttonEast);
            yield return null;
            Release(gamepad.buttonEast);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            ExecuteEvents.Execute<ISubmitHandler>(
                btnStandardMode.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);
            yield return null;

            ExecuteEvents.Execute<ISubmitHandler>(
                btnExplore.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);
            yield return null;
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            yield return HoldKeyboardKeyDuration(keyboard.lKey, 0.14f);
            Assert.That(Quaternion.Angle(cam.transform.localRotation, Quaternion.identity), Is.GreaterThan(2f),
                "Keyboard I/J/K/L head-look must continue working in Standard Control Mode on PC.");

            Vector3 rigBeforeStdWalk = locomotion.transform.position;
            yield return HoldKeyboardKeyDuration(keyboard.wKey, 0.18f);
            Assert.That(Vector3.Distance(locomotion.transform.position, rigBeforeStdWalk), Is.GreaterThan(0.1f),
                "Keyboard W must walk horizontally in Standard Control Mode on PC.");

            // 6. Return to Menu via Esc and exit safely via THOÁT VR back to PreFlightScene
            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate instance detected"));
            ExecuteEvents.Execute<ISubmitHandler>(
                btnExitVr.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);

            int exitFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.PreFlightSceneName && exitFrames++ < 180)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.PreFlightSceneName));
            Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(mgr.IsRunning, Is.False);
        }

        [UnityTest]
        public IEnumerator PlayMode_EditorSimulation_PendingQrScanPolicy_EntersMainVRWithoutWaitingForAndroidTimeout()
        {
            yield return LoadPreFlightCleanRoutine();

            OrbitalXRSessionManager mgr = OrbitalXRSessionManager.Instance;
            Assert.That(mgr, Is.Not.Null);

            var prefStore = new OrbitalViewerProfilePreferenceStore(new InMemoryStorage());
            prefStore.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            var provStore = new OrbitalViewerProfileProvenanceStore(new InMemoryStorage());

            // Inject null backend & null viewerParamService so Editor Play-Mode auto-selects EditorSimulatedCardboardXRBackend.
            mgr.ConfigureForEditorTests(
                backend: null,
                viewerParamService: null,
                preferenceStore: prefStore,
                provenanceStore: provStore);

            OrbitalPreFlightUIController uiCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>();
            Assert.That(uiCtrl, Is.Not.Null);
            uiCtrl.RequestEnterVR();

            int frames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.MainVRSceneName && frames++ < 45)
            {
                yield return null;
            }

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName),
                "Simulated QR entry should complete within a few frames instead of waiting for Android launch timeout.");
            Assert.That(mgr.IsRunning, Is.True);
        }

        [UnityTest]
        public IEnumerator PlayMode_SolarSystemFreeRoam_360WalkingPanelAnchoringLazyFollowAndJourney_WorkEndToEnd()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();

            yield return LoadPreFlightCleanRoutine();

            OrbitalXRSessionManager mgr = OrbitalXRSessionManager.Instance;
            Assert.That(mgr, Is.Not.Null);
            mgr.ConfigureForEditorTests(
                backend: null,
                viewerParamService: null,
                preferenceStore: new OrbitalViewerProfilePreferenceStore(new InMemoryStorage()),
                provenanceStore: new OrbitalViewerProfileProvenanceStore(new InMemoryStorage()));

            Button enterVrButton = FindButtonByName("NutVaoCheDoVR");
            Assert.That(enterVrButton, Is.Not.Null);
            ExecuteEvents.Execute<ISubmitHandler>(
                enterVrButton.gameObject,
                new BaseEventData(EventSystem.current),
                ExecuteEvents.submitHandler);

            int enterFrames = 0;
            while (SceneManager.GetActiveScene().name != OrbitalVRExitCoordinator.MainVRSceneName && enterFrames++ < 180)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(OrbitalVRExitCoordinator.MainVRSceneName));
            yield return null;

            OrbitalInputContextDirector director = UnityEngine.Object.FindFirstObjectByType<OrbitalInputContextDirector>(FindObjectsInactive.Include);
            OrbitalRigLocomotionController loco = UnityEngine.Object.FindFirstObjectByType<OrbitalRigLocomotionController>(FindObjectsInactive.Include);
            OrbitalSolarSystemHubController hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            OrbitalSolarSystemCreatorController creatorCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            OrbitalJourneyController journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            OrbitalMenuContextBridge menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            OrbitalLazyFollowHud lazyHud = UnityEngine.Object.FindFirstObjectByType<OrbitalLazyFollowHud>(FindObjectsInactive.Include);
            Camera cam = Camera.main;

            Assert.That(director, Is.Not.Null);
            Assert.That(loco, Is.Not.Null);
            Assert.That(hubCtrl, Is.Not.Null);
            Assert.That(creatorCtrl, Is.Not.Null);
            Assert.That(journeyCtrl, Is.Not.Null);
            Assert.That(menuBridge, Is.Not.Null);
            Assert.That(lazyHud, Is.Not.Null);
            Assert.That(cam, Is.Not.Null);

            // Check Floor collider behind Neptune & inactive pillars
            GameObject floorGo = GameObject.Find("MoiTruong/SanDiChuyen");
            Assert.That(floorGo, Is.Not.Null);
            MeshCollider floorCol = floorGo.GetComponent<MeshCollider>();
            Assert.That(floorCol, Is.Not.Null);
            Assert.That(floorCol.bounds.max.z, Is.GreaterThan(22f), "Floor collider must extend past Neptune back edge (~16m).");
            for (int p = 1; p <= 4; p++)
            {
                GameObject pillar = GameObject.Find($"MoiTruong/Cot_{p}");
                Assert.That(pillar == null || !pillar.activeInHierarchy, Is.True);
            }

            // Enter Gameplay from VRMenuCanvas
            Button btnExplore = FindButtonByName("NutVaoKhamPha");
            Button btnReset = FindButtonByLabel("ĐẶT LẠI VẬT THỂ");
            Button btnExitVr = FindButtonByName("NutThoatVR");
            Assert.That(btnExplore, Is.Not.Null);
            Assert.That(btnReset, Is.Not.Null);
            Assert.That(btnExitVr, Is.Not.Null);

            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // 1. Starfield tracks player XZ cleanly while walking at Y = 0 and EyeHeight = 1.60m
            Transform starfield = GameObject.Find("CumHeMatTroi/VomBauTroiSao")?.transform;
            Assert.That(starfield, Is.Not.Null);
            yield return HoldKeyboardKeyDuration(keyboard.upArrowKey, 0.2f);
            Assert.That(loco.transform.position.y, Is.EqualTo(0f).Within(0.01f));
            Assert.That(cam.transform.position.y, Is.EqualTo(1.60f).Within(0.02f));
            Assert.That(Vector2.Distance(
                new Vector2(starfield.position.x, starfield.position.z),
                new Vector2(loco.transform.position.x, loco.transform.position.z)), Is.LessThan(0.02f));

            // 2. Walk/Teleport behind Neptune (Z = 18m > Neptune 16m), open VRMenuCanvas -> pauses walk & spawns in front
            loco.TeleportRig(new Vector3(0f, 0f, 18.0f));
            Set(gamepad.rightStick, new Vector2(1f, 0f));
            yield return WaitUnscaledSeconds(0.25f);
            Set(gamepad.rightStick, Vector2.zero);
            yield return null;

            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));

            Vector3 eyeNow = cam.transform.position;
            Vector3 flatFwd = OrbitalObserverFrame.ProjectHorizontalForward(cam.transform, Vector3.forward);
            Vector3 toMenu = menuBridge.transform.position - eyeNow;
            toMenu.y = 0f;
            Assert.That(Vector3.Dot(toMenu.normalized, flatFwd), Is.GreaterThan(0.95f),
                "Opening VRMenuCanvas away from origin must place it freshly in front of observer.");

            // Hold W & Left Stick while menu is open -> PlayerRig must stay paused (Decision 1A)
            Vector3 rigPausedPos = loco.transform.position;
            Set(gamepad.leftStick, new Vector2(0f, 1f));
            yield return HoldKeyboardKeyDuration(keyboard.wKey, 0.2f);
            Set(gamepad.leftStick, Vector2.zero);
            Assert.That(Vector3.Distance(loco.transform.position, rigPausedPos), Is.LessThan(0.01f),
                "Walking must pause while VRMenuCanvas (UI context) is open.");

            ExecuteEvents.Execute<ISubmitHandler>(btnExplore.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));

            // 3. PlanetInfoPanel: spawns at current spot -> stays stationary while player walks -> closes -> respawns at new spot
            hubCtrl.SelectPlanetById("earth");
            yield return null;
            Assert.That(hubCtrl.InfoPanel.IsOpen, Is.True);
            Vector3 earthPanelStartPos = hubCtrl.InfoPanel.transform.position;
            Vector3 rigBeforePanelWalk = loco.transform.position;

            yield return HoldKeyboardKeyDuration(keyboard.dKey, 0.22f);
            Assert.That(Vector3.Distance(loco.transform.position, rigBeforePanelWalk), Is.GreaterThan(0.15f),
                "Player must keep walking freely while PlanetInfoPanel is open.");
            Assert.That(Vector3.Distance(hubCtrl.InfoPanel.transform.position, earthPanelStartPos), Is.LessThan(0.005f),
                "Open PlanetInfoPanel must stay stationary in world space while player walks around.");

            hubCtrl.InfoPanel.HidePanel();
            yield return null;
            loco.TeleportRig(new Vector3(-4.5f, 0f, 14.0f));
            yield return HoldKeyboardKeyDuration(keyboard.jKey, 0.25f);
            hubCtrl.SelectPlanetById("mars");
            yield return null;
            Vector3 toMarsPanel = hubCtrl.InfoPanel.transform.position - cam.transform.position;
            toMarsPanel.y = 0f;
            Vector3 newFlatFwd = OrbitalObserverFrame.ProjectHorizontalForward(cam.transform, Vector3.forward);
            Assert.That(Vector3.Dot(toMarsPanel.normalized, newFlatFwd), Is.GreaterThan(0.95f),
                "Re-opening PlanetInfoPanel after walking elsewhere must spawn freshly in front of player.");
            hubCtrl.InfoPanel.HidePanel();
            yield return null;

            // 4. CreatorPanel: opens in front of player & stays stationary while player walks
            Assert.That(creatorCtrl.EnterCreatorMode(), Is.True);
            yield return null;
            Assert.That(creatorCtrl.CreatorPanel.IsOpen, Is.True);
            Vector3 creatorStartPos = creatorCtrl.CreatorPanel.transform.position;
            Vector3 rigBeforeCreatorWalk = loco.transform.position;
            yield return HoldKeyboardKeyDuration(keyboard.aKey, 0.2f);
            Assert.That(Vector3.Distance(loco.transform.position, rigBeforeCreatorWalk), Is.GreaterThan(0.15f),
                "Player must keep walking freely while SolarSystemCreatorPanel is open.");
            Assert.That(Vector3.Distance(creatorCtrl.CreatorPanel.transform.position, creatorStartPos), Is.LessThan(0.005f),
                "Open CreatorPanel must remain stationary in world space.");
            creatorCtrl.ExitCreatorMode();
            yield return null;

            // 5. Lazy-Follow HubHudCanvas (Decision 2A): glides smoothly toward player when walking away
            Vector3 hudBeforeLazy = lazyHud.transform.position;
            loco.TeleportRig(new Vector3(5.5f, 0f, 8.95f));
            yield return WaitUnscaledSeconds(0.6f);
            Assert.That(Vector3.Distance(lazyHud.transform.position, hudBeforeLazy), Is.GreaterThan(0.4f),
                "HubHudCanvas must Lazy-Follow smoothly when player walks well past deadzone.");

            // 6. Space Journey (Decision 3: unlocked walking + diorama framed at player pose/yaw)
            Assert.That(journeyCtrl.StartJourney("earth"), Is.True);
            float journeyDeadline = Time.unscaledTime + 3.0f;
            while ((journeyCtrl.IsTransitioning || !journeyCtrl.IsJourneyActive) && Time.unscaledTime < journeyDeadline)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.True);
            Assert.That(journeyCtrl.IsTransitioning, Is.False);
            yield return null;

            Vector3 toJourneyHud = journeyCtrl.JourneyHud.transform.position - cam.transform.position;
            toJourneyHud.y = 0f;
            Vector3 journeyFwd = OrbitalObserverFrame.ProjectHorizontalForward(cam.transform, Vector3.forward);
            Assert.That(Vector3.Dot(toJourneyHud.normalized, journeyFwd), Is.GreaterThan(0.9f),
                "JourneyHudCanvas must frame cleanly in front of observer yaw.");

            Vector3 rigBeforeJourneyWalk = loco.transform.position;
            yield return HoldKeyboardKeyDuration(keyboard.sKey, 0.2f);
            Assert.That(Vector3.Distance(loco.transform.position, rigBeforeJourneyWalk), Is.GreaterThan(0.15f),
                "Walking must remain unlocked inside Space Journey.");

            journeyCtrl.ReturnToHub();
            float returnDeadline = Time.unscaledTime + 3.0f;
            while ((journeyCtrl.IsJourneyActive || journeyCtrl.IsTransitioning) && Time.unscaledTime < returnDeadline)
            {
                yield return null;
            }
            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(journeyCtrl.IsTransitioning, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);

            // 7. Reset Demo Objects restores PlayerRig to initial origin & exit cleanly back to PreFlightScene
            Press(keyboard.escapeKey);
            yield return null;
            Release(keyboard.escapeKey);
            yield return null;
            Assert.That(director.CurrentContext, Is.EqualTo(OrbitalInputContext.UI),
                "Esc after returning from Journey must reopen VRMenuCanvas.");
            Assert.That(btnReset.gameObject.activeInHierarchy, Is.True,
                "BtnResetObjects must be active when VRMenuCanvas is open.");

            ExecuteEvents.Execute<ISubmitHandler>(btnReset.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            yield return null;
            Assert.That(Vector3.Distance(loco.transform.position, loco.InitialRigPosition), Is.LessThan(0.05f),
                "ResetDemoObjects must return PlayerRig back to initial starting pose.");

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
