using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Unified VR Space Museum Glassmorphism visual design tokens optimized for
    /// 60 FPS Android Cardboard VR (9-sliced dark frosted gradients + 5% hologram scanline +
    /// lightweight URP Bloom, without expensive GrabPass blur).
    /// </summary>
    public static class VRMuseumThemeTokens
    {
        // Panel & Card Surfaces
        public static readonly Color PanelBackground = new Color(12f / 255f, 22f / 255f, 42f / 255f, 0.78f); // #0C162A @ 78%
        public static readonly Color CardSurface = new Color(19f / 255f, 35f / 255f, 66f / 255f, 0.65f); // #132342 @ 65%
        public static readonly Color CardBorder = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.25f); // #38BDF8 @ 25%
        public static readonly Color PanelBorder = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.55f); // #38BDF8 @ 55%

        // Accents & Action Highlights
        public static readonly Color PrimaryAccentCyan = new Color(56f / 255f, 189f / 255f, 248f / 255f, 1f); // #38BDF8
        public static readonly Color ActiveHighlightCyanTeal = new Color(34f / 255f, 211f / 255f, 238f / 255f, 1f); // #22D3EE
        public static readonly Color ConfirmGradientStart = new Color(52f / 255f, 211f / 255f, 153f / 255f, 1f); // #34D399
        public static readonly Color ConfirmGradientEnd = new Color(34f / 255f, 211f / 255f, 238f / 255f, 1f); // #22D3EE
        public static readonly Color DestructiveCoralRose = new Color(244f / 255f, 63f / 255f, 94f / 255f, 0.88f); // #F43F5E
        public static readonly Color DestructiveBorder = new Color(244f / 255f, 63f / 255f, 94f / 255f, 0.65f);

        // Typography Hierarchy
        public static readonly Color TextPrimary = new Color(248f / 255f, 250f / 255f, 252f / 255f, 1f); // #F8FAFC
        public static readonly Color TextSecondary = new Color(148f / 255f, 163f / 255f, 184f / 255f, 1f); // #94A3B8
        public static readonly Color TextAccent = new Color(56f / 255f, 189f / 255f, 248f / 255f, 1f); // #38BDF8
        public static readonly Color DarkCtaText = new Color(11f / 255f, 19f / 255f, 36f / 255f, 1f); // #0B1324

        // Frosted Glass Simulation (Mobile Safe - No GrabPass)
        public static readonly Color ScanlineOverlayTint = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.05f); // 5% scanline
        public static readonly Color EmissiveCyanBorder = new Color(0.32f, 0.88f, 1.15f, 0.85f);

        // Lightweight URP Bloom Budget for Mobile Cardboard VR (HDR=False safe)
        public const float BloomIntensity = 0.40f;
        public const float BloomThreshold = 1.0f;
        public const float BloomScatter = 0.65f;
        public const int BloomMaxIterations = 4;

        // Asset Paths for Standardized TMP SDF, Material Presets, Vector Icons & Pill Chips
        public const string VietnameseFontAssetPath = "Assets/ORBITAL/Fonts/Inter-Vietnamese SDF.asset";
        public const string HeaderGlowMaterialPath = "Assets/ORBITAL/Fonts/Materials/TMP_Header_Glow.mat";
        public const string BodyCleanMaterialPath = "Assets/ORBITAL/Fonts/Materials/TMP_Body_Clean.mat";
        public const string IconFolderPath = "Assets/ORBITAL/UI/Icons";
        public const string PillChipSpritePath = "Assets/ORBITAL/UI/Sprites/MuseumPillChip9Slice.png";

        // Shared TMP SDF Material Preset Parameters
        public const float HeaderGlowPower = 0.25f;
        public const float HeaderGlowOuter = 0.35f;
        public const float HeaderGlowInner = 0.05f;
        public const float HeaderFaceDilate = 0.02f;
        public static readonly Color HeaderGlowColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.85f);
        public const float BodyCleanFaceDilate = 0.05f;
        public const float BodyCleanSoftness = 0.02f;

        // VR Typography Hierarchy & Cardboard Legibility Standards
        public const float SectionHeaderCharacterSpacing = 4.0f;
        public const float InterNaturalLineHeightRatio = 72.61363f / 60f;
        public const float BodyTmpLineSpacing = 14.0f;
        public const float MinimumVrAngularHeightDeg = 1.2f;
        public const float ExhibitViewingDistanceMeters = 2.3f;
        public const int StatusChipHorizontalPadding = 12;

        /// <summary>
        /// Computes vertical angular size (degrees) of TextMeshProUGUI text at a given viewing distance.
        /// For TextMeshProUGUI inside a World-Space Canvas, 1 fontSize point equals 1 Canvas UI unit.
        /// </summary>
        public static float ComputeAngularHeightDegrees(
            float fontSizeUiUnits,
            float canvasUniformScale,
            float viewingDistanceMeters)
        {
            if (fontSizeUiUnits <= 0f || canvasUniformScale <= 0f || viewingDistanceMeters <= 0f)
            {
                return 0f;
            }

            float physicalHeightMeters = fontSizeUiUnits * canvasUniformScale;
            return 2f * Mathf.Atan(physicalHeightMeters / (2f * viewingDistanceMeters)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Computes effective line-height multiplier for Inter-Vietnamese SDF given TMP_Text.lineSpacing.
        /// </summary>
        public static float ComputeEffectiveLineSpacingMultiplier(float tmpLineSpacing)
        {
            return InterNaturalLineHeightRatio + (tmpLineSpacing / 100f);
        }
    }
}
