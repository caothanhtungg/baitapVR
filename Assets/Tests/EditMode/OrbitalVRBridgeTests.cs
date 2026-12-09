using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Input;
using ORBITAL.Integrations.Cardboard;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Isolated EditMode tests for <see cref="OrbitalVRBridge"/>.
    /// Verifies ToggleVR forwarding in UI and VR, Recenter forwarding only in VR,
    /// duplicate recenter cooldown protection, enable/disable subscription safety,
    /// and Vietnamese warnings when targets are missing.
    /// </summary>
    public sealed class OrbitalVRBridgeTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private sealed class FakeVRModeTarget : MonoBehaviour, IVRModeToggleTarget
        {
            public int ToggleCalls;
            public void ToggleCardboardVR() => ToggleCalls++;
        }

        private sealed class FakeEditorHeadTarget : MonoBehaviour, IEditorHeadRecenterTarget
        {
            public int ResetCalls;
            public void ResetHeadRotation() => ResetCalls++;
        }

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalVRBridge> _createdBridges = new List<OrbitalVRBridge>();
        private readonly List<OrbitalInputRouter> _createdRouters = new List<OrbitalInputRouter>();
        private InputActionAsset _gameControlsAsset;
        private double _mockTime;

        public override void Setup()
        {
            base.Setup();
            _mockTime = 300.0;
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null);
        }

        public override void TearDown()
        {
            for (int i = _createdBridges.Count - 1; i >= 0; i--)
            {
                if (_createdBridges[i] != null)
                {
                    _createdBridges[i].InvokeOnDisableForEditModeTests();
                    _createdBridges[i].InvokeOnDestroyForEditModeTests();
                }
            }
            _createdBridges.Clear();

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

        private void AdvanceTime(double seconds)
        {
            _mockTime += seconds;
            currentTime += seconds;
        }

        private (OrbitalInputRouter router, OrbitalVRBridge bridge, FakeVRModeTarget vrTarget, FakeEditorHeadTarget headTarget)
            CreateFixture(bool withTargets = true)
        {
            var go = new GameObject("Test_OrbitalVRBridge");
            go.SetActive(false);
            _createdObjects.Add(go);

            var router = go.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(router);
            Assert.That(router.Initialize(_gameControlsAsset, () => _mockTime), Is.True);

            FakeVRModeTarget vrTarget = withTargets ? go.AddComponent<FakeVRModeTarget>() : null;
            FakeEditorHeadTarget headTarget = withTargets ? go.AddComponent<FakeEditorHeadTarget>() : null;

            var bridge = go.AddComponent<OrbitalVRBridge>();
            _createdBridges.Add(bridge);
            bridge.Configure(router, vrTarget, headTarget, () => _mockTime);

            go.SetActive(true);
            router.InvokeAwakeForEditModeTests();
            router.InvokeOnEnableForEditModeTests();
            bridge.InvokeAwakeForEditModeTests();
            bridge.InvokeOnEnableForEditModeTests();

            return (router, bridge, vrTarget, headTarget);
        }

        [Test]
        public void Bridge_ForwardsToggleVRInUIAndVR_AndRecenterOnlyInVR()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var (router, bridge, vrTarget, headTarget) = CreateFixture();

            // 1) UI Context: Recenter blocked, ToggleVR forwarded after Hold
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            PressAndRelease(gamepad.buttonNorth);
            PressAndRelease(keyboard.rKey);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(0), "Recenter must be blocked in UI context.");

            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);
            Assert.That(vrTarget.ToggleCalls, Is.EqualTo(1), "ToggleVR in UI must forward to VRModeManager.ToggleCardboardVR().");
            Assert.That(bridge.ForwardedToggleVRCount, Is.EqualTo(1));

            // 2) VR Context: ToggleVR and Recenter both forwarded cleanly
            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.3);

            PressAndRelease(gamepad.buttonNorth);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(1), "Recenter in VR must reset EditorHeadSimulator once.");
            Assert.That(bridge.ForwardedRecenterCount, Is.EqualTo(1));

            // Rapid duplicate Recenter within cooldown (0.25s) is ignored
            AdvanceTime(0.05);
            PressAndRelease(keyboard.rKey);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(1), "Rapid duplicate Recenter within cooldown should be suppressed.");

            // After cooldown expires, Recenter fires again once
            AdvanceTime(0.3);
            PressAndRelease(keyboard.rKey);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(2));

            // Hold V in VR forwards ToggleVR
            AdvanceTime(0.1);
            Press(keyboard.vKey);
            AdvanceTime(0.65);
            InputSystem.Update();
            Release(keyboard.vKey);
            Assert.That(vrTarget.ToggleCalls, Is.EqualTo(2));
        }

        [Test]
        public void Bridge_RepeatedEnableDisable_DoesNotDuplicateSubscriptions()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var (router, bridge, vrTarget, headTarget) = CreateFixture();

            for (int i = 0; i < 3; i++)
            {
                bridge.InvokeOnDisableForEditModeTests();
                Assert.That(bridge.IsSubscribed, Is.False);
                bridge.InvokeOnEnableForEditModeTests();
                Assert.That(bridge.IsSubscribed, Is.True);
            }

            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);
            Assert.That(vrTarget.ToggleCalls, Is.EqualTo(1),
                "Repeated enable/disable cycles must not duplicate ToggleVR subscriptions.");

            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.3);
            PressAndRelease(gamepad.buttonNorth);
            Assert.That(headTarget.ResetCalls, Is.EqualTo(1),
                "Repeated enable/disable cycles must not duplicate Recenter subscriptions.");
        }

        [Test]
        public void Bridge_MissingTargets_FailsSafelyWithVietnameseWarnings()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var (router, bridge, _, _) = CreateFixture(withTargets: false);

            var warnings = new List<string>();
            bridge.OnUserWarning += msg => warnings.Add(msg);

            LogAssert.Expect(LogType.Warning,
                "[OrbitalVRBridge] Không tìm thấy bộ điều khiển chế độ VR (VRModeManager) để chuyển đổi chế độ VR.");
            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);

            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.3);

            LogAssert.Expect(LogType.Warning,
                "[OrbitalVRBridge] Không tìm thấy bộ mô phỏng góc nhìn (EditorHeadSimulator) trong Unity Editor để căn chỉnh lại góc nhìn.");
            PressAndRelease(gamepad.buttonNorth);

            Assert.That(warnings.Count, Is.EqualTo(2));
            Assert.That(bridge.ForwardedToggleVRCount, Is.EqualTo(0));
            Assert.That(bridge.ForwardedRecenterCount, Is.EqualTo(0));
        }
    }
}
