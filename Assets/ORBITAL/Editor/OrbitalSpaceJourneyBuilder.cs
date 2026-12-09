using System;
using System.Collections.Generic;
using System.IO;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.Journey;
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
    /// Idempotent Editor builder for ORBITAL Phase 2.1 Space Journey (<c>HÀNH TRÌNH VŨ TRỤ</c>).
    /// Generates moon/alternate-surface/fade materials, 8 NASA-grounded Vietnamese Journey ScriptableObjects
    /// (24 fixed orbital viewpoints), and wires a single reusable <c>JourneyRoot</c> into
    /// <c>Assets/Scenes/MainVRScene.unity</c> without altering PreFlightScene, VRMenuCanvas, or XR exit pipelines.
    /// </summary>
    public static class OrbitalSpaceJourneyBuilder
    {
        private const string MainVrScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string FontAssetPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";
        private const string SolarCatalogPath = "Assets/ORBITAL/ScriptableObjects/Planets/OrbitalSolarSystemCatalog.asset";
        private const string JourneyFolder = "Assets/ORBITAL/ScriptableObjects/Journey";
        private const string JourneyCatalogPath = JourneyFolder + "/OrbitalSolarSystemJourneyCatalog.asset";
        private const string JourneyMaterialsFolder = "Assets/ORBITAL/Materials/Journey";
        private const string SolarMaterialsFolder = "Assets/ORBITAL/Materials/SolarSystem";
        private const string SolarMeshesFolder = "Assets/ORBITAL/Meshes/SolarSystem";
        private const string TransitionSfxPath = "Assets/ORBITAL/Audio/UI/open_001.ogg";

        private static readonly Vector3 ExpectedEyePosition = new Vector3(0f, 1.60f, -2.0f);

        [MenuItem("ORBITAL/Journey/Build Full Space Journey System")]
        public static void BuildAllJourneyAssetsAndScene()
        {
            // 1. Refresh Hub InfoPanel first so "BẮT ĐẦU HÀNH TRÌNH" button is guaranteed present
            OrbitalSolarSystemHubBuilder.BuildAllAndWireScene();

            EnsureDirectoryExists(JourneyFolder);
            EnsureDirectoryExists(JourneyMaterialsFolder);

            OrbitalSolarSystemCatalog solarCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(SolarCatalogPath);
            if (solarCatalog == null || solarCatalog.PlanetCount != 8)
            {
                throw new InvalidOperationException($"Expected 8 planets in {SolarCatalogPath}.");
            }

            // 2. Materials for Fade Curtain, Venus Radar Surface, and Moon textures (compressed ASTC_6x6)
            CreateOrUpdateFadeCurtainMaterial(JourneyMaterialsFolder + "/Mat_JourneyFadeCurtain.mat");
            Material venusSurfaceMat = CreateOrUpdateLitTextureMaterial(
                JourneyMaterialsFolder + "/Mat_Planet_VenusSurface.mat",
                "Assets/ORBITAL/Textures/SolarSystem/8k_venus_surface.jpg",
                smoothness: 0.14f);

            var moonMats = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase)
            {
                ["earth_moon"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_Earth.mat", "Assets/ORBITAL/Textures/SolarSystem/8k_moon.jpg", 0.08f),
                ["mars_phobos"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_MarsPhobos.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Mars_Phobos.jpg", 0.08f),
                ["mars_deimos"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_MarsDeimos.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Mars_Deimos.jpg", 0.08f),
                ["jupiter_io"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_JupiterIo.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Jupiter_Io.jpg", 0.12f),
                ["jupiter_europa"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_JupiterEuropa.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Jupiter_Europa.jpg", 0.35f),
                ["jupiter_ganymede"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_JupiterGanymede.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Jupiter_Ganymede.jpg", 0.12f),
                ["saturn_titan"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_SaturnTitan.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Saturn_Titan.jpg", 0.22f),
                ["saturn_enceladus"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_SaturnEnceladus.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Saturn_Enceladus.jpg", 0.42f),
                ["uranus_titania"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_UranusTitania.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Uranus_Titania.jpg", 0.15f),
                ["uranus_miranda"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_UranusMiranda.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Uranus_Miranda.jpg", 0.15f),
                ["neptune_triton"] = CreateOrUpdateLitTextureMaterial(JourneyMaterialsFolder + "/Mat_Moon_NeptuneTriton.mat", "Assets/ORBITAL/Textures/SolarSystem/Moons/Neptune_Triton.jpg", 0.25f)
            };

            // 3. Lightweight Prop Prefabs (1 active at a time during runtime)
            GameObject issPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ORBITAL/Models/SpaceProps/ISS_PolyByGoogle.glb");
            GameObject marsRoverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ORBITAL/Models/SpaceKit/Vehicles/Rover_1.fbx");
            GameObject cassiniPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ORBITAL/Models/NASA/NASA_Cassini_Huygens.glb");
            GameObject voyagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ORBITAL/Models/NASA/NASA_Voyager_Probe.glb");

            // 4. Author all 8 Destination ScriptableObjects & Master Journey Catalog
            var destinations = new OrbitalJourneyDestination[8];
            for (int i = 0; i < 8; i++)
            {
                OrbitalPlanetDefinition planetDef = solarCatalog.Planets[i];
                string assetPath = $"{JourneyFolder}/Journey_{planetDef.OrderFromSun:D2}_{planetDef.InternationalName}.asset";
                OrbitalJourneyDestination dest = LoadOrCreateAsset<OrbitalJourneyDestination>(assetPath);
                ConfigureDestinationSpec(dest, planetDef, venusSurfaceMat, moonMats, issPrefab, marsRoverPrefab, cassiniPrefab, voyagerPrefab);
                EditorUtility.SetDirty(dest);
                destinations[i] = dest;
            }

            OrbitalSolarSystemJourneyCatalog journeyCatalog = LoadOrCreateAsset<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            journeyCatalog.Configure(destinations);
            EditorUtility.SetDirty(journeyCatalog);

            if (!journeyCatalog.ValidateCatalog(out string validationReport))
            {
                throw new InvalidOperationException($"Journey catalog validation failed: {validationReport}");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 5. Wire single reusable JourneyRoot + Transition curtain into MainVRScene.unity
            WireJourneyIntoMainVrScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ORBITAL] Space Journey Phase 2.1 build completed cleanly: {validationReport}");
        }

        [MenuItem("ORBITAL/Journey/Rebuild Journey Scene Wiring Only")]
        public static void WireJourneyIntoMainVrScene()
        {
            Scene scene = EditorSceneManager.OpenScene(MainVrScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Failed to open {MainVrScenePath}");
            }

            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            OrbitalSolarSystemJourneyCatalog journeyCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            if (viFont == null || journeyCatalog == null)
            {
                throw new InvalidOperationException("Missing Inter-Vietnamese SDF or Journey Catalog asset.");
            }

            Material earthCloudsMat = AssetDatabase.LoadAssetAtPath<Material>(SolarMaterialsFolder + "/Mat_EarthClouds.mat");
            Material saturnRingMat = AssetDatabase.LoadAssetAtPath<Material>(SolarMaterialsFolder + "/Mat_SaturnRing.mat");
            Material fadeCurtainMat = AssetDatabase.LoadAssetAtPath<Material>(JourneyMaterialsFolder + "/Mat_JourneyFadeCurtain.mat");
            Mesh saturnRingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(SolarMeshesFolder + "/SaturnRingMesh.asset");
            AudioClip transitionClip = AssetDatabase.LoadAssetAtPath<AudioClip>(TransitionSfxPath);

            // Cleanup any previous JourneyRoot / CumHanhTrinhVuTru cleanly (idempotent)
            GameObject[] rootObjects = scene.GetRootGameObjects();
            for (int i = 0; i < rootObjects.Length; i++)
            {
                if (rootObjects[i] != null &&
                    (string.Equals(rootObjects[i].name, "JourneyRoot", StringComparison.Ordinal) ||
                     string.Equals(rootObjects[i].name, "CumHanhTrinhVuTru", StringComparison.Ordinal)))
                {
                    UnityEngine.Object.DestroyImmediate(rootObjects[i]);
                }
            }

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                throw new InvalidOperationException("Camera.main missing in MainVRScene.unity");
            }

            // Cleanup previous FadeCurtain child on Main Camera
            Transform existingCurtain = mainCam.transform.Find("ManMoChuyenCanh") ?? mainCam.transform.Find("JourneyFadeCurtain");
            if (existingCurtain != null)
            {
                UnityEngine.Object.DestroyImmediate(existingCurtain.gameObject);
            }

            // Ensure Gaze Ray distance easily reaches Journey objects & HUD (~3.5m - 5m)
            OrbitalGazeTargetDetector gazeDetector = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            OrbitalGazeCoordinator gazeCoordinator = UnityEngine.Object.FindFirstObjectByType<OrbitalGazeCoordinator>(FindObjectsInactive.Include);
            OrbitalInputRouter inputRouter = UnityEngine.Object.FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            OrbitalSolarSystemHubController hubController = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            OrbitalMenuContextBridge menuBridge = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);

            if (inputRouter == null || hubController == null || menuBridge == null)
            {
                throw new InvalidOperationException("Missing OrbitalInputRouter, OrbitalSolarSystemHubController, or OrbitalMenuContextBridge in MainVRScene.");
            }

            // 1. Camera-mounted lightweight fade curtain (renderer off when alpha == 0 => zero fill-rate cost when idle)
            GameObject curtainObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            curtainObj.name = "ManMoChuyenCanh";
            curtainObj.transform.SetParent(mainCam.transform, false);
            curtainObj.transform.localPosition = new Vector3(0f, 0f, 0.18f);
            curtainObj.transform.localRotation = Quaternion.identity;
            curtainObj.transform.localScale = new Vector3(1.25f, 1.25f, 1.25f);
            curtainObj.layer = 5;
            if (curtainObj.TryGetComponent<Collider>(out Collider curtainCol))
            {
                UnityEngine.Object.DestroyImmediate(curtainCol);
            }

            MeshRenderer curtainRenderer = curtainObj.GetComponent<MeshRenderer>();
            curtainRenderer.sharedMaterial = fadeCurtainMat;
            curtainRenderer.shadowCastingMode = ShadowCastingMode.Off;
            curtainRenderer.receiveShadows = false;
            curtainRenderer.lightProbeUsage = LightProbeUsage.Off;
            curtainRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            curtainRenderer.enabled = false;

            OrbitalJourneyTransition transitionCtrl = inputRouter.GetComponent<OrbitalJourneyTransition>();
            if (transitionCtrl == null)
            {
                transitionCtrl = inputRouter.gameObject.AddComponent<OrbitalJourneyTransition>();
            }
            transitionCtrl.Configure(curtainRenderer, 0.22f, 0.26f);

            // 2. CumHanhTrinhVuTru container (starts inactive cleanly on scene boot)
            var journeyRoot = new GameObject("CumHanhTrinhVuTru");
            journeyRoot.transform.position = Vector3.zero;
            journeyRoot.transform.rotation = Quaternion.identity;

            // Dedicated local lighting so planets have crisp sunlit crescent + subtle fill without scene shadow cost
            var lightingObj = new GameObject("AnhSangHanhTrinh");
            lightingObj.transform.SetParent(journeyRoot.transform, false);

            var keyLightObj = new GameObject("NguonSangChinhHanhTrinh");
            keyLightObj.transform.SetParent(lightingObj.transform, false);
            keyLightObj.transform.position = ExpectedEyePosition + new Vector3(-2.6f, 2.6f, -0.4f);
            Light keyLight = keyLightObj.AddComponent<Light>();
            keyLight.type = LightType.Point;
            keyLight.color = new Color(1.0f, 0.96f, 0.88f, 1f);
            keyLight.intensity = 34f;
            keyLight.range = 22f;
            keyLight.shadows = LightShadows.None;

            var rimLightObj = new GameObject("AnhSangVienHanhTrinh");
            rimLightObj.transform.SetParent(lightingObj.transform, false);
            rimLightObj.transform.position = ExpectedEyePosition + new Vector3(3.4f, 1.4f, 0.2f);
            Light rimLight = rimLightObj.AddComponent<Light>();
            rimLight.type = LightType.Point;
            rimLight.color = new Color(0.62f, 0.78f, 1.0f, 1f);
            rimLight.intensity = 12f;
            rimLight.range = 20f;
            rimLight.shadows = LightShadows.None;

            // 3. Reusable Planet Diorama hierarchy
            var dioramaRoot = new GameObject("GocMoHinhHanhTrinh");
            dioramaRoot.transform.SetParent(journeyRoot.transform, false);
            dioramaRoot.transform.position = ExpectedEyePosition + new Vector3(0f, 0.44f, 3.35f);

            var tiltPivot = new GameObject("TrucNghiengHanhTinh");
            tiltPivot.transform.SetParent(dioramaRoot.transform, false);

            GameObject planetSphere = CreateNoColliderSphere("HanhTinhHanhTrinh", tiltPivot.transform, Vector3.zero, 1.48f, null);
            MeshRenderer planetRenderer = planetSphere.GetComponent<MeshRenderer>();

            GameObject cloudsSphere = CreateNoColliderSphere("LopMayHanhTrinh", tiltPivot.transform, Vector3.zero, 1.52f, earthCloudsMat);
            MeshRenderer cloudsRenderer = cloudsSphere.GetComponent<MeshRenderer>();
            cloudsSphere.SetActive(false);

            var ringObj = new GameObject("VanhDaiHanhTrinh", typeof(MeshFilter), typeof(MeshRenderer));
            ringObj.transform.SetParent(tiltPivot.transform, false);
            ringObj.GetComponent<MeshFilter>().sharedMesh = saturnRingMesh;
            MeshRenderer ringRenderer = ringObj.GetComponent<MeshRenderer>();
            ringRenderer.sharedMaterial = saturnRingMat;
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;
            ringRenderer.lightProbeUsage = LightProbeUsage.Off;
            ringRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ringObj.SetActive(false);

            // 4. Pooled Companion Moons (4 lightweight shared spheres + elliptical orbit guide, disabled at rest)
            var moonsRoot = new GameObject("CumVeTinhHanhTrinh");
            moonsRoot.transform.SetParent(journeyRoot.transform, false);
            var moonPool = new MeshRenderer[4];
            for (int i = 0; i < moonPool.Length; i++)
            {
                GameObject moonObj = CreateNoColliderSphere($"VeTinhMau_{i}", moonsRoot.transform, Vector3.zero, 0.28f, null);
                moonObj.SetActive(false);
                moonPool[i] = moonObj.GetComponent<MeshRenderer>();
            }

            var moonOrbitLineObj = new GameObject("QuyDaoElipMatTrang");
            moonOrbitLineObj.transform.SetParent(moonsRoot.transform, false);
            LineRenderer moonOrbitLine = moonOrbitLineObj.AddComponent<LineRenderer>();
            moonOrbitLine.useWorldSpace = false;
            moonOrbitLine.loop = true;
            moonOrbitLine.startWidth = 0.012f;
            moonOrbitLine.endWidth = 0.012f;
            moonOrbitLine.numCornerVertices = 0;
            moonOrbitLine.numCapVertices = 0;
            Material orbitPathMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ORBITAL/Materials/SolarSystem/Mat_OrbitPath.mat");
            if (orbitPathMat != null)
            {
                moonOrbitLine.sharedMaterial = orbitPathMat;
            }
            moonOrbitLine.shadowCastingMode = ShadowCastingMode.Off;
            moonOrbitLine.receiveShadows = false;
            moonOrbitLine.lightProbeUsage = LightProbeUsage.Off;
            moonOrbitLine.reflectionProbeUsage = ReflectionProbeUsage.Off;
            moonOrbitLineObj.SetActive(false);

            // 5. Pre-instantiated On-Demand Prop Slots (inactive until that destination's Science viewpoint shows them)
            var propsRoot = new GameObject("CumTauVuTruMau");
            propsRoot.transform.SetParent(journeyRoot.transform, false);
            var propSlotsList = new List<OrbitalJourneyPropSlot>();
            var addedPropIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < journeyCatalog.Count; i++)
            {
                OrbitalJourneyDestination dest = journeyCatalog.Destinations[i];
                if (dest == null || dest.OptionalPropPrefab == null || string.IsNullOrEmpty(dest.PropId))
                {
                    continue;
                }

                if (!addedPropIds.Add(dest.PropId))
                {
                    continue;
                }

                GameObject slotRoot = new GameObject(GetVietnamesePropSlotName(dest.PropId));
                slotRoot.transform.SetParent(propsRoot.transform, false);

                GameObject propInstance = (GameObject)PrefabUtility.InstantiatePrefab(dest.OptionalPropPrefab);
                if (propInstance == null)
                {
                    propInstance = UnityEngine.Object.Instantiate(dest.OptionalPropPrefab);
                }

                propInstance.transform.SetParent(slotRoot.transform, false);
                NormalizePropTransform(propInstance, dest.PropNormalizedSizeMeters);
                slotRoot.SetActive(false);

                var slot = new OrbitalJourneyPropSlot();
                slot.Configure(dest.PropId, slotRoot);
                propSlotsList.Add(slot);
            }

            // 6. Optional Narration & Subtle UI SFX Audio Sources (never BGM fallback)
            var audioRoot = new GameObject("AmThanhHanhTrinh");
            audioRoot.transform.SetParent(journeyRoot.transform, false);

            var narrationObj = new GameObject("AmThanhThuyetMinh", typeof(AudioSource));
            narrationObj.transform.SetParent(audioRoot.transform, false);
            AudioSource narrationAudio = narrationObj.GetComponent<AudioSource>();
            narrationAudio.playOnAwake = false;
            narrationAudio.loop = false;
            narrationAudio.spatialBlend = 0f;
            narrationAudio.clip = null;

            var sfxObj = new GameObject("AmThanhGiaoDien", typeof(AudioSource));
            sfxObj.transform.SetParent(audioRoot.transform, false);
            AudioSource sfxAudio = sfxObj.GetComponent<AudioSource>();
            sfxAudio.playOnAwake = false;
            sfxAudio.loop = false;
            sfxAudio.spatialBlend = 0f;
            sfxAudio.volume = 0.35f;

            // 7. World Space Journey HUD Canvas
            OrbitalJourneyHUD journeyHud = BuildJourneyHudCanvas(journeyRoot.transform, viFont);

            // 8. Attach & wire OrbitalJourneyController on existing always-active OrbitalInputSystem
            OrbitalJourneyController journeyController = inputRouter.GetComponent<OrbitalJourneyController>();
            if (journeyController == null)
            {
                journeyController = inputRouter.gameObject.AddComponent<OrbitalJourneyController>();
            }

            Transform playerRigTransform = (GameObject.Find("CumNguoiChoi") ?? GameObject.Find("PlayerRig"))?.transform;

            journeyController.Configure(
                journeyCatalog,
                hubController,
                menuBridge,
                inputRouter,
                gazeCoordinator,
                gazeDetector,
                journeyRoot,
                dioramaRoot.transform,
                tiltPivot.transform,
                planetSphere.transform,
                planetRenderer,
                cloudsRenderer,
                ringRenderer,
                journeyHud,
                transitionCtrl,
                moonPool,
                propSlotsList.ToArray(),
                narrationAudio,
                sfxAudio,
                transitionClip,
                playerRigTransform);
            journeyController.ConfigureMoonOrbitPathLine(moonOrbitLine);

            ORBITAL.SolarSystem.OrbitalEarthSurfaceController surfaceController =
                inputRouter.gameObject.GetComponent<ORBITAL.SolarSystem.OrbitalEarthSurfaceController>();
            if (surfaceController != null)
            {
                surfaceController.ConfigureJourneyBindings(journeyController, journeyHud);
                EditorUtility.SetDirty(surfaceController);
            }

            // Journey starts hidden cleanly when VR Menu boots
            journeyRoot.SetActive(false);

            EditorUtility.SetDirty(journeyController);
            EditorUtility.SetDirty(transitionCtrl);
            EditorUtility.SetDirty(journeyHud);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static OrbitalJourneyHUD BuildJourneyHudCanvas(Transform parent, TMP_FontAsset font)
        {
            var canvasObj = new GameObject(
                "BangDieuKhienHanhTrinh",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster),
                typeof(OrbitalJourneyHUD));
            canvasObj.transform.SetParent(parent, false);

            Vector3 hudPos = ExpectedEyePosition + new Vector3(0f, -0.78f, 2.88f);
            canvasObj.transform.position = hudPos;
            canvasObj.transform.rotation = Quaternion.LookRotation(hudPos - ExpectedEyePosition, Vector3.up);
            canvasObj.transform.localScale = Vector3.one * 0.00156f;
            canvasObj.layer = 5;

            var rt = canvasObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1180f, 548f);

            var canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 16;

            // Card container
            var cardObj = new GameObject("TheHanhTrinh", typeof(RectTransform), typeof(Image), typeof(BoxCollider));
            cardObj.transform.SetParent(canvasObj.transform, false);
            cardObj.layer = 5;

            var cardRt = cardObj.GetComponent<RectTransform>();
            cardRt.anchorMin = Vector2.zero;
            cardRt.anchorMax = Vector2.one;
            cardRt.offsetMin = Vector2.zero;
            cardRt.offsetMax = Vector2.zero;
            cardObj.GetComponent<Image>().color = new Color(0.032f, 0.052f, 0.115f, 0.96f);

            var cardCollider = cardObj.GetComponent<BoxCollider>();
            cardCollider.center = new Vector3(0f, 0f, 4f);
            cardCollider.size = new Vector3(1180f, 548f, 4f);

            // Top Accent Bar
            var accentObj = new GameObject("HeaderAccentBar", typeof(RectTransform), typeof(Image));
            accentObj.transform.SetParent(cardObj.transform, false);
            accentObj.layer = 5;
            var accentRt = accentObj.GetComponent<RectTransform>();
            accentRt.anchoredPosition = new Vector2(0f, 268f);
            accentRt.sizeDelta = new Vector2(1180f, 10f);
            Image accentBar = accentObj.GetComponent<Image>();
            accentBar.color = new Color(0.28f, 0.68f, 0.98f, 1f);

            // Header Title + Counter + Optional Audio Toggle
            TMP_Text destTitleText = CreateTmpText(
                "DestinationTitleText",
                cardObj.transform,
                font,
                new Vector2(-248f, 224f),
                new Vector2(604f, 46f),
                32f,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Left,
                "Hành trình tới Trái Đất");

            TMP_Text vpCounterText = CreateTmpText(
                "ViewpointCounterText",
                cardObj.transform,
                font,
                new Vector2(212f, 224f),
                new Vector2(316f, 44f),
                18.5f,
                FontStyles.Bold,
                new Color(0.68f, 0.86f, 1.0f, 1f),
                TextAlignmentOptions.Right,
                "Hành tinh 3/8 • Góc nhìn 1/3");

            OrbitalGazeActionButton btnAudioToggle = CreateGazeActionButton(
                "BtnAudioToggle",
                cardObj.transform,
                font,
                new Vector3(470f, 224f, -10f),
                new Vector2(174f, 46f),
                "Phụ đề bật",
                18f,
                new Color(0.16f, 0.24f, 0.36f, 0.96f),
                new Color(0.24f, 0.42f, 0.62f, 1f),
                new Color(0.16f, 0.54f, 0.44f, 1f));

            OrbitalGazeActionButton btnEarthSurfaceMode = CreateGazeActionButton(
                "NutCheDoNgayDem",
                cardObj.transform,
                font,
                new Vector3(-12f, 224f, -10f),
                new Vector2(212f, 46f),
                "BAN NGÀY (Daymap)",
                16.5f,
                new Color(0.10f, 0.36f, 0.64f, 0.98f),
                new Color(0.18f, 0.56f, 0.86f, 1f),
                new Color(0.62f, 0.38f, 0.08f, 0.99f));
            btnEarthSurfaceMode.gameObject.SetActive(false);

            // 3 Topic Tab Buttons
            Color tabIdle = new Color(0.10f, 0.20f, 0.35f, 0.96f);
            Color tabHover = new Color(0.18f, 0.42f, 0.68f, 1f);
            Color tabSelected = new Color(0.10f, 0.56f, 0.68f, 1f);

            OrbitalGazeActionButton btnTopicOverview = CreateGazeActionButton(
                "BtnTopicOverview",
                cardObj.transform,
                font,
                new Vector3(-374f, 162f, -10f),
                new Vector2(358f, 52f),
                "1. TOÀN CẢNH",
                21f,
                tabIdle,
                tabHover,
                tabSelected);

            OrbitalGazeActionButton btnTopicFeature = CreateGazeActionButton(
                "BtnTopicFeature",
                cardObj.transform,
                font,
                new Vector3(0f, 162f, -10f),
                new Vector2(358f, 52f),
                "2. ĐẶC ĐIỂM NỔI BẬT",
                21f,
                tabIdle,
                tabHover,
                tabSelected);

            OrbitalGazeActionButton btnTopicScience = CreateGazeActionButton(
                "BtnTopicScience",
                cardObj.transform,
                font,
                new Vector3(374f, 162f, -10f),
                new Vector2(358f, 52f),
                "3. KHÁM PHÁ KHOA HỌC",
                21f,
                tabIdle,
                tabHover,
                tabSelected);

            // Narrative Content Card
            TMP_Text vpHeadingText = CreateTmpText(
                "ViewpointHeadingText",
                cardObj.transform,
                font,
                new Vector2(0f, 106f),
                new Vector2(1104f, 42f),
                22f,
                FontStyles.Bold,
                new Color(1.0f, 0.88f, 0.48f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            TMP_Text summaryText = CreateTmpText(
                "NarrationSummaryText",
                cardObj.transform,
                font,
                new Vector2(0f, 34f),
                new Vector2(1104f, 92f),
                21f,
                FontStyles.Normal,
                new Color(0.95f, 0.97f, 1f, 1f),
                TextAlignmentOptions.TopLeft,
                string.Empty);
            summaryText.lineSpacing = 3.5f;

            TMP_Text propBadgeText = CreateTmpText(
                "PropBadgeText",
                cardObj.transform,
                font,
                new Vector2(0f, -26f),
                new Vector2(1104f, 32f),
                18f,
                FontStyles.Italic,
                new Color(0.58f, 0.92f, 0.86f, 1f),
                TextAlignmentOptions.Left,
                string.Empty);

            // Subtitle Panel
            var subtitleBg = new GameObject("SubtitlePanel", typeof(RectTransform), typeof(Image));
            subtitleBg.transform.SetParent(cardObj.transform, false);
            subtitleBg.layer = 5;
            var subBgRt = subtitleBg.GetComponent<RectTransform>();
            subBgRt.anchoredPosition = new Vector2(0f, -84f);
            subBgRt.sizeDelta = new Vector2(1104f, 68f);
            subtitleBg.GetComponent<Image>().color = new Color(0.015f, 0.025f, 0.06f, 0.92f);

            TMP_Text subtitleText = CreateTmpText(
                "SubtitleText",
                subtitleBg.transform,
                font,
                Vector2.zero,
                new Vector2(1072f, 58f),
                20.5f,
                FontStyles.Normal,
                new Color(0.98f, 0.94f, 0.72f, 1f),
                TextAlignmentOptions.MidlineLeft,
                string.Empty);

            // Bottom Navigation Row (y = -168)
            Color navIdle = new Color(0.11f, 0.28f, 0.48f, 0.98f);
            Color navHover = new Color(0.18f, 0.48f, 0.78f, 1f);

            OrbitalGazeActionButton btnPrevPlanet = CreateGazeActionButton(
                "BtnPrevPlanet",
                cardObj.transform,
                font,
                new Vector3(-448f, -168f, -10f),
                new Vector2(204f, 58f),
                "< HÀNH TINH TRƯỚC",
                18f,
                navIdle,
                navHover,
                navHover);

            OrbitalGazeActionButton btnPrevViewpoint = CreateGazeActionButton(
                "BtnPrevViewpoint",
                cardObj.transform,
                font,
                new Vector3(-232f, -168f, -10f),
                new Vector2(204f, 58f),
                "< GÓC NHÌN TRƯỚC",
                18f,
                navIdle,
                navHover,
                navHover);

            OrbitalGazeActionButton btnNextViewpoint = CreateGazeActionButton(
                "BtnNextViewpoint",
                cardObj.transform,
                font,
                new Vector3(-16f, -168f, -10f),
                new Vector2(204f, 58f),
                "GÓC NHÌN TIẾP >",
                18f,
                navIdle,
                navHover,
                navHover);

            OrbitalGazeActionButton btnNextPlanet = CreateGazeActionButton(
                "BtnNextPlanet",
                cardObj.transform,
                font,
                new Vector3(200f, -168f, -10f),
                new Vector2(204f, 58f),
                "HÀNH TINH TIẾP >",
                18f,
                navIdle,
                navHover,
                navHover);

            OrbitalGazeActionButton btnReturnHub = CreateGazeActionButton(
                "BtnReturnHub",
                cardObj.transform,
                font,
                new Vector3(436f, -168f, -10f),
                new Vector2(244f, 58f),
                "QUAY LẠI HỆ MẶT TRỜI",
                18.5f,
                new Color(0.68f, 0.22f, 0.24f, 0.99f),
                new Color(0.86f, 0.30f, 0.32f, 1f),
                new Color(0.86f, 0.30f, 0.32f, 1f));

            TMP_Text controlsHintText = CreateTmpText(
                "ControlsHintText",
                cardObj.transform,
                font,
                new Vector2(0f, -234f),
                new Vector2(1100f, 34f),
                17.5f,
                FontStyles.Normal,
                new Color(0.72f, 0.84f, 0.96f, 1f),
                TextAlignmentOptions.Center,
                "Giữ ánh nhìn hoặc nhấn A / E trên nút • Nhấn B / Back để về Hệ Mặt Trời");

            OrbitalJourneyHUD hud = canvasObj.GetComponent<OrbitalJourneyHUD>();
            hud.ConfigureReferences(
                cardObj,
                accentBar,
                destTitleText,
                vpCounterText,
                vpHeadingText,
                summaryText,
                subtitleText,
                propBadgeText,
                controlsHintText,
                btnTopicOverview,
                btnTopicFeature,
                btnTopicScience,
                btnPrevPlanet,
                btnPrevViewpoint,
                btnNextViewpoint,
                btnNextPlanet,
                btnReturnHub,
                btnAudioToggle);
            hud.ConfigureSurfaceModeControl(btnEarthSurfaceMode);

            return hud;
        }

        private static void ConfigureDestinationSpec(
            OrbitalJourneyDestination dest,
            OrbitalPlanetDefinition planetDef,
            Material venusSurfaceMat,
            Dictionary<string, Material> moonMats,
            GameObject issPrefab,
            GameObject marsRoverPrefab,
            GameObject cassiniPrefab,
            GameObject voyagerPrefab)
        {
            string id = planetDef.PlanetId;
            switch (id)
            {
                case "mercury":
                {
                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "mercury_overview",
                        "Hành tinh đất đá gần Mặt Trời nhất",
                        "Sao Thủy có đường kính trung bình 4.879,4 km và chuyển động trên quỹ đạo cách Mặt Trời 57,91 triệu km, hoàn thành một vòng quay chỉ trong 88 ngày Trái Đất.",
                        new[]
                        {
                            "Chào mừng bạn đến với Sao Thủy — hành tinh nhỏ nhất và gần Mặt Trời nhất trong Hệ Mặt Trời.",
                            "Bề mặt đá xám của Sao Thủy chi chít hố va chạm thiên thạch tương tự Mặt Trăng của chúng ta."
                        },
                        new Vector3(0f, 0.44f, 3.30f),
                        new Vector3(0f, 165f, 0f),
                        scale: 1.0f);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "mercury_feature",
                        "Biên độ nhiệt cực đoan và lõi sắt khổng lồ",
                        "Do bầu khí quyển ngoại tầng cực mỏng không giữ được nhiệt, nhiệt độ bề mặt Sao Thủy vọt lên ~427°C vào ban ngày và tụt xuống -173°C vào ban đêm.",
                        new[]
                        {
                            "Không khí quá loãng khiến nhiệt độ giữa ngày và đêm trên Sao Thủy chênh lệch tới 600°C.",
                            "Bên dưới lớp vỏ đá, lõi sắt khổng lồ chiếm phần lớn bán kính hành tinh và tạo từ trường yếu."
                        },
                        new Vector3(0f, 0.40f, 2.75f),
                        new Vector3(8f, 255f, 4f),
                        scale: 1.08f);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "mercury_science",
                        "Một ngày Mặt Trời dài gấp đôi một năm",
                        "Nhờ cộng hưởng tự quay 3:2, một ngày Mặt Trời trên Sao Thủy kéo dài tới 176 ngày Trái Đất. Tại các hố sâu vùng cực không bao giờ đón nắng, radar vẫn phát hiện băng nước.",
                        new[]
                        {
                            "Từ bình minh này đến bình minh tiếp theo trên Sao Thủy kéo dài bằng hai năm quay quanh Mặt Trời.",
                            "Các tàu thăm dò Mariner 10 và MESSENGER đã lập bản đồ toàn diện bề mặt đầy sẹo va chạm này."
                        },
                        new Vector3(0f, 0.42f, 3.05f),
                        new Vector3(-12f, 45f, 0f),
                        scale: 1.04f);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Thủy",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.46f);
                    break;
                }

                case "venus":
                {
                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "venus_overview",
                        "Lớp mây axit sunfuric dày đặc",
                        "Sao Kim thường được ví là 'chị em song sinh' về kích thước với Trái Đất (12.103,6 km), nhưng bị bao phủ hoàn toàn bởi lớp mây dày phản xạ ánh sáng cực mạnh.",
                        new[]
                        {
                            "Bạn đang quan sát Sao Kim — thiên thể sáng rực rỡ nhất trên bầu trời đêm sau Mặt Trăng.",
                            "Bầu khí quyển dày đặc chủ yếu gồm khí CO2 cùng tầng mây axit sunfuric che kín mặt đất."
                        },
                        new Vector3(0f, 0.44f, 3.30f),
                        new Vector3(0f, 150f, 0f),
                        scale: 1.0f);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "venus_feature",
                        "Hiệu ứng nhà kính và chiều quay nghịch",
                        "Hiệu ứng nhà kính mất kiểm soát khiến Sao Kim nóng nhất Hệ Mặt Trời (~465°C) với áp suất bề mặt lớn gấp 92 lần Trái Đất. Hành tinh này quay nghịch chiều so với đa số hành tinh.",
                        new[]
                        {
                            "Một ngày tự quay của Sao Kim dài 243 ngày Trái Đất — lâu hơn cả một năm của chính nó (224,7 ngày).",
                            "Vì quay ngược chiều, trên Sao Kim Mặt Trời mọc ở hướng Tây và lặn ở hướng Đông."
                        },
                        new Vector3(0f, 0.40f, 2.74f),
                        new Vector3(6f, 235f, 0f),
                        scale: 1.08f);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "venus_science",
                        "Địa hình núi lửa xuyên lớp mây (Dữ liệu radar)",
                        "Khi xuyên qua tầng mây bằng sóng radar như sứ mệnh NASA Magellan, ta thấy bình nguyên dung nham rộng lớn và hàng nghìn núi lửa cổ đại bao phủ bề mặt Sao Kim.",
                        new[]
                        {
                            "Ánh sáng thường không xuyên qua được tầng mây Sao Kim, nhưng sóng radar đã dựng nên bản đồ bề mặt này.",
                            "Hơn 80% bề mặt Sao Kim được hình thành bởi các đồng bằng đá bazan núi lửa rộng lớn."
                        },
                        new Vector3(0f, 0.42f, 3.00f),
                        new Vector3(4f, 110f, 0f),
                        scale: 1.05f,
                        useAltMaterial: true);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Kim",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.48f,
                        altPlanetMaterial: venusSurfaceMat);
                    break;
                }

                case "earth":
                {
                    var earthMoon = new OrbitalJourneyMoonSpec();
                    earthMoon.Configure("Mặt Trăng", moonMats["earth_moon"], new Vector3(-1.12f, 0.68f, 2.95f), 0.28f, 8f);
                    earthMoon.ConfigureEllipticalOrbit(
                        semiMajorAxisMeters: 1.58f,
                        eccentricity: 0.32f,
                        planeEulerAngles: new Vector3(-30f, 180f, -20f),
                        startAngleDegrees: 35f,
                        angularSpeedDegPerSec: 26f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "earth_overview",
                        "Hành tinh Xanh với đại dương lỏng",
                        "Trái Đất nằm ở khoảng cách 149,60 triệu km (1,00 AU) trong 'vùng ở được', nơi nhiệt độ cho phép nước tồn tại bền vững ở thể lỏng trên khoảng 70% bề mặt.",
                        new[]
                        {
                            "Đây là Trái Đất — ngôi nhà chung của nhân loại với Mặt Trăng chuyển động theo quỹ đạo elip bao quanh.",
                            "Bạn có thể chuyển đổi chế độ Ban ngày (Daymap) / Ban đêm (Nightmap) ở nút phía trên bảng."
                        },
                        new Vector3(0f, 0.44f, 3.35f),
                        new Vector3(0f, 190f, 0f),
                        scale: 1.0f,
                        cloudsVisible: true,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "earth_feature",
                        "Khí quyển giàu oxy và từ trường che chắn",
                        "Khí quyển gồm 78% nitơ, 21% oxy kết hợp cùng từ trường sinh ra từ lõi Trái Đất giúp chắn gió Mặt Trời và duy trì điều kiện sống ổn định.",
                        new[]
                        {
                            "Độ nghiêng trục 23,4° giúp Trái Đất có bốn mùa xuân, hạ, thu, đông rõ rệt mỗi chu kỳ 365,2 ngày.",
                            "Tầng khí quyển mỏng bảo vệ bề mặt khỏi phần lớn thiên thạch nhỏ và bức xạ cực tím."
                        },
                        new Vector3(0f, 0.40f, 2.74f),
                        new Vector3(8f, 275f, 0f),
                        scale: 1.08f,
                        cloudsVisible: true,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "earth_science",
                        "Mặt Trăng và Trạm Vũ trụ Quốc tế (ISS)",
                        "Mặt Trăng bay theo quỹ đạo elip quanh Trái Đất, góp phần ổn định trục quay và tạo thủy triều đại dương. Trên quỹ đạo tầm thấp (~400 km), Trạm Vũ trụ Quốc tế ISS quay mỗi ~90 phút.",
                        new[]
                        {
                            "Quan sát Mặt Trăng di chuyển trên quỹ đạo elip quanh Trái Đất và mô hình Trạm Vũ trụ Quốc tế (ISS) bên phải.",
                            "ISS là phòng thí nghiệm vi trọng lực bay quanh Trái Đất với vận tốc khoảng 7,66 km/giây."
                        },
                        new Vector3(-0.34f, 0.44f, 3.38f),
                        new Vector3(4f, 160f, 0f),
                        scale: 0.96f,
                        cloudsVisible: true,
                        moonsVisible: true,
                        propVisible: true,
                        propOffset: new Vector3(0.92f, 0.28f, 2.66f),
                        propEuler: new Vector3(14f, -38f, 10f),
                        propScale: 1.0f);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Trái Đất",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.48f,
                        cloudLayer: true,
                        propPrefab: issPrefab,
                        propKey: "iss",
                        propCaptionVi: "Trạm Vũ trụ Quốc tế (ISS)",
                        propSizeMeters: 0.78f,
                        moons: new[] { earthMoon });
                    break;
                }

                case "mars":
                {
                    var phobos = new OrbitalJourneyMoonSpec();
                    phobos.Configure("Phobos", moonMats["mars_phobos"], new Vector3(-1.12f, 0.58f, 3.00f), 0.20f, 12f);
                    var deimos = new OrbitalJourneyMoonSpec();
                    deimos.Configure("Deimos", moonMats["mars_deimos"], new Vector3(-1.02f, 0.94f, 3.06f), 0.14f, 10f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "mars_overview",
                        "Hành tinh Đỏ bên ngoài quỹ đạo Trái Đất",
                        "Sao Hỏa có đường kính 6.779 km (bằng khoảng một nửa Trái Đất), nổi bật với sắc đỏ cam đặc trưng do lớp bụi oxit sắt phủ khắp bề mặt.",
                        new[]
                        {
                            "Chào mừng đến với Sao Hỏa — hành tinh đất đá thứ tư tính từ Mặt Trời.",
                            "Hai vệ tinh tự nhiên nhỏ bé của Sao Hỏa là Phobos và Deimos có hình dáng giống tiểu hành tinh."
                        },
                        new Vector3(0f, 0.44f, 3.35f),
                        new Vector3(0f, 175f, 0f),
                        scale: 1.0f,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "mars_feature",
                        "Olympus Mons và Valles Marineris",
                        "Sao Hỏa sở hữu Olympus Mons — ngọn núi lửa lớn nhất Hệ Mặt Trời (cao ~21,9 km) cùng hệ thống hẻm núi Valles Marineris dài hơn 4.000 km.",
                        new[]
                        {
                            "Độ dài một ngày trên Sao Hỏa khá giống Trái Đất: khoảng 24 giờ 37 phút (24,6 giờ).",
                            "Do trục nghiêng 25,2°, Sao Hỏa cũng trải qua bốn mùa cùng hai chỏm băng ở hai cực."
                        },
                        new Vector3(0f, 0.40f, 2.74f),
                        new Vector3(10f, 250f, 0f),
                        scale: 1.08f,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "mars_science",
                        "Xe tự hành tìm kiếm dấu tích nước cổ đại",
                        "Các xe tự hành thám hiểm như Curiosity và Perseverance đã tìm thấy dấu tích lòng hồ, sỏi cuội dòng chảy cổ và khoáng vật sét hình thành trong môi trường ẩm ướt hàng tỷ năm trước.",
                        new[]
                        {
                            "Bên phải là mô hình xe tự hành thám hiểm bề mặt đá bụi của Sao Hỏa.",
                            "Những phát hiện địa chất giúp các nhà khoa học tìm hiểu xem Sao Hỏa từng hỗ trợ sự sống vi sinh hay không."
                        },
                        new Vector3(-0.34f, 0.44f, 3.34f),
                        new Vector3(6f, 120f, 0f),
                        scale: 0.96f,
                        moonsVisible: true,
                        propVisible: true,
                        propOffset: new Vector3(0.88f, 0.18f, 2.62f),
                        propEuler: new Vector3(10f, -34f, 0f),
                        propScale: 1.0f);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Hỏa",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.46f,
                        propPrefab: marsRoverPrefab,
                        propKey: "mars_rover",
                        propCaptionVi: "Xe tự hành thám hiểm Sao Hỏa",
                        propSizeMeters: 0.62f,
                        moons: new[] { phobos, deimos });
                    break;
                }

                case "jupiter":
                {
                    var io = new OrbitalJourneyMoonSpec();
                    io.Configure("Io", moonMats["jupiter_io"], new Vector3(-1.14f, 0.72f, 2.95f), 0.22f, 10f);
                    var europa = new OrbitalJourneyMoonSpec();
                    europa.Configure("Europa", moonMats["jupiter_europa"], new Vector3(1.12f, 0.68f, 2.98f), 0.20f, 9f);
                    var ganymede = new OrbitalJourneyMoonSpec();
                    ganymede.Configure("Ganymede", moonMats["jupiter_ganymede"], new Vector3(1.26f, 0.24f, 3.16f), 0.26f, 8f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "jupiter_overview",
                        "Hành tinh khí khổng lồ lớn nhất",
                        "Sao Mộc lớn gấp hơn 11 lần đường kính Trái Đất (139.820 km), cấu tạo chủ yếu từ hydro và heli và tự quay nhanh nhất Hệ Mặt Trời (chỉ 9,9 giờ mỗi vòng).",
                        new[]
                        {
                            "Bạn đang tiếp cận Sao Mộc — gã khổng lồ khí chiếm phần lớn tổng khối lượng các hành tinh.",
                            "Tốc độ tự quay nhanh kéo dãn các tầng mây amoniac thành những dải màu sọc đặc trưng."
                        },
                        new Vector3(0f, 0.45f, 3.45f),
                        new Vector3(0f, 180f, 0f),
                        scale: 1.0f,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "jupiter_feature",
                        "Vết Đỏ Lớn — Cơn bão khổng lồ hàng thế kỷ",
                        "Nổi bật trên bán cầu nam là Vết Đỏ Lớn — siêu bão xoáy nghịch khổng lồ rộng hơn cả Trái Đất, đã tồn tại dai dẳng suốt nhiều thế kỷ quan sát.",
                        new[]
                        {
                            "Quan sát kỹ các dải mây cuộn xoáy quanh Vết Đỏ Lớn ở bán cầu nam Sao Mộc.",
                            "Khí quyển Sao Mộc không có bề mặt đất đá rắn bên dưới để làm bão tan nhanh."
                        },
                        new Vector3(0f, 0.42f, 2.86f),
                        new Vector3(4f, 225f, 0f),
                        scale: 1.06f,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "jupiter_science",
                        "Các vệ tinh Galileo: Io, Europa và Ganymede",
                        "Bốn vệ tinh lớn được Galileo quan sát năm 1610 gồm Io (hoạt động núi lửa mạnh nhất Hệ Mặt Trời), Europa (đại dương ngầm dưới lớp vỏ băng) và Ganymede (vệ tinh lớn nhất Hệ Mặt Trời).",
                        new[]
                        {
                            "Bên trái là Io đầy núi lửa, còn bên phải là Europa băng giá và Ganymede khổng lồ.",
                            "Đại dương nước mặn dưới vỏ băng Europa là một trong những mục tiêu hàng đầu tìm kiếm môi trường sống."
                        },
                        new Vector3(0f, 0.45f, 3.55f),
                        new Vector3(0f, 145f, 0f),
                        scale: 0.96f,
                        moonsVisible: true);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Mộc",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.56f,
                        moons: new[] { io, europa, ganymede });
                    break;
                }

                case "saturn":
                {
                    var titan = new OrbitalJourneyMoonSpec();
                    titan.Configure("Titan", moonMats["saturn_titan"], new Vector3(-1.26f, 0.56f, 3.30f), 0.24f, 9f);
                    var enceladus = new OrbitalJourneyMoonSpec();
                    enceladus.Configure("Enceladus", moonMats["saturn_enceladus"], new Vector3(-1.12f, 1.12f, 3.20f), 0.16f, 11f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "saturn_overview",
                        "Biểu tượng với hệ vành đai rực rỡ nhất",
                        "Sao Thổ cách Mặt Trời 1,43 tỷ km (~9,58 AU), nổi bật với hệ thống vành đai phẳng khổng lồ trải rộng hàng trăm nghìn km nhưng chỉ dày vài chục mét.",
                        new[]
                        {
                            "Chào mừng đến với Sao Thổ — viên ngọc của Hệ Mặt Trời với hệ vành đai huyền thoại.",
                            "Trục nghiêng 26,7° giúp chúng ta chiêm ngưỡng rõ cấu trúc các vòng đai từ góc nhìn quỹ đạo."
                        },
                        new Vector3(0f, 0.46f, 3.85f),
                        new Vector3(0f, 180f, 0f),
                        scale: 1.0f,
                        ringsVisible: true,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "saturn_feature",
                        "Vành đai băng nước và khối lượng riêng kỳ lạ",
                        "Hệ vành đai Sao Thổ cấu tạo từ hàng tỷ mảnh băng nước và đá có kích thước từ hạt bụi đến tảng đá lớn. Sao Thổ cũng là hành tinh duy nhất có khối lượng riêng trung bình nhỏ hơn nước (~0,687 g/cm³).",
                        new[]
                        {
                            "Khoảng tối nổi bật giữa các vành đai chính là rãnh Cassini rộng khoảng 4.800 km.",
                            "Dù đường kính lớn thứ hai Hệ Mặt Trời (116.460 km), một ngày Sao Thổ chỉ dài khoảng 10,7 giờ."
                        },
                        new Vector3(0f, 0.42f, 3.30f),
                        new Vector3(0f, 245f, 0f),
                        scale: 1.04f,
                        ringsVisible: true,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "saturn_science",
                        "Tàu Cassini-Huygens, Titan và Enceladus",
                        "Sứ mệnh Cassini-Huygens hoạt động quanh Sao Thổ suốt 13 năm, ghi nhận các mạch phun băng nước từ Enceladus và những hồ metan-etan lỏng trên vệ tinh Titan.",
                        new[]
                        {
                            "Quan sát bên phải là mô hình tàu thám hiểm NASA Cassini-Huygens cùng Titan và Enceladus.",
                            "Titan là vệ tinh duy nhất có bầu khí quyển nitơ dày đặc và chu trình mưa lỏng trên bề mặt."
                        },
                        new Vector3(-0.34f, 0.46f, 3.65f),
                        new Vector3(0f, 155f, 0f),
                        scale: 0.94f,
                        ringsVisible: true,
                        moonsVisible: true,
                        propVisible: true,
                        propOffset: new Vector3(1.02f, 0.28f, 2.74f),
                        propEuler: new Vector3(12f, -34f, 6f),
                        propScale: 1.0f);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Thổ",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.18f,
                        ringDiameter: 2.18f,
                        propPrefab: cassiniPrefab,
                        propKey: "cassini",
                        propCaptionVi: "Tàu thăm dò NASA Cassini-Huygens",
                        propSizeMeters: 0.76f,
                        moons: new[] { titan, enceladus });
                    break;
                }

                case "uranus":
                {
                    var titania = new OrbitalJourneyMoonSpec();
                    titania.Configure("Titania", moonMats["uranus_titania"], new Vector3(-1.08f, 0.68f, 3.02f), 0.22f, 9f);
                    var miranda = new OrbitalJourneyMoonSpec();
                    miranda.Configure("Miranda", moonMats["uranus_miranda"], new Vector3(1.06f, 0.56f, 3.05f), 0.16f, 11f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "uranus_overview",
                        "Hành tinh băng khổng lồ xanh ngọc lam",
                        "Sao Thiên Vương nằm cách Mặt Trời 2,87 tỷ km (~19,2 AU). Khí metan (CH4) trong khí quyển hấp thụ ánh sáng đỏ và phản xạ sắc xanh ngọc lam dịu mắt.",
                        new[]
                        {
                            "Chào mừng đến với Sao Thiên Vương — hành tinh băng khổng lồ thứ bảy trong Hệ Mặt Trời.",
                            "Phần lớn khối lượng bên trong gồm chất lỏng đặc nóng giàu nước, amoniac và metan trên lõi đá."
                        },
                        new Vector3(0f, 0.44f, 3.35f),
                        new Vector3(0f, 170f, 0f),
                        scale: 1.0f,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "uranus_feature",
                        "Trục quay nghiêng 97,8 độ kỳ lạ",
                        "Khác với mọi hành tinh khác, trục tự quay của Sao Thiên Vương nghiêng tới 97,8°, khiến nó trông như đang 'lăn ngang' trên mặt phẳng quỹ đạo và có mùa cực dài 42 năm.",
                        new[]
                        {
                            "Một năm trên Sao Thiên Vương kéo dài 84 năm Trái Đất, nên mỗi vùng cực đón nắng liên tục 42 năm rồi chìm trong bóng tối 42 năm.",
                            "Các nhà khoa học giả thuyết góc nghiêng cực đoan này bắt nguồn từ vụ va chạm khổng lồ thời kỳ sơ khai."
                        },
                        new Vector3(0f, 0.40f, 2.75f),
                        new Vector3(10f, 260f, 0f),
                        scale: 1.08f,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "uranus_science",
                        "Hệ vệ tinh Titania và Miranda độc đáo",
                        "Voyager 2 bay qua Sao Thiên Vương năm 1986 phát hiện hệ vệ tinh mang tên nhân vật Shakespeare, trong đó Miranda có vách đá dựng đứng Verona Rupes cao tới ~20 km.",
                        new[]
                        {
                            "Bên trái là Titania (vệ tinh lớn nhất của Sao Thiên Vương) và bên phải là Miranda đầy đứt gãy.",
                            "Verona Rupes trên Miranda là vách đá cao nhất được biết đến trong toàn Hệ Mặt Trời."
                        },
                        new Vector3(0f, 0.44f, 3.32f),
                        new Vector3(0f, 95f, 0f),
                        scale: 0.98f,
                        moonsVisible: true);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Thiên Vương",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.48f,
                        moons: new[] { titania, miranda });
                    break;
                }

                case "neptune":
                default:
                {
                    var triton = new OrbitalJourneyMoonSpec();
                    triton.Configure("Triton", moonMats["neptune_triton"], new Vector3(-1.12f, 0.68f, 2.98f), 0.24f, 9f);

                    var vp0 = MakeVp(
                        OrbitalJourneyViewpointType.Overview,
                        "neptune_overview",
                        "Hành tinh xa Mặt Trời nhất",
                        "Sao Hải Vương quay ở khoảng cách trung bình 4,50 tỷ km (~30,07 AU) và mất tới 164,8 năm Trái Đất để hoàn thành một vòng quanh Mặt Trời.",
                        new[]
                        {
                            "Chào mừng bạn tới biên giới ngoài cùng của tám hành tinh chính: Sao Hải Vương xanh thẳm.",
                            "Đây là hành tinh đầu tiên được phát hiện nhờ tính toán toán học trước khi quan sát trực tiếp qua kính thiên văn năm 1846."
                        },
                        new Vector3(0f, 0.44f, 3.35f),
                        new Vector3(0f, 180f, 0f),
                        scale: 1.0f,
                        moonsVisible: true);

                    var vp1 = MakeVp(
                        OrbitalJourneyViewpointType.HighlightFeature,
                        "neptune_feature",
                        "Những cơn gió siêu thanh mạnh nhất Hệ Mặt Trời",
                        "Nhờ nguồn nhiệt nội tại mạnh mẽ đẩy đối lưu khí quyển, Sao Hải Vương có những cơn gió vượt 2.000 km/giờ — tốc độ gió hành tinh nhanh nhất được ghi nhận.",
                        new[]
                        {
                            "Dù nhận được ánh nắng yếu gấp ~900 lần Trái Đất, bầu khí quyển Sao Hải Vương cực kỳ dữ dội.",
                            "Những dải mây băng metan trắng cao vút trôi dạt nhanh chóng trên nền khí quyển xanh đậm."
                        },
                        new Vector3(0f, 0.40f, 2.75f),
                        new Vector3(6f, 255f, 0f),
                        scale: 1.08f,
                        moonsVisible: false);

                    var vp2 = MakeVp(
                        OrbitalJourneyViewpointType.ScientificDiscovery,
                        "neptune_science",
                        "Sứ mệnh Voyager 2 và vệ tinh nghịch chiều Triton",
                        "Năm 1989, Voyager 2 trở thành tàu vũ trụ duy nhất từng bay ngang qua Sao Hải Vương, chụp lại vệ tinh Triton quay ngược chiều cùng các mạch phun khí nitơ lạnh giá.",
                        new[]
                        {
                            "Bên trái là Triton — vệ tinh lớn quay nghịch chiều có thể từng là vật thể Vành đai Kuiper bị bắt giữ.",
                            "Bên phải là mô hình tàu NASA Voyager 2 — sứ giả tiên phong khám phá các hành tinh băng khổng lồ."
                        },
                        new Vector3(-0.36f, 0.44f, 3.36f),
                        new Vector3(4f, 145f, 0f),
                        scale: 0.96f,
                        moonsVisible: true,
                        propVisible: true,
                        propOffset: new Vector3(0.90f, 0.24f, 2.66f),
                        propEuler: new Vector3(14f, -35f, 4f),
                        propScale: 1.0f);

                    dest.Configure(
                        planetDef,
                        id,
                        "Hành trình tới Sao Hải Vương",
                        vp0.SummaryVietnamese,
                        new[] { vp0, vp1, vp2 },
                        basePlanetDiameter: 1.48f,
                        propPrefab: voyagerPrefab,
                        propKey: "voyager",
                        propCaptionVi: "Tàu thám hiểm NASA Voyager 2 (1989)",
                        propSizeMeters: 0.78f,
                        moons: new[] { triton });
                    break;
                }
            }
        }

        private static OrbitalJourneyViewpoint MakeVp(
            OrbitalJourneyViewpointType type,
            string id,
            string titleVi,
            string summaryVi,
            string[] subtitlesVi,
            Vector3 planetOffset,
            Vector3 planetEuler,
            float scale = 1.0f,
            bool cloudsVisible = false,
            bool useAltMaterial = false,
            bool ringsVisible = false,
            bool moonsVisible = false,
            bool propVisible = false,
            Vector3 propOffset = default,
            Vector3 propEuler = default,
            float propScale = 1.0f)
        {
            var vp = new OrbitalJourneyViewpoint();
            vp.Configure(
                type: type,
                id: id,
                titleVi: titleVi,
                badgeVi: OrbitalJourneyViewpoint.GetDefaultBadge(type),
                summaryVi: summaryVi,
                subtitlesVi: subtitlesVi,
                planetOffset: planetOffset,
                planetEuler: planetEuler,
                scaleMultiplier: scale,
                cloudsVisible: cloudsVisible,
                useAltMaterial: useAltMaterial,
                ringsVisible: ringsVisible,
                moonsVisible: moonsVisible,
                propVisible: propVisible,
                propOffset: propOffset,
                propEuler: propEuler,
                propScale: propScale,
                subtitleSeconds: 5.5f);
            return vp;
        }

        private static OrbitalGazeActionButton CreateGazeActionButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            Vector3 anchoredPos3D,
            Vector2 size,
            string label,
            float fontSize,
            Color idleColor,
            Color hoverColor,
            Color selectedColor)
        {
            var obj = new GameObject(
                name,
                typeof(RectTransform),
                typeof(Image),
                typeof(Button),
                typeof(BoxCollider),
                typeof(OrbitalGazeActionButton));
            obj.transform.SetParent(parent, false);
            obj.layer = 0; // Default layer so Gameplay3D center-eye raycast hits cleanly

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
                new Vector2(size.x - 16f, size.y - 8f),
                fontSize,
                FontStyles.Bold,
                Color.white,
                TextAlignmentOptions.Center,
                label);

            OrbitalGazeActionButton actionButton = obj.GetComponent<OrbitalGazeActionButton>();
            actionButton.ConfigureVisuals(img, btn, labelTmp, idleColor, hoverColor, selectedColor);
            return actionButton;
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

        private static string GetVietnamesePropSlotName(string propId)
        {
            switch (propId?.ToLowerInvariant())
            {
                case "iss": return "MoHinh_TramISS";
                case "mars_rover": return "MoHinh_XeTuHanhSaoHoa";
                case "cassini": return "MoHinh_TauCassini";
                case "voyager": return "MoHinh_TauVoyager";
                default: return $"MoHinh_{propId}";
            }
        }

        private static GameObject CreateNoColliderSphere(
            string name,
            Transform parent,
            Vector3 localPos,
            float diameter,
            Material mat)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent, false);
            sphere.transform.localPosition = localPos;
            sphere.transform.localScale = Vector3.one * diameter;
            sphere.layer = 0;

            if (sphere.TryGetComponent<Collider>(out Collider col))
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            if (sphere.TryGetComponent<Renderer>(out Renderer r))
            {
                if (mat != null)
                {
                    r.sharedMaterial = mat;
                }
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            return sphere;
        }

        private static void NormalizePropTransform(GameObject propInstance, float targetSizeMeters)
        {
            Renderer[] renderers = propInstance.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                return;
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            float maxExtent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float scale = maxExtent > 0.0001f ? targetSizeMeters / maxExtent : 1f;

            propInstance.transform.localScale = Vector3.one * scale;
            propInstance.transform.localPosition = -bounds.center * scale;

            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
                renderers[i].lightProbeUsage = LightProbeUsage.Off;
                renderers[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        private static Material CreateOrUpdateLitTextureMaterial(string assetPath, string texPath, float smoothness)
        {
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                throw new InvalidOperationException($"Missing texture at {texPath}");
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                urpLit = Shader.Find("Standard");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateFadeCurtainMaterial(string assetPath)
        {
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit == null)
            {
                urpUnlit = Shader.Find("Unlit/Color");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(urpUnlit);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != urpUnlit)
            {
                mat.shader = urpUnlit;
            }

            mat.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
            mat.SetColor("_Color", new Color(0f, 0f, 0f, 1f));
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 4500;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static T LoadOrCreateAsset<T>(string assetPath) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static void EnsureDirectoryExists(string assetRelativeDir)
        {
            string fullPath = Path.GetFullPath(assetRelativeDir);
            if (!Directory.Exists(fullPath))
            {
                Directory.CreateDirectory(fullPath);
            }
        }
    }
}
