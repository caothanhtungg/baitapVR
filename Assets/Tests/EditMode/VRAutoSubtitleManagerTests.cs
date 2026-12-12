using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRAutoSubtitleManagerTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<ScriptableObject> _createdAssets = new List<ScriptableObject>();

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
        public void NonBlockingGazeSetup_DisablesRaycastsAndInteractable()
        {
            var rig = BuildSubtitleRig();

            Assert.That(rig.canvasGroup.blocksRaycasts, Is.False);
            Assert.That(rig.canvasGroup.interactable, Is.False);
            Assert.That(rig.progressBar.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));

            rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 0.5f, deltaTime: 0.05f);
            Assert.That(rig.canvasGroup.blocksRaycasts, Is.False);
            Assert.That(rig.canvasGroup.interactable, Is.False);
        }

        [Test]
        public void ActiveLine_SyncsText_UpdatesLineProgressBar_PulsesSpeaker_AndFadesIn025s()
        {
            var rig = BuildSubtitleRig();
            var track = SubtitleTrackData.FromSubtitleLines(new[]
            {
                new SubtitleLine { startTime = 0f, endTime = 4f, text = "Hệ vành đai Sao Thổ gồm hàng tỷ mảnh băng và đá." },
                new SubtitleLine { startTime = 4f, endTime = 8f, text = "Vệ tinh lớn nhất Titan có bầu khí quyển dày đặc." }
            });
            rig.manager.LoadTrack(track, resetFadeImmediate: true);

            // Advance 0.125s -> ~50% of 0.25s fade-in, at t = 2.0s (50% of line 0)
            for (int i = 0; i < 5; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 2.0f, deltaTime: 0.025f);
            }

            Assert.That(rig.manager.IsSpeaking, Is.True);
            Assert.That(rig.text.text, Is.EqualTo("Phụ đề: Hệ vành đai Sao Thổ gồm hàng tỷ mảnh băng và đá."));
            Assert.That(rig.progressBar.fillAmount, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(0.5f).Within(0.05f));
            Assert.That(rig.speakerIcon.localScale.x, Is.GreaterThanOrEqualTo(1.0f));

            // Finish fade-in and advance into cue 2 (t = 5.0s -> 25% of [4,8])
            for (int i = 0; i < 10; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 5.0f, deltaTime: 0.025f);
            }

            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.text.text, Does.Contain("Vệ tinh lớn nhất Titan"));
            Assert.That(rig.progressBar.fillAmount, Is.EqualTo(0.25f).Within(0.01f));
        }

        [Test]
        public void SilenceGapOver08s_FadesOutOver030s_WhileShortGapStaysVisible()
        {
            var rig = BuildSubtitleRig();
            var track = SubtitleTrackData.FromSubtitleLines(new[]
            {
                new SubtitleLine { startTime = 0f, endTime = 3f, text = "Câu đầu tiên." },
                new SubtitleLine { startTime = 3.5f, endTime = 6f, text = "Câu sau khoảng lặng ngắn 0.5 giây." },
                new SubtitleLine { startTime = 7.4f, endTime = 10f, text = "Câu sau khoảng lặng dài 1.4 giây." }
            });
            rig.manager.LoadTrack(track, resetFadeImmediate: true);

            // Reach alpha 1.0 during line 0
            for (int i = 0; i < 15; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 1.5f, deltaTime: 0.025f);
            }
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));

            // Short gap (3.25s in [3.0, 3.5] = 0.5s <= 0.8s) -> stays visible
            rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 3.25f, deltaTime: 0.1f);
            Assert.That(rig.manager.IsSpeaking, Is.False);
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));

            // Long gap (6.5s in [6.0, 7.4] = 1.4s > 0.8s) -> fades smoothly out over 0.30s
            for (int i = 0; i < 14; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 6.5f, deltaTime: 0.025f);
            }
            Assert.That(rig.manager.IsSpeaking, Is.False);
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void PauseAndCompletion_FadeOutToZero_AndJsonAndAssetTracksLoadCleanly()
        {
            var rig = BuildSubtitleRig();
            const string json =
                "{ \"lines\": [ " +
                "{\"startTime\": 0.0, \"endTime\": 2.0, \"text\": \"Khởi hành tới Sao Thổ.\"}, " +
                "{\"startTime\": 2.0, \"endTime\": 4.5, \"text\": \"Vành đai đá và băng rực sáng.\"}" +
                " ] }";

            rig.manager.LoadTrackFromJson(json, resetFadeImmediate: true);
            Assert.That(rig.manager.CurrentTrack, Is.Not.Null);
            Assert.That(rig.manager.CurrentTrack.CueCount, Is.EqualTo(2));

            // Fade in while playing
            for (int i = 0; i < 15; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 2.5f, deltaTime: 0.025f);
            }
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.text.text, Does.Contain("Vành đai đá và băng"));

            // Pause -> smooth fade out over 0.30s
            for (int i = 0; i < 14; i++)
            {
                rig.manager.TickWithExternalPlaybackForTests(isPlaying: false, currentTime: 2.5f, deltaTime: 0.025f);
            }
            Assert.That(rig.manager.IsSpeaking, Is.False);
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(0f).Within(0.01f));

            // Also verify SubtitleTrackAsset ScriptableObject loading
            SubtitleTrackAsset asset = ScriptableObject.CreateInstance<SubtitleTrackAsset>();
            _createdAssets.Add(asset);
            asset.SetTrack(rig.manager.CurrentTrack);
            rig.manager.LoadTrack(asset, resetFadeImmediate: true);
            rig.manager.TickWithExternalPlaybackForTests(isPlaying: true, currentTime: 0.5f, deltaTime: 0.3f);
            Assert.That(rig.text.text, Does.Contain("Khởi hành tới Sao Thổ"));
            Assert.That(rig.canvasGroup.alpha, Is.EqualTo(1f).Within(0.01f));
        }

        private (
            VRAutoSubtitleManager manager,
            CanvasGroup canvasGroup,
            TMP_Text text,
            RectTransform speakerIcon,
            Image progressBar) BuildSubtitleRig()
        {
            GameObject rootGo = CreateTracked("SubtitleBarRoot");
            rootGo.AddComponent<RectTransform>();
            CanvasGroup cg = rootGo.AddComponent<CanvasGroup>();

            GameObject textGo = CreateTracked("SubtitleLine");
            textGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            TMP_Text tmp = textGo.AddComponent<TextMeshProUGUI>();

            GameObject speakerGo = CreateTracked("SpeakerIcon");
            RectTransform speakerRect = speakerGo.AddComponent<RectTransform>();
            speakerRect.SetParent(rootGo.transform, false);
            speakerRect.localScale = Vector3.one;

            GameObject barGo = CreateTracked("LineProgress");
            barGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            Image barImg = barGo.AddComponent<Image>();

            VRAutoSubtitleManager mgr = rootGo.AddComponent<VRAutoSubtitleManager>();
            mgr.Configure(null, null, cg, tmp, speakerRect, barImg);
            mgr.InvokeAwakeForEditModeTests();
            mgr.InvokeOnEnableForEditModeTests();

            return (mgr, cg, tmp, speakerRect, barImg);
        }

        private GameObject CreateTracked(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
