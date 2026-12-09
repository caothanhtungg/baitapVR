using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Animates the 3D deep-space backdrop (star dome drift, parallax camera motion, rotating Earth/clouds,
    /// levitating Saturn, and subtle UI observatory emblem &amp; focus breathing) in PreFlightScene
    /// with zero per-frame allocations for mobile Android VR compatibility.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalPreFlightBackdropController : MonoBehaviour
    {
        [Header("Camera & Parallax")]
        [SerializeField] private Transform backdropCameraTransform;
        [SerializeField] private float driftYawAmplitude = 3.2f;
        [SerializeField] private float driftPitchAmplitude = 1.4f;
        [SerializeField] private float parallaxDegrees = 1.8f;
        [SerializeField] private float parallaxSmoothSpeed = 4.5f;

        [Header("3D Space Objects")]
        [SerializeField] private Transform starDomeTransform;
        [SerializeField] private Vector3 starDomeSpinDegPerSec = new Vector3(0.14f, 0.55f, 0.08f);
        [SerializeField] private Transform earthTransform;
        [SerializeField] private float earthSpinDegPerSec = 1.8f;
        [SerializeField] private Transform earthCloudsTransform;
        [SerializeField] private float earthCloudsSpinDegPerSec = 2.6f;
        [SerializeField] private Transform saturnGroupTransform;
        [SerializeField] private Transform saturnBodyTransform;
        [SerializeField] private float saturnSpinDegPerSec = 1.4f;
        [SerializeField] private float saturnFloatAmplitude = 0.14f;
        [SerializeField] private float saturnFloatFrequency = 0.45f;

        [Header("UI Accent Motion")]
        [SerializeField] private RectTransform orbitalEmblemRing;
        [SerializeField] private float emblemRingSpinDegPerSec = -14f;
        [SerializeField] private Image enterVrGlowImage;
        [SerializeField] private Button enterVrButton;
        [SerializeField] private Image telemetryStatusDot;
        [SerializeField] private RectTransform[] focusScaleTargets;

        private Quaternion _baseCameraRotation = Quaternion.identity;
        private Vector3 _baseSaturnPosition;
        private Vector2 _currentParallax;
        private float _elapsed;
        private bool _hasCapturedBases;

        private void Awake()
        {
            CaptureBaseTransforms();
        }

        private void OnEnable()
        {
            CaptureBaseTransforms();
        }

        private void OnDisable()
        {
            ResetFocusScales();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (dt <= 0f)
            {
                return;
            }

            _elapsed += dt;
            UpdateCameraParallax(dt);
            UpdateCelestialBodies(dt);
            UpdateUIAccents(dt);
        }

        public void Configure(
            Transform cameraTransform,
            Transform starDome,
            Transform earth,
            Transform earthClouds,
            Transform saturnGroup,
            Transform saturnBody,
            RectTransform emblemRing,
            Image ctaGlow,
            Button ctaButton,
            Image statusDot,
            RectTransform[] focusTargets)
        {
            backdropCameraTransform = cameraTransform;
            starDomeTransform = starDome;
            earthTransform = earth;
            earthCloudsTransform = earthClouds;
            saturnGroupTransform = saturnGroup;
            saturnBodyTransform = saturnBody;
            orbitalEmblemRing = emblemRing;
            enterVrGlowImage = ctaGlow;
            enterVrButton = ctaButton;
            telemetryStatusDot = statusDot;
            focusScaleTargets = focusTargets;
            _hasCapturedBases = false;
            CaptureBaseTransforms();
        }

        private void CaptureBaseTransforms()
        {
            if (_hasCapturedBases)
            {
                return;
            }

            if (backdropCameraTransform != null)
            {
                _baseCameraRotation = backdropCameraTransform.localRotation;
            }

            if (saturnGroupTransform != null)
            {
                _baseSaturnPosition = saturnGroupTransform.localPosition;
            }

            _hasCapturedBases = true;
        }

        private void UpdateCameraParallax(float dt)
        {
            if (backdropCameraTransform == null)
            {
                return;
            }

            Vector2 targetNormalized = ReadParallaxTarget();
            _currentParallax = Vector2.Lerp(_currentParallax, targetNormalized, 1f - Mathf.Exp(-parallaxSmoothSpeed * dt));

            float ambientYaw = Mathf.Sin(_elapsed * 0.13f) * driftYawAmplitude;
            float ambientPitch = Mathf.Sin(_elapsed * 0.10f) * driftPitchAmplitude;
            float finalYaw = ambientYaw + (_currentParallax.x * parallaxDegrees);
            float finalPitch = ambientPitch - (_currentParallax.y * parallaxDegrees);

            backdropCameraTransform.localRotation = _baseCameraRotation * Quaternion.Euler(finalPitch, finalYaw, 0f);
        }

        private static Vector2 ReadParallaxTarget()
        {
            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.rightStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f)
                {
                    return Vector2.ClampMagnitude(stick, 1f);
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 pos = mouse.position.ReadValue();
                float nx = Mathf.Clamp((pos.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((pos.y / Screen.height) * 2f - 1f, -1f, 1f);
                return new Vector2(nx, ny) * 0.7f;
            }

            return Vector2.zero;
        }

        private void UpdateCelestialBodies(float dt)
        {
            if (starDomeTransform != null)
            {
                starDomeTransform.Rotate(starDomeSpinDegPerSec * dt, Space.Self);
            }

            if (earthTransform != null)
            {
                earthTransform.Rotate(0f, earthSpinDegPerSec * dt, 0f, Space.Self);
            }

            if (earthCloudsTransform != null)
            {
                earthCloudsTransform.Rotate(0f, earthCloudsSpinDegPerSec * dt, 0f, Space.Self);
            }

            if (saturnBodyTransform != null)
            {
                saturnBodyTransform.Rotate(0f, saturnSpinDegPerSec * dt, 0f, Space.Self);
            }

            if (saturnGroupTransform != null)
            {
                float offsetY = Mathf.Sin(_elapsed * saturnFloatFrequency) * saturnFloatAmplitude;
                saturnGroupTransform.localPosition = _baseSaturnPosition + new Vector3(0f, offsetY, 0f);
            }
        }

        private void UpdateUIAccents(float dt)
        {
            if (orbitalEmblemRing != null)
            {
                orbitalEmblemRing.Rotate(0f, 0f, emblemRingSpinDegPerSec * dt);
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsed * 2.2f);
            if (enterVrGlowImage != null)
            {
                bool ctaReady = enterVrButton == null || enterVrButton.interactable;
                Color glowColor = enterVrGlowImage.color;
                glowColor.a = ctaReady ? Mathf.Lerp(0.18f, 0.44f, pulse) : 0.08f;
                enterVrGlowImage.color = glowColor;
            }

            if (telemetryStatusDot != null)
            {
                Color dotColor = telemetryStatusDot.color;
                dotColor.a = Mathf.Lerp(0.45f, 1f, pulse);
                telemetryStatusDot.color = dotColor;
            }

            UpdateFocusScales(dt);
        }

        private void UpdateFocusScales(float dt)
        {
            if (focusScaleTargets == null || focusScaleTargets.Length == 0)
            {
                return;
            }

            EventSystem es = EventSystem.current;
            GameObject selected = es != null ? es.currentSelectedGameObject : null;
            float lerpFactor = 1f - Mathf.Exp(-14f * dt);

            for (int i = 0; i < focusScaleTargets.Length; i++)
            {
                RectTransform rt = focusScaleTargets[i];
                if (rt == null || !rt.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float targetScale = rt.gameObject == selected ? 1.028f : 1f;
                Vector3 desired = new Vector3(targetScale, targetScale, 1f);
                if ((rt.localScale - desired).sqrMagnitude > 0.00001f)
                {
                    rt.localScale = Vector3.Lerp(rt.localScale, desired, lerpFactor);
                }
            }
        }

        private void ResetFocusScales()
        {
            if (focusScaleTargets == null)
            {
                return;
            }

            for (int i = 0; i < focusScaleTargets.Length; i++)
            {
                if (focusScaleTargets[i] != null)
                {
                    focusScaleTargets[i].localScale = Vector3.one;
                }
            }
        }
    }
}
