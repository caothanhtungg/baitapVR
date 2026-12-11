using NUnit.Framework;
using ORBITAL.Integrations.Cardboard;
using ORBITAL.VR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ORBITAL.Tests.EditMode
{
    public sealed class OrbitalCardboardViewportScalerTests
    {
        [Test]
        public void ComputeCenteredViewportRect_65InchPhone_ProducesCentered47Inch16By9Rect()
        {
            RectInt vp = OrbitalCardboardViewportScaler.ComputeCenteredViewportRect(
                2400,
                1080,
                new Rect(0f, 0f, 2400f, 1080f),
                405f);

            Assert.That(vp.width, Is.InRange(1656, 1660));
            Assert.That(vp.height, Is.InRange(930, 934));
            Assert.That(vp.width % 2, Is.EqualTo(0));
            Assert.That(vp.height % 2, Is.EqualTo(0));
            Assert.That(Mathf.Abs((float)vp.width / vp.height - 16f / 9f), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(vp.x - (2400 - vp.width) * 0.5f), Is.LessThanOrEqualTo(1f));
            Assert.That(Mathf.Abs(vp.y - (1080 - vp.height) * 0.5f), Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void ComputeCenteredViewportRect_WithNotchSafeArea_StaysStrictlyInsideSafeArea()
        {
            RectInt vp = OrbitalCardboardViewportScaler.ComputeCenteredViewportRect(
                2400,
                1080,
                new Rect(100f, 0f, 2200f, 1080f),
                405f);

            Assert.That(vp.x, Is.GreaterThanOrEqualTo(100));
            Assert.That(vp.xMax, Is.LessThanOrEqualTo(2300));
            Assert.That(vp.y, Is.GreaterThanOrEqualTo(0));
            Assert.That(vp.yMax, Is.LessThanOrEqualTo(1080));
            Assert.That(Mathf.Abs(vp.x - (100f + (2200f - vp.width) * 0.5f)), Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void ComputeCenteredViewportRect_SmallScreenUnder47Inch_ClampsProportionallyPreserving16By9()
        {
            RectInt vp = OrbitalCardboardViewportScaler.ComputeCenteredViewportRect(
                1280,
                720,
                new Rect(0f, 0f, 1280f, 720f),
                400f);

            Assert.That(vp.width, Is.LessThanOrEqualTo(1280));
            Assert.That(vp.height, Is.LessThanOrEqualTo(720));
            Assert.That(vp.width % 2, Is.EqualTo(0));
            Assert.That(vp.height % 2, Is.EqualTo(0));
            Assert.That(Mathf.Abs((float)vp.width / vp.height - 16f / 9f), Is.LessThan(0.01f));
        }

        [Test]
        public void ComputeCenteredViewportRect_InvalidOrZeroDpi_FallsBackToCentered16By9InsideSafeArea()
        {
            float[] invalidDpis = { 0f, -100f, float.NaN };
            for (int i = 0; i < invalidDpis.Length; i++)
            {
                RectInt vp = OrbitalCardboardViewportScaler.ComputeCenteredViewportRect(
                    2400,
                    1080,
                    new Rect(0f, 0f, 2400f, 1080f),
                    invalidDpis[i]);

                Assert.That(vp.width, Is.EqualTo(1920), $"dpi={invalidDpis[i]}");
                Assert.That(vp.height, Is.EqualTo(1080), $"dpi={invalidDpis[i]}");
                Assert.That(vp.x, Is.EqualTo(240), $"dpi={invalidDpis[i]}");
                Assert.That(vp.y, Is.EqualTo(0), $"dpi={invalidDpis[i]}");
            }
        }

        [Test]
        public void UrpConfigs_PerformanceAndQuality_HaveRenderScale1Point0()
        {
            var perf = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(
                "Assets/Settings/Project Configuration/Performance URP Config.asset");
            var quality = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(
                "Assets/Settings/Project Configuration/Quality URP Config.asset");

            Assert.That(perf, Is.Not.Null);
            Assert.That(quality, Is.Not.Null);

            var perfSo = new SerializedObject(perf);
            var qualitySo = new SerializedObject(quality);

            Assert.That(perfSo.FindProperty("m_RenderScale").floatValue, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(qualitySo.FindProperty("m_RenderScale").floatValue, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void DirectStereo_ComputeOpticalFitAndEyeRects_Match47InchHeadsetGeometry()
        {
            OrbitalDirectStereoVRController.ComputeOpticalFitRatios(
                2400,
                1080,
                405f,
                405f,
                OrbitalDirectStereoVRController.TargetHeadsetWidthMm,
                OrbitalDirectStereoVRController.TargetHeadsetHeightMm,
                out float widthRatio,
                out float heightRatio,
                out float screenWidthMm);

            Assert.That(screenWidthMm, Is.EqualTo(150.52f).Within(0.2f));
            Assert.That(widthRatio, Is.InRange(0.71f, 0.725f));
            Assert.That(heightRatio, Is.InRange(0.94f, 0.96f));

            OrbitalDirectStereoVRController.ComputeOpticalEyeRects(
                widthRatio,
                heightRatio,
                0f,
                OrbitalDirectStereoVRController.CenterDividerWidth,
                out Rect leftRect,
                out Rect rightRect);

            Assert.That(leftRect.width, Is.EqualTo(rightRect.width).Within(0.0001f));
            Assert.That(leftRect.height, Is.EqualTo(rightRect.height).Within(0.0001f));
            Assert.That(leftRect.y, Is.EqualTo(rightRect.y).Within(0.0001f));
            Assert.That(rightRect.x - leftRect.xMax, Is.EqualTo(OrbitalDirectStereoVRController.CenterDividerWidth).Within(0.0001f));

            OrbitalDirectStereoVRController.ComputeOpticalEyeRects(
                widthRatio,
                heightRatio,
                0.04f,
                OrbitalDirectStereoVRController.CenterDividerWidth,
                out Rect shiftedLeft,
                out Rect shiftedRight);

            Assert.That(shiftedLeft.x, Is.GreaterThan(leftRect.x));
            Assert.That(shiftedRight.x, Is.GreaterThan(rightRect.x));
        }

        [Test]
        public void KhongGianVR_MainCamera_HasDirectStereoControllerAttached()
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True);

            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Assert.That(cam.GetComponent<OrbitalDirectStereoVRController>(), Is.Not.Null);
        }

        [Test]
        public void ResolveTargetFrameRate_ClampsToSmooth60To120Hz()
        {
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(0.0), Is.EqualTo(60));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(30.0), Is.EqualTo(60));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(60.0), Is.EqualTo(60));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(90.0), Is.EqualTo(90));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(120.0), Is.EqualTo(120));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(240.0), Is.EqualTo(120));
            Assert.That(OrbitalCardboardViewportScaler.ResolveTargetFrameRate(double.NaN), Is.EqualTo(60));
        }

        [Test]
        public void KhongGianVR_MainCamera_UsesPureHardwareMsaaWithoutSmaa()
        {
            Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/KhongGianVR.unity", OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True);

            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Assert.That(cam.allowMSAA, Is.True);

            Component urpCamData = cam.GetComponent("UniversalAdditionalCameraData");
            Assert.That(urpCamData, Is.Not.Null);

            var so = new SerializedObject(urpCamData);
            Assert.That(so.FindProperty("m_Antialiasing").intValue, Is.EqualTo(0));
            Assert.That(so.FindProperty("m_Dithering").intValue, Is.EqualTo(1));
        }
    }
}
