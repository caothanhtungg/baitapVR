using ORBITAL.Integrations.Cardboard;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace VRProject
{
    /// <summary>
    /// Simulates VR head rotation and quick recentering in Unity Editor using an Xbox controller,
    /// keyboard directional keys, or right-mouse drag / C cursor lock.
    /// Compiled out automatically in Android/device builds.
    /// </summary>
    public class EditorHeadSimulator : MonoBehaviour
#if UNITY_EDITOR
        , IEditorHeadRecenterTarget
#endif
    {
#if UNITY_EDITOR
        [SerializeField] private float sensitivity = 0.2f;
        [SerializeField] private float keyboardLookSpeed = 95f;
        [SerializeField] private float gamepadLookSpeed = 135f;
        [SerializeField] private float gamepadDeadzone = 0.15f;
        [SerializeField] private StandardPlayerController playerController;

        private float _yaw;
        private float _pitch;
        private bool _cursorLocked;

        private void Awake()
        {
            // Disable TrackedPoseDriver in Editor so simulated rotation is not overwritten.
            var trackedPoseDriver = GetComponent<TrackedPoseDriver>();
            if (trackedPoseDriver != null)
                trackedPoseDriver.enabled = false;
        }

        private void OnDisable()
        {
            ReleaseCursorLock();
        }

        private void OnDestroy()
        {
            ReleaseCursorLock();
        }

        public void ResetHeadRotation()
        {
            _yaw = 0f;
            _pitch = 0f;
            transform.localRotation = Quaternion.identity;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Gamepad gamepad = Gamepad.current;

            if (keyboard != null && keyboard.cKey.wasPressedThisFrame)
            {
                _cursorLocked = !_cursorLocked;
                Cursor.lockState = _cursorLocked ? CursorLockMode.Locked : CursorLockMode.None;
                Cursor.visible = !_cursorLocked;
            }

            if ((keyboard != null && keyboard.rKey.wasPressedThisFrame) ||
                (gamepad != null && (gamepad.buttonNorth.wasPressedThisFrame || gamepad.rightStickButton.wasPressedThisFrame)))
            {
                ResetHeadRotation();
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float yawDelta = 0f;
            float pitchDelta = 0f;
            bool hasLookInput = false;

            if (Mouse.current != null && (_cursorLocked || Mouse.current.rightButton.isPressed))
            {
                Vector2 mouseDelta = Mouse.current.delta.ReadValue();
                if (mouseDelta.sqrMagnitude > 0.0001f)
                {
                    yawDelta += mouseDelta.x * sensitivity;
                    pitchDelta += mouseDelta.y * sensitivity;
                    hasLookInput = true;
                }
            }

            Vector2 stickInput = ReadGamepadLookInput(gamepad);
            if (stickInput.sqrMagnitude > 0f && dt > 0f)
            {
                yawDelta += stickInput.x * gamepadLookSpeed * dt;
                pitchDelta += stickInput.y * gamepadLookSpeed * dt;
                hasLookInput = true;
            }

            Vector2 keyInput = ReadKeyboardLookInput(keyboard);
            if (keyInput.sqrMagnitude > 0f && dt > 0f)
            {
                float precisionScale = keyboard != null && keyboard.leftShiftKey.isPressed ? 0.45f : 1f;
                yawDelta += keyInput.x * keyboardLookSpeed * precisionScale * dt;
                pitchDelta += keyInput.y * keyboardLookSpeed * precisionScale * dt;
                hasLookInput = true;
            }

            if (hasLookInput)
            {
                _yaw += yawDelta;
                _pitch = Mathf.Clamp(_pitch - pitchDelta, -85f, 85f);
                transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }
        }

        private Vector2 ReadGamepadLookInput(Gamepad gamepad)
        {
            if (gamepad == null)
                return Vector2.zero;

            // Left Stick is dedicated to locomotion (Gameplay) or UI navigation; Right Stick strictly controls look.
            return Vector2.ClampMagnitude(ApplyStickDeadzoneAndCurve(gamepad.rightStick.ReadValue()), 1f);
        }

        private Vector2 ApplyStickDeadzoneAndCurve(Vector2 raw)
        {
            float magnitude = raw.magnitude;
            if (magnitude <= gamepadDeadzone)
                return Vector2.zero;

            float normalized = Mathf.Clamp01((magnitude - gamepadDeadzone) / Mathf.Max(0.01f, 1f - gamepadDeadzone));
            float curved = Mathf.Pow(normalized, 1.5f);
            return raw * (curved / magnitude);
        }

        private static Vector2 ReadKeyboardLookInput(Keyboard keyboard)
        {
            if (keyboard == null)
                return Vector2.zero;

            float x = 0f;
            float y = 0f;

            // I/J/K/L exclusively control head look on PC keyboard (WASD & Arrows remain free for walking / UI nav).
            if (keyboard.lKey.isPressed) x += 1f;
            if (keyboard.jKey.isPressed) x -= 1f;
            if (keyboard.iKey.isPressed) y += 1f;
            if (keyboard.kKey.isPressed) y -= 1f;

            Vector2 dir = new Vector2(x, y);
            return dir.sqrMagnitude > 1f ? dir.normalized : dir;
        }

        private void ReleaseCursorLock()
        {
            if (!_cursorLocked)
                return;

            _cursorLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
#endif
    }
}
