using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// EditMode regression tests for Prompt 08F4C:
    /// PreFlightScene bootstrap order, persistent XR manager ownership, duplicate prevention,
    /// runtime client register/unregister/re-register across scene reload, and no automatic XR init.
    /// </summary>
    public sealed class OrbitalPreFlightBootstrapTests
    {
        private sealed class FakeSessionClient : MonoBehaviour, IOrbitalXRSessionClient
        {
            public string ClientName => gameObject.name;
            public readonly List<bool> ReceivedStates = new List<bool>();
            public void OnXRSessionRunningStateChanged(bool isRunning) => ReceivedStates.Add(isRunning);
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalXRSessionManager> _createdManagers = new List<OrbitalXRSessionManager>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdManagers.Count - 1; i >= 0; i--)
            {
                if (_createdManagers[i] != null)
                {
                    _createdManagers[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdManagers.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
        }

        [Test]
        public void BuildSettings_HasPreFlightAtIndex0_AndMainVRAtIndex1()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            Assert.That(scenes.Length, Is.GreaterThanOrEqualTo(2));

            Assert.That(scenes[0].path, Is.EqualTo("Assets/Scenes/ManHinhChuanBi.unity"));
            Assert.That(scenes[0].enabled, Is.True);

            Assert.That(scenes[1].path, Is.EqualTo("Assets/Scenes/KhongGianVR.unity"));
            Assert.That(scenes[1].enabled, Is.True);
        }

        [Test]
        public void AndroidXRSettings_DisablesAutoInitOnStart_AndKeepsCardboardLoaderRegistered()
        {
            Object[] allSubAssets = AssetDatabase.LoadAllAssetsAtPath("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            Assert.That(allSubAssets, Is.Not.Null.And.Not.Empty);

            Object androidSettings = null;
            Object androidProviders = null;
            foreach (Object obj in allSubAssets)
            {
                if (obj == null) continue;
                if (obj.name == "Android Settings") androidSettings = obj;
                else if (obj.name == "Android Providers") androidProviders = obj;
            }

            Assert.That(androidSettings, Is.Not.Null, "Android Settings sub-asset must exist.");
            Assert.That(androidProviders, Is.Not.Null, "Android Providers sub-asset must exist.");

            using (var settingsSo = new SerializedObject(androidSettings))
            {
                SerializedProperty initOnStartProp = settingsSo.FindProperty("m_InitManagerOnStart");
                Assert.That(initOnStartProp, Is.Not.Null);
                Assert.That(initOnStartProp.boolValue, Is.False,
                    "Android XR must NOT initialize automatically on startup.");
            }

            using (var providersSo = new SerializedObject(androidProviders))
            {
                SerializedProperty loadersProp = providersSo.FindProperty("m_Loaders");
                Assert.That(loadersProp, Is.Not.Null);
                Assert.That(loadersProp.arraySize, Is.EqualTo(1));
                Object loaderObj = loadersProp.GetArrayElementAtIndex(0).objectReferenceValue;
                Assert.That(loaderObj, Is.Not.Null);
                Assert.That(loaderObj.GetType().FullName, Is.EqualTo("Google.XR.Cardboard.XRLoader"));
            }
        }

        [Test]
        public void PersistentManagerOwnership_DuplicatePrevention_AndNoAccidentalXRInit()
        {
            var primaryGo = new GameObject("Primary_OrbitalXRSessionManager");
            _createdObjects.Add(primaryGo);
            var primary = primaryGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(primary);
            primary.InvokeAwakeForEditModeTests();

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primary));
            Assert.That(primary.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
            Assert.That(primary.IsRunning, Is.False);
            Assert.That(primary.IsInitialized, Is.False);

            // Second manager simulates duplicate scene load — must NOT replace primary Instance
            var dupGo = new GameObject("Duplicate_OrbitalXRSessionManager");
            _createdObjects.Add(dupGo);
            var dup = dupGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(dup);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Duplicate instance detected"));
            dup.InvokeAwakeForEditModeTests();

            Assert.That(OrbitalXRSessionManager.Instance, Is.SameAs(primary));
            Assert.That(dup.enabled, Is.False);
            Assert.That(primary.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
        }

        [Test]
        public void RuntimeClientRegistration_UnregisterOnUnload_AndReRegisterOnReload_HasNoDuplicatesOrStaleRefs()
        {
            var mgrGo = new GameObject("Persistent_OrbitalXRSessionManager");
            _createdObjects.Add(mgrGo);
            var manager = mgrGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(manager);
            manager.InvokeAwakeForEditModeTests();

            var clientAGo = new GameObject("Client_VRModeManager");
            var clientBGo = new GameObject("Client_OrbitalVRBridge");
            _createdObjects.Add(clientAGo);
            _createdObjects.Add(clientBGo);

            var clientA = clientAGo.AddComponent<FakeSessionClient>();
            var clientB = clientBGo.AddComponent<FakeSessionClient>();

            // First scene load: register both clients
            Assert.That(manager.RegisterClient(clientA), Is.True);
            Assert.That(manager.RegisterClient(clientB), Is.True);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(2));
            Assert.That(manager.IsClientRegistered(clientA), Is.True);
            Assert.That(manager.IsClientRegistered(clientB), Is.True);

            // Duplicate register is safely ignored
            Assert.That(manager.RegisterClient(clientA), Is.False);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(2));
            Assert.That(clientA.ReceivedStates.Count, Is.EqualTo(1));
            Assert.That(clientA.ReceivedStates[0], Is.False);

            // Simulate scene unload: unregister clients cleanly
            Assert.That(manager.UnregisterClient(clientA), Is.True);
            Assert.That(manager.UnregisterClient(clientB), Is.True);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(0));
            Assert.That(manager.UnregisterClient(clientA), Is.False);

            // Simulate scene reload: re-register cleanly without duplicates
            var clientAReloadedGo = new GameObject("Client_VRModeManager_Reloaded");
            _createdObjects.Add(clientAReloadedGo);
            var clientAReloaded = clientAReloadedGo.AddComponent<FakeSessionClient>();

            Assert.That(manager.RegisterClient(clientAReloaded), Is.True);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(1));

            // Defensive pruning: if a scene object is destroyed without unregistering, manager drops stale reference
            Object.DestroyImmediate(clientAReloadedGo);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(0));
        }

        [Test]
        public void OrbitalVRBridge_RegistersWithPersistentManager_AndUnregistersOnDisableDestroy()
        {
            var mgrGo = new GameObject("Persistent_OrbitalXRSessionManager_BridgeTest");
            _createdObjects.Add(mgrGo);
            var manager = mgrGo.AddComponent<OrbitalXRSessionManager>();
            _createdManagers.Add(manager);
            manager.InvokeAwakeForEditModeTests();

            var bridgeGo = new GameObject("Scene_OrbitalVRBridge");
            _createdObjects.Add(bridgeGo);
            var bridge = bridgeGo.AddComponent<OrbitalVRBridge>();

            bridge.InvokeAwakeForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();

            Assert.That(bridge.IsRegisteredWithXRSession, Is.True);
            Assert.That(bridge.RegisteredXRSessionService, Is.SameAs(manager));
            Assert.That(manager.IsClientRegistered(bridge), Is.True);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(1));

            // Unload / disable removes registration
            bridge.InvokeOnDisableForEditModeTests();
            Assert.That(bridge.IsRegisteredWithXRSession, Is.False);
            Assert.That(manager.IsClientRegistered(bridge), Is.False);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(0));

            // Re-enable re-registers cleanly
            bridge.InvokeOnEnableForEditModeTests();
            Assert.That(bridge.IsRegisteredWithXRSession, Is.True);
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(1));

            bridge.InvokeOnDestroyForEditModeTests();
            Assert.That(manager.RegisteredClientCount, Is.EqualTo(0));
        }
    }
}
