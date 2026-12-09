using System;
using UnityEngine;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Lightweight head-mounted VR fade curtain producing comfortable ~0.48s black transitions
    /// between Solar System Hub and Space Journey destinations/viewpoints without camera motion,
    /// heavy post-processing, or coroutine allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalJourneyTransition : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private enum FadePhase
        {
            Idle = 0,
            FadingOut = 1,
            FadingIn = 2
        }

        [Header("Fade Curtain Renderer")]
        [SerializeField] private Renderer curtainRenderer;
        [SerializeField, Range(0.10f, 0.60f)] private float fadeOutSeconds = 0.22f;
        [SerializeField, Range(0.10f, 0.60f)] private float fadeInSeconds = 0.26f;

        private MaterialPropertyBlock _propBlock;
        private FadePhase _phase = FadePhase.Idle;
        private float _alpha;
        private Action _midpointAction;
        private Action _completedAction;

        public bool IsTransitioning => _phase != FadePhase.Idle;
        public float CurrentAlpha => _alpha;
        public float TotalDurationSeconds => fadeOutSeconds + fadeInSeconds;

        private void Awake()
        {
            ApplyAlpha(0f);
        }

        private void OnDisable()
        {
            CancelImmediate();
        }

        public void Configure(Renderer fadeRenderer, float fadeOutDuration = 0.22f, float fadeInDuration = 0.26f)
        {
            curtainRenderer = fadeRenderer;
            fadeOutSeconds = Mathf.Clamp(fadeOutDuration, 0.10f, 0.60f);
            fadeInSeconds = Mathf.Clamp(fadeInDuration, 0.10f, 0.60f);
            ApplyAlpha(0f);
        }

        public void BeginTransition(Action onMidpoint, Action onCompleted = null, bool immediate = false)
        {
            if (immediate)
            {
                CancelImmediate();
                onMidpoint?.Invoke();
                onCompleted?.Invoke();
                return;
            }

            _midpointAction = onMidpoint;
            _completedAction = onCompleted;
            _phase = FadePhase.FadingOut;
            // Start cleanly from current alpha if an overlapping request occurs
            ApplyAlpha(_alpha);
        }

        public void Tick(float deltaTime)
        {
            if (_phase == FadePhase.Idle)
            {
                return;
            }

            float dt = Mathf.Max(0f, deltaTime);

            if (_phase == FadePhase.FadingOut)
            {
                float step = dt / Mathf.Max(0.05f, fadeOutSeconds);
                _alpha = Mathf.MoveTowards(_alpha, 1f, step);
                ApplyAlpha(_alpha);

                if (_alpha >= 0.999f)
                {
                    _alpha = 1f;
                    ApplyAlpha(1f);

                    Action mid = _midpointAction;
                    _midpointAction = null;
                    _phase = FadePhase.FadingIn;
                    mid?.Invoke();
                }

                return;
            }

            if (_phase == FadePhase.FadingIn)
            {
                float step = dt / Mathf.Max(0.05f, fadeInSeconds);
                _alpha = Mathf.MoveTowards(_alpha, 0f, step);
                ApplyAlpha(_alpha);

                if (_alpha <= 0.001f)
                {
                    _alpha = 0f;
                    ApplyAlpha(0f);
                    _phase = FadePhase.Idle;

                    Action done = _completedAction;
                    _completedAction = null;
                    done?.Invoke();
                }
            }
        }

        public void CancelImmediate()
        {
            _phase = FadePhase.Idle;
            _midpointAction = null;
            _completedAction = null;
            ApplyAlpha(0f);
        }

        private void ApplyAlpha(float alpha)
        {
            _alpha = Mathf.Clamp01(alpha);

            if (curtainRenderer == null)
            {
                return;
            }

            bool visible = _alpha > 0.001f;
            if (curtainRenderer.enabled != visible)
            {
                curtainRenderer.enabled = visible;
            }

            if (!visible)
            {
                return;
            }

            if (_propBlock == null)
            {
                _propBlock = new MaterialPropertyBlock();
            }

            curtainRenderer.GetPropertyBlock(_propBlock);
            Color blackAlpha = new Color(0f, 0f, 0f, _alpha);
            _propBlock.SetColor(BaseColorId, blackAlpha);
            _propBlock.SetColor(ColorId, blackAlpha);
            curtainRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
