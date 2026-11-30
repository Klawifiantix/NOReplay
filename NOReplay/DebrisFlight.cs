using System;

namespace NOReplay
{
    /// <summary>
    /// Ballistic path of one detached airframe part. Position and tumble are a
    /// function of age and the velocity stored at detach, so pause, seek and
    /// reverse put the piece back without a rigidbody.
    /// </summary>
    public static class DebrisFlight
    {
        public const float SplitSeconds = 0.4f;
        public const float SplitDistance = 1.2f;

        public struct Throw
        {
            public float Vx, Vy, Vz;
            public float Spin;
            public float Ax, Ay, Az;
        }

        public static Throw FromVelocity(float vx, float vy, float vz)
        {
            uint h = 2166136261u;
            h = Mix(h, vx);
            h = Mix(h, vy);
            h = Mix(h, vz);
            float ax = HashSigned(ref h);
            float ay = HashSigned(ref h);
            float az = HashSigned(ref h);
            float am = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            if (am < 0.001f)
            {
                ax = 1f;
                am = 1f;
            }
            float spin = 1.5f + Math.Abs(HashSigned(ref h)) * 2.5f;
            return new Throw
            {
                Vx = vx,
                Vy = vy,
                Vz = vz,
                Spin = spin,
                Ax = ax / am,
                Ay = ay / am,
                Az = az / am
            };
        }

        public static float ImpactTime(float y0, float vy, float groundY)
        {
            if (y0 <= groundY + 0.02f) return 0f;
            return WreckThrow.ImpactTime(y0, vy, groundY);
        }

        public static void Place(float age, float x0, float y0, float z0, Throw throw_, float groundY,
            out float x, out float y, out float z)
        {
            var arc = new WreckThrow.Throw { Vx = throw_.Vx, Vy = throw_.Vy, Vz = throw_.Vz };
            WreckThrow.Place(age, x0, y0, z0, arc, groundY, out x, out y, out z);
        }

        public static float SpinAge(float age, float y0, float vy, float groundY)
        {
            if (age < 0f) age = 0f;
            float hit = ImpactTime(y0, vy, groundY);
            if (float.IsPositiveInfinity(hit) || age < hit) return age;
            return hit;
        }

        public static void SplitOffset(int index, int count, float age, float hit, int seed,
            out float x, out float y, out float z)
        {
            x = 0f;
            y = 0f;
            z = 0f;
            if (count < 2 || age <= hit || float.IsPositiveInfinity(hit)) return;
            float u = (age - hit) / SplitSeconds;
            if (u < 0f) u = 0f;
            if (u > 1f) u = 1f;
            uint h = (uint)seed * 73856093u ^ (uint)(index + 1) * 19349663u;
            float ang = HashSigned(ref h) * (float)Math.PI;
            float dist = SplitDistance * u * (0.45f + 0.55f * Math.Abs(HashSigned(ref h)));
            x = (float)Math.Cos(ang) * dist;
            z = (float)Math.Sin(ang) * dist;
        }

        static uint Mix(uint h, float v)
        {
            int bits = (int)Math.Round(v * 100f);
            h ^= (uint)bits;
            h *= 16777619u;
            return h;
        }

        static float HashSigned(ref uint h)
        {
            h = h * 1664525u + 1013904223u;
            return (h & 65535) / 32767.5f - 1f;
        }
    }
}
