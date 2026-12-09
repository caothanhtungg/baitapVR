using System;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.Input;

namespace ORBITAL.Tests.EditMode
{
    /// <summary>
    /// Pure C# EditMode unit tests for <see cref="OrbitalDwellController"/>.
    /// Zero Unity scene, MonoBehaviour, EventSystem, or InputSystem dependencies.
    /// </summary>
    public sealed class OrbitalDwellControllerTests
    {
        private static OrbitalDwellController CreateController(
            OrbitalInputContext context = OrbitalInputContext.UI,
            OrbitalDwellConfig? config = null)
        {
            var controller = config.HasValue
                ? new OrbitalDwellController(config.Value)
                : new OrbitalDwellController();
            controller.SetContext(context);
            return controller;
        }

        // 1. Default dwell duration is 1.75 seconds
        [Test]
        public void DefaultDwellDuration_Is1Point75Seconds()
        {
            var controller = new OrbitalDwellController();
            Assert.That(controller.DwellDurationSeconds, Is.EqualTo(1.75f).Within(0.0001f));
            Assert.That(OrbitalDwellConfig.DefaultDwellDurationSeconds, Is.EqualTo(1.75f).Within(0.0001f));
            Assert.That(controller.VRContextPolicy, Is.EqualTo(OrbitalVRDwellPolicy.None));
        }

        // 2. Invalid duration is rejected
        [TestCase(0f)]
        [TestCase(-0.1f)]
        [TestCase(-10f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidDwellDuration_IsRejectedByConfigAndSetter(float invalidDuration)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new OrbitalDwellConfig(invalidDuration));

            var controller = new OrbitalDwellController();
            Assert.Throws<ArgumentOutOfRangeException>(() => controller.SetDwellDuration(invalidDuration));
        }

        [TestCase(-0.01f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidDisengagementDuration_IsRejected(float invalidDisengagement)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new OrbitalDwellConfig(1.75f, invalidDisengagement));
        }

