using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Computes and applies a centered 4.7-inch (16:9) stereo rendering viewport to the native
    /// Google Cardboard XR display plugin on Android without modifying third-party package files.
    /// </summary>
    public static class OrbitalCardboardViewportScaler
    {
        public const float TargetDiagonalInches = 4.7f;
        public const float TargetAspectRatio = 16f / 9f;
        public const int MinViewportDimensionPixels = 64;
        public const int HeadTrackerLowPassCutoffHz = 10;

#if UNITY_ANDROID && !UNITY_EDITOR
        private static bool _hasApplied;
        private static int _lastScreenWidth;
        private static int _lastScreenHeight;
        private static Rect _lastSafeArea;
        private static ScreenOrientation _lastOrientation;
        private static float _lastDpi;
#endif

        public static RectInt LastAppliedViewport { get; private set; }

        /// <summary>
        /// Computes a centered 16:9 stereo viewport matching the target physical diagonal (default 4.7 inches)
        /// clamped inside <paramref name="safeArea"/> and <paramref name="screenWidth"/>x<paramref name="screenHeight"/>.
        /// Falls back to the largest centered 16:9 rect within <paramref name="safeArea"/> if DPI is unavailable.
        /// </summary>
        public static RectInt ComputeCenteredViewportRect(
            int screenWidth,
            int screenHeight,
            Rect safeArea,
            float dpi,
            float targetDiagonalInches = TargetDiagonalInches,
            float targetAspectRatio = TargetAspectRatio)
        {
            screenWidth = Mathf.Max(1, screenWidth);
            screenHeight = Mathf.Max(1, screenHeight);

            float safeMinX = Mathf.Clamp(safeArea.xMin, 0f, screenWidth);
            float safeMaxX = Mathf.Clamp(safeArea.xMax, 0f, screenWidth);
            float safeMinY = Mathf.Clamp(safeArea.yMin, 0f, screenHeight);
            float safeMaxY = Mathf.Clamp(safeArea.yMax, 0f, screenHeight);
            float safeW = safeMaxX - safeMinX;
            float safeH = safeMaxY - safeMinY;

            if (safeW < 1f || safeH < 1f)
            {
                safeMinX = 0f;
                safeMinY = 0f;
                safeW = screenWidth;
                safeH = screenHeight;
            }

            float validAspect = targetAspectRatio > 0.01f && !float.IsNaN(targetAspectRatio) && !float.IsInfinity(targetAspectRatio)
                ? targetAspectRatio
                : TargetAspectRatio;

            float targetW;
            float targetH;

            bool hasValidDpi = dpi > 0f && !float.IsNaN(dpi) && !float.IsInfinity(dpi);
            bool hasValidDiag = targetDiagonalInches > 0f && !float.IsNaN(targetDiagonalInches) && !float.IsInfinity(targetDiagonalInches);

            if (hasValidDpi && hasValidDiag)
            {
                double diagRatio = Math.Sqrt((double)validAspect * validAspect + 1.0);
                targetW = (float)(targetDiagonalInches * validAspect / diagRatio) * dpi;
                targetH = (float)(targetDiagonalInches / diagRatio) * dpi;
            }
            else
            {
                if (safeW / safeH > validAspect)
                {
                    targetH = safeH;
                    targetW = safeH * validAspect;
                }
                else
                {
                    targetW = safeW;
                    targetH = safeW / validAspect;
                }
            }

            float fitScale = Mathf.Min(1f, safeW / targetW, safeH / targetH);
            int maxSafeW = Mathf.Max(1, Mathf.FloorToInt(safeW));
            int maxSafeH = Mathf.Max(1, Mathf.FloorToInt(safeH));

            int vpW = Mathf.Clamp(
                Mathf.RoundToInt(targetW * fitScale),
                Mathf.Min(MinViewportDimensionPixels, maxSafeW),
                maxSafeW);
            int vpH = Mathf.Clamp(
                Mathf.RoundToInt(targetH * fitScale),
                Mathf.Min(MinViewportDimensionPixels, maxSafeH),
                maxSafeH);

            if (vpW >= 2)
            {
                vpW &= ~1;
            }

            if (vpH >= 2)
            {
                vpH &= ~1;
            }

            int vpX = Mathf.RoundToInt(safeMinX + (safeW - vpW) * 0.5f);
            int vpY = Mathf.RoundToInt(safeMinY + (safeH - vpH) * 0.5f);

            vpX = Mathf.Clamp(vpX, 0, Mathf.Max(0, screenWidth - vpW));
            vpY = Mathf.Clamp(vpY, 0, Mathf.Max(0, screenHeight - vpH));

            return new RectInt(vpX, vpY, vpW, vpH);
        }

        public static void ResetAppliedCache()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _hasApplied = false;
#endif
            LastAppliedViewport = default;
        }

        public static int ResolveTargetFrameRate(double displayRefreshRateHz)
        {
            if (double.IsNaN(displayRefreshRateHz) || double.IsInfinity(displayRefreshRateHz) || displayRefreshRateHz < 60.0)
            {
                return 60;
            }

            return Mathf.Clamp((int)Math.Round(displayRefreshRateHz), 60, 120);
        }

        public static void ApplySmoothRuntimeDisplaySettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = ResolveTargetFrameRate(Screen.currentResolution.refreshRateRatio.value);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
#endif
        }

        public static void ApplyHeadTrackerSmoothing()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Google.XR.Cardboard.Api.SetLowPassFilter(HeadTrackerLowPassCutoffHz);
#endif
        }

        public static bool ApplyFixedDiagonalViewportIfNeeded(bool force = false)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            int screenW = Screen.width;
            int screenH = Screen.height;
            Rect safeArea = Screen.safeArea;
            ScreenOrientation orientation = Screen.orientation;
            float dpi = Screen.dpi;

            if (!force &&
                _hasApplied &&
                _lastScreenWidth == screenW &&
                _lastScreenHeight == screenH &&
                _lastSafeArea == safeArea &&
                _lastOrientation == orientation &&
                Mathf.Approximately(_lastDpi, dpi))
            {
                return false;
            }

            RectInt vp = ComputeCenteredViewportRect(screenW, screenH, safeArea, dpi);
            CardboardUnity_setScreenParams(screenW, screenH, vp.x, vp.y, vp.width, vp.height);
            Google.XR.Cardboard.Api.ReloadDeviceParams();

            _hasApplied = true;
            _lastScreenWidth = screenW;
            _lastScreenHeight = screenH;
            _lastSafeArea = safeArea;
            _lastOrientation = orientation;
            _lastDpi = dpi;
            LastAppliedViewport = vp;

            Debug.Log($"[ORBITAL CardboardViewport] Applied {TargetDiagonalInches:F1}\" (16:9) stereo viewport: {vp.width}x{vp.height} at ({vp.x},{vp.y}) on screen {screenW}x{screenH} (dpi={dpi:F1}).");
            return true;
#else
            return false;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("GfxPluginCardboard")]
        private static extern void CardboardUnity_setScreenParams(
            int screen_width,
            int screen_height,
            int viewport_x,
            int viewport_y,
            int viewport_width,
            int viewport_height);
#endif
    }
}
