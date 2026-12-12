using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    /// <summary>
    /// Synchronized auto-fading VR subtitle bar sitting above the observation railing
    /// (independent of the right-side exhibit placard so it stays visible during Sightseeing Mode).
    /// Reads live narration time from <see cref="VRAudioTourController"/> or <see cref="AudioSource"/>,
    /// fades smoothly to alpha 1.0 over 0.25s while speaking, fades smoothly out over 0.30s on pause,
    /// completion, or silence gaps exceeding 0.8s, animates speaker icon pulse + line progress bar,
    /// and never blocks Gaze raycasts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRAutoSubtitleManager : MonoBehaviour
    {
        [Header("Playback Sources")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private VRAudioTourController audioTourController;

        [Header("Subtitle Track")]
        [SerializeField] private SubtitleTrackAsset optionalTrackAsset;
        [SerializeField] private SubtitleTrackData subtitleTrack;

        [Header("Independent Lower HUD")]
        [SerializeField] private CanvasGroup subtitleCanvasGroup;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private RectTransform speakerIcon;
        [SerializeField] private Image lineProgressBar;

        [Header("Auto-Fade & Pulse Timing")]
        [SerializeField] private float fadeInDuration = 0.25f;
        [SerializeField] private float fadeOutDuration = 0.30f;
        [SerializeField] private float silenceGapFadeThreshold = 0.8f;
        [SerializeField] private float speakerPulseSpeed = 5.5f;
        [SerializeField] private float speakerPulseAmount = 0.14f;
        [SerializeField] private string textPrefix = "Phụ đề: ";

        private readonly List<Graphic> _cachedRayGraphics = new List<Graphic>(8);
        private Vector3 _speakerBaseScale = Vector3.one;
        private bool _hasCapturedSpeakerScale;
        private bool _hasCachedRayGraphics;
        private float _pulsePhase;
        private string _lastRawLineText;

        public bool IsSpeaking { get; private set; }
        public float CurrentAlpha => subtitleCanvasGroup != null ? subtitleCanvasGroup.alpha : 0f;
        public bool IsVisible => CurrentAlpha > 0.01f;
        public float CurrentLineProgress { get; private set; }
        public string CurrentLineText => _lastRawLineText ?? string.Empty;
        public SubtitleTrackData CurrentTrack => subtitleTrack != null && subtitleTrack.HasSubtitles
            ? subtitleTrack
            : (optionalTrackAsset != null ? optionalTrackAsset.Track : null);

        public CanvasGroup SubtitleCanvasGroup => subtitleCanvasGroup;
        public TMP_Text SubtitleText => subtitleText;
        public RectTransform SpeakerIcon => speakerIcon;
        public Image LineProgressBar => lineProgressBar;

        private void Awake()
        {
            EnsureInitialized();
            EnforceNonBlockingGaze();
            if (subtitleCanvasGroup != null)
            {
                subtitleCanvasGroup.alpha = 0f;
            }
            if (lineProgressBar != null)
            {
                lineProgressBar.fillAmount = 0f;
            }
        }

        private void OnEnable()
        {
            EnsureInitialized();
            EnforceNonBlockingGaze();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (dt > 0f)
            {
                Tick(dt);
            }
        }

        public void Configure(
            AudioSource source,
            VRAudioTourController tourController,
            CanvasGroup canvasGroup,
            TMP_Text text,
            RectTransform speakerIconRect,
            Image progressBar,
            string prefix = "Phụ đề: ")
        {
            audioSource = source;
            audioTourController = tourController;
            subtitleCanvasGroup = canvasGroup;
            subtitleText = text;
            speakerIcon = speakerIconRect;
            lineProgressBar = progressBar;
            textPrefix = prefix ?? string.Empty;

            _hasCapturedSpeakerScale = false;
            _hasCachedRayGraphics = false;
            EnsureInitialized();
            EnforceNonBlockingGaze();

            if (lineProgressBar != null)
            {
                lineProgressBar.type = Image.Type.Filled;
                lineProgressBar.fillMethod = Image.FillMethod.Horizontal;
                lineProgressBar.fillOrigin = (int)Image.OriginHorizontal.Left;
                lineProgressBar.fillAmount = 0f;
            }
        }

        public void LoadTrack(SubtitleTrackData track, bool resetFadeImmediate = false)
        {
            subtitleTrack = track;
            CurrentLineProgress = 0f;
            IsSpeaking = false;

            if (lineProgressBar != null)
            {
                lineProgressBar.fillAmount = 0f;
            }

            if (track != null && track.TryGetLineAtTime(0f, out SubtitleLine initialLine, out _, out _))
            {
                SetDisplayedLine(initialLine.text);
            }
            else
            {
                _lastRawLineText = null;
                if (subtitleText != null)
                {
                    subtitleText.text = string.Empty;
                }
            }

            if (resetFadeImmediate && subtitleCanvasGroup != null)
            {
                subtitleCanvasGroup.alpha = 0f;
            }

            ResetSpeakerScale();
        }

        public void LoadTrack(SubtitleTrackAsset asset, bool resetFadeImmediate = false)
        {
            optionalTrackAsset = asset;
            LoadTrack(asset != null ? asset.Track : null, resetFadeImmediate);
        }

        public void LoadTrackFromJson(string json, bool resetFadeImmediate = false)
        {
            LoadTrack(SubtitleTrackData.FromJson(json), resetFadeImmediate);
        }

        public void ClearTrack(bool immediate = false)
        {
            IsSpeaking = false;
            CurrentLineProgress = 0f;
            if (lineProgressBar != null)
            {
                lineProgressBar.fillAmount = 0f;
            }

            if (immediate && subtitleCanvasGroup != null)
            {
                subtitleCanvasGroup.alpha = 0f;
            }

            ResetSpeakerScale();
        }

        /// <summary>
        /// Stops active subtitle playback and fades the subtitle bar cleanly to alpha 0
        /// (used when switching planets before loading the next destination's subtitle track).
        /// </summary>
        public void FadeOutAndClear(bool immediate = false)
        {
            subtitleTrack = null;
            optionalTrackAsset = null;
            _lastRawLineText = null;
            if (immediate && subtitleText != null)
            {
                subtitleText.text = string.Empty;
            }
            ClearTrack(immediate);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            bool isPlaying = false;
            float currentTime = 0f;

            if (audioTourController != null)
            {
                isPlaying = audioTourController.IsPlaying;
                currentTime = audioTourController.CurrentTimeSeconds;
            }
            else if (audioSource != null)
            {
                isPlaying = audioSource.isPlaying;
                currentTime = audioSource.time;
            }

            EvaluateAtPlaybackState(isPlaying, currentTime, deltaTime);
        }

        private void EvaluateAtPlaybackState(bool isPlaying, float currentTime, float deltaTime)
        {
            EnsureInitialized();
            EnforceNonBlockingGaze();

            SubtitleTrackData track = CurrentTrack;
            float targetAlpha = 0f;

            if (isPlaying && track != null && track.HasSubtitles)
            {
                if (track.TryGetLineAtTime(currentTime, out SubtitleLine line, out float lineProgress, out float silenceGap))
                {
                    IsSpeaking = true;
                    CurrentLineProgress = lineProgress;
                    SetDisplayedLine(line.text);
                    if (lineProgressBar != null)
                    {
                        lineProgressBar.fillAmount = lineProgress;
                    }
                    targetAlpha = 1f;
                }
                else
                {
                    IsSpeaking = false;
                    targetAlpha = silenceGap > silenceGapFadeThreshold ? 0f : 1f;
                }
            }
            else
            {
                IsSpeaking = false;
                if (!isPlaying && track == null && lineProgressBar != null)
                {
                    lineProgressBar.fillAmount = 0f;
                }
                targetAlpha = 0f;
            }

            if (subtitleCanvasGroup != null)
            {
                float speed = targetAlpha > subtitleCanvasGroup.alpha
                    ? 1f / Mathf.Max(0.05f, fadeInDuration)
                    : 1f / Mathf.Max(0.05f, fadeOutDuration);
                subtitleCanvasGroup.alpha = Mathf.MoveTowards(subtitleCanvasGroup.alpha, targetAlpha, speed * deltaTime);
            }

            UpdateSpeakerPulse(deltaTime);
        }

        private void EnsureInitialized()
        {
            if (subtitleCanvasGroup == null)
            {
                subtitleCanvasGroup = GetComponent<CanvasGroup>();
            }

            if (!_hasCapturedSpeakerScale && speakerIcon != null)
            {
                _speakerBaseScale = speakerIcon.localScale;
                _hasCapturedSpeakerScale = true;
            }
        }

        private void EnforceNonBlockingGaze()
        {
            if (subtitleCanvasGroup != null)
            {
                subtitleCanvasGroup.blocksRaycasts = false;
                subtitleCanvasGroup.interactable = false;

                if (!_hasCachedRayGraphics)
                {
                    _cachedRayGraphics.Clear();
                    subtitleCanvasGroup.GetComponentsInChildren<Graphic>(includeInactive: true, _cachedRayGraphics);
                    _hasCachedRayGraphics = true;
                }

                for (int i = 0; i < _cachedRayGraphics.Count; i++)
                {
                    Graphic g = _cachedRayGraphics[i];
                    if (g != null && g.raycastTarget)
                    {
                        g.raycastTarget = false;
                    }
                }
            }

            if (subtitleText != null && subtitleText.raycastTarget)
            {
                subtitleText.raycastTarget = false;
            }

            if (lineProgressBar != null && lineProgressBar.raycastTarget)
            {
                lineProgressBar.raycastTarget = false;
            }
        }

        private void SetDisplayedLine(string rawLine)
        {
            string normalized = rawLine != null ? rawLine.Trim() : string.Empty;
            if (string.Equals(normalized, _lastRawLineText, System.StringComparison.Ordinal))
            {
                return;
            }

            _lastRawLineText = normalized;
            if (subtitleText != null)
            {
                subtitleText.text = string.IsNullOrEmpty(normalized)
                    ? string.Empty
                    : (string.IsNullOrEmpty(textPrefix) ? normalized : string.Concat(textPrefix, normalized));
            }
        }

        private void UpdateSpeakerPulse(float dt)
        {
            if (speakerIcon == null)
            {
                return;
            }

            if (IsSpeaking)
            {
                _pulsePhase = (_pulsePhase + dt * speakerPulseSpeed) % (Mathf.PI * 200f);
                float wave = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);
                float scale = 1f + speakerPulseAmount * wave;
                speakerIcon.localScale = _speakerBaseScale * scale;
            }
            else
            {
                speakerIcon.localScale = Vector3.MoveTowards(speakerIcon.localScale, _speakerBaseScale, dt * 4f);
            }
        }

        private void ResetSpeakerScale()
        {
            if (_hasCapturedSpeakerScale && speakerIcon != null)
            {
                speakerIcon.localScale = _speakerBaseScale;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void TickWithExternalPlaybackForTests(bool isPlaying, float currentTime, float deltaTime) =>
            EvaluateAtPlaybackState(isPlaying, currentTime, deltaTime);
#endif
    }
}
