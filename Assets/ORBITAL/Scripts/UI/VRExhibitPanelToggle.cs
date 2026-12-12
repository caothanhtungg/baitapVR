using System;
using System.Collections;
using System.Collections.Generic;
using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Controls Museum Sightseeing Mode (Show/Hide UI) on the World-Space exhibit placard:
    /// smoothly collapses <see cref="fullExhibitPanel"/> (<c>ẨN BẢNG</c>) over 0.2s while locking out
    /// hidden Gaze colliders and revealing a compact floating <see cref="collapsedShowButton"/>
    /// (<c>HIỆN BẢNG</c>), leaving the Subtitle Bar and Lower Navigation Dock unaffected.
    /// Expanding (<c>HIỆN BẢNG</c>) snaps cleanly to the user's comfortable offset via
    /// <see cref="VRLazyFollowPanel"/> before animating back in, playing Sci-Fi UI toggle SFX.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRExhibitPanelToggle : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private CanvasGroup fullExhibitPanel;
        [SerializeField] private RectTransform fullExhibitRect;
        [SerializeField] private CanvasGroup collapsedShowButton;
        [SerializeField] private RectTransform collapsedShowRect;
        [SerializeField] private OrbitalGazeActionButton hideGazeButton;
        [SerializeField] private OrbitalGazeActionButton showGazeButton;
        [SerializeField] private Button optionalHideButton;
        [SerializeField] private Button optionalShowButton;

        [Header("Lazy Follow Integration")]
        [SerializeField] private VRLazyFollowPanel lazyFollowPanel;

        [Header("Transition Animation")]
        [SerializeField] private float transitionDuration = 0.2f;
        [SerializeField] private float fullExpandedScale = 1.0f;
        [SerializeField] private float fullCollapsedScale = 0.92f;
        [SerializeField] private float collapsedButtonHiddenScale = 0.9f;
        [SerializeField] private float collapsedButtonVisibleScale = 1.0f;

        [Header("Sci-Fi Audio Feedback")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip collapseSound;
        [SerializeField] private AudioClip expandSound;
        [SerializeField] [Range(0f, 1f)] private float sfxVolume = 0.65f;

        private readonly List<Collider> _disabledFullPanelColliders = new List<Collider>(16);
        private Coroutine _transitionCoroutine;
        private OrbitalGazeActionButton _subscribedHideGaze;
        private OrbitalGazeActionButton _subscribedShowGaze;
        private Button _subscribedOptionalHide;
        private Button _subscribedOptionalShow;
        private bool _hasInitialized;
        private bool _isCollapsed;
        private bool _isTransitioning;

        public bool IsCollapsed => _isCollapsed;
        public bool IsTransitioning => _isTransitioning;
        public float TransitionDuration => transitionDuration;

        public CanvasGroup FullExhibitPanel => fullExhibitPanel;
        public RectTransform FullExhibitRect => fullExhibitRect;
        public CanvasGroup CollapsedShowButton => collapsedShowButton;
        public RectTransform CollapsedShowRect => collapsedShowRect;
        public OrbitalGazeActionButton HideGazeButton => hideGazeButton;
        public OrbitalGazeActionButton ShowGazeButton => showGazeButton;
        public AudioSource AudioSource => audioSource;
        public AudioClip CollapseSound => collapseSound;
        public AudioClip ExpandSound => expandSound;

        public event Action<bool> OnCollapsedStateChanged;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            StopActiveTransition();
            if (_isCollapsed)
            {
                SetCollapsedImmediate(false, playAudio: false);
            }
            else
            {
                RestoreFullPanelColliders();
            }
        }

        private void OnDestroy()
        {
            Unsubscribe();
            StopActiveTransition();
            RestoreFullPanelColliders();
            OnCollapsedStateChanged = null;
        }

        public void Configure(
            CanvasGroup fullPanel,
            RectTransform fullRect,
            CanvasGroup collapsedBtn,
            RectTransform collapsedRect,
            OrbitalGazeActionButton hideBtn,
            OrbitalGazeActionButton showBtn,
            VRLazyFollowPanel lazyFollow = null,
            AudioSource sfxSource = null,
            AudioClip hideClip = null,
            AudioClip showClip = null,
            float duration = 0.2f)
        {
            Unsubscribe();

            fullExhibitPanel = fullPanel;
            fullExhibitRect = fullRect != null
                ? fullRect
                : (fullPanel != null ? fullPanel.transform as RectTransform : null);
            collapsedShowButton = collapsedBtn;
            collapsedShowRect = collapsedRect != null
                ? collapsedRect
                : (collapsedBtn != null ? collapsedBtn.transform as RectTransform : null);
            hideGazeButton = hideBtn;
            showGazeButton = showBtn;

            if (lazyFollow != null)
            {
                lazyFollowPanel = lazyFollow;
            }
            if (sfxSource != null)
            {
                audioSource = sfxSource;
            }
            if (hideClip != null)
            {
                collapseSound = hideClip;
            }
            if (showClip != null)
            {
                expandSound = showClip;
            }

            transitionDuration = Mathf.Max(0f, duration);
            _hasInitialized = true;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void HidePanel()
        {
            EnsureInitialized();
            if (_isCollapsed && !_isTransitioning)
            {
                return;
            }

            StopActiveTransition();
            _isCollapsed = true;
            PlayToggleSfx(collapseSound);

            LockFullPanelInteraction(true);
            SetCollapsedButtonInteraction(false);

            if (!isActiveAndEnabled || transitionDuration <= 0.001f)
            {
                ApplyFinalCollapsedVisuals();
                OnCollapsedStateChanged?.Invoke(true);
                return;
            }

            _transitionCoroutine = StartCoroutine(TransitionCoroutine(collapsing: true));
            OnCollapsedStateChanged?.Invoke(true);
        }

        public void ShowPanel()
        {
            EnsureInitialized();
            if (!_isCollapsed && !_isTransitioning)
            {
                return;
            }

            StopActiveTransition();
            _isCollapsed = false;
            PlayToggleSfx(expandSound);

            SetCollapsedButtonInteraction(false);
            if (fullExhibitPanel != null && !fullExhibitPanel.gameObject.activeSelf)
            {
                fullExhibitPanel.gameObject.SetActive(true);
            }
            if (lazyFollowPanel != null && (lazyFollowPanel.EnableLazyFollow || lazyFollowPanel.EnableBillboarding))
            {
                lazyFollowPanel.SnapToViewImmediate();
            }

            if (!isActiveAndEnabled || transitionDuration <= 0.001f)
            {
                ApplyFinalExpandedVisuals();
                OnCollapsedStateChanged?.Invoke(false);
                return;
            }

            _transitionCoroutine = StartCoroutine(TransitionCoroutine(collapsing: false));
            OnCollapsedStateChanged?.Invoke(false);
        }

        public void Toggle()
        {
            if (_isCollapsed)
            {
                ShowPanel();
            }
            else
            {
                HidePanel();
            }
        }

        public void SetCollapsedImmediate(bool collapsed, bool playAudio = false)
        {
            EnsureInitialized();
            StopActiveTransition();
            _isCollapsed = collapsed;

            if (playAudio)
            {
                PlayToggleSfx(collapsed ? collapseSound : expandSound);
            }

            if (collapsed)
            {
                LockFullPanelInteraction(true);
                ApplyFinalCollapsedVisuals();
            }
            else
            {
                if (fullExhibitPanel != null && !fullExhibitPanel.gameObject.activeSelf)
                {
                    fullExhibitPanel.gameObject.SetActive(true);
                }
                if (lazyFollowPanel != null)
                {
                    lazyFollowPanel.SyncToCurrentPose();
                }
                ApplyFinalExpandedVisuals();
            }
        }

        public void ApplyTransitionStep(bool collapsing, float normalizedT)
        {
            ResolveFallbackRects();
            float t = Mathf.Clamp01(normalizedT);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            if (collapsing)
            {
                if (fullExhibitPanel != null)
                {
                    fullExhibitPanel.alpha = Mathf.Lerp(1f, 0f, eased);
                }
                if (fullExhibitRect != null)
                {
                    fullExhibitRect.localScale = Vector3.one * Mathf.Lerp(fullExpandedScale, fullCollapsedScale, eased);
                }
                if (collapsedShowButton != null)
                {
                    collapsedShowButton.alpha = Mathf.Lerp(0f, 1f, eased);
                }
                if (collapsedShowRect != null)
                {
                    collapsedShowRect.localScale = Vector3.one * Mathf.Lerp(collapsedButtonHiddenScale, collapsedButtonVisibleScale, eased);
                }
            }
            else
            {
                if (fullExhibitPanel != null)
                {
                    fullExhibitPanel.alpha = Mathf.Lerp(0f, 1f, eased);
                }
                if (fullExhibitRect != null)
                {
                    fullExhibitRect.localScale = Vector3.one * Mathf.Lerp(fullCollapsedScale, fullExpandedScale, eased);
                }
                if (collapsedShowButton != null)
                {
                    collapsedShowButton.alpha = Mathf.Lerp(1f, 0f, eased);
                }
                if (collapsedShowRect != null)
                {
                    collapsedShowRect.localScale = Vector3.one * Mathf.Lerp(collapsedButtonVisibleScale, collapsedButtonHiddenScale, eased);
                }
            }
        }

        private IEnumerator TransitionCoroutine(bool collapsing)
        {
            _isTransitioning = true;
            float elapsed = 0f;
            float duration = Mathf.Max(0.01f, transitionDuration);

            ApplyTransitionStep(collapsing, 0f);
            while (elapsed < duration)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                ApplyTransitionStep(collapsing, elapsed / duration);
            }

            if (collapsing)
            {
                ApplyFinalCollapsedVisuals();
            }
            else
            {
                ApplyFinalExpandedVisuals();
            }

            _isTransitioning = false;
            _transitionCoroutine = null;
        }

        private void ApplyFinalCollapsedVisuals()
        {
            LockFullPanelInteraction(true);

            bool backfaceHidden = lazyFollowPanel != null && lazyFollowPanel.IsBackfaceHidden;
            SetCollapsedButtonInteraction(!backfaceHidden);
            ApplyTransitionStep(collapsing: true, 1f);

            if (fullExhibitPanel != null && fullExhibitPanel.gameObject != gameObject && fullExhibitPanel.gameObject.activeSelf)
            {
                fullExhibitPanel.gameObject.SetActive(false);
            }
        }

        private void ApplyFinalExpandedVisuals()
        {
            if (fullExhibitPanel != null && !fullExhibitPanel.gameObject.activeSelf)
            {
                fullExhibitPanel.gameObject.SetActive(true);
            }

            SetCollapsedButtonInteraction(false);

            bool backfaceHidden = lazyFollowPanel != null && lazyFollowPanel.IsBackfaceHidden;
            LockFullPanelInteraction(backfaceHidden);
            ApplyTransitionStep(collapsing: false, 1f);
        }

        private void LockFullPanelInteraction(bool locked)
        {
            if (fullExhibitPanel != null)
            {
                fullExhibitPanel.interactable = !locked;
                fullExhibitPanel.blocksRaycasts = !locked;
            }

            if (locked)
            {
                DisableFullPanelColliders();
            }
            else
            {
                RestoreFullPanelColliders();
            }
        }

        private void DisableFullPanelColliders()
        {
            Transform root = fullExhibitRect != null
                ? fullExhibitRect
                : (fullExhibitPanel != null ? fullExhibitPanel.transform : null);
            if (root == null)
            {
                return;
            }

            Collider[] colliders = root.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col != null && col.enabled)
                {
                    col.enabled = false;
                    _disabledFullPanelColliders.Add(col);
                }
            }
        }

        private void RestoreFullPanelColliders()
        {
            for (int i = 0; i < _disabledFullPanelColliders.Count; i++)
            {
                Collider col = _disabledFullPanelColliders[i];
                if (col != null)
                {
                    col.enabled = true;
                }
            }
            _disabledFullPanelColliders.Clear();
        }

        private void SetCollapsedButtonInteraction(bool interactive)
        {
            if (collapsedShowButton != null)
            {
                collapsedShowButton.interactable = interactive;
                collapsedShowButton.blocksRaycasts = interactive;
            }

            if (showGazeButton != null)
            {
                showGazeButton.SetInteractable(interactive);
                if (interactive)
                {
                    showGazeButton.SetSelected(false);
                }
            }

            Transform root = collapsedShowRect != null
                ? collapsedShowRect
                : (collapsedShowButton != null ? collapsedShowButton.transform : null);
            if (root != null)
            {
                Collider[] colliders = root.GetComponentsInChildren<Collider>(includeInactive: true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i] != null)
                    {
                        colliders[i].enabled = interactive;
                    }
                }
            }
        }

        private void PlayToggleSfx(AudioClip clip)
        {
            if (audioSource != null && clip != null && audioSource.enabled && audioSource.isActiveAndEnabled)
            {
                audioSource.PlayOneShot(clip, sfxVolume);
            }
        }

        private void EnsureInitialized()
        {
            ResolveFallbackRects();
            if (lazyFollowPanel == null)
            {
                lazyFollowPanel = GetComponentInParent<VRLazyFollowPanel>();
            }
            if (!_hasInitialized)
            {
                _hasInitialized = true;
                SetCollapsedImmediate(false, playAudio: false);
            }
        }

        private void ResolveFallbackRects()
        {
            if (fullExhibitRect == null && fullExhibitPanel != null)
            {
                fullExhibitRect = fullExhibitPanel.transform as RectTransform;
            }
            if (collapsedShowRect == null && collapsedShowButton != null)
            {
                collapsedShowRect = collapsedShowButton.transform as RectTransform;
            }
        }

        private void StopActiveTransition()
        {
            if (_transitionCoroutine != null)
            {
                StopCoroutine(_transitionCoroutine);
                _transitionCoroutine = null;
            }
            _isTransitioning = false;
        }

        private void Subscribe()
        {
            if (hideGazeButton != null && !ReferenceEquals(_subscribedHideGaze, hideGazeButton))
            {
                UnsubscribeHideGaze();
                hideGazeButton.OnActivated += HidePanel;
                _subscribedHideGaze = hideGazeButton;
            }
            else if (hideGazeButton == null && optionalHideButton != null &&
                     !ReferenceEquals(_subscribedOptionalHide, optionalHideButton))
            {
                UnsubscribeOptionalHide();
                optionalHideButton.onClick.AddListener(HidePanel);
                _subscribedOptionalHide = optionalHideButton;
            }

            if (showGazeButton != null && !ReferenceEquals(_subscribedShowGaze, showGazeButton))
            {
                UnsubscribeShowGaze();
                showGazeButton.OnActivated += ShowPanel;
                _subscribedShowGaze = showGazeButton;
            }
            else if (showGazeButton == null && optionalShowButton != null &&
                     !ReferenceEquals(_subscribedOptionalShow, optionalShowButton))
            {
                UnsubscribeOptionalShow();
                optionalShowButton.onClick.AddListener(ShowPanel);
                _subscribedOptionalShow = optionalShowButton;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeHideGaze();
            UnsubscribeShowGaze();
            UnsubscribeOptionalHide();
            UnsubscribeOptionalShow();
        }

        private void UnsubscribeHideGaze()
        {
            if (_subscribedHideGaze != null)
            {
                _subscribedHideGaze.OnActivated -= HidePanel;
                _subscribedHideGaze = null;
            }
        }

        private void UnsubscribeShowGaze()
        {
            if (_subscribedShowGaze != null)
            {
                _subscribedShowGaze.OnActivated -= ShowPanel;
                _subscribedShowGaze = null;
            }
        }

        private void UnsubscribeOptionalHide()
        {
            if (_subscribedOptionalHide != null)
            {
                _subscribedOptionalHide.onClick.RemoveListener(HidePanel);
                _subscribedOptionalHide = null;
            }
        }

        private void UnsubscribeOptionalShow()
        {
            if (_subscribedOptionalShow != null)
            {
                _subscribedOptionalShow.onClick.RemoveListener(ShowPanel);
                _subscribedOptionalShow = null;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
#endif
    }
}
