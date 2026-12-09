using System;
using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode unit and integration tests for ORBITAL Phase 2.1 Space Journey (<c>HÀNH TRÌNH VŨ TRỤ</c>).
    /// Verifies 8 destinations / 24 viewpoints catalog integrity, Inter-Vietnamese SDF glyph coverage,
    /// zero-alloc fade transitions, optional null narration clip handling, on-demand single-prop activation,
    /// Gaze Dwell + Xbox A activation, and context-aware Xbox B / Back return to Hub without opening VR Menu prematurely.
    /// </summary>
    [TestFixture]
    public sealed class OrbitalSpaceJourneyTests
    {
        private const string JourneyCatalogPath = "Assets/ORBITAL/ScriptableObjects/Journey/OrbitalSolarSystemJourneyCatalog.asset";
        private const string SolarCatalogPath = "Assets/ORBITAL/ScriptableObjects/Planets/OrbitalSolarSystemCatalog.asset";
        private const string FontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private sealed class FakeInputService : IOrbitalInputService
        {
            private OrbitalInputContext _context = OrbitalInputContext.Gameplay;
            private bool _suppressed;

            public OrbitalInputContext CurrentContext => _context;
            public PhysicalInputDeviceType ActivePhysicalDevice { get; set; } = PhysicalInputDeviceType.Gamepad;
            public bool IsInitialized => true;
            public bool IsGamepadConnected => true;
            public bool IsKeyboardConnected => true;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => "TestXboxPad";

            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled { get; set; } = true;
            public float GazeDwellDuration { get; set; } = 1.5f;
            public float PhysicalSuppressionDuration { get; set; } = 1.5f;
            public bool IsGazeDwellSuppressed => _suppressed;
            public bool ShouldAllowGazeDwell => IsGazeDwellEnabled && !_suppressed;
            public float RemainingDwellSuppressionSeconds => _suppressed ? PhysicalSuppressionDuration : 0f;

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

            public void SetContext(OrbitalInputContext next)
            {
                if (_context == next) return;
                OrbitalInputContext prev = _context;
                _context = next;
                OnContextChanged?.Invoke(prev, _context);
            }

            public void EmitGameplayInteract() => OnGameplayInteract?.Invoke();
            public void EmitGameplayBack() => OnGameplayBack?.Invoke();
            public void SetVRActionsEnabled(bool enabled) => AreVRActionsEnabled = enabled;
            public void SetGazeDwellEnabled(bool enabled) => IsGazeDwellEnabled = enabled;
            public void SetGazeDwellDuration(float durationSeconds) => GazeDwellDuration = durationSeconds;
            public void SetPhysicalSuppressionDuration(float durationSeconds) => PhysicalSuppressionDuration = durationSeconds;
            public void NotifyPhysicalDeviceUsed(PhysicalInputDeviceType deviceType) => ActivePhysicalDevice = deviceType;
            public void SuppressDwellTemporarily(float? customDurationSeconds = null) => _suppressed = true;
            public void ClearDwellSuppression() => _suppressed = false;
            public void RequestRecenter() { }
            public void RequestToggleVR() { }
        }

        private sealed class FakeContextController : IOrbitalInputContextController
        {
            private OrbitalInputContext _context = OrbitalInputContext.Gameplay;
            public OrbitalInputContext CurrentContext => _context;
            public OrbitalInputContext BaseApplicationContext => _context;
            public OrbitalInputContext PreviousContextBeforeVR => OrbitalInputContext.UI;
            public bool IsMenuOpen => _context == OrbitalInputContext.UI;
            public bool IsVRSessionActive => true;
            public bool IsSuspended => false;
            public bool AllowAutoEnterVRWhenMenuClosed { get; set; }
            public OrbitalContextTransitionInfo LastTransition { get; private set; }
            public int EnterUICount { get; private set; }
            public int EnterGameplayCount { get; private set; }

#pragma warning disable CS0067
            public event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;
#pragma warning restore CS0067

            public bool EnterUI()
            {
                OrbitalInputContext prev = _context;
                _context = OrbitalInputContext.UI;
                EnterUICount++;
                LastTransition = new OrbitalContextTransitionInfo(prev, _context, OrbitalContextTransitionReason.EnterUI);
                OnLifecycleTransition?.Invoke(LastTransition);
                return true;
            }

            public bool EnterGameplay()
            {
                OrbitalInputContext prev = _context;
                _context = OrbitalInputContext.Gameplay;
                EnterGameplayCount++;
                LastTransition = new OrbitalContextTransitionInfo(prev, _context, OrbitalContextTransitionReason.EnterGameplay);
                OnLifecycleTransition?.Invoke(LastTransition);
                return true;
            }

            public bool EnterVR() => false;
            public bool ExitVR() => false;
            public bool SuspendToNone() => false;
            public bool ResumeFromSuspend() => false;
            public void NotifyVRSessionStateChanged(bool isVRSessionActive) { }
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
        }

        private GameObject TrackGo(string name, params Type[] components)
        {
            var go = new GameObject(name, components);
            _createdObjects.Add(go);
            return go;
        }

        private TMP_Text MakeTmp(string name, Transform parent, TMP_FontAsset font)
        {
            GameObject go = TrackGo(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TMP_Text tmp = go.GetComponent<TMP_Text>();
            tmp.font = font;
            return tmp;
        }

        private OrbitalGazeActionButton MakeActionButton(string name, Transform parent, TMP_FontAsset font)
        {
            GameObject go = TrackGo(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider), typeof(OrbitalGazeActionButton));
            go.transform.SetParent(parent, false);
            TMP_Text lbl = MakeTmp(name + "_Lbl", go.transform, font);
            var btn = go.GetComponent<OrbitalGazeActionButton>();
            btn.ConfigureVisuals(go.GetComponent<Image>(), go.GetComponent<Button>(), lbl);
            return btn;
        }

        [Test]
        public void JourneyCatalog_HasAllEightPlanets_24Viewpoints_AndVietnameseFontGlyphCoverage()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

            Assert.That(catalog, Is.Not.Null, "Journey catalog must exist.");
            Assert.That(font, Is.Not.Null, "Inter-Vietnamese SDF font must exist.");
            Assert.That(catalog.ValidateCatalog(out string report), Is.True, report);
            Assert.That(catalog.Count, Is.EqualTo(8));

            string[] expectedIds = { "mercury", "venus", "earth", "mars", "jupiter", "saturn", "uranus", "neptune" };
            int totalViewpoints = 0;

            for (int i = 0; i < catalog.Count; i++)
            {
                OrbitalJourneyDestination dest = catalog.Destinations[i];
                Assert.That(dest.DestinationId, Is.EqualTo(expectedIds[i]));
                Assert.That(dest.PlanetDefinition, Is.Not.Null);
                Assert.That(dest.ViewpointCount, Is.EqualTo(3));
                Assert.That(dest.Viewpoints[0].ViewpointType, Is.EqualTo(OrbitalJourneyViewpointType.Overview));
                Assert.That(dest.Viewpoints[1].ViewpointType, Is.EqualTo(OrbitalJourneyViewpointType.HighlightFeature));
                Assert.That(dest.Viewpoints[2].ViewpointType, Is.EqualTo(OrbitalJourneyViewpointType.ScientificDiscovery));

                // Mercury and Venus have zero natural moons in NASA solar system facts
                if (dest.DestinationId == "mercury" || dest.DestinationId == "venus")
                {
                    Assert.That(dest.CompanionMoons.Length, Is.EqualTo(0));
                }

                // Font glyph checks on Vietnamese strings
                Assert.That(font.HasCharacters(dest.JourneyTitleVietnamese, out _, true, false), Is.True, dest.DestinationId);
                for (int v = 0; v < dest.ViewpointCount; v++)
                {
                    totalViewpoints++;
                    OrbitalJourneyViewpoint vp = dest.Viewpoints[v];
                    Assert.That(font.HasCharacters(vp.TitleVietnamese, out _, true, false), Is.True, vp.ViewpointId);
                    Assert.That(font.HasCharacters(vp.SummaryVietnamese, out _, true, false), Is.True, vp.ViewpointId);
                    for (int s = 0; s < vp.SubtitleLinesVietnamese.Length; s++)
                    {
                        Assert.That(font.HasCharacters(vp.SubtitleLinesVietnamese[s], out _, true, false), Is.True, $"{vp.ViewpointId}.sub{s}");
                    }
                }
            }

            Assert.That(totalViewpoints, Is.EqualTo(24));
        }

        [Test]
        public void JourneyTransition_FadesOutToMidpoint_ThenFadesIn_AndDisablesCurtainRendererWhenIdle()
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _createdObjects.Add(quad);
            MeshRenderer mr = quad.GetComponent<MeshRenderer>();

            GameObject ctrlGo = TrackGo("TransitionHost", typeof(OrbitalJourneyTransition));
            var transition = ctrlGo.GetComponent<OrbitalJourneyTransition>();
            transition.Configure(mr, 0.20f, 0.20f);

            Assert.That(transition.IsTransitioning, Is.False);
            Assert.That(mr.enabled, Is.False);

            int midpointCalls = 0;
            int completeCalls = 0;
            transition.BeginTransition(() => midpointCalls++, () => completeCalls++, immediate: false);

            Assert.That(transition.IsTransitioning, Is.True);
            transition.Tick(0.10f);
            Assert.That(mr.enabled, Is.True);
            Assert.That(midpointCalls, Is.EqualTo(0));

            transition.Tick(0.12f);
            Assert.That(midpointCalls, Is.EqualTo(1));
            Assert.That(completeCalls, Is.EqualTo(0));
            Assert.That(transition.IsTransitioning, Is.True);

            transition.Tick(0.25f);
            Assert.That(completeCalls, Is.EqualTo(1));
            Assert.That(transition.IsTransitioning, Is.False);
            Assert.That(mr.enabled, Is.False);
        }

        [Test]
        public void JourneyController_TransitionsHubToEarth_CyclesViewpointsAndPlanets_AndBackInterceptsWithoutOpeningMenu()
        {
            var journeyCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            var solarCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(SolarCatalogPath);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);

            var fakeInput = new FakeInputService();
            var fakeContext = new FakeContextController();

            // Menu Bridge
            GameObject menuRoot = TrackGo("VRMenuRoot");
            menuRoot.SetActive(false);
            GameObject menuBridgeGo = TrackGo("MenuBridge", typeof(OrbitalMenuContextBridge));
            var menuBridge = menuBridgeGo.GetComponent<OrbitalMenuContextBridge>();
            menuBridge.Configure(fakeContext, fakeInput, null, menuRoot);
            menuBridge.InvokeAwakeForEditModeTests();
            menuBridge.InvokeOnEnableForEditModeTests();

            // Hub Controller + InfoPanel with "BẮT ĐẦU HÀNH TRÌNH" button
            GameObject hubRoot = TrackGo("SolarSystemHubRoot");
            GameObject infoCanvas = TrackGo("PlanetInfoCanvas", typeof(OrbitalPlanetInfoPanel));
            GameObject cardRoot = TrackGo("PlanetInfoCard");
            cardRoot.transform.SetParent(infoCanvas.transform, false);
            cardRoot.SetActive(false);

            GameObject closeGo = TrackGo("BtnClose", typeof(Image), typeof(Button), typeof(BoxCollider), typeof(OrbitalPlanetPanelCloseInteractable));
            var closeInteractable = closeGo.GetComponent<OrbitalPlanetPanelCloseInteractable>();
            OrbitalGazeActionButton startJourneyBtn = MakeActionButton("BtnStartJourney", cardRoot.transform, font);

            var infoPanel = infoCanvas.GetComponent<OrbitalPlanetInfoPanel>();
            infoPanel.ConfigureReferences(
                cardRoot,
                cardRoot.AddComponent<Image>(),
                MakeTmp("Vi", cardRoot.transform, font),
                MakeTmp("Intl", cardRoot.transform, font),
                MakeTmp("Type", cardRoot.transform, font),
                MakeTmp("Dia", cardRoot.transform, font),
                MakeTmp("Dist", cardRoot.transform, font),
                MakeTmp("Orb", cardRoot.transform, font),
                MakeTmp("Rot", cardRoot.transform, font),
                MakeTmp("Intro", cardRoot.transform, font),
                MakeTmp("Facts", cardRoot.transform, font),
                MakeTmp("Footer", cardRoot.transform, font),
                closeInteractable,
                closeGo.GetComponent<Button>());
            infoPanel.ConfigureJourneyControl(startJourneyBtn);
            infoPanel.InvokeAwakeForEditModeTests();
            infoPanel.InvokeOnEnableForEditModeTests();

            GameObject planetGo = TrackGo("Planet_Earth", typeof(SphereCollider), typeof(OrbitalPlanetInteractable));
            var earthInteractable = planetGo.GetComponent<OrbitalPlanetInteractable>();
            earthInteractable.Configure(solarCatalog.GetById("earth"), planetGo.transform, planetGo.AddComponent<MeshRenderer>());

            GameObject hubCtrlGo = TrackGo("HubCtrl", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubCtrlGo.GetComponent<OrbitalSolarSystemHubController>();
            hubCtrl.Configure(solarCatalog, hubRoot, null, infoPanel, new[] { earthInteractable }, fakeInput);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            Assert.That(hubCtrl.IsHubActive, Is.True);

            // Journey HUD + Diorama + Pooled Moons + Prebuilt Prop Slots
            GameObject journeyRoot = TrackGo("JourneyRoot");
            GameObject dioramaRoot = TrackGo("DioramaRoot");
            GameObject tiltPivot = TrackGo("TiltPivot");
            GameObject planetSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _createdObjects.Add(planetSphere);
            GameObject cloudsSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _createdObjects.Add(cloudsSphere);
            GameObject ringGo = TrackGo("Ring", typeof(MeshFilter), typeof(MeshRenderer));

            var moonPool = new MeshRenderer[4];
            for (int i = 0; i < 4; i++)
            {
                GameObject m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _createdObjects.Add(m);
                m.SetActive(false);
                moonPool[i] = m.GetComponent<MeshRenderer>();
            }

            GameObject issSlotGo = TrackGo("Slot_ISS");
            issSlotGo.SetActive(false);
            var issSlot = new OrbitalJourneyPropSlot();
            issSlot.Configure("iss", issSlotGo);

            GameObject roverSlotGo = TrackGo("Slot_Rover");
            roverSlotGo.SetActive(false);
            var roverSlot = new OrbitalJourneyPropSlot();
            roverSlot.Configure("mars_rover", roverSlotGo);

            GameObject fadeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _createdObjects.Add(fadeQuad);
            GameObject hudGo = TrackGo("JourneyHud", typeof(OrbitalJourneyHUD));
            var hud = hudGo.GetComponent<OrbitalJourneyHUD>();
            OrbitalGazeActionButton topic0 = MakeActionButton("T0", hudGo.transform, font);
            OrbitalGazeActionButton topic1 = MakeActionButton("T1", hudGo.transform, font);
            OrbitalGazeActionButton topic2 = MakeActionButton("T2", hudGo.transform, font);
            OrbitalGazeActionButton prevP = MakeActionButton("PP", hudGo.transform, font);
            OrbitalGazeActionButton prevV = MakeActionButton("PV", hudGo.transform, font);
            OrbitalGazeActionButton nextV = MakeActionButton("NV", hudGo.transform, font);
            OrbitalGazeActionButton nextP = MakeActionButton("NP", hudGo.transform, font);
            OrbitalGazeActionButton retHub = MakeActionButton("Ret", hudGo.transform, font);
            OrbitalGazeActionButton audioBtn = MakeActionButton("Audio", hudGo.transform, font);

            hud.ConfigureReferences(
                hudGo,
                hudGo.AddComponent<Image>(),
                MakeTmp("DestTitle", hudGo.transform, font),
                MakeTmp("Counter", hudGo.transform, font),
                MakeTmp("Heading", hudGo.transform, font),
                MakeTmp("Summary", hudGo.transform, font),
                MakeTmp("Subtitle", hudGo.transform, font),
                MakeTmp("PropBadge", hudGo.transform, font),
                MakeTmp("Hint", hudGo.transform, font),
                topic0, topic1, topic2, prevP, prevV, nextV, nextP, retHub, audioBtn);
            hud.InvokeAwakeForEditModeTests();
            hud.InvokeOnEnableForEditModeTests();

            GameObject journeyCtrlGo = TrackGo("JourneyCtrl", typeof(OrbitalJourneyTransition), typeof(OrbitalJourneyController), typeof(AudioSource));
            var transition = journeyCtrlGo.GetComponent<OrbitalJourneyTransition>();
            transition.Configure(fadeQuad.GetComponent<MeshRenderer>(), 0.15f, 0.15f);

            var narrationSource = journeyCtrlGo.GetComponent<AudioSource>();
            narrationSource.playOnAwake = false;

            var journeyCtrl = journeyCtrlGo.GetComponent<OrbitalJourneyController>();
            journeyCtrl.Configure(
                journeyCatalog,
                hubCtrl,
                menuBridge,
                fakeInput,
                null,
                null,
                journeyRoot,
                dioramaRoot.transform,
                tiltPivot.transform,
                planetSphere.transform,
                planetSphere.GetComponent<MeshRenderer>(),
                cloudsSphere.GetComponent<MeshRenderer>(),
                ringGo.GetComponent<MeshRenderer>(),
                hud,
                transition,
                moonPool,
                new[] { issSlot, roverSlot },
                narrationSource);
            journeyCtrl.InvokeAwakeForEditModeTests();
            journeyCtrl.InvokeOnEnableForEditModeTests();

            // 1. Select Earth on Hub & gaze-activate "BẮT ĐẦU HÀNH TRÌNH"
            hubCtrl.SelectPlanet(earthInteractable);
            Assert.That(infoPanel.IsOpen, Is.True);
            startJourneyBtn.OnGazeActivate();
            Assert.That(journeyCtrl.IsTransitioning, Is.True);

            // Step through Fade Out -> Midpoint swap -> Fade In
            journeyCtrl.StepForEditModeTests(0.18f);
            journeyCtrl.StepForEditModeTests(0.18f);

            Assert.That(journeyCtrl.IsTransitioning, Is.False);
            Assert.That(journeyCtrl.IsJourneyActive, Is.True);
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("earth"));
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(0));
            Assert.That(hud.DestinationTitleText.text, Is.EqualTo("Hành trình tới Trái Đất"));
            Assert.That(issSlotGo.activeSelf, Is.False, "ISS stays inactive until Earth Science viewpoint.");
            Assert.That(audioBtn.Interactable, Is.False, "Optional narration clip is null => gracefully disabled subtitle mode.");
            Assert.DoesNotThrow(() => journeyCtrl.ToggleNarrationPlayback());

            // 2. Activate Topic 3 (Science) -> ISS prop activates on demand & rover remains inactive
            topic2.OnGazeActivate();
            journeyCtrl.StepForEditModeTests(0.18f);
            journeyCtrl.StepForEditModeTests(0.18f);
            Assert.That(journeyCtrl.CurrentViewpointIndex, Is.EqualTo(2));
            Assert.That(issSlotGo.activeSelf, Is.True);
            Assert.That(roverSlotGo.activeSelf, Is.False);

            // 3. Navigate Next Planet -> switches to Mars cleanly and turns ISS off
            nextP.OnGazeActivate();
            journeyCtrl.StepForEditModeTests(0.18f);
            journeyCtrl.StepForEditModeTests(0.18f);
            Assert.That(journeyCtrl.CurrentDestination.DestinationId, Is.EqualTo("mars"));
            Assert.That(issSlotGo.activeSelf, Is.False);

            // 4. Advance subtitle timer cleanly without exception
            string initialSub = hud.SubtitleText.text;
            journeyCtrl.StepForEditModeTests(6.0f);
            Assert.That(hud.SubtitleText.text, Is.Not.EqualTo(initialSub));

            // 5. Xbox B / Back while in Journey -> returns to Solar System Hub, NOT directly to VR Menu
            fakeInput.EmitGameplayBack();
            Assert.That(fakeContext.EnterUICount, Is.EqualTo(0), "Back in Journey must NOT open VR Menu directly.");

            journeyCtrl.StepForEditModeTests(0.18f);
            journeyCtrl.StepForEditModeTests(0.18f);

            Assert.That(journeyCtrl.IsJourneyActive, Is.False);
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(fakeInput.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(fakeContext.EnterUICount, Is.EqualTo(0));

            // 6. Xbox B / Back now that user is back at Hub -> opens VR Menu normally
            fakeInput.EmitGameplayBack();
            Assert.That(fakeContext.EnterUICount, Is.EqualTo(1));
        }

        [Test]
        public void EarthJourney_CompanionMoon_OrbitsEllipticallyAndClearsEarthAndIssAcrossRevolution()
        {
            OrbitalJourneyDestination earthDest = AssetDatabase.LoadAssetAtPath<OrbitalJourneyDestination>(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_03_Earth.asset");
            Assert.That(earthDest, Is.Not.Null);
            Assert.That(earthDest.CompanionMoons.Length, Is.EqualTo(1));

            OrbitalJourneyMoonSpec moonSpec = earthDest.CompanionMoons[0];
            Assert.That(moonSpec.OrbitAroundPlanet, Is.True);
            Assert.That(moonSpec.OrbitEccentricity, Is.GreaterThanOrEqualTo(0.30f));

            OrbitalJourneyViewpoint scienceVp = earthDest.GetViewpoint(2);
            Assert.That(scienceVp, Is.Not.Null);
            Assert.That(scienceVp.ShowCompanionMoons, Is.True);
            Assert.That(scienceVp.ShowDestinationProp, Is.True);

            Quaternion planeRot = Quaternion.Euler(moonSpec.OrbitPlaneEulerAngles);
            float scale = Mathf.Max(0.4f, scienceVp.DioramaScaleMultiplier);
            float aScaled = moonSpec.OrbitSemiMajorAxisMeters * scale;

            // Sweep full 360 deg ellipse to prove Moon clears Earth (r=0.74 + moon r=0.14) and ISS prop (r~0.40) at all phases
            for (int deg = 0; deg < 360; deg += 2)
            {
                Vector3 localOffset = ORBITAL.SolarSystem.OrbitalEllipticalOrbitMath.EvaluateLocalOffset(
                    deg,
                    aScaled,
                    moonSpec.OrbitEccentricity,
                    planeRot);
                float distToEarth = localOffset.magnitude;
                Vector3 moonSciencePos = scienceVp.PlanetOffsetFromEye + localOffset;
                float distToIss = Vector3.Distance(moonSciencePos, scienceVp.PropOffsetFromEye);

                Assert.That(distToEarth, Is.GreaterThan(1.00f), $"Moon clipped Earth at phase {deg} deg");
                Assert.That(distToIss, Is.GreaterThan(0.80f), $"Moon came too close to ISS at phase {deg} deg");
            }
        }
    }
}
