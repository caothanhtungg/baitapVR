using System;
using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Minimal temporary World-Space gaze target allowing users to return from
    /// <see cref="ORBITAL.Input.OrbitalInputContext.Gameplay"/> back to the Menu (<c>UI</c> context)
    /// without a physical controller.
    ///
    /// Implements <see cref="IOrbitalGazeInteractable"/> so <see cref="OrbitalGazeCoordinator"/>
    /// activates it cleanly on Gameplay Gaze Dwell completion without bypassing Suppression or Latch.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class OrbitalMenuReturnInteractable : MonoBehaviour, IOrbitalGazeInteractable
    {
        [Header("Visual Feedback")]
        [SerializeField] private Graphic targetGraphic;
        [SerializeField] private Color idleColor = new Color(0.16f, 0.24f, 0.38f, 0.92f);
        [SerializeField] private Color hoverColor = new Color(0.24f, 0.56f, 0.85f, 0.98f);
        [SerializeField, Range(1.0f, 1.25f)] private float hoverScaleMultiplier = 1.06f;

        private Vector3 _baseScale = Vector3.one;
        private bool _hasCapturedBaseScale;
        private bool _isHovered;

        public bool IsHovered => _isHovered;

        /// <summary>
        /// Raised once whenever Gaze Dwell completes on this return control while active and enabled.
        /// </summary>
        public event Action OnReturnRequested;

        private void Awake()
        {
            ResolveVisualDependencies();
            CaptureBaseScaleIfNeeded();
            ApplyVisualState();
        }

        private void OnEnable()
        {
            ResolveVisualDependencies();
            CaptureBaseScaleIfNeeded();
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
            OnReturnRequested = null;
        }

        public void ConfigureVisuals(Graphic graphic)
        {
            targetGraphic = graphic;
            CaptureBaseScaleIfNeeded();
            ApplyVisualState();
        }

        public void OnGazeEnter()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            CaptureBaseScaleIfNeeded();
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
            OnReturnRequested?.Invoke();
        }

        private void ResolveVisualDependencies()
        {
            if (targetGraphic == null)
            {
                targetGraphic = GetComponent<Graphic>();
            }
        }

        private void CaptureBaseScaleIfNeeded()
        {
            if (!_hasCapturedBaseScale)
            {
                _baseScale = transform.localScale;
                _hasCapturedBaseScale = true;
            }
        }

        private void ApplyVisualState()
        {
            if (_hasCapturedBaseScale)
            {
                transform.localScale = _isHovered ? _baseScale * hoverScaleMultiplier : _baseScale;
            }

            if (targetGraphic != null)
            {
                targetGraphic.color = _isHovered ? hoverColor : idleColor;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
