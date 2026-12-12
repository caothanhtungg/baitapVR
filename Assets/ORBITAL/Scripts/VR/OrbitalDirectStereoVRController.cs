using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ORBITAL.VR
{
    /// <summary>
    /// Mobile VR Dual-Camera Direct 1:1 Stereo controller modeled after Vu-tru-VR's proven
    /// optical setup: physical xdpi/ydpi 4.7"-5.5" headset fitting (~108mm combined eye span),
    /// 56mm IPD with 0.8 deg toe-in convergence, zero barrel-distortion resampling blur at
    /// native 1:1 URP RenderScale, direct AttitudeSensor head tracking, and a live calibration bar.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class OrbitalDirectStereoVRController : MonoBehaviour
    {
        public const float DefaultIpdMeters = 0.056f;
        public const float DefaultFieldOfView = 74f;
        public const float DefaultEyeToeInDeg = 0.8f;
        public const float TargetHeadsetWidthMm = 108f;
        public const float TargetHeadsetHeightMm = 64f;
        public const float FallbackWidthRatio = 0.70f;
        public const float DefaultHeightRatio = 0.90f;
        public const float CenterDividerWidth = 0.004f;

        private const string PrefKeyStereo = "ORBITAL.DirectVR.Stereo";
        private const string PrefKeyWidthRatio = "ORBITAL.DirectVR.WidthRatio";
        private const string PrefKeyHeightRatio = "ORBITAL.DirectVR.HeightRatio";
        private const string PrefKeyCenterOffsetX = "ORBITAL.DirectVR.CenterOffsetX";

        private static OrbitalDirectStereoVRController _activeInstance;

        [Header("Stereo VR Settings")]
        [SerializeField] private float ipdMeters = DefaultIpdMeters;
        [SerializeField] private float fieldOfView = DefaultFieldOfView;
        [SerializeField] private float eyeToeInDeg = DefaultEyeToeInDeg;
        [SerializeField] private bool showCalibrationToggle = true;

        [Header("Headset Optical Fitting (4.7\"-5.5\" VR Box)")]
        [SerializeField] private bool fitViewportToHeadset = true;
        [SerializeField] private float targetHeadsetWidthMm = TargetHeadsetWidthMm;
        [SerializeField] private float targetHeadsetHeightMm = TargetHeadsetHeightMm;
        [SerializeField] private float centerDividerWidth = CenterDividerWidth;

        private Camera _mainCamera;
        private Camera _leftEyeCamera;
        private Camera _rightEyeCamera;

        private int _origCullingMask;
        private CameraClearFlags _origClearFlags;
        private Color _origBackgroundColor;
        private float _origDepth;
        private float _origFieldOfView;
        private Rect _origRect;
        private bool _origCameraCaptured;

        private bool _isStereoMode;
        private bool _showCalibrationUI;
        private float _widthRatio = FallbackWidthRatio;
        private float _heightRatio = DefaultHeightRatio;
        private float _centerOffsetX;
        private float _detectedXDpi = 96f;
        private float _detectedYDpi = 96f;
        private float _screenWidthMm = 154f;

        private int _lastScreenWidth = -1;
        private int _lastScreenHeight = -1;
        private float _lastAppliedWidthRatio = -1f;
        private float _lastAppliedHeightRatio = -1f;
        private float _lastAppliedCenterOffset = float.NaN;
        private bool _lastAppliedStereo;

        private GUIStyle _btnStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _panelStyle;

#if UNITY_ANDROID && !UNITY_EDITOR
        private bool _hasCalibratedYaw;
        private float _yawCalibrationOffset;
        private float _sensorWarmupTimer;
        private Quaternion _integratedGyroRotation = Quaternion.identity;
        private bool _hasIntegratedGyro;
#endif

        public static OrbitalDirectStereoVRController ActiveInstance => _activeInstance;
        public bool IsStereoMode => _isStereoMode;
        public bool IsCalibrationOpen => _showCalibrationUI;
        public float WidthRatio => _widthRatio;
        public float HeightRatio => _heightRatio;
        public float CenterOffsetX => _centerOffsetX;

        public static void RequestRecenter()
        {
            if (_activeInstance != null)
            {
                _activeInstance.RecenterHeadRotation();
            }
        }

        public static void ComputeOpticalFitRatios(
            int screenWidth,
            int screenHeight,
            float xdpi,
            float ydpi,
            float targetWidthMm,
            float targetHeightMm,
            out float widthRatio,
            out float heightRatio,
            out float screenWidthMm)
        {
            if (xdpi >= 72f && xdpi <= 1200f && ydpi >= 72f && ydpi <= 1200f && screenWidth > 0 && screenHeight > 0)
            {
                screenWidthMm = (screenWidth / xdpi) * 25.4f;
                float screenHeightMm = (screenHeight / ydpi) * 25.4f;
                widthRatio = Mathf.Clamp(targetWidthMm / Mathf.Max(screenWidthMm, 1f), 0.45f, 1f);
                heightRatio = Mathf.Clamp(targetHeightMm / Mathf.Max(screenHeightMm, 1f), 0.60f, 1f);
                return;
            }

            screenWidthMm = 154f;
            widthRatio = FallbackWidthRatio;
            heightRatio = DefaultHeightRatio;
        }

        public static void ComputeOpticalEyeRects(
            float widthRatio,
            float heightRatio,
            float centerOffsetX,
            float centerDividerWidth,
            out Rect leftRect,
            out Rect rightRect)
        {
            float divider = Mathf.Clamp(centerDividerWidth, 0f, 0.02f);
            float center = Mathf.Clamp(0.5f + centerOffsetX, 0.35f, 0.65f);
            float halfDiv = divider * 0.5f;
            float maxHalfSpan = Mathf.Min(center, 1f - center);
            float eyeW = Mathf.Clamp((widthRatio * 0.5f) - halfDiv, 0.15f, maxHalfSpan - halfDiv);
            float eyeH = Mathf.Clamp(heightRatio, 0.60f, 1f);
            float eyeY = (1f - eyeH) * 0.5f;

            leftRect = new Rect(center - halfDiv - eyeW, eyeY, eyeW, eyeH);
            rightRect = new Rect(center + halfDiv, eyeY, eyeW, eyeH);
        }

        private void Awake()
        {
            _activeInstance = this;
            _mainCamera = GetComponent<Camera>();
            CaptureOriginalCameraSettings();
            LoadOrComputeCalibrationDefaults();
        }

        private void OnEnable()
        {
            _activeInstance = this;
            CaptureOriginalCameraSettings();
            EnsureGyroSensorsEnabled();
            ApplyStereoConfiguration();
        }

        private void OnDisable()
        {
            RestoreMainCamera();
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
        }

        private void OnDestroy()
        {
            RestoreMainCamera();
            if (_activeInstance == this)
            {
                _activeInstance = null;
            }
        }

        private void Update()
        {
#if UNITY_EDITOR
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.vKey.wasPressedThisFrame)
                {
                    SetStereoMode(!_isStereoMode);
                }

                if (kb.leftBracketKey.wasPressedThisFrame)
                {
                    _widthRatio = Mathf.Clamp(_widthRatio - 0.02f, 0.45f, 1f);
                    SaveCalibration();
                    ApplyStereoConfiguration();
                }

                if (kb.rightBracketKey.wasPressedThisFrame)
                {
                    _widthRatio = Mathf.Clamp(_widthRatio + 0.02f, 0.45f, 1f);
                    SaveCalibration();
                    ApplyStereoConfiguration();
                }
            }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
            UpdateAndroidHeadTracking();
#endif

            if (Screen.width != _lastScreenWidth ||
                Screen.height != _lastScreenHeight)
            {
                if (!PlayerPrefs.HasKey(PrefKeyWidthRatio))
                {
                    ComputeDefaultRatios(out _widthRatio, out _heightRatio);
                }
                ApplyStereoConfiguration();
            }
            else if (!Mathf.Approximately(_widthRatio, _lastAppliedWidthRatio) ||
                     !Mathf.Approximately(_heightRatio, _lastAppliedHeightRatio) ||
                     !Mathf.Approximately(_centerOffsetX, _lastAppliedCenterOffset) ||
                     _isStereoMode != _lastAppliedStereo)
            {
                ApplyStereoConfiguration();
            }
        }

        private void OnGUI()
        {
            if (!showCalibrationToggle || !Application.isPlaying)
            {
                return;
            }

            float scale = Mathf.Clamp(Screen.height / 1080f, 0.7f, 1.8f);
            EnsureGuiStyles(scale);

            float pad = 14f * scale;
            float btnH = 54f * scale;

            if (!_showCalibrationUI)
            {
                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.65f);
                if (GUI.Button(new Rect(pad, pad, 175f * scale, btnH), "Chỉnh VR", _btnStyle))
                {
                    _showCalibrationUI = true;
                }
                GUI.color = prev;
                return;
            }

            if (_isStereoMode)
            {
                float center = Mathf.Clamp(0.5f + _centerOffsetX, 0.35f, 0.65f);
                float lineX = center * Screen.width;
                Color oldCol = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.85f);
                GUI.DrawTexture(new Rect(lineX - 1.5f, 0f, 3f, Screen.height), Texture2D.whiteTexture);
                GUI.color = oldCol;
            }

            float barW = Screen.width - pad * 2f;
            float barH = 148f * scale;
            GUI.Box(new Rect(pad, pad, barW, barH), GUIContent.none, _panelStyle);

            float eyeWidthMm = _screenWidthMm * _widthRatio * 0.5f;
            string modeStatus = _isStereoMode ? "2 Mắt VR" : "1 Mắt";
            string info = $"Chế độ: {modeStatus}   |   Rộng 2 khung: {_widthRatio * 100f:0}% (~{eyeWidthMm:0.0} mm/mắt)   |   " +
                          $"Tâm vách: {(_centerOffsetX >= 0 ? "+" : "")}{_centerOffsetX * 100f:0.0}%   |   " +
                          $"Cao: {_heightRatio * 100f:0}%   |   xDPI: {_detectedXDpi:0}";
            GUI.Label(new Rect(pad * 2f, pad + 6f * scale, barW - pad * 2f, 36f * scale), info, _labelStyle);

            float rowY = pad + 48f * scale;
            float gap = 8f * scale;
            int cols = 9;
            float colW = (barW - gap * (cols + 1)) / cols;
            float x = pad + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "- Kéo gần", _btnStyle))
            {
                _widthRatio = Mathf.Clamp(_widthRatio - 0.02f, 0.45f, 1f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "+ Kéo xa", _btnStyle))
            {
                _widthRatio = Mathf.Clamp(_widthRatio + 0.02f, 0.45f, 1f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "< Dịch trái", _btnStyle))
            {
                _centerOffsetX = Mathf.Clamp(_centerOffsetX - 0.01f, -0.12f, 0.12f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "Dịch phải >", _btnStyle))
            {
                _centerOffsetX = Mathf.Clamp(_centerOffsetX + 0.01f, -0.12f, 0.12f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "- Cao", _btnStyle))
            {
                _heightRatio = Mathf.Clamp(_heightRatio - 0.04f, 0.60f, 1f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "+ Cao", _btnStyle))
            {
                _heightRatio = Mathf.Clamp(_heightRatio + 0.04f, 0.60f, 1f);
                SaveCalibration();
                ApplyStereoConfiguration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), _isStereoMode ? "1 Mắt" : "2 Mắt VR", _btnStyle))
            {
                SetStereoMode(!_isStereoMode);
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "Đặt lại", _btnStyle))
            {
                ResetCalibration();
            }
            x += colW + gap;

            if (GUI.Button(new Rect(x, rowY, colW, btnH), "Xong", _btnStyle))
            {
                _showCalibrationUI = false;
            }
        }

        public void SetStereoMode(bool enabled)
        {
            _isStereoMode = enabled;
            PlayerPrefs.SetInt(PrefKeyStereo, _isStereoMode ? 1 : 0);
            PlayerPrefs.Save();
            ApplyStereoConfiguration();
        }

        public void SetCalibrationOpen(bool open)
        {
            _showCalibrationUI = open;
        }

        public void ResetCalibration()
        {
            PlayerPrefs.DeleteKey(PrefKeyWidthRatio);
            PlayerPrefs.DeleteKey(PrefKeyHeightRatio);
            PlayerPrefs.DeleteKey(PrefKeyCenterOffsetX);
            PlayerPrefs.Save();

            ComputeDefaultRatios(out _widthRatio, out _heightRatio);
            _centerOffsetX = 0f;
            ApplyStereoConfiguration();
        }

        public void RecenterHeadRotation()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _hasCalibratedYaw = false;
            _sensorWarmupTimer = 0f;
            _integratedGyroRotation = Quaternion.identity;
            _hasIntegratedGyro = false;
