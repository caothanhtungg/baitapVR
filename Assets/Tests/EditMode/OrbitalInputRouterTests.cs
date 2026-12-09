using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ORBITAL.Input;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Isolated EditMode validation suite for <see cref="OrbitalInputRouter"/>.
    /// Uses <see cref="InputTestFixture"/> virtual devices and deterministic time control.
    /// NOTE: These tests validate simulated Unity Input System events in Editor only;
    /// real physical Bluetooth Xbox/Keyboard hardware still requires on-device Android verification.
    /// </summary>
    public sealed class OrbitalInputRouterTests : InputTestFixture
    {
        private const string GameControlsAssetPath = "Assets/VRProject/Input/GameControls.inputactions";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<OrbitalInputRouter> _createdRouters = new List<OrbitalInputRouter>();
        private InputActionAsset _gameControlsAsset;
        private double _mockTime;

        public override void Setup()
        {
            base.Setup();
            _mockTime = 100.0;
            _gameControlsAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(GameControlsAssetPath);
            Assert.That(_gameControlsAsset, Is.Not.Null,
                $"Expected standardized InputActionAsset at '{GameControlsAssetPath}'.");
        }

        public override void TearDown()
        {
            // Unity EditMode does not invoke OnDisable/OnDestroy on non-[ExecuteAlways] MonoBehaviours
            // during DestroyImmediate; explicitly invoke production cleanup to prevent static/listener leaks.
            for (int i = _createdRouters.Count - 1; i >= 0; i--)
            {
                OrbitalInputRouter router = _createdRouters[i];
                if (router != null)
                {
                    router.InvokeOnDisableForEditModeTests();
                    router.InvokeOnDestroyForEditModeTests();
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

        private OrbitalInputRouter CreateRouter(bool initializeWithAsset = true, bool activate = true)
        {
            var go = new GameObject("Test_OrbitalInputRouter");
            go.SetActive(false);
            _createdObjects.Add(go);

            var router = go.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(router);
            if (initializeWithAsset)
            {
                bool ok = router.Initialize(_gameControlsAsset, () => _mockTime);
                Assert.That(ok, Is.True, "Router should initialize cleanly with GameControls.inputactions.");
            }

            if (activate)
            {
                go.SetActive(true);
                router.InvokeAwakeForEditModeTests();
                router.InvokeOnEnableForEditModeTests();
            }

            return router;
        }

        private void AdvanceTime(double seconds)
        {
            _mockTime += seconds;
            currentTime += seconds;
        }

        // 1 & 2. Asset loading, required maps, runtime cloning, and legacy Player map isolation
        [Test]
        public void Initialize_LoadsGameControls_ClonesAsset_AndNeverEnablesLegacyPlayerMap()
        {
            var router = CreateRouter();

            Assert.That(router.IsInitialized, Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.AreVRActionsEnabled, Is.True);

            // Original project asset must remain untouched (all maps still disabled on source asset).
            foreach (InputActionMap sourceMap in _gameControlsAsset.actionMaps)
            {
                Assert.That(sourceMap.enabled, Is.False,
                    $"Source asset map '{sourceMap.name}' must not be mutated by runtime router.");
            }

            // Required maps exist in GameControls.inputactions.
            Assert.That(_gameControlsAsset.FindActionMap("UI", false), Is.Not.Null);
            Assert.That(_gameControlsAsset.FindActionMap("Gameplay", false), Is.Not.Null);
            Assert.That(_gameControlsAsset.FindActionMap("VR", false), Is.Not.Null);
            Assert.That(_gameControlsAsset.FindActionMap("Player", false), Is.Not.Null);

            // Runtime cloned maps: UI enabled; ToggleVR enabled while Recenter disabled in UI; Gameplay & legacy Player disabled.
            Assert.That(router.IsRuntimeMapEnabledForTests("UI"), Is.True);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "ToggleVR"), Is.True);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "Recenter"), Is.False);
            Assert.That(router.IsToggleVRAvailable, Is.True);
            Assert.That(router.IsRecenterAvailable, Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Gameplay"), Is.False);
            Assert.That(router.IsRuntimeMapEnabledForTests("Player"), Is.False,
                "Legacy Player map must never be enabled by OrbitalInputRouter.");
        }

        [Test]
        public void Initialize_NullOrIncompleteAsset_LogsClearErrorAndFailsSafely()
        {
            var router = CreateRouter(initializeWithAsset: false, activate: false);

            LogAssert.Expect(LogType.Error, "[OrbitalInputRouter] Initialize called with a null InputActionAsset.");
            bool nullResult = router.Initialize(null, () => _mockTime);
            Assert.That(nullResult, Is.False);
            Assert.That(router.IsInitialized, Is.False);

            var incompleteAsset = ScriptableObject.CreateInstance<InputActionAsset>();
            incompleteAsset.name = "IncompleteTestAsset";
            try
            {
                incompleteAsset.AddActionMap("UI");
                LogAssert.Expect(LogType.Error,
                    "[OrbitalInputRouter] Required Action Maps missing in 'IncompleteTestAsset'. Found: UI=True, Gameplay=False, VR=False.");
                bool incompleteResult = router.Initialize(incompleteAsset, () => _mockTime);
                Assert.That(incompleteResult, Is.False);
                Assert.That(router.IsInitialized, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(incompleteAsset);
            }
        }

        // 3. Switching between UI, Gameplay, and None contexts
        [Test]
        public void SetContext_TransitionsCleanlyAndEmitsOnContextChanged()
        {
            var router = CreateRouter();
            var transitions = new List<(OrbitalInputContext prev, OrbitalInputContext next)>();
            router.OnContextChanged += (prev, next) => transitions.Add((prev, next));

            router.SetContext(OrbitalInputContext.Gameplay);
            router.SetContext(OrbitalInputContext.Gameplay); // duplicate no-op
            router.SetContext(OrbitalInputContext.None);
            router.SetContext(OrbitalInputContext.UI);

            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(transitions.Count, Is.EqualTo(3));
            Assert.That(transitions[0], Is.EqualTo((OrbitalInputContext.UI, OrbitalInputContext.Gameplay)));
            Assert.That(transitions[1], Is.EqualTo((OrbitalInputContext.Gameplay, OrbitalInputContext.None)));
            Assert.That(transitions[2], Is.EqualTo((OrbitalInputContext.None, OrbitalInputContext.UI)));
        }

        // 4. Confirm / Submit does NOT fire UI and Gameplay simultaneously
        [Test]
        public void SharedConfirmKeys_FireOnlyActiveContext_AndNeverBothSimultaneously()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var router = CreateRouter();

            int uiSubmitCount = 0;
            int gameplayInteractCount = 0;
            router.OnUISubmit += () => uiSubmitCount++;
            router.OnGameplayInteract += () => gameplayInteractCount++;

            // In UI context: Xbox A and Space trigger UI/Submit only.
            PressAndRelease(gamepad.buttonSouth);
            PressAndRelease(keyboard.spaceKey);
            Assert.That(uiSubmitCount, Is.EqualTo(2), "UI/Submit should fire for Xbox A and Keyboard Space in UI context.");
            Assert.That(gameplayInteractCount, Is.EqualTo(0), "Gameplay/Interact must NOT fire during UI context.");

            // Switch to Gameplay context and advance past same-frame switch guard.
            router.SetContext(OrbitalInputContext.Gameplay);
            AdvanceTime(0.05);

            PressAndRelease(gamepad.buttonSouth);
            PressAndRelease(keyboard.spaceKey);
            Assert.That(uiSubmitCount, Is.EqualTo(2), "UI/Submit must NOT fire during Gameplay context.");
            Assert.That(gameplayInteractCount, Is.EqualTo(2), "Gameplay/Interact should fire for Xbox A and Keyboard Space in Gameplay context.");

            // In None context: neither fires.
            router.SetContext(OrbitalInputContext.None);
            AdvanceTime(0.05);
            PressAndRelease(gamepad.buttonSouth);
            PressAndRelease(keyboard.spaceKey);
            Assert.That(uiSubmitCount, Is.EqualTo(2));
            Assert.That(gameplayInteractCount, Is.EqualTo(2));
        }

        [Test]
        public void ContextSwitch_SameFrameCarryOverGuard_PreventsImmediateReTrigger()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var router = CreateRouter();

            int uiSubmitCount = 0;
            int gameplayInteractCount = 0;

            router.OnUISubmit += () =>
            {
                uiSubmitCount++;
                // Immediately switch to Gameplay inside UI confirmation callback.
                router.SetContext(OrbitalInputContext.Gameplay);
            };
            router.OnGameplayInteract += () => gameplayInteractCount++;

            PressAndRelease(gamepad.buttonSouth);
            Assert.That(uiSubmitCount, Is.EqualTo(1));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(gameplayInteractCount, Is.EqualTo(0));

            // Pressing again at exact same frame & timestamp is blocked by carry-over guard.
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(gameplayInteractCount, Is.EqualTo(0), "Same-instant press right after context switch should be blocked.");

            // After advancing time, Gameplay/Interact works normally.
            AdvanceTime(0.05);
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(gameplayInteractCount, Is.EqualTo(1));
        }

        [Test]
        public void CancelBackPauseAndNavigate_RespectActiveContext()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var router = CreateRouter();

            int uiCancelCount = 0;
            int gameplayBackCount = 0;
            int gameplayPauseCount = 0;
            Vector2 lastNavigate = Vector2.zero;

            router.OnUICancel += () => uiCancelCount++;
            router.OnGameplayBack += () => gameplayBackCount++;
            router.OnGameplayPause += () => gameplayPauseCount++;
            router.OnUINavigate += v => lastNavigate = v;

            // UI context
            PressAndRelease(gamepad.dpad.up);
            Assert.That(lastNavigate.y, Is.GreaterThan(0.5f));

            PressAndRelease(gamepad.buttonEast);
            PressAndRelease(keyboard.escapeKey);
            PressAndRelease(gamepad.startButton); // Pause should not fire in UI context
            Assert.That(uiCancelCount, Is.EqualTo(2));
            Assert.That(gameplayBackCount, Is.EqualTo(0));
            Assert.That(gameplayPauseCount, Is.EqualTo(0));

            // Gameplay context
            router.SetContext(OrbitalInputContext.Gameplay);
            AdvanceTime(0.05);

            PressAndRelease(gamepad.buttonEast);
            PressAndRelease(keyboard.escapeKey);
            PressAndRelease(gamepad.startButton);
            PressAndRelease(keyboard.pKey);
            Assert.That(uiCancelCount, Is.EqualTo(2));
            Assert.That(gameplayBackCount, Is.EqualTo(2));
            Assert.That(gameplayPauseCount, Is.EqualTo(2));
        }

        // 5. Recenter is unavailable in UI/Gameplay and emits exactly one request per trigger in VR context
        [Test]
        public void VRRecenter_UnavailableInUIAndGameplay_AndEmitsSingleRequestInVRContext()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var router = CreateRouter();

            int recenterCount = 0;
            int gameplayInteractCount = 0;
            router.OnRecenterRequested += () => recenterCount++;
            router.OnGameplayInteract += () => gameplayInteractCount++;

            // UI context: Recenter must be blocked
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsRecenterAvailable, Is.False);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "Recenter"), Is.False);
            PressAndRelease(gamepad.buttonNorth);
            PressAndRelease(keyboard.rKey);
            Assert.That(recenterCount, Is.EqualTo(0), "Recenter must NOT fire in UI context.");

            // Gameplay context: Recenter must be blocked and Gameplay must not trigger VR-only actions
            router.SetContext(OrbitalInputContext.Gameplay);
            AdvanceTime(0.05);
            Assert.That(router.IsRecenterAvailable, Is.False);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "Recenter"), Is.False);
            PressAndRelease(gamepad.buttonNorth);
            PressAndRelease(keyboard.rKey);
            Assert.That(recenterCount, Is.EqualTo(0), "Recenter must NOT fire in Gameplay context.");

            // VR context: Recenter available and emits exactly 1 request per trigger
            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.05);
            Assert.That(router.IsRecenterAvailable, Is.True);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "Recenter"), Is.True);

            PressAndRelease(gamepad.buttonNorth);
            Assert.That(recenterCount, Is.EqualTo(1), "Xbox Y in VR context must emit exactly one Recenter request.");

            AdvanceTime(0.05);
            PressAndRelease(keyboard.rKey);
            Assert.That(recenterCount, Is.EqualTo(2), "Keyboard R in VR context must emit exactly one Recenter request.");

            // Gameplay/Interact must not fire during VR context
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(gameplayInteractCount, Is.EqualTo(0), "Gameplay actions must not fire in VR context.");

            // Disabling VR actions master switch suppresses Recenter
            router.SetVRActionsEnabled(false);
            Assert.That(router.IsRecenterAvailable, Is.False);
            PressAndRelease(gamepad.buttonNorth);
            PressAndRelease(keyboard.rKey);
            Assert.That(recenterCount, Is.EqualTo(2));
        }

        // 6. ToggleVR works in UI and VR contexts, respects Hold, is blocked in Gameplay, and has zero Cardboard dependency
        [Test]
        public void VRToggleVR_AvailableInUIAndVR_RespectsHold_BlockedInGameplay_AndNoCardboardRef()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var router = CreateRouter();

            int toggleRequestCount = 0;
            int uiSubmitCount = 0;
            int gameplayInteractCount = 0;
            router.OnToggleVRRequested += () => toggleRequestCount++;
            router.OnUISubmit += () => uiSubmitCount++;
            router.OnGameplayInteract += () => gameplayInteractCount++;

            // --- UI Context ---
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.UI));
            Assert.That(router.IsToggleVRAvailable, Is.True);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "ToggleVR"), Is.True);

            // Short tap (< 0.8s) on Xbox Select must NOT trigger ToggleVR
            Press(gamepad.selectButton);
            AdvanceTime(0.2);
            InputSystem.Update();
            Release(gamepad.selectButton);
            Assert.That(toggleRequestCount, Is.EqualTo(0), "Short tap on Select must not trigger ToggleVR hold.");

            // Sustained hold (>= 0.8s) on Xbox Select in UI context triggers exactly once
            AdvanceTime(0.1);
            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);
            Assert.That(toggleRequestCount, Is.EqualTo(1), "Holding Select >= 0.8s in UI should emit OnToggleVRRequested once.");

            // --- VR Context ---
            router.SetContext(OrbitalInputContext.VR);
            AdvanceTime(0.1);
            Assert.That(router.IsToggleVRAvailable, Is.True);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "ToggleVR"), Is.True);

            // Sustained hold (>= 0.6s) on Keyboard V in VR context triggers exactly once
            Press(keyboard.vKey);
            AdvanceTime(0.65);
            InputSystem.Update();
            Release(keyboard.vKey);
            Assert.That(toggleRequestCount, Is.EqualTo(2), "Holding V >= 0.6s in VR should emit OnToggleVRRequested once.");

            // UI and Gameplay actions must not fire in VR context
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(uiSubmitCount, Is.EqualTo(0));
            Assert.That(gameplayInteractCount, Is.EqualTo(0));

            // --- Gameplay Context ---
            router.SetContext(OrbitalInputContext.Gameplay);
            AdvanceTime(0.1);
            Assert.That(router.IsToggleVRAvailable, Is.False);
            Assert.That(router.IsRuntimeActionEnabledForTests("VR", "ToggleVR"), Is.False);

            Press(gamepad.selectButton);
            AdvanceTime(0.85);
            InputSystem.Update();
            Release(gamepad.selectButton);
            Assert.That(toggleRequestCount, Is.EqualTo(2), "Gameplay context must not trigger VR actions.");

            // Verify ORBITAL.Runtime assembly has zero reference to Google.XR.Cardboard.
            var runtimeAssembly = typeof(OrbitalInputRouter).Assembly;
            var referencedNames = runtimeAssembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.That(referencedNames.Any(n => n.IndexOf("Cardboard", StringComparison.OrdinalIgnoreCase) >= 0),
                Is.False, "ORBITAL.Runtime must not reference Google.XR.Cardboard directly.");
        }

        // 7 & 8. Physical input suppresses Gaze Dwell, resets timer, expires cleanly, while Gaze targeting stays allowed
        [Test]
        public void GazeDwellSuppression_ResetsOnPhysicalInput_ExpiresCleanly_WhileTargetingRemainsAllowed()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var router = CreateRouter();

            router.SetGazeDwellEnabled(true);
            router.SetGazeDwellDuration(2.25f);
            router.SetPhysicalSuppressionDuration(1.75f);

            // Independently configurable durations
            Assert.That(router.GazeDwellDuration, Is.EqualTo(2.25f).Within(0.001f));
            Assert.That(router.PhysicalSuppressionDuration, Is.EqualTo(1.75f).Within(0.001f));

            var suppressionChanges = new List<bool>();
            router.OnGazeDwellSuppressionChanged += suppressed => suppressionChanges.Add(suppressed);

            // Initially allowed
            Assert.That(router.IsGazeTargetingAllowed, Is.True);
            Assert.That(router.IsGazeDwellSuppressed, Is.False);
            Assert.That(router.ShouldAllowGazeDwell, Is.True);

            // Physical input triggers suppression
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(router.IsGazeTargetingAllowed, Is.True, "Gaze targeting must remain allowed while Dwell is suppressed.");
            Assert.That(router.IsGazeDwellSuppressed, Is.True);
            Assert.That(router.ShouldAllowGazeDwell, Is.False);
            Assert.That(router.RemainingDwellSuppressionSeconds, Is.EqualTo(1.75f).Within(0.01f));
            Assert.That(suppressionChanges, Is.EqualTo(new[] { true }));

            // Advance 1.0s (still suppressed), then send another physical input to reset timer back to 1.75s
            AdvanceTime(1.0);
            Assert.That(router.IsGazeDwellSuppressed, Is.True);
            Assert.That(router.RemainingDwellSuppressionSeconds, Is.EqualTo(0.75f).Within(0.01f));

            PressAndRelease(gamepad.dpad.right);
            Assert.That(router.RemainingDwellSuppressionSeconds, Is.EqualTo(1.75f).Within(0.01f));
            Assert.That(router.IsGazeTargetingAllowed, Is.True);

            // Advance 1.8s -> suppression expires cleanly
            AdvanceTime(1.8);
            Assert.That(router.IsGazeDwellSuppressed, Is.False);
            Assert.That(router.ShouldAllowGazeDwell, Is.True);
            Assert.That(router.RemainingDwellSuppressionSeconds, Is.EqualTo(0f));
            Assert.That(suppressionChanges, Is.EqualTo(new[] { true, false }));

            // Disabling Gaze Dwell setting keeps targeting allowed while disabling automatic Dwell
            router.SetGazeDwellEnabled(false);
            Assert.That(router.IsGazeTargetingAllowed, Is.True);
            Assert.That(router.ShouldAllowGazeDwell, Is.False);
        }

        // 9. Device connect/disconnect safety without switching context
        [Test]
        public void DeviceConnectAndDisconnect_UpdatesStateSafely_WithoutChangingContext()
        {
            // InputTestFixture starts with zero devices attached.
            var router = CreateRouter();
            router.SetContext(OrbitalInputContext.Gameplay);
            AdvanceTime(0.05);

            Assert.That(router.IsGamepadConnected, Is.False);
            Assert.That(router.IsKeyboardConnected, Is.False);
            Assert.That(router.ActivePhysicalDevice, Is.EqualTo(PhysicalInputDeviceType.None));

            int connectedChangedCount = 0;
            var activeDeviceHistory = new List<PhysicalInputDeviceType>();
            router.OnConnectedDevicesChanged += () => connectedChangedCount++;
            router.OnActivePhysicalDeviceChanged += d => activeDeviceHistory.Add(d);

            // Connect gamepad
            var gamepad = InputSystem.AddDevice<Gamepad>();
            Assert.That(router.IsGamepadConnected, Is.True);
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay), "Connecting device must not switch context.");
            Assert.That(connectedChangedCount, Is.GreaterThanOrEqualTo(1));

            // Use gamepad -> becomes active physical device
            PressAndRelease(gamepad.buttonSouth);
            Assert.That(router.ActivePhysicalDevice, Is.EqualTo(PhysicalInputDeviceType.Gamepad));

            // Disconnect gamepad -> active device falls back cleanly to None, context stays Gameplay
            InputSystem.RemoveDevice(gamepad);
            Assert.That(router.IsGamepadConnected, Is.False);
            Assert.That(router.ActivePhysicalDevice, Is.EqualTo(PhysicalInputDeviceType.None));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay), "Disconnecting device must not switch context.");

            // Connect & use keyboard, then disconnect
            var keyboard = InputSystem.AddDevice<Keyboard>();
            Assert.That(router.IsKeyboardConnected, Is.True);
            PressAndRelease(keyboard.spaceKey);
            Assert.That(router.ActivePhysicalDevice, Is.EqualTo(PhysicalInputDeviceType.Keyboard));

            InputSystem.RemoveDevice(keyboard);
            Assert.That(router.IsKeyboardConnected, Is.False);
            Assert.That(router.ActivePhysicalDevice, Is.EqualTo(PhysicalInputDeviceType.None));
            Assert.That(router.CurrentContext, Is.EqualTo(OrbitalInputContext.Gameplay));
            Assert.That(activeDeviceHistory, Is.EqualTo(new[]
            {
                PhysicalInputDeviceType.Gamepad,
                PhysicalInputDeviceType.None,
                PhysicalInputDeviceType.Keyboard,
                PhysicalInputDeviceType.None
            }));
        }

        // 10. Repeated Enable/Disable does not duplicate subscriptions + duplicate router guard
        [Test]
        public void EnableDisableCycles_DoNotDuplicateSubscriptions_AndDuplicateActiveRouterIsBlocked()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var router = CreateRouter();

            int submitCount = 0;
            router.OnUISubmit += () => submitCount++;

            // Repeated disable/enable cycles
            for (int i = 0; i < 3; i++)
            {
                router.enabled = false;
                router.InvokeOnDisableForEditModeTests();
                router.enabled = true;
                router.InvokeOnEnableForEditModeTests();
            }

            PressAndRelease(gamepad.buttonSouth);
            Assert.That(submitCount, Is.EqualTo(1), "Repeated Enable/Disable cycles must never duplicate subscriptions.");

            // Duplicate active router must log an error and disable itself without breaking primary router.
            var duplicateGo = new GameObject("Duplicate_OrbitalInputRouter");
            duplicateGo.SetActive(false);
            _createdObjects.Add(duplicateGo);
            var duplicateRouter = duplicateGo.AddComponent<OrbitalInputRouter>();
            _createdRouters.Add(duplicateRouter);
            duplicateRouter.Initialize(_gameControlsAsset, () => _mockTime);

            LogAssert.Expect(LogType.Error,
                "[OrbitalInputRouter] Duplicate active router detected on 'Duplicate_OrbitalInputRouter'. Only one active OrbitalInputRouter is allowed (existing: 'Test_OrbitalInputRouter'). Disabling duplicate.");
            duplicateGo.SetActive(true);
            duplicateRouter.InvokeAwakeForEditModeTests();
            duplicateRouter.InvokeOnEnableForEditModeTests();

            Assert.That(duplicateRouter.enabled, Is.False);
            Assert.That(OrbitalInputRouter.ActiveInstance, Is.EqualTo(router));

            PressAndRelease(gamepad.buttonSouth);
            Assert.That(submitCount, Is.EqualTo(2), "Primary router must continue working after duplicate is disabled.");
        }

        // 11. Existing VRProject scripts remain compiled and intact
        [Test]
        public void ExistingVRProjectScripts_RemainCompiledAndResolvable()
        {
            Assert.That(EditorUtility.scriptCompilationFailed, Is.False);

            string[] requiredLegacyTypes =
            {
                "VRProject.VRModeManager",
                "VRProject.StandardPlayerController",
                "VRProject.GazeInteractor",
                "VRProject.EditorHeadSimulator",
                "VRProject.IGazeInteractable",
                "VRProject.GazeInteractableObject"
            };

            var loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (string typeName in requiredLegacyTypes)
            {
                Type found = loadedAssemblies.Select(a => a.GetType(typeName)).FirstOrDefault(t => t != null);
                Assert.That(found, Is.Not.Null, $"Expected existing script type '{typeName}' to remain compiled.");
            }
        }
    }
}
