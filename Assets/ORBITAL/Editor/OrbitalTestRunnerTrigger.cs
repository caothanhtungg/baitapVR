using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace ORBITAL.Editor
{
    /// <summary>
    /// Serializable TestRunnerApi callback ScriptableObject so PlayMode test runs preserve callback
    /// registration seamlessly across Unity Editor PlayMode domain reloads.
    /// </summary>
    public sealed class OrbitalTestRunnerCallbacks : ScriptableObject, ICallbacks
    {
        [SerializeField] private string outputSummaryPath = string.Empty;
        [SerializeField] private string outputXmlPath = string.Empty;

        public void Configure(string outPath, string xmlPath = null)
        {
            outputSummaryPath = outPath ?? string.Empty;
            outputXmlPath = xmlPath ?? string.Empty;
        }

        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }

        public void RunFinished(ITestResultAdaptor result)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"result={result.ResultState} pass={result.PassCount} fail={result.FailCount} skip={result.SkipCount} inconclusive={result.InconclusiveCount} duration={result.Duration:F2}s");
            AppendLeafResults(result, sb);

            if (!string.IsNullOrEmpty(outputSummaryPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputSummaryPath));
                File.WriteAllText(outputSummaryPath, sb.ToString(), Encoding.UTF8);
            }

            if (!string.IsNullOrEmpty(outputXmlPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputXmlPath));
                TestRunnerApi.SaveResultToFile(result, outputXmlPath);
            }

            Debug.Log($"[ORBITAL_TEST_RUNNER] Finished: pass={result.PassCount}, fail={result.FailCount}, skip={result.SkipCount}, out={outputSummaryPath}");
            OrbitalTestRunnerTrigger.ClearPendingPlayModeKeys();
        }

        private static void AppendLeafResults(ITestResultAdaptor node, StringBuilder sb)
        {
            if (!node.HasChildren)
            {
                sb.AppendLine($"TEST [{node.TestStatus}] {node.FullName} ({node.Duration:F2}s)");
                if (node.TestStatus != TestStatus.Passed && !string.IsNullOrEmpty(node.Message))
                {
                    sb.AppendLine($"  MSG: {node.Message}");
                    if (!string.IsNullOrEmpty(node.StackTrace))
                    {
                        sb.AppendLine($"  STACK: {node.StackTrace}");
                    }
                }
                return;
            }

            foreach (ITestResultAdaptor child in node.Children)
            {
                AppendLeafResults(child, sb);
            }
        }
    }

    public static class OrbitalTestRunnerTrigger
    {
        private const string PrefSummaryPath = "ORBITAL_TR_PM_SUMMARY";
        private const string PrefXmlPath = "ORBITAL_TR_PM_XML";

        [InitializeOnLoadMethod]
        private static void ReattachPendingCallbacksAfterReload()
        {
            string summaryPath = EditorPrefs.GetString(PrefSummaryPath, string.Empty);
            if (string.IsNullOrEmpty(summaryPath))
            {
                return;
            }

            string xmlPath = EditorPrefs.GetString(PrefXmlPath, string.Empty);
            var callbacks = ScriptableObject.CreateInstance<OrbitalTestRunnerCallbacks>();
            callbacks.hideFlags = HideFlags.DontSave;
            callbacks.Configure(summaryPath, xmlPath);

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(callbacks);
        }

        internal static void ClearPendingPlayModeKeys()
        {
            EditorPrefs.DeleteKey(PrefSummaryPath);
            EditorPrefs.DeleteKey(PrefXmlPath);
        }

        public static void RunPlayModeSuiteAsync(string summaryOutPath, string xmlOutPath = null, string[] testNames = null)
        {
            if (File.Exists(summaryOutPath)) File.Delete(summaryOutPath);
            if (!string.IsNullOrEmpty(xmlOutPath) && File.Exists(xmlOutPath)) File.Delete(xmlOutPath);

            EditorPrefs.SetString(PrefSummaryPath, summaryOutPath ?? string.Empty);
            EditorPrefs.SetString(PrefXmlPath, xmlOutPath ?? string.Empty);

            var callbacks = ScriptableObject.CreateInstance<OrbitalTestRunnerCallbacks>();
            callbacks.hideFlags = HideFlags.DontSave;
            callbacks.Configure(summaryOutPath, xmlOutPath);

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(callbacks);
            var filter = new Filter { testMode = TestMode.PlayMode };
            if (testNames != null && testNames.Length > 0)
            {
                filter.testNames = testNames;
            }
            api.Execute(new ExecutionSettings(filter));
        }

        public static void RunEditModeSuiteAsync(string summaryOutPath, string xmlOutPath = null)
        {
            if (File.Exists(summaryOutPath)) File.Delete(summaryOutPath);
            if (!string.IsNullOrEmpty(xmlOutPath) && File.Exists(xmlOutPath)) File.Delete(xmlOutPath);

            var callbacks = ScriptableObject.CreateInstance<OrbitalTestRunnerCallbacks>();
            callbacks.hideFlags = HideFlags.DontSave;
            callbacks.Configure(summaryOutPath, xmlOutPath);

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(callbacks);
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode }));
        }

        public static void RunEditModeSuiteSync(string summaryOutPath)
        {
            if (File.Exists(summaryOutPath))
            {
                File.Delete(summaryOutPath);
            }

            var callbacks = ScriptableObject.CreateInstance<OrbitalTestRunnerCallbacks>();
            callbacks.Configure(summaryOutPath);

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(callbacks);
            try
            {
                api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode })
                {
                    runSynchronously = true
                });
            }
            finally
            {
                api.UnregisterCallbacks(callbacks);
                UnityEngine.Object.DestroyImmediate(callbacks);
                UnityEngine.Object.DestroyImmediate(api);
            }
        }
    }
}
