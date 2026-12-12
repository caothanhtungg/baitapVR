using System;
using System.Collections.Generic;
using ORBITAL.Gaze;
using ORBITAL.Input;
using ORBITAL.SolarSystem;
using ORBITAL.UI;
using UnityEngine;

namespace ORBITAL.Journey
{
    /// <summary>
    /// Pre-instantiated, bounds-normalized prop slot inside <c>MainVRScene</c>.
    /// Only one prop slot activates at a time when its destination and viewpoint request it.
    /// </summary>
    [Serializable]
    public sealed class OrbitalJourneyPropSlot
    {
        [SerializeField] private string propId = string.Empty;
        [SerializeField] private GameObject rootObject;

        public string PropId => propId;
        public GameObject RootObject => rootObject;

        public void Configure(string id, GameObject root)
        {
            propId = id ?? string.Empty;
            rootObject = root;
        }
    }

    /// <summary>
    /// Reusable, single-scene Space Journey coordinator (<c>HÀNH TRÌNH VŨ TRỤ</c>) for all eight planets.
    /// Orchestrates comfortable fade transitions, stationary 3DoF-preserving diorama framing,
    /// on-demand Moon/Prop activation, Vietnamese HUD & subtitles, optional voiceover audio,
    /// Gaze Dwell + Xbox A interactions, and context-aware Xbox B / Android Back return to Solar System Hub.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalJourneyController : MonoBehaviour
    {
        private static readonly Vector3 JourneyHudEyeRelativeOffset = new Vector3(0f, -0.10f, 2.30f);
        private static readonly Vector3 DioramaExhibitOffset = new Vector3(-0.24f, 0.06f, 0f);
        private static readonly Vector3 DefaultEyePosition = new Vector3(0f, 1.60f, -2.0f);
        private const string PrefKeyAudioGuide = "ORBITAL.Museum.AudioGuideEnabled";

        [Header("Catalog & Existing ORBITAL Subsystems")]
        [SerializeField] private OrbitalSolarSystemJourneyCatalog journeyCatalog;
        [SerializeField] private OrbitalSolarSystemHubController hubController;
        [SerializeField] private OrbitalMenuContextBridge menuContextBridge;
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalGazeCoordinator gazeCoordinator;
        [SerializeField] private OrbitalGazeTargetDetector gazeDetector;

        [Header("Journey Diorama & HUD")]
        [SerializeField] private GameObject journeyContentRoot;
        [SerializeField] private Transform observerReferenceTransform;
        [SerializeField] private Vector3 fallbackEyePosition = new Vector3(0f, 1.60f, -2.0f);
        [SerializeField] private Transform dioramaRootTransform;
        [SerializeField] private Transform planetTiltPivotTransform;
        [SerializeField] private Transform planetSpinTransform;
        [SerializeField] private MeshRenderer planetMeshRenderer;
        [SerializeField] private MeshRenderer earthCloudsRenderer;
        [SerializeField] private MeshRenderer saturnRingRenderer;
        [SerializeField] private OrbitalJourneyHUD journeyHud;
        [SerializeField] private OrbitalJourneyTransition transitionController;

        [Header("Pooled Moons & On-Demand Props")]
        [SerializeField] private MeshRenderer[] pooledMoonRenderers = Array.Empty<MeshRenderer>();
        [SerializeField] private LineRenderer journeyMoonOrbitLine;
        [SerializeField] private OrbitalJourneyPropSlot[] prebuiltPropSlots = Array.Empty<OrbitalJourneyPropSlot>();

        [Header("Optional Audio (No Missing-Clip Errors, No BGM Narration)")]
        [SerializeField] private AudioSource narrationAudioSource;
        [SerializeField] private AudioSource uiSfxSource;
        [SerializeField] private AudioClip transitionSfxClip;

        private readonly Dictionary<string, GameObject> _runtimeFallbackProps =
            new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        private IOrbitalInputService _injectedInputService;
        private IOrbitalInputService _subscribedInputService;
        private OrbitalSolarSystemHubController _subscribedHubController;
        private OrbitalJourneyHUD _subscribedHud;
        private OrbitalMenuContextBridge _registeredBackBridge;
        private ORBITAL.UI.VRLazyFollowPanel _journeyHudLazyFollow;
        private ORBITAL.UI.VRAudioTourController _audioTourController;

        private readonly float[] _moonOrbitAnglesDeg = new float[4];
        private string _activeMoonDestinationId = string.Empty;
        private Material _earthSurfaceMaterialOverride;
        private bool _isJourneyActive;
        private bool _isTransitionPending;
        private int _currentDestinationIndex = -1;
        private int _currentViewpointIndex = -1;
        private int _currentSubtitleIndex;
        private float _subtitleElapsed;
        private float _cloudExtraSpinAngle;
        private int _lastPhysicalInteractFrame = -1;
        private bool _hasPhysicalInteractTriggered;
        private bool _isSubtitleNarrationActive;

        public OrbitalSolarSystemJourneyCatalog JourneyCatalog => journeyCatalog;
        public OrbitalSolarSystemHubController HubController => hubController;
        public GameObject JourneyContentRoot => journeyContentRoot;
        public OrbitalJourneyHUD JourneyHud => journeyHud;
        public OrbitalJourneyTransition TransitionController => transitionController;

        public bool IsJourneyActive => _isJourneyActive;
        public bool IsTransitioning => _isTransitionPending || (transitionController != null && transitionController.IsTransitioning);
        public int CurrentDestinationIndex => _currentDestinationIndex;
        public int CurrentViewpointIndex => _currentViewpointIndex;
        public OrbitalJourneyDestination CurrentDestination =>
            journeyCatalog != null && _currentDestinationIndex >= 0 && _currentDestinationIndex < journeyCatalog.Count
                ? journeyCatalog.Destinations[_currentDestinationIndex]
                : null;
        public OrbitalJourneyViewpoint CurrentViewpoint =>
            CurrentDestination != null && _currentViewpointIndex >= 0
                ? CurrentDestination.GetViewpoint(_currentViewpointIndex)
                : null;

        public int JourneyEnterCount { get; private set; }
        public int JourneyExitCount { get; private set; }
        public int TransitionCount { get; private set; }

        public event Action<OrbitalJourneyDestination> OnJourneyEntered;
        public event Action<OrbitalJourneyDestination, OrbitalJourneyViewpoint> OnJourneyViewpointChanged;
        public event Action OnJourneyExited;

        private void Awake()
        {
            ResolveDependencies();
            EnsureJourneyContentVisible(false);
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeAll();
            SyncJourneyRootForStartup();
        }

        private void Start()
        {
            ResolveDependencies();
            if (isActiveAndEnabled)
            {
                SubscribeAll();
            }
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;
            if (transitionController != null && transitionController.IsTransitioning)
            {
                transitionController.Tick(unscaledDt);
            }

            if (_isJourneyActive)
            {
                TickDioramaAndSubtitles(Time.deltaTime, unscaledDt);
            }
        }

        private void OnDisable()
        {
            UnsubscribeAll();
            ExitJourneyImmediate();
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
            ClearRuntimeFallbackProps();
            OnJourneyEntered = null;
            OnJourneyViewpointChanged = null;
            OnJourneyExited = null;
        }

        public void Configure(
            OrbitalSolarSystemJourneyCatalog catalog,
            OrbitalSolarSystemHubController hub,
            OrbitalMenuContextBridge backBridge,
            IOrbitalInputService inputService,
            OrbitalGazeCoordinator coordinator,
            OrbitalGazeTargetDetector detector,
            GameObject contentRoot,
            Transform dioramaRoot,
            Transform tiltPivot,
            Transform spinTransform,
            MeshRenderer planetRenderer,
            MeshRenderer cloudsRenderer,
            MeshRenderer ringRenderer,
            OrbitalJourneyHUD hud,
            OrbitalJourneyTransition transition,
            MeshRenderer[] moonPool,
            OrbitalJourneyPropSlot[] propSlots,
            AudioSource narrationAudio = null,
            AudioSource sfxAudio = null,
            AudioClip transitionClip = null,
            Transform eyeRef = null)
        {
            UnsubscribeAll();
            ExitJourneyImmediate();

            journeyCatalog = catalog;
            hubController = hub;
            menuContextBridge = backBridge;
            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            gazeCoordinator = coordinator;
            gazeDetector = detector;

            journeyContentRoot = contentRoot;
            dioramaRootTransform = dioramaRoot;
            planetTiltPivotTransform = tiltPivot;
            planetSpinTransform = spinTransform;
            planetMeshRenderer = planetRenderer;
            earthCloudsRenderer = cloudsRenderer;
            saturnRingRenderer = ringRenderer;
            journeyHud = hud;
            _journeyHudLazyFollow = journeyHud != null
                ? journeyHud.GetComponent<ORBITAL.UI.VRLazyFollowPanel>()
                : null;
            _audioTourController = journeyHud != null
                ? (journeyHud.AudioTourController != null ? journeyHud.AudioTourController : journeyHud.GetComponent<ORBITAL.UI.VRAudioTourController>())
                : null;
            transitionController = transition;
            pooledMoonRenderers = moonPool ?? Array.Empty<MeshRenderer>();
            prebuiltPropSlots = propSlots ?? Array.Empty<OrbitalJourneyPropSlot>();
            narrationAudioSource = narrationAudio;
            uiSfxSource = sfxAudio;
            transitionSfxClip = transitionClip;
            observerReferenceTransform = eyeRef;

            if (isActiveAndEnabled)
            {
                SubscribeAll();
                SyncJourneyRootForStartup();
            }
        }

        public void ConfigureMoonOrbitPathLine(LineRenderer moonOrbitLine)
        {
            journeyMoonOrbitLine = moonOrbitLine;
            if (journeyMoonOrbitLine != null && !_isJourneyActive)
            {
                journeyMoonOrbitLine.gameObject.SetActive(false);
            }
        }

        public void SetEarthSurfaceMaterialOverride(Material earthMaterial)
        {
            _earthSurfaceMaterialOverride = earthMaterial;

            OrbitalJourneyDestination dest = CurrentDestination;
            OrbitalJourneyViewpoint vp = CurrentViewpoint;
            if (!_isJourneyActive || dest == null || vp == null || planetMeshRenderer == null)
            {
                return;
            }

            if (string.Equals(dest.DestinationId, "earth", StringComparison.OrdinalIgnoreCase) && !vp.UseAlternatePlanetMaterial)
            {
                Material resolved = _earthSurfaceMaterialOverride != null
                    ? _earthSurfaceMaterialOverride
                    : (dest.PlanetDefinition != null ? dest.PlanetDefinition.PlanetMaterial : null);
                if (resolved != null)
                {
                    planetMeshRenderer.sharedMaterial = resolved;
                }
            }
        }

        public void StepDioramaForTests(float simDt, float unscaledDt = 0f)
        {
            if (_isJourneyActive)
            {
                TickDioramaAndSubtitles(simDt, unscaledDt);
            }
        }

        public bool StartJourney(OrbitalPlanetDefinition planet, bool skipFade = false)
        {
            return planet != null && StartJourney(planet.PlanetId, skipFade);
        }

        public bool StartJourney(string planetId, bool skipFade = false)
        {
            if (journeyCatalog == null || string.IsNullOrEmpty(planetId))
            {
                return false;
            }

            int idx = journeyCatalog.IndexOfPlanetId(planetId);
            if (idx < 0)
            {
                return false;
            }

            return StartJourneyAtIndex(idx, 0, skipFade);
        }

        public bool SelectViewpoint(int viewpointIndex, bool skipFade = false)
        {
            if (!_isJourneyActive || IsTransitioning || CurrentDestination == null || CurrentDestination.ViewpointCount == 0)
            {
                return false;
            }

            int total = CurrentDestination.ViewpointCount;
            int targetIdx = ((viewpointIndex % total) + total) % total;
            if (targetIdx == _currentViewpointIndex)
            {
                return false;
            }

            NavigateWithFade(_currentDestinationIndex, targetIdx, skipFade, isInitialEntry: false);
            return true;
        }

        public bool SelectViewpoint(OrbitalJourneyViewpointType type, bool skipFade = false)
        {
            if (CurrentDestination == null)
            {
                return false;
            }

            int idx = CurrentDestination.FindViewpointIndex(type);
            return idx >= 0 && SelectViewpoint(idx, skipFade);
        }

        public bool NextViewpoint(bool skipFade = false)
        {
            return SelectViewpoint(_currentViewpointIndex + 1, skipFade);
        }

        public bool PreviousViewpoint(bool skipFade = false)
        {
            return SelectViewpoint(_currentViewpointIndex - 1, skipFade);
        }

        public bool NextPlanet(bool skipFade = false)
        {
            if (!_isJourneyActive || IsTransitioning || journeyCatalog == null || journeyCatalog.Count == 0)
            {
                return false;
            }

            ResetNarrationForPlanetSwitch();
            int nextDest = (_currentDestinationIndex + 1) % journeyCatalog.Count;
            NavigateWithFade(nextDest, 0, skipFade, isInitialEntry: false, isPlanetSwitch: true);
            return true;
        }

        public bool PreviousPlanet(bool skipFade = false)
        {
            if (!_isJourneyActive || IsTransitioning || journeyCatalog == null || journeyCatalog.Count == 0)
            {
                return false;
            }

            ResetNarrationForPlanetSwitch();
            int prevDest = (_currentDestinationIndex - 1 + journeyCatalog.Count) % journeyCatalog.Count;
            NavigateWithFade(prevDest, 0, skipFade, isInitialEntry: false, isPlanetSwitch: true);
            return true;
        }

        private void ResetNarrationForPlanetSwitch()
        {
            if (_audioTourController == null && journeyHud != null)
            {
                _audioTourController = journeyHud.AudioTourController != null
                    ? journeyHud.AudioTourController
                    : journeyHud.GetComponent<ORBITAL.UI.VRAudioTourController>();
            }

            if (narrationAudioSource != null)
            {
                narrationAudioSource.Stop();
                if (narrationAudioSource.clip != null)
                {
                    narrationAudioSource.time = 0f;
                }
            }

            _isSubtitleNarrationActive = false;
            _audioTourController?.ResetForPlanetSwitch(fadeSubtitleSmoothly: true);
        }

        public void ReturnToHub(bool skipFade = false)
        {
            if (!_isJourneyActive || IsTransitioning)
            {
                return;
            }

            _isTransitionPending = true;
            TransitionCount++;
            SetHudButtonsInteractable(false);
            PlayOptionalUiSfx();

            RunFade(
                onMidpoint: ExecuteReturnToHubSwap,
                onCompleted: CompleteTransitionState,
                skipFade: skipFade);
        }

        public void ToggleNarrationPlayback()
        {
            if (_audioTourController == null && journeyHud != null)
            {
                _audioTourController = journeyHud.AudioTourController != null
                    ? journeyHud.AudioTourController
                    : journeyHud.GetComponent<ORBITAL.UI.VRAudioTourController>();
            }

            if (_audioTourController != null)
            {
                _audioTourController.TogglePlayPause();
                _isSubtitleNarrationActive = _audioTourController.IsPlaying;
                return;
            }

            OrbitalJourneyViewpoint vp = CurrentViewpoint;
            if (vp == null)
            {
                journeyHud?.UpdateAudioState(false, false);
                return;
            }

            if (vp.OptionalNarrationClip == null || narrationAudioSource == null)
            {
                _isSubtitleNarrationActive = !_isSubtitleNarrationActive;
                journeyHud?.UpdateAudioState(false, _isSubtitleNarrationActive);
                return;
            }

            if (narrationAudioSource.isPlaying)
            {
                narrationAudioSource.Pause();
                journeyHud?.UpdateAudioState(true, false);
            }
            else
            {
                if (!ReferenceEquals(narrationAudioSource.clip, vp.OptionalNarrationClip))
                {
                    narrationAudioSource.clip = vp.OptionalNarrationClip;
                }

                narrationAudioSource.Play();
                journeyHud?.UpdateAudioState(true, true);
            }
        }

        /// <summary>
        /// Advances transition fade and diorama simulation deterministically in EditMode tests.
        /// </summary>
        internal void StepForEditModeTests(float deltaTime)
        {
            if (transitionController != null && transitionController.IsTransitioning)
            {
                transitionController.Tick(deltaTime);
            }

            if (_isJourneyActive)
            {
                TickDioramaAndSubtitles(deltaTime, deltaTime);
            }
        }

        private bool StartJourneyAtIndex(int destIndex, int vpIndex, bool skipFade)
        {
            if (IsTransitioning || journeyCatalog == null || destIndex < 0 || destIndex >= journeyCatalog.Count)
            {
                return false;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && inputService.CurrentContext != OrbitalInputContext.Gameplay)
            {
                return false;
            }

            NavigateWithFade(destIndex, vpIndex, skipFade, isInitialEntry: !_isJourneyActive);
            return true;
        }

        private void NavigateWithFade(int destIndex, int vpIndex, bool skipFade, bool isInitialEntry, bool isPlanetSwitch = false)
        {
            _isTransitionPending = true;
            TransitionCount++;
            SetHudButtonsInteractable(false);
            PlayOptionalUiSfx();

            RunFade(
                onMidpoint: () =>
                {
                    if (isInitialEntry)
                    {
                        _isJourneyActive = true;
                        _isSubtitleNarrationActive = PlayerPrefs.GetInt(PrefKeyAudioGuide, 1) != 0;
                        JourneyEnterCount++;
                        if (hubController != null)
                        {
                            hubController.SetSuspendedByJourney(true);
                        }
                        EnsureJourneyContentVisible(true);
                    }

                    ApplyDestinationAndViewpoint(destIndex, vpIndex, isInitialEntry, isPlanetSwitch);
                },
                onCompleted: CompleteTransitionState,
                skipFade: skipFade);
        }

        private void RunFade(Action onMidpoint, Action onCompleted, bool skipFade)
        {
            if (!skipFade && transitionController != null)
            {
                transitionController.BeginTransition(onMidpoint, onCompleted, immediate: false);
            }
            else
            {
                transitionController?.CancelImmediate();
                onMidpoint?.Invoke();
                onCompleted?.Invoke();
            }
        }

        private void CompleteTransitionState()
        {
            _isTransitionPending = false;
            if (_isJourneyActive)
            {
                SetHudButtonsInteractable(true);
            }
        }

        private void ExecuteReturnToHubSwap()
        {
            StopNarrationAudio();
            DeactivateAllPropsAndMoons();
            _activeMoonDestinationId = string.Empty;
            _isJourneyActive = false;
            _currentDestinationIndex = -1;
            _currentViewpointIndex = -1;
            EnsureJourneyContentVisible(false);

            if (hubController != null)
            {
                hubController.SetSuspendedByJourney(false);
            }

            JourneyExitCount++;
            OnJourneyExited?.Invoke();
        }

        private void ExitJourneyImmediate()
        {
            _isTransitionPending = false;
            transitionController?.CancelImmediate();
            StopNarrationAudio();
            DeactivateAllPropsAndMoons();

            bool wasActive = _isJourneyActive;
            _activeMoonDestinationId = string.Empty;
            _isJourneyActive = false;
            _currentDestinationIndex = -1;
            _currentViewpointIndex = -1;
            EnsureJourneyContentVisible(false);

            if (hubController != null && hubController.IsSuspendedByJourney)
            {
                hubController.SetSuspendedByJourney(false);
            }

            if (wasActive)
            {
                JourneyExitCount++;
                OnJourneyExited?.Invoke();
            }
        }

        private void ApplyDestinationAndViewpoint(int destIndex, int vpIndex, bool emitEnterEvent, bool isPlanetSwitch = false)
        {
            OrbitalJourneyDestination dest = journeyCatalog.GetWrapped(destIndex);
            if (dest == null || dest.PlanetDefinition == null)
            {
                return;
            }

            int safeVpIndex = dest.ViewpointCount > 0
                ? ((vpIndex % dest.ViewpointCount) + dest.ViewpointCount) % dest.ViewpointCount
                : 0;
            OrbitalJourneyViewpoint vp = dest.GetViewpoint(safeVpIndex);
            if (vp == null)
            {
                return;
            }

            _currentDestinationIndex = journeyCatalog.IndexOfPlanetId(dest.DestinationId);
            if (_currentDestinationIndex < 0)
            {
                _currentDestinationIndex = destIndex;
            }
            _currentViewpointIndex = safeVpIndex;
            _currentSubtitleIndex = 0;
            _subtitleElapsed = 0f;
            _cloudExtraSpinAngle = 0f;

            bool hasObserver = ORBITAL.SolarSystem.OrbitalObserverFrame.ResolveObserverPose(
                observerReferenceTransform,
                fallbackEyePosition == Vector3.zero ? DefaultEyePosition : fallbackEyePosition,
                out Vector3 eyePos,
                out Quaternion observerYaw);

            // 1. Frame Diorama relative to observer's current position & horizontal yaw
            if (dioramaRootTransform != null)
            {
                dioramaRootTransform.position = eyePos + observerYaw * (vp.PlanetOffsetFromEye + DioramaExhibitOffset);
                if (hasObserver)
                {
                    dioramaRootTransform.rotation = observerYaw;
                }
            }

            OrbitalPlanetDefinition def = dest.PlanetDefinition;
            if (planetTiltPivotTransform != null)
            {
                float ringPitchTilt = def.HasPlanetaryRings ? 16f : 4f;
                planetTiltPivotTransform.localRotation = Quaternion.Euler(ringPitchTilt, 0f, -def.AxialTiltDegrees);
            }

            if (planetSpinTransform != null)
            {
                float diameter = dest.BasePlanetDiameterMeters * vp.DioramaScaleMultiplier;
                planetSpinTransform.localScale = Vector3.one * diameter;
                planetSpinTransform.localRotation = Quaternion.Euler(vp.PlanetLocalEulerAngles);
            }

            if (planetMeshRenderer != null)
            {
                bool isEarth = string.Equals(dest.DestinationId, "earth", StringComparison.OrdinalIgnoreCase);
                Material chosenMat;
                if (isEarth && _earthSurfaceMaterialOverride != null && !vp.UseAlternatePlanetMaterial)
                {
                    chosenMat = _earthSurfaceMaterialOverride;
                }
                else
                {
                    chosenMat = vp.UseAlternatePlanetMaterial && dest.AlternatePlanetMaterial != null
                        ? dest.AlternatePlanetMaterial
                        : def.PlanetMaterial;
                }

                if (chosenMat != null)
                {
                    planetMeshRenderer.sharedMaterial = chosenMat;
                }
                planetMeshRenderer.enabled = true;
            }

            // 2. Earth Cloud Layer
            if (earthCloudsRenderer != null)
            {
                bool showClouds = dest.HasCloudLayer && vp.ShowCloudsLayer;
                earthCloudsRenderer.gameObject.SetActive(showClouds);
                if (showClouds)
                {
                    float cloudDiameter = dest.BasePlanetDiameterMeters * vp.DioramaScaleMultiplier * 1.03f;
                    earthCloudsRenderer.transform.localScale = Vector3.one * cloudDiameter;
                    earthCloudsRenderer.transform.localRotation = Quaternion.Euler(vp.PlanetLocalEulerAngles);
                }
            }

            // 3. Saturn Ring Layer
            if (saturnRingRenderer != null)
            {
                bool showRing = def.HasPlanetaryRings && vp.ShowPlanetaryRings;
                saturnRingRenderer.gameObject.SetActive(showRing);
                if (showRing)
                {
                    if (def.RingMaterial != null)
                    {
                        saturnRingRenderer.sharedMaterial = def.RingMaterial;
                    }
                    // SaturnRingMesh is already normalized to unit planet diameter (ringOuterRadiusRatio ~= 2.15x)
                    float ringSize = dest.BasePlanetDiameterMeters * vp.DioramaScaleMultiplier;
                    saturnRingRenderer.transform.localScale = new Vector3(ringSize, ringSize, ringSize);
                }
            }

            // 4. Pooled Companion Moons (0 allocations)
            UpdateCompanionMoons(dest, vp, eyePos, observerYaw);

            // 5. Optional On-Demand Prop (only 1 active at a time)
            UpdateActiveDestinationProp(dest, vp, eyePos, observerYaw);

            // 6. Optional Narration Audio (no error if null, never plays BGM)
            if (_audioTourController == null && journeyHud != null)
            {
                _audioTourController = journeyHud.AudioTourController != null
                    ? journeyHud.AudioTourController
                    : journeyHud.GetComponent<ORBITAL.UI.VRAudioTourController>();
            }

            bool hasClip = vp.OptionalNarrationClip != null;
            bool isNarrating;
            if (_audioTourController != null)
            {
                if (narrationAudioSource != null)
                {
                    narrationAudioSource.Stop();
                }

                float segmentSeconds = (hasClip && vp.SubtitleLinesVietnamese.Length > 0)
                    ? Mathf.Max(1.5f, vp.OptionalNarrationClip.length / vp.SubtitleLinesVietnamese.Length)
                    : vp.SubtitleSegmentSeconds;
                var track = ORBITAL.UI.SubtitleTrackData.FromLines(
                    vp.SubtitleLinesVietnamese,
                    segmentSeconds);
                bool audioGuideEnabled = PlayerPrefs.GetInt(PrefKeyAudioGuide, 1) != 0;
                bool autoPlay = !isPlanetSwitch && audioGuideEnabled && (hasClip || _isSubtitleNarrationActive);
                _audioTourController.LoadPlanetNarration(vp.OptionalNarrationClip, track, autoPlay);
                isNarrating = _audioTourController.IsPlaying;
            }
            else
            {
                bool isPlayingAudio = ApplyOptionalNarrationAudio(vp.OptionalNarrationClip);
                isNarrating = hasClip ? isPlayingAudio : _isSubtitleNarrationActive;
            }

            // 7. Update World Space HUD
            if (journeyHud != null)
            {
                if (_journeyHudLazyFollow == null)
                {
                    _journeyHudLazyFollow = journeyHud.GetComponent<ORBITAL.UI.VRLazyFollowPanel>();
                }

                if (hasObserver)
                {
                    ORBITAL.SolarSystem.OrbitalObserverFrame.PlaceRelativeToObserver(
                        journeyHud.transform,
                        eyePos,
                        observerYaw,
                        JourneyHudEyeRelativeOffset,
                        pitchTowardEye: true);
                    _journeyHudLazyFollow?.SyncToCurrentPose();
                }

                journeyHud.ShowViewpoint(
                    dest,
                    _currentDestinationIndex,
                    journeyCatalog.Count,
                    vp,
                    _currentViewpointIndex,
                    hasClip,
                    isNarrating);
            }

            if (emitEnterEvent)
            {
                OnJourneyEntered?.Invoke(dest);
            }

            OnJourneyViewpointChanged?.Invoke(dest, vp);
        }

        private void UpdateCompanionMoons(OrbitalJourneyDestination dest, OrbitalJourneyViewpoint vp, Vector3 eyePos, Quaternion observerYaw)
        {
            if (pooledMoonRenderers == null || pooledMoonRenderers.Length == 0)
            {
                if (journeyMoonOrbitLine != null)
                {
                    journeyMoonOrbitLine.gameObject.SetActive(false);
                }
                return;
            }

            OrbitalJourneyMoonSpec[] moons = dest.CompanionMoons;
            bool showAny = vp.ShowCompanionMoons && moons != null && moons.Length > 0;
            bool destinationChanged = !string.Equals(_activeMoonDestinationId, dest.DestinationId, StringComparison.OrdinalIgnoreCase);
            if (destinationChanged)
            {
                _activeMoonDestinationId = dest.DestinationId ?? string.Empty;
            }

            Vector3 planetCenter = dioramaRootTransform != null
                ? dioramaRootTransform.position
                : (eyePos + observerYaw * vp.PlanetOffsetFromEye);
            float orbitScale = Mathf.Max(0.4f, vp.DioramaScaleMultiplier);
            bool anyEllipticalOrbitVisible = false;

            for (int i = 0; i < pooledMoonRenderers.Length; i++)
            {
                MeshRenderer moonRenderer = pooledMoonRenderers[i];
                if (moonRenderer == null)
                {
                    continue;
                }

                if (showAny && i < moons.Length && moons[i] != null && moons[i].MoonMaterial != null)
                {
                    OrbitalJourneyMoonSpec spec = moons[i];
                    moonRenderer.gameObject.SetActive(true);
                    moonRenderer.sharedMaterial = spec.MoonMaterial;
                    moonRenderer.transform.localScale = Vector3.one * spec.DiameterMeters;

                    if (spec.OrbitAroundPlanet && i < _moonOrbitAnglesDeg.Length)
                    {
                        if (destinationChanged)
                        {
                            _moonOrbitAnglesDeg[i] = Mathf.Repeat(spec.OrbitStartAngleDegrees, 360f);
                        }

                        Vector3 localOffset = OrbitalEllipticalOrbitMath.EvaluateLocalOffset(
                            _moonOrbitAnglesDeg[i],
                            spec.OrbitSemiMajorAxisMeters * orbitScale,
                            spec.OrbitEccentricity,
                            Quaternion.Euler(spec.OrbitPlaneEulerAngles));
                        moonRenderer.transform.position = planetCenter + observerYaw * localOffset;

                        if (!anyEllipticalOrbitVisible && journeyMoonOrbitLine != null)
                        {
                            anyEllipticalOrbitVisible = true;
                            journeyMoonOrbitLine.transform.position = planetCenter;
                            journeyMoonOrbitLine.transform.rotation = observerYaw;
                            OrbitalEllipticalOrbitMath.PopulateLineRenderer(
                                journeyMoonOrbitLine,
                                spec.OrbitSemiMajorAxisMeters * orbitScale,
                                spec.OrbitEccentricity,
                                Quaternion.Euler(spec.OrbitPlaneEulerAngles));
                            journeyMoonOrbitLine.gameObject.SetActive(true);
                        }
                    }
                    else
                    {
                        moonRenderer.transform.position = eyePos + observerYaw * spec.OffsetFromEye;
                    }
                }
                else
                {
                    moonRenderer.gameObject.SetActive(false);
                }
            }

            if (!anyEllipticalOrbitVisible && journeyMoonOrbitLine != null)
            {
                journeyMoonOrbitLine.gameObject.SetActive(false);
            }
        }

        private void UpdateActiveDestinationProp(OrbitalJourneyDestination dest, OrbitalJourneyViewpoint vp, Vector3 eyePos, Quaternion observerYaw)
        {
            string wantedId = vp.ShowDestinationProp ? dest.PropId : string.Empty;
            GameObject activePropRoot = null;

            if (prebuiltPropSlots != null)
            {
                for (int i = 0; i < prebuiltPropSlots.Length; i++)
                {
                    OrbitalJourneyPropSlot slot = prebuiltPropSlots[i];
                    if (slot == null || slot.RootObject == null)
                    {
                        continue;
                    }

                    bool match = !string.IsNullOrEmpty(wantedId) &&
                                 string.Equals(slot.PropId, wantedId, StringComparison.OrdinalIgnoreCase);
                    slot.RootObject.SetActive(match);
                    if (match)
                    {
                        activePropRoot = slot.RootObject;
                    }
                }
            }

            foreach (KeyValuePair<string, GameObject> kvp in _runtimeFallbackProps)
            {
                if (kvp.Value == null)
                {
                    continue;
                }

                bool match = activePropRoot == null &&
                             !string.IsNullOrEmpty(wantedId) &&
                             string.Equals(kvp.Key, wantedId, StringComparison.OrdinalIgnoreCase);
                kvp.Value.SetActive(match);
                if (match)
                {
                    activePropRoot = kvp.Value;
                }
            }

            if (activePropRoot == null &&
                vp.ShowDestinationProp &&
                !string.IsNullOrEmpty(wantedId) &&
                dest.OptionalPropPrefab != null)
            {
                activePropRoot = CreateNormalizedFallbackProp(dest);
            }

            if (activePropRoot != null)
            {
                Transform t = activePropRoot.transform;
                t.position = eyePos + observerYaw * vp.PropOffsetFromEye;
                t.rotation = observerYaw * Quaternion.Euler(vp.PropEulerAngles);
                t.localScale = Vector3.one * vp.PropScaleMultiplier;
            }
        }

        private GameObject CreateNormalizedFallbackProp(OrbitalJourneyDestination dest)
        {
            Transform parent = journeyContentRoot != null ? journeyContentRoot.transform : transform;
            GameObject slotRoot = new GameObject($"RuntimeProp_{dest.PropId}");
            slotRoot.transform.SetParent(parent, false);

            GameObject instance = Instantiate(dest.OptionalPropPrefab, slotRoot.transform, false);
            NormalizeHierarchyToSize(instance, dest.PropNormalizedSizeMeters);
            _runtimeFallbackProps[dest.PropId] = slotRoot;
            return slotRoot;
        }

        private static void NormalizeHierarchyToSize(GameObject root, float targetSizeMeters)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                return;
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            float maxExtent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float scale = maxExtent > 0.0001f ? targetSizeMeters / maxExtent : 1f;

            Transform t = root.transform;
            t.localScale = Vector3.one * scale;
            t.localPosition = -bounds.center * scale;

            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        private void DeactivateAllPropsAndMoons()
        {
            if (pooledMoonRenderers != null)
            {
                for (int i = 0; i < pooledMoonRenderers.Length; i++)
                {
                    if (pooledMoonRenderers[i] != null)
                    {
                        pooledMoonRenderers[i].gameObject.SetActive(false);
                    }
                }
            }

            if (journeyMoonOrbitLine != null)
            {
                journeyMoonOrbitLine.gameObject.SetActive(false);
            }

            if (prebuiltPropSlots != null)
            {
                for (int i = 0; i < prebuiltPropSlots.Length; i++)
                {
                    if (prebuiltPropSlots[i]?.RootObject != null)
                    {
                        prebuiltPropSlots[i].RootObject.SetActive(false);
                    }
                }
            }

            foreach (KeyValuePair<string, GameObject> kvp in _runtimeFallbackProps)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.SetActive(false);
                }
            }
        }

        private void ClearRuntimeFallbackProps()
        {
            foreach (KeyValuePair<string, GameObject> kvp in _runtimeFallbackProps)
            {
                if (kvp.Value != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(kvp.Value);
                    }
                    else
                    {
                        DestroyImmediate(kvp.Value);
                    }
                }
            }
            _runtimeFallbackProps.Clear();
        }

        private void TickDioramaAndSubtitles(float simDt, float unscaledDt)
        {
            OrbitalJourneyDestination dest = CurrentDestination;
            OrbitalJourneyViewpoint vp = CurrentViewpoint;
            if (dest == null || vp == null)
            {
                return;
            }

            // Gentle idle planet rotation around local tilted pole
            float spinSpeed = dest.PlanetDefinition != null ? dest.PlanetDefinition.AxialSpinDegPerSec * 0.45f : 6f;
            if (planetSpinTransform != null)
            {
                planetSpinTransform.Rotate(Vector3.up, spinSpeed * simDt, Space.Self);
            }

            if (earthCloudsRenderer != null && earthCloudsRenderer.gameObject.activeSelf)
            {
                _cloudExtraSpinAngle = (_cloudExtraSpinAngle + 2.5f * simDt) % 360f;
                earthCloudsRenderer.transform.Rotate(Vector3.up, (spinSpeed + 2.5f) * simDt, Space.Self);
            }

            // Companion moons: elliptical orbit around host planet (when enabled) + axial spin
            if (vp.ShowCompanionMoons && pooledMoonRenderers != null && dest.CompanionMoons != null)
            {
                int count = Mathf.Min(pooledMoonRenderers.Length, dest.CompanionMoons.Length);
                Vector3 planetCenter = dioramaRootTransform != null ? dioramaRootTransform.position : Vector3.zero;
                Quaternion observerYaw = dioramaRootTransform != null ? dioramaRootTransform.rotation : Quaternion.identity;
                float orbitScale = Mathf.Max(0.4f, vp.DioramaScaleMultiplier);

                for (int i = 0; i < count; i++)
                {
                    MeshRenderer mr = pooledMoonRenderers[i];
                    OrbitalJourneyMoonSpec spec = dest.CompanionMoons[i];
                    if (mr != null && mr.gameObject.activeSelf && spec != null)
                    {
                        mr.transform.Rotate(Vector3.up, spec.SpinDegPerSec * simDt, Space.Self);
                        if (spec.OrbitAroundPlanet && i < _moonOrbitAnglesDeg.Length)
                        {
                            float step = OrbitalEllipticalOrbitMath.EvaluateKeplerStepDegrees(
                                spec.OrbitAngularSpeedDegPerSec,
                                _moonOrbitAnglesDeg[i],
                                spec.OrbitEccentricity,
                                simDt);
                            _moonOrbitAnglesDeg[i] = Mathf.Repeat(_moonOrbitAnglesDeg[i] + step, 360f);
                            Vector3 localOffset = OrbitalEllipticalOrbitMath.EvaluateLocalOffset(
                                _moonOrbitAnglesDeg[i],
                                spec.OrbitSemiMajorAxisMeters * orbitScale,
                                spec.OrbitEccentricity,
                                Quaternion.Euler(spec.OrbitPlaneEulerAngles));
                            mr.transform.position = planetCenter + observerYaw * localOffset;
                        }
                    }
                }
            }

            // Subtitle timer (zero allocation; updates TMP text strictly when index advances)
            if (_audioTourController == null)
            {
                string[] lines = vp.SubtitleLinesVietnamese;
                if (lines.Length > 1 && journeyHud != null)
                {
                    _subtitleElapsed += unscaledDt;
                    float segmentDuration = vp.SubtitleSegmentSeconds;
                    if (_subtitleElapsed >= segmentDuration)
                    {
                        _subtitleElapsed -= segmentDuration;
                        _currentSubtitleIndex = (_currentSubtitleIndex + 1) % lines.Length;
                        journeyHud.SetSubtitleLine(lines[_currentSubtitleIndex]);
                    }
                }
            }
        }

        private bool ApplyOptionalNarrationAudio(AudioClip clip)
        {
            if (narrationAudioSource == null)
            {
                return false;
            }

            narrationAudioSource.Stop();
            narrationAudioSource.clip = clip;

            if (clip != null)
            {
                narrationAudioSource.Play();
                return true;
            }

            return false;
        }

        private void StopNarrationAudio()
        {
            _audioTourController?.StopAndReset();
            if (narrationAudioSource != null)
            {
                narrationAudioSource.Stop();
                narrationAudioSource.clip = null;
            }
        }

        private void PlayOptionalUiSfx()
        {
            if (uiSfxSource != null && uiSfxSource.isActiveAndEnabled && transitionSfxClip != null && Application.isPlaying)
            {
                uiSfxSource.PlayOneShot(transitionSfxClip, 0.35f);
            }
        }

        private void SetHudButtonsInteractable(bool interactable)
        {
            if (journeyHud != null)
            {
                journeyHud.SetInteractiveButtonsEnabled(interactable);
            }
        }

        private void EnsureJourneyContentVisible(bool visible)
        {
            if (journeyContentRoot != null && journeyContentRoot.activeSelf != visible)
            {
                journeyContentRoot.SetActive(visible);
            }
        }

        private void SyncJourneyRootForStartup()
        {
            if (!_isJourneyActive)
            {
                EnsureJourneyContentVisible(false);
            }
        }

        public void SetObserverReferenceTransform(Transform observerRig)
        {
            observerReferenceTransform = observerRig;
        }

        private void ResolveDependencies()
        {
            if (inputRouter == null && _injectedInputService == null)
            {
                inputRouter = OrbitalInputRouter.ActiveInstance;
                if (inputRouter == null)
                {
                    inputRouter = FindFirstObjectByType<OrbitalInputRouter>(FindObjectsInactive.Include);
                }
            }

            if (hubController == null)
            {
                hubController = GetComponent<OrbitalSolarSystemHubController>();
                if (hubController == null)
                {
                    hubController = FindFirstObjectByType<OrbitalSolarSystemHubController>(FindObjectsInactive.Include);
                }
            }

            if (menuContextBridge == null)
            {
                menuContextBridge = FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
            }

            if (gazeCoordinator == null)
            {
                gazeCoordinator = FindFirstObjectByType<OrbitalGazeCoordinator>(FindObjectsInactive.Include);
            }

            if (gazeDetector == null)
            {
                gazeDetector = gazeCoordinator != null && gazeCoordinator.TargetDetector != null
                    ? gazeCoordinator.TargetDetector
                    : FindFirstObjectByType<OrbitalGazeTargetDetector>(FindObjectsInactive.Include);
            }

            if (journeyHud == null && journeyContentRoot != null)
            {
                journeyHud = journeyContentRoot.GetComponentInChildren<OrbitalJourneyHUD>(true);
            }

            if (_journeyHudLazyFollow == null && journeyHud != null)
            {
                _journeyHudLazyFollow = journeyHud.GetComponent<ORBITAL.UI.VRLazyFollowPanel>();
            }
            if (_audioTourController == null && journeyHud != null)
            {
                _audioTourController = journeyHud.AudioTourController != null
                    ? journeyHud.AudioTourController
                    : journeyHud.GetComponent<ORBITAL.UI.VRAudioTourController>();
            }

            if (transitionController == null)
            {
                transitionController = FindFirstObjectByType<OrbitalJourneyTransition>(FindObjectsInactive.Include);
            }
        }

        private IOrbitalInputService ResolveInputService()
        {
            if (_injectedInputService != null)
            {
                if (_injectedInputService is UnityEngine.Object unityObj && unityObj == null)
                {
                    _injectedInputService = null;
                }
                else
                {
                    return _injectedInputService;
                }
            }

            if (inputRouter == null)
            {
                inputRouter = OrbitalInputRouter.ActiveInstance;
            }

            return inputRouter;
        }

        private void SubscribeAll()
        {
            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && !ReferenceEquals(_subscribedInputService, inputService))
            {
                UnsubscribeInputService();
                inputService.OnContextChanged += HandleContextChanged;
                inputService.OnGameplayInteract += HandleGameplayInteract;
                _subscribedInputService = inputService;
            }

            if (hubController != null && !ReferenceEquals(_subscribedHubController, hubController))
            {
                UnsubscribeHubController();
                hubController.OnStartJourneyRequested += HandleHubStartJourneyRequested;
                _subscribedHubController = hubController;
            }

            if (journeyHud != null && !ReferenceEquals(_subscribedHud, journeyHud))
            {
                UnsubscribeHud();
                journeyHud.OnTopicSelected += HandleHudTopicSelected;
                journeyHud.OnPreviousViewpointRequested += HandleHudPreviousViewpoint;
                journeyHud.OnNextViewpointRequested += HandleHudNextViewpoint;
                journeyHud.OnPreviousPlanetRequested += HandleHudPreviousPlanet;
                journeyHud.OnNextPlanetRequested += HandleHudNextPlanet;
                journeyHud.OnReturnToHubRequested += HandleHudReturnToHub;
                journeyHud.OnToggleAudioRequested += HandleHudToggleAudio;
                _subscribedHud = journeyHud;
            }

            if (menuContextBridge != null && !ReferenceEquals(_registeredBackBridge, menuContextBridge))
            {
                if (_registeredBackBridge != null)
                {
                    _registeredBackBridge.ClearGameplayBackInterceptor(HandleGameplayBackIntercepted);
                }
                menuContextBridge.SetGameplayBackInterceptor(HandleGameplayBackIntercepted);
                _registeredBackBridge = menuContextBridge;
            }
        }

        private void UnsubscribeAll()
        {
            UnsubscribeInputService();
            UnsubscribeHubController();
            UnsubscribeHud();

            if (_registeredBackBridge != null)
            {
                _registeredBackBridge.ClearGameplayBackInterceptor(HandleGameplayBackIntercepted);
                _registeredBackBridge = null;
            }
        }

        private void UnsubscribeInputService()
        {
            if (_subscribedInputService != null)
            {
                if (!(_subscribedInputService is UnityEngine.Object unityObj && unityObj == null))
                {
                    _subscribedInputService.OnContextChanged -= HandleContextChanged;
                    _subscribedInputService.OnGameplayInteract -= HandleGameplayInteract;
                }
                _subscribedInputService = null;
            }
        }

        private void UnsubscribeHubController()
        {
            if (_subscribedHubController != null)
            {
                _subscribedHubController.OnStartJourneyRequested -= HandleHubStartJourneyRequested;
                _subscribedHubController = null;
            }
        }

        private void UnsubscribeHud()
        {
            if (_subscribedHud != null)
            {
                _subscribedHud.OnTopicSelected -= HandleHudTopicSelected;
                _subscribedHud.OnPreviousViewpointRequested -= HandleHudPreviousViewpoint;
                _subscribedHud.OnNextViewpointRequested -= HandleHudNextViewpoint;
                _subscribedHud.OnPreviousPlanetRequested -= HandleHudPreviousPlanet;
                _subscribedHud.OnNextPlanetRequested -= HandleHudNextPlanet;
                _subscribedHud.OnReturnToHubRequested -= HandleHudReturnToHub;
                _subscribedHud.OnToggleAudioRequested -= HandleHudToggleAudio;
                _subscribedHud = null;
            }
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext next)
        {
            if (next != OrbitalInputContext.Gameplay && (_isJourneyActive || _isTransitionPending))
            {
                ExitJourneyImmediate();
            }
        }

        private bool HandleGameplayBackIntercepted()
        {
            if (!isActiveAndEnabled)
            {
                return false;
            }

            if (!_isJourneyActive && !_isTransitionPending)
            {
                return false;
            }

            if (!IsTransitioning)
            {
                ReturnToHub(skipFade: false);
            }

            return true;
        }

        private void HandleGameplayInteract()
        {
            if (!isActiveAndEnabled || !_isJourneyActive || IsTransitioning)
            {
                return;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && inputService.CurrentContext != OrbitalInputContext.Gameplay)
            {
                return;
            }

            if (Application.isPlaying && _hasPhysicalInteractTriggered && _lastPhysicalInteractFrame == Time.frameCount)
            {
                return;
            }

            OrbitalDetectedGazeTarget detected = ResolveCurrentGazeDetection();
            if (!detected.IsValidTarget || detected.Category != OrbitalGazeTargetCategory.Gameplay3D)
            {
                return;
            }

            IOrbitalGazeInteractable target = detected.GameplayInteractable;
            if (target == null || (target is UnityEngine.Object unityObj && unityObj == null))
            {
                return;
            }

            if (target is Behaviour behaviour && !behaviour.isActiveAndEnabled)
            {
                return;
            }

            _hasPhysicalInteractTriggered = true;
            _lastPhysicalInteractFrame = Time.frameCount;
            target.OnGazeActivate();
        }

        private OrbitalDetectedGazeTarget ResolveCurrentGazeDetection()
        {
            if (gazeCoordinator != null && gazeCoordinator.CurrentDetection.IsValidTarget)
            {
                return gazeCoordinator.CurrentDetection;
            }

            if (gazeDetector != null && gazeDetector.CurrentDetection.IsValidTarget)
            {
                return gazeDetector.CurrentDetection;
            }

            return OrbitalDetectedGazeTarget.None;
        }

        private void HandleHubStartJourneyRequested(OrbitalPlanetDefinition definition)
        {
            if (!isActiveAndEnabled || definition == null || IsTransitioning || _isJourneyActive)
            {
                return;
            }

            StartJourney(definition, skipFade: false);
        }

        private void HandleHudTopicSelected(int index) => SelectViewpoint(index);
        private void HandleHudPreviousViewpoint() => PreviousViewpoint();
        private void HandleHudNextViewpoint() => NextViewpoint();
        private void HandleHudPreviousPlanet() => PreviousPlanet();
        private void HandleHudNextPlanet() => NextPlanet();
        private void HandleHudReturnToHub() => ReturnToHub();
        private void HandleHudToggleAudio() => ToggleNarrationPlayback();

#if UNITY_EDITOR
        public void ApplyEditorPreview(string planetId, int viewpointIndex)
        {
            ResolveDependencies();
            if (journeyCatalog == null)
            {
                return;
            }

            int destIdx = journeyCatalog.IndexOfPlanetId(planetId);
            if (destIdx < 0)
            {
                destIdx = 0;
            }

            _isJourneyActive = true;
            EnsureJourneyContentVisible(true);
            ApplyDestinationAndViewpoint(destIdx, viewpointIndex, emitEnterEvent: false);
        }

        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
