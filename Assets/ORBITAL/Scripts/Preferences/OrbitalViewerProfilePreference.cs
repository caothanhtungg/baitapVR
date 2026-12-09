using System;
using UnityEngine;

namespace ORBITAL.Preferences
{
    /// <summary>
    /// Records the user's intended Google Cardboard viewer configuration policy chosen in 2D Pre-flight.
    /// Important: This enum represents only the user's selected policy; it does NOT inspect or prove
    /// whether actual Cardboard viewer parameters exist on device storage.
    /// </summary>
    public enum OrbitalViewerProfilePolicy
    {
        /// <summary>
        /// Preserve any existing saved Cardboard viewer parameters on the device if present.
        /// Safe default for fresh installations.
        /// </summary>
        UseSavedProfile = 0,

        /// <summary>
        /// Use the generic offline Cardboard / VR Box viewer profile without requiring QR scanning.
        /// </summary>
        GenericCardboard = 1,

        /// <summary>
        /// Request optional viewer QR scanning later, during the explicit VR startup flow.
        /// </summary>
        ScanQrOnVrEntry = 2
    }

    /// <summary>
    /// Minimal persistence abstraction over Unity <see cref="PlayerPrefs"/> to support isolated EditMode tests
    /// without static global mutable state.
    /// </summary>
    public interface IOrbitalPreferenceStorage
    {
        bool HasKey(string key);
        int GetInt(string key, int defaultValue);
        void SetInt(string key, int value);
        void DeleteKey(string key);
        void Save();
    }

    /// <summary>
    /// Production preference storage backed by Unity <see cref="PlayerPrefs"/>.
    /// </summary>
    public sealed class UnityPlayerPrefsStorage : IOrbitalPreferenceStorage
    {
        public bool HasKey(string key) => PlayerPrefs.HasKey(key);
        public int GetInt(string key, int defaultValue) => PlayerPrefs.GetInt(key, defaultValue);
        public void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
        public void DeleteKey(string key) => PlayerPrefs.DeleteKey(key);
        public void Save() => PlayerPrefs.Save();
    }

    /// <summary>
    /// Separates the two viewer configuration concepts cleanly while preserving existing APIs:
    /// A. Persistent viewer profile preference (<see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/> or an
    ///    unapplied explicit <see cref="OrbitalViewerProfilePolicy.GenericCardboard"/> request).
    /// B. Explicit one-time QR setup request (<see cref="HasPendingQrSetupRequest"/>), which triggers QR scanning
    ///    at most once on the next VR entry and is consumed automatically after completion, skip, or cancellation.
    ///
    /// Guarantees:
    /// - Lives in <c>ORBITAL.Runtime</c> with zero references to Cardboard or XR Management.
    /// - Defaults safely to <see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/> when missing,
    ///   corrupted, out-of-range, legacy-persistent QR, or saved under an incompatible schema version.
    /// - Survives scene transitions and application restarts via <see cref="PlayerPrefs"/>.
    /// </summary>
    public sealed class OrbitalViewerProfilePreferenceStore
    {
        public const string PolicyKey = "ORBITAL.Preflight.ViewerProfilePolicy.v1";
        public const string PendingQrSetupKey = "ORBITAL.Preflight.PendingQrSetup.v1";
        public const string SchemaVersionKey = "ORBITAL.Preflight.ViewerProfilePolicy.SchemaVersion";
        public const int CurrentSchemaVersion = 1;
        public const OrbitalViewerProfilePolicy DefaultPolicy = OrbitalViewerProfilePolicy.UseSavedProfile;

        private readonly IOrbitalPreferenceStorage _storage;

        public OrbitalViewerProfilePreferenceStore(IOrbitalPreferenceStorage storage = null)
        {
            _storage = storage ?? new UnityPlayerPrefsStorage();
        }

        public bool HasSavedPolicy => _storage.HasKey(PolicyKey) || _storage.HasKey(PendingQrSetupKey);

