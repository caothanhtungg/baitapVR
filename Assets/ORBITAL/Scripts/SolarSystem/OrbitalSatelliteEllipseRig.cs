using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Drives an elliptical satellite orbit (e.g., Earth's Moon in Solar System Hub)
    /// around its parent planet's orbit node without heap allocations or double-stepping.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSatelliteEllipseRig : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private Transform satelliteTransform;
        [SerializeField] private LineRenderer orbitPathLine;
        [SerializeField] private OrbitalSolarSystemOrbitController orbitController;
        [SerializeField] private bool drivenByOrbitController = true;

        [Header("Elliptical Orbit Parameters")]
        [SerializeField, Min(0.05f)] private float semiMajorAxisMeters = 0.52f;
        [SerializeField, Range(0f, 0.85f)] private float eccentricity = 0.30f;
        [SerializeField] private Vector3 orbitPlaneEuler = new Vector3(38f, 65f, 14f);
        [SerializeField] private float initialPhaseDegrees = 35f;
        [SerializeField] private float orbitAngularSpeedDegPerSec = 36f;
        [SerializeField] private float axialSpinDegPerSec = 14f;

        private float _currentPhaseDeg;
        private bool _phaseInitialized;

        public Transform SatelliteTransform => satelliteTransform;
        public LineRenderer OrbitPathLine => orbitPathLine;
        public float SemiMajorAxisMeters => Mathf.Max(0.05f, semiMajorAxisMeters);
        public float Eccentricity => Mathf.Clamp(eccentricity, 0f, 0.85f);
        public Vector3 OrbitPlaneEuler => orbitPlaneEuler;
        public float InitialPhaseDegrees => initialPhaseDegrees;
        public float CurrentPhaseDegrees => _currentPhaseDeg;

        private void Awake()
        {
            EnsurePhaseInitialized();
            SyncOrbitPathLine();
            ApplySatelliteTransform();
        }

        private void OnEnable()
        {
            EnsurePhaseInitialized();
            SyncOrbitPathLine();
            ApplySatelliteTransform();
        }

        private void Update()
        {
            if (drivenByOrbitController && orbitController != null)
            {
                return;
            }

            if (orbitController != null && orbitController.IsPaused)
            {
                return;
            }

            float orbitMult = orbitController != null ? orbitController.OrbitSpeedMultiplier : 1f;
            float spinMult = orbitController != null ? orbitController.SpinSpeedMultiplier : 1f;
            StepSimulation(Time.deltaTime * orbitMult, Time.deltaTime * spinMult);
        }

        public void Configure(
            Transform moonTransform,
            LineRenderer pathLine,
            OrbitalSolarSystemOrbitController parentOrbitController,
            float semiMajorAxis = 0.52f,
            float ellipseEccentricity = 0.30f,
            Vector3 planeEuler = default,
            float startPhaseDeg = 35f,
            float orbitSpeedDegPerSec = 36f,
            float spinSpeedDegPerSec = 14f,
            bool stepFromOrbitController = true)
        {
            satelliteTransform = moonTransform;
            orbitPathLine = pathLine;
            orbitController = parentOrbitController;
            semiMajorAxisMeters = Mathf.Max(0.05f, semiMajorAxis);
            eccentricity = Mathf.Clamp(ellipseEccentricity, 0f, 0.85f);
            orbitPlaneEuler = planeEuler;
            initialPhaseDegrees = startPhaseDeg;
            orbitAngularSpeedDegPerSec = orbitSpeedDegPerSec;
            axialSpinDegPerSec = spinSpeedDegPerSec;
            drivenByOrbitController = stepFromOrbitController;

            ResetOrbitAngle();
            SyncOrbitPathLine();
        }

        public void ResetOrbitAngle()
        {
            _currentPhaseDeg = Mathf.Repeat(initialPhaseDegrees, 360f);
            _phaseInitialized = true;
            ApplySatelliteTransform();
        }

        public void SyncOrbitPathLine()
        {
            if (orbitPathLine == null)
            {
                return;
            }

            OrbitalEllipticalOrbitMath.PopulateLineRenderer(
                orbitPathLine,
                SemiMajorAxisMeters,
                Eccentricity,
                Quaternion.Euler(orbitPlaneEuler));
        }

        public void StepSimulation(float orbitDeltaTime, float spinDeltaTime = -1f)
        {
            EnsurePhaseInitialized();

            if (orbitDeltaTime > 0f && !float.IsNaN(orbitDeltaTime) && !float.IsInfinity(orbitDeltaTime))
            {
                float step = OrbitalEllipticalOrbitMath.EvaluateKeplerStepDegrees(
                    orbitAngularSpeedDegPerSec,
                    _currentPhaseDeg,
                    Eccentricity,
                    orbitDeltaTime);
                _currentPhaseDeg = Mathf.Repeat(_currentPhaseDeg + step, 360f);
                ApplySatelliteTransform();
            }

            float effectiveSpinDt = spinDeltaTime >= 0f ? spinDeltaTime : orbitDeltaTime;
            if (satelliteTransform != null &&
                effectiveSpinDt > 0f &&
                !float.IsNaN(effectiveSpinDt) &&
                !float.IsInfinity(effectiveSpinDt) &&
                Mathf.Abs(axialSpinDegPerSec) > 0.0001f)
            {
                satelliteTransform.Rotate(0f, axialSpinDegPerSec * effectiveSpinDt, 0f, Space.Self);
            }
        }

        private void EnsurePhaseInitialized()
        {
            if (_phaseInitialized)
            {
                return;
            }

            _currentPhaseDeg = Mathf.Repeat(initialPhaseDegrees, 360f);
            _phaseInitialized = true;
        }

        private void ApplySatelliteTransform()
        {
            if (satelliteTransform == null)
            {
                return;
            }

            satelliteTransform.localPosition = OrbitalEllipticalOrbitMath.EvaluateLocalOffset(
                _currentPhaseDeg,
                SemiMajorAxisMeters,
                Eccentricity,
                Quaternion.Euler(orbitPlaneEuler));
        }
    }
}
