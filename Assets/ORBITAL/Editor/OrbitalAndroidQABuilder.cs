using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Controlled Android QA APK builder for ORBITAL.
    /// Produces a Development APK at <see cref="QaApkOutputPath"/> using the project's
    /// configured Android target, IL2CPP ARM64 backend, and scene list without mutating
    /// PlayerSettings or overwriting release APKs.
    /// </summary>
    public static class OrbitalAndroidQABuilder
    {
        public const string QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_Android_QA.apk";
        public const string QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_Android_QA_BuildSummary.txt";
        public const string SpaceJourneyQaApkOutputPath = "D:/Unity/Builds/ORBITAL_Space_Journey_QA.apk";
        public const string SpaceJourneyQaBuildSummaryPath = "D:/Unity/Builds/ORBITAL_Space_Journey_QA_BuildSummary.txt";
        public const string CreatorQaApkOutputPath = "D:/Unity/Builds/ORBITAL_SolarSystem_Creator_QA.apk";
        public const string CreatorQaBuildSummaryPath = "D:/Unity/Builds/ORBITAL_SolarSystem_Creator_QA_BuildSummary.txt";
        public const string DemoQaApkOutputPath = "D:/Unity/Builds/ORBITAL_Demo_QA.apk";
        public const string DemoQaBuildSummaryPath = "D:/Unity/Builds/ORBITAL_Demo_QA_BuildSummary.txt";
        public const string AttributionQaApkOutputPath = "D:/Unity/Builds/ORBITAL_Attribution_QA_2026-12-08.apk";
        public const string AttributionQaBuildSummaryPath = "D:/Unity/Builds/ORBITAL_Attribution_QA_2026-12-08_BuildSummary.txt";
        public const string Nhom4QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_QA_2026-12-09.apk";
        public const string Nhom4QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_QA_2026-12-09_BuildSummary.txt";
        public const string Nhom4_8K_QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_8K_QA_2026-12-09.apk";
        public const string Nhom4_8K_QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_8K_QA_2026-12-09_BuildSummary.txt";
        public const string Nhom4_47Inch_15x_QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_47INCH_15X_QA_2026-12-10.apk";
        public const string Nhom4_47Inch_15x_QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_47INCH_15X_QA_2026-12-10_BuildSummary.txt";
        public const string Nhom4_47Inch_MaxHd_QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_47INCH_MAXHD_QA_2026-12-10.apk";
        public const string Nhom4_47Inch_MaxHd_QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_47INCH_MAXHD_QA_2026-12-10_BuildSummary.txt";
        public const string Nhom4_SharpVr_QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_VR_SHARP_2026-12-10.apk";
        public const string Nhom4_SharpVr_QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_VR_SHARP_2026-12-10_BuildSummary.txt";
        public const string Nhom4_Museum_QaApkOutputPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_VR_MUSEUM_2026-12-13.apk";
        public const string Nhom4_Museum_QaBuildSummaryPath = "D:/Unity/Builds/ORBITAL/ORBITAL_NHOM4_VR_MUSEUM_2026-12-13_BuildSummary.txt";

        [MenuItem("ORBITAL/Build/Build Android Development QA APK")]
        public static void BuildDevelopmentQaFromMenu()
        {
            string outDir = Path.GetDirectoryName(QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(QaBuildSummaryPath))
            {
                File.Delete(QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled Android Development QA APK build...");
            EditorApplication.delayCall += () =>
            {
                RunDevelopmentQaBuild();
            };
        }

        /// <summary>
        /// Batchmode/CLI entry point (<c>-executeMethod ORBITAL.Editor.OrbitalAndroidQABuilder.BuildDevelopmentQaCommandLine</c>).
        /// </summary>
        public static void BuildDevelopmentQaCommandLine()
        {
            BuildSummary summary = RunDevelopmentQaBuild();
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Android QA build failed with result: {summary.result} (errors={summary.totalErrors}).");
            }
        }

        [MenuItem("ORBITAL/Build/Build Demo QA APK")]
        public static void BuildDemoQaFromMenu()
        {
            string outDir = Path.GetDirectoryName(DemoQaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(DemoQaBuildSummaryPath))
            {
                File.Delete(DemoQaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled Demo Android QA APK build...");
            EditorApplication.delayCall += () =>
            {
                RunDevelopmentQaBuild(DemoQaApkOutputPath, DemoQaBuildSummaryPath);
            };
        }

        public static void BuildDemoQaCommandLine()
        {
            BuildSummary summary = RunDevelopmentQaBuild(DemoQaApkOutputPath, DemoQaBuildSummaryPath);
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Demo QA build failed with result: {summary.result} (errors={summary.totalErrors}).");
            }
        }

        [MenuItem("ORBITAL/Build/Build Attribution QA APK")]
        public static void BuildAttributionQaFromMenu()
        {
            string outDir = Path.GetDirectoryName(AttributionQaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(AttributionQaBuildSummaryPath))
            {
                File.Delete(AttributionQaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled Attribution QA Android APK build...");
            EditorApplication.delayCall += () =>
            {
                RunDevelopmentQaBuild(AttributionQaApkOutputPath, AttributionQaBuildSummaryPath);
            };
        }

        public static void BuildAttributionQaCommandLine()
        {
            BuildSummary summary = RunDevelopmentQaBuild(AttributionQaApkOutputPath, AttributionQaBuildSummaryPath);
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Attribution QA build failed with result: {summary.result} (errors={summary.totalErrors}).");
            }
        }

        [MenuItem("ORBITAL/Build/Build Solar System Creator QA APK")]
        public static void BuildCreatorQaFromMenu()
        {
            string outDir = Path.GetDirectoryName(CreatorQaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(CreatorQaBuildSummaryPath))
            {
                File.Delete(CreatorQaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled Solar System Creator Android QA APK build...");
            EditorApplication.delayCall += () =>
            {
                RunDevelopmentQaBuild(CreatorQaApkOutputPath, CreatorQaBuildSummaryPath);
            };
        }

        [MenuItem("ORBITAL/Build/Build Space Journey QA APK")]
        public static void BuildSpaceJourneyQaFromMenu()
        {
            string outDir = Path.GetDirectoryName(SpaceJourneyQaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(SpaceJourneyQaBuildSummaryPath))
            {
                File.Delete(SpaceJourneyQaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled Space Journey Android QA APK build...");
            EditorApplication.delayCall += () =>
            {
                RunDevelopmentQaBuild(SpaceJourneyQaApkOutputPath, SpaceJourneyQaBuildSummaryPath);
            };
        }

        public static void BuildSpaceJourneyQaCommandLine()
        {
            BuildSummary summary = RunDevelopmentQaBuild(SpaceJourneyQaApkOutputPath, SpaceJourneyQaBuildSummaryPath);
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Space Journey QA build failed with result: {summary.result} (errors={summary.totalErrors}).");
            }
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 QA APK")]
        public static void BuildNhom4QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4QaBuildSummaryPath))
            {
                File.Delete(Nhom4QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4QaApkOutputPath, Nhom4QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 8K QA APK")]
        public static void BuildNhom4_8K_QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4_8K_QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4_8K_QaBuildSummaryPath))
            {
                File.Delete(Nhom4_8K_QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 8K Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4_8K_QaApkOutputPath, Nhom4_8K_QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 4.7in 1.5x QA APK")]
        public static void BuildNhom4_47Inch_15x_QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4_47Inch_15x_QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4_47Inch_15x_QaBuildSummaryPath))
            {
                File.Delete(Nhom4_47Inch_15x_QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 4.7in 1.5x Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4_47Inch_15x_QaApkOutputPath, Nhom4_47Inch_15x_QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 4.7in MaxHD QA APK")]
        public static void BuildNhom4_47Inch_MaxHd_QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4_47Inch_MaxHd_QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4_47Inch_MaxHd_QaBuildSummaryPath))
            {
                File.Delete(Nhom4_47Inch_MaxHd_QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 4.7in MaxHD Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4_47Inch_MaxHd_QaApkOutputPath, Nhom4_47Inch_MaxHd_QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 Sharp VR QA APK")]
        public static void BuildNhom4_SharpVr_QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4_SharpVr_QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4_SharpVr_QaBuildSummaryPath))
            {
                File.Delete(Nhom4_SharpVr_QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 Sharp VR Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4_SharpVr_QaApkOutputPath, Nhom4_SharpVr_QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        public static void BuildNhom4_SharpVr_QaCommandLine()
        {
            RunDevelopmentQaBuild(Nhom4_SharpVr_QaApkOutputPath, Nhom4_SharpVr_QaBuildSummaryPath);
        }

        [MenuItem("ORBITAL/Build/Build NHOM4 VR Museum QA APK")]
        public static void BuildNhom4_Museum_QaFromMenu()
        {
            string outDir = Path.GetDirectoryName(Nhom4_Museum_QaApkOutputPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            if (File.Exists(Nhom4_Museum_QaBuildSummaryPath))
            {
                File.Delete(Nhom4_Museum_QaBuildSummaryPath);
            }

            Debug.Log("[ORBITAL Build] Scheduled NHOM4 VR Museum Android QA APK build...");
            EditorApplication.CallbackFunction runOnce = null;
            runOnce = () =>
            {
                EditorApplication.update -= runOnce;
                RunDevelopmentQaBuild(Nhom4_Museum_QaApkOutputPath, Nhom4_Museum_QaBuildSummaryPath);
            };
            EditorApplication.update += runOnce;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        public static void BuildNhom4_Museum_QaCommandLine()
        {
            BuildSummary summary = RunDevelopmentQaBuild(Nhom4_Museum_QaApkOutputPath, Nhom4_Museum_QaBuildSummaryPath);
            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Museum QA build failed with result: {summary.result} (errors={summary.totalErrors}).");
            }
        }

        public static BuildSummary RunDevelopmentQaBuild(string targetApkPath = null, string targetSummaryPath = null)
        {
            string apkPath = string.IsNullOrEmpty(targetApkPath) ? QaApkOutputPath : targetApkPath;
            string summaryPath = string.IsNullOrEmpty(targetSummaryPath) ? QaBuildSummaryPath : targetSummaryPath;
            string outDir = Path.GetDirectoryName(apkPath);
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            var sb = new StringBuilder();
            BuildSummary summary = default;

            try
            {
                var enabledScenes = new List<string>();
                foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
                {
                    if (scene.enabled)
                    {
                        enabledScenes.Add(scene.path);
                    }
                }

                var options = new BuildPlayerOptions
                {
                    scenes = enabledScenes.ToArray(),
                    locationPathName = apkPath,
                    targetGroup = BuildTargetGroup.Android,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                summary = report.summary;

                NamedBuildTarget androidTarget = NamedBuildTarget.Android;
                var generalSettings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
                bool initOnStart = generalSettings != null && generalSettings.InitManagerOnStart;
                var loaders = new List<string>();
                if (generalSettings != null && generalSettings.Manager != null)
                {
                    foreach (var loader in generalSettings.Manager.activeLoaders)
                    {
                        loaders.Add(loader != null ? loader.GetType().FullName : "null");
                    }
                }

                sb.AppendLine($"RESULT={summary.result}");
                sb.AppendLine($"TOTAL_TIME_SEC={summary.totalTime.TotalSeconds:F2}");
                sb.AppendLine($"TOTAL_ERRORS={summary.totalErrors}");
                sb.AppendLine($"TOTAL_WARNINGS={summary.totalWarnings}");
                sb.AppendLine($"OUTPUT_PATH={summary.outputPath}");
                sb.AppendLine($"SCENES={string.Join(",", enabledScenes)}");
                sb.AppendLine($"APP_ID={PlayerSettings.GetApplicationIdentifier(androidTarget)}");
                sb.AppendLine($"BUNDLE_VERSION={PlayerSettings.bundleVersion}");
                sb.AppendLine($"BUNDLE_CODE={PlayerSettings.Android.bundleVersionCode}");
                sb.AppendLine($"SCRIPTING_BACKEND={PlayerSettings.GetScriptingBackend(androidTarget)}");
                sb.AppendLine($"TARGET_ARCH={PlayerSettings.Android.targetArchitectures}");
                sb.AppendLine($"GRAPHICS_APIS={string.Join(",", PlayerSettings.GetGraphicsAPIs(BuildTarget.Android))}");
                sb.AppendLine($"MIN_SDK={PlayerSettings.Android.minSdkVersion}");
                sb.AppendLine($"TARGET_SDK={PlayerSettings.Android.targetSdkVersion}");
                sb.AppendLine($"XR_INIT_ON_START={initOnStart}");
                sb.AppendLine($"XR_LOADERS={string.Join(",", loaders)}");

                bool apkExists = File.Exists(apkPath);
                sb.AppendLine($"APK_EXISTS={apkExists}");
                if (apkExists)
                {
                    var fi = new FileInfo(apkPath);
                    sb.AppendLine($"APK_BYTES={fi.Length}");
                    using (var sha = SHA256.Create())
                    using (var fs = File.OpenRead(apkPath))
                    {
                        byte[] digest = sha.ComputeHash(fs);
                        sb.AppendLine("APK_SHA256=" + BitConverter.ToString(digest).Replace("-", ""));
                    }
                }

                int errCount = 0;
                int warnCount = 0;
                foreach (BuildStep step in report.steps)
                {
                    foreach (BuildStepMessage msg in step.messages)
                    {
                        if (msg.type == LogType.Error || msg.type == LogType.Exception || msg.type == LogType.Assert)
                        {
                            if (errCount < 40)
                            {
                                sb.AppendLine($"BUILD_ERR: [{step.name}] {msg.content}");
                            }
                            errCount++;
                        }
                        else if (msg.type == LogType.Warning)
                        {
                            if (warnCount < 40)
                            {
                                sb.AppendLine($"BUILD_WARN: [{step.name}] {msg.content}");
                            }
                            warnCount++;
                        }
                    }
                }

                sb.AppendLine($"STEP_ERROR_MESSAGES={errCount}");
                sb.AppendLine($"STEP_WARNING_MESSAGES={warnCount}");

                Debug.Log($"[ORBITAL Build] Completed QA APK build: result={summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}, time={summary.totalTime.TotalSeconds:F1}s");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"EXCEPTION={ex}");
                Debug.LogError($"[ORBITAL Build] QA APK build threw exception: {ex}");
            }
            finally
            {
                File.WriteAllText(summaryPath, sb.ToString(), Encoding.UTF8);
            }

            return summary;
        }
    }
}