#endif
        }

        private void CaptureOriginalCameraSettings()
        {
            if (_origCameraCaptured || _mainCamera == null)
            {
                return;
            }

            _origCullingMask = _mainCamera.cullingMask;
            _origClearFlags = _mainCamera.clearFlags;
            _origBackgroundColor = _mainCamera.backgroundColor;
            _origDepth = _mainCamera.depth;
            _origFieldOfView = _mainCamera.fieldOfView > 1f ? _mainCamera.fieldOfView : DefaultFieldOfView;
            _origRect = _mainCamera.rect;
            _origCameraCaptured = true;
        }

        private void QueryPhysicalDpi(out float xdpi, out float ydpi)
        {
            xdpi = Screen.dpi > 10f ? Screen.dpi : 96f;
            ydpi = xdpi;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                using var resources = activity.Call<AndroidJavaObject>("getResources");
                using var metrics = resources.Call<AndroidJavaObject>("getDisplayMetrics");
                float rawX = metrics.Get<float>("xdpi");
                float rawY = metrics.Get<float>("ydpi");
                if (rawX >= 72f && rawX <= 1200f) xdpi = rawX;
                if (rawY >= 72f && rawY <= 1200f) ydpi = rawY;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OrbitalDirectStereoVR] Android physical DPI lookup fallback: {ex.Message}");
            }
