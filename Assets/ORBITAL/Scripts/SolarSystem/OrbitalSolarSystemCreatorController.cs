using System;
using ORBITAL.Input;
using ORBITAL.UI;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Coordinates Phase 3.1 Solar System Creator Lite (<c>KIẾN TẠO HỆ MẶT TRỜI</c>) inside <c>MainVRScene</c>.
    /// Adjusts runtime-only orbital radius, orbital inclination, revolution speed, and axial rotation speed
    /// directly via <see cref="OrbitalSolarSystemOrbitController"/> without modifying ScriptableObject assets,
    /// persisting settings to PlayerPrefs/disk, restarting XR, or adding duplicate scene systems.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalSolarSystemCreatorController : MonoBehaviour
    {
        public const float RadiusStepMultiplier = 0.05f;
        public const float InclinationStepDegrees = 3.0f;
        public const float SpeedStepMultiplier = 0.25f;

        [Header("Creator Subsystems")]
        [SerializeField] private OrbitalSolarSystemOrbitController orbitController;
        [SerializeField] private OrbitalSolarSystemHubController hubController;
        [SerializeField] private OrbitalSolarSystemCreatorPanel creatorPanel;
        [SerializeField] private OrbitalMenuContextBridge menuContextBridge;
        [SerializeField] private OrbitalInputRouter inputRouter;
        [SerializeField] private Transform observerRigTransform;
        [SerializeField] private bool snapPanelInFrontOfObserverOnEnter = true;

        private static readonly Vector3 CreatorPanelEyeRelativeOffset = new Vector3(0f, -0.56f, 1.92f);

        public void SetObserverRigTransform(Transform rig) => observerRigTransform = rig;

        private IOrbitalInputService _injectedInputService;
        private IOrbitalInputService _subscribedInputService;
        private OrbitalSolarSystemHubController _subscribedHubController;
        private OrbitalSolarSystemCreatorPanel _subscribedCreatorPanel;
        private OrbitalMenuContextBridge _registeredBackBridge;

        private OrbitalSolarSystemOrbitController.PlanetInitialDefaults[] _cachedInitialDefaults =
            Array.Empty<OrbitalSolarSystemOrbitController.PlanetInitialDefaults>();
        private bool _isCreatorActive;
        private bool _isResettingWorkshop;
        private int _selectedPlanetIndex;

        public OrbitalSolarSystemOrbitController OrbitController => orbitController;
        public OrbitalSolarSystemHubController HubController => hubController;
        public OrbitalSolarSystemCreatorPanel CreatorPanel => creatorPanel;

        public bool IsCreatorActive => _isCreatorActive;
        public int SelectedPlanetIndex => _selectedPlanetIndex;
        public bool HasCachedInitialDefaults =>
            _cachedInitialDefaults != null && _cachedInitialDefaults.Length > 0;
        public OrbitalPlanetDefinition SelectedPlanetDefinition =>
            orbitController != null ? orbitController.GetPlanetDefinition(_selectedPlanetIndex) : null;

        public int CreatorEnterCount { get; private set; }
        public int CreatorExitCount { get; private set; }
        public int AdjustmentCount { get; private set; }

        public event Action OnCreatorEntered;
        public event Action OnCreatorExited;
        public event Action<int> OnSelectedPlanetChanged;

        private void Awake()
        {
            ResolveDependencies();
            CacheInitialPlanetDefaults();
            if (creatorPanel != null)
            {
                creatorPanel.HidePanel();
            }
        }

        private void OnEnable()
        {
            ResolveDependencies();
            SubscribeAll();
            if (!_isCreatorActive && creatorPanel != null)
            {
                creatorPanel.HidePanel();
            }
        }

        private void Start()
        {
            ResolveDependencies();
            if (isActiveAndEnabled)
            {
                SubscribeAll();
            }
        }

        private void OnDisable()
        {
            UnsubscribeAll();
            ExitCreatorModeImmediate();
        }

        private void OnDestroy()
        {
            UnsubscribeAll();
            OnCreatorEntered = null;
            OnCreatorExited = null;
            OnSelectedPlanetChanged = null;
        }

        public void Configure(
            OrbitalSolarSystemOrbitController orbitCtrl,
            OrbitalSolarSystemHubController hubCtrl,
            OrbitalSolarSystemCreatorPanel panel,
            OrbitalMenuContextBridge backBridge,
            IOrbitalInputService inputService)
        {
            UnsubscribeAll();
            ExitCreatorModeImmediate();

            orbitController = orbitCtrl;
            hubController = hubCtrl;
            creatorPanel = panel;
            menuContextBridge = backBridge;
            _injectedInputService = inputService;
            inputRouter = inputService as OrbitalInputRouter;
            CacheInitialPlanetDefaults(forceRecapture: true);

            if (isActiveAndEnabled)
            {
                SubscribeAll();
                if (creatorPanel != null)
                {
                    creatorPanel.HidePanel();
                }
            }
        }

        public bool EnterCreatorMode(int initialPlanetIndex = 0)
        {
            ResolveDependencies();

            IOrbitalInputService inputService = ResolveInputService();
            if (inputService != null && inputService.CurrentContext != OrbitalInputContext.Gameplay)
            {
                return false;
            }

            if (hubController != null && (!hubController.IsHubActive || hubController.IsSuspendedByJourney))
            {
                return false;
            }

            if (orbitController == null || orbitController.EntryCount == 0)
            {
                return false;
            }

            if (!_isCreatorActive)
            {
                _isCreatorActive = true;
                CreatorEnterCount++;
                hubController?.SetCreatorModeActive(true);
            }

            int safeIndex = Mathf.Clamp(initialPlanetIndex, 0, orbitController.EntryCount - 1);
            SelectPlanet(safeIndex);

            if (creatorPanel != null)
            {
                if (snapPanelInFrontOfObserverOnEnter && !creatorPanel.IsOpen && OrbitalObserverFrame.HasActiveCamera())
                {
                    OrbitalObserverFrame.PlaceInFrontOfCurrentObserver(
                        creatorPanel.transform,
                        observerRigTransform,
                        CreatorPanelEyeRelativeOffset,
                        pitchTowardEye: false);
                    creatorPanel.transform.rotation *= Quaternion.Euler(25f, 0f, 0f);
                }

                creatorPanel.ShowPanel();
                RefreshPanelValues();
            }

            OnCreatorEntered?.Invoke();
            return true;
        }

        public void ExitCreatorMode()
        {
            if (!_isCreatorActive)
            {
                return;
            }

            ClearSelectedPlanetVisual();
            _isCreatorActive = false;
            CreatorExitCount++;

            if (creatorPanel != null)
            {
                creatorPanel.HidePanel();
            }

            if (hubController != null)
            {
                hubController.SetCreatorModeActive(false);
            }

            OnCreatorExited?.Invoke();
        }

        public void SelectPlanet(int index)
        {
            if (orbitController == null || orbitController.EntryCount == 0)
            {
                return;
            }

            int clamped = Mathf.Clamp(index, 0, orbitController.EntryCount - 1);
            ClearSelectedPlanetVisual();
            _selectedPlanetIndex = clamped;
            ApplySelectedPlanetVisual();
            RefreshPanelValues();
            OnSelectedPlanetChanged?.Invoke(_selectedPlanetIndex);
        }

        public void SelectPlanetById(string planetId)
        {
            if (orbitController == null || string.IsNullOrEmpty(planetId))
            {
                return;
            }

            int idx = orbitController.GetPlanetIndexById(planetId);
            if (idx >= 0)
            {
                SelectPlanet(idx);
            }
        }

        public void AdjustRadiusSteps(int deltaSteps)
        {
            if (orbitController == null || !_isCreatorActive)
            {
                return;
            }

            float current = orbitController.GetPlanetDesiredRadiusMultiplier(_selectedPlanetIndex);
            float next = RoundToIncrement(current + deltaSteps * RadiusStepMultiplier, RadiusStepMultiplier);
            SetOrbitRadiusMultiplier(next);
        }

        public void SetOrbitRadiusMultiplier(float multiplier)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetOrbitRadiusMultiplier(_selectedPlanetIndex, multiplier);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public void AdjustInclinationSteps(int deltaSteps)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            float current = orbitController.GetPlanetInclinationDegrees(_selectedPlanetIndex);
            float next = RoundToIncrement(current + deltaSteps * InclinationStepDegrees, 0.5f);
            SetInclinationOffsetDegrees(next);
        }

        public void SetInclinationOffsetDegrees(float degrees)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetInclinationOffsetDegrees(_selectedPlanetIndex, degrees);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public void AdjustOrbitSpeedSteps(int deltaSteps)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            float current = orbitController.GetPlanetOrbitSpeedMultiplier(_selectedPlanetIndex);
            float next = RoundToIncrement(current + deltaSteps * SpeedStepMultiplier, SpeedStepMultiplier);
            SetOrbitSpeedMultiplier(next);
        }

        public void SetOrbitSpeedMultiplier(float multiplier)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetOrbitSpeedMultiplier(_selectedPlanetIndex, multiplier);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public void AdjustSpinSpeedSteps(int deltaSteps)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            float current = orbitController.GetPlanetSpinSpeedMultiplier(_selectedPlanetIndex);
            float next = RoundToIncrement(current + deltaSteps * SpeedStepMultiplier, SpeedStepMultiplier);
            SetSpinSpeedMultiplier(next);
        }

        public void SetSpinSpeedMultiplier(float multiplier)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetSpinSpeedMultiplier(_selectedPlanetIndex, multiplier);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public void SetCombinedSpeedMultiplier(float multiplier)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetOrbitSpeedMultiplier(_selectedPlanetIndex, multiplier);
            orbitController.SetPlanetSpinSpeedMultiplier(_selectedPlanetIndex, multiplier);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public void SetVisualScaleMultiplier(float multiplier)
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return;
            }

            orbitController.SetPlanetVisualScaleMultiplier(_selectedPlanetIndex, multiplier);
            AdjustmentCount++;
            RefreshPanelValues();
        }

        public bool SpawnCustomPlanet()
        {
            if (orbitController == null || !_isCreatorActive || _isResettingWorkshop)
            {
                return false;
            }

            bool spawned = orbitController.SpawnCustomPlanet();
            if (spawned)
            {
                AdjustmentCount++;
                RefreshPanelValues();
            }
            return spawned;
        }

        public void ResetWorkshopToDefaults()
        {
            if (orbitController == null || _isResettingWorkshop)
            {
                return;
            }

            CacheInitialPlanetDefaults();
            _isResettingWorkshop = true;
            try
            {
                orbitController.ResetAllCreatorOverrides();
                orbitController.ResetToInitialAngles();
                if (_isCreatorActive)
                {
                    ClearSelectedPlanetVisual();
                    ApplySelectedPlanetVisual();
                }
                RefreshPanelValues();
            }
            finally
            {
                _isResettingWorkshop = false;
            }
        }

        private void CacheInitialPlanetDefaults(bool forceRecapture = false)
        {
            if (orbitController == null || orbitController.EntryCount == 0)
            {
                if (forceRecapture)
                {
                    _cachedInitialDefaults = Array.Empty<OrbitalSolarSystemOrbitController.PlanetInitialDefaults>();
                }
                return;
            }

            int count = orbitController.EntryCount;
            if (!forceRecapture && _cachedInitialDefaults != null && _cachedInitialDefaults.Length == count)
            {
                return;
            }

            _cachedInitialDefaults = new OrbitalSolarSystemOrbitController.PlanetInitialDefaults[count];
            for (int i = 0; i < count; i++)
            {
                _cachedInitialDefaults[i] = orbitController.GetInitialDefaults(i);
            }
        }

        public void RefreshPanelValues()
        {
            if (creatorPanel == null || orbitController == null)
            {
                return;
            }

            OrbitalPlanetDefinition def = orbitController.GetPlanetDefinition(_selectedPlanetIndex);
            float radiusMult = orbitController.GetPlanetDesiredRadiusMultiplier(_selectedPlanetIndex);
            float orbitSpeedMult = orbitController.GetPlanetOrbitSpeedMultiplier(_selectedPlanetIndex);
            float spinSpeedMult = orbitController.GetPlanetSpinSpeedMultiplier(_selectedPlanetIndex);
            float scaleMult = orbitController.GetPlanetVisualScaleMultiplier(_selectedPlanetIndex);

            creatorPanel.UpdateDisplay(
                _selectedPlanetIndex,
                def,
                radiusMult,
                orbitController.GetPlanetEffectiveRadiusMeters(_selectedPlanetIndex),
                orbitController.GetPlanetInclinationDegrees(_selectedPlanetIndex),
                orbitSpeedMult,
                spinSpeedMult);

            creatorPanel.UpdateWorkshopVisuals(
                radiusMult,
                orbitSpeedMult,
                scaleMult,
                orbitController.CustomPlanetCount,
                OrbitalSolarSystemOrbitController.MaxCustomPlanets);
        }

        private void ExitCreatorModeImmediate()
        {
            if (_isCreatorActive)
            {
                ExitCreatorMode();
            }
            else if (creatorPanel != null)
            {
                creatorPanel.HidePanel();
            }
        }

        private void ApplySelectedPlanetVisual()
        {
            if (!_isCreatorActive || hubController == null || hubController.Planets == null)
            {
                return;
            }

            if (_selectedPlanetIndex >= 0 && _selectedPlanetIndex < hubController.Planets.Length)
            {
                OrbitalPlanetInteractable target = hubController.Planets[_selectedPlanetIndex];
                if (target != null)
                {
                    target.SetSelected(true);
                }
            }
        }

        private void ClearSelectedPlanetVisual()
        {
            if (hubController == null || hubController.Planets == null)
            {
                return;
            }

            for (int i = 0; i < hubController.Planets.Length; i++)
            {
                if (hubController.Planets[i] != null)
                {
                    hubController.Planets[i].SetSelected(false);
                }
            }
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

            if (orbitController == null)
            {
                orbitController = hubController != null && hubController.OrbitController != null
                    ? hubController.OrbitController
                    : FindFirstObjectByType<OrbitalSolarSystemOrbitController>(FindObjectsInactive.Include);
            }

            if (creatorPanel == null)
            {
                creatorPanel = FindFirstObjectByType<OrbitalSolarSystemCreatorPanel>(FindObjectsInactive.Include);
            }

            if (menuContextBridge == null)
            {
                menuContextBridge = FindFirstObjectByType<OrbitalMenuContextBridge>(FindObjectsInactive.Include);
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
                _subscribedInputService = inputService;
            }

            if (hubController != null && !ReferenceEquals(_subscribedHubController, hubController))
            {
                UnsubscribeHubController();
                hubController.OnEnterCreatorRequested += HandleEnterCreatorRequested;
                hubController.OnCreatorPlanetSelected += HandleHubCreatorPlanetSelected;
                _subscribedHubController = hubController;
            }

            if (creatorPanel != null && !ReferenceEquals(_subscribedCreatorPanel, creatorPanel))
            {
                UnsubscribeCreatorPanel();
                creatorPanel.OnPlanetSelectedRequested += SelectPlanet;
                creatorPanel.OnRadiusStepRequested += AdjustRadiusSteps;
                creatorPanel.OnInclinationStepRequested += AdjustInclinationSteps;
                creatorPanel.OnOrbitSpeedStepRequested += AdjustOrbitSpeedSteps;
                creatorPanel.OnSpinSpeedStepRequested += AdjustSpinSpeedSteps;
                creatorPanel.OnRadiusAbsoluteRequested += SetOrbitRadiusMultiplier;
                creatorPanel.OnSpeedAbsoluteRequested += SetCombinedSpeedMultiplier;
                creatorPanel.OnScaleAbsoluteRequested += SetVisualScaleMultiplier;
                creatorPanel.OnSpawnCustomPlanetRequested += HandleSpawnCustomPlanetRequested;
                creatorPanel.OnResetAllRequested += ResetWorkshopToDefaults;
                creatorPanel.OnReturnToHubRequested += ExitCreatorMode;
                _subscribedCreatorPanel = creatorPanel;
            }

            if (menuContextBridge != null && !ReferenceEquals(_registeredBackBridge, menuContextBridge))
            {
                if (_registeredBackBridge != null)
                {
                    _registeredBackBridge.RemoveGameplayBackInterceptor(HandleGameplayBackIntercepted);
                }
                menuContextBridge.AddGameplayBackInterceptor(HandleGameplayBackIntercepted);
                _registeredBackBridge = menuContextBridge;
            }
        }

        private void UnsubscribeAll()
        {
            UnsubscribeInputService();
            UnsubscribeHubController();
            UnsubscribeCreatorPanel();

            if (_registeredBackBridge != null)
            {
                _registeredBackBridge.RemoveGameplayBackInterceptor(HandleGameplayBackIntercepted);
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
                }
                _subscribedInputService = null;
            }
        }

        private void UnsubscribeHubController()
        {
            if (_subscribedHubController != null)
            {
                _subscribedHubController.OnEnterCreatorRequested -= HandleEnterCreatorRequested;
                _subscribedHubController.OnCreatorPlanetSelected -= HandleHubCreatorPlanetSelected;
                _subscribedHubController = null;
            }
        }

        private void UnsubscribeCreatorPanel()
        {
            if (_subscribedCreatorPanel != null)
            {
                _subscribedCreatorPanel.OnPlanetSelectedRequested -= SelectPlanet;
                _subscribedCreatorPanel.OnRadiusStepRequested -= AdjustRadiusSteps;
                _subscribedCreatorPanel.OnInclinationStepRequested -= AdjustInclinationSteps;
                _subscribedCreatorPanel.OnOrbitSpeedStepRequested -= AdjustOrbitSpeedSteps;
                _subscribedCreatorPanel.OnSpinSpeedStepRequested -= AdjustSpinSpeedSteps;
                _subscribedCreatorPanel.OnRadiusAbsoluteRequested -= SetOrbitRadiusMultiplier;
                _subscribedCreatorPanel.OnSpeedAbsoluteRequested -= SetCombinedSpeedMultiplier;
                _subscribedCreatorPanel.OnScaleAbsoluteRequested -= SetVisualScaleMultiplier;
                _subscribedCreatorPanel.OnSpawnCustomPlanetRequested -= HandleSpawnCustomPlanetRequested;
                _subscribedCreatorPanel.OnResetAllRequested -= ResetWorkshopToDefaults;
                _subscribedCreatorPanel.OnReturnToHubRequested -= ExitCreatorMode;
                _subscribedCreatorPanel = null;
            }
        }

        private void HandleContextChanged(OrbitalInputContext previous, OrbitalInputContext next)
        {
            if (next != OrbitalInputContext.Gameplay && _isCreatorActive)
            {
                ExitCreatorMode();
            }
        }

        private bool HandleGameplayBackIntercepted()
        {
            if (!isActiveAndEnabled || !_isCreatorActive)
            {
                return false;
            }

            ExitCreatorMode();
            return true;
        }

        private void HandleEnterCreatorRequested()
        {
            if (!isActiveAndEnabled || _isCreatorActive)
            {
                return;
            }

            int preferredIndex = 2; // Default to Trái Đất when none pre-selected
            if (hubController != null && hubController.SelectedDefinition != null && orbitController != null)
            {
                int found = orbitController.GetPlanetIndexById(hubController.SelectedDefinition.PlanetId);
                if (found >= 0)
                {
                    preferredIndex = found;
                }
            }

            EnterCreatorMode(preferredIndex);
        }

        private void HandleSpawnCustomPlanetRequested()
        {
            SpawnCustomPlanet();
        }

        private void HandleHubCreatorPlanetSelected(OrbitalPlanetDefinition definition)
        {
            if (!isActiveAndEnabled || !_isCreatorActive || definition == null)
            {
                return;
            }

            SelectPlanetById(definition.PlanetId);
        }

        private static float RoundToIncrement(float value, float step)
        {
            if (step <= 0.0001f)
            {
                return value;
            }

            return Mathf.Round(value / step) * step;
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
