using UnityEngine;

namespace ORBITAL.SolarSystem
{
    /// <summary>
    /// Zero-allocation elliptical Keplerian helper shared by both Hub and Space Journey moons.
    /// Places the primary host body at the right focus of the ellipse (c = a * e from center).
    /// </summary>
    public static class OrbitalEllipticalOrbitMath
    {
        public static Vector3 EvaluateLocalOffset(
            float phaseDegrees,
            float semiMajorAxis,
            float eccentricity,
            Quaternion planeRotation)
        {
            float a = Mathf.Max(0.05f, semiMajorAxis);
            float e = Mathf.Clamp(eccentricity, 0f, 0.85f);
            float b = a * Mathf.Sqrt(1f - e * e);
            float c = a * e;
            float rad = phaseDegrees * Mathf.Deg2Rad;

            var planar = new Vector3(a * Mathf.Cos(rad) - c, 0f, b * Mathf.Sin(rad));
            return planeRotation * planar;
        }

        public static float EvaluateKeplerStepDegrees(
            float baseDegPerSec,
            float phaseDegrees,
            float eccentricity,
            float deltaTime)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime))
            {
                return 0f;
            }

            float e = Mathf.Clamp(eccentricity, 0f, 0.85f);
            float rad = phaseDegrees * Mathf.Deg2Rad;
            float relativeRadius = Mathf.Max(0.40f, 1f - e * Mathf.Cos(rad));
            float keplerRate = Mathf.Clamp(1f / relativeRadius, 0.55f, 2.2f);
            return baseDegPerSec * keplerRate * deltaTime;
        }

        public static void PopulateLineRenderer(
            LineRenderer line,
            float semiMajorAxis,
            float eccentricity,
            Quaternion planeRotation,
            int segments = 72)
        {
            if (line == null)
            {
                return;
            }

            int safeSegments = Mathf.Max(16, segments);
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = safeSegments;

            for (int i = 0; i < safeSegments; i++)
            {
                float deg = (i / (float)safeSegments) * 360f;
                line.SetPosition(i, EvaluateLocalOffset(deg, semiMajorAxis, eccentricity, planeRotation));
            }
        }
    }
}