        /// <summary>
        /// Concept B: True strictly when the user has explicitly queued a one-time QR viewer scan
        /// that has not yet been executed or consumed.
        /// </summary>
        public bool HasPendingQrSetupRequest
        {
            get
            {
                if (!IsSchemaValid())
                {
                    return false;
                }

                return _storage.HasKey(PendingQrSetupKey) && _storage.GetInt(PendingQrSetupKey, 0) == 1;
            }
        }

        /// <summary>
        /// Concept A: The persistent viewer preference (<see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/> or
        /// pending explicit <see cref="OrbitalViewerProfilePolicy.GenericCardboard"/>).
        /// Never returns <see cref="OrbitalViewerProfilePolicy.ScanQrOnVrEntry"/> even if a legacy version saved 2.
        /// </summary>
        public OrbitalViewerProfilePolicy PersistentPolicy
        {
            get
            {
                if (!IsSchemaValid() || !_storage.HasKey(PolicyKey))
                {
                    return DefaultPolicy;
                }

                int rawValue = _storage.GetInt(PolicyKey, (int)DefaultPolicy);
                return rawValue == (int)OrbitalViewerProfilePolicy.GenericCardboard
                    ? OrbitalViewerProfilePolicy.GenericCardboard
                    : DefaultPolicy;
            }
        }

        /// <summary>
        /// Reads the effective startup action: one-time QR setup when <see cref="HasPendingQrSetupRequest"/> is active,
        /// otherwise <see cref="PersistentPolicy"/>. Safely falls back to <see cref="DefaultPolicy"/> on missing,
        /// corrupted, or incompatible schema values.
        /// </summary>
        public OrbitalViewerProfilePolicy GetPolicy()
        {
            if (!IsSchemaValid())
            {
                return DefaultPolicy;
            }

            if (HasPendingQrSetupRequest)
            {
                return OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
            }

            return PersistentPolicy;
        }

        /// <summary>
        /// Persists the selected action. Selecting <see cref="OrbitalViewerProfilePolicy.ScanQrOnVrEntry"/> queues a
        /// one-time QR setup request via <see cref="RequestOneTimeQrSetup"/> while keeping Concept A at
        /// <see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/> so QR never becomes a permanent recurring requirement.
        /// Invalid enum values clamp safely to <see cref="DefaultPolicy"/>.
        /// </summary>
        public OrbitalViewerProfilePolicy SetPolicy(OrbitalViewerProfilePolicy policy)
        {
            if (policy == OrbitalViewerProfilePolicy.ScanQrOnVrEntry)
            {
                RequestOneTimeQrSetup();
                return OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
            }

            OrbitalViewerProfilePolicy safePersistent = policy == OrbitalViewerProfilePolicy.GenericCardboard
                ? OrbitalViewerProfilePolicy.GenericCardboard
                : DefaultPolicy;

            _storage.SetInt(SchemaVersionKey, CurrentSchemaVersion);
            _storage.SetInt(PolicyKey, (int)safePersistent);
            _storage.DeleteKey(PendingQrSetupKey);
            _storage.Save();
            return safePersistent;
        }

        /// <summary>
        /// Queues a one-time Cardboard QR scan on the next explicit VR entry without changing
        /// the long-term persistent viewer preference away from <see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/>.
        /// </summary>
        public void RequestOneTimeQrSetup()
        {
            _storage.SetInt(SchemaVersionKey, CurrentSchemaVersion);
            _storage.SetInt(PolicyKey, (int)DefaultPolicy);
            _storage.SetInt(PendingQrSetupKey, 1);
            _storage.Save();
        }

