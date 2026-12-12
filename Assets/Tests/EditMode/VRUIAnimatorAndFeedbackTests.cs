using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRUIAnimatorAndFeedbackTests
    {
        private const string MainVrScenePath = "Assets/Scenes/KhongGianVR.unity";
        private const string PreFlightScenePath = "Assets/Scenes/ManHinhChuanBi.unity";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<Object> _createdAssets = new List<Object>();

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

            for (int i = _createdAssets.Count - 1; i >= 0; i--)
            {
                if (_createdAssets[i] != null)
                {
                    Object.DestroyImmediate(_createdAssets[i]);
                }
            }
            _createdAssets.Clear();
        }

        [Test]
        public void VRUIAnimator_ShowAndHide_AnimateAlphaScaleAndRaycastsCorrectly()
        {
            GameObject panelGo = CreateTracked("AnimatedPanel");
            RectTransform rect = panelGo.AddComponent<RectTransform>();
            VRUIAnimator anim = panelGo.AddComponent<VRUIAnimator>();
            anim.Configure(animOnEnable: false, deactivateWhenHidden: true, showSeconds: 0.20f, hideSeconds: 0.18f);
            anim.InvokeAwakeForEditModeTests();

            Assert.That(anim.ShowDuration, Is.EqualTo(0.20f).Within(0.001f));
            Assert.That(anim.HideDuration, Is.EqualTo(0.18f).Within(0.001f));

            // 1. Easing steps for Show (0 -> 1 alpha, 0.92 -> 1.0 scale)
            anim.ApplyStep(showing: true, normalizedT: 0f);
            Assert.That(anim.CanvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rect.localScale.x, Is.EqualTo(0.92f).Within(0.001f));

            anim.ApplyStep(showing: true, normalizedT: 0.5f);
            Assert.That(anim.CanvasGroup.alpha, Is.GreaterThan(0.5f).And.LessThan(1f));
            Assert.That(rect.localScale.x, Is.GreaterThan(0.95f).And.LessThan(1f));

            anim.ShowPanel();
            Assert.That(anim.IsVisible, Is.True);
            Assert.That(anim.CanvasGroup.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(anim.CanvasGroup.interactable, Is.True);
            Assert.That(anim.CanvasGroup.blocksRaycasts, Is.True);
            Assert.That(rect.localScale.x, Is.EqualTo(1f).Within(0.001f));

            // 2. Easing steps for Hide (1 -> 0 alpha, 1.0 -> 0.92 scale) and immediate raycast lock
            anim.ApplyStep(showing: false, normalizedT: 0.5f);
            Assert.That(anim.CanvasGroup.alpha, Is.GreaterThan(0f).And.LessThan(0.5f));
            Assert.That(rect.localScale.x, Is.GreaterThan(0.92f).And.LessThan(0.98f));

            anim.HidePanel();
            Assert.That(anim.IsVisible, Is.False);
            Assert.That(anim.CanvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(anim.CanvasGroup.interactable, Is.False);
            Assert.That(anim.CanvasGroup.blocksRaycasts, Is.False);
            Assert.That(rect.localScale.x, Is.EqualTo(0.92f).Within(0.001f));
            Assert.That(panelGo.activeSelf, Is.False);
        }

        [Test]
        public void VRInteractiveButtonFX_HoverExitAndClick_AnimateScaleBorderRippleAndAudio()
        {
            var feedback = CreateAudioFeedbackRig(out _);

            GameObject btnGo = CreateTracked("InteractiveButton");
            RectTransform btnRect = btnGo.AddComponent<RectTransform>();
            btnGo.AddComponent<BoxCollider>();
            Image bg = btnGo.AddComponent<Image>();
            Outline outline = btnGo.AddComponent<Outline>();
            outline.effectColor = VRMuseumThemeTokens.CardBorder;
            OrbitalGazeActionButton gazeBtn = btnGo.AddComponent<OrbitalGazeActionButton>();

            GameObject rippleGo = CreateTracked("RippleEffect");
            RectTransform rippleRect = rippleGo.AddComponent<RectTransform>();
            rippleRect.SetParent(btnRect, false);
            Image rippleImg = rippleGo.AddComponent<Image>();

            VRInteractiveButtonFX fx = btnGo.AddComponent<VRInteractiveButtonFX>();
            fx.Configure(btnRect, outline, rippleImg, gazeBtn, null, feedback);
            fx.InvokeAwakeForEditModeTests();
            fx.InvokeOnEnableForEditModeTests();

            // 1. Hover Enter -> 1.05x scale over 0.12s, #38BDF8 border, hover SFX
            gazeBtn.OnGazeEnter();
            for (int i = 0; i < 6; i++)
            {
                fx.Tick(0.025f);
            }
            Assert.That(fx.IsHovered, Is.True);
            Assert.That(fx.CurrentScaleMultiplier, Is.EqualTo(1.05f).Within(0.005f));
            Assert.That(btnRect.localScale.x, Is.EqualTo(1.05f).Within(0.005f));
            Assert.That(fx.CurrentBorderColor.a, Is.EqualTo(1f).Within(0.01f));
            Assert.That(ColorUtility.ToHtmlStringRGB(fx.CurrentBorderColor), Is.EqualTo("38BDF8"));
            Assert.That(feedback.HoverPlayCount, Is.EqualTo(1));

            // 2. Click / Gaze Activate -> punch + radial ripple (0.6 -> 0 alpha over 0.25s) + confirm chime
            gazeBtn.OnGazeActivate();
            Assert.That(feedback.ConfirmPlayCount, Is.EqualTo(1));
            Assert.That(fx.IsRippleActive, Is.True);
            Assert.That(fx.CurrentRippleAlpha, Is.EqualTo(0.6f).Within(0.01f));

            fx.Tick(0.06f);
            Assert.That(fx.CurrentScaleMultiplier, Is.LessThan(1.05f), "Click punch must dip scale cleanly.");
            Assert.That(fx.CurrentRippleAlpha, Is.GreaterThan(0f).And.LessThan(0.6f));
            Assert.That(rippleRect.localScale.x, Is.GreaterThan(0.2f));

            for (int i = 0; i < 10; i++)
            {
                fx.Tick(0.03f);
            }
            Assert.That(fx.IsRippleActive, Is.False);
            Assert.That(fx.CurrentRippleAlpha, Is.EqualTo(0f).Within(0.001f));

            // 3. Hover Exit -> return to 1.0x and restore CardBorder (alpha ~0.25) over 0.12s
            gazeBtn.OnGazeExit();
            for (int i = 0; i < 6; i++)
            {
                fx.Tick(0.025f);
            }
            Assert.That(fx.IsHovered, Is.False);
            Assert.That(btnRect.localScale.x, Is.EqualTo(1f).Within(0.005f));
            Assert.That(fx.CurrentBorderColor.a, Is.EqualTo(0.25f).Within(0.01f));
        }

        [Test]
        public void VRUIAudioFeedback_VolumesAndDebounce_MatchSpecification()
        {
            var feedback = CreateAudioFeedbackRig(out _);

            Assert.That(feedback.HoverVolume, Is.EqualTo(0.35f).Within(0.01f));
            Assert.That(feedback.ConfirmVolume, Is.EqualTo(0.50f).Within(0.01f));

            feedback.PlayHoverTickAtTime(1.00f);
            feedback.PlayHoverTickAtTime(1.02f); // Debounced within 0.06s
            feedback.PlayHoverTickAtTime(1.10f);
            Assert.That(feedback.HoverPlayCount, Is.EqualTo(2));

            feedback.PlayConfirmChime();
            feedback.PlayPanelShow();
            feedback.PlayPanelHide();
            Assert.That(feedback.ConfirmPlayCount, Is.EqualTo(1));
            Assert.That(feedback.PanelShowPlayCount, Is.EqualTo(1));
            Assert.That(feedback.PanelHidePlayCount, Is.EqualTo(1));
        }

        [Test]
        public void Scenes_HaveAudioFeedback_ButtonFX_Animators_AndAmbientDustVFX()
        {
            var vrScene = EditorSceneManager.OpenScene(MainVrScenePath, OpenSceneMode.Single);
            Assert.That(vrScene.IsValid(), Is.True);

            var audioFb = Object.FindFirstObjectByType<VRUIAudioFeedback>(FindObjectsInactive.Include);
            Assert.That(audioFb, Is.Not.Null);
            Assert.That(audioFb.HoverTickClip, Is.Not.Null);
            Assert.That(audioFb.ConfirmChimeClip, Is.Not.Null);

            VRInteractiveButtonFX[] vrButtons = Object.FindObjectsByType<VRInteractiveButtonFX>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(vrButtons.Length, Is.GreaterThanOrEqualTo(20));

            VRUIAnimator[] vrAnimators = Object.FindObjectsByType<VRUIAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(vrAnimators.Length, Is.GreaterThanOrEqualTo(5));

            GameObject dustGo = GameObject.Find("HatBuiAnhSangBaoTang");
            Assert.That(dustGo, Is.Not.Null);
            ParticleSystem ps = dustGo.GetComponent<ParticleSystem>();
            Assert.That(ps, Is.Not.Null);
            Assert.That(ps.main.maxParticles, Is.InRange(20, 30));

            var preScene = EditorSceneManager.OpenScene(PreFlightScenePath, OpenSceneMode.Single);
            Assert.That(preScene.IsValid(), Is.True);

            var preFb = Object.FindFirstObjectByType<VRUIAudioFeedback>(FindObjectsInactive.Include);
            Assert.That(preFb, Is.Not.Null);
            VRInteractiveButtonFX[] preButtons = Object.FindObjectsByType<VRInteractiveButtonFX>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(preButtons.Length, Is.GreaterThanOrEqualTo(6));
            VRUIAnimator[] preAnimators = Object.FindObjectsByType<VRUIAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.That(preAnimators.Length, Is.GreaterThanOrEqualTo(6));
        }

        private VRUIAudioFeedback CreateAudioFeedbackRig(out AudioSource src)
        {
            GameObject go = CreateTracked("AudioFeedbackRig");
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            VRUIAudioFeedback fb = go.AddComponent<VRUIAudioFeedback>();
            AudioClip dummyClip = AudioClip.Create("DummyTick", 64, 1, 22050, false);
            _createdAssets.Add(dummyClip);
            fb.Configure(src, dummyClip, dummyClip, dummyClip, dummyClip, 0.35f, 0.50f, 0.40f);
            fb.InvokeAwakeForEditModeTests();
            return fb;
        }

        private GameObject CreateTracked(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
