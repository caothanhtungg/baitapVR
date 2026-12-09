using UnityEngine.InputSystem;

namespace ORBITAL.Input
{
    /// <summary>
    /// Transient cross-scene release barrier armed immediately before returning from <c>MainVRScene</c>
    /// to <c>PreFlightScene</c> so a held Submit, Interact, or Click input cannot immediately trigger
    /// a Pre-flight UI button on activation without altering global Input System assets.
    /// </summary>
    public static class OrbitalSceneReturnInputGuard
    {
        private static bool _isArmed;

        public static bool IsArmed => _isArmed;

        public static void ArmForReturnTransition()
        {
            _isArmed = true;
        }

        public static bool ConsumePendingReturnTransition()
        {
            if (!_isArmed)
            {
                return false;
            }

            _isArmed = false;
            return true;
        }

        public static void Reset()
        {
            _isArmed = false;
        }

        /// <summary>
        /// Evaluates whether any physical Submit, Interact, primary pointer-click, or Back/Cancel control
        /// is currently pressed across Keyboard, Gamepad, Mouse, Touchscreen, or UI actions.
        /// </summary>
        public static bool IsAnyActivationInputPressed(
            InputAction submitAction = null,
            InputAction clickAction = null,
            InputAction cancelAction = null)
        {
            if (submitAction != null && submitAction.IsPressed())
            {
                return true;
            }

            if (clickAction != null && clickAction.IsPressed())
            {
                return true;
            }

            if (IsAnyBackOrCancelInputPressed(cancelAction))
            {
                return true;
            }

            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                InputDevice device = devices[i];
                if (device == null || !device.enabled)
                {
                    continue;
                }

                if (device is Keyboard keyboard &&
                    (keyboard.spaceKey.isPressed ||
                     keyboard.enterKey.isPressed ||
                     keyboard.numpadEnterKey.isPressed ||
                     keyboard.eKey.isPressed))
                {
                    return true;
                }

                if (device is Gamepad gamepad && gamepad.buttonSouth.isPressed)
                {
                    return true;
                }

                if (device is Mouse mouse && mouse.leftButton.isPressed)
                {
                    return true;
                }

                if (device is Touchscreen touchscreen && touchscreen.primaryTouch.press.isPressed)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Evaluates whether any physical Back or Cancel control (Android system Back / Keyboard Escape,
        /// Keyboard Backspace, or Xbox Gamepad B / <c>buttonEast</c>) or bound Back/Cancel action is
        /// currently pressed. Allocates zero heap memory for safe per-frame checks on mobile VR.
        /// </summary>
        public static bool IsAnyBackOrCancelInputPressed(
            InputAction cancelAction = null,
            InputAction gameplayBackAction = null)
        {
            if (cancelAction != null && cancelAction.IsPressed())
            {
                return true;
            }

            if (gameplayBackAction != null && gameplayBackAction.IsPressed())
            {
                return true;
            }

            var devices = InputSystem.devices;
            for (int i = 0; i < devices.Count; i++)
            {
                InputDevice device = devices[i];
                if (device == null || !device.enabled)
                {
                    continue;
                }

                if (device is Keyboard keyboard &&
                    (keyboard.escapeKey.isPressed || keyboard.backspaceKey.isPressed))
                {
                    return true;
                }

                if (device is Gamepad gamepad && gamepad.buttonEast.isPressed)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
