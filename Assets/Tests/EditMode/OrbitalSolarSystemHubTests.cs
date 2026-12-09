using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.SolarSystem;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode unit and integration tests for ORBITAL Phase 1 Solar System Exploration Hub.
    /// Verifies NASA-sourced catalog integrity, Vietnamese educational localization & SDF glyph coverage,
    /// zero-alloc orbit simulation, MaterialPropertyBlock hover/selection, Gaze Dwell & Xbox A / E activation,
    /// info panel open/switch/close flow, and Gameplay <-> Menu visibility toggling.
    /// </summary>
    [TestFixture]
    public sealed class OrbitalSolarSystemHubTests
    {
        private const string CatalogPath = "Assets/ORBITAL/ScriptableObjects/Planets/OrbitalSolarSystemCatalog.asset";
        private const string FontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<UnityEngine.Object> _createdMaterials = new List<UnityEngine.Object>();
        private readonly List<OrbitalGazeCoordinator> _createdCoordinators = new List<OrbitalGazeCoordinator>();
        private readonly List<OrbitalSolarSystemHubController> _createdHubControllers = new List<OrbitalSolarSystemHubController>();

        private sealed class FakeInputService : IOrbitalInputService
        {
            private OrbitalInputContext _context = OrbitalInputContext.Gameplay;
            private bool _isSuppressed;

            public OrbitalInputContext CurrentContext => _context;
            public PhysicalInputDeviceType ActivePhysicalDevice { get; set; } = PhysicalInputDeviceType.Gamepad;
            public bool IsInitialized => true;
            public bool IsGamepadConnected => true;
            public bool IsKeyboardConnected => true;
            public bool IsMouseConnected => false;
            public bool IsTouchscreenConnected => false;
            public string ActiveGamepadName => "TestGamepad";

            public bool IsGazeTargetingAllowed => true;
            public bool IsGazeDwellEnabled { get; set; } = true;
            public float GazeDwellDuration { get; set; } = 1.75f;
            public float PhysicalSuppressionDuration { get; set; } = 1.75f;
            public bool IsGazeDwellSuppressed => _isSuppressed;
            public bool ShouldAllowGazeDwell => IsGazeDwellEnabled && !_isSuppressed;
            public float RemainingDwellSuppressionSeconds => _isSuppressed ? PhysicalSuppressionDuration : 0f;

            public bool AreVRActionsEnabled { get; set; } = true;
            public bool IsToggleVRAvailable => _context == OrbitalInputContext.UI || _context == OrbitalInputContext.VR;
            public bool IsRecenterAvailable => _context == OrbitalInputContext.VR;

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

            public void SetContext(OrbitalInputContext next)
            {
                if (_context == next)
                {
                    return;
                }

                OrbitalInputContext prev = _context;
                _context = next;
                OnContextChanged?.Invoke(prev, _context);
            }

            public void SetSuppressed(bool suppressed)
            {
                if (_isSuppressed == suppressed)
                {
                    return;
                }

                _isSuppressed = suppressed;
                OnGazeDwellSuppressionChanged?.Invoke(_isSuppressed);
            }

            public void EmitGameplayInteract(bool suppressDwell = true)
            {
                if (suppressDwell)
                {
                    SetSuppressed(true);
                }

                OnGameplayInteract?.Invoke();
            }

            public void SetVRActionsEnabled(bool enabled) => AreVRActionsEnabled = enabled;
            public void SetGazeDwellEnabled(bool enabled) => IsGazeDwellEnabled = enabled;
            public void SetGazeDwellDuration(float seconds) => GazeDwellDuration = seconds;
            public void SetPhysicalSuppressionDuration(float seconds) => PhysicalSuppressionDuration = seconds;
            public void ClearDwellSuppression() => SetSuppressed(false);

            public void SilenceUnusedEventWarnings()
            {
                OnActivePhysicalDeviceChanged?.Invoke(PhysicalInputDeviceType.None);
                OnConnectedDevicesChanged?.Invoke();
                OnUINavigate?.Invoke(Vector2.zero);
                OnUISubmit?.Invoke();
                OnUICancel?.Invoke();
                OnUIPoint?.Invoke(Vector2.zero);
                OnUIClick?.Invoke();
                OnUIScroll?.Invoke(Vector2.zero);
                OnGameplayBack?.Invoke();
                OnGameplayPause?.Invoke();
                OnRecenterRequested?.Invoke();
                OnToggleVRRequested?.Invoke();
            }
        }

        private sealed class FakeGazeTargetSource : IOrbitalGazeTargetSource
        {
            public OrbitalDetectedGazeTarget CurrentDetection { get; private set; }
            public float LastDwellProgress { get; private set; }
            public bool IsSuppressedFeedback { get; private set; }
            public bool IsReticleVisible { get; private set; } = true;

            public event Action<OrbitalDetectedGazeTarget, OrbitalDetectedGazeTarget> OnTargetChanged;
            public event Action<OrbitalDetectedGazeTarget> OnTargetUpdated;

            public void SetDwellProgress(float normalizedProgress) => LastDwellProgress = normalizedProgress;
            public void SetDwellSuppressedFeedback(bool isSuppressed) => IsSuppressedFeedback = isSuppressed;
            public void SetReticleVisible(bool visible) => IsReticleVisible = visible;

            public void LookAtGameplayInteractable(IOrbitalGazeInteractable interactable, Collider hitCollider, GameObject targetObj)
            {
                var target = new OrbitalGazeTarget(targetObj.GetInstanceID(), OrbitalGazeTargetCategory.Gameplay3D);
                var detection = new OrbitalDetectedGazeTarget(
                    target,
                    hitCollider,
                    targetObj,
                    uiButton: null,
                    gameplayInteractable: interactable,
                    hasHitSurface: true,
                    hitDistance: 12f,
                    hitPoint: targetObj.transform.position);
                SetDetection(detection);
            }

            public void ClearLook()
            {
                SetDetection(OrbitalDetectedGazeTarget.None);
            }

            private void SetDetection(OrbitalDetectedGazeTarget next)
            {
                OrbitalDetectedGazeTarget prev = CurrentDetection;
                CurrentDetection = next;
                if (prev.Target != next.Target)
                {
                    OnTargetChanged?.Invoke(prev, next);
                }

                OnTargetUpdated?.Invoke(next);
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdHubControllers.Count - 1; i >= 0; i--)
            {
                if (_createdHubControllers[i] != null)
                {
                    _createdHubControllers[i].InvokeOnDisableForEditModeTests();
                    _createdHubControllers[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdHubControllers.Clear();

            for (int i = _createdCoordinators.Count - 1; i >= 0; i--)
            {
                if (_createdCoordinators[i] != null)
                {
                    _createdCoordinators[i].InvokeOnDisableForEditModeTests();
                    _createdCoordinators[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdCoordinators.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            for (int i = _createdMaterials.Count - 1; i >= 0; i--)
            {
                if (_createdMaterials[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdMaterials[i]);
                }
            }
            _createdMaterials.Clear();
        }

        private GameObject TrackGo(string name, params Type[] components)
        {
            var go = new GameObject(name, components);
            _createdObjects.Add(go);
            return go;
        }

        private Material CreateTempUnlitOrSimpleLitMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader);
            mat.EnableKeyword("_EMISSION");
            _createdMaterials.Add(mat);
            return mat;
        }

        private (OrbitalPlanetInteractable interactable, MeshRenderer renderer, MeshRenderer haloRenderer, Transform visualRoot, SphereCollider col)
            CreatePlanetHierarchy(OrbitalPlanetDefinition def)
        {
            GameObject root = TrackGo($"Planet_{def.InternationalName}", typeof(SphereCollider), typeof(OrbitalPlanetInteractable));
            SphereCollider col = root.GetComponent<SphereCollider>();
            col.radius = def.GazeColliderRadiusMeters;

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "VisualMesh";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * def.VisualDiameterMeters;
            UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
            MeshRenderer rend = visual.GetComponent<MeshRenderer>();
            rend.sharedMaterial = def.PlanetMaterial != null ? def.PlanetMaterial : CreateTempUnlitOrSimpleLitMaterial();

            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            halo.name = "SelectionHalo";
            halo.transform.SetParent(root.transform, false);
            UnityEngine.Object.DestroyImmediate(halo.GetComponent<Collider>());
            MeshRenderer haloRend = halo.GetComponent<MeshRenderer>();
            haloRend.sharedMaterial = CreateTempUnlitOrSimpleLitMaterial();
            haloRend.enabled = false;

            OrbitalPlanetInteractable interactable = root.GetComponent<OrbitalPlanetInteractable>();
            interactable.Configure(def, visual.transform, rend, haloRend);
            return (interactable, rend, haloRend, visual.transform, col);
        }

        private (OrbitalPlanetInfoPanel panel, GameObject cardRoot, OrbitalPlanetPanelCloseInteractable closeTarget, TMP_Text disclaimerBanner, TMP_Text hoverBanner)
            CreateTestPanelAndHud(TMP_FontAsset font)
        {
            GameObject panelGo = TrackGo("TestInfoCanvas", typeof(OrbitalPlanetInfoPanel));
            GameObject cardRoot = TrackGo("TestInfoCard");
            cardRoot.transform.SetParent(panelGo.transform, false);

            GameObject accentGo = TrackGo("Accent", typeof(Image));
            accentGo.transform.SetParent(cardRoot.transform, false);

            TMP_Text MakeLabel(string n)
            {
                GameObject lGo = TrackGo(n, typeof(TextMeshProUGUI));
                lGo.transform.SetParent(cardRoot.transform, false);
                var tmp = lGo.GetComponent<TextMeshProUGUI>();
                if (font != null) tmp.font = font;
                return tmp;
            }

            GameObject closeGo = TrackGo("BtnCloseInfo", typeof(Image), typeof(Button), typeof(BoxCollider), typeof(OrbitalPlanetPanelCloseInteractable));
            closeGo.transform.SetParent(cardRoot.transform, false);
            OrbitalPlanetPanelCloseInteractable closeInteractable = closeGo.GetComponent<OrbitalPlanetPanelCloseInteractable>();
            closeInteractable.ConfigureVisuals(closeGo.GetComponent<Image>());

            OrbitalPlanetInfoPanel panel = panelGo.GetComponent<OrbitalPlanetInfoPanel>();
            panel.ConfigureReferences(
                cardRoot,
                accentGo.GetComponent<Image>(),
                MakeLabel("ViName"),
                MakeLabel("IntlName"),
                MakeLabel("Type"),
                MakeLabel("Diameter"),
                MakeLabel("Distance"),
                MakeLabel("OrbitPeriod"),
                MakeLabel("SpinPeriod"),
                MakeLabel("Intro"),
                MakeLabel("Facts"),
                MakeLabel("Footer"),
                closeInteractable,
                closeGo.GetComponent<Button>());
            cardRoot.SetActive(false);

            TMP_Text disclaimerBanner = MakeLabel("DisclaimerBanner");
            disclaimerBanner.transform.SetParent(panelGo.transform, false);
            TMP_Text hoverBanner = MakeLabel("HoverBanner");
            hoverBanner.transform.SetParent(panelGo.transform, false);

            return (panel, cardRoot, closeInteractable, disclaimerBanner, hoverBanner);
        }

        [Test]
        public void CatalogAsset_ContainsAllEightOrderedPlanets_WithVerifiedNasaAndVietnameseEducationalData()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            Assert.That(catalog, Is.Not.Null, $"Expected catalog asset at {CatalogPath}");
            Assert.That(catalog.PlanetCount, Is.EqualTo(8));
            Assert.That(catalog.ScaleDisclaimerVietnamese, Does.Contain("thu gọn"));

            string[] expectedViNames =
            {
                "Sao Thủy", "Sao Kim", "Trái Đất", "Sao Hỏa",
                "Sao Mộc", "Sao Thổ", "Sao Thiên Vương", "Sao Hải Vương"
            };
            string[] expectedIntlNames =
            {
                "Mercury", "Venus", "Earth", "Mars",
                "Jupiter", "Saturn", "Uranus", "Neptune"
            };

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            float prevOrbitRadius = 0f;

            for (int i = 0; i < 8; i++)
            {
                OrbitalPlanetDefinition def = catalog.Planets[i];
                Assert.That(def, Is.Not.Null, $"Planet entry {i} must not be null.");
                Assert.That(def.OrderFromSun, Is.EqualTo(i + 1));
                Assert.That(def.VietnameseName, Is.EqualTo(expectedViNames[i]));
                Assert.That(def.InternationalName, Is.EqualTo(expectedIntlNames[i]));
                Assert.That(seenIds.Add(def.PlanetId), Is.True, $"Duplicate PlanetId {def.PlanetId}");
                Assert.That(string.IsNullOrWhiteSpace(def.ClassificationVietnamese), Is.False);
                Assert.That(def.MeanDiameterKm, Is.GreaterThan(4000.0));
                Assert.That(def.MeanDistanceFromSunKm, Is.GreaterThan(50000000.0));
                Assert.That(string.IsNullOrWhiteSpace(def.MeanDiameterDisplay), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(def.MeanDistanceDisplay), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(def.OrbitalPeriodDisplay), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(def.RotationPeriodDisplay), Is.False);
                Assert.That(string.IsNullOrWhiteSpace(def.ShortIntroductionVietnamese), Is.False);
                Assert.That(def.InterestingFactsVietnamese.Length, Is.GreaterThanOrEqualTo(3), $"{def.InternationalName} requires >=3 Vietnamese facts.");
                for (int f = 0; f < 3; f++)
                {
                    Assert.That(string.IsNullOrWhiteSpace(def.InterestingFactsVietnamese[f]), Is.False);
                }
                Assert.That(def.DataSourceReferences.Length, Is.GreaterThan(0));
                Assert.That(def.DataSourceReferences[0], Does.Contain("nasa.gov"));
                Assert.That(def.PlanetMaterial, Is.Not.Null, $"{def.InternationalName} missing PlanetMaterial.");
                Assert.That(def.CompressedOrbitRadiusMeters, Is.GreaterThan(prevOrbitRadius), $"{def.InternationalName} orbit radius must increase strictly outward.");
                prevOrbitRadius = def.CompressedOrbitRadiusMeters;
            }

            OrbitalPlanetDefinition saturn = catalog.GetByOrder(6);
            Assert.That(saturn.HasPlanetaryRings, Is.True);
            Assert.That(saturn.RingMaterial, Is.Not.Null);
            Assert.That(catalog.GetById("earth"), Is.SameAs(catalog.GetByOrder(3)));
        }

        [Test]
        public void VietnameseFontAsset_SupportsAllPlanetEducationalGlyphs()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(viFont, Is.Not.Null);

            const string testChars = "Lưu ý giáo dục: ĐÓNG THÔNG TIN Sao Thủy Kim Trái Đất Hỏa Mộc Thổ Thiên Vương Hải Vương °C";
            Assert.That(viFont.HasCharacters(testChars, out List<char> missingCore), Is.True,
                $"Inter-Vietnamese SDF missing core characters: {string.Join(",", missingCore ?? new List<char>())}");

            for (int i = 0; i < catalog.Planets.Length; i++)
            {
                OrbitalPlanetDefinition def = catalog.Planets[i];
                // Vietnamese glyphs must resolve cleanly without missing-glyph boxes
                Assert.That(viFont.HasCharacters(def.VietnameseName, out List<char> missingName), Is.True,
                    $"{def.InternationalName} missing name glyph: {string.Join(",", missingName ?? new List<char>())}");
                Assert.That(viFont.HasCharacters(def.ClassificationVietnamese, out _), Is.True);
            }
        }

        [Test]
        public void OrbitController_StepOrbits_UpdatesPositionsAndSpin_PreservesOrderAndIds_AndResetsCleanly()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            Assert.That(catalog, Is.Not.Null);

            GameObject root = TrackGo("TestPlanetarySystem", typeof(OrbitalSolarSystemOrbitController));
            GameObject sunSpinObj = TrackGo("TestSunSpin");
            var entries = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry[8];
            var snapshotOrders = new int[8];
            var snapshotIds = new string[8];

            for (int i = 0; i < 8; i++)
            {
                OrbitalPlanetDefinition def = catalog.Planets[i];
                snapshotOrders[i] = def.OrderFromSun;
                snapshotIds[i] = def.PlanetId;

                GameObject orbitNode = TrackGo($"OrbitNode_{def.InternationalName}");
                orbitNode.transform.SetParent(root.transform, false);
                GameObject spinNode = TrackGo($"SpinNode_{def.InternationalName}");
                spinNode.transform.SetParent(orbitNode.transform, false);

                entries[i] = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = def,
                    orbitNode = orbitNode.transform,
                    spinNode = spinNode.transform
                };
            }

            OrbitalSolarSystemOrbitController orbitCtrl = root.GetComponent<OrbitalSolarSystemOrbitController>();
            orbitCtrl.Configure(entries, sunSpinObj.transform, sunSpinSpeed: 4f);

            float earthInitialAngle = orbitCtrl.GetCurrentOrbitAngle(2);
            Vector3 earthInitialPos = entries[2].orbitNode.localPosition;
            Quaternion venusInitialSpin = entries[1].spinNode.localRotation;

            orbitCtrl.StepOrbits(2.0f);

            float earthAdvancedAngle = orbitCtrl.GetCurrentOrbitAngle(2);
            Assert.That(earthAdvancedAngle, Is.GreaterThan(earthInitialAngle));
            Assert.That(Vector3.Distance(entries[2].orbitNode.localPosition, earthInitialPos), Is.GreaterThan(0.05f));
            Assert.That(Quaternion.Angle(entries[1].spinNode.localRotation, venusInitialSpin), Is.GreaterThan(1.0f));
            Assert.That(Quaternion.Angle(sunSpinObj.transform.localRotation, Quaternion.identity), Is.GreaterThan(1.0f));

            // Orbit motion must never mutate planet order or scientific definitions
            for (int i = 0; i < 8; i++)
            {
                Assert.That(catalog.Planets[i].OrderFromSun, Is.EqualTo(snapshotOrders[i]));
                Assert.That(catalog.Planets[i].PlanetId, Is.EqualTo(snapshotIds[i]));
            }

            orbitCtrl.ResetToInitialAngles();
            Assert.That(orbitCtrl.GetCurrentOrbitAngle(2), Is.EqualTo(earthInitialAngle).Within(0.001f));
            Assert.That(Vector3.Distance(entries[2].orbitNode.localPosition, earthInitialPos), Is.LessThan(0.001f));
        }

        [Test]
        public void PlanetInteractable_HoverEnterAndExit_UpdatesMaterialPropertyBlock_ScaleAndHalo_WithoutLeakingMaterials()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            OrbitalPlanetDefinition earthDef = catalog.GetById("earth");
            Material sharedAssetMat = earthDef.PlanetMaterial;

            var (interactable, renderer, haloRenderer, visualRoot, _) = CreatePlanetHierarchy(earthDef);
            Vector3 baseScale = visualRoot.localScale;
            Assert.That(interactable.IsHovered, Is.False);
            Assert.That(haloRenderer.enabled, Is.False);

            interactable.OnGazeEnter();
            Assert.That(interactable.IsHovered, Is.True);
            Assert.That(visualRoot.localScale.x, Is.GreaterThan(baseScale.x));
            Assert.That(haloRenderer.enabled, Is.True);
            Assert.That(ReferenceEquals(renderer.sharedMaterial, sharedAssetMat), Is.True,
                "Hover highlight must use MaterialPropertyBlock rather than instantiating a per-object material clone.");

            var mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);
            Color actualGlow = mpb.GetColor("_EmissionColor");
            Color expectedGlow = earthDef.HoverEmissionColor * 0.45f;
            Assert.That(actualGlow.r, Is.EqualTo(expectedGlow.r).Within(0.002f));
            Assert.That(actualGlow.g, Is.EqualTo(expectedGlow.g).Within(0.002f));
            Assert.That(actualGlow.b, Is.EqualTo(expectedGlow.b).Within(0.002f));

            interactable.OnGazeExit();
            Assert.That(interactable.IsHovered, Is.False);
            Assert.That(haloRenderer.enabled, Is.False);
            Assert.That(Vector3.Distance(visualRoot.localScale, baseScale), Is.LessThan(0.001f));

            renderer.GetPropertyBlock(mpb);
            Color clearedGlow = mpb.GetColor("_EmissionColor");
            Assert.That(clearedGlow.r, Is.EqualTo(0f).Within(0.001f));
            Assert.That(clearedGlow.g, Is.EqualTo(0f).Within(0.001f));
            Assert.That(clearedGlow.b, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void GazeCoordinator_DwellCompletionOnPlanet_SelectsOnce_ShowsPanel_Latches_AndUnlocksOnExit()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            OrbitalPlanetDefinition marsDef = catalog.GetById("mars");

            var (marsInteractable, _, _, _, marsCol) = CreatePlanetHierarchy(marsDef);
            var (infoPanel, cardRoot, _, disclaimerBanner, hoverBanner) = CreateTestPanelAndHud(viFont);

            var fakeInput = new FakeInputService { GazeDwellDuration = 1.0f, IsGazeDwellEnabled = true };
            fakeInput.SetContext(OrbitalInputContext.Gameplay);
            var fakeDetector = new FakeGazeTargetSource();

            GameObject coordGo = TrackGo("TestGazeCoordinator", typeof(OrbitalGazeCoordinator));
            var coordinator = coordGo.GetComponent<OrbitalGazeCoordinator>();
            _createdCoordinators.Add(coordinator);
            coordinator.Configure(fakeInput, fakeDetector, eventSystem: null,
                dwellConfig: new OrbitalDwellConfig(1.0f, 0.25f), syncDurationFromInput: true);
            coordinator.InvokeOnEnableForEditModeTests();

            GameObject hubGo = TrackGo("TestHubCtrl", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubGo.GetComponent<OrbitalSolarSystemHubController>();
            _createdHubControllers.Add(hubCtrl);
            hubCtrl.Configure(
                catalog,
                TrackGo("TestHubRoot"),
                orbitCtrl: null,
                panel: infoPanel,
                planetInteractables: new[] { marsInteractable },
                inputService: fakeInput,
                coordinator: coordinator,
                detector: null,
                disclaimerBanner: disclaimerBanner,
                hoverLabel: hoverBanner);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            // Look at Mars
            fakeDetector.LookAtGameplayInteractable(marsInteractable, marsCol, marsInteractable.gameObject);
            coordinator.Tick(0.1f);
            Assert.That(marsInteractable.IsHovered, Is.True);
            Assert.That(hoverBanner.text, Does.Contain("Sao Hỏa"));
            Assert.That(infoPanel.IsOpen, Is.False);

            // Advance dwell past 1.0s threshold
            coordinator.Tick(0.5f);
            Assert.That(infoPanel.IsOpen, Is.False);
            coordinator.Tick(0.5f);

            Assert.That(hubCtrl.SelectionCount, Is.EqualTo(1));
            Assert.That(hubCtrl.SelectedPlanet, Is.SameAs(marsInteractable));
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(cardRoot.activeSelf, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Sao Hỏa"));

            // Continuing to gaze at Mars while latched must not fire repeat activations
            coordinator.Tick(2.0f);
            Assert.That(hubCtrl.SelectionCount, Is.EqualTo(1));

            // Looking away releases latch & hover cleanly while keeping selected info panel visible
            fakeDetector.ClearLook();
            coordinator.Tick(0.3f);
            Assert.That(marsInteractable.IsHovered, Is.False);
            Assert.That(marsInteractable.IsSelected, Is.True);
            Assert.That(infoPanel.IsOpen, Is.True);
        }

        [Test]
        public void HubController_PhysicalGameplayInteract_SelectsImmediately_SuppressesDwell_AndDeduplicates()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            OrbitalPlanetDefinition jupiterDef = catalog.GetById("jupiter");

            var (jupiterInteractable, _, _, _, jupiterCol) = CreatePlanetHierarchy(jupiterDef);
            var (infoPanel, _, _, disclaimerBanner, hoverBanner) = CreateTestPanelAndHud(viFont);

            var fakeInput = new FakeInputService { GazeDwellDuration = 1.0f, IsGazeDwellEnabled = true };
            fakeInput.SetContext(OrbitalInputContext.Gameplay);
            var fakeDetector = new FakeGazeTargetSource();

            GameObject coordGo = TrackGo("TestGazeCoordinator", typeof(OrbitalGazeCoordinator));
            var coordinator = coordGo.GetComponent<OrbitalGazeCoordinator>();
            _createdCoordinators.Add(coordinator);
            coordinator.Configure(fakeInput, fakeDetector, eventSystem: null,
                dwellConfig: new OrbitalDwellConfig(1.0f, 0.25f), syncDurationFromInput: true);
            coordinator.InvokeOnEnableForEditModeTests();

            GameObject hubGo = TrackGo("TestHubCtrl", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubGo.GetComponent<OrbitalSolarSystemHubController>();
            _createdHubControllers.Add(hubCtrl);
            hubCtrl.Configure(
                catalog,
                TrackGo("TestHubRoot"),
                orbitCtrl: null,
                panel: infoPanel,
                planetInteractables: new[] { jupiterInteractable },
                inputService: fakeInput,
                coordinator: coordinator,
                detector: null,
                disclaimerBanner: disclaimerBanner,
                hoverLabel: hoverBanner);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            // Dwell partway (50%), then press Xbox A / E (Gameplay/Interact)
            fakeDetector.LookAtGameplayInteractable(jupiterInteractable, jupiterCol, jupiterInteractable.gameObject);
            coordinator.Tick(0.5f);
            Assert.That(coordinator.CurrentProgress, Is.GreaterThan(0.4f));

            fakeInput.EmitGameplayInteract(suppressDwell: true);

            Assert.That(hubCtrl.SelectionCount, Is.EqualTo(1));
            Assert.That(hubCtrl.SelectedPlanet, Is.SameAs(jupiterInteractable));
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Sao Mộc"));

            // Coordinator tick must suppress dwell progress while suppression holds and not trigger a double dwell activation
            coordinator.Tick(1.2f);
            Assert.That(fakeDetector.IsSuppressedFeedback, Is.True);
            Assert.That(hubCtrl.SelectionCount, Is.EqualTo(1));
        }

        [Test]
        public void InfoPanel_DisplaysAllNineRequiredVietnameseFields_SwitchesPlanets_AndClosesCleanly()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            OrbitalPlanetDefinition earthDef = catalog.GetById("earth");
            OrbitalPlanetDefinition saturnDef = catalog.GetById("saturn");

            var (earthInteractable, _, haloEarth, _, _) = CreatePlanetHierarchy(earthDef);
            var (saturnInteractable, _, haloSaturn, _, _) = CreatePlanetHierarchy(saturnDef);
            var (infoPanel, cardRoot, closeTarget, disclaimerBanner, hoverBanner) = CreateTestPanelAndHud(viFont);

            var fakeInput = new FakeInputService();
            fakeInput.SetContext(OrbitalInputContext.Gameplay);
            GameObject hubGo = TrackGo("TestHubCtrl", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubGo.GetComponent<OrbitalSolarSystemHubController>();
            _createdHubControllers.Add(hubCtrl);
            hubCtrl.Configure(
                catalog,
                TrackGo("TestHubRoot"),
                orbitCtrl: null,
                panel: infoPanel,
                planetInteractables: new[] { earthInteractable, saturnInteractable },
                inputService: fakeInput,
                coordinator: null,
                detector: null,
                disclaimerBanner: disclaimerBanner,
                hoverLabel: hoverBanner);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            // Select Earth -> check all 9 required fields + NASA/scale notice
            hubCtrl.SelectPlanet(earthInteractable);
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Trái Đất"));
            Assert.That(infoPanel.InternationalNameText.text, Does.Contain("Earth").And.Contain("3"));
            Assert.That(infoPanel.PlanetTypeText.text, Does.Contain("Hành tinh đất đá"));
            Assert.That(infoPanel.MeanDiameterText.text, Does.Contain("12.742,0 km"));
            Assert.That(infoPanel.MeanDistanceText.text, Does.Contain("149,60 triệu km"));
            Assert.That(infoPanel.OrbitalPeriodText.text, Does.Contain("365,2 ngày"));
            Assert.That(infoPanel.RotationPeriodText.text, Does.Contain("23,9 giờ"));
            Assert.That(infoPanel.ShortIntroductionText.text, Does.Contain("đại dương lỏng"));
            Assert.That(infoPanel.FactsText.text, Does.Contain("70%").And.Contain("78%").And.Contain("Mặt Trăng"));
            Assert.That(infoPanel.FooterNoticeText.text, Does.Contain("thu gọn").And.Contain("nasa.gov"));
            Assert.That(haloEarth.enabled, Is.True);

            // Switch selection to Saturn -> clears Earth halo, updates Saturn data & halo
            hubCtrl.SelectPlanet(saturnInteractable);
            Assert.That(earthInteractable.IsSelected, Is.False);
            Assert.That(haloEarth.enabled, Is.False);
            Assert.That(saturnInteractable.IsSelected, Is.True);
            Assert.That(haloSaturn.enabled, Is.True);
            Assert.That(infoPanel.VietnameseNameText.text, Is.EqualTo("Sao Thổ"));
            Assert.That(infoPanel.InternationalNameText.text, Does.Contain("Saturn").And.Contain("6"));

            // Close via Gaze Dwell / Gameplay3D close interactable
            closeTarget.OnGazeActivate();
            Assert.That(infoPanel.IsOpen, Is.False);
            Assert.That(cardRoot.activeSelf, Is.False);
            Assert.That(hubCtrl.SelectedPlanet, Is.Null);
            Assert.That(saturnInteractable.IsSelected, Is.False);
            Assert.That(haloSaturn.enabled, Is.False);
            Assert.That(hubCtrl.CloseCount, Is.EqualTo(1));
        }

        [Test]
        public void HubController_ContextTransitions_GameplayToUIToGameplay_HidesAndRestoresCleanly()
        {
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            OrbitalPlanetDefinition neptuneDef = catalog.GetById("neptune");

            var (neptuneInteractable, _, haloNeptune, _, _) = CreatePlanetHierarchy(neptuneDef);
            var (infoPanel, _, _, disclaimerBanner, hoverBanner) = CreateTestPanelAndHud(viFont);

            GameObject orbitRoot = TrackGo("TestOrbitCtrl", typeof(OrbitalSolarSystemOrbitController));
            var orbitCtrl = orbitRoot.GetComponent<OrbitalSolarSystemOrbitController>();
            orbitCtrl.Configure(new[]
            {
                new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = neptuneDef,
                    orbitNode = neptuneInteractable.transform,
                    spinNode = neptuneInteractable.transform
                }
            });

            GameObject hubRoot = TrackGo("TestSolarSystemHubRoot");
            var fakeInput = new FakeInputService();
            fakeInput.SetContext(OrbitalInputContext.UI);

            GameObject hubCtrlGo = TrackGo("TestHubControllerHost", typeof(OrbitalSolarSystemHubController));
            var hubCtrl = hubCtrlGo.GetComponent<OrbitalSolarSystemHubController>();
            _createdHubControllers.Add(hubCtrl);
            hubCtrl.Configure(
                catalog,
                hubRoot,
                orbitCtrl,
                infoPanel,
                new[] { neptuneInteractable },
                fakeInput,
                coordinator: null,
                detector: null,
                disclaimerBanner: disclaimerBanner,
                hoverLabel: hoverBanner);
            hubCtrl.InvokeAwakeForEditModeTests();
            hubCtrl.InvokeOnEnableForEditModeTests();

            // Initially in UI (VRMenu open) -> hub content is hidden
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(hubRoot.activeSelf, Is.False);

            // Enter Gameplay -> hub becomes active, orbits run, no stale popup
            fakeInput.SetContext(OrbitalInputContext.Gameplay);
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(orbitCtrl.IsPaused, Is.False);
            Assert.That(infoPanel.IsOpen, Is.False);

            // Select Neptune, then return to UI (Menu) -> hub hides, selection/panel reset cleanly
            hubCtrl.SelectPlanet(neptuneInteractable);
            Assert.That(infoPanel.IsOpen, Is.True);
            Assert.That(neptuneInteractable.IsSelected, Is.True);

            fakeInput.SetContext(OrbitalInputContext.UI);
            Assert.That(hubCtrl.IsHubActive, Is.False);
            Assert.That(infoPanel.IsOpen, Is.False);
            Assert.That(neptuneInteractable.IsSelected, Is.False);
            Assert.That(haloNeptune.enabled, Is.False);
            Assert.That(orbitCtrl.IsPaused, Is.True);

            // Re-enter Gameplay -> hub restores cleanly without stale panel
            fakeInput.SetContext(OrbitalInputContext.Gameplay);
            Assert.That(hubCtrl.IsHubActive, Is.True);
            Assert.That(orbitCtrl.IsPaused, Is.False);
            Assert.That(infoPanel.IsOpen, Is.False);
        }

        [Test]
        public void Texture8KAndEarthNightMaterial_BindingsAndAndroidCaps_AreVerified()
        {
            string[] upgradedFiles =
            {
                "8k_earth_daymap.jpg",
                "8k_earth_nightmap.jpg",
                "8k_earth_clouds.jpg",
                "8k_earth_normal_map.tif",
                "8k_earth_specular_map.tif",
                "4k_venus_atmosphere.jpg",
                "8k_venus_surface.jpg",
                "8k_mercury.jpg",
                "8k_mars.jpg",
                "8k_jupiter.jpg",
                "8k_saturn.jpg",
                "8k_saturn_ring_alpha.png",
                "8k_moon.jpg",
                "8k_sun.jpg",
                "8k_stars.jpg",
                "8k_stars_milky_way.jpg",
                "2k_uranus.jpg",
                "2k_neptune.jpg"
            };

            for (int i = 0; i < upgradedFiles.Length; i++)
            {
                string path = $"Assets/ORBITAL/Textures/SolarSystem/{upgradedFiles[i]}";
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(tex, Is.Not.Null, $"Missing texture asset at {path}");

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(importer, Is.Not.Null);
                TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
                Assert.That(android.overridden, Is.True, $"{upgradedFiles[i]} must use explicit mobile VR Android override.");
                Assert.That(android.maxTextureSize, Is.LessThanOrEqualTo(4096), $"{upgradedFiles[i]} Android max size must stay <= 4096 px.");
                Assert.That(android.maxTextureSize, Is.GreaterThanOrEqualTo(2048), $"{upgradedFiles[i]} Android max size must be >= 2048 px.");
            }

            Material nightMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ORBITAL/Materials/SolarSystem/Mat_Planet_Earth_Night.mat");
            Assert.That(nightMat, Is.Not.Null);
            Assert.That(nightMat.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(nightMat.GetTexture("_EmissionMap")?.name, Is.EqualTo("8k_earth_nightmap"));
            Assert.That(nightMat.GetColor("_EmissionColor").maxColorComponent, Is.GreaterThan(0.5f));
        }

        [Test]
        public void SatelliteEllipseRig_OrbitsEllipticallyAroundHost_AndResetsCleanly()
        {
            GameObject hostGo = TrackGo("TestEarthHost");
            GameObject moonRigGo = TrackGo("Moon_Earth", typeof(OrbitalSatelliteEllipseRig));
            moonRigGo.transform.SetParent(hostGo.transform, false);
            GameObject moonVisual = TrackGo("MoonVisual");
            moonVisual.transform.SetParent(moonRigGo.transform, false);
            GameObject orbitLineGo = TrackGo("Orbit_Moon_Earth", typeof(LineRenderer));
            orbitLineGo.transform.SetParent(moonRigGo.transform, false);

            var orbitCtrlGo = TrackGo("TestOrbitCtrl", typeof(OrbitalSolarSystemOrbitController));
            var orbitCtrl = orbitCtrlGo.GetComponent<OrbitalSolarSystemOrbitController>();

            var rig = moonRigGo.GetComponent<OrbitalSatelliteEllipseRig>();
            var line = orbitLineGo.GetComponent<LineRenderer>();
            rig.Configure(
                moonVisual.transform,
                line,
                orbitCtrl,
                semiMajorAxis: 0.52f,
                ellipseEccentricity: 0.30f,
                planeEuler: new Vector3(38f, 65f, 14f),
                startPhaseDeg: 0f,
                orbitSpeedDegPerSec: 36f,
                spinSpeedDegPerSec: 14f,
                stepFromOrbitController: true);
            orbitCtrl.ConfigureSatelliteRigs(new[] { rig });

            Assert.That(line.loop, Is.True);
            Assert.That(line.positionCount, Is.EqualTo(72));

            // Sample periapsis (0 deg) vs apoapsis (180 deg) on raw focus-centered ellipse
            Vector3 periapsis = OrbitalEllipticalOrbitMath.EvaluateLocalOffset(0f, 0.52f, 0.30f, Quaternion.identity);
            Vector3 apoapsis = OrbitalEllipticalOrbitMath.EvaluateLocalOffset(180f, 0.52f, 0.30f, Quaternion.identity);
            Assert.That(periapsis.magnitude, Is.EqualTo(0.52f * 0.70f).Within(0.001f));
            Assert.That(apoapsis.magnitude, Is.EqualTo(0.52f * 1.30f).Within(0.001f));
            Assert.That(apoapsis.magnitude - periapsis.magnitude, Is.GreaterThan(0.25f), "Orbit must be genuinely elliptical, not circular.");

            Vector3 initialLocalPos = moonVisual.transform.localPosition;
            float initialPhase = rig.CurrentPhaseDegrees;

            orbitCtrl.StepOrbits(1.5f);
            Assert.That(rig.CurrentPhaseDegrees, Is.GreaterThan(initialPhase));
            Assert.That(Vector3.Distance(moonVisual.transform.localPosition, initialLocalPos), Is.GreaterThan(0.05f));

            orbitCtrl.ResetToInitialAngles();
            Assert.That(rig.CurrentPhaseDegrees, Is.EqualTo(0f).Within(0.001f));
            Assert.That(Vector3.Distance(moonVisual.transform.localPosition, initialLocalPos), Is.LessThan(0.001f));
        }
    }
}
