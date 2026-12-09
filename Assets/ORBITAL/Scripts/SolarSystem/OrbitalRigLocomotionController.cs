using ORBITAL.Input;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Horizontal VR-comfort locomotion controller on <c>PlayerRig</c> enabling full 360° walking
    /// around the Solar System table using Xbox Left Stick or Keyboard WASD / Arrow keys.
    /// Pauses automatically when <see cref="OrbitalInputContext.UI"/> (<c>VRMenuCanvas</c>) is open
    /// so sticks/arrows keep driving menu focus, while remaining active when PlanetInfoPanel,
    /// CreatorPanel, or Space Journey is open.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class OrbitalRigLocomotionController : MonoBehaviour
    {
        [Header("Rig & Environment References")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Transform cameraOffsetTransform;
        [SerializeField] private Transform starfieldTransform;
        [SerializeField] private OrbitalInputRouter inputRouter;

        [Header("Movement & Comfort Tuning")]
        [SerializeField] private float moveSpeed = 3.2f;
        [SerializeField] private float precisionSpeedMultiplier = 0.45f;
        [SerializeField] private float stickDeadzone = 0.15f;
        [SerializeField] private float eyeHeightMeters = 1.60f;

        [Header("360° Solar System Arena Bounds")]
        [SerializeField] private Vector3 initialRigPosition = new Vector3(0f, 0f, -2.0f);
        [SerializeField] private Vector2 arenaCenterXZ = new Vector2(0f, 8.95f);
        [SerializeField] private float maxArenaRadius = 12.2f;
        [SerializeField] private float sunKeepOutRadius = 1.15f;

        private CharacterController _controller;
        private IOrbitalInputService _injectedInputService;

        public Vector3 InitialRigPosition => initialRigPosition;
        public Vector2 ArenaCenterXZ => arenaCenterXZ;
        public float MaxArenaRadius => maxArenaRadius;
        public float SunKeepOutRadius => sunKeepOutRadius;

        public bool IsLocomotionAllowed
        {
            get
            {
                if (!isActiveAndEnabled)
                {
                    return false;
                }

                IOrbitalInputService service = ResolveInputService();
                return service == null || service.CurrentContext == OrbitalInputContext.Gameplay;
            }
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            ResolveDependencies();
            EnsureEyeHeight();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            EnsureEyeHeight();
            SyncStarfieldPosition();
        }

        private void Update()
        {
            if (!IsLocomotionAllowed)
            {
                return;
            }

            Vector2 moveInput = ReadMoveInput();
            if (moveInput.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            ResolveDependencies();
            Transform dirRef = cameraTransform != null ? cameraTransform : transform;
            Vector3 forward = OrbitalObserverFrame.ProjectHorizontalForward(dirRef, Vector3.forward);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            float speedScale = kb != null && kb.leftShiftKey.isPressed ? precisionSpeedMultiplier : 1f;
            Vector3 wishDelta = (forward * moveInput.y + right * moveInput.x) * (moveSpeed * speedScale * dt);

            ApplyClampedHorizontalMove(wishDelta);
        }

        private void LateUpdate()
        {
            SyncStarfieldPosition();
        }

        public void Configure(
            Transform camTf,
            Transform camOffsetTf,
            Transform starDomeTf,
            IOrbitalInputService inputService)
        {
            cameraTransform = camTf;
            cameraOffsetTransform = camOffsetTf;
            starfieldTransform = starDomeTf;
            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            ResolveDependencies();
            EnsureEyeHeight();
            SyncStarfieldPosition();
        }

        public void ResetToInitialPosition()
        {
            TeleportRig(initialRigPosition);
        }

        public void TeleportRig(Vector3 worldPos)
        {
            Vector3 clamped = ClampToSolarArena(new Vector3(worldPos.x, initialRigPosition.y, worldPos.z));
            if (_controller != null)
            {
                bool wasEnabled = _controller.enabled;
                _controller.enabled = false;
                transform.position = clamped;
                _controller.enabled = wasEnabled;
            }
            else
            {
                transform.position = clamped;
            }

            EnsureEyeHeight();
            SyncStarfieldPosition();
        }

        private void ApplyClampedHorizontalMove(Vector3 deltaXZ)
        {
            Vector3 current = transform.position;
            Vector3 candidate = new Vector3(current.x + deltaXZ.x, initialRigPosition.y, current.z + deltaXZ.z);
            Vector3 clamped = ClampToSolarArena(candidate);
            Vector3 finalDelta = clamped - current;
            finalDelta.y = 0f;

            if (finalDelta.sqrMagnitude <= 0.0000001f)
            {
                return;
            }

            if (_controller != null && _controller.enabled)
            {
                _controller.Move(finalDelta);
                Vector3 after = transform.position;
                Vector3 enforced = ClampToSolarArena(new Vector3(after.x, initialRigPosition.y, after.z));
                if ((enforced - after).sqrMagnitude > 0.0001f)
                {
                    _controller.enabled = false;
                    transform.position = enforced;
                    _controller.enabled = true;
                }
            }
            else
            {
                transform.position = clamped;
            }
        }

        private Vector3 ClampToSolarArena(Vector3 candidate)
        {
            float dx = candidate.x - arenaCenterXZ.x;
            float dz = candidate.z - arenaCenterXZ.y;
            float distSq = dx * dx + dz * dz;

            if (distSq < 0.000001f)
            {
                return new Vector3(arenaCenterXZ.x, initialRigPosition.y, arenaCenterXZ.y - sunKeepOutRadius);
            }

            float dist = Mathf.Sqrt(distSq);
            if (dist < sunKeepOutRadius)
            {
                float scale = sunKeepOutRadius / dist;
                return new Vector3(arenaCenterXZ.x + dx * scale, initialRigPosition.y, arenaCenterXZ.y + dz * scale);
            }

            if (dist > maxArenaRadius)
            {
                float scale = maxArenaRadius / dist;
                return new Vector3(arenaCenterXZ.x + dx * scale, initialRigPosition.y, arenaCenterXZ.y + dz * scale);
            }

            return new Vector3(candidate.x, initialRigPosition.y, candidate.z);
        }

        private Vector2 ReadMoveInput()
        {
            Vector2 move = Vector2.zero;

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 raw = gamepad.leftStick.ReadValue();
                float mag = raw.magnitude;
                if (mag > stickDeadzone)
                {
                    float normalized = Mathf.Clamp01((mag - stickDeadzone) / Mathf.Max(0.01f, 1f - stickDeadzone));
                    move += raw * (normalized / mag);
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                float kx = 0f;
                float ky = 0f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) kx += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) kx -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) ky += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) ky -= 1f;

                Vector2 kVec = new Vector2(kx, ky);
                if (kVec.sqrMagnitude > 1f)
                {
                    kVec.Normalize();
                }

                move += kVec;
            }

            return Vector2.ClampMagnitude(move, 1f);
        }

        private void SyncStarfieldPosition()
        {
            if (starfieldTransform == null)
            {
                return;
            }

            Vector3 p = transform.position;
            starfieldTransform.position = new Vector3(p.x, eyeHeightMeters, p.z);
        }

        private void EnsureEyeHeight()
        {
            if (cameraOffsetTransform != null)
            {
                Vector3 lp = cameraOffsetTransform.localPosition;
                if (Mathf.Abs(lp.y - eyeHeightMeters) > 0.001f)
                {
                    cameraOffsetTransform.localPosition = new Vector3(lp.x, eyeHeightMeters, lp.z);
                }
            }
        }

        private void ResolveDependencies()
        {
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            if (inputRouter == null && _injectedInputService == null)
            {
                inputRouter = OrbitalInputRouter.ActiveInstance;
            }
        }

        private IOrbitalInputService ResolveInputService()
        {
            if (_injectedInputService is Object unityObj && unityObj == null)
            {
                _injectedInputService = null;
            }

            if (_injectedInputService != null)
            {
                return _injectedInputService;
            }

            if (inputRouter == null)
            {
                inputRouter = OrbitalInputRouter.ActiveInstance;
            }

            return inputRouter;
        }
    }
}
