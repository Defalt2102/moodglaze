using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Moodglaze.Art.Engine
{
    /// <summary>
    /// A coverage map, 0..1 per pixel. Shapes are drawn into masks with anti-aliased edges,
    /// then a mask is painted onto the canvas in whatever way the style needs.
    /// </summary>
    public sealed class Mask
    {
        public readonly int W, H;
        public readonly float[] A;

        public Mask(int w, int h) { W = w; H = h; A = new float[w * h]; }

        public float this[int x, int y] => A[y * W + x];

        public Mask Clone()
        {
            var m = new Mask(W, H);
            Array.Copy(A, m.A, A.Length);
            return m;
        }

        public float Sample(float x, float y)
        {
            x -= .5f; y -= .5f;
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            int xa = Math.Clamp(x0, 0, W - 1), xb = Math.Clamp(x0 + 1, 0, W - 1);
            int ya = Math.Clamp(y0, 0, H - 1), yb = Math.Clamp(y0 + 1, 0, H - 1);
            float a = A[ya * W + xa] + (A[ya * W + xb] - A[ya * W + xa]) * fx;
            float b = A[yb * W + xa] + (A[yb * W + xb] - A[yb * W + xa]) * fx;
            return a + (b - a) * fy;
        }

        public Mask Blur(float sigma) { Engine.Blur.Gaussian(A, W, H, sigma); return this; }

        /// <summary>Push the mask around with noise, so edges look drawn rather than computed.</summary>
        public Mask Warp(Noise n, float scale, float amount, int octaves = 3)
        {
            var o = new Mask(W, H);
            float inv = 1f / scale;
            Parallel.For(0, H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    float dx = n.Fbm(x * inv, y * inv, octaves) * amount;
                    float dy = n.Fbm(x * inv + 41.3f, y * inv - 12.9f, octaves) * amount;
                    o.A[y * W + x] = Sample(x + .5f + dx, y + .5f + dy);
                }
            });
            return o;
        }

        public Mask Map(Func<int, int, float, float> f)
        {
            Parallel.For(0, H, y =>
            {
                int row = y * W;
                for (int x = 0; x < W; x++) A[row + x] = f(x, y, A[row + x]);
            });
            return this;
        }

        public Mask Times(Mask o) { for (int i = 0; i < A.Length; i++) A[i] *= o.A[i]; return this; }
        public Mask Minus(Mask o) { for (int i = 0; i < A.Length; i++) A[i] = Math.Max(0, A[i] - o.A[i]); return this; }
        public Mask Union(Mask o) { for (int i = 0; i < A.Length; i++) A[i] = Math.Max(A[i], o.A[i]); return this; }
        /// <summary>Spreads the mask a little past its edges, so a sprite catches the wash that bled out of it.</summary>
        public Mask Grow(float sigma) { var o = (float[])A.Clone(); Blur(sigma); for (int i = 0; i < A.Length; i++) A[i] = Math.Min(1, Math.Max(o[i], A[i] * 3)); return this; }
        public Mask Scale(float k) { for (int i = 0; i < A.Length; i++) A[i] *= k; return this; }

        public static Mask FromFunc(int w, int h, Func<int, int, float> f)
        {
            var m = new Mask(w, h);
            Parallel.For(0, h, y =>
            {
                int row = y * w;
                for (int x = 0; x < w; x++) m.A[row + x] = f(x, y);
            });
            return m;
        }

        // ------------------------------------------------------------------ shapes

        /// <summary>
        /// Fill everything below a skyline. <paramref name="top"/> holds the edge height for
        /// <see cref="Skyline.SS"/> sub-columns per pixel, so steep edges stay smooth.
        /// </summary>
        public Mask Band(float[] top, float[]? bottom = null, float alpha = 1)
        {
            int ss = Skyline.SS;
            Parallel.For(0, W, x =>
            {
                float minT = float.MaxValue, maxT = float.MinValue;
                for (int s = 0; s < ss; s++)
                {
                    float t = top[x * ss + s];
                    if (t < minT) minT = t; if (t > maxT) maxT = t;
                }
                float maxB = H, minB = H;
                if (bottom != null)
                {
                    maxB = float.MinValue; minB = float.MaxValue;
                    for (int s = 0; s < ss; s++)
                    {
                        float b = bottom[x * ss + s];
                        if (b < minB) minB = b; if (b > maxB) maxB = b;
                    }
                }
                int y0 = Math.Max(0, (int)MathF.Floor(minT));
                int y1 = Math.Min(H, (int)MathF.Ceiling(maxB));
                for (int y = y0; y < y1; y++)
                {
                    float cov;
                    if (y >= maxT && y + 1 <= minB) cov = 1;
                    else
                    {
                        cov = 0;
                        for (int s = 0; s < ss; s++)
                        {
                            float t = top[x * ss + s], b = bottom == null ? H : bottom[x * ss + s];
                            cov += Math.Clamp(Math.Min(y + 1, b) - Math.Max(y, t), 0, 1);
                        }
                        cov /= ss;
                    }
                    int i = y * W + x;
                    float v = cov * alpha;
                    if (v > A[i]) A[i] = v;
                }
            });
            return this;
        }

        /// <summary>Even-odd polygon fill, exact across and 5× sampled down.</summary>
        public Mask Polygon(IReadOnlyList<(float x, float y)> pts, float alpha = 1)
        {
            const int ss = 5;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in pts)
            {
                minX = Math.Min(minX, p.x); maxX = Math.Max(maxX, p.x);
                minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y);
            }
            int px0 = Math.Max(0, (int)MathF.Floor(minX)), px1 = Math.Min(W - 1, (int)MathF.Ceiling(maxX));
            int py0 = Math.Max(0, (int)MathF.Floor(minY)), py1 = Math.Min(H - 1, (int)MathF.Ceiling(maxY));
            if (px1 < px0 || py1 < py0) return this;
            int span = px1 - px0 + 2;
            var cov = new float[span];
            var xs = new List<float>(16);
            for (int y = py0; y <= py1; y++)
            {
                Array.Clear(cov);
                for (int s = 0; s < ss; s++)
                {
                    float sy = y + (s + .5f) / ss;
                    xs.Clear();
                    for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                    {
                        var a = pts[i]; var b = pts[j];
                        if ((a.y > sy) != (b.y > sy))
                            xs.Add(a.x + (sy - a.y) / (b.y - a.y) * (b.x - a.x));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        float x0 = Math.Max(xs[k], px0), x1 = Math.Min(xs[k + 1], px1 + 1);
                        if (x1 <= x0) continue;
                        int c0 = (int)MathF.Floor(x0), c1 = (int)MathF.Floor(x1);
                        for (int c = c0; c <= c1 && c <= px1; c++)
                        {
                            float o = Math.Min(c + 1, x1) - Math.Max(c, x0);
                            if (o > 0) cov[c - px0] += o / ss;
                        }
                    }
                }
                int row = y * W;
                for (int x = px0; x <= px1; x++)
                {
                    float v = Math.Min(1, cov[x - px0]) * alpha;
                    if (v > A[row + x]) A[row + x] = v;
                }
            }
            return this;
        }

        public Mask Ellipse(float cx, float cy, float rx, float ry, float soft = 1, float alpha = 1)
        {
            soft = Math.Max(.75f, soft);
            int x0 = Math.Max(0, (int)(cx - rx - soft - 1)), x1 = Math.Min(W - 1, (int)(cx + rx + soft + 1));
            int y0 = Math.Max(0, (int)(cy - ry - soft - 1)), y1 = Math.Min(H - 1, (int)(cy + ry + soft + 1));
            float rmin = Math.Min(rx, ry);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + .5f - cx) / rx, dy = (y + .5f - cy) / ry;
                    float sd = (MathF.Sqrt(dx * dx + dy * dy) - 1) * rmin;
                    float v = M.Clamp01(.5f - sd / soft) * alpha;
                    if (rmin < .5f) v *= rmin * 2;
                    int i = y * W + x;
                    if (v > A[i]) A[i] = v;
                }
            return this;
        }

        public Mask Disc(float cx, float cy, float r, float soft = 1, float alpha = 1) => Ellipse(cx, cy, r, r, soft, alpha);

        /// <summary>A line through the points whose thickness runs from <paramref name="w0"/> to <paramref name="w1"/>.</summary>
        public Mask Stroke(IReadOnlyList<(float x, float y)> pts, float w0, float w1, float alpha = 1)
        {
            float total = 0;
            for (int i = 1; i < pts.Count; i++) total += Dist(pts[i - 1], pts[i]);
            if (total <= 0) return this;
            float run = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                float len = Dist(a, b);
                float ra = M.Lerp(w0, w1, run / total) / 2, rb = M.Lerp(w0, w1, (run + len) / total) / 2;
                Segment(a, b, ra, rb, alpha);
                run += len;
            }
            return this;
        }

        /// <summary>Like <see cref="Stroke"/>, but the value runs from <paramref name="a0"/> to <paramref name="a1"/> along it.</summary>
        public Mask StrokeRamp(IReadOnlyList<(float x, float y)> pts, float w0, float w1, float a0, float a1)
        {
            float total = 0;
            for (int i = 1; i < pts.Count; i++) total += Dist(pts[i - 1], pts[i]);
            if (total <= 0) return this;
            float run = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                float len = Dist(a, b);
                float ra = M.Lerp(w0, w1, run / total) / 2, rb = M.Lerp(w0, w1, (run + len) / total) / 2;
                Segment(a, b, ra, rb, M.Lerp(a0, a1, (run + len * .5f) / total));
                run += len;
            }
            return this;
        }

        public Mask Line(float x0, float y0, float x1, float y1, float width, float alpha = 1)
        {
            Segment((x0, y0), (x1, y1), width / 2, width / 2, alpha);
            return this;
        }

        static float Dist((float x, float y) a, (float x, float y) b) => MathF.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        void Segment((float x, float y) a, (float x, float y) b, float ra, float rb, float alpha)
        {
            float rmax = Math.Max(ra, rb) + 1.5f;
            int x0 = Math.Max(0, (int)(Math.Min(a.x, b.x) - rmax)), x1 = Math.Min(W - 1, (int)(Math.Max(a.x, b.x) + rmax));
            int y0 = Math.Max(0, (int)(Math.Min(a.y, b.y) - rmax)), y1 = Math.Min(H - 1, (int)(Math.Max(a.y, b.y) + rmax));
            float dx = b.x - a.x, dy = b.y - a.y, len2 = Math.Max(1e-6f, dx * dx + dy * dy);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + .5f - a.x, py = y + .5f - a.y;
                    float t = M.Clamp01((px * dx + py * dy) / len2);
                    float ex = px - dx * t, ey = py - dy * t;
                    float d = MathF.Sqrt(ex * ex + ey * ey);
                    float r = ra + (rb - ra) * t;
                    float v = r < .5f ? M.Clamp01(1 - d) * r * 2 : M.Clamp01(r - d + .5f);
                    v *= alpha;
                    int i = y * W + x;
                    if (v > A[i]) A[i] = v;
                }
        }
    }

    /// <summary>Skylines: an edge height for each sub-column, the way landscapes are built here.</summary>
    public static class Skyline
    {
        public const int SS = 4;

        public static float[] Make(int w, Func<float, float> topAt)
        {
            var t = new float[w * SS];
            for (int i = 0; i < t.Length; i++) t[i] = topAt((i + .5f) / SS);
            return t;
        }

        public static float At(float[] top, float x)
        {
            int i = Math.Clamp((int)(x * SS), 0, top.Length - 1);
            return top[i];
        }

        /// <summary>Raise the skyline wherever <paramref name="shape"/> reaches higher: trees, roofs, towers.</summary>
        public static void Raise(float[] top, float cx, float halfWidth, Func<float, float?> shapeTopAt)
        {
            int i0 = Math.Max(0, (int)((cx - halfWidth) * SS)), i1 = Math.Min(top.Length - 1, (int)((cx + halfWidth) * SS) + 1);
            for (int i = i0; i <= i1; i++)
            {
                float x = (i + .5f) / SS;
                var y = shapeTopAt(x - cx);
                if (y.HasValue && y.Value < top[i]) top[i] = y.Value;
            }
        }

        /// <summary>
        /// A fir tree's outline, tier upon tier. Returns the height above the tree's foot at
        /// horizontal offset <paramref name="dx"/>, or null where the tree isn't.
        /// </summary>
        public static float? Fir(float dx, float height, float width, int tiers, float droop = .25f)
        {
            dx = MathF.Abs(dx);
            float trunkW = width * .05f;
            float crownH = height * .92f;
            float tierH = crownH / (tiers * .72f + .28f);
            float best = float.MaxValue;
            for (int k = 0; k < tiers; k++)
            {
                float d0 = k * tierH * .72f;
                float wBottom = width * .5f * (k + 1) / tiers;
                float wTop = wBottom * droop;
                if (k == 0) wTop = 0;
                float d;
                if (dx <= wTop) d = d0;
                else if (dx <= wBottom) d = d0 + (dx - wTop) / (wBottom - wTop) * tierH;
                else continue;
                if (d < best) best = d;
            }
            if (best == float.MaxValue)
                return dx <= trunkW ? height * .08f : null;
            return height - best;
        }

        /// <summary>A soft round tree crown on a short trunk.</summary>
        public static float? Round(float dx, float height, float width, float wobble)
        {
            float r = width / 2;
            dx = MathF.Abs(dx);
            float cy = height - r;
            if (dx <= r)
            {
                float h = cy + MathF.Sqrt(r * r - dx * dx) * (1 + wobble);
                return h;
            }
            return null;
        }
    }
}
