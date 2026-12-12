using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VRProject
{
    /// <summary>
    /// Casts a center-camera physics ray to drive the World Space reticle and interact with both
    /// 3D IGazeInteractable objects and World Space UI Buttons (via Dwell Time or Interact input).
    /// </summary>
    public class GazeInteractor : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] private InputActionAsset inputActions;

        [Header("Gaze Settings")]
        [SerializeField] private float maxDistance = 20f;
        [SerializeField] private float dwellTime = 1.5f;
        [SerializeField] private LayerMask interactableLayers = ~0;

        [Header("Reticle")]
        [SerializeField] private Transform reticleTransform;
        [SerializeField] private Image progressRing;
        [SerializeField] private Image centerDot;
        [SerializeField] private Color idleDotColor = Color.white;
        [SerializeField] private Color hoverDotColor = new Color(1f, 0.85f, 0.25f, 1f);
        [SerializeField] private float defaultReticleDistance = 2.5f;
        [SerializeField] private float reticleScalePerMeter = 0.00085f;

        [Header("Mode")]
        public bool useDwellTime = false;

        private InputAction _interactAction;
        private Collider _currentCollider;
        private IGazeInteractable _current3DTarget;
        private Button _currentUIButton;
        private float _dwellTimer;
        private bool hasTriggeredThisHover;

        public bool HasTriggeredThisHover => hasTriggeredThisHover;
        public float CurrentDwellTimer => _dwellTimer;

        private void Awake()
        {
            if (inputActions != null)
            {
                InputActionMap playerMap = inputActions.FindActionMap("Player", throwIfNotFound: false);
                if (playerMap != null)
                    _interactAction = playerMap.FindAction("Interact", throwIfNotFound: false);
            }

            if (progressRing != null)
                progressRing.fillAmount = 0f;
        }

        private void OnEnable() => _interactAction?.Enable();
        private void OnDisable() => _interactAction?.Disable();

        private void Update()
        {
            // Cast from Main Camera center so stereo split-screen rendering aligns accurately.
            Ray ray = new Ray(transform.position, transform.forward);

            if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, interactableLayers))
            {
                UpdateReticle(hit.distance);

                if (hit.collider != _currentCollider)
                {
                    ClearCurrentTarget();
                    SelectTarget(hit.collider);
                }

                if (HasValidTarget())
                {
                    StepHoveredDwell(Time.deltaTime);

                    if (_interactAction != null && _interactAction.WasPressedThisFrame())
                    {
                        hasTriggeredThisHover = true;
                        _dwellTimer = 0f;
                        if (progressRing != null)
                            progressRing.fillAmount = 0f;
                        TriggerCurrentTarget();
                    }
                }
            }
            else
            {
                UpdateReticle(defaultReticleDistance);
                ClearCurrentTarget();
            }
        }

        public void StepHoveredDwell(float deltaTime)
        {
            if (!HasValidTarget() || !useDwellTime || hasTriggeredThisHover)
            {
                return;
            }

            if (deltaTime > 0f)
            {
                _dwellTimer += deltaTime;
            }

            if (progressRing != null)
            {
                progressRing.fillAmount = Mathf.Clamp01(_dwellTimer / dwellTime);
            }

            if (_dwellTimer >= dwellTime)
            {
                hasTriggeredThisHover = true;
                if (progressRing != null)
                {
                    progressRing.fillAmount = 0f;
                }
                TriggerCurrentTarget();
            }
        }

        public void SetDwellEnabled(bool enabledDwell)
        {
            useDwellTime = enabledDwell;
            _dwellTimer = 0f;
            hasTriggeredThisHover = false;
            if (progressRing != null)
                progressRing.fillAmount = 0f;
        }

        private void SelectTarget(Collider col)
        {
            _currentCollider = col;
            _current3DTarget = col.GetComponent<IGazeInteractable>();
            _currentUIButton = col.GetComponent<Button>();

            _current3DTarget?.OnGazeEnter();

            if (_currentUIButton != null && _currentUIButton.interactable)
                _currentUIButton.Select();

            if (centerDot != null)
                centerDot.color = HasValidTarget() ? hoverDotColor : idleDotColor;
        }

        private void TriggerCurrentTarget()
        {
            _current3DTarget?.OnGazeActivate();
            if (_currentUIButton != null && _currentUIButton.interactable)
                _currentUIButton.onClick.Invoke();
        }

        private void ClearCurrentTarget()
        {
            if (_currentUIButton != null && EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject == _currentUIButton.gameObject)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            _current3DTarget?.OnGazeExit();
            _currentCollider = null;
            _current3DTarget = null;
            _currentUIButton = null;
            _dwellTimer = 0f;
            hasTriggeredThisHover = false;

            if (progressRing != null)
                progressRing.fillAmount = 0f;

            if (centerDot != null)
                centerDot.color = idleDotColor;
        }

        private bool HasValidTarget() =>
            _current3DTarget != null || (_currentUIButton != null && _currentUIButton.interactable);

        private void UpdateReticle(float distance)
        {
            if (reticleTransform == null) return;
            // Place reticle cleanly in front of hit surface so eyes fuse without double vision or Z-fighting.
            float safeDist = Mathf.Clamp(distance - 0.08f, 0.35f, maxDistance);
            reticleTransform.localPosition = new Vector3(0f, 0f, safeDist);
            reticleTransform.localScale = Vector3.one * (safeDist * reticleScalePerMeter);
        }
    }
}
