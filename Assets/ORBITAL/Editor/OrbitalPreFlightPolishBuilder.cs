using System;
using System.Collections.Generic;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Idempotent Phase 4.1 polish builder that refines <c>PreFlightScene.unity</c>
    /// (structured Vietnamese Quick User Guide, live Device Check, Control Settings summary,
    /// verified-only <c>NGUỒN TƯ LIỆU &amp; GHI CÔNG</c> screen, consistent navigation &amp; typography)
    /// and reconciles all 8 <see cref="OrbitalPlanetDefinition"/> and 24 <see cref="OrbitalJourneyViewpoint"/> entries.
    /// </summary>
    public static class OrbitalPreFlightPolishBuilder
    {
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        private const string MainVRScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string VietnameseFontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        [MenuItem("ORBITAL/Integration/Polish PreFlight Guide, Credits & Content")]
        public static void PolishAllAndVerify()
        {
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VietnameseFontPath);
            if (viFont == null)
            {
                throw new InvalidOperationException($"Missing required Vietnamese TMP font at '{VietnameseFontPath}'.");
            }

            PolishEducationalAssets();
            PolishPreFlightScene(viFont);
            VerifyMainVRSceneFonts(viFont);

            string preflightFit = VerifyPreFlightTextFit();
            string hubFit = OrbitalStereoPreviewUtility.VerifyAllEightPlanetsPanelTextFit();
            string journeyFit = OrbitalStereoPreviewUtility.VerifyAllJourneyViewpointsTextFit();
            string creatorFit = OrbitalStereoPreviewUtility.VerifyCreatorPanelTextFit();

            Debug.Log(
                $"[ORBITAL_PHASE4_POLISH] Complete.\n" +
                $"  PreFlight: {preflightFit}\n" +
                $"  Hub:       {hubFit}\n" +
                $"  Journey:   {journeyFit}\n" +
                $"  Creator:   {creatorFit}");

            string previewDir = @"C:\Users\admin\.gemini\antigravity\brain\ae48bf04-d921-4227-96a3-945c48332415\scratch\phase4_1_previews";
            CapturePreFlightPreviews(previewDir);
        }

        public static void CapturePreFlightPreviews(string outputDirectory)
        {
            System.IO.Directory.CreateDirectory(outputDirectory);
            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            var ui = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>(FindObjectsInactive.Include);
            var canvas = (GameObject.Find("GiaoDienChuanBi") ?? GameObject.Find("PreFlightCanvas"))?.GetComponent<Canvas>();
            var safeArea = (GameObject.Find("GiaoDienChuanBi/VungAnToan") ?? GameObject.Find("PreFlightCanvas/SafeAreaContainer"))?.transform;
            if (ui == null || canvas == null || safeArea == null)
            {
                return;
            }

            var camGo = new GameObject("TempPreFlightPreviewCam", typeof(Camera));
            Camera cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.06f, 0.12f, 1f);
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);

            const int W = 1280;
            const int H = 720;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            RenderTexture prevActive = RenderTexture.active;

            RenderMode oldMode = canvas.renderMode;
            Camera oldCam = canvas.worldCamera;
            float oldDist = canvas.planeDistance;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 5f;

            ui.OpenDeviceCheck();
            ui.OpenControlSettings();

            string[] panels = { "BangTrangChu", "BangHuongDanSuDung", "BangNguonTuLieu", "BangKiemTraThietBi", "BangCaiDatDieuKhien" };
            foreach (string target in panels)
            {
                foreach (Transform child in safeArea)
                {
                    child.gameObject.SetActive(child.name == target);
                }

                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply(false);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(outputDirectory, $"PreFlight_{target}.png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }

            RenderTexture.active = prevActive;
            cam.targetTexture = null;
            canvas.renderMode = oldMode;
            canvas.worldCamera = oldCam;
            canvas.planeDistance = oldDist;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
            EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            Debug.Log($"[ORBITAL_PHASE4_POLISH] Saved PreFlight previews to {outputDirectory}");
        }

        private static void PolishPreFlightScene(TMP_FontAsset viFont)
        {
            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            OrbitalPreFlightUIController ui = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>(FindObjectsInactive.Include);
            if (ui == null)
            {
                throw new InvalidOperationException("OrbitalPreFlightUIController missing in PreFlightScene.unity");
            }

            GameObject safeArea = GameObject.Find("GiaoDienChuanBi/VungAnToan") ?? GameObject.Find("PreFlightCanvas/SafeAreaContainer");
            if (safeArea == null)
            {
                throw new InvalidOperationException("GiaoDienChuanBi/VungAnToan missing in ManHinhChuanBi.unity");
            }

            Transform safeTf = safeArea.transform;
            Transform homeTf = safeTf.Find("BangTrangChu") ?? safeTf.Find("HomePanel");
            Transform userGuideTf = safeTf.Find("BangHuongDanSuDung") ?? safeTf.Find("UserGuidePanel");
            Transform deviceCheckTf = safeTf.Find("BangKiemTraThietBi") ?? safeTf.Find("DeviceCheckPanel");
            Transform controlSettingsTf = safeTf.Find("BangCaiDatDieuKhien") ?? safeTf.Find("ControlSettingsPanel");
            Transform enterVrNoticeTf = safeTf.Find("BangThongBaoVaoVR") ?? safeTf.Find("EnterVRNoticePanel");
            if (homeTf == null || userGuideTf == null || deviceCheckTf == null || controlSettingsTf == null || enterVrNoticeTf == null)
            {
                throw new InvalidOperationException("Expected PreFlight panels missing under VungAnToan.");
            }

            // 1. Add / update compact Credits button cleanly on BangTrangChu Row 2
            Button btnViewerSetup = (homeTf.Find("NutThietLapKinhVR") ?? homeTf.Find("BtnViewerSetup"))?.GetComponent<Button>();
            Button btnDeviceCheck = (homeTf.Find("NutKiemTraThietBi") ?? homeTf.Find("BtnDeviceCheck"))?.GetComponent<Button>();
            Button btnControlSettings = (homeTf.Find("NutCaiDatDieuKhien") ?? homeTf.Find("BtnControlSettings"))?.GetComponent<Button>();
            Button btnUserGuide = (homeTf.Find("NutHuongDanSuDung") ?? homeTf.Find("BtnUserGuide"))?.GetComponent<Button>();
            Button btnEnterVR = (homeTf.Find("NutVaoCheDoVR") ?? homeTf.Find("BtnEnterVR"))?.GetComponent<Button>();

            if (btnViewerSetup == null || btnDeviceCheck == null || btnControlSettings == null || btnUserGuide == null || btnEnterVR == null)
            {
                throw new InvalidOperationException("Expected BangTrangChu buttons missing in ManHinhChuanBi.unity");
            }

            SetRect((RectTransform)btnControlSettings.transform, new Vector2(-370f, -56f), new Vector2(350f, 102f));
            SetRect((RectTransform)btnUserGuide.transform, new Vector2(0f, -56f), new Vector2(350f, 102f));
            AdjustChildTmpFontSize(btnControlSettings.transform, 23f);
            AdjustChildTmpFontSize(btnUserGuide.transform, 23f);

            Button btnCredits = EnsureHomeCreditsButton(homeTf, btnUserGuide, viFont);
            ConfigureHomeNavigation(btnViewerSetup, btnDeviceCheck, btnControlSettings, btnUserGuide, btnCredits, btnEnterVR);

            TMP_Text footerHint = (homeTf.Find("GoiYChanTrangText") ?? homeTf.Find("FooterHintText"))?.GetComponent<TMP_Text>();
            if (footerHint != null)
            {
                footerHint.text = "Hỗ trợ Gaze & Dwell, tay cầm Xbox/Bluetooth, bàn phím và cảm ứng • Chưa tự động bật Cardboard VR";
            }

            // 2. Refine UserGuidePanel into structured 2-column Vietnamese Quick User Guide
            TMP_Text userGuideBodyTmp = BuildRefinedUserGuidePanel(userGuideTf, viFont);

            // 3. Refine DeviceCheckPanel, ControlSettingsPanel, and EnterVRNoticePanel (remove Phase 0 placeholders)
            TMP_Text deviceBodyTmp = RefineInfoSubPanel(
                deviceCheckTf,
                "KIỂM TRA THIẾT BỊ",
                "Đang kiểm tra cảm ứng, tay cầm Bluetooth/Xbox, bàn phím và cảm biến xoay đầu thực tế của thiết bị...",
                viFont,
                new Vector2(1320f, 780f));

            TMP_Text controlBodyTmp = RefineInfoSubPanel(
                controlSettingsTf,
                "CÀI ĐẶT ĐIỀU KHIỂN",
                "• Chế độ mặc định khi vào VR: Nhìn & Giữ (Gaze Dwell — 1,5 giây tự động kích hoạt).\n" +
                "• Tạm hoãn Dwell sau phím cứng: 1,75 giây để tránh kích hoạt ngoài ý muốn.\n" +
                "• Điều hướng theo ngữ cảnh: Xbox B / Esc / Android Back quay lại từng lớp; Start / P mở Bảng VR.\n" +
                "• Căn chỉnh góc nhìn (Recenter): Xbox Y hoặc phím R khi đang ở trạng thái VR.\n\n" +
                "Bạn có thể bật/tắt nhanh chế độ Nhìn & Giữ ngay tại Bảng điều khiển VR sau khi đeo kính.",
                viFont,
                new Vector2(1320f, 780f));

            RefineInfoSubPanel(
                enterVrNoticeTf,
                "CHUẨN BỊ VÀO CHẾ ĐỘ VR",
                "• Chọn cấu hình kính phù hợp trong mục THIẾT LẬP KÍNH VR trước khi bắt đầu.\n" +
                "• Đặt điện thoại ngay ngắn vào khung kính Cardboard / VR Box rồi chọn VÀO CHẾ ĐỘ VR.\n" +
                "• Khi muốn thoát VR bất kỳ lúc nào, chọn THOÁT VR, nhấn Back/B ở Bảng VR hoặc bấm nút X trên kính Cardboard.",
                viFont,
                new Vector2(1260f, 740f));

            // 4. Create / update scrollable NGUỒN TƯ LIỆU & GIẤY PHÉP BÊN THỨ BA screen + license viewer
            GameObject creditsPanelGo = EnsureCreditsPanel(
                safeTf,
                userGuideTf,
                viFont,
                out Button btnCreditsBack,
                out ScrollRect creditsScrollRect,
                out RectTransform creditsContentRect,
                out TMP_Text creditsBodyText,
                out Button btnLicOverview,
                out Button btnLicCCBY4,
                out Button btnLicCCBY3,
                out Button btnLicInterOFL,
                out Button btnLicLiberationOFL,
                out Button btnLicNasaNotice,
                out Button btnLicCC0,
                out Button btnCreditsScrollUp,
                out Button btnCreditsScrollDown);

            // 5. Wire new references safely on OrbitalPreFlightUIController
            var so = new SerializedObject(ui);
            so.FindProperty("btnCredits").objectReferenceValue = btnCredits;
            so.FindProperty("creditsPanel").objectReferenceValue = creditsPanelGo;
            so.FindProperty("creditsScrollRect").objectReferenceValue = creditsScrollRect;
            so.FindProperty("creditsContentRect").objectReferenceValue = creditsContentRect;
            so.FindProperty("creditsBodyText").objectReferenceValue = creditsBodyText;
            so.FindProperty("btnLicOverview").objectReferenceValue = btnLicOverview;
            so.FindProperty("btnLicCCBY4").objectReferenceValue = btnLicCCBY4;
            so.FindProperty("btnLicCCBY3").objectReferenceValue = btnLicCCBY3;
            so.FindProperty("btnLicInterOFL").objectReferenceValue = btnLicInterOFL;
            so.FindProperty("btnLicLiberationOFL").objectReferenceValue = btnLicLiberationOFL;
            so.FindProperty("btnLicNasaNotice").objectReferenceValue = btnLicNasaNotice;
            so.FindProperty("btnLicCC0").objectReferenceValue = btnLicCC0;
            so.FindProperty("btnCreditsScrollUp").objectReferenceValue = btnCreditsScrollUp;
            so.FindProperty("btnCreditsScrollDown").objectReferenceValue = btnCreditsScrollDown;
            so.FindProperty("btnCreditsBack").objectReferenceValue = btnCreditsBack;
            so.FindProperty("deviceCheckBodyText").objectReferenceValue = deviceBodyTmp;
            so.FindProperty("controlSettingsBodyText").objectReferenceValue = controlBodyTmp;
            so.FindProperty("userGuideBodyText").objectReferenceValue = userGuideBodyTmp;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 6. Enforce Inter-Vietnamese SDF across entire PreFlightScene cleanly
            AssignVietnameseFontInActiveScene(viFont);

            EditorUtility.SetDirty(ui);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static Button EnsureHomeCreditsButton(Transform homeTf, Button templateButton, TMP_FontAsset viFont)
        {
            Transform existing = homeTf.Find("NutNguonTuLieu") ?? homeTf.Find("BtnCredits");
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
                go.name = "NutNguonTuLieu";
            }
            else
            {
                go = UnityEngine.Object.Instantiate(templateButton.gameObject, homeTf, false);
                go.name = "NutNguonTuLieu";
            }

            SetRect((RectTransform)go.transform, new Vector2(370f, -56f), new Vector2(350f, 102f));
            TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.font = viFont;
                label.text = "NGUỒN TƯ LIỆU & GHI CÔNG";
                label.fontSize = 21f;
                label.enableAutoSizing = true;
                label.fontSizeMin = 17f;
                label.fontSizeMax = 22f;
            }

            return go.GetComponent<Button>();
        }

        private static void ConfigureHomeNavigation(
            Button btnViewerSetup,
            Button btnDeviceCheck,
            Button btnControlSettings,
            Button btnUserGuide,
            Button btnCredits,
            Button btnEnterVR)
        {
            SetExplicitNav(btnViewerSetup, up: btnEnterVR, down: btnControlSettings, left: btnDeviceCheck, right: btnDeviceCheck);
            SetExplicitNav(btnDeviceCheck, up: btnEnterVR, down: btnCredits, left: btnViewerSetup, right: btnViewerSetup);
            SetExplicitNav(btnControlSettings, up: btnViewerSetup, down: btnEnterVR, left: btnCredits, right: btnUserGuide);
            SetExplicitNav(btnUserGuide, up: btnViewerSetup, down: btnEnterVR, left: btnControlSettings, right: btnCredits);
            SetExplicitNav(btnCredits, up: btnDeviceCheck, down: btnEnterVR, left: btnUserGuide, right: btnControlSettings);
            SetExplicitNav(btnEnterVR, up: btnUserGuide, down: btnViewerSetup, left: btnControlSettings, right: btnCredits);
        }

        private static void SetExplicitNav(Selectable target, Selectable up, Selectable down, Selectable left, Selectable right)
        {
            if (target == null) return;
            var nav = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = up,
                selectOnDown = down,
                selectOnLeft = left,
                selectOnRight = right
            };
            target.navigation = nav;
        }

        private static TMP_Text BuildRefinedUserGuidePanel(Transform userGuideTf, TMP_FontAsset viFont)
        {
            SetRect((RectTransform)userGuideTf, Vector2.zero, new Vector2(1500f, 920f));

            TMP_Text header = (userGuideTf.Find("TieuDeBang") ?? userGuideTf.Find("HeaderText"))?.GetComponent<TMP_Text>();
            if (header != null)
            {
                header.font = viFont;
                header.text = "HƯỚNG DẪN SỬ DỤNG NHANH";
                header.fontSize = 34f;
                SetRect(header.rectTransform, new Vector2(0f, 402f), new Vector2(1280f, 58f));
            }

            RemoveChildIfExists(userGuideTf, "GuideControlsCard");
            RemoveChildIfExists(userGuideTf, "GuideComfortCard");
            GameObject leftCard = EnsureSubCard(userGuideTf, "KhungHuongDanDieuKhien", new Vector2(-350f, 18f), new Vector2(660f, 646f));
            GameObject rightCard = EnsureSubCard(userGuideTf, "KhungHuongDanThoaiMai", new Vector2(350f, 18f), new Vector2(660f, 646f));

            TMP_Text bodyTmp = (leftCard.transform.Find("NoiDungBang") ?? userGuideTf.Find("NoiDungBang") ?? userGuideTf.Find("BodyText"))?.GetComponent<TMP_Text>();
            if (bodyTmp == null)
            {
                bodyTmp = leftCard.GetComponentInChildren<TMP_Text>(true);
            }
            if (bodyTmp != null)
            {
                bodyTmp.gameObject.name = "NoiDungBang";
            }

            if (bodyTmp != null)
            {
                bodyTmp.transform.SetParent(leftCard.transform, false);
                bodyTmp.font = viFont;
                bodyTmp.alignment = TextAlignmentOptions.TopLeft;
                bodyTmp.fontSize = 18.5f;
                bodyTmp.enableAutoSizing = false;
                bodyTmp.lineSpacing = 2.5f;
                bodyTmp.richText = true;
                bodyTmp.color = new Color(0.92f, 0.95f, 0.99f, 1f);
                SetRect(bodyTmp.rectTransform, Vector2.zero, new Vector2(616f, 608f));
                bodyTmp.text =
                    "<b><color=#38BDF8>1. NHÌN & GIỮ (GAZE & DWELL)</color></b>\n" +
                    "• Nhìn vào hành tinh hoặc nút bấm để làm nổi bật mục tiêu.\n" +
                    "• Giữ ánh nhìn ổn định 1,5 giây để kích hoạt khi Dwell bật.\n" +
                    "• Khi bạn bấm tay cầm hoặc bàn phím, Dwell sẽ tự tạm hoãn 1,75 giây để tránh kích hoạt ngoài ý muốn.\n\n" +
                    "<b><color=#38BDF8>2. TAY CẦM XBOX / BLUETOOTH</color></b>\n" +
                    "• <b>Nút A:</b> Chọn / Tương tác hành tinh & nút bấm.\n" +
                    "• <b>Nút B:</b> Quay lại đúng theo ngữ cảnh hiện tại.\n" +
                    "• <b>Nút Y:</b> Căn chỉnh lại góc nhìn (Recenter) khi trong VR.\n" +
                    "• <b>Nút Start:</b> Tạm dừng khám phá và mở Bảng điều khiển VR.\n" +
                    "• <b>D-pad / Cần gạt trái:</b> Di chuyển chọn nút trong menu.\n\n" +
                    "<b><color=#38BDF8>3. BÀN PHÍM</color></b>\n" +
                    "• <b>Mũi tên / WASD:</b> Di chuyển qua lại các nút menu.\n" +
                    "• <b>Enter / Space:</b> Chọn nút (hoặc phím <b>E</b> trong cảnh 3D).\n" +
                    "• <b>Escape:</b> Quay lại theo ngữ cảnh  |  <b>R:</b> Căn góc nhìn  |  <b>P:</b> Bảng VR.";
            }

            Transform comfortChild = rightCard.transform.Find("HuongDanThoaiMaiText") ?? rightCard.transform.Find("ComfortGuideText");
            GameObject comfortGo = comfortChild != null
                ? comfortChild.gameObject
                : new GameObject("HuongDanThoaiMaiText", typeof(RectTransform), typeof(TextMeshProUGUI));
            comfortGo.name = "HuongDanThoaiMaiText";
            comfortGo.transform.SetParent(rightCard.transform, false);
            var comfortTmp = comfortGo.GetComponent<TMP_Text>();
            comfortTmp.font = viFont;
            comfortTmp.alignment = TextAlignmentOptions.TopLeft;
            comfortTmp.fontSize = 18.5f;
            comfortTmp.enableAutoSizing = false;
            comfortTmp.lineSpacing = 2.5f;
            comfortTmp.richText = true;
            comfortTmp.color = new Color(0.92f, 0.95f, 0.99f, 1f);
            SetRect(comfortTmp.rectTransform, Vector2.zero, new Vector2(616f, 608f));
            comfortTmp.text =
                "<b><color=#34D399>4. ANDROID & MÀN HÌNH CẢM ỨNG</color></b>\n" +
                "• Chạm trực tiếp trên màn hình 2D để chọn thiết lập trước khi đeo kính.\n" +
                "• Phím <b>Back</b> vật lý trên Android hoạt động theo từng ngữ cảnh giống nút B: rời Creator / Hành trình → Hệ Mặt Trời → Bảng VR → Thoát về 2D.\n\n" +
                "<b><color=#34D399>5. AN TOÀN & THOẢI MÁI KHI ĐEO KÍNH VR</color></b>\n" +
                "• Xoay đầu tự nhiên với tốc độ vừa phải, tránh quay cổ đột ngột.\n" +
                "• Nếu khung hình lệch tâm, bấm <b>Xbox Y</b> hoặc <b>R</b> để căn chỉnh lại góc nhìn.\n" +
                "• Để thoát khỏi VR an toàn: chọn <b>THOÁT VR</b> tại Bảng VR, bấm <b>Back / B</b> ở Bảng VR, hoặc bấm nút <b>X</b> của Google Cardboard.\n" +
                "• Nên tháo kính và nghỉ ngơi ngay nếu thấy mỏi mắt hoặc chóng mặt.\n\n" +
                "<b><color=#34D399>6. LỘ TRÌNH 3 TRẢI NGHIỆM TRONG ORBITAL</color></b>\n" +
                "• <b>Bảng VR → VÀO KHÁM PHÁ</b> → Quan sát 8 hành tinh & thẻ NASA.\n" +
                "• Chọn <b>BẮT ĐẦU HÀNH TRÌNH</b> để tới từng hành tinh (3 chủ đề).\n" +
                "• Chọn <b>KIẾN TẠO HỆ MẶT TRỜI</b> để tùy chỉnh quỹ đạo & tốc độ minh họa.";

            Transform backBtnTf = userGuideTf.Find("NutQuayLai") ?? userGuideTf.Find("BtnBack");
            if (backBtnTf != null)
            {
                SetRect((RectTransform)backBtnTf, new Vector2(0f, -382f), new Vector2(360f, 84f));
            }

            return bodyTmp;
        }

        private static TMP_Text RefineInfoSubPanel(
            Transform panelTf,
            string headerTitle,
            string fallbackBodyText,
            TMP_FontAsset viFont,
            Vector2 panelSize)
        {
            SetRect((RectTransform)panelTf, Vector2.zero, panelSize);

            TMP_Text header = (panelTf.Find("TieuDeBang") ?? panelTf.Find("HeaderText"))?.GetComponent<TMP_Text>();
            if (header != null)
            {
                header.font = viFont;
                header.text = headerTitle;
                header.fontSize = 36f;
                SetRect(header.rectTransform, new Vector2(0f, panelSize.y * 0.5f - 66f), new Vector2(panelSize.x - 140f, 64f));
            }

            RemoveChildIfExists(panelTf, "InfoContentCard");
            string subCardName = panelTf.name.StartsWith("Bang", StringComparison.Ordinal)
                ? "KhungNoiDung" + panelTf.name.Substring(4)
                : "KhungNoiDung" + panelTf.name;
            GameObject card = EnsureSubCard(panelTf, subCardName, new Vector2(0f, 12f), new Vector2(panelSize.x - 130f, panelSize.y - 290f));
            TMP_Text body = (card.transform.Find("NoiDungBang") ?? panelTf.Find("NoiDungBang") ?? panelTf.Find("BodyText"))?.GetComponent<TMP_Text>();
            if (body == null)
            {
                body = card.GetComponentInChildren<TMP_Text>(true);
            }
            if (body != null)
            {
                body.gameObject.name = "NoiDungBang";
            }

            if (body != null)
            {
                body.transform.SetParent(card.transform, false);
                body.font = viFont;
                body.alignment = TextAlignmentOptions.TopLeft;
                body.fontSize = 22f;
                body.enableAutoSizing = false;
                body.lineSpacing = 6f;
                body.color = new Color(0.92f, 0.95f, 0.99f, 1f);
                SetRect(body.rectTransform, Vector2.zero, new Vector2(panelSize.x - 190f, panelSize.y - 340f));
                body.text = fallbackBodyText;
            }

            Transform backBtnTf = panelTf.Find("NutQuayLai") ?? panelTf.Find("BtnBack");
            if (backBtnTf != null)
            {
                SetRect((RectTransform)backBtnTf, new Vector2(0f, -panelSize.y * 0.5f + 78f), new Vector2(360f, 88f));
            }

            return body;
        }

        private static GameObject EnsureCreditsPanel(
            Transform safeTf,
            Transform templatePanelTf,
            TMP_FontAsset viFont,
            out Button btnCreditsBack,
            out ScrollRect creditsScrollRect,
            out RectTransform creditsContentRect,
            out TMP_Text creditsBodyText,
            out Button btnLicOverview,
            out Button btnLicCCBY4,
            out Button btnLicCCBY3,
            out Button btnLicInterOFL,
            out Button btnLicLiberationOFL,
            out Button btnLicNasaNotice,
            out Button btnLicCC0,
            out Button btnCreditsScrollUp,
            out Button btnCreditsScrollDown)
        {
            Transform existing = safeTf.Find("BangNguonTuLieu") ?? safeTf.Find("CreditsPanel");
            GameObject creditsGo;
            if (existing != null)
            {
                creditsGo = existing.gameObject;
                creditsGo.name = "BangNguonTuLieu";
            }
            else
            {
                creditsGo = UnityEngine.Object.Instantiate(templatePanelTf.gameObject, safeTf, false);
                creditsGo.name = "BangNguonTuLieu";
            }

            creditsGo.SetActive(false);
            Transform creditsTf = creditsGo.transform;
            SetRect((RectTransform)creditsTf, Vector2.zero, new Vector2(1500f, 920f));

            // Clean old sub-elements so regeneration stays strictly idempotent
            RemoveChildIfExists(creditsTf, "GuideControlsCard");
            RemoveChildIfExists(creditsTf, "GuideComfortCard");
            RemoveChildIfExists(creditsTf, "KhungHuongDanDieuKhien");
            RemoveChildIfExists(creditsTf, "KhungHuongDanThoaiMai");
            RemoveChildIfExists(creditsTf, "BodyText");
            RemoveChildIfExists(creditsTf, "NoiDungBang");
            RemoveChildIfExists(creditsTf, "CreditsContentCard");
            RemoveChildIfExists(creditsTf, "KhungNoiDungNguon");
            RemoveChildIfExists(creditsTf, "LicenseTabsBar");
            RemoveChildIfExists(creditsTf, "ThanhTabGiayPhep");
            RemoveChildIfExists(creditsTf, "BtnLicScrollUp");
            RemoveChildIfExists(creditsTf, "BtnLicScrollDown");
            RemoveChildIfExists(creditsTf, "NutCuonLen");
            RemoveChildIfExists(creditsTf, "NutCuonXuong");

            TMP_Text header = (creditsTf.Find("TieuDeBang") ?? creditsTf.Find("HeaderText"))?.GetComponent<TMP_Text>();
            if (header != null)
            {
                header.font = viFont;
                header.text = "NGUỒN TƯ LIỆU & GIẤY PHÉP BÊN THỨ BA";
                header.fontSize = 32f;
                SetRect(header.rectTransform, new Vector2(0f, 404f), new Vector2(1380f, 56f));
            }

            Transform backTf = creditsTf.Find("NutQuayLai") ?? creditsTf.Find("BtnBack");
            btnCreditsBack = backTf != null ? backTf.GetComponent<Button>() : null;
            if (backTf != null)
            {
                backTf.gameObject.name = "NutQuayLai";
                SetRect((RectTransform)backTf, new Vector2(0f, -396f), new Vector2(340f, 76f));
                AdjustChildTmpFontSize(backTf, 23f);
            }

            // Tab Bar for Switching Overview vs Full Bundled License Texts (StreamingAssets/ThirdPartyLicenses/)
            var tabsBar = new GameObject("ThanhTabGiayPhep", typeof(RectTransform));
            tabsBar.transform.SetParent(creditsTf, false);
            SetRect((RectTransform)tabsBar.transform, new Vector2(0f, 336f), new Vector2(1400f, 58f));

            btnLicOverview = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabTongQuan", "Tổng quan", new Vector2(-600f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicCCBY4 = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabCCBY4", "CC BY 4.0", new Vector2(-400f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicCCBY3 = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabCCBY3", "CC BY 3.0", new Vector2(-200f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicInterOFL = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabInterOFL", "Inter OFL 1.1", new Vector2(0f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicLiberationOFL = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabLiberationOFL", "Liberation OFL", new Vector2(200f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicNasaNotice = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabNguonNASA", "Nguồn NASA", new Vector2(400f, 0f), new Vector2(186f, 52f), viFont, 18f);
            btnLicCC0 = CreateCreditsActionButton(tabsBar.transform, btnCreditsBack, "TabCC0", "CC0 1.0", new Vector2(600f, 0f), new Vector2(186f, 52f), viFont, 18f);

            // Scrollable Card Container
            GameObject card = EnsureSubCard(creditsTf, "KhungNoiDungNguon", new Vector2(0f, -20f), new Vector2(1400f, 620f));
            var scrollRect = card.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;

            // Scroll Viewport with RectMask2D
            var viewportGo = new GameObject("KhungHienThiNguon", typeof(RectTransform), typeof(RectMask2D));
            viewportGo.transform.SetParent(card.transform, false);
            var vpRt = (RectTransform)viewportGo.transform;
            vpRt.anchorMin = new Vector2(0f, 0f);
            vpRt.anchorMax = new Vector2(1f, 1f);
            vpRt.offsetMin = new Vector2(22f, 16f);
            vpRt.offsetMax = new Vector2(-40f, -16f);

            // Vertical Scrollbar along right edge
            var sbTrackGo = new GameObject("ThanhCuonNguon", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbTrackGo.transform.SetParent(card.transform, false);
            var sbTrackRt = (RectTransform)sbTrackGo.transform;
            sbTrackRt.anchorMin = new Vector2(1f, 0f);
            sbTrackRt.anchorMax = new Vector2(1f, 1f);
            sbTrackRt.pivot = new Vector2(1f, 0.5f);
            sbTrackRt.anchoredPosition = new Vector2(-10f, 0f);
            sbTrackRt.sizeDelta = new Vector2(16f, -32f);
            sbTrackGo.GetComponent<Image>().color = new Color(0.15f, 0.22f, 0.36f, 0.85f);

            var sbSlideGo = new GameObject("SlidingArea", typeof(RectTransform));
            sbSlideGo.transform.SetParent(sbTrackGo.transform, false);
            var sbSlideRt = (RectTransform)sbSlideGo.transform;
            sbSlideRt.anchorMin = Vector2.zero;
            sbSlideRt.anchorMax = Vector2.one;
            sbSlideRt.offsetMin = Vector2.zero;
            sbSlideRt.offsetMax = Vector2.zero;

            var sbHandleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            sbHandleGo.transform.SetParent(sbSlideGo.transform, false);
            var sbHandleRt = (RectTransform)sbHandleGo.transform;
            sbHandleRt.anchorMin = Vector2.zero;
            sbHandleRt.anchorMax = Vector2.one;
            sbHandleRt.offsetMin = Vector2.zero;
            sbHandleRt.offsetMax = Vector2.zero;
            var handleImg = sbHandleGo.GetComponent<Image>();
            handleImg.color = new Color(0.22f, 0.74f, 0.97f, 0.92f);

            var scrollbar = sbTrackGo.GetComponent<Scrollbar>();
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scrollbar.handleRect = sbHandleRt;
            scrollbar.targetGraphic = handleImg;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            // Content Root inside Viewport
            var contentGo = new GameObject("NoiDungNguon", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            creditsContentRect = (RectTransform)contentGo.transform;
            creditsContentRect.anchorMin = new Vector2(0f, 1f);
            creditsContentRect.anchorMax = new Vector2(1f, 1f);
            creditsContentRect.pivot = new Vector2(0.5f, 1f);
            creditsContentRect.anchoredPosition = Vector2.zero;
            creditsContentRect.sizeDelta = new Vector2(0f, 800f);

            var bodyGo = new GameObject("VanBanNguonTuLieu", typeof(RectTransform), typeof(TextMeshProUGUI));
            bodyGo.transform.SetParent(contentGo.transform, false);
            creditsBodyText = bodyGo.GetComponent<TMP_Text>();
            creditsBodyText.font = viFont;
            creditsBodyText.alignment = TextAlignmentOptions.TopLeft;
            creditsBodyText.fontSize = 19.5f;
            creditsBodyText.enableAutoSizing = false;
            creditsBodyText.lineSpacing = 4.5f;
            creditsBodyText.richText = true;
            creditsBodyText.overflowMode = TextOverflowModes.Overflow;
            creditsBodyText.textWrappingMode = TextWrappingModes.Normal;
            creditsBodyText.color = new Color(0.92f, 0.95f, 0.99f, 1f);

            var bodyRt = creditsBodyText.rectTransform;
            bodyRt.anchorMin = new Vector2(0f, 1f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 1f);
            bodyRt.anchoredPosition = new Vector2(0f, -6f);
            bodyRt.sizeDelta = new Vector2(-12f, 800f);

            creditsBodyText.text =
                "<b><color=#38BDF8>1. ẢNH BỀ MẶT HÀNH TINH, MẶT TRỜI, MẶT TRĂNG & BẦU TRỜI (SOLAR SYSTEM SCOPE)</color></b>\n" +
                "• <b>Tác giả / Nguồn:</b> Solar System Scope (INOVE) — https://www.solarsystemscope.com/textures/\n" +
                "• <b>Giấy phép:</b> Creative Commons Attribution 4.0 International (CC BY 4.0) — https://creativecommons.org/licenses/by/4.0/\n" +
                "• <b>Ghi nhận thay đổi trong Unity:</b> Tệp ảnh gốc không bị chỉnh sửa nội dung pixel; khi nhập vào Unity chỉ tối ưu dung lượng và định dạng đồ họa ASTC cho VR di động (Default/PC maxTextureSize 4096 px; Android giữ 4096 px cho Trái Đất Daymap/Nightmap, Mặt Trăng, nền Ngân Hà, vành đai Sao Thổ và 2048 px cho các hành tinh còn lại; cấu hình 8k_earth_normal_map.tif làm bản đồ pháp tuyến và 8k_earth_nightmap.jpg cho chế độ Ban đêm của Trái Đất).\n\n" +
                "<b><color=#38BDF8>2. MÔ HÌNH TRẠM VŨ TRỤ QUỐC TẾ ISS (HÀNH TRÌNH TRÁI ĐẤT)</color></b>\n" +
                "• <b>Mô hình:</b> International Space Station — <b>Tác giả:</b> Poly by Google\n" +
                "• <b>Nguồn lưu trữ:</b> https://poly.pizza/m/d3Fq5H6ne8E  |  <b>Giấy phép:</b> CC-BY 3.0 (CC BY 3.0) — https://creativecommons.org/licenses/by/3.0/\n" +
                "• <b>Ghi nhận thay đổi:</b> Nhập định dạng .glb qua Unity glTFast kèm mipmaps và thu tỷ lệ hiển thị phục vụ minh họa giáo dục trong cảnh Hành trình vũ trụ (không sửa hình học gốc).\n\n" +
                "<b><color=#38BDF8>3. PHÔNG CHỮ GIAO DIỆN CHÍNH INTER & PHÔNG DỰ PHÒNG LIBERATION SANS</color></b>\n" +
                "• <b>Phông Inter:</b> Bản quyền thuộc <b>The Inter Project Authors</b> (Copyright (c) 2016–2019 The Inter Project Authors) — <b>Giấy phép:</b> SIL Open Font License 1.1 (SIL OFL 1.1). Lưu ý: Chỉ ghi tên trên giao diện là chưa đủ cho OFL; toàn văn giấy phép và thông báo bản quyền đầy đủ được đóng gói kèm ứng dụng tại <i>ThirdPartyLicenses/Inter_SIL_OFL_1.1.txt</i> (bấm nút <b>Inter OFL 1.1</b> ở trên để xem).\n" +
                "• <b>Phông Liberation Sans:</b> Bản quyền Google Corporation (2010) & Red Hat, Inc. (2012) — <b>SIL OFL 1.1</b> (Tên bảo lưu: Liberation, Arimo, Tinos, Cousine); toàn văn đóng gói tại <i>ThirdPartyLicenses/LiberationSans_SIL_OFL_1.1.txt</i>.\n\n" +
                "<b><color=#38BDF8>4. DỮ LIỆU KHOA HỌC & TƯ LIỆU NASA (MÔ HÌNH & ẢNH VỆ TINH)</color></b>\n" +
                "• <b>Nguồn:</b> NASA Solar System Exploration, NASA NSSDCA Planetary Fact Sheet & NASA 3D Resources (nasa3d.arc.nasa.gov — JPL-Caltech, GSFC, ARC, JSC), gồm Cassini-Huygens, Voyager 2 và bản đồ vệ tinh.\n" +
                "• <b>Tuyên bố không bảo trợ:</b> ORBITAL là dự án giáo dục phi lợi nhuận sử dụng tư liệu công khai của NASA; ứng dụng <b>KHÔNG liên kết, KHÔNG được NASA bảo trợ, tài trợ, hợp tác hay phê duyệt</b>, và không sử dụng huy hiệu/logo NASA. Tư liệu NASA không áp dụng giấy phép Creative Commons (bấm nút <b>Nguồn NASA</b> để xem chi tiết).\n\n" +
                "<b><color=#38BDF8>5. TÀI NGUYÊN CC0 1.0 PUBLIC DOMAIN & NỀN TẢNG KỸ THUẬT</color></b>\n" +
                "• <b>Ultimate Space Kit (bản March 2023)</b> bởi <b>@Quaternius</b> (Xe tự hành Rover Sao Hỏa) — <b>CC0 1.0 Universal</b> (tệp CC0 March 2023 tách biệt với các gói phát hành sau dùng QAL). Không bắt buộc ghi công theo CC0.\n" +
                "• <b>Interface Sounds (v1.0) & Particle Pack (v1.1)</b> bởi <b>Kenney (kenney.nl)</b> — <b>CC0 1.0 Public Domain</b>.\n" +
                "• <b>Nền tảng:</b> Unity 6.3 LTS (6000.3.27f2), Google Cardboard XR Plugin (1.36.0), TextMesh Pro.";

            Canvas.ForceUpdateCanvases();
            creditsBodyText.ForceMeshUpdate();
            float fittedHeight = Mathf.Max(580f, creditsBodyText.preferredHeight + 36f);
            bodyRt.sizeDelta = new Vector2(-12f, fittedHeight);
            creditsContentRect.sizeDelta = new Vector2(0f, fittedHeight);

            scrollRect.viewport = vpRt;
            scrollRect.content = creditsContentRect;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scrollRect.verticalNormalizedPosition = 1f;
            creditsScrollRect = scrollRect;

            // Bottom Scroll Controls for D-pad / Keyboard / Touch alongside NutQuayLai
            btnCreditsScrollUp = CreateCreditsActionButton(creditsTf, btnCreditsBack, "NutCuonLen", "Cuộn lên", new Vector2(-420f, -396f), new Vector2(220f, 70f), viFont, 20f);
            btnCreditsScrollDown = CreateCreditsActionButton(creditsTf, btnCreditsBack, "NutCuonXuong", "Cuộn xuống", new Vector2(420f, -396f), new Vector2(220f, 70f), viFont, 20f);

            // Explicit Keyboard / Gamepad navigation inside CreditsPanel
            SetExplicitNav(btnLicOverview, up: btnCreditsBack, down: btnCreditsScrollUp, left: btnLicCC0, right: btnLicCCBY4);
            SetExplicitNav(btnLicCCBY4, up: btnCreditsBack, down: btnCreditsScrollUp, left: btnLicOverview, right: btnLicCCBY3);
            SetExplicitNav(btnLicCCBY3, up: btnCreditsBack, down: btnCreditsBack, left: btnLicCCBY4, right: btnLicInterOFL);
            SetExplicitNav(btnLicInterOFL, up: btnCreditsBack, down: btnCreditsBack, left: btnLicCCBY3, right: btnLicLiberationOFL);
            SetExplicitNav(btnLicLiberationOFL, up: btnCreditsBack, down: btnCreditsBack, left: btnLicInterOFL, right: btnLicNasaNotice);
            SetExplicitNav(btnLicNasaNotice, up: btnCreditsBack, down: btnCreditsScrollDown, left: btnLicLiberationOFL, right: btnLicCC0);
            SetExplicitNav(btnLicCC0, up: btnCreditsBack, down: btnCreditsScrollDown, left: btnLicNasaNotice, right: btnLicOverview);

            SetExplicitNav(btnCreditsScrollUp, up: btnLicOverview, down: btnLicOverview, left: btnCreditsScrollDown, right: btnCreditsBack);
            SetExplicitNav(btnCreditsBack, up: btnLicInterOFL, down: btnLicOverview, left: btnCreditsScrollUp, right: btnCreditsScrollDown);
            SetExplicitNav(btnCreditsScrollDown, up: btnLicCC0, down: btnLicCC0, left: btnCreditsBack, right: btnCreditsScrollUp);

            return creditsGo;
        }

        private static Button CreateCreditsActionButton(
            Transform parent,
            Button template,
            string goName,
            string labelText,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            TMP_FontAsset viFont,
            float fontSize)
        {
            var go = UnityEngine.Object.Instantiate(template.gameObject, parent, false);
            go.name = goName;
            SetRect((RectTransform)go.transform, anchoredPos, sizeDelta);
            Button btn = go.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            TMP_Text txt = go.GetComponentInChildren<TMP_Text>(true);
            if (txt != null)
            {
                txt.font = viFont;
                txt.text = labelText;
                txt.fontSize = fontSize;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 14f;
                txt.fontSizeMax = fontSize;
            }
            return btn;
        }

        private static GameObject EnsureSubCard(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            Transform existing = parent.Find(name);
            GameObject card = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);
            card.transform.SetSiblingIndex(0);

            SetRect((RectTransform)card.transform, pos, size);
            Image img = card.GetComponent<Image>();
            img.color = new Color(0.06f, 0.10f, 0.18f, 0.88f);
            img.raycastTarget = false;
            return card;
        }

        private static void RemoveChildIfExists(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null)
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }

        private static void AdjustChildTmpFontSize(Transform root, float fontSize)
        {
            TMP_Text tmp = root.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null)
            {
                tmp.fontSize = fontSize;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 17f;
                tmp.fontSizeMax = fontSize;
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

        private static void PolishEducationalAssets()
        {
            // Reconcile minor Hub/Journey wording and numerical alignment against NASA NSSDCA / NASA Science
            UpdatePlanetFact(
                "Assets/ORBITAL/ScriptableObjects/Planets/Planet_06_Saturn.asset",
                2,
                "Sao Thổ hiện là hành tinh có nhiều vệ tinh tự nhiên nhất Hệ Mặt Trời (hàng trăm vệ tinh được xác nhận), nổi bật như Titan và Enceladus.");

            UpdatePlanetFact(
                "Assets/ORBITAL/ScriptableObjects/Planets/Planet_07_Uranus.asset",
                1,
                "Độ nghiêng cực đoan tạo ra bốn mùa kéo dài khoảng 21 năm, khiến mỗi vùng cực đón nắng hoặc chìm trong bóng tối liên tục tới 42 năm.");

            UpdateJourneyText(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_04_Mars.asset",
                arrivalIntro: "Sao Hỏa có đường kính trung bình 6.779,0 km và quay cách Mặt Trời 227,96 triệu km (~1,52 AU), nổi bật với lớp bụi oxit sắt đỏ cam.",
                vp0Summary: "Sao Hỏa có đường kính trung bình 6.779,0 km và quay cách Mặt Trời 227,96 triệu km (~1,52 AU), nổi bật với lớp bụi oxit sắt đỏ cam.");

            UpdateJourneyText(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_05_Jupiter.asset",
                arrivalIntro: "Sao Mộc có đường kính 139.822 km (lớn gấp hơn 11 lần Trái Đất), cách Mặt Trời 778,48 triệu km (~5,20 AU) và tự quay nhanh nhất Hệ Mặt Trời (9,9 giờ).",
                vp0Summary: "Sao Mộc có đường kính 139.822 km (lớn gấp hơn 11 lần Trái Đất), cách Mặt Trời 778,48 triệu km (~5,20 AU) và tự quay nhanh nhất Hệ Mặt Trời (9,9 giờ).");

            UpdateJourneyText(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_06_Saturn.asset",
                arrivalIntro: "Sao Thổ có đường kính 116.464 km và cách Mặt Trời 1.432,04 triệu km (~9,57 AU), nổi bật với hệ vành đai phẳng trải rộng hàng trăm nghìn km.",
                vp0Summary: "Sao Thổ có đường kính 116.464 km và cách Mặt Trời 1.432,04 triệu km (~9,57 AU), nổi bật với hệ vành đai phẳng trải rộng hàng trăm nghìn km.",
                vp1Subtitle1: "Dù đường kính đạt 116.464 km, một ngày tự quay trên Sao Thổ chỉ dài khoảng 10,7 giờ.");

            UpdateJourneyText(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_07_Uranus.asset",
                arrivalIntro: "Sao Thiên Vương có đường kính 50.724 km và cách Mặt Trời 2.867,04 triệu km (~19,17 AU). Khí metan (CH4) hấp thụ ánh sáng đỏ, tạo sắc xanh ngọc lam.",
                vp0Summary: "Sao Thiên Vương có đường kính 50.724 km và cách Mặt Trời 2.867,04 triệu km (~19,17 AU). Khí metan (CH4) hấp thụ ánh sáng đỏ, tạo sắc xanh ngọc lam.",
                vp1Subtitle0: "Một năm trên Sao Thiên Vương kéo dài 84,02 năm Trái Đất, nên mỗi vùng cực đón nắng 42 năm rồi chìm trong bóng tối 42 năm.");

            UpdateJourneyText(
                "Assets/ORBITAL/ScriptableObjects/Journey/Journey_08_Neptune.asset",
                arrivalIntro: "Sao Hải Vương có đường kính 49.244 km, quay cách Mặt Trời trung bình 4.514,95 triệu km (~30,18 AU) và mất tới 164,79 năm Trái Đất để quay trọn một vòng.",
                vp0Summary: "Sao Hải Vương có đường kính 49.244 km, quay cách Mặt Trời trung bình 4.514,95 triệu km (~30,18 AU) và mất tới 164,79 năm Trái Đất để quay trọn một vòng.");

            AssetDatabase.SaveAssets();
        }

        private static void UpdatePlanetFact(string assetPath, int factIndex, string value)
        {
            var def = AssetDatabase.LoadAssetAtPath<OrbitalPlanetDefinition>(assetPath);
            if (def == null)
            {
                throw new InvalidOperationException($"Missing planet asset: {assetPath}");
            }

            var so = new SerializedObject(def);
            SerializedProperty factsProp = so.FindProperty("interestingFactsVietnamese");
            if (factsProp != null && factsProp.arraySize > factIndex)
            {
                factsProp.GetArrayElementAtIndex(factIndex).stringValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(def);
            }
        }

        private static void UpdateJourneyText(
            string assetPath,
            string arrivalIntro = null,
            string vp0Summary = null,
            string vp1Subtitle0 = null,
            string vp1Subtitle1 = null)
        {
            var dest = AssetDatabase.LoadAssetAtPath<OrbitalJourneyDestination>(assetPath);
            if (dest == null)
            {
                throw new InvalidOperationException($"Missing journey asset: {assetPath}");
            }

            var so = new SerializedObject(dest);
            if (!string.IsNullOrEmpty(arrivalIntro))
            {
                so.FindProperty("arrivalIntroVietnamese").stringValue = arrivalIntro;
            }

            SerializedProperty vps = so.FindProperty("viewpoints");
            if (vps != null && vps.arraySize >= 2)
            {
                if (!string.IsNullOrEmpty(vp0Summary))
                {
                    vps.GetArrayElementAtIndex(0).FindPropertyRelative("summaryVietnamese").stringValue = vp0Summary;
                }

                SerializedProperty vp1Subs = vps.GetArrayElementAtIndex(1).FindPropertyRelative("subtitleLinesVietnamese");
                if (vp1Subs != null)
                {
                    if (!string.IsNullOrEmpty(vp1Subtitle0) && vp1Subs.arraySize > 0)
                    {
                        vp1Subs.GetArrayElementAtIndex(0).stringValue = vp1Subtitle0;
                    }
                    if (!string.IsNullOrEmpty(vp1Subtitle1) && vp1Subs.arraySize > 1)
                    {
                        vp1Subs.GetArrayElementAtIndex(1).stringValue = vp1Subtitle1;
                    }
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(dest);
        }

        private static void VerifyMainVRSceneFonts(TMP_FontAsset viFont)
        {
            Scene mainScene = EditorSceneManager.OpenScene(MainVRScenePath, OpenSceneMode.Single);
            int fixedCount = AssignVietnameseFontInActiveScene(viFont);
            if (fixedCount > 0)
            {
                EditorSceneManager.MarkSceneDirty(mainScene);
                EditorSceneManager.SaveScene(mainScene);
            }
        }

        private static int AssignVietnameseFontInActiveScene(TMP_FontAsset viFont)
        {
            int updated = 0;
            TMP_Text[] allTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (TMP_Text tmp in allTexts)
            {
                if (tmp == null) continue;
                if (!ReferenceEquals(tmp.font, viFont))
                {
                    tmp.font = viFont;
                    EditorUtility.SetDirty(tmp);
                    updated++;
                }
            }
            return updated;
        }

        public static string VerifyPreFlightTextFit()
        {
            EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            OrbitalPreFlightUIController ui = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>(FindObjectsInactive.Include);
            GameObject safeArea = GameObject.Find("GiaoDienChuanBi/VungAnToan") ?? GameObject.Find("PreFlightCanvas/SafeAreaContainer");
            if (ui == null || safeArea == null)
            {
                return "MISSING PreFlightUIController / VungAnToan";
            }

            var panelNames = new[]
            {
                "BangTrangChu",
                "BangThietLapKinhVR",
                "BangKiemTraThietBi",
                "BangCaiDatDieuKhien",
                "BangHuongDanSuDung",
                "BangThongBaoVaoVR",
                "BangNguonTuLieu"
            };

            int overflows = 0;
            int totalChecks = 0;
            var details = new List<string>();

            ui.OpenDeviceCheck();
            ui.OpenControlSettings();

            foreach (string panelName in panelNames)
            {
                Transform p = safeArea.transform.Find(panelName);
                if (p == null)
                {
                    overflows++;
                    details.Add($"MissingPanel:{panelName}");
                    continue;
                }

                bool wasActive = p.gameObject.activeSelf;
                p.gameObject.SetActive(true);
                TMP_Text[] tmps = p.GetComponentsInChildren<TMP_Text>(true);
                foreach (TMP_Text tmp in tmps)
                {
                    if (tmp == null) continue;
                    totalChecks++;
                    tmp.ForceMeshUpdate();
                    float prefH = tmp.preferredHeight;
                    float boxH = tmp.rectTransform.rect.height;
                    if (prefH > boxH + 1.5f || tmp.isTextOverflowing)
                    {
                        overflows++;
                        details.Add($"{panelName}.{tmp.name}(prefH={prefH:F1}>boxH={boxH:F1})");
                    }
                }
                p.gameObject.SetActive(wasActive);
            }

            EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            return overflows == 0
                ? $"PREFLIGHT_TEXT_FIT_OK (0 overflows across {panelNames.Length} panels, {totalChecks} checks)"
                : $"PREFLIGHT_OVERFLOWS={overflows}: {string.Join("; ", details)}";
        }
    }
}