#endif
        }

        private void ComputeDefaultRatios(out float defaultW, out float defaultH)
        {
            QueryPhysicalDpi(out _detectedXDpi, out _detectedYDpi);

            if (!fitViewportToHeadset)
            {
                defaultW = 1f;
                defaultH = 1f;
                _screenWidthMm = 154f;
                return;
            }

#if !UNITY_EDITOR
            ComputeOpticalFitRatios(
                Screen.width,
                Screen.height,
                _detectedXDpi,
                _detectedYDpi,
                targetHeadsetWidthMm,
                targetHeadsetHeightMm,
                out defaultW,
                out defaultH,
                out _screenWidthMm);
#else
            _screenWidthMm = 154f;
            defaultW = FallbackWidthRatio;
            defaultH = DefaultHeightRatio;
#endif
        }

        private void LoadOrComputeCalibrationDefaults()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            bool defaultStereo = true;
#else
            bool defaultStereo = false;
#endif
            _isStereoMode = PlayerPrefs.GetInt(PrefKeyStereo, defaultStereo ? 1 : 0) == 1;

            ComputeDefaultRatios(out float defaultW, out float defaultH);
            _widthRatio = PlayerPrefs.HasKey(PrefKeyWidthRatio)
                ? Mathf.Clamp(PlayerPrefs.GetFloat(PrefKeyWidthRatio), 0.45f, 1f)
                : defaultW;
            _heightRatio = PlayerPrefs.HasKey(PrefKeyHeightRatio)
                ? Mathf.Clamp(PlayerPrefs.GetFloat(PrefKeyHeightRatio), 0.60f, 1f)
                : defaultH;
            _centerOffsetX = PlayerPrefs.HasKey(PrefKeyCenterOffsetX)
                ? Mathf.Clamp(PlayerPrefs.GetFloat(PrefKeyCenterOffsetX), -0.12f, 0.12f)
                : 0f;
        }

        private void SaveCalibration()
        {
            PlayerPrefs.SetInt(PrefKeyStereo, _isStereoMode ? 1 : 0);
            PlayerPrefs.SetFloat(PrefKeyWidthRatio, _widthRatio);
            PlayerPrefs.SetFloat(PrefKeyHeightRatio, _heightRatio);
            PlayerPrefs.SetFloat(PrefKeyCenterOffsetX, _centerOffsetX);
            PlayerPrefs.Save();
        }

        private void EnsureEyeCameras()
        {
            if (_leftEyeCamera != null && _rightEyeCamera != null)
            {
                return;
            }

            _leftEyeCamera = FindOrCreateEyeCamera("CameraMatTrai");
            _rightEyeCamera = FindOrCreateEyeCamera("CameraMatPhai");
        }

        private Camera FindOrCreateEyeCamera(string childName)
        {
            Transform existing = transform.Find(childName);
            GameObject camGo = existing != null ? existing.gameObject : new GameObject(childName);
            if (existing == null)
            {
                camGo.transform.SetParent(transform, false);
            }

            camGo.tag = "Untagged";
            camGo.transform.localScale = Vector3.one;

            Camera eyeCam = camGo.GetComponent<Camera>();
            if (eyeCam == null)
            {
                eyeCam = camGo.AddComponent<Camera>();
            }

            eyeCam.nearClipPlane = _mainCamera != null ? _mainCamera.nearClipPlane : 0.05f;
            eyeCam.farClipPlane = _mainCamera != null ? _mainCamera.farClipPlane : 200f;
            eyeCam.allowHDR = _mainCamera != null && _mainCamera.allowHDR;
            eyeCam.allowMSAA = true;

            CopyUrpCameraDataSettings(_mainCamera, eyeCam);
            return eyeCam;
        }

        private static void CopyUrpCameraDataSettings(Camera srcCam, Camera dstCam)
        {
            if (srcCam == null || dstCam == null)
            {
                return;
            }

            Component srcData = srcCam.GetComponent("UniversalAdditionalCameraData");
            if (srcData == null)
            {
                return;
            }

            Type dataType = srcData.GetType();
            Component dstData = dstCam.GetComponent(dataType);
            if (dstData == null)
            {
                dstData = dstCam.gameObject.AddComponent(dataType);
            }

            if (dstData == null)
            {
                return;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            SetMemberIfPresent(dataType, dstData, "antialiasing", GetMemberIfPresent(dataType, srcData, "antialiasing", flags), flags);
            SetMemberIfPresent(dataType, dstData, "antialiasingQuality", GetMemberIfPresent(dataType, srcData, "antialiasingQuality", flags), flags);
            SetMemberIfPresent(dataType, dstData, "dithering", GetMemberIfPresent(dataType, srcData, "dithering", flags), flags);
            SetMemberIfPresent(dataType, dstData, "renderPostProcessing", GetMemberIfPresent(dataType, srcData, "renderPostProcessing", flags), flags);
        }

        private static object GetMemberIfPresent(Type type, object instance, string name, BindingFlags flags)
        {
            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.CanRead)
            {
                return prop.GetValue(instance);
            }

            FieldInfo field = type.GetField(name, flags);
            return field != null ? field.GetValue(instance) : null;
        }

        private static void SetMemberIfPresent(Type type, object instance, string name, object value, BindingFlags flags)
        {
            if (value == null)
            {
                return;
            }

            PropertyInfo prop = type.GetProperty(name, flags);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(instance, value);
                return;
            }

            FieldInfo field = type.GetField(name, flags);
            if (field != null)
            {
                field.SetValue(instance, value);
            }
        }

        private void ApplyStereoConfiguration()
        {
            if (_mainCamera == null)
            {
                return;
            }

            CaptureOriginalCameraSettings();

#if UNITY_ANDROID && !UNITY_EDITOR
            var poseDriver = GetComponent("TrackedPoseDriver") as Behaviour;
            if (poseDriver != null && poseDriver.enabled)
            {
                poseDriver.enabled = false;
            }
#endif

            _lastScreenWidth = Screen.width;
            _lastScreenHeight = Screen.height;

            if (_isStereoMode)
            {
                EnsureEyeCameras();

                ComputeOpticalEyeRects(
                    _widthRatio,
                    _heightRatio,
                    _centerOffsetX,
                    fitViewportToHeadset ? centerDividerWidth : 0f,
                    out Rect leftRect,
                    out Rect rightRect);

                // Keep main camera active (required by Camera.main / Gaze raycast) to clear black borders cleanly.
                _mainCamera.enabled = true;
                _mainCamera.cullingMask = 0;
                _mainCamera.clearFlags = CameraClearFlags.SolidColor;
                _mainCamera.backgroundColor = Color.black;
                _mainCamera.depth = -10f;
                _mainCamera.rect = new Rect(0f, 0f, 1f, 1f);
                _mainCamera.fieldOfView = fieldOfView;

                ConfigureEyeCamera(_leftEyeCamera, -ipdMeters * 0.5f, eyeToeInDeg, leftRect, 0f);
                ConfigureEyeCamera(_rightEyeCamera, ipdMeters * 0.5f, -eyeToeInDeg, rightRect, 1f);
            }
            else
            {
                if (_leftEyeCamera != null) _leftEyeCamera.enabled = false;
                if (_rightEyeCamera != null) _rightEyeCamera.enabled = false;

                _mainCamera.enabled = true;
                _mainCamera.cullingMask = _origCullingMask;
                _mainCamera.clearFlags = _origClearFlags;
                _mainCamera.backgroundColor = _origBackgroundColor;
                _mainCamera.depth = _origDepth;
                _mainCamera.rect = _origRect;
                _mainCamera.fieldOfView = _origFieldOfView;
            }

            _lastAppliedWidthRatio = _widthRatio;
            _lastAppliedHeightRatio = _heightRatio;
            _lastAppliedCenterOffset = _centerOffsetX;
            _lastAppliedStereo = _isStereoMode;
        }

        private void ConfigureEyeCamera(Camera eyeCam, float localX, float yawToeIn, Rect viewportRect, float depth)
        {
            if (eyeCam == null)
            {
                return;
            }

            eyeCam.enabled = true;
            eyeCam.transform.localPosition = new Vector3(localX, 0f, 0f);
            eyeCam.transform.localRotation = Quaternion.Euler(0f, yawToeIn, 0f);
            eyeCam.cullingMask = _origCullingMask;
            eyeCam.clearFlags = _origClearFlags;
            eyeCam.backgroundColor = _origBackgroundColor;
            eyeCam.depth = depth;
            eyeCam.fieldOfView = fieldOfView;
            eyeCam.rect = viewportRect;
            eyeCam.allowMSAA = true;
        }

        private void RestoreMainCamera()
        {
            if (_leftEyeCamera != null) _leftEyeCamera.enabled = false;
            if (_rightEyeCamera != null) _rightEyeCamera.enabled = false;

            if (_mainCamera != null && _origCameraCaptured)
            {
                _mainCamera.cullingMask = _origCullingMask;
                _mainCamera.clearFlags = _origClearFlags;
                _mainCamera.backgroundColor = _origBackgroundColor;
                _mainCamera.depth = _origDepth;
                _mainCamera.rect = _origRect;
                _mainCamera.fieldOfView = _origFieldOfView;
            }
        }

        private static void EnsureGyroSensorsEnabled()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (AttitudeSensor.current != null && !AttitudeSensor.current.enabled)
            {
                InputSystem.EnableDevice(AttitudeSensor.current);
            }

            if (UnityEngine.InputSystem.Gyroscope.current != null && !UnityEngine.InputSystem.Gyroscope.current.enabled)
            {
                InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
            }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void UpdateAndroidHeadTracking()
        {
            EnsureGyroSensorsEnabled();

            AttitudeSensor attitude = AttitudeSensor.current;
            if (attitude != null && attitude.enabled)
            {
                Quaternion raw = attitude.attitude.ReadValue();
                if (raw.x * raw.x + raw.y * raw.y + raw.z * raw.z + raw.w * raw.w > 0.0001f)
                {
                    Quaternion converted = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(raw.x, raw.y, -raw.z, -raw.w);
                    if (!_hasCalibratedYaw)
                    {
                        _sensorWarmupTimer += Time.unscaledDeltaTime;
                        Vector3 fwd = converted * Vector3.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude > 0.001f)
                        {
                            _yawCalibrationOffset = -Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                        }
                        if (_sensorWarmupTimer >= 0.25f)
                        {
                            _hasCalibratedYaw = true;
                        }
                    }

                    transform.localRotation = Quaternion.Euler(0f, _yawCalibrationOffset, 0f) * converted;
                    return;
                }
            }

            var gyro = UnityEngine.InputSystem.Gyroscope.current;
            if (gyro != null && gyro.enabled)
            {
                if (!_hasIntegratedGyro)
                {
                    _integratedGyroRotation = transform.localRotation;
                    _hasIntegratedGyro = true;
                }

                Vector3 angVel = gyro.angularVelocity.ReadValue();
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                Quaternion delta = Quaternion.Euler(-angVel.x * Mathf.Rad2Deg * dt, -angVel.y * Mathf.Rad2Deg * dt, angVel.z * Mathf.Rad2Deg * dt);
                _integratedGyroRotation *= delta;
                transform.localRotation = _integratedGyroRotation;
            }
        }
#endif

        private void EnsureGuiStyles(float scale)
        {
            if (_btnStyle == null)
            {
                _btnStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
                _labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _panelStyle = new GUIStyle(GUI.skin.box);
            }

            _btnStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(22f * scale), 14, 34);
            _labelStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(18f * scale), 12, 28);
        }
    }
}
