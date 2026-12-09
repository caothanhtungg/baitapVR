using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Input;
using ORBITAL.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Focused EditMode validation suite for <see cref="OrbitalUIModuleBinder"/>.
    /// Verifies single runtime InputActionAsset ownership, explicit action mapping (including Scroll -> scrollWheel),
    /// context gating (Action Maps + EventSystem.sendNavigationEvents), and dynamic InputActionReference cleanup.
    /// </summary>
    public sealed class OrbitalUIModuleBinderTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalUIModuleBinder> _createdBinders = new List<OrbitalUIModuleBinder>();
        private readonly List<OrbitalInputRouter> _createdRouters = new List<OrbitalInputRouter>();
        private InputActionAsset _gameControlsAsset;
        private double _mockTime;

        public override void Setup()
        {
            base.Setup();
            _mockTime = 200.0;
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null,
                $"Expected standardized InputActionAsset at '{GameControlsAssetPath}'.");
        }

        public override void TearDown()
        {
            for (int i = _createdBinders.Count - 1; i >= 0; i--)
            {
                if (_createdBinders[i] != null)
                {
                    _createdBinders[i].InvokeOnDisableForEditModeTests();
                    _createdBinders[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdBinders.Clear();

            for (int i = _createdRouters.Count - 1; i >= 0; i--)
            {
                if (_createdRouters[i] != null)
                {
                    _createdRouters[i].InvokeOnDisableForEditModeTests();
                    _createdRouters[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdRouters.Clear();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            base.TearDown();
        }

        private (OrbitalInputRouter router, EventSystem eventSystem, InputSystemUIInputModule uiModule, OrbitalUIModuleBinder binder)
            CreateFixture(bool initializeRouterImmediately = true, OrbitalInputContext? preBindContext = null)
        {
            var esGo = new GameObject("Test_EventSystem");
            esGo.SetActive(false);
            _createdObjects.Add(esGo);
            var eventSystem = esGo.AddComponent<EventSystem>();
            var uiModule = esGo.AddComponent<InputSystemUIInputModule>();
            esGo.SetActive(true);

            var sysGo = new GameObject("Test_OrbitalInputSystem");
            sysGo.SetActive(false);
            _createdObjects.Add(sysGo);

            var router = sysGo.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(router);

            var binder = sysGo.AddComponent<OrbitalUIModuleBinder>();
            _createdBinders.Add(binder);

            if (initializeRouterImmediately)
            {
                Assert.That(router.Initialize(_gameControlsAsset, () => _mockTime), Is.True);
                if (preBindContext.HasValue)
                {
                    router.SetContext(preBindContext.Value);
                }
            }

            binder.Configure(router, eventSystem, uiModule);

            sysGo.SetActive(true);
            if (initializeRouterImmediately)
            {
                router.InvokeAwakeForEditModeTests();
                router.InvokeOnEnableForEditModeTests();
            }
            binder.InvokeAwakeForEditModeTests();
            binder.InvokeOnEnableForEditModeTests();

            return (router, eventSystem, uiModule, binder);
        }

        [Test]
        public void Binder_BindsModuleToRoutersSingleRuntimeClone_AndMapsAllUIActionsIncludingScroll()
        {
            var (router, eventSystem, uiModule, binder) = CreateFixture();

            Assert.That(binder.IsBound, Is.True);
            Assert.That(router.RuntimeActionsAsset, Is.Not.Null);
            Assert.That(router.RuntimeActionsAsset, Is.Not.SameAs(_gameControlsAsset),
                "Router must own a cloned runtime InputActionAsset, never the project asset directly.");
            Assert.That(uiModule.actionsAsset, Is.SameAs(router.RuntimeActionsAsset),
                "InputSystemUIInputModule must reference the router's exact runtime clone.");

            // Original serialized asset maps must remain untouched (all disabled).
            foreach (InputActionMap map in _gameControlsAsset.actionMaps)
            {
                Assert.That(map.enabled, Is.False,
                    $"Serialized GameControls map '{map.name}' must remain disabled.");
            }

            InputActionMap runtimeUIMap = router.RuntimeActionsAsset.FindActionMap("UI", false);
            Assert.That(runtimeUIMap, Is.Not.Null);

            Assert.That(uiModule.move?.action, Is.SameAs(runtimeUIMap.FindAction("Navigate", false)));
            Assert.That(uiModule.submit?.action, Is.SameAs(runtimeUIMap.FindAction("Submit", false)));
            Assert.That(uiModule.cancel?.action, Is.SameAs(runtimeUIMap.FindAction("Cancel", false)));
            Assert.That(uiModule.point?.action, Is.SameAs(runtimeUIMap.FindAction("Point", false)));
            Assert.That(uiModule.leftClick?.action, Is.SameAs(runtimeUIMap.FindAction("Click", false)));

            // Explicit Scroll -> scrollWheel verification
            Assert.That(uiModule.scrollWheel?.action, Is.SameAs(runtimeUIMap.FindAction("Scroll", false)));
            Assert.That(uiModule.scrollWheel.action.name, Is.EqualTo("Scroll"));

            Assert.That(uiModule.middleClick?.action, Is.SameAs(runtimeUIMap.FindAction("MiddleClick", false)));
            Assert.That(uiModule.rightClick?.action, Is.SameAs(runtimeUIMap.FindAction("RightClick", false)));
            Assert.That(uiModule.trackedDevicePosition, Is.Null);
            Assert.That(uiModule.trackedDeviceOrientation, Is.Null);
            Assert.That(uiModule.deselectOnBackgroundClick, Is.False);

            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.True);
            Assert.That(eventSystem.sendNavigationEvents, Is.True);
        }

        [Test]
        public void ContextGating_DisablesUIMapAndEventSystemNavigationOutsideUIContext()
        {
            var (router, eventSystem, uiModule, binder) = CreateFixture();

            // UI context
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.True);
            Assert.That(uiModule.move.action.enabled, Is.True);
            Assert.That(uiModule.submit.action.enabled, Is.True);
            Assert.That(eventSystem.sendNavigationEvents, Is.True);

            // Switch to Gameplay context
            router.SetContext(OrbitalInputContext.Gameplay);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.True);
            Assert.That(uiModule.move.action.enabled, Is.False);
            Assert.That(uiModule.submit.action.enabled, Is.False);
            Assert.That(uiModule.cancel.action.enabled, Is.False);
            Assert.That(eventSystem.sendNavigationEvents, Is.False);

            // Switch to VR context -> UI navigation and submission must be disabled
            router.SetContext(OrbitalInputContext.VR);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.False);
            Assert.That(uiModule.submit.action.enabled, Is.False);
            Assert.That(eventSystem.sendNavigationEvents, Is.False);

            // Switch to None context (e.g. transition)
            router.SetContext(OrbitalInputContext.None);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.False);
            Assert.That(uiModule.submit.action.enabled, Is.False);
            Assert.That(eventSystem.sendNavigationEvents, Is.False);

            // Return to UI context
            router.SetContext(OrbitalInputContext.UI);
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.True);
            Assert.That(uiModule.move.action.enabled, Is.True);
            Assert.That(uiModule.submit.action.enabled, Is.True);
            Assert.That(eventSystem.sendNavigationEvents, Is.True);
        }

        [Test]
        public void BindingDuringGameplayContext_DoesNotLeaveUIMapEnabled()
        {
            var (router, eventSystem, uiModule, binder) = CreateFixture(
                initializeRouterImmediately: true,
                preBindContext: OrbitalInputContext.Gameplay);

            Assert.That(binder.IsBound, Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(uiModule.actionsAsset, Is.SameAs(router.RuntimeActionsAsset));
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.False,
                "Binding InputSystemUIInputModule while in Gameplay context must not leave UI map enabled.");
            Assert.That(uiModule.submit.action.enabled, Is.False);
            Assert.That(eventSystem.sendNavigationEvents, Is.False);
        }

        [Test]
        public void LateRouterInitialization_AndRepeatedEnableDisable_AvoidDuplicateSubscriptionsAndLeaks()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var (router, eventSystem, uiModule, binder) = CreateFixture(initializeRouterImmediately: false);

            // Binder started before router initialized -> not bound yet, no errors.
            Assert.That(binder.IsBound, Is.False);

            // Now initialize and enable router -> binder automatically binds via OnInitialized.
            Assert.That(router.Initialize(_gameControlsAsset, () => _mockTime), Is.True);
            router.InvokeAwakeForEditModeTests();
            router.InvokeOnEnableForEditModeTests();

            Assert.That(binder.IsBound, Is.True);
            Assert.That(uiModule.actionsAsset, Is.SameAs(router.RuntimeActionsAsset));
            Assert.That(eventSystem.sendNavigationEvents, Is.True);

            // Repeated disable/enable cycles on binder must not leak references or duplicate router callbacks.
            for (int i = 0; i < 3; i++)
            {
                binder.InvokeOnDisableForEditModeTests();
                Assert.That(binder.CreatedReferenceCount, Is.EqualTo(0));
                binder.InvokeOnEnableForEditModeTests();
                Assert.That(binder.IsBound, Is.True);
            }

            int submitCount = 0;
            router.OnUISubmit += () => submitCount++;
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(submitCount, Is.EqualTo(1),
                "Repeated binder enable/disable cycles must not cause duplicate UI submit callbacks.");
        }

        [Test]
        public void DestroyBinder_ReleasesAllDynamicallyCreatedInputActionReferences()
        {
            var (router, _, uiModule, binder) = CreateFixture();

            Assert.That(binder.IsBound, Is.True);
            Assert.That(binder.CreatedReferenceCount, Is.EqualTo(8));

            var capturedRefs = new List<InputActionReference>(binder.CreatedReferencesForTests);
            foreach (InputActionReference reference in capturedRefs)
            {
                Assert.That(reference != null, Is.True);
            }

            binder.InvokeOnDisableForEditModeTests();
            binder.InvokeOnDestroyForEditModeTests();

            Assert.That(binder.IsBound, Is.False);
            Assert.That(binder.CreatedReferenceCount, Is.EqualTo(0));
            Assert.That(uiModule.actionsAsset, Is.Null);
            Assert.That(uiModule.move, Is.Null);
            Assert.That(uiModule.submit, Is.Null);
            Assert.That(uiModule.scrollWheel, Is.Null);

            foreach (InputActionReference reference in capturedRefs)
            {
                Assert.That(reference == null, Is.True,
                    "Every dynamically created InputActionReference must be destroyed when binder is destroyed.");
            }
        }
    }
}
