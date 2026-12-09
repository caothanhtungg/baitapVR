using System;
using System.Collections.Generic;
using System.IO;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UIImage = UnityEngine.UI.Image;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Upgrades <c>PreFlightScene.unity</c> with a live animated 3D deep-space observatory backdrop
    /// (Milky Way skybox, drifting 3D star dome, twinkling &amp; shooting-star particles, illuminated Earth
    /// with rotating cloud layer, and tilted Saturn with rings) plus cohesive frosted-glass UI cards,
    /// anti-aliased 9-slice rounded buttons, bespoke astronomical icons, and tactile focus motion.
    /// Preserves every existing GameObject name, test path, explicit navigation, and Vietnamese font contract.
    /// </summary>
    public static class OrbitalPreFlightThemeBuilder
    {
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        private const string VietnameseFontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";
        private const string UiTexturesFolder = "Assets/ORBITAL/Textures/UI";
        private const string PreFlightMaterialsFolder = "Assets/ORBITAL/Materials/PreFlight";
        private const string SolarMaterialsFolder = "Assets/ORBITAL/Materials/SolarSystem";
        private const string SolarMeshesFolder = "Assets/ORBITAL/Meshes/SolarSystem";
        private const string SolarTexturesFolder = "Assets/ORBITAL/Textures/SolarSystem";

        private static readonly Color ColGlassCard = new Color(0.035f, 0.064f, 0.138f, 0.72f);
        private static readonly Color ColSubPanelGlass = new Color(0.038f, 0.068f, 0.145f, 0.78f);
        private static readonly Color ColInnerCard = new Color(0.055f, 0.098f, 0.200f, 0.76f);
        private static readonly Color ColCyanBorder = new Color(0.220f, 0.741f, 0.973f, 0.36f);
        private static readonly Color ColSubtleBorder = new Color(0.320f, 0.620f, 0.920f, 0.24f);
        private static readonly Color ColBtnFill = new Color(0.086f, 0.153f, 0.294f, 0.88f);
        private static readonly Color ColBtnHover = new Color(0.145f, 0.259f, 0.486f, 0.96f);
        private static readonly Color ColBtnPress = new Color(0.188f, 0.337f, 0.612f, 1.00f);
        private static readonly Color ColBtnSelected = new Color(0.165f, 0.306f, 0.545f, 0.98f);
        private static readonly Color ColCtaFill = new Color(0.055f, 0.541f, 0.416f, 0.95f);
        private static readonly Color ColCtaHover = new Color(0.082f, 0.710f, 0.545f, 1.00f);
        private static readonly Color ColCtaPress = new Color(0.043f, 0.431f, 0.329f, 1.00f);
        private static readonly Color ColCtaBorder = new Color(0.369f, 0.918f, 0.831f, 0.60f);
        private static readonly Color ColTitleCyan = new Color(0.490f, 0.855f, 0.996f, 1.00f);
        private static readonly Color ColStarWhite = new Color(0.965f, 0.980f, 1.000f, 1.00f);
        private static readonly Color ColSlateMuted = new Color(0.580f, 0.655f, 0.773f, 1.00f);
        private static readonly Color ColTelemetryBg = new Color(0.055f, 0.114f, 0.235f, 0.86f);
        private static readonly Color ColIconChipBg = new Color(0.220f, 0.741f, 0.973f, 0.14f);

        private struct UiSpritesBundle
        {
            public Sprite GlassCard;
            public Sprite GlassBorder;
            public Sprite ButtonFill;
            public Sprite ButtonOutline;
            public Sprite PillFill;
            public Sprite PillOutline;
            public Sprite Vignette;
            public Sprite GlowRadial;
            public Sprite OrbitalEmblem;
            public Sprite IconHeadsetVr;
            public Sprite IconDeviceRadar;
            public Sprite IconGamepad;
            public Sprite IconGuideCompass;
            public Sprite IconCreditsStar;
            public Sprite IconLaunchOrbit;
            public Texture2D ShootingStarTex;
        }

        [MenuItem("ORBITAL/Integration/Apply PreFlight Cosmic Theme")]
        public static void ApplyCosmicThemeAndVerify()
        {
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VietnameseFontPath);
            if (viFont == null)
            {
                throw new InvalidOperationException($"Missing required Vietnamese TMP font at '{VietnameseFontPath}'.");
            }

            UiSpritesBundle sprites = GenerateAllUiSprites();
            EnsurePreFlightMaterials(
                sprites.ShootingStarTex,
                sprites.GlowRadial.texture,
                out Material starParticlesMat,
                out Material shootingStarMat,
                out Material solarGlowMat);

            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"Could not open scene '{PreFlightScenePath}'.");
            }

            BuildSpaceBackdropInScene(
                starParticlesMat,
                shootingStarMat,
                solarGlowMat,
                out Transform camTf,
                out Transform starDomeTf,
                out Transform earthTf,
                out Transform earthCloudsTf,
                out Transform saturnGroupTf,
                out Transform saturnBodyTf);

            StylePreFlightCanvas(
                viFont,
                sprites,
                camTf,
                starDomeTf,
                earthTf,
                earthCloudsTf,
                saturnGroupTf,
                saturnBodyTf);

            EnsureVietnameseFontAcrossScene(viFont);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            string previewDir = @"C:\Users\admin\.gemini\antigravity\brain\ae48bf04-d921-4227-96a3-945c48332415\scratch\preflight_theme_previews";
            CaptureThemePreviews(previewDir);
            Debug.Log($"[ORBITAL_PREFLIGHT_THEME] Applied cosmic space theme cleanly and saved previews to '{previewDir}'.");
        }

        public static void CaptureThemePreviews(string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            var canvas = (GameObject.Find("GiaoDienChuanBi") ?? GameObject.Find("PreFlightCanvas"))?.GetComponent<Canvas>();
            var safeTf = (GameObject.Find("GiaoDienChuanBi/VungAnToan") ?? GameObject.Find("PreFlightCanvas/SafeAreaContainer"))?.transform;
            var cam = (GameObject.Find("CameraManHinhCho") ?? GameObject.Find("PreFlightCamera"))?.GetComponent<Camera>();
            var ui = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>(FindObjectsInactive.Include);
            if (canvas == null || safeTf == null || cam == null || ui == null)
            {
                return;
            }

            ParticleSystem[] particleSystems = UnityEngine.Object.FindObjectsByType<ParticleSystem>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < particleSystems.Length; i++)
            {
                particleSystems[i].Simulate(2.5f, true, true);
            }

            const int W = 1280;
            const int H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;

            var starDomeRenderer = (GameObject.Find("NenVuTru3D/VomBauTroiSao") ?? GameObject.Find("PreFlightSpaceBackdrop/StarfieldDome"))?.GetComponent<MeshRenderer>();
            Material origStarDomeMat = starDomeRenderer != null ? starDomeRenderer.sharedMaterial : null;
            Material tempStarDomeMat = origStarDomeMat != null ? new Material(origStarDomeMat) { renderQueue = 2500 } : null;
            if (starDomeRenderer != null && tempStarDomeMat != null)
            {
                starDomeRenderer.sharedMaterial = tempStarDomeMat;
            }

            RenderMode oldMode = canvas.renderMode;
            Camera oldWorldCam = canvas.worldCamera;
            float oldPlaneDist = canvas.planeDistance;

            cam.targetTexture = rt;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1.5f;

            ui.OpenDeviceCheck();
            ui.OpenControlSettings();

            string[] panels = { "HomePanel", "ViewerSetupPanel", "DeviceCheckPanel", "UserGuidePanel", "CreditsPanel" };
            foreach (string target in panels)
            {
                foreach (Transform child in safeTf)
                {
                    child.gameObject.SetActive(child.name == target);
                }

                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply(false);
                File.WriteAllBytes(Path.Combine(outputDirectory, $"Preview_{target}.png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }

            RenderTexture.active = prevActive;
            cam.targetTexture = null;
            canvas.renderMode = oldMode;
            canvas.worldCamera = oldWorldCam;
            canvas.planeDistance = oldPlaneDist;
            if (starDomeRenderer != null)
            {
                starDomeRenderer.sharedMaterial = origStarDomeMat;
            }
            if (tempStarDomeMat != null)
            {
                UnityEngine.Object.DestroyImmediate(tempStarDomeMat);
            }
            UnityEngine.Object.DestroyImmediate(rt);
            EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
        }

        private static UiSpritesBundle GenerateAllUiSprites()
        {
            Directory.CreateDirectory(UiTexturesFolder);

            var bundle = new UiSpritesBundle
            {
                GlassCard = CreateRoundedRectSprite("ui_glass_card.png", 128, 128, 26f, new Vector4(34, 34, 34, 34), outlineOnly: false, borderPx: 0f, topHighlight: true),
                GlassBorder = CreateRoundedRectSprite("ui_glass_border.png", 128, 128, 26f, new Vector4(34, 34, 34, 34), outlineOnly: true, borderPx: 2.0f, topHighlight: false),
                ButtonFill = CreateRoundedRectSprite("ui_button_fill.png", 96, 96, 18f, new Vector4(24, 24, 24, 24), outlineOnly: false, borderPx: 0f, topHighlight: true),
                ButtonOutline = CreateRoundedRectSprite("ui_button_outline.png", 96, 96, 18f, new Vector4(24, 24, 24, 24), outlineOnly: true, borderPx: 1.6f, topHighlight: false),
                PillFill = CreateRoundedRectSprite("ui_pill_fill.png", 64, 64, 30f, new Vector4(30, 30, 30, 30), outlineOnly: false, borderPx: 0f, topHighlight: false),
                PillOutline = CreateRoundedRectSprite("ui_pill_outline.png", 64, 64, 30f, new Vector4(30, 30, 30, 30), outlineOnly: true, borderPx: 1.5f, topHighlight: false),
                Vignette = CreateVignetteSprite("ui_vignette.png", 256, 256),
                GlowRadial = CreateRadialGlowSprite("ui_glow_radial.png", 128, 128),
                OrbitalEmblem = CreateOrbitalEmblemSprite("ui_orbital_emblem.png", 256),
                IconHeadsetVr = CreateIconSprite("icon_headset_vr.png", 96, DrawHeadsetIcon),
                IconDeviceRadar = CreateIconSprite("icon_device_radar.png", 96, DrawRadarIcon),
                IconGamepad = CreateIconSprite("icon_gamepad.png", 96, DrawGamepadIcon),
                IconGuideCompass = CreateIconSprite("icon_guide_compass.png", 96, DrawCompassIcon),
                IconCreditsStar = CreateIconSprite("icon_credits_star.png", 96, DrawCreditsStarIcon),
                IconLaunchOrbit = CreateIconSprite("icon_launch_orbit.png", 96, DrawLaunchIcon),
                ShootingStarTex = CreateShootingStarTexture("tex_shooting_star.png", 128, 32)
            };

            AssetDatabase.Refresh();
            return bundle;
        }

        private static void EnsurePreFlightMaterials(
            Texture2D shootingStarTex,
            Texture2D radialGlowTex,
            out Material starParticlesMat,
            out Material shootingStarMat,
            out Material solarGlowMat)
        {
            Directory.CreateDirectory(PreFlightMaterialsFolder);
            Texture2D starDot = AssetDatabase.LoadAssetAtPath<Texture2D>($"{SolarTexturesFolder}/tex_star_dot.png");
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");

            starParticlesMat = LoadOrCreateMaterial($"{PreFlightMaterialsFolder}/Mat_PreFlightStarParticles.mat", particleShader);
            ConfigureAdditiveParticleMaterial(starParticlesMat, starDot != null ? starDot : radialGlowTex, new Color(1f, 1f, 1f, 1f));

            shootingStarMat = LoadOrCreateMaterial($"{PreFlightMaterialsFolder}/Mat_PreFlightShootingStar.mat", particleShader);
            ConfigureAdditiveParticleMaterial(shootingStarMat, shootingStarTex, new Color(0.85f, 0.96f, 1f, 1f));

            solarGlowMat = LoadOrCreateMaterial($"{PreFlightMaterialsFolder}/Mat_PreFlightSolarGlow.mat", unlitShader);
            ConfigureAdditiveUnlitMaterial(solarGlowMat, radialGlowTex, new Color(0.28f, 0.72f, 1.00f, 0.34f));
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            return mat;
        }

        private static void ConfigureAdditiveParticleMaterial(Material mat, Texture2D tex, Color baseColor)
        {
            if (mat == null) return;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f); // Additive
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetColor("_BaseColor", baseColor);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.mainTexture = tex;
            }
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            // Keep background star particles strictly behind Canvas Transparent UI (queue 3000) in ScreenSpaceCamera captures.
            mat.renderQueue = (int)RenderQueue.Transparent - 400;
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureAdditiveUnlitMaterial(Material mat, Texture2D tex, Color baseColor)
        {
            if (mat == null) return;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetColor("_BaseColor", baseColor);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.mainTexture = tex;
            }
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent - 400;
            EditorUtility.SetDirty(mat);
        }

        private static void BuildSpaceBackdropInScene(
            Material starParticlesMat,
            Material shootingStarMat,
            Material solarGlowMat,
            out Transform camTf,
            out Transform starDomeTf,
            out Transform earthTf,
            out Transform earthCloudsTf,
            out Transform saturnGroupTf,
            out Transform saturnBodyTf)
        {
            Camera cam = (GameObject.Find("CameraManHinhCho") ?? GameObject.Find("PreFlightCamera"))?.GetComponent<Camera>();
            if (cam == null)
            {
                throw new InvalidOperationException("Missing CameraManHinhCho in ManHinhChuanBi.");
            }

            Material milkyWayMat = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_MilkyWaySkybox.mat");
            RenderSettings.skybox = milkyWayMat;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.15f, 0.19f, 0.29f, 1f);

            cam.clearFlags = milkyWayMat != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.08f, 1f);
            cam.cullingMask = -1;
            cam.orthographic = false;
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 160f;
            cam.transform.position = Vector3.zero;
            cam.transform.rotation = Quaternion.identity;
            EditorUtility.SetDirty(cam);
            camTf = cam.transform;

            GameObject oldBackdrop = GameObject.Find("NenVuTru3D") ?? GameObject.Find("PreFlightSpaceBackdrop");
            if (oldBackdrop != null)
            {
                UnityEngine.Object.DestroyImmediate(oldBackdrop);
            }

            var backdrop = new GameObject("NenVuTru3D");
            backdrop.transform.position = Vector3.zero;

            // Shadowless rim light creating crisp planetary crescents against deep space
            var lightGo = new GameObject("AnhSangMatTroiNen");
            lightGo.transform.SetParent(backdrop.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(16f, 124f, 0f);
            Light sunLight = lightGo.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.color = new Color(1.00f, 0.94f, 0.86f, 1f);
            sunLight.intensity = 2.05f;
            sunLight.shadows = LightShadows.None;

            // 1. Static Starfield Dome (640 stars in 1 draw call, gently rotated)
            Mesh starMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{SolarMeshesFolder}/StarfieldDomeMesh.asset");
            Material starDomeMat = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_Starfield.mat");
            var starDomeGo = new GameObject("VomBauTroiSao");
            starDomeGo.transform.SetParent(backdrop.transform, false);
            if (starMesh != null && starDomeMat != null)
            {
                var mf = starDomeGo.AddComponent<MeshFilter>();
                mf.sharedMesh = starMesh;
                var mr = starDomeGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = starDomeMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            starDomeTf = starDomeGo.transform;

            // 2. Animated Twinkling & Drifting Star Particles
            var twinkleGo = new GameObject("HatSaoLapLanh");
            twinkleGo.transform.SetParent(backdrop.transform, false);
            twinkleGo.transform.position = new Vector3(0f, 0f, 28f);
            ConfigureTwinklingParticles(twinkleGo.AddComponent<ParticleSystem>(), starParticlesMat);

            // 3. Occasional Shooting Stars / Meteors across upper cosmos
            var meteorGo = new GameObject("HatSaoBang");
            meteorGo.transform.SetParent(backdrop.transform, false);
            meteorGo.transform.position = new Vector3(-4f, 8.5f, 30f);
            meteorGo.transform.rotation = Quaternion.Euler(0f, 0f, -24f);
            ConfigureShootingStarParticles(meteorGo.AddComponent<ParticleSystem>(), shootingStarMat);

            // 4. Illuminated Earth + rotating Cloud Layer (bottom-left cosmic frame)
            var earthGroup = new GameObject("CumTraiDatNen");
            earthGroup.transform.SetParent(backdrop.transform, false);
            earthGroup.transform.position = new Vector3(-9.5f, -3.7f, 18.2f);
            earthGroup.transform.rotation = Quaternion.Euler(14f, -24f, -23.4f);

            var earthSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            earthSphere.name = "KhoiTraiDat";
            UnityEngine.Object.DestroyImmediate(earthSphere.GetComponent<Collider>());
            earthSphere.transform.SetParent(earthGroup.transform, false);
            earthSphere.transform.localScale = Vector3.one * 4.9f;
            var earthRenderer = earthSphere.GetComponent<MeshRenderer>();
            earthRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_Planet_Earth.mat");
            earthRenderer.shadowCastingMode = ShadowCastingMode.Off;
            earthRenderer.receiveShadows = false;
            earthTf = earthSphere.transform;

            var cloudsSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cloudsSphere.name = "LopMayTraiDat";
            UnityEngine.Object.DestroyImmediate(cloudsSphere.GetComponent<Collider>());
            cloudsSphere.transform.SetParent(earthGroup.transform, false);
            cloudsSphere.transform.localScale = Vector3.one * 5.00f;
            var cloudsRenderer = cloudsSphere.GetComponent<MeshRenderer>();
            cloudsRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_EarthClouds.mat");
            cloudsRenderer.shadowCastingMode = ShadowCastingMode.Off;
            cloudsRenderer.receiveShadows = false;
            earthCloudsTf = cloudsSphere.transform;

            var earthGlowQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            earthGlowQuad.name = "HaoQuangKhiQuyen";
            UnityEngine.Object.DestroyImmediate(earthGlowQuad.GetComponent<Collider>());
            earthGlowQuad.transform.SetParent(earthGroup.transform, false);
            earthGlowQuad.transform.localPosition = new Vector3(0.4f, 0.2f, 1.5f);
            earthGlowQuad.transform.localRotation = Quaternion.Inverse(earthGroup.transform.rotation);
            earthGlowQuad.transform.localScale = Vector3.one * 9.8f;
            var earthGlowMr = earthGlowQuad.GetComponent<MeshRenderer>();
            earthGlowMr.sharedMaterial = solarGlowMat;
            earthGlowMr.shadowCastingMode = ShadowCastingMode.Off;
            earthGlowMr.receiveShadows = false;

            // 5. Tilted Saturn + Ring System (upper-right cosmic frame)
            var saturnGroup = new GameObject("CumSaoThoNen");
            saturnGroup.transform.SetParent(backdrop.transform, false);
            saturnGroup.transform.position = new Vector3(11.5f, 4.85f, 24.0f);
            saturnGroup.transform.rotation = Quaternion.Euler(18f, -15f, -26.7f);
            saturnGroupTf = saturnGroup.transform;

            var saturnSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            saturnSphere.name = "KhoiSaoTho";
            UnityEngine.Object.DestroyImmediate(saturnSphere.GetComponent<Collider>());
            saturnSphere.transform.SetParent(saturnGroup.transform, false);
            saturnSphere.transform.localScale = Vector3.one * 3.35f;
            var saturnRenderer = saturnSphere.GetComponent<MeshRenderer>();
            saturnRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_Planet_Saturn.mat");
            saturnRenderer.shadowCastingMode = ShadowCastingMode.Off;
            saturnRenderer.receiveShadows = false;
            saturnBodyTf = saturnSphere.transform;

            Mesh ringMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{SolarMeshesFolder}/SaturnRingMesh.asset");
            Material ringMat = AssetDatabase.LoadAssetAtPath<Material>($"{SolarMaterialsFolder}/Mat_SaturnRing.mat");
            if (ringMesh != null && ringMat != null)
            {
                var ringGo = new GameObject("VanhDaiSaoTho");
                ringGo.transform.SetParent(saturnGroup.transform, false);
                ringGo.transform.localScale = Vector3.one * 3.35f;
                var ringMf = ringGo.AddComponent<MeshFilter>();
                ringMf.sharedMesh = ringMesh;
                var ringMr = ringGo.AddComponent<MeshRenderer>();
                ringMr.sharedMaterial = ringMat;
                ringMr.shadowCastingMode = ShadowCastingMode.Off;
                ringMr.receiveShadows = false;
            }

            // 6. Subtle upper-left Solar Corona Glow
            var sunGlow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sunGlow.name = "QuangSangMatTroiXa";
            UnityEngine.Object.DestroyImmediate(sunGlow.GetComponent<Collider>());
            sunGlow.transform.SetParent(backdrop.transform, false);
            sunGlow.transform.position = new Vector3(-13.5f, 7.6f, 38f);
            sunGlow.transform.localScale = Vector3.one * 18f;
            var sunGlowMr = sunGlow.GetComponent<MeshRenderer>();
            sunGlowMr.sharedMaterial = solarGlowMat;
            sunGlowMr.shadowCastingMode = ShadowCastingMode.Off;
            sunGlowMr.receiveShadows = false;
        }

        private static void ConfigureTwinklingParticles(ParticleSystem ps, Material mat)
        {
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.68f, 0.88f, 1.00f, 0.85f),
                new Color(1.00f, 0.93f, 0.78f, 0.90f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 20f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 26f, 18f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            vel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.20f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.25f, -0.05f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.25f),
                    new GradientAlphaKey(0.30f, 0.55f),
                    new GradientAlphaKey(0.95f, 0.80f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = grad;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortingOrder = -20;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void ConfigureShootingStarParticles(ParticleSystem ps, Material mat)
        {
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 9f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(22f, 30f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.24f);
            main.maxParticles = 4;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.55f, 0.90f, 1.00f, 0.95f),
                new Color(1.00f, 1.00f, 1.00f, 0.95f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0.35f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14f, 6f, 4f);
            shape.rotation = new Vector3(0f, 90f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.45f, 0.85f, 1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.12f;
            renderer.lengthScale = 2.6f;
            renderer.sortingOrder = -20;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void StylePreFlightCanvas(
            TMP_FontAsset viFont,
            UiSpritesBundle sprites,
            Transform camTf,
            Transform starDomeTf,
            Transform earthTf,
            Transform earthCloudsTf,
            Transform saturnGroupTf,
            Transform saturnBodyTf)
        {
            GameObject canvasGo = GameObject.Find("GiaoDienChuanBi") ?? GameObject.Find("PreFlightCanvas");
            Transform safeTf = (GameObject.Find("GiaoDienChuanBi/VungAnToan") ?? GameObject.Find("PreFlightCanvas/SafeAreaContainer"))?.transform;
            if (canvasGo == null || safeTf == null)
            {
                throw new InvalidOperationException("GiaoDienChuanBi or VungAnToan missing.");
            }

            // 1. Transform Background into subtle radial cosmic edge vignette so live 3D cosmos shows cleanly behind glass UI
            Transform bgTf = canvasGo.transform.Find("NenGiaoDien") ?? canvasGo.transform.Find("Background");
            if (bgTf != null)
            {
                UIImage bgImg = bgTf.GetComponent<UIImage>();
                if (bgImg != null)
                {
                    bgImg.sprite = sprites.Vignette;
                    bgImg.type = UIImage.Type.Simple;
                    bgImg.color = new Color(0.015f, 0.028f, 0.075f, 0.56f);
                    bgImg.raycastTarget = false;
                }

                Transform stripTf = bgTf.Find("ThanhNhanTren") ?? bgTf.Find("TopAccentStrip");
                if (stripTf != null)
                {
                    UIImage stripImg = stripTf.GetComponent<UIImage>();
                    if (stripImg != null)
                    {
                        stripImg.color = new Color(0.220f, 0.741f, 0.973f, 0.55f);
                        stripImg.raycastTarget = false;
                    }
                    var stripRt = (RectTransform)stripTf;
                    stripRt.sizeDelta = new Vector2(0f, 3f);
                }
            }

            // 2. Restyle BangTrangChu as Frosted Cosmic Observatory Card
            Transform homeTf = safeTf.Find("BangTrangChu") ?? safeTf.Find("HomePanel");
            if (homeTf == null) throw new InvalidOperationException("BangTrangChu missing.");

            SetRect((RectTransform)homeTf, Vector2.zero, new Vector2(1260f, 810f));
            ApplyGlassCardStyle(homeTf.gameObject, sprites.GlassCard, sprites.GlassBorder, ColGlassCard, ColCyanBorder, 1.5f);

            // Top glowing hairline inside BangTrangChu
            EnsureAccentHairline(homeTf, "VienTrenTrangChu", new Vector2(0f, 404f), new Vector2(460f, 2.5f), new Color(0.35f, 0.85f, 1.0f, 0.72f));

            // Hero aura glow & rotating orbital emblem ring behind ORBITAL title
            UIImage heroGlow = EnsureDecorImage(homeTf, "HaoQuangTieuDe", new Vector2(0f, 290f), new Vector2(680f, 220f), sprites.GlowRadial, new Color(0.14f, 0.65f, 0.98f, 0.22f), 1);
            heroGlow.type = UIImage.Type.Simple;

            UIImage emblemRing = EnsureDecorImage(homeTf, "VongBieuTuongORBITAL", new Vector2(0f, 286f), new Vector2(180f, 180f), sprites.OrbitalEmblem, new Color(0.22f, 0.78f, 0.98f, 0.24f), 2);
            emblemRing.type = UIImage.Type.Simple;

            // Top observatory telemetry pill badge
            GameObject topBadge = EnsureDecorCapsule(
                homeTf,
                "NhanTramQuanSat",
                new Vector2(0f, 368f),
                new Vector2(348f, 30f),
                sprites.PillFill,
                sprites.PillOutline,
                ColTelemetryBg,
                new Color(0.22f, 0.74f, 0.97f, 0.35f));
            UIImage telemetryDot = EnsureDecorImage(topBadge.transform, "ChamTrangThai", new Vector2(-138f, 0f), new Vector2(10f, 10f), sprites.GlowRadial, new Color(0.20f, 0.92f, 0.72f, 1f), 2);
            telemetryDot.type = UIImage.Type.Simple;
            EnsureDecorText(topBadge.transform, "NhanTramQuanSatText", new Vector2(10f, 0f), new Vector2(304f, 26f),
                "TRẠM QUAN SÁT VŨ TRỤ  •  VR", 13.5f, new Color(0.56f, 0.86f, 0.99f, 1f), viFont, FontStyles.Bold);

            // Title & Subtitle
            TMP_Text titleText = (homeTf.Find("TieuDeChinh") ?? homeTf.Find("TitleText"))?.GetComponent<TMP_Text>();
            if (titleText != null)
            {
                titleText.font = viFont;
                titleText.text = "NHÓM 4";
                titleText.fontSize = 72f;
                titleText.fontStyle = FontStyles.Bold;
                titleText.characterSpacing = 14f;
                titleText.color = ColTitleCyan;
                SetRect(titleText.rectTransform, new Vector2(0f, 300f), new Vector2(960f, 96f));
                titleText.transform.SetAsLastSibling();
            }

            TMP_Text subtitleText = (homeTf.Find("PhuDeChinh") ?? homeTf.Find("SubtitleText"))?.GetComponent<TMP_Text>();
            if (subtitleText != null)
            {
                subtitleText.font = viFont;
                subtitleText.text = "KHÁM PHÁ HỆ MẶT TRỜI";
                subtitleText.fontSize = 28f;
                subtitleText.fontStyle = FontStyles.Bold;
                subtitleText.characterSpacing = 3f;
                subtitleText.color = ColStarWhite;
                SetRect(subtitleText.rectTransform, new Vector2(0f, 236f), new Vector2(960f, 44f));
                subtitleText.transform.SetAsLastSibling();
            }

            // Status telemetry capsule behind TrangThaiHeThongText
            GameObject statusCapsule = EnsureDecorCapsule(
                homeTf,
                "VienTrangThaiHeThong",
                new Vector2(0f, 180f),
                new Vector2(770f, 38f),
                sprites.PillFill,
                sprites.PillOutline,
                ColTelemetryBg,
                ColSubtleBorder);
            statusCapsule.transform.SetSiblingIndex(3);

            TMP_Text statusSubtitleText = (homeTf.Find("TrangThaiHeThongText") ?? homeTf.Find("StatusSubtitleText"))?.GetComponent<TMP_Text>();
            if (statusSubtitleText != null)
            {
                statusSubtitleText.font = viFont;
                statusSubtitleText.fontSize = 18.5f;
                statusSubtitleText.color = new Color(0.82f, 0.89f, 0.97f, 1f);
                SetRect(statusSubtitleText.rectTransform, new Vector2(0f, 180f), new Vector2(740f, 34f));
                statusSubtitleText.transform.SetAsLastSibling();
            }

            // 3. Restyle Home Action Grid cleanly onto strict [-554 .. +554] architectural edges
            Button btnViewerSetup = (homeTf.Find("NutThietLapKinhVR") ?? homeTf.Find("BtnViewerSetup"))?.GetComponent<Button>();
            Button btnDeviceCheck = (homeTf.Find("NutKiemTraThietBi") ?? homeTf.Find("BtnDeviceCheck"))?.GetComponent<Button>();
            Button btnControlSettings = (homeTf.Find("NutCaiDatDieuKhien") ?? homeTf.Find("BtnControlSettings"))?.GetComponent<Button>();
            Button btnUserGuide = (homeTf.Find("NutHuongDanSuDung") ?? homeTf.Find("BtnUserGuide"))?.GetComponent<Button>();
            Button btnCredits = (homeTf.Find("NutNguonTuLieu") ?? homeTf.Find("BtnCredits"))?.GetComponent<Button>();
            Button btnEnterVR = (homeTf.Find("NutVaoCheDoVR") ?? homeTf.Find("BtnEnterVR"))?.GetComponent<Button>();

            StyleHomeGridButton(btnViewerSetup, new Vector2(-282f, 74f), new Vector2(544f, 96f), sprites, sprites.IconHeadsetVr, new Color(0.35f, 0.82f, 1f, 1f), 24f, viFont);
            StyleHomeGridButton(btnDeviceCheck, new Vector2(282f, 74f), new Vector2(544f, 96f), sprites, sprites.IconDeviceRadar, new Color(0.35f, 0.82f, 1f, 1f), 24f, viFont);

            StyleHomeGridButton(btnControlSettings, new Vector2(-374f, -48f), new Vector2(360f, 94f), sprites, sprites.IconGamepad, new Color(0.45f, 0.84f, 1f, 1f), 19.5f, viFont);
            StyleHomeGridButton(btnUserGuide, new Vector2(0f, -48f), new Vector2(360f, 94f), sprites, sprites.IconGuideCompass, new Color(0.45f, 0.84f, 1f, 1f), 19.5f, viFont);
            StyleHomeGridButton(btnCredits, new Vector2(374f, -48f), new Vector2(360f, 94f), sprites, sprites.IconCreditsStar, new Color(0.45f, 0.84f, 1f, 1f), 18.5f, viFont);
            if (btnCredits != null)
            {
                TMP_Text creditsLbl = btnCredits.GetComponentInChildren<TMP_Text>(true);
                if (creditsLbl != null)
                {
                    creditsLbl.text = "NGUỒN TƯ LIỆU\n& GHI CÔNG";
                }
            }

            // Aurora glow halo behind primary CTA
            UIImage enterGlow = EnsureDecorImage(homeTf, "HaoQuangVaoVR", new Vector2(0f, -180f), new Vector2(1170f, 152f), sprites.GlowRadial, new Color(0.08f, 0.82f, 0.62f, 0.30f), 2);
            enterGlow.type = UIImage.Type.Simple;

            if (btnEnterVR != null)
            {
                StylePrimaryCtaButton(btnEnterVR, new Vector2(0f, -180f), new Vector2(1108f, 104f), sprites, viFont);
                btnEnterVR.transform.SetAsLastSibling();
                enterGlow.transform.SetSiblingIndex(btnEnterVR.transform.GetSiblingIndex());
            }

            // VR entry feedback & footer divider/hint
            TMP_Text vrStatusText = (homeTf.Find("TrangThaiVaoVRText") ?? homeTf.Find("VREntryStatusText"))?.GetComponent<TMP_Text>();
            if (vrStatusText != null)
            {
                vrStatusText.font = viFont;
                vrStatusText.fontSize = 20.5f;
                vrStatusText.color = new Color(0.84f, 0.90f, 0.97f, 1f);
                SetRect(vrStatusText.rectTransform, new Vector2(0f, -274f), new Vector2(1060f, 52f));
                vrStatusText.transform.SetAsLastSibling();
            }

            EnsureAccentHairline(homeTf, "DuongKeChanTrang", new Vector2(0f, -318f), new Vector2(1020f, 1.5f), new Color(0.35f, 0.78f, 0.98f, 0.16f));

            TMP_Text footerHintText = (homeTf.Find("GoiYChanTrangText") ?? homeTf.Find("FooterHintText"))?.GetComponent<TMP_Text>();
            if (footerHintText != null)
            {
                footerHintText.font = viFont;
                footerHintText.fontSize = 18.5f;
                footerHintText.color = ColSlateMuted;
                SetRect(footerHintText.rectTransform, new Vector2(0f, -354f), new Vector2(1120f, 40f));
                footerHintText.transform.SetAsLastSibling();
            }

            // 4. Consistently upgrade all 6 sub-panels so entire PreFlight UX matches
            StyleSubPanel(safeTf.Find("BangKiemTraThietBi") ?? safeTf.Find("DeviceCheckPanel"), sprites, viFont);
            StyleSubPanel(safeTf.Find("BangCaiDatDieuKhien") ?? safeTf.Find("ControlSettingsPanel"), sprites, viFont);
            StyleSubPanel(safeTf.Find("BangHuongDanSuDung") ?? safeTf.Find("UserGuidePanel"), sprites, viFont);
            StyleSubPanel(safeTf.Find("BangThongBaoVaoVR") ?? safeTf.Find("EnterVRNoticePanel"), sprites, viFont);
            StyleViewerSetupPanel(safeTf.Find("BangThietLapKinhVR") ?? safeTf.Find("ViewerSetupPanel"), sprites, viFont);
            StyleCreditsPanel(safeTf.Find("BangNguonTuLieu") ?? safeTf.Find("CreditsPanel"), sprites, viFont);

            // 5. Wire runtime OrbitalPreFlightBackdropController onto PreFlightCanvas
            var animator = canvasGo.GetComponent<OrbitalPreFlightBackdropController>();
            if (animator == null)
            {
                animator = canvasGo.AddComponent<OrbitalPreFlightBackdropController>();
            }

            var focusList = new List<RectTransform>();
            AddButtonRt(focusList, btnViewerSetup);
            AddButtonRt(focusList, btnDeviceCheck);
            AddButtonRt(focusList, btnControlSettings);
            AddButtonRt(focusList, btnUserGuide);
            AddButtonRt(focusList, btnCredits);
            AddButtonRt(focusList, btnEnterVR);

            animator.Configure(
                cameraTransform: camTf,
                starDome: starDomeTf,
                earth: earthTf,
                earthClouds: earthCloudsTf,
                saturnGroup: saturnGroupTf,
                saturnBody: saturnBodyTf,
                emblemRing: emblemRing.rectTransform,
                ctaGlow: enterGlow,
                ctaButton: btnEnterVR,
                statusDot: telemetryDot,
                focusTargets: focusList.ToArray());

            EditorUtility.SetDirty(canvasGo);
            EditorUtility.SetDirty(animator);
        }

        private static void AddButtonRt(List<RectTransform> list, Button btn)
        {
            if (btn != null)
            {
                list.Add((RectTransform)btn.transform);
            }
        }

        private static void ApplyGlassCardStyle(
            GameObject cardGo,
            Sprite fillSprite,
            Sprite borderSprite,
            Color fillColor,
            Color borderColor,
            float ppuMultiplier)
        {
            UIImage cardImg = cardGo.GetComponent<UIImage>();
            if (cardImg != null)
            {
                cardImg.sprite = fillSprite;
                cardImg.type = UIImage.Type.Sliced;
                cardImg.pixelsPerUnitMultiplier = ppuMultiplier;
                cardImg.color = fillColor;
            }

            UIImage borderImg = EnsureStretchOverlay(cardGo.transform, "GlassBorderOverlay", borderSprite, borderColor, ppuMultiplier);
            borderImg.transform.SetSiblingIndex(0);
        }

        private static void StyleHomeGridButton(
            Button btn,
            Vector2 pos,
            Vector2 size,
            UiSpritesBundle sprites,
            Sprite iconSprite,
            Color iconTint,
            float fontSize,
            TMP_FontAsset viFont)
        {
            if (btn == null) return;
            SetRect((RectTransform)btn.transform, pos, size);

            UIImage img = btn.GetComponent<UIImage>();
            if (img != null)
            {
                img.sprite = sprites.ButtonFill;
                img.type = UIImage.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1.6f;
                img.color = Color.white;
            }

            btn.colors = new ColorBlock
            {
                normalColor = ColBtnFill,
                highlightedColor = ColBtnHover,
                pressedColor = ColBtnPress,
                selectedColor = ColBtnSelected,
                disabledColor = new Color(0.16f, 0.20f, 0.28f, 0.55f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            EnsureStretchOverlay(btn.transform, "ButtonGlassBorder", sprites.ButtonOutline, new Color(0.32f, 0.72f, 0.96f, 0.30f), 1.6f);

            float chipSize = size.x > 450f ? 48f : 36f;
            float chipX = -(size.x * 0.5f) + 22f + (chipSize * 0.5f);
            UIImage chipBg = EnsureDecorImage(btn.transform, "IconChipBg", new Vector2(chipX, 0f), new Vector2(chipSize, chipSize), sprites.PillFill, ColIconChipBg, 1);
            chipBg.type = UIImage.Type.Sliced;
            chipBg.pixelsPerUnitMultiplier = 1.6f;

            float innerIcon = chipSize * 0.64f;
            UIImage iconImg = EnsureDecorImage(chipBg.transform, "ButtonIcon", Vector2.zero, new Vector2(innerIcon, innerIcon), iconSprite, iconTint, 0);
            iconImg.type = UIImage.Type.Simple;
            iconImg.preserveAspect = true;

            TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.font = viFont;
                label.color = ColStarWhite;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.enableAutoSizing = true;
                label.fontSizeMax = fontSize;
                label.fontSizeMin = 14.5f;
                label.fontSize = fontSize;

                float textLeft = chipX + (chipSize * 0.5f) + 14f;
                float textRight = (size.x * 0.5f) - 16f;
                float textWidth = Mathf.Max(80f, textRight - textLeft);
                SetRect(label.rectTransform, new Vector2((textLeft + textRight) * 0.5f, 0f), new Vector2(textWidth, size.y - 14f));
            }
        }

        private static void StylePrimaryCtaButton(
            Button btnEnterVR,
            Vector2 pos,
            Vector2 size,
            UiSpritesBundle sprites,
            TMP_FontAsset viFont)
        {
            SetRect((RectTransform)btnEnterVR.transform, pos, size);

            UIImage img = btnEnterVR.GetComponent<UIImage>();
            if (img != null)
            {
                img.sprite = sprites.ButtonFill;
                img.type = UIImage.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1.5f;
                img.color = Color.white;
            }

            btnEnterVR.colors = new ColorBlock
            {
                normalColor = ColCtaFill,
                highlightedColor = ColCtaHover,
                pressedColor = ColCtaPress,
                selectedColor = ColCtaHover,
                disabledColor = new Color(0.20f, 0.25f, 0.34f, 0.70f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            EnsureStretchOverlay(btnEnterVR.transform, "ButtonGlassBorder", sprites.ButtonOutline, ColCtaBorder, 1.5f);

            UIImage leftIcon = EnsureDecorImage(btnEnterVR.transform, "CtaLeftIcon", new Vector2(-175f, 0f), new Vector2(36f, 36f), sprites.IconHeadsetVr, new Color(0.84f, 1.0f, 0.96f, 0.95f), 1);
            leftIcon.type = UIImage.Type.Simple;
            leftIcon.preserveAspect = true;

            UIImage rightIcon = EnsureDecorImage(btnEnterVR.transform, "CtaRightIcon", new Vector2(175f, 0f), new Vector2(32f, 32f), sprites.IconLaunchOrbit, new Color(0.84f, 1.0f, 0.96f, 0.95f), 2);
            rightIcon.type = UIImage.Type.Simple;
            rightIcon.preserveAspect = true;

            TMP_Text label = btnEnterVR.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.font = viFont;
                label.fontStyle = FontStyles.Bold;
                label.characterSpacing = 2.5f;
                label.color = Color.white;
                label.alignment = TextAlignmentOptions.Center;
                label.enableAutoSizing = true;
                label.fontSizeMax = 30f;
                label.fontSizeMin = 20f;
                SetRect(label.rectTransform, Vector2.zero, new Vector2(290f, 70f));
            }
        }

        private static void StyleSubPanel(Transform panelTf, UiSpritesBundle sprites, TMP_FontAsset viFont)
        {
            if (panelTf == null) return;
            ApplyGlassCardStyle(panelTf.gameObject, sprites.GlassCard, sprites.GlassBorder, ColSubPanelGlass, ColCyanBorder, 1.5f);

            foreach (Transform child in panelTf)
            {
                if (child.name.EndsWith("Card", StringComparison.Ordinal) ||
                    child.name.StartsWith("Khung", StringComparison.Ordinal))
                {
                    ApplyGlassCardStyle(child.gameObject, sprites.GlassCard, sprites.GlassBorder, ColInnerCard, ColSubtleBorder, 1.7f);
                }
            }

            Button[] buttons = panelTf.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                StyleSecondaryActionButton(buttons[i], sprites, viFont);
            }
        }

        private static void StyleViewerSetupPanel(Transform panelTf, UiSpritesBundle sprites, TMP_FontAsset viFont)
        {
            if (panelTf == null) return;
            ApplyGlassCardStyle(panelTf.gameObject, sprites.GlassCard, sprites.GlassBorder, ColSubPanelGlass, ColCyanBorder, 1.5f);

            string[] optionNames =
            {
                "NutChonCauHinhDaLuu", "NutChonKinhPhoThong", "NutQuetMaQR",
                "BtnOptionUseSaved", "BtnOptionGeneric", "BtnOptionScanQr"
            };
            foreach (string optName in optionNames)
            {
                Button optBtn = panelTf.Find(optName)?.GetComponent<Button>();
                if (optBtn == null) continue;

                UIImage bg = optBtn.GetComponent<UIImage>();
                if (bg != null)
                {
                    bg.sprite = sprites.ButtonFill;
                    bg.type = UIImage.Type.Sliced;
                    bg.pixelsPerUnitMultiplier = 1.6f;
                }

                EnsureStretchOverlay(optBtn.transform, "ButtonGlassBorder", sprites.ButtonOutline, ColSubtleBorder, 1.6f);

                Transform badge = optBtn.transform.Find("SelectedBadge");
                if (badge != null)
                {
                    UIImage badgeImg = badge.GetComponent<UIImage>();
                    if (badgeImg != null)
                    {
                        badgeImg.sprite = sprites.PillFill;
                        badgeImg.type = UIImage.Type.Sliced;
                        badgeImg.pixelsPerUnitMultiplier = 1.8f;
                    }
                }
            }

            Button btnSave = (panelTf.Find("NutLuuCauHinh") ?? panelTf.Find("BtnSaveSelection"))?.GetComponent<Button>();
            if (btnSave != null)
            {
                StyleSecondaryActionButton(btnSave, sprites, viFont, isPrimaryAccent: true);
            }

            Button btnBack = (panelTf.Find("NutQuayLai") ?? panelTf.Find("BtnBack"))?.GetComponent<Button>();
            if (btnBack != null)
            {
                StyleSecondaryActionButton(btnBack, sprites, viFont);
            }
        }

        private static void StyleCreditsPanel(Transform creditsTf, UiSpritesBundle sprites, TMP_FontAsset viFont)
        {
            if (creditsTf == null) return;
            ApplyGlassCardStyle(creditsTf.gameObject, sprites.GlassCard, sprites.GlassBorder, ColSubPanelGlass, ColCyanBorder, 1.5f);

            Transform cardTf = creditsTf.Find("KhungNoiDungNguon") ?? creditsTf.Find("CreditsContentCard");
            if (cardTf != null)
            {
                ApplyGlassCardStyle(cardTf.gameObject, sprites.GlassCard, sprites.GlassBorder, ColInnerCard, ColSubtleBorder, 1.8f);

                Transform sbTf = cardTf.Find("ThanhCuonNguon") ?? cardTf.Find("CreditsScrollbar");
                if (sbTf != null)
                {
                    UIImage sbImg = sbTf.GetComponent<UIImage>();
                    if (sbImg != null)
                    {
                        sbImg.sprite = sprites.PillFill;
                        sbImg.type = UIImage.Type.Sliced;
                        sbImg.pixelsPerUnitMultiplier = 2.0f;
                    }

                    UIImage handleImg = sbTf.Find("SlidingArea/Handle")?.GetComponent<UIImage>();
                    if (handleImg != null)
                    {
                        handleImg.sprite = sprites.PillFill;
                        handleImg.type = UIImage.Type.Sliced;
                        handleImg.pixelsPerUnitMultiplier = 2.0f;
                        handleImg.color = new Color(0.28f, 0.72f, 0.96f, 0.85f);
                    }
                }
            }

            Transform tabsBar = creditsTf.Find("ThanhTabGiayPhep") ?? creditsTf.Find("LicenseTabsBar");
            if (tabsBar != null)
            {
                foreach (Transform tab in tabsBar)
                {
                    Button tabBtn = tab.GetComponent<Button>();
                    if (tabBtn != null)
                    {
                        UIImage tImg = tabBtn.GetComponent<UIImage>();
                        if (tImg != null)
                        {
                            tImg.sprite = sprites.PillFill;
                            tImg.type = UIImage.Type.Sliced;
                            tImg.pixelsPerUnitMultiplier = 2.0f;
                        }
                        EnsureStretchOverlay(tabBtn.transform, "ButtonGlassBorder", sprites.PillOutline, ColSubtleBorder, 2.0f);
                    }
                }
            }

            StyleSecondaryActionButton((creditsTf.Find("NutCuonLen") ?? creditsTf.Find("BtnLicScrollUp"))?.GetComponent<Button>(), sprites, viFont);
            StyleSecondaryActionButton((creditsTf.Find("NutCuonXuong") ?? creditsTf.Find("BtnLicScrollDown"))?.GetComponent<Button>(), sprites, viFont);
            StyleSecondaryActionButton((creditsTf.Find("NutQuayLai") ?? creditsTf.Find("BtnBack"))?.GetComponent<Button>(), sprites, viFont);
        }

        private static void StyleSecondaryActionButton(Button btn, UiSpritesBundle sprites, TMP_FontAsset viFont, bool isPrimaryAccent = false)
        {
            if (btn == null) return;

            UIImage img = btn.GetComponent<UIImage>();
            if (img != null)
            {
                img.sprite = sprites.ButtonFill;
                img.type = UIImage.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1.7f;
                img.color = Color.white;
            }

            btn.colors = new ColorBlock
            {
                normalColor = isPrimaryAccent ? ColCtaFill : ColBtnFill,
                highlightedColor = isPrimaryAccent ? ColCtaHover : ColBtnHover,
                pressedColor = isPrimaryAccent ? ColCtaPress : ColBtnPress,
                selectedColor = isPrimaryAccent ? ColCtaHover : ColBtnSelected,
                disabledColor = new Color(0.18f, 0.22f, 0.30f, 0.55f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            EnsureStretchOverlay(
                btn.transform,
                "ButtonGlassBorder",
                sprites.ButtonOutline,
                isPrimaryAccent ? ColCtaBorder : new Color(0.35f, 0.72f, 0.96f, 0.30f),
                1.7f);

            TMP_Text txt = btn.GetComponentInChildren<TMP_Text>(true);
            if (txt != null)
            {
                txt.font = viFont;
                txt.color = Color.white;
            }
        }

        private static UIImage EnsureStretchOverlay(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            float ppuMultiplier)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(UIImage));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.GetComponent<UIImage>();
            img.sprite = sprite;
            img.type = UIImage.Type.Sliced;
            img.pixelsPerUnitMultiplier = ppuMultiplier;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static GameObject EnsureDecorCapsule(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            Sprite fill,
            Sprite outline,
            Color fillColor,
            Color outlineColor)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(UIImage));
            go.transform.SetParent(parent, false);
            SetRect((RectTransform)go.transform, pos, size);

            var img = go.GetComponent<UIImage>();
            img.sprite = fill;
            img.type = UIImage.Type.Sliced;
            img.pixelsPerUnitMultiplier = 2.0f;
            img.color = fillColor;
            img.raycastTarget = false;

            EnsureStretchOverlay(go.transform, "CapsuleOutline", outline, outlineColor, 2.0f);
            return go;
        }

        private static UIImage EnsureDecorImage(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            Sprite sprite,
            Color color,
            int siblingIndex)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(UIImage));
            go.transform.SetParent(parent, false);
            go.transform.SetSiblingIndex(Mathf.Clamp(siblingIndex, 0, parent.childCount - 1));
            SetRect((RectTransform)go.transform, pos, size);

            var img = go.GetComponent<UIImage>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void EnsureAccentHairline(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(UIImage));
            go.transform.SetParent(parent, false);
            SetRect((RectTransform)go.transform, pos, size);

            var img = go.GetComponent<UIImage>();
            img.sprite = null;
            img.color = color;
            img.raycastTarget = false;
        }

        private static TMP_Text EnsureDecorText(
            Transform parent,
            string name,
            Vector2 pos,
            Vector2 size,
            string text,
            float fontSize,
            Color color,
            TMP_FontAsset font,
            FontStyles style)
        {
            Transform existing = parent.Find(name);
            GameObject go = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            SetRect((RectTransform)go.transform, pos, size);

            var tmp = go.GetComponent<TMP_Text>();
            tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.characterSpacing = 2.5f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void EnsureVietnameseFontAcrossScene(TMP_FontAsset viFont)
        {
            TMP_Text[] allTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allTexts.Length; i++)
            {
                if (allTexts[i].font != viFont)
                {
                    allTexts[i].font = viFont;
                    EditorUtility.SetDirty(allTexts[i]);
                }
            }
        }

        private static void SetRect(RectTransform rt, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
        }

        // =========================================================================
        // Procedural Anti-Aliased PNG / Sprite Generation (Zero External Assets)
        // =========================================================================

        private static Sprite CreateRoundedRectSprite(
            string fileName,
            int w,
            int h,
            float radius,
            Vector4 border,
            bool outlineOnly,
            float borderPx,
            bool topHighlight)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float hx = (w - 2f) * 0.5f;
            float hy = (h - 2f) * 0.5f;
            float cx = (w - 1f) * 0.5f;
            float cy = (h - 1f) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float vNorm = y / (float)(h - 1);
                float lum = topHighlight ? Mathf.Lerp(0.86f, 1.0f, vNorm) : 1.0f;

                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x - cx) - (hx - radius);
                    float dy = Mathf.Abs(y - cy) - (hy - radius);
                    float dist = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f))
                               + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;

                    float alpha;
                    if (outlineOnly)
                    {
                        float stroke = Mathf.Clamp01(1f - Mathf.Abs(dist + borderPx * 0.5f) / Mathf.Max(0.8f, borderPx * 0.72f));
                        float softHalo = Mathf.Exp(-Mathf.Abs(dist) * 0.45f) * 0.16f;
                        alpha = Mathf.Clamp01(stroke + softHalo);
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(0.5f - dist / 1.15f);
                    }

                    byte c = (byte)Mathf.RoundToInt(255f * lum);
                    byte a = (byte)Mathf.RoundToInt(255f * alpha);
                    pixels[y * w + x] = new Color32(c, c, c, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return ConfigureSpriteImporter(assetPath, border);
        }

        private static Sprite CreateVignetteSprite(string fileName, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx * 0.65f + ny * ny);
                    float edge = Mathf.SmoothStep(0.35f, 1.25f, r);
                    float alpha = Mathf.Lerp(0.18f, 0.88f, edge);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return ConfigureSpriteImporter(assetPath, Vector4.zero);
        }

        private static Sprite CreateRadialGlowSprite(string fileName, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float falloff = Mathf.Clamp01(1f - r);
                    float alpha = falloff * falloff * (3f - 2f * falloff);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return ConfigureSpriteImporter(assetPath, Vector4.zero);
        }

        private static Sprite CreateOrbitalEmblemSprite(string fileName, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / c;
                    float angle = Mathf.Atan2(dy, dx);

                    float outerRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.90f) / 0.016f);
                    float outerMask = Mathf.Sin(angle * 4f) > -0.35f ? 1f : 0.2f;

                    float innerRing = Mathf.Clamp01(1f - Mathf.Abs(r - 0.70f) / 0.012f) * 0.65f;
                    float nodeDot = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx / c, dy / c), new Vector2(0.90f, 0f)) / 0.055f);

                    float a = Mathf.Clamp01(Mathf.Max(outerRing * outerMask, Mathf.Max(innerRing, nodeDot)));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return ConfigureSpriteImporter(assetPath, Vector4.zero);
        }

        private static Texture2D CreateShootingStarTexture(string fileName, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y - cy) / cy;
                for (int x = 0; x < w; x++)
                {
                    float xNorm = x / (float)(w - 1); // head at right edge (1.0), tail fading to left (0.0)
                    float tail = Mathf.Pow(xNorm, 2.2f);
                    float thickness = Mathf.Lerp(0.18f, 0.85f, xNorm);
                    float yProfile = Mathf.Clamp01(1f - dy / thickness);
                    float headGlow = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(xNorm, (y - cy) / cy), new Vector2(0.92f, 0f)) / 0.35f);
                    float a = Mathf.Clamp01(tail * yProfile * yProfile + headGlow * 0.9f);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Sprite CreateIconSprite(string fileName, int size, Func<Vector2, float> sdfEvaluator)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f;
                    float dist = sdfEvaluator(new Vector2(nx, ny));
                    float alpha = Mathf.Clamp01(0.5f - dist * (size * 0.36f));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            string assetPath = $"{UiTexturesFolder}/{fileName}";
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            return ConfigureSpriteImporter(assetPath, Vector4.zero);
        }

        private static Sprite ConfigureSpriteImporter(string assetPath, Vector4 border)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.spriteBorder = border;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        // Clean geometric icon SDFs in normalized [-1..1] space
        private static float SdfBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x) - b.x + r, Mathf.Abs(p.y) - b.y + r);
            return Mathf.Sqrt(Mathf.Max(d.x, 0f) * Mathf.Max(d.x, 0f) + Mathf.Max(d.y, 0f) * Mathf.Max(d.y, 0f))
                 + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - r;
        }

        private static float SdfSegment(Vector2 p, Vector2 a, Vector2 b, float thickness)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - thickness;
        }

        private static float DrawHeadsetIcon(Vector2 p)
        {
            float visor = SdfBox(p - new Vector2(0f, -0.02f), new Vector2(0.72f, 0.42f), 0.16f);
            float noseCut = (p - new Vector2(0f, -0.44f)).magnitude - 0.18f;
            float outer = Mathf.Max(visor, -noseCut);
            float innerMask = SdfBox(p - new Vector2(0f, -0.02f), new Vector2(0.56f, 0.26f), 0.09f);
            float frame = Mathf.Max(outer, -innerMask);
            float leftLens = ((p - new Vector2(-0.27f, -0.02f)).magnitude - 0.12f);
            float rightLens = ((p - new Vector2(0.27f, -0.02f)).magnitude - 0.12f);
            return Mathf.Min(frame, Mathf.Min(leftLens, rightLens));
        }

        private static float DrawRadarIcon(Vector2 p)
        {
            float center = p.magnitude - 0.14f;
            float midRing = Mathf.Abs(p.magnitude - 0.40f) - 0.055f;
            float outerRing = Mathf.Abs(p.magnitude - 0.68f) - 0.055f;
            float beam = SdfSegment(p, Vector2.zero, new Vector2(0.50f, 0.50f), 0.055f);
            return Mathf.Min(Mathf.Min(center, beam), Mathf.Min(midRing, outerRing));
        }

        private static float DrawGamepadIcon(Vector2 p)
        {
            float body = SdfBox(p - new Vector2(0f, 0.04f), new Vector2(0.70f, 0.36f), 0.22f);
            float gripL = SdfSegment(p, new Vector2(-0.42f, -0.05f), new Vector2(-0.56f, -0.44f), 0.18f);
            float gripR = SdfSegment(p, new Vector2(0.42f, -0.05f), new Vector2(0.56f, -0.44f), 0.18f);
            float shell = Mathf.Min(body, Mathf.Min(gripL, gripR));

            float dpadH = SdfBox(p - new Vector2(-0.34f, 0.06f), new Vector2(0.14f, 0.045f), 0.01f);
            float dpadV = SdfBox(p - new Vector2(-0.34f, 0.06f), new Vector2(0.045f, 0.14f), 0.01f);
            float btnTop = (p - new Vector2(0.35f, 0.17f)).magnitude - 0.065f;
            float btnBot = (p - new Vector2(0.35f, -0.05f)).magnitude - 0.065f;
            float btnRight = (p - new Vector2(0.47f, 0.06f)).magnitude - 0.065f;
            float btnLeft = (p - new Vector2(0.23f, 0.06f)).magnitude - 0.065f;
            float cutouts = Mathf.Min(Mathf.Min(dpadH, dpadV), Mathf.Min(Mathf.Min(btnTop, btnBot), Mathf.Min(btnRight, btnLeft)));
            return Mathf.Max(shell, -cutouts);
        }

        private static float DrawCompassIcon(Vector2 p)
        {
            float ring = Mathf.Abs(p.magnitude - 0.68f) - 0.065f;
            float diag1 = SdfSegment(p, new Vector2(-0.32f, -0.32f), new Vector2(0.36f, 0.36f), 0.09f);
            float centerPin = p.magnitude - 0.11f;
            return Mathf.Min(ring, Mathf.Min(diag1, centerPin));
        }

        private static float DrawCreditsStarIcon(Vector2 p)
        {
            float qx = Mathf.Abs(p.x);
            float qy = Mathf.Abs(p.y);
            float starCross = Mathf.Min(
                SdfSegment(new Vector2(qx, qy), Vector2.zero, new Vector2(0f, 0.72f), 0.10f * (1f - Mathf.Clamp01(qy))),
                SdfSegment(new Vector2(qx, qy), Vector2.zero, new Vector2(0.72f, 0f), 0.10f * (1f - Mathf.Clamp01(qx))));
            float ring = Mathf.Abs(p.magnitude - 0.50f) - 0.045f;
            return Mathf.Min(starCross, ring);
        }

        private static float DrawLaunchIcon(Vector2 p)
        {
            float c1Top = SdfSegment(p, new Vector2(-0.22f, 0.38f), new Vector2(0.18f, 0f), 0.08f);
            float c1Bot = SdfSegment(p, new Vector2(-0.22f, -0.38f), new Vector2(0.18f, 0f), 0.08f);
            float c2Top = SdfSegment(p, new Vector2(0.14f, 0.38f), new Vector2(0.54f, 0f), 0.08f);
            float c2Bot = SdfSegment(p, new Vector2(0.14f, -0.38f), new Vector2(0.54f, 0f), 0.08f);
            return Mathf.Min(Mathf.Min(c1Top, c1Bot), Mathf.Min(c2Top, c2Bot));
        }
    }
}
