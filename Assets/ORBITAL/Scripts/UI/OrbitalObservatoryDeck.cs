using System;
using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Procedural/static Floating Orbital Observatory Deck ("Trạm Đón Khách") surrounding
    /// the start position in <c>KhongGianVR</c>: dark navy platform, subtle glowing cyan
    /// circular floor guides, and a curved panoramic structural railing in front without
    /// blocking 360-degree walking locomotion.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalObservatoryDeck : MonoBehaviour
    {
        private static readonly Color DeckBaseColor = new Color(0.035f, 0.065f, 0.125f, 0.92f);
        private static readonly Color CyanGlowColor = new Color(0.22f, 0.74f, 0.97f, 0.95f);
        private static readonly Color RailMetalColor = new Color(0.11f, 0.18f, 0.28f, 1f);

        [Header("Deck Geometry")]
        [SerializeField] private float deckRadius = 3.45f;
        [SerializeField] private float railingRadius = 3.25f;
        [SerializeField] private float railingHeight = 0.90f;
        [SerializeField] private float railingArcDegrees = 116f;
        [SerializeField] private int arcSegments = 28;

        [Header("Ambient Museum Polish")]
        [SerializeField] private Material ambientDustMaterial;

        private Material _deckMat;
        private Material _glowMat;
        private Material _railMat;
        private Material _runtimeDustMat;

        private void Awake()
        {
            if (transform.childCount == 0)
            {
                BuildDeckGeometry();
            }
        }

        private void OnDestroy()
        {
            if (_deckMat != null) DestroyImmediate(_deckMat);
            if (_glowMat != null) DestroyImmediate(_glowMat);
            if (_railMat != null) DestroyImmediate(_railMat);
            if (_runtimeDustMat != null) DestroyImmediate(_runtimeDustMat);
        }

        public void SetAmbientDustMaterial(Material dustMat)
        {
            ambientDustMaterial = dustMat;
        }

        /// <summary>
        /// Rebuilds the observatory deck children cleanly (usable both in Editor and runtime).
        /// </summary>
        public void BuildDeckGeometry()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (Application.isPlaying)
                {
                    Destroy(child.gameObject);
                }
                else
                {
                    DestroyImmediate(child.gameObject);
                }
            }

            EnsureMaterials();

            // 1. Subtle circular deck base plate (non-blocking, flush just above Y=0)
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "SanTramDonKhach";
            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = new Vector3(0f, -0.025f, 0f);
            disc.transform.localScale = new Vector3(deckRadius * 2f, 0.02f, deckRadius * 2f);
            RemoveCollider(disc);
            ApplyMaterial(disc, _deckMat);

            // 2. Concentric glowing cyan floor guide rings
            CreateFloorRing("VongDanSan_Trong", 1.35f, 0.028f, 0.008f);
            CreateFloorRing("VongDanSan_Giua", 2.35f, 0.024f, 0.008f);
            CreateFloorRing("VongDanSan_Ngoai", railingRadius, 0.036f, 0.010f);

            // 3. Radial floor guide lines (45 deg intervals in front hemisphere)
            float[] radialAngles = { -60f, -30f, 0f, 30f, 60f };
            for (int i = 0; i < radialAngles.Length; i++)
            {
                CreateRadialGuide($"TiaDanSan_{i}", radialAngles[i], 1.35f, railingRadius, 0.022f);
            }

            // 4. Curved panoramic structural railing (front arc only so sides/back stay open)
            BuildCurvedRailing();

            // 5. Lightweight slow-drifting faint cyan dust near observation railing
            BuildAmbientDustParticles();
        }

        private void BuildAmbientDustParticles()
        {
            var dustGo = new GameObject("HatBuiAnhSangBaoTang");
            dustGo.transform.SetParent(transform, false);
            dustGo.transform.localPosition = new Vector3(0f, railingHeight + 0.35f, railingRadius * 0.72f);

            var ps = dustGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 8.0f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = 8.0f;
            main.startSpeed = 0.04f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.030f);
            main.startColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.24f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 28;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 3.5f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(4.4f, 0.85f, 1.3f);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(56f / 255f, 189f / 255f, 248f / 255f), 0f),
                    new GradientColorKey(new Color(34f / 255f, 211f / 255f, 238f / 255f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.25f),
                    new GradientAlphaKey(1f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var psRenderer = dustGo.GetComponent<ParticleSystemRenderer>();
            if (psRenderer != null)
            {
                psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psRenderer.receiveShadows = false;
                psRenderer.sharedMaterial = ambientDustMaterial != null ? ambientDustMaterial : _runtimeDustMat;
            }
        }

        private void CreateFloorRing(string objName, float radius, float width, float yOffset)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 64;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = _glowMat;

            for (int i = 0; i < 64; i++)
            {
                float rad = (i / 64f) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Sin(rad) * radius, yOffset, Mathf.Cos(rad) * radius));
            }
        }

        private void CreateRadialGuide(string objName, float angleDeg, float startR, float endR, float width)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = false;
            lr.positionCount = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = _glowMat;

            float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            lr.SetPosition(0, dir * startR + Vector3.up * 0.008f);
            lr.SetPosition(1, dir * endR + Vector3.up * 0.008f);
        }

        private void BuildCurvedRailing()
        {
            var railRoot = new GameObject("LanCanDaiQuanSat");
            railRoot.transform.SetParent(transform, false);

            // Top glowing cyan handrail
            CreateArcLine(railRoot.transform, "ThanhTayVinTren", railingRadius, railingHeight, 0.038f);
            // Mid structural rail
            CreateArcLine(railRoot.transform, "ThanhGiua", railingRadius, railingHeight * 0.52f, 0.022f);

            // Vertical structural posts along the arc
            int postCount = 7;
            float halfArc = railingArcDegrees * 0.5f;
            for (int i = 0; i < postCount; i++)
            {
                float t = postCount == 1 ? 0.5f : i / (float)(postCount - 1);
                float angleDeg = Mathf.Lerp(-halfArc, halfArc, t);
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Sin(rad) * railingRadius, railingHeight * 0.5f, Mathf.Cos(rad) * railingRadius);

                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = $"TruLanCan_{i}";
                post.transform.SetParent(railRoot.transform, false);
                post.transform.localPosition = pos;
                post.transform.localScale = new Vector3(0.045f, railingHeight * 0.5f, 0.045f);
                RemoveCollider(post);
                ApplyMaterial(post, _railMat);
            }
        }

        private void CreateArcLine(Transform parent, string objName, float radius, float height, float width)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = false;
            lr.positionCount = arcSegments + 1;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = _glowMat;

            float halfArc = railingArcDegrees * 0.5f;
            for (int i = 0; i <= arcSegments; i++)
            {
                float t = i / (float)arcSegments;
                float rad = Mathf.Lerp(-halfArc, halfArc, t) * Mathf.Deg2Rad;
                lr.SetPosition(i, new Vector3(Mathf.Sin(rad) * radius, height, Mathf.Cos(rad) * radius));
            }
        }

        private void EnsureMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? urpLit;

            if (_deckMat == null && urpLit != null)
            {
                _deckMat = new Material(urpLit)
                {
                    name = "ObservatoryDeckMat",
                    color = DeckBaseColor
                };
                _deckMat.SetFloat("_Smoothness", 0.55f);
                _deckMat.SetFloat("_Metallic", 0.25f);
            }

            if (_railMat == null && urpLit != null)
            {
                _railMat = new Material(urpLit)
                {
                    name = "ObservatoryRailMat",
                    color = RailMetalColor
                };
                _railMat.SetFloat("_Smoothness", 0.7f);
                _railMat.SetFloat("_Metallic", 0.6f);
            }

            if (_glowMat == null && unlit != null)
            {
                _glowMat = new Material(unlit)
                {
                    name = "ObservatoryCyanGlowMat",
                    color = CyanGlowColor
                };
            }

            if (ambientDustMaterial == null && _runtimeDustMat == null)
            {
                Shader dustShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Particles/Standard Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (dustShader != null)
                {
                    _runtimeDustMat = new Material(dustShader)
                    {
                        name = "ObservatoryAmbientDustMat",
                        color = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.28f)
                    };
                }
            }
        }

        private static void ApplyMaterial(GameObject go, Material mat)
        {
            if (go == null || mat == null) return;
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
        }
    }
}
