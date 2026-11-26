// <copyright file="GazeSphereRaycast.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace SAAC.Logigram1.Logic
{
    using System;
    using System.Numerics;

    /// <summary>
    /// Product sphere-raycast math for Alpha/Beta gaze (ported from
    /// <c>GazeOrientationVisualizationObject</c>; Logic must not call viz).
    /// AABB = center ± size/2; radius 0 = pure ray.
    /// </summary>
    public static class GazeSphereRaycast
    {
        /// <summary>
        /// Converts world Euler degrees (pitch X, yaw Y, roll Z) to a unit forward vector
        /// (Unity-style: local +Y through yaw/pitch/roll).
        /// </summary>
        /// <param name="eulerDeg">Euler angles in degrees.</param>
        /// <returns>Unit forward direction.</returns>
        public static Vector3 EulerDegreesToForward(Vector3 eulerDeg)
        {
            const float Deg2Rad = (float)(Math.PI / 180.0);
            Quaternion q = Quaternion.CreateFromYawPitchRoll(
                eulerDeg.Y * Deg2Rad,
                eulerDeg.X * Deg2Rad,
                eulerDeg.Z * Deg2Rad);
            Vector3 f = Vector3.Transform(Vector3.UnitY, q);
            float len = f.Length();
            return len < 1e-8f ? Vector3.UnitY : f / len;
        }

        /// <summary>
        /// Sphere-inflated AABB raycast (story 4.2 lock / Spike42).
        /// </summary>
        /// <param name="origin">Ray origin (store space).</param>
        /// <param name="dir">Unit direction (store space).</param>
        /// <param name="center">AABB center.</param>
        /// <param name="size">AABB size.</param>
        /// <param name="radius">Sphere inflate (0 = pure ray).</param>
        /// <param name="maxDistance">Max distance.</param>
        /// <param name="hitDistance">Hit distance when true.</param>
        /// <returns>True when the ray hits the inflated AABB within maxDistance.</returns>
        public static bool SphereRaycastAabb(
            Vector3 origin,
            Vector3 dir,
            Vector3 center,
            Vector3 size,
            float radius,
            float maxDistance,
            out float hitDistance)
        {
            hitDistance = float.PositiveInfinity;
            Vector3 half = size * 0.5f;
            Vector3 min = center - half - new Vector3(radius, radius, radius);
            Vector3 max = center + half + new Vector3(radius, radius, radius);

            if (origin.X >= min.X && origin.X <= max.X
                && origin.Y >= min.Y && origin.Y <= max.Y
                && origin.Z >= min.Z && origin.Z <= max.Z
                && maxDistance >= 0f)
            {
                hitDistance = 0f;
                return true;
            }

            float tMin = 0f;
            float tMax = maxDistance;
            if (!Slab(origin.X, dir.X, min.X, max.X, ref tMin, ref tMax)
                || !Slab(origin.Y, dir.Y, min.Y, max.Y, ref tMin, ref tMax)
                || !Slab(origin.Z, dir.Z, min.Z, max.Z, ref tMin, ref tMax))
            {
                return false;
            }

            if (tMax < 0f || tMin > maxDistance)
            {
                return false;
            }

            hitDistance = tMin >= 0f ? tMin : tMax;
            return hitDistance >= 0f && hitDistance <= maxDistance;
        }

        private static bool Slab(float o, float d, float min, float max, ref float tMin, ref float tMax)
        {
            const float eps = 1e-8f;
            if (Math.Abs(d) < eps)
            {
                return o >= min && o <= max;
            }

            float inv = 1f / d;
            float t1 = (min - o) * inv;
            float t2 = (max - o) * inv;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }

            if (t1 > tMin)
            {
                tMin = t1;
            }

            if (t2 < tMax)
            {
                tMax = t2;
            }

            return tMin <= tMax;
        }
    }
}
