using System;
using ORBITAL.Input;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Coordinates the "BẮT ĐẦU TOUR THAM QUAN (AUTOMATIC TOUR)" mode inside <c>KhongGianVR</c>.
    /// Automatically advances through Space Journey stops on a comfortable timer while allowing
    /// the visitor to Pause/Resume, skip to Next stop, or Exit back to the Hub at any time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalAutoTourController : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private OrbitalJourneyController journeyController;
        [SerializeField] private OrbitalInputRouter inputRouter;

        [Header("Auto-Tour Timing")]
        [SerializeField, Range(4f, 20f)] private float secondsPerStop = 8.0f;

        [Header("Floating Auto-Tour Bar")]
        [SerializeField] private GameObject autoTourHudRoot;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button pauseResumeButton;
        [SerializeField] private TMP_Text pauseResumeButtonLabel;
        [SerializeField] private Button nextStopButton;
        [SerializeField] private Button exitTourButton;

        private bool _isAutoTourActive;
        private bool _isPaused;
        private float _elapsedAtCurrentStop;
        private bool _isSubscribed;

        public bool IsAutoTourActive => _isAutoTourActive;
        public bool IsPaused => _isPaused;

        public event Action<bool> OnAutoTourStateChanged;

        private void Awake()
        {
            ResolveDependencies();
            SetHudVisible(false);
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
            SyncHudFromState();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (!_isAutoTourActive)
            {
                return;
            }

            if (journeyController == null || !journeyController.IsJourneyActive)
            {
                StopAutoTour(returnToHub: false);
                return;
            }

            if (_isPaused || journeyController.IsTransitioning)
            {
                UpdateStatusText();
                return;
            }

            _elapsedAtCurrentStop += Time.deltaTime;
            if (_elapsedAtCurrentStop >= secondsPerStop)
            {
                _elapsedAtCurrentStop = 0f;
                journeyController.NextViewpoint();
            }

            UpdateStatusText();
        }

        public void Configure(
            OrbitalJourneyController journey,
            OrbitalInputRouter router,
            GameObject hudRoot,
            TMP_Text statusText,
            Button pauseBtn,
            TMP_Text pauseLabel,
            Button nextBtn,
            Button exitBtn)
        {
            Unsubscribe();
            journeyController = journey;
            inputRouter = router;
            autoTourHudRoot = hudRoot;
            statusLabel = statusText;
            pauseResumeButton = pauseBtn;
            pauseResumeButtonLabel = pauseLabel;
            nextStopButton = nextBtn;
            exitTourButton = exitBtn;
            Subscribe();
            SyncHudFromState();
        }

        public bool StartAutoTour(string startPlanetId = "mercury")
        {
            ResolveDependencies();
            if (journeyController == null)
            {
                return false;
            }

            _isAutoTourActive = true;
            _isPaused = false;
            _elapsedAtCurrentStop = 0f;

            if (!journeyController.IsJourneyActive)
            {
                journeyController.StartJourney(string.IsNullOrEmpty(startPlanetId) ? "mercury" : startPlanetId);
            }

            SetHudVisible(true);
            SyncHudFromState();
            OnAutoTourStateChanged?.Invoke(true);
            return true;
        }

        public void TogglePause()
        {
            if (!_isAutoTourActive) return;
            _isPaused = !_isPaused;
            SyncHudFromState();
        }

        public void AdvanceNow()
        {
            if (!_isAutoTourActive || journeyController == null) return;
            _elapsedAtCurrentStop = 0f;
            journeyController.NextViewpoint();
            UpdateStatusText();
        }

        public void StopAutoTour(bool returnToHub = true)
        {
            bool wasActive = _isAutoTourActive;
            _isAutoTourActive = false;
            _isPaused = false;
            _elapsedAtCurrentStop = 0f;
            SetHudVisible(false);

            if (returnToHub && journeyController != null && journeyController.IsJourneyActive)
            {
                journeyController.ReturnToHub();
            }

            if (wasActive)
            {
                OnAutoTourStateChanged?.Invoke(false);
            }
        }

        private void ResolveDependencies()
        {
            if (journeyController == null)
            {
                journeyController = FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            }
            if (inputRouter == null)
            {
                inputRouter = FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
            }
        }

        private void Subscribe()
        {
            if (_isSubscribed) return;
            if (pauseResumeButton != null) pauseResumeButton.onClick.AddListener(TogglePause);
            if (nextStopButton != null) nextStopButton.onClick.AddListener(AdvanceNow);
            if (exitTourButton != null) exitTourButton.onClick.AddListener(HandleExitTourClicked);
            if (journeyController != null) journeyController.OnJourneyExited += HandleJourneyExited;
            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed) return;
            if (pauseResumeButton != null) pauseResumeButton.onClick.RemoveListener(TogglePause);
            if (nextStopButton != null) nextStopButton.onClick.RemoveListener(AdvanceNow);
            if (exitTourButton != null) exitTourButton.onClick.RemoveListener(HandleExitTourClicked);
            if (journeyController != null) journeyController.OnJourneyExited -= HandleJourneyExited;
            _isSubscribed = false;
        }

        private void HandleExitTourClicked()
        {
            StopAutoTour(returnToHub: true);
        }

        private void HandleJourneyExited()
        {
            if (_isAutoTourActive)
            {
                StopAutoTour(returnToHub: false);
            }
        }

        private void SetHudVisible(bool visible)
        {
            if (autoTourHudRoot != null)
            {
                autoTourHudRoot.SetActive(visible);
            }
        }

        private void SyncHudFromState()
        {
            SetHudVisible(_isAutoTourActive);
            if (pauseResumeButtonLabel != null)
            {
                pauseResumeButtonLabel.text = _isPaused ? "TIẾP TỤC TOUR" : "TẠM DỪNG";
            }
            UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            if (statusLabel == null || !_isAutoTourActive) return;

            string planetName = "Hệ Mặt Trời";
            if (journeyController != null && journeyController.CurrentDestination != null)
            {
                var dest = journeyController.CurrentDestination;
                planetName = dest.PlanetDefinition != null && !string.IsNullOrEmpty(dest.PlanetDefinition.VietnameseName)
                    ? dest.PlanetDefinition.VietnameseName
                    : dest.JourneyTitleVietnamese;
            }

            if (_isPaused)
            {
                statusLabel.text = $"TOUR TỰ ĐỘNG (ĐANG TẠM DỪNG) • {planetName}";
            }
            else
            {
                int remaining = Mathf.Max(1, Mathf.CeilToInt(secondsPerStop - _elapsedAtCurrentStop));
                statusLabel.text = $"TOUR TỰ ĐỘNG • {planetName} (Chuyển sau {remaining}s)";
            }
        }
    }
}
