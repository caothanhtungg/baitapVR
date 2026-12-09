using System;
using System.Collections.Generic;
using ORBITAL.Integrations.Cardboard;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Safely deletes unused <c>SampleScene</c>, renames project scenes to Vietnamese
    /// (<c>ManHinhChuanBi.unity</c>, <c>KhongGianVR.unity</c>) while preserving .meta GUIDs,
    /// and renames major scene GameObject hierarchies cleanly without breaking serialized references.
    /// </summary>
    public static class OrbitalVietnameseRenameTool
    {
        public const string OldPreFlightScenePath = "Assets/Scenes/PreFlightScene.unity";
        public const string NewPreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        public const string OldMainVrScenePath = "Assets/Scenes/MainVRScene.unity";
        public const string NewMainVrScenePath = "Assets/Scenes/KhongGianVR.unity";

        private static readonly (string Path, string NewName)[] PreFlightPathRenames =
        {
            ("PreFlightCamera", "CameraManHinhCho"),
            ("OrbitalXRSessionManager", "QuanLyPhienXR"),
            ("EventSystem", "HeThongSuKien"),

            ("PreFlightSpaceBackdrop/SpaceSunLight", "AnhSangMatTroiNen"),
            ("PreFlightSpaceBackdrop/StarfieldDome", "VomBauTroiSao"),
            ("PreFlightSpaceBackdrop/TwinklingStarsParticles", "HatSaoLapLanh"),
            ("PreFlightSpaceBackdrop/ShootingStarsParticles", "HatSaoBang"),
            ("PreFlightSpaceBackdrop/BackdropEarthGroup/EarthBody", "KhoiTraiDat"),
            ("PreFlightSpaceBackdrop/BackdropEarthGroup/EarthClouds", "LopMayTraiDat"),
            ("PreFlightSpaceBackdrop/BackdropEarthGroup/EarthAtmosphereGlow", "HaoQuangKhiQuyen"),
            ("PreFlightSpaceBackdrop/BackdropEarthGroup", "CumTraiDatNen"),
            ("PreFlightSpaceBackdrop/BackdropSaturnGroup/SaturnBody", "KhoiSaoTho"),
            ("PreFlightSpaceBackdrop/BackdropSaturnGroup/SaturnRings", "VanhDaiSaoTho"),
            ("PreFlightSpaceBackdrop/BackdropSaturnGroup", "CumSaoThoNen"),
            ("PreFlightSpaceBackdrop/DistantSunCoronaGlow", "QuangSangMatTroiXa"),
            ("PreFlightSpaceBackdrop", "NenVuTru3D"),

            ("PreFlightCanvas/Background/TopAccentStrip", "ThanhNhanTren"),
            ("PreFlightCanvas/Background", "NenGiaoDien"),

            ("PreFlightCanvas/SafeAreaContainer/HomePanel/HomeTopAccent", "VienTrenTrangChu"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/HeroAuroraGlow", "HaoQuangTieuDe"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/OrbitalEmblemRing", "VongBieuTuongORBITAL"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/ObservatoryBadgePill/TelemetryDot", "ChamTrangThai"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/ObservatoryBadgePill/ObservatoryBadgeText", "NhanTramQuanSatText"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/ObservatoryBadgePill", "NhanTramQuanSat"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/TitleText", "TieuDeChinh"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/SubtitleText", "PhuDeChinh"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/StatusTelemetryCapsule", "VienTrangThaiHeThong"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/StatusSubtitleText", "TrangThaiHeThongText"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnViewerSetup", "NutThietLapKinhVR"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnDeviceCheck", "NutKiemTraThietBi"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnControlSettings", "NutCaiDatDieuKhien"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnUserGuide", "NutHuongDanSuDung"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnCredits", "NutNguonTuLieu"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/EnterVRGlow", "HaoQuangVaoVR"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/BtnEnterVR", "NutVaoCheDoVR"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/VREntryStatusText", "TrangThaiVaoVRText"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/FooterDivider", "DuongKeChanTrang"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel/FooterHintText", "GoiYChanTrangText"),
            ("PreFlightCanvas/SafeAreaContainer/HomePanel", "BangTrangChu"),

            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/BtnOptionUseSaved", "NutChonCauHinhDaLuu"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/BtnOptionGeneric", "NutChonKinhPhoThong"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/BtnOptionScanQr", "NutQuetMaQR"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/BtnSaveSelection", "NutLuuCauHinh"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/ViewerSetupPanel", "BangThietLapKinhVR"),

            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel/InfoContentCard/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel/InfoContentCard", "KhungNoiDungThietBi"),
            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/DeviceCheckPanel", "BangKiemTraThietBi"),

            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel/InfoContentCard/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel/InfoContentCard", "KhungNoiDungDieuKhien"),
            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/ControlSettingsPanel", "BangCaiDatDieuKhien"),

            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/GuideControlsCard/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/GuideControlsCard", "KhungHuongDanDieuKhien"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/GuideComfortCard/ComfortGuideText", "HuongDanThoaiMaiText"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/GuideComfortCard", "KhungHuongDanThoaiMai"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/UserGuidePanel", "BangHuongDanSuDung"),

            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel/InfoContentCard/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel/BodyText", "NoiDungBang"),
            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel/InfoContentCard", "KhungNoiDungThongBaoVR"),
            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/EnterVRNoticePanel", "BangThongBaoVaoVR"),

            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/HeaderText", "TieuDeBang"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicOverview", "TabTongQuan"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicCCBY4", "TabCCBY4"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicCCBY3", "TabCCBY3"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicInterOFL", "TabInterOFL"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicLiberationOFL", "TabLiberationOFL"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicNasaNotice", "TabNguonNASA"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar/BtnLicCC0", "TabCC0"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/LicenseTabsBar", "ThanhTabGiayPhep"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/CreditsContentCard/CreditsViewport/CreditsContent/CreditsBodyText", "VanBanNguonTuLieu"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/CreditsContentCard/CreditsViewport/CreditsContent", "NoiDungNguon"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/CreditsContentCard/CreditsViewport", "KhungHienThiNguon"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/CreditsContentCard/CreditsScrollbar", "ThanhCuonNguon"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/CreditsContentCard", "KhungNoiDungNguon"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/BtnLicScrollUp", "NutCuonLen"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/BtnLicScrollDown", "NutCuonXuong"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel/BtnBack", "NutQuayLai"),
            ("PreFlightCanvas/SafeAreaContainer/CreditsPanel", "BangNguonTuLieu"),

            ("PreFlightCanvas/SafeAreaContainer", "VungAnToan"),
            ("PreFlightCanvas", "GiaoDienChuanBi")
        };

        private static readonly (string Path, string NewName)[] MainVrPathRenames =
        {
            ("Directional Light", "AnhSangChinh"),
            ("Environment/Floor", "SanDiChuyen"),
            ("Environment/Pillar_1", "Cot_1"),
            ("Environment/Pillar_2", "Cot_2"),
            ("Environment/Pillar_3", "Cot_3"),
            ("Environment/Pillar_4", "Cot_4"),
            ("Environment", "MoiTruong"),

            ("PlayerRig/CameraOffset/Main Camera", "CameraChinh"),
            ("PlayerRig/CameraOffset", "GocNhinCamera"),
            ("PlayerRig", "CumNguoiChoi"),

            ("VRModeManager", "QuanLyCheDoVR"),
            ("EventSystem", "HeThongSuKien"),
            ("OrbitalInputSystem", "HeThongDieuKhien"),

            ("DemoInteractables/Cube_Target", "KhoiLapPhuongMau"),
            ("DemoInteractables/Sphere_Target", "KhoiCauMau"),
            ("DemoInteractables/Cylinder_Target", "KhoiTruMau"),
            ("DemoInteractables", "DoiTuongMauCu"),

            ("VRMenuCanvas/Panel/TitleText", "TieuDeMenuVR"),
            ("VRMenuCanvas/Panel/StatusText", "TrangThaiMenuVR"),
            ("VRMenuCanvas/Panel/BtnEnterGameplay", "NutVaoKhamPha"),
            ("VRMenuCanvas/Panel/BtnStandardMode", "NutCheDoThuong"),
            ("VRMenuCanvas/Panel/BtnGazeMode", "NutCheDoNhin"),
            ("VRMenuCanvas/Panel/BtnToggleVR", "NutBatTatVR"),
            ("VRMenuCanvas/Panel/BtnResetObjects", "NutDatLaiHeMatTroi"),
            ("VRMenuCanvas/Panel/BtnExitVR", "NutThoatVR"),
            ("VRMenuCanvas/Panel/ExitStatusText", "TrangThaiThoatVR"),
            ("VRMenuCanvas/Panel", "KhungMenuVR"),
            ("VRMenuCanvas/GameplayReturnControl", "NutQuayLaiMenuVR"),
            ("VRMenuCanvas", "BangMenuVR")
        };

        [MenuItem("ORBITAL/Integration/Apply Vietnamese Scene & Hierarchy Names")]
        public static void ExecuteAllRenames()
        {
            // 0. Ensure an active non-SampleScene scene is open before deleting SampleScene.unity
            if (AssetDatabase.LoadMainAssetAtPath(OldPreFlightScenePath) != null)
            {
                EditorSceneManager.OpenScene(OldPreFlightScenePath, OpenSceneMode.Single);
            }
            else if (AssetDatabase.LoadMainAssetAtPath(NewPreFlightScenePath) != null)
            {
                EditorSceneManager.OpenScene(NewPreFlightScenePath, OpenSceneMode.Single);
            }

            // 1. Delete unused SampleScene assets cleanly
            if (AssetDatabase.LoadMainAssetAtPath("Assets/Scenes/SampleScene.unity") != null)
            {
                AssetDatabase.DeleteAsset("Assets/Scenes/SampleScene.unity");
            }
            if (AssetDatabase.IsValidFolder("Assets/Scenes/SampleScene"))
            {
                AssetDatabase.DeleteAsset("Assets/Scenes/SampleScene");
            }

            // 2. Rename scenes preserving exact GUIDs
            if (AssetDatabase.LoadMainAssetAtPath(OldPreFlightScenePath) != null &&
                AssetDatabase.LoadMainAssetAtPath(NewPreFlightScenePath) == null)
            {
                string err = AssetDatabase.RenameAsset(OldPreFlightScenePath, "ManHinhChuanBi");
                if (!string.IsNullOrEmpty(err)) throw new InvalidOperationException($"Rename ManHinhChuanBi failed: {err}");
            }

            if (AssetDatabase.LoadMainAssetAtPath(OldMainVrScenePath) != null &&
                AssetDatabase.LoadMainAssetAtPath(NewMainVrScenePath) == null)
            {
                string err = AssetDatabase.RenameAsset(OldMainVrScenePath, "KhongGianVR");
                if (!string.IsNullOrEmpty(err)) throw new InvalidOperationException($"Rename KhongGianVR failed: {err}");
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 3. Enforce strict 2-scene Build Settings (ManHinhChuanBi index 0, KhongGianVR index 1)
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(NewPreFlightScenePath, true),
                new EditorBuildSettingsScene(NewMainVrScenePath, true)
            };

            // 4. Rename Hierarchy in ManHinhChuanBi.unity & fix targetVRScenePath
            Scene preScene = EditorSceneManager.OpenScene(NewPreFlightScenePath, OpenSceneMode.Single);
            ApplyRenamesInActiveScene(preScene, PreFlightPathRenames);
            var vrEntryCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightVREntryCoordinator>(FindObjectsInactive.Include);
            if (vrEntryCoord != null)
            {
                var so = new SerializedObject(vrEntryCoord);
                SerializedProperty p = so.FindProperty("targetVRScenePath");
                if (p != null)
                {
                    p.stringValue = NewMainVrScenePath;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(vrEntryCoord);
                }
            }
            EditorSceneManager.MarkSceneDirty(preScene);
            EditorSceneManager.SaveScene(preScene);

            // 5. Rename Base Hierarchy in KhongGianVR.unity & fix targetPreFlightScenePath
            Scene mainScene = EditorSceneManager.OpenScene(NewMainVrScenePath, OpenSceneMode.Single);
            ApplyRenamesInActiveScene(mainScene, MainVrPathRenames);
            var vrExitCoord = UnityEngine.Object.FindFirstObjectByType<OrbitalVRExitCoordinator>(FindObjectsInactive.Include);
            if (vrExitCoord != null)
            {
                var so = new SerializedObject(vrExitCoord);
                SerializedProperty p = so.FindProperty("targetPreFlightScenePath");
                if (p != null)
                {
                    p.stringValue = NewPreFlightScenePath;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(vrExitCoord);
                }
            }
            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);

            // 6. Leave ManHinhChuanBi open cleanly
            EditorSceneManager.OpenScene(NewPreFlightScenePath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
            Debug.Log("[ORBITAL] Applied SampleScene removal + ManHinhChuanBi/KhongGianVR scene & base hierarchy renames cleanly.");
        }

        private static void ApplyRenamesInActiveScene(Scene scene, (string Path, string NewName)[] rules)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < rules.Length; i++)
            {
                Transform target = FindByHierarchyPath(roots, rules[i].Path);
                if (target != null && !string.Equals(target.name, rules[i].NewName, StringComparison.Ordinal))
                {
                    target.name = rules[i].NewName;
                    EditorUtility.SetDirty(target.gameObject);
                }
            }
        }

        private static Transform FindByHierarchyPath(GameObject[] roots, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string[] parts = path.Split('/');
            Transform current = null;
            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] != null && string.Equals(roots[r].name, parts[0], StringComparison.Ordinal))
                {
                    current = roots[r].transform;
                    break;
                }
            }
            if (current == null) return null;

            for (int i = 1; i < parts.Length; i++)
            {
                current = current.Find(parts[i]);
                if (current == null) return null;
            }
            return current;
        }
    }
}
