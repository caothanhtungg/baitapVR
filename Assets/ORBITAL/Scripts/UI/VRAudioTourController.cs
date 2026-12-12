using System;
using ORBITAL.Gaze;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.UI
{
    public enum AudioTourPlaybackState
    {
        Idle,
        Playing,
        Paused
    }

    /// <summary>
    /// Play/Pause state machine for Museum Planet Audio Guide in World-Space VR.
    /// Synchronizes glowing cyan/dark-glass Play/Pause button styling, icon swap,
    /// animated equalizer bars, horizontal bottom progress bar, top <c>ĐANG PHÁT • MM:SS / MM:SS</c>
    /// status pill fade, and timestamped Vietnamese subtitles without per-frame GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRAudioTourController : MonoBehaviour
    {
        public const string PlayingLabel = "TẠM DỪNG";
        public const string IdleLabel = "NGHE THUYẾT MINH";
        private const float DefaultFallbackSeconds = 12f;

        [Header("Audio Source")]
        [SerializeField] private AudioSource audioSource;

        [Header("Play / Pause Button UI")]
        [SerializeField] private OrbitalGazeActionButton playPauseGazeButton;
        [SerializeField] private Button playPauseButton;
        [SerializeField] private Image buttonBackground;
        [SerializeField] private Outline buttonBorderOutline;
        [SerializeField] private TMP_Text buttonLabel;
        [SerializeField] private Image buttonIcon;
        [SerializeField] private Sprite playIconSprite;
        [SerializeField] private Sprite pauseIconSprite;
        [SerializeField] private RectTransform[] waveformBars = Array.Empty<RectTransform>();
        [SerializeField] private Image progressFill;

        [Header("Top Status Pill & Subtitle Sync")]
        [SerializeField] private CanvasGroup statusPill;
        [SerializeField] private TMP_Text statusPillText;
        [SerializeField] private CanvasGroup subtitleCanvasGroup;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private VRAutoSubtitleManager subtitleManager;

        [Header("Visual Styling & Timing")]
        [SerializeField] private Color playingFillColor = new Color(34f / 255f, 211f / 255f, 238f / 255f, 0.96f);
        [SerializeField] private Color playingBorderColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 1f);
        [SerializeField] private Color playingContentColor = new Color(11f / 255f, 19f / 255f, 36f / 255f, 1f);
        [SerializeField] private Color idleFillColor = new Color(15f / 255f, 23f / 255f, 42f / 255f, 0.75f);
        [SerializeField] private Color idleBorderColor = new Color(56f / 255f, 189f / 255f, 248f / 255f, 0.55f);
        [SerializeField] private Color idleContentColor = Color.white;
        [SerializeField] private float fadeInDuration = 0.25f;
        [SerializeField] private float fadeOutDuration = 0.30f;
        [SerializeField] private float waveformBaseHeight = 6f;
        [SerializeField] private float waveformMaxHeight = 24f;
        [SerializeField] private float waveformAnimSpeed = 9f;

        private AudioTourPlaybackState _state = AudioTourPlaybackState.Idle;
        private AudioClip _currentClip;
        private SubtitleTrackData _currentSubtitles;
        private bool _trackHardwareAudio;
        private bool _wasPlaying;
        private float _virtualElapsed;
        private float _virtualTotalDuration = DefaultFallbackSeconds;
        private float _waveformPhase;
        private int _lastFormattedSec = -1;
        private int _lastFormattedTotalSec = -1;
        private string _lastDisplayedSubtitle;

        private OrbitalGazeActionButton _subscribedGaze;
        private Button _subscribedButton;

        public AudioTourPlaybackState State => _state;
        public bool IsPlaying => _state == AudioTourPlaybackState.Playing;
        public bool IsPaused => _state == AudioTourPlaybackState.Paused;
        public bool IsIdle => _state == AudioTourPlaybackState.Idle;
        public AudioClip CurrentClip => _currentClip;
        public SubtitleTrackData CurrentSubtitles => _currentSubtitles;
        public float TotalDurationSeconds => ResolveTotalDuration();
        public float CurrentTimeSeconds => ResolveCurrentTime();
        public float NormalizedProgress
        {
            get
            {
                float total = ResolveTotalDuration();
                return total > 0.001f ? Mathf.Clamp01(ResolveCurrentTime() / total) : 0f;
            }
        }

        public AudioSource AudioSource => audioSource;
        public OrbitalGazeActionButton PlayPauseGazeButton => playPauseGazeButton;
        public Button PlayPauseButton => playPauseButton;
        public TMP_Text ButtonLabel => buttonLabel;
        public Image ButtonIcon => buttonIcon;
        public Sprite PlayIconSprite => playIconSprite;
        public Sprite PauseIconSprite => pauseIconSprite;
        public Image ProgressFill => progressFill;
        public CanvasGroup StatusPill => statusPill;
        public TMP_Text StatusPillText => statusPillText;
        public CanvasGroup SubtitleCanvasGroup => subtitleCanvasGroup;
        public TMP_Text SubtitleText => subtitleText;
        public VRAutoSubtitleManager SubtitleManager => subtitleManager;
        public RectTransform[] WaveformBars => waveformBars;

        public event Action OnNarrationEnded;
        public event Action<AudioTourPlaybackState> OnPlaybackStateChanged;

        private void Awake()
        {
            ResolveFallbackReferences();
            ApplyVisualState(immediateFade: true);
        }

        private void OnEnable()
        {
            ResolveFallbackReferences();
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            StopAndReset();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnNarrationEnded = null;
            OnPlaybackStateChanged = null;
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
            OrbitalGazeActionButton gazeBtn,
            Button pointerBtn,
            Image bgImage,
            Outline borderOutline,
            TMP_Text label,
            Image icon,
            Sprite playSprite,
            Sprite pauseSprite,
            RectTransform[] eqBars,
            Image progressBarFill,
            CanvasGroup topStatusPill,
            TMP_Text topStatusText,
            CanvasGroup subCanvasGroup,
            TMP_Text subText,
            VRAutoSubtitleManager subManager = null)
        {
            Unsubscribe();

            audioSource = source;
            playPauseGazeButton = gazeBtn;
            playPauseButton = pointerBtn;
            buttonBackground = bgImage;
            buttonBorderOutline = borderOutline;
            buttonLabel = label;
            buttonIcon = icon;
            playIconSprite = playSprite;
            pauseIconSprite = pauseSprite;
            waveformBars = eqBars ?? Array.Empty<RectTransform>();
            progressFill = progressBarFill;
            statusPill = topStatusPill;
            statusPillText = topStatusText;
            subtitleCanvasGroup = subCanvasGroup;
            subtitleText = subText;
            if (subManager != null)
            {
                subtitleManager = subManager;
            }

            ResolveFallbackReferences();
            if (progressFill != null)
            {
                progressFill.type = Image.Type.Filled;
                progressFill.fillMethod = Image.FillMethod.Horizontal;
                progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            }

            if (isActiveAndEnabled)
            {
                Subscribe();
            }

            ApplyVisualState(immediateFade: true);
        }

        public void SetSubtitleManager(VRAutoSubtitleManager manager)
        {
            subtitleManager = manager;
        }

        public void LoadPlanetNarration(AudioClip clip, SubtitleTrackData subtitles, bool autoPlay)
        {
            ResolveFallbackReferences();

            if (audioSource != null)
            {
                audioSource.Stop();
                if (audioSource.clip != null)
                {
                    audioSource.time = 0f;
                }
                audioSource.clip = clip;
            }

            _currentClip = clip;
            _currentSubtitles = subtitles;
            _trackHardwareAudio = false;
            _wasPlaying = false;
            _virtualElapsed = 0f;
            _lastFormattedSec = -1;
            _lastFormattedTotalSec = -1;
            _lastDisplayedSubtitle = null;

            if (progressFill != null)
            {
                progressFill.fillAmount = 0f;
            }

            TransitionToState(AudioTourPlaybackState.Idle, immediateFade: !autoPlay);

            float subDuration = subtitles != null ? subtitles.TotalDuration : 0f;
            if (clip != null && clip.length > 0.01f)
            {
                _virtualTotalDuration = clip.length;
            }
            else if (subDuration > 0.01f)
            {
                _virtualTotalDuration = subDuration;
            }
            else
            {
                _virtualTotalDuration = DefaultFallbackSeconds;
            }

            UpdateSubtitleTextAtCurrentTime(force: true);

            bool hasContent = clip != null || (subtitles != null && subtitles.HasSubtitles);
            subtitleManager?.LoadTrack(subtitles, resetFadeImmediate: !autoPlay || !hasContent);
            if (autoPlay && hasContent)
            {
                PlayFromStart();
            }
            else
            {
                TransitionToState(AudioTourPlaybackState.Idle, immediateFade: true);
            }
        }

        public void TogglePlayPause()
        {
            if (_state == AudioTourPlaybackState.Playing)
            {
                PauseNarration();
            }
            else if (_state == AudioTourPlaybackState.Paused)
            {
                ResumeNarration();
            }
            else
            {
                PlayFromStart();
            }
        }

        public void PlayFromStart()
        {
            ResolveFallbackReferences();
            bool hasContent = _currentClip != null || (_currentSubtitles != null && _currentSubtitles.HasSubtitles);
            if (!hasContent)
            {
                TransitionToState(AudioTourPlaybackState.Idle, immediateFade: true);
                return;
            }

            _virtualElapsed = 0f;
            _trackHardwareAudio = false;

            if (audioSource != null && _currentClip != null)
            {
                audioSource.clip = _currentClip;
                audioSource.time = 0f;
                if (audioSource.enabled && audioSource.isActiveAndEnabled)
                {
                    audioSource.Play();
                    _trackHardwareAudio = Application.isPlaying && audioSource.isPlaying;
                }
            }

            _wasPlaying = true;
            UpdateSubtitleTextAtCurrentTime(force: true);
            TransitionToState(AudioTourPlaybackState.Playing, immediateFade: false);
        }

        public void PauseNarration()
        {
            if (_state != AudioTourPlaybackState.Playing)
            {
                return;
            }

            if (_trackHardwareAudio && audioSource != null)
            {
                _virtualElapsed = audioSource.time;
                audioSource.Pause();
            }

            _wasPlaying = false;
            TransitionToState(AudioTourPlaybackState.Paused, immediateFade: false);
        }

        public void ResumeNarration()
        {
            if (_state != AudioTourPlaybackState.Paused)
            {
                PlayFromStart();
                return;
            }

            _trackHardwareAudio = false;
            if (audioSource != null && _currentClip != null)
            {
                if (!ReferenceEquals(audioSource.clip, _currentClip))
                {
                    audioSource.clip = _currentClip;
                }

                if (audioSource.enabled && audioSource.isActiveAndEnabled)
                {
                    audioSource.UnPause();
                    if (!audioSource.isPlaying && _virtualElapsed > 0.01f && _virtualElapsed < _currentClip.length)
                    {
                        audioSource.time = _virtualElapsed;
                        audioSource.Play();
                    }
                    else if (!audioSource.isPlaying)
                    {
                        audioSource.Play();
                    }

                    _trackHardwareAudio = Application.isPlaying && audioSource.isPlaying;
                }
            }

            _wasPlaying = true;
            TransitionToState(AudioTourPlaybackState.Playing, immediateFade: false);
        }

        /// <summary>
        /// Immediately stops active narration playback, resets progressFill = 0, restores the button UI
        /// to Idle (NGHE THUYẾT MINH), and cleanly clears/fades the subtitle bar when switching planets.
        /// </summary>
        public void ResetForPlanetSwitch(bool fadeSubtitleSmoothly = true)
        {
            ResolveFallbackReferences();

            if (audioSource != null)
            {
                audioSource.Stop();
                if (audioSource.clip != null)
                {
                    audioSource.time = 0f;
                }
            }

            _trackHardwareAudio = false;
            _wasPlaying = false;
            _virtualElapsed = 0f;
            _lastFormattedSec = -1;
            _lastFormattedTotalSec = -1;

            if (progressFill != null)
            {
                progressFill.fillAmount = 0f;
            }

            if (fadeSubtitleSmoothly)
            {
                subtitleManager?.FadeOutAndClear(immediate: false);
            }
            else
            {
                subtitleManager?.FadeOutAndClear(immediate: true);
            }

            TransitionToState(AudioTourPlaybackState.Idle, immediateFade: !fadeSubtitleSmoothly);
        }

        public void StopAndReset()
        {
            ResetForPlanetSwitch(fadeSubtitleSmoothly: false);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            if (_state == AudioTourPlaybackState.Playing)
            {
                bool ended = false;
                if (_trackHardwareAudio)
                {
                    if (_wasPlaying && (audioSource == null || !audioSource.isPlaying))
                    {
                        ended = true;
                    }
                }
                else
                {
                    _virtualElapsed += deltaTime;
                    if (_virtualTotalDuration > 0.01f && _virtualElapsed >= _virtualTotalDuration)
                    {
                        ended = true;
                    }
                }

                if (ended)
                {
                    CompleteNaturalPlayback();
                    UpdateSmoothFades(deltaTime);
                    UpdateWaveformBars(deltaTime);
                    return;
                }

                UpdateSubtitleTextAtCurrentTime(force: false);
            }

            UpdateProgressAndStatusText();
            UpdateSmoothFades(deltaTime);
            UpdateWaveformBars(deltaTime);
        }

        private void CompleteNaturalPlayback()
        {
            _trackHardwareAudio = false;
            _wasPlaying = false;
            _virtualElapsed = 0f;

            if (audioSource != null)
            {
                audioSource.Stop();
                if (audioSource.clip != null)
                {
                    audioSource.time = 0f;
                }
            }

            if (progressFill != null)
            {
                progressFill.fillAmount = 0f;
            }

            TransitionToState(AudioTourPlaybackState.Idle, immediateFade: false);
            OnNarrationEnded?.Invoke();
        }

        private void TransitionToState(AudioTourPlaybackState nextState, bool immediateFade)
        {
            bool changed = _state != nextState;
            _state = nextState;
            ApplyVisualState(immediateFade);
            if (changed)
            {
                OnPlaybackStateChanged?.Invoke(_state);
            }
        }

        private void ApplyVisualState(bool immediateFade)
        {
            bool playing = _state == AudioTourPlaybackState.Playing;
            Color contentColor = playing ? playingContentColor : idleContentColor;

            if (playPauseGazeButton != null)
            {
                playPauseGazeButton.SetSelected(playing);
                playPauseGazeButton.SetLabel(playing ? PlayingLabel : IdleLabel);
            }

            if (buttonLabel != null)
            {
                buttonLabel.text = playing ? PlayingLabel : IdleLabel;
                buttonLabel.color = contentColor;
            }

            if (buttonBackground != null)
            {
                buttonBackground.color = playing ? playingFillColor : idleFillColor;
            }

            if (buttonBorderOutline != null)
            {
                buttonBorderOutline.effectColor = playing ? playingBorderColor : idleBorderColor;
            }

            if (buttonIcon != null)
            {
                Sprite targetSprite = playing ? pauseIconSprite : playIconSprite;
                if (targetSprite != null)
                {
                    buttonIcon.sprite = targetSprite;
                }
                buttonIcon.color = contentColor;
            }

            UpdateProgressAndStatusText();
            UpdateWaveformBars(0f);

            if (immediateFade)
            {
                if (statusPill != null)
                {
                    statusPill.alpha = playing ? 1f : 0f;
                    statusPill.interactable = false;
                    statusPill.blocksRaycasts = false;
                }

                if (subtitleManager == null && subtitleCanvasGroup != null)
                {
                    bool showSub = playing && !string.IsNullOrWhiteSpace(_lastDisplayedSubtitle);
                    subtitleCanvasGroup.alpha = showSub ? 1f : 0f;
                    subtitleCanvasGroup.interactable = false;
                    subtitleCanvasGroup.blocksRaycasts = false;
                }
            }
        }

        private void UpdateProgressAndStatusText()
        {
            float total = ResolveTotalDuration();
            float current = ResolveCurrentTime();
            float progress = total > 0.001f ? Mathf.Clamp01(current / total) : 0f;

            if (progressFill != null)
            {
                progressFill.fillAmount = progress;
            }

            if (statusPillText != null)
            {
                int curSec = Mathf.FloorToInt(Mathf.Clamp(current, 0f, total));
                int totSec = Mathf.Max(0, Mathf.RoundToInt(total));
                if (curSec != _lastFormattedSec || totSec != _lastFormattedTotalSec)
                {
                    _lastFormattedSec = curSec;
                    _lastFormattedTotalSec = totSec;
                    int cm = curSec / 60;
                    int cs = curSec % 60;
                    int tm = totSec / 60;
                    int ts = totSec % 60;
                    statusPillText.text = $"ĐANG PHÁT • {cm:00}:{cs:00} / {tm:00}:{ts:00}";
                }
            }
        }

        private void UpdateSubtitleTextAtCurrentTime(bool force)
        {
            if (subtitleManager != null || subtitleText == null)
            {
                return;
            }

            string rawLine = _currentSubtitles != null && _currentSubtitles.HasSubtitles
                ? _currentSubtitles.GetTextAtTime(ResolveCurrentTime())
                : string.Empty;

            if (!force && string.Equals(rawLine, _lastDisplayedSubtitle, StringComparison.Ordinal))
            {
                return;
            }

            _lastDisplayedSubtitle = rawLine;
            subtitleText.text = string.IsNullOrWhiteSpace(rawLine)
                ? string.Empty
                : $"Phụ đề: {rawLine}";
        }

        private void UpdateSmoothFades(float dt)
        {
            bool playing = _state == AudioTourPlaybackState.Playing;
            float fadeRate = playing
                ? 1f / Mathf.Max(0.05f, fadeInDuration)
                : 1f / Mathf.Max(0.05f, fadeOutDuration);

            if (statusPill != null)
            {
                float targetAlpha = playing ? 1f : 0f;
                statusPill.alpha = Mathf.MoveTowards(statusPill.alpha, targetAlpha, fadeRate * dt);
            }

            if (subtitleManager == null && subtitleCanvasGroup != null)
            {
                bool hasSub = !string.IsNullOrWhiteSpace(_lastDisplayedSubtitle);
                float targetAlpha = (playing && hasSub) ? 1f : 0f;
                subtitleCanvasGroup.alpha = Mathf.MoveTowards(subtitleCanvasGroup.alpha, targetAlpha, fadeRate * dt);
            }
        }

        private void UpdateWaveformBars(float dt)
        {
            if (waveformBars == null || waveformBars.Length == 0)
            {
                return;
            }

            bool playing = _state == AudioTourPlaybackState.Playing;
            if (playing)
            {
                _waveformPhase = (_waveformPhase + dt * waveformAnimSpeed) % (Mathf.PI * 200f);
            }

            Color barColor = playing ? playingContentColor : new Color(1f, 1f, 1f, 0.32f);
            for (int i = 0; i < waveformBars.Length; i++)
            {
                RectTransform bar = waveformBars[i];
                if (bar == null)
                {
                    continue;
                }

                float targetHeight = waveformBaseHeight;
                if (playing)
                {
                    float wave = 0.5f + 0.5f * Mathf.Sin(_waveformPhase + i * 1.15f);
                    targetHeight = Mathf.Lerp(waveformBaseHeight, waveformMaxHeight, wave);
                }

                Vector2 size = bar.sizeDelta;
                size.y = playing
                    ? targetHeight
                    : Mathf.MoveTowards(size.y, waveformBaseHeight, dt * 60f);
                bar.sizeDelta = size;

                Graphic g = bar.GetComponent<Graphic>();
                if (g != null)
                {
                    g.color = barColor;
                }
            }
        }

        private float ResolveTotalDuration()
        {
            if (_currentClip != null && _currentClip.length > 0.01f)
            {
                return _currentClip.length;
            }
            return Mathf.Max(0.01f, _virtualTotalDuration);
        }

        private float ResolveCurrentTime()
        {
            if (_state == AudioTourPlaybackState.Idle)
            {
                return 0f;
            }

            if (_trackHardwareAudio && audioSource != null)
            {
                return Mathf.Clamp(audioSource.time, 0f, ResolveTotalDuration());
            }

            return Mathf.Clamp(_virtualElapsed, 0f, ResolveTotalDuration());
        }

        private void ResolveFallbackReferences()
        {
            if (buttonBackground == null && playPauseGazeButton != null)
            {
                buttonBackground = playPauseGazeButton.BackgroundGraphic as Image;
            }
            if (buttonLabel == null && playPauseGazeButton != null)
            {
                buttonLabel = playPauseGazeButton.LabelText;
            }
            if (buttonBorderOutline == null && buttonBackground != null)
            {
                buttonBorderOutline = buttonBackground.GetComponent<Outline>();
            }
        }

        private void Subscribe()
        {
            if (playPauseGazeButton != null && !ReferenceEquals(_subscribedGaze, playPauseGazeButton))
            {
                UnsubscribeGaze();
                playPauseGazeButton.OnActivated += TogglePlayPause;
                _subscribedGaze = playPauseGazeButton;
            }
            else if (playPauseGazeButton == null && playPauseButton != null &&
                     !ReferenceEquals(_subscribedButton, playPauseButton))
            {
                UnsubscribePointerButton();
                playPauseButton.onClick.AddListener(TogglePlayPause);
                _subscribedButton = playPauseButton;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeGaze();
            UnsubscribePointerButton();
        }

        private void UnsubscribeGaze()
        {
            if (_subscribedGaze != null)
            {
                _subscribedGaze.OnActivated -= TogglePlayPause;
                _subscribedGaze = null;
            }
        }

        private void UnsubscribePointerButton()
        {
            if (_subscribedButton != null)
            {
                _subscribedButton.onClick.RemoveListener(TogglePlayPause);
                _subscribedButton = null;
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
#endif
    }
}
