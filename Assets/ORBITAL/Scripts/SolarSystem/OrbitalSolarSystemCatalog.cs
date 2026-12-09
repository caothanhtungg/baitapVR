using System;
using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Ordered catalog of all eight Solar System planets plus the educational scale disclaimer.
    /// </summary>
    [CreateAssetMenu(fileName = "OrbitalSolarSystemCatalog", menuName = "ORBITAL/Solar System/Planet Catalog")]
    public sealed class OrbitalSolarSystemCatalog : ScriptableObject
    {
        public const string DefaultScaleDisclaimerVietnamese =
            "Lưu ý giáo dục: Kích thước hành tinh và khoảng cách quỹ đạo được thu gọn để bạn quan sát rõ toàn Hệ Mặt Trời trong VR.";

        [SerializeField] private OrbitalPlanetDefinition[] planets = Array.Empty<OrbitalPlanetDefinition>();
        [SerializeField, TextArea(2, 3)] private string scaleDisclaimerVietnamese = DefaultScaleDisclaimerVietnamese;

        public OrbitalPlanetDefinition[] Planets => planets ?? Array.Empty<OrbitalPlanetDefinition>();

        public string ScaleDisclaimerVietnamese =>
            string.IsNullOrWhiteSpace(scaleDisclaimerVietnamese)
                ? DefaultScaleDisclaimerVietnamese
                : scaleDisclaimerVietnamese;

        public int PlanetCount => planets != null ? planets.Length : 0;

        public OrbitalPlanetDefinition GetByOrder(int orderFromSun)
        {
            if (planets == null)
            {
                return null;
            }

            for (int i = 0; i < planets.Length; i++)
            {
                OrbitalPlanetDefinition def = planets[i];
                if (def != null && def.OrderFromSun == orderFromSun)
                {
                    return def;
                }
            }

            return null;
        }

        public OrbitalPlanetDefinition GetById(string planetId)
        {
            if (planets == null || string.IsNullOrEmpty(planetId))
            {
                return null;
            }

            for (int i = 0; i < planets.Length; i++)
            {
                OrbitalPlanetDefinition def = planets[i];
                if (def != null && string.Equals(def.PlanetId, planetId, StringComparison.OrdinalIgnoreCase))
                {
                    return def;
                }
            }

            return null;
        }

        public void SetPlanets(OrbitalPlanetDefinition[] definitions, string disclaimerVi = null)
        {
            planets = definitions != null ? (OrbitalPlanetDefinition[])definitions.Clone() : Array.Empty<OrbitalPlanetDefinition>();
            if (!string.IsNullOrWhiteSpace(disclaimerVi))
            {
                scaleDisclaimerVietnamese = disclaimerVi;
            }
        }
    }
}
