using System;
using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Gameplay3D gaze-interactive close control placed on the World Space planet information panel.
    /// Allows closing the panel via Gaze Dwell OR physical Xbox A / Gameplay Interact while keeping
    /// the user inside <see cref="ORBITAL.Input.OrbitalInputContext.Gameplay"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class OrbitalPlanetPanelCloseInteractable : MonoBehaviour, IOrbitalGazeInteractable
    {
        [SerializeField] private Graphic backgroundGraphic;
        [SerializeField] private Color idleColor = new Color(0.72f, 0.22f, 0.24f, 0.96f);
        [SerializeField] private Color hoverColor = new Color(0.88f, 0.30f, 0.32f, 1f);
        [SerializeField, Range(1.0f, 1.2f)] private float hoverScaleMultiplier = 1.07f;

        private Vector3 _baseScale = Vector3.one;
        private bool _hasCapturedBaseScale;
        private bool _isHovered;

        public bool IsHovered => _isHovered;

        public event Action OnCloseActivated;

        private void Awake()
        {
            ResolveVisuals();
            CaptureBaseScale();
            ApplyVisualState();
        }

        private void OnEnable()
        {
            ResolveVisuals();
            CaptureBaseScale();
            _isHovered = false;
            ApplyVisualState();
        }

        private void OnDisable()
        {
            _isHovered = false;
            ApplyVisualState();
        }

        private void OnDestroy()
        {
            OnCloseActivated = null;
        }

        public void ConfigureVisuals(Graphic graphic)
        {
            backgroundGraphic = graphic;
            CaptureBaseScale();
            ApplyVisualState();
        }

        public void OnGazeEnter()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            CaptureBaseScale();
            _isHovered = true;
            ApplyVisualState();
        }

        public void OnGazeExit()
        {
            _isHovered = false;
            ApplyVisualState();
        }

        public void OnGazeActivate()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            _isHovered = false;
            ApplyVisualState();
            OnCloseActivated?.Invoke();
        }

        private void ResolveVisuals()
        {
            if (backgroundGraphic == null)
            {
                backgroundGraphic = GetComponent<Graphic>();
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
                backgroundGraphic.color = _isHovered ? hoverColor : idleColor;
            }

            if (_hasCapturedBaseScale)
            {
                transform.localScale = _isHovered ? _baseScale * hoverScaleMultiplier : _baseScale;
            }
        }
    }
}
