using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Forest Hush, in cut paper: ridge after ridge of firs stacked like a diorama,
    /// mist between the layers, a pale sun and a few fireflies close by.
    /// </summary>
    static class ForestHush
    {
        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 9);
            var n = new Noise(seed + 200);
            var paper = new Paper(seed, c.U);
            float u = c.U;
            int W = c.W, H = c.H;

            float sx = W * r.Range(.3f, .7f), sy = H * r.Range(.24f, .34f);
            var glowCol = Hex("#EEF0D8");
            var sky = new Ramp((0, Hex("#3E5249")), (.3f, Hex("#7E937F")), (.55f, Hex("#C2CDB0")), (.75f, Hex("#DCE1C6")), (1, Hex("#DCE1C6")));
            c.Vertical(sky, 0, H);
            c.Glow(sx, sy, 900 * u, glowCol, .55f, 2.2f);
            c.Shade((x, y, col) => col * (1 + paper.Fibre(x, y) * .03f + paper.Cloud(x, y) * .03f));

            // a paper sun, and the faint rings of a second sheet behind it
            var halo = new Mask(W, H).Disc(sx, sy, 92 * u, u);
            PaperCut.Layer(c, halo, Lerp(glowCol, Hex("#C9D3B5"), .25f), paper, .12f, 8, 3, .05f);
            var sun = new Mask(W, H).Disc(sx, sy, 58 * u, u);
            PaperCut.Layer(c, sun, Hex("#F7F4E2"), paper, .25f, 8, 4, .06f);

            var land = live != null ? new Mask(W, H) : null;
            var mists = new List<float[]>();
            if (live != null)
            {
                live.Info["sun"] = new[] { sx, sy, 58 * u };
                live.Info["fog"] = "#DDE3CB";
                live.Info["firefly"] = "#F4E8A6";
                live.Info["mists"] = mists;
            }
            int layers = 6;
            var near = Hex("#17241E");
            var far = Hex("#B4C2A6");
            var fog = Hex("#DDE3CB");
            Mask? last = null;
            float lastBase = 0;
            for (int i = 0; i < layers; i++)
            {
                float t = i / (float)(layers - 1);
                var col = Lerp(far, near, MathF.Pow(t, 1.25f));
                col = Lerp(col, Hex("#6F7C55"), MathF.Sin(t * MathF.PI) * .15f);

                float baseY = H * (.5f + .42f * MathF.Pow(t, 1.15f));
                float amp = (35 + 80 * t) * u;
                float wl = (360 + 460 * t) * u;
                var hn = new Noise(seed * 19 + i);
                var ground = Skyline.Make(W, x => baseY - amp * (hn.Fbm(x / wl, 3) + .5f));
                var top = (float[])ground.Clone();

                float treeH = (34 + 190 * t * t) * u;
                float gap = (5 + 20 * t) * u;
                for (float x = r.Range(0, 1) * gap; x < W + treeH; x += gap * r.Range(.5f, 1.3f))
                {
                    if (t < .5f && hn.At(x / (420 * u) + 9) < -.42f) { x += treeH * .4f; continue; }
                    float h = treeH * r.Range(.6f, 1.3f), w = h * r.Range(.36f, .46f);
                    float gy = Skyline.At(ground, x) + h * .1f;
                    int tiers = h < 60 * u ? 4 : h < 140 * u ? 5 : 7;
                    Skyline.Raise(top, x, w / 2, dx => Skyline.Fir(dx, h, w, tiers, .32f) is float f ? gy - f : null);
                }

                // mist pooled in the valley in front of what's already there
                if (last != null)
                {
                    float y0 = lastBase - 40 * u, y1 = baseY + 20 * u;
                    var mn = new Noise(seed * 23 + i);
                    var mist = Mask.FromFunc(W, H, (x, y) =>
                    {
                        float v = M.Smooth(y0 - 120 * u, y1, y + mn.Fbm(x / (300 * u), y / (80 * u), 3) * 50 * u);
                        return v;
                    });
                    c.Paint(mist, fog, .32f - .1f * t);
                }

                var mask = new Mask(W, H).Band(top);
                land?.Union(mask);
                if (live != null)
                {
                    mists.Add(new[] { i, (last != null ? lastBase : baseY - 120 * u) - 60 * u, baseY + 20 * u });
                    if (i >= 2) live.Sprites[$"layer{i}"] = (mask, null, true);
                    if (i == layers - 2) live.Info["fireflyTop"] = baseY - 60 * u;
                }
                PaperCut.Layer(c, mask, col, paper, .18f + .14f * t, 5 + 7 * t, 2 + 3 * t, .1f + .06f * (1 - t),
                    (x, y) => col.Darker(M.Smooth(baseY - amp, baseY + 200 * u, y) * .14f));
                last = mask; lastBase = baseY;

                if (i == 1) Live.Animated(live, c, () => Rays(c, r, n, sx, sy, u, live));
                if (i >= layers - 2) Live.Animated(live, c, () => Fireflies(c, r, mask, baseY, u, i == layers - 1 ? 9 : 6));
            }

            if (land != null) live!.Masks["land"] = land;
            Live.Moving(live, c, () => Ferns(c, r, paper, u, Hex("#22342A"), live));

            c.Vignette(.42f, Hex("#5A6A58"), .45f);
            c.Grain(.03f, seed);
        }

        static void Rays(Canvas c, Random r, Noise n, float sx, float sy, float u, Live? live)
        {
            int W = c.W, H = c.H;
            float baseAng = MathF.PI / 2 + r.Range(-.35f, .35f);
            if (live != null) live.Info["rays"] = new Dictionary<string, object> { ["angle"] = baseAng, ["color"] = "#F3F2DC" };
            var m = Mask.FromFunc(W, H, (x, y) =>
            {
                if (y < sy) return 0;
                float ang = MathF.Atan2(y - sy, x - sx);
                float d = ang - baseAng;
                float spread = MathF.Exp(-d * d / .35f);
                float ray = M.Smooth(.25f, .75f, n.At(ang * 6 + 4) * .5f + .5f);
                float dist = MathF.Sqrt((x - sx) * (x - sx) + (y - sy) * (y - sy));
                return ray * spread * M.Smooth(60 * u, 200 * u, dist) * MathF.Exp(-dist / (900 * u));
            });
            m.Blur(6 * u);
            c.Paint(m, Hex("#F3F2DC"), .22f, Blend.Screen);
        }

        static void Fireflies(Canvas c, Random r, Mask layer, float baseY, float u, int count)
        {
            int W = c.W, H = c.H;
            for (int i = 0; i < count; i++)
            {
                float x = r.Range(0, W), y = r.Range(baseY - 60 * u, H - 20 * u);
                int xi = Math.Clamp((int)x, 0, W - 1), yi = Math.Clamp((int)y, 0, H - 1);
                if (layer[xi, yi] < .5f) continue;
                c.Glow(x, y, r.Range(22, 40) * u, Hex("#F4E8A6"), .55f, 2.4f, Blend.Add);
                c.Paint(new Mask(W, H).Disc(x, y, r.Range(1.4f, 2.4f) * u, u), Hex("#FFF6C8"));
            }
        }

        /// <summary>Fronds cut from the darkest sheet, curling in from the bottom corners.</summary>
        static void Ferns(Canvas c, Random r, Paper paper, float u, Rgb col, Live? live)
        {
            int W = c.W, H = c.H;
            var m = new Mask(W, H);
            int clumps = r.Next(2, 4);
            for (int k = 0; k < clumps; k++)
            {
                bool left = k % 2 == 0;
                float bx = left ? r.Range(-40, 160) * u : W - r.Range(-40, 160) * u;
                int fronds = r.Next(3, 5);
                for (int f = 0; f < fronds; f++)
                {
                    float len = r.Range(220, 380) * u;
                    float ang = (left ? -1 : 1) * r.Range(.15f, .8f) - MathF.PI / 2 * (left ? -1 : 1) * 0;
                    float dirX = MathF.Sin(ang), dirY = -MathF.Cos(ang);
                    float curl = (left ? 1 : -1) * r.Range(.3f, .9f);
                    var spine = new List<(float, float)>();
                    float x = bx + r.Range(-30, 30) * u, y = H + 10 * u;
                    for (int s = 0; s <= 16; s++)
                    {
                        float t = s / 16f;
                        float a = ang + curl * t * t;
                        spine.Add((x + MathF.Sin(a) * len * t, y - MathF.Cos(a) * len * t));
                    }
                    m.Stroke(spine, 7 * u, 2 * u);
                    for (int s = 2; s < 16; s++)
                    {
                        float t = s / 16f;
                        var (px, py) = spine[s];
                        var (qx, qy) = spine[s + 1];
                        float tx = qx - px, ty = qy - py, tl = MathF.Sqrt(tx * tx + ty * ty);
                        tx /= tl; ty /= tl;
                        float leaf = (1 - t * .8f) * 62 * u + 10 * u;
                        foreach (float side in new[] { -1f, 1f })
                        {
                            float nx = -ty * side, ny = tx * side;
                            float ex = px + (nx * .85f + tx * .5f) * leaf, ey = py + (ny * .85f + ty * .5f) * leaf;
                            var leafPts = Pts.Of((px, py), (px + nx * leaf * .3f + tx * leaf * .45f, py + ny * leaf * .3f + ty * leaf * .45f), (ex, ey),
                                (px + nx * leaf * .55f + tx * leaf * .1f, py + ny * leaf * .55f + ty * leaf * .1f));
                            m.Polygon(leafPts);
                        }
                    }
                }
            }
            PaperCut.Layer(c, m, col, paper, .55f, 14, 7, .05f);
            if (live != null)
            {
                // the fronds and their paper shadow move together; they sway more towards their tips
                var shape = m.Clone().Blur(10 * u).Scale(1.6f).Map((x, y, v) => Math.Min(1, v)).Union(m);
                var sway = Mask.FromFunc(W, H, (x, y) => M.Clamp01((H - y) / (380 * u)));
                live.Sprites["ferns"] = (shape, sway, false);
            }
        }
    }
}
