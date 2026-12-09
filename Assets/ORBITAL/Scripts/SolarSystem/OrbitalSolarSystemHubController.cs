using System;
using ORBITAL.Gaze;
using ORBITAL.Input;
using TMPro;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Coordinates the Phase 1 Solar System Exploration Hub inside <c>MainVRScene</c>:
    /// - Shows interactive Solar System content strictly when <see cref="OrbitalInputContext.Gameplay"/> is active
    ///   and cleanly hides/resets it when returning to the VR Menu or exiting VR.
    /// - Bridges the single existing <see cref="OrbitalGazeCoordinator"/> / <see cref="OrbitalGazeTargetDetector"/>
    ///   plus <see cref="IOrbitalInputService.OnGameplayInteract"/> (Xbox A / Keyboard E / Space) without
    ///   duplicating Gaze, Dwell, input routing, or exit logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSolarSystemHubController : MonoBehaviour
    {
        [Header("Catalog & Hub Subsystems")]
        [SerializeField] private OrbitalSolarSystemCatalog catalog;
        [SerializeField] private GameObject hubContentRoot;
        [SerializeField] private GameObject hubHudCanvasRoot;
        [SerializeField] private OrbitalSolarSystemOrbitController orbitController;
        [SerializeField] private OrbitalPlanetInfoPanel infoPanel;
        [SerializeField] private TMP_Text scaleDisclaimerBannerText;
        [SerializeField] private TMP_Text hoverPromptText;
        [SerializeField] private OrbitalGazeActionButton enterCreatorButton;
        [SerializeField] private OrbitalPlanetInteractable[] planets = Array.Empty<OrbitalPlanetInteractable>();

        [Header("Existing ORBITAL Input & Gaze")]
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private OrbitalGazeCoordinator gazeCoordinator;
        [SerializeField] private OrbitalGazeTargetDetector gazeDetector;
        [SerializeField] private Transform observerRigTransform;

        private static readonly Vector3 InfoPanelEyeRelativeOffset = new Vector3(0f, -0.71f, 2.86f);

        private IOrbitalInputService _injectedInputService;
        private IOrbitalInputService _subscribedInputService;
        private OrbitalPlanetInfoPanel _subscribedInfoPanel;
        private OrbitalGazeActionButton _subscribedEnterCreatorButton;
        private OrbitalPlanetInteractable _selectedPlanet;
        private OrbitalPlanetInteractable _hoveredPlanet;
        private int _lastPhysicalInteractFrame = -1;
        private bool _hasPhysicalInteractTriggered;
        private bool _isSuspendedByJourney;
        private bool _isCreatorModeActive;

        public OrbitalSolarSystemCatalog Catalog => catalog;
        public GameObject HubContentRoot => hubContentRoot;
        public GameObject HubHudCanvasRoot => hubHudCanvasRoot;
        public OrbitalGazeActionButton EnterCreatorButton => enterCreatorButton;
        public OrbitalSolarSystemOrbitController OrbitController => orbitController;
        public OrbitalPlanetInfoPanel InfoPanel => infoPanel;
        public OrbitalPlanetInteractable[] Planets => planets ?? Array.Empty<OrbitalPlanetInteractable>();
        public OrbitalPlanetInteractable SelectedPlanet => _selectedPlanet;
        public OrbitalPlanetInteractable HoveredPlanet => _hoveredPlanet;
        public OrbitalPlanetDefinition SelectedDefinition => _selectedPlanet != null ? _selectedPlanet.Definition : null;

        public bool IsHubActive => hubContentRoot != null ? hubContentRoot.activeSelf : gameObject.activeSelf;
        public bool IsSuspendedByJourney => _isSuspendedByJourney;
        public bool IsCreatorModeActive => _isCreatorModeActive;
        public bool IsSubscribedToInput => _subscribedInputService != null;
        public int SelectionCount { get; private set; }
        public int CloseCount { get; private set; }

        public event Action<OrbitalPlanetDefinition> OnPlanetSelected;
        public event Action<OrbitalPlanetDefinition> OnStartJourneyRequested;
        public event Action OnSelectionCleared;
        public event Action OnEnterCreatorRequested;
        public event Action<OrbitalPlanetDefinition> OnCreatorPlanetSelected;

        private void Awake()
        {
            ResolveDependencies();
            ApplyStaticNotices();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            ApplyStaticNotices();
            SubscribeAll();
            SyncVisibilityFromContext();
        }

        private void Start()
        {
            ResolveDependencies();
            if (isActiveAndEnabled && _subscribedInputService == null)
            {
                SubscribeAll();
            }
            SyncVisibilityFromContext();
        }

        private void OnDisable()
        {
            UnsubscribeAll();
            ClearTransientInteractionState();
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
            OnPlanetSelected = null;
            OnStartJourneyRequested = null;
            OnSelectionCleared = null;
            OnEnterCreatorRequested = null;
            OnCreatorPlanetSelected = null;
        }

        public void ConfigureCreatorControls(
            GameObject hudCanvasRoot,
            OrbitalGazeActionButton enterCreatorBtn)
        {
            UnsubscribeEnterCreatorButton();
            hubHudCanvasRoot = hudCanvasRoot;
            enterCreatorButton = enterCreatorBtn;
            if (isActiveAndEnabled)
            {
                SubscribeAll();
            }
            SyncHudVisibility();
        }

        public void SetCreatorModeActive(bool active)
        {
            if (_isCreatorModeActive == active)
            {
                return;
            }

            _isCreatorModeActive = active;
            if (_isCreatorModeActive)
            {
                ClearTransientInteractionState();
            }

            SyncHudVisibility();
            if (!_isCreatorModeActive && IsHubActive)
            {
                RefreshHoverPrompt();
            }
        }

        /// <summary>
        /// Programmatic dependency injection for scene assembly or deterministic EditMode/PlayMode tests.
        /// </summary>
        public void Configure(
            OrbitalSolarSystemCatalog systemCatalog,
            GameObject contentRoot,
            OrbitalSolarSystemOrbitController orbitCtrl,
            OrbitalPlanetInfoPanel panel,
            OrbitalPlanetInteractable[] planetInteractables,
            IOrbitalInputService inputService,
            OrbitalGazeCoordinator coordinator = null,
            OrbitalGazeTargetDetector detector = null,
            TMP_Text disclaimerBanner = null,
            TMP_Text hoverLabel = null)
        {
            UnsubscribeAll();
            ClearTransientInteractionState();

            catalog = systemCatalog;
            hubContentRoot = contentRoot;
            orbitController = orbitCtrl;
            infoPanel = panel;
            planets = planetInteractables ?? Array.Empty<OrbitalPlanetInteractable>();
            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            gazeCoordinator = coordinator;
            gazeDetector = detector;
            scaleDisclaimerBannerText = disclaimerBanner;
            hoverPromptText = hoverLabel;

            ApplyStaticNotices();

            if (isActiveAndEnabled)
            {
                SubscribeAll();
                SyncVisibilityFromContext();
            }
        }

        public void SelectPlanet(OrbitalPlanetInteractable target)
        {
            if (target == null || target.Definition == null)
            {
                return;
            }

            if (_selectedPlanet != null && !ReferenceEquals(_selectedPlanet, target))
            {
                _selectedPlanet.SetSelected(false);
            }

            _selectedPlanet = target;
            _selectedPlanet.SetSelected(true);
            SelectionCount++;

            if (infoPanel != null)
            {
                if (!infoPanel.IsOpen && OrbitalObserverFrame.HasActiveCamera())
                {
                    OrbitalObserverFrame.PlaceInFrontOfCurrentObserver(
                        infoPanel.transform,
                        observerRigTransform,
                        InfoPanelEyeRelativeOffset,
                        pitchTowardEye: true);
                }

                string disclaimer = catalog != null ? catalog.ScaleDisclaimerVietnamese : null;
                infoPanel.ShowPlanet(target.Definition, disclaimer);
            }

            OnPlanetSelected?.Invoke(target.Definition);
        }

        public void SelectPlanetById(string planetId)
        {
            if (planets == null || string.IsNullOrEmpty(planetId))
            {
                return;
            }

            for (int i = 0; i < planets.Length; i++)
            {
                OrbitalPlanetInteractable candidate = planets[i];
                if (candidate != null &&
                    candidate.Definition != null &&
                    string.Equals(candidate.Definition.PlanetId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    SelectPlanet(candidate);
                    return;
                }
            }
        }

        public void ClearSelectionAndClosePanel()
        {
            if (_selectedPlanet != null)
            {
                _selectedPlanet.SetSelected(false);
                _selectedPlanet = null;
            }

            if (infoPanel != null && infoPanel.IsOpen)
            {
                infoPanel.HidePanel();
            }

            CloseCount++;
            OnSelectionCleared?.Invoke();
        }

        public void SetSuspendedByJourney(bool suspended)
        {
            if (_isSuspendedByJourney == suspended)
            {
                return;
            }

            _isSuspendedByJourney = suspended;
            SyncVisibilityFromContext();
        }

        public void SyncVisibilityFromContext()
        {
            IOrbitalInputService inputService = ResolveInputService();
            bool shouldShowHub = !_isSuspendedByJourney &&
                (inputService == null || inputService.CurrentContext == OrbitalInputContext.Gameplay);
            SetHubContentActive(shouldShowHub);
        }

        private void SetHubContentActive(bool active)
        {
            if (hubContentRoot != null && hubContentRoot.activeSelf != active)
            {
                hubContentRoot.SetActive(active);
            }

            if (!active)
            {
                _isCreatorModeActive = false;
                if (orbitController != null)
                {
                    orbitController.IsPaused = true;
                }

                SyncHudVisibility();
                ClearTransientInteractionState();
            }
            else
            {
                if (orbitController != null)
                {
                    orbitController.IsPaused = false;
                }

                SyncHudVisibility();

                // Always start hub viewing cleanly without stale popup from a previous Gameplay visit.
                if (_selectedPlanet == null && infoPanel != null && infoPanel.IsOpen)
                {
                    infoPanel.HidePanel();
                }

                if (!_isCreatorModeActive)
                {
                    RefreshHoverPrompt();
                }
            }
        }

        private void ClearTransientInteractionState()
        {
            if (_hoveredPlanet != null)
            {
                _hoveredPlanet = null;
            }

            if (_selectedPlanet != null)
            {
                _selectedPlanet.SetSelected(false);
                _selectedPlanet = null;
            }

            if (planets != null)
            {
                for (int i = 0; i < planets.Length; i++)
                {
                    if (planets[i] != null)
                    {
                        planets[i].ResetInteractionState();
                    }
                }
            }

            if (infoPanel != null)
            {
                infoPanel.HidePanel();
            }

            if (hoverPromptText != null)
            {
                hoverPromptText.text = string.Empty;
            }
        }

        private void ApplyStaticNotices()
        {
            if (scaleDisclaimerBannerText != null && catalog != null)
            {
                scaleDisclaimerBannerText.text = catalog.ScaleDisclaimerVietnamese;
            }
        }

        private void ResolveDependencies()
        {
            if (inputRouter == null && _injectedInputService == null)
            {
                inputRouter = OrbitalInputRouter.ActiveInstance;
                if (inputRouter == null)
                {
                    inputRouter = FindFirstObjectByType<OrbitalInputRouter>();
                }
            }

            if (gazeCoordinator == null)
            {
                gazeCoordinator = FindFirstObjectByType<OrbitalGazeCoordinator>();
            }

            if (gazeDetector == null)
            {
                gazeDetector = gazeCoordinator != null && gazeCoordinator.TargetDetector != null
                    ? gazeCoordinator.TargetDetector
                    : FindFirstObjectByType<OrbitalGazeTargetDetector>();
            }

            if (hubContentRoot == null)
            {
                OrbitalSolarSystemOrbitController foundOrbit = orbitController != null
                    ? orbitController
                    : FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
                if (foundOrbit != null && foundOrbit.transform.parent != null)
                {
                    hubContentRoot = foundOrbit.transform.parent.gameObject;
                }
            }

            if (orbitController == null)
            {
                orbitController = hubContentRoot != null
                    ? hubContentRoot.GetComponentInChildren<OrbitalSolarSystemOrbitController>(true)
                    : null;
                if (orbitController == null)
                {
                    orbitController = FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
                }
            }

            if (infoPanel == null)
            {
                infoPanel = hubContentRoot != null
                    ? hubContentRoot.GetComponentInChildren<OrbitalPlanetInfoPanel>(true)
                    : null;
                if (infoPanel == null)
                {
                    infoPanel = FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
                }
            }

            if (planets == null || planets.Length == 0)
            {
                planets = hubContentRoot != null
                    ? hubContentRoot.GetComponentsInChildren<OrbitalPlanetInteractable>(true)
                    : FindObjectsByType<OrbitalPlanetInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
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

            if (infoPanel != null && !ReferenceEquals(_subscribedInfoPanel, infoPanel))
            {
                UnsubscribeInfoPanel();
                infoPanel.OnCloseRequested += HandleInfoPanelCloseRequested;
                infoPanel.OnStartJourneyRequested += HandleInfoPanelStartJourneyRequested;
                _subscribedInfoPanel = infoPanel;
            }

            if (enterCreatorButton != null && !ReferenceEquals(_subscribedEnterCreatorButton, enterCreatorButton))
            {
                UnsubscribeEnterCreatorButton();
                enterCreatorButton.OnActivated += HandleEnterCreatorButtonActivated;
                _subscribedEnterCreatorButton = enterCreatorButton;
            }

            if (planets != null)
            {
                for (int i = 0; i < planets.Length; i++)
                {
                    OrbitalPlanetInteractable planet = planets[i];
                    if (planet == null)
                    {
                        continue;
                    }

                    planet.OnPlanetActivated -= HandlePlanetActivated;
                    planet.OnPlanetActivated += HandlePlanetActivated;
                    planet.OnPlanetHoverChanged -= HandlePlanetHoverChanged;
                    planet.OnPlanetHoverChanged += HandlePlanetHoverChanged;
                }
            }
        }

        private void UnsubscribeAll()
        {
            UnsubscribeInputService();
            UnsubscribeInfoPanel();
            UnsubscribeEnterCreatorButton();

            if (planets != null)
            {
                for (int i = 0; i < planets.Length; i++)
                {
                    OrbitalPlanetInteractable planet = planets[i];
                    if (planet == null)
                    {
                        continue;
                    }

                    planet.OnPlanetActivated -= HandlePlanetActivated;
                    planet.OnPlanetHoverChanged -= HandlePlanetHoverChanged;
                }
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

        private void UnsubscribeInfoPanel()
        {
            if (_subscribedInfoPanel != null)
            {
                _subscribedInfoPanel.OnCloseRequested -= HandleInfoPanelCloseRequested;
                _subscribedInfoPanel.OnStartJourneyRequested -= HandleInfoPanelStartJourneyRequested;
                _subscribedInfoPanel = null;
            }
        }

        private void UnsubscribeEnterCreatorButton()
        {
            if (_subscribedEnterCreatorButton != null)
            {
                _subscribedEnterCreatorButton.OnActivated -= HandleEnterCreatorButtonActivated;
                _subscribedEnterCreatorButton = null;
            }
        }

        public void SetObserverRigTransform(Transform rig) => observerRigTransform = rig;

        private void SyncHudVisibility()
        {
            if (hubHudCanvasRoot != null)
            {
                bool shouldShowHud = !_isCreatorModeActive;
                if (hubHudCanvasRoot.activeSelf != shouldShowHud)
                {
                    hubHudCanvasRoot.SetActive(shouldShowHud);
                }
            }
        }

        private void HandleEnterCreatorButtonActivated()
        {
            if (!isActiveAndEnabled || !IsHubActive || _isSuspendedByJourney)
            {
                return;
            }

            OnEnterCreatorRequested?.Invoke();
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext next)
        {
            SyncVisibilityFromContext();
        }

        private void HandleGameplayInteract()
        {
            if (!isActiveAndEnabled || !IsHubActive)
            {
                return;
            }

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && inputService.CurrentContext != OrbitalInputContext.Gameplay)
            {
                return;
            }

            // Prevent duplicate physical activation inside the exact same runtime frame.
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

        private void HandlePlanetActivated(OrbitalPlanetInteractable planet)
        {
            if (!IsHubActive)
            {
                return;
            }

            if (_isCreatorModeActive)
            {
                if (planet != null && planet.Definition != null)
                {
                    OnCreatorPlanetSelected?.Invoke(planet.Definition);
                }
                return;
            }

            SelectPlanet(planet);
        }

        private void HandlePlanetHoverChanged(OrbitalPlanetInteractable planet, bool hovered)
        {
            if (hovered)
            {
                _hoveredPlanet = planet;
            }
            else if (ReferenceEquals(_hoveredPlanet, planet))
            {
                _hoveredPlanet = null;
            }

            RefreshHoverPrompt();
        }

        private void HandleInfoPanelCloseRequested()
        {
            if (_selectedPlanet != null)
            {
                _selectedPlanet.SetSelected(false);
                _selectedPlanet = null;
            }

            CloseCount++;
            OnSelectionCleared?.Invoke();
        }

        private void HandleInfoPanelStartJourneyRequested(OrbitalPlanetDefinition definition)
        {
            if (!isActiveAndEnabled || !IsHubActive || _isSuspendedByJourney || definition == null)
            {
                return;
            }

            OnStartJourneyRequested?.Invoke(definition);
        }

        private void RefreshHoverPrompt()
        {
            if (hoverPromptText == null)
            {
                return;
            }

            if (_hoveredPlanet != null && _hoveredPlanet.Definition != null)
            {
                OrbitalPlanetDefinition def = _hoveredPlanet.Definition;
                hoverPromptText.text = $"Đang nhìn: {def.VietnameseName} ({def.InternationalName}) — Giữ ánh nhìn hoặc nhấn A / E để xem thông tin";
            }
            else
            {
                hoverPromptText.text = "Hãy nhìn vào một hành tinh và giữ ánh nhìn hoặc nhấn A / E để khám phá";
            }
        }

#if UNITY_EDITOR
        internal void InvokeAwakeForEditModeTests() => Awake();
        internal void InvokeOnEnableForEditModeTests() => OnEnable();
        internal void InvokeStartForEditModeTests() => Start();
        internal void InvokeOnDisableForEditModeTests() => OnDisable();
        internal void InvokeOnDestroyForEditModeTests() => OnDestroy();
#endif
    }
}
