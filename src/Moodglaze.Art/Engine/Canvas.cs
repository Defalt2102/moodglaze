using System;
using System.Threading.Tasks;

namespace Moodglaze.Art.Engine
{
    public enum Blend { Normal, Screen, Add, Multiply }

    /// <summary>The painting itself: three float channels, painted from masks.</summary>
    public sealed class Canvas
    {
        public readonly int W, H;
        public readonly float[] R, G, B;

        public Canvas(int w, int h)
        {
            W = w; H = h;
            R = new float[w * h]; G = new float[w * h]; B = new float[w * h];
        }

        /// <summary>One unit is a thousandth of the picture's height; scenes are drawn in these.</summary>
        public float U => H / 1000f;

        /// <summary>While set, painting calls do nothing (see <see cref="Live"/>).</summary>
        public bool Muted { get; set; }

        public Rgb Get(int i) => new(R[i], G[i], B[i]);
        public void Set(int i, Rgb c) { R[i] = c.R; G[i] = c.G; B[i] = c.B; }

        public Rgb Sample(float x, float y)
        {
            x -= .5f; y -= .5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            int xa = Math.Clamp(x0, 0, W - 1), xb = Math.Clamp(x0 + 1, 0, W - 1);
            int ya = Math.Clamp(y0, 0, H - 1), yb = Math.Clamp(y0 + 1, 0, H - 1);
            Rgb a = Rgb.Lerp(Get(ya * W + xa), Get(ya * W + xb), fx);
            Rgb b = Rgb.Lerp(Get(yb * W + xa), Get(yb * W + xb), fx);
            return Rgb.Lerp(a, b, fy);
        }

        public Canvas Clone()
        {
            var c = new Canvas(W, H);
            Array.Copy(R, c.R, R.Length); Array.Copy(G, c.G, G.Length); Array.Copy(B, c.B, B.Length);
            return c;
        }

        public void Rows(Action<int> row) => Parallel.For(0, H, row);

        public void Fill(Rgb c)
        {
            Array.Fill(R, c.R); Array.Fill(G, c.G); Array.Fill(B, c.B);
        }

        public void Vertical(Ramp ramp, float y0 = 0, float y1 = -1)
        {
            if (y1 < 0) y1 = H;
            Rows(y =>
            {
                var c = ramp.At((y + .5f - y0) / (y1 - y0));
                int row = y * W;
                for (int x = 0; x < W; x++) Set(row + x, c);
            });
        }

        public void Shade(Func<int, int, Rgb, Rgb> f)
        {
            Rows(y =>
            {
                int row = y * W;
                for (int x = 0; x < W; x++) Set(row + x, f(x, y, Get(row + x)));
            });
        }

        static Rgb Mix(Rgb under, Rgb over, float a, Blend mode)
        {
            switch (mode)
            {
                case Blend.Screen:
                    return Rgb.Lerp(under, new Rgb(1 - (1 - under.R) * (1 - over.R), 1 - (1 - under.G) * (1 - over.G), 1 - (1 - under.B) * (1 - over.B)), a);
                case Blend.Add:
                    return under + over * a;
                case Blend.Multiply:
                    return Rgb.Lerp(under, under * over, a);
                default:
                    return Rgb.Lerp(under, over, a);
            }
        }

        public void Paint(Mask m, Rgb c, float alpha = 1, Blend mode = Blend.Normal)
        {
            if (Muted) return;
            Rows(y =>
            {
                int row = y * W;
                for (int x = 0; x < W; x++)
                {
                    int i = row + x;
                    float a = m.A[i] * alpha;
                    if (a <= 0) continue;
                    Set(i, Mix(Get(i), c, a, mode));
                }
            });
        }

        public void Paint(Mask m, Func<int, int, Rgb> shader, float alpha = 1, Blend mode = Blend.Normal)
        {
            if (Muted) return;
            Rows(y =>
            {
                int row = y * W;
                for (int x = 0; x < W; x++)
                {
                    int i = row + x;
                    float a = m.A[i] * alpha;
                    if (a <= 0) continue;
                    Set(i, Mix(Get(i), shader(x, y), a, mode));
                }
            });
        }

