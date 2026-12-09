using UnityEngine;
using UnityEngine.InputSystem;

namespace VRProject
{
    /// <summary>
    /// Handles player movement (Xbox Left Stick + Keyboard WASD/Arrows) and camera look
    /// (Xbox Right Stick + Right-Mouse drag) when Standard Control mode is active.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class StandardPlayerController : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] private InputActionAsset inputActions;

        [Header("References")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform cameraOffset;

        [Header("Movement & Look")]
        [SerializeField] private float moveSpeed = 4.0f;
        [SerializeField] private float gamepadLookSpeed = 120.0f;
        [SerializeField] private float mouseLookSensitivity = 0.15f;
        [SerializeField] private float gravity = -9.81f;

        [Header("Mode")]
        public bool isStandardControlMode = true;

        private CharacterController _controller;
        private InputAction _moveAction;
        private InputAction _lookAction;
        private float _verticalVelocity;
        private float _pitch;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();

            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;

            if (inputActions != null)
            {
                InputActionMap playerMap = inputActions.FindActionMap("Player", throwIfNotFound: false);
                if (playerMap != null)
                {
                    _moveAction = playerMap.FindAction("Move", throwIfNotFound: false);
                    _lookAction = playerMap.FindAction("Look", throwIfNotFound: false);
                }
            }
        }

        private void OnEnable()
        {
            _moveAction?.Enable();
            _lookAction?.Enable();
        }

        private void OnDisable()
        {
            _moveAction?.Disable();
            _lookAction?.Disable();
        }

        private void Update()
        {
            HandleMovement();

            if (isStandardControlMode)
                HandleLook();
        }

        public void SetMode(bool standardControl)
        {
            isStandardControlMode = standardControl;
            if (!standardControl && cameraOffset != null)
            {
                // Return CameraOffset pitch to neutral so head-tracking or EditorHeadSimulator takes over cleanly.
                _pitch = 0f;
                cameraOffset.localRotation = Quaternion.identity;
            }
        }

        private void HandleMovement()
        {
            if (_moveAction == null || cameraTransform == null) return;

            Vector2 moveInput = _moveAction.ReadValue<Vector2>();

            Vector3 forward = cameraTransform.forward;
            Vector3 right = cameraTransform.right;
            forward.y = 0f;
            right.y = 0f;

            if (forward.sqrMagnitude > 0.001f) forward.Normalize();
            if (right.sqrMagnitude > 0.001f) right.Normalize();

            Vector3 moveDir = forward * moveInput.y + right * moveInput.x;

            if (_controller.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;

            _verticalVelocity += gravity * Time.deltaTime;
            Vector3 velocity = moveDir * moveSpeed + Vector3.up * _verticalVelocity;
            _controller.Move(velocity * Time.deltaTime);
        }

        private void HandleLook()
        {
            if (_lookAction == null) return;

            Vector2 lookInput = _lookAction.ReadValue<Vector2>();
            if (lookInput.sqrMagnitude < 0.0001f) return;

            bool isMouse = _lookAction.activeControl?.device is Mouse;
            float yawDelta;
            float pitchDelta;

            if (isMouse)
            {
                if (Mouse.current == null || !Mouse.current.rightButton.isPressed)
                    return;

                yawDelta = lookInput.x * mouseLookSensitivity;
                pitchDelta = lookInput.y * mouseLookSensitivity;
            }
            else
            {
                yawDelta = lookInput.x * gamepadLookSpeed * Time.deltaTime;
                pitchDelta = lookInput.y * gamepadLookSpeed * Time.deltaTime;
            }

            transform.Rotate(Vector3.up, yawDelta);

            if (cameraOffset != null)
            {
                _pitch = Mathf.Clamp(_pitch - pitchDelta, -80f, 80f);
                cameraOffset.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }
        }
    }
}
