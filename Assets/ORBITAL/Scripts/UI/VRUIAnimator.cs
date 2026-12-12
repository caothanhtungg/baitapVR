using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Smooth holographic show/hide animator eliminating abrupt <c>SetActive(true/false)</c> popping:
    /// Show: <c>alpha 0 -> 1</c> and <c>localScale 0.92 -> 1.0</c> over <c>0.20s</c> (EaseOutCubic).
    /// Hide: immediately locks raycasts/interactability, animates <c>1 -> 0</c> and <c>1.0 -> 0.92</c> over <c>0.18s</c>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class VRUIAnimator : MonoBehaviour
    {
        [Header("Target Components")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform targetRect;

        [Header("Animation Timings")]
        [SerializeField] private float showDuration = 0.20f;
        [SerializeField] private float hideDuration = 0.18f;
        [SerializeField] private float hiddenScale = 0.92f;
        [SerializeField] private float visibleScale = 1.0f;

        [Header("Lifecycle Behavior")]
        [SerializeField] private bool deactivateOnHide = true;
        [SerializeField] private bool animateOnEnable;
        [SerializeField] private bool playPanelAudio = true;

        private readonly List<Collider> _disabledColliders = new List<Collider>(16);
        private Coroutine _transitionCoroutine;
        private VRLazyFollowPanel _lazyFollowPanel;
        private bool _isVisible;
        private bool _isAnimating;
        private bool _suppressNextEnableAnim;

        public bool IsVisible => _isVisible;
        public bool IsAnimating => _isAnimating;
        public float ShowDuration => showDuration;
        public float HideDuration => hideDuration;
        public float HiddenScale => hiddenScale;
        public float VisibleScale => visibleScale;
        public CanvasGroup CanvasGroup => canvasGroup != null ? canvasGroup : (canvasGroup = GetComponent<CanvasGroup>());
        public RectTransform TargetRect => targetRect != null ? targetRect : (targetRect = transform as RectTransform);

        private void Awake()
        {
            ResolveReferences();
            _isVisible = gameObject.activeSelf;
        }

        private void OnEnable()
        {
            ResolveReferences();
            if (_disabledColliders.Count > 0)
            {
                RestorePanelColliders();
            }

            if (_suppressNextEnableAnim)
            {
                _suppressNextEnableAnim = false;
                return;
            }

            if (animateOnEnable && Application.isPlaying)
            {
                StartShowAnimation(playAudio: playPanelAudio);
            }
        }

        private void OnDisable()
        {
            StopActiveCoroutine();
            _isAnimating = false;
        }

        private void OnDestroy()
        {
            StopActiveCoroutine();
            RestorePanelColliders();
        }

        public void Configure(
            bool animOnEnable = false,
            bool deactivateWhenHidden = true,
            float showSeconds = 0.20f,
            float hideSeconds = 0.18f,
            bool panelAudio = true)
        {
            ResolveReferences();
            animateOnEnable = animOnEnable;
            deactivateOnHide = deactivateWhenHidden;
            showDuration = Mathf.Max(0f, showSeconds);
            hideDuration = Mathf.Max(0f, hideSeconds);
            playPanelAudio = panelAudio;
        }

        public void ShowPanel()
        {
            ResolveReferences();
            _isVisible = true;
            RestorePanelColliders();

            if (!gameObject.activeSelf)
            {
                _suppressNextEnableAnim = true;
                gameObject.SetActive(true);
            }

            SnapLazyFollowBeforeShow();

            if (!Application.isPlaying || !gameObject.activeInHierarchy || showDuration <= 0.001f)
            {
                ShowPanelImmediate(playAudio: playPanelAudio);
                return;
            }

            StartShowAnimation(playAudio: playPanelAudio);
        }

        public void HidePanel()
        {
            ResolveReferences();
            _isVisible = false;
            StopActiveCoroutine();

            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
            DisablePanelColliders();

            if (playPanelAudio)
            {
                VRUIAudioFeedback.Instance?.PlayPanelHide();
            }

            if (!Application.isPlaying || !gameObject.activeInHierarchy || hideDuration <= 0.001f)
            {
                ApplyFinalHiddenState();
                return;
            }

            _transitionCoroutine = StartCoroutine(TransitionCoroutine(showing: false, hideDuration));
        }

        public void ShowPanelImmediate(bool playAudio = false)
        {
            ResolveReferences();
            StopActiveCoroutine();
            _isAnimating = false;
            _isVisible = true;
            RestorePanelColliders();

            if (!gameObject.activeSelf)
            {
                _suppressNextEnableAnim = true;
                gameObject.SetActive(true);
            }

            SnapLazyFollowBeforeShow();
            ApplyStep(showing: true, 1f);
            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }

            if (playAudio && Application.isPlaying)
            {
                VRUIAudioFeedback.Instance?.PlayPanelShow();
            }
        }

        public void HidePanelImmediate()
        {
            ResolveReferences();
            StopActiveCoroutine();
            _isAnimating = false;
            _isVisible = false;

            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
            if (Application.isPlaying || !deactivateOnHide)
            {
                DisablePanelColliders();
            }

            ApplyFinalHiddenState();
        }

        public void ApplyStep(bool showing, float normalizedT)
        {
            ResolveReferences();
            float t = Mathf.Clamp01(normalizedT);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            float fromAlpha = showing ? 0f : 1f;
            float toAlpha = showing ? 1f : 0f;
            float fromScale = showing ? hiddenScale : visibleScale;
            float toScale = showing ? visibleScale : hiddenScale;

            if (canvasGroup != null)
            {
                canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);
            }

            if (targetRect != null)
            {
                float s = Mathf.Lerp(fromScale, toScale, eased);
                targetRect.localScale = new Vector3(s, s, s);
            }
        }

        private void StartShowAnimation(bool playAudio)
        {
            StopActiveCoroutine();
            _isVisible = true;
            ApplyStep(showing: true, 0f);

            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            if (playAudio)
            {
                VRUIAudioFeedback.Instance?.PlayPanelShow();
            }

            _transitionCoroutine = StartCoroutine(TransitionCoroutine(showing: true, showDuration));
        }

        private IEnumerator TransitionCoroutine(bool showing, float duration)
        {
            _isAnimating = true;
            float elapsed = 0f;
            float safeDuration = Mathf.Max(0.01f, duration);
            bool enabledInteractionAfterStart = false;

            ApplyStep(showing, 0f);
            while (elapsed < safeDuration)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                float norm = elapsed / safeDuration;
                ApplyStep(showing, norm);

                if (showing && !enabledInteractionAfterStart && elapsed > 0f && canvasGroup != null)
                {
                    canvasGroup.interactable = true;
                    canvasGroup.blocksRaycasts = true;
                    enabledInteractionAfterStart = true;
                }
            }

            _isAnimating = false;
            _transitionCoroutine = null;

            if (showing)
            {
                ApplyStep(showing: true, 1f);
                if (canvasGroup != null)
                {
                    canvasGroup.interactable = true;
                    canvasGroup.blocksRaycasts = true;
                }
            }
            else
            {
                ApplyFinalHiddenState();
            }
        }

        private void ApplyFinalHiddenState()
        {
            ApplyStep(showing: false, 1f);
            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
            if (Application.isPlaying || !deactivateOnHide)
            {
                DisablePanelColliders();
            }

            if (deactivateOnHide && gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void SnapLazyFollowBeforeShow()
        {
            if (_lazyFollowPanel == null)
            {
                _lazyFollowPanel = GetComponentInParent<VRLazyFollowPanel>();
            }

            if (_lazyFollowPanel != null && (_lazyFollowPanel.EnableLazyFollow || _lazyFollowPanel.EnableBillboarding))
            {
                _lazyFollowPanel.SnapToViewImmediate();
            }
        }

        private void DisablePanelColliders()
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col != null && col.enabled)
                {
                    col.enabled = false;
                    _disabledColliders.Add(col);
                }
            }
        }

        private void RestorePanelColliders()
        {
            for (int i = 0; i < _disabledColliders.Count; i++)
            {
                Collider col = _disabledColliders[i];
                if (col != null)
                {
                    col.enabled = true;
                }
            }
            _disabledColliders.Clear();
        }

        private void StopActiveCoroutine()
        {
            if (_transitionCoroutine != null)
            {
                StopCoroutine(_transitionCoroutine);
                _transitionCoroutine = null;
            }
        }

        private void ResolveReferences()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }
            if (targetRect == null)
            {
                targetRect = transform as RectTransform;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
#endif
    }
}
