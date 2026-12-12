using System;
using System.Collections.Generic;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Single centralized Update driver advancing orbital revolution and independent axial spin
    /// for all eight Solar System planets with zero per-frame allocations.
    /// Supports runtime-only Creator overrides (orbital radius, orbital inclination, revolution speed,
    /// axial spin speed, visual scale per planet, and temporary custom orbiting planets) while strictly preserving
    /// planet order, immutable assets, central Sun stability, and non-crossing safe orbital clearance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSolarSystemOrbitController : MonoBehaviour
    {
        public const float MinRadiusMultiplier = 0.75f;
        public const float MaxRadiusMultiplier = 1.50f;
        public const float MinInclinationOffsetDeg = -15f;
        public const float MaxInclinationOffsetDeg = 15f;
        public const float MinSpeedMultiplier = 0f;
        public const float MaxSpeedMultiplier = 5f;
        public const float MinVisualScaleMultiplier = 0.50f;
        public const float MaxVisualScaleMultiplier = 2.20f;
        public const int MaxCustomPlanets = 4;

        private const float MinInnerSafeRadiusMeters = 1.00f;
        private const float MaxOuterSafeRadiusMeters = 9.45f;
        private const float MinPlanetClearanceMarginMeters = 0.06f;
        private const int OrbitLineSegments = 72;

        private static readonly float[] UnitOrbitSin = BuildUnitCircleTable(OrbitLineSegments, useSin: true);
        private static readonly float[] UnitOrbitCos = BuildUnitCircleTable(OrbitLineSegments, useSin: false);

        public readonly struct PlanetInitialDefaults
        {
            public float BaseOrbitRadiusMeters { get; }
            public float InitialOrbitAngleDegrees { get; }
            public float DefaultRadiusMultiplier { get; }
            public float DefaultInclinationDeg { get; }
            public float DefaultOrbitSpeedMultiplier { get; }
            public float DefaultSpinSpeedMultiplier { get; }
            public float DefaultVisualScaleMultiplier { get; }
            public Vector3 BaseVisualScale { get; }

            public PlanetInitialDefaults(
                float baseOrbitRadiusMeters,
                float initialOrbitAngleDegrees,
                Vector3 baseVisualScale,
                float defaultRadiusMultiplier = 1f,
                float defaultInclinationDeg = 0f,
                float defaultOrbitSpeedMultiplier = 1f,
                float defaultSpinSpeedMultiplier = 1f,
                float defaultVisualScaleMultiplier = 1f)
            {
                BaseOrbitRadiusMeters = baseOrbitRadiusMeters;
                InitialOrbitAngleDegrees = initialOrbitAngleDegrees;
                BaseVisualScale = baseVisualScale;
                DefaultRadiusMultiplier = defaultRadiusMultiplier;
                DefaultInclinationDeg = defaultInclinationDeg;
                DefaultOrbitSpeedMultiplier = defaultOrbitSpeedMultiplier;
                DefaultSpinSpeedMultiplier = defaultSpinSpeedMultiplier;
                DefaultVisualScaleMultiplier = defaultVisualScaleMultiplier;
            }
        }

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

        private sealed class CustomPlanetEntry
        {
            public GameObject Root;
            public Transform Visual;
            public LineRenderer OrbitLine;
            public Material PlanetMat;
            public Material LineMat;
            public float OrbitRadius;
            public float OrbitAngleDeg;
            public float AngularSpeedDegPerSec;
            public float SpinSpeedDegPerSec;
        }

        private static readonly Color[] CustomPlanetColors =
        {
            new Color(0.22f, 0.80f, 0.96f, 1f),
            new Color(0.66f, 0.45f, 0.96f, 1f),
            new Color(0.96f, 0.68f, 0.25f, 1f),
            new Color(0.24f, 0.88f, 0.62f, 1f)
        };

        // Strictly runtime-only in-memory overrides (never persisted across sessions)
        private float[] _orbitAnglesDeg = Array.Empty<float>();
        private float[] _desiredRadiusMultipliers = Array.Empty<float>();
        private float[] _effectiveRadiiMeters = Array.Empty<float>();
        private float[] _inclinationOffsetsDeg = Array.Empty<float>();
        private float[] _cosInclinations = Array.Empty<float>();
        private float[] _sinInclinations = Array.Empty<float>();
        private float[] _planetOrbitSpeedMultipliers = Array.Empty<float>();
        private float[] _planetSpinSpeedMultipliers = Array.Empty<float>();
        private float[] _planetScaleMultipliers = Array.Empty<float>();
        private Vector3[] _baseVisualScales = Array.Empty<Vector3>();
        private PlanetInitialDefaults[] _initialDefaults = Array.Empty<PlanetInitialDefaults>();
        private readonly List<CustomPlanetEntry> _customPlanets = new List<CustomPlanetEntry>(MaxCustomPlanets);
        private Vector3[] _cachedLinePositions;
        private bool _anglesInitialized;
        private bool _hasCachedInitialDefaults;

        public bool IsPaused
        {
            get => isPaused;
            set => isPaused = value;
        }

        public float OrbitSpeedMultiplier => orbitSpeedMultiplier;
        public float SpinSpeedMultiplier => spinSpeedMultiplier;
        public int EntryCount => entries != null ? entries.Length : 0;
        public int SatelliteRigCount => satelliteRigs != null ? satelliteRigs.Length : 0;
        public int CustomPlanetCount => _customPlanets.Count;
        public bool HasCachedInitialDefaults =>
            _hasCachedInitialDefaults && _initialDefaults != null && _initialDefaults.Length == EntryCount;

        public PlanetInitialDefaults GetInitialDefaults(int index)
        {
            EnsureAngleCache();
            if (_initialDefaults != null && index >= 0 && index < _initialDefaults.Length)
            {
                return _initialDefaults[index];
            }

            return new PlanetInitialDefaults(0f, 0f, Vector3.one);
        }

        public event Action<int> OnPlanetOrbitParametersChanged;

        private void Awake()
        {
            CaptureInitialDefaultsIfNeeded(forceRecapture: false);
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
            ClearCustomPlanets();
            OnPlanetOrbitParametersChanged = null;
        }

        public void Configure(PlanetOrbitEntry[] orbitEntries, Transform sunTransform = null, float sunSpinSpeed = 4f)
        {
            entries = orbitEntries ?? Array.Empty<PlanetOrbitEntry>();
            sunVisualTransform = sunTransform;
            sunSpinDegPerSec = sunSpinSpeed;
            _hasCachedInitialDefaults = false;
            _anglesInitialized = false;
            CaptureInitialDefaultsIfNeeded(forceRecapture: true);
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
        /// Resets all planets cleanly back to their initial configured orbital phase angles
        /// without overwriting cached creator initial scales or multipliers.
        /// </summary>
        public void ResetToInitialAngles()
        {
            EnsureAngleCache();
            int count = entries != null ? entries.Length : 0;
            for (int i = 0; i < count; i++)
            {
                if (_hasCachedInitialDefaults && i < _initialDefaults.Length)
                {
                    _orbitAnglesDeg[i] = _initialDefaults[i].InitialOrbitAngleDegrees;
                }
                else
                {
                    OrbitalPlanetDefinition def = entries[i].definition;
                    _orbitAnglesDeg[i] = def != null ? Mathf.Repeat(def.InitialOrbitAngleDegrees, 360f) : 0f;
                }
            }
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
        /// Restores all runtime-only Creator overrides back to the initial defaults cached in Awake().
        /// </summary>
        public void ResetAllCreatorOverrides()
        {
            CaptureInitialDefaultsIfNeeded(forceRecapture: false);
            EnsureAngleCache();
            ClearCustomPlanets();
            int count = entries.Length;
            for (int i = 0; i < count; i++)
            {
                PlanetInitialDefaults defaults = HasCachedInitialDefaults
                    ? _initialDefaults[i]
                    : new PlanetInitialDefaults(0f, 0f, _baseVisualScales[i]);

                _desiredRadiusMultipliers[i] = defaults.DefaultRadiusMultiplier;
                _inclinationOffsetsDeg[i] = defaults.DefaultInclinationDeg;
                _cosInclinations[i] = 1f;
                _sinInclinations[i] = 0f;
                _planetOrbitSpeedMultipliers[i] = defaults.DefaultOrbitSpeedMultiplier;
                _planetSpinSpeedMultipliers[i] = defaults.DefaultSpinSpeedMultiplier;
                _planetScaleMultipliers[i] = defaults.DefaultVisualScaleMultiplier;
                _baseVisualScales[i] = defaults.BaseVisualScale;
                if (entries[i].spinNode != null)
                {
                    entries[i].spinNode.localScale = defaults.BaseVisualScale;
                }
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
            CaptureInitialDefaultsIfNeeded(forceRecapture: false);
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length)
            {
                return;
            }

            PlanetInitialDefaults defaults = HasCachedInitialDefaults
                ? _initialDefaults[index]
                : new PlanetInitialDefaults(0f, 0f, _baseVisualScales[index]);

            _desiredRadiusMultipliers[index] = defaults.DefaultRadiusMultiplier;
            _inclinationOffsetsDeg[index] = defaults.DefaultInclinationDeg;
            _cosInclinations[index] = 1f;
            _sinInclinations[index] = 0f;
            _planetOrbitSpeedMultipliers[index] = defaults.DefaultOrbitSpeedMultiplier;
            _planetSpinSpeedMultipliers[index] = defaults.DefaultSpinSpeedMultiplier;
            _planetScaleMultipliers[index] = defaults.DefaultVisualScaleMultiplier;
            _baseVisualScales[index] = defaults.BaseVisualScale;
            if (entries[index].spinNode != null)
            {
                entries[index].spinNode.localScale = defaults.BaseVisualScale;
            }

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

        public void SetPlanetVisualScaleMultiplier(int index, float multiplier)
        {
            EnsureAngleCache();
            if (index < 0 || index >= entries.Length || float.IsNaN(multiplier) || float.IsInfinity(multiplier))
            {
                return;
            }

            float clamped = Mathf.Clamp(multiplier, MinVisualScaleMultiplier, MaxVisualScaleMultiplier);
            _planetScaleMultipliers[index] = clamped;
            if (entries[index].spinNode != null)
            {
                entries[index].spinNode.localScale = _baseVisualScales[index] * clamped;
            }
            OnPlanetOrbitParametersChanged?.Invoke(index);
        }

        public float GetPlanetVisualScaleMultiplier(int index)
        {
            EnsureAngleCache();
            return index >= 0 && index < entries.Length ? _planetScaleMultipliers[index] : 1f;
        }

        public bool SpawnCustomPlanet()
        {
            if (_customPlanets.Count >= MaxCustomPlanets)
            {
                return false;
            }

            int idx = _customPlanets.Count;
            float radius = 9.95f + idx * 0.70f;
            float diameter = 0.28f + (idx % 2) * 0.08f;
            float startAngle = 28f + idx * 82f;
            float angSpeed = 9.5f - idx * 1.4f;
            float spinSpeed = 18f + idx * 4f;
            Color color = CustomPlanetColors[idx % CustomPlanetColors.Length];

            var rootGo = new GameObject($"HanhTinhTuyChinh_{idx + 1}");
            rootGo.transform.SetParent(transform, false);

            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "KhoiHanhTinh";
            sphere.transform.SetParent(rootGo.transform, false);
            sphere.transform.localScale = Vector3.one * diameter;
            Collider col = sphere.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            Material planetMat = null;
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (litShader != null)
            {
                planetMat = new Material(litShader)
                {
                    name = $"CustomPlanetMat_{idx + 1}",
                    color = color
                };
                var mr = sphere.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = planetMat;
            }

            var lineGo = new GameObject($"QuyDaoTuyChinh_{idx + 1}");
            lineGo.transform.SetParent(transform, false);
            var lr = lineGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = OrbitLineSegments;
            lr.startWidth = 0.018f;
            lr.endWidth = 0.018f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;

            Material lineMat = null;
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? litShader;
            if (unlitShader != null)
            {
                lineMat = new Material(unlitShader)
                {
                    name = $"CustomOrbitMat_{idx + 1}",
                    color = new Color(0.22f, 0.74f, 0.97f, 0.75f)
                };
                lr.sharedMaterial = lineMat;
            }

            if (_cachedLinePositions == null || _cachedLinePositions.Length != OrbitLineSegments)
            {
                _cachedLinePositions = new Vector3[OrbitLineSegments];
            }
            for (int s = 0; s < OrbitLineSegments; s++)
            {
                _cachedLinePositions[s] = new Vector3(UnitOrbitSin[s] * radius, 0f, UnitOrbitCos[s] * radius);
            }
            lr.SetPositions(_cachedLinePositions);

            float startRad = startAngle * Mathf.Deg2Rad;
            rootGo.transform.localPosition = new Vector3(Mathf.Sin(startRad) * radius, 0f, Mathf.Cos(startRad) * radius);

            _customPlanets.Add(new CustomPlanetEntry
            {
                Root = rootGo,
                Visual = sphere.transform,
                OrbitLine = lr,
                PlanetMat = planetMat,
                LineMat = lineMat,
                OrbitRadius = radius,
                OrbitAngleDeg = startAngle,
                AngularSpeedDegPerSec = angSpeed,
                SpinSpeedDegPerSec = spinSpeed
            });

            return true;
        }

        public void ClearCustomPlanets()
        {
            for (int i = 0; i < _customPlanets.Count; i++)
            {
                CustomPlanetEntry entry = _customPlanets[i];
                if (entry == null) continue;
                if (entry.Root != null)
                {
                    if (Application.isPlaying) Destroy(entry.Root);
                    else DestroyImmediate(entry.Root);
                }
                if (entry.OrbitLine != null && entry.OrbitLine.gameObject != null)
                {
                    if (Application.isPlaying) Destroy(entry.OrbitLine.gameObject);
                    else DestroyImmediate(entry.OrbitLine.gameObject);
                }
                if (entry.PlanetMat != null) DestroyImmediate(entry.PlanetMat);
                if (entry.LineMat != null) DestroyImmediate(entry.LineMat);
            }
            _customPlanets.Clear();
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

            for (int i = 0; i < _customPlanets.Count; i++)
            {
                CustomPlanetEntry cp = _customPlanets[i];
                if (cp == null || cp.Root == null) continue;
                cp.OrbitAngleDeg = Mathf.Repeat(cp.OrbitAngleDeg + cp.AngularSpeedDegPerSec * orbitSpeedMultiplier * deltaTime, 360f);
                float rad = cp.OrbitAngleDeg * Mathf.Deg2Rad;
                cp.Root.transform.localPosition = new Vector3(Mathf.Sin(rad) * cp.OrbitRadius, 0f, Mathf.Cos(rad) * cp.OrbitRadius);
                if (cp.Visual != null)
                {
                    cp.Visual.Rotate(0f, cp.SpinSpeedDegPerSec * spinSpeedMultiplier * deltaTime, 0f, Space.Self);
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

        private void CaptureInitialDefaultsIfNeeded(bool forceRecapture)
        {
            int count = entries != null ? entries.Length : 0;
            if (!forceRecapture && _hasCachedInitialDefaults && _initialDefaults != null && _initialDefaults.Length == count)
            {
                return;
            }

            _initialDefaults = count > 0 ? new PlanetInitialDefaults[count] : Array.Empty<PlanetInitialDefaults>();
            for (int i = 0; i < count; i++)
            {
                OrbitalPlanetDefinition def = entries[i].definition;
                float baseRadius = def != null ? def.CompressedOrbitRadiusMeters : 0f;
                float initialAngle = def != null ? Mathf.Repeat(def.InitialOrbitAngleDegrees, 360f) : 0f;
                Vector3 baseScale = entries[i].spinNode != null ? entries[i].spinNode.localScale : Vector3.one;
                _initialDefaults[i] = new PlanetInitialDefaults(baseRadius, initialAngle, baseScale);
            }

            _hasCachedInitialDefaults = count > 0;
        }

        private void EnsureAngleCache()
        {
            CaptureInitialDefaultsIfNeeded(forceRecapture: false);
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
            _planetScaleMultipliers = count > 0 ? new float[count] : Array.Empty<float>();
            _baseVisualScales = count > 0 ? new Vector3[count] : Array.Empty<Vector3>();

            if (_cachedLinePositions == null || _cachedLinePositions.Length != OrbitLineSegments)
            {
                _cachedLinePositions = new Vector3[OrbitLineSegments];
            }

            for (int i = 0; i < count; i++)
            {
                PlanetInitialDefaults d = _initialDefaults[i];
                _orbitAnglesDeg[i] = d.InitialOrbitAngleDegrees;
                _desiredRadiusMultipliers[i] = d.DefaultRadiusMultiplier;
                _effectiveRadiiMeters[i] = d.BaseOrbitRadiusMeters;
                _inclinationOffsetsDeg[i] = d.DefaultInclinationDeg;
                _cosInclinations[i] = 1f;
                _sinInclinations[i] = 0f;
                _planetOrbitSpeedMultipliers[i] = d.DefaultOrbitSpeedMultiplier;
                _planetSpinSpeedMultipliers[i] = d.DefaultSpinSpeedMultiplier;
                _planetScaleMultipliers[i] = d.DefaultVisualScaleMultiplier;
                _baseVisualScales[i] = d.BaseVisualScale;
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
