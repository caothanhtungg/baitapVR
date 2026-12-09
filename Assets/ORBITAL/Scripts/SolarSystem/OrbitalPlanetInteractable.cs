using System;
using ORBITAL.Gaze;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Gaze-interactive planet target bridging a 3D Solar System planet collider to
    /// <see cref="OrbitalGazeTargetDetector"/>, <see cref="OrbitalGazeCoordinator"/>, and
    /// <see cref="OrbitalSolarSystemHubController"/> using zero-allocation <see cref="MaterialPropertyBlock"/> highlights.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class OrbitalPlanetInteractable : MonoBehaviour, IOrbitalGazeInteractable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Header("Planet Data & Visuals")]
        [SerializeField] private OrbitalPlanetDefinition planetDefinition;
        [SerializeField] private Transform visualScaleTransform;
        [SerializeField] private Renderer planetRenderer;
        [SerializeField] private Renderer selectionHaloRenderer;
        [SerializeField, Range(1.0f, 1.35f)] private float hoverScaleMultiplier = 1.12f;

        private MaterialPropertyBlock _planetPropBlock;
        private MaterialPropertyBlock _haloPropBlock;
        private Vector3 _baseVisualScale = Vector3.one;
        private bool _hasCapturedBaseScale;
        private bool _isHovered;
        private bool _isSelected;

        public OrbitalPlanetDefinition Definition => planetDefinition;
        public bool IsHovered => _isHovered;
        public bool IsSelected => _isSelected;

        public event Action<OrbitalPlanetInteractable> OnPlanetActivated;
        public event Action<OrbitalPlanetInteractable, bool> OnPlanetHoverChanged;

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
            ApplyVisualState();
        }

        private void OnDisable()
        {
            _isHovered = false;
            ApplyVisualState();
        }

        private void OnDestroy()
        {
            OnPlanetActivated = null;
            OnPlanetHoverChanged = null;
        }

        public void Configure(
            OrbitalPlanetDefinition definition,
            Transform visualRoot,
            Renderer targetRenderer,
            Renderer haloRenderer = null)
        {
            planetDefinition = definition;
            visualScaleTransform = visualRoot;
            planetRenderer = targetRenderer;
            selectionHaloRenderer = haloRenderer;
            _hasCapturedBaseScale = false;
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
            OnPlanetHoverChanged?.Invoke(this, true);
        }

        public void OnGazeExit()
        {
            if (!_isHovered)
            {
                return;
            }

            _isHovered = false;
            ApplyVisualState();
            OnPlanetHoverChanged?.Invoke(this, false);
        }

        public void OnGazeActivate()
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            OnPlanetActivated?.Invoke(this);
        }

        public void SetSelected(bool selected)
        {
            if (_isSelected == selected)
            {
                return;
            }

            _isSelected = selected;
            ApplyVisualState();
        }

        public void ResetInteractionState()
        {
            _isHovered = false;
            _isSelected = false;
            ApplyVisualState();
        }

        public void RefreshVisualState()
        {
            ApplyVisualState();
        }

        private void ResolveVisuals()
        {
            if (planetRenderer == null)
            {
                planetRenderer = GetComponentInChildren<Renderer>();
            }

            if (visualScaleTransform == null && planetRenderer != null)
            {
                visualScaleTransform = planetRenderer.transform;
            }

            if (_planetPropBlock == null)
            {
                _planetPropBlock = new MaterialPropertyBlock();
            }

            if (_haloPropBlock == null)
            {
                _haloPropBlock = new MaterialPropertyBlock();
            }
        }

        private void CaptureBaseScale()
        {
            if (_hasCapturedBaseScale || visualScaleTransform == null)
            {
                return;
            }

            _baseVisualScale = visualScaleTransform.localScale;
            _hasCapturedBaseScale = true;
        }

        private void ApplyVisualState()
        {
            ResolveVisuals();

            if (visualScaleTransform != null && _hasCapturedBaseScale)
            {
                float scaleFactor = _isHovered ? hoverScaleMultiplier : (_isSelected ? 1.06f : 1f);
                visualScaleTransform.localScale = _baseVisualScale * scaleFactor;
            }

            Color glowColor = planetDefinition != null
                ? planetDefinition.HoverEmissionColor
                : new Color(0.28f, 0.56f, 0.9f, 1f);

            if (planetRenderer != null)
            {
                planetRenderer.GetPropertyBlock(_planetPropBlock);
                Color baseEmission = Color.black;
                Material sharedMat = planetRenderer.sharedMaterial;
                if (sharedMat != null && sharedMat.HasProperty(EmissionColorId) && sharedMat.IsKeywordEnabled("_EMISSION"))
                {
                    // Preserve intentional glowing surface emission (e.g. Earth Nightmap city lights) when idle.
                    Color matEmission = sharedMat.GetColor(EmissionColorId);
                    if (matEmission.maxColorComponent > 0.05f)
                    {
                        baseEmission = matEmission;
                    }
                }

                Color emission = _isHovered
                    ? baseEmission + glowColor * 0.45f
                    : (_isSelected ? baseEmission + glowColor * 0.25f : baseEmission);
                _planetPropBlock.SetColor(EmissionColorId, emission);
                planetRenderer.SetPropertyBlock(_planetPropBlock);
            }

            if (selectionHaloRenderer != null)
            {
                bool showHalo = _isHovered || _isSelected;
                selectionHaloRenderer.enabled = showHalo;
                if (selectionHaloRenderer.gameObject.activeSelf != showHalo)
                {
                    selectionHaloRenderer.gameObject.SetActive(showHalo);
                }

                if (showHalo)
                {
                    Color accent = planetDefinition != null
                        ? planetDefinition.AccentColor
                        : new Color(0.42f, 0.78f, 1f, 1f);
                    Color ringColor = _isSelected
                        ? new Color(accent.r, accent.g, accent.b, 0.95f)
                        : new Color(1f, 0.9f, 0.45f, 0.8f);
                    selectionHaloRenderer.GetPropertyBlock(_haloPropBlock);
                    _haloPropBlock.SetColor(BaseColorId, ringColor);
                    selectionHaloRenderer.SetPropertyBlock(_haloPropBlock);
                }
            }
        }
    }
}
