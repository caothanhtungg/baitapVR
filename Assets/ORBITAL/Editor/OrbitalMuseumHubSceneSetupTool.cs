using System;
using System.Collections.Generic;
using System.IO;
using ORBITAL.Gaze;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Idempotent scene builder applying the VR Space Museum Main Tour Hub ("Bảo tàng Vũ trụ - Nhóm 4")
    /// curved 3-panel World-Space UI, Floating Orbital Observatory Deck, Auto-Tour HUD, and Cyan Reticle
    /// into <c>Assets/Scenes/KhongGianVR.unity</c>.
    /// </summary>
    public static class OrbitalMuseumHubSceneSetupTool
    {
        private const string ScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        private const string VolumeProfileAssetPath = "Assets/ORBITAL/Settings/MuseumGlassmorphismVolumeProfile.asset";
        private const string BloomVolumeObjectName = "HieuUngAnhSangBaoTang";
        private const int UiLayer = 5;

        // Unified VR Space Museum Glassmorphism Palette Tokens (60 FPS Mobile VR Safe)
        private static readonly Color PanelGlassColor = VRMuseumThemeTokens.PanelBackground;
        private static readonly Color CardGlassColor = VRMuseumThemeTokens.CardSurface;
        private static readonly Color OverlayGlassColor = VRMuseumThemeTokens.PanelBackground;
        private static readonly Color CyanGlowColor = VRMuseumThemeTokens.PrimaryAccentCyan;
        private static readonly Color CyanBorderColor = VRMuseumThemeTokens.PanelBorder;
        private static readonly Color CardBorderColor = VRMuseumThemeTokens.CardBorder;
        private static readonly Color PrimaryCtaColor = VRMuseumThemeTokens.ConfirmGradientStart;
        private static readonly Color ExitBtnColor = VRMuseumThemeTokens.DestructiveCoralRose;
        private static readonly Color DestructiveBorderColor = VRMuseumThemeTokens.DestructiveBorder;
        private static readonly Color PrimaryTextColor = VRMuseumThemeTokens.TextPrimary;
        private static readonly Color MutedTextColor = VRMuseumThemeTokens.TextSecondary;

        private static Sprite _roundedSprite;
        private static Sprite _glassPanelSprite;
        private static Sprite _roundedCardSprite;
        private static Sprite _confirmGradientSprite;
        private static Texture2D _scanlineTexture;
        private static Sprite _circleSprite;
        private static Sprite _ringSprite;
        private static Sprite _pillChipSprite;
        private static Sprite _playIconSprite;
        private static Sprite _pauseIconSprite;
        private static Sprite _iconPlaySprite;
        private static Sprite _iconPauseSprite;
        private static Sprite _iconSpeakerSprite;
        private static Sprite _iconEyeSprite;
        private static Sprite _iconEyeOffSprite;
        private static Sprite _iconDiameterSprite;
        private static Sprite _iconDistanceSprite;
        private static Sprite _iconOrbitSprite;
        private static Sprite _iconSatelliteSprite;
        private static Sprite _iconListSprite;
        private static Sprite _iconGearSprite;
        private static Sprite _iconWrenchSprite;
        private static Sprite _iconChevronLeftSprite;
        private static Sprite _iconChevronRightSprite;
        private static Sprite _iconResetSprite;
        private static TMP_FontAsset _vietnameseFont;
        private static Material _headerGlowMat;
        private static Material _bodyCleanMat;
        private static VRUIAudioFeedback _activeUiAudioFeedback;

        private enum TypographyRole
        {
            StationTitle,
            SectionHeader,
            BodyCard,
            StatCard,
            ChipLabel,
            ButtonLabel
        }

        [MenuItem("ORBITAL/Build/Apply Unified Glassmorphism Theme to All Scenes")]
        public static void ApplyUnifiedThemeToAllScenes()
        {
            ApplyToKhongGianVR();
            ApplyGlassmorphismToManHinhChuanBi();
            Debug.Log("[ORBITAL] Applied unified VR Space Museum Glassmorphism theme across KhongGianVR and ManHinhChuanBi.");
        }

        [MenuItem("ORBITAL/Build/Apply Museum Hub UI & Deck to KhongGianVR")]
        public static void ApplyToKhongGianVR()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[ORBITAL] Failed to open scene: {ScenePath}");
                return;
            }

            EnsureSpritesAndFont();
            ConvertLegacyUiTextInActiveScene();
            EnsureUiAudioFeedbackInActiveScene();
            SetupObservatoryDeck();
            SetupCurvedMuseumHub();
            SetupJourneyExhibitPlacard();
            SetupPlanetInfoBackfaceGuard();
            StylePlanetInfoPanelGlassmorphism();
            SetupSolarSystemWorkshopConsole();
            SetupCyanReticle();
            EnsureMuseumBloomInActiveScene();
            ApplySceneWideTmpStandardization(isPreFlightScene: false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[ORBITAL] Applied VR Space Museum Main Tour Hub UI & Observatory Deck to KhongGianVR.unity.");
        }

        private static void SetupObservatoryDeck()
        {
            GameObject deckGo = GameObject.Find("TramQuanSatBaoTang");
            if (deckGo == null)
            {
                deckGo = new GameObject("TramQuanSatBaoTang");
            }

            deckGo.transform.position = new Vector3(0f, 0f, -2.0f);
            deckGo.transform.rotation = Quaternion.identity;
            deckGo.transform.localScale = Vector3.one;

            var deck = deckGo.GetComponent<OrbitalObservatoryDeck>();
            if (deck == null)
            {
                deck = deckGo.AddComponent<OrbitalObservatoryDeck>();
            }
            deck.SetAmbientDustMaterial(EnsureAmbientDustMaterial());
            deck.BuildDeckGeometry();
            EditorUtility.SetDirty(deck);
        }

        private static void SetupCurvedMuseumHub()
        {
            var bridgeComp = UnityEngine.Object.FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            if (bridgeComp == null)
            {
                Debug.LogError("[ORBITAL] OrbitalMenuContextBridge not found in KhongGianVR.unity.");
                return;
            }

            GameObject canvasGo = bridgeComp.gameObject;
            canvasGo.transform.position = new Vector3(0f, 1.65f, 0.50f);
            canvasGo.transform.rotation = Quaternion.identity;
            var canvasRect = canvasGo.GetComponent<RectTransform>();
            if (canvasRect != null)
            {
                canvasRect.localScale = new Vector3(0.0020f, 0.0020f, 0.0020f);
                canvasRect.sizeDelta = new Vector2(2400f, 1100f);
            }

            Transform bangMenuTf = bridgeComp.MenuRoot != null
                ? bridgeComp.MenuRoot.transform
                : canvasGo.transform.Find("KhungMenuVR");
            if (bangMenuTf == null)
            {
                Debug.LogError("[ORBITAL] KhungMenuVR (menuRoot) not found under VR Menu Canvas.");
                return;
            }

            GameObject bangMenu = bangMenuTf.gameObject;
            bangMenu.layer = UiLayer;
            var bangRect = bangMenu.GetComponent<RectTransform>();
            if (bangRect != null)
            {
                bangRect.localPosition = Vector3.zero;
                bangRect.localRotation = Quaternion.identity;
                bangRect.localScale = Vector3.one;
                bangRect.sizeDelta = new Vector2(2400f, 1100f);
            }

            // Clear old flat menu children
            for (int i = bangMenuTf.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(bangMenuTf.GetChild(i).gameObject);
            }

            // Remove background Image on BangMenuVR itself so the 3 curved panels float cleanly in space
            Image rootImg = bangMenu.GetComponent<Image>();
            if (rootImg != null)
            {
                rootImg.enabled = false;
            }

            // 1. Top Header Pill Banner
            RectTransform headerRect = CreatePanelBox(
                bangMenuTf, "TieuDeBaoTang",
                new Vector2(0f, 435f), new Vector2(1260f, 130f),
                PanelGlassColor, CyanBorderColor, 1.5f, isMajorGlassPanel: true);
            CreateText(
                headerRect, "TieuDeChinh",
                "BẢO TÀNG VŨ TRỤ • KHÁM PHÁ HỆ MẶT TRỜI",
                36f, FontStyles.Bold | FontStyles.UpperCase, PrimaryTextColor,
                new Vector2(0f, 18f), new Vector2(1200f, 52f), UiLayer, TypographyRole.StationTitle);
            CreateText(
                headerRect, "PhuDe",
                "CHẾ ĐỘ THAM QUAN - NHÓM 4",
                20f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, -28f), new Vector2(900f, 36f), UiLayer, TypographyRole.SectionHeader);

            // 2. Left Panel (Museum Tour Guide) - curved -20 deg on 2.5m arc
            RectTransform leftPanel = CreatePanelBox(
                bangMenuTf, "BangHuongDanTour",
                new Vector2(-840f, -15f), new Vector2(640f, 670f),
                PanelGlassColor, CyanBorderColor, 1.5f, isMajorGlassPanel: true);
            leftPanel.localRotation = Quaternion.Euler(0f, -20f, 0f);
            leftPanel.localPosition = new Vector3(-840f, -15f, -145f);

            CreateText(
                leftPanel, "LeftHeader",
                "MUSEUM TOUR GUIDE",
                22f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 270f), new Vector2(580f, 44f), UiLayer, TypographyRole.SectionHeader);
            CreateText(
                leftPanel, "LeftSubHeader",
                "Hướng dẫn & Thuyết minh Bảo tàng",
                18f, FontStyles.Normal, MutedTextColor,
                new Vector2(0f, 232f), new Vector2(560f, 30f), UiLayer, TypographyRole.BodyCard);

            Button btnAutoTour = CreateRoundedButton(
                leftPanel, "NutBatDauTourTuDong",
                "BẮT ĐẦU TOUR THAM QUAN\n<size=17><color=#94A3B8>(AUTOMATIC TOUR)</color></size>",
                new Vector2(0f, 115f), new Vector2(560f, 128f),
                CardGlassColor, CyanGlowColor, 22f, out TMP_Text autoTourLbl);
            AttachButtonLeadingVectorIcon(btnAutoTour.transform, autoTourLbl, "VectorIcon", _iconPlaySprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            Button btnStopList = CreateRoundedButton(
                leftPanel, "NutDanhSachDiemDung",
                "DANH SÁCH ĐIỂM DỪNG\n<size=17><color=#94A3B8>(9 HÀNH TINH)</color></size>",
                new Vector2(0f, -35f), new Vector2(560f, 128f),
                CardGlassColor, CardBorderColor, 22f, out TMP_Text stopListLbl);
            AttachButtonLeadingVectorIcon(btnStopList.transform, stopListLbl, "VectorIcon", _iconListSprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            Button btnAudioGuide = CreateRoundedButton(
                leftPanel, "NutThuyetMinhAmThanh",
                "THUYẾT MINH ÂM THANH\n<size=17><color=#94A3B8>(AUDIO GUIDE)</color></size>",
                new Vector2(0f, -185f), new Vector2(560f, 128f),
                CardGlassColor, CardBorderColor, 22f, out TMP_Text audioGuideLbl);
            AttachButtonLeadingVectorIcon(btnAudioGuide.transform, audioGuideLbl, "VectorIcon", _iconSpeakerSprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            TMP_Text audioStateLabel = CreateText(
                leftPanel, "TrangThaiThuyetMinh",
                "THUYẾT MINH: ĐANG BẬT",
                17f, FontStyles.Bold, VRMuseumThemeTokens.ActiveHighlightCyanTeal,
                new Vector2(0f, -278f), new Vector2(540f, 30f), UiLayer, TypographyRole.ChipLabel);

            // 3. Center Panel (Interactive Exhibition Overview) - 0 deg
            RectTransform centerPanel = CreatePanelBox(
                bangMenuTf, "BangTrungTam",
                new Vector2(0f, -15f), new Vector2(880f, 670f),
                PanelGlassColor, CyanBorderColor, 1.5f, isMajorGlassPanel: true);

            var centerOverviewGo = new GameObject("CenterOverviewContent", typeof(RectTransform));
            centerOverviewGo.layer = UiLayer;
            var centerOverviewRect = centerOverviewGo.GetComponent<RectTransform>();
            centerOverviewRect.SetParent(centerPanel, false);
            centerOverviewRect.sizeDelta = new Vector2(860f, 650f);

            // Start Deck Marker Pill
            RectTransform markerPill = CreatePanelBox(
                centerOverviewRect, "TrangThaiViTri",
                new Vector2(-215f, 245f), new Vector2(390f, 88f),
                CardGlassColor, CardBorderColor, 1f);
            CreateText(
                markerPill, "MarkerText",
                "•  BẠN ĐANG Ở:\n<b>TRẠM ĐÓN KHÁCH (START DECK)</b>",
                17f, FontStyles.Normal, PrimaryTextColor,
                Vector2.zero, new Vector2(360f, 72f));

            // Solar System Mini-Map visual
            Transform miniMapSpinRoot = BuildSolarSystemMiniMap(centerOverviewRect, new Vector2(0f, 25f));

            // Primary CTA Button: BƯỚC VÀO HÀNH TRÌNH VR (Cyan-Mint gradient #34D399 -> #22D3EE)
            Button btnEnterJourney = CreateRoundedButton(
                centerOverviewRect, "NutVaoKhamPha",
                "BƯỚC VÀO HÀNH TRÌNH VR",
                new Vector2(0f, -238f), new Vector2(560f, 96f),
                Color.white, VRMuseumThemeTokens.ActiveHighlightCyanTeal, 26f, out TMP_Text enterJourneyLbl);
            var enterBtnImg = btnEnterJourney.GetComponent<Image>();
            if (enterBtnImg != null && _confirmGradientSprite != null) enterBtnImg.sprite = _confirmGradientSprite;
            if (enterJourneyLbl != null)
            {
                enterJourneyLbl.color = VRMuseumThemeTokens.DarkCtaText;
                enterJourneyLbl.rectTransform.anchoredPosition = new Vector2(-14f, 0f);
                enterJourneyLbl.rectTransform.sizeDelta = new Vector2(460f, 76f);
            }
            CreateVectorIconImage(btnEnterJourney.transform, "CtaChevronIcon", _iconChevronRightSprite, new Vector2(216f, 0f), 26f, VRMuseumThemeTokens.DarkCtaText, UiLayer);

            // Inline Overlays inside Center Panel
            BuildStopListOverlay(
                centerPanel, out GameObject stopListOverlay, out Button closeStopListBtn, out Button[] stopButtons);
            BuildDeviceSettingsOverlay(
                centerPanel, out GameObject deviceOverlay, out Button closeDeviceBtn,
                out Button stereoBtn, out TMP_Text stereoLabel,
                out Button calBtn, out TMP_Text calLabel, out Button recenterBtn);
            BuildControlsGuideOverlay(
                centerPanel, out GameObject controlsOverlay, out Button closeControlsBtn);

            // 4. Right Panel (Quick Exhibit Settings & Controls) - curved +20 deg on 2.5m arc
            RectTransform rightPanel = CreatePanelBox(
                bangMenuTf, "BangCaiDatNhanh",
                new Vector2(840f, -15f), new Vector2(640f, 670f),
                PanelGlassColor, CyanBorderColor, 1.5f, isMajorGlassPanel: true);
            rightPanel.localRotation = Quaternion.Euler(0f, 20f, 0f);
            rightPanel.localPosition = new Vector3(840f, -15f, -145f);

            CreateText(
                rightPanel, "RightHeader",
                "QUICK EXHIBIT SETTINGS",
                22f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 270f), new Vector2(580f, 44f), UiLayer, TypographyRole.SectionHeader);
            CreateText(
                rightPanel, "RightSubHeader",
                "Cài đặt thiết bị & Công cụ điều khiển",
                18f, FontStyles.Normal, MutedTextColor,
                new Vector2(0f, 232f), new Vector2(560f, 30f), UiLayer, TypographyRole.BodyCard);

            Button btnDeviceSettings = CreateRoundedButton(
                rightPanel, "NutCaiDatThietBi",
                "CÀI ĐẶT THIẾT BỊ & CARDBOARD",
                new Vector2(0f, 115f), new Vector2(560f, 128f),
                CardGlassColor, CardBorderColor, 21f, out TMP_Text devSettingsLbl);
            AttachButtonLeadingVectorIcon(btnDeviceSettings.transform, devSettingsLbl, "VectorIcon", _iconGearSprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            Button btnControlsGuide = CreateRoundedButton(
                rightPanel, "NutHuongDanTuongTac",
                "HƯỚNG DẪN TƯƠNG TÁC\n<size=17><color=#94A3B8>(GAZE & CONTROLLER)</color></size>",
                new Vector2(0f, -35f), new Vector2(560f, 128f),
                CardGlassColor, CardBorderColor, 21f, out TMP_Text ctrlGuideLbl);
            AttachButtonLeadingVectorIcon(btnControlsGuide.transform, ctrlGuideLbl, "VectorIcon", _iconEyeSprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            Button btnWorkshop = CreateRoundedButton(
                rightPanel, "NutKienTaoHeMatTroi",
                "KIẾN TẠO HỆ MẶT TRỜI\n<size=17><color=#94A3B8>(WORKSHOP)</color></size>",
                new Vector2(0f, -185f), new Vector2(560f, 128f),
                CardGlassColor, CardBorderColor, 21f, out TMP_Text workshopLbl);
            AttachButtonLeadingVectorIcon(btnWorkshop.transform, workshopLbl, "VectorIcon", _iconWrenchSprite, -226f, 28f, 32f, CyanGlowColor, UiLayer);

            // 5. Bottom HUD Bar + Exit VR Button
            RectTransform bottomBar = CreatePanelBox(
                bangMenuTf, "ThanhTrangThaiMenuVR",
                new Vector2(0f, -430f), new Vector2(1260f, 92f),
                PanelGlassColor, CyanBorderColor, 1.5f, isMajorGlassPanel: true);
            TMP_Text modeStatusTxt = CreateText(
                bottomBar, "TrangThaiMenuVR",
                "CHẾ ĐỘ VR CARDBOARD  •  NHÌN (GAZE) 1.5S ĐỂ CHỌN",
                18f, FontStyles.Bold, PrimaryTextColor,
                new Vector2(-235f, 0f), new Vector2(720f, 52f));

            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb != null && mb.GetType().Name == "VRModeManager")
                {
                    var soVrMode = new SerializedObject(mb);
                    var prop = soVrMode.FindProperty("vrToggleLabel");
                    if (prop != null) prop.objectReferenceValue = modeStatusTxt;
                    soVrMode.ApplyModifiedPropertiesWithoutUndo();
                    break;
                }
            }

            Button resetObjBtn = CreateRoundedButton(
                bottomBar, "NutDatLaiVatThe",
                "ĐẶT LẠI VẬT THỂ",
                new Vector2(235f, 0f), new Vector2(230f, 62f),
                CardGlassColor, CardBorderColor, 17f, out _);

            Button btnExitVR = CreateRoundedButton(
                bottomBar, "NutThoatVR",
                OrbitalVRMenuExitController.DefaultExitButtonText,
                new Vector2(485f, 0f), new Vector2(220f, 62f),
                ExitBtnColor, DestructiveBorderColor, 19f, out TMP_Text exitBtnLabel);

            TMP_Text exitFeedback = CreateText(
                bangMenuTf, "ThongBaoThoatVR",
                string.Empty,
                18f, FontStyles.Normal, new Color(1f, 0.85f, 0.45f, 1f),
                new Vector2(0f, -496f), new Vector2(1000f, 34f));

            // 6. Wire Navigation (Gamepad/Keyboard)
            WireVerticalNav(btnAutoTour, btnStopList, btnAudioGuide);
            WireVerticalNav(btnDeviceSettings, btnControlsGuide, btnWorkshop);

            // 7. Wire Existing Bridges & Controllers
            var bridge = bridgeComp;
            if (bridge != null)
            {
                var soBridge = new SerializedObject(bridge);
                soBridge.FindProperty("gameplayEntryButton").objectReferenceValue = btnEnterJourney;
                soBridge.FindProperty("menuRoot").objectReferenceValue = bangMenu;
                soBridge.ApplyModifiedPropertiesWithoutUndo();
            }

            var exitCtrl = canvasGo.GetComponent<OrbitalVRMenuExitController>()
                ?? UnityEngine.Object.FindFirstObjectByType<OrbitalVRMenuExitController>(FindObjectsInactive.Include);
            if (exitCtrl != null)
            {
                var soExit = new SerializedObject(exitCtrl);
                soExit.FindProperty("exitButton").objectReferenceValue = btnExitVR;
                soExit.FindProperty("exitButtonLabel").objectReferenceValue = exitBtnLabel;
                soExit.FindProperty("exitFeedbackText").objectReferenceValue = exitFeedback;
                soExit.FindProperty("menuPanelRoot").objectReferenceValue = bangMenu;
                var listProp = soExit.FindProperty("otherMenuButtons");
                listProp.ClearArray();
                Button[] others =
                {
                    btnAutoTour, btnStopList, btnAudioGuide, btnEnterJourney,
                    btnDeviceSettings, btnControlsGuide, btnWorkshop, resetObjBtn
                };
                for (int i = 0; i < others.Length; i++)
                {
                    listProp.InsertArrayElementAtIndex(i);
                    listProp.GetArrayElementAtIndex(i).objectReferenceValue = others[i];
                }
                soExit.ApplyModifiedPropertiesWithoutUndo();
            }

            var binder = UnityEngine.Object.FindFirstObjectByType<OrbitalUIModuleBinder>(FindObjectsInactive.Include);
            if (binder != null)
            {
                var soBinder = new SerializedObject(binder);
                soBinder.FindProperty("defaultSelectedOnUI").objectReferenceValue = btnEnterJourney.gameObject;
                soBinder.ApplyModifiedPropertiesWithoutUndo();
            }

            // 8. Setup AutoTour floating bar & controller (at scene root so it remains visible in Gameplay)
            OrbitalAutoTourController autoTourCtrl = SetupAutoTourController();

            // 9. Attach & wire OrbitalMuseumHubController
            var museumHub = bangMenu.GetComponent<OrbitalMuseumHubController>();
            if (museumHub == null)
            {
                museumHub = bangMenu.AddComponent<OrbitalMuseumHubController>();
            }

            var journeyCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var solarHubCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
            var creatorCtrl = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include);

            museumHub.ConfigureReferences(bridge, journeyCtrl, autoTourCtrl, solarHubCtrl, creatorCtrl, exitCtrl);
            museumHub.ConfigureLeftPanel(btnAutoTour, btnStopList, btnAudioGuide, audioStateLabel);
            museumHub.ConfigureCenterPanel(centerOverviewGo, btnEnterJourney, miniMapSpinRoot);
            museumHub.ConfigureRightPanel(btnDeviceSettings, btnControlsGuide, btnWorkshop);
            museumHub.ConfigureStopListOverlay(
                stopListOverlay, closeStopListBtn, stopButtons,
                new[] { "sun", "mercury", "venus", "earth", "mars", "jupiter", "saturn", "uranus", "neptune" });
            museumHub.ConfigureDeviceSettingsOverlay(
                deviceOverlay, closeDeviceBtn, stereoBtn, stereoLabel, calBtn, calLabel, recenterBtn, resetObjBtn);
            museumHub.ConfigureControlsGuideOverlay(controlsOverlay, closeControlsBtn);
            EditorUtility.SetDirty(museumHub);
        }

        private static OrbitalAutoTourController SetupAutoTourController()
        {
            const int gameplayLayer = 0;
            GameObject go = GameObject.Find("BoDieuPhoiTourTuDong");
            if (go == null)
            {
                go = new GameObject("BoDieuPhoiTourTuDong");
            }
            go.layer = gameplayLayer;

            // Destroy ALL existing BangTourTuDong (even inactive!)
            foreach (GameObject rootObj in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (rootObj.name == "BangTourTuDong")
                {
                    UnityEngine.Object.DestroyImmediate(rootObj);
                }
            }

            GameObject hudRoot = new GameObject("BangTourTuDong", typeof(RectTransform), typeof(Canvas));
            hudRoot.layer = gameplayLayer;
            var hudRect = hudRoot.GetComponent<RectTransform>();
            hudRect.position = new Vector3(0f, 0.90f, 0.88f);
            hudRect.localScale = new Vector3(0.0020f, 0.0020f, 0.0020f);
            hudRect.sizeDelta = new Vector2(1060f, 150f);

            var canvas = hudRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            RectTransform bar = CreatePanelBox(
                hudRect, "Bar", Vector2.zero, new Vector2(1040f, 136f),
                PanelGlassColor, CyanGlowColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            TMP_Text statusText = CreateText(
                bar, "TrangThaiTour", "TOUR TỰ ĐỘNG",
                21f, FontStyles.Bold, PrimaryTextColor,
                new Vector2(0f, 34f), new Vector2(980f, 38f), gameplayLayer);

            Button pauseBtn = CreateGazeActionButton(
                bar, "NutTamDungTour", "TẠM DỪNG",
                new Vector2(-280f, -26f), new Vector2(240f, 52f),
                CardGlassColor, CardBorderColor, 18f, gameplayLayer).GetComponent<Button>();
            TMP_Text pauseLabel = pauseBtn.GetComponentInChildren<TMP_Text>();
            Button nextBtn = CreateGazeActionButton(
                bar, "NutDiemTiepTheo", "ĐIỂM TIẾP THEO",
                new Vector2(0f, -26f), new Vector2(260f, 52f),
                CardGlassColor, CardBorderColor, 18f, gameplayLayer).GetComponent<Button>();
            Button exitBtn = CreateGazeActionButton(
                bar, "NutThoatTour", "THOÁT TOUR",
                new Vector2(280f, -26f), new Vector2(240f, 52f),
                ExitBtnColor, DestructiveBorderColor, 18f, gameplayLayer).GetComponent<Button>();

            hudRoot.SetActive(false);
            EnsureUiAnimator(hudRoot, animOnEnable: true, deactivateOnHide: true).HidePanelImmediate();

            var ctrl = GetOrAdd<OrbitalAutoTourController>(go);
            var journey = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            var router = UnityEngine.Object.FindFirstObjectByType<ORBITAL.Input.OrbitalInputRouter>(FindObjectsInactive.Include);
            ctrl.Configure(journey, router, hudRoot, statusText, pauseBtn, pauseLabel, nextBtn, exitBtn);
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        private static Transform BuildSolarSystemMiniMap(Transform parent, Vector2 anchoredPos)
        {
            var container = new GameObject("SolarSystemMiniMap", typeof(RectTransform));
            container.layer = UiLayer;
            var rect = container.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(680f, 320f);

            // Subtle orbit rings
            float[] radii = { 85f, 130f, 175f, 220f, 270f, 320f };
            for (int i = 0; i < radii.Length; i++)
            {
                var ringGo = new GameObject($"OrbitRing_{i}", typeof(RectTransform), typeof(Image));
                ringGo.layer = UiLayer;
                var ringRect = ringGo.GetComponent<RectTransform>();
                ringRect.SetParent(rect, false);
                ringRect.sizeDelta = new Vector2(radii[i] * 1.9f, radii[i] * 0.92f);
                var img = ringGo.GetComponent<Image>();
                img.sprite = _ringSprite;
                img.color = new Color(CyanGlowColor.r, CyanGlowColor.g, CyanGlowColor.b, 0.34f);
                img.raycastTarget = false;
            }

            // Sun in center
            CreateMiniDot(rect, "MiniSun", Vector2.zero, 54f, new Color(1f, 0.78f, 0.25f, 1f));

            // Spinning planets container
            var spinGo = new GameObject("MiniPlanetsSpin", typeof(RectTransform));
            spinGo.layer = UiLayer;
            var spinRect = spinGo.GetComponent<RectTransform>();
            spinRect.SetParent(rect, false);
            spinRect.sizeDelta = new Vector2(680f, 320f);

            (string name, float angleDeg, float rx, float ry, float size, Color col)[] dots =
            {
                ("Mercury", 35f, 80f, 39f, 12f, new Color(0.75f, 0.74f, 0.72f, 1f)),
                ("Venus", 145f, 124f, 60f, 16f, new Color(0.92f, 0.78f, 0.52f, 1f)),
                ("Earth", -125f, 166f, 81f, 18f, new Color(0.28f, 0.68f, 1.0f, 1f)),
                ("Mars", -45f, 209f, 102f, 14f, new Color(0.92f, 0.42f, 0.28f, 1f)),
                ("Jupiter", 22f, 256f, 124f, 28f, new Color(0.88f, 0.72f, 0.55f, 1f)),
                ("Saturn", -25f, 304f, 147f, 24f, new Color(0.94f, 0.85f, 0.62f, 1f)),
                ("Uranus", 110f, 315f, 152f, 18f, new Color(0.55f, 0.88f, 0.94f, 1f)),
                ("Neptune", -165f, 322f, 156f, 18f, new Color(0.32f, 0.52f, 0.98f, 1f))
            };

            for (int i = 0; i < dots.Length; i++)
            {
                float rad = dots[i].angleDeg * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Cos(rad) * dots[i].rx, Mathf.Sin(rad) * dots[i].ry);
                CreateMiniDot(spinRect, $"Mini_{dots[i].name}", pos, dots[i].size, dots[i].col);
            }

            return spinRect;
        }

        private static void CreateMiniDot(Transform parent, string name, Vector2 pos, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = UiLayer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = _circleSprite;
            img.color = color;
            img.raycastTarget = false;
        }

        private static void BuildStopListOverlay(
            Transform parent,
            out GameObject overlayRoot,
            out Button closeBtn,
            out Button[] itemButtons)
        {
            RectTransform panel = CreatePanelBox(
                parent, "StopListOverlay", Vector2.zero, new Vector2(840f, 620f),
                OverlayGlassColor, CyanGlowColor, 1.5f, isMajorGlassPanel: true);
            overlayRoot = panel.gameObject;

            CreateText(
                panel, "Title", "DANH SÁCH 9 ĐIỂM DỪNG HỆ MẶT TRỜI",
                22f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 255f), new Vector2(780f, 44f), UiLayer, TypographyRole.SectionHeader);

            string[] labels =
            {
                "0. MẶT TRỜI",
                "1. SAO THỦY",
                "2. SAO KIM",
                "3. TRÁI ĐẤT",
                "4. SAO HỎA",
                "5. SAO MỘC",
                "6. SAO THỔ",
                "7. SAO THIÊN VƯƠNG",
                "8. SAO HẢI VƯƠNG"
            };

            itemButtons = new Button[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int row = i / 3;
                int col = i % 3;
                float x = (col - 1) * 255f;
                float y = 140f - row * 125f;
                itemButtons[i] = CreateRoundedButton(
                    panel, $"Stop_{i}", labels[i],
                    new Vector2(x, y), new Vector2(236f, 96f),
                    CardGlassColor, CardBorderColor, 18f, out _);
            }

            closeBtn = CreateRoundedButton(
                panel, "NutDongDanhSach", "ĐÓNG",
                new Vector2(0f, -245f), new Vector2(260f, 64f),
                ExitBtnColor, DestructiveBorderColor, 20f, out _);

            EnsureUiAnimator(overlayRoot, animOnEnable: false, deactivateOnHide: true).HidePanelImmediate();
        }

        private static void BuildDeviceSettingsOverlay(
            Transform parent,
            out GameObject overlayRoot,
            out Button closeBtn,
            out Button stereoBtn,
            out TMP_Text stereoLabel,
            out Button calBtn,
            out TMP_Text calLabel,
            out Button recenterBtn)
        {
            RectTransform panel = CreatePanelBox(
                parent, "DeviceSettingsOverlay", Vector2.zero, new Vector2(840f, 620f),
                OverlayGlassColor, CyanGlowColor, 1.5f, isMajorGlassPanel: true);
            overlayRoot = panel.gameObject;

            CreateText(
                panel, "Title", "CÀI ĐẶT THIẾT BỊ & KÍNH CARDBOARD",
                22f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 240f), new Vector2(780f, 44f), UiLayer, TypographyRole.SectionHeader);

            stereoBtn = CreateRoundedButton(
                panel, "NutDoiCheDoMat", "CHẾ ĐỘ KÍNH: 2 MẮT VR",
                new Vector2(0f, 110f), new Vector2(600f, 88f),
                CardGlassColor, CardBorderColor, 21f, out stereoLabel);

            calBtn = CreateRoundedButton(
                panel, "NutMoThanhChinhVR", "MỞ THANH CHỈNH VR",
                new Vector2(0f, 0f), new Vector2(600f, 88f),
                CardGlassColor, CardBorderColor, 21f, out calLabel);

            recenterBtn = CreateRoundedButton(
                panel, "NutDatLaiGocNhin", "ĐẶT LẠI GÓC NHÌN (RECENTER)",
                new Vector2(0f, -110f), new Vector2(600f, 88f),
                CardGlassColor, CardBorderColor, 21f, out _);

            closeBtn = CreateRoundedButton(
                panel, "NutDongCaiDat", "ĐÓNG",
                new Vector2(0f, -235f), new Vector2(260f, 64f),
                ExitBtnColor, DestructiveBorderColor, 20f, out _);

            EnsureUiAnimator(overlayRoot, animOnEnable: false, deactivateOnHide: true).HidePanelImmediate();
        }

        private static void BuildControlsGuideOverlay(
            Transform parent,
            out GameObject overlayRoot,
            out Button closeBtn)
        {
            RectTransform panel = CreatePanelBox(
                parent, "ControlsGuideOverlay", Vector2.zero, new Vector2(840f, 620f),
                OverlayGlassColor, CyanGlowColor, 1.5f, isMajorGlassPanel: true);
            overlayRoot = panel.gameObject;

            CreateText(
                panel, "Title", "HƯỚNG DẪN TƯƠNG TÁC (GAZE & CONTROLLER)",
                22f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 240f), new Vector2(780f, 44f), UiLayer, TypographyRole.SectionHeader);

            string body =
                "• <b>Nhìn (Gaze Dwell 1.5s):</b> Giữ tâm ngắm màu xanh vào nút hoặc hành tinh để chọn.\n\n" +
                "• <b>Tay cầm Xbox / Bluetooth:</b> Left Stick di chuyển, Right Stick xoay góc nhìn, nút <b>A</b> chọn, nút <b>B</b> mở/đóng Menu.\n\n" +
                "• <b>Bàn phím PC:</b> <b>W A S D</b> di chuyển, <b>I J K L</b> xoay góc nhìn, <b>E / Space</b> chọn, <b>M</b> mở/đóng Menu.\n\n" +
                "• <b>Android Back:</b> Quay lại Hub hoặc Menu chính an toàn.";

            TMP_Text bodyTxt = CreateText(
                panel, "GuideBody", body,
                21f, FontStyles.Normal, PrimaryTextColor,
                new Vector2(0f, 15f), new Vector2(740f, 340f));
            bodyTxt.alignment = TextAlignmentOptions.Left;

            closeBtn = CreateRoundedButton(
                panel, "NutDongHuongDan", "ĐÓNG",
                new Vector2(0f, -235f), new Vector2(260f, 64f),
                ExitBtnColor, DestructiveBorderColor, 20f, out _);

            EnsureUiAnimator(overlayRoot, animOnEnable: false, deactivateOnHide: true).HidePanelImmediate();
        }

        private static void SetupJourneyExhibitPlacard()
        {
            const int gameplayLayer = 0;
            var journeyHud = UnityEngine.Object.FindFirstObjectByType<OrbitalJourneyHUD>(FindObjectsInactive.Include);
            if (journeyHud == null)
            {
                Debug.LogWarning("[ORBITAL] OrbitalJourneyHUD not found in KhongGianVR.unity.");
                return;
            }

            GameObject hudRoot = journeyHud.HudRoot != null ? journeyHud.HudRoot : journeyHud.gameObject;
            journeyHud.gameObject.layer = gameplayLayer;
            var canvasRect = journeyHud.GetComponent<RectTransform>();
            if (canvasRect != null)
            {
                canvasRect.localScale = new Vector3(0.0022f, 0.0022f, 0.0022f);
                canvasRect.sizeDelta = new Vector2(1920f, 1080f);
            }
            BoxCollider legacyCanvasBox = journeyHud.GetComponent<BoxCollider>();
            if (legacyCanvasBox != null)
            {
                UnityEngine.Object.DestroyImmediate(legacyCanvasBox);
            }

            hudRoot.layer = gameplayLayer;
            var rootRect = hudRoot.GetComponent<RectTransform>();
            if (rootRect != null)
            {
                if (!ReferenceEquals(hudRoot, journeyHud.gameObject))
                {
                    // Parent Canvas (BangDieuKhienHanhTrinh) carries 0.0022 World scale; keep child TheHanhTrinh at 1.0 to avoid double-scaling.
                    rootRect.localScale = Vector3.one;
                    rootRect.localRotation = Quaternion.identity;
                    rootRect.localPosition = Vector3.zero;
                    rootRect.anchorMin = Vector2.zero;
                    rootRect.anchorMax = Vector2.one;
                    rootRect.anchoredPosition = Vector2.zero;
                    rootRect.sizeDelta = Vector2.zero;
                }
                else
                {
                    rootRect.localScale = new Vector3(0.0022f, 0.0022f, 0.0022f);
                    rootRect.localRotation = Quaternion.identity;
                    rootRect.sizeDelta = new Vector2(1920f, 1080f);
                }
            }

            BoxCollider legacyHudBox = hudRoot.GetComponent<BoxCollider>();
            if (legacyHudBox != null)
            {
                UnityEngine.Object.DestroyImmediate(legacyHudBox);
            }

            for (int i = hudRoot.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(hudRoot.transform.GetChild(i).gameObject);
            }

            Image rootImg = hudRoot.GetComponent<Image>();
            if (rootImg != null) rootImg.enabled = false;

            // 1. Offset Exhibit Placard Container (~25 deg right, angled inward so planet is unobstructed)
            var frameGo = new GameObject("ExhibitPlacardFrame", typeof(RectTransform), typeof(CanvasGroup));
            frameGo.layer = gameplayLayer;
            var fullPanelGroup = frameGo.GetComponent<CanvasGroup>();
            fullPanelGroup.alpha = 1f;
            fullPanelGroup.interactable = true;
            fullPanelGroup.blocksRaycasts = true;
            var mainCard = frameGo.GetComponent<RectTransform>();
            mainCard.SetParent(hudRoot.transform, false);
            mainCard.localPosition = new Vector3(520f, 52f, -125f);
            mainCard.localRotation = Quaternion.Euler(0f, 25f, 0f);
            mainCard.sizeDelta = new Vector2(800f, 770f);

            // Top Header Pill (always visible when expanded; collapsed with frame for Sightseeing Mode)
            RectTransform headerPill = CreatePanelBox(
                mainCard, "PlacardHeaderPill",
                new Vector2(0f, 343f), new Vector2(800f, 84f),
                PanelGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);

            TMP_Text titleTxt = CreateText(
                headerPill, "DestinationTitle", "ĐIỂM DỪNG 6: SAO THỔ",
                32f, FontStyles.Bold | FontStyles.UpperCase, PrimaryTextColor,
                new Vector2(-94f, 0f), new Vector2(566f, 54f), gameplayLayer, TypographyRole.StationTitle);
            titleTxt.alignment = TextAlignmentOptions.Left;

            OrbitalGazeActionButton btnTogglePlacard = CreateGazeActionButton(
                headerPill, "NutAnHienBang", "ẨN BẢNG",
                new Vector2(298f, 0f), new Vector2(168f, 46f),
                CardGlassColor, CyanGlowColor, 17f, gameplayLayer);
            RectTransform hideEyeIcon = CreateVectorIconImage(
                btnTogglePlacard.transform, "EyeIcon", _iconEyeOffSprite, Vector2.zero, 22f, CyanGlowColor, gameplayLayer);
            ApplyPillStatusChipLayout(
                btnTogglePlacard.GetComponent<RectTransform>(),
                btnTogglePlacard.LabelText,
                hideEyeIcon,
                new Vector2(104f, 28f),
                iconFirst: false);

            // Collapsible Placard Body
            RectTransform bodyPanel = CreatePanelBox(
                mainCard, "PlacardBodyRoot",
                new Vector2(0f, -45f), new Vector2(800f, 690f),
                PanelGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);

            TMP_Text subtitleBannerTxt = CreateText(
                bodyPanel, "ExhibitSubtitle", "Hành tinh khí khổng lồ với hệ vành đai lộng lẫy nhất",
                18.5f, FontStyles.Normal, MutedTextColor,
                new Vector2(0f, 318f), new Vector2(756f, 32f), gameplayLayer, TypographyRole.BodyCard);
            subtitleBannerTxt.alignment = TextAlignmentOptions.Left;

            // Compact Topic + Context row (5 clean non-overlapping buttons)
            OrbitalGazeActionButton btnTopicOverview = CreateGazeActionButton(
                bodyPanel, "TabTongQuan", "TỔNG QUAN",
                new Vector2(-294f, 278f), new Vector2(138f, 36f),
                CardGlassColor, CyanBorderColor, 13.5f, gameplayLayer);
            OrbitalGazeActionButton btnTopicFeature = CreateGazeActionButton(
                bodyPanel, "TabDacDiem", "ĐẶC ĐIỂM",
                new Vector2(-148f, 278f), new Vector2(138f, 36f),
                CardGlassColor, CyanBorderColor, 13.5f, gameplayLayer);
            OrbitalGazeActionButton btnTopicScience = CreateGazeActionButton(
                bodyPanel, "TabKhoaHoc", "KHOA HỌC",
                new Vector2(-2f, 278f), new Vector2(138f, 36f),
                CardGlassColor, CyanBorderColor, 13.5f, gameplayLayer);
            OrbitalGazeActionButton btnMoonOrVp = CreateGazeActionButton(
                bodyPanel, "NutXemVeTinh", "GÓC NHÌN (1/3)",
                new Vector2(146f, 278f), new Vector2(144f, 36f),
                CardGlassColor, CyanGlowColor, 13f, gameplayLayer);
            OrbitalGazeActionButton btnEarthSurface = CreateGazeActionButton(
                bodyPanel, "NutCheDoNgayDem", "BAN NGÀY",
                new Vector2(294f, 278f), new Vector2(138f, 36f),
                CardGlassColor, CyanBorderColor, 13f, gameplayLayer);
            btnEarthSurface.gameObject.SetActive(false);

            TMP_Text propBadgeTxt = CreateText(
                bodyPanel, "PropBadge", string.Empty,
                15f, FontStyles.Bold, CyanGlowColor,
                new Vector2(-186f, 238f), new Vector2(368f, 30f), gameplayLayer, TypographyRole.ChipLabel);
            propBadgeTxt.alignment = TextAlignmentOptions.Left;

            RectTransform statusPillRect = CreatePanelBox(
                bodyPanel, "AudioStatusPill",
                new Vector2(192f, 238f), new Vector2(368f, 34f),
                OverlayGlassColor, CyanGlowColor, 1.5f, gameplayLayer);
            CanvasGroup statusPillGroup = statusPillRect.gameObject.AddComponent<CanvasGroup>();
            statusPillGroup.alpha = 0f;
            statusPillGroup.interactable = false;
            statusPillGroup.blocksRaycasts = false;
            RectTransform statusSpeakerIcon = CreateVectorIconImage(
                statusPillRect, "SpeakerIcon", _iconSpeakerSprite, Vector2.zero, 18f, CyanGlowColor, gameplayLayer);

            TMP_Text audioBadgeTxt = CreateText(
                statusPillRect, "AudioIndicator", "ĐANG PHÁT • 00:00 / 00:00",
                14f, FontStyles.Bold, CyanGlowColor,
                Vector2.zero, new Vector2(304f, 24f), gameplayLayer, TypographyRole.ChipLabel);
            audioBadgeTxt.alignment = TextAlignmentOptions.Center;
            ApplyPillStatusChipLayout(statusPillRect, audioBadgeTxt, statusSpeakerIcon, new Vector2(304f, 24f), iconFirst: true);

            // Compact 2x2 Info Grid ("THÔNG SỐ TRƯNG BÀY")
            CreateText(
                bodyPanel, "StatsTitle", "THÔNG SỐ TRƯNG BÀY",
                20f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 198f), new Vector2(756f, 28f), gameplayLayer, TypographyRole.SectionHeader).alignment = TextAlignmentOptions.Left;

            CreateCompactExhibitStatCard(bodyPanel, "CardDiameter", new Vector2(-190f, 130f), _iconDiameterSprite, true, out TMP_Text diameterVal, out TMP_Text diameterSub, gameplayLayer);
            CreateCompactExhibitStatCard(bodyPanel, "CardDistance", new Vector2(190f, 130f), _iconDistanceSprite, false, out TMP_Text distanceVal, out _, gameplayLayer);
            CreateCompactExhibitStatCard(bodyPanel, "CardOrbit", new Vector2(-190f, 24f), _iconOrbitSprite, false, out TMP_Text orbitVal, out _, gameplayLayer);
            CreateCompactExhibitStatCard(bodyPanel, "CardMoons", new Vector2(190f, 24f), _iconSatelliteSprite, false, out TMP_Text moonsVal, out _, gameplayLayer);

            // Highlights ("ĐIỂM NỔI BẬT ĐÁNG CHÚ Ý") - 3 concise bullet cards
            CreateText(
                bodyPanel, "HighlightsTitle", "ĐIỂM NỔI BẬT ĐÁNG CHÚ Ý",
                20f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, -40f), new Vector2(756f, 28f), gameplayLayer, TypographyRole.SectionHeader).alignment = TextAlignmentOptions.Left;

            var factCards = new TMP_Text[3];
            factCards[0] = CreateCompactFactCard(bodyPanel, "FactCard_0", new Vector2(0f, -90f), gameplayLayer);
            factCards[1] = CreateCompactFactCard(bodyPanel, "FactCard_1", new Vector2(0f, -162f), gameplayLayer);
            factCards[2] = CreateCompactFactCard(bodyPanel, "FactCard_2", new Vector2(0f, -234f), gameplayLayer);

            // Panel Footer Controls
            OrbitalGazeActionButton btnPrevPlanet = CreateGazeActionButton(
                bodyPanel, "NutHanhTinhTruoc", "TRƯỚC",
                new Vector2(-264f, -304f), new Vector2(192f, 60f),
                CardGlassColor, CyanBorderColor, 18f, gameplayLayer);
            AttachButtonLeadingVectorIcon(btnPrevPlanet.transform, btnPrevPlanet.LabelText, "ChevronLeftIcon", _iconChevronLeftSprite, -62f, 14f, 22f, Color.white, gameplayLayer);

            Color audioIdleColor = new Color(15f / 255f, 23f / 255f, 42f / 255f, 0.75f);
            Color audioPlayingColor = new Color(34f / 255f, 211f / 255f, 238f / 255f, 0.96f);
            OrbitalGazeActionButton btnAudio = CreateGazeActionButton(
                bodyPanel, "NutNgheThuyetMinh", "NGHE THUYẾT MINH",
                new Vector2(0f, -304f), new Vector2(298f, 62f),
                audioIdleColor, CyanGlowColor, 16f, gameplayLayer);
            var audioBtnSo = new SerializedObject(btnAudio);
            audioBtnSo.FindProperty("idleColor").colorValue = audioIdleColor;
            audioBtnSo.FindProperty("hoverColor").colorValue = CyanGlowColor;
            audioBtnSo.FindProperty("selectedColor").colorValue = audioPlayingColor;
            audioBtnSo.ApplyModifiedPropertiesWithoutUndo();

            if (btnAudio.LabelText != null)
            {
                btnAudio.LabelText.rectTransform.anchoredPosition = new Vector2(-14f, 2f);
                btnAudio.LabelText.rectTransform.sizeDelta = new Vector2(180f, 36f);
            }

            RectTransform audioIconRect = CreateVectorIconImage(
                btnAudio.transform, "ButtonIcon", _iconPlaySprite, new Vector2(-120f, 2f), 22f, Color.white, gameplayLayer);
            Image audioIconImg = audioIconRect.GetComponent<Image>();

            var waveformBars = new RectTransform[5];
            for (int b = 0; b < 5; b++)
            {
                var barGo = new GameObject($"WaveformBar_{b}", typeof(RectTransform), typeof(Image));
                barGo.layer = gameplayLayer;
                RectTransform barRect = barGo.GetComponent<RectTransform>();
                barRect.SetParent(btnAudio.transform, false);
                barRect.anchoredPosition = new Vector2(82f + b * 8f, 2f);
                barRect.sizeDelta = new Vector2(4f, 6f);
                Image barImg = barGo.GetComponent<Image>();
                barImg.sprite = _roundedSprite;
                barImg.color = new Color(1f, 1f, 1f, 0.35f);
                barImg.raycastTarget = false;
                waveformBars[b] = barRect;
            }

            var progBgGo = new GameObject("ProgressBarBg", typeof(RectTransform), typeof(Image));
            progBgGo.layer = gameplayLayer;
            RectTransform progBgRect = progBgGo.GetComponent<RectTransform>();
            progBgRect.SetParent(btnAudio.transform, false);
            progBgRect.anchoredPosition = new Vector2(0f, -26f);
            progBgRect.sizeDelta = new Vector2(268f, 5f);
            Image progBgImg = progBgGo.GetComponent<Image>();
            progBgImg.color = new Color(8f / 255f, 16f / 255f, 34f / 255f, 0.78f);
            progBgImg.raycastTarget = false;

            var progFillGo = new GameObject("ProgressFill", typeof(RectTransform), typeof(Image));
            progFillGo.layer = gameplayLayer;
            RectTransform progFillRect = progFillGo.GetComponent<RectTransform>();
            progFillRect.SetParent(progBgRect, false);
            progFillRect.anchorMin = Vector2.zero;
            progFillRect.anchorMax = Vector2.one;
            progFillRect.offsetMin = Vector2.zero;
            progFillRect.offsetMax = Vector2.zero;
            Image progFillImg = progFillGo.GetComponent<Image>();
            progFillImg.sprite = _roundedSprite;
            progFillImg.type = Image.Type.Filled;
            progFillImg.fillMethod = Image.FillMethod.Horizontal;
            progFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            progFillImg.fillAmount = 0f;
            progFillImg.color = new Color(186f / 255f, 244f / 255f, 255f / 255f, 1f);
            progFillImg.raycastTarget = false;

            OrbitalGazeActionButton btnNextPlanet = CreateGazeActionButton(
                bodyPanel, "NutHanhTinhTiep", "TIẾP",
                new Vector2(264f, -304f), new Vector2(192f, 60f),
                CardGlassColor, CyanBorderColor, 18f, gameplayLayer);
            if (btnNextPlanet.LabelText != null)
            {
                btnNextPlanet.LabelText.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
            }
            CreateVectorIconImage(btnNextPlanet.transform, "ChevronRightIcon", _iconChevronRightSprite, new Vector2(62f, 0f), 22f, Color.white, gameplayLayer);

            // 2. Independent Subtitle Bar (slim pill centered above balcony railing)
            RectTransform subtitlePill = CreatePanelBox(
                hudRoot.transform, "SubtitlePillBar",
                new Vector2(0f, -384f), new Vector2(1080f, 62f),
                OverlayGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            var subtitlePillImg = subtitlePill.GetComponent<Image>();
            if (subtitlePillImg != null && _pillChipSprite != null) subtitlePillImg.sprite = _pillChipSprite;
            CanvasGroup subtitleCanvasGroup = subtitlePill.gameObject.AddComponent<CanvasGroup>();
            subtitleCanvasGroup.alpha = 0f;
            subtitleCanvasGroup.interactable = false;
            subtitleCanvasGroup.blocksRaycasts = false;
            RectTransform subtitleSpeakerIcon = CreateVectorIconImage(
                subtitlePill, "SpeakerIcon", _iconSpeakerSprite, new Vector2(-502f, 0f), 24f, CyanGlowColor, gameplayLayer);

            TMP_Text subtitleLineTxt = CreateText(
                subtitlePill, "SubtitleLine", string.Empty,
                22.5f, FontStyles.Normal, PrimaryTextColor,
                new Vector2(18f, 0f), new Vector2(972f, 52f), gameplayLayer, TypographyRole.BodyCard);

            var subProgBgGo = new GameObject("SubtitleLineProgressBg", typeof(RectTransform), typeof(Image));
            subProgBgGo.layer = gameplayLayer;
            RectTransform subProgBgRect = subProgBgGo.GetComponent<RectTransform>();
            subProgBgRect.SetParent(subtitlePill, false);
            subProgBgRect.anchoredPosition = new Vector2(0f, -27f);
            subProgBgRect.sizeDelta = new Vector2(1040f, 3.5f);
            Image subProgBgImg = subProgBgGo.GetComponent<Image>();
            subProgBgImg.color = new Color(8f / 255f, 16f / 255f, 34f / 255f, 0.78f);
            subProgBgImg.raycastTarget = false;

            var subProgFillGo = new GameObject("SubtitleLineProgressFill", typeof(RectTransform), typeof(Image));
            subProgFillGo.layer = gameplayLayer;
            RectTransform subProgFillRect = subProgFillGo.GetComponent<RectTransform>();
            subProgFillRect.SetParent(subProgBgRect, false);
            subProgFillRect.anchorMin = Vector2.zero;
            subProgFillRect.anchorMax = Vector2.one;
            subProgFillRect.offsetMin = Vector2.zero;
            subProgFillRect.offsetMax = Vector2.zero;
            Image subProgFillImg = subProgFillGo.GetComponent<Image>();
            subProgFillImg.sprite = _roundedSprite;
            subProgFillImg.type = Image.Type.Filled;
            subProgFillImg.fillMethod = Image.FillMethod.Horizontal;
            subProgFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            subProgFillImg.fillAmount = 0f;
            subProgFillImg.color = CyanGlowColor;
            subProgFillImg.raycastTarget = false;

            // 3. Lower Navigation Dock (bottom edge of lower FOV)
            RectTransform lowerDock = CreatePanelBox(
                hudRoot.transform, "LowerIndependentDock",
                new Vector2(0f, -448f), new Vector2(880f, 58f),
                OverlayGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);

            OrbitalGazeActionButton btnReturnHub = CreateGazeActionButton(
                lowerDock, "NutQuayLaiSanhTour", "SẢNH TOUR",
                new Vector2(-272f, 0f), new Vector2(220f, 44f),
                CardGlassColor, CardBorderColor, 16f, gameplayLayer);

            OrbitalGazeActionButton btnCreatorDock = CreateGazeActionButton(
                lowerDock, "NutKienTaoHeMatTroi", "KIẾN TẠO HỆ MẶT TRỜI",
                new Vector2(0f, 0f), new Vector2(290f, 44f),
                CardGlassColor, CardBorderColor, 16f, gameplayLayer);

            OrbitalGazeActionButton btnVrSettingsDock = CreateGazeActionButton(
                lowerDock, "NutCaiDatVR", "CÀI ĐẶT VR",
                new Vector2(272f, 0f), new Vector2(220f, 44f),
                CardGlassColor, CardBorderColor, 16f, gameplayLayer);

            // Wire OrbitalJourneyHUD (preserving required existing slots)
            journeyHud.ConfigureReferences(
                hudRoot,
                null,
                titleTxt,
                null,
                null,
                null,
                subtitleLineTxt,
                propBadgeTxt,
                null,
                btnTopicOverview,
                btnTopicFeature,
                btnTopicScience,
                btnPrevPlanet,
                null,
                btnMoonOrVp,
                btnNextPlanet,
                btnReturnHub,
                btnAudio);
            journeyHud.ConfigureSurfaceModeControl(btnEarthSurface);
            journeyHud.ConfigureExhibitPlacard(
                subtitleBannerTxt,
                audioBadgeTxt,
                diameterVal,
                diameterSub,
                distanceVal,
                orbitVal,
                moonsVal,
                factCards,
                btnCreatorDock,
                btnVrSettingsDock,
                bodyPanel.gameObject,
                btnTogglePlacard,
                subtitlePill.gameObject);

            CanvasGroup hudCanvasGroup = journeyHud.GetComponent<CanvasGroup>();
            if (hudCanvasGroup == null)
            {
                hudCanvasGroup = journeyHud.gameObject.AddComponent<CanvasGroup>();
            }
            hudCanvasGroup.alpha = 1f;
            hudCanvasGroup.blocksRaycasts = true;
            hudCanvasGroup.interactable = true;

            VRLazyFollowPanel journeyLazyFollow = journeyHud.GetComponent<VRLazyFollowPanel>();
            if (journeyLazyFollow == null)
            {
                journeyLazyFollow = journeyHud.gameObject.AddComponent<VRLazyFollowPanel>();
            }

            // Keep Journey placard stationary in space where placed (no gaze lazy-follow or rotation drift), while preserving backface protection.
            journeyLazyFollow.Configure(
                distance: 2.3f,
                height: -0.1f,
                horizontalOffsetDeg: 0f,
                deadzoneDeg: 30f,
                posSpeed: 4.5f,
                rotSpeed: 4f,
                lazyFollow: false,
                billboarding: false,
                backfaceCulling: true,
                detector: null);
            journeyLazyFollow.SnapOnEnable = false;

            // 4. Compact Floating "HIỆN BẢNG" Pill Button for Museum Sightseeing Mode (independent of Subtitle/Dock)
            var collapsedContainerGo = new GameObject("CollapsedShowContainer", typeof(RectTransform), typeof(CanvasGroup));
            collapsedContainerGo.layer = gameplayLayer;
            RectTransform collapsedRect = collapsedContainerGo.GetComponent<RectTransform>();
            collapsedRect.SetParent(hudRoot.transform, false);
            collapsedRect.localPosition = new Vector3(520f, -278f, -125f);
            collapsedRect.localRotation = Quaternion.Euler(0f, 18f, 0f);
            collapsedRect.sizeDelta = new Vector2(198f, 52f);
            CanvasGroup collapsedGroup = collapsedContainerGo.GetComponent<CanvasGroup>();

            OrbitalGazeActionButton btnShowPlacard = CreateGazeActionButton(
                collapsedRect, "NutHienBangThuGon", "HIỆN BẢNG",
                Vector2.zero, new Vector2(198f, 52f),
                PanelGlassColor, CyanGlowColor, 18f, gameplayLayer);
            RectTransform showEyeIcon = CreateVectorIconImage(
                btnShowPlacard.transform, "EyeIcon", _iconEyeSprite, Vector2.zero, 22f, CyanGlowColor, gameplayLayer);
            ApplyPillStatusChipLayout(
                btnShowPlacard.GetComponent<RectTransform>(),
                btnShowPlacard.LabelText,
                showEyeIcon,
                new Vector2(132f, 30f),
                iconFirst: false);

            AudioSource toggleAudioSource = journeyHud.GetComponent<AudioSource>();
            if (toggleAudioSource == null)
            {
                toggleAudioSource = journeyHud.gameObject.AddComponent<AudioSource>();
            }
            toggleAudioSource.playOnAwake = false;
            toggleAudioSource.loop = false;
            toggleAudioSource.spatialBlend = 0f;

            AudioClip collapseClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/minimize_006.ogg");
            AudioClip expandClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/maximize_006.ogg");

            VRExhibitPanelToggle panelToggle = journeyHud.GetComponent<VRExhibitPanelToggle>();
            if (panelToggle == null)
            {
                panelToggle = journeyHud.gameObject.AddComponent<VRExhibitPanelToggle>();
            }
            panelToggle.Configure(
                fullPanelGroup,
                mainCard,
                collapsedGroup,
                collapsedRect,
                btnTogglePlacard,
                btnShowPlacard,
                journeyLazyFollow,
                toggleAudioSource,
                collapseClip,
                expandClip,
                0.2f);
            panelToggle.SetCollapsedImmediate(false);
            journeyHud.ConfigureExhibitPanelToggle(panelToggle);

            // 5. VRAudioTourController on Exhibit Placard (dedicated AudioSource separate from UI toggle SFX)
            var narrationAudioGo = new GameObject("NguonAmThuyetMinh", typeof(AudioSource));
            narrationAudioGo.layer = gameplayLayer;
            narrationAudioGo.transform.SetParent(hudRoot.transform, false);
            AudioSource narrationSource = narrationAudioGo.GetComponent<AudioSource>();
            narrationSource.enabled = true;
            narrationSource.mute = false;
            narrationSource.volume = 1f;
            narrationSource.playOnAwake = false;
            narrationSource.loop = false;
            narrationSource.spatialBlend = 0f;

            VRAudioTourController audioTour = journeyHud.GetComponent<VRAudioTourController>();
            if (audioTour == null)
            {
                audioTour = journeyHud.gameObject.AddComponent<VRAudioTourController>();
            }

            VRAutoSubtitleManager autoSubtitleMgr = subtitlePill.GetComponent<VRAutoSubtitleManager>();
            if (autoSubtitleMgr == null)
            {
                autoSubtitleMgr = subtitlePill.gameObject.AddComponent<VRAutoSubtitleManager>();
            }
            autoSubtitleMgr.Configure(
                narrationSource,
                audioTour,
                subtitleCanvasGroup,
                subtitleLineTxt,
                subtitleSpeakerIcon,
                subProgFillImg);

            audioTour.Configure(
                narrationSource,
                btnAudio,
                btnAudio.GetComponent<Button>(),
                btnAudio.GetComponent<Image>(),
                btnAudio.GetComponent<Outline>(),
                btnAudio.LabelText,
                audioIconImg,
                _iconPlaySprite != null ? _iconPlaySprite : _playIconSprite,
                _iconPauseSprite != null ? _iconPauseSprite : _pauseIconSprite,
                waveformBars,
                progFillImg,
                statusPillGroup,
                audioBadgeTxt,
                subtitleCanvasGroup,
                subtitleLineTxt,
                autoSubtitleMgr);
            journeyHud.ConfigureAudioTourController(audioTour);
            journeyHud.ConfigureAutoSubtitleManager(autoSubtitleMgr);

            EditorUtility.SetDirty(fullPanelGroup);
            EditorUtility.SetDirty(collapsedGroup);
            EditorUtility.SetDirty(statusPillGroup);
            EditorUtility.SetDirty(subtitleCanvasGroup);
            EditorUtility.SetDirty(toggleAudioSource);
            EditorUtility.SetDirty(narrationSource);
            EditorUtility.SetDirty(panelToggle);
            EditorUtility.SetDirty(autoSubtitleMgr);
            EditorUtility.SetDirty(audioTour);
            EditorUtility.SetDirty(hudCanvasGroup);
            EditorUtility.SetDirty(journeyLazyFollow);
            EditorUtility.SetDirty(journeyHud);
        }

        private static RectTransform CreateGeometricSpeakerIcon(Transform parent, Vector2 pos, int layer, float scale)
        {
            var rootGo = new GameObject("SpeakerIcon", typeof(RectTransform));
            rootGo.layer = layer;
            var rootRect = rootGo.GetComponent<RectTransform>();
            rootRect.SetParent(parent, false);
            rootRect.anchoredPosition = pos;
            rootRect.sizeDelta = new Vector2(24f, 20f);
            rootRect.localScale = new Vector3(scale, scale, 1f);

            var bodyGo = new GameObject("SpeakerBody", typeof(RectTransform), typeof(Image));
            bodyGo.layer = layer;
            var bodyRect = bodyGo.GetComponent<RectTransform>();
            bodyRect.SetParent(rootRect, false);
            bodyRect.anchoredPosition = new Vector2(-5f, 0f);
            bodyRect.sizeDelta = new Vector2(7f, 10f);
            var bodyImg = bodyGo.GetComponent<Image>();
            bodyImg.sprite = _roundedSprite;
            bodyImg.color = CyanGlowColor;
            bodyImg.raycastTarget = false;

            var coneGo = new GameObject("SpeakerCone", typeof(RectTransform), typeof(Image));
            coneGo.layer = layer;
            var coneRect = coneGo.GetComponent<RectTransform>();
            coneRect.SetParent(rootRect, false);
            coneRect.anchoredPosition = new Vector2(1f, 0f);
            coneRect.sizeDelta = new Vector2(8f, 16f);
            var coneImg = coneGo.GetComponent<Image>();
            coneImg.sprite = _roundedSprite;
            coneImg.color = CyanGlowColor;
            coneImg.raycastTarget = false;

            var waveGo = new GameObject("SpeakerWave", typeof(RectTransform), typeof(Image));
            waveGo.layer = layer;
            var waveRect = waveGo.GetComponent<RectTransform>();
            waveRect.SetParent(rootRect, false);
            waveRect.anchoredPosition = new Vector2(8f, 0f);
            waveRect.sizeDelta = new Vector2(8f, 16f);
            var waveImg = waveGo.GetComponent<Image>();
            waveImg.sprite = _ringSprite;
            waveImg.color = CyanGlowColor;
            waveImg.raycastTarget = false;
            return rootRect;
        }

        private static void CreateGeometricEyeIcon(Transform parent, Vector2 pos, int layer)
        {
            var eyeGo = new GameObject("EyeIcon", typeof(RectTransform));
            eyeGo.layer = layer;
            var eyeRect = eyeGo.GetComponent<RectTransform>();
            eyeRect.SetParent(parent, false);
            eyeRect.anchoredPosition = pos;
            eyeRect.sizeDelta = new Vector2(24f, 16f);

            var rimGo = new GameObject("EyeRim", typeof(RectTransform), typeof(Image));
            rimGo.layer = layer;
            var rimRect = rimGo.GetComponent<RectTransform>();
            rimRect.SetParent(eyeRect, false);
            rimRect.anchoredPosition = Vector2.zero;
            rimRect.sizeDelta = new Vector2(24f, 15f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = _ringSprite;
            rimImg.color = CyanGlowColor;
            rimImg.raycastTarget = false;

            var pupilGo = new GameObject("EyePupil", typeof(RectTransform), typeof(Image));
            pupilGo.layer = layer;
            var pupilRect = pupilGo.GetComponent<RectTransform>();
            pupilRect.SetParent(eyeRect, false);
            pupilRect.anchoredPosition = Vector2.zero;
            pupilRect.sizeDelta = new Vector2(8f, 8f);
            var pupilImg = pupilGo.GetComponent<Image>();
            pupilImg.sprite = _circleSprite;
            pupilImg.color = Color.white;
            pupilImg.raycastTarget = false;
        }

        private static void SetupPlanetInfoBackfaceGuard()
        {
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            if (infoPanel == null)
            {
                Debug.LogWarning("[ORBITAL] OrbitalPlanetInfoPanel not found in KhongGianVR.unity.");
                return;
            }

            CanvasGroup infoGroup = infoPanel.GetComponent<CanvasGroup>();
            if (infoGroup == null)
            {
                infoGroup = infoPanel.gameObject.AddComponent<CanvasGroup>();
            }
            infoGroup.alpha = 1f;
            infoGroup.blocksRaycasts = true;
            infoGroup.interactable = true;

            VRLazyFollowPanel infoBackfaceGuard = infoPanel.GetComponent<VRLazyFollowPanel>();
            if (infoBackfaceGuard == null)
            {
                infoBackfaceGuard = infoPanel.gameObject.AddComponent<VRLazyFollowPanel>();
            }

            infoBackfaceGuard.Configure(
                distance: 2.3f,
                height: -0.1f,
                horizontalOffsetDeg: 25f,
                deadzoneDeg: 30f,
                posSpeed: 4.5f,
                rotSpeed: 4f,
                lazyFollow: false,
                billboarding: false,
                backfaceCulling: true,
                detector: null);
            infoBackfaceGuard.SnapOnEnable = false;

            EditorUtility.SetDirty(infoGroup);
            EditorUtility.SetDirty(infoBackfaceGuard);
            EditorUtility.SetDirty(infoPanel);
        }

        private static void StylePlanetInfoPanelGlassmorphism()
        {
            var infoPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            if (infoPanel == null)
            {
                return;
            }

            Transform cardTf = infoPanel.transform.Find("TheThongTinHanhTinh");
            if (cardTf != null)
            {
                var cardRect = cardTf as RectTransform;
                var cardImg = cardTf.GetComponent<Image>();
                if (cardImg != null)
                {
                    if (_glassPanelSprite != null) cardImg.sprite = _glassPanelSprite;
                    cardImg.type = Image.Type.Sliced;
                    cardImg.color = PanelGlassColor;
                    EditorUtility.SetDirty(cardImg);
                }

                var outline = GetOrAdd<Outline>(cardTf.gameObject);
                outline.effectColor = CyanBorderColor;
                outline.effectDistance = new Vector2(1.5f, 1.5f);
                EditorUtility.SetDirty(outline);

                if (cardRect != null)
                {
                    AddHologramScanlineOverlay(cardRect, cardTf.gameObject.layer);
                }

                bool wasCardActive = cardTf.gameObject.activeSelf;
                var infoAnim = EnsureUiAnimator(cardTf.gameObject, animOnEnable: false, deactivateOnHide: true);
                if (!wasCardActive) infoAnim.HidePanelImmediate();
            }

            ApplyTextHierarchyColors(infoPanel.transform);

            if (infoPanel.StartJourneyInteractable != null)
            {
                var btnImg = infoPanel.StartJourneyInteractable.GetComponent<Image>();
                if (btnImg != null && _confirmGradientSprite != null)
                {
                    btnImg.sprite = _confirmGradientSprite;
                    btnImg.type = Image.Type.Sliced;
                    btnImg.color = Color.white;
                }
                ConfigureGazeButtonPalette(
                    infoPanel.StartJourneyInteractable,
                    Color.white,
                    new Color(0.92f, 1f, 0.96f, 1f),
                    Color.white,
                    VRMuseumThemeTokens.ActiveHighlightCyanTeal,
                    VRMuseumThemeTokens.DarkCtaText);
                AttachButtonFX(infoPanel.StartJourneyInteractable.gameObject, _activeUiAudioFeedback, infoPanel.gameObject.layer);
            }

            if (infoPanel.CloseInteractable != null)
            {
                var closeImg = infoPanel.CloseInteractable.GetComponent<Image>();
                if (closeImg != null)
                {
                    if (_roundedCardSprite != null) closeImg.sprite = _roundedCardSprite;
                    closeImg.type = Image.Type.Sliced;
                    closeImg.color = ExitBtnColor;
                }
                var closeOutline = GetOrAdd<Outline>(infoPanel.CloseInteractable.gameObject);
                closeOutline.effectColor = DestructiveBorderColor;
                closeOutline.effectDistance = new Vector2(1.2f, 1.2f);
                AttachButtonFX(infoPanel.CloseInteractable.gameObject, _activeUiAudioFeedback, infoPanel.gameObject.layer);
            }

            if (infoPanel.EarthSurfaceModeInteractable != null)
            {
                var surfImg = infoPanel.EarthSurfaceModeInteractable.GetComponent<Image>();
                if (surfImg != null && _roundedCardSprite != null)
                {
                    surfImg.sprite = _roundedCardSprite;
                    surfImg.type = Image.Type.Sliced;
                }
                ConfigureGazeButtonPalette(
                    infoPanel.EarthSurfaceModeInteractable,
                    CardGlassColor,
                    CyanGlowColor,
                    VRMuseumThemeTokens.ActiveHighlightCyanTeal,
                    CardBorderColor,
                    PrimaryTextColor);
                AttachButtonFX(infoPanel.EarthSurfaceModeInteractable.gameObject, _activeUiAudioFeedback, infoPanel.gameObject.layer);
            }

            EditorUtility.SetDirty(infoPanel);
        }

        private static void CreateCompactExhibitStatCard(
            Transform parent, string name, Vector2 pos, Sprite iconSprite, bool hasSubText,
            out TMP_Text mainTxt, out TMP_Text subTxt, int layer = UiLayer)
        {
            RectTransform card = CreatePanelBox(
                parent, name, pos, new Vector2(372f, 98f),
                CardGlassColor, CardBorderColor, 1f, layer);

            RectTransform iconBadge = CreatePanelBox(
                card, "IconBadge", new Vector2(-150f, 0f), new Vector2(46f, 46f),
                OverlayGlassColor, CyanGlowColor, 1f, layer);
            CreateVectorIconImage(iconBadge, "IconImage", iconSprite, Vector2.zero, 28f, CyanGlowColor, layer);

            if (hasSubText)
            {
                mainTxt = CreateText(
                    card, "MainText", string.Empty,
                    22.5f, FontStyles.Normal, PrimaryTextColor,
                    new Vector2(26f, 18f), new Vector2(292f, 36f), layer, TypographyRole.StatCard);
                mainTxt.alignment = TextAlignmentOptions.Left;

                subTxt = CreateText(
                    card, "SubText", string.Empty,
                    22f, FontStyles.Normal, MutedTextColor,
                    new Vector2(26f, -22f), new Vector2(292f, 30f), layer, TypographyRole.StatCard);
                subTxt.alignment = TextAlignmentOptions.Left;
            }
            else
            {
                mainTxt = CreateText(
                    card, "MainText", string.Empty,
                    22.5f, FontStyles.Normal, PrimaryTextColor,
                    new Vector2(26f, 0f), new Vector2(292f, 76f), layer, TypographyRole.StatCard);
                mainTxt.alignment = TextAlignmentOptions.Left;
                subTxt = null;
            }
        }

        private static TMP_Text CreateCompactFactCard(Transform parent, string name, Vector2 pos, int layer = UiLayer)
        {
            RectTransform card = CreatePanelBox(
                parent, name, pos, new Vector2(756f, 66f),
                CardGlassColor, CardBorderColor, 1f, layer);

            TMP_Text txt = CreateText(
                card, "FactText", string.Empty,
                22.5f, FontStyles.Normal, PrimaryTextColor,
                Vector2.zero, new Vector2(724f, 58f), layer, TypographyRole.BodyCard);
            txt.alignment = TextAlignmentOptions.Left;
            txt.overflowMode = TextOverflowModes.Truncate;
            return txt;
        }

        private static RectTransform CreateVectorIconImage(
            Transform parent, string name, Sprite sprite, Vector2 pos, float iconSize, Color tint, int layer)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = layer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = new Vector2(iconSize, iconSize);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = tint;
            img.raycastTarget = false;
            return rect;
        }

        private static void AttachButtonLeadingVectorIcon(
            Transform btnRoot, TMP_Text labelTmp, string iconName, Sprite sprite,
            float iconX, float labelShiftX, float iconSize, Color tint, int layer)
        {
            if (btnRoot == null) return;
            CreateVectorIconImage(btnRoot, iconName, sprite, new Vector2(iconX, 0f), iconSize, tint, layer);
            if (labelTmp != null)
            {
                RectTransform lblRect = labelTmp.rectTransform;
                lblRect.anchoredPosition = new Vector2(labelShiftX, 0f);
                float widthReduce = Mathf.Abs(labelShiftX) * 1.4f;
                lblRect.sizeDelta = new Vector2(Mathf.Max(60f, lblRect.sizeDelta.x - widthReduce), lblRect.sizeDelta.y);
            }
        }

        private static void ApplyPillStatusChipLayout(
            RectTransform chipRect, TMP_Text labelTmp, RectTransform iconRect,
            Vector2 labelPreferredSize, bool iconFirst)
        {
            if (chipRect == null) return;

            var bgImg = chipRect.GetComponent<Image>();
            if (bgImg != null && _pillChipSprite != null)
            {
                bgImg.sprite = _pillChipSprite;
                bgImg.type = Image.Type.Sliced;
            }

            var layout = GetOrAdd<HorizontalLayoutGroup>(chipRect.gameObject);
            layout.padding = new RectOffset(
                VRMuseumThemeTokens.StatusChipHorizontalPadding,
                VRMuseumThemeTokens.StatusChipHorizontalPadding,
                5,
                5);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            if (iconFirst)
            {
                if (iconRect != null) iconRect.SetAsFirstSibling();
                if (labelTmp != null) labelTmp.rectTransform.SetAsLastSibling();
            }
            else
            {
                if (labelTmp != null) labelTmp.rectTransform.SetAsFirstSibling();
                if (iconRect != null) iconRect.SetAsLastSibling();
            }

            if (labelTmp != null)
            {
                ApplyTypographyStyle(labelTmp, TypographyRole.ChipLabel);
                labelTmp.rectTransform.sizeDelta = labelPreferredSize;
                var le = GetOrAdd<LayoutElement>(labelTmp.gameObject);
                le.preferredWidth = labelPreferredSize.x;
                le.preferredHeight = labelPreferredSize.y;
            }

            if (iconRect != null)
            {
                var ile = GetOrAdd<LayoutElement>(iconRect.gameObject);
                ile.preferredWidth = iconRect.sizeDelta.x;
                ile.preferredHeight = iconRect.sizeDelta.y;
            }
        }

        private static OrbitalGazeActionButton CreateGazeActionButton(
            Transform parent, string name, string label,
            Vector2 pos, Vector2 size, Color bgColor, Color borderColor, float fontSize, int layer = UiLayer)
        {
            Button btn = CreateRoundedButton(parent, name, label, pos, size, bgColor, borderColor, fontSize, out TMP_Text tmpLabel, layer);
            var gazeBtn = btn.gameObject.AddComponent<OrbitalGazeActionButton>();
            var so = new SerializedObject(gazeBtn);
            so.FindProperty("backgroundGraphic").objectReferenceValue = btn.GetComponent<Image>();
            so.FindProperty("optionalPointerButton").objectReferenceValue = btn;
            so.FindProperty("labelText").objectReferenceValue = tmpLabel;
            so.FindProperty("idleColor").colorValue = bgColor;
            so.FindProperty("hoverColor").colorValue = new Color(
                Mathf.Min(1f, bgColor.r + 0.14f),
                Mathf.Min(1f, bgColor.g + 0.22f),
                Mathf.Min(1f, bgColor.b + 0.28f),
                1f);
            so.FindProperty("selectedColor").colorValue = new Color(0.08f, 0.56f, 0.68f, 1f);
            so.ApplyModifiedPropertiesWithoutUndo();
            AttachButtonFX(btn.gameObject, _activeUiAudioFeedback, layer);
            return gazeBtn;
        }

        private static void SetupSolarSystemWorkshopConsole()
        {
            const int gameplayLayer = 0;
            var creatorPanel = UnityEngine.Object.FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            if (creatorPanel == null)
            {
                Debug.LogWarning("[ORBITAL] OrbitalSolarSystemCreatorPanel not found in KhongGianVR.unity.");
                return;
            }

            GameObject panelRoot = creatorPanel.PanelRoot != null ? creatorPanel.PanelRoot : creatorPanel.gameObject;
            panelRoot.layer = gameplayLayer;
            var rootRect = panelRoot.GetComponent<RectTransform>();
            if (rootRect != null)
            {
                rootRect.localScale = new Vector3(0.00170f, 0.00170f, 0.00170f);
                rootRect.sizeDelta = new Vector2(1960f, 740f);
            }

            for (int i = panelRoot.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(panelRoot.transform.GetChild(i).gameObject);
            }

            Image rootImg = panelRoot.GetComponent<Image>();
            if (rootImg != null) rootImg.enabled = false;

            // 1. Top Console Banner
            RectTransform topBanner = CreatePanelBox(
                panelRoot.transform, "TieuDeXuongKienTao",
                new Vector2(0f, 318f), new Vector2(760f, 90f),
                PanelGlassColor, CyanGlowColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            TMP_Text titleTxt = CreateText(
                topBanner, "TitleText", "XƯỞNG KIẾN TẠO HỆ MẶT TRỜI",
                26f, FontStyles.Bold | FontStyles.UpperCase, PrimaryTextColor,
                new Vector2(0f, 16f), new Vector2(720f, 40f), gameplayLayer, TypographyRole.StationTitle);
            CreateText(
                topBanner, "SubtitleText", "CHẾ ĐỘ TƯƠNG TÁC • NHÓM 4",
                15.5f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, -20f), new Vector2(680f, 28f), gameplayLayer, TypographyRole.SectionHeader);

            // 2. Left Column ("CHỌN HÀNH TINH") - 2x4 Grid with miniature colored planet icons
            RectTransform leftCol = CreatePanelBox(
                panelRoot.transform, "CotChonHanhTinh",
                new Vector2(-620f, -10f), new Vector2(560f, 495f),
                PanelGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            leftCol.localRotation = Quaternion.Euler(0f, -12f, 0f);
            leftCol.localPosition = new Vector3(-620f, -10f, -45f);

            CreateText(
                leftCol, "LeftHeader", "CHỌN HÀNH TINH",
                18f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 214f), new Vector2(500f, 32f), gameplayLayer, TypographyRole.SectionHeader);

            (string label, Color col)[] planetMeta =
            {
                ("Sao Thủy", new Color(0.75f, 0.74f, 0.72f, 1f)),
                ("Sao Kim", new Color(0.92f, 0.78f, 0.52f, 1f)),
                ("Trái Đất", new Color(0.28f, 0.68f, 1.00f, 1f)),
                ("Sao Hỏa", new Color(0.92f, 0.42f, 0.28f, 1f)),
                ("Sao Mộc", new Color(0.88f, 0.72f, 0.55f, 1f)),
                ("Sao Thổ", new Color(0.94f, 0.85f, 0.62f, 1f)),
                ("Sao Thiên Vương", new Color(0.55f, 0.88f, 0.94f, 1f)),
                ("Sao Hải Vương", new Color(0.32f, 0.52f, 0.98f, 1f))
            };

            var planetButtons = new OrbitalGazeActionButton[8];
            for (int i = 0; i < 8; i++)
            {
                int colIdx = i % 2;
                int rowIdx = i / 2;
                float bx = colIdx == 0 ? -130f : 130f;
                float by = 136f - rowIdx * 102f;

                OrbitalGazeActionButton pBtn = CreateGazeActionButton(
                    leftCol, $"NutHanhTinh_{i}", planetMeta[i].label,
                    new Vector2(bx, by), new Vector2(244f, 88f),
                    CardGlassColor, CardBorderColor, 14.5f, gameplayLayer);

                if (pBtn.LabelText != null)
                {
                    pBtn.LabelText.rectTransform.anchoredPosition = new Vector2(20f, 0f);
                    pBtn.LabelText.rectTransform.sizeDelta = new Vector2(180f, 70f);
                    pBtn.LabelText.alignment = TextAlignmentOptions.Left;
                }

                CreateMiniDot(pBtn.transform, "PlanetMiniIcon", new Vector2(-88f, 0f), 30f, planetMeta[i].col);
                // Ensure dot also lives on gameplayLayer
                Transform dotTf = pBtn.transform.Find("PlanetMiniIcon");
                if (dotTf != null) dotTf.gameObject.layer = gameplayLayer;

                planetButtons[i] = pBtn;
            }

            // 3. Center Column ("THÔNG SỐ QUỸ ĐẠO") - 3 large Gaze-friendly glowing cyan horizontal sliders
            RectTransform centerCol = CreatePanelBox(
                panelRoot.transform, "CotThongSoQuyDao",
                new Vector2(0f, -10f), new Vector2(640f, 495f),
                PanelGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);

            CreateText(
                centerCol, "CenterHeader", "THÔNG SỐ QUỸ ĐẠO",
                18f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 218f), new Vector2(580f, 30f), gameplayLayer, TypographyRole.SectionHeader);

            TMP_Text selectedBanner = CreateText(
                centerCol, "SelectedPlanetBanner", "Đang tùy chỉnh: Trái Đất",
                14.5f, FontStyles.Normal, MutedTextColor,
                new Vector2(0f, 188f), new Vector2(600f, 26f), gameplayLayer);

            BuildWorkshopSnapSlider(
                centerCol, "SliderBanKinh", "Bán kính quỹ đạo", 108f, gameplayLayer,
                out TMP_Text radiusValTxt, out RectTransform radiusFill, out RectTransform radiusKnob, out OrbitalGazeActionButton[] radiusTicks);

            BuildWorkshopSnapSlider(
                centerCol, "SliderTocDo", "Tốc độ quay", -22f, gameplayLayer,
                out TMP_Text speedValTxt, out RectTransform speedFill, out RectTransform speedKnob, out OrbitalGazeActionButton[] speedTicks);

            BuildWorkshopSnapSlider(
                centerCol, "SliderKichThuoc", "Kích thước", -152f, gameplayLayer,
                out TMP_Text scaleValTxt, out RectTransform scaleFill, out RectTransform scaleKnob, out OrbitalGazeActionButton[] scaleTicks);

            // 4. Right Column (Actions) - 3 stacked wide buttons
            RectTransform rightCol = CreatePanelBox(
                panelRoot.transform, "CotHanhDongXuong",
                new Vector2(620f, -10f), new Vector2(560f, 495f),
                PanelGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            rightCol.localRotation = Quaternion.Euler(0f, 12f, 0f);
            rightCol.localPosition = new Vector3(620f, -10f, -45f);

            CreateText(
                rightCol, "RightHeader", "TÁC VỤ XƯỞNG",
                18f, FontStyles.UpperCase, CyanGlowColor,
                new Vector2(0f, 214f), new Vector2(500f, 32f), gameplayLayer, TypographyRole.SectionHeader);

            OrbitalGazeActionButton btnAddPlanet = CreateGazeActionButton(
                rightCol, "NutThemHanhTinh", "+ THÊM HÀNH TINH",
                new Vector2(0f, 112f), new Vector2(480f, 106f),
                Color.white, VRMuseumThemeTokens.ActiveHighlightCyanTeal, 21f, gameplayLayer);
            var addPlanetImg = btnAddPlanet.GetComponent<Image>();
            if (addPlanetImg != null && _confirmGradientSprite != null) addPlanetImg.sprite = _confirmGradientSprite;
            ConfigureGazeButtonPalette(
                btnAddPlanet,
                Color.white,
                new Color(0.92f, 1f, 0.96f, 1f),
                Color.white,
                VRMuseumThemeTokens.ActiveHighlightCyanTeal,
                VRMuseumThemeTokens.DarkCtaText);

            OrbitalGazeActionButton btnResetAll = CreateGazeActionButton(
                rightCol, "NutDatLaiXuong", "ĐẶT LẠI",
                new Vector2(0f, -18f), new Vector2(480f, 106f),
                CardGlassColor, CyanGlowColor, 21f, gameplayLayer);
            AttachButtonLeadingVectorIcon(btnResetAll.transform, btnResetAll.LabelText, "ResetIcon", _iconResetSprite, -110f, 14f, 26f, CyanGlowColor, gameplayLayer);

            OrbitalGazeActionButton btnReturnHub = CreateGazeActionButton(
                rightCol, "NutQuayLaiSanhXuong", "QUAY LẠI SẢNH",
                new Vector2(0f, -148f), new Vector2(480f, 106f),
                CardGlassColor, CardBorderColor, 21f, gameplayLayer);

            // 5. Bottom HUD Bar
            RectTransform bottomDock = CreatePanelBox(
                panelRoot.transform, "ThanhHUDXuong",
                new Vector2(0f, -312f), new Vector2(920f, 52f),
                OverlayGlassColor, CyanBorderColor, 1.5f, gameplayLayer, isMajorGlassPanel: true);
            CreateText(
                bottomDock, "BottomHint", "CHẾ ĐỘ VR CARDBOARD  •  NHÌN (GAZE) 1.5S ĐỂ CHỌN",
                17f, FontStyles.Bold, PrimaryTextColor,
                Vector2.zero, new Vector2(880f, 36f), gameplayLayer);

            creatorPanel.ConfigureReferences(
                panelRoot,
                titleTxt,
                selectedBanner,
                null,
                null,
                planetButtons,
                null,
                null,
                radiusValTxt,
                null,
                null,
                null,
                null,
                null,
                speedValTxt,
                null,
                null,
                null,
                btnReturnHub);

            creatorPanel.ConfigureWorkshopControls(
                radiusTicks, radiusFill, radiusKnob,
                speedTicks, speedFill, speedKnob,
                scaleTicks, scaleFill, scaleKnob,
                scaleValTxt,
                btnAddPlanet,
                btnResetAll);

            EnsureUiAnimator(panelRoot, animOnEnable: false, deactivateOnHide: true).HidePanelImmediate();
            creatorPanel.HidePanel();
            EditorUtility.SetDirty(creatorPanel);
        }

        private static void BuildWorkshopSnapSlider(
            Transform parent, string baseName, string caption, float centerY, int layer,
            out TMP_Text readoutText, out RectTransform fillRect, out RectTransform knobRect,
            out OrbitalGazeActionButton[] tickButtons)
        {
            const float trackWidth = 540f;

            TMP_Text lbl = CreateText(
                parent, $"{baseName}_Label", caption,
                16f, FontStyles.Bold, PrimaryTextColor,
                new Vector2(-135f, centerY + 34f), new Vector2(270f, 26f), layer);
            lbl.alignment = TextAlignmentOptions.Left;

            readoutText = CreateText(
                parent, $"{baseName}_Readout", "1.00x",
                16f, FontStyles.Bold, CyanGlowColor,
                new Vector2(135f, centerY + 34f), new Vector2(270f, 26f), layer);
            readoutText.alignment = TextAlignmentOptions.Right;

            // Track background
            RectTransform trackRect = CreatePanelBox(
                parent, $"{baseName}_Track",
                new Vector2(0f, centerY + 10f), new Vector2(trackWidth, 12f),
                OverlayGlassColor, CyanBorderColor, 1f, layer);

            // Glow fill bar anchored at left edge
            var fillGo = new GameObject($"{baseName}_Fill", typeof(RectTransform), typeof(Image));
            fillGo.layer = layer;
            fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.SetParent(trackRect, false);
            fillRect.anchorMin = new Vector2(0f, 0.5f);
            fillRect.anchorMax = new Vector2(0f, 0.5f);
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.anchoredPosition = Vector2.zero;
            fillRect.sizeDelta = new Vector2(180f, 12f);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = _roundedSprite;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = CyanGlowColor;
            fillImg.raycastTarget = false;

            // Circular glow knob
            var knobGo = new GameObject($"{baseName}_Knob", typeof(RectTransform), typeof(Image));
            knobGo.layer = layer;
            knobRect = knobGo.GetComponent<RectTransform>();
            knobRect.SetParent(trackRect, false);
            knobRect.anchoredPosition = new Vector2(-trackWidth * 0.5f + 180f, 0f);
            knobRect.sizeDelta = new Vector2(28f, 28f);
            var knobImg = knobGo.GetComponent<Image>();
            knobImg.sprite = _circleSprite;
            knobImg.color = Color.white;
            knobImg.raycastTarget = false;

            // 4 Gaze-friendly snap ticks (0.5x, 1x, 2x, 5x) cleanly spaced below track
            string[] tickLabels = { "0.5x", "1x", "2x", "5x" };
            tickButtons = new OrbitalGazeActionButton[4];
            for (int i = 0; i < 4; i++)
            {
                float tx = -202.5f + i * 135f;
                tickButtons[i] = CreateGazeActionButton(
                    parent, $"{baseName}_Tick_{i}", tickLabels[i],
                    new Vector2(tx, centerY - 26f), new Vector2(122f, 40f),
                    CardGlassColor, CardBorderColor, 14f, layer);
            }
        }

        private static void SetupCyanReticle()
        {
            GameObject reticleCanvas = GameObject.Find("ReticleCanvas");
            if (reticleCanvas == null) return;

            Image[] images = reticleCanvas.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image img = images[i];
                if (img == null) continue;
                string lower = img.gameObject.name.ToLowerInvariant();
                if (lower.Contains("ring") || lower.Contains("vong") || lower.Contains("progress") || lower.Contains("fill"))
                {
                    if (_ringSprite != null) img.sprite = _ringSprite;
                    img.color = CyanGlowColor;
                }
                else
                {
                    if (_circleSprite != null) img.sprite = _circleSprite;
                    img.color = CyanGlowColor;
                }
                EditorUtility.SetDirty(img);
            }
        }

        private static RectTransform CreatePanelBox(
            Transform parent, string name, Vector2 pos, Vector2 size,
            Color fillColor, Color borderColor, float borderThickness, int layer = UiLayer, bool isMajorGlassPanel = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = layer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = isMajorGlassPanel && _glassPanelSprite != null ? _glassPanelSprite : _roundedSprite;
            img.type = Image.Type.Sliced;
            img.color = fillColor;
            img.raycastTarget = false;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(borderThickness, borderThickness);

            if (isMajorGlassPanel)
            {
                AddHologramScanlineOverlay(rect, layer);
            }

            return rect;
        }

        private static void AddHologramScanlineOverlay(RectTransform parent, int layer)
        {
            if (parent == null || _scanlineTexture == null)
            {
                return;
            }

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform ch = parent.GetChild(i);
                if (ch != null && ch.name == "ScanlineOverlay")
                {
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
                }
            }

            var scanGo = new GameObject("ScanlineOverlay", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
            scanGo.layer = layer;
            var scanLayout = scanGo.GetComponent<LayoutElement>();
            scanLayout.ignoreLayout = true;
            var scanRect = scanGo.GetComponent<RectTransform>();
            scanRect.SetParent(parent, false);
            scanRect.anchorMin = Vector2.zero;
            scanRect.anchorMax = Vector2.one;
            scanRect.offsetMin = Vector2.zero;
            scanRect.offsetMax = Vector2.zero;
            scanRect.SetAsFirstSibling();

            var raw = scanGo.GetComponent<RawImage>();
            raw.texture = _scanlineTexture;
            raw.color = VRMuseumThemeTokens.ScanlineOverlayTint;
            float tilesY = Mathf.Max(4f, Mathf.Abs(parent.sizeDelta.y) / 14f);
            raw.uvRect = new Rect(0f, 0f, 1f, tilesY);
            raw.raycastTarget = false;
        }

        private static void ConfigureGazeButtonPalette(
            OrbitalGazeActionButton gazeBtn,
            Color idleColor,
            Color hoverColor,
            Color selectedColor,
            Color borderColor,
            Color labelColor)
        {
            if (gazeBtn == null)
            {
                return;
            }

            var so = new SerializedObject(gazeBtn);
            var idleProp = so.FindProperty("idleColor");
            var hoverProp = so.FindProperty("hoverColor");
            var selectedProp = so.FindProperty("selectedColor");
            if (idleProp != null) idleProp.colorValue = idleColor;
            if (hoverProp != null) hoverProp.colorValue = hoverColor;
            if (selectedProp != null) selectedProp.colorValue = selectedColor;
            so.ApplyModifiedPropertiesWithoutUndo();

            var img = gazeBtn.GetComponent<Image>();
            if (img != null) img.color = idleColor;

            var outline = GetOrAdd<Outline>(gazeBtn.gameObject);
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(1.5f, 1.5f);

            if (gazeBtn.LabelText != null)
            {
                gazeBtn.LabelText.color = labelColor;
            }
            EditorUtility.SetDirty(gazeBtn);
        }

        private static void ApplyTextHierarchyColors(Transform root)
        {
            if (root == null) return;
            TMP_Text[] labels = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                TMP_Text t = labels[i];
                if (t == null) continue;
                string lower = t.gameObject.name.ToLowerInvariant();
                if (lower.Contains("title") || lower.Contains("tieude"))
                {
                    ApplyTypographyStyle(t, TypographyRole.StationTitle, PrimaryTextColor);
                }
                else if (lower.Contains("header") || lower.Contains("accent"))
                {
                    ApplyTypographyStyle(t, TypographyRole.SectionHeader, CyanGlowColor);
                }
                else if (lower.Contains("footer") || lower.Contains("subtitle") || lower.Contains("subtext") || lower.Contains("secondary"))
                {
                    ApplyTypographyStyle(t, TypographyRole.BodyCard, MutedTextColor);
                }
                else
                {
                    ApplyTypographyStyle(t, TypographyRole.BodyCard, t.color == Color.white ? PrimaryTextColor : t.color);
                }
                EditorUtility.SetDirty(t);
            }
        }

        private static Button CreateRoundedButton(
            Transform parent, string name, string label,
            Vector2 pos, Vector2 size, Color bgColor, Color borderColor,
            float fontSize, out TMP_Text tmpLabel, int layer = UiLayer)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(BoxCollider));
            go.layer = layer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = _roundedCardSprite != null ? _roundedCardSprite : _roundedSprite;
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = borderColor;
            outline.effectDistance = new Vector2(1.5f, 1.5f);

            var btn = go.GetComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0.88f, 0.97f, 1f, 1f);
            cb.selectedColor = new Color(0.82f, 0.97f, 1f, 1f);
            cb.pressedColor = new Color(0.70f, 0.91f, 1f, 1f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;

            var col = go.GetComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 14f);
            col.isTrigger = false;

            tmpLabel = CreateText(
                rect, "Label", label, fontSize, FontStyles.Bold, PrimaryTextColor,
                Vector2.zero, new Vector2(size.x - 28f, size.y - 16f), layer);
            AttachButtonFX(go, _activeUiAudioFeedback, layer);
            return btn;
        }

        private static TMP_Text CreateText(
            Transform parent, string name, string text,
            float size, FontStyles style, Color color,
            Vector2 pos, Vector2 boxSize, int layer = UiLayer,
            TypographyRole role = TypographyRole.BodyCard)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = layer;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = pos;
            rect.sizeDelta = boxSize;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            ApplyTypographyStyle(tmp, role, color);
            if ((style & FontStyles.Bold) != 0)
            {
                tmp.fontStyle |= FontStyles.Bold;
                tmp.fontWeight = FontWeight.Bold;
            }
            if ((style & FontStyles.UpperCase) != 0)
            {
                tmp.fontStyle |= FontStyles.UpperCase;
            }
            return tmp;
        }

        private static void ApplyTypographyStyle(TMP_Text tmp, TypographyRole role, Color? overrideColor = null)
        {
            if (tmp == null) return;

            if (_vietnameseFont != null)
            {
                tmp.font = _vietnameseFont;
            }

            switch (role)
            {
                case TypographyRole.StationTitle:
                    if (_headerGlowMat != null) tmp.fontSharedMaterial = _headerGlowMat;
                    tmp.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
                    tmp.fontWeight = FontWeight.Bold;
                    tmp.characterSpacing = 1f;
                    tmp.lineSpacing = 8f;
                    tmp.color = overrideColor ?? PrimaryTextColor;
                    break;

                case TypographyRole.SectionHeader:
                    if (_bodyCleanMat != null) tmp.fontSharedMaterial = _bodyCleanMat;
                    tmp.fontStyle = FontStyles.UpperCase;
                    tmp.fontWeight = FontWeight.SemiBold;
                    tmp.characterSpacing = VRMuseumThemeTokens.SectionHeaderCharacterSpacing;
                    tmp.lineSpacing = 8f;
                    tmp.color = overrideColor ?? CyanGlowColor;
                    break;

                case TypographyRole.StatCard:
                    if (_bodyCleanMat != null) tmp.fontSharedMaterial = _bodyCleanMat;
                    tmp.fontStyle = FontStyles.Normal;
                    tmp.fontWeight = FontWeight.Medium;
                    tmp.characterSpacing = 0f;
                    tmp.lineSpacing = VRMuseumThemeTokens.BodyTmpLineSpacing;
                    tmp.overflowMode = TextOverflowModes.Ellipsis;
                    tmp.color = overrideColor ?? PrimaryTextColor;
                    break;

                case TypographyRole.ChipLabel:
                case TypographyRole.ButtonLabel:
                    if (_bodyCleanMat != null) tmp.fontSharedMaterial = _bodyCleanMat;
                    tmp.fontStyle = FontStyles.Bold;
                    tmp.fontWeight = FontWeight.SemiBold;
                    tmp.characterSpacing = 0.5f;
                    tmp.lineSpacing = 6f;
                    if (overrideColor.HasValue) tmp.color = overrideColor.Value;
                    break;

                case TypographyRole.BodyCard:
                default:
                    if (_bodyCleanMat != null) tmp.fontSharedMaterial = _bodyCleanMat;
                    tmp.fontStyle = FontStyles.Normal;
                    tmp.fontWeight = FontWeight.Regular;
                    tmp.characterSpacing = 0f;
                    tmp.lineSpacing = VRMuseumThemeTokens.BodyTmpLineSpacing;
                    if (overrideColor.HasValue) tmp.color = overrideColor.Value;
                    break;
            }
        }

        private static void ConvertLegacyUiTextInActiveScene()
        {
            UnityEngine.UI.Text[] legacyTexts =
                UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int converted = 0;

            for (int i = 0; i < legacyTexts.Length; i++)
            {
                UnityEngine.UI.Text legacy = legacyTexts[i];
                if (legacy == null) continue;

                GameObject go = legacy.gameObject;
                string txt = legacy.text;
                float size = Mathf.Max(14f, legacy.fontSize);
                Color col = legacy.color;
                FontStyle oldStyle = legacy.fontStyle;
                TextAnchor alignment = legacy.alignment;
                bool raycast = legacy.raycastTarget;
                bool wrap = legacy.horizontalOverflow == HorizontalWrapMode.Wrap;

                UnityEngine.Object.DestroyImmediate(legacy);

                var tmp = go.AddComponent<TextMeshProUGUI>();
                tmp.text = txt;
                tmp.fontSize = size;
                tmp.alignment = MapTextAnchor(alignment);
                tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                tmp.raycastTarget = raycast;
                ApplyTypographyStyle(tmp, TypographyRole.BodyCard, col);
                if (oldStyle == FontStyle.Bold || oldStyle == FontStyle.BoldAndItalic)
                {
                    tmp.fontStyle |= FontStyles.Bold;
                }
                EditorUtility.SetDirty(tmp);
                converted++;
            }

            if (converted > 0)
            {
                Debug.Log($"[ORBITAL] Converted {converted} legacy UI.Text component(s) to TextMeshProUGUI.");
            }
        }

        private static TextAlignmentOptions MapTextAnchor(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Center;
            }
        }

        private static void ApplySceneWideTmpStandardization(bool isPreFlightScene)
        {
            TMP_Text[] allTexts =
                UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < allTexts.Length; i++)
            {
                TMP_Text t = allTexts[i];
                if (t == null) continue;

                string goName = t.gameObject.name;
                bool isGlowHeader =
                    goName == "DestinationTitle" ||
                    goName == "TieuDeChinh" ||
                    goName == "TitleText" ||
                    goName == "TieuDeHanhTinh" ||
                    (isPreFlightScene && goName == "TieuDeBang");

                if (_vietnameseFont != null && t.font != _vietnameseFont)
                {
                    t.font = _vietnameseFont;
                }

                if (isGlowHeader)
                {
                    if (_headerGlowMat != null)
                    {
                        t.fontSharedMaterial = _headerGlowMat;
                    }
                    t.fontStyle |= FontStyles.Bold | FontStyles.UpperCase;
                    t.fontWeight = FontWeight.Bold;
                }
                else if (_bodyCleanMat != null)
                {
                    t.fontSharedMaterial = _bodyCleanMat;
                }

                EditorUtility.SetDirty(t);
            }
        }

        private static void WireVerticalNav(Button top, Button mid, Button bottom)
        {
            if (top == null || mid == null || bottom == null) return;
            SetExplicitNav(top, null, mid);
            SetExplicitNav(mid, top, bottom);
            SetExplicitNav(bottom, mid, null);
        }

        private static void SetExplicitNav(Button btn, Selectable up, Selectable down)
        {
            Navigation nav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = up,
                selectOnDown = down
            };
            btn.navigation = nav;
        }

        private const string SpriteFolder = "Assets/ORBITAL/UI/Sprites";

        private static void EnsureSpritesAndFont()
        {
            if (_vietnameseFont == null)
            {
                _vietnameseFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VRMuseumThemeTokens.VietnameseFontAssetPath);
                if (_vietnameseFont == null)
                {
                    string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset");
                    if (guids.Length > 0)
                    {
                        _vietnameseFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    }
                }
            }

            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/UI"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL", "UI");
            }
            if (!AssetDatabase.IsValidFolder(SpriteFolder))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL/UI", "Sprites");
            }
            if (!AssetDatabase.IsValidFolder(VRMuseumThemeTokens.IconFolderPath))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL/UI", "Icons");
            }

            EnsureTmpMaterialPresets();

            _glassPanelSprite = EnsureGlassGradient9SliceSprite($"{SpriteFolder}/MuseumGlassPanel9Slice.png", 128, 22, 24, isConfirmGradient: false);
            _roundedCardSprite = EnsureGlassGradient9SliceSprite($"{SpriteFolder}/MuseumRoundedCard9Slice.png", 128, 16, 18, isConfirmGradient: false);
            _confirmGradientSprite = EnsureGlassGradient9SliceSprite($"{SpriteFolder}/MuseumConfirmGradient9Slice.png", 128, 18, 20, isConfirmGradient: true);
            _pillChipSprite = EnsurePillChipSprite(VRMuseumThemeTokens.PillChipSpritePath);
            _scanlineTexture = EnsureScanlineTexture($"{SpriteFolder}/MuseumScanlineOverlay.png");
            _roundedSprite = _roundedCardSprite;
            _circleSprite = EnsurePngSprite($"{SpriteFolder}/MuseumCircle.png", 64, 0, isRoundedRect: false, isFilledCircle: true);
            _ringSprite = EnsurePngSprite($"{SpriteFolder}/MuseumRing.png", 64, 0, isRoundedRect: false, isFilledCircle: false);
            _playIconSprite = EnsureAudioIconSprite($"{SpriteFolder}/MuseumPlayIcon.png", isPlayTriangle: true);
            _pauseIconSprite = EnsureAudioIconSprite($"{SpriteFolder}/MuseumPauseIcon.png", isPlayTriangle: false);

            EnsureVectorIconSprites();
            EnsureExistingUiIconsMipmappedAndTrilinear();
        }

        private static void EnsureTmpMaterialPresets()
        {
            if (_vietnameseFont == null)
            {
                Debug.LogError("[ORBITAL] Inter-Vietnamese SDF font asset is missing; cannot create TMP material presets.");
                return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/Fonts"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL", "Fonts");
            }
            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/Fonts/Materials"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL/Fonts", "Materials");
            }

            Material srcMat = _vietnameseFont.material;
            Texture atlasTex = _vietnameseFont.atlasTexture;

            Shader fullSdfShader = Shader.Find("TextMeshPro/Distance Field")
                ?? AssetDatabase.LoadAssetAtPath<Shader>("Assets/TextMesh Pro/Shaders/TMP_SDF.shader");
            Shader mobileSdfShader = Shader.Find("TextMeshPro/Mobile/Distance Field")
                ?? AssetDatabase.LoadAssetAtPath<Shader>("Assets/TextMesh Pro/Shaders/TMP_SDF-Mobile.shader");

            if (fullSdfShader == null)
            {
                Debug.LogError("[ORBITAL] TextMeshPro/Distance Field shader not found.");
            }
            if (mobileSdfShader == null)
            {
                Debug.LogError("[ORBITAL] TextMeshPro/Mobile/Distance Field shader not found.");
            }

            // 1. TMP_Header_Glow.mat
            _headerGlowMat = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.HeaderGlowMaterialPath);
            if (_headerGlowMat == null && fullSdfShader != null)
            {
                _headerGlowMat = new Material(fullSdfShader);
                AssetDatabase.CreateAsset(_headerGlowMat, VRMuseumThemeTokens.HeaderGlowMaterialPath);
            }
            if (_headerGlowMat != null)
            {
                if (fullSdfShader != null) _headerGlowMat.shader = fullSdfShader;
                CopySdfFontMaterialProperties(srcMat, atlasTex, _headerGlowMat);
                _headerGlowMat.SetColor("_FaceColor", Color.white);
                _headerGlowMat.SetFloat("_FaceDilate", VRMuseumThemeTokens.HeaderFaceDilate);
                _headerGlowMat.SetFloat("_OutlineWidth", 0f);
                _headerGlowMat.SetFloat("_OutlineSoftness", 0.01f);
                _headerGlowMat.EnableKeyword("GLOW_ON");
                _headerGlowMat.SetColor("_GlowColor", VRMuseumThemeTokens.HeaderGlowColor);
                _headerGlowMat.SetFloat("_GlowPower", VRMuseumThemeTokens.HeaderGlowPower);
                _headerGlowMat.SetFloat("_GlowOuter", VRMuseumThemeTokens.HeaderGlowOuter);
                _headerGlowMat.SetFloat("_GlowInner", VRMuseumThemeTokens.HeaderGlowInner);
                _headerGlowMat.SetFloat("_GlowOffset", 0f);
                EditorUtility.SetDirty(_headerGlowMat);
            }

            // 2. TMP_Body_Clean.mat
            _bodyCleanMat = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.BodyCleanMaterialPath);
            if (_bodyCleanMat == null && mobileSdfShader != null)
            {
                _bodyCleanMat = new Material(mobileSdfShader);
                AssetDatabase.CreateAsset(_bodyCleanMat, VRMuseumThemeTokens.BodyCleanMaterialPath);
            }
            if (_bodyCleanMat != null)
            {
                if (mobileSdfShader != null) _bodyCleanMat.shader = mobileSdfShader;
                CopySdfFontMaterialProperties(srcMat, atlasTex, _bodyCleanMat);
                _bodyCleanMat.DisableKeyword("GLOW_ON");
                _bodyCleanMat.DisableKeyword("OUTLINE_ON");
                _bodyCleanMat.DisableKeyword("UNDERLAY_ON");
                _bodyCleanMat.SetColor("_FaceColor", Color.white);
                _bodyCleanMat.SetFloat("_FaceDilate", VRMuseumThemeTokens.BodyCleanFaceDilate);
                _bodyCleanMat.SetFloat("_OutlineWidth", 0f);
                _bodyCleanMat.SetFloat("_OutlineSoftness", VRMuseumThemeTokens.BodyCleanSoftness);
                EditorUtility.SetDirty(_bodyCleanMat);
            }

            AssetDatabase.SaveAssets();
        }

        private static void CopySdfFontMaterialProperties(Material srcMat, Texture atlasTex, Material dstMat)
        {
            if (dstMat == null) return;
            if (atlasTex != null && dstMat.HasProperty("_MainTex"))
            {
                dstMat.SetTexture("_MainTex", atlasTex);
            }
            if (srcMat == null) return;

            string[] floatProps =
            {
                "_TextureWidth", "_TextureHeight", "_GradientScale",
                "_ScaleRatioA", "_ScaleRatioB", "_ScaleRatioC",
                "_WeightNormal", "_WeightBold", "_PerspectiveFilter",
                "_CullMode", "_VertexOffsetX", "_VertexOffsetY",
                "_MaskSoftnessX", "_MaskSoftnessY",
                "_Stencil", "_StencilComp", "_StencilOp", "_StencilReadMask", "_StencilWriteMask",
                "_ColorMask"
            };
            for (int i = 0; i < floatProps.Length; i++)
            {
                string prop = floatProps[i];
                if (srcMat.HasProperty(prop) && dstMat.HasProperty(prop))
                {
                    dstMat.SetFloat(prop, srcMat.GetFloat(prop));
                }
            }
            if (srcMat.HasProperty("_ClipRect") && dstMat.HasProperty("_ClipRect"))
            {
                dstMat.SetVector("_ClipRect", srcMat.GetVector("_ClipRect"));
            }
        }

        private static Sprite EnsurePillChipSprite(string assetPath)
        {
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            var existingImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (existing != null &&
                existingImporter != null &&
                existingImporter.textureType == TextureImporterType.Sprite &&
                existingImporter.mipmapEnabled &&
                existingImporter.filterMode == FilterMode.Trilinear &&
                existingImporter.spriteBorder.x >= 30f)
            {
                return existing;
            }

            const int w = 128;
            const int h = 64;
            const int radius = 31;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float lum = Mathf.Lerp(0.86f, 1.00f, v);
                Color baseCol = new Color(lum, Mathf.Min(1f, lum * 1.03f), Mathf.Min(1f, lum * 1.08f), 1f);
                for (int x = 0; x < w; x++)
                {
                    int dx = Math.Max(0, Math.Max(radius - x, x - (w - 1 - radius)));
                    int dy = Math.Max(0, Math.Max(radius - y, y - (h - 1 - radius)));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    baseCol.a = Mathf.Clamp01(radius + 0.5f - dist);
                    tex.SetPixel(x, y, baseCol);
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.spriteBorder = new Vector4(31f, 16f, 31f, 16f);
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static void EnsureVectorIconSprites()
        {
            const string dir = VRMuseumThemeTokens.IconFolderPath;
            _iconPlaySprite = Generate2PxVectorIcon($"{dir}/Icon_Play.png", IconDistPlay);
            _iconPauseSprite = Generate2PxVectorIcon($"{dir}/Icon_Pause.png", IconDistPause);
            _iconSpeakerSprite = Generate2PxVectorIcon($"{dir}/Icon_Speaker.png", IconDistSpeaker);
            _iconEyeSprite = Generate2PxVectorIcon($"{dir}/Icon_Eye.png", IconDistEye);
            _iconEyeOffSprite = Generate2PxVectorIcon($"{dir}/Icon_EyeOff.png", IconDistEyeOff);
            _iconDiameterSprite = Generate2PxVectorIcon($"{dir}/Icon_Diameter.png", IconDistDiameter);
            _iconDistanceSprite = Generate2PxVectorIcon($"{dir}/Icon_Distance.png", IconDistDistance);
            _iconOrbitSprite = Generate2PxVectorIcon($"{dir}/Icon_Orbit.png", IconDistOrbit);
            _iconSatelliteSprite = Generate2PxVectorIcon($"{dir}/Icon_Satellite.png", IconDistSatellite);
            _iconListSprite = Generate2PxVectorIcon($"{dir}/Icon_List.png", IconDistList);
            _iconGearSprite = Generate2PxVectorIcon($"{dir}/Icon_Gear.png", IconDistGear);
            _iconWrenchSprite = Generate2PxVectorIcon($"{dir}/Icon_Wrench.png", IconDistWrench);
            _iconChevronLeftSprite = Generate2PxVectorIcon($"{dir}/Icon_ChevronLeft.png", IconDistChevronLeft);
            _iconChevronRightSprite = Generate2PxVectorIcon($"{dir}/Icon_ChevronRight.png", IconDistChevronRight);
            _iconResetSprite = Generate2PxVectorIcon($"{dir}/Icon_Reset.png", IconDistReset);
        }

        private static void EnsureExistingUiIconsMipmappedAndTrilinear()
        {
            string[] existingIcons =
            {
                $"{SpriteFolder}/MuseumPlayIcon.png",
                $"{SpriteFolder}/MuseumPauseIcon.png",
                "Assets/ORBITAL/Textures/UI/icon_credits_star.png",
                "Assets/ORBITAL/Textures/UI/icon_device_radar.png",
                "Assets/ORBITAL/Textures/UI/icon_gamepad.png",
                "Assets/ORBITAL/Textures/UI/icon_guide_compass.png",
                "Assets/ORBITAL/Textures/UI/icon_headset_vr.png",
                "Assets/ORBITAL/Textures/UI/icon_launch_orbit.png"
            };

            for (int i = 0; i < existingIcons.Length; i++)
            {
                var importer = AssetImporter.GetAtPath(existingIcons[i]) as TextureImporter;
                if (importer == null) continue;
                bool dirty = !importer.mipmapEnabled || importer.filterMode != FilterMode.Trilinear || importer.anisoLevel < 4;
                if (dirty)
                {
                    importer.mipmapEnabled = true;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.anisoLevel = 4;
                    importer.SaveAndReimport();
                }
            }
        }

        private static Sprite Generate2PxVectorIcon(string assetPath, Func<Vector2, float> signedStrokeDist)
        {
            const int size = 128;
            const float halfStrokePx = 4.0f; // 8px stroke on 128px grid == uniform 2px stroke at 32px UI size
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = signedStrokeDist(p);
                    float alpha = Mathf.Clamp01((halfStrokePx - d) + 0.75f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 256;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float denom = Vector2.Dot(ba, ba);
            float h = denom > 1e-5f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float SdCircleStroke(Vector2 p, Vector2 center, float radius)
        {
            return Mathf.Abs(Vector2.Distance(p, center) - radius);
        }

        private static float SdCircleFillAsStrokeDist(Vector2 p, Vector2 center, float radius)
        {
            return Vector2.Distance(p, center) - radius;
        }

        private static float SdBoxOutline(Vector2 p, Vector2 center, Vector2 halfSize)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - center.x), Mathf.Abs(p.y - center.y)) - halfSize;
            float outer = new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude;
            float inner = Mathf.Min(Mathf.Max(d.x, d.y), 0f);
            return Mathf.Abs(outer + inner);
        }

        private static float IconDistPlay(Vector2 p)
        {
            Vector2 a = new Vector2(40f, 28f);
            Vector2 b = new Vector2(96f, 64f);
            Vector2 c = new Vector2(40f, 100f);
            return Mathf.Min(SdSegment(p, a, b), Mathf.Min(SdSegment(p, b, c), SdSegment(p, c, a)));
        }

        private static float IconDistPause(Vector2 p)
        {
            float left = SdBoxOutline(p, new Vector2(44f, 64f), new Vector2(7f, 34f));
            float right = SdBoxOutline(p, new Vector2(84f, 64f), new Vector2(7f, 34f));
            return Mathf.Min(left, right);
        }

        private static float IconDistSpeaker(Vector2 p)
        {
            Vector2[] pts =
            {
                new Vector2(24f, 50f),
                new Vector2(40f, 50f),
                new Vector2(64f, 30f),
                new Vector2(64f, 98f),
                new Vector2(40f, 78f),
                new Vector2(24f, 78f)
            };
            float d = float.MaxValue;
            for (int i = 0; i < pts.Length; i++)
            {
                d = Mathf.Min(d, SdSegment(p, pts[i], pts[(i + 1) % pts.Length]));
            }

            Vector2 origin = new Vector2(66f, 64f);
            Vector2 rel = p - origin;
            float ang = Mathf.Abs(Mathf.Atan2(rel.y, rel.x));
            if (rel.x > 0f && ang <= 0.85f)
            {
                d = Mathf.Min(d, Mathf.Abs(rel.magnitude - 22f));
                d = Mathf.Min(d, Mathf.Abs(rel.magnitude - 38f));
            }
            else
            {
                float c0 = 22f * Mathf.Cos(0.85f);
                float s0 = 22f * Mathf.Sin(0.85f);
                float c1 = 38f * Mathf.Cos(0.85f);
                float s1 = 38f * Mathf.Sin(0.85f);
                d = Mathf.Min(d, Vector2.Distance(p, origin + new Vector2(c0, s0)));
                d = Mathf.Min(d, Vector2.Distance(p, origin + new Vector2(c0, -s0)));
                d = Mathf.Min(d, Vector2.Distance(p, origin + new Vector2(c1, s1)));
                d = Mathf.Min(d, Vector2.Distance(p, origin + new Vector2(c1, -s1)));
            }
            return d;
        }

        private static float IconDistEye(Vector2 p)
        {
            Vector2 upperC = new Vector2(64f, 36.86f);
            Vector2 lowerC = new Vector2(64f, 91.14f);
            const float arcR = 55.14f;
            float d = float.MaxValue;
            if (p.y >= 64f && p.x >= 18f && p.x <= 110f)
            {
                d = Mathf.Min(d, SdCircleStroke(p, upperC, arcR));
            }
            if (p.y <= 64f && p.x >= 18f && p.x <= 110f)
            {
                d = Mathf.Min(d, SdCircleStroke(p, lowerC, arcR));
            }
            d = Mathf.Min(d, SdCircleStroke(p, new Vector2(64f, 64f), 16f));
            d = Mathf.Min(d, SdCircleFillAsStrokeDist(p, new Vector2(64f, 64f), 2.5f));
            return d;
        }

        private static float IconDistEyeOff(Vector2 p)
        {
            float d = IconDistEye(p);
            return Mathf.Min(d, SdSegment(p, new Vector2(22f, 22f), new Vector2(106f, 106f)));
        }

        private static float IconDistDiameter(Vector2 p)
        {
            float d = SdCircleStroke(p, new Vector2(64f, 64f), 32f);
            d = Mathf.Min(d, SdSegment(p, new Vector2(20f, 20f), new Vector2(108f, 108f)));
            d = Mathf.Min(d, SdSegment(p, new Vector2(20f, 20f), new Vector2(36f, 20f)));
            d = Mathf.Min(d, SdSegment(p, new Vector2(20f, 20f), new Vector2(20f, 36f)));
            d = Mathf.Min(d, SdSegment(p, new Vector2(108f, 108f), new Vector2(92f, 108f)));
            d = Mathf.Min(d, SdSegment(p, new Vector2(108f, 108f), new Vector2(108f, 92f)));
            return d;
        }

        private static float IconDistDistance(Vector2 p)
        {
            Vector2 c = new Vector2(64f, 64f);
            float d = SdCircleStroke(p, c, 21f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI * 0.25f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                d = Mathf.Min(d, SdSegment(p, c + dir * 32f, c + dir * 46f));
            }
            return d;
        }

        private static float IconDistOrbit(Vector2 p)
        {
            const float rad = -26f * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector2 rel = p - new Vector2(64f, 64f);
            Vector2 rot = new Vector2(rel.x * cos - rel.y * sin, rel.x * sin + rel.y * cos);
            const float a = 48f;
            const float b = 22f;
            float k0 = new Vector2(rot.x / a, rot.y / b).magnitude;
            float k1 = new Vector2(rot.x / (a * a), rot.y / (b * b)).magnitude;
            float dEllipse = k1 > 1e-4f ? Mathf.Abs(k0 * (k0 - 1f) / k1) : Mathf.Abs(rel.magnitude - b);

            float dSun = SdCircleFillAsStrokeDist(p, new Vector2(64f, 64f), 7f);
            const float orbA = 35f * Mathf.Deg2Rad;
            Vector2 orbRot = new Vector2(a * Mathf.Cos(orbA), b * Mathf.Sin(orbA));
            Vector2 orbWorld = new Vector2(64f, 64f) + new Vector2(orbRot.x * cos + orbRot.y * sin, -orbRot.x * sin + orbRot.y * cos);
            if (Vector2.Distance(p, orbWorld) < 11f)
            {
                dEllipse = float.MaxValue;
            }
            float dPlanet = SdCircleStroke(p, orbWorld, 9f);
            return Mathf.Min(dEllipse, Mathf.Min(dSun, dPlanet));
        }

        private static float IconDistSatellite(Vector2 p)
        {
            const float rad = 35f * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector2 rel = p - new Vector2(64f, 64f);
            Vector2 q = new Vector2(rel.x * cos + rel.y * sin, -rel.x * sin + rel.y * cos);

            float dBody = SdBoxOutline(q, Vector2.zero, new Vector2(11f, 15f));
            float dLeftWing = SdBoxOutline(q, new Vector2(-33f, 0f), new Vector2(15f, 10f));
            float dRightWing = SdBoxOutline(q, new Vector2(33f, 0f), new Vector2(15f, 10f));
            float dStruts = Mathf.Min(
                SdSegment(q, new Vector2(-18f, 0f), new Vector2(-11f, 0f)),
                SdSegment(q, new Vector2(11f, 0f), new Vector2(18f, 0f)));
            float dDish = SdSegment(q, new Vector2(0f, -15f), new Vector2(0f, -28f));
            float dDishArc = q.y <= -28f ? SdCircleStroke(q, new Vector2(0f, -20f), 11f) : Vector2.Distance(q, new Vector2(0f, -31f));
            return Mathf.Min(Mathf.Min(dBody, Mathf.Min(dLeftWing, dRightWing)), Mathf.Min(dStruts, Mathf.Min(dDish, dDishArc)));
        }

        private static float IconDistList(Vector2 p)
        {
            float d = float.MaxValue;
            float[] ys = { 92f, 64f, 36f };
            for (int i = 0; i < ys.Length; i++)
            {
                float y = ys[i];
                d = Mathf.Min(d, SdCircleFillAsStrokeDist(p, new Vector2(28f, y), 3f));
                d = Mathf.Min(d, SdSegment(p, new Vector2(44f, y), new Vector2(102f, y)));
            }
            return d;
        }

        private static float IconDistGear(Vector2 p)
        {
            Vector2 c = new Vector2(64f, 64f);
            float d = Mathf.Min(SdCircleStroke(p, c, 15f), SdCircleStroke(p, c, 32f));
            for (int i = 0; i < 8; i++)
            {
                float a = i * (Mathf.PI * 0.25f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                d = Mathf.Min(d, SdSegment(p, c + dir * 32f, c + dir * 44f));
            }
            return d;
        }

        private static float IconDistWrench(Vector2 p)
        {
            float d = SdSegment(p, new Vector2(30f, 30f), new Vector2(74f, 74f));
            Vector2 headC = new Vector2(88f, 88f);
            Vector2 rel = p - headC;
            float ang = Mathf.Atan2(rel.y, rel.x);
            float jawGap = Mathf.DeltaAngle(ang * Mathf.Rad2Deg, 45f);
            if (Mathf.Abs(jawGap) > 48f)
            {
                d = Mathf.Min(d, SdCircleStroke(p, headC, 18f));
            }
            else
            {
                float a1 = (45f + 48f) * Mathf.Deg2Rad;
                float a2 = (45f - 48f) * Mathf.Deg2Rad;
                Vector2 u1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                Vector2 u2 = new Vector2(Mathf.Cos(a2), Mathf.Sin(a2));
                d = Mathf.Min(d, SdSegment(p, headC + u1 * 18f, headC + u1 * 18f - new Vector2(10f, 10f)));
                d = Mathf.Min(d, SdSegment(p, headC + u2 * 18f, headC + u2 * 18f - new Vector2(10f, 10f)));
            }
            d = Mathf.Min(d, SdCircleStroke(p, new Vector2(28f, 28f), 7f));
            return d;
        }

        private static float IconDistReset(Vector2 p)
        {
            Vector2 c = new Vector2(64f, 64f);
            Vector2 rel = p - c;
            float deg = Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg;
            float d = (deg >= 45f || deg <= -30f) ? SdCircleStroke(p, c, 36f) : float.MaxValue;
            Vector2 tailEnd = c + new Vector2(Mathf.Cos(-30f * Mathf.Deg2Rad), Mathf.Sin(-30f * Mathf.Deg2Rad)) * 36f;
            d = Mathf.Min(d, Vector2.Distance(p, tailEnd));

            Vector2 tip = c + new Vector2(Mathf.Cos(45f * Mathf.Deg2Rad), Mathf.Sin(45f * Mathf.Deg2Rad)) * 36f;
            d = Mathf.Min(d, SdSegment(p, tip, tip + new Vector2(-18f, 3f)));
            d = Mathf.Min(d, SdSegment(p, tip, tip + new Vector2(-3f, -18f)));
            return d;
        }

        private static float IconDistChevronLeft(Vector2 p)
        {
            return Mathf.Min(
                SdSegment(p, new Vector2(78f, 26f), new Vector2(42f, 64f)),
                SdSegment(p, new Vector2(42f, 64f), new Vector2(78f, 102f)));
        }

        private static float IconDistChevronRight(Vector2 p)
        {
            return Mathf.Min(
                SdSegment(p, new Vector2(50f, 26f), new Vector2(86f, 64f)),
                SdSegment(p, new Vector2(86f, 64f), new Vector2(50f, 102f)));
        }

        private static Sprite EnsureGlassGradient9SliceSprite(
            string assetPath, int size, int radius, int border, bool isConfirmGradient)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    int dx = Math.Max(0, Math.Max(radius - x, x - (size - 1 - radius)));
                    int dy = Math.Max(0, Math.Max(radius - y, y - (size - 1 - radius)));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius + 0.5f - dist);

                    Color col;
                    if (isConfirmGradient)
                    {
                        col = Color.Lerp(VRMuseumThemeTokens.ConfirmGradientStart, VRMuseumThemeTokens.ConfirmGradientEnd, u);
                        float sheen = Mathf.Lerp(0.95f, 1.04f, v);
                        col.r = Mathf.Clamp01(col.r * sheen);
                        col.g = Mathf.Clamp01(col.g * sheen);
                        col.b = Mathf.Clamp01(col.b * sheen);
                    }
                    else
                    {
                        // Vertical dark-frosted specular sheen (top highlight -> smooth base -> crisp bottom)
                        float lum = Mathf.Lerp(0.84f, 1.00f, v);
                        col = new Color(lum, Mathf.Min(1f, lum * 1.03f), Mathf.Min(1f, lum * 1.08f), 1f);
                    }

                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.spriteBorder = new Vector4(border, border, border, border);
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Texture2D EnsureScanlineTexture(string assetPath)
        {
            const int width = 8;
            const int height = 32;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            for (int y = 0; y < height; y++)
            {
                bool scanRow = (y % 4) == 0;
                float a = scanRow ? 0.90f : 0.0f;
                Color c = new Color(1f, 1f, 1f, a);
                for (int x = 0; x < width; x++)
                {
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Sprite EnsureAudioIconSprite(string assetPath, bool isPlayTriangle)
        {
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (existing != null) return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float v = y / (float)(size - 1);
                    float alpha = 0f;

                    if (isPlayTriangle)
                    {
                        float halfSpan = 0.38f * (1f - Mathf.Clamp01((u - 0.22f) / 0.58f));
                        if (u >= 0.22f && u <= 0.80f && Mathf.Abs(v - 0.5f) <= halfSpan)
                        {
                            float edge = halfSpan - Mathf.Abs(v - 0.5f);
                            alpha = Mathf.Clamp01(edge * 40f);
                        }
                    }
                    else
                    {
                        bool inLeftBar = u >= 0.24f && u <= 0.42f && v >= 0.18f && v <= 0.82f;
                        bool inRightBar = u >= 0.58f && u <= 0.76f && v >= 0.18f && v <= 0.82f;
                        if (inLeftBar || inRightBar)
                        {
                            alpha = 1f;
                        }
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            System.IO.File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Sprite EnsurePngSprite(string assetPath, int size, int radius, bool isRoundedRect, bool isFilledCircle)
        {
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (existing != null) return existing;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            if (isRoundedRect)
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int dx = Math.Max(0, Math.Max(radius - x, x - (size - 1 - radius)));
                        int dy = Math.Max(0, Math.Max(radius - y, y - (size - 1 - radius)));
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        float alpha = Mathf.Clamp01(radius + 0.5f - dist);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
            }
            else
            {
                float center = (size - 1) * 0.5f;
                float outerR = center - 1.5f;
                float innerR = isFilledCircle ? 0f : outerR - 3.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                        float alpha = isFilledCircle
                            ? Mathf.Clamp01(outerR + 0.5f - d)
                            : Mathf.Clamp01(outerR + 0.5f - d) * Mathf.Clamp01(d - innerR + 0.5f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
            }
            tex.Apply();
            System.IO.File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                if (isRoundedRect)
                {
                    importer.spriteBorder = new Vector4(radius, radius, radius, radius);
                }
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static VolumeProfile EnsureMuseumBloomVolumeProfile()
        {
            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/Settings"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL", "Settings");
            }

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfileAssetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfileAssetPath);
            }

            if (profile.components != null)
            {
                profile.components.RemoveAll(c => c == null);
            }

            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(overrides: true);
            }

            if (!AssetDatabase.Contains(bloom))
            {
                AssetDatabase.AddObjectToAsset(bloom, profile);
            }

            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = VRMuseumThemeTokens.BloomThreshold;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = VRMuseumThemeTokens.BloomIntensity;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = VRMuseumThemeTokens.BloomScatter;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = false;
            bloom.downscale.overrideState = true;
            bloom.downscale.value = BloomDownscaleMode.Half;
            bloom.maxIterations.overrideState = true;
            bloom.maxIterations.value = VRMuseumThemeTokens.BloomMaxIterations;
            bloom.tint.overrideState = true;
            bloom.tint.value = new Color(0.88f, 0.97f, 1.0f, 1f);

            EditorUtility.SetDirty(bloom);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static void EnsureMuseumBloomInActiveScene()
        {
            VolumeProfile profile = EnsureMuseumBloomVolumeProfile();
            GameObject volGo = GameObject.Find(BloomVolumeObjectName);
            if (volGo == null)
            {
                volGo = new GameObject(BloomVolumeObjectName);
            }

            Volume volume = GetOrAdd<Volume>(volGo);
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.weight = 1f;
            volume.sharedProfile = profile;
            EditorUtility.SetDirty(volume);

            Camera[] cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];
                if (cam == null || cam.hideFlags != HideFlags.None) continue;
                var urpData = GetOrAdd<UniversalAdditionalCameraData>(cam.gameObject);
                urpData.renderPostProcessing = true;
                EditorUtility.SetDirty(urpData);
            }
        }

        [MenuItem("ORBITAL/Build/Apply Glassmorphism Theme to ManHinhChuanBi")]
        public static void ApplyGlassmorphismToManHinhChuanBi()
        {
            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[ORBITAL] Failed to open scene: {PreFlightScenePath}");
                return;
            }

            EnsureSpritesAndFont();
            ConvertLegacyUiTextInActiveScene();
            EnsureUiAudioFeedbackInActiveScene();

            string[] majorPanelNames =
            {
                "BangTrangChu",
                "BangThietLapKinhVR",
                "BangKiemTraThietBi",
                "BangCaiDatDieuKhien",
                "BangHuongDanSuDung",
                "BangNguonTuLieu",
                "BangThongBaoVaoVR"
            };

            var majorSet = new HashSet<string>(majorPanelNames, StringComparer.Ordinal);
            RectTransform[] allRects = UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allRects.Length; i++)
            {
                RectTransform rt = allRects[i];
                if (rt == null || !majorSet.Contains(rt.gameObject.name))
                {
                    continue;
                }

                Image panelImg = rt.GetComponent<Image>();
                if (panelImg != null)
                {
                    if (_glassPanelSprite != null) panelImg.sprite = _glassPanelSprite;
                    panelImg.type = Image.Type.Sliced;
                    panelImg.color = PanelGlassColor;
                    EditorUtility.SetDirty(panelImg);
                }

                Outline outline = GetOrAdd<Outline>(rt.gameObject);
                outline.effectColor = CyanBorderColor;
                outline.effectDistance = new Vector2(1.5f, 1.5f);
                EditorUtility.SetDirty(outline);

                AddHologramScanlineOverlay(rt, rt.gameObject.layer);
                EnsureUiAnimator(rt.gameObject, animOnEnable: true, deactivateOnHide: true);
            }

            Canvas preFlightCanvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
            if (preFlightCanvas != null)
            {
                Button[] buttons = preFlightCanvas.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    Button btn = buttons[i];
                    if (btn == null) continue;

                    bool isEnterVr = btn.gameObject.name == "NutVaoCheDoVR" || btn.gameObject.name == "BtnEnterVR";
                    Image btnImg = btn.GetComponent<Image>();
                    if (btnImg != null)
                    {
                        btnImg.sprite = isEnterVr && _confirmGradientSprite != null ? _confirmGradientSprite : _roundedCardSprite;
                        btnImg.type = Image.Type.Sliced;
                        btnImg.color = isEnterVr ? Color.white : CardGlassColor;
                        EditorUtility.SetDirty(btnImg);
                    }

                    Outline btnOutline = GetOrAdd<Outline>(btn.gameObject);
                    btnOutline.effectColor = isEnterVr ? VRMuseumThemeTokens.ActiveHighlightCyanTeal : CardBorderColor;
                    btnOutline.effectDistance = new Vector2(isEnterVr ? 1.5f : 1f, isEnterVr ? 1.5f : 1f);
                    EditorUtility.SetDirty(btnOutline);

                    TMP_Text primaryLbl = btn.GetComponentInChildren<TMP_Text>(true);
                    if (primaryLbl != null)
                    {
                        primaryLbl.color = isEnterVr ? VRMuseumThemeTokens.DarkCtaText : PrimaryTextColor;
                        EditorUtility.SetDirty(primaryLbl);
                    }

                    AttachButtonFX(btn.gameObject, _activeUiAudioFeedback, btn.gameObject.layer);
                }

                // Style secondary status/content cards inside PreFlight panels without altering Nav/Text content
                for (int i = 0; i < allRects.Length; i++)
                {
                    RectTransform rt = allRects[i];
                    if (rt == null || !rt.IsChildOf(preFlightCanvas.transform)) continue;
                    string n = rt.gameObject.name;
                    if (n == "VienTrangThaiHeThong" || n == "NhanTramQuanSat" || n.StartsWith("Card", StringComparison.Ordinal) || n.StartsWith("The", StringComparison.Ordinal))
                    {
                        Image img = rt.GetComponent<Image>();
                        if (img != null)
                        {
                            img.sprite = _roundedCardSprite;
                            img.type = Image.Type.Sliced;
                            img.color = CardGlassColor;
                            Outline cardOutline = GetOrAdd<Outline>(rt.gameObject);
                            cardOutline.effectColor = CardBorderColor;
                            cardOutline.effectDistance = new Vector2(1f, 1f);
                            EditorUtility.SetDirty(img);
                            EditorUtility.SetDirty(cardOutline);
                        }
                    }
                }
            }

            EnsureMuseumBloomInActiveScene();
            ApplySceneWideTmpStandardization(isPreFlightScene: true);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[ORBITAL] Applied unified VR Space Museum Glassmorphism theme to ManHinhChuanBi.unity.");
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp == null)
            {
                comp = go.AddComponent<T>();
            }
            return comp;
        }

        private static VRUIAudioFeedback EnsureUiAudioFeedbackInActiveScene()
        {
            GameObject audioGo = GameObject.Find("AmThanhGiaoDienVR");
            if (audioGo == null)
            {
                audioGo = new GameObject("AmThanhGiaoDienVR");
            }

            AudioSource src = GetOrAdd<AudioSource>(audioGo);
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;

            VRUIAudioFeedback fb = GetOrAdd<VRUIAudioFeedback>(audioGo);
            AudioClip hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/tick_001.ogg");
            AudioClip confirmClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/confirmation_002.ogg");
            AudioClip showClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/open_002.ogg");
            AudioClip hideClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ORBITAL/Audio/UI/close_002.ogg");
            fb.Configure(src, hoverClip, confirmClip, showClip, hideClip, 0.35f, 0.50f, 0.40f);

            EditorUtility.SetDirty(src);
            EditorUtility.SetDirty(fb);
            _activeUiAudioFeedback = fb;
            return fb;
        }

        private static VRUIAnimator EnsureUiAnimator(GameObject targetGo, bool animOnEnable, bool deactivateOnHide)
        {
            var cg = GetOrAdd<CanvasGroup>(targetGo);
            var anim = GetOrAdd<VRUIAnimator>(targetGo);
            anim.Configure(animOnEnable: animOnEnable, deactivateWhenHidden: deactivateOnHide, showSeconds: 0.20f, hideSeconds: 0.18f, panelAudio: true);

            BoxCollider[] childBoxes = targetGo.GetComponentsInChildren<BoxCollider>(includeInactive: true);
            for (int i = 0; i < childBoxes.Length; i++)
            {
                BoxCollider col = childBoxes[i];
                if (col != null && col.gameObject.name != "NutHienBangThuGon" && !col.enabled)
                {
                    col.enabled = true;
                    EditorUtility.SetDirty(col);
                }
            }

            EditorUtility.SetDirty(cg);
            EditorUtility.SetDirty(anim);
            return anim;
        }

        private static void AttachButtonFX(GameObject btnGo, VRUIAudioFeedback feedback, int layer)
        {
            if (btnGo == null) return;
            var btnRect = btnGo.GetComponent<RectTransform>();
            if (btnRect == null) return;

            for (int i = btnGo.transform.childCount - 1; i >= 0; i--)
            {
                Transform ch = btnGo.transform.GetChild(i);
                if (ch != null && ch.name == "RippleEffect")
                {
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
                }
            }

            var rippleGo = new GameObject("RippleEffect", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rippleGo.layer = layer;
            var rippleLayout = rippleGo.GetComponent<LayoutElement>();
            rippleLayout.ignoreLayout = true;
            var rippleRect = rippleGo.GetComponent<RectTransform>();
            rippleRect.SetParent(btnRect, false);
            rippleRect.anchoredPosition = Vector2.zero;
            float dim = Mathf.Clamp(Mathf.Min(Mathf.Abs(btnRect.sizeDelta.x), Mathf.Abs(btnRect.sizeDelta.y)) * 1.15f, 44f, 120f);
            rippleRect.sizeDelta = new Vector2(dim, dim);
            rippleRect.localScale = Vector3.one * 0.2f;
            rippleRect.SetAsFirstSibling();

            var rippleImg = rippleGo.GetComponent<Image>();
            rippleImg.sprite = _circleSprite;
            rippleImg.preserveAspect = true;
            rippleImg.color = new Color(CyanGlowColor.r, CyanGlowColor.g, CyanGlowColor.b, 0f);
            rippleImg.raycastTarget = false;

            var fx = GetOrAdd<VRInteractiveButtonFX>(btnGo);
            fx.Configure(
                btnRect,
                btnGo.GetComponent<Outline>(),
                rippleImg,
                btnGo.GetComponent<OrbitalGazeActionButton>(),
                btnGo.GetComponent<Button>(),
                feedback);
            EditorUtility.SetDirty(fx);
            EditorUtility.SetDirty(rippleImg);
        }

        private static Material EnsureAmbientDustMaterial()
        {
            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/Materials"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL", "Materials");
            }
            if (!AssetDatabase.IsValidFolder("Assets/ORBITAL/Materials/UI"))
            {
                AssetDatabase.CreateFolder("Assets/ORBITAL/Materials", "UI");
            }

            const string matPath = "Assets/ORBITAL/Materials/UI/MuseumAmbientDustMat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Particles/Standard Unlit")
                    ?? Shader.Find("Sprites/Default");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }

            Color dustColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.28f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", dustColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", dustColor);
            if (_circleSprite != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _circleSprite.texture);
            if (_circleSprite != null && mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _circleSprite.texture);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }
    }
}
