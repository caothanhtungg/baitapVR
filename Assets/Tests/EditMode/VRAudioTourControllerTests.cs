using System.Collections.Generic;
using NUnit.Framework;
using ORBITAL.Gaze;
using ORBITAL.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ORBITAL.Tests.EditMode
{
    [TestFixture]
    public sealed class VRAudioTourControllerTests
    {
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
        public void LoadPlanetNarration_IdleAndAutoPlay_SetsExactLabelsIconsColorsAndProgress()
        {
            var rig = BuildAudioRig();
            var track = SubtitleTrackData.FromLines(new[] { "Sao Thủy gần Mặt Trời nhất.", "Nhiệt độ ngày đêm chênh lệch lớn." }, 4.0f);

            // 1. autoPlay = false -> Idle state
            rig.controller.LoadPlanetNarration(null, track, autoPlay: false);
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Idle));
            Assert.That(rig.label.text, Is.EqualTo(VRAudioTourController.IdleLabel));
            Assert.That(rig.icon.sprite, Is.SameAs(rig.playSprite));
            Assert.That(rig.progressFill.fillAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.statusPill.alpha, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.bg.color.r, Is.EqualTo(15f / 255f).Within(0.02f));

            // 2. autoPlay = true -> Playing state
            rig.controller.LoadPlanetNarration(null, track, autoPlay: true);
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Playing));
            Assert.That(rig.label.text, Is.EqualTo(VRAudioTourController.PlayingLabel));
            Assert.That(rig.icon.sprite, Is.SameAs(rig.pauseSprite));
            Assert.That(rig.bg.color.g, Is.GreaterThan(0.75f));

            // Advance 0.30s so statusPill & subtitleCanvasGroup finish fading in (0.25s)
            for (int i = 0; i < 15; i++)
            {
                rig.controller.Tick(0.02f);
            }
            Assert.That(rig.statusPill.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.subtitleGroup.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.statusText.text, Does.StartWith("ĐANG PHÁT • "));
            Assert.That(rig.statusText.text, Does.EndWith("/ 00:08"));
        }

        [Test]
        public void TogglePlayPause_TransitionsPlayingPausedPlaying_AndFadesStatusAndSubtitles()
        {
            var rig = BuildAudioRig();
            var track = SubtitleTrackData.FromLines(new[] { "Câu phụ đề một.", "Câu phụ đề hai." }, 5.0f);
            rig.controller.LoadPlanetNarration(null, track, autoPlay: true);

            for (int i = 0; i < 40; i++)
            {
                rig.controller.Tick(0.05f);
            }
            Assert.That(rig.controller.IsPlaying, Is.True);
            Assert.That(rig.statusPill.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.subtitleGroup.alpha, Is.EqualTo(1f).Within(0.01f));
            float progressAtPause = rig.progressFill.fillAmount;
            Assert.That(progressAtPause, Is.GreaterThan(0.15f));

            // Pause via Gaze button
            rig.gazeBtn.OnGazeActivate();
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Paused));
            Assert.That(rig.label.text, Is.EqualTo(VRAudioTourController.IdleLabel));
            Assert.That(rig.icon.sprite, Is.SameAs(rig.playSprite));

            for (int i = 0; i < 20; i++)
            {
                rig.controller.Tick(0.02f);
            }
            Assert.That(rig.statusPill.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(rig.subtitleGroup.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(rig.progressFill.fillAmount, Is.EqualTo(progressAtPause).Within(0.005f), "Progress must pause in place.");

            // Resume via Gaze button
            rig.gazeBtn.OnGazeActivate();
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Playing));
            Assert.That(rig.label.text, Is.EqualTo(VRAudioTourController.PlayingLabel));
            Assert.That(rig.icon.sprite, Is.SameAs(rig.pauseSprite));

            for (int i = 0; i < 15; i++)
            {
                rig.controller.Tick(0.02f);
            }
            Assert.That(rig.statusPill.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.subtitleGroup.alpha, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.progressFill.fillAmount, Is.GreaterThan(progressAtPause));
        }

        [Test]
        public void NaturalCompletion_ResetsToIdle_AndFiresOnNarrationEnded()
        {
            var rig = BuildAudioRig();
            var track = SubtitleTrackData.FromLines(new[] { "Đoạn thuyết minh ngắn." }, 2.0f);
            int endedCount = 0;
            rig.controller.OnNarrationEnded += () => endedCount++;

            rig.controller.LoadPlanetNarration(null, track, autoPlay: true);
            for (int i = 0; i < 60; i++)
            {
                rig.controller.Tick(0.05f); // 3.0s total -> finishes at 2.0s and fades out over remaining 1.0s
            }

            Assert.That(endedCount, Is.EqualTo(1));
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Idle));
            Assert.That(rig.label.text, Is.EqualTo(VRAudioTourController.IdleLabel));
            Assert.That(rig.icon.sprite, Is.SameAs(rig.playSprite));
            Assert.That(rig.progressFill.fillAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.statusPill.alpha, Is.EqualTo(0f).Within(0.01f));
            Assert.That(rig.subtitleGroup.alpha, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void SwitchingPlanets_LoadPlanetNarration_StopsPreviousResetsProgressAndUpdatesSubtitles()
        {
            var rig = BuildAudioRig();
            var earthTrack = SubtitleTrackData.FromLines(new[] { "Trái Đất xanh." }, 4.0f);
            var marsTrack = SubtitleTrackData.FromLines(new[] { "Sao Hỏa hành tinh đỏ." }, 6.0f);

            rig.controller.LoadPlanetNarration(null, earthTrack, autoPlay: true);
            for (int i = 0; i < 40; i++)
            {
                rig.controller.Tick(0.05f);
            }
            Assert.That(rig.progressFill.fillAmount, Is.GreaterThan(0.4f));

            rig.controller.LoadPlanetNarration(null, marsTrack, autoPlay: false);
            Assert.That(rig.controller.State, Is.EqualTo(AudioTourPlaybackState.Idle));
            Assert.That(rig.progressFill.fillAmount, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.subtitleText.text, Does.Contain("Sao Hỏa hành tinh đỏ"));
            Assert.That(rig.statusPill.alpha, Is.EqualTo(0f).Within(0.001f));
        }

        private (
            VRAudioTourController controller,
            OrbitalGazeActionButton gazeBtn,
            Image bg,
            TMP_Text label,
            Image icon,
            Sprite playSprite,
            Sprite pauseSprite,
            Image progressFill,
            CanvasGroup statusPill,
            TMP_Text statusText,
            CanvasGroup subtitleGroup,
            TMP_Text subtitleText) BuildAudioRig()
        {
            GameObject rootGo = CreateTracked("AudioTourRoot");
            AudioSource source = rootGo.AddComponent<AudioSource>();
            source.playOnAwake = false;

            GameObject btnGo = CreateTracked("PlayPauseBtn");
            btnGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            btnGo.AddComponent<BoxCollider>();
            Image bg = btnGo.AddComponent<Image>();
            Outline outline = btnGo.AddComponent<Outline>();
            Button pointerBtn = btnGo.AddComponent<Button>();

            GameObject lblGo = CreateTracked("Label");
            lblGo.AddComponent<RectTransform>().SetParent(btnGo.transform, false);
            TMP_Text lbl = lblGo.AddComponent<TextMeshProUGUI>();

            OrbitalGazeActionButton gazeBtn = btnGo.AddComponent<OrbitalGazeActionButton>();
            gazeBtn.ConfigureVisuals(bg, pointerBtn, lbl,
                idle: new Color(15f / 255f, 23f / 255f, 42f / 255f, 0.75f),
                hover: new Color(56f / 255f, 189f / 255f, 248f / 255f, 1f),
                selected: new Color(34f / 255f, 211f / 255f, 238f / 255f, 0.96f));

            GameObject iconGo = CreateTracked("Icon");
            iconGo.AddComponent<RectTransform>().SetParent(btnGo.transform, false);
            Image icon = iconGo.AddComponent<Image>();

            Texture2D tex = new Texture2D(4, 4);
            _createdAssets.Add(tex);
            Sprite playSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            Sprite pauseSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            _createdAssets.Add(playSprite);
            _createdAssets.Add(pauseSprite);

            var eqBars = new RectTransform[3];
            for (int i = 0; i < eqBars.Length; i++)
            {
                GameObject b = CreateTracked("Bar_" + i);
                eqBars[i] = b.AddComponent<RectTransform>();
                eqBars[i].SetParent(btnGo.transform, false);
                b.AddComponent<Image>();
            }

            GameObject progGo = CreateTracked("ProgressFill");
            progGo.AddComponent<RectTransform>().SetParent(btnGo.transform, false);
            Image progFill = progGo.AddComponent<Image>();

            GameObject statusGo = CreateTracked("StatusPill");
            statusGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            CanvasGroup statusPill = statusGo.AddComponent<CanvasGroup>();
            TMP_Text statusText = statusGo.AddComponent<TextMeshProUGUI>();

            GameObject subGo = CreateTracked("SubtitlePill");
            subGo.AddComponent<RectTransform>().SetParent(rootGo.transform, false);
            CanvasGroup subGroup = subGo.AddComponent<CanvasGroup>();
            TMP_Text subText = subGo.AddComponent<TextMeshProUGUI>();

            VRAudioTourController ctrl = rootGo.AddComponent<VRAudioTourController>();
            ctrl.Configure(
                source, gazeBtn, pointerBtn, bg, outline, lbl, icon,
                playSprite, pauseSprite, eqBars, progFill,
                statusPill, statusText, subGroup, subText);
            ctrl.InvokeAwakeForEditModeTests();
            ctrl.InvokeOnEnableForEditModeTests();

            return (ctrl, gazeBtn, bg, lbl, icon, playSprite, pauseSprite, progFill, statusPill, statusText, subGroup, subText);
        }

        private GameObject CreateTracked(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }
    }
}
