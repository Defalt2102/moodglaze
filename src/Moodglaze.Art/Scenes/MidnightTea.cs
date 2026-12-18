using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Midnight Tea, in flat gouache like an old travel poster: a big moon, a village across
    /// the lake with a few windows still lit, and their light wobbling on the water.
    /// </summary>
    static class MidnightTea
    {
        static readonly Rgb Cream = Hex("#F3E2B4");
        static readonly Rgb Amber = Hex("#F2B95E");

        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 13);
            var n = new Noise(seed + 300);
            var paper = new Paper(seed, c.U);
            float u = c.U;
            int W = c.W, H = c.H;

            float shore = H * r.Range(.6f, .64f);
            var sky = new Ramp((0, Hex("#121731")), (.45f, Hex("#1F2753")), (.8f, Hex("#2F3A6E")), (1, Hex("#45467A")));
            c.Vertical(sky, 0, shore);

            float mx = W * (r.Chance(.5f) ? r.Range(.18f, .38f) : r.Range(.62f, .82f));
            float my = H * r.Range(.17f, .27f), mr = r.Range(46, 58) * u;

            Live.Animated(live, c, () => Stars(c, r, n, shore, mx, my, mr, u, live));
            if (live != null)
            {
                live.Info["moon"] = new[] { mx, my, mr };
                live.Info["shore"] = shore;
                live.Info["cream"] = Cream.ToString();
                live.Info["amber"] = Amber.ToString();
            }

            // flat halos, like rings of thinned paint
            c.Paint(new Mask(W, H).Disc(mx, my, mr * 3.4f, 1.5f * u), Cream, .035f);
            c.Paint(new Mask(W, H).Disc(mx, my, mr * 2.2f, 1.5f * u), Cream, .05f);
            Gouache.Shape(c, new Mask(W, H).Disc(mx, my, mr, u), Cream, n, .8f);
            var craters = new Mask(W, H);
            for (int i = 0; i < 5; i++)
            {
                float a = r.Range(0, 6.28f), d = r.Range(0, mr * .6f);
                craters.Disc(mx + MathF.Cos(a) * d, my + MathF.Sin(a) * d, r.Range(.1f, .22f) * mr, u);
            }
            craters.Times(new Mask(W, H).Disc(mx, my, mr * .95f, u));
            c.Paint(craters, Hex("#E2CC97"), .6f);

            Live.Animated(live, c, () => Clouds(c, r, n, mx, my, mr, shore, u, live));
            var land = live != null ? Mask.FromFunc(W, H, (x, y) => y >= shore ? 1 : 0) : null;

            // hills across the lake
            var hillCols = new[] { Hex("#2A3362"), Hex("#1F2754") };
            Mask? villageHill = null;
            float[]? villageTop = null;
            var hillMasks = new List<(Mask m, Rgb col)>();
            for (int k = 0; k < 2; k++)
            {
                var hn = new Noise(seed * 29 + k);
                float baseY = shore - (k == 0 ? 70 : 20) * u, amp = (k == 0 ? 110 : 80) * u;
                var top = Skyline.Make(W, x => baseY - amp * (hn.Fbm(x / ((k == 0 ? 520 : 380) * u), 3) + .5f));
                var trees = (float[])top.Clone();
                for (float x = 0; x < W; x += r.Range(9, 20) * u)
                {
                    if (hn.At(x / (200 * u) + 3) < .1f) continue;
                    float h = r.Range(14, 24) * u * (k == 0 ? .7f : 1);
                    float gy = Skyline.At(top, x) + 3 * u;
                    Skyline.Raise(trees, x, h, dx => Skyline.Round(dx, h, h * 1.1f, 0) is float f ? gy - f : null);
                }
                var m = new Mask(W, H).Band(trees, Skyline.Make(W, _ => shore + 1));
                Gouache.Shape(c, m, hillCols[k], n, 1.2f);
                hillMasks.Add((m, hillCols[k]));
                land?.Union(m);
                if (k == 1) { villageHill = m; villageTop = top; }
            }

            var lights = Village(c, r, n, villageTop!, shore, W * r.Range(.2f, .8f), u);

            if (land != null) live!.Masks["land"] = land;
            if (live != null) live.Info["windows"] = lights.ConvertAll(l => new[] { l.x, l.y, 5 * u });
            Lake(c, r, n, hillMasks, lights, mx, my, mr, shore, u, live);
            NearShore(c, r, n, u, live, shore);

            // matte gouache: brush drag and a dry paper tooth
            c.Shade((x, y, col) => col * (1 + .03f * n.Fbm(x / (260 * u), y / (6 * u), 3) + paper.Tooth(x, y) * .025f));
            c.Vignette(.3f, Hex("#5A5A8A"), .5f);
            c.Grain(.025f, seed);
        }

        static void Stars(Canvas c, Random r, Noise n, float shore, float mx, float my, float mr, float u, Live? live)
        {
            int W = c.W;
            var dots = new Mask(W, c.H);
            var list = new List<float[]>();
            var big = new List<float[]>();
            if (live != null) { live.Info["stars"] = list; live.Info["sparkles"] = big; }
            int count = (int)(W * shore / (2600 * u * u));
            for (int i = 0; i < count; i++)
            {
                float x = r.Range(0, W), y = MathF.Pow(r.F(), 1.3f) * shore * .85f;
                if (MathF.Abs(x - mx) < mr * 1.6f && MathF.Abs(y - my) < mr * 1.6f) continue;
                float sr = r.Range(.9f, 2.3f) * u, sa = r.Range(.45f, 1);
                dots.Disc(x, y, sr, .8f * u, sa);
                list.Add(new[] { x, y, sr, sa });
            }
            c.Paint(dots, Cream, .9f);

            var sparkles = new Mask(W, c.H);
            int bigCount = r.Next(6, 11);
            for (int i = 0; i < bigCount; i++)
            {
                float x = r.Range(0, W), y = r.Range(.04f, .45f) * shore;
                if (MathF.Abs(x - mx) < mr * 2.5f && MathF.Abs(y - my) < mr * 2.5f) continue;
                float s = r.Range(6, 12) * u, w = s * .18f;
                big.Add(new[] { x, y, s });
                sparkles.Polygon(Pts.Of((x, y - s), (x + w, y - w), (x + s, y), (x + w, y + w), (x, y + s), (x - w, y + w), (x - s, y), (x - w, y - w)));
            }
            c.Paint(sparkles, Cream);
        }

        static void Clouds(Canvas c, Random r, Noise n, float mx, float my, float mr, float shore, float u, Live? live)
        {
            int W = c.W, H = c.H;
            int count = r.Next(2, 4);
            var list = new List<Dictionary<string, object>>();
            if (live != null) live.Info["clouds"] = list;
            for (int k = 0; k < count; k++)
            {
                var puffList = new List<float[]>();
                float cx = r.Range(.05f, .95f) * W;
                float cy = r.Range(.16f, .48f) * shore;
                if (MathF.Abs(cy - my) < mr * 1.2f) cy += mr * 2.2f;
                float len = r.Range(260, 480) * u;
                var body = new Mask(W, H);
                var rim = new Mask(W, H);
                int puffs = r.Next(6, 10);
                float bandH = 22 * u;
                list.Add(new Dictionary<string, object> { ["x"] = cx, ["y"] = cy, ["len"] = len, ["band"] = bandH, ["puffs"] = puffList });
                body.Ellipse(cx, cy, len / 2 + 10 * u, bandH, u);
                rim.Ellipse(cx, cy - 3.5f * u, len / 2 + 10 * u, bandH, u);
                for (int i = 0; i < puffs; i++)
                {
                    float t = (i + .5f) / puffs;
                    float px = cx - len / 2 + t * len + r.Range(-8, 8) * u;
                    float pr = (MathF.Sin(t * MathF.PI) * .75f + .35f) * r.Range(32, 52) * u;
                    float py = cy - pr * .45f;
                    body.Disc(px, py, pr, u);
                    puffList.Add(new[] { px - cx, py - cy, pr });
                    rim.Disc(px, py - 3.5f * u, pr, u);
                }
                var flat = new Mask(W, H).Polygon(Pts.Rect(cx - len, cy - 400 * u, len * 2, 400 * u));
                body.Times(flat); rim.Times(flat);
                Gouache.Shape(c, rim, Hex("#4C5893"), n, 1f);
                Gouache.Shape(c, body, Hex("#2C3667"), n, 1f);
            }
        }

        static List<(float x, float y)> Village(Canvas c, Random r, Noise n, float[] hill, float shore, float vx, float u)
        {
            int W = c.W, H = c.H;
            var lights = new List<(float, float)>();
            var bodies = new[] { Hex("#1A2148"), Hex("#232A56"), Hex("#2B2E5D"), Hex("#2F2A55"), Hex("#1E2A52") };
            float span = r.Range(320, 520) * u;
            var houses = new List<(float x, float gy, float w, float h, bool tower)>();
            int count = (int)(span / (24 * u));
            for (int i = 0; i < count; i++)
            {
                float x = vx + r.Range(-span / 2, span / 2);
                float top = Skyline.At(hill, x);
                float gy = M.Lerp(shore + 2 * u, top + 26 * u, MathF.Pow(r.F(), 1.4f) * .8f);
                if (gy < top + 22 * u) gy = top + 22 * u;
                houses.Add((x, gy, r.Range(18, 34) * u, r.Range(16, 30) * u, false));
            }
            houses.Add((vx + r.Range(-span / 4, span / 4), shore - r.Range(18, 40) * u, 15 * u, r.Range(62, 84) * u, true));
            houses.Sort((a, b) => a.gy.CompareTo(b.gy));

            foreach (var (x, gy, w, h, tower) in houses)
            {
                var col = bodies[r.Next(bodies.Length)];
                var body = new Mask(W, H).Polygon(Pts.Rect(x - w / 2, gy - h, w, h + 6 * u));
                float rh = tower ? h * .45f : r.Range(.35f, .6f) * w;
                var roof = new Mask(W, H).Polygon(Pts.Of((x - w / 2 - 2 * u, gy - h + .5f), (x, gy - h - rh), (x + w / 2 + 2 * u, gy - h + .5f)));
                Gouache.Shape(c, body, col, n, .6f, .03f);
                Gouache.Shape(c, roof, col.Darker(.25f), n, .6f, .03f);

                var win = new Mask(W, H);
                int cols = tower ? 1 : Math.Max(1, (int)(w / (11 * u)));
                int rows = tower ? 2 : h > 24 * u ? 2 : 1;
                float ws = tower ? 4.5f * u : 5 * u;
                for (int a = 0; a < cols; a++)
                    for (int b = 0; b < rows; b++)
                    {
                        if (!r.Chance(tower ? .8f : .55f)) continue;
                        float wx = x - w / 2 + (a + .5f) * w / cols, wy = gy - h + (b + .45f) * h / (rows + .3f);
                        win.Polygon(Pts.Rect(wx - ws / 2, wy - ws * .6f, ws, ws * 1.2f));
                        lights.Add((wx, wy));
                    }
                c.Paint(win, Amber);
            }
            foreach (var (lx, ly) in lights) c.Glow(lx, ly, 18 * u, Amber, .22f, 2f, Blend.Screen);
            return lights;
        }

        static void Lake(Canvas c, Random r, Noise n, List<(Mask m, Rgb col)> hills, List<(float x, float y)> lights,
            float mx, float my, float mr, float shore, float u, Live? live)
        {
            int W = c.W, H = c.H;
            var water = Mask.FromFunc(W, H, (x, y) => y >= shore ? 1 : 0);
            c.Paint(water, (x, y) => Lerp(Hex("#2A3466"), Hex("#19214A"), M.Smooth(shore, H, y)));

            // the far hills, upside down and dimmed
            foreach (var (m, col) in hills)
            {
                var mirrored = Mask.FromFunc(W, H, (x, y) =>
                {
                    if (y < shore) return 0;
                    int sy = (int)(2 * shore - y);
                    if (sy < 0) return 0;
                    float wob = n.At(y / (3 * u)) * 3 * u;
                    int sx = Math.Clamp((int)(x + wob), 0, W - 1);
                    return m[sx, sy];
                });
                c.Paint(mirrored, col.Darker(.15f), .55f);
            }

            // the flat strokes a gouache painter uses for still water
            var strokes = new Mask(W, H);
            int sc = (int)(W / (14 * u));
            for (int i = 0; i < sc; i++)
            {
                float y = shore + MathF.Pow(r.F(), 1.4f) * (H - shore);
                float x = r.Range(0, W), len = r.Range(30, 160) * u * (.5f + (y - shore) / (H - shore));
                strokes.Line(x, y, x + len, y, r.Range(1.2f, 2.8f) * u);
            }
            c.Paint(strokes, Hex("#3A4782"), .45f);

            // the moon's path
            var path = new Mask(W, H);
            for (int i = 0; i < 46; i++)
            {
                float t = MathF.Pow(i / 45f, 1.2f);
                float y = shore + 6 * u + t * (H - shore) * .8f;
                float spread = mr * (.3f + t * 1.5f);
                float x = mx + r.Range(-spread, spread) * .6f;
                float len = r.Range(.4f, 1.3f) * spread;
                path.Line(x - len / 2, y, x + len / 2, y, r.Range(1.6f, 3.4f) * u * (1 + t));
            }
            if (live != null) live.Animated(c, () => c.Paint(path, Cream, .68f));
            else c.Paint(path, Cream, .68f);

            // window light wobbling straight down
            var glints = new Mask(W, H);
            foreach (var (lx, ly) in lights)
            {
                float top = shore + (shore - ly) * .9f;
                for (int k = 0; k < 4; k++)
                {
                    float y = top + k * r.Range(5, 9) * u;
                    float len = r.Range(3, 8) * u;
                    float x = lx + r.Range(-2.5f, 2.5f) * u;
                    glints.Line(x - len / 2, y, x + len / 2, y, 1.8f * u, 1 - k * .2f);
                }
            }
            if (live != null) live.Animated(c, () => c.Paint(glints, Amber, .8f));
            else c.Paint(glints, Amber, .8f);
        }

        static void NearShore(Canvas c, Random r, Noise n, float u, Live? live, float shore)
        {
            int W = c.W, H = c.H;
            var hn = new Noise(r.Next());
            float baseY = H - r.Range(70, 110) * u;
            var top = Skyline.Make(W, x => baseY - 40 * u * (hn.Fbm(x / (300 * u), 3) + .5f));

            var bank = new Mask(W, H).Band(top);

            // a few round trees on one side, black against the water
            bool left = r.Chance(.5f);
            int trees = r.Next(2, 4);
            for (int i = 0; i < trees; i++)
            {
                float x = left ? r.Range(20, 280) * u : W - r.Range(20, 280) * u;
                float h = r.Range(150, 260) * u, w = h * r.Range(.42f, .55f);
                float gy = Skyline.At(top, x) + 8 * u;
                float cy = gy - h + w * .55f;
                bank.Line(x, gy, x + r.Range(-6, 6) * u, cy, Math.Max(4 * u, w * .07f));
                for (int k = 0; k < 7; k++)
                {
                    float a = r.Range(0, 6.283f), d = r.Range(.1f, .34f) * w;
                    float br = w * r.Range(.24f, .36f);
                    bank.Ellipse(x + MathF.Cos(a) * d, cy + MathF.Sin(a) * d * 1.2f, br, br * 1.05f, u);
                }
            }
            Gouache.Shape(c, bank, Hex("#0F1430"), n, 1.4f);
            if (live != null) live.Masks["water"] = Mask.FromFunc(W, H, (x, y) => y >= shore + 2 * u ? 1 - bank.A[y * W + x] : 0);

            var reeds = new Mask(W, H);
            var sway = live != null ? new Mask(W, H) : null;
            int rc = (int)(W / (9 * u));
            for (int i = 0; i < rc; i++)
            {
                float x = r.Range(0, W);
                if (hn.At(x / (180 * u)) < -.1f) continue;
                float y = Skyline.At(top, x) + 6 * u;
                float h = r.Range(20, 70) * u, lean = r.Range(-.2f, .2f) * h;
                var pts = Pts.Quad((x, y), (x + lean * .3f, y - h * .6f), (x + lean, y - h), 6);
                reeds.Stroke(pts, 2.4f * u, .6f * u);
                sway?.StrokeRamp(pts, 2.4f * u, .6f * u, 0, h / (70 * u));
                if (r.Chance(.12f))
                {
                    reeds.Ellipse(x + lean, y - h - 4 * u, 2.4f * u, 7 * u, u);
                    sway?.Ellipse(x + lean, y - h - 4 * u, 3.4f * u, 8 * u, u, h / (70 * u));
                }
            }
            Live.Moving(live, c, () => c.Paint(reeds, Hex("#0F1430")));
            if (live != null) live.Sprites["reeds"] = (reeds, sway, false);
        }
    }
}
