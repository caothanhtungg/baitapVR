using Google.XR.Cardboard;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Minimal testable abstraction over Google Cardboard XR Plugin 1.36.0 viewer-parameter APIs.
    ///
    /// Ownership rules:
    /// - Strictly scoped to viewer-parameter queries, generic offline save, reload, and QR scan launch.
    /// - Never initializes, starts, stops, or deinitializes any <c>XRLoader</c> or XR subsystem.
    /// - Caller (<see cref="OrbitalXRSessionManager"/>) guarantees <c>Cardboard.XRLoader</c> is initialized
    ///   before invoking any method on this service.
    /// </summary>
    public interface IOrbitalCardboardViewerParamService
    {
        /// <summary>
        /// Checks whether saved Cardboard viewer parameters currently exist (<c>Api.HasDeviceParams()</c>).
        /// </summary>
        bool HasDeviceParams();

        /// <summary>
        /// Saves the built-in offline generic Cardboard V1 profile (<c>Api.SaveDeviceParams("https://g.co/cardboard")</c>).
        /// </summary>
        void SaveGenericCardboardParams();

        /// <summary>
        /// Marks device parameters for native reload on next update (<c>Api.ReloadDeviceParams()</c>).
        /// </summary>
        void ReloadDeviceParams();

        /// <summary>
        /// Launches the native Cardboard QR code scanning activity (<c>Api.ScanDeviceParams()</c>).
        /// Asynchronous on Android/iOS with no direct C# callback; return is observed via application pause/resume.
        /// </summary>
        void StartQrScan();

        /// <summary>
        /// Checks whether Cardboard reported newly saved parameters since the last snapshot/reload
        /// (<c>Api.HasNewDeviceParams()</c>).
        /// </summary>
        bool HasNewDeviceParams();
    }

    /// <summary>
    /// Production implementation delegating directly to the verified Google Cardboard XR Plugin 1.36.0
    /// <see cref="Api"/> methods.
    /// </summary>
    internal sealed class GoogleCardboardViewerParamService : IOrbitalCardboardViewerParamService
    {
        public const string GenericCardboardUri = "https://g.co/cardboard";

        public bool HasDeviceParams() => Api.HasDeviceParams();

        public void SaveGenericCardboardParams() => Api.SaveDeviceParams(GenericCardboardUri);

        public void ReloadDeviceParams() => Api.ReloadDeviceParams();

        public void StartQrScan() => Api.ScanDeviceParams();

        public bool HasNewDeviceParams() => Api.HasNewDeviceParams();
    }

    /// <summary>
    /// Backward-compatibility adapter used only when legacy EditMode tests inject an
    /// <see cref="IOrbitalCardboardXRBackend"/> without a separate <see cref="IOrbitalCardboardViewerParamService"/>.
    /// </summary>
    internal sealed class BackendViewerParamServiceAdapter : IOrbitalCardboardViewerParamService
    {
        private readonly IOrbitalCardboardXRBackend _backend;

        public BackendViewerParamServiceAdapter(IOrbitalCardboardXRBackend backend)
        {
            _backend = backend;
        }

        public bool HasDeviceParams() => _backend != null && _backend.HasDeviceParams();

        public void SaveGenericCardboardParams() =>
            _backend?.SaveDeviceParams(GoogleCardboardViewerParamService.GenericCardboardUri);

        public void ReloadDeviceParams() => _backend?.ReloadDeviceParams();

        public void StartQrScan() => _backend?.ScanDeviceParams();

        public bool HasNewDeviceParams() => _backend != null && _backend.HasNewDeviceParams();
    }
}
