using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Gaze
{
    /// <summary>
    /// Reusable World Space 3D Gaze / Pointer action button implementing <see cref="IOrbitalGazeInteractable"/>.
    /// Works identically with center-eye Gaze Dwell, Xbox A / Keyboard E / Space Gameplay Interact,
    /// and optional uGUI pointer clicks while deduplicating same-frame double activations.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class OrbitalGazeActionButton : MonoBehaviour, IOrbitalGazeInteractable
    {
        [Header("Visuals & Pointer Fallback")]
        [SerializeField] private Graphic backgroundGraphic;
        [SerializeField] private Button optionalPointerButton;
        [SerializeField] private TMP_Text labelText;

        [Header("State Colors")]
        [SerializeField] private Color idleColor = new Color(0.11f, 0.36f, 0.62f, 0.96f);
        [SerializeField] private Color hoverColor = new Color(0.18f, 0.56f, 0.90f, 1f);
        [SerializeField] private Color selectedColor = new Color(0.16f, 0.68f, 0.55f, 1f);
        [SerializeField] private Color disabledColor = new Color(0.22f, 0.25f, 0.32f, 0.72f);

        [Header("Feedback & Debounce")]
        [SerializeField, Range(1.0f, 1.25f)] private float hoverScaleMultiplier = 1.07f;
        [SerializeField, Min(0f)] private float runtimeCooldownSeconds = 0.15f;
        [SerializeField] private bool interactable = true;
        [SerializeField] private bool isSelected;

        private Vector3 _baseScale = Vector3.one;
        private bool _hasCapturedBaseScale;
        private bool _isHovered;
        private Button _subscribedButton;
        private bool _externalScaleControl;
        private int _lastActivatedFrame = -1;
        private float _lastActivatedUnscaledTime = -10f;

        public bool IsHovered => _isHovered;
        public bool Interactable => interactable;
        public bool IsSelected => isSelected;
        public Graphic BackgroundGraphic => backgroundGraphic;
        public TMP_Text LabelText => labelText;

        public event Action OnActivated;
        public event Action<OrbitalGazeActionButton> OnButtonActivated;
        public event Action<bool> OnHoverChanged;

        public void SetExternalScaleControl(bool enabled) => _externalScaleControl = enabled;

        private void Awake()
        {
            ResolveVisuals();
            CaptureBaseScale();
            SubscribePointerButton();
            ApplyVisualState();
        }

        private void OnEnable()
        {
            ResolveVisuals();
            CaptureBaseScale();
            _isHovered = false;
            SubscribePointerButton();
            ApplyVisualState();
        }

        private void OnDisable()
        {
            _isHovered = false;
            UnsubscribePointerButton();
            ApplyVisualState();
        }

        private void OnDestroy()
        {
            UnsubscribePointerButton();
            OnActivated = null;
            OnButtonActivated = null;
            OnHoverChanged = null;
        }

        public void ConfigureVisuals(
            Graphic graphic,
            Button pointerButton = null,
            TMP_Text label = null,
            Color? idle = null,
            Color? hover = null,
            Color? selected = null,
            Color? disabled = null)
        {
            UnsubscribePointerButton();
            backgroundGraphic = graphic;
            optionalPointerButton = pointerButton != null ? pointerButton : GetComponent<Button>();
            labelText = label;

            if (idle.HasValue) idleColor = idle.Value;
            if (hover.HasValue) hoverColor = hover.Value;
            if (selected.HasValue) selectedColor = selected.Value;
            if (disabled.HasValue) disabledColor = disabled.Value;

            _hasCapturedBaseScale = false;
            CaptureBaseScale();
            if (isActiveAndEnabled)
            {
                SubscribePointerButton();
            }
            ApplyVisualState();
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            if (!interactable)
            {
                _isHovered = false;
            }

            if (optionalPointerButton != null)
            {
                optionalPointerButton.interactable = interactable;
            }

            ApplyVisualState();
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            ApplyVisualState();
        }

        public void SetLabel(string text)
        {
            if (labelText != null)
            {
                labelText.text = text ?? string.Empty;
            }
        }

        public void OnGazeEnter()
        {
            if (!isActiveAndEnabled || !interactable)
            {
                return;
            }

            CaptureBaseScale();
            _isHovered = true;
            ApplyVisualState();
            OnHoverChanged?.Invoke(true);
        }

        public void OnGazeExit()
        {
            if (!_isHovered)
            {
                return;
            }

            _isHovered = false;
            ApplyVisualState();
            OnHoverChanged?.Invoke(false);
        }

        public void OnGazeActivate()
        {
            TriggerActivation();
        }

        private void TriggerActivation()
        {
            if (!isActiveAndEnabled || !interactable)
            {
                return;
            }

            if (Application.isPlaying)
            {
                int currentFrame = Time.frameCount;
                float now = Time.unscaledTime;
                if (_lastActivatedFrame == currentFrame ||
                    (runtimeCooldownSeconds > 0f && now - _lastActivatedUnscaledTime < runtimeCooldownSeconds))
                {
                    return;
                }

                _lastActivatedFrame = currentFrame;
                _lastActivatedUnscaledTime = now;
            }

            bool wasHovered = _isHovered;
            _isHovered = false;
            ApplyVisualState();
            if (wasHovered)
            {
                OnHoverChanged?.Invoke(false);
            }
            OnActivated?.Invoke();
            OnButtonActivated?.Invoke(this);
        }

        private void HandlePointerClicked()
        {
            TriggerActivation();
        }

        private void ResolveVisuals()
        {
            if (backgroundGraphic == null)
            {
                backgroundGraphic = GetComponent<Graphic>();
            }

            if (optionalPointerButton == null)
            {
                optionalPointerButton = GetComponent<Button>();
            }
        }

        private void SubscribePointerButton()
        {
            if (optionalPointerButton != null && !ReferenceEquals(_subscribedButton, optionalPointerButton))
            {
                UnsubscribePointerButton();
                optionalPointerButton.onClick.AddListener(HandlePointerClicked);
                _subscribedButton = optionalPointerButton;
            }
        }

        private void UnsubscribePointerButton()
        {
            if (_subscribedButton != null)
            {
                _subscribedButton.onClick.RemoveListener(HandlePointerClicked);
                _subscribedButton = null;
            }
        }

        private void CaptureBaseScale()
        {
            if (_hasCapturedBaseScale)
            {
                return;
            }

            _baseScale = transform.localScale;
            _hasCapturedBaseScale = true;
        }

        private void ApplyVisualState()
        {
            if (backgroundGraphic != null)
            {
                if (!interactable)
                {
                    backgroundGraphic.color = disabledColor;
                }
                else if (_isHovered)
                {
                    backgroundGraphic.color = hoverColor;
                }
                else if (isSelected)
                {
                    backgroundGraphic.color = selectedColor;
                }
                else
                {
                    backgroundGraphic.color = idleColor;
                }
            }

            if (_hasCapturedBaseScale && !_externalScaleControl)
            {
                float scaleFactor = (_isHovered && interactable) ? hoverScaleMultiplier : 1f;
                transform.localScale = _baseScale * scaleFactor;
            }
        }
    }
}
