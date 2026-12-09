using System;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Single centralized Update driver advancing orbital revolution and independent axial spin
    /// for all eight Solar System planets with zero per-frame allocations.
    /// Supports runtime-only Creator overrides (orbital radius, orbital inclination, revolution speed,
    /// and axial spin speed per planet) while strictly preserving planet order, sizes, immutable assets,
    /// central Sun stability, and non-crossing safe orbital clearance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSolarSystemOrbitController : MonoBehaviour
    {
        public const float MinRadiusMultiplier = 0.75f;
        public const float MaxRadiusMultiplier = 1.50f;
        public const float MinInclinationOffsetDeg = -15f;
        public const float MaxInclinationOffsetDeg = 15f;
        public const float MinSpeedMultiplier = 0f;
        public const float MaxSpeedMultiplier = 3f;

        private const float MinInnerSafeRadiusMeters = 1.00f;
        private const float MaxOuterSafeRadiusMeters = 9.45f;
        private const float MinPlanetClearanceMarginMeters = 0.06f;
        private const int OrbitLineSegments = 72;

        private static readonly float[] UnitOrbitSin = BuildUnitCircleTable(OrbitLineSegments, useSin: true);
        private static readonly float[] UnitOrbitCos = BuildUnitCircleTable(OrbitLineSegments, useSin: false);

        [Serializable]
        public struct PlanetOrbitEntry
        {
            public OrbitalPlanetDefinition definition;
            public Transform orbitNode;
            public Transform spinNode;
            public LineRenderer orbitPathLine;
        }

        [Header("Central Star Subtle Spin")]
        [SerializeField] private Transform sunVisualTransform;
        [SerializeField] private float sunSpinDegPerSec = 4f;

        [Header("Orbit Entries")]
        [SerializeField] private PlanetOrbitEntry[] entries = Array.Empty<PlanetOrbitEntry>();
        [SerializeField] private OrbitalSatelliteEllipseRig[] satelliteRigs = Array.Empty<OrbitalSatelliteEllipseRig>();

        [Header("Playback Multipliers")]
        [SerializeField, Range(0f, 5f)] private float orbitSpeedMultiplier = 1f;
        [SerializeField, Range(0f, 5f)] private float spinSpeedMultiplier = 1f;
        [SerializeField] private bool isPaused;

        // Strictly runtime-only in-memory overrides (never persisted across sessions)
        private float[] _orbitAnglesDeg = Array.Empty<float>();
        private float[] _desiredRadiusMultipliers = Array.Empty<float>();
        private float[] _effectiveRadiiMeters = Array.Empty<float>();
        private float[] _inclinationOffsetsDeg = Array.Empty<float>();
        private float[] _cosInclinations = Array.Empty<float>();
        private float[] _sinInclinations = Array.Empty<float>();
        private float[] _planetOrbitSpeedMultipliers = Array.Empty<float>();
        private float[] _planetSpinSpeedMultipliers = Array.Empty<float>();
        private Vector3[] _cachedLinePositions;
        private bool _anglesInitialized;

        public bool IsPaused
        {
            get => isPaused;
            set => isPaused = value;
        }

        public float OrbitSpeedMultiplier => orbitSpeedMultiplier;
        public float SpinSpeedMultiplier => spinSpeedMultiplier;
        public int EntryCount => entries != null ? entries.Length : 0;
        public int SatelliteRigCount => satelliteRigs != null ? satelliteRigs.Length : 0;

        public event Action<int> OnPlanetOrbitParametersChanged;

        private void Awake()
        {
            EnsureAngleCache();
            ApplyOrbitTransforms();
        }

        private void OnEnable()
        {
            EnsureAngleCache();
            ApplyOrbitTransforms();
        }

        private void OnDestroy()
        {
            OnPlanetOrbitParametersChanged = null;
        }

        public void Configure(PlanetOrbitEntry[] orbitEntries, Transform sunTransform = null, float sunSpinSpeed = 4f)
        {
            entries = orbitEntries ?? Array.Empty<PlanetOrbitEntry>();
            sunVisualTransform = sunTransform;
            sunSpinDegPerSec = sunSpinSpeed;
            _anglesInitialized = false;
            EnsureAngleCache();
            ApplyOrbitTransforms();
        }

        /// <summary>
        /// Binds visible <see cref="LineRenderer"/> paths to existing entries if configured separately.
        /// </summary>
        public void ConfigureOrbitPathLines(LineRenderer[] pathLines)
        {
            if (entries == null || pathLines == null)
            {
                return;
            }

            int count = Mathf.Min(entries.Length, pathLines.Length);
            for (int i = 0; i < count; i++)
            {
                PlanetOrbitEntry entry = entries[i];
                entry.orbitPathLine = pathLines[i];
                entries[i] = entry;
            }

            EnsureAngleCache();
            ApplyOrbitTransforms();
        }

        public void ConfigureSatelliteRigs(OrbitalSatelliteEllipseRig[] rigs)
        {
            satelliteRigs = rigs ?? Array.Empty<OrbitalSatelliteEllipseRig>();
            for (int i = 0; i < satelliteRigs.Length; i++)
            {
                satelliteRigs[i]?.ResetOrbitAngle();
            }
        }

        /// <summary>
        /// Resets all planets cleanly back to their initial configured orbital phase angles.
        /// </summary>
        public void ResetToInitialAngles()
        {
            _anglesInitialized = false;
            EnsureAngleCache();
            ApplyOrbitTransforms();

            if (satelliteRigs != null)
            {
                for (int i = 0; i < satelliteRigs.Length; i++)
                {
                    satelliteRigs[i]?.ResetOrbitAngle();
                }
            }
        }

        /// <summary>
        /// Restores all runtime-only Creator overrides back to NASA presentation defaults (<c>1.0x</c>, <c>0°</c>).
        /// </summary>
        public void ResetAllCreatorOverrides()
        {
            EnsureAngleCache();
            int count = entries.Length;
            for (int i = 0; i < count; i++)
            {
                _desiredRadiusMultipliers[i] = 1f;
                _inclinationOffsetsDeg[i] = 0f;
                _cosInclinations[i] = 1f;
                _sinInclinations[i] = 0f;
                _planetOrbitSpeedMultipliers[i] = 1f;
                _planetSpinSpeedMultipliers[i] = 1f;
            }

            RecomputeSafeEffectiveRadii(anchorIndex: 0);
            ApplyOrbitTransforms();

            for (int i = 0; i < count; i++)
            {
                OnPlanetOrbitParametersChanged?.Invoke(i);
            }
        }

        public void ResetPlanetCreatorOverrides(int index)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length)
            {
                return;
            }

            _desiredRadiusMultipliers[index] = 1f;
            _inclinationOffsetsDeg[index] = 0f;
            _cosInclinations[index] = 1f;
            _sinInclinations[index] = 0f;
            _planetOrbitSpeedMultipliers[index] = 1f;
            _planetSpinSpeedMultipliers[index] = 1f;

            RecomputeSafeEffectiveRadii(anchorIndex: index);
            ApplyOrbitTransforms();
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public void SetPlanetOrbitRadiusMultiplier(int index, float multiplier)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || float.IsNaN(multiplier) || float.IsInfinity(multiplier))
            {
                return;
            }

            float clamped = Mathf.Clamp(multiplier, MinRadiusMultiplier, MaxRadiusMultiplier);
            _desiredRadiusMultipliers[index] = clamped;
            RecomputeSafeEffectiveRadii(anchorIndex: index);
            ApplyOrbitTransforms();
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public void SetPlanetInclinationOffsetDegrees(int index, float degrees)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || float.IsNaN(degrees) || float.IsInfinity(degrees))
            {
                return;
            }

            float clamped = Mathf.Clamp(degrees, MinInclinationOffsetDeg, MaxInclinationOffsetDeg);
            _inclinationOffsetsDeg[index] = clamped;
            float rad = clamped * Mathf.Deg2Rad;
            _cosInclinations[index] = Mathf.Cos(rad);
            _sinInclinations[index] = Mathf.Sin(rad);

            ApplySinglePlanetTransformAndPath(index);
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public void SetPlanetOrbitSpeedMultiplier(int index, float multiplier)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || float.IsNaN(multiplier) || float.IsInfinity(multiplier))
            {
                return;
            }

            _planetOrbitSpeedMultipliers[index] = Mathf.Clamp(multiplier, MinSpeedMultiplier, MaxSpeedMultiplier);
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public void SetPlanetSpinSpeedMultiplier(int index, float multiplier)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || float.IsNaN(multiplier) || float.IsInfinity(multiplier))
            {
                return;
            }

            _planetSpinSpeedMultipliers[index] = Mathf.Clamp(multiplier, MinSpeedMultiplier, MaxSpeedMultiplier);
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public float GetPlanetDesiredRadiusMultiplier(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _desiredRadiusMultipliers[index] : 1f;
        }

        public float GetPlanetEffectiveRadiusMultiplier(int index)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || entries[index].definition == null)
            {
                return 1f;
            }

            float baseRadius = entries[index].definition.CompressedOrbitRadiusMeters;
            return baseRadius > 0.0001f ? _effectiveRadiiMeters[index] / baseRadius : 1f;
        }

        public float GetPlanetEffectiveRadiusMeters(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _effectiveRadiiMeters[index] : 0f;
        }

        public float GetPlanetInclinationDegrees(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _inclinationOffsetsDeg[index] : 0f;
        }

        public float GetPlanetOrbitSpeedMultiplier(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _planetOrbitSpeedMultipliers[index] : 1f;
        }

        public float GetPlanetSpinSpeedMultiplier(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _planetSpinSpeedMultipliers[index] : 1f;
        }

        public OrbitalPlanetDefinition GetPlanetDefinition(int index)
        {
            return entries != null && index >= 0 && index < entries.Length ? entries[index].definition : null;
        }

        public LineRenderer GetOrbitPathLine(int index)
        {
            return entries != null && index >= 0 && index < entries.Length ? entries[index].orbitPathLine : null;
        }

        public int GetPlanetIndexById(string planetId)
        {
            if (entries == null || string.IsNullOrEmpty(planetId))
            {
                return -1;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                OrbitalPlanetDefinition def = entries[i].definition;
                if (def != null && string.Equals(def.PlanetId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private void Update()
        {
            if (isPaused)
            {
                return;
            }

            StepOrbits(Time.deltaTime);
        }

        /// <summary>
        /// Advances orbital positions and independent axial spin deterministically using <paramref name="deltaTime"/>.
        /// Allocates zero heap memory.
        /// </summary>
        public void StepOrbits(float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return;
            }

            EnsureAngleCache();

            if (sunVisualTransform != null && Mathf.Abs(sunSpinDegPerSec) > 0.0001f)
            {
                sunVisualTransform.Rotate(0f, sunSpinDegPerSec * spinSpeedMultiplier * deltaTime, 0f, Space.Self);
            }

            int count = entries.Length;
            for (int i = 0; i < count; i++)
            {
                OrbitalPlanetDefinition def = entries[i].definition;
                if (def == null)
                {
                    continue;
                }

                float revSpeed = def.OrbitAngularSpeedDegPerSec * orbitSpeedMultiplier * _planetOrbitSpeedMultipliers[i];
                if (Mathf.Abs(revSpeed) > 0.00001f)
                {
                    float nextAngle = _orbitAnglesDeg[i] + revSpeed * deltaTime;
                    if (nextAngle >= 360f || nextAngle < 0f)
                    {
                        nextAngle = Mathf.Repeat(nextAngle, 360f);
                    }

                    _orbitAnglesDeg[i] = nextAngle;
                    ApplyPlanetNodePosition(i);
                }

                Transform spinNode = entries[i].spinNode;
                float spinSpeed = def.AxialSpinDegPerSec * spinSpeedMultiplier * _planetSpinSpeedMultipliers[i];
                if (spinNode != null && Mathf.Abs(spinSpeed) > 0.00001f)
                {
                    spinNode.Rotate(0f, spinSpeed * deltaTime, 0f, Space.Self);
                }
            }

            if (satelliteRigs != null)
            {
                float satOrbitDt = deltaTime * orbitSpeedMultiplier;
                float satSpinDt = deltaTime * spinSpeedMultiplier;
                for (int i = 0; i < satelliteRigs.Length; i++)
                {
                    OrbitalSatelliteEllipseRig rig = satelliteRigs[i];
                    if (rig != null && rig.gameObject.activeInHierarchy)
                    {
                        rig.StepSimulation(satOrbitDt, satSpinDt);
                    }
                }
            }
        }

        public float GetCurrentOrbitAngle(int index)
        {
            EnsureAngleCache();
            if (index < 0 || index >= _orbitAnglesDeg.Length)
            {
                return 0f;
            }

            return _orbitAnglesDeg[index];
        }

        public Vector3 GetCurrentOrbitLocalPosition(int index)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || entries[index].orbitNode == null)
            {
                return Vector3.zero;
            }

            return entries[index].orbitNode.localPosition;
        }

        private void EnsureAngleCache()
        {
            int count = entries != null ? entries.Length : 0;
            if (_anglesInitialized && _orbitAnglesDeg != null && _orbitAnglesDeg.Length == count)
            {
                return;
            }

            _orbitAnglesDeg = count > 0 ? new float[count] : Array.Empty<float>();
            _desiredRadiusMultipliers = count > 0 ? new float[count] : Array.Empty<float>();
            _effectiveRadiiMeters = count > 0 ? new float[count] : Array.Empty<float>();
            _inclinationOffsetsDeg = count > 0 ? new float[count] : Array.Empty<float>();
            _cosInclinations = count > 0 ? new float[count] : Array.Empty<float>();
            _sinInclinations = count > 0 ? new float[count] : Array.Empty<float>();
            _planetOrbitSpeedMultipliers = count > 0 ? new float[count] : Array.Empty<float>();
            _planetSpinSpeedMultipliers = count > 0 ? new float[count] : Array.Empty<float>();

            if (_cachedLinePositions == null || _cachedLinePositions.Length != OrbitLineSegments)
            {
                _cachedLinePositions = new Vector3[OrbitLineSegments];
            }

            for (int i = 0; i < count; i++)
            {
                OrbitalPlanetDefinition def = entries[i].definition;
                _orbitAnglesDeg[i] = def != null ? Mathf.Repeat(def.InitialOrbitAngleDegrees, 360f) : 0f;
                _desiredRadiusMultipliers[i] = 1f;
                _effectiveRadiiMeters[i] = def != null ? def.CompressedOrbitRadiusMeters : 0f;
                _inclinationOffsetsDeg[i] = 0f;
                _cosInclinations[i] = 1f;
                _sinInclinations[i] = 0f;
                _planetOrbitSpeedMultipliers[i] = 1f;
                _planetSpinSpeedMultipliers[i] = 1f;
            }

            _anglesInitialized = true;
            RecomputeSafeEffectiveRadii(anchorIndex: 0);
        }

        private void RecomputeSafeEffectiveRadii(int anchorIndex)
        {
            int count = entries != null ? entries.Length : 0;
            if (count == 0)
            {
                return;
            }

            int clampedAnchor = Mathf.Clamp(anchorIndex, 0, count - 1);

            for (int i = 0; i < count; i++)
            {
                OrbitalPlanetDefinition def = entries[i].definition;
                float baseRadius = def != null ? def.CompressedOrbitRadiusMeters : 1.0f + i * 0.8f;
                _effectiveRadiiMeters[i] = Mathf.Clamp(
                    baseRadius * _desiredRadiusMultipliers[i],
                    MinInnerSafeRadiusMeters,
                    MaxOuterSafeRadiusMeters);
            }

            if (count == 1)
            {
                return;
            }

            // Compute hard Sun inner bounds [0..anchor] and Camera outer bounds [anchor..count-1] so anchor stays valid
            float minAnchorAllowed = MinInnerSafeRadiusMeters;
            for (int i = 1; i <= clampedAnchor; i++)
            {
                minAnchorAllowed += ComputeMinSafeGap(i - 1, i);
            }

            float maxAnchorAllowed = MaxOuterSafeRadiusMeters;
            for (int i = count - 1; i > clampedAnchor; i--)
            {
                maxAnchorAllowed -= ComputeMinSafeGap(i - 1, i);
            }

            _effectiveRadiiMeters[clampedAnchor] = Mathf.Clamp(_effectiveRadiiMeters[clampedAnchor], minAnchorAllowed, maxAnchorAllowed);

            // Outward sweep from anchor -> outer edge
            for (int i = clampedAnchor + 1; i < count; i++)
            {
                float minAllowed = _effectiveRadiiMeters[i - 1] + ComputeMinSafeGap(i - 1, i);
                if (_effectiveRadiiMeters[i] < minAllowed)
                {
                    _effectiveRadiiMeters[i] = minAllowed;
                }
            }

            // Inward sweep from anchor -> Sun
            for (int i = clampedAnchor - 1; i >= 0; i--)
            {
                float maxAllowed = _effectiveRadiiMeters[i + 1] - ComputeMinSafeGap(i, i + 1);
                if (_effectiveRadiiMeters[i] > maxAllowed)
                {
                    _effectiveRadiiMeters[i] = maxAllowed;
                }
            }

            // Final defensive monotonic clamp inside global bounds (guarantees zero crossing even after multi-planet stacking)
            _effectiveRadiiMeters[0] = Mathf.Max(_effectiveRadiiMeters[0], MinInnerSafeRadiusMeters);
            for (int i = 1; i < count; i++)
            {
                float minAllowed = _effectiveRadiiMeters[i - 1] + ComputeMinSafeGap(i - 1, i);
                if (_effectiveRadiiMeters[i] < minAllowed)
                {
                    _effectiveRadiiMeters[i] = minAllowed;
                }
            }

            _effectiveRadiiMeters[count - 1] = Mathf.Min(_effectiveRadiiMeters[count - 1], MaxOuterSafeRadiusMeters);
            for (int i = count - 2; i >= 0; i--)
            {
                float maxAllowed = _effectiveRadiiMeters[i + 1] - ComputeMinSafeGap(i, i + 1);
                if (_effectiveRadiiMeters[i] > maxAllowed)
                {
                    _effectiveRadiiMeters[i] = maxAllowed;
                }
            }
        }

        private float ComputeMinSafeGap(int innerIndex, int outerIndex)
        {
            OrbitalPlanetDefinition innerDef = entries[innerIndex].definition;
            OrbitalPlanetDefinition outerDef = entries[outerIndex].definition;

            float innerExtent = innerDef != null
                ? innerDef.VisualDiameterMeters * 0.5f * 1.03f * (innerDef.HasPlanetaryRings ? 1.50f : 1f)
                : 0.25f;
            float outerExtent = outerDef != null
                ? outerDef.VisualDiameterMeters * 0.5f * 1.03f * (outerDef.HasPlanetaryRings ? 1.50f : 1f)
                : 0.25f;

            return innerExtent + outerExtent + MinPlanetClearanceMarginMeters;
        }

        private void ApplyOrbitTransforms()
        {
            if (entries == null)
            {
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                ApplySinglePlanetTransformAndPath(i);
            }
        }

        private void ApplySinglePlanetTransformAndPath(int index)
        {
            ApplyPlanetNodePosition(index);
            UpdateOrbitPathVisual(index);
        }

        private void ApplyPlanetNodePosition(int index)
        {
            OrbitalPlanetDefinition def = entries[index].definition;
            Transform orbitNode = entries[index].orbitNode;
            if (def == null || orbitNode == null)
            {
                return;
            }

            float rad = _orbitAnglesDeg[index] * Mathf.Deg2Rad;
            float radius = _effectiveRadiiMeters[index];
            float flatX = Mathf.Sin(rad) * radius;
            float flatZ = Mathf.Cos(rad) * radius;
            float cosInc = _cosInclinations[index];
            float sinInc = _sinInclinations[index];

            orbitNode.localPosition = new Vector3(flatX * cosInc, flatX * sinInc, flatZ);
        }

        private void UpdateOrbitPathVisual(int index)
        {
            LineRenderer line = entries[index].orbitPathLine;
            if (line == null)
            {
                return;
            }

            if (_cachedLinePositions == null || _cachedLinePositions.Length != OrbitLineSegments)
            {
                _cachedLinePositions = new Vector3[OrbitLineSegments];
            }

            float radius = _effectiveRadiiMeters[index];
            float cosInc = _cosInclinations[index];
            float sinInc = _sinInclinations[index];

            for (int s = 0; s < OrbitLineSegments; s++)
            {
                float flatX = UnitOrbitSin[s] * radius;
                float flatZ = UnitOrbitCos[s] * radius;
                _cachedLinePositions[s] = new Vector3(flatX * cosInc, flatX * sinInc, flatZ);
            }

            if (line.positionCount != OrbitLineSegments)
            {
                line.positionCount = OrbitLineSegments;
            }
            line.SetPositions(_cachedLinePositions);
        }

        private static float[] BuildUnitCircleTable(int segments, bool useSin)
        {
            var table = new float[segments];
            for (int i = 0; i < segments; i++)
            {
                float rad = (i / (float)segments) * Mathf.PI * 2f;
                table[i] = useSin ? Mathf.Sin(rad) : Mathf.Cos(rad);
            }
            return table;
        }
    }
}
