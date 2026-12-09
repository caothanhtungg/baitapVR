using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.Preferences;
using ORBITAL.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// EditMode tests for Prompt 08F4D-B:
    /// Viewer profile preference persistence, schema/invalid-value fallback, reset,
    /// Viewer Setup UI selection/reopen/Back-Cancel safety, and zero XR/Cardboard invocation.
    /// </summary>
    public sealed class OrbitalViewerProfilePreferenceTests
    {
        private sealed class InMemoryPreferenceStorage : IOrbitalPreferenceStorage
        {
            private readonly Dictionary<string, int> _ints = new Dictionary<string, int>();
            public int SaveCount { get; private set; }

            public bool HasKey(string key) => _ints.ContainsKey(key);
            public int GetInt(string key, int defaultValue) => _ints.TryGetValue(key, out int v) ? v : defaultValue;
            public void SetInt(string key, int value) => _ints[key] = value;
            public void DeleteKey(string key) => _ints.Remove(key);
            public void Save() => SaveCount++;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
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
        public void FreshInstallation_DefaultsToUseSavedProfile()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            Assert.That(store.HasSavedPolicy, Is.False);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
        }

        [Test]
        public void SelectingEachPolicy_PersistsCorrectly_AndSurvivesServiceRecreation()
        {
            var storage = new InMemoryPreferenceStorage();
            var store1 = new OrbitalViewerProfilePreferenceStore(storage);

            // GenericCardboard
            store1.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
            var store2 = new OrbitalViewerProfilePreferenceStore(storage);
            Assert.That(store2.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

            // ScanQrOnVrEntry
            store2.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            var store3 = new OrbitalViewerProfilePreferenceStore(storage);
            Assert.That(store3.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.ScanQrOnVrEntry));

            // UseSavedProfile
            store3.SetPolicy(OrbitalViewerProfilePolicy.UseSavedProfile);
            var store4 = new OrbitalViewerProfilePreferenceStore(storage);
            Assert.That(store4.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(storage.SaveCount, Is.EqualTo(3));
        }

        [Test]
        public void RealPlayerPrefsStorage_PersistsAcrossStoreInstances_AndCleansUp()
        {
            bool hadPolicyBefore = PlayerPrefs.HasKey(OrbitalViewerProfilePreferenceStore.PolicyKey);
            int prevPolicy = PlayerPrefs.GetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, 0);
            bool hadSchemaBefore = PlayerPrefs.HasKey(OrbitalViewerProfilePreferenceStore.SchemaVersionKey);
            int prevSchema = PlayerPrefs.GetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, 1);

            try
            {
                var storeA = new OrbitalViewerProfilePreferenceStore();
                storeA.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);

                var storeB = new OrbitalViewerProfilePreferenceStore();
                Assert.That(storeB.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

                storeB.ResetToDefault();
                var storeC = new OrbitalViewerProfilePreferenceStore();
                Assert.That(storeC.HasSavedPolicy, Is.False);
                Assert.That(storeC.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            }
            finally
            {
                if (hadPolicyBefore)
                    PlayerPrefs.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, prevPolicy);
                else
                    PlayerPrefs.DeleteKey(OrbitalViewerProfilePreferenceStore.PolicyKey);

                if (hadSchemaBefore)
                    PlayerPrefs.SetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, prevSchema);
                else
                    PlayerPrefs.DeleteKey(OrbitalViewerProfilePreferenceStore.SchemaVersionKey);

                PlayerPrefs.Save();
            }
        }

        [Test]
        public void InvalidOrOutdatedStoredValues_FallBackSafelyToUseSavedProfile()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            // Out-of-range positive value
            storage.SetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, OrbitalViewerProfilePreferenceStore.CurrentSchemaVersion);
            storage.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, 999);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            // Negative value
            storage.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, -42);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            // Outdated schema version with otherwise valid policy int
            storage.SetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, 99);
            storage.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, (int)OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));

            // Invalid enum cast passed to SetPolicy clamps to default
            OrbitalViewerProfilePolicy clamped = store.SetPolicy((OrbitalViewerProfilePolicy)77);
            Assert.That(clamped, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
        }

        [Test]
        public void ResetToDefault_RestoresUseSavedProfile()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            store.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.ScanQrOnVrEntry));

            OrbitalViewerProfilePolicy afterReset = store.ResetToDefault();
            Assert.That(afterReset, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.HasSavedPolicy, Is.False);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
        }

        [Test]
        public void ViewerSetupPanelUI_RestoresSavedOptionOnReopen_AndBackCancelDoesNotChangeSavedPreference()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            var root = new GameObject("Test_ViewerSetupPanel");
            _createdObjects.Add(root);

            var ctrl = root.AddComponent<OrbitalViewerSetupPanelController>();
            Button btnSaved = CreateButton("BtnSaved", root.transform, out GameObject badgeSaved);
            Button btnGeneric = CreateButton("BtnGeneric", root.transform, out GameObject badgeGeneric);
            Button btnQr = CreateButton("BtnQr", root.transform, out GameObject badgeQr);
            Button btnSave = CreateButton("BtnSave", root.transform, out _);
            Button btnBack = CreateButton("BtnBack", root.transform, out _);

            ctrl.ConfigureForEditModeTests(
                btnSaved, badgeSaved,
                btnGeneric, badgeGeneric,
                btnQr, badgeQr,
                btnSave, btnBack,
                store);

            // Initial default state
            Assert.That(ctrl.SavedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(badgeSaved.activeSelf, Is.True);
            Assert.That(badgeGeneric.activeSelf, Is.False);
            Assert.That(badgeQr.activeSelf, Is.False);

            // Select GenericCardboard and click Save
            btnGeneric.onClick.Invoke();
            Assert.That(ctrl.StagedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));
            Assert.That(ctrl.HasUnsavedChanges, Is.True);
            Assert.That(badgeGeneric.activeSelf, Is.True);
            Assert.That(badgeSaved.activeSelf, Is.False);

            btnSave.onClick.Invoke();
            Assert.That(ctrl.SavedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));
            Assert.That(ctrl.HasUnsavedChanges, Is.False);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

            // Select ScanQrOnVrEntry WITHOUT saving, then simulate Back/Cancel
            btnQr.onClick.Invoke();
            Assert.That(ctrl.StagedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.ScanQrOnVrEntry));
            Assert.That(ctrl.HasUnsavedChanges, Is.True);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard),
                "Staging a choice must not write PlayerPrefs before Save.");

            ctrl.DiscardUnsavedSelection();
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard),
                "Back/Cancel must never mutate the saved preference.");

            // Reopen panel -> must display GenericCardboard as selected
            Button restoredFocus = ctrl.RefreshFromSavedPreference();
            Assert.That(restoredFocus, Is.SameAs(btnGeneric));
            Assert.That(ctrl.StagedPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));
            Assert.That(badgeGeneric.activeSelf, Is.True);
            Assert.That(badgeSaved.activeSelf, Is.False);
            Assert.That(badgeQr.activeSelf, Is.False);
        }

        [Test]
        public void OneTimeQrRequest_IsSeparatedFromPersistentPolicy_AndConsumesCleanly()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            // Setting ScanQrOnVrEntry queues Concept B (one-time QR) while keeping Concept A at UseSavedProfile
            store.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
            Assert.That(store.PersistentPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));
            Assert.That(store.HasPendingQrSetupRequest, Is.False);

            store.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
            Assert.That(store.HasPendingQrSetupRequest, Is.True);
            Assert.That(store.PersistentPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.ScanQrOnVrEntry));

            // Consuming one-time QR clears Concept B and returns GetPolicy() to UseSavedProfile
            Assert.That(store.ConsumePendingQrSetupRequest(), Is.True);
            Assert.That(store.HasPendingQrSetupRequest, Is.False);
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.ConsumePendingQrSetupRequest(), Is.False);
        }

        [Test]
        public void LegacyPersistentQrPolicyWithoutOneTimeFlag_FallsBackSafelyToUseSavedProfile()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            // Simulate pre-08F4D-E persistent PolicyKey == 2 without PendingQrSetupKey
            storage.SetInt(OrbitalViewerProfilePreferenceStore.SchemaVersionKey, OrbitalViewerProfilePreferenceStore.CurrentSchemaVersion);
            storage.SetInt(OrbitalViewerProfilePreferenceStore.PolicyKey, (int)OrbitalViewerProfilePolicy.ScanQrOnVrEntry);

            Assert.That(store.HasPendingQrSetupRequest, Is.False);
            Assert.That(store.PersistentPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
        }

        [Test]
        public void ExplicitGenericRequest_ConsumesBackToUseSavedProfile_OnceApplied()
        {
            var storage = new InMemoryPreferenceStorage();
            var store = new OrbitalViewerProfilePreferenceStore(storage);

            store.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
            Assert.That(store.PersistentPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.GenericCardboard));

            Assert.That(store.ConsumeExplicitGenericCardboardRequest(), Is.True);
            Assert.That(store.PersistentPolicy, Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.GetPolicy(), Is.EqualTo(OrbitalViewerProfilePolicy.UseSavedProfile));
            Assert.That(store.ConsumeExplicitGenericCardboardRequest(), Is.False);
        }

        [Test]
        public void ViewerPreferenceModel_DoesNotReferenceCardboardOrInitializeXR()
        {
            // Verify ORBITAL.Runtime assembly has zero references to Cardboard or XR Management
            var runtimeAsm = typeof(OrbitalViewerProfilePreferenceStore).Assembly;
            foreach (var referenced in runtimeAsm.GetReferencedAssemblies())
            {
                Assert.That(referenced.Name, Does.Not.Contain("Cardboard"));
                Assert.That(referenced.Name, Does.Not.Contain("XR.Management"));
            }

            // Verify manipulating preferences leaves OrbitalXRSessionManager completely Uninitialized
            var mgrGo = new GameObject("Test_XRManager_Uninvoked");
            _createdObjects.Add(mgrGo);
            var mgr = mgrGo.AddComponent<OrbitalXRSessionManager>();
            try
            {
                mgr.InvokeAwakeForEditModeTests();
                var store = new OrbitalViewerProfilePreferenceStore(new InMemoryPreferenceStorage());
                store.SetPolicy(OrbitalViewerProfilePolicy.GenericCardboard);
                store.SetPolicy(OrbitalViewerProfilePolicy.ScanQrOnVrEntry);
                store.ResetToDefault();

                Assert.That(mgr.State, Is.EqualTo(OrbitalXRSessionState.Uninitialized));
                Assert.That(mgr.IsInitialized, Is.False);
                Assert.That(mgr.IsRunning, Is.False);
            }
            finally
            {
                mgr.InvokeOnDestroyForEditModeTests();
            }
        }

        private static Button CreateButton(string name, Transform parent, out GameObject badge)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            badge = new GameObject($"{name}_Badge");
            badge.transform.SetParent(go.transform, false);
            return go.GetComponent<Button>();
        }
    }
}
