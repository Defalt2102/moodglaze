using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Golden Hour, in soft oils: rolling fields folding away towards a low sun,
    /// a lone tree or two, long grass catching the last of the light.
    /// </summary>
    static class GoldenHour
    {
        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 1);
            var n = new Noise(seed);
            float u = c.U;
            int W = c.W, H = c.H;

            float horizon = H * r.Range(.57f, .62f);
            float sx = W * r.Range(.3f, .7f);
            float sy = horizon - r.Range(25, 75) * u;
            float sr = r.Range(26, 34) * u;

            var tops = new[] { "#8E7396", "#9A7590", "#A97A84" };
            var skyTop = Hex(tops[r.Next(tops.Length)]);
            var haze = Hex("#FCE3B8");
            var sky = new Ramp((0, skyTop), (.3f, Hex("#D58E7B")), (.6f, Hex("#F2B47E")), (.84f, Hex("#F9D59F")), (1, haze));
            c.Vertical(sky, 0, horizon + 30 * u);

            // the sun's warmth spreading through the sky
            var gold = Hex("#FFD8A0");
            c.Glow(sx, sy, 1100 * u, gold, .3f, 2.6f);
            c.Glow(sx, sy, 260 * u, Hex("#FFEFC8"), .45f, 2.4f);

            Live.Animated(live, c, () => Clouds(c, n, sx, horizon, u));
            Live.Animated(live, c, () => Rays(c, n, sx, sy, horizon, u));

            var sun = new Mask(W, H).Disc(sx, sy, sr, 1.6f * u);
            c.Paint(sun, Hex("#FFFAEE"));
            c.Glow(sx, sy, sr * 1.9f, Hex("#FFF4DA"), .55f, 1.4f);

            Live.Animated(live, c, () => Birds(c, r, sx, sy, horizon, u));
            var land = live != null ? new Mask(W, H) : null;
            if (live != null)
            {
                live.Info["sun"] = new[] { sx, sy, sr };
                live.Info["horizon"] = horizon;
                live.Info["clouds"] = new Dictionary<string, object>
                {
                    ["shadow"] = "#B67C86", ["lit"] = "#FFD49C", ["top"] = H * .04f, ["bottom"] = horizon - 50 * u,
                    ["scale"] = 760 * u, ["streak"] = 36 * u, ["cover"] = .85f,
                };
                live.Info["birds"] = new Dictionary<string, object> { ["color"] = "#6E4A45", ["y0"] = horizon - 340 * u, ["y1"] = horizon - 160 * u, ["size"] = 7 * u };
                live.Info["rays"] = "#FFE9C2";
                live.Info["motes"] = "#FFE6B0";
            }

            // fields, far to near
            var cols = new[] { Hex("#D3A194"), Hex("#C99572"), Hex("#C2915A"), Hex("#8E7444"), Hex("#4B3B26") };
            float[] bases = { horizon + 4 * u, horizon + 60 * u, horizon + 150 * u, horizon + 265 * u, H - 80 * u };
            float[] amps = { 70 * u, 85 * u, 105 * u, 120 * u, 80 * u };
            float[] waves = { 420 * u, 560 * u, 700 * u, 900 * u, 1200 * u };
            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f;
                var hn = new Noise(seed * 13 + i);
                float tilt2 = r.Range(-.08f, .08f);
                var top = Skyline.Make(W, x => bases[i] - amps[i] * (hn.Fbm(x / waves[i], 3, .45f) * 1.1f + .45f) + (x - W / 2f) * tilt2 * u * 1000 / H);

                var treeMask = new Mask(W, H);
                var trees = new List<(float x, float y, float s)>();
                if (i == 1 || i == 2 || i == 3)
                {
                    int count = i == 3 ? r.Next(0, 2) : r.Next(1, 3);
                    for (int k = 0; k < count; k++)
                    {
                        float tx = W * r.Range(.08f, .92f);
                        if (MathF.Abs(tx - sx) < 60 * u) tx += 140 * u;
                        float ty = Skyline.At(top, tx) + 4 * u;
                        float ts = (i == 1 ? 34 : i == 2 ? 60 : 95) * u * r.Range(.8f, 1.2f);
                        trees.Add((tx, ty, ts));
                        Tree(treeMask, r, tx, ty, ts, u);
                    }
                }
                if (i == 1 && r.Chance(.7f))
                {
                    // a little row of poplars along a lane
                    float px = W * r.Range(.1f, .9f);
                    for (int k = 0; k < r.Next(3, 6); k++)
                    {
                        float x = px + k * r.Range(9, 15) * u;
                        float y = Skyline.At(top, x) + 3 * u;
                        float h = r.Range(26, 40) * u;
                        treeMask.Ellipse(x, y - h / 2, h * .17f, h / 2, 1.2f * u);
                    }
                }

                PaintField(c, top, cols[i], haze, gold, sx, sy, t, n, u, i);
                land?.Union(new Mask(W, H).Band(top)).Union(treeMask);
                if (trees.Count > 0 || i == 1)
                    PaintTrees(c, treeMask, Lerp(Hex("#4C4A2C"), haze, (1 - t) * (1 - t) * .45f), gold, sx, sy, u);

                if (i < 4)
                {
                    float mistY = bases[i + 1] - 10 * u;
                    float strength = .3f * (1 - t * .6f);
                    var mist = Mask.FromFunc(W, H, (x, y) =>
                    {
                        float d = (y - mistY) / (60 * u);
                        return MathF.Exp(-d * d) * strength * (1 + .35f * n.Fbm(x / (300 * u), y / (60 * u), 2));
                    });
                    c.Paint(mist, haze);
                }
            }

            if (land != null) live!.Masks["land"] = land;
            Live.Moving(live, c, () => Grass(c, r, n, sx, u, live));

            c.Bloom(.8f, 34 * u, .4f, Hex("#FFE4B8"));
            Brushwork(c, n, u);
            c.Vignette(.32f, Hex("#B98C78"));
            c.Grain(.035f, seed);
        }

        static Rgb Darker(Rgb c, float k) => c.Darker(k);

        static void Clouds(Canvas c, Noise n, float sx, float horizon, float u)
        {
            int W = c.W, H = c.H;
            var shadow = Hex("#B67C86"); var lit = Hex("#FFD49C");
            var m = Mask.FromFunc(W, H, (x, y) =>
            {
                if (y > horizon) return 0;
                float env = M.Smooth(H * .04f, H * .18f, y) * (1 - M.Smooth(horizon - 190 * u, horizon - 50 * u, y));
                if (env <= 0) return 0;
                float v = n.Fbm(x / (760 * u) + 3.1f, y / (36 * u), 5, .55f);
                return M.Smooth(.02f, .32f, v) * env * .85f;
            });
            c.Paint(m, (x, y) =>
            {
                float near = MathF.Exp(-MathF.Abs(x - sx) / (W * .32f));
                float low = M.Smooth(H * .1f, horizon, y);
                return Lerp(shadow, lit, M.Clamp01(near * .75f + low * .35f));
            });
        }

        static void Rays(Canvas c, Noise n, float sx, float sy, float horizon, float u)
        {
            var m = Mask.FromFunc(c.W, c.H, (x, y) =>
            {
                if (y > horizon + 40 * u) return 0;
                float dx = x - sx, dy = y - sy;
                float ang = MathF.Atan2(dy, dx);
                float ray = M.Smooth(.15f, .7f, n.At(ang * 7 + 11.3f) * .5f + .5f);
                float d = MathF.Sqrt(dx * dx + dy * dy);
                return ray * MathF.Exp(-d / (600 * u)) * .11f * M.Smooth(20 * u, 90 * u, d);
            });
            c.Paint(m, Hex("#FFE9C2"), 1, Blend.Screen);
        }

        static void Birds(Canvas c, Random r, float sx, float sy, float horizon, float u)
        {
            var m = new Mask(c.W, c.H);
            float bx = Math.Clamp(sx + r.Range(-500, 500) * u, 120 * u, c.W - 200 * u);
            float by = horizon - r.Range(200, 330) * u;
            int count = r.Next(3, 6);
            for (int i = 0; i < count; i++)
            {
                float s = r.Range(5, 9) * u;
                m.Stroke(Pts.Bird(bx + i * r.Range(14, 26) * u, by + r.Range(-14, 14) * u, s, r.Range(-.1f, .2f)), 1.7f * u, 1.2f * u);
            }
            c.Paint(m, Hex("#6E4A45"), .85f);
        }

        static void PaintField(Canvas c, float[] top, Rgb col, Rgb haze, Rgb gold, float sx, float sy, float t, Noise n, float u, int layer)
        {
            int W = c.W;
            var px = new float[W];
            for (int x = 0; x < W; x++) px[x] = Skyline.At(top, x + .5f);
            var mask = new Mask(W, c.H).Band(top);
            float hazeK = (1 - t) * (1 - t) * .32f;
            float stripeW = (5 + 6 * t) * u;
            bool fields = layer >= 1 && layer <= 3;
            float bandH = (34 + 46 * t) * u, fieldW = (150 + 200 * t) * u;
            var patch = new[] { Hex("#E0A552"), Hex("#9C8E48"), Hex("#CF8A4E"), Hex("#E9BB6A"), Hex("#868A4A"), Hex("#C99A58"), Hex("#B9A35A") };
            c.Paint(mask, (x, y) =>
            {
                float depth = y - px[x];
                var k = col;
                if (fields)
                {
                    float d = depth + n.At(x / (260 * u) + layer * 3) * 14 * u;
                    float bf = d / bandH;
                    int band = (int)MathF.Floor(bf);
                    float slant = (Hash.At(band, 3, layer) - .5f) * 2.2f;
                    float fx = (x + band * 137 * u + (d - band * bandH) * slant + n.At(x / (500 * u) + band) * 18 * u) / fieldW;
                    int col2 = (int)MathF.Floor(fx);
                    float hv = Hash.At(band, col2, layer * 101);
                    k = Lerp(col, patch[(int)(hv * patch.Length) % patch.Length], .7f);
                    k *= .94f + .12f * Hash.At(col2, band, 7);
                    // hedgerows where the fields meet
                    float eb = MathF.Min(bf - band, 1 - (bf - band)) * bandH;
                    float ef = MathF.Min(fx - col2, 1 - (fx - col2)) * fieldW;
                    float hedge = (1 - M.Smooth(0, 2.2f * u * (1 + t), eb)) * .9f + (1 - M.Smooth(0, 1.6f * u * (1 + t), ef)) * .5f;
                    k = Lerp(k, Hex("#5E4A2E"), M.Clamp01(hedge) * (.35f + .4f * t));
                    float s = MathF.Sin(d / stripeW * 6.283f);
                    k *= 1 + s * .02f;
                }
                k = k.Darker(M.Smooth(0, 300 * u, depth) * .26f);
                float near = MathF.Exp(-MathF.Abs(x - sx) / (c.W * .38f));
                k = Lerp(k, gold, near * .14f * (1 - t * .4f));
                k = Lerp(k, haze, hazeK);
                float rim = 1 - M.Smooth(0, 5 * u, depth);
                k = Lerp(k, Hex("#FFE0A6"), rim * (.12f + .5f * near));
                return k;
            });
        }

        static void Tree(Mask m, Random r, float x, float y, float s, float u)
        {
            m.Line(x, y, x, y - s * .55f, Math.Max(1.2f * u, s * .07f));
            float cy = y - s * .78f;
            for (int k = 0; k < 6; k++)
            {
                float a = r.Range(0, 6.283f);
                float d = r.Range(0, s * .22f);
                float br = s * r.Range(.2f, .32f);
                m.Ellipse(x + MathF.Cos(a) * d * 1.3f, cy + MathF.Sin(a) * d * .7f, br, br * .88f, 1.2f * u);
            }
        }

        static void PaintTrees(Canvas c, Mask m, Rgb col, Rgb gold, float sx, float sy, float u)
        {
            var blur = m.Clone().Blur(6 * u);
            int W = c.W;
            c.Paint(m, (x, y) =>
            {
                // light from the sun's side: the edge facing it glows
                float lean = MathF.Sign(sx - x);
                int xs = Math.Clamp(x + (int)(lean * 5 * u), 0, W - 1);
                float edge = Math.Max(0, blur.A[y * W + x] - blur.A[y * W + xs]) * 3;
                return Lerp(col, gold, M.Clamp01(edge) * .55f);
            });
        }

        static void Grass(Canvas c, Random r, Noise n, float sx, float u, Live? live)
        {
            int W = c.W, H = c.H;
            var dark = new Mask(W, H);
            var lit = new Mask(W, H);
            var sway = live != null ? new Mask(W, H) : null;
            float wind = r.Range(-.3f, .3f);
            int count = (int)(W / (1.8f * u));
            for (int i = 0; i < count; i++)
            {
                float x = r.Range(-20 * u, W + 20 * u);
                float clump = n.At(x / (90 * u) + 5) * .5f + .6f;
                float h = r.Range(30, 170) * u * clump;
                if (h < 15 * u) continue;
                float lean = (wind + r.Range(-.18f, .18f)) * h;
                var pts = new List<(float, float)>();
                for (int k = 0; k <= 8; k++)
                {
                    float t = k / 8f;
                    pts.Add((x + lean * MathF.Pow(t, 1.7f), H + 6 * u - h * t));
                }
                float w = r.Range(2.4f, 4.2f) * u;
                dark.Stroke(pts, w, .5f * u);
                sway?.StrokeRamp(pts, w, .5f * u, 0, 1);
                if (r.Chance(.35f))
                {
                    var tip = pts.GetRange(4, 5);
                    lit.Stroke(tip, w * .45f, .3f * u, .8f);
                }
                if (r.Chance(.08f))
                {
                    var (tx, ty) = pts[^1];
                    dark.Ellipse(tx, ty - 6 * u, 2.2f * u, 7 * u, u);
                }
            }
            c.Paint(dark, (x, y) => Lerp(Hex("#45321F"), Hex("#75603A"), M.Smooth(H, H - 170 * u, y)), .96f);
            c.Paint(lit, Hex("#F0B06E"), .55f);

            // a scatter of wildflowers in the grass
            var flowers = new[] { Hex("#F2C46A"), Hex("#E99A7A"), Hex("#F6E3C2") };
            foreach (var col in flowers)
            {
                var fm = new Mask(W, H);
                int fc = (int)(W / (75 * u));
                for (int i = 0; i < fc; i++)
                {
                    float x = r.Range(0, W), y = H - r.Range(8, 85) * u;
                    float fr = r.Range(1.6f, 3.2f) * u * (1 + (y - (H - 85 * u)) / (85 * u) * .6f);
                    fm.Disc(x, y, fr, u);
                    sway?.Disc(x, y, fr + u, u, .25f);
                }
                c.Paint(fm, col, .9f);
                if (live != null) dark.Union(fm);
            }
            if (live != null) live.Sprites["grass"] = (dark.Union(lit), sway, false);
        }

        /// <summary>Soft, sideways brush marks through everything, so it reads as paint rather than a render.</summary>
        static void Brushwork(Canvas c, Noise n, float u)
        {
            c.Shade((x, y, col) =>
            {
                float k = 1 + .022f * n.Fbm(x / (34 * u) + 9, y / (7 * u), 3);
                return col * k;
            });
        }
    }
}
