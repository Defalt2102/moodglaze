using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Rainy Window, in watercolour: a grey little town seen through wet glass. Each drop on the
    /// pane holds a tiny upside-down copy of the street; trails run where drops slid down.
    /// A mug of tea going cold on the sill.
    /// </summary>
    static class RainyWindow
    {
        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 17);
            var n = new Noise(seed + 400);
            var paper = new Paper(seed, c.U);
            float u = c.U;
            int W = c.W, H = c.H;

            Watercolour.Sheet(c, Hex("#F1EDE6"), paper);
            var full = Mask.FromFunc(W, H, (x, y) => 1);
            float horizon = H * r.Range(.5f, .56f);

            // a low, wet sky laid in two washes
            Watercolour.Wash(c, full, Hex("#9AA6B3"), 1.1f, paper, seed + 1, WashStyle.Wet,
                (x, y) => 1.3f - .7f * M.Smooth(0, horizon, y));
            var clouds = Mask.FromFunc(W, H, (x, y) => M.Smooth(-.1f, .4f, n.Fbm(x / (420 * u), y / (160 * u), 4)) * (1 - M.Smooth(horizon * .6f, horizon, y)));
            Watercolour.Wash(c, clouds, Hex("#7D8A9C"), .8f, paper, seed + 2, WashStyle.Wet);

            // far hills
            var hn = new Noise(seed * 31);
            var hills = Skyline.Make(W, x => horizon - 60 * u * (hn.Fbm(x / (400 * u), 3) + .6f));
            Watercolour.Wash(c, new Mask(W, H).Band(hills), Hex("#8E9DA3"), .9f, paper, seed + 3, new WashStyle { Soft = 3, Edge = .6f });

            // the town: rooftops and chimneys
            var lights = new List<(float x, float y, float s)>();
            var town = Town(c, r, horizon, lights, u);
            Watercolour.Wash(c, town, Hex("#62717B"), 1.15f, paper, seed + 4, new WashStyle { Soft = 1.5f, Edge = 1f, Wander = 4 });
            var treesM = new Mask(W, H);
            for (int i = 0; i < r.Next(2, 5); i++)
            {
                float tx = r.Range(0, W), ty = horizon + r.Range(20, 70) * u, ts = r.Range(50, 110) * u;
                for (int k = 0; k < 6; k++)
                    treesM.Disc(tx + r.Range(-.35f, .35f) * ts, ty - ts * .6f + r.Range(-.3f, .3f) * ts, ts * r.Range(.28f, .42f), u);
                treesM.Line(tx, ty - ts * .4f, tx, ty + 60 * u, 6 * u);
            }
            Watercolour.Wash(c, treesM, Hex("#56696A"), 1.1f, paper, seed + 5, new WashStyle { Soft = 2, Edge = 1f });

            // the wet street
            float street = horizon + r.Range(150, 190) * u;
            var road = Mask.FromFunc(W, H, (x, y) => y > street ? 1 : 0);
            Watercolour.Wash(c, road, Hex("#5E6B73"), 1.2f, paper, seed + 6, new WashStyle { Soft = 2 },
                (x, y) => .8f + .4f * M.Smooth(street, H, y));

            // lit windows, warm and reserved
            foreach (var (lx, ly, ls) in lights)
                c.Paint(new Mask(W, H).Polygon(Pts.Rect(lx - ls / 2, ly - ls * .6f, ls, ls * 1.2f)), Hex("#F2C77F"), .95f);
            var lamps = new List<(float x, float y)>();
            for (float x = r.Range(60, 260) * u; x < W; x += r.Range(320, 520) * u)
            {
                float ly = street - r.Range(90, 120) * u;
                var post = new Mask(W, H).Line(x, street + 20 * u, x, ly, 3.5f * u);
                Watercolour.Wash(c, post, Hex("#3F4A52"), 1.2f, paper, seed + (int)x, WashStyle.Crisp);
                lamps.Add((x, ly));
            }

            // the pane: the view through it softens, then the light blooms
            var clear = c.Clone();
            c.BlurAll(4 * u);
            foreach (var (lx, ly, ls) in lights)
            {
                c.Glow(lx, ly, r.Range(16, 30) * u, Hex("#FFCF85"), .55f, 1.2f, Blend.Screen);
                // the light smeared down the wet road
                if (r.Chance(.5f)) c.Glow(lx, street + (street - ly) * .5f, 26 * u, Hex("#F7C37A"), .25f, 1.5f, Blend.Screen, 3);
            }
            foreach (var (lx, ly) in lamps)
            {
                c.Glow(lx, ly, 130 * u, Hex("#FFD99C"), .35f, 2.2f, Blend.Screen);
                c.Glow(lx, ly, 22 * u, Hex("#FFF1D0"), .9f, 1.2f, Blend.Screen);
                c.Glow(lx, street + 60 * u, 40 * u, Hex("#F5C47E"), .3f, 1.6f, Blend.Screen, 4);
            }
            for (int i = 0; i < r.Next(6, 12); i++)
                c.Glow(r.Range(0, W), r.Range(horizon - 120 * u, street + 80 * u), r.Range(14, 34) * u, Hex("#D6DEE6"), r.Range(.15f, .3f), 1.1f, Blend.Screen);
            var sharp = c.Clone();
            // keep a little sharper copy of the lights for the drops to catch
            for (int i = 0; i < sharp.R.Length; i++)
            {
                sharp.R[i] = M.Lerp(sharp.R[i], clear.R[i], .7f);
                sharp.G[i] = M.Lerp(sharp.G[i], clear.G[i], .7f);
                sharp.B[i] = M.Lerp(sharp.B[i], clear.B[i], .7f);
            }

            // a grey wash of mood over the whole pane
            c.Shade((x, y, col) => Lerp(col, col * Hex("#B9C3CC"), .55f));

            if (live != null)
            {
                live.Images["view"] = sharp;
                live.Info["horizon"] = horizon;
                live.Info["street"] = street;
                live.Info["lamps"] = lamps.ConvertAll(l => new[] { l.x, l.y });
                live.Info["windows"] = lights.ConvertAll(l => new[] { l.x, l.y, l.s });
            }
            Live.Animated(live, c, () => Trails(c, sharp, r, n, u));
            Live.Animated(live, c, () => Drops(c, sharp, r, u));
            Sill(c, r, n, paper, seed, u, live);

            c.Shade((x, y, col) => col * (1 + paper.Tooth(x, y) * .03f + paper.Cloud(x, y) * .02f));
            c.Vignette(.35f, Hex("#7E8A96"), .5f);
            c.Grain(.025f, seed);
        }

        static Mask Town(Canvas c, Random r, float horizon, List<(float x, float y, float s)> lights, float u)
        {
            int W = c.W, H = c.H;
            var m = new Mask(W, H);
            float x = r.Range(-40, 0) * u;
            while (x < W)
            {
                float w = r.Range(60, 140) * u, h = r.Range(50, 120) * u;
                float gy = horizon + r.Range(60, 130) * u;
                float rh = w * r.Range(.25f, .5f);
                bool gable = r.Chance(.7f);
                if (gable) m.Polygon(Pts.Of((x, gy), (x, gy - h), (x + w / 2, gy - h - rh), (x + w, gy - h), (x + w, gy)));
                else m.Polygon(Pts.Rect(x, gy - h, w, h));
                if (r.Chance(.5f)) m.Polygon(Pts.Rect(x + w * r.Range(.15f, .7f), gy - h - rh * .9f, 10 * u, rh * .7f + 10 * u));
                int cols = (int)(w / (26 * u));
                int rows = (int)(h / (34 * u));
                for (int a = 0; a < cols; a++)
                    for (int b = 0; b < rows; b++)
                        if (r.Chance(.28f))
                            lights.Add((x + (a + .5f) * w / cols, gy - h + (b + .55f) * h / rows, r.Range(9, 13) * u));
                x += w + r.Range(-10, 30) * u;
            }
            return m;
        }

        /// <summary>Paths where drops ran down and wiped the pane clear.</summary>
        static void Trails(Canvas c, Canvas sharp, Random r, Noise n, float u)
        {
            int W = c.W, H = c.H;
            var m = new Mask(W, H);
            int count = (int)(W / (28 * u));
            for (int i = 0; i < count; i++)
            {
                float x = r.Range(0, W), y = r.Range(-.1f, .7f) * H;
                float len = r.Range(.1f, .5f) * H;
                float w = r.Range(2.5f, 6) * u;
                var pts = new List<(float, float)>();
                int steps = 30;
                float seedOff = r.Range(0, 100);
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float wig = n.At(seedOff + t * len / (60 * u)) * 9 * u;
                    pts.Add((x + wig, y + t * len));
                }
                m.Stroke(pts, w * .55f, w);
            }
            c.Paint(m, (x, y) => sharp.Get(y * W + x) * 1.02f, .85f);
            // a thin bright lip on one side of each trail
            var lip = m.Clone().Blur(1.2f * u);
            var lipEdge = Mask.FromFunc(W, H, (x, y) => Math.Max(0, lip.A[y * W + x] - lip.A[y * W + Math.Max(0, x - (int)(2 * u))]));
            c.Paint(lipEdge, Hex("#F2F5F8"), .35f, Blend.Screen);
        }

        /// <summary>Raindrops on the glass, each a little lens with the world upside down inside.</summary>
        static void Drops(Canvas c, Canvas sharp, Random r, float u)
        {
            int W = c.W, H = c.H;
            int count = (int)(W * H / (1300 * u * u));
            for (int i = 0; i < count; i++)
            {
                float big = MathF.Pow(r.F(), 3.8f);
                float rad = (1.6f + big * 13) * u;
                float cx = r.Range(0, W), cy = r.Range(0, H);
                Drop(c, sharp, cx, cy, rad, u);
            }
        }

        static void Drop(Canvas c, Canvas sharp, float cx, float cy, float rad, float u)
        {
            int W = c.W, H = c.H;
            float ry = rad * 1.12f;
            int x0 = Math.Max(0, (int)(cx - rad - 2)), x1 = Math.Min(W - 1, (int)(cx + rad + 2));
            int y0 = Math.Max(0, (int)(cy - ry - 2)), y1 = Math.Min(H - 1, (int)(cy + ry + 3 * u + 2));
            if (c.Muted) return;
            float zoom = 3.2f;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + .5f - cx) / rad, dy = (y + .5f - cy) / ry;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    int i = y * W + x;
                    // its shadow on the glass, just below
                    float sdy = (y + .5f - cy - rad * .35f) / ry;
                    float sd = MathF.Sqrt(dx * dx + sdy * sdy);
                    if (d > 1 && sd < 1.05f)
                    {
                        float k = (1 - M.Smooth(.75f, 1.05f, sd)) * .22f;
                        c.Set(i, c.Get(i) * (1 - k));
                        continue;
                    }
                    if (d > 1.02f) continue;
                    float cov = M.Clamp01((1 - d) * rad + .5f);
                    var inside = sharp.Sample(cx - dx * rad * zoom, cy - dy * ry * zoom);
                    inside = inside * (1.05f - .25f * M.Smooth(.55f, 1, d) * M.Clamp01(.6f + dy));
                    // bright crescent at the bottom where light gathers, glint at the top-left
                    float rim = M.Smooth(.62f, .95f, d) * M.Clamp01(dy * 1.4f);
                    inside = Rgb.Lerp(inside, Hex("#F4F7FA"), rim * .35f);
                    float gx = dx + .38f, gy = dy + .42f;
                    float glint = 1 - M.Smooth(.0f, .22f, MathF.Sqrt(gx * gx + gy * gy));
                    inside = Rgb.Lerp(inside, Hex("#FFFFFF"), glint * .85f);
                    c.Set(i, Rgb.Lerp(c.Get(i), inside, cov));
                }
        }

        /// <summary>The painted windowsill, and the mug left on it.</summary>
        static void Sill(Canvas c, Random r, Noise n, Paper paper, int seed, float u, Live? live)
        {
            int W = c.W, H = c.H;
            float top = H - r.Range(95, 120) * u;
            var sill = Mask.FromFunc(W, H, (x, y) => y >= top ? 1 : 0);
            c.Paint(sill, (x, y) =>
            {
                var wood = Lerp(Hex("#C9B8A6"), Hex("#A8937F"), M.Smooth(top, top + 30 * u, y));
                float grain = n.Fbm(x / (300 * u), y / (3 * u), 3);
                return wood * (1 + grain * .06f);
            });
            var edge = Mask.FromFunc(W, H, (x, y) => (y >= top && y < top + 3 * u) ? 1 : 0);
            c.Paint(edge, Hex("#E6DCCF"), .8f);
            Watercolour.Wash(c, Mask.FromFunc(W, H, (x, y) => y >= top + 20 * u ? 1 : 0), Hex("#8E7A68"), .45f, paper, seed + 9, new WashStyle { Wander = 3, Soft = 4 });

            // the mug, gone cold
            bool left = r.Chance(.5f);
            float mx = left ? r.Range(.1f, .22f) * W : r.Range(.78f, .9f) * W;
            float mw = r.Range(88, 100) * u, mh = mw * 1.02f;
            float by = top + 14 * u;
            var body = new Mask(W, H).Polygon(Pts.Rect(mx - mw / 2, by - mh, mw, mh - 6 * u))
                .Ellipse(mx, by - 6 * u, mw / 2, 7 * u, u);
            float hx = left ? mx + mw / 2 + 4 * u : mx - mw / 2 - 4 * u;
            var handleOuter = new Mask(W, H).Ellipse(hx, by - mh * .55f, 24 * u, 30 * u, u);
            var handleInner = new Mask(W, H).Ellipse(hx + (left ? 3 : -3) * u, by - mh * .55f, 13 * u, 18 * u, u);
            handleOuter.Minus(handleInner).Minus(body);
            if (live != null)
            {
                var front = sill.Clone().Union(body).Union(handleOuter);
                front.Ellipse(mx, by - mh, mw / 2, 7 * u, u);
                live.Masks["front"] = front;
                live.Info["sill"] = top;
                live.Info["steam"] = new[] { mx, by - mh - 6 * u, mw };
            }
            var mugCol = Hex("#E7DDCE");
            c.Paint(new Mask(W, H).Ellipse(mx + 6 * u, by + 1 * u, mw * .62f, 7 * u, 4 * u), Hex("#6B5A4C"), .35f);
            c.Paint(handleOuter, mugCol.Darker(.08f));
            c.Paint(body, (x, y) =>
            {
                float side = (x - mx) / (mw / 2);
                return mugCol.Darker(M.Smooth(.2f, 1, MathF.Abs(side + .3f)) * .18f);
            });
            var band = new Mask(W, H).Polygon(Pts.Rect(mx - mw / 2, by - mh * .62f, mw, mh * .14f)).Times(body);
            Watercolour.Wash(c, band, Hex("#7F9DB0"), 1.1f, paper, seed + 10, WashStyle.Crisp);
            c.Paint(new Mask(W, H).Ellipse(mx, by - mh, mw / 2, 7 * u, u), Hex("#D8CDBE"));
            c.Paint(new Mask(W, H).Ellipse(mx, by - mh + 1 * u, mw / 2 - 4 * u, 5 * u, u), Hex("#8A6A4F"));
            // one last thread of steam
            var steam = new Mask(W, H);
            var pts = new List<(float, float)>();
            for (int s = 0; s <= 20; s++)
            {
                float t = s / 20f;
                pts.Add((mx + MathF.Sin(t * 7 + seed) * 10 * u * t, by - mh - 8 * u - t * 90 * u));
            }
            steam.Stroke(pts, 4 * u, 1 * u).Blur(2.5f * u);
            Live.Animated(live, c, () => c.Paint(steam, Hex("#F5F6F7"), .45f));
        }
    }
}
