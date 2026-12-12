using System;
using System.IO;
using ORBITAL.Journey;
using UnityEditor;
using UnityEngine;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Imports generated Vietnamese narration WAV clips under <c>Assets/ORBITAL/Audio/Narration/</c>
    /// with mobile-VR-friendly Vorbis settings and binds all 24 clips into
    /// <see cref="OrbitalSolarSystemJourneyCatalog"/> destinations.
    /// </summary>
    public static class OrbitalNarrationAudioBinderTool
    {
        public const string NarrationFolder = "Assets/ORBITAL/Audio/Narration";
        public const string JourneyCatalogPath = "Assets/ORBITAL/ScriptableObjects/Journey/OrbitalSolarSystemJourneyCatalog.asset";

        [MenuItem("ORBITAL/Bind Vietnamese Narration Audio Clips")]
        public static void BindAllNarrationClips()
        {
            if (!Directory.Exists(NarrationFolder))
            {
                Debug.LogError($"[ORBITAL] Narration folder does not exist: {NarrationFolder}");
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string[] wavGuids = AssetDatabase.FindAssets("t:AudioClip", new[] { NarrationFolder });
            int configuredImporters = 0;
            for (int i = 0; i < wavGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(wavGuids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    continue;
                }

                bool changed = false;
                if (!importer.forceToMono)
                {
                    importer.forceToMono = true;
                    changed = true;
                }

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.compressionFormat != AudioCompressionFormat.Vorbis ||
                    !Mathf.Approximately(settings.quality, 0.6f) ||
                    settings.loadType != AudioClipLoadType.CompressedInMemory ||
                    settings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate ||
                    !settings.preloadAudioData)
                {
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 0.6f;
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    settings.preloadAudioData = true;
                    importer.defaultSampleSettings = settings;
                    changed = true;
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                    configuredImporters++;
                }
            }

            OrbitalSolarSystemJourneyCatalog catalog =
                AssetDatabase.LoadAssetAtPath<OrbitalSolarSystemJourneyCatalog>(JourneyCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[ORBITAL] Missing Journey catalog at {JourneyCatalogPath}");
                return;
            }

            int boundCount = 0;
            OrbitalJourneyDestination[] destinations = catalog.Destinations;
            for (int d = 0; d < destinations.Length; d++)
            {
                OrbitalJourneyDestination dest = destinations[d];
                if (dest == null)
                {
                    Debug.LogError($"[ORBITAL] Null destination at catalog index {d}.");
                    continue;
                }

                string orderPrefix = (d + 1).ToString("D2");
                string planetId = (dest.DestinationId ?? string.Empty).ToLowerInvariant();
                var so = new SerializedObject(dest);
                SerializedProperty viewpointsProp = so.FindProperty("viewpoints");
                if (viewpointsProp == null || !viewpointsProp.isArray)
                {
                    Debug.LogError($"[ORBITAL] Missing viewpoints array on {dest.name}.");
                    continue;
                }

                for (int v = 0; v < viewpointsProp.arraySize; v++)
                {
                    string clipFileName = $"narration_{orderPrefix}_{planetId}_vp{v}.wav";
                    string clipPath = $"{NarrationFolder}/{clipFileName}";
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
                    if (clip == null)
                    {
                        Debug.LogError($"[ORBITAL] Missing AudioClip asset at {clipPath}");
                        continue;
                    }

                    SerializedProperty vpProp = viewpointsProp.GetArrayElementAtIndex(v);
                    SerializedProperty clipProp = vpProp.FindPropertyRelative("optionalNarrationClip");
                    SerializedProperty segSecProp = vpProp.FindPropertyRelative("subtitleSegmentSeconds");
                    SerializedProperty subLinesProp = vpProp.FindPropertyRelative("subtitleLinesVietnamese");

                    clipProp.objectReferenceValue = clip;

                    int subCount = subLinesProp != null ? Mathf.Max(1, subLinesProp.arraySize) : 1;
                    if (clip.length > 0.1f && segSecProp != null)
                    {
                        segSecProp.floatValue = Mathf.Max(2.0f, clip.length / subCount);
                    }

                    boundCount++;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dest);
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log($"[ORBITAL] Bound {boundCount}/24 Vietnamese narration AudioClips cleanly (reimported {configuredImporters} AudioImporters).");
        }
    }
}
