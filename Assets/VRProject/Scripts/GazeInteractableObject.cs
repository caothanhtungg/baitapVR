using ORBITAL.Gaze;
using UnityEngine;
using UnityEngine.Events;

namespace VRProject
{
    /// <summary>
    /// Reusable interactive 3D object supporting Gaze/Aim highlight and activation feedback.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class GazeInteractableObject : MonoBehaviour, IGazeInteractable, IOrbitalGazeInteractable
    {
        [Header("Visual Feedback")]
        [SerializeField] private Renderer targetRenderer;
        [SerializeField] private Color idleColor = new Color(0.2f, 0.6f, 0.95f, 1f);
        [SerializeField] private Color hoverColor = new Color(1f, 0.78f, 0.2f, 1f);
        [SerializeField] private Color activatedColor = new Color(0.25f, 0.85f, 0.45f, 1f);
        [SerializeField] private float hoverScaleMultiplier = 1.08f;

        [Header("Demo Reaction")]
        [SerializeField] private bool spinOnActivate = true;
        [SerializeField] private float spinSpeed = 120f;
        [SerializeField] private UnityEvent onActivated;

        private MaterialPropertyBlock _propBlock;
        private Vector3 _baseScale;
        private bool _isHovered;
        private bool _isActivated;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private void Awake()
        {
            if (targetRenderer == null)
                targetRenderer = GetComponent<Renderer>();

            _propBlock = new MaterialPropertyBlock();
            _baseScale = transform.localScale;
            ApplyColor(idleColor);
        }

        private void Update()
        {
            if (_isActivated && spinOnActivate)
                transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
        }

        public void ConfigureColors(Color idle, Color hover, Color active)
        {
            idleColor = idle;
            hoverColor = hover;
            activatedColor = active;
            ApplyColor(_isActivated ? activatedColor : (_isHovered ? hoverColor : idleColor));
        }

        public void OnGazeEnter()
        {
            _isHovered = true;
            transform.localScale = _baseScale * hoverScaleMultiplier;
            ApplyColor(_isActivated ? activatedColor : hoverColor);
        }

        public void OnGazeExit()
        {
            _isHovered = false;
            transform.localScale = _baseScale;
            ApplyColor(_isActivated ? activatedColor : idleColor);
        }

        public void OnGazeActivate()
        {
            _isActivated = !_isActivated;
            ApplyColor(_isActivated ? activatedColor : (_isHovered ? hoverColor : idleColor));
            onActivated?.Invoke();
            Debug.Log($"[GazeInteractable] Activated: {name} (state={_isActivated})");
        }

        public void ResetState()
        {
            _isActivated = false;
            transform.localRotation = Quaternion.identity;
            ApplyColor(_isHovered ? hoverColor : idleColor);
        }

        private void ApplyColor(Color color)
        {
            if (targetRenderer == null) return;
            targetRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorId, color);
            _propBlock.SetColor(ColorId, color);
            targetRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
