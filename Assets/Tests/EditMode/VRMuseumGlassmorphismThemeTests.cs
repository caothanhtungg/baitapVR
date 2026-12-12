using System.IO;
using NUnit.Framework;
using ORBITAL.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRMuseumGlassmorphismThemeTests
    {
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";
        private const string MainVrScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string VolumeProfilePath = "Assets/ORBITAL/Settings/MuseumGlassmorphismVolumeProfile.asset";
        private const string SpriteFolder = "Assets/ORBITAL/UI/Sprites";

        [Test]
        public void ThemeTokens_MatchExactSpecificationHexAndAlpha()
        {
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.PanelBackground), Is.EqualTo("0C162A"));
            Assert.That(VRMuseumThemeTokens.PanelBackground.a, Is.EqualTo(0.78f).Within(0.005f));

            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.CardSurface), Is.EqualTo("132342"));
            Assert.That(VRMuseumThemeTokens.CardSurface.a, Is.EqualTo(0.65f).Within(0.005f));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.CardBorder), Is.EqualTo("38BDF8"));
            Assert.That(VRMuseumThemeTokens.CardBorder.a, Is.EqualTo(0.25f).Within(0.005f));

            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.PrimaryAccentCyan), Is.EqualTo("38BDF8"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.ActiveHighlightCyanTeal), Is.EqualTo("22D3EE"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.ConfirmGradientStart), Is.EqualTo("34D399"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.ConfirmGradientEnd), Is.EqualTo("22D3EE"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.DestructiveCoralRose), Is.EqualTo("F43F5E"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.TextPrimary), Is.EqualTo("F8FAFC"));
            Assert.That(ColorUtility.ToHtmlStringRGB(VRMuseumThemeTokens.TextSecondary), Is.EqualTo("94A3B8"));

            Assert.That(VRMuseumThemeTokens.ScanlineOverlayTint.a, Is.InRange(0.04f, 0.06f));
            Assert.That(VRMuseumThemeTokens.BloomIntensity, Is.InRange(0.3f, 0.5f));
            Assert.That(VRMuseumThemeTokens.BloomThreshold, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void GlassmorphismSpritesAndVolumeProfile_ExistAndAreMobileSafe()
        {
            Sprite panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/MuseumGlassPanel9Slice.png");
            Sprite cardSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/MuseumRoundedCard9Slice.png");
            Sprite confirmSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolder}/MuseumConfirmGradient9Slice.png");
            Texture2D scanlineTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{SpriteFolder}/MuseumScanlineOverlay.png");

            Assert.That(panelSprite, Is.Not.Null);
            Assert.That(cardSprite, Is.Not.Null);
            Assert.That(confirmSprite, Is.Not.Null);
            Assert.That(scanlineTex, Is.Not.Null);
            Assert.That(panelSprite.border.x, Is.InRange(16f, 24f));
            Assert.That(cardSprite.border.x, Is.InRange(16f, 24f));
            Assert.That(confirmSprite.border.x, Is.InRange(16f, 24f));

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.TryGet(out Bloom bloom), Is.True);
            Assert.That(bloom.active, Is.True);
            Assert.That(bloom.intensity.value, Is.InRange(0.3f, 0.5f));
            Assert.That(bloom.threshold.value, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(bloom.highQualityFiltering.value, Is.False, "Cardboard VR mobile Bloom must keep highQualityFiltering off.");

            string orbitalDir = Path.Combine(Application.dataPath, "ORBITAL");
            string[] shaderFiles = Directory.GetFiles(orbitalDir, "*.shader*", SearchOption.AllDirectories);
            for (int i = 0; i < shaderFiles.Length; i++)
            {
                string src = File.ReadAllText(shaderFiles[i]);
                Assert.That(src, Does.Not.Contain("GrabPass"), $"Expensive GrabPass shader found at {shaderFiles[i]}.");
            }
        }

        [Test]
        public void BothScenes_HaveBloomVolume_PostProcessingEnabled_AndGlassmorphismOverlays()
        {
            VolumeProfile expectedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            Assert.That(expectedProfile, Is.Not.Null);

            AssertSceneThemeValid(MainVrScenePath, expectedProfile, checkNhom4Branding: false);
            AssertSceneThemeValid(PreFlightScenePath, expectedProfile, checkNhom4Branding: true);
        }

        private static void AssertSceneThemeValid(string scenePath, VolumeProfile expectedProfile, bool checkNhom4Branding)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True, $"Failed to open {scenePath}");

            GameObject volGo = GameObject.Find("HieuUngAnhSangBaoTang");
            Assert.That(volGo, Is.Not.Null, $"Missing Bloom Volume object in {scenePath}");
            Volume vol = volGo.GetComponent<Volume>();
            Assert.That(vol, Is.Not.Null);
            Assert.That(vol.isGlobal, Is.True);
            Assert.That(vol.sharedProfile, Is.SameAs(expectedProfile));

            Camera mainCam = Camera.main;
            Assert.That(mainCam, Is.Not.Null, $"Missing Main Camera in {scenePath}");
            var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Assert.That(urpAsset, Is.Not.Null, "Active render pipeline must be URP.");
            Assert.That(urpAsset.supportsHDR, Is.False, "Mobile VR URP pipeline must keep HDR=False.");
            var urpData = mainCam.GetComponent<UniversalAdditionalCameraData>();
            Assert.That(urpData, Is.Not.Null, $"Missing UniversalAdditionalCameraData in {scenePath}");
            Assert.That(urpData.renderPostProcessing, Is.True);

            RawImage[] rawImages = Object.FindObjectsByType<RawImage>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int scanlineCount = 0;
            for (int i = 0; i < rawImages.Length; i++)
            {
                if (rawImages[i] != null && rawImages[i].gameObject.name == "ScanlineOverlay")
                {
                    scanlineCount++;
                    Assert.That(rawImages[i].color.a, Is.InRange(0.04f, 0.06f));
                    Assert.That(rawImages[i].raycastTarget, Is.False);
                }
            }
            Assert.That(scanlineCount, Is.GreaterThanOrEqualTo(1), $"Expected at least one ScanlineOverlay in {scenePath}");

            if (checkNhom4Branding)
            {
                bool foundNhom4 = false;
                TMP_Text[] texts = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < texts.Length; i++)
                {
                    if (texts[i] != null && texts[i].text != null && texts[i].text.Contains("NHÓM 4"))
                    {
                        foundNhom4 = true;
                        break;
                    }
                }
                Assert.That(foundNhom4, Is.True, "ManHinhChuanBi must preserve NHÓM 4 branding.");
            }
        }
    }
}