        /// <summary>
        /// Consumes any queued one-time QR setup request after success, skip, cancellation, or failure,
        /// returning <c>true</c> if a pending request was cleared. Ensures subsequent VR sessions reuse
        /// the saved viewer profile automatically.
        /// </summary>
        public bool ConsumePendingQrSetupRequest()
        {
            bool hadPendingFlag = _storage.HasKey(PendingQrSetupKey) && _storage.GetInt(PendingQrSetupKey, 0) == 1;
            bool hadLegacyQrPolicy = _storage.HasKey(PolicyKey) &&
                                     _storage.GetInt(PolicyKey, (int)DefaultPolicy) == (int)OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
            if (!hadPendingFlag && !hadLegacyQrPolicy)
            {
                return false;
            }

            _storage.DeleteKey(PendingQrSetupKey);
            if (hadLegacyQrPolicy || !_storage.HasKey(PolicyKey))
            {
                _storage.SetInt(SchemaVersionKey, CurrentSchemaVersion);
                _storage.SetInt(PolicyKey, (int)DefaultPolicy);
            }

            _storage.Save();
            return hadPendingFlag;
        }

        /// <summary>
        /// Transitions an explicit <see cref="OrbitalViewerProfilePolicy.GenericCardboard"/> request back to
        /// <see cref="OrbitalViewerProfilePolicy.UseSavedProfile"/> once applied and saved so future sessions
        /// reuse saved parameters without overwriting any newer custom profile.
        /// </summary>
        public bool ConsumeExplicitGenericCardboardRequest()
        {
            if (PersistentPolicy != OrbitalViewerProfilePolicy.GenericCardboard)
            {
                return false;
            }

            _storage.SetInt(SchemaVersionKey, CurrentSchemaVersion);
            _storage.SetInt(PolicyKey, (int)DefaultPolicy);
            _storage.Save();
            return true;
        }

        /// <summary>
        /// Clears stored viewer preference and pending-QR keys and returns <see cref="DefaultPolicy"/>.
        /// </summary>
        public OrbitalViewerProfilePolicy ResetToDefault()
        {
            _storage.DeleteKey(PolicyKey);
            _storage.DeleteKey(PendingQrSetupKey);
            _storage.DeleteKey(SchemaVersionKey);
            _storage.Save();
            return DefaultPolicy;
        }

        private bool IsSchemaValid()
        {
            if (!_storage.HasKey(SchemaVersionKey))
            {
                return true;
            }

            return _storage.GetInt(SchemaVersionKey, -1) == CurrentSchemaVersion;
        }

        public static bool IsValidPolicy(OrbitalViewerProfilePolicy policy)
        {
            return policy == OrbitalViewerProfilePolicy.UseSavedProfile ||
                   policy == OrbitalViewerProfilePolicy.GenericCardboard ||
                   policy == OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
        }

        public static bool TryParsePolicy(int rawValue, out OrbitalViewerProfilePolicy policy)
        {
            switch (rawValue)
            {
                case (int)OrbitalViewerProfilePolicy.UseSavedProfile:
                    policy = OrbitalViewerProfilePolicy.UseSavedProfile;
                    return true;
                case (int)OrbitalViewerProfilePolicy.GenericCardboard:
                    policy = OrbitalViewerProfilePolicy.GenericCardboard;
                    return true;
                case (int)OrbitalViewerProfilePolicy.ScanQrOnVrEntry:
                    policy = OrbitalViewerProfilePolicy.ScanQrOnVrEntry;
                    return true;
                default:
                    policy = DefaultPolicy;
                    return false;
            }
        }

        public static string GetVietnameseDisplayName(OrbitalViewerProfilePolicy policy)
        {
            switch (policy)
            {
                case OrbitalViewerProfilePolicy.GenericCardboard:
                    return "Kính phổ thông Cardboard / VR Box";
                case OrbitalViewerProfilePolicy.ScanQrOnVrEntry:
                    return "Quét QR / thiết lập lại kính";
                case OrbitalViewerProfilePolicy.UseSavedProfile:
                default:
                    return "Sử dụng cấu hình đã lưu";
            }
        }
    }
}
