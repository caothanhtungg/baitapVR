using System;
using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode unit & integration tests for Phase 3.1 Solar System Creator Lite (<c>KIẾN TẠO HỆ MẶT TRỜI</c>).
    /// Covers all 8 planet selections, default parameter fidelity, safe non-crossing radius overrides,
    /// live orbital inclination + LineRenderer updates, independent revolution & axial spin speeds (including 0x pause),
    /// immutable planet sizes/ordering/IDs/Sun position, Gaze Dwell + Xbox A/B controls, and non-persistence across restarts.
    /// </summary>
    [TestFixture]
    public sealed class OrbitalSolarSystemCreatorTests
    {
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
            public float GazeDwellDuration { get; set; } = 1.0f;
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

            public void EmitGameplayInteract()
            {
                SetSuppressed(true);
                OnGameplayInteract?.Invoke();
            }

            public void EmitGameplayBack() => OnGameplayBack?.Invoke();
            public void SetVRActionsEnabled(bool enabled) => AreVRActionsEnabled = enabled;
            public void SetGazeDwellEnabled(bool enabled) => IsGazeDwellEnabled = enabled;
            public void SetGazeDwellDuration(float durationSeconds) => GazeDwellDuration = durationSeconds;
            public void SetPhysicalSuppressionDuration(float durationSeconds) => PhysicalSuppressionDuration = durationSeconds;
            public void NotifyPhysicalDeviceUsed(PhysicalInputDeviceType deviceType) => ActivePhysicalDevice = deviceType;
            public void SuppressDwellTemporarily(float? customDurationSeconds = null) => SetSuppressed(true);
            public void ClearDwellSuppression() => SetSuppressed(false);
            public void RequestRecenter() { }
            public void RequestToggleVR() { }

            private void SetSuppressed(bool suppressed)
            {
                if (_suppressed == suppressed) return;
                _suppressed = suppressed;
                OnGazeDwellSuppressionChanged?.Invoke(_suppressed);
            }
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
            public int EnterUICount { get; private set; }

#pragma warning disable CS0067
            public event Action<OrbitalContextTransitionInfo> OnLifecycleTransition;
#pragma warning restore CS0067

            public bool EnterUI()
            {
                OrbitalInputContext prev = _context;
                _context = OrbitalInputContext.UI;
                EnterUICount++;
                OnLifecycleTransition?.Invoke(new OrbitalContextTransitionInfo(prev, _context, OrbitalContextTransitionReason.EnterUI));
                return true;
            }

            public bool EnterGameplay()
            {
                OrbitalInputContext prev = _context;
                _context = OrbitalInputContext.Gameplay;
                OnLifecycleTransition?.Invoke(new OrbitalContextTransitionInfo(prev, _context, OrbitalContextTransitionReason.EnterGameplay));
                return true;
            }

            public bool EnterVR() => false;
            public bool ExitVR() => false;
            public bool SuspendToNone() => false;
            public bool ResumeFromSuspend() => false;
            public void NotifyVRSessionStateChanged(bool isVRSessionActive) { }
        }

        private sealed class FakeGazeTargetSource : IOrbitalGazeTargetSource
        {
            public OrbitalDetectedGazeTarget CurrentDetection { get; private set; }
            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;
            public void SetDwellProgress(float normalizedProgress) { }
            public void SetDwellSuppressedFeedback(bool isSuppressed) { }
            public void SetReticleVisible(bool visible) { }

            public void LookAtGameplayInteractable(IOrbitalGazeInteractable interactable, Collider col, GameObject targetObj)
            {
                var target = new OrbitalGazeTarget(targetObj.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D);
                var next = new OrbitalDetectedGazeTarget(
                    target, col, targetObj, null, interactable, true, 2.5f, targetObj.transform.position);
                OrbitalDetectedGazeTarget prev = CurrentDetection;
                CurrentDetection = next;
                if (prev.Target != next.Target) OnTargetChanged?.Invoke(prev, next);
                OnTargetUpdated?.Invoke(next);
            }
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

        private OrbitalGazeActionButton MakeActionButton(string name, Transform parent, TMP_FontAsset font, string label = "")
        {
            GameObject go = TrackGo(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider), typeof(OrbitalGazeActionButton));
            go.transform.SetParent(parent, false);
            TMP_Text lbl = MakeTmp(name + "_Lbl", go.transform, font);
            lbl.text = label;
            var btn = go.GetComponent<OrbitalGazeActionButton>();
            btn.ConfigureVisuals(go.GetComponent<Image>(), go.GetComponent<Button>(), lbl);
            return btn;
        }

        private (
            OrbitalSolarSystemCatalog catalog,
            OrbitalSolarSystemOrbitController orbitCtrl,
            OrbitalSolarSystemHubController hubCtrl,
            OrbitalSolarSystemCreatorPanel panel,
            OrbitalSolarSystemCreatorController creatorCtrl,
            OrbitalMenuContextBridge menuBridge,
            OrbitalGazeCoordinator gazeCoord,
            FakeGazeTargetSource gazeSource,
            FakeInputService fakeInput,
            FakeContextController fakeContext,
            Transform sunTransform,
            GameObject hubHudCanvasRoot,
            OrbitalGazeActionButton enterCreatorBtn) CreateCreatorHarness()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(SolarCatalogPath);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.PlanetCount, Is.EqualTo(8));
            Assert.That(font, Is.Not.Null);

            var fakeInput = new FakeInputService();
            var fakeContext = new FakeContextController();
            var gazeSource = new FakeGazeTargetSource();

            GameObject coordGo = TrackGo("GazeCoord", typeof(OrbitalGazeCoordinator));
            var gazeCoord = coordGo.GetComponent<OrbitalGazeCoordinator>();
            gazeCoord.Configure(fakeInput, gazeSource, null, new OrbitalDwellConfig(1.0f, 0.25f));
            gazeCoord.InvokeAwakeForEditModeTests();
            gazeCoord.InvokeOnEnableForEditModeTests();

            GameObject menuRoot = TrackGo("VRMenuRoot");
            menuRoot.SetActive(false);
            GameObject menuBridgeGo = TrackGo("MenuBridge", typeof(OrbitalMenuContextBridge));
            var menuBridge = menuBridgeGo.GetComponent<OrbitalMenuContextBridge>();
            menuBridge.Configure(fakeContext, fakeInput, null, menuRoot);
            menuBridge.InvokeAwakeForEditModeTests();
            menuBridge.InvokeOnEnableForEditModeTests();

            GameObject hubRoot = TrackGo("SolarSystemHubRoot");
            GameObject sunGo = TrackGo("Sun");
            sunGo.transform.SetParent(hubRoot.transform, false);
            GameObject orbitHost = TrackGo("PlanetarySystem", typeof(OrbitalSolarSystemOrbitController));
            orbitHost.transform.SetParent(hubRoot.transform, false);
            var orbitCtrl = orbitHost.GetComponent<OrbitalSolarSystemOrbitController>();

            var entries = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry[8];
            var planetInteractables = new OrbitalPlanetInteractable[8];
            for (int i = 0; i < 8; i++)
            {
                OrbitalPlanetDefinition def = catalog.Planets[i];
                GameObject pNode = TrackGo(def.InternationalName, typeof(SphereCollider), typeof(OrbitalPlanetInteractable));
                pNode.transform.SetParent(orbitHost.transform, false);

                GameObject meshObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _createdObjects.Add(meshObj);
                meshObj.transform.SetParent(pNode.transform, false);
                meshObj.transform.localScale = Vector3.one * def.VisualDiameterMeters;

                var interactable = pNode.GetComponent<OrbitalPlanetInteractable>();
                interactable.Configure(def, meshObj.transform, meshObj.GetComponent<MeshRenderer>());
                planetInteractables[i] = interactable;

                GameObject lineGo = TrackGo($"Orbit_{def.InternationalName}", typeof(LineRenderer));
                lineGo.transform.SetParent(hubRoot.transform, false);
                var lr = lineGo.GetComponent<LineRenderer>();

                entries[i] = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = def,
                    orbitNode = pNode.transform,
                    spinNode = meshObj.transform,
                    orbitPathLine = lr
                };
            }
            orbitCtrl.Configure(entries, sunGo.transform, 4f);

            GameObject hubHudCanvasRoot = TrackGo("HubHudCanvas");
            hubHudCanvasRoot.transform.SetParent(hubRoot.transform, false);
            OrbitalGazeActionButton enterCreatorBtn = MakeActionButton("BtnEnterCreator", hubHudCanvasRoot.transform, font, "KIẾN TẠO HỆ MẶT TRỜI");

            GameObject creatorRoot = TrackGo("CreatorPanelCanvas", typeof(OrbitalSolarSystemCreatorPanel));
            creatorRoot.transform.SetParent(hubRoot.transform, false);
            GameObject creatorCard = TrackGo("CreatorPanelCard");
            creatorCard.transform.SetParent(creatorRoot.transform, false);
            var panel = creatorRoot.GetComponent<OrbitalSolarSystemCreatorPanel>();

            var planetBtns = new OrbitalGazeActionButton[8];
            for (int i = 0; i < 8; i++)
            {
                planetBtns[i] = MakeActionButton($"BtnSelect_{i}", creatorCard.transform, font, catalog.Planets[i].VietnameseName);
            }

            OrbitalGazeActionButton rMin = MakeActionButton("RMin", creatorCard.transform, font, "-");
            OrbitalGazeActionButton rMax = MakeActionButton("RPlus", creatorCard.transform, font, "+");
            OrbitalGazeActionButton iMin = MakeActionButton("IMin", creatorCard.transform, font, "-");
            OrbitalGazeActionButton iMax = MakeActionButton("IPlus", creatorCard.transform, font, "+");
            OrbitalGazeActionButton oMin = MakeActionButton("OMin", creatorCard.transform, font, "-");
            OrbitalGazeActionButton oMax = MakeActionButton("OPlus", creatorCard.transform, font, "+");
            OrbitalGazeActionButton sMin = MakeActionButton("SMin", creatorCard.transform, font, "-");
            OrbitalGazeActionButton sMax = MakeActionButton("SPlus", creatorCard.transform, font, "+");
            OrbitalGazeActionButton retHub = MakeActionButton("RetHub", creatorCard.transform, font, "QUAY LẠI HỆ MẶT TRỜI");

            panel.ConfigureReferences(
                creatorCard,
                MakeTmp("Title", creatorCard.transform, font),
                MakeTmp("Banner", creatorCard.transform, font),
                MakeTmp("Disclaimer", creatorCard.transform, font),
                MakeTmp("Hint", creatorCard.transform, font),
                planetBtns,
                rMin, rMax, MakeTmp("RVal", creatorCard.transform, font),
                iMin, iMax, MakeTmp("IVal", creatorCard.transform, font),
                oMin, oMax, MakeTmp("OVal", creatorCard.transform, font),
                sMin, sMax, MakeTmp("SVal", creatorCard.transform, font),
                retHub);
            panel.InvokeAwakeForEditModeTests();
            panel.InvokeOnEnableForEditModeTests();

            GameObject hubCtrlGo = TrackGo("HubCtrl", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubCtrlGo.GetComponent<OrbitalSolarSystemHubController>();
            hubCtrl.Configure(catalog, hubRoot, orbitCtrl, null, planetInteractables, fakeInput, gazeCoord);
            hubCtrl.ConfigureCreatorControls(hubHudCanvasRoot, enterCreatorBtn);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            GameObject creatorCtrlGo = TrackGo("CreatorCtrl", typeof(OrbitalSolarSystemCreatorController));
            var creatorCtrl = creatorCtrlGo.GetComponent<OrbitalSolarSystemCreatorController>();
            creatorCtrl.Configure(orbitCtrl, hubCtrl, panel, menuBridge, fakeInput);
            creatorCtrl.InvokeAwakeForEditModeTests();
            creatorCtrl.InvokeOnEnableForEditModeTests();

            return (catalog, orbitCtrl, hubCtrl, panel, creatorCtrl, menuBridge, gazeCoord, gazeSource, fakeInput, fakeContext, sunGo.transform, hubHudCanvasRoot, enterCreatorBtn);
        }

        [Test]
        public void Creator_EightPlanetsSelectable_DefaultsMatchCatalog_AndOrderingIdsSizesSunRemainInvariant()
        {
            var h = CreateCreatorHarness();
            Assert.That(h.panel.IsOpen, Is.False);
            Assert.That(h.hubHudCanvasRoot.activeSelf, Is.True);

            Vector3[] initialScales = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                initialScales[i] = h.hubCtrl.Planets[i].transform.GetChild(0).localScale;
            }

            // Enter Creator via Gaze activation of KIẾN TẠO HỆ MẶT TRỜI
            h.enterCreatorBtn.OnGazeActivate();
            Assert.That(h.creatorCtrl.IsCreatorActive, Is.True);
            Assert.That(h.panel.IsOpen, Is.True);
            Assert.That(h.hubHudCanvasRoot.activeSelf, Is.False);
            Assert.That(h.sunTransform.localPosition, Is.EqualTo(Vector3.zero));

            string[] expectedIds = { "mercury", "venus", "earth", "mars", "jupiter", "saturn", "uranus", "neptune" };

            for (int i = 0; i < 8; i++)
            {
                h.panel.PlanetButtons[i].OnGazeActivate();
                Assert.That(h.creatorCtrl.SelectedPlanetIndex, Is.EqualTo(i));
                Assert.That(h.creatorCtrl.SelectedPlanetDefinition.PlanetId, Is.EqualTo(expectedIds[i]));
                Assert.That(h.creatorCtrl.SelectedPlanetDefinition.OrderFromSun, Is.EqualTo(i + 1));

                Assert.That(h.orbitCtrl.GetPlanetDesiredRadiusMultiplier(i), Is.EqualTo(1.0f).Within(0.001f));
                Assert.That(h.orbitCtrl.GetPlanetEffectiveRadiusMeters(i), Is.EqualTo(h.catalog.Planets[i].CompressedOrbitRadiusMeters).Within(0.001f));
                Assert.That(h.orbitCtrl.GetPlanetInclinationDegrees(i), Is.EqualTo(0f).Within(0.001f));
                Assert.That(h.orbitCtrl.GetPlanetOrbitSpeedMultiplier(i), Is.EqualTo(1.0f).Within(0.001f));
                Assert.That(h.orbitCtrl.GetPlanetSpinSpeedMultiplier(i), Is.EqualTo(1.0f).Within(0.001f));
            }

            // Apply wide overrides across planets
            h.panel.PlanetButtons[0].OnGazeActivate();
            h.creatorCtrl.SetOrbitRadiusMultiplier(1.50f);
            h.creatorCtrl.SetInclinationOffsetDegrees(-15f);
            h.panel.PlanetButtons[5].OnGazeActivate();
            h.creatorCtrl.SetOrbitRadiusMultiplier(1.45f);
            h.creatorCtrl.SetInclinationOffsetDegrees(+15f);

            // Exit selection highlight back to Hub and verify base sizes, IDs, order, non-crossing clearances, and Sun fixed
            h.panel.ReturnHubButton.OnGazeActivate();

            for (int i = 0; i < 8; i++)
            {
                Assert.That(h.orbitCtrl.GetPlanetDefinition(i).PlanetId, Is.EqualTo(expectedIds[i]));
                Assert.That(h.hubCtrl.Planets[i].transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(h.hubCtrl.Planets[i].transform.GetChild(0).localScale, Is.EqualTo(initialScales[i]));
                if (i > 0)
                {
                    float prevR = h.orbitCtrl.GetPlanetEffectiveRadiusMeters(i - 1);
                    float curR = h.orbitCtrl.GetPlanetEffectiveRadiusMeters(i);
                    float prevHalf = h.catalog.Planets[i - 1].VisualDiameterMeters * 0.5f * 1.03f;
                    float curHalf = h.catalog.Planets[i].VisualDiameterMeters * 0.5f * 1.03f;
                    Assert.That(curR, Is.GreaterThan(prevR + prevHalf + curHalf));
                }
            }
            Assert.That(h.sunTransform.localPosition, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Creator_RadiusInclinationAndSpeedControls_UpdateLivePositionVisibleOrbitAndPauseAtZero()
        {
            var h = CreateCreatorHarness();
            h.creatorCtrl.EnterCreatorMode(2); // Trái Đất (index 2, base radius 2.50m)

            // 1. Radius + steps -> updates planet radial distance AND LineRenderer orbit radius immediately
            float baseRadius = h.orbitCtrl.GetPlanetEffectiveRadiusMeters(2);
            h.panel.RadiusPlusButton.OnGazeActivate();
            h.panel.RadiusPlusButton.OnGazeActivate();
            h.panel.RadiusPlusButton.OnGazeActivate(); // +0.15x => 1.15x = 2.875m

            float updatedRadius = h.orbitCtrl.GetPlanetEffectiveRadiusMeters(2);
            Assert.That(updatedRadius, Is.GreaterThan(baseRadius + 0.30f));

            Vector3 earthPos = h.orbitCtrl.GetCurrentOrbitLocalPosition(2);
            Assert.That(earthPos.magnitude, Is.EqualTo(updatedRadius).Within(0.001f));

            LineRenderer earthLine = h.orbitCtrl.GetOrbitPathLine(2);
            Assert.That(earthLine.GetPosition(0).magnitude, Is.EqualTo(updatedRadius).Within(0.001f));

            // 2. Inclination +4 steps (+12°) -> tilts planet orbital plane Y AND LineRenderer path points
            h.panel.InclinationPlusButton.OnGazeActivate();
            h.panel.InclinationPlusButton.OnGazeActivate();
            h.panel.InclinationPlusButton.OnGazeActivate();
            h.panel.InclinationPlusButton.OnGazeActivate();
            Assert.That(h.orbitCtrl.GetPlanetInclinationDegrees(2), Is.EqualTo(12f).Within(0.01f));

            // LineRenderer vertex at 90 degrees (index 18 of 72) sits at flatX = +updatedRadius => non-zero Y height!
            Vector3 qtrVertex = earthLine.GetPosition(18);
            Assert.That(qtrVertex.y, Is.EqualTo(updatedRadius * Mathf.Sin(12f * Mathf.Deg2Rad)).Within(0.01f));
            Assert.That(h.orbitCtrl.GetCurrentOrbitLocalPosition(2).magnitude, Is.EqualTo(updatedRadius).Within(0.001f));

            // 3. Revolution speed 2.0x vs 0.0x Pause
            float angleBefore = h.orbitCtrl.GetCurrentOrbitAngle(2);
            h.creatorCtrl.SetOrbitSpeedMultiplier(2.0f);
            h.orbitCtrl.StepOrbits(1.0f);
            float expectedDelta = h.catalog.Planets[2].OrbitAngularSpeedDegPerSec * 2.0f;
            Assert.That(Mathf.DeltaAngle(angleBefore, h.orbitCtrl.GetCurrentOrbitAngle(2)), Is.EqualTo(expectedDelta).Within(0.01f));

            // Setting orbit speed to 0 pauses orbital revolution cleanly while axial spin still advances
            h.creatorCtrl.SetOrbitSpeedMultiplier(0f);
            float frozenAngle = h.orbitCtrl.GetCurrentOrbitAngle(2);
            float spinBefore = h.hubCtrl.Planets[2].transform.GetChild(0).localEulerAngles.y;
            h.orbitCtrl.StepOrbits(1.0f);
            Assert.That(h.orbitCtrl.GetCurrentOrbitAngle(2), Is.EqualTo(frozenAngle).Within(0.0001f));
            float spinAfter = h.hubCtrl.Planets[2].transform.GetChild(0).localEulerAngles.y;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(spinBefore, spinAfter)), Is.GreaterThan(1.0f));

            // 4. Axial spin speed 0 pauses axial spin cleanly while other planets still advance
            h.creatorCtrl.SetSpinSpeedMultiplier(0f);
            float spinFrozen = h.hubCtrl.Planets[2].transform.GetChild(0).localEulerAngles.y;
            float mercuryBefore = h.orbitCtrl.GetCurrentOrbitAngle(0);
            h.orbitCtrl.StepOrbits(1.0f);
            Assert.That(Mathf.DeltaAngle(spinFrozen, h.hubCtrl.Planets[2].transform.GetChild(0).localEulerAngles.y), Is.EqualTo(0f).Within(0.001f));
            Assert.That(Mathf.DeltaAngle(mercuryBefore, h.orbitCtrl.GetCurrentOrbitAngle(0)), Is.GreaterThan(1.0f));
        }

        [Test]
        public void Creator_GazeDwell_PhysicalXboxA_AndBackReturnWorkCleanlyWithoutMenuOverlapOrPersistence()
        {
            var h = CreateCreatorHarness();

            // 1. Gaze Dwell activates BtnEnterCreator cleanly once
            h.gazeSource.LookAtGameplayInteractable(h.enterCreatorBtn, h.enterCreatorBtn.GetComponent<Collider>(), h.enterCreatorBtn.gameObject);
            h.gazeCoord.Tick(1.1f);
            Assert.That(h.creatorCtrl.IsCreatorActive, Is.True);
            Assert.That(h.creatorCtrl.CreatorEnterCount, Is.EqualTo(1));

            // 2. Physical Xbox A while gazing Mars selector selects Mars & suppresses Dwell
            OrbitalGazeActionButton marsBtn = h.panel.PlanetButtons[3];
            h.gazeSource.LookAtGameplayInteractable(marsBtn, marsBtn.GetComponent<Collider>(), marsBtn.gameObject);
            h.fakeInput.EmitGameplayInteract();
            Assert.That(h.creatorCtrl.SelectedPlanetIndex, Is.EqualTo(3));
            Assert.That(h.fakeInput.IsGazeDwellSuppressed, Is.True);

            // Verify Dwell suppression stops accidental dwell activation on ReturnHub right after Xbox A
            h.gazeSource.LookAtGameplayInteractable(h.panel.ReturnHubButton, h.panel.ReturnHubButton.GetComponent<Collider>(), h.panel.ReturnHubButton.gameObject);
            h.gazeCoord.Tick(1.5f);
            Assert.That(h.creatorCtrl.IsCreatorActive, Is.True, "Suppressed Dwell must not exit Creator immediately after physical input.");

            // 3. Xbox B / Android Back returns to Hub (does NOT open VR Menu)
            h.fakeInput.EmitGameplayBack();
            Assert.That(h.creatorCtrl.IsCreatorActive, Is.False);
            Assert.That(h.panel.IsOpen, Is.False);
            Assert.That(h.hubHudCanvasRoot.activeSelf, Is.True);
            Assert.That(h.fakeContext.EnterUICount, Is.EqualTo(0));

            // 4. Subsequent Xbox B from Hub opens VR Menu normally
            h.fakeInput.EmitGameplayBack();
            Assert.That(h.fakeContext.EnterUICount, Is.EqualTo(1));

            // 5. Verify fresh orbit controller starts from clean NASA defaults (zero PlayerPrefs persistence)
            GameObject freshHost = TrackGo("FreshOrbitHost", typeof(OrbitalSolarSystemOrbitController));
            var freshOrbit = freshHost.GetComponent<OrbitalSolarSystemOrbitController>();
            freshOrbit.Configure(new[]
            {
                new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = h.catalog.Planets[2],
                    orbitNode = freshHost.transform,
                    spinNode = freshHost.transform
                }
            });
            Assert.That(freshOrbit.GetPlanetDesiredRadiusMultiplier(0), Is.EqualTo(1.0f));
            Assert.That(freshOrbit.GetPlanetInclinationDegrees(0), Is.EqualTo(0f));
            Assert.That(freshOrbit.GetPlanetOrbitSpeedMultiplier(0), Is.EqualTo(1.0f));
            Assert.That(freshOrbit.GetPlanetSpinSpeedMultiplier(0), Is.EqualTo(1.0f));
        }
    }
}
