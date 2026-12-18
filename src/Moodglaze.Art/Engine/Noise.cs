using System;

namespace Moodglaze.Art.Engine
{
    /// <summary>Seeded gradient noise in one and two dimensions. Returns roughly -1..1.</summary>
    public sealed class Noise
    {
        readonly int[] _p = new int[512];
        readonly float[] _g1 = new float[256];

        public Noise(int seed)
        {
            var r = new Random(seed);
            var perm = new int[256];
            for (int i = 0; i < 256; i++) perm[i] = i;
            for (int i = 255; i > 0; i--) { int j = r.Next(i + 1); (perm[i], perm[j]) = (perm[j], perm[i]); }
            for (int i = 0; i < 512; i++) _p[i] = perm[i & 255];
            for (int i = 0; i < 256; i++) _g1[i] = (float)(r.NextDouble() * 2 - 1);
        }

        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        public float At(float x)
        {
            int xi = (int)MathF.Floor(x);
            float f = x - xi;
            float a = _g1[_p[xi & 255]] * f, b = _g1[_p[(xi + 1) & 255]] * (f - 1);
            return (a + (b - a) * Fade(f)) * 2f;
        }

        static float Grad(int h, float x, float y)
        {
            switch (h & 7)
            {
                case 0: return x + y;
                case 1: return -x + y;
                case 2: return x - y;
                case 3: return -x - y;
                case 4: return x;
                case 5: return -x;
                case 6: return y;
                default: return -y;
            }
        }

        public float At(float x, float y)
        {
            int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
            float xf = x - xi, yf = y - yi;
            int X = xi & 255, Y = yi & 255;
            int aa = _p[_p[X] + Y], ab = _p[_p[X] + Y + 1], ba = _p[_p[X + 1] + Y], bb = _p[_p[X + 1] + Y + 1];
            float u = Fade(xf), v = Fade(yf);
            float x1 = Grad(aa, xf, yf) + (Grad(ba, xf - 1, yf) - Grad(aa, xf, yf)) * u;
            float x2 = Grad(ab, xf, yf - 1) + (Grad(bb, xf - 1, yf - 1) - Grad(ab, xf, yf - 1)) * u;
            return (x1 + (x2 - x1) * v) * .92f;
        }

        public float Fbm(float x, int octaves = 4, float gain = .5f)
        {
            float sum = 0, amp = 1, norm = 0, f = 1;
            for (int o = 0; o < octaves; o++)
            {
                sum += At(x * f + o * 19.17f) * amp;
                norm += amp; amp *= gain; f *= 2.03f;
            }
            return sum / norm;
        }

        public float Fbm(float x, float y, int octaves = 4, float gain = .5f)
        {
            float sum = 0, amp = 1, norm = 0, f = 1;
            for (int o = 0; o < octaves; o++)
            {
                sum += At(x * f + o * 31.7f, y * f - o * 17.3f) * amp;
                norm += amp; amp *= gain; f *= 2.03f;
            }
            return sum / norm;
        }

        /// <summary>Sharp-crested noise for mountain lines, 0..1.</summary>
        public float Ridged(float x, int octaves = 5)
        {
            float sum = 0, amp = 1, norm = 0, f = 1;
            for (int o = 0; o < octaves; o++)
            {
                float n = 1 - MathF.Abs(At(x * f + o * 7.3f));
                sum += n * n * amp;
                norm += amp; amp *= .5f; f *= 2.1f;
            }
            return sum / norm;
        }
    }

    /// <summary>A fast, repeatable per-pixel hash for grain.</summary>
    public static class Hash
    {
        public static float At(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }
    }
}
