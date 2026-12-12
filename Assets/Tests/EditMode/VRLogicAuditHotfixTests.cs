using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRLogicAuditHotfixTests
    {
        private const string JourneyCatalogPath = "Assets/ORBITAL/ScriptableObjects/Journey/OrbitalSolarSystemJourneyCatalog.asset";
        private const string SolarCatalogPath = "Assets/ORBITAL/ScriptableObjects/Planets/OrbitalSolarSystemCatalog.asset";
        private const string FontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<UnityEngine.Object> _createdAssets = new List<UnityEngine.Object>();

        private sealed class FakeInputService : IOrbitalInputService
        {
            private OrbitalInputContext _context = OrbitalInputContext.Gameplay;
            public OrbitalInputContext CurrentContext => _context;
            public PhysicalInputDeviceType ActivePhysicalDevice { get; set; } = PhysicalInputDeviceType.Gamepad;
            public bool IsInitialized => true;
            public bool IsGamepadConnected => true;
            public bool IsKeyboardConnected => true;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => "TestPad";
            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled { get; set; } = true;
            public float GazeDwellDuration { get; set; } = 1.5f;
            public float PhysicalSuppressionDuration { get; set; } = 1.5f;
            public bool IsGazeDwellSuppressed { get; private set; }
            public bool ShouldAllowGazeDwell => IsGazeDwellEnabled && !IsGazeDwellSuppressed;
            public float RemainingDwellSuppressionSeconds => IsGazeDwellSuppressed ? PhysicalSuppressionDuration : 0f;
            public bool AreVRActionsEnabled { get; set; } = true;
            public bool IsToggleVRAvailable => _context == OrbitalInputContext.UI || _context == OrbitalInputContext.VR;
            public bool IsRecenterAvailable => _context == OrbitalInputContext.VR;

#pragma warning disable CS0067
            public event Action<OrbitalInputContext, OrbitalInputContext> OnContextChanged;
            public event Action<PhysicalInputDeviceType> OnActivePhysicalDeviceChanged;
            public event Action OnConnectedDevicesChanged;
            public event Action<bool> OnGazeDwellSuppressionChanged;
            public event Action<Vector2> OnUINavigate;
            public event Action OnUISubmit;
            public event Action OnUICancel;
            public event Action<Vector2> OnUIPoint;
            public event Action OnUIClick;
            public event Action<Vector2> OnUIScroll;
            public event Action OnGameplayInteract;
            public event Action OnGameplayBack;
            public event Action OnGameplayPause;
            public event Action OnRecenterRequested;
            public event Action OnToggleVRRequested;
#pragma warning restore CS0067

            public void SetContext(OrbitalInputContext next) => _context = next;
            public void EmitGameplayInteract() => OnGameplayInteract?.Invoke();
            public void EmitGameplayBack() => OnGameplayBack?.Invoke();
            public void SetVRActionsEnabled(bool enabled) => AreVRActionsEnabled = enabled;
            public void SetGazeDwellEnabled(bool enabled) => IsGazeDwellEnabled = enabled;
            public void SetGazeDwellDuration(float durationSeconds) => GazeDwellDuration = durationSeconds;
            public void SetPhysicalSuppressionDuration(float durationSeconds) => PhysicalSuppressionDuration = durationSeconds;
            public void NotifyPhysicalDeviceUsed(PhysicalInputDeviceType deviceType) => ActivePhysicalDevice = deviceType;
            public void SuppressDwellTemporarily(float? customDurationSeconds = null) => IsGazeDwellSuppressed = true;
            public void ClearDwellSuppression() => IsGazeDwellSuppressed = false;
            public void RequestRecenter() { }
            public void RequestToggleVR() { }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            for (int i = _createdAssets.Count - 1; i >= 0; i--)
            {
                if (_createdAssets[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdAssets[i]);
                }
            }
            _createdAssets.Clear();
        }

        [Test]
        public void Fix1_GazeDwell_LocksAfterSingleTriggerUntilGazeExit()
        {
            // A. OrbitalDwellController lock check
            var dwell = new OrbitalDwellController(new OrbitalDwellConfig(1.5f, 0.25f));
            dwell.SetContext(OrbitalInputContext.Gameplay);
            dwell.SetTarget(new OrbitalGazeTarget(101, OrbitalGazeTargetCategory.Gameplay3D));

            var first = dwell.Update(0.8f);
            Assert.That(first.Activated, Is.False);
            Assert.That(dwell.HasTriggeredThisHover, Is.False);

            var triggered = dwell.Update(0.8f);
            Assert.That(triggered.Activated, Is.True);
            Assert.That(dwell.HasTriggeredThisHover, Is.True);

            for (int i = 0; i < 10; i++)
            {
                var held = dwell.Update(0.5f);
                Assert.That(held.Activated, Is.False, "Held gaze must not re-trigger after firing once.");
                Assert.That(dwell.HasTriggeredThisHover, Is.True);
            }

            dwell.SetTarget(OrbitalGazeTarget.None);
            dwell.Update(0.3f);
            Assert.That(dwell.HasTriggeredThisHover, Is.False, "Exiting target must release single-hover trigger lock.");

            // B. VRProject.GazeInteractor lock check via reflection across Assembly-CSharp
            Type gazeInteractorType = Type.GetType("VRProject.GazeInteractor, Assembly-CSharp");
            Assert.That(gazeInteractorType, Is.Not.Null, "VRProject.GazeInteractor must exist.");

            GameObject hostGo = Track("GazeInteractorHost");
            Component interactor = hostGo.AddComponent(gazeInteractorType);

            GameObject ringGo = Track("ReticleRing");
            Image ringImg = ringGo.AddComponent<Image>();

            GameObject btnGo = Track("TestUiButton");
            BoxCollider btnCol = btnGo.AddComponent<BoxCollider>();
            Button uiButton = btnGo.AddComponent<Button>();
            int clickCount = 0;
            uiButton.onClick.AddListener(() => clickCount++);

            FieldInfo useDwellField = gazeInteractorType.GetField("useDwellTime", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo dwellTimeField = gazeInteractorType.GetField("dwellTime", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo ringField = gazeInteractorType.GetField("progressRing", BindingFlags.Instance | BindingFlags.NonPublic);
            PropertyInfo hasTriggeredProp = gazeInteractorType.GetProperty("HasTriggeredThisHover", BindingFlags.Instance | BindingFlags.Public);
            PropertyInfo dwellTimerProp = gazeInteractorType.GetProperty("CurrentDwellTimer", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo selectMethod = gazeInteractorType.GetMethod("SelectTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo stepMethod = gazeInteractorType.GetMethod("StepHoveredDwell", BindingFlags.Instance | BindingFlags.Public);
            MethodInfo clearMethod = gazeInteractorType.GetMethod("ClearCurrentTarget", BindingFlags.Instance | BindingFlags.NonPublic);

            useDwellField.SetValue(interactor, true);
            dwellTimeField.SetValue(interactor, 1.5f);
            ringField.SetValue(interactor, ringImg);

            selectMethod.Invoke(interactor, new object[] { btnCol });
            stepMethod.Invoke(interactor, new object[] { 1.6f });
            Assert.That(clickCount, Is.EqualTo(1));
            Assert.That((bool)hasTriggeredProp.GetValue(interactor), Is.True);
            Assert.That(ringImg.fillAmount, Is.EqualTo(0f).Within(0.001f));

            // Continuing to stare must never re-trigger
            for (int i = 0; i < 10; i++)
            {
                stepMethod.Invoke(interactor, new object[] { 1.0f });
            }
            Assert.That(clickCount, Is.EqualTo(1), "GazeInteractor must not re-trigger infinitely while still hovering.");

            // Only GazeExit (ClearCurrentTarget) resets the lock & timer
            clearMethod.Invoke(interactor, null);
            Assert.That((bool)hasTriggeredProp.GetValue(interactor), Is.False);
            Assert.That((float)dwellTimerProp.GetValue(interactor), Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void Fix2_ExhibitToggleAndAnimator_LockRaycastsDisableCollidersDeactivateAndSubtitleNonBlocking()
        {
            // A. VRExhibitPanelToggle hides raycasts, disables colliders, and deactivates fullExhibitPanel
            GameObject rootGo = Track("ToggleRoot");
            GameObject fullGo = Track("ExhibitPlacardFrame");
            fullGo.transform.SetParent(rootGo.transform, false);
            CanvasGroup fullGroup = fullGo.AddComponent<CanvasGroup>();
            RectTransform fullRect = fullGo.AddComponent<RectTransform>();
            BoxCollider fullCollider = Track("FullPanelBtn").AddComponent<BoxCollider>();
            fullCollider.transform.SetParent(fullGo.transform, false);

            GameObject showGo = Track("CollapsedShow");
            showGo.transform.SetParent(rootGo.transform, false);
            CanvasGroup showGroup = showGo.AddComponent<CanvasGroup>();
            RectTransform showRect = showGo.AddComponent<RectTransform>();
            BoxCollider showCollider = showGo.AddComponent<BoxCollider>();

            VRExhibitPanelToggle toggle = rootGo.AddComponent<VRExhibitPanelToggle>();
            toggle.Configure(fullGroup, fullRect, showGroup, showRect, null, null, duration: 0f);

            toggle.HidePanel();
            Assert.That(fullGroup.interactable, Is.False);
            Assert.That(fullGroup.blocksRaycasts, Is.False);
            Assert.That(fullCollider.enabled, Is.False);
            Assert.That(fullGo.activeSelf, Is.False, "Collapsed exhibit panel GameObject must be deactivated on collapse completion.");
            Assert.That(showCollider.enabled, Is.True);

            toggle.ShowPanel();
            Assert.That(fullGo.activeSelf, Is.True);
            Assert.That(fullGroup.interactable, Is.True);
            Assert.That(fullGroup.blocksRaycasts, Is.True);
            Assert.That(fullCollider.enabled, Is.True);

            // B. VRUIAnimator locks raycasts & disables child colliders immediately upon HidePanel()
            GameObject animPanelGo = Track("AnimatedPanel");
            animPanelGo.AddComponent<RectTransform>();
            CanvasGroup animGroup = animPanelGo.AddComponent<CanvasGroup>();
            BoxCollider childCol = Track("AnimBtn").AddComponent<BoxCollider>();
            childCol.transform.SetParent(animPanelGo.transform, false);
            childCol.enabled = true;

            VRUIAnimator anim = animPanelGo.AddComponent<VRUIAnimator>();
            anim.Configure(animOnEnable: false, deactivateWhenHidden: true, showSeconds: 0.2f, hideSeconds: 0.18f, panelAudio: false);
            anim.ShowPanelImmediate();
            Assert.That(childCol.enabled, Is.True);

            anim.HidePanel();
            Assert.That(animGroup.interactable, Is.False);
            Assert.That(animGroup.blocksRaycasts, Is.False);
            Assert.That(childCol.enabled, Is.False, "VRUIAnimator.HidePanel must immediately disable child colliders.");

            anim.ShowPanel();
            Assert.That(animPanelGo.activeSelf, Is.True);
            Assert.That(childCol.enabled, Is.True);

            // C. VRAutoSubtitleManager strips raycastTarget from background/text graphics
            GameObject subGo = Track("SubtitlePillBar");
            Image subBg = subGo.AddComponent<Image>();
            subBg.raycastTarget = true;
            CanvasGroup subGroup = subGo.AddComponent<CanvasGroup>();
            subGroup.blocksRaycasts = true;
            subGroup.interactable = true;

            GameObject subTxtGo = Track("SubtitleLine");
            subTxtGo.transform.SetParent(subGo.transform, false);
            TMP_Text subTxt = subTxtGo.AddComponent<TextMeshProUGUI>();
            subTxt.raycastTarget = true;

            VRAutoSubtitleManager subMgr = subGo.AddComponent<VRAutoSubtitleManager>();
            subMgr.Configure(null, null, subGroup, subTxt, null, null);
            subMgr.InvokeAwakeForEditModeTests();

            Assert.That(subGroup.blocksRaycasts, Is.False);
            Assert.That(subGroup.interactable, Is.False);
            Assert.That(subBg.raycastTarget, Is.False);
            Assert.That(subTxt.raycastTarget, Is.False);
        }

        [Test]
        public void Fix3_LazyFollowPanel_NeverMirrorsRotation_LocksZeroZRoll_AndSnapsImmediateOnShowPanel()
        {
            GameObject camGo = Track("Cam");
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(22f, 90f, 18f));

            GameObject rootGo = Track("LazyCanvasRoot");
            rootGo.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            VRLazyFollowPanel lazyFollow = rootGo.AddComponent<VRLazyFollowPanel>();
            lazyFollow.SetCameraOverride(camGo.transform);
            lazyFollow.Configure(distance: 2.3f, height: -0.1f, horizontalOffsetDeg: 25f, deadzoneDeg: 30f, posSpeed: 4.5f, rotSpeed: 4f, lazyFollow: true, billboarding: true, backfaceCulling: true);

            // Place behind user initially
            rootGo.transform.position = new Vector3(-2.3f, 1.5f, 0f);
            lazyFollow.SnapToViewImmediate();

            Vector3 expectedDir = Quaternion.AngleAxis(25f, Vector3.up) * Vector3.right;
            Vector3 flatToPanel = (rootGo.transform.position - camGo.transform.position);
            flatToPanel.y = 0f;
            Assert.That(Vector3.Distance(flatToPanel.normalized, expectedDir.normalized), Is.LessThan(0.01f));
            Assert.That(flatToPanel.magnitude, Is.EqualTo(2.3f).Within(0.01f));

            // Unity World-Space Canvas readable side faces -transform.forward, so transform.forward matches (pos - cam)
            Vector3 camToPanelDir = (rootGo.transform.position - camGo.transform.position);
            camToPanelDir.y = 0f;
            Assert.That(Vector3.Dot(rootGo.transform.forward, camToPanelDir.normalized), Is.GreaterThan(0.99f));
            Assert.That(Mathf.DeltaAngle(0f, rootGo.transform.eulerAngles.z), Is.EqualTo(0f).Within(0.01f), "Z-roll must be locked to 0.");

            // Re-open snap via VRUIAnimator.ShowPanel() after camera rotates another 90 degrees
            GameObject childAnimGo = Track("AnimatedPlacardChild");
            childAnimGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            childAnimGo.AddComponent<CanvasGroup>();
            VRUIAnimator childAnim = childAnimGo.AddComponent<VRUIAnimator>();
            childAnim.Configure(animOnEnable: false, deactivateWhenHidden: true, showSeconds: 0.2f, hideSeconds: 0.18f, panelAudio: false);
            childAnim.HidePanelImmediate();

            camGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // looking along -Z
            childAnim.ShowPanel();

            Vector3 snappedFlat = rootGo.transform.position - camGo.transform.position;
            snappedFlat.y = 0f;
            Vector3 expectedReopenDir = Quaternion.AngleAxis(25f, Vector3.up) * Vector3.back;
            Assert.That(Vector3.Distance(snappedFlat.normalized, expectedReopenDir.normalized), Is.LessThan(0.01f),
                "VRUIAnimator.ShowPanel() must snap parent VRLazyFollowPanel to user's current gaze.");
        }

        [Test]
        public void Fix4_PlanetSwitch_StopsAudioResetsProgressAndIdleUI_AndFadesSubtitlesCleanly()
        {
            var journeyCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var fakeInput = new FakeInputService();

            // Build minimal Journey Controller + HUD + VRAudioTourController + VRAutoSubtitleManager
            GameObject rootGo = Track("AudioSwitchRoot");
            AudioSource narrationSrc = Track("NarrationSrc").AddComponent<AudioSource>();
            narrationSrc.transform.SetParent(rootGo.transform, false);

            GameObject btnGo = Track("AudioPlayBtn");
            btnGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            btnGo.AddComponent<BoxCollider>();
            Image btnBg = btnGo.AddComponent<Image>();
            Outline btnOutline = btnGo.AddComponent<Outline>();
            Button pointerBtn = btnGo.AddComponent<Button>();
            TMP_Text btnLabel = Track("Label").AddComponent<TextMeshProUGUI>();
            btnLabel.transform.SetParent(btnGo.transform, false);
            btnLabel.font = font;

            OrbitalGazeActionButton playPauseGaze = btnGo.AddComponent<OrbitalGazeActionButton>();
            playPauseGaze.ConfigureVisuals(btnBg, pointerBtn, btnLabel, Color.black, Color.cyan, Color.cyan);

            Image iconImg = Track("BtnIcon").AddComponent<Image>();
            iconImg.transform.SetParent(btnGo.transform, false);
            Texture2D tex = new Texture2D(4, 4);
            _createdAssets.Add(tex);
            Sprite playSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            Sprite pauseSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
            _createdAssets.Add(playSprite);
            _createdAssets.Add(pauseSprite);

            Image progFill = Track("ProgFill").AddComponent<Image>();
            progFill.transform.SetParent(btnGo.transform, false);

            GameObject pillGo = Track("StatusPill");
            pillGo.transform.SetParent(rootGo.transform, false);
            CanvasGroup pillGroup = pillGo.AddComponent<CanvasGroup>();
            TMP_Text pillTxt = pillGo.AddComponent<TextMeshProUGUI>();

            GameObject subGo = Track("SubtitlePillBar");
            subGo.transform.SetParent(rootGo.transform, false);
            CanvasGroup subGroup = subGo.AddComponent<CanvasGroup>();
            TMP_Text subTxt = Track("SubtitleText").AddComponent<TextMeshProUGUI>();
            subTxt.transform.SetParent(subGo.transform, false);
            subTxt.font = font;

            VRAutoSubtitleManager subMgr = subGo.AddComponent<VRAutoSubtitleManager>();
            VRAudioTourController audioTour = rootGo.AddComponent<VRAudioTourController>();
            subMgr.Configure(narrationSrc, audioTour, subGroup, subTxt, null, null);
            audioTour.Configure(
                narrationSrc, playPauseGaze, pointerBtn, btnBg, btnOutline, btnLabel, iconImg,
                playSprite, pauseSprite, null, progFill, pillGroup, pillTxt, subGroup, subTxt, subMgr);

            OrbitalJourneyHUD hud = rootGo.AddComponent<OrbitalJourneyHUD>();
            hud.ConfigureAudioTourController(audioTour);
            hud.ConfigureAutoSubtitleManager(subMgr);

            GameObject transitionGo = Track("TransitionCurtain");
            Material fadeMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
            _createdAssets.Add(fadeMat);
            MeshRenderer fadeMr = transitionGo.AddComponent<MeshRenderer>();
            fadeMr.sharedMaterial = fadeMat;
            OrbitalJourneyTransition transition = transitionGo.AddComponent<OrbitalJourneyTransition>();
            transition.Configure(fadeMr, 0.10f, 0.10f);

            GameObject jCtrlGo = Track("JourneyCtrl");
            OrbitalJourneyController journeyCtrl = jCtrlGo.AddComponent<OrbitalJourneyController>();
            journeyCtrl.Configure(
                journeyCatalog, null, null, fakeInput, null, null,
                Track("JourneyContent"), Track("Diorama").transform, Track("Tilt").transform, Track("Spin").transform,
                Track("PlanetMesh").AddComponent<MeshRenderer>(), null, null, hud, transition,
                Array.Empty<MeshRenderer>(), Array.Empty<OrbitalJourneyPropSlot>(),
                narrationSrc, null, null, null);

            Assert.That(journeyCtrl.StartJourney("earth", skipFade: true), Is.True);
            audioTour.PlayFromStart();
            for (int i = 0; i < 15; i++)
            {
                audioTour.Tick(0.05f);
                subMgr.Tick(0.05f);
            }
            Assert.That(audioTour.IsPlaying, Is.True);
            Assert.That(progFill.fillAmount, Is.GreaterThan(0.05f));
            Assert.That(subGroup.alpha, Is.EqualTo(1f).Within(0.02f));
            Assert.That(btnLabel.text, Is.EqualTo(VRAudioTourController.PlayingLabel));

            // Switch to Next Planet (Mars) with fade -> immediately resets audio, progress & Idle button UI BEFORE midpoint
            Assert.That(journeyCtrl.NextPlanet(skipFade: false), Is.True);
            Assert.That(audioTour.IsPlaying, Is.False);
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Idle));
            Assert.That(progFill.fillAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(btnLabel.text, Is.EqualTo(VRAudioTourController.IdleLabel));
            Assert.That(iconImg.sprite, Is.SameAs(playSprite));

            // Advance fade transition + subtitle fade-out
            for (int i = 0; i < 10; i++)
            {
                journeyCtrl.StepForEditModeTests(0.05f);
                audioTour.Tick(0.05f);
                subMgr.Tick(0.05f);
            }

            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));
            Assert.That(audioTour.State, Is.EqualTo(AudioTourPlaybackState.Idle));
            Assert.That(progFill.fillAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(subGroup.alpha, Is.EqualTo(0f).Within(0.01f), "Subtitle bar must cleanly be faded to 0 after planet switch.");
            Assert.That(subTxt.text, Does.Contain("Sao Hỏa"));
        }

        [Test]
        public void Fix5_WorkshopReset_CachesInitialDefaultsInAwake_RestoresExactValuesWithoutDuplicateLoops()
        {
            var solarCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(SolarCatalogPath);
            var fakeInput = new FakeInputService();

            GameObject hubRoot = Track("HubRoot");
            GameObject orbitGo = Track("OrbitCtrl");
            OrbitalSolarSystemOrbitController orbitCtrl = orbitGo.AddComponent<OrbitalSolarSystemOrbitController>();

            var defs = new[]
            {
                solarCatalog.GetById("mercury"),
                solarCatalog.GetById("venus"),
                solarCatalog.GetById("earth"),
                solarCatalog.GetById("mars")
            };
            var entries = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry[defs.Length];
            var planetButtons = new OrbitalGazeActionButton[defs.Length];
            GameObject panelRoot = Track("CreatorPanelRoot");

            for (int i = 0; i < defs.Length; i++)
            {
                GameObject orbitNode = Track($"Orbit_{defs[i].PlanetId}");
                orbitNode.transform.SetParent(hubRoot.transform, false);
                GameObject spinNode = Track($"Spin_{defs[i].PlanetId}");
                spinNode.transform.SetParent(orbitNode.transform, false);
                // Distinct initial scale per planet to verify Awake caching preserves non-unit base scale
                float initialScale = 0.20f + i * 0.08f;
                spinNode.transform.localScale = Vector3.one * initialScale;
                entries[i] = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = defs[i],
                    orbitNode = orbitNode.transform,
                    spinNode = spinNode.transform
                };

                GameObject pbGo = Track($"Btn_{i}");
                pbGo.AddComponent<RectTransform>().SetParent(panelRoot.transform, false);
                planetButtons[i] = pbGo.AddComponent<OrbitalGazeActionButton>();
            }

            orbitCtrl.Configure(entries);

            OrbitalSolarSystemHubController hubCtrl = hubRoot.AddComponent<OrbitalSolarSystemHubController>();
            hubCtrl.Configure(solarCatalog, hubRoot, orbitCtrl, null, Array.Empty<OrbitalPlanetInteractable>(), fakeInput);

            OrbitalSolarSystemCreatorPanel panel = panelRoot.AddComponent<OrbitalSolarSystemCreatorPanel>();
            Slider radiusSlider = Track("RadiusSlider").AddComponent<Slider>();
            radiusSlider.minValue = 0.5f;
            radiusSlider.maxValue = 2.0f;
            Slider speedSlider = Track("SpeedSlider").AddComponent<Slider>();
            speedSlider.minValue = 0.25f;
            speedSlider.maxValue = 5.0f;
            Slider scaleSlider = Track("ScaleSlider").AddComponent<Slider>();
            scaleSlider.minValue = 0.25f;
            scaleSlider.maxValue = 2.5f;

            RectTransform radiusFill = Track("RadiusFill").AddComponent<RectTransform>();
            RectTransform radiusKnob = Track("RadiusKnob").AddComponent<RectTransform>();
            panel.ConfigureReferences(
                panelRoot, null, null, null, null, planetButtons,
                null, null, null, null, null, null, null, null, null, null, null, null, null);
            panel.ConfigureWorkshopControls(null, radiusFill, radiusKnob, null, null, null, null, null, null, null, null, null);
            panel.ConfigureSliders(radiusSlider, speedSlider, scaleSlider);

            GameObject creatorGo = Track("CreatorCtrl");
            OrbitalSolarSystemCreatorController creatorCtrl = creatorGo.AddComponent<OrbitalSolarSystemCreatorController>();
            creatorCtrl.Configure(orbitCtrl, hubCtrl, panel, null, fakeInput);

            Assert.That(orbitCtrl.HasCachedInitialDefaults, Is.True);
            Assert.That(creatorCtrl.HasCachedInitialDefaults, Is.True);

            float marsInitialScale = orbitCtrl.GetInitialDefaults(3).BaseVisualScale.x;
            Assert.That(marsInitialScale, Is.EqualTo(0.44f).Within(0.001f));

            Assert.That(creatorCtrl.EnterCreatorMode(3), Is.True);
            creatorCtrl.SetOrbitRadiusMultiplier(1.50f);
            creatorCtrl.SetCombinedSpeedMultiplier(5.0f);
            creatorCtrl.SetVisualScaleMultiplier(2.20f);
            creatorCtrl.SpawnCustomPlanet();
            // Specifically verify ResetToInitialAngles BEFORE reset cannot corrupt base scale
            orbitCtrl.ResetToInitialAngles();

            Assert.That(entries[3].spinNode.localScale.x, Is.EqualTo(0.44f * 2.20f).Within(0.005f));
            Assert.That(radiusSlider.value, Is.EqualTo(1.50f).Within(0.001f));
            Assert.That(speedSlider.value, Is.EqualTo(5.0f).Within(0.001f));
            Assert.That(scaleSlider.value, Is.EqualTo(2.20f).Within(0.001f));

            int sliderChangedCallbacks = 0;
            int panelCallbackCount = 0;
            radiusSlider.onValueChanged.AddListener(_ => sliderChangedCallbacks++);
            speedSlider.onValueChanged.AddListener(_ => sliderChangedCallbacks++);
            scaleSlider.onValueChanged.AddListener(_ => sliderChangedCallbacks++);
            panel.OnRadiusAbsoluteRequested += _ => panelCallbackCount++;
            panel.OnSpeedAbsoluteRequested += _ => panelCallbackCount++;
            panel.OnScaleAbsoluteRequested += _ => panelCallbackCount++;
            int adjustmentsBeforeReset = creatorCtrl.AdjustmentCount;

            creatorCtrl.ResetWorkshopToDefaults();

            Assert.That(orbitCtrl.GetPlanetDesiredRadiusMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(orbitCtrl.GetPlanetOrbitSpeedMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(orbitCtrl.GetPlanetSpinSpeedMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(orbitCtrl.GetPlanetVisualScaleMultiplier(3), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(entries[3].spinNode.localScale.x, Is.EqualTo(0.44f).Within(0.001f), "Mars visual scale must restore exact Awake cached default.");
            Assert.That(orbitCtrl.CustomPlanetCount, Is.EqualTo(0));

            Assert.That(radiusSlider.value, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(speedSlider.value, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(scaleSlider.value, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(sliderChangedCallbacks, Is.EqualTo(0), "Updating sliders on reset must not fire duplicate onValueChanged loops.");
            Assert.That(panelCallbackCount, Is.EqualTo(0));
            Assert.That(creatorCtrl.AdjustmentCount, Is.EqualTo(adjustmentsBeforeReset));
        }

        [Test]
        public void Fix6_JourneyHudNotDoubleScaled_NoCenterCollider_And24NarrationClipsBound()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True);

            var journeyHud = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyHUD>(FindObjectsInactive.Include);
            Assert.That(journeyHud, Is.Not.Null, "OrbitalJourneyHUD missing in KhongGianVR.unity.");

            GameObject hudRoot = journeyHud.HudRoot != null ? journeyHud.HudRoot : journeyHud.gameObject;
            Assert.That(journeyHud.transform.localScale.x, Is.InRange(0.0019f, 0.003f));
            if (!ReferenceEquals(hudRoot, journeyHud.gameObject))
            {
                Assert.That(hudRoot.transform.localScale.x, Is.EqualTo(1f).Within(0.001f));
            }
            Assert.That(hudRoot.transform.lossyScale.x, Is.InRange(0.0019f, 0.003f));
            Assert.That(journeyHud.GetComponent<BoxCollider>(), Is.Null, "BangDieuKhienHanhTrinh should not have a full-panel BoxCollider.");
            Assert.That(hudRoot.GetComponent<BoxCollider>(), Is.Null, "TheHanhTrinh should not have a legacy blocking BoxCollider.");

            VRAudioTourController audioTour = journeyHud.AudioTourController;
            Assert.That(audioTour, Is.Not.Null);
            Assert.That(audioTour.AudioSource, Is.Not.Null);
            Assert.That(audioTour.AudioSource.enabled, Is.True);
            Assert.That(audioTour.AudioSource.mute, Is.False);
            Assert.That(audioTour.AudioSource.volume, Is.GreaterThanOrEqualTo(0.9f));
            Assert.That(audioTour.AudioSource.spatialBlend, Is.EqualTo(0f).Within(0.001f));

            Camera mainCam = Camera.main;
            Assert.That(mainCam, Is.Not.Null);
            var listener = mainCam.GetComponent<AudioListener>();
            Assert.That(listener, Is.Not.Null);
            Assert.That(listener.enabled, Is.True);

            var catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Destinations.Length, Is.EqualTo(8));

            int clipCount = 0;
            for (int d = 0; d < catalog.Destinations.Length; d++)
            {
                OrbitalJourneyDestination dest = catalog.Destinations[d];
                Assert.That(dest, Is.Not.Null);
                Assert.That(dest.ViewpointCount, Is.EqualTo(3));
                for (int v = 0; v < dest.ViewpointCount; v++)
                {
                    OrbitalJourneyViewpoint vp = dest.Viewpoints[v];
                    Assert.That(vp, Is.Not.Null);
                    Assert.That(
                        vp.OptionalNarrationClip,
                        Is.Not.Null,
                        $"Missing narration AudioClip for {dest.DestinationId} viewpoint {v}.");
                    Assert.That(
                        vp.OptionalNarrationClip.length,
                        Is.GreaterThan(1.5f),
                        $"Narration clip too short for {dest.DestinationId} viewpoint {v}.");
                    clipCount++;
                }
            }

            Assert.That(clipCount, Is.EqualTo(24));

            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            Assert.That(infoPanel, Is.Not.Null);
            Assert.That(infoPanel.StartJourneyInteractable?.GetComponent<BoxCollider>()?.enabled, Is.True, "NutBatDauHanhTrinh BoxCollider must be enabled on disk.");
            Assert.That(infoPanel.CloseInteractable?.GetComponent<BoxCollider>()?.enabled, Is.True, "BtnCloseInfo BoxCollider must be enabled on disk.");

            var creatorPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            Assert.That(creatorPanel, Is.Not.Null);
            Assert.That(creatorPanel.PlanetButtons[3]?.GetComponent<BoxCollider>()?.enabled, Is.True, "Creator Mars button BoxCollider must be enabled on disk.");

            var journeyLazy = journeyHud.GetComponent<VRLazyFollowPanel>();
            Assert.That(journeyLazy, Is.Not.Null);
            Assert.That(journeyLazy.EnableLazyFollow, Is.False, "Journey stop placard should stay stationary instead of following gaze.");
            Assert.That(journeyLazy.EnableBillboarding, Is.False, "Journey stop placard rotation should stay fixed.");
            Assert.That(journeyLazy.SnapOnEnable, Is.False, "Journey stop placard should keep its placed pose on enable.");
        }

        private GameObject Track(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
