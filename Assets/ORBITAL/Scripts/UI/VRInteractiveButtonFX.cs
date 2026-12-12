using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Tactile VR hover/click micro-animation &amp; audio feedback component:
    /// - Hover Enter: scales smoothly to <c>1.05x</c> over <c>0.12s</c>, brightens border to <c>#38BDF8</c>, plays hover tick (<c>0.35</c>).
    /// - Hover Exit: smoothly restores scale <c>1.0x</c> and default border opacity over <c>0.12s</c>.
    /// - Click / Gaze Complete: punches scale (<c>1.05x -> 0.97x -> 1.0x</c>), fires expanding cyan radial ripple (<c>0.6 -> 0</c> over <c>0.25s</c>), plays confirm chime (<c>0.50</c>).
    /// Zero-coroutine / zero-GC frame updates safe for 60 FPS Android VR.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRInteractiveButtonFX : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerClickHandler,
        ISelectHandler,
        IDeselectHandler,
        ISubmitHandler
    {
        [Header("Target References")]
        [SerializeField] private RectTransform targetRect;
        [SerializeField] private Outline borderOutline;
        [SerializeField] private Image rippleImage;
        [SerializeField] private OrbitalGazeActionButton gazeButton;
        [SerializeField] private Button pointerButton;
        [SerializeField] private VRUIAudioFeedback audioFeedback;

        [Header("Hover & Click Motion")]
        [SerializeField] private float hoverScale = 1.05f;
        [SerializeField] private float hoverDuration = 0.12f;
        [SerializeField] private float clickPunchMinScale = 0.97f;
        [SerializeField] private float clickPunchDuration = 0.18f;

        [Header("Radial Ripple & Border Glow")]
        [SerializeField] private float rippleDuration = 0.25f;
        [SerializeField] private float rippleStartAlpha = 0.60f;
        [SerializeField] private float rippleStartScale = 0.20f;
        [SerializeField] private float rippleEndScale = 1.60f;
        [SerializeField] private Color hoverBorderColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 1f);
        [SerializeField] private Color rippleColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.6f);

        private Vector3 _baseScale = Vector3.one;
        private Color _defaultBorderColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.25f);
        private bool _hasCapturedDefaults;

        private bool _isHovered;
        private float _hoverBlend;
        private bool _isPunchActive;
        private float _punchElapsed;
        private bool _isRippleActive;
        private float _rippleElapsed;
        private int _lastTriggerFrame = -1;
        private float _lastTriggerTime = -10f;

        private OrbitalGazeActionButton _subscribedGaze;
        private Button _subscribedPointerButton;

        public bool IsHovered => _isHovered;
        public bool IsRippleActive => _isRippleActive;
        public float CurrentScaleMultiplier { get; private set; } = 1f;
        public Color CurrentBorderColor => borderOutline != null ? borderOutline.effectColor : _defaultBorderColor;
        public float CurrentRippleAlpha => rippleImage != null ? rippleImage.color.a : 0f;
        public Image RippleImage => rippleImage;

        private void Awake()
        {
            ResolveAndCaptureDefaults();
            ResetVisualStateImmediate();
        }

        private void OnEnable()
        {
            ResolveAndCaptureDefaults();
            Subscribe();
            ResetVisualStateImmediate();
        }

        private void OnDisable()
        {
            Unsubscribe();
            ResetVisualStateImmediate();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            if (gazeButton != null)
            {
                gazeButton.SetExternalScaleControl(false);
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (dt > 0f)
            {
                Tick(dt);
            }
        }

        public void Configure(
            RectTransform rect,
            Outline outline,
            Image ripple,
            OrbitalGazeActionButton gazeBtn = null,
            Button uguiBtn = null,
            VRUIAudioFeedback feedback = null)
        {
            Unsubscribe();
            targetRect = rect;
            borderOutline = outline;
            rippleImage = ripple;
            gazeButton = gazeBtn;
            pointerButton = uguiBtn;
            audioFeedback = feedback;

            _hasCapturedDefaults = false;
            ResolveAndCaptureDefaults();
            ResetVisualStateImmediate();
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void OnPointerEnter(PointerEventData eventData) => HandleHoverChanged(true);
        public void OnPointerExit(PointerEventData eventData) => HandleHoverChanged(false);
        public void OnSelect(BaseEventData eventData) => HandleHoverChanged(true);
        public void OnDeselect(BaseEventData eventData) => HandleHoverChanged(false);
        public void OnPointerClick(PointerEventData eventData) => TriggerClickFX();
        public void OnSubmit(BaseEventData eventData) => TriggerClickFX();

        public void HandleHoverChanged(bool hovered)
        {
            if (hovered && !IsButtonInteractable())
            {
                hovered = false;
            }

            if (_isHovered == hovered)
            {
                return;
            }

            _isHovered = hovered;
            if (hovered)
            {
                ResolveAudioFeedback()?.PlayHoverTick();
            }
        }

        public void TriggerClickFX()
        {
            if (!IsButtonInteractable())
            {
                return;
            }

            if (Application.isPlaying)
            {
                int frame = Time.frameCount;
                float now = Time.unscaledTime;
                if (_lastTriggerFrame == frame && now - _lastTriggerTime < 0.04f)
                {
                    return;
                }
                _lastTriggerFrame = frame;
                _lastTriggerTime = now;
            }

            _isPunchActive = true;
            _punchElapsed = 0f;
            _isRippleActive = true;
            _rippleElapsed = 0f;

            if (rippleImage != null)
            {
                Color c = rippleColor;
                c.a = rippleStartAlpha;
                rippleImage.color = c;
                rippleImage.rectTransform.localScale = Vector3.one * rippleStartScale;
            }

            ResolveAudioFeedback()?.PlayConfirmChime();
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            ResolveAndCaptureDefaults();

            // 1. Hover scale & border blend (0.12s smooth)
            float hoverStep = deltaTime / Mathf.Max(0.02f, hoverDuration);
            _hoverBlend = Mathf.MoveTowards(_hoverBlend, _isHovered ? 1f : 0f, hoverStep);
            float baseTargetMult = Mathf.Lerp(1f, hoverScale, _hoverBlend);

            // 2. Click punch override (1.05 -> 0.97 -> return to resting scale)
            float activeScaleMult = baseTargetMult;
            if (_isPunchActive)
            {
                _punchElapsed += deltaTime;
                float safeDur = Mathf.Max(0.04f, clickPunchDuration);
                float t = Mathf.Clamp01(_punchElapsed / safeDur);
                if (t < 0.4f)
                {
                    float p = t / 0.4f;
                    activeScaleMult = Mathf.Lerp(Mathf.Max(hoverScale, baseTargetMult), clickPunchMinScale, p);
                }
                else
                {
                    float p = (t - 0.4f) / 0.6f;
                    float eased = 1f - Mathf.Pow(1f - p, 2f);
                    activeScaleMult = Mathf.Lerp(clickPunchMinScale, baseTargetMult, eased);
                }

                if (_punchElapsed >= safeDur)
                {
                    _isPunchActive = false;
                    activeScaleMult = baseTargetMult;
                }
            }

            CurrentScaleMultiplier = activeScaleMult;
            if (targetRect != null)
            {
                targetRect.localScale = _baseScale * activeScaleMult;
            }

            if (borderOutline != null)
            {
                borderOutline.effectColor = Color.Lerp(_defaultBorderColor, hoverBorderColor, _hoverBlend);
            }

            // 3. Radial Ripple Effect (0.6 -> 0 alpha over 0.25s)
            if (_isRippleActive && rippleImage != null)
            {
                _rippleElapsed += deltaTime;
                float safeDur = Mathf.Max(0.04f, rippleDuration);
                float t = Mathf.Clamp01(_rippleElapsed / safeDur);
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                float scale = Mathf.Lerp(rippleStartScale, rippleEndScale, eased);
                rippleImage.rectTransform.localScale = Vector3.one * scale;

                Color c = rippleColor;
                c.a = Mathf.Lerp(rippleStartAlpha, 0f, eased);
                rippleImage.color = c;

                if (_rippleElapsed >= safeDur)
                {
                    _isRippleActive = false;
                    c.a = 0f;
                    rippleImage.color = c;
                    rippleImage.rectTransform.localScale = Vector3.one * rippleStartScale;
                }
            }
        }

        private bool IsButtonInteractable()
        {
            if (gazeButton != null)
            {
                return gazeButton.Interactable;
            }
            if (pointerButton != null)
            {
                return pointerButton.interactable;
            }
            return true;
        }

        private void ResolveAndCaptureDefaults()
        {
            if (targetRect == null)
            {
                targetRect = transform as RectTransform;
            }
            if (borderOutline == null)
            {
                borderOutline = GetComponent<Outline>();
            }
            if (gazeButton == null)
            {
                gazeButton = GetComponent<OrbitalGazeActionButton>();
            }
            if (pointerButton == null)
            {
                pointerButton = GetComponent<Button>();
            }

            if (gazeButton != null)
            {
                gazeButton.SetExternalScaleControl(true);
            }

            if (rippleImage != null)
            {
                rippleImage.raycastTarget = false;
            }

            if (!_hasCapturedDefaults)
            {
                _baseScale = targetRect != null ? targetRect.localScale : Vector3.one;
                if (borderOutline != null)
                {
                    _defaultBorderColor = borderOutline.effectColor;
                }
                _hasCapturedDefaults = true;
            }
        }

        private void ResetVisualStateImmediate()
        {
            _isHovered = false;
            _hoverBlend = 0f;
            _isPunchActive = false;
            _punchElapsed = 0f;
            _isRippleActive = false;
            _rippleElapsed = 0f;
            CurrentScaleMultiplier = 1f;

            if (_hasCapturedDefaults && targetRect != null)
            {
                targetRect.localScale = _baseScale;
            }
            if (_hasCapturedDefaults && borderOutline != null)
            {
                borderOutline.effectColor = _defaultBorderColor;
            }
            if (rippleImage != null)
            {
                Color c = rippleColor;
                c.a = 0f;
                rippleImage.color = c;
                rippleImage.rectTransform.localScale = Vector3.one * rippleStartScale;
            }
        }

        private VRUIAudioFeedback ResolveAudioFeedback()
        {
            if (audioFeedback == null)
            {
                audioFeedback = VRUIAudioFeedback.Instance;
            }
            return audioFeedback;
        }

        private void Subscribe()
        {
            if (gazeButton != null && !ReferenceEquals(_subscribedGaze, gazeButton))
            {
                UnsubscribeGaze();
                gazeButton.OnHoverChanged += HandleGazeHoverChanged;
                gazeButton.OnActivated += HandleGazeActivated;
                _subscribedGaze = gazeButton;
            }

            if (pointerButton != null && gazeButton == null && !ReferenceEquals(_subscribedPointerButton, pointerButton))
            {
                UnsubscribePointer();
                pointerButton.onClick.AddListener(TriggerClickFX);
                _subscribedPointerButton = pointerButton;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeGaze();
            UnsubscribePointer();
        }

        private void UnsubscribeGaze()
        {
            if (_subscribedGaze != null)
            {
                _subscribedGaze.OnHoverChanged -= HandleGazeHoverChanged;
                _subscribedGaze.OnActivated -= HandleGazeActivated;
                _subscribedGaze = null;
            }
        }

        private void UnsubscribePointer()
        {
            if (_subscribedPointerButton != null)
            {
                _subscribedPointerButton.onClick.RemoveListener(TriggerClickFX);
                _subscribedPointerButton = null;
            }
        }

        private void HandleGazeHoverChanged(bool hovered) => HandleHoverChanged(hovered);
        private void HandleGazeActivated() => TriggerClickFX();

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
#endif
    }
}
