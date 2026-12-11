using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ORBITAL.EditorTools
{
    public static class OrbitalTexture8kUpgradeTool
    {
        private const string TexturesRoot = "Assets/ORBITAL/Textures/SolarSystem";
        private const string EarthNightMaterialPath = "Assets/ORBITAL/Materials/SolarSystem/Mat_Planet_Earth_Night.mat";
        private const string SourceRoot = @"C:\Users\admin\Downloads\texture8k";

        private readonly struct UpgradeSpec
        {
            public readonly string OldFileName;
            public readonly string NewFileName;
            public readonly string SourceRelativePath;
            public readonly int AndroidMaxSize;
            public readonly bool IsNormalMap;
            public readonly bool AlphaIsTransparency;
            public readonly TextureWrapMode WrapMode;
            public readonly TextureImporterFormat AndroidFormat;

            public UpgradeSpec(
                string oldFileName,
                string newFileName,
                string sourceRelativePath,
                int androidMaxSize,
                bool isNormalMap = false,
                bool alphaIsTransparency = false,
                TextureWrapMode wrapMode = TextureWrapMode.Repeat,
                TextureImporterFormat androidFormat = TextureImporterFormat.ASTC_6x6)
            {
                OldFileName = oldFileName;
                NewFileName = newFileName;
                SourceRelativePath = sourceRelativePath;
                AndroidMaxSize = androidMaxSize;
                IsNormalMap = isNormalMap;
                AlphaIsTransparency = alphaIsTransparency;
                WrapMode = wrapMode;
                AndroidFormat = androidFormat;
            }
        }

        private static readonly UpgradeSpec[] UpgradeSpecs =
        {
            new UpgradeSpec("2k_earth_daymap.jpg", "8k_earth_daymap.jpg", @"Earth\8k_earth_daymap.jpg", 4096),
            new UpgradeSpec("2k_earth_nightmap.jpg", "8k_earth_nightmap.jpg", @"Earth\8k_earth_nightmap.jpg", 4096),
            new UpgradeSpec("2k_moon.jpg", "8k_moon.jpg", @"Sun, Moon and Stars\8k_moon.jpg", 4096),
            new UpgradeSpec("2k_stars_milky_way.jpg", "8k_stars_milky_way.jpg", @"Sun, Moon and Stars\8k_stars_milky_way.jpg", 4096),
            new UpgradeSpec("2k_saturn_ring_alpha.png", "8k_saturn_ring_alpha.png", @"Planets\8k_saturn_ring_alpha.png", 4096, alphaIsTransparency: true, wrapMode: TextureWrapMode.Clamp, androidFormat: TextureImporterFormat.ASTC_4x4),

            new UpgradeSpec("2k_earth_clouds.jpg", "8k_earth_clouds.jpg", @"Earth\8k_earth_clouds.jpg", 2048),
            new UpgradeSpec("2k_earth_normal_map.tif", "8k_earth_normal_map.tif", @"Earth\8k_earth_normal_map.tif", 2048, isNormalMap: true, androidFormat: TextureImporterFormat.ASTC_4x4),
            new UpgradeSpec("2k_earth_specular_map.tif", "8k_earth_specular_map.tif", @"Earth\8k_earth_specular_map.tif", 2048),
            new UpgradeSpec("2k_venus_atmosphere.jpg", "4k_venus_atmosphere.jpg", @"Planets\4k_venus_atmosphere.jpg", 2048),
            new UpgradeSpec("2k_venus_surface.jpg", "8k_venus_surface.jpg", @"Planets\8k_venus_surface.jpg", 2048),
            new UpgradeSpec("2k_mercury.jpg", "8k_mercury.jpg", @"Planets\8k_mercury.jpg", 2048),
            new UpgradeSpec("2k_mars.jpg", "8k_mars.jpg", @"Planets\8k_mars.jpg", 2048),
            new UpgradeSpec("2k_jupiter.jpg", "8k_jupiter.jpg", @"Planets\8k_jupiter.jpg", 2048),
            new UpgradeSpec("2k_saturn.jpg", "8k_saturn.jpg", @"Planets\8k_saturn.jpg", 2048),
            new UpgradeSpec("2k_sun.jpg", "8k_sun.jpg", @"Sun, Moon and Stars\8k_sun.jpg", 2048),
            new UpgradeSpec("2k_stars.jpg", "8k_stars.jpg", @"Sun, Moon and Stars\8k_stars.jpg", 2048),

            // Remaining 2K Solar System Scope textures (absent from texture8k archive) - keep crisp 2048 Android cap
            new UpgradeSpec("2k_uranus.jpg", "2k_uranus.jpg", null, 2048),
            new UpgradeSpec("2k_neptune.jpg", "2k_neptune.jpg", null, 2048),
        };

        [MenuItem("ORBITAL/Textures/Upgrade Solar System Textures From texture8k")]
        public static void RunUpgrade()
        {
            if (!Directory.Exists(SourceRoot))
            {
                Debug.LogError($"[OrbitalTexture8kUpgradeTool] Source folder not found: {SourceRoot}");
                return;
            }

            var report = new StringBuilder();
            report.AppendLine("[OrbitalTexture8kUpgradeTool] Starting texture8k upgrade...");

            // Phase 1: Rename old assets to new filenames (preserving .meta GUIDs) and copy upgraded bytes
            foreach (UpgradeSpec spec in UpgradeSpecs)
            {
                string oldAssetPath = $"{TexturesRoot}/{spec.OldFileName}";
                string newAssetPath = $"{TexturesRoot}/{spec.NewFileName}";

                if (!string.Equals(spec.OldFileName, spec.NewFileName, StringComparison.OrdinalIgnoreCase))
                {
                    bool oldExists = AssetDatabase.LoadAssetAtPath<Texture2D>(oldAssetPath) != null;
                    bool newExists = AssetDatabase.LoadAssetAtPath<Texture2D>(newAssetPath) != null;

                    if (oldExists && !newExists)
                    {
                        string renameErr = AssetDatabase.RenameAsset(oldAssetPath, Path.GetFileNameWithoutExtension(spec.NewFileName));
                        if (!string.IsNullOrEmpty(renameErr))
                        {
                            throw new InvalidOperationException($"RenameAsset failed ({oldAssetPath} -> {spec.NewFileName}): {renameErr}");
                        }
                    }
                    else if (!newExists)
                    {
                        throw new FileNotFoundException($"Missing expected texture asset: {oldAssetPath} / {newAssetPath}");
                    }
                }

                if (!string.IsNullOrEmpty(spec.SourceRelativePath))
                {
                    string srcFile = Path.Combine(SourceRoot, spec.SourceRelativePath);
                    if (!File.Exists(srcFile))
                    {
                        throw new FileNotFoundException($"Missing source texture8k file: {srcFile}");
                    }

                    string dstFile = Path.Combine(Directory.GetCurrentDirectory(), newAssetPath.Replace('/', Path.DirectorySeparatorChar));
                    File.Copy(srcFile, dstFile, true);
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // Phase 2: Apply balanced Default (4096) & Android (4096 hero / 2048 standard, ASTC) TextureImporter settings
            for (int i = 0; i < UpgradeSpecs.Length; i++)
            {
                UpgradeSpec spec = UpgradeSpecs[i];
                string assetPath = $"{TexturesRoot}/{spec.NewFileName}";
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    throw new InvalidOperationException($"TextureImporter not found at {assetPath}");
                }

                importer.textureType = spec.IsNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = !spec.IsNormalMap;
                importer.alphaIsTransparency = spec.AlphaIsTransparency;
                importer.wrapMode = spec.WrapMode;
                importer.anisoLevel = 2;
                importer.maxTextureSize = 4096;

                TextureImporterPlatformSettings defaultSettings = importer.GetDefaultPlatformTextureSettings();
                defaultSettings.maxTextureSize = 4096;
                defaultSettings.textureCompression = TextureImporterCompression.Compressed;
                defaultSettings.compressionQuality = 60;
                importer.SetPlatformTextureSettings(defaultSettings);

                TextureImporterPlatformSettings standaloneSettings = importer.GetPlatformTextureSettings("Standalone");
                standaloneSettings.overridden = true;
                standaloneSettings.maxTextureSize = 4096;
                standaloneSettings.textureCompression = TextureImporterCompression.Compressed;
                standaloneSettings.compressionQuality = 65;
                importer.SetPlatformTextureSettings(standaloneSettings);

                TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings("Android");
                androidSettings.overridden = true;
                androidSettings.maxTextureSize = spec.AndroidMaxSize;
                androidSettings.format = spec.AndroidFormat;
                androidSettings.textureCompression = TextureImporterCompression.Compressed;
                androidSettings.compressionQuality = spec.AndroidFormat == TextureImporterFormat.ASTC_4x4 ? 70 : 55;
                importer.SetPlatformTextureSettings(androidSettings);

                importer.SaveAndReimport();

                string guid = AssetDatabase.AssetPathToGUID(assetPath);
                importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                report.AppendLine($"  OK {spec.NewFileName} | src={srcW}x{srcH} | Android={spec.AndroidMaxSize}px {spec.AndroidFormat} | guid={guid}");
            }

            // Phase 3: Create / update Mat_Planet_Earth_Night.mat
            CreateOrUpdateEarthNightMaterial();
            report.AppendLine($"  OK {EarthNightMaterialPath}");

            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
        }

        [MenuItem("ORBITAL/Textures/Apply Max Sharpness Settings (4K ASTC 4x4 + Trilinear + Aniso)")]
        public static void ApplyMaxSharpnessSettingsInPlace()
        {
            var report = new StringBuilder();
            report.AppendLine("[OrbitalTexture8kUpgradeTool] Applying Max Sharpness (4K ASTC_4x4 + Trilinear + Aniso 8)...");

            for (int i = 0; i < UpgradeSpecs.Length; i++)
            {
                UpgradeSpec spec = UpgradeSpecs[i];
                string assetPath = $"{TexturesRoot}/{spec.NewFileName}";
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    throw new InvalidOperationException($"TextureImporter not found at {assetPath}");
                }

                int maxAndroidSize = string.IsNullOrEmpty(spec.SourceRelativePath) ? 2048 : 4096;

                importer.textureType = spec.IsNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = !spec.IsNormalMap;
                importer.alphaIsTransparency = spec.AlphaIsTransparency;
                importer.wrapMode = spec.WrapMode;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.mipMapBias = -0.25f;
                importer.maxTextureSize = 4096;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.compressionQuality = 100;

                TextureImporterPlatformSettings defaultSettings = importer.GetDefaultPlatformTextureSettings();
                defaultSettings.maxTextureSize = 4096;
                defaultSettings.textureCompression = TextureImporterCompression.CompressedHQ;
                defaultSettings.compressionQuality = 100;
                importer.SetPlatformTextureSettings(defaultSettings);

                TextureImporterPlatformSettings standaloneSettings = importer.GetPlatformTextureSettings("Standalone");
                standaloneSettings.overridden = true;
                standaloneSettings.maxTextureSize = 4096;
                standaloneSettings.textureCompression = TextureImporterCompression.CompressedHQ;
                standaloneSettings.compressionQuality = 100;
                importer.SetPlatformTextureSettings(standaloneSettings);

                TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings("Android");
                androidSettings.overridden = true;
                androidSettings.maxTextureSize = maxAndroidSize;
                androidSettings.format = TextureImporterFormat.ASTC_4x4;
                androidSettings.textureCompression = TextureImporterCompression.CompressedHQ;
                androidSettings.compressionQuality = 100;
                importer.SetPlatformTextureSettings(androidSettings);

                importer.SaveAndReimport();
                report.AppendLine($"  MAX_SHARP {spec.NewFileName} | Android={maxAndroidSize}px ASTC_4x4 | Trilinear | Aniso=8");
            }

            CreateOrUpdateEarthNightMaterial();
            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
            Debug.Log("[OrbitalTexture8kUpgradeTool] Applied Max Sharpness (4K ASTC_4x4 + Trilinear + Aniso 8) to 18 textures.");
        }

        [MenuItem("ORBITAL/Materials/Create Or Update Earth Nightmap Material")]
        public static void CreateOrUpdateEarthNightMaterial()
        {
            Texture2D dayTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesRoot}/8k_earth_daymap.jpg");
            Texture2D nightTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesRoot}/8k_earth_nightmap.jpg");
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesRoot}/8k_earth_normal_map.tif");
            if (dayTex == null || nightTex == null)
            {
                throw new InvalidOperationException("8k Earth daymap/nightmap textures must be imported before creating Mat_Planet_Earth_Night.mat.");
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(EarthNightMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "Mat_Planet_Earth_Night" };
                AssetDatabase.CreateAsset(mat, EarthNightMaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            // Twilight navy base map keeps continents & relief visible on lit side, while _EmissionMap lights up cities 360 deg.
            mat.SetTexture("_BaseMap", dayTex);
            mat.SetTexture("_MainTex", dayTex);
            mat.SetColor("_BaseColor", new Color(0.28f, 0.34f, 0.48f, 1f));
            mat.SetColor("_Color", new Color(0.28f, 0.34f, 0.48f, 1f));

            if (normalTex != null)
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.EnableKeyword("_NORMALMAP");
            }

            mat.SetFloat("_Smoothness", 0.28f);
            mat.SetFloat("_SpecularHighlights", 0.25f);
            mat.SetTexture("_EmissionMap", nightTex);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1.75f, 1.65f, 1.50f, 1f));
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }
    }
}
