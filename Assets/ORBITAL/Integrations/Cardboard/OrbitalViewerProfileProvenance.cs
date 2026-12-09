using System;
using ORBITAL.Preferences;

namespace ORBITAL.Integrations.Cardboard
{
    /// <summary>
    /// Tracks the verified provenance (source) of the currently applied Google Cardboard viewer parameters.
    /// Kept strictly separate from <see cref="OrbitalViewerProfilePolicy"/> (which records user intent).
    /// </summary>
    public enum OrbitalViewerProfileSource
    {
        /// <summary>
        /// No verified source has been recorded by ORBITAL yet, or pre-existing parameters were found
        /// from an earlier installation/app and preserved without modification.
        /// </summary>
        UnknownOrPreviouslySaved = 0,

        /// <summary>
        /// Generic Cardboard / VR Box parameters (<c>https://g.co/cardboard</c>) explicitly requested by the user
        /// and verified as saved.
        /// </summary>
        GenericCardboard = 1,

        /// <summary>
        /// Generic Cardboard parameters applied as a safe offline fallback (for example, fresh install with no
        /// saved parameters, QR scan skipped on a fresh device, or QR scan unavailable/cancelled without prior params).
        /// </summary>
        GenericFallback = 2,

        /// <summary>
        /// Custom viewer parameters verified via Cardboard <c>Api.HasNewDeviceParams()</c> after a user QR scan.
        /// </summary>
        CustomQR = 3
    }

    /// <summary>
    /// Versioned <c>PlayerPrefs</c> store for <see cref="OrbitalViewerProfileSource"/>.
    ///
    /// Isolation guarantees:
    /// - Never writes to Cardboard's internal <c>Cardboard/current_device_params</c> file.
    /// - Never modified merely by changing the user's future selection in <see cref="OrbitalViewerProfilePreferenceStore"/>.
    /// - Updated only by <see cref="OrbitalXRSessionManager"/> after a verified Cardboard parameter operation.
    /// - Falls back safely to <see cref="OrbitalViewerProfileSource.UnknownOrPreviouslySaved"/> on missing,
    ///   corrupted, or outdated schema values.
    /// </summary>
    public sealed class OrbitalViewerProfileProvenanceStore
    {
        public const string SourceKey = "ORBITAL.Cardboard.ViewerProfileSource.v1";
        public const string SchemaVersionKey = "ORBITAL.Cardboard.ViewerProfileSource.SchemaVersion";
        public const int CurrentSchemaVersion = 1;
        public const OrbitalViewerProfileSource DefaultSource = OrbitalViewerProfileSource.UnknownOrPreviouslySaved;

        private readonly IOrbitalPreferenceStorage _storage;

        public OrbitalViewerProfileProvenanceStore(IOrbitalPreferenceStorage storage = null)
        {
            _storage = storage ?? new UnityPlayerPrefsStorage();
        }

        public static bool IsValidSource(int rawValue)
        {
            return rawValue >= (int)OrbitalViewerProfileSource.UnknownOrPreviouslySaved &&
                   rawValue <= (int)OrbitalViewerProfileSource.CustomQR;
        }

        public static bool TryParseSource(int rawValue, out OrbitalViewerProfileSource source)
        {
            if (IsValidSource(rawValue))
            {
                source = (OrbitalViewerProfileSource)rawValue;
                return true;
            }

            source = DefaultSource;
            return false;
        }

        public static string GetVietnameseDisplayName(OrbitalViewerProfileSource source)
        {
            switch (source)
            {
                case OrbitalViewerProfileSource.GenericCardboard:
                    return "Cấu hình Cardboard phổ thông";
                case OrbitalViewerProfileSource.GenericFallback:
                    return "Cấu hình Cardboard phổ thông (dự phòng)";
                case OrbitalViewerProfileSource.CustomQR:
                    return "Cấu hình kính từ mã QR riêng";
                case OrbitalViewerProfileSource.UnknownOrPreviouslySaved:
                default:
                    return "Cấu hình kính đã lưu trước đó";
            }
        }

        public OrbitalViewerProfileSource GetSource()
        {
            if (!_storage.HasKey(SourceKey))
            {
                return DefaultSource;
            }

            if (_storage.HasKey(SchemaVersionKey))
            {
                int storedSchemaVersion = _storage.GetInt(SchemaVersionKey, -1);
                if (storedSchemaVersion != CurrentSchemaVersion)
                {
                    return DefaultSource;
                }
            }

            int rawValue = _storage.GetInt(SourceKey, (int)DefaultSource);
            return TryParseSource(rawValue, out OrbitalViewerProfileSource parsed)
                ? parsed
                : DefaultSource;
        }

        public OrbitalViewerProfileSource SetSource(OrbitalViewerProfileSource source)
        {
            OrbitalViewerProfileSource normalized = IsValidSource((int)source)
                ? source
                : DefaultSource;

            _storage.SetInt(SchemaVersionKey, CurrentSchemaVersion);
            _storage.SetInt(SourceKey, (int)normalized);
            _storage.Save();
            return normalized;
        }

        public void Reset()
        {
            _storage.DeleteKey(SourceKey);
            _storage.DeleteKey(SchemaVersionKey);
            _storage.Save();
        }
    }
}
