using System;
using ORBITAL.Preferences;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Controls the 2D Pre-flight Viewer Setup panel (<c>THIẾT LẬP KÍNH VR</c>).
    /// Manages staging of the user's selected viewer policy, explicit save persistence via
    /// <see cref="OrbitalViewerProfilePreferenceStore"/>, and safe discard on Back/Cancel.
    ///
    /// Strict isolation rules:
    /// - Never calls any Google Cardboard API or Unity XR Management API.
    /// - Never initializes XR or writes Cardboard device parameter files.
    /// - Never claims that a saved viewer parameter file exists on device storage.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalViewerSetupPanelController : MonoBehaviour
    {
        private static readonly Color OptionNormalBg = new Color(0.118f, 0.165f, 0.275f, 1f);
        private static readonly Color OptionSelectedBg = new Color(0.110f, 0.282f, 0.420f, 1f);
        private static readonly Color OptionHighlightBg = new Color(0.180f, 0.265f, 0.435f, 1f);
        private static readonly Color OptionSelectedHighlightBg = new Color(0.145f, 0.365f, 0.540f, 1f);

        [Header("Option Buttons")]
        [SerializeField] private Button btnUseSavedProfile;
        [SerializeField] private Button btnGenericCardboard;
        [SerializeField] private Button btnScanQrOnVrEntry;

        [Header("Selected Indicators")]
        [SerializeField] private GameObject badgeUseSavedProfile;
        [SerializeField] private GameObject badgeGenericCardboard;
        [SerializeField] private GameObject badgeScanQrOnVrEntry;

        [Header("Action Controls & Status")]
        [SerializeField] private Button btnSaveSelection;
        [SerializeField] private Button btnBack;
        [SerializeField] private TMP_Text statusFeedbackText;

        private OrbitalViewerProfilePreferenceStore _store;
        private OrbitalViewerProfilePolicy _savedPolicy = OrbitalViewerProfilePreferenceStore.DefaultPolicy;
        private OrbitalViewerProfilePolicy _stagedPolicy = OrbitalViewerProfilePreferenceStore.DefaultPolicy;
        private bool _isSubscribed;

        public OrbitalViewerProfilePolicy SavedPolicy => _savedPolicy;
        public OrbitalViewerProfilePolicy StagedPolicy => _stagedPolicy;
        public bool HasUnsavedChanges => _stagedPolicy != _savedPolicy;
        public int SelectionClickCount { get; private set; }
        public int SaveClickCount { get; private set; }

        public event Action<OrbitalViewerProfilePolicy> OnPolicySaved;

        private OrbitalViewerProfilePreferenceStore Store =>
            _store ?? (_store = new OrbitalViewerProfilePreferenceStore());

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnPolicySaved = null;
        }

        /// <summary>
        /// Injects a custom preference store (e.g., in-memory fake for isolated EditMode tests).
        /// </summary>
        public void SetPreferenceStore(OrbitalViewerProfilePreferenceStore store)
        {
            _store = store ?? new OrbitalViewerProfilePreferenceStore();
            RefreshFromSavedPreference();
        }

        /// <summary>
        /// Reloads persisted preference into both saved and staged state and refreshes visual selection.
        /// Returns the option button corresponding to the currently saved choice for focus restoration.
        /// </summary>
        public Button RefreshFromSavedPreference()
        {
            _savedPolicy = Store.GetPolicy();
            _stagedPolicy = _savedPolicy;
            ApplyVisualState(justSaved: false);
            return GetButtonForPolicy(_stagedPolicy);
        }

        /// <summary>
        /// Discards any unsaved staged choice without touching persisted PlayerPrefs.
        /// </summary>
        public void DiscardUnsavedSelection()
        {
            _stagedPolicy = _savedPolicy;
            ApplyVisualState(justSaved: false);
        }

        public void SelectUseSavedProfile() => StagePolicy(OrbitalViewerProfilePolicy.UseSavedProfile);
        public void SelectGenericCardboard() => StagePolicy(OrbitalViewerProfilePolicy.GenericCardboard);
        public void SelectScanQrOnVrEntry() => StagePolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);

        public void SaveSelection()
        {
            _savedPolicy = Store.SetPolicy(_stagedPolicy);
            _stagedPolicy = _savedPolicy;
            SaveClickCount++;
            ApplyVisualState(justSaved: true);
            OnPolicySaved?.Invoke(_savedPolicy);
        }

        public Button GetButtonForPolicy(OrbitalViewerProfilePolicy policy)
        {
            switch (policy)
            {
                case OrbitalViewerProfilePolicy.GenericCardboard:
                    return btnGenericCardboard;
                case OrbitalViewerProfilePolicy.ScanQrOnVrEntry:
                    return btnScanQrOnVrEntry;
                case OrbitalViewerProfilePolicy.UseSavedProfile:
                default:
                    return btnUseSavedProfile;
            }
        }

        private void StagePolicy(OrbitalViewerProfilePolicy policy)
        {
            _stagedPolicy = policy;
            SelectionClickCount++;
            ApplyVisualState(justSaved: false);
        }

        private void ApplyVisualState(bool justSaved)
        {
            UpdateOptionVisual(btnUseSavedProfile, badgeUseSavedProfile,
                _stagedPolicy == OrbitalViewerProfilePolicy.UseSavedProfile);
            UpdateOptionVisual(btnGenericCardboard, badgeGenericCardboard,
                _stagedPolicy == OrbitalViewerProfilePolicy.GenericCardboard);
            UpdateOptionVisual(btnScanQrOnVrEntry, badgeScanQrOnVrEntry,
                _stagedPolicy == OrbitalViewerProfilePolicy.ScanQrOnVrEntry);

            if (statusFeedbackText != null)
            {
                string stagedLabel = OrbitalViewerProfilePreferenceStore.GetVietnameseDisplayName(_stagedPolicy);
                bool isOneTimeQr = _stagedPolicy == OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
                if (justSaved)
                {
                    statusFeedbackText.text = isOneTimeQr
                        ? "Đã lưu yêu cầu quét QR cho lần vào VR tiếp theo (sau đó sẽ tự dùng cấu hình đã lưu)."
                        : $"Đã lưu lựa chọn: {stagedLabel}";
                }
                else if (HasUnsavedChanges)
                {
                    statusFeedbackText.text = isOneTimeQr
                        ? "Đang chọn: Quét QR một lần ở lần vào VR tiếp theo (nhấn LƯU LỰA CHỌN để lưu)"
                        : $"Đang chọn: {stagedLabel} (nhấn LƯU LỰA CHỌN để lưu)";
                }
                else
                {
                    statusFeedbackText.text = isOneTimeQr
                        ? "Lựa chọn đã lưu: Sẽ quét QR một lần ở lần vào VR tiếp theo."
                        : $"Lựa chọn đã lưu: {stagedLabel}";
                }
            }
        }

        private static void UpdateOptionVisual(Button button, GameObject selectedBadge, bool isSelected)
        {
            if (selectedBadge != null && selectedBadge.activeSelf != isSelected)
            {
                selectedBadge.SetActive(isSelected);
            }

            if (button != null)
            {
                ColorBlock cb = button.colors;
                cb.normalColor = isSelected ? OptionSelectedBg : OptionNormalBg;
                cb.highlightedColor = isSelected ? OptionSelectedHighlightBg : OptionHighlightBg;
                cb.selectedColor = isSelected ? OptionSelectedHighlightBg : OptionHighlightBg;
                cb.pressedColor = (isSelected ? OptionSelectedBg : OptionNormalBg) * 0.85f;
                cb.colorMultiplier = 1f;
                button.colors = cb;

                if (button.targetGraphic != null)
                {
                    bool isFocused = EventSystem.current != null &&
                                     EventSystem.current.currentSelectedGameObject == button.gameObject;
                    Color targetColor = isFocused ? cb.selectedColor : cb.normalColor;
                    button.targetGraphic.CrossFadeColor(targetColor, 0f, true, true);
                }
            }
        }

        private void Subscribe()
        {
            if (_isSubscribed)
            {
                return;
            }

            if (btnUseSavedProfile != null) btnUseSavedProfile.onClick.AddListener(SelectUseSavedProfile);
            if (btnGenericCardboard != null) btnGenericCardboard.onClick.AddListener(SelectGenericCardboard);
            if (btnScanQrOnVrEntry != null) btnScanQrOnVrEntry.onClick.AddListener(SelectScanQrOnVrEntry);
            if (btnSaveSelection != null) btnSaveSelection.onClick.AddListener(SaveSelection);

            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
            {
                return;
            }

            if (btnUseSavedProfile != null) btnUseSavedProfile.onClick.RemoveListener(SelectUseSavedProfile);
            if (btnGenericCardboard != null) btnGenericCardboard.onClick.RemoveListener(SelectGenericCardboard);
            if (btnScanQrOnVrEntry != null) btnScanQrOnVrEntry.onClick.RemoveListener(SelectScanQrOnVrEntry);
            if (btnSaveSelection != null) btnSaveSelection.onClick.RemoveListener(SaveSelection);

            _isSubscribed = false;
        }

#if UNITY_EDITOR
        internal void ConfigureForEditModeTests(
            Button savedBtn, GameObject savedBadge,
            Button genericBtn, GameObject genericBadge,
            Button qrBtn, GameObject qrBadge,
            Button saveBtn, Button backBtn,
            OrbitalViewerProfilePreferenceStore store)
        {
            Unsubscribe();
            btnUseSavedProfile = savedBtn;
            badgeUseSavedProfile = savedBadge;
            btnGenericCardboard = genericBtn;
            badgeGenericCardboard = genericBadge;
            btnScanQrOnVrEntry = qrBtn;
            badgeScanQrOnVrEntry = qrBadge;
            btnSaveSelection = saveBtn;
            btnBack = backBtn;
            _store = store;
            Subscribe();
            RefreshFromSavedPreference();
        }
#endif
    }
}
