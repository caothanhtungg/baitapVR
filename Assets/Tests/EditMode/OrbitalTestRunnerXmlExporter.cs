#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// SessionState-gated helper that exports NUnit XML and summary logs across
    /// Unity PlayMode Domain Reloads when explicitly requested via <see cref="SessionStateKey"/>.
    /// Does nothing during normal Editor or Test Runner usage.
    /// </summary>
    [InitializeOnLoad]
    internal static class OrbitalTestRunnerXmlExporter
    {
        internal const string SessionStateKey = "ORBITAL_TEST_EXPORT_XML_PATH";

        static OrbitalTestRunnerXmlExporter()
        {
            string exportPath = SessionState.GetString(SessionStateKey, string.Empty);
            if (string.IsNullOrEmpty(exportPath))
            {
                return;
            }

            TestRunnerApi.RegisterTestCallback(new ExporterCallbacks());
        }

        internal static void ArmForNextRun(string xmlPath)
        {
            SessionState.SetString(SessionStateKey, xmlPath ?? string.Empty);
            if (!string.IsNullOrEmpty(xmlPath))
            {
                TestRunnerApi.RegisterTestCallback(new ExporterCallbacks());
            }
        }

        private sealed class ExporterCallbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun)
            {
            }

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                string exportPath = SessionState.GetString(SessionStateKey, string.Empty);
                if (string.IsNullOrEmpty(exportPath))
                {
                    return;
                }

                SessionState.EraseString(SessionStateKey);
                TestRunnerApi.UnregisterTestCallback(this);

                try
                {
                    if (result != null)
                    {
                        TestRunnerApi.SaveResultToFile(result, exportPath);
                        var leaves = new List<string>();
                        CollectLeafResults(result, leaves);
                        Debug.Log(string.Format(
                            "[ORBITAL_TEST_EXPORT] Passed={0} Failed={1} Skipped={2} Inconclusive={3} Path={4} Tests=[{5}]",
                            result.PassCount,
                            result.FailCount,
                            result.SkipCount,
                            result.InconclusiveCount,
                            exportPath,
                            string.Join(" | ", leaves)));
                    }
                    else
                    {
                        Debug.LogError("[ORBITAL_TEST_EXPORT] RunFinished received null result.");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError("[ORBITAL_TEST_EXPORT] Failed to export test result: " + ex);
                }
            }

            private static void CollectLeafResults(ITestResultAdaptor node, List<string> leaves)
            {
                if (!node.HasChildren)
                {
                    leaves.Add(node.FullName + ":" + node.TestStatus);
                    return;
                }

                foreach (var child in node.Children)
                {
                    CollectLeafResults(child, leaves);
                }
            }
        }
    }
}
#endif
