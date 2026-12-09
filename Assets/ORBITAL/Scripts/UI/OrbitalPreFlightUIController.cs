using System;
using System.Collections;
using System.IO;
using System.Text;
using ORBITAL.Input;
using ORBITAL.Preferences;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Active 2D Pre-flight panel states.
    /// </summary>
    public enum OrbitalPreFlightPanel
    {
        Home = 0,
        DeviceCheck = 1,
        ControlSettings = 2,
        UserGuide = 3,
        EnterVRNotice = 4,
        ViewerSetup = 5,
        Credits = 6
    }

    /// <summary>
    /// Visual tone for Pre-flight 2D feedback and VR startup status messages.
    /// </summary>
    public enum OrbitalPreFlightStatusTone
    {
        Neutral = 0,
        InProgress = 1,
        Success = 2,
        Warning = 3,
        Error = 4
    }

    /// <summary>
    /// Minimal bridge contract decoupling <see cref="OrbitalPreFlightUIController"/> (in <c>ORBITAL.Runtime</c>)
    /// from Cardboard XR startup &amp; scene-transition coordination (<c>ORBITAL.CardboardIntegration</c>)
    /// so <c>ORBITAL.Runtime</c> never depends on Cardboard or Unity XR Management APIs.
    /// </summary>
    public interface IOrbitalPreFlightVREntryHandler
    {
        bool IsVREntryInProgress { get; }
        bool IsRetryAllowed { get; }
        bool HasEnteredMainVRScene { get; }
        string CurrentStatusMessage { get; }
        OrbitalPreFlightStatusTone CurrentStatusTone { get; }

        event Action<bool, string, OrbitalPreFlightStatusTone> OnVREntryStatusChanged;

        bool RequestEnterVR();
    }

    /// <summary>
    /// Controls the 2D Pre-flight Home screen, Viewer Setup panel, and sub-panels.
    /// Uses the New Input System exclusively via the scene's single <see cref="InputSystemUIInputModule"/>
    /// (Touch, Keyboard, Xbox/Bluetooth Gamepad, Android Back/Cancel) without creating a duplicate
    /// <c>OrbitalInputRouter</c> and without calling any XR/Cardboard APIs directly.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalPreFlightUIController : MonoBehaviour
    {
        private const string DefaultEnterVRButtonText = "VÀO CHẾ ĐỘ VR";
        private const string PreparingEnterVRButtonText = "ĐANG CHUẨN BỊ KÍNH VR...";
        private const string EnteringMainVRButtonText = "ĐANG VÀO KHÔNG GIAN VR...";
        private const string DefaultVREntryHint = "Chọn VÀO CHẾ ĐỘ VR để bắt đầu chuẩn bị kính Cardboard.";

        private static readonly Color ToneNeutralColor = new Color(0.796f, 0.835f, 0.882f, 1f);
        private static readonly Color ToneInProgressColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        private static readonly Color ToneSuccessColor = new Color(0.204f, 0.827f, 0.600f, 1f);
        private static readonly Color ToneWarningColor = new Color(0.984f, 0.749f, 0.141f, 1f);
        private static readonly Color ToneErrorColor = new Color(0.973f, 0.443f, 0.443f, 1f);

        [Header("Navigation Systems")]
        [SerializeField] private EventSystem eventSystem;
        [SerializeField] private InputSystemUIInputModule uiInputModule;

        [Header("Home Controls")]
        [SerializeField] private GameObject homePanel;
        [SerializeField] private Button btnViewerSetup;
        [SerializeField] private Button btnDeviceCheck;
        [SerializeField] private Button btnControlSettings;
        [SerializeField] private Button btnUserGuide;
        [SerializeField] private Button btnCredits;
        [SerializeField] private Button btnEnterVR;
        [SerializeField] private TMP_Text homeStatusSummaryText;

        [Header("VR Entry Integration")]
        [SerializeField] private MonoBehaviour vrEntryHandler;
        [SerializeField] private TMP_Text vrEntryButtonLabel;
        [SerializeField] private TMP_Text vrEntryFeedbackText;

        [Header("Viewer Setup Panel")]
        [SerializeField] private GameObject viewerSetupPanel;
        [SerializeField] private OrbitalViewerSetupPanelController viewerSetupController;
        [SerializeField] private Button btnViewerSetupBack;

        [Header("Sub-Panels")]
        [SerializeField] private GameObject deviceCheckPanel;
        [SerializeField] private TMP_Text deviceCheckBodyText;
        [SerializeField] private Button btnDeviceCheckBack;

        [SerializeField] private GameObject controlSettingsPanel;
        [SerializeField] private TMP_Text controlSettingsBodyText;
        [SerializeField] private Button btnControlSettingsBack;

        [SerializeField] private GameObject userGuidePanel;
        [SerializeField] private TMP_Text userGuideBodyText;
        [SerializeField] private Button btnUserGuideBack;

        [SerializeField] private GameObject enterVRNoticePanel;
        [SerializeField] private Button btnEnterVRNoticeBack;

        [Header("Credits & Attribution Panel")]
        [SerializeField] private GameObject creditsPanel;
        [SerializeField] private ScrollRect creditsScrollRect;
        [SerializeField] private RectTransform creditsContentRect;
        [SerializeField] private TMP_Text creditsBodyText;
        [SerializeField] private Button btnLicOverview;
        [SerializeField] private Button btnLicCCBY4;
        [SerializeField] private Button btnLicCCBY3;
        [SerializeField] private Button btnLicInterOFL;
        [SerializeField] private Button btnLicLiberationOFL;
        [SerializeField] private Button btnLicNasaNotice;
        [SerializeField] private Button btnLicCC0;
        [SerializeField] private Button btnCreditsScrollUp;
        [SerializeField] private Button btnCreditsScrollDown;
        [SerializeField] private Button btnCreditsBack;

        private string _cachedOverviewAttributionText;
        private Coroutine _licenseLoadCoroutine;

        private OrbitalPreFlightPanel _activePanel = OrbitalPreFlightPanel.Home;
        private Button _lastHomeSelection;
        private InputAction _subscribedCancelAction;
        private OrbitalViewerProfilePreferenceStore _viewerStore;
        private IOrbitalPreFlightVREntryHandler _injectedVREntryHandler;
        private IOrbitalPreFlightVREntryHandler _subscribedVREntryHandler;
        private int _lastTransitionFrame = -1;
        private int _lastVREntryRequestFrame = -1;
        private bool _isSubscribed;
        private bool _awaitingReturnInputRelease;
        private bool _savedEventSystemNavEvents = true;
        private bool _hasSavedEventSystemNavEvents;
#if UNITY_EDITOR
        private Func<bool> _heldActivationProbeForTests;
#endif

        public OrbitalPreFlightPanel ActivePanel => _activePanel;
        public OrbitalViewerSetupPanelController ViewerSetupController => viewerSetupController;
        public IOrbitalPreFlightVREntryHandler VREntryHandler => ResolveVREntryHandler();
        public int PanelTransitionCount { get; private set; }
        public int EnterVRRequestCount { get; private set; }
        public bool IsVREntryBusy { get; private set; }
        public bool IsAwaitingReturnInputRelease => _awaitingReturnInputRelease;

        public event Action<OrbitalPreFlightPanel> OnPanelChanged;

        private OrbitalViewerProfilePreferenceStore ViewerStore =>
            _viewerStore ?? (_viewerStore = new OrbitalViewerProfilePreferenceStore());

        private void Awake()
        {
            ResolveDependencies();
            _lastHomeSelection = btnViewerSetup != null ? btnViewerSetup : btnDeviceCheck;
        }

        private void OnEnable()
        {
            ResolveDependencies();
            ConsumeReturnInputGuardIfArmed();
            Subscribe();
            ShowPanelInternal(OrbitalPreFlightPanel.Home, selectDefault: !_awaitingReturnInputRelease, notify: false, countTransition: false);
            RefreshHomeStatusSummary();
            SyncVREntryUIFromHandler();
        }

        private void Start()
        {
            if (_awaitingReturnInputRelease)
            {
                KeepReturnInputBarrierSuppressed();
            }
            else if (_activePanel == OrbitalPreFlightPanel.Home)
            {
                SelectButtonSafe(_lastHomeSelection != null ? _lastHomeSelection : (btnViewerSetup != null ? btnViewerSetup : btnDeviceCheck));
            }
            RefreshHomeStatusSummary();
            SyncVREntryUIFromHandler();
        }

        private void Update()
        {
            if (_awaitingReturnInputRelease)
            {
                RefreshReturnInputReleaseGuard();
            }

            HandleCreditsPanelScrollInput();
        }

        private void OnDisable()
        {
            RestoreEventSystemNavigationIfNeeded();
            Unsubscribe();
        }

        private void OnDestroy()
        {
            RestoreEventSystemNavigationIfNeeded();
            Unsubscribe();
            OnPanelChanged = null;
        }

        public void SetViewerPreferenceStore(OrbitalViewerProfilePreferenceStore store)
        {
            _viewerStore = store ?? new OrbitalViewerProfilePreferenceStore();
            if (viewerSetupController != null)
            {
                viewerSetupController.SetPreferenceStore(_viewerStore);
            }
            RefreshHomeStatusSummary();
        }

        /// <summary>
        /// Injects a VR entry handler (for example in isolated EditMode or Play Mode tests)
        /// without adding duplicate scene components.
        /// </summary>
        public void SetVREntryHandler(IOrbitalPreFlightVREntryHandler handler)
        {
            UnsubscribeFromVREntryHandler();
            _injectedVREntryHandler = handler;
            if (handler is MonoBehaviour mb)
            {
                vrEntryHandler = mb;
            }

            if (enabled && gameObject.activeInHierarchy && _isSubscribed)
            {
                SubscribeToVREntryHandler();
            }

            SyncVREntryUIFromHandler();
        }

        public void OpenViewerSetup()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnViewerSetup;
            ShowPanel(OrbitalPreFlightPanel.ViewerSetup);
        }

        public void OpenDeviceCheck()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnDeviceCheck;
            RefreshDeviceCheckSummary();
            ShowPanel(OrbitalPreFlightPanel.DeviceCheck);
        }

        public void OpenControlSettings()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnControlSettings;
            RefreshControlSettingsSummary();
            ShowPanel(OrbitalPreFlightPanel.ControlSettings);
        }

        public void OpenUserGuide()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnUserGuide;
            ShowPanel(OrbitalPreFlightPanel.UserGuide);
        }

        public void OpenCredits()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnCredits;
            ShowPanel(OrbitalPreFlightPanel.Credits);
        }

        public void OpenEnterVRNotice()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnEnterVR;
            ShowPanel(OrbitalPreFlightPanel.EnterVRNotice);
        }

        /// <summary>
        /// Unified VR entry path invoked by Touch, Mouse, Keyboard Submit, and Xbox Gamepad A on <c>VÀO CHẾ ĐỘ VR</c>.
        /// Guards against double-click / double-submit and delegates to <see cref="IOrbitalPreFlightVREntryHandler"/>.
        /// </summary>
        public void RequestEnterVR()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            _lastHomeSelection = btnEnterVR;

            if (_activePanel != OrbitalPreFlightPanel.Home)
            {
                return;
            }

            if (Application.isPlaying && _lastVREntryRequestFrame == Time.frameCount)
            {
                return;
            }

            IOrbitalPreFlightVREntryHandler handler = ResolveVREntryHandler();
            if (handler == null)
            {
                OpenEnterVRNotice();
                return;
            }

            if (IsVREntryBusy || handler.IsVREntryInProgress || handler.HasEnteredMainVRScene || !handler.IsRetryAllowed)
            {
                return;
            }

            _lastVREntryRequestFrame = Time.frameCount;
            EnterVRRequestCount++;

            SubscribeToVREntryHandler();

            // Pre-lock the entry button cleanly before invoking handler so even synchronous
            // rejections/failures cannot race into a double-submit.
            ApplyVREntryUIState(
                isInProgress: true,
                hasEntered: false,
                retryAllowed: false,
                string.IsNullOrEmpty(handler.CurrentStatusMessage) ? "Đang chuẩn bị kính VR..." : handler.CurrentStatusMessage,
                OrbitalPreFlightStatusTone.InProgress);

            handler.RequestEnterVR();
            SyncVREntryUIFromHandler();
        }

        public void ReturnToHome()
        {
            if (IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            if (_activePanel == OrbitalPreFlightPanel.ViewerSetup && viewerSetupController != null)
            {
                viewerSetupController.DiscardUnsavedSelection();
            }

            ShowPanel(OrbitalPreFlightPanel.Home);
            RefreshHomeStatusSummary();
        }

        private void ShowPanel(OrbitalPreFlightPanel panel)
        {
            if (_activePanel == panel)
            {
                return;
            }

            // Prevent same-frame double-submit carry-over when switching between Home and a sub-panel.
            if (Application.isPlaying && _lastTransitionFrame == Time.frameCount)
            {
                return;
            }

            _lastTransitionFrame = Time.frameCount;
            ShowPanelInternal(panel, selectDefault: true, notify: true, countTransition: true);
        }

        private void ShowPanelInternal(
            OrbitalPreFlightPanel panel,
            bool selectDefault,
            bool notify,
            bool countTransition)
        {
            _activePanel = panel;

            SetPanelActive(homePanel, panel == OrbitalPreFlightPanel.Home);
            SetPanelActive(viewerSetupPanel, panel == OrbitalPreFlightPanel.ViewerSetup);
            SetPanelActive(deviceCheckPanel, panel == OrbitalPreFlightPanel.DeviceCheck);
            SetPanelActive(controlSettingsPanel, panel == OrbitalPreFlightPanel.ControlSettings);
            SetPanelActive(userGuidePanel, panel == OrbitalPreFlightPanel.UserGuide);
            SetPanelActive(enterVRNoticePanel, panel == OrbitalPreFlightPanel.EnterVRNotice);
            SetPanelActive(creditsPanel, panel == OrbitalPreFlightPanel.Credits);

            if (panel == OrbitalPreFlightPanel.DeviceCheck)
            {
                RefreshDeviceCheckSummary();
            }
            else if (panel == OrbitalPreFlightPanel.ControlSettings)
            {
                RefreshControlSettingsSummary();
            }
            else if (panel == OrbitalPreFlightPanel.Credits)
            {
                ShowCreditsOverview();
            }
            else if (_licenseLoadCoroutine != null)
            {
                StopCoroutine(_licenseLoadCoroutine);
                _licenseLoadCoroutine = null;
            }

            Button viewerInitialSelection = null;
            if (panel == OrbitalPreFlightPanel.ViewerSetup && viewerSetupController != null)
            {
                viewerInitialSelection = viewerSetupController.RefreshFromSavedPreference();
            }

            if (selectDefault)
            {
                SelectButtonSafe(ResolveDefaultSelection(panel, viewerInitialSelection));
            }

            if (countTransition)
            {
                PanelTransitionCount++;
            }

            if (notify)
            {
                OnPanelChanged?.Invoke(panel);
            }
        }

        private Button ResolveDefaultSelection(OrbitalPreFlightPanel panel, Button viewerSelectionOverride)
        {
            switch (panel)
            {
                case OrbitalPreFlightPanel.ViewerSetup:
                    return viewerSelectionOverride != null ? viewerSelectionOverride : btnViewerSetupBack;
                case OrbitalPreFlightPanel.DeviceCheck:
                    return btnDeviceCheckBack;
                case OrbitalPreFlightPanel.ControlSettings:
                    return btnControlSettingsBack;
                case OrbitalPreFlightPanel.UserGuide:
                    return btnUserGuideBack;
                case OrbitalPreFlightPanel.EnterVRNotice:
                    return btnEnterVRNoticeBack;
                case OrbitalPreFlightPanel.Credits:
                    return btnCreditsBack;
                case OrbitalPreFlightPanel.Home:
                default:
                    if (_lastHomeSelection != null && _lastHomeSelection.interactable)
                    {
                        return _lastHomeSelection;
                    }

                    return btnViewerSetup != null && btnViewerSetup.interactable
                        ? btnViewerSetup
                        : (btnDeviceCheck != null ? btnDeviceCheck : btnEnterVR);
            }
        }

        public void ShowCreditsOverview()
        {
            if (_licenseLoadCoroutine != null)
            {
                StopCoroutine(_licenseLoadCoroutine);
                _licenseLoadCoroutine = null;
            }

            if (creditsBodyText == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_cachedOverviewAttributionText))
            {
                _cachedOverviewAttributionText = creditsBodyText.text;
            }

            ApplyCreditsDocumentText(_cachedOverviewAttributionText, resetScroll: true);
        }

        public void ShowBundledLicenseFile(string fileName, string titleBanner)
        {
            if (creditsBodyText == null || string.IsNullOrEmpty(fileName))
            {
                return;
            }

            if (string.IsNullOrEmpty(_cachedOverviewAttributionText))
            {
                _cachedOverviewAttributionText = creditsBodyText.text;
            }

            if (_licenseLoadCoroutine != null)
            {
                StopCoroutine(_licenseLoadCoroutine);
                _licenseLoadCoroutine = null;
            }

            string relPath = Path.Combine("ThirdPartyLicenses", fileName);
            string fullPath = Path.Combine(Application.streamingAssetsPath ?? string.Empty, relPath);

            if (!string.IsNullOrEmpty(fullPath) &&
                !fullPath.Contains("://") &&
                !fullPath.Contains("jar:") &&
                File.Exists(fullPath))
            {
                string rawText = File.ReadAllText(fullPath, Encoding.UTF8);
                ApplyCreditsDocumentText(FormatBundledLicenseDisplay(titleBanner, fileName, rawText), resetScroll: true);
                return;
            }

            if (!Application.isPlaying)
            {
                return;
            }

            string uri = fullPath.Contains("://") ? fullPath : "file://" + fullPath;
            ApplyCreditsDocumentText($"Đang tải văn bản gốc: {fileName}...", resetScroll: true);
            _licenseLoadCoroutine = StartCoroutine(LoadBundledLicenseCoroutine(uri, fileName, titleBanner));
        }

        public void ScrollCreditsBy(float directionSign)
        {
            if (creditsScrollRect == null)
            {
                return;
            }

            float stepNormalized = GetCreditsStepNormalized();
            float next = Mathf.Clamp01(creditsScrollRect.verticalNormalizedPosition + (directionSign * stepNormalized));
            creditsScrollRect.verticalNormalizedPosition = next;
        }

        private float GetCreditsStepNormalized()
        {
            float contentHeight = creditsContentRect != null ? creditsContentRect.rect.height : 0f;
            float viewportHeight = creditsScrollRect.viewport != null ? creditsScrollRect.viewport.rect.height : 520f;
            float scrollableHeight = Mathf.Max(1f, contentHeight - viewportHeight);
            return Mathf.Clamp((viewportHeight * 0.72f) / scrollableHeight, 0.04f, 0.45f);
        }

        private void HandleCreditsPanelScrollInput()
        {
            if (_activePanel != OrbitalPreFlightPanel.Credits || creditsScrollRect == null)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.pageUpKey.wasPressedThisFrame)
                {
                    ScrollCreditsBy(1f);
                }
                else if (keyboard.pageDownKey.wasPressedThisFrame)
                {
                    ScrollCreditsBy(-1f);
                }
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                float stickY = gamepad.rightStick.ReadValue().y;
                if (Mathf.Abs(stickY) > 0.2f)
                {
                    float speed = GetCreditsStepNormalized() * 2.5f;
                    float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                    creditsScrollRect.verticalNormalizedPosition = Mathf.Clamp01(
                        creditsScrollRect.verticalNormalizedPosition + (stickY * speed * dt));
                }
            }
        }

        private IEnumerator LoadBundledLicenseCoroutine(string uri, string fileName, string titleBanner)
        {
            using (UnityWebRequest req = UnityWebRequest.Get(uri))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    ApplyCreditsDocumentText(FormatBundledLicenseDisplay(titleBanner, fileName, req.downloadHandler.text), resetScroll: true);
                }
                else
                {
                    ApplyCreditsDocumentText(
                        $"Không thể đọc trực tiếp tệp StreamingAssets/ThirdPartyLicenses/{fileName}.\n" +
                        $"Mã lỗi: {req.error}",
                        resetScroll: true);
                }
            }
            _licenseLoadCoroutine = null;
        }

        private static string FormatBundledLicenseDisplay(string titleBanner, string fileName, string bodyText)
        {
            string safeBody = (bodyText ?? string.Empty).Replace("</noparse>", "</ noparse>");
            return $"<b><color=#38BDF8>{titleBanner}</color></b>\n" +
                   $"<color=#94A3B8>Tệp đóng gói trong APK: StreamingAssets/ThirdPartyLicenses/{fileName}</color>\n\n" +
                   $"<noparse>{safeBody}</noparse>";
        }

        private void ApplyCreditsDocumentText(string text, bool resetScroll)
        {
            if (creditsBodyText == null)
            {
                return;
            }

            creditsBodyText.text = text;
            Canvas.ForceUpdateCanvases();
            creditsBodyText.ForceMeshUpdate();

            float targetHeight = Mathf.Max(520f, creditsBodyText.preferredHeight + 32f);
            creditsBodyText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
            if (creditsContentRect != null)
            {
                creditsContentRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);
                LayoutRebuilder.ForceRebuildLayoutImmediate(creditsContentRect);
            }

            if (creditsScrollRect != null && resetScroll)
            {
                creditsScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private void OnShowOverviewClicked() => ShowCreditsOverview();
        private void OnShowCCBY4Clicked() => ShowBundledLicenseFile("CC_BY_4.0_License.txt", "CREATIVE COMMONS ATTRIBUTION 4.0 INTERNATIONAL (CC BY 4.0)");
        private void OnShowCCBY3Clicked() => ShowBundledLicenseFile("CC_BY_3.0_License.txt", "CREATIVE COMMONS ATTRIBUTION 3.0 UNPORTED (CC BY 3.0)");
        private void OnShowInterOFLClicked() => ShowBundledLicenseFile("Inter_SIL_OFL_1.1.txt", "INTER FONT — SIL OPEN FONT LICENSE 1.1");
        private void OnShowLiberationOFLClicked() => ShowBundledLicenseFile("LiberationSans_SIL_OFL_1.1.txt", "LIBERATION SANS — SIL OPEN FONT LICENSE 1.1");
        private void OnShowNasaNoticeClicked() => ShowBundledLicenseFile("NASA_Source_Notice.txt", "NASA SOURCE & NON-ENDORSEMENT NOTICE");
        private void OnShowCC0Clicked() => ShowBundledLicenseFile("CC0_1.0_Universal.txt", "CC0 1.0 UNIVERSAL PUBLIC DOMAIN (QUATERNIUS & KENNEY)");
        private void OnScrollCreditsUpClicked() => ScrollCreditsBy(1f);
        private void OnScrollCreditsDownClicked() => ScrollCreditsBy(-1f);

        private void RefreshDeviceCheckSummary()
        {
            if (deviceCheckBodyText == null)
            {
                return;
            }

            bool hasTouch = false;
            bool hasKeyboard = false;
            bool hasMouse = false;
            string gamepadName = string.Empty;

            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                InputDevice d = devices[i];
                if (d == null || !d.added) continue;
                if (d is Touchscreen) hasTouch = true;
                else if (d is Keyboard) hasKeyboard = true;
                else if (d is Mouse) hasMouse = true;
                else if (d is Gamepad && string.IsNullOrEmpty(gamepadName))
                {
                    gamepadName = string.IsNullOrEmpty(d.displayName) ? d.name : d.displayName;
                }
            }

            bool hasGyro = SystemInfo.supportsGyroscope;
            string viewerLabel = OrbitalViewerProfilePreferenceStore.GetVietnameseDisplayName(ViewerStore.GetPolicy());

            string touchStatus = hasTouch ? "Sẵn sàng (cảm ứng đa điểm)" : "Không phát hiện trên thiết bị này";
            string padStatus = string.IsNullOrEmpty(gamepadName)
                ? "Chưa kết nối (có thể ghép Bluetooth Xbox/Android Gamepad bất kỳ lúc nào)"
                : $"Đã kết nối ({gamepadName})";
            string kbStatus = hasKeyboard
                ? (hasMouse ? "Sẵn sàng (Bàn phím + Chuột)" : "Sẵn sàng (Bàn phím)")
                : "Chưa kết nối";
            string sensorStatus = hasGyro
                ? "Hỗ trợ con quay hồi chuyển (6DoF/3DoF xoay đầu Cardboard)"
                : "Không phát hiện con quay hồi chuyển trên máy hiện tại";

            deviceCheckBodyText.text =
                $"• Màn hình cảm ứng: {touchStatus}\n" +
                $"• Tay cầm Bluetooth / Xbox: {padStatus}\n" +
                $"• Bàn phím điều hướng: {kbStatus}\n" +
                $"• Cảm biến xoay đầu: {sensorStatus}\n" +
                $"• Cấu hình kính VR đang chọn: {viewerLabel}\n\n" +
                "Lưu ý: Bạn vẫn có thể dùng Gaze & Dwell (nhìn giữ) ngay cả khi chưa kết nối tay cầm ngoài.";
        }

        private void RefreshControlSettingsSummary()
        {
            if (controlSettingsBodyText == null)
            {
                return;
            }

            string viewerLabel = OrbitalViewerProfilePreferenceStore.GetVietnameseDisplayName(ViewerStore.GetPolicy());
            controlSettingsBodyText.text =
                "• Chế độ mặc định khi vào VR: Nhìn & Giữ (Gaze Dwell — 1,5 giây tự động kích hoạt).\n" +
                "• Chống bấm đúp / xung đột: Mọi thao tác phím cứng hoặc tay cầm tạm hoãn Dwell 1,75 giây.\n" +
                "• Điều hướng theo ngữ cảnh: Nút B / Esc / Android Back quay lại từng lớp (Creator / Hành trình -> Hệ Mặt Trời -> Bảng VR -> Thoát về 2D).\n" +
                "• Căn chỉnh góc nhìn (Recenter): Xbox Y hoặc phím R khi đang ở trạng thái VR.\n" +
                $"• Cấu hình kính đã lưu: {viewerLabel}.\n\n" +
                "Bạn có thể bật/tắt nhanh chế độ Nhìn & Giữ ngay tại Bảng điều khiển VR sau khi đeo kính.";
        }

        private void RefreshHomeStatusSummary()
        {
            if (homeStatusSummaryText == null)
            {
                return;
            }

            OrbitalViewerProfilePolicy savedPolicy = ViewerStore.GetPolicy();
            string label = OrbitalViewerProfilePreferenceStore.GetVietnameseDisplayName(savedPolicy);
            homeStatusSummaryText.text = $"Chế độ khởi động 2D • Cấu hình kính đã chọn: {label}";
        }

        private void SyncVREntryUIFromHandler()
        {
            IOrbitalPreFlightVREntryHandler handler = ResolveVREntryHandler();
            if (handler == null)
            {
                ApplyVREntryUIState(
                    isInProgress: false,
                    hasEntered: false,
                    retryAllowed: true,
                    DefaultVREntryHint,
                    OrbitalPreFlightStatusTone.Neutral);
                return;
            }

            ApplyVREntryUIState(
                handler.IsVREntryInProgress,
                handler.HasEnteredMainVRScene,
                handler.IsRetryAllowed,
                string.IsNullOrEmpty(handler.CurrentStatusMessage) ? DefaultVREntryHint : handler.CurrentStatusMessage,
                handler.CurrentStatusTone);
        }

        private void HandleVREntryStatusChanged(bool isInProgress, string message, OrbitalPreFlightStatusTone tone)
        {
            IOrbitalPreFlightVREntryHandler handler = ResolveVREntryHandler();
            bool hasEntered = handler != null && handler.HasEnteredMainVRScene;
            bool retryAllowed = handler == null || handler.IsRetryAllowed;

            RefreshHomeStatusSummary();
            ApplyVREntryUIState(isInProgress, hasEntered, retryAllowed, message, tone);
        }

        private void ApplyVREntryUIState(
            bool isInProgress,
            bool hasEntered,
            bool retryAllowed,
            string message,
            OrbitalPreFlightStatusTone tone)
        {
            bool busy = isInProgress || hasEntered;
            IsVREntryBusy = busy;

            if (btnEnterVR != null)
            {
                btnEnterVR.interactable = !busy && retryAllowed;
            }

            // Prevent opening Viewer Setup or sub-panels while VR configuration/QR scanning is active;
            // always restore sub-panel navigation when back in PreFlight so user can change policy.
            bool subPanelsAllowed = !busy;
            if (btnViewerSetup != null) btnViewerSetup.interactable = subPanelsAllowed;
            if (btnDeviceCheck != null) btnDeviceCheck.interactable = subPanelsAllowed;
            if (btnControlSettings != null) btnControlSettings.interactable = subPanelsAllowed;
            if (btnUserGuide != null) btnUserGuide.interactable = subPanelsAllowed;
            if (btnCredits != null) btnCredits.interactable = subPanelsAllowed;

            if (vrEntryButtonLabel != null)
            {
                if (hasEntered)
                {
                    vrEntryButtonLabel.text = EnteringMainVRButtonText;
                }
                else if (isInProgress)
                {
                    vrEntryButtonLabel.text = PreparingEnterVRButtonText;
                }
                else
                {
                    vrEntryButtonLabel.text = DefaultEnterVRButtonText;
                }
            }

            if (vrEntryFeedbackText != null)
            {
                vrEntryFeedbackText.text = string.IsNullOrEmpty(message) ? DefaultVREntryHint : message;
                vrEntryFeedbackText.color = ResolveToneColor(tone);
            }

            if (!busy && !_awaitingReturnInputRelease && _activePanel == OrbitalPreFlightPanel.Home)
            {
                EventSystem es = eventSystem != null ? eventSystem : EventSystem.current;
                if (es != null)
                {
                    GameObject selectedGo = es.currentSelectedGameObject;
                    Button selectedBtn = selectedGo != null ? selectedGo.GetComponent<Button>() : null;
                    if (selectedGo == null || !selectedGo.activeInHierarchy || (selectedBtn != null && !selectedBtn.interactable))
                    {
                        Button fallback = btnEnterVR != null && btnEnterVR.interactable ? btnEnterVR : btnViewerSetup;
                        SelectButtonSafe(fallback);
                    }
                }
            }
        }

        private static Color ResolveToneColor(OrbitalPreFlightStatusTone tone)
        {
            switch (tone)
            {
                case OrbitalPreFlightStatusTone.InProgress:
                    return ToneInProgressColor;
                case OrbitalPreFlightStatusTone.Success:
                    return ToneSuccessColor;
                case OrbitalPreFlightStatusTone.Warning:
                    return ToneWarningColor;
                case OrbitalPreFlightStatusTone.Error:
                    return ToneErrorColor;
                case OrbitalPreFlightStatusTone.Neutral:
                default:
                    return ToneNeutralColor;
            }
        }

        private IOrbitalPreFlightVREntryHandler ResolveVREntryHandler()
        {
            if (_injectedVREntryHandler != null)
            {
                if (_injectedVREntryHandler is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedVREntryHandler = null;
                }
                else
                {
                    return _injectedVREntryHandler;
                }
            }

            if (vrEntryHandler == null)
            {
                vrEntryHandler = GetComponent<IOrbitalPreFlightVREntryHandler>() as MonoBehaviour;
            }

            return vrEntryHandler as IOrbitalPreFlightVREntryHandler;
        }

        private void SelectButtonSafe(Button target)
        {
            if (_awaitingReturnInputRelease || target == null || !target.gameObject.activeInHierarchy || !target.interactable)
            {
                return;
            }

            EventSystem es = eventSystem != null ? eventSystem : EventSystem.current;
            if (es != null)
            {
                es.SetSelectedGameObject(target.gameObject);
            }
        }

        private void ConsumeReturnInputGuardIfArmed()
        {
            if (!OrbitalSceneReturnInputGuard.ConsumePendingReturnTransition())
            {
                return;
            }

            _awaitingReturnInputRelease = true;
            KeepReturnInputBarrierSuppressed();
        }

        private void KeepReturnInputBarrierSuppressed()
        {
            EventSystem es = eventSystem != null ? eventSystem : EventSystem.current;
            if (es == null)
            {
                return;
            }

            if (!_hasSavedEventSystemNavEvents)
            {
                _savedEventSystemNavEvents = es.sendNavigationEvents;
                _hasSavedEventSystemNavEvents = true;
            }

            es.sendNavigationEvents = false;
            if (es.currentSelectedGameObject != null)
            {
                es.SetSelectedGameObject(null);
            }
        }

        private void RefreshReturnInputReleaseGuard()
        {
            if (!_awaitingReturnInputRelease)
            {
                return;
            }

            if (IsAnyReturnActivationHeld())
            {
                KeepReturnInputBarrierSuppressed();
                return;
            }

            _awaitingReturnInputRelease = false;
            RestoreEventSystemNavigationIfNeeded();
            if (!IsVREntryBusy)
            {
                SelectButtonSafe(ResolveDefaultSelection(_activePanel, null));
            }
        }

        private void RestoreEventSystemNavigationIfNeeded()
        {
            EventSystem es = eventSystem != null ? eventSystem : EventSystem.current;
            if (_hasSavedEventSystemNavEvents && es != null)
            {
                es.sendNavigationEvents = _savedEventSystemNavEvents;
            }

            _hasSavedEventSystemNavEvents = false;
            _awaitingReturnInputRelease = false;
        }

        private bool IsAnyReturnActivationHeld()
        {
#if UNITY_EDITOR
            if (_heldActivationProbeForTests != null)
            {
                return _heldActivationProbeForTests();
            }
#endif
            InputAction submitAction = uiInputModule != null && uiInputModule.submit != null
                ? uiInputModule.submit.action
                : null;
            InputAction clickAction = uiInputModule != null && uiInputModule.leftClick != null
                ? uiInputModule.leftClick.action
                : null;
            InputAction cancelAction = uiInputModule != null && uiInputModule.cancel != null
                ? uiInputModule.cancel.action
                : null;

            return OrbitalSceneReturnInputGuard.IsAnyActivationInputPressed(submitAction, clickAction, cancelAction);
        }

        private static void SetPanelActive(GameObject panel, bool active)
        {
            if (panel != null && panel.activeSelf != active)
            {
                panel.SetActive(active);
            }
        }

        private void ResolveDependencies()
        {
            if (eventSystem == null)
            {
                eventSystem = EventSystem.current;
                if (eventSystem == null)
                {
                    eventSystem = FindFirstObjectByType<EventSystem>();
                }
            }

            if (uiInputModule == null && eventSystem != null)
            {
                uiInputModule = eventSystem.GetComponent<InputSystemUIInputModule>();
            }

            if (vrEntryButtonLabel == null && btnEnterVR != null)
            {
                vrEntryButtonLabel = btnEnterVR.GetComponentInChildren<TMP_Text>(true);
            }
        }

        private void Subscribe()
        {
            if (_isSubscribed)
            {
                return;
            }

            if (btnViewerSetup != null) btnViewerSetup.onClick.AddListener(OpenViewerSetup);
            if (btnDeviceCheck != null) btnDeviceCheck.onClick.AddListener(OpenDeviceCheck);
            if (btnControlSettings != null) btnControlSettings.onClick.AddListener(OpenControlSettings);
            if (btnUserGuide != null) btnUserGuide.onClick.AddListener(OpenUserGuide);
            if (btnCredits != null) btnCredits.onClick.AddListener(OpenCredits);
            if (btnEnterVR != null) btnEnterVR.onClick.AddListener(RequestEnterVR);

            if (btnViewerSetupBack != null) btnViewerSetupBack.onClick.AddListener(ReturnToHome);
            if (btnDeviceCheckBack != null) btnDeviceCheckBack.onClick.AddListener(ReturnToHome);
            if (btnControlSettingsBack != null) btnControlSettingsBack.onClick.AddListener(ReturnToHome);
            if (btnUserGuideBack != null) btnUserGuideBack.onClick.AddListener(ReturnToHome);
            if (btnEnterVRNoticeBack != null) btnEnterVRNoticeBack.onClick.AddListener(ReturnToHome);
            if (btnCreditsBack != null) btnCreditsBack.onClick.AddListener(ReturnToHome);
            if (btnLicOverview != null) btnLicOverview.onClick.AddListener(OnShowOverviewClicked);
            if (btnLicCCBY4 != null) btnLicCCBY4.onClick.AddListener(OnShowCCBY4Clicked);
            if (btnLicCCBY3 != null) btnLicCCBY3.onClick.AddListener(OnShowCCBY3Clicked);
            if (btnLicInterOFL != null) btnLicInterOFL.onClick.AddListener(OnShowInterOFLClicked);
            if (btnLicLiberationOFL != null) btnLicLiberationOFL.onClick.AddListener(OnShowLiberationOFLClicked);
            if (btnLicNasaNotice != null) btnLicNasaNotice.onClick.AddListener(OnShowNasaNoticeClicked);
            if (btnLicCC0 != null) btnLicCC0.onClick.AddListener(OnShowCC0Clicked);
            if (btnCreditsScrollUp != null) btnCreditsScrollUp.onClick.AddListener(OnScrollCreditsUpClicked);
            if (btnCreditsScrollDown != null) btnCreditsScrollDown.onClick.AddListener(OnScrollCreditsDownClicked);

            if (viewerSetupController != null)
            {
                viewerSetupController.OnPolicySaved += HandleViewerPolicySaved;
            }

            SubscribeToVREntryHandler();

            if (uiInputModule != null && uiInputModule.cancel != null && uiInputModule.cancel.action != null)
            {
                _subscribedCancelAction = uiInputModule.cancel.action;
                _subscribedCancelAction.performed += HandleCancelPerformed;
            }

            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
            {
                return;
            }

            if (btnViewerSetup != null) btnViewerSetup.onClick.RemoveListener(OpenViewerSetup);
            if (btnDeviceCheck != null) btnDeviceCheck.onClick.RemoveListener(OpenDeviceCheck);
            if (btnControlSettings != null) btnControlSettings.onClick.RemoveListener(OpenControlSettings);
            if (btnUserGuide != null) btnUserGuide.onClick.RemoveListener(OpenUserGuide);
            if (btnCredits != null) btnCredits.onClick.RemoveListener(OpenCredits);
            if (btnEnterVR != null) btnEnterVR.onClick.RemoveListener(RequestEnterVR);

            if (btnViewerSetupBack != null) btnViewerSetupBack.onClick.RemoveListener(ReturnToHome);
            if (btnDeviceCheckBack != null) btnDeviceCheckBack.onClick.RemoveListener(ReturnToHome);
            if (btnControlSettingsBack != null) btnControlSettingsBack.onClick.RemoveListener(ReturnToHome);
            if (btnUserGuideBack != null) btnUserGuideBack.onClick.RemoveListener(ReturnToHome);
            if (btnEnterVRNoticeBack != null) btnEnterVRNoticeBack.onClick.RemoveListener(ReturnToHome);
            if (btnCreditsBack != null) btnCreditsBack.onClick.RemoveListener(ReturnToHome);
            if (btnLicOverview != null) btnLicOverview.onClick.RemoveListener(OnShowOverviewClicked);
            if (btnLicCCBY4 != null) btnLicCCBY4.onClick.RemoveListener(OnShowCCBY4Clicked);
            if (btnLicCCBY3 != null) btnLicCCBY3.onClick.RemoveListener(OnShowCCBY3Clicked);
            if (btnLicInterOFL != null) btnLicInterOFL.onClick.RemoveListener(OnShowInterOFLClicked);
            if (btnLicLiberationOFL != null) btnLicLiberationOFL.onClick.RemoveListener(OnShowLiberationOFLClicked);
            if (btnLicNasaNotice != null) btnLicNasaNotice.onClick.RemoveListener(OnShowNasaNoticeClicked);
            if (btnLicCC0 != null) btnLicCC0.onClick.RemoveListener(OnShowCC0Clicked);
            if (btnCreditsScrollUp != null) btnCreditsScrollUp.onClick.RemoveListener(OnScrollCreditsUpClicked);
            if (btnCreditsScrollDown != null) btnCreditsScrollDown.onClick.RemoveListener(OnScrollCreditsDownClicked);

            if (viewerSetupController != null)
            {
                viewerSetupController.OnPolicySaved -= HandleViewerPolicySaved;
            }

            UnsubscribeFromVREntryHandler();

            if (_subscribedCancelAction != null)
            {
                _subscribedCancelAction.performed -= HandleCancelPerformed;
                _subscribedCancelAction = null;
            }

            _isSubscribed = false;
        }

        private void SubscribeToVREntryHandler()
        {
            IOrbitalPreFlightVREntryHandler handler = ResolveVREntryHandler();
            if (handler == null || ReferenceEquals(_subscribedVREntryHandler, handler))
            {
                return;
            }

            UnsubscribeFromVREntryHandler();
            _subscribedVREntryHandler = handler;
            _subscribedVREntryHandler.OnVREntryStatusChanged += HandleVREntryStatusChanged;
        }

        private void UnsubscribeFromVREntryHandler()
        {
            if (_subscribedVREntryHandler != null)
            {
                _subscribedVREntryHandler.OnVREntryStatusChanged -= HandleVREntryStatusChanged;
                _subscribedVREntryHandler = null;
            }
        }

        private void HandleViewerPolicySaved(OrbitalViewerProfilePolicy savedPolicy)
        {
            RefreshHomeStatusSummary();
        }

        private void HandleCancelPerformed(InputAction.CallbackContext context)
        {
            if (!enabled || !gameObject.activeInHierarchy || IsVREntryBusy || _awaitingReturnInputRelease)
            {
                return;
            }

            if (_activePanel != OrbitalPreFlightPanel.Home)
            {
                ReturnToHome();
            }
        }

#if UNITY_EDITOR
        internal void SetHeldActivationProbeForTests(Func<bool> probe)
        {
            _heldActivationProbeForTests = probe;
        }

        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeUpdateForEditModeTests() => Update();

        internal void ConfigureForEditModeTests(
            EventSystem es,
            Button enterVrButton,
            Button viewerSetupButton = null,
            IOrbitalPreFlightVREntryHandler vrHandler = null)
        {
            Unsubscribe();
            eventSystem = es;
            uiInputModule = eventSystem != null ? eventSystem.GetComponent<InputSystemUIInputModule>() : null;
            btnEnterVR = enterVrButton;
            vrEntryButtonLabel = enterVrButton != null ? enterVrButton.GetComponentInChildren<TMP_Text>(true) : null;
            vrEntryFeedbackText = null;
            btnViewerSetup = viewerSetupButton;
            _injectedVREntryHandler = vrHandler;
            vrEntryHandler = vrHandler as MonoBehaviour;
            Subscribe();
            ShowPanelInternal(OrbitalPreFlightPanel.Home, selectDefault: false, notify: false, countTransition: false);
            SyncVREntryUIFromHandler();
        }

        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