        /// <summary>Lay a transparent watercolour glaze: light is absorbed, nothing gets lighter.</summary>
        public void Glaze(Mask density, Rgb pigment)
        {
            if (Muted) return;
            float lr = MathF.Log(Math.Max(.02f, pigment.R)), lg = MathF.Log(Math.Max(.02f, pigment.G)), lb = MathF.Log(Math.Max(.02f, pigment.B));
            Rows(y =>
            {
                int row = y * W;
                for (int x = 0; x < W; x++)
                {
                    int i = row + x;
                    float d = density.A[i];
                    if (d <= 0) continue;
                    R[i] *= MathF.Exp(lr * d); G[i] *= MathF.Exp(lg * d); B[i] *= MathF.Exp(lb * d);
                }
            });
        }

        /// <summary>A soft pool of light.</summary>
        public void Glow(float cx, float cy, float radius, Rgb c, float intensity, float power = 2, Blend mode = Blend.Screen, float squash = 1)
        {
            if (Muted) return;
            int x0 = Math.Max(0, (int)(cx - radius)), x1 = Math.Min(W - 1, (int)(cx + radius));
            int y0 = Math.Max(0, (int)(cy - radius * squash)), y1 = Math.Min(H - 1, (int)(cy + radius * squash));
            if (x1 < x0 || y1 < y0) return;
            Parallel.For(y0, y1 + 1, y =>
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - cx, dy = (y + .5f - cy) / squash;
                    float d = MathF.Sqrt(dx * dx + dy * dy) / radius;
                    if (d >= 1) continue;
                    float a = MathF.Pow(1 - d, power) * intensity;
                    int i = y * W + x;
                    Set(i, Mix(Get(i), c, a, mode));
                }
            });
        }

        public void BlurAll(float sigma)
        {
            Blur.Gaussian(R, W, H, sigma); Blur.Gaussian(G, W, H, sigma); Blur.Gaussian(B, W, H, sigma);
        }

        /// <summary>Let the brightest parts bleed a little light into their surroundings.</summary>
        public void Bloom(float threshold, float sigma, float strength, Rgb tint)
        {
            var m = new Mask(W, H);
            for (int i = 0; i < m.A.Length; i++)
            {
                float l = .2126f * R[i] + .7152f * G[i] + .0722f * B[i];
                m.A[i] = Math.Max(0, l - threshold) / (1 - threshold);
            }
            m.Blur(sigma);
            Paint(m, tint, strength, Blend.Screen);
        }

        /// <summary>Darken towards the corners, like an old print.</summary>
        public void Vignette(float strength, Rgb tone, float start = .55f)
        {
            float cx = W / 2f, cy = H / 2f, rmax = MathF.Sqrt(cx * cx + cy * cy);
            Rows(y =>
            {
                for (int x = 0; x < W; x++)
                {
                    float dx = x - cx, dy = (y - cy) * 1.15f;
                    float d = MathF.Sqrt(dx * dx + dy * dy) / rmax;
                    float a = M.Smooth(start, 1.05f, d) * strength;
                    int i = y * W + x;
                    Set(i, Rgb.Lerp(Get(i), Get(i) * tone, a));
                }
            });
        }

        /// <summary>Fine film-like grain plus a slow paper tooth.</summary>
        public void Grain(float amount, int seed, float tooth = 0, Noise? n = null)
        {
            float u = U;
            Rows(y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float g = (Hash.At(x, y, seed) - .5f) * amount;
                    if (tooth > 0 && n != null) g += n.Fbm(x / (2.2f * u), y / (2.2f * u), 2) * tooth;
                    float k = 1 + g;
                    R[i] *= k; G[i] *= k; B[i] *= k;
                }
            });
        }

        /// <summary>Lean every colour towards <paramref name="tint"/> while keeping its light, for custom moods.</summary>
        public void Tint(Rgb tint, float k)
        {
            if (k <= 0) return;
            Rows(y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    Set(i, Get(i).TintTowards(tint, k));
                }
            });
        }

        /// <summary>32-bit BGRA bytes with a whisper of dithering, so soft skies don't band.</summary>
        public byte[] ToBgra()
        {
            var px = new byte[W * H * 4];
            Rows(y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float d = Hash.At(x, y, 7919) - .5f + (Hash.At(x, y, 104729) - .5f);
                    px[i * 4 + 0] = ToByte(B[i], d);
                    px[i * 4 + 1] = ToByte(G[i], d);
                    px[i * 4 + 2] = ToByte(R[i], d);
                    px[i * 4 + 3] = 255;
                }
            });
            return px;
        }

        static byte ToByte(float v, float dither)
        {
            float f = v * 255f + dither;
            return (byte)Math.Clamp((int)MathF.Round(f), 0, 255);
        }
    }
}
