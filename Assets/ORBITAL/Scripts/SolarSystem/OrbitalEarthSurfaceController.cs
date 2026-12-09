using System;
using ORBITAL.Journey;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Synchronizes Earth's surface texture mode (<c>Daymap</c> vs <c>Nightmap</c>) seamlessly across
    /// the Solar System Hub globe, Space Journey Earth diorama, <see cref="OrbitalPlanetInfoPanel"/>,
    /// and <see cref="OrbitalJourneyHUD"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OrbitalEarthSurfaceController : MonoBehaviour
    {
        [SerializeField] private Renderer hubEarthRenderer;
        [SerializeField] private OrbitalPlanetInteractable hubEarthInteractable;
        [SerializeField] private Material earthDayMaterial;
        [SerializeField] private Material earthNightMaterial;
        [SerializeField] private OrbitalPlanetInfoPanel infoPanel;
        [SerializeField] private OrbitalJourneyController journeyController;
        [SerializeField] private OrbitalJourneyHUD journeyHud;

        private OrbitalPlanetInfoPanel _subscribedInfoPanel;
        private OrbitalJourneyHUD _subscribedJourneyHud;

        public bool IsNightMap { get; private set; }
        public Material ActiveEarthMaterial => IsNightMap && earthNightMaterial != null ? earthNightMaterial : earthDayMaterial;
        public Material EarthDayMaterial => earthDayMaterial;
        public Material EarthNightMaterial => earthNightMaterial;

        public event Action<bool> OnSurfaceModeChanged;

        private void Awake()
        {
            ResolveDependencies();
            ApplySurfaceMode();
        }

        private void OnEnable()
        {
            ResolveDependencies();
            Subscribe();
            ApplySurfaceMode();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            OnSurfaceModeChanged = null;
        }

        public void Configure(
            Renderer earthRenderer,
            OrbitalPlanetInteractable earthInteractable,
            Material dayMat,
            Material nightMat,
            OrbitalPlanetInfoPanel planetInfoPanel,
            OrbitalJourneyController journeyCtrl,
            OrbitalJourneyHUD journeyHudComp)
        {
            Unsubscribe();
            hubEarthRenderer = earthRenderer;
            hubEarthInteractable = earthInteractable;
            earthDayMaterial = dayMat;
            earthNightMaterial = nightMat;
            infoPanel = planetInfoPanel;
            journeyController = journeyCtrl;
            journeyHud = journeyHudComp;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }

            ApplySurfaceMode();
        }

        public void ConfigureJourneyBindings(OrbitalJourneyController journeyCtrl, OrbitalJourneyHUD journeyHudComp)
        {
            UnsubscribeJourneyHud();
            journeyController = journeyCtrl;
            journeyHud = journeyHudComp;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }

            ApplySurfaceMode();
        }

        public void ToggleSurfaceMode()
        {
            SetNightMap(!IsNightMap);
        }

        public void SetNightMap(bool useNightMap)
        {
            bool changed = IsNightMap != useNightMap;
            IsNightMap = useNightMap;
            ApplySurfaceMode();
            if (changed)
            {
                OnSurfaceModeChanged?.Invoke(IsNightMap);
            }
        }

        public void ResetToDayMap()
        {
            SetNightMap(false);
        }

        private void ApplySurfaceMode()
        {
            Material targetMat = ActiveEarthMaterial;
            if (hubEarthRenderer != null && targetMat != null)
            {
                hubEarthRenderer.sharedMaterial = targetMat;
            }

            if (hubEarthInteractable != null)
            {
                hubEarthInteractable.RefreshVisualState();
            }

            if (journeyController != null)
            {
                journeyController.SetEarthSurfaceMaterialOverride(IsNightMap ? targetMat : null);
            }

            if (infoPanel != null)
            {
                infoPanel.UpdateEarthSurfaceMode(IsNightMap);
            }

            if (journeyHud != null)
            {
                journeyHud.UpdateEarthSurfaceMode(IsNightMap);
            }
        }

        private void ResolveDependencies()
        {
            if (infoPanel == null)
            {
                infoPanel = FindFirstObjectByType<OrbitalPlanetInfoPanel>(FindObjectsInactive.Include);
            }

            if (journeyController == null)
            {
                journeyController = FindFirstObjectByType<OrbitalJourneyController>(FindObjectsInactive.Include);
            }

            if (journeyHud == null)
            {
                journeyHud = FindFirstObjectByType<OrbitalJourneyHUD>(FindObjectsInactive.Include);
            }

            if (hubEarthRenderer == null && hubEarthInteractable != null)
            {
                hubEarthRenderer = hubEarthInteractable.GetComponentInChildren<MeshRenderer>(true);
            }
        }

        private void Subscribe()
        {
            if (infoPanel != null && !ReferenceEquals(_subscribedInfoPanel, infoPanel))
            {
                UnsubscribeInfoPanel();
                infoPanel.OnEarthSurfaceModeToggleRequested += HandleSurfaceModeToggleRequested;
                _subscribedInfoPanel = infoPanel;
            }

            if (journeyHud != null && !ReferenceEquals(_subscribedJourneyHud, journeyHud))
            {
                UnsubscribeJourneyHud();
                journeyHud.OnEarthSurfaceModeToggleRequested += HandleSurfaceModeToggleRequested;
                _subscribedJourneyHud = journeyHud;
            }
        }

        private void Unsubscribe()
        {
            UnsubscribeInfoPanel();
            UnsubscribeJourneyHud();
        }

        private void UnsubscribeInfoPanel()
        {
            if (_subscribedInfoPanel != null)
            {
                _subscribedInfoPanel.OnEarthSurfaceModeToggleRequested -= HandleSurfaceModeToggleRequested;
                _subscribedInfoPanel = null;
            }
        }

        private void UnsubscribeJourneyHud()
        {
            if (_subscribedJourneyHud != null)
            {
                _subscribedJourneyHud.OnEarthSurfaceModeToggleRequested -= HandleSurfaceModeToggleRequested;
                _subscribedJourneyHud = null;
            }
        }

        private void HandleSurfaceModeToggleRequested()
        {
            ToggleSurfaceMode();
        }
    }
}
