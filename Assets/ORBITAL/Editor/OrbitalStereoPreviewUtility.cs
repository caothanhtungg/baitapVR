using System;
using System.IO;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Non-destructive Unity Editor utility that captures left-eye and right-eye stereo previews
    /// plus a combined Cardboard split-screen image and measures exact projected viewport bounds
    /// without altering PlayerRig, Cardboard IPD, lens distortion, or saved scene files.
    /// </summary>
    public static class OrbitalStereoPreviewUtility
    {
        private const float SimulatedCardboardHalfIpdMeters = 0.032f; // 64mm stereo eye separation

        public static void CaptureStereoSnapshot(
            string prefix,
            string outputDirectory,
            string selectedPlanetId = "earth",
            float cameraPitchDeg = 0f,
            int eyeWidth = 800,
            int eyeHeight = 720)
        {
            Directory.CreateDirectory(outputDirectory);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                throw new InvalidOperationException("Camera.main missing in MainVRScene.unity");
            }

            OrbitalSolarSystemHubController hubCtrl =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            if (hubCtrl == null || hubCtrl.HubContentRoot == null)
            {
                throw new InvalidOperationException("OrbitalSolarSystemHubController / SolarSystemHubRoot missing.");
            }

            // Temporarily activate Hub & hide VRMenuCanvas in-memory only for Gameplay Hub preview
            bool prevHubActive = hubCtrl.HubContentRoot.activeSelf;
            hubCtrl.HubContentRoot.SetActive(true);
            var hoverTmp = (hubCtrl.HubContentRoot.transform.Find("CumGiaoDienTuongTac/BangHuongDanHub/ThongBaoTroChuot") ??
                            hubCtrl.HubContentRoot.transform.Find("SolarSystemInteraction/HubHudCanvas/HoverPromptText"))?.GetComponent<TMP_Text>();
            if (hoverTmp != null)
            {
                hoverTmp.text = "Hãy nhìn vào một hành tinh và giữ ánh nhìn hoặc nhấn A / E để khám phá";
            }
            GameObject vrMenuCanvas = GameObject.Find("BangMenuVR") ?? GameObject.Find("VRMenuCanvas");
            bool prevMenuActive = vrMenuCanvas != null && vrMenuCanvas.activeSelf;
            if (vrMenuCanvas != null)
            {
                vrMenuCanvas.SetActive(false);
            }

            OrbitalPlanetInfoPanel panel = hubCtrl.InfoPanel;
            OrbitalPlanetInteractable selectedTarget = null;
            if (!string.IsNullOrEmpty(selectedPlanetId) && panel != null)
            {
                foreach (OrbitalPlanetInteractable p in hubCtrl.Planets)
                {
                    if (p != null && p.Definition != null &&
                        string.Equals(p.Definition.PlanetId, selectedPlanetId, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedTarget = p;
                        break;
                    }
                }

                if (selectedTarget != null)
                {
                    string disclaimer = hubCtrl.Catalog != null
                        ? hubCtrl.Catalog.ScaleDisclaimerVietnamese
                        : OrbitalSolarSystemCatalog.DefaultScaleDisclaimerVietnamese;
                    selectedTarget.SetSelected(true);
                    panel.ShowPlanet(selectedTarget.Definition, disclaimer);
                }
            }

            // Create temporary capture camera cloning exact Main Camera optical settings (unchanged FOV/clip/clear)
            var camGo = new GameObject("TempStereoPreviewCam", typeof(Camera));
            Camera previewCam = camGo.GetComponent<Camera>();
            previewCam.CopyFrom(mainCam);
            previewCam.aspect = eyeWidth / (float)eyeHeight;

            Vector3 basePos = mainCam.transform.position;
            Quaternion baseRot = mainCam.transform.rotation * Quaternion.Euler(cameraPitchDeg, 0f, 0f);
            Vector3 rightDir = baseRot * Vector3.right;

            var rt = new RenderTexture(eyeWidth, eyeHeight, 24, RenderTextureFormat.ARGB32);
            previewCam.targetTexture = rt;
            RenderTexture prevActive = RenderTexture.active;

            // Left Eye (-32mm)
            previewCam.transform.SetPositionAndRotation(basePos - rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var leftTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            leftTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            leftTex.Apply(false);

            // Log exact Left-Eye projected bounds for planets & InfoPanel
            LogProjectedMetrics(prefix + "_LeftEye", previewCam, hubCtrl, panel);

            // Right Eye (+32mm)
            previewCam.transform.SetPositionAndRotation(basePos + rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var rightTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            rightTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            rightTex.Apply(false);

            // Composite Cardboard split-screen side-by-side image with 4px center divider
            const int Divider = 4;
            int totalW = eyeWidth * 2 + Divider;
            var splitTex = new Texture2D(totalW, eyeHeight, TextureFormat.RGB24, false);
            Color32[] leftPx = leftTex.GetPixels32();
            Color32[] rightPx = rightTex.GetPixels32();
            var dividerCol = new Color32(220, 230, 255, 255);
            var merged = new Color32[totalW * eyeHeight];

            for (int y = 0; y < eyeHeight; y++)
            {
                int rowDst = y * totalW;
                int rowSrc = y * eyeWidth;
                Array.Copy(leftPx, rowSrc, merged, rowDst, eyeWidth);
                for (int d = 0; d < Divider; d++)
                {
                    merged[rowDst + eyeWidth + d] = dividerCol;
                }
                Array.Copy(rightPx, rowSrc, merged, rowDst + eyeWidth + Divider, eyeWidth);
            }

            splitTex.SetPixels32(merged);
            splitTex.Apply(false);

            string splitPath = Path.Combine(outputDirectory, $"{prefix}_SplitStereo.png");
            string leftPath = Path.Combine(outputDirectory, $"{prefix}_LeftEye.png");
            File.WriteAllBytes(splitPath, splitTex.EncodeToPNG());
            File.WriteAllBytes(leftPath, leftTex.EncodeToPNG());

            // Cleanup & restore scene cleanly without saving preview state
            RenderTexture.active = prevActive;
            previewCam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(leftTex);
            UnityEngine.Object.DestroyImmediate(rightTex);
            UnityEngine.Object.DestroyImmediate(splitTex);
            UnityEngine.Object.DestroyImmediate(camGo);

            if (selectedTarget != null)
            {
                selectedTarget.SetSelected(false);
            }
            if (panel != null)
            {
                panel.HidePanel();
            }
            if (vrMenuCanvas != null)
            {
                vrMenuCanvas.SetActive(prevMenuActive);
            }
            hubCtrl.HubContentRoot.SetActive(prevHubActive);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);

            Debug.Log($"[ORBITAL_PREVIEW] Saved stereo snapshot: {splitPath}");
        }

        private static void LogProjectedMetrics(
            string tag,
            Camera cam,
            OrbitalSolarSystemHubController hubCtrl,
            OrbitalPlanetInfoPanel panel)
        {
            float minX = 2f, maxX = -1f, minY = 2f, maxY = -1f;
            float planetAngSum = 0f;

            foreach (OrbitalPlanetInteractable p in hubCtrl.Planets)
            {
                if (p == null || p.Definition == null) continue;
                OrbitalPlanetDefinition d = p.Definition;
                Vector3 pos = p.transform.position;
                float dist = Vector3.Distance(cam.transform.position, pos);
                float worldRadius = d.VisualDiameterMeters * p.transform.lossyScale.x * 0.5f;
                float angDia = 2f * Mathf.Atan(worldRadius / Mathf.Max(0.01f, dist)) * Mathf.Rad2Deg;
                planetAngSum += angDia;

                Vector3 vp = cam.WorldToViewportPoint(pos);
                Vector3 vpRight = cam.WorldToViewportPoint(pos + cam.transform.right * worldRadius);
                Vector3 vpLeft = cam.WorldToViewportPoint(pos - cam.transform.right * worldRadius);
                Vector3 vpTop = cam.WorldToViewportPoint(pos + cam.transform.up * worldRadius);
                Vector3 vpBot = cam.WorldToViewportPoint(pos - cam.transform.up * worldRadius);

                minX = Mathf.Min(minX, vpLeft.x);
                maxX = Mathf.Max(maxX, vpRight.x);
                minY = Mathf.Min(minY, vpBot.y);
                maxY = Mathf.Max(maxY, vpTop.y);
                if (vp.z <= 0f)
                {
                    Debug.LogWarning($"[ORBITAL_PREVIEW:{tag}] Planet {p.name} behind camera!");
                }
            }

            string panelBoundsStr = "Panel=Hidden";
            if (panel != null && panel.IsOpen)
            {
                var rt = panel.GetComponent<RectTransform>();
                Vector3[] corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                float pMinX = 2f, pMaxX = -1f, pMinY = 2f, pMaxY = -1f;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 vp = cam.WorldToViewportPoint(corners[c]);
                    pMinX = Mathf.Min(pMinX, vp.x);
                    pMaxX = Mathf.Max(pMaxX, vp.x);
                    pMinY = Mathf.Min(pMinY, vp.y);
                    pMaxY = Mathf.Max(pMaxY, vp.y);
                }
                panelBoundsStr = $"PanelVP X=[{pMinX:F3}..{pMaxX:F3}](W={(pMaxX - pMinX) * 100f:F1}%) Y=[{pMinY:F3}..{pMaxY:F3}](H={(pMaxY - pMinY) * 100f:F1}%)";
            }

            Debug.Log(
                $"[ORBITAL_PREVIEW_METRICS:{tag}] PlanetsVP X=[{minX:F3}..{maxX:F3}](W={(maxX - minX) * 100f:F1}%) Y=[{minY:F3}..{maxY:F3}](H={(maxY - minY) * 100f:F1}%) AvgPlanetAngDia={planetAngSum / 8f:F2}deg {panelBoundsStr}");
        }

        public static string VerifyAllEightPlanetsPanelTextFit()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var panel = hubCtrl.InfoPanel;
            hubCtrl.HubContentRoot.SetActive(true);

            int overflowCount = 0;
            string report = string.Empty;
            foreach (var p in hubCtrl.Planets)
            {
                panel.ShowPlanet(p.Definition, hubCtrl.Catalog.ScaleDisclaimerVietnamese);
                TMP_Text[] fields =
                {
                    panel.VietnameseNameText,
                    panel.InternationalNameText,
                    panel.PlanetTypeText,
                    panel.MeanDiameterText,
                    panel.MeanDistanceText,
                    panel.OrbitalPeriodText,
                    panel.RotationPeriodText,
                    panel.ShortIntroductionText,
                    panel.FactsText,
                    panel.FooterNoticeText
                };

                foreach (TMP_Text f in fields)
                {
                    if (f == null) continue;
                    f.ForceMeshUpdate();
                    float prefH = f.preferredHeight;
                    float boxH = f.rectTransform.rect.height;
                    if (prefH > boxH + 1.5f || f.isTextOverflowing)
                    {
                        overflowCount++;
                        report += $"{p.Definition.InternationalName}.{f.name}(prefH={prefH:F1} > boxH={boxH:F1}); ";
                    }
                }
            }

            panel.HidePanel();
            hubCtrl.HubContentRoot.SetActive(false);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            return overflowCount == 0 ? "TEXT_FIT_OK (0 overflows across 8 planets x 10 fields)" : $"OVERFLOWS={overflowCount}: {report}";
        }

        public static void CaptureJourneyStereoSnapshot(
            string prefix,
            string outputDirectory,
            string planetId = "earth",
            int viewpointIndex = 2,
            float cameraPitchDeg = 0f,
            int eyeWidth = 800,
            int eyeHeight = 720)
        {
            Directory.CreateDirectory(outputDirectory);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);

            Camera mainCam = Camera.main;
            OrbitalJourneyController journeyCtrl =
                UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            OrbitalSolarSystemHubController hubCtrl =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);

            if (mainCam == null || journeyCtrl == null || journeyCtrl.JourneyContentRoot == null)
            {
                throw new InvalidOperationException("Camera.main or OrbitalJourneyController missing in MainVRScene.unity");
            }

            if (hubCtrl?.HubContentRoot != null)
            {
                hubCtrl.HubContentRoot.SetActive(false);
            }

            GameObject vrMenuCanvas = GameObject.Find("BangMenuVR") ?? GameObject.Find("VRMenuCanvas");
            if (vrMenuCanvas != null)
            {
                vrMenuCanvas.SetActive(false);
            }

            journeyCtrl.ApplyEditorPreview(planetId, viewpointIndex);

            var camGo = new GameObject("TempJourneyStereoCam", typeof(Camera));
            Camera previewCam = camGo.GetComponent<Camera>();
            previewCam.CopyFrom(mainCam);
            previewCam.aspect = eyeWidth / (float)eyeHeight;

            Vector3 basePos = mainCam.transform.position;
            Quaternion baseRot = mainCam.transform.rotation * Quaternion.Euler(cameraPitchDeg, 0f, 0f);
            Vector3 rightDir = baseRot * Vector3.right;

            var rt = new RenderTexture(eyeWidth, eyeHeight, 24, RenderTextureFormat.ARGB32);
            previewCam.targetTexture = rt;
            RenderTexture prevActive = RenderTexture.active;

            previewCam.transform.SetPositionAndRotation(basePos - rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var leftTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            leftTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            leftTex.Apply(false);

            previewCam.transform.SetPositionAndRotation(basePos + rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var rightTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            rightTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            rightTex.Apply(false);

            const int Divider = 4;
            int totalW = eyeWidth * 2 + Divider;
            var splitTex = new Texture2D(totalW, eyeHeight, TextureFormat.RGB24, false);
            Color32[] leftPx = leftTex.GetPixels32();
            Color32[] rightPx = rightTex.GetPixels32();
            var dividerCol = new Color32(220, 230, 255, 255);
            var merged = new Color32[totalW * eyeHeight];

            for (int y = 0; y < eyeHeight; y++)
            {
                int rowDst = y * totalW;
                int rowSrc = y * eyeWidth;
                Array.Copy(leftPx, rowSrc, merged, rowDst, eyeWidth);
                for (int d = 0; d < Divider; d++)
                {
                    merged[rowDst + eyeWidth + d] = dividerCol;
                }
                Array.Copy(rightPx, rowSrc, merged, rowDst + eyeWidth + Divider, eyeWidth);
            }

            splitTex.SetPixels32(merged);
            splitTex.Apply(false);

            string splitPath = Path.Combine(outputDirectory, $"{prefix}_SplitStereo.png");
            string leftPath = Path.Combine(outputDirectory, $"{prefix}_LeftEye.png");
            File.WriteAllBytes(splitPath, splitTex.EncodeToPNG());
            File.WriteAllBytes(leftPath, leftTex.EncodeToPNG());

            RenderTexture.active = prevActive;
            previewCam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(leftTex);
            UnityEngine.Object.DestroyImmediate(rightTex);
            UnityEngine.Object.DestroyImmediate(splitTex);
            UnityEngine.Object.DestroyImmediate(camGo);

            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            Debug.Log($"[ORBITAL_PREVIEW] Saved Journey stereo snapshot: {splitPath}");
        }

        public static string VerifyAllJourneyViewpointsTextFit()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            if (journeyCtrl == null || journeyCtrl.JourneyCatalog == null || journeyCtrl.JourneyHud == null)
            {
                return "MISSING JourneyController / JourneyCatalog / JourneyHud";
            }

            if (hubCtrl?.HubContentRoot != null)
            {
                hubCtrl.HubContentRoot.SetActive(false);
            }

            journeyCtrl.ApplyEditorPreview("mercury", 0);
            OrbitalJourneyHUD hud = journeyCtrl.JourneyHud;
            OrbitalSolarSystemJourneyCatalog catalog = journeyCtrl.JourneyCatalog;

            int overflowCount = 0;
            int totalChecks = 0;
            string report = string.Empty;

            for (int d = 0; d < catalog.Count; d++)
            {
                OrbitalJourneyDestination dest = catalog.Destinations[d];
                for (int v = 0; v < dest.ViewpointCount; v++)
                {
                    OrbitalJourneyViewpoint vp = dest.Viewpoints[v];
                    hud.ShowViewpoint(dest, d, catalog.Count, vp, v, vp.OptionalNarrationClip != null, false);

                    TMP_Text[] fields =
                    {
                        hud.DestinationTitleText,
                        hud.ViewpointCounterText,
                        hud.ViewpointHeadingText,
                        hud.PropBadgeText,
                        hud.NarrationSummaryText,
                        hud.ControlsHintText
                    };

                    foreach (TMP_Text f in fields)
                    {
                        if (f == null) continue;
                        totalChecks++;
                        f.ForceMeshUpdate();
                        float prefH = f.preferredHeight;
                        float boxH = f.rectTransform.rect.height;
                        if (prefH > boxH + 1.5f || f.isTextOverflowing)
                        {
                            overflowCount++;
                            report += $"{dest.DestinationId}.vp{v}.{f.name}(prefH={prefH:F1}>boxH={boxH:F1}); ";
                        }
                    }

                    string[] subs = vp.SubtitleLinesVietnamese;
                    for (int s = 0; s < subs.Length; s++)
                    {
                        totalChecks++;
                        hud.SetSubtitleLine(subs[s]);
                        TMP_Text subTmp = hud.SubtitleText;
                        subTmp.ForceMeshUpdate();
                        float prefH = subTmp.preferredHeight;
                        float boxH = subTmp.rectTransform.rect.height;
                        if (prefH > boxH + 1.5f || subTmp.isTextOverflowing)
                        {
                            overflowCount++;
                            report += $"{dest.DestinationId}.vp{v}.sub{s}(prefH={prefH:F1}>boxH={boxH:F1}); ";
                        }
                    }
                }
            }

            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            return overflowCount == 0
                ? $"JOURNEY_TEXT_FIT_OK (0 overflows across 8 destinations x 3 viewpoints, {totalChecks} checks)"
                : $"JOURNEY_OVERFLOWS={overflowCount}: {report}";
        }

        public static void CaptureCreatorStereoSnapshot(
            string prefix,
            string outputDirectory,
            int selectedPlanetIndex = 2,
            float radiusMult = 1.25f,
            float inclinationDeg = 12f,
            float cameraPitchDeg = +8f,
            int eyeWidth = 800,
            int eyeHeight = 720)
        {
            Directory.CreateDirectory(outputDirectory);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);

            Camera mainCam = Camera.main;
            OrbitalSolarSystemHubController hubCtrl =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            OrbitalSolarSystemCreatorPanel creatorPanel =
                UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);

            if (mainCam == null || hubCtrl == null || hubCtrl.HubContentRoot == null || creatorPanel == null)
            {
                throw new InvalidOperationException("Camera.main, HubController, or CreatorPanel missing in MainVRScene.unity");
            }

            hubCtrl.HubContentRoot.SetActive(true);
            GameObject vrMenuCanvas = GameObject.Find("BangMenuVR") ?? GameObject.Find("VRMenuCanvas");
            if (vrMenuCanvas != null)
            {
                vrMenuCanvas.SetActive(false);
            }

            if (hubCtrl.HubHudCanvasRoot != null)
            {
                hubCtrl.HubHudCanvasRoot.SetActive(false);
            }

            OrbitalSolarSystemOrbitController orbitCtrl = hubCtrl.OrbitController;
            orbitCtrl.ResetAllCreatorOverrides();
            orbitCtrl.SetPlanetOrbitRadiusMultiplier(selectedPlanetIndex, radiusMult);
            orbitCtrl.SetPlanetInclinationOffsetDegrees(selectedPlanetIndex, inclinationDeg);
            orbitCtrl.SetPlanetOrbitSpeedMultiplier(selectedPlanetIndex, 1.50f);
            orbitCtrl.SetPlanetSpinSpeedMultiplier(selectedPlanetIndex, 0f);

            if (selectedPlanetIndex >= 0 && selectedPlanetIndex < hubCtrl.Planets.Length && hubCtrl.Planets[selectedPlanetIndex] != null)
            {
                hubCtrl.Planets[selectedPlanetIndex].SetSelected(true);
            }

            creatorPanel.ShowPanel();
            creatorPanel.UpdateDisplay(
                selectedPlanetIndex,
                orbitCtrl.GetPlanetDefinition(selectedPlanetIndex),
                orbitCtrl.GetPlanetDesiredRadiusMultiplier(selectedPlanetIndex),
                orbitCtrl.GetPlanetEffectiveRadiusMeters(selectedPlanetIndex),
                orbitCtrl.GetPlanetInclinationDegrees(selectedPlanetIndex),
                orbitCtrl.GetPlanetOrbitSpeedMultiplier(selectedPlanetIndex),
                orbitCtrl.GetPlanetSpinSpeedMultiplier(selectedPlanetIndex));

            var camGo = new GameObject("TempCreatorStereoCam", typeof(Camera));
            Camera previewCam = camGo.GetComponent<Camera>();
            previewCam.CopyFrom(mainCam);
            previewCam.aspect = eyeWidth / (float)eyeHeight;

            Vector3 basePos = mainCam.transform.position;
            Quaternion baseRot = mainCam.transform.rotation * Quaternion.Euler(cameraPitchDeg, 0f, 0f);
            Vector3 rightDir = baseRot * Vector3.right;

            var rt = new RenderTexture(eyeWidth, eyeHeight, 24, RenderTextureFormat.ARGB32);
            previewCam.targetTexture = rt;
            RenderTexture prevActive = RenderTexture.active;

            previewCam.transform.SetPositionAndRotation(basePos - rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var leftTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            leftTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            leftTex.Apply(false);

            previewCam.transform.SetPositionAndRotation(basePos + rightDir * SimulatedCardboardHalfIpdMeters, baseRot);
            previewCam.Render();
            RenderTexture.active = rt;
            var rightTex = new Texture2D(eyeWidth, eyeHeight, TextureFormat.RGB24, false);
            rightTex.ReadPixels(new Rect(0, 0, eyeWidth, eyeHeight), 0, 0);
            rightTex.Apply(false);

            const int Divider = 4;
            int totalW = eyeWidth * 2 + Divider;
            var splitTex = new Texture2D(totalW, eyeHeight, TextureFormat.RGB24, false);
            Color32[] leftPx = leftTex.GetPixels32();
            Color32[] rightPx = rightTex.GetPixels32();
            var dividerCol = new Color32(220, 230, 255, 255);
            var merged = new Color32[totalW * eyeHeight];

            for (int y = 0; y < eyeHeight; y++)
            {
                int rowDst = y * totalW;
                int rowSrc = y * eyeWidth;
                Array.Copy(leftPx, rowSrc, merged, rowDst, eyeWidth);
                for (int d = 0; d < Divider; d++)
                {
                    merged[rowDst + eyeWidth + d] = dividerCol;
                }
                Array.Copy(rightPx, rowSrc, merged, rowDst + eyeWidth + Divider, eyeWidth);
            }

            splitTex.SetPixels32(merged);
            splitTex.Apply(false);

            string splitPath = Path.Combine(outputDirectory, $"{prefix}_SplitStereo.png");
            File.WriteAllBytes(splitPath, splitTex.EncodeToPNG());

            RenderTexture.active = prevActive;
            previewCam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(leftTex);
            UnityEngine.Object.DestroyImmediate(rightTex);
            UnityEngine.Object.DestroyImmediate(splitTex);
            UnityEngine.Object.DestroyImmediate(camGo);

            orbitCtrl.ResetAllCreatorOverrides();
            creatorPanel.HidePanel();
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            Debug.Log($"[ORBITAL_PREVIEW] Saved Creator stereo snapshot: {splitPath}");
        }

        public static string VerifyCreatorPanelTextFit()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            var hubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var creatorPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            if (hubCtrl == null || creatorPanel == null || hubCtrl.OrbitController == null)
            {
                return "MISSING HubController / CreatorPanel / OrbitController";
            }

            hubCtrl.HubContentRoot.SetActive(true);
            creatorPanel.ShowPanel();

            int overflowCount = 0;
            int totalChecks = 0;
            string report = string.Empty;

            TMP_Text[] allTexts = creatorPanel.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < hubCtrl.OrbitController.EntryCount; i++)
            {
                OrbitalPlanetDefinition def = hubCtrl.OrbitController.GetPlanetDefinition(i);
                creatorPanel.UpdateDisplay(i, def, 1.50f, def.CompressedOrbitRadiusMeters * 1.50f, -15f, 0f, 3f);

                foreach (TMP_Text tmp in allTexts)
                {
                    if (tmp == null) continue;
                    totalChecks++;
                    tmp.ForceMeshUpdate();
                    float prefH = tmp.preferredHeight;
                    float boxH = tmp.rectTransform.rect.height;
                    if (prefH > boxH + 1.5f || tmp.isTextOverflowing)
                    {
                        overflowCount++;
                        report += $"planet{i}.{tmp.name}(prefH={prefH:F1}>boxH={boxH:F1}); ";
                    }
                }
            }

            creatorPanel.HidePanel();
            hubCtrl.HubContentRoot.SetActive(false);
            EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            return overflowCount == 0
                ? $"CREATOR_TEXT_FIT_OK (0 overflows across 8 planets, {totalChecks} checks)"
                : $"CREATOR_OVERFLOWS={overflowCount}: {report}";
        }
    }
}
