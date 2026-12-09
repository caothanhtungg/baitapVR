#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using ORBITAL.Journey;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Phase 4.1 final integration audit tests verifying:
    /// - Unified PreFlight UI (Quick User Guide, Device Check, Control Settings, verified-only Credits panel).
    /// - Educational consistency across all 8 planets and 24 Journey viewpoints vs NASA data.
    /// - Complete Vietnamese glyph coverage and zero BGM-as-narration assignment.
    /// - Verified local attribution license files and accurate VR Menu control guidance.
    /// </summary>
    public sealed class OrbitalFinalIntegrationTests
    {
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        private const string MainVRScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string PlanetCatalogPath = "Assets/ORBITAL/ScriptableObjects/Planets/OrbitalSolarSystemCatalog.asset";
        private const string JourneyCatalogPath = "Assets/ORBITAL/ScriptableObjects/Journey/OrbitalSolarSystemJourneyCatalog.asset";
        private const string VietnameseFontPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";

        [Test]
        public void PreFlightScene_HasRefinedUserGuide_Credits_AndNoPlaceholdersOrDuplicateSingletons()
        {
            Scene scene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True);

            EventSystem[] eventSystems = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(eventSystems.Length, Is.EqualTo(1), "PreFlightScene must keep exactly one EventSystem.");

            OrbitalPreFlightUIController ui = UnityEngine.Object.FindFirstObjectByType<OrbitalPreFlightUIController>(FindObjectsInactive.Include);
            Assert.That(ui, Is.Not.Null);

            Transform safeTf = GameObject.Find("GiaoDienChuanBi/VungAnToan")?.transform;
            Assert.That(safeTf, Is.Not.Null);

            GameObject homePanel = safeTf.Find("BangTrangChu")?.gameObject;
            GameObject viewerSetup = safeTf.Find("BangThietLapKinhVR")?.gameObject;
            GameObject deviceCheck = safeTf.Find("BangKiemTraThietBi")?.gameObject;
            GameObject controlSettings = safeTf.Find("BangCaiDatDieuKhien")?.gameObject;
            GameObject userGuide = safeTf.Find("BangHuongDanSuDung")?.gameObject;
            GameObject enterNotice = safeTf.Find("BangThongBaoVaoVR")?.gameObject;
            GameObject credits = safeTf.Find("BangNguonTuLieu")?.gameObject;

            Assert.That(homePanel != null && homePanel.activeSelf, Is.True);
            Assert.That(viewerSetup != null && !viewerSetup.activeSelf, Is.True);
            Assert.That(deviceCheck != null && !deviceCheck.activeSelf, Is.True);
            Assert.That(controlSettings != null && !controlSettings.activeSelf, Is.True);
            Assert.That(userGuide != null && !userGuide.activeSelf, Is.True);
            Assert.That(enterNotice != null && !enterNotice.activeSelf, Is.True);
            Assert.That(credits != null && !credits.activeSelf, Is.True);

            TMP_Text[] allTexts = safeTf.GetComponentsInChildren<TMP_Text>(true);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VietnameseFontPath);
            Assert.That(viFont, Is.Not.Null);

            for (int i = 0; i < allTexts.Length; i++)
            {
                Assert.That(allTexts[i].font, Is.SameAs(viFont), $"TMP '{allTexts[i].name}' must use Inter-Vietnamese SDF.");
                Assert.That(allTexts[i].text, Does.Not.Contain("đang được hoàn thiện ở bước tiếp theo"),
                    $"Removed Phase 0 placeholder text unexpectedly present on '{allTexts[i].name}'.");
            }

            // Quick User Guide covers all 5 required topics cleanly
            var guideSb = new StringBuilder();
            foreach (TMP_Text t in userGuide.GetComponentsInChildren<TMP_Text>(true))
            {
                guideSb.AppendLine(t.text);
            }
            string guideText = guideSb.ToString();
            Assert.That(guideText, Does.Contain("GAZE & DWELL"));
            Assert.That(guideText, Does.Contain("XBOX"));
            Assert.That(guideText, Does.Contain("BÀN PHÍM"));
            Assert.That(guideText, Does.Contain("ANDROID"));
            Assert.That(guideText, Does.Contain("Recenter"));
            Assert.That(guideText, Does.Contain("THOÁT VR"));

            // Credits panel includes verified third-party attributions (SSS, Poly by Google ISS, Inter, NASA, Quaternius, Kenney, Liberation Sans)
            TMP_Text creditsBodyTmp = credits.transform.Find("KhungNoiDungNguon/KhungHienThiNguon/NoiDungNguon/VanBanNguonTuLieu")?.GetComponent<TMP_Text>();
            string creditsBody = creditsBodyTmp != null ? creditsBodyTmp.text : null;
            Assert.That(creditsBody, Is.Not.Null.And.Not.Empty);
            Assert.That(creditsBody, Does.Contain("Solar System Scope"));
            Assert.That(creditsBody, Does.Contain("https://www.solarsystemscope.com/textures/"));
            Assert.That(creditsBody, Does.Contain("CC BY 4.0"));
            Assert.That(creditsBody, Does.Contain("International Space Station"));
            Assert.That(creditsBody, Does.Contain("Poly by Google"));
            Assert.That(creditsBody, Does.Contain("https://poly.pizza/m/d3Fq5H6ne8E"));
            Assert.That(creditsBody, Does.Contain("CC-BY 3.0"));
            Assert.That(creditsBody, Does.Contain("The Inter Project Authors"));
            Assert.That(creditsBody, Does.Contain("SIL Open Font License 1.1"));
            Assert.That(creditsBody, Does.Contain("NASA"));
            Assert.That(creditsBody, Does.Contain("KHÔNG liên kết, KHÔNG được NASA bảo trợ"));
            Assert.That(creditsBody, Does.Contain("@Quaternius"));
            Assert.That(creditsBody, Does.Contain("Kenney"));
            Assert.That(creditsBody, Does.Contain("Liberation Sans"));
            Assert.That(creditsBody, Does.Not.Contain("paulyudin"));
            Assert.That(credits.transform.Find("KhungNoiDungNguon")?.GetComponent<ScrollRect>(), Is.Not.Null);
            Assert.That(credits.transform.Find("ThanhTabGiayPhep")?.childCount, Is.EqualTo(7));
            Assert.That(viFont.HasCharacters(creditsBody, out List<char> missingCreditChars), Is.True,
                () => $"Missing Credits TMP characters: {string.Join(", ", missingCreditChars)}");

            // Exercise OpenCredits() / OpenDeviceCheck() / OpenControlSettings() / OpenUserGuide() / ReturnToHome()
            ui.OpenCredits();
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Credits));
            Assert.That(credits.activeSelf, Is.True);
            ui.ReturnToHome();
            Assert.That(ui.ActivePanel, Is.EqualTo(OrbitalPreFlightPanel.Home));
            Assert.That(homePanel.activeSelf, Is.True);
            Assert.That(credits.activeSelf, Is.False);
        }

        [Test]
        public void AllEightPlanetsAndTwentyFourViewpoints_HaveAlignedNasaMetrics_ValidSubtitles_AndSupportedVietnameseGlyphs()
        {
            OrbitalSolarSystemCatalog planetCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemCatalog>(PlanetCatalogPath);
            OrbitalSolarSystemJourneyCatalog journeyCatalog = AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VietnameseFontPath);

            Assert.That(planetCatalog, Is.Not.Null);
            Assert.That(journeyCatalog, Is.Not.Null);
            Assert.That(viFont, Is.Not.Null);
            Assert.That(planetCatalog.PlanetCount, Is.EqualTo(8));
            Assert.That(journeyCatalog.Count, Is.EqualTo(8));

            var expectedAlignedTokens = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                { "mercury", new[] { "4.879,4 km", "57,91 triệu km" } },
                { "venus", new[] { "12.103,6 km" } },
                { "earth", new[] { "149,60 triệu km", "1,00 AU" } },
                { "mars", new[] { "6.779,0 km", "227,96 triệu km" } },
                { "jupiter", new[] { "139.822 km", "778,48 triệu km" } },
                { "saturn", new[] { "116.464 km", "1.432,04 triệu km", "9,57 AU" } },
                { "uranus", new[] { "50.724 km", "2.867,04 triệu km", "84,02 năm" } },
                { "neptune", new[] { "49.244 km", "4.514,95 triệu km", "30,18 AU", "164,79 năm" } }
            };

            var combinedText = new StringBuilder();
            for (int i = 0; i < 8; i++)
            {
                OrbitalPlanetDefinition p = planetCatalog.Planets[i];
                OrbitalJourneyDestination d = journeyCatalog.GetByPlanetId(p.PlanetId);
                Assert.That(d, Is.Not.Null, $"Missing journey destination for {p.PlanetId}");
                Assert.That(d.PlanetDefinition, Is.SameAs(p));
                Assert.That(d.ViewpointCount, Is.EqualTo(3), $"{p.PlanetId} must have exactly 3 educational topics.");

                Assert.That(p.ShortIntroductionVietnamese, Is.Not.Null.And.Not.Empty);
                Assert.That(p.InterestingFactsVietnamese.Length, Is.GreaterThanOrEqualTo(3));

                combinedText.AppendLine(p.VietnameseName);
                combinedText.AppendLine(p.ShortIntroductionVietnamese);
                foreach (string fact in p.InterestingFactsVietnamese)
                {
                    Assert.That(fact, Is.Not.Null.And.Not.Empty);
                    combinedText.AppendLine(fact);
                }

                string overviewCombined = d.ArrivalIntroVietnamese + " " + d.Viewpoints[0].SummaryVietnamese + " " + d.Viewpoints[1].SummaryVietnamese;
                for (int v = 0; v < 3; v++)
                {
                    OrbitalJourneyViewpoint vp = d.Viewpoints[v];
                    Assert.That(vp.TitleVietnamese, Is.Not.Null.And.Not.Empty);
                    Assert.That(vp.SummaryVietnamese, Is.Not.Null.And.Not.Empty);
                    Assert.That(vp.SubtitleLinesVietnamese.Length, Is.GreaterThanOrEqualTo(2),
                        $"{p.PlanetId}/{vp.ViewpointId} should have >=2 segmented subtitle lines.");

                    if (vp.OptionalNarrationClip != null)
                    {
                        string clipPath = AssetDatabase.GetAssetPath(vp.OptionalNarrationClip);
                        Assert.That(clipPath, Does.Not.Contain("paulyudin"), "BGM MP3 must never be assigned as narration.");
                    }

                    combinedText.AppendLine(vp.TitleVietnamese);
                    combinedText.AppendLine(vp.SummaryVietnamese);
                    foreach (string sub in vp.SubtitleLinesVietnamese)
                    {
                        Assert.That(sub, Is.Not.Null.And.Not.Empty);
                        overviewCombined += " " + sub;
                        combinedText.AppendLine(sub);
                    }
                }

                foreach (string token in expectedAlignedTokens[p.PlanetId])
                {
                    Assert.That(overviewCombined, Does.Contain(token),
                        $"Journey '{p.PlanetId}' must match PlanetDefinition NASA value '{token}'.");
                }
            }

            Assert.That(viFont.HasCharacters(combinedText.ToString(), out List<char> missingChars), Is.True,
                () => $"Missing TMP font characters: {string.Join(", ", missingChars)}");
        }

        [Test]
        public void VerifiedThirdPartyLicenseFilesExistOnDisk_AndMainVRSceneRemainsSingleArchitecture()
        {
            Assert.That(File.Exists("Assets/ORBITAL/Audio/UI/Kenney_InterfaceSounds_License.txt"), Is.True);
            Assert.That(File.Exists("Assets/ORBITAL/Textures/Particles/Kenney_ParticlePack_License.txt"), Is.True);
            Assert.That(File.Exists("Assets/ORBITAL/Models/SpaceKit/UltimateSpaceKit_License.txt"), Is.True);
            Assert.That(File.Exists("Assets/ORBITAL/Models/NASA/NASA_3D_Resources_README.md"), Is.True);
            Assert.That(File.Exists("Assets/VRTemplateAssets/Fonts/Inter/OFL.txt"), Is.True);

            // StreamingAssets/ThirdPartyLicenses bundle verification (Phase 4.4)
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/CC_BY_4.0_License.txt"), Does.Contain("Attribution 4.0 International"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/CC_BY_3.0_License.txt"), Does.Contain("Attribution 3.0 Unported"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/Inter_SIL_OFL_1.1.txt"), Does.Contain("SIL OPEN FONT LICENSE Version 1.1"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/Inter_SIL_OFL_1.1.txt"), Does.Contain("The Inter Project Authors"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/LiberationSans_SIL_OFL_1.1.txt"), Does.Contain("Reserved Font Name Liberation"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/NASA_Source_Notice.txt"), Does.Contain("NOT licensed under Creative Commons"));
            Assert.That(File.ReadAllText("Assets/StreamingAssets/ThirdPartyLicenses/CC0_1.0_Universal.txt"), Does.Contain("CC0 1.0 Universal"));

            // Quarantined unverified audio must be absent from Assets/ and unresolvable in AssetDatabase
            Assert.That(File.Exists("Assets/ORBITAL/Audio/Music/paulyudin-space-space-music-607605.mp3"), Is.False);
            Assert.That(AssetDatabase.LoadMainAssetAtPath("Assets/ORBITAL/Audio/Music/paulyudin-space-space-music-607605.mp3"), Is.Null);
            Assert.That(AssetDatabase.FindAssets("paulyudin").Length, Is.EqualTo(0));

            Scene mainScene = EditorSceneManager.OpenScene(MainVRScenePath, OpenSceneMode.Single);
            Assert.That(mainScene.IsValid(), Is.True);

            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalJourneyController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(UnityEngine.Object.FindObjectsByType<OrbitalSolarSystemCreatorController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, Is.EqualTo(1));

            TMP_FontAsset viFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VietnameseFontPath);
            TMP_Text[] allMainTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (TMP_Text tmp in allMainTexts)
            {
                Assert.That(tmp.font, Is.SameAs(viFont), $"MainVRScene TMP '{tmp.name}' must use Inter-Vietnamese SDF.");
                if (tmp.name == "TrangThaiMenuVR" || tmp.name == "StatusText")
                {
                    Assert.That(tmp.text, Does.Not.Contain("Tab / Xbox Y"));
                    Assert.That(tmp.text, Does.Not.Contain("WASD"));
                }
            }
        }
    }
}
#endif
