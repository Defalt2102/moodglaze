using System;
using System.Globalization;

namespace Moodglaze.Art.Engine
{
    /// <summary>A colour with float channels, 0..1, in plain sRGB.</summary>
    public readonly struct Rgb
    {
        public readonly float R, G, B;

        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }

        public static Rgb Hex(string hex)
        {
            hex = hex.TrimStart('#');
            if (hex.Length != 6) throw new FormatException(hex);
            int v = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Rgb(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        }

        public static Rgb Lerp(Rgb a, Rgb b, float t) =>
            new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
        public static Rgb operator -(Rgb a, Rgb b) => new(a.R - b.R, a.G - b.G, a.B - b.B);
        public static Rgb operator *(Rgb a, float k) => new(a.R * k, a.G * k, a.B * k);
        public static Rgb operator *(Rgb a, Rgb b) => new(a.R * b.R, a.G * b.G, a.B * b.B);

        public float Luma => .2126f * R + .7152f * G + .0722f * B;

        public Rgb Lighter(float k) => Lerp(this, new Rgb(1, 1, 1), k);
        public Rgb Darker(float k) => this * (1 - k);

        /// <summary>Keep this colour's brightness but lean its hue towards another.</summary>
        public Rgb TintTowards(Rgb tint, float k)
        {
            float l = Luma, tl = Math.Max(.05f, tint.Luma);
            var shifted = tint * (l / tl);
            return Lerp(this, shifted, k);
        }

        public override string ToString() =>
            $"#{(int)(Math.Clamp(R, 0, 1) * 255):X2}{(int)(Math.Clamp(G, 0, 1) * 255):X2}{(int)(Math.Clamp(B, 0, 1) * 255):X2}";
    }

    /// <summary>A colour ramp, for skies and depth.</summary>
    public sealed class Ramp
    {
        readonly float[] _t;
        readonly Rgb[] _c;

        public Ramp(params (float t, Rgb c)[] stops)
        {
            _t = new float[stops.Length]; _c = new Rgb[stops.Length];
            for (int i = 0; i < stops.Length; i++) { _t[i] = stops[i].t; _c[i] = stops[i].c; }
        }

        public Rgb At(float t)
        {
            if (t <= _t[0]) return _c[0];
            for (int i = 1; i < _t.Length; i++)
                if (t <= _t[i])
                {
                    float k = (t - _t[i - 1]) / Math.Max(1e-6f, _t[i] - _t[i - 1]);
                    k = k * k * (3 - 2 * k);
                    return Rgb.Lerp(_c[i - 1], _c[i], k);
                }
            return _c[^1];
        }
    }

    public static class M
    {
        public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static float Smooth(float e0, float e1, float x)
        {
            float t = Clamp01((x - e0) / (e1 - e0));
            return t * t * (3 - 2 * t);
        }
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Range(this Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        public static float F(this Random r) => (float)r.NextDouble();
        public static bool Chance(this Random r, float p) => r.NextDouble() < p;
    }
}