        [Test]
        public void DefaultStructConfig_WithZeroDuration_IsRejectedByConstructor()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new OrbitalDwellController(default(OrbitalDwellConfig)));
        }

        // 3. Progress increases correctly
        [Test]
        public void Progress_IncreasesProportionallyWithElapsedTime()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(101, OrbitalGazeTargetCategory.UIButton);

            var r1 = controller.Update(0.35f);
            Assert.That(r1.Activated, Is.False);
            Assert.That(r1.Progress, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(controller.NormalizedProgress, Is.EqualTo(0.2f).Within(0.0001f));

            var r2 = controller.Update(0.70f);
            Assert.That(r2.Activated, Is.False);
            Assert.That(r2.Progress, Is.EqualTo(0.6f).Within(0.0001f));
        }

        // 4. Progress is clamped between 0 and 1
        [Test]
        public void Progress_IsClampedBetweenZeroAndOne()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(101, OrbitalGazeTargetCategory.UIButton);

            // Negative / NaN / Infinity deltaTime never produces negative or NaN progress
            var rNeg = controller.Update(-2.0f);
            Assert.That(rNeg.Progress, Is.EqualTo(0f));
            var rNan = controller.Update(float.NaN);
            Assert.That(rNan.Progress, Is.EqualTo(0f));
            var rInf = controller.Update(float.PositiveInfinity);
            Assert.That(rInf.Progress, Is.EqualTo(0f));

            // Large overshoot deltaTime clamps cleanly to 1.0
            var rOver = controller.Update(10.0f);
            Assert.That(rOver.Activated, Is.True);
            Assert.That(rOver.Progress, Is.EqualTo(1.0f));
            Assert.That(controller.NormalizedProgress, Is.EqualTo(1.0f));
        }

        // 5 & 23. Activation occurs exactly once at threshold; repeated updates do not duplicate activation
        [Test]
        public void Activation_OccursExactlyOnceAtThreshold_AndRepeatedUpdatesDoNotDuplicate()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            var target = new OrbitalGazeTarget(101, OrbitalGazeTargetCategory.UIButton);
            controller.SetTarget(target);

            var rBefore = controller.Update(1.74f);
            Assert.That(rBefore.Activated, Is.False);

            var rExact = controller.Update(0.01f);
            Assert.That(rExact.Activated, Is.True);
            Assert.That(rExact.ActivatedTarget, Is.EqualTo(target));
            Assert.That(rExact.Progress, Is.EqualTo(1.0f));

            // Repeated updates on same target must never activate again
            for (int i = 0; i < 5; i++)
            {
                var rRepeat = controller.Update(1.0f);
                Assert.That(rRepeat.Activated, Is.False);
                Assert.That(rRepeat.IsLatched, Is.True);
                Assert.That(rRepeat.Progress, Is.EqualTo(0f));
            }
        }

        // 6. Changing target resets progress
        [Test]
        public void ChangingTarget_ResetsProgress()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(101, OrbitalGazeTargetCategory.UIButton);
            controller.Update(1.0f);
            Assert.That(controller.NormalizedProgress, Is.GreaterThan(0.5f));

            controller.SetTarget(102, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));
            Assert.That(controller.ElapsedSeconds, Is.EqualTo(0f));
        }

        // 7. Leaving a target resets progress
        [Test]
        public void LeavingTarget_ResetsProgress()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(101, OrbitalGazeTargetCategory.UIButton);
            controller.Update(1.2f);
            Assert.That(controller.NormalizedProgress, Is.GreaterThan(0.6f));

            controller.SetTarget(OrbitalGazeTarget.None);
            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));
            Assert.That(controller.ElapsedSeconds, Is.EqualTo(0f));
            Assert.That(controller.CurrentTarget.IsValid, Is.False);
        }

        // 8. UI context allows UIButton
        [Test]
        public void UIContext_AllowsUIButton()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            Assert.That(controller.IsCurrentTargetEligible, Is.True);
            var r = controller.Update(1.75f);
            Assert.That(r.Activated, Is.True);
            Assert.That(r.ActivatedTarget.TargetId, Is.EqualTo(201));
        }

        // 9. UI context blocks Gameplay3D
        [Test]
        public void UIContext_BlocksGameplay3D()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(301, OrbitalGazeTargetCategory.Gameplay3D);

            Assert.That(controller.IsCurrentTargetEligible, Is.False);
            var r = controller.Update(5.0f);
            Assert.That(r.Activated, Is.False);
            Assert.That(r.Progress, Is.EqualTo(0f));
        }

        // 10. Gameplay context allows Gameplay3D
        [Test]
        public void GameplayContext_AllowsGameplay3D()
        {
            var controller = CreateController(OrbitalInputContext.Gameplay);
            controller.SetTarget(301, OrbitalGazeTargetCategory.Gameplay3D);

            Assert.That(controller.IsCurrentTargetEligible, Is.True);
            var r = controller.Update(1.75f);
            Assert.That(r.Activated, Is.True);
            Assert.That(r.ActivatedTarget.TargetId, Is.EqualTo(301));
        }

        // 11. Gameplay context blocks UIButton
        [Test]
        public void GameplayContext_BlocksUIButton()
        {
            var controller = CreateController(OrbitalInputContext.Gameplay);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            Assert.That(controller.IsCurrentTargetEligible, Is.False);
            var r = controller.Update(5.0f);
            Assert.That(r.Activated, Is.False);
            Assert.That(r.Progress, Is.EqualTo(0f));
        }

        // 12. None context blocks all activation
        [Test]
        public void NoneContext_BlocksAllActivation()
        {
            var controller = CreateController(OrbitalInputContext.None);

            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.Update(5.0f).Activated, Is.False);

            controller.SetTarget(301, OrbitalGazeTargetCategory.Gameplay3D);
            Assert.That(controller.Update(5.0f).Activated, Is.False);
        }

        // 13. VR context blocks activation by default (and respects explicit opt-in policy)
        [Test]
        public void VRContext_BlocksAllActivationByDefault_AndRespectsExplicitPolicy()
        {
            var controller = CreateController(OrbitalInputContext.VR);

            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.IsCurrentTargetEligible, Is.False);
            Assert.That(controller.Update(5.0f).Activated, Is.False);

            controller.SetTarget(301, OrbitalGazeTargetCategory.Gameplay3D);
            Assert.That(controller.IsCurrentTargetEligible, Is.False);
            Assert.That(controller.Update(5.0f).Activated, Is.False);

            // Explicit opt-in policy allows Gameplay3D while still blocking UIButton
            controller.SetVRContextPolicy(OrbitalVRDwellPolicy.AllowGameplay3D);
            Assert.That(controller.IsCurrentTargetEligible, Is.True);
            Assert.That(controller.Update(1.75f).Activated, Is.True);

            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.IsCurrentTargetEligible, Is.False);
            Assert.That(controller.Update(5.0f).Activated, Is.False);
        }

        // 14, 15, 16. Suppression resets partial progress, blocks completion, and ending suppression does not instantly complete dwell
        [Test]
        public void Suppression_ResetsPartialProgress_BlocksCompletion_AndDoesNotInstantlyCompleteOnEnd()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            // Accumulate partial dwell (1.5s of 1.75s)
            var rPartial = controller.Update(1.5f);
            Assert.That(rPartial.Progress, Is.GreaterThan(0.8f));

            // Suppression starts -> partial progress resets immediately, target remains detected
            controller.SetSuppressed(true);
            Assert.That(controller.CurrentTarget.TargetId, Is.EqualTo(201),
                "Target detection must remain independent of suppression.");
            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));

            // Dwell cannot complete while suppressed
            var rSuppressed = controller.Update(5.0f);
            Assert.That(rSuppressed.Activated, Is.False);
            Assert.That(rSuppressed.IsSuppressed, Is.True);
            Assert.That(rSuppressed.Progress, Is.EqualTo(0f));

            // Ending suppression must NOT immediately complete dwell from previous 1.5s
            controller.SetSuppressed(false);
            var rAfterEnd = controller.Update(0.5f);
            Assert.That(rAfterEnd.Activated, Is.False);
            Assert.That(rAfterEnd.Progress, Is.EqualTo(0.5f / 1.75f).Within(0.0001f));

            // Full fresh duration is required to activate
            var rFull = controller.Update(1.25f);
            Assert.That(rFull.Activated, Is.True);
        }

        // 17 & 20. Gaze activation latches target; same target cannot immediately reactivate
        [Test]
        public void GazeActivation_LatchesTarget_PreventingImmediateReactivation()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            Assert.That(controller.Update(1.75f).Activated, Is.True);
            Assert.That(controller.IsCurrentTargetLatched, Is.True);

            // Brief flicker away (< 0.25s disengagement threshold) and return must stay latched
            controller.SetTarget(OrbitalGazeTarget.None);
            controller.Update(0.10f);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            Assert.That(controller.IsCurrentTargetLatched, Is.True);
            Assert.That(controller.Update(3.0f).Activated, Is.False);
        }

        // 18. Physical Submit latches target and suppression expiry does not release latch
        [Test]
        public void PhysicalSubmit_LatchesTarget_AndEndingSuppressionDoesNotReleaseLatch()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);

            controller.Update(1.4f);
            controller.SetSuppressed(true);
            controller.NotifyPhysicalUISubmit();

            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));
            Assert.That(controller.IsCurrentTargetLatched, Is.True);

            // Suppression expires while gaze never left the button -> latch must remain held
            controller.SetSuppressed(false);
            Assert.That(controller.IsCurrentTargetLatched, Is.True);
            Assert.That(controller.Update(5.0f).Activated, Is.False,
                "Ending physical suppression must not release the re-entry latch on the same target.");
        }

        // 19. Physical Gameplay Interact latches target
        [Test]
        public void PhysicalGameplayInteract_LatchesTarget_AndPreventsDuplicateDwell()
        {
            var controller = CreateController(OrbitalInputContext.Gameplay);
            controller.SetTarget(301, OrbitalGazeTargetCategory.Gameplay3D);

            controller.Update(1.2f);
            controller.SetSuppressed(true);
            controller.NotifyPhysicalGameplayInteract();

            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));
            Assert.That(controller.IsCurrentTargetLatched, Is.True);

            controller.SetSuppressed(false);
            Assert.That(controller.Update(5.0f).Activated, Is.False);
        }

        // 21. Looking away for configured disengagement duration allows intentional re-entry
        [Test]
        public void LookingAwayForConfiguredDisengagementDuration_ReleasesLatchAndAllowsReentry()
        {
            var config = new OrbitalDwellConfig(
                dwellDurationSeconds: 1.75f,
                latchDisengagementSeconds: 0.30f);
            var controller = CreateController(OrbitalInputContext.UI, config);

            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.Update(1.75f).Activated, Is.True);
            Assert.That(controller.IsCurrentTargetLatched, Is.True);

            // Look away for 0.15s (< 0.30s): still latched
            controller.SetTarget(OrbitalGazeTarget.None);
            controller.Update(0.15f);
            Assert.That(controller.HasActiveLatch, Is.True);

            // Look away another 0.15s (total 0.30s): latch released
            controller.Update(0.15f);
            Assert.That(controller.HasActiveLatch, Is.False);

            // Returning to same target now starts a clean intentional dwell cycle
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.IsCurrentTargetLatched, Is.False);
            Assert.That(controller.Update(1.0f).Activated, Is.False);
            Assert.That(controller.Update(0.75f).Activated, Is.True);
        }

        // 22. Different targets can be activated independently (and moving to another target releases prior latch)
        [Test]
        public void DifferentTargets_CanBeActivatedIndependently_AndReleasePriorLatch()
        {
            var controller = CreateController(OrbitalInputContext.UI);

            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.Update(1.75f).Activated, Is.True);

            // Move directly to target 202 -> immediately eligible and activates cleanly
            controller.SetTarget(202, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.IsCurrentTargetLatched, Is.False);
            var r2 = controller.Update(1.75f);
            Assert.That(r2.Activated, Is.True);
            Assert.That(r2.ActivatedTarget.TargetId, Is.EqualTo(202));

            // Return to 201 -> prior latch was released when switching to 202, so 201 can activate again intentionally
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.IsCurrentTargetLatched, Is.False);
            Assert.That(controller.Update(1.75f).Activated, Is.True);
        }

        // 24. Reset clears internal state safely
        [Test]
        public void Reset_ClearsTransientStateSafely()
        {
            var controller = CreateController(OrbitalInputContext.UI);
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            controller.Update(1.75f); // activates & latches
            controller.SetSuppressed(true);

            controller.Reset();

            Assert.That(controller.CurrentTarget.IsValid, Is.False);
            Assert.That(controller.ElapsedSeconds, Is.EqualTo(0f));
            Assert.That(controller.NormalizedProgress, Is.EqualTo(0f));
            Assert.That(controller.IsSuppressed, Is.False);
            Assert.That(controller.HasActiveLatch, Is.False);
            Assert.That(controller.IsCurrentTargetLatched, Is.False);
            Assert.That(controller.DwellDurationSeconds, Is.EqualTo(1.75f));

            // Ready for fresh dwell after reset
            controller.SetTarget(201, OrbitalGazeTargetCategory.UIButton);
            Assert.That(controller.Update(1.75f).Activated, Is.True);
        }
    }
}
