using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Slow Sunday, in watercolour: a peach sky over a pale sea, a headland with its lighthouse,
    /// one small sail, and dune grass in front. Clouds, sun and sparkle are bare paper left unpainted.
    /// </summary>
    static class SlowSunday
    {
        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 21);
            var n = new Noise(seed + 500);
            var paper = new Paper(seed, c.U);
            float u = c.U;
            int W = c.W, H = c.H;
            var sheet = Hex("#F8F1E6");
            Watercolour.Sheet(c, sheet, paper);

            float horizon = H * r.Range(.55f, .6f);
            float shore = horizon + r.Range(170, 210) * u;
            bool headLeft = r.Chance(.5f);
            float sx = W * (headLeft ? r.Range(.55f, .8f) : r.Range(.2f, .45f));
            float sy = horizon - r.Range(60, 110) * u, sr = 40 * u;

            // sky, with clouds and sun left as paper
            var cn = new Noise(seed * 37);
            var sky = Mask.FromFunc(W, H, (x, y) =>
            {
                if (y > horizon + 4 * u) return 0;
                float cloud = M.Smooth(.05f, .35f, cn.Fbm(x / (380 * u), y / (120 * u), 5) + (y / horizon - .45f) * .25f);
                float dx = x - sx, dy = y - sy;
                float sun = 1 - M.Smooth(sr - u, sr + u, MathF.Sqrt(dx * dx + dy * dy));
                return M.Clamp01(1 - (live != null ? 0 : cloud * .9f) - sun);
            });
            Watercolour.Wash(c, sky, Hex("#F2B99B"), .75f, paper, seed + 1, WashStyle.Wet,
                (x, y) => .3f + .55f * (1 - M.Smooth(0, horizon, y)));
            var upper = Mask.FromFunc(W, H, (x, y) => y < horizon * .75f ? sky.A[y * W + x] * (1 - y / (horizon * .75f)) : 0);
            Watercolour.Wash(c, upper, Hex("#CDB3CB"), .55f, paper, seed + 2, WashStyle.Wet);
            // a warm blush about the sun
            var blush = Mask.FromFunc(W, H, (x, y) =>
            {
                float dx = x - sx, dy = (y - sy) * 1.6f;
                return y < horizon ? MathF.Exp(-(dx * dx + dy * dy) / (300 * 300 * u * u)) : 0;
            });
            Watercolour.Wash(c, blush, Hex("#F7D79A"), .7f, paper, seed + 3, WashStyle.Wet);
            // soft grey-violet undersides on the clouds
            var undersides = Mask.FromFunc(W, H, (x, y) =>
            {
                if (y > horizon) return 0;
                float a = cn.Fbm(x / (380 * u), y / (120 * u), 5) + (y / horizon - .45f) * .25f;
                float b = cn.Fbm(x / (380 * u), (y - 22 * u) / (120 * u), 5) + ((y - 22 * u) / horizon - .45f) * .25f;
                return M.Smooth(.05f, .3f, a) * (1 - M.Smooth(.05f, .3f, b)) * .9f;
            });
            Live.Animated(live, c, () => Watercolour.Wash(c, undersides, Hex("#C7AAB4"), .4f, paper, seed + 4, WashStyle.Wet));

            var bn = new Noise(seed * 43);
            var beachTop = Skyline.Make(W, x => shore - 22 * u * bn.Fbm(x / (260 * u), 3) - 10 * u * MathF.Sin(x / (W * .18f) + seed));
            var wl = new float[W];
            for (int x = 0; x < W; x++) wl[x] = Skyline.At(beachTop, x + .5f) + 3 * u;

            // the sea, sparkle reserved under the sun
            var sparkle = Mask.FromFunc(W, H, (x, y) =>
            {
                if (y < horizon || y > shore) return 0;
                float near = MathF.Exp(-MathF.Pow((x - sx) / ((60 + (y - horizon) * .9f) * u), 2));
                float v = n.Fbm(x / (40 * u), y / (2.5f * u), 3);
                return M.Smooth(.25f, .45f, v) * near;
            });
            var sea = Mask.FromFunc(W, H, (x, y) => y >= horizon && y < wl[x] ? 1 - sparkle.A[y * W + x] : 0);
            Watercolour.Wash(c, sea, Hex("#8FB9BB"), 1f, paper, seed + 5, new WashStyle { Soft = 1.5f, Wander = 3, Edge = .6f, Bloom = .25f },
                (x, y) => .55f + .7f * M.Smooth(horizon, shore, y));
            var deep = Mask.FromFunc(W, H, (x, y) => y >= horizon && y < horizon + 14 * u ? 1 - sparkle.A[y * W + x] : 0);
            Watercolour.Wash(c, deep, Hex("#6F9CA3"), .7f, paper, seed + 6, new WashStyle { Wander = 2, Soft = 2 });
            var ripples = new Mask(W, H);
            for (int i = 0; i < (int)(W / (16 * u)); i++)
            {
                float y = horizon + MathF.Pow(r.F(), 1.3f) * (shore - horizon);
                float x = r.Range(0, W), len = r.Range(20, 90) * u * (.4f + (y - horizon) / (shore - horizon));
                ripples.Line(x, y, x + len, y + r.Range(-1, 1) * u, r.Range(1f, 2f) * u, r.Range(.3f, .8f));
            }
            Live.Animated(live, c, () => Watercolour.Wash(c, ripples, Hex("#7FA8AD"), .45f, paper, seed + 7, WashStyle.Crisp));
            if (live != null)
            {
                live.Info["sun"] = new[] { sx, sy, sr };
                live.Info["horizon"] = horizon;
                live.Info["shore"] = shore;
                live.Info["sheet"] = "#FBF4EA";
                live.Info["clouds"] = new Dictionary<string, object> { ["under"] = "#C7AAB4", ["sx"] = 380 * u, ["sy"] = 120 * u, ["seed"] = seed % 997 };
                live.Info["ripple"] = "#7FA8AD";
                live.Info["foam"] = "#FBF7F0";
                int step = Math.Max(1, W / 240);
                var tops = new List<float>();
                for (int x = 0; x <= W; x += step) tops.Add(Skyline.At(beachTop, x));
                live.Info["beachStep"] = step;
                live.Info["beachTop"] = tops;
                live.Masks["water"] = Mask.FromFunc(W, H, (x, y) => y >= horizon && y < wl[x] ? 1 : 0);
            }

            var land = Headland(c, r, n, paper, headLeft, horizon, seed, u, live);
            Boat(c, r, paper, headLeft, horizon, shore, seed, u, live);
            Live.Animated(live, c, () => Gulls(c, r, paper, horizon, seed, u, live));
            Beach(c, r, n, paper, beachTop, shore, seed, u, live, land);

            c.Shade((x, y, col) => col * (1 + paper.Tooth(x, y) * .025f));
            c.Vignette(.15f, Hex("#C9A38F"), .6f);
            c.Grain(.02f, seed);
        }

        static Mask Headland(Canvas c, Random r, Noise n, Paper paper, bool left, float horizon, int seed, float u, Live? live)
        {
            int W = c.W, H = c.H;
            float reach = r.Range(.26f, .38f) * W;
            float height = r.Range(130, 190) * u;
            var hn = new Noise(seed * 41);
            var top = Skyline.Make(W, x =>
            {
                float d = left ? x : W - x;
                if (d > reach) return H * 2;
                float t = d / reach;
                float profile = t < .7f ? 1 - t * .15f : (1 - (t - .7f) / .3f) * .9f;
                profile = MathF.Max(0, profile);
                return horizon + 8 * u - height * profile * (1 + hn.Fbm(x / (160 * u), 3) * .18f);
            });
            var land = new Mask(W, H).Band(top, Skyline.Make(W, _ => horizon + 2 * u));
            Watercolour.Wash(c, land, Hex("#D9A894"), 1f, paper, seed + 11, new WashStyle { Wander = 4, Edge = 1f });
            // the grassy cap
            var px = new float[W];
            for (int x = 0; x < W; x++) px[x] = Skyline.At(top, x + .5f);
            var grass = Mask.FromFunc(W, H, (x, y) => land.A[y * W + x] * (1 - M.Smooth(14 * u, 34 * u, y - px[x] + n.Fbm(x / (30 * u), 3) * 12 * u)));
            Watercolour.Wash(c, grass, Hex("#A9B08C"), 1.1f, paper, seed + 12, new WashStyle { Wander = 3, Edge = 1f });
            // shadowed cliff face towards the open sea
            var face = Mask.FromFunc(W, H, (x, y) =>
            {
                float d = left ? x : W - x;
                return land.A[y * W + x] * M.Smooth(reach * .55f, reach * .9f, d) * M.Smooth(px[x] + 20 * u, px[x] + 60 * u, y);
            });
            Watercolour.Wash(c, face, Hex("#B98579"), .8f, paper, seed + 13, new WashStyle { Wander = 6, Soft = 2 });

            // the lighthouse near the end of the headland
            float lx = left ? reach * .52f : W - reach * .52f;
            float ly = Skyline.At(top, lx) + 6 * u;
            float th = 96 * u, wb = 13 * u, wt = 9 * u;
            var tower = new Mask(W, H).Polygon(Pts.Of((lx - wb, ly), (lx - wt, ly - th), (lx + wt, ly - th), (lx + wb, ly)));
            c.Paint(tower, Hex("#FBF7F0"));
            Watercolour.Wash(c, tower.Clone().Times(Mask.FromFunc(W, H, (x, y) => x > lx ? 1 : 0)), Hex("#D7CBC4"), .5f, paper, seed + 14, WashStyle.Crisp);
            var bands = Mask.FromFunc(W, H, (x, y) =>
            {
                float t = (ly - y) / th;
                return (t > .25f && t < .4f) || (t > .62f && t < .77f) ? tower.A[y * W + x] : 0;
            });
            Watercolour.Wash(c, bands, Hex("#C9675A"), 1.2f, paper, seed + 15, new WashStyle { Wander = 1, Edge = .5f });
            var lamp = new Mask(W, H).Polygon(Pts.Rect(lx - wt * .8f, ly - th - 14 * u, wt * 1.6f, 14 * u));
            c.Paint(lamp, Hex("#F7E1A6"));
            var cap = new Mask(W, H).Polygon(Pts.Of((lx - wt * 1.15f, ly - th - 14 * u), (lx, ly - th - 28 * u), (lx + wt * 1.15f, ly - th - 14 * u)));
            cap.Line(lx - wt * 1.2f, ly - th, lx + wt * 1.2f, ly - th, 2.5f * u);
            Watercolour.Wash(c, cap, Hex("#5F5A63"), 1.3f, paper, seed + 16, WashStyle.Crisp);
            if (live != null) live.Info["lamp"] = new[] { lx, ly - th - 7 * u, wt };
            return land.Clone().Union(tower).Union(cap);
        }

        static void Boat(Canvas c, Random r, Paper paper, bool headLeft, float horizon, float shore, int seed, float u, Live? live)
        {
            int W = c.W, H = c.H;
            float bx = headLeft ? W * r.Range(.5f, .85f) : W * r.Range(.15f, .5f);
            float by = horizon + r.Range(26, 70) * u;
            float s = r.Range(.8f, 1.1f) * u;
            var hull = new Mask(W, H).Polygon(Pts.Of((bx - 30 * s, by - 7 * s), (bx + 34 * s, by - 7 * s), (bx + 24 * s, by + 3 * s), (bx - 24 * s, by + 3 * s)));
            var sail = new Mask(W, H).Polygon(Pts.Of((bx + 2 * s, by - 10 * s), (bx + 2 * s, by - 78 * s), (bx + 34 * s, by - 10 * s)));
            var jib = new Mask(W, H).Polygon(Pts.Of((bx - 2 * s, by - 10 * s), (bx - 2 * s, by - 66 * s), (bx - 26 * s, by - 10 * s)));
            var mast = new Mask(W, H).Line(bx, by - 8 * s, bx, by - 82 * s, 1.8f * s);
            Live.Moving(live, c, () =>
            {
                Watercolour.Wash(c, hull, Hex("#5A6172"), 1.2f, paper, seed + 21, WashStyle.Crisp);
                c.Paint(sail, Hex("#FCF8F1"));
                c.Paint(jib, Hex("#FCF8F1"));
                Watercolour.Wash(c, jib, Hex("#E3CFC4"), .6f, paper, seed + 22, WashStyle.Crisp);
                Watercolour.Wash(c, mast, Hex("#5A6172"), 1f, paper, seed + 23, WashStyle.Crisp);
            });
            // its reflection, broken by the water
            var refl = new Mask(W, H);
            for (int i = 0; i < 6; i++)
                refl.Line(bx - 20 * s + r.Range(-4, 4) * s, by + (6 + i * 4) * s, bx + 20 * s + r.Range(-4, 4) * s, by + (6 + i * 4) * s, 1.6f * s, 1 - i * .15f);
            Live.Moving(live, c, () => Watercolour.Wash(c, refl, Hex("#6E8492"), .6f, paper, seed + 24, WashStyle.Crisp));
            if (live != null)
            {
                live.Info["boat"] = new[] { bx, by, s };
                live.Sprites["boat"] = (hull.Clone().Union(sail).Union(jib).Union(mast).Grow(1.5f * s), null, false);
                live.Sprites["reflection"] = (refl.Clone().Grow(1.5f * s), null, false);
            }
        }

        static void Gulls(Canvas c, Random r, Paper paper, float horizon, int seed, float u, Live? live)
        {
            var m = new Mask(c.W, c.H);
            int count = r.Next(2, 5);
            float gx = r.Range(.2f, .8f) * c.W, gy = horizon * r.Range(.25f, .5f);
            if (live != null) live.Info["gulls"] = new Dictionary<string, object> { ["color"] = "#6D6E7C", ["count"] = count + 1, ["y0"] = horizon * .2f, ["y1"] = horizon * .6f, ["size"] = 12 * u };
            for (int i = 0; i < count; i++)
                m.Stroke(Pts.Bird(gx + r.Range(-140, 140) * u, gy + r.Range(-60, 60) * u, r.Range(9, 15) * u, r.Range(-.1f, .25f)), 2.4f * u, 1.6f * u);
            Watercolour.Wash(c, m, Hex("#6D6E7C"), 1.1f, paper, seed + 31, new WashStyle { Wander = 1.5f, WanderScale = 20, Edge = .4f });
        }

        static void Beach(Canvas c, Random r, Noise n, Paper paper, float[] top, float shore, int seed, float u, Live? live, Mask head)
        {
            int W = c.W, H = c.H;
            var sand = new Mask(W, H).Band(top);
            // foam along the water's edge, left as paper
            Watercolour.Wash(c, sand, Hex("#ECCFA8"), .9f, paper, seed + 41, new WashStyle { Wander = 5, Edge = 1.2f },
                (x, y) => .6f + .5f * M.Smooth(shore, H, y));
            var wet = Mask.FromFunc(W, H, (x, y) => sand.A[y * W + x] * (1 - M.Smooth(6 * u, 26 * u, y - Skyline.At(top, x))));
            Watercolour.Wash(c, wet, Hex("#C9AE95"), .6f, paper, seed + 42, new WashStyle { Wander = 6, Soft = 2 });
            var foam = new Mask(W, H);
            for (float x = 0; x < W; x += r.Range(20, 60) * u)
            {
                float y = Skyline.At(top, x) - 2 * u;
                float x2 = x + r.Range(30, 110) * u;
                foam.Line(x, y, x2, Skyline.At(top, x2) - 2 * u, r.Range(1.5f, 3f) * u);
            }
            Live.Animated(live, c, () => c.Paint(foam, Hex("#FBF7F0"), .85f));

            // a dune rising on one side, with marram grass
            bool left = r.Chance(.5f);
            var dn = new Noise(seed * 47);
            var dune = Skyline.Make(W, x =>
            {
                float d = left ? x : W - x;
                float t = d / (W * .55f);
                return H - 50 * u - MathF.Max(0, 1 - t) * 150 * u - 20 * u * dn.Fbm(x / (140 * u), 2);
            });
            var duneM = new Mask(W, H).Band(dune);
            if (live != null) live.Masks["land"] = head.Clone().Union(sand).Union(duneM);
            Watercolour.Wash(c, duneM, Hex("#E4BF94"), 1f, paper, seed + 43, new WashStyle { Wander = 4, Edge = 1.2f });
            var duneShade = Mask.FromFunc(W, H, (x, y) => duneM.A[y * W + x] * M.Smooth(Skyline.At(dune, x) + 10 * u, H, y));
            Watercolour.Wash(c, duneShade, Hex("#CDA07C"), .7f, paper, seed + 44, WashStyle.Wet);

            var grass = new Mask(W, H);
            var grass2 = new Mask(W, H);
            var sway = live != null ? new Mask(W, H) : null;
            int blades = (int)(W / (5 * u));
            for (int i = 0; i < blades; i++)
            {
                float x = r.Range(0, W);
                float clump = n.At(x / (70 * u) + 3);
                float gy = Skyline.At(dune, x) + r.Range(4, 18) * u;
                if (gy > H - 30 * u && clump < .1f) continue;
                if (clump < -.15f) continue;
                float h = r.Range(40, 120) * u * (.6f + clump), lean = r.Range(-.45f, .45f) * h;
                var pts = Pts.Quad((x, gy), (x + lean * .2f, gy - h * .6f), (x + lean, gy - h), 8);
                (r.Chance(.5f) ? grass : grass2).Stroke(pts, 3 * u, .5f * u);
                sway?.StrokeRamp(pts, 3 * u, .5f * u, 0, 1);
            }
            Live.Moving(live, c, () =>
            {
                Watercolour.Wash(c, grass, Hex("#93A06F"), 1.2f, paper, seed + 45, new WashStyle { Wander = 1, WanderScale = 15, Edge = .3f, Granulation = .2f });
                Watercolour.Wash(c, grass2, Hex("#6F7C54"), 1.2f, paper, seed + 46, new WashStyle { Wander = 1, WanderScale = 15, Edge = .3f, Granulation = .2f });
            });
            if (live != null) live.Sprites["grass"] = (grass.Clone().Union(grass2).Grow(u), sway, false);
        }
    }
}
