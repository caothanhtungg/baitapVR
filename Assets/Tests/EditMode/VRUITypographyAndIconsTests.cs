using NUnit.Framework;
using ORBITAL.Journey;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRUITypographyAndIconsTests
    {
        private const string MainVrScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";

        private static readonly string[] VectorIconPaths =
        {
            "Assets/ORBITAL/UI/Icons/Icon_Play.png",
            "Assets/ORBITAL/UI/Icons/Icon_Pause.png",
            "Assets/ORBITAL/UI/Icons/Icon_Speaker.png",
            "Assets/ORBITAL/UI/Icons/Icon_Eye.png",
            "Assets/ORBITAL/UI/Icons/Icon_EyeOff.png",
            "Assets/ORBITAL/UI/Icons/Icon_Diameter.png",
            "Assets/ORBITAL/UI/Icons/Icon_Distance.png",
            "Assets/ORBITAL/UI/Icons/Icon_Orbit.png",
            "Assets/ORBITAL/UI/Icons/Icon_Satellite.png",
            "Assets/ORBITAL/UI/Icons/Icon_List.png",
            "Assets/ORBITAL/UI/Icons/Icon_Gear.png",
            "Assets/ORBITAL/UI/Icons/Icon_Wrench.png",
            "Assets/ORBITAL/UI/Icons/Icon_ChevronLeft.png",
            "Assets/ORBITAL/UI/Icons/Icon_ChevronRight.png",
            "Assets/ORBITAL/UI/Icons/Icon_Reset.png",
            "Assets/ORBITAL/UI/Sprites/MuseumPlayIcon.png",
            "Assets/ORBITAL/UI/Sprites/MuseumPauseIcon.png",
            "Assets/ORBITAL/Textures/UI/icon_credits_star.png",
            "Assets/ORBITAL/Textures/UI/icon_device_radar.png",
            "Assets/ORBITAL/Textures/UI/icon_gamepad.png",
            "Assets/ORBITAL/Textures/UI/icon_guide_compass.png",
            "Assets/ORBITAL/Textures/UI/icon_headset_vr.png",
            "Assets/ORBITAL/Textures/UI/icon_launch_orbit.png"
        };

        [Test]
        public void FontAtlasAndMaterialPresets_MeetCardboardLegibilitySpec()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VRMuseumThemeTokens.VietnameseFontAssetPath);
            Assert.That(font, Is.Not.Null, "Inter-Vietnamese SDF font asset must exist.");
            Assert.That(font.atlasWidth, Is.GreaterThanOrEqualTo(1024));
            Assert.That(font.atlasHeight, Is.GreaterThanOrEqualTo(1024));
            Assert.That(font.atlasTexture, Is.Not.Null);

            const string vietnameseCharset =
                "AĂÂBCDĐEÊGHIKLMNOÔƠPQRSTUƯVXYaăâbcdđeêghiklmnoôơpqrstuưvxy" +
                "ÀÁẢÃẠẰẮẲẴẶẦẤẨẪẬÈÉẺẼẸỀẾỂỄỆÌÍỈĨỊÒÓỎÕỌỒỐỔỖỘỜỚỞỠỢÙÚỦŨỤỪỨỬỮỰỲÝỶỸỴ" +
                "àáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵ0123456789";
            Assert.That(font.HasCharacters(vietnameseCharset), Is.True, "SDF atlas must cover the full Vietnamese Unicode character set.");

            Material headerGlow = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.HeaderGlowMaterialPath);
            Assert.That(headerGlow, Is.Not.Null, "TMP_Header_Glow material preset must exist.");
            Assert.That(headerGlow.shader.name, Is.EqualTo("TextMeshPro/Distance Field"));
            Assert.That(headerGlow.IsKeywordEnabled("GLOW_ON"), Is.True);
            Assert.That(headerGlow.GetFloat("_GlowPower"), Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(ColorUtility.ToHtmlStringRGB(headerGlow.GetColor("_GlowColor")), Is.EqualTo("38BDF8"));
            Assert.That(headerGlow.GetColor("_FaceColor"), Is.EqualTo(Color.white));
            Assert.That(headerGlow.GetTexture("_MainTex"), Is.SameAs(font.atlasTexture));

            Material bodyClean = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.BodyCleanMaterialPath);
            Assert.That(bodyClean, Is.Not.Null, "TMP_Body_Clean material preset must exist.");
            Assert.That(bodyClean.shader.name, Is.EqualTo("TextMeshPro/Mobile/Distance Field"));
            Assert.That(bodyClean.IsKeywordEnabled("GLOW_ON"), Is.False);
            Assert.That(bodyClean.GetFloat("_FaceDilate"), Is.EqualTo(0.05f).Within(0.005f));
            Assert.That(bodyClean.GetColor("_FaceColor"), Is.EqualTo(Color.white));
            Assert.That(bodyClean.GetTexture("_MainTex"), Is.SameAs(font.atlasTexture));
        }

        [Test]
        public void VectorIcons_HaveMipmapsAndTrilinearFiltering()
        {
            for (int i = 0; i < VectorIconPaths.Length; i++)
            {
                string path = VectorIconPaths[i];
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(sprite, Is.Not.Null, $"Expected sprite at {path}");

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(importer, Is.Not.Null, $"Expected TextureImporter for {path}");
                Assert.That(importer.mipmapEnabled, Is.True, $"Mipmaps must be enabled for VR shimmering prevention: {path}");
                Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Trilinear), $"Trilinear filtering must be enabled: {path}");
            }
        }

        [Test]
        public void BothScenes_ZeroLegacyUiText_UnifiedTmpMaterials_HierarchyAndAngularLegibility()
        {
            TMP_FontAsset expectedFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(VRMuseumThemeTokens.VietnameseFontAssetPath);
            Material headerGlowMat = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.HeaderGlowMaterialPath);
            Material bodyCleanMat = AssetDatabase.LoadAssetAtPath<Material>(VRMuseumThemeTokens.BodyCleanMaterialPath);

            Assert.That(expectedFont, Is.Not.Null);
            Assert.That(headerGlowMat, Is.Not.Null);
            Assert.That(bodyCleanMat, Is.Not.Null);

            AssertSceneZeroLegacyUiTextAndUnifiedTmp(PreFlightScenePath, expectedFont, headerGlowMat, bodyCleanMat);
            AssertSceneZeroLegacyUiTextAndUnifiedTmp(MainVrScenePath, expectedFont, headerGlowMat, bodyCleanMat);

            Sprite pillChipSprite = AssetDatabase.LoadAssetAtPath<Sprite>(VRMuseumThemeTokens.PillChipSpritePath);
            Assert.That(pillChipSprite, Is.Not.Null);

            // Reopen MainVrScene (already open from call above) and verify Exhibit Placard hierarchy, angular size, icons & chips
            OrbitalJourneyHUD journeyHud = Object.FindFirstObjectByType<OrbitalJourneyHUD>(FindObjectsInactive.Include);
            Assert.That(journeyHud, Is.Not.Null);
            GameObject hudRoot = journeyHud.HudRoot != null ? journeyHud.HudRoot : journeyHud.gameObject;
            Assert.That(journeyHud.transform.localScale.x, Is.InRange(0.0019f, 0.003f), "BangDieuKhienHanhTrinh Canvas root must use the World-Space VR scale.");
            if (!ReferenceEquals(hudRoot, journeyHud.gameObject))
            {
                Assert.That(hudRoot.transform.localScale.x, Is.EqualTo(1f).Within(0.001f), "TheHanhTrinh child must stay at scale 1.0 to avoid double-scaling.");
            }
            float canvasScale = hudRoot.transform.lossyScale.x;
            Assert.That(canvasScale, Is.InRange(0.0019f, 0.003f), "Net Journey HUD lossyScale must match World-Space VR scale (never double-scaled).");

            TMP_Text destinationTitle = journeyHud.DestinationTitleText;
            Assert.That(destinationTitle, Is.Not.Null);
            Assert.That(destinationTitle.fontSharedMaterial, Is.SameAs(headerGlowMat));
            Assert.That((destinationTitle.fontStyle & FontStyles.Bold) != 0, Is.True);
            Assert.That((destinationTitle.fontStyle & FontStyles.UpperCase) != 0, Is.True);

            Transform statsTitleTf = hudRoot.transform.Find("ExhibitPlacardFrame/PlacardBodyRoot/StatsTitle");
            Transform highlightsTitleTf = hudRoot.transform.Find("ExhibitPlacardFrame/PlacardBodyRoot/HighlightsTitle");
            Assert.That(statsTitleTf, Is.Not.Null);
            Assert.That(highlightsTitleTf, Is.Not.Null);
            TMP_Text statsTitle = statsTitleTf.GetComponent<TMP_Text>();
            TMP_Text highlightsTitle = highlightsTitleTf.GetComponent<TMP_Text>();
            AssertSectionHeader(statsTitle, bodyCleanMat, destinationTitle.fontSize);
            AssertSectionHeader(highlightsTitle, bodyCleanMat, destinationTitle.fontSize);

            string[] statCardNames = { "CardDiameter", "CardDistance", "CardOrbit", "CardMoons" };
            for (int i = 0; i < statCardNames.Length; i++)
            {
                Transform cardTf = hudRoot.transform.Find($"ExhibitPlacardFrame/PlacardBodyRoot/{statCardNames[i]}");
                Assert.That(cardTf, Is.Not.Null, $"Missing stat card {statCardNames[i]}");

                Transform glyphLegacyTf = cardTf.Find("IconBadge/Glyph");
                Assert.That(glyphLegacyTf, Is.Null, $"Legacy letter glyph should be replaced by vector icon on {statCardNames[i]}");

                Transform iconImgTf = cardTf.Find("IconBadge/IconImage");
                Assert.That(iconImgTf, Is.Not.Null, $"Missing vector IconImage on {statCardNames[i]}");
                Image iconImg = iconImgTf.GetComponent<Image>();
                Assert.That(iconImg, Is.Not.Null);
                Assert.That(iconImg.sprite, Is.Not.Null);
                Assert.That(AssetDatabase.GetAssetPath(iconImg.sprite), Does.StartWith(VRMuseumThemeTokens.IconFolderPath));

                TMP_Text mainTxt = cardTf.Find("MainText")?.GetComponent<TMP_Text>();
                AssertBodyCardLegible(mainTxt, canvasScale, bodyCleanMat, $"{statCardNames[i]}/MainText");

                Transform subTf = cardTf.Find("SubText");
                if (subTf != null)
                {
                    AssertBodyCardLegible(subTf.GetComponent<TMP_Text>(), canvasScale, bodyCleanMat, $"{statCardNames[i]}/SubText");
                }
            }

            for (int i = 0; i < 3; i++)
            {
                TMP_Text factTxt = hudRoot.transform.Find($"ExhibitPlacardFrame/PlacardBodyRoot/FactCard_{i}/FactText")?.GetComponent<TMP_Text>();
                AssertBodyCardLegible(factTxt, canvasScale, bodyCleanMat, $"FactCard_{i}/FactText");
            }

            string[] statusChipPaths =
            {
                "ExhibitPlacardFrame/PlacardBodyRoot/AudioStatusPill",
                "ExhibitPlacardFrame/PlacardHeaderPill/NutAnHienBang",
                "CollapsedShowContainer/NutHienBangThuGon"
            };
            for (int i = 0; i < statusChipPaths.Length; i++)
            {
                Transform chipTf = hudRoot.transform.Find(statusChipPaths[i]);
                Assert.That(chipTf, Is.Not.Null, $"Missing status chip {statusChipPaths[i]}");
                Image chipBg = chipTf.GetComponent<Image>();
                Assert.That(chipBg, Is.Not.Null);
                Assert.That(chipBg.sprite, Is.Not.Null, $"Chip {statusChipPaths[i]} sprite must not be null.");
                Assert.That(
                    AssetDatabase.GetAssetPath(chipBg.sprite),
                    Is.EqualTo(VRMuseumThemeTokens.PillChipSpritePath),
                    $"Chip {statusChipPaths[i]} must use MuseumPillChip9Slice.");
                Assert.That(chipBg.sprite, Is.EqualTo(pillChipSprite), $"Chip {statusChipPaths[i]} sprite instance must match MuseumPillChip9Slice.");

                var hlg = chipTf.GetComponent<HorizontalLayoutGroup>();
                Assert.That(hlg, Is.Not.Null, $"Chip {statusChipPaths[i]} must use HorizontalLayoutGroup for uniform padding.");
                Assert.That(hlg.padding.left, Is.EqualTo(VRMuseumThemeTokens.StatusChipHorizontalPadding));
                Assert.That(hlg.padding.right, Is.EqualTo(VRMuseumThemeTokens.StatusChipHorizontalPadding));
            }
        }

        private static void AssertSceneZeroLegacyUiTextAndUnifiedTmp(
            string scenePath, TMP_FontAsset expectedFont, Material headerGlowMat, Material bodyCleanMat)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True, $"Failed to open {scenePath}");

            UnityEngine.UI.Text[] legacyTexts =
                Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(legacyTexts.Length, Is.EqualTo(0), $"Found {legacyTexts.Length} legacy UI.Text component(s) in {scenePath}");

            TMP_Text[] allTmp = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(allTmp.Length, Is.GreaterThan(0));
            for (int i = 0; i < allTmp.Length; i++)
            {
                TMP_Text t = allTmp[i];
                Assert.That(t.font, Is.SameAs(expectedFont), $"{t.gameObject.name} in {scenePath} must use Inter-Vietnamese SDF.");
                bool isPreset = t.fontSharedMaterial == headerGlowMat || t.fontSharedMaterial == bodyCleanMat;
                Assert.That(
                    isPreset,
                    Is.True,
                    $"{t.gameObject.name} in {scenePath} uses non-standard TMP material '{t.fontSharedMaterial?.name}'.");
            }
        }

        private static void AssertSectionHeader(TMP_Text header, Material bodyCleanMat, float stationTitleSize)
        {
            Assert.That(header, Is.Not.Null);
            Assert.That(header.fontSharedMaterial, Is.SameAs(bodyCleanMat));
            Assert.That(header.fontWeight, Is.EqualTo(FontWeight.SemiBold));
            Assert.That((header.fontStyle & FontStyles.UpperCase) != 0, Is.True);
            Assert.That(ColorUtility.ToHtmlStringRGB(header.color), Is.EqualTo("38BDF8"));
            Assert.That(header.characterSpacing, Is.EqualTo(4f).Within(0.05f));
            Assert.That(header.fontSize, Is.LessThan(stationTitleSize));
        }

        private static void AssertBodyCardLegible(TMP_Text tmp, float canvasScale, Material bodyCleanMat, string label)
        {
            Assert.That(tmp, Is.Not.Null, $"Missing TMP_Text {label}");
            Assert.That(tmp.fontSharedMaterial, Is.SameAs(bodyCleanMat), $"{label} must use TMP_Body_Clean");

            float effLineSpacing = VRMuseumThemeTokens.ComputeEffectiveLineSpacingMultiplier(tmp.lineSpacing);
            Assert.That(effLineSpacing, Is.InRange(1.3f, 1.4f), $"{label} effective line spacing ({effLineSpacing:F2}) must be 1.3-1.4");

            float angularDeg = VRMuseumThemeTokens.ComputeAngularHeightDegrees(
                tmp.fontSize, canvasScale, VRMuseumThemeTokens.ExhibitViewingDistanceMeters);
            Assert.That(
                angularDeg,
                Is.GreaterThanOrEqualTo(VRMuseumThemeTokens.MinimumVrAngularHeightDeg),
                $"{label} angular height ({angularDeg:F3} deg) at 2.3m must be >= 1.2 deg");
        }
    }
}
