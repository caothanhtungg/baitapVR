using System;
using System.Collections.Generic;
using System.IO;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Idempotent editor builder for ORBITAL Phase 1 Solar System Exploration Hub.
    /// Generates lightweight procedural textures, double-sided rings/starfield meshes,
    /// URP mobile materials, NASA-verified ScriptableObject catalog assets, and wires
    /// <c>SolarSystemHubRoot</c> cleanly into <c>Assets/Scenes/MainVRScene.unity</c>
    /// without altering PreFlightScene, VR exit pipelines, or VRMenuCanvas.
    /// </summary>
    public static class OrbitalSolarSystemHubBuilder
    {
        private const string MainVrScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string FontAssetPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        private const string TexturesFolder = "Assets/ORBITAL/Textures/SolarSystem";
        private const string MeshesFolder = "Assets/ORBITAL/Meshes/SolarSystem";
        private const string MaterialsFolder = "Assets/ORBITAL/Materials/SolarSystem";
        private const string ScriptableObjectsFolder = "Assets/ORBITAL/ScriptableObjects/Planets";
        private const string CatalogAssetPath = ScriptableObjectsFolder + "/OrbitalSolarSystemCatalog.asset";

        private static readonly Vector3 SolarSystemCenter = new Vector3(0f, 2.18f, 8.95f);
        private static readonly Quaternion OrbitalPlaneRotation = Quaternion.Euler(-19.5f, 0f, 0f);
        private static readonly Vector3 ExpectedEyePosition = new Vector3(0f, 1.60f, -2.0f);
        private const float SunPresentationScale = 1.02f;
        private const float PlanetPresentationScale = 1.03f;

        private struct PlanetBuildSpec
        {
            public string Id;
            public string ViName;
            public string IntlName;
            public int Order;
            public string ClassificationVi;
            public double DiameterKm;
            public string DiameterDisplay;
            public double DistanceKm;
            public string DistanceDisplay;
            public string OrbitalPeriod;
            public string RotationPeriod;
            public string IntroVi;
            public string[] FactsVi;
            public string[] Sources;
            public Color AccentColor;
            public Color HoverEmissionColor;
            public float Smoothness;
            public float VisualDiameter;
            public float ColliderRadius;
            public float OrbitRadius;
            public float StartAngleDeg;
            public float OrbitSpeed;
            public float AxialTilt;
            public float SpinSpeed;
            public bool HasRings;
            public float RingInnerRatio;
            public float RingOuterRatio;
            public string TextureFile;
            public Color ColorA;
            public Color ColorB;
            public Color ColorC;
            public int TextureStyle;
        }

        [MenuItem("ORBITAL/Solar System/Build Exploration Hub & Assets")]
        public static void BuildAllAndWireScene()
        {
            EnsureFolders();

            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (viFont == null)
            {
                throw new InvalidOperationException($"Missing required Vietnamese SDF font asset at {FontAssetPath}");
            }

            PlanetBuildSpec[] specs = CreateVerifiedPlanetSpecs();

            // 1. Real curated 8K/4K/2K celestial textures (fallback to procedural only if source missing)
            Texture2D sunTex = LoadOrFallbackTexture("8k_sun.jpg", "tex_sun.png", 256, 128, false, GenerateSunTexture);
            Texture2D ringTex = LoadOrFallbackTexture("8k_saturn_ring_alpha.png", "tex_saturn_ring.png", 256, 16, false, GenerateSaturnRingTexture, TextureWrapMode.Clamp);
            Texture2D starTex = LoadOrFallbackTexture("tex_star_dot.png", "tex_star_dot.png", 32, 32, false, GenerateStarDotTexture, TextureWrapMode.Clamp);
            Texture2D milkyWayTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/8k_stars_milky_way.jpg");
            Texture2D earthNormalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/8k_earth_normal_map.tif");
            Texture2D earthCloudsTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/8k_earth_clouds.jpg");

            Texture2D[] planetTextures = new Texture2D[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                int index = i;
                PlanetBuildSpec spec = specs[index];
                int w = spec.Order >= 7 ? 128 : 256;
                int h = w / 2;
                planetTextures[i] = LoadOrFallbackTexture(
                    spec.TextureFile,
                    $"tex_{spec.Id}.png",
                    w,
                    h,
                    true,
                    (width, height) => GeneratePlanetTexture(width, height, spec),
                    TextureWrapMode.Repeat);
            }

            // 2. Procedural meshes
            CreateOrSaveMesh(
                MeshesFolder + "/SaturnRingMesh.asset",
                BuildDoubleSidedAnnulusMesh(0.66f, 1.075f, 48, "SaturnRingMesh"));
            CreateOrSaveMesh(
                MeshesFolder + "/SelectionHaloMesh.asset",
                BuildDoubleSidedAnnulusMesh(0.60f, 0.69f, 44, "SelectionHaloMesh"));
            CreateOrSaveMesh(
                MeshesFolder + "/StarfieldDomeMesh.asset",
                BuildStarfieldMesh(640, 56f, 76f));

            // 3. Lightweight mobile URP materials
            CreateOrUpdateUnlitMaterial(
                MaterialsFolder + "/Mat_Sun.mat",
                sunTex,
                Color.white,
                transparent: false);

            CreateOrUpdateUnlitMaterial(
                MaterialsFolder + "/Mat_SunGlow.mat",
                null,
                new Color(1.0f, 0.72f, 0.26f, 0.14f),
                transparent: true);

            CreateOrUpdateUnlitMaterial(
                MaterialsFolder + "/Mat_OrbitPath.mat",
                null,
                new Color(0.45f, 0.68f, 0.94f, 0.30f),
                transparent: true);

            CreateOrUpdateUnlitMaterial(
                MaterialsFolder + "/Mat_SelectionHalo.mat",
                null,
                new Color(0.42f, 0.88f, 1.0f, 0.86f),
                transparent: true);

            Material saturnRingMat = CreateOrUpdateUnlitMaterial(
                MaterialsFolder + "/Mat_SaturnRing.mat",
                ringTex,
                new Color(1.0f, 0.97f, 0.90f, 0.96f),
                transparent: true,
                cullOff: true);

            CreateOrUpdateEarthCloudsMaterial(
                MaterialsFolder + "/Mat_EarthClouds.mat",
                earthCloudsTex);

            CreateOrUpdateMilkyWaySkyboxMaterial(
                MaterialsFolder + "/Mat_MilkyWaySkybox.mat",
                milkyWayTex);

            CreateOrUpdateStarfieldMaterial(
                MaterialsFolder + "/Mat_Starfield.mat",
                starTex);

            Material[] planetMats = new Material[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                PlanetBuildSpec spec = specs[i];
                string matPath = $"{MaterialsFolder}/Mat_Planet_{spec.IntlName}.mat";
                Texture2D normalMap = string.Equals(spec.Id, "earth", StringComparison.Ordinal) ? earthNormalTex : null;
                planetMats[i] = CreateOrUpdatePlanetMaterial(matPath, planetTextures[i], spec.Smoothness, normalMap);
            }

            // 4. NASA-verified ScriptableObjects + Ordered Catalog
            var definitions = new OrbitalPlanetDefinition[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                PlanetBuildSpec spec = specs[i];
                string defPath = $"{ScriptableObjectsFolder}/Planet_{spec.Order:D2}_{spec.IntlName}.asset";
                OrbitalPlanetDefinition def = LoadOrCreateAsset<OrbitalPlanetDefinition>(defPath);
                def.ConfigureData(
                    id: spec.Id,
                    viName: spec.ViName,
                    intlName: spec.IntlName,
                    order: spec.Order,
                    classificationVi: spec.ClassificationVi,
                    diameterKm: spec.DiameterKm,
                    diameterDisplay: spec.DiameterDisplay,
                    distanceKm: spec.DistanceKm,
                    distanceDisplay: spec.DistanceDisplay,
                    orbitalPeriod: spec.OrbitalPeriod,
                    rotationPeriod: spec.RotationPeriod,
                    introVi: spec.IntroVi,
                    factsVi: spec.FactsVi,
                    sources: spec.Sources,
                    surfaceMat: planetMats[i],
                    optionalRingMat: spec.HasRings ? saturnRingMat : null,
                    tint: spec.AccentColor,
                    hoverTint: spec.HoverEmissionColor,
                    visualDiameter: spec.VisualDiameter,
                    colliderRadius: spec.ColliderRadius,
                    orbitRadius: spec.OrbitRadius,
                    startAngleDeg: spec.StartAngleDeg,
                    orbitSpeedDegPerSec: spec.OrbitSpeed,
                    tiltDeg: spec.AxialTilt,
                    spinDegPerSec: spec.SpinSpeed,
                    rings: spec.HasRings,
                    ringInnerRatio: spec.RingInnerRatio,
                    ringOuterRatio: spec.RingOuterRatio);
                EditorUtility.SetDirty(def);
                definitions[i] = def;
            }

            OrbitalSolarSystemCatalog catalog = LoadOrCreateAsset<OrbitalSolarSystemCatalog>(CatalogAssetPath);
            catalog.SetPlanets(definitions, OrbitalSolarSystemCatalog.DefaultScaleDisclaimerVietnamese);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 5. Wire MainVRScene.unity cleanly without altering PreFlightScene, XR Exit, or VRMenuCanvas
            WireMainVrScene(specs);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ORBITAL] Solar System Exploration Hub assets and MainVRScene wiring completed successfully.");
        }

        private static void WireMainVrScene(PlanetBuildSpec[] specs)
        {
            Scene scene = EditorSceneManager.OpenScene(MainVrScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open {MainVrScenePath}");
            }

            // Reload all asset handles fresh AFTER OpenScene(OpenSceneMode.Single) so Unity native pointers remain live.
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            OrbitalSolarSystemCatalog catalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(CatalogAssetPath);
            var definitions = new OrbitalPlanetDefinition[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                string defPath = $"{ScriptableObjectsFolder}/Planet_{specs[i].Order:D2}_{specs[i].IntlName}.asset";
                definitions[i] = AssetDatabase.LoadAssetAtPath<OrbitalPlanetDefinition>(defPath);
                if (definitions[i] == null)
                {
                    throw new InvalidOperationException($"Failed to reload planet asset at {defPath}");
                }
            }

            Material sunMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_Sun.mat");
            Material sunGlowMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_SunGlow.mat");
            Material orbitPathMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_OrbitPath.mat");
            Material selectionHaloMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_SelectionHalo.mat");
            Material saturnRingMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_SaturnRing.mat");
            Material earthCloudsMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_EarthClouds.mat");
            Material earthDayMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_Planet_Earth.mat");
            Material earthNightMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_Planet_Earth_Night.mat");
            Material earthMoonMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ORBITAL/Materials/Journey/Mat_Moon_Earth.mat");
            Material milkyWaySkyboxMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_MilkyWaySkybox.mat");
            Material starfieldMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Mat_Starfield.mat");
            Mesh saturnRingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshesFolder + "/SaturnRingMesh.asset");
            Mesh selectionHaloMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshesFolder + "/SelectionHaloMesh.asset");
            Mesh starfieldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshesFolder + "/StarfieldDomeMesh.asset");

            // Deep space Milky Way panoramic backdrop + Flat ambient lighting for high-contrast planet silhouettes
            RenderSettings.skybox = milkyWaySkyboxMat;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.25f, 0.34f, 1f);
            RenderSettings.fog = false;

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = milkyWaySkyboxMat != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                mainCam.backgroundColor = new Color(0.012f, 0.016f, 0.032f, 1f);
                EditorUtility.SetDirty(mainCam);
            }

            // Soften Directional Light so dark sides of planets retain crisp silhouette without washing out space
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    lights[i].intensity = 0.28f;
                    lights[i].color = new Color(0.74f, 0.82f, 0.98f, 1f);
                    lights[i].shadows = LightShadows.None;
                    EditorUtility.SetDirty(lights[i]);
                }
            }

            // Keep Floor collider active for CharacterController gravity stability while hiding bright gray demo visuals
            GameObject environment = GameObject.Find("MoiTruong") ?? GameObject.Find("Environment");
            if (environment != null)
            {
                Transform floorTr = environment.transform.Find("SanDiChuyen") ?? environment.transform.Find("Floor");
                if (floorTr != null)
                {
                    floorTr.position = new Vector3(0f, 0f, 7.5f);
                    floorTr.localScale = new Vector3(3.8f, 1f, 3.8f);
                    if (floorTr.TryGetComponent<MeshRenderer>(out MeshRenderer floorRenderer))
                    {
                        floorRenderer.enabled = false;
                        EditorUtility.SetDirty(floorRenderer);
                    }
                    EditorUtility.SetDirty(floorTr);
                }

                for (int i = 1; i <= 4; i++)
                {
                    Transform pillar = environment.transform.Find($"Cot_{i}") ?? environment.transform.Find($"Pillar_{i}");
                    if (pillar != null)
                    {
                        pillar.gameObject.SetActive(false);
                    }
                }
                EditorUtility.SetDirty(environment);
            }

            // Preserve legacy DemoInteractables inside inactive parent container so VRModeManager refs remain unbroken
            GameObject demoInteractables = GameObject.Find("DoiTuongMauCu") ?? GameObject.Find("DemoInteractables");
            if (demoInteractables != null)
            {
                demoInteractables.SetActive(false);
                EditorUtility.SetDirty(demoInteractables);
            }

            // Ensure Gaze Detector reaches Neptune (~19m) easily
            OrbitalGazeTargetDetector gazeDetector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            if (gazeDetector != null)
            {
                var detectorSo = new SerializedObject(gazeDetector);
                SerializedProperty maxDistProp = detectorSo.FindProperty("maxRayDistance");
                if (maxDistProp != null && maxDistProp.floatValue < 32f)
                {
                    maxDistProp.floatValue = 32f;
                    detectorSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(gazeDetector);
                }
            }

            // Idempotent rebuild of CumHeMatTroi (including inactive root instances!)
            GameObject[] rootObjects = scene.GetRootGameObjects();
            for (int i = 0; i < rootObjects.Length; i++)
            {
                if (rootObjects[i] != null &&
                    (string.Equals(rootObjects[i].name, "SolarSystemHubRoot", StringComparison.Ordinal) ||
                     string.Equals(rootObjects[i].name, "CumHeMatTroi", StringComparison.Ordinal)))
                {
                    UnityEngine.Object.DestroyImmediate(rootObjects[i]);
                }
            }

            var hubRoot = new GameObject("CumHeMatTroi");
            hubRoot.transform.position = Vector3.zero;
            hubRoot.transform.rotation = Quaternion.identity;

            // 1. Sun
            GameObject sunRoot = new GameObject("MatTroi");
            sunRoot.transform.SetParent(hubRoot.transform, false);
            sunRoot.transform.position = SolarSystemCenter;
            sunRoot.transform.localScale = Vector3.one * SunPresentationScale;

            GameObject sunCore = CreateSphereChild("BeMatMatTroi", sunRoot.transform, Vector3.zero, 1.44f, sunMat, withCollider: false);
            CreateSphereChild("HaoQuangMatTroi", sunRoot.transform, Vector3.zero, 1.80f, sunGlowMat, withCollider: false);

            // 2. HeCacHanhTinh + CacDuongQuyDao (shared oblique tilt around Sun center)
            var planetarySystem = new GameObject("HeCacHanhTinh");
            planetarySystem.transform.SetParent(hubRoot.transform, false);
            planetarySystem.transform.position = SolarSystemCenter;
            planetarySystem.transform.rotation = OrbitalPlaneRotation;

            var orbitalPaths = new GameObject("CacDuongQuyDao");
            orbitalPaths.transform.SetParent(hubRoot.transform, false);
            orbitalPaths.transform.position = SolarSystemCenter;
            orbitalPaths.transform.rotation = OrbitalPlaneRotation;

            var orbitEntries = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry[definitions.Length];
            var planetInteractables = new OrbitalPlanetInteractable[definitions.Length];
            var satelliteRigs = new List<OrbitalSatelliteEllipseRig>();
            Renderer hubEarthRenderer = null;
            OrbitalPlanetInteractable hubEarthInteractable = null;

            for (int i = 0; i < definitions.Length; i++)
            {
                OrbitalPlanetDefinition def = definitions[i];

                // Planet root under HeCacHanhTinh
                var planetNode = new GameObject(ToVietnamesePlanetNodeName(def.PlanetId));
                planetNode.transform.SetParent(planetarySystem.transform, false);
                planetNode.transform.localScale = Vector3.one * PlanetPresentationScale;
                float initialRad = def.InitialOrbitAngleDegrees * Mathf.Deg2Rad;
                planetNode.transform.localPosition = new Vector3(
                    Mathf.Sin(initialRad) * def.CompressedOrbitRadiusMeters,
                    0f,
                    Mathf.Cos(initialRad) * def.CompressedOrbitRadiusMeters);
                planetNode.layer = 0;

                // Axial tilt pivot
                var tiltPivot = new GameObject("TrucNghieng");
                tiltPivot.transform.SetParent(planetNode.transform, false);
                tiltPivot.transform.localRotation = Quaternion.Euler(0f, 0f, def.AxialTiltDegrees);
                tiltPivot.layer = 0;

                GameObject sphereVisual = CreateSphereChild(
                    "KhoiHinhAnh",
                    tiltPivot.transform,
                    Vector3.zero,
                    def.VisualDiameterMeters,
                    def.PlanetMaterial,
                    withCollider: false);

                if (string.Equals(def.PlanetId, "earth", StringComparison.Ordinal) && earthCloudsMat != null)
                {
                    CreateSphereChild(
                        "LopMayTraiDat",
                        sphereVisual.transform,
                        Vector3.zero,
                        1.022f,
                        earthCloudsMat,
                        withCollider: false);
                }

                Renderer planetRenderer = sphereVisual.GetComponent<Renderer>();

                // Equatorial hover/selection halo ring (active only when hovered or selected)
                var haloObj = new GameObject("VongChon");
                haloObj.transform.SetParent(planetNode.transform, false);
                haloObj.transform.localScale = Vector3.one * (def.VisualDiameterMeters * 1.10f);
                var haloFilter = haloObj.AddComponent<MeshFilter>();
                haloFilter.sharedMesh = selectionHaloMesh;
                var haloRenderer = haloObj.AddComponent<MeshRenderer>();
                haloRenderer.sharedMaterial = selectionHaloMat;
                haloRenderer.shadowCastingMode = ShadowCastingMode.Off;
                haloRenderer.receiveShadows = false;
                haloRenderer.lightProbeUsage = LightProbeUsage.Off;
                haloRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                haloRenderer.enabled = false;

                // Planetary rings (Saturn)
                if (def.HasPlanetaryRings && def.RingMaterial != null)
                {
                    var ringObj = new GameObject("VanhDaiHanhTinh");
                    ringObj.transform.SetParent(tiltPivot.transform, false);
                    ringObj.transform.localScale = Vector3.one * def.VisualDiameterMeters;
                    var ringFilter = ringObj.AddComponent<MeshFilter>();
                    ringFilter.sharedMesh = saturnRingMesh;
                    var ringRenderer = ringObj.AddComponent<MeshRenderer>();
                    ringRenderer.sharedMaterial = def.RingMaterial;
                    ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    ringRenderer.receiveShadows = false;
                    ringRenderer.lightProbeUsage = LightProbeUsage.Off;
                    ringRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                // Gaze collider on planetNode (Layer 0 Default -> Gaze Gameplay3D mask)
                SphereCollider col = planetNode.AddComponent<SphereCollider>();
                col.radius = def.GazeColliderRadiusMeters;
                col.isTrigger = false;

                OrbitalPlanetInteractable interactable = planetNode.AddComponent<OrbitalPlanetInteractable>();
                interactable.Configure(def, sphereVisual.transform, planetRenderer, haloRenderer);
                planetInteractables[i] = interactable;

                if (string.Equals(def.PlanetId, "earth", StringComparison.Ordinal))
                {
                    hubEarthRenderer = planetRenderer;
                    hubEarthInteractable = interactable;

                    var moonRigObj = new GameObject("MatTrang");
                    moonRigObj.transform.SetParent(planetNode.transform, false);
                    moonRigObj.layer = 0;

                    Material resolvedMoonMat = earthMoonMat != null
                        ? earthMoonMat
                        : CreateOrUpdatePlanetMaterial(
                            "Assets/ORBITAL/Materials/Journey/Mat_Moon_Earth.mat",
                            AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/8k_moon.jpg"),
                            0.08f);

                    GameObject moonVisual = CreateSphereChild(
                        "KhoiMatTrang",
                        moonRigObj.transform,
                        Vector3.zero,
                        0.12f,
                        resolvedMoonMat,
                        withCollider: false);

                    var moonOrbitObj = new GameObject("QuyDao_MatTrang");
                    moonOrbitObj.transform.SetParent(moonRigObj.transform, false);
                    LineRenderer moonOrbitLine = moonOrbitObj.AddComponent<LineRenderer>();
                    moonOrbitLine.useWorldSpace = false;
                    moonOrbitLine.loop = true;
                    moonOrbitLine.startWidth = 0.008f;
                    moonOrbitLine.endWidth = 0.008f;
                    moonOrbitLine.numCornerVertices = 0;
                    moonOrbitLine.numCapVertices = 0;
                    moonOrbitLine.sharedMaterial = orbitPathMat;
                    moonOrbitLine.shadowCastingMode = ShadowCastingMode.Off;
                    moonOrbitLine.receiveShadows = false;
                    moonOrbitLine.lightProbeUsage = LightProbeUsage.Off;
                    moonOrbitLine.reflectionProbeUsage = ReflectionProbeUsage.Off;

                    OrbitalSatelliteEllipseRig moonRig = moonRigObj.AddComponent<OrbitalSatelliteEllipseRig>();
                    moonRig.Configure(
                        moonVisual.transform,
                        moonOrbitLine,
                        null,
                        semiMajorAxis: 0.52f,
                        ellipseEccentricity: 0.30f,
                        planeEuler: new Vector3(38f, 65f, 14f),
                        startPhaseDeg: 35f,
                        orbitSpeedDegPerSec: 36f,
                        spinSpeedDegPerSec: 14f,
                        stepFromOrbitController: true);
                    satelliteRigs.Add(moonRig);
                }

                // Live circular/inclined orbital path LineRenderer
                LineRenderer orbitLine = CreateOrbitPathObject(orbitalPaths.transform, def, orbitPathMat);

                orbitEntries[i] = new OrbitalSolarSystemOrbitController.PlanetOrbitEntry
                {
                    definition = def,
                    orbitNode = planetNode.transform,
                    spinNode = sphereVisual.transform,
                    orbitPathLine = orbitLine
                };
            }

            OrbitalSolarSystemOrbitController orbitController = planetarySystem.AddComponent<OrbitalSolarSystemOrbitController>();
            orbitController.Configure(orbitEntries, sunCore.transform, sunSpinSpeed: 4f);
            for (int i = 0; i < satelliteRigs.Count; i++)
            {
                // Bind orbitController after Configure so Pause and GlobalSpeed stay synchronized.
                var rigSo = new SerializedObject(satelliteRigs[i]);
                rigSo.FindProperty("orbitController").objectReferenceValue = orbitController;
                rigSo.ApplyModifiedPropertiesWithoutUndo();
            }
            orbitController.ConfigureSatelliteRigs(satelliteRigs.ToArray());

            // 3. Static single-mesh Starfield dome centered around observer eye position
            var starfield = new GameObject("VomBauTroiSao");
            starfield.transform.SetParent(hubRoot.transform, false);
            starfield.transform.position = ExpectedEyePosition;
            var starFilter = starfield.AddComponent<MeshFilter>();
            starFilter.sharedMesh = starfieldMesh;
            var starRenderer = starfield.AddComponent<MeshRenderer>();
            starRenderer.sharedMaterial = starfieldMat;
            starRenderer.shadowCastingMode = ShadowCastingMode.Off;
            starRenderer.receiveShadows = false;
            starRenderer.lightProbeUsage = LightProbeUsage.Off;
            starRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            // 4. AnhSangHeMatTroi
            var lightingRoot = new GameObject("AnhSangHeMatTroi");
            lightingRoot.transform.SetParent(hubRoot.transform, false);

            var sunLightObj = new GameObject("NguonSangMatTroi");
            sunLightObj.transform.SetParent(lightingRoot.transform, false);
            sunLightObj.transform.position = SolarSystemCenter;
            Light sunPoint = sunLightObj.AddComponent<Light>();
            sunPoint.type = LightType.Point;
            sunPoint.color = new Color(1.0f, 0.94f, 0.80f, 1f);
            sunPoint.intensity = 22f;
            sunPoint.range = 24f;
            sunPoint.shadows = LightShadows.None;

            // 5. CumGiaoDienTuongTac (World Space HUD + BangThongTinHanhTinh + BangKienTaoHeMatTroi)
            var interactionRoot = new GameObject("CumGiaoDienTuongTac");
            interactionRoot.transform.SetParent(hubRoot.transform, false);

            GameObject hubHudCanvasRoot = BuildHubHudCanvas(
                interactionRoot.transform,
                viFont,
                out TMP_Text disclaimerBanner,
                out TMP_Text hoverPrompt,
                out OrbitalGazeActionButton enterCreatorBtn);
            OrbitalPlanetInfoPanel infoPanel = BuildPlanetInfoCanvas(interactionRoot.transform, viFont);
            OrbitalSolarSystemCreatorPanel creatorPanel = BuildCreatorPanelCanvas(interactionRoot.transform, viFont, definitions);

            // 6. Attach Hub & Creator controllers on existing OrbitalInputSystem (remains always active across contexts)
            OrbitalInputRouter inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            if (inputRouter == null)
            {
                throw new InvalidOperationException("Missing OrbitalInputRouter in MainVRScene.unity");
            }

            OrbitalMenuContextBridge menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            OrbitalGazeCoordinator gazeCoordinator = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeCoordinator>(FindObjectsInactive.Include);
            OrbitalSolarSystemHubController hubController = inputRouter.gameObject.GetComponent<OrbitalSolarSystemHubController>();
            if (hubController == null)
            {
                hubController = inputRouter.gameObject.AddComponent<OrbitalSolarSystemHubController>();
            }

            hubController.Configure(
                catalog,
                hubRoot,
                orbitController,
                infoPanel,
                planetInteractables,
                inputRouter,
                gazeCoordinator,
                gazeDetector,
                disclaimerBanner,
                hoverPrompt);
            hubController.ConfigureCreatorControls(hubHudCanvasRoot, enterCreatorBtn);

            OrbitalSolarSystemCreatorController creatorController = inputRouter.gameObject.GetComponent<OrbitalSolarSystemCreatorController>();
            if (creatorController == null)
            {
                creatorController = inputRouter.gameObject.AddComponent<OrbitalSolarSystemCreatorController>();
            }

            creatorController.Configure(
                orbitController,
                hubController,
                creatorPanel,
                menuBridge,
                inputRouter);

            OrbitalEarthSurfaceController surfaceController = inputRouter.gameObject.GetComponent<OrbitalEarthSurfaceController>();
            if (surfaceController == null)
            {
                surfaceController = inputRouter.gameObject.AddComponent<OrbitalEarthSurfaceController>();
            }
            ORBITAL.Journey.OrbitalJourneyController existingJourneyCtrl = inputRouter.GetComponent<ORBITAL.Journey.OrbitalJourneyController>();
            ORBITAL.Journey.OrbitalJourneyHUD existingJourneyHud = UnityEngine.Object.FindFirstObjectByType<ORBITAL.Journey.OrbitalJourneyHUD>(FindObjectsInactive.Include);
            surfaceController.Configure(
                hubEarthRenderer,
                hubEarthInteractable,
                earthDayMat,
                earthNightMat,
                infoPanel,
                existingJourneyCtrl,
                existingJourneyHud);
            EditorUtility.SetDirty(surfaceController);

            WireFreeRoamLocomotionInOpenScene(scene);

            // Match MainVRScene startup context (VRMenu UI -> Hub stays hidden until entering Gameplay)
            hubRoot.SetActive(false);

            EditorUtility.SetDirty(hubController);
            EditorUtility.SetDirty(creatorController);
            EditorUtility.SetDirty(creatorPanel);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// <summary>
        /// Idempotently wires 360-degree Solar System free-roam locomotion, expanded floor bounds,
        /// Lazy-Follow Hub HUD, and observer-relative anchoring for panels and Space Journey in MainVRScene.
        /// </summary>
        public static void WireFreeRoamLocomotionInOpenScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            GameObject environment = FindRootGameObjectByName(scene, "MoiTruong") ?? FindRootGameObjectByName(scene, "Environment");
            if (environment != null)
            {
                Transform floorTr = environment.transform.Find("SanDiChuyen") ?? environment.transform.Find("Floor");
                if (floorTr != null)
                {
                    floorTr.position = new Vector3(0f, 0f, 7.5f);
                    floorTr.localScale = new Vector3(3.8f, 1f, 3.8f);
                    if (floorTr.TryGetComponent<MeshRenderer>(out MeshRenderer floorRenderer))
                    {
                        floorRenderer.enabled = false;
                        EditorUtility.SetDirty(floorRenderer);
                    }
                    EditorUtility.SetDirty(floorTr);
                }

                for (int i = 1; i <= 4; i++)
                {
                    Transform pillar = environment.transform.Find($"Cot_{i}") ?? environment.transform.Find($"Pillar_{i}");
                    if (pillar != null && pillar.gameObject.activeSelf)
                    {
                        pillar.gameObject.SetActive(false);
                    }
                }
                EditorUtility.SetDirty(environment);
            }

            GameObject playerRig = FindRootGameObjectByName(scene, "CumNguoiChoi") ?? FindRootGameObjectByName(scene, "PlayerRig");
            if (playerRig == null)
            {
                throw new InvalidOperationException("Missing CumNguoiChoi / PlayerRig in KhongGianVR.unity.");
            }

            Transform cameraOffsetTr = playerRig.transform.Find("GocNhinCamera") ?? playerRig.transform.Find("CameraOffset");
            Transform mainCamTr = cameraOffsetTr != null
                ? (cameraOffsetTr.Find("CameraChinh") ?? cameraOffsetTr.Find("Main Camera"))
                : null;
            GameObject hubRoot = FindRootGameObjectByName(scene, "CumHeMatTroi") ?? FindRootGameObjectByName(scene, "SolarSystemHubRoot");
            Transform starfieldTr = hubRoot != null ? (hubRoot.transform.Find("VomBauTroiSao") ?? hubRoot.transform.Find("Starfield")) : null;
            OrbitalInputRouter inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            OrbitalGazeTargetDetector gazeDetector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);

            OrbitalRigLocomotionController locomotion = playerRig.GetComponent<OrbitalRigLocomotionController>();
            if (locomotion == null)
            {
                locomotion = playerRig.AddComponent<OrbitalRigLocomotionController>();
            }
            locomotion.Configure(mainCamTr, cameraOffsetTr, starfieldTr, inputRouter);
            EditorUtility.SetDirty(locomotion);

            Transform hubHudTr = hubRoot != null
                ? (hubRoot.transform.Find("CumGiaoDienTuongTac/BangHuongDanHub") ?? hubRoot.transform.Find("SolarSystemInteraction/HubHudCanvas"))
                : null;
            if (hubHudTr != null)
            {
                OrbitalLazyFollowHud lazyHud = hubHudTr.GetComponent<OrbitalLazyFollowHud>();
                if (lazyHud == null)
                {
                    lazyHud = hubHudTr.gameObject.AddComponent<OrbitalLazyFollowHud>();
                }
                lazyHud.Configure(playerRig.transform, gazeDetector);
                EditorUtility.SetDirty(lazyHud);
            }

            OrbitalSolarSystemHubController hubController =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            if (hubController != null)
            {
                hubController.SetObserverRigTransform(playerRig.transform);
                EditorUtility.SetDirty(hubController);
            }

            OrbitalSolarSystemCreatorController creatorController =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);
            if (creatorController != null)
            {
                creatorController.SetObserverRigTransform(playerRig.transform);
                EditorUtility.SetDirty(creatorController);
            }

            ORBITAL.Journey.OrbitalJourneyController journeyController =
                UnityEngine.Object.FindFirstObjectByType<ORBITAL.Journey.OrbitalJourneyController>(FindObjectsInactive.Include);
            if (journeyController != null)
            {
                journeyController.SetObserverReferenceTransform(playerRig.transform);
                EditorUtility.SetDirty(journeyController);
            }

            OrbitalMenuContextBridge menuBridge =
                UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            if (menuBridge != null)
            {
                menuBridge.SetObserverAnchoring(true, playerRig.transform);
                menuBridge.ResetMenuPoseToDefault();
                EditorUtility.SetDirty(menuBridge);
            }

            GameObject vrModeGo = FindRootGameObjectByName(scene, "QuanLyCheDoVR") ?? FindRootGameObjectByName(scene, "VRModeManager");
            Component vrModeComp = vrModeGo != null ? vrModeGo.GetComponent("VRModeManager") : null;
            if (vrModeComp != null)
            {
                var vrModeSo = new SerializedObject(vrModeComp);
                SerializedProperty locoProp = vrModeSo.FindProperty("locomotionController");
                if (locoProp != null)
                {
                    locoProp.objectReferenceValue = locomotion;
                }
                SerializedProperty bridgeProp = vrModeSo.FindProperty("menuContextBridge");
                if (bridgeProp != null)
                {
                    bridgeProp.objectReferenceValue = menuBridge;
                }
                vrModeSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(vrModeComp);
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static GameObject FindRootGameObjectByName(Scene scene, string rootName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && string.Equals(roots[i].name, rootName, StringComparison.Ordinal))
                {
                    return roots[i];
                }
            }
            return null;
        }

        private static GameObject BuildHubHudCanvas(
            Transform parent,
            TMP_FontAsset font,
            out TMP_Text disclaimerText,
            out TMP_Text hoverText,
            out OrbitalGazeActionButton enterCreatorButton)
        {
            var canvasObj = new GameObject("BangHuongDanHub", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObj.transform.SetParent(parent, false);
            Vector3 hudPos = new Vector3(0f, 2.50f, 2.02f);
            canvasObj.transform.position = hudPos;
            canvasObj.transform.rotation = Quaternion.LookRotation(hudPos - ExpectedEyePosition, Vector3.up);
            canvasObj.transform.localScale = Vector3.one * 0.00148f;
            canvasObj.layer = 5;

            var rt = canvasObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1180f, 168f);

            var canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            var bgObj = new GameObject("NenBangHuongDan", typeof(RectTransform), typeof(Image));
            bgObj.transform.SetParent(canvasObj.transform, false);
            bgObj.layer = 5;
            var bgRt = bgObj.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bgObj.GetComponent<Image>().color = new Color(0.032f, 0.056f, 0.130f, 0.88f);

            disclaimerText = CreateTmpText(
                "ThongBaoTyLe",
                canvasObj.transform,
                font,
                new Vector2(-180f, 38f),
                new Vector2(780f, 58f),
                19f,
                FontStyles.Italic,
                new Color(0.75f, 0.86f, 1.0f, 1f),
                TextAlignmentOptions.Left,
                OrbitalSolarSystemCatalog.DefaultScaleDisclaimerVietnamese);

            hoverText = CreateTmpText(
                "ThongBaoTroChuot",
                canvasObj.transform,
                font,
                new Vector2(-180f, -38f),
                new Vector2(780f, 54f),
                21.5f,
                FontStyles.Bold,
                new Color(1.0f, 0.94f, 0.56f, 1f),
                TextAlignmentOptions.Left,
                "Hãy nhìn vào một hành tinh và giữ ánh nhìn hoặc nhấn A / E để khám phá");

            enterCreatorButton = CreateCreatorActionButton(
                "NutMoKienTao",
                canvasObj.transform,
                font,
                new Vector3(398f, 0f, -10f),
                new Vector2(332f, 82f),
                "KIẾN TẠO HỆ MẶT TRỜI",
                22f,
                new Color(0.11f, 0.34f, 0.72f, 0.99f),
                new Color(0.18f, 0.54f, 0.94f, 1f),
                new Color(0.16f, 0.62f, 0.78f, 1f));

            return canvasObj;
        }

        private static OrbitalSolarSystemCreatorPanel BuildCreatorPanelCanvas(
            Transform parent,
            TMP_FontAsset font,
            OrbitalPlanetDefinition[] definitions)
        {
            var canvasObj = new GameObject(
                "BangKienTaoHeMatTroi",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(OrbitalSolarSystemCreatorPanel));
            canvasObj.transform.SetParent(parent, false);
            Vector3 panelPos = new Vector3(0f, 0.87f, 0.86f);
            canvasObj.transform.position = panelPos;
            canvasObj.transform.rotation = Quaternion.LookRotation(panelPos - ExpectedEyePosition, Vector3.up);
            canvasObj.transform.localScale = Vector3.one * 0.00148f;
            canvasObj.layer = 5;

            var canvasRt = canvasObj.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(1180f, 740f);

            var canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 16;

            var cardObj = new GameObject("TheKienTao", typeof(RectTransform), typeof(Image), typeof(BoxCollider));
            cardObj.transform.SetParent(canvasObj.transform, false);
            cardObj.layer = 5;

            var cardRt = cardObj.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;
            cardObj.GetComponent<Image>().color = new Color(0.032f, 0.052f, 0.118f, 0.96f);

            var cardCollider = cardObj.GetComponent<BoxCollider>();
            cardCollider.center = new Vector3(0f, 0f, 4f);
            cardCollider.size = new Vector3(1180f, 740f, 4f);

            // Top Accent Bar
            var accentObj = new GameObject("HeaderAccentBar", typeof(RectTransform), typeof(Image));
            accentObj.transform.SetParent(cardObj.transform, false);
            accentObj.layer = 5;
            var accentRt = accentObj.GetComponent<RectTransform>();
            accentRt.anchoredPosition = new Vector2(0f, 364f);
            accentRt.sizeDelta = new Vector2(1180f, 12f);
            accentObj.GetComponent<Image>().color = new Color(0.24f, 0.72f, 0.96f, 1f);

            // Title & Return to Hub CTA
            TMP_Text titleText = CreateTmpText(
                "CreatorTitleText",
                cardObj.transform,
                font,
                new Vector2(-175f, 322f),
                new Vector2(760f, 52f),
                36f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Left,
                "KIẾN TẠO HỆ MẶT TRỜI");

            OrbitalGazeActionButton btnReturnHub = CreateCreatorActionButton(
                "NutThoatKienTao",
                cardObj.transform,
                font,
                new Vector3(394f, 322f, -10f),
                new Vector2(316f, 58f),
                "QUAY LẠI HỆ MẶT TRỜI",
                21f,
                new Color(0.72f, 0.22f, 0.24f, 0.99f),
                new Color(0.88f, 0.30f, 0.32f, 1f),
                new Color(0.88f, 0.30f, 0.32f, 1f));

            TMP_Text selectedBanner = CreateTmpText(
                "SelectedPlanetBannerText",
                cardObj.transform,
                font,
                new Vector2(0f, 266f),
                new Vector2(1104f, 38f),
                23f,
                FontStyles.Bold,
                new Color(1.0f, 0.88f, 0.48f, 1f),
                TextAlignmentOptions.Left,
                "Đang tùy chỉnh: Trái Đất (Earth — Hành tinh thứ 3)");

            // Eight Existing Planet Selector Buttons (2 rows x 4 cols)
            Color pIdle = new Color(0.10f, 0.21f, 0.38f, 0.97f);
            Color pHover = new Color(0.18f, 0.46f, 0.76f, 1f);
            Color pSelected = new Color(0.09f, 0.56f, 0.66f, 1f);
            var planetButtons = new OrbitalGazeActionButton[definitions.Length];
            float[] colXs = { -414f, -138f, 138f, 414f };
            for (int i = 0; i < definitions.Length; i++)
            {
                int row = i / 4;
                int col = i % 4;
                float yPos = row == 0 ? 202f : 140f;
                OrbitalPlanetDefinition def = definitions[i];
                planetButtons[i] = CreateCreatorActionButton(
                    $"BtnSelect_{def.InternationalName}",
                    cardObj.transform,
                    font,
                    new Vector3(colXs[col], yPos, -10f),
                    new Vector2(262f, 50f),
                    def.VietnameseName,
                    20f,
                    pIdle,
                    pHover,
                    pSelected);
            }

            // Divider
            var dividerObj = new GameObject("CreatorDividerLine", typeof(RectTransform), typeof(Image));
            dividerObj.transform.SetParent(cardObj.transform, false);
            dividerObj.layer = 5;
            var divRt = dividerObj.GetComponent<RectTransform>();
            divRt.anchoredPosition = new Vector2(0f, 96f);
            divRt.sizeDelta = new Vector2(1104f, 2f);
            dividerObj.GetComponent<Image>().color = new Color(0.32f, 0.48f, 0.72f, 0.92f);

            // Group 1 (Orbital Paths) + Group 2 (Movement Speeds)
            CreateCreatorControlRow(
                cardObj.transform,
                font,
                "RadiusRow",
                48f,
                "1. BÁN KÍNH QUỸ ĐẠO (0,75x – 1,50x)",
                out OrbitalGazeActionButton btnRadiusMinus,
                out TMP_Text txtRadiusVal,
                out OrbitalGazeActionButton btnRadiusPlus);

            CreateCreatorControlRow(
                cardObj.transform,
                font,
                "InclinationRow",
                -22f,
                "2. ĐỘ NGHIÊNG QUỸ ĐẠO (-15° .. +15°)",
                out OrbitalGazeActionButton btnInclinationMinus,
                out TMP_Text txtInclinationVal,
                out OrbitalGazeActionButton btnInclinationPlus);

            CreateCreatorControlRow(
                cardObj.transform,
                font,
                "OrbitSpeedRow",
                -94f,
                "3. TỐC ĐỘ QUAY QUANH MẶT TRỜI (0x – 3x)",
                out OrbitalGazeActionButton btnOrbitSpeedMinus,
                out TMP_Text txtOrbitSpeedVal,
                out OrbitalGazeActionButton btnOrbitSpeedPlus);

            CreateCreatorControlRow(
                cardObj.transform,
                font,
                "SpinSpeedRow",
                -164f,
                "4. TỐC ĐỘ TỰ QUAY (0x – 3x)",
                out OrbitalGazeActionButton btnSpinSpeedMinus,
                out TMP_Text txtSpinSpeedVal,
                out OrbitalGazeActionButton btnSpinSpeedPlus);

            TMP_Text disclaimer = CreateTmpText(
                "CreatorScaleDisclaimerText",
                cardObj.transform,
                font,
                new Vector2(0f, -242f),
                new Vector2(1104f, 52f),
                17.5f,
                FontStyles.Italic,
                new Color(0.75f, 0.86f, 1.0f, 1f),
                TextAlignmentOptions.Left,
                "Lưu ý giáo dục: Tất cả khoảng cách quỹ đạo và tốc độ hiển thị trong chế độ này chỉ mang tính thu gọn minh họa, không phản ánh thời gian hay tỷ lệ thực tế.");

            TMP_Text hint = CreateTmpText(
                "CreatorControlsHintText",
                cardObj.transform,
                font,
                new Vector2(0f, -312f),
                new Vector2(1104f, 36f),
                17.5f,
                FontStyles.Normal,
                new Color(0.68f, 0.88f, 0.96f, 1f),
                TextAlignmentOptions.Center,
                "Giữ ánh nhìn hoặc nhấn A / E trên nút - / + • Nhấn B / Back để quay lại Hệ Mặt Trời");

            OrbitalSolarSystemCreatorPanel panel = canvasObj.GetComponent<OrbitalSolarSystemCreatorPanel>();
            panel.ConfigureReferences(
                cardObj,
                titleText,
                selectedBanner,
                disclaimer,
                hint,
                planetButtons,
                btnRadiusMinus,
                btnRadiusPlus,
                txtRadiusVal,
                btnInclinationMinus,
                btnInclinationPlus,
                txtInclinationVal,
                btnOrbitSpeedMinus,
                btnOrbitSpeedPlus,
                txtOrbitSpeedVal,
                btnSpinSpeedMinus,
                btnSpinSpeedPlus,
                txtSpinSpeedVal,
                btnReturnHub);

            cardObj.SetActive(false);
            return panel;
        }

        private static void CreateCreatorControlRow(
            Transform parent,
            TMP_FontAsset font,
            string rowPrefix,
            float yPos,
            string labelText,
            out OrbitalGazeActionButton btnMinus,
            out TMP_Text valueText,
            out OrbitalGazeActionButton btnPlus)
        {
            CreateTmpText(
                rowPrefix + "_Label",
                parent,
                font,
                new Vector2(-282f, yPos),
                new Vector2(540f, 52f),
                21.5f,
                FontStyles.Bold,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.MidlineLeft,
                labelText);

            Color stepIdle = new Color(0.12f, 0.30f, 0.56f, 0.98f);
            Color stepHover = new Color(0.20f, 0.54f, 0.88f, 1f);
            Color stepDisabled = new Color(0.18f, 0.21f, 0.28f, 0.72f);

            btnMinus = CreateCreatorActionButton(
                rowPrefix + "_Minus",
                parent,
                font,
                new Vector3(68f, yPos, -10f),
                new Vector2(104f, 54f),
                "-",
                30f,
                stepIdle,
                stepHover,
                stepHover,
                stepDisabled);

            var pillBg = new GameObject(rowPrefix + "_ValueBg", typeof(RectTransform), typeof(Image));
            pillBg.transform.SetParent(parent, false);
            pillBg.layer = 5;
            var pillRt = pillBg.GetComponent<RectTransform>();
            pillRt.anchoredPosition = new Vector2(248f, yPos);
            pillRt.sizeDelta = new Vector2(228f, 52f);
            pillBg.GetComponent<Image>().color = new Color(0.015f, 0.025f, 0.06f, 0.94f);

            valueText = CreateTmpText(
                rowPrefix + "_ValueText",
                pillBg.transform,
                font,
                Vector2.zero,
                new Vector2(216f, 46f),
                20.5f,
                FontStyles.Bold,
                new Color(0.98f, 0.94f, 0.72f, 1f),
                TextAlignmentOptions.Center,
                "1,00x");

            btnPlus = CreateCreatorActionButton(
                rowPrefix + "_Plus",
                parent,
                font,
                new Vector3(428f, yPos, -10f),
                new Vector2(104f, 54f),
                "+",
                30f,
                stepIdle,
                stepHover,
                stepHover,
                stepDisabled);
        }

        private static OrbitalGazeActionButton CreateCreatorActionButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            Vector3 anchoredPos3D,
            Vector2 size,
            string label,
            float fontSize,
            Color idleColor,
            Color hoverColor,
            Color selectedColor,
            Color? disabledColor = null)
        {
            var obj = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(BoxCollider),
                typeof(OrbitalGazeActionButton));
            obj.transform.SetParent(parent, false);
            obj.layer = 0;

            var rt = obj.GetComponent<RectTransform>();
            rt.anchoredPosition3D = anchoredPos3D;
            rt.sizeDelta = size;

            Image img = obj.GetComponent<Image>();
            img.color = idleColor;

            Button btn = obj.GetComponent<Button>();
            btn.targetGraphic = img;

            BoxCollider col = obj.GetComponent<BoxCollider>();
            col.center = Vector3.zero;
            col.size = new Vector3(size.x, size.y, 18f);

            TMP_Text labelTmp = CreateTmpText(
                name + "_Label",
                obj.transform,
                font,
                Vector2.zero,
                new Vector2(size.x - 16f, size.y - 6f),
                fontSize,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Center,
                label);

            OrbitalGazeActionButton actionBtn = obj.GetComponent<OrbitalGazeActionButton>();
            actionBtn.ConfigureVisuals(img, btn, labelTmp, idleColor, hoverColor, selectedColor, disabledColor);
            return actionBtn;
        }

        private static OrbitalPlanetInfoPanel BuildPlanetInfoCanvas(Transform parent, TMP_FontAsset font)
        {
            var canvasObj = new GameObject(
                "BangThongTinHanhTinh",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(OrbitalPlanetInfoPanel));
            canvasObj.transform.SetParent(parent, false);
            Vector3 panelPos = new Vector3(0f, 0.89f, 0.86f);
            canvasObj.transform.position = panelPos;
            canvasObj.transform.rotation = Quaternion.LookRotation(panelPos - ExpectedEyePosition, Vector3.up);
            canvasObj.transform.localScale = Vector3.one * 0.00148f;
            canvasObj.layer = 5;

            var canvasRt = canvasObj.GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(1060f, 724f);

            var canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 15;

            // Card container (panelRoot toggled visible/hidden while OrbitalPlanetInfoPanel script stays discoverable)
            var cardObj = new GameObject("TheThongTinHanhTinh", typeof(RectTransform), typeof(Image), typeof(BoxCollider));
            cardObj.transform.SetParent(canvasObj.transform, false);
            cardObj.layer = 5;

            var cardRt = cardObj.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;
            cardObj.GetComponent<Image>().color = new Color(0.032f, 0.052f, 0.115f, 0.97f);

            var cardCollider = cardObj.GetComponent<BoxCollider>();
            cardCollider.center = new Vector3(0f, 0f, 4f);
            cardCollider.size = new Vector3(1060f, 724f, 4f);

            // Top accent bar
            var accentObj = new GameObject("HeaderAccentBar", typeof(RectTransform), typeof(Image));
            accentObj.transform.SetParent(cardObj.transform, false);
            accentObj.layer = 5;
            var accentRt = accentObj.GetComponent<RectTransform>();
            accentRt.anchoredPosition = new Vector2(0f, 356f);
            accentRt.sizeDelta = new Vector2(1060f, 12f);
            Image accentImage = accentObj.GetComponent<Image>();
            accentImage.color = new Color(0.35f, 0.72f, 1.0f, 1f);

            // Title & Close Button
            TMP_Text viNameText = CreateTmpText(
                "VietnameseNameText",
                cardObj.transform,
                font,
                new Vector2(-155f, 300f),
                new Vector2(670f, 62f),
                48f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Left,
                "Trái Đất");

            // Close Button on Layer 0 Default slightly in front (z = -10) so Gameplay3D Gaze hits it before panel backdrop
            var closeObj = new GameObject(
                "BtnCloseInfo",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(BoxCollider),
                typeof(OrbitalPlanetPanelCloseInteractable));
            closeObj.transform.SetParent(cardObj.transform, false);
            closeObj.layer = 0;

            var closeRt = closeObj.GetComponent<RectTransform>();
            closeRt.anchoredPosition3D = new Vector3(352f, 300f, -10f);
            closeRt.sizeDelta = new Vector2(276f, 62f);

            Image closeImage = closeObj.GetComponent<Image>();
            closeImage.color = new Color(0.76f, 0.20f, 0.22f, 0.99f);

            Button closeBtn = closeObj.GetComponent<Button>();
            closeBtn.targetGraphic = closeImage;

            BoxCollider closeCollider = closeObj.GetComponent<BoxCollider>();
            closeCollider.center = Vector3.zero;
            closeCollider.size = new Vector3(276f, 62f, 18f);

            CreateTmpText(
                "CloseLabel",
                closeObj.transform,
                font,
                Vector2.zero,
                new Vector2(260f, 48f),
                24f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Center,
                "ĐÓNG THÔNG TIN");

            OrbitalPlanetPanelCloseInteractable closeInteractable = closeObj.GetComponent<OrbitalPlanetPanelCloseInteractable>();
            closeInteractable.ConfigureVisuals(closeImage);

            // Subtitle metadata
            TMP_Text intlNameText = CreateTmpText(
                "InternationalNameText",
                cardObj.transform,
                font,
                new Vector2(0f, 244f),
                new Vector2(980f, 38f),
                24f,
                FontStyles.Normal,
                new Color(0.64f, 0.83f, 1.0f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            TMP_Text planetTypeText = CreateTmpText(
                "PlanetTypeText",
                cardObj.transform,
                font,
                new Vector2(0f, 204f),
                new Vector2(980f, 36f),
                24f,
                FontStyles.Bold,
                new Color(1.0f, 0.90f, 0.52f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            // Asymmetric 2x2 Metrics Grid (wider right column accommodates long km/AU strings without touching Row 2)
            TMP_Text diameterText = CreateTmpText(
                "MeanDiameterText",
                cardObj.transform,
                font,
                new Vector2(-275f, 150f),
                new Vector2(430f, 54f),
                20.5f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            TMP_Text distanceText = CreateTmpText(
                "MeanDistanceText",
                cardObj.transform,
                font,
                new Vector2(240f, 150f),
                new Vector2(540f, 54f),
                20.5f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            TMP_Text orbitPeriodText = CreateTmpText(
                "OrbitalPeriodText",
                cardObj.transform,
                font,
                new Vector2(-275f, 88f),
                new Vector2(430f, 54f),
                20.5f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            TMP_Text rotationPeriodText = CreateTmpText(
                "RotationPeriodText",
                cardObj.transform,
                font,
                new Vector2(240f, 88f),
                new Vector2(540f, 54f),
                20.5f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            // Divider
            var dividerObj = new GameObject("DividerLine", typeof(RectTransform), typeof(Image));
            dividerObj.transform.SetParent(cardObj.transform, false);
            dividerObj.layer = 5;
            var divRt = dividerObj.GetComponent<RectTransform>();
            divRt.anchoredPosition = new Vector2(0f, 52f);
            divRt.sizeDelta = new Vector2(980f, 2f);
            dividerObj.GetComponent<Image>().color = new Color(0.32f, 0.48f, 0.72f, 0.92f);

            // Short introduction + 3 educational facts + disclaimer/source footer + Start Journey CTA
            TMP_Text introText = CreateTmpText(
                "ShortIntroductionText",
                cardObj.transform,
                font,
                new Vector2(0f, 10f),
                new Vector2(980f, 74f),
                22.5f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.TopLeft,
                string.Empty);

            TMP_Text factsText = CreateTmpText(
                "FactsText",
                cardObj.transform,
                font,
                new Vector2(0f, -132f),
                new Vector2(980f, 192f),
                21f,
                FontStyles.Normal,
                new Color(0.89f, 0.94f, 0.99f, 1f),
                TextAlignmentOptions.TopLeft,
                string.Empty);
            factsText.lineSpacing = 4f;

            TMP_Text footerText = CreateTmpText(
                "FooterNoticeText",
                cardObj.transform,
                font,
                new Vector2(-190f, -296f),
                new Vector2(600f, 72f),
                16.5f,
                FontStyles.Italic,
                new Color(0.76f, 0.84f, 0.94f, 1f),
                TextAlignmentOptions.TopLeft,
                string.Empty);

            // Start Space Journey CTA Button on Layer 0 Default slightly in front (z = -10) for Gameplay3D Gaze + Xbox A
            var startJourneyObj = new GameObject(
                "NutBatDauHanhTrinh",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(BoxCollider),
                typeof(OrbitalGazeActionButton));
            startJourneyObj.transform.SetParent(cardObj.transform, false);
            startJourneyObj.layer = 0;

            var startRt = startJourneyObj.GetComponent<RectTransform>();
            startRt.anchoredPosition3D = new Vector3(318f, -296f, -10f);
            startRt.sizeDelta = new Vector2(344f, 68f);

            Color ctaIdle = new Color(0.08f, 0.48f, 0.62f, 0.99f);
            Color ctaHover = new Color(0.14f, 0.68f, 0.86f, 1f);
            Image startImage = startJourneyObj.GetComponent<Image>();
            startImage.color = ctaIdle;

            Button startBtn = startJourneyObj.GetComponent<Button>();
            startBtn.targetGraphic = startImage;

            BoxCollider startCollider = startJourneyObj.GetComponent<BoxCollider>();
            startCollider.center = Vector3.zero;
            startCollider.size = new Vector3(344f, 68f, 18f);

            TMP_Text startLabel = CreateTmpText(
                "StartJourneyLabel",
                startJourneyObj.transform,
                font,
                Vector2.zero,
                new Vector2(328f, 52f),
                24f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Center,
                "BẮT ĐẦU HÀNH TRÌNH");

            OrbitalGazeActionButton startJourneyInteractable = startJourneyObj.GetComponent<OrbitalGazeActionButton>();
            startJourneyInteractable.ConfigureVisuals(startImage, startBtn, startLabel, ctaIdle, ctaHover, ctaHover);

            // Earth Daymap/Nightmap toggle CTA (shown strictly when inspecting Earth)
            var earthSurfaceObj = new GameObject(
                "NutCheDoNgayDem",
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(BoxCollider),
                typeof(OrbitalGazeActionButton));
            earthSurfaceObj.transform.SetParent(cardObj.transform, false);
            earthSurfaceObj.layer = 0;

            var surfaceRt = earthSurfaceObj.GetComponent<RectTransform>();
            surfaceRt.anchoredPosition3D = new Vector3(15f, -296f, -10f);
            surfaceRt.sizeDelta = new Vector2(226f, 68f);

            Color surfaceIdle = new Color(0.10f, 0.36f, 0.64f, 0.99f);
            Color surfaceHover = new Color(0.18f, 0.56f, 0.86f, 1f);
            Color surfaceNight = new Color(0.62f, 0.38f, 0.08f, 0.99f);
            Image surfaceImg = earthSurfaceObj.GetComponent<Image>();
            surfaceImg.color = surfaceIdle;

            Button surfaceBtn = earthSurfaceObj.GetComponent<Button>();
            surfaceBtn.targetGraphic = surfaceImg;

            BoxCollider surfaceCol = earthSurfaceObj.GetComponent<BoxCollider>();
            surfaceCol.center = Vector3.zero;
            surfaceCol.size = new Vector3(226f, 68f, 18f);

            TMP_Text surfaceLabel = CreateTmpText(
                "EarthSurfaceModeLabel",
                earthSurfaceObj.transform,
                font,
                Vector2.zero,
                new Vector2(212f, 54f),
                16.5f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Center,
                "BỀ MẶT: BAN NGÀY\n(Daymap)");

            OrbitalGazeActionButton earthSurfaceInteractable = earthSurfaceObj.GetComponent<OrbitalGazeActionButton>();
            earthSurfaceInteractable.ConfigureVisuals(surfaceImg, surfaceBtn, surfaceLabel, surfaceIdle, surfaceHover, surfaceNight);
            earthSurfaceObj.SetActive(false);

            OrbitalPlanetInfoPanel panel = canvasObj.GetComponent<OrbitalPlanetInfoPanel>();
            panel.ConfigureReferences(
                cardObj,
                accentImage,
                viNameText,
                intlNameText,
                planetTypeText,
                diameterText,
                distanceText,
                orbitPeriodText,
                rotationPeriodText,
                introText,
                factsText,
                footerText,
                closeInteractable,
                closeBtn);
            panel.ConfigureJourneyControl(startJourneyInteractable, startBtn);
            panel.ConfigureSurfaceModeControl(earthSurfaceInteractable, surfaceBtn);

            cardObj.SetActive(false);
            return panel;
        }

        private static TMP_Text CreateTmpText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            Vector2 anchoredPos,
            Vector2 size,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment,
            string initialText)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;

            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.text = initialText ?? string.Empty;
            return tmp;
        }

        private static GameObject CreateSphereChild(
            string name,
            Transform parent,
            Vector3 localPos,
            float diameter,
            Material mat,
            bool withCollider)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent, false);
            sphere.transform.localPosition = localPos;
            sphere.transform.localScale = Vector3.one * diameter;
            sphere.layer = 0;

            if (!withCollider && sphere.TryGetComponent<Collider>(out Collider col))
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            if (sphere.TryGetComponent<Renderer>(out Renderer r))
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            return sphere;
        }

        private static string ToVietnamesePlanetNodeName(string planetId)
        {
            switch (planetId?.ToLowerInvariant())
            {
                case "mercury": return "SaoThuy";
                case "venus": return "SaoKim";
                case "earth": return "TraiDat";
                case "mars": return "SaoHoa";
                case "jupiter": return "SaoMoc";
                case "saturn": return "SaoTho";
                case "uranus": return "SaoThienVuong";
                case "neptune": return "SaoHaiVuong";
                default: return planetId ?? "HanhTinh";
            }
        }

        private static LineRenderer CreateOrbitPathObject(Transform parent, OrbitalPlanetDefinition def, Material orbitMat)
        {
            var pathObj = new GameObject($"QuyDao_{ToVietnamesePlanetNodeName(def.PlanetId)}");
            pathObj.transform.SetParent(parent, false);

            var lr = pathObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.startWidth = 0.018f;
            lr.endWidth = 0.018f;
            lr.numCornerVertices = 0;
            lr.numCapVertices = 0;
            lr.sharedMaterial = orbitMat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.lightProbeUsage = LightProbeUsage.Off;
            lr.reflectionProbeUsage = ReflectionProbeUsage.Off;

            const int Segments = 72;
            lr.positionCount = Segments;
            float r = def.CompressedOrbitRadiusMeters;
            for (int i = 0; i < Segments; i++)
            {
                float rad = (i / (float)Segments) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Sin(rad) * r, 0f, Mathf.Cos(rad) * r));
            }

            return lr;
        }

        private static PlanetBuildSpec[] CreateVerifiedPlanetSpecs()
        {
            return new[]
            {
                new PlanetBuildSpec
                {
                    Id = "mercury",
                    ViName = "Sao Thủy",
                    IntlName = "Mercury",
                    Order = 1,
                    ClassificationVi = "Hành tinh đất đá",
                    DiameterKm = 4879.4,
                    DiameterDisplay = "4.879,4 km",
                    DistanceKm = 57909000.0,
                    DistanceDisplay = "57,91 triệu km (~0,39 AU)",
                    OrbitalPeriod = "88,0 ngày Trái Đất",
                    RotationPeriod = "58,6 ngày (1.407,6 giờ)",
                    IntroVi = "Hành tinh nhỏ nhất và gần Mặt Trời nhất trong Hệ Mặt Trời, bề mặt đầy hố va chạm giống Mặt Trăng.",
                    FactsVi = new[]
                    {
                        "Một ngày Mặt Trời trên Sao Thủy (từ bình minh này đến bình minh kế tiếp) kéo dài tới 176 ngày Trái Đất.",
                        "Nhiệt độ bề mặt dao động cực đoan từ khoảng 427°C ban ngày xuống tới -173°C vào ban đêm vì khí quyển cực mỏng.",
                        "Sao Thủy không có vệ tinh tự nhiên nào và sở hữu lõi sắt khổng lồ chiếm phần lớn bán kính hành tinh."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/mercury/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.76f, 0.73f, 0.69f, 1f),
                    HoverEmissionColor = new Color(0.55f, 0.50f, 0.44f, 1f),
                    Smoothness = 0.12f,
                    VisualDiameter = 0.36f,
                    ColliderRadius = 0.34f,
                    OrbitRadius = 1.35f,
                    StartAngleDeg = 128f,
                    OrbitSpeed = 7.5f,
                    AxialTilt = 0.03f,
                    SpinSpeed = 6f,
                    TextureFile = "8k_mercury.jpg",
                    ColorA = new Color(0.52f, 0.49f, 0.46f),
                    ColorB = new Color(0.72f, 0.69f, 0.64f),
                    ColorC = new Color(0.36f, 0.34f, 0.33f),
                    TextureStyle = 1
                },
                new PlanetBuildSpec
                {
                    Id = "venus",
                    ViName = "Sao Kim",
                    IntlName = "Venus",
                    Order = 2,
                    ClassificationVi = "Hành tinh đất đá",
                    DiameterKm = 12103.6,
                    DiameterDisplay = "12.103,6 km",
                    DistanceKm = 108210000.0,
                    DistanceDisplay = "108,21 triệu km (~0,72 AU)",
                    OrbitalPeriod = "224,7 ngày Trái Đất",
                    RotationPeriod = "243,0 ngày (quay nghịch chiều)",
                    IntroVi = "Hành tinh nóng nhất Hệ Mặt Trời với lớp mây axit sunfuric dày đặc và hiệu ứng nhà kính cực mạnh.",
                    FactsVi = new[]
                    {
                        "Sao Kim tự quay quanh trục theo chiều ngược lại (nghịch chiều) nên Mặt Trời mọc ở hướng Tây và lặn ở hướng Đông.",
                        "Áp suất khí quyển trên bề mặt lớn gấp khoảng 92 lần Trái Đất, tương đương độ sâu 900 m dưới đại dương.",
                        "Một ngày tự quay của Sao Kim (243 ngày) còn dài hơn cả một năm quay quanh Mặt Trời của chính nó (224,7 ngày)."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/venus/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.95f, 0.80f, 0.45f, 1f),
                    HoverEmissionColor = new Color(0.70f, 0.56f, 0.25f, 1f),
                    Smoothness = 0.25f,
                    VisualDiameter = 0.48f,
                    ColliderRadius = 0.36f,
                    OrbitRadius = 1.90f,
                    StartAngleDeg = 232f,
                    OrbitSpeed = 5.4f,
                    AxialTilt = 2.6f,
                    SpinSpeed = -4f,
                    TextureFile = "4k_venus_atmosphere.jpg",
                    ColorA = new Color(0.86f, 0.72f, 0.45f),
                    ColorB = new Color(0.95f, 0.86f, 0.62f),
                    ColorC = new Color(0.70f, 0.54f, 0.30f),
                    TextureStyle = 2
                },
                new PlanetBuildSpec
                {
                    Id = "earth",
                    ViName = "Trái Đất",
                    IntlName = "Earth",
                    Order = 3,
                    ClassificationVi = "Hành tinh đất đá",
                    DiameterKm = 12742.0,
                    DiameterDisplay = "12.742,0 km",
                    DistanceKm = 149598000.0,
                    DistanceDisplay = "149,60 triệu km (1,00 AU)",
                    OrbitalPeriod = "365,2 ngày (1,00 năm)",
                    RotationPeriod = "23,9 giờ",
                    IntroVi = "Hành tinh thứ ba tính từ Mặt Trời và là thiên thể duy nhất được xác nhận có đại dương lỏng bền vững cùng sự sống.",
                    FactsVi = new[]
                    {
                        "Khoảng 70% bề mặt Trái Đất được bao phủ bởi nước lỏng — yếu tố nền tảng cho khí hậu và sinh quyển.",
                        "Khí quyển giàu nitơ (78%) và oxy (21%) cùng từ trường mạnh giúp che chắn bức xạ có hại từ Mặt Trời.",
                        "Trái Đất có một vệ tinh tự nhiên lớn là Mặt Trăng, góp phần ổn định độ nghiêng trục quay và tạo thủy triều."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/earth/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.28f, 0.65f, 0.98f, 1f),
                    HoverEmissionColor = new Color(0.22f, 0.52f, 0.85f, 1f),
                    Smoothness = 0.42f,
                    VisualDiameter = 0.50f,
                    ColliderRadius = 0.36f,
                    OrbitRadius = 2.50f,
                    StartAngleDeg = 335f,
                    OrbitSpeed = 4.2f,
                    AxialTilt = 23.4f,
                    SpinSpeed = 18f,
                    TextureFile = "8k_earth_daymap.jpg",
                    ColorA = new Color(0.11f, 0.36f, 0.72f),
                    ColorB = new Color(0.23f, 0.56f, 0.30f),
                    ColorC = new Color(0.92f, 0.96f, 1.0f),
                    TextureStyle = 3
                },
                new PlanetBuildSpec
                {
                    Id = "mars",
                    ViName = "Sao Hỏa",
                    IntlName = "Mars",
                    Order = 4,
                    ClassificationVi = "Hành tinh đất đá",
                    DiameterKm = 6779.0,
                    DiameterDisplay = "6.779,0 km",
                    DistanceKm = 227956000.0,
                    DistanceDisplay = "227,96 triệu km (~1,52 AU)",
                    OrbitalPeriod = "687,0 ngày (~1,88 năm)",
                    RotationPeriod = "24,6 giờ",
                    IntroVi = "Hành tinh Đỏ nổi tiếng với lớp bụi oxit sắt, núi lửa khổng lồ và những dấu tích dòng chảy cổ đại.",
                    FactsVi = new[]
                    {
                        "Ngọn núi lửa Olympus Mons trên Sao Hỏa là ngọn núi lớn nhất Hệ Mặt Trời, cao gấp khoảng ba lần đỉnh Everest.",
                        "Hẻm núi Valles Marineris trải dài hàng nghìn kilômét, và Sao Hỏa có hai mặt trăng nhỏ là Phobos và Deimos.",
                        "Độ dài một ngày trên Sao Hỏa (khoảng 24,6 giờ) rất gần với một ngày trên Trái Đất."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/mars/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.92f, 0.42f, 0.24f, 1f),
                    HoverEmissionColor = new Color(0.75f, 0.28f, 0.16f, 1f),
                    Smoothness = 0.15f,
                    VisualDiameter = 0.40f,
                    ColliderRadius = 0.34f,
                    OrbitRadius = 3.10f,
                    StartAngleDeg = 32f,
                    OrbitSpeed = 3.3f,
                    AxialTilt = 25.2f,
                    SpinSpeed = 17f,
                    TextureFile = "8k_mars.jpg",
                    ColorA = new Color(0.76f, 0.34f, 0.19f),
                    ColorB = new Color(0.90f, 0.52f, 0.31f),
                    ColorC = new Color(0.45f, 0.20f, 0.12f),
                    TextureStyle = 4
                },
                new PlanetBuildSpec
                {
                    Id = "jupiter",
                    ViName = "Sao Mộc",
                    IntlName = "Jupiter",
                    Order = 5,
                    ClassificationVi = "Hành tinh khí khổng lồ",
                    DiameterKm = 139822.0,
                    DiameterDisplay = "139.822 km",
                    DistanceKm = 778479000.0,
                    DistanceDisplay = "778,48 triệu km (~5,20 AU)",
                    OrbitalPeriod = "11,86 năm (4.331 ngày)",
                    RotationPeriod = "9,9 giờ",
                    IntroVi = "Hành tinh lớn nhất Hệ Mặt Trời, cấu tạo chủ yếu từ hydro và heli với những dải mây cuồn cuộn đặc trưng.",
                    FactsVi = new[]
                    {
                        "Khối lượng Sao Mộc lớn gấp hơn hai lần tổng khối lượng tất cả các hành tinh khác trong Hệ Mặt Trời cộng lại.",
                        "Vết Đỏ Lớn là một siêu bão tồn tại hàng thế kỷ với kích thước rộng hơn cả đường kính Trái Đất.",
                        "Dù khổng lồ, Sao Mộc tự quay nhanh nhất Hệ Mặt Trời — chỉ mất khoảng 9,9 giờ cho một vòng quay — và có hơn 95 vệ tinh."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/jupiter/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.90f, 0.72f, 0.50f, 1f),
                    HoverEmissionColor = new Color(0.68f, 0.48f, 0.28f, 1f),
                    Smoothness = 0.25f,
                    VisualDiameter = 0.94f,
                    ColliderRadius = 0.56f,
                    OrbitRadius = 3.95f,
                    StartAngleDeg = 255f,
                    OrbitSpeed = 2.1f,
                    AxialTilt = 3.1f,
                    SpinSpeed = 28f,
                    TextureFile = "8k_jupiter.jpg",
                    ColorA = new Color(0.84f, 0.72f, 0.58f),
                    ColorB = new Color(0.66f, 0.44f, 0.30f),
                    ColorC = new Color(0.85f, 0.34f, 0.22f),
                    TextureStyle = 5
                },
                new PlanetBuildSpec
                {
                    Id = "saturn",
                    ViName = "Sao Thổ",
                    IntlName = "Saturn",
                    Order = 6,
                    ClassificationVi = "Hành tinh khí khổng lồ",
                    DiameterKm = 116464.0,
                    DiameterDisplay = "116.464 km",
                    DistanceKm = 1432041000.0,
                    DistanceDisplay = "1.432,04 triệu km (~9,57 AU)",
                    OrbitalPeriod = "29,45 năm (10.747 ngày)",
                    RotationPeriod = "10,7 giờ",
                    IntroVi = "Hành tinh khí khổng lồ nổi bật với hệ thống vành đai băng và đá tráng lệ nhất trong Hệ Mặt Trời.",
                    FactsVi = new[]
                    {
                        "Hệ vành đai của Sao Thổ rộng hàng trăm nghìn kilômét nhưng trung bình chỉ dày vài chục mét ở các vành chính.",
                        "Sao Thổ là hành tinh duy nhất có khối lượng riêng trung bình nhỏ hơn nước (khoảng 0,687 g/cm³).",
                        "Sao Thổ sở hữu hệ vệ tinh cực kỳ phong phú với hơn 146 mặt trăng được xác nhận, nổi bật như Titan và Enceladus."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/saturn/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.94f, 0.84f, 0.62f, 1f),
                    HoverEmissionColor = new Color(0.72f, 0.60f, 0.34f, 1f),
                    Smoothness = 0.25f,
                    VisualDiameter = 0.82f,
                    ColliderRadius = 0.50f,
                    OrbitRadius = 5.15f,
                    StartAngleDeg = 72f,
                    OrbitSpeed = 1.55f,
                    AxialTilt = 26.7f,
                    SpinSpeed = 26f,
                    HasRings = true,
                    RingInnerRatio = 1.32f,
                    RingOuterRatio = 2.15f,
                    TextureFile = "8k_saturn.jpg",
                    ColorA = new Color(0.88f, 0.79f, 0.58f),
                    ColorB = new Color(0.73f, 0.63f, 0.44f),
                    ColorC = new Color(0.95f, 0.90f, 0.72f),
                    TextureStyle = 6
                },
                new PlanetBuildSpec
                {
                    Id = "uranus",
                    ViName = "Sao Thiên Vương",
                    IntlName = "Uranus",
                    Order = 7,
                    ClassificationVi = "Hành tinh băng khổng lồ",
                    DiameterKm = 50724.0,
                    DiameterDisplay = "50.724 km",
                    DistanceKm = 2867043000.0,
                    DistanceDisplay = "2.867,04 triệu km (~19,17 AU)",
                    OrbitalPeriod = "84,02 năm (30.589 ngày)",
                    RotationPeriod = "17,2 giờ (quay nghiêng ~98°)",
                    IntroVi = "Hành tinh băng khổng lồ mang sắc xanh ngọc do khí mê-tan hấp thụ ánh sáng đỏ, tự quay gần như nằm ngang.",
                    FactsVi = new[]
                    {
                        "Trục quay của Sao Thiên Vương nghiêng tới khoảng 98°, khiến hành tinh trông như đang lăn dọc theo quỹ đạo.",
                        "Độ nghiêng cực đoan tạo ra những mùa kéo dài khoảng 21 năm chiếu sáng hoặc bóng tối liên tục tại mỗi cực.",
                        "Khối lượng phần lớn gồm chất lỏng băng nước, amoniac và mê-tan bao quanh lõi đá, cùng 28 vệ tinh đã biết."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/uranus/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.55f, 0.88f, 0.94f, 1f),
                    HoverEmissionColor = new Color(0.28f, 0.68f, 0.78f, 1f),
                    Smoothness = 0.40f,
                    VisualDiameter = 0.62f,
                    ColliderRadius = 0.42f,
                    OrbitRadius = 6.20f,
                    StartAngleDeg = 292f,
                    OrbitSpeed = 1.15f,
                    AxialTilt = 97.8f,
                    SpinSpeed = -20f,
                    TextureFile = "2k_uranus.jpg",
                    ColorA = new Color(0.54f, 0.84f, 0.90f),
                    ColorB = new Color(0.68f, 0.92f, 0.96f),
                    ColorC = new Color(0.42f, 0.72f, 0.80f),
                    TextureStyle = 7
                },
                new PlanetBuildSpec
                {
                    Id = "neptune",
                    ViName = "Sao Hải Vương",
                    IntlName = "Neptune",
                    Order = 8,
                    ClassificationVi = "Hành tinh băng khổng lồ",
                    DiameterKm = 49244.0,
                    DiameterDisplay = "49.244 km",
                    DistanceKm = 4514953000.0,
                    DistanceDisplay = "4.514,95 triệu km (~30,18 AU)",
                    OrbitalPeriod = "164,79 năm (59.800 ngày)",
                    RotationPeriod = "16,1 giờ",
                    IntroVi = "Hành tinh ngoài cùng trong tám hành tinh chính, lạnh giá, tối tăm và nổi tiếng với những cơn gió siêu thanh.",
                    FactsVi = new[]
                    {
                        "Sức gió trong khí quyển Sao Hải Vương đạt tốc độ mạnh nhất Hệ Mặt Trời, vượt quá 2.000 km/giờ.",
                        "Đây là hành tinh đầu tiên được tìm ra nhờ tính toán toán học từ nhiễu loạn hấp dẫn trước khi được quan sát trực tiếp.",
                        "Quỹ đạo rất xa khiến Sao Hải Vương mất gần 165 năm Trái Đất mới hoàn thành một vòng quanh Mặt Trời (có 16 mặt trăng)."
                    },
                    Sources = new[]
                    {
                        "https://science.nasa.gov/neptune/",
                        "https://nssdc.gsfc.nasa.gov/planetary/factsheet/"
                    },
                    AccentColor = new Color(0.32f, 0.56f, 0.96f, 1f),
                    HoverEmissionColor = new Color(0.20f, 0.40f, 0.82f, 1f),
                    Smoothness = 0.42f,
                    VisualDiameter = 0.60f,
                    ColliderRadius = 0.42f,
                    OrbitRadius = 7.05f,
                    StartAngleDeg = 40f,
                    OrbitSpeed = 0.90f,
                    AxialTilt = 28.3f,
                    SpinSpeed = 20f,
                    TextureFile = "2k_neptune.jpg",
                    ColorA = new Color(0.18f, 0.36f, 0.82f),
                    ColorB = new Color(0.32f, 0.56f, 0.94f),
                    ColorC = new Color(0.68f, 0.82f, 0.98f),
                    TextureStyle = 8
                }
            };
        }

        private static void EnsureFolders()
        {
            Directory.CreateDirectory(TexturesFolder);
            Directory.CreateDirectory(MeshesFolder);
            Directory.CreateDirectory(MaterialsFolder);
            Directory.CreateDirectory(ScriptableObjectsFolder);
        }

        private static T LoadOrCreateAsset<T>(string assetPath) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }
            return asset;
        }

        private static Mesh CreateOrSaveMesh(string assetPath, Mesh generated)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(generated, existing);
                UnityEngine.Object.DestroyImmediate(generated);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(generated, assetPath);
            return generated;
        }

        private static Material CreateOrUpdateUnlitMaterial(
            string path,
            Texture2D tex,
            Color baseColor,
            bool transparent,
            bool cullOff = false)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
            }

            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetInt("_SrcBlend", (int)BlendMode.One);
                mat.SetInt("_DstBlend", (int)BlendMode.Zero);
                mat.renderQueue = (int)RenderQueue.Geometry;
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            if (cullOff)
            {
                mat.SetFloat("_Cull", (float)CullMode.Off);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdatePlanetMaterial(string path, Texture2D tex, float smoothness, Texture2D normalMap = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SpecularHighlights", 1f);

            if (normalMap != null)
            {
                mat.SetTexture("_BumpMap", normalMap);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }

            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            mat.EnableKeyword("_EMISSION");
            // Keep minimal non-zero emission color on material so Android shader stripping preserves _EMISSION;
            // OrbitalPlanetInteractable overrides per-instance via MaterialPropertyBlock (Color.black when idle).
            mat.SetColor("_EmissionColor", new Color(0.01f, 0.01f, 0.01f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEarthCloudsMaterial(string path, Texture2D cloudsTex)
        {
            if (cloudsTex == null)
            {
                return null;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", cloudsTex);
            mat.SetColor("_BaseColor", new Color(0.48f, 0.52f, 0.58f, 1f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive blending: black oceans stay 100% transparent
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.One);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateMilkyWaySkyboxMaterial(string path, Texture2D skyTex)
        {
            if (skyTex == null)
            {
                return null;
            }

            Shader shader = Shader.Find("Skybox/Panoramic");
            if (shader == null)
            {
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_MainTex", skyTex);
            mat.SetColor("_Tint", new Color(0.50f, 0.54f, 0.62f, 0.50f));
            mat.SetFloat("_Exposure", 1.05f);
            mat.SetFloat("_Rotation", 25f);
            mat.SetFloat("_Mapping", 1f);
            mat.SetFloat("_ImageType", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateStarfieldMaterial(string path, Texture2D starTex)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", starTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D LoadOrFallbackTexture(
            string preferredFileName,
            string fallbackFileName,
            int fallbackWidth,
            int fallbackHeight,
            bool mipmaps,
            Func<int, int, Texture2D> fallbackGenerator,
            TextureWrapMode wrapMode = TextureWrapMode.Repeat)
        {
            string preferredPath = $"{TexturesFolder}/{preferredFileName}";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(preferredPath);
            if (existing != null)
            {
                return existing;
            }

            return CreateOrUpdateTexture(fallbackFileName, fallbackWidth, fallbackHeight, mipmaps, fallbackGenerator, wrapMode);
        }

        private static Texture2D CreateOrUpdateTexture(
            string fileName,
            int width,
            int height,
            bool mipmaps,
            Func<int, int, Texture2D> generator,
            TextureWrapMode wrapMode = TextureWrapMode.Repeat)
        {
            string assetPath = $"{TexturesFolder}/{fileName}";
            Texture2D tex = generator(width, height);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(assetPath, png);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = !mipmaps;
                importer.mipmapEnabled = mipmaps;
                importer.wrapMode = wrapMode;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = Mathf.Max(width, height);
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateSunTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)h;
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs((x / (float)w) - 0.5f) * 2f;
                    float gran = Mathf.PerlinNoise(u * 14f, v * 7f) * 0.6f + Mathf.PerlinNoise(u * 28f + 10f, v * 14f + 5f) * 0.4f;
                    Color baseCol = Color.Lerp(new Color(0.95f, 0.56f, 0.14f), new Color(1.0f, 0.94f, 0.64f), gran);
                    pixels[y * w + x] = baseCol;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateSaturnRingTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                float alpha = 0f;
                if (t > 0.04f && t < 0.97f)
                {
                    float cassiniGap = Mathf.SmoothStep(0.03f, 0.0f, Mathf.Abs(t - 0.63f) - 0.025f);
                    float bands = 0.65f + 0.35f * Mathf.Sin(t * 72f);
                    alpha = Mathf.Clamp01((0.55f + 0.35f * bands) * (1f - cassiniGap * 0.88f));
                    if (t < 0.12f) alpha *= Mathf.InverseLerp(0.04f, 0.12f, t);
                    if (t > 0.90f) alpha *= Mathf.InverseLerp(0.97f, 0.90f, t);
                }

                Color c = Color.Lerp(new Color(0.76f, 0.68f, 0.52f), new Color(0.96f, 0.90f, 0.76f), 0.5f + 0.5f * Mathf.Cos(t * 36f));
                c.a = alpha;
                for (int y = 0; y < h; y++)
                {
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GenerateStarDotTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            float half = (w - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.15f, 1.0f, dist));
                    pixels[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false);
            return tex;
        }

        private static Texture2D GeneratePlanetTexture(int w, int h, PlanetBuildSpec spec)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color[w * h];
            float seed = spec.Order * 17.3f;

            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float lat = Mathf.Abs(v - 0.5f) * 2f;

                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    float seamU = Mathf.Abs(u - 0.5f) * 2f;
                    float n1 = Mathf.PerlinNoise(seamU * 6f + seed, v * 5f + seed);
                    float n2 = Mathf.PerlinNoise(seamU * 14f + seed * 2f, v * 12f + seed);
                    Color c;

                    switch (spec.TextureStyle)
                    {
                        case 3: // Earth: ocean + continents + polar caps + clouds
                        {
                            float land = n1 * 0.72f + n2 * 0.28f;
                            c = land > 0.54f
                                ? Color.Lerp(spec.ColorB, new Color(0.46f, 0.42f, 0.26f), Mathf.InverseLerp(0.54f, 0.85f, land))
                                : Color.Lerp(new Color(0.06f, 0.22f, 0.54f), spec.ColorA, land * 1.4f);
                            float clouds = Mathf.PerlinNoise(seamU * 10f + 4f, v * 8f + 9f);
                            if (clouds > 0.64f)
                            {
                                c = Color.Lerp(c, spec.ColorC, Mathf.InverseLerp(0.64f, 0.88f, clouds) * 0.65f);
                            }
                            if (lat > 0.85f)
                            {
                                c = Color.Lerp(c, spec.ColorC, Mathf.InverseLerp(0.85f, 0.95f, lat));
                            }
                            break;
                        }
                        case 5: // Jupiter: horizontal belts + Great Red Spot
                        {
                            float band = 0.5f + 0.5f * Mathf.Sin((v + n1 * 0.05f) * 26f);
                            c = Color.Lerp(spec.ColorA, spec.ColorB, band);
                            float dx = (u - 0.52f) / 0.11f;
                            float dy = (v - 0.38f) / 0.075f;
                            float grs = Mathf.Clamp01(1f - (dx * dx + dy * dy));
                            c = Color.Lerp(c, spec.ColorC, grs * 0.85f);
                            break;
                        }
                        case 6: // Saturn: soft cream-gold atmospheric bands
                        case 2: // Venus: warm swirled cloud bands
                        case 7: // Uranus: smooth pale cyan subtle bands
                        case 8: // Neptune: deep azure with faint bright storm streaks
                        {
                            float band = 0.5f + 0.5f * Mathf.Sin((v + n1 * 0.04f) * (spec.TextureStyle == 6 ? 22f : 14f));
                            c = Color.Lerp(spec.ColorA, spec.ColorB, band);
                            if (spec.TextureStyle == 8 && n2 > 0.68f && lat < 0.6f)
                            {
                                c = Color.Lerp(c, spec.ColorC, 0.45f);
                            }
                            break;
                        }
                        default: // Rocky cratered worlds (Mercury, Mars)
                        {
                            float cr = n1 * 0.65f + n2 * 0.35f;
                            c = Color.Lerp(spec.ColorC, Color.Lerp(spec.ColorA, spec.ColorB, cr), cr);
                            if (spec.TextureStyle == 4 && lat > 0.89f)
                            {
                                c = Color.Lerp(c, new Color(0.95f, 0.93f, 0.92f), Mathf.InverseLerp(0.89f, 0.96f, lat));
                            }
                            break;
                        }
                    }

                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false);
            return tex;
        }

        private static Mesh BuildDoubleSidedAnnulusMesh(float innerRadius, float outerRadius, int segments, string meshName)
        {
            var mesh = new Mesh { name = meshName };
            int ringVerts = (segments + 1) * 2;
            var verts = new Vector3[ringVerts * 2];
            var normals = new Vector3[ringVerts * 2];
            var uvs = new Vector2[ringVerts * 2];
            var tris = new int[segments * 6 * 2];

            for (int i = 0; i <= segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int topInner = i * 2;
                int topOuter = topInner + 1;
                verts[topInner] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                verts[topOuter] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                normals[topInner] = Vector3.up;
                normals[topOuter] = Vector3.up;
                uvs[topInner] = new Vector2(0f, i / (float)segments);
                uvs[topOuter] = new Vector2(1f, i / (float)segments);

                int botInner = ringVerts + topInner;
                int botOuter = ringVerts + topOuter;
                verts[botInner] = verts[topInner];
                verts[botOuter] = verts[topOuter];
                normals[botInner] = Vector3.down;
                normals[botOuter] = Vector3.down;
                uvs[botInner] = uvs[topInner];
                uvs[botOuter] = uvs[topOuter];
            }

            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;

                // Top face
                tris[t++] = a;
                tris[t++] = c;
                tris[t++] = b;
                tris[t++] = b;
                tris[t++] = c;
                tris[t++] = d;

                // Bottom face (reversed winding)
                int ba = ringVerts + a;
                int bb = ringVerts + b;
                int bc = ringVerts + c;
                int bd = ringVerts + d;
                tris[t++] = ba;
                tris[t++] = bb;
                tris[t++] = bc;
                tris[t++] = bb;
                tris[t++] = bd;
                tris[t++] = bc;
            }

            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildStarfieldMesh(int starCount, float minRadius, float maxRadius)
        {
            var mesh = new Mesh { name = "StarfieldDomeMesh" };
            var verts = new Vector3[starCount * 4];
            var uvs = new Vector2[starCount * 4];
            var colors = new Color[starCount * 4];
            var tris = new int[starCount * 6];

            var rng = new System.Random(20261208);

            for (int i = 0; i < starCount; i++)
            {
                // Uniform spherical shell around observer
                double u = rng.NextDouble() * 2.0 - 1.0;
                double phi = rng.NextDouble() * Math.PI * 2.0;
                double sqrtOneMinusU2 = Math.Sqrt(1.0 - u * u);
                Vector3 dir = new Vector3(
                    (float)(sqrtOneMinusU2 * Math.Cos(phi)),
                    (float)u,
                    (float)(sqrtOneMinusU2 * Math.Sin(phi)));

                float radius = Mathf.Lerp(minRadius, maxRadius, (float)rng.NextDouble());
                Vector3 center = dir * radius;
                float size = Mathf.Lerp(0.11f, 0.34f, (float)(rng.NextDouble() * rng.NextDouble()));

                Vector3 upRef = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.92f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(upRef, dir).normalized * size;
                Vector3 up = Vector3.Cross(dir, right).normalized * size;

                int vi = i * 4;
                verts[vi] = center - right - up;
                verts[vi + 1] = center + right - up;
                verts[vi + 2] = center + right + up;
                verts[vi + 3] = center - right + up;

                uvs[vi] = new Vector2(0f, 0f);
                uvs[vi + 1] = new Vector2(1f, 0f);
                uvs[vi + 2] = new Vector2(1f, 1f);
                uvs[vi + 3] = new Vector2(0f, 1f);

                float tintPick = (float)rng.NextDouble();
                float brightness = Mathf.Lerp(0.45f, 1.0f, (float)rng.NextDouble());
                Color starColor = tintPick < 0.22f
                    ? new Color(0.75f, 0.86f, 1.0f, brightness)
                    : tintPick < 0.38f
                        ? new Color(1.0f, 0.90f, 0.72f, brightness)
                        : new Color(0.95f, 0.97f, 1.0f, brightness);

                colors[vi] = starColor;
                colors[vi + 1] = starColor;
                colors[vi + 2] = starColor;
                colors[vi + 3] = starColor;

                // Clockwise facing inward toward origin (-dir) in Unity left-handed coordinates
                int ti = i * 6;
                tris[ti] = vi;
                tris[ti + 1] = vi + 3;
                tris[ti + 2] = vi + 2;
                tris[ti + 3] = vi;
                tris[ti + 4] = vi + 2;
                tris[ti + 5] = vi + 1;
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
