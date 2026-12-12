using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Centralized lightweight Sci-Fi UI sound effects manager for Hover ticks,
    /// Gaze/Click confirm chimes, and holographic panel show/hide whooshes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VRUIAudioFeedback : MonoBehaviour
    {
        public static VRUIAudioFeedback Instance { get; private set; }

        [Header("Audio Source & Clips")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip hoverTickClip;
        [SerializeField] private AudioClip confirmChimeClip;
        [SerializeField] private AudioClip panelShowClip;
        [SerializeField] private AudioClip panelHideClip;

        [Header("Volume & Debounce")]
        [SerializeField] [Range(0f, 1f)] private float hoverVolume = 0.35f;
        [SerializeField] [Range(0f, 1f)] private float confirmVolume = 0.50f;
        [SerializeField] [Range(0f, 1f)] private float panelVolume = 0.40f;
        [SerializeField] [Min(0f)] private float minHoverIntervalSeconds = 0.06f;

        private float _lastHoverUnscaledTime = -10f;

        public float HoverVolume => hoverVolume;
        public float ConfirmVolume => confirmVolume;
        public float PanelVolume => panelVolume;
        public AudioSource AudioSource => audioSource;
        public AudioClip HoverTickClip => hoverTickClip;
        public AudioClip ConfirmChimeClip => confirmChimeClip;
        public AudioClip PanelShowClip => panelShowClip;
        public AudioClip PanelHideClip => panelHideClip;

        public int HoverPlayCount { get; private set; }
        public int ConfirmPlayCount { get; private set; }
        public int PanelShowPlayCount { get; private set; }
        public int PanelHidePlayCount { get; private set; }

        private void Awake()
        {
            if (Instance == null || ReferenceEquals(Instance, this))
            {
                Instance = this;
            }
            ResolveAudioSource();
        }

        private void OnEnable()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            ResolveAudioSource();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(Instance, this))
            {
                Instance = null;
            }
        }

        public void Configure(
            AudioSource src,
            AudioClip hoverClip,
            AudioClip confirmClip,
            AudioClip showClip = null,
            AudioClip hideClip = null,
            float hoverVol = 0.35f,
            float confirmVol = 0.50f,
            float panelVol = 0.40f)
        {
            audioSource = src != null ? src : ResolveAudioSource();
            hoverTickClip = hoverClip;
            confirmChimeClip = confirmClip;
            panelShowClip = showClip;
            panelHideClip = hideClip;
            hoverVolume = Mathf.Clamp01(hoverVol);
            confirmVolume = Mathf.Clamp01(confirmVol);
            panelVolume = Mathf.Clamp01(panelVol);
        }

        public void PlayHoverTick()
        {
            PlayHoverTickAtTime(Time.unscaledTime);
        }

        public void PlayHoverTickAtTime(float unscaledTimeNow)
        {
            if (hoverTickClip == null)
            {
                return;
            }

            if (minHoverIntervalSeconds > 0f && unscaledTimeNow - _lastHoverUnscaledTime < minHoverIntervalSeconds)
            {
                return;
            }

            _lastHoverUnscaledTime = unscaledTimeNow;
            HoverPlayCount++;
            PlayClipSafe(hoverTickClip, hoverVolume);
        }

        public void PlayConfirmChime()
        {
            if (confirmChimeClip == null)
            {
                return;
            }

            ConfirmPlayCount++;
            PlayClipSafe(confirmChimeClip, confirmVolume);
        }

        public void PlayPanelShow()
        {
            if (panelShowClip == null)
            {
                return;
            }

            PanelShowPlayCount++;
            PlayClipSafe(panelShowClip, panelVolume);
        }

        public void PlayPanelHide()
        {
            if (panelHideClip == null)
            {
                return;
            }

            PanelHidePlayCount++;
            PlayClipSafe(panelHideClip, panelVolume);
        }

        private void PlayClipSafe(AudioClip clip, float volume)
        {
            ResolveAudioSource();
            if (audioSource != null && clip != null && audioSource.enabled && audioSource.isActiveAndEnabled)
            {
                audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        private AudioSource ResolveAudioSource()
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
            }
            return audioSource;
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
