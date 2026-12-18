using System;
using System.Collections.Generic;
using Moodglaze.Art.Engine;
using static Moodglaze.Art.Engine.Rgb;

namespace Moodglaze.Art.Scenes
{
    /// <summary>
    /// Snowed In, in soft oils: a pale, hushed valley, a wood of snowy firs,
    /// and one small cabin with its window lit and its chimney going.
    /// </summary>
    static class SnowedIn
    {
        public static void Paint(Canvas c, int seed, Live? live = null)
        {
            var r = new Random(seed * 7919 + 5);
            var n = new Noise(seed + 100);
            float u = c.U;
            int W = c.W, H = c.H;

            float horizon = H * r.Range(.52f, .58f);
            var skyHaze = Hex("#EEE7E6");
            var sky = new Ramp((0, Hex("#8396B2")), (.35f, Hex("#AFBDD0")), (.68f, Hex("#DAD9E1")), (.9f, Hex("#EFE4E2")), (1, skyHaze));
            c.Vertical(sky, 0, horizon + 20 * u);

            // a pale sun behind thin cloud
            float sx = W * r.Range(.15f, .85f), sy = H * r.Range(.16f, .3f);
            c.Glow(sx, sy, 520 * u, Hex("#FFF6EA"), .4f, 2.2f);
            var sun = new Mask(W, H).Disc(sx, sy, 26 * u, 6 * u);
            c.Paint(sun, Hex("#FFFAF2"), .75f);

            // soft, low snow-cloud
            var cloud = Mask.FromFunc(W, H, (x, y) =>
            {
                float v = n.Fbm(x / (520 * u), y / (110 * u), 4);
                return M.Smooth(-.05f, .35f, v) * .38f * (1 - M.Smooth(horizon - 220 * u, horizon, y));
            });
            Live.Animated(live, c, () => c.Paint(cloud, (x, y) => Lerp(Hex("#C9D0DD"), Hex("#EEF0F4"), M.Smooth(0, horizon, y))));
            var land = live != null ? new Mask(W, H) : null;
            if (live != null)
            {
                live.Info["sun"] = new[] { sx, sy, 26 * u };
                live.Info["horizon"] = horizon;
                live.Info["clouds"] = new Dictionary<string, object>
                {
                    ["shadow"] = "#C9D0DD", ["lit"] = "#EEF0F4", ["top"] = 0f, ["bottom"] = horizon,
                    ["scale"] = 520 * u, ["streak"] = 110 * u, ["cover"] = .38f,
                };
            }

            // far mountains, snow on their shoulders
            for (int k = 0; k < 2; k++)
            {
                var mn = new Noise(seed * 3 + k);
                float baseY = horizon + (k == 0 ? -10 : 25) * u;
                float amp = (k == 0 ? 260 : 170) * u;
                float wl = (k == 0 ? 620 : 480) * u;
                float off = r.Range(0, 100);
                var top = Skyline.Make(W, x => baseY - amp * (mn.Ridged(x / wl + off, 5) * 1.15f - .15f));
                var rock = k == 0 ? Hex("#97A5BD") : Hex("#7D8DA8");
                var snow = Hex("#F3F5F9");
                float hazeK = k == 0 ? .42f : .24f;
                Mountains(c, top, rock, snow, skyHaze, hazeK, amp, sx, mn, u);
                land?.Union(new Mask(W, H).Band(top));
                c.Paint(Mask.FromFunc(W, H, (x, y) => MathF.Exp(-MathF.Pow((y - baseY - 10 * u) / (55 * u), 2)) * .5f), skyHaze);
            }

            // a wooded ridge
            {
                var hn = new Noise(seed * 5 + 9);
                float baseY = horizon + 70 * u;
                var ground = Skyline.Make(W, x => baseY - 45 * u * (hn.Fbm(x / (500 * u), 3) + .5f));
                var trees = (float[])ground.Clone();
                float x0 = r.Range(0, 10) * u;
                for (float x = x0; x < W + 20 * u; x += r.Range(7, 16) * u)
                {
                    if (hn.At(x / (260 * u) + 40) < -.25f) { x += 25 * u; continue; }
                    float h = r.Range(38, 70) * u, w = h * r.Range(.36f, .46f);
                    float gy = Skyline.At(ground, x) + 6 * u;
                    Skyline.Raise(trees, x, w / 2, dx => Skyline.Fir(dx, h, w, 5) is float f ? gy - f : null);
                }
                PaintFirs(c, trees, ground, Lerp(Hex("#455B68"), skyHaze, .38f), Lerp(Hex("#DCE3EC"), skyHaze, .3f), n, u, seed);
                PaintSnowField(c, ground, Lerp(Hex("#EEF2F7"), skyHaze, .3f), Lerp(Hex("#C4CEDD"), skyHaze, .3f), n, u, 140);
                c.Paint(Mask.FromFunc(W, H, (x, y) => MathF.Exp(-MathF.Pow((y - baseY - 40 * u) / (50 * u), 2)) * .45f), Hex("#F2F1F2"));
            }

            // the near field, with the cabin
            float cabinX = W * r.Range(.28f, .72f);
            {
                var hn = new Noise(seed * 7 + 3);
                float baseY = horizon + 205 * u;
                float flatY = baseY - 30 * u;
                var ground = Skyline.Make(W, x =>
                {
                    float y = baseY - 70 * u * (hn.Fbm(x / (700 * u), 3) + .45f);
                    float near = MathF.Exp(-MathF.Pow((x - cabinX) / (150 * u), 2));
                    return M.Lerp(y, flatY, near);
                });
                var trees = (float[])ground.Clone();
                var spots = new List<float>();
                int count = r.Next(3, 7);
                for (int i = 0; i < count; i++)
                {
                    float side = r.Chance(.5f) ? -1 : 1;
                    float x = cabinX + side * r.Range(95, 420) * u;
                    if (x < 0 || x > W) continue;
                    spots.Add(x);
                    float h = r.Range(110, 230) * u, w = h * r.Range(.38f, .46f);
                    float gy = Skyline.At(ground, x) + 10 * u;
                    Skyline.Raise(trees, x, w / 2, dx => Skyline.Fir(dx, h, w, 6) is float f ? gy - f : null);
                }
                PaintFirs(c, trees, ground, Hex("#33495A"), Hex("#E8EEF5"), n, u, seed + 1);
                PaintSnowField(c, ground, Hex("#F7F8FB"), Hex("#A9B8CF"), n, u, 220);
                float cabinY = Skyline.At(ground, cabinX) + 8 * u;
                Fence(c, r, cabinX, cabinY, u);
                Cabin(c, r, n, cabinX, cabinY, u, live);
            }

            // a snowbank right in front, with a few dry stalks poking through
            {
                var hn = new Noise(seed * 11 + 1);
                var ground = Skyline.Make(W, x => H - 90 * u - 60 * u * (hn.Fbm(x / (420 * u), 3) + .4f));
                PaintSnowField(c, ground, Hex("#F9FAFC"), Hex("#9FB0CA"), n, u, 160);
                Live.Moving(live, c, () => Stalks(c, r, ground, u, live));
            }

            if (land != null) live!.Masks["land"] = land;
            Live.Animated(live, c, () => Snowfall(c, r, u));

            c.Bloom(.86f, 26 * u, .25f, Hex("#FFF4E4"));
            c.Shade((x, y, col) => col * (1 + .016f * n.Fbm(x / (30 * u), y / (7 * u), 3)));
            c.Vignette(.22f, Hex("#8E9BB4"));
            c.Grain(.03f, seed);
        }

        /// <summary>
        /// Mountains lit from the sun's side: each peak splits into a bright face and a shadowed one,
        /// the split running down from the summit like a ridge line.
        /// </summary>
        static void Mountains(Canvas c, float[] top, Rgb rock, Rgb snow, Rgb haze, float hazeK, float amp, float sunX, Noise n, float u)
        {
            int W = c.W;
            var px = Px(top, W);
            var (hitL, hitR) = Terrain.FallLines(px, W, c.H, .8f);
            bool sunLeft = sunX < W / 2f;
            var m = new Mask(W, c.H).Band(top);
            c.Paint(m, (x, y) =>
            {
                int i = y * W + x;
                float wob = n.Fbm(x / (30 * u), y / (30 * u), 3) * 10 * u;
                float face = M.Smooth(-6 * u, 6 * u, hitL[i] - hitR[i] + wob); // 1: rises to the right
                float lit = sunLeft ? face : 1 - face;
                float depth = y - Math.Min(hitL[i], hitR[i]);
                float streak = n.Fbm(x / (7 * u) + y / (12 * u) * (face * 2 - 1), y / (20 * u), 3);
                float cover = M.Smooth(.35f, .7f, 1 - depth / (amp * .9f) + streak * .55f + lit * .25f);
                var shadowSide = Lerp(rock, Hex("#B5C1D5"), cover * .6f);
                var litSide = Lerp(Hex("#B7C2D6"), snow, M.Clamp01(cover * 1.2f));
                var col = Lerp(shadowSide, litSide, lit);
                return Lerp(col, haze, hazeK * (.75f + .25f * M.Smooth(0, 200 * u, y - px[x])));
            });
        }

        static float[] Px(float[] top, int W)
        {
            var px = new float[W];
            for (int x = 0; x < W; x++) px[x] = Skyline.At(top, x + .5f);
            return px;
        }

        /// <summary>Snow lit from above, cooling to blue in its hollows, with drift lines.</summary>
        static void PaintSnowField(Canvas c, float[] top, Rgb light, Rgb shadow, Noise n, float u, float depthScale)
        {
            int W = c.W;
            var px = Px(top, W);
            var m = new Mask(W, c.H).Band(top);
            c.Paint(m, (x, y) =>
            {
                float depth = y - px[x];
                float slope = px[Math.Min(W - 1, x + 3)] - px[Math.Max(0, x - 3)];
                float shade = M.Smooth(0, depthScale * u, depth) * .7f + M.Clamp01(slope / (6 * u)) * .35f;
                shade += n.Fbm(x / (240 * u), depth / (26 * u) + 7, 3) * .45f;
                var col = Lerp(light, shadow, M.Clamp01(shade));
                float rim = 1 - M.Smooth(0, 2.5f * u, depth);
                return col.Lighter(rim * .5f);
            });
        }

        /// <summary>Dark firs with snow resting on every tier.</summary>
        static void PaintFirs(Canvas c, float[] trees, float[] ground, Rgb dark, Rgb snow, Noise n, float u, int seed)
        {
            int W = c.W, H = c.H;
            var m = new Mask(W, H).Band(trees, ground);
            var below = m;
            int up = Math.Max(2, (int)(6f * u));
            var sn = new Noise(seed + 77);
            c.Paint(m, (x, y) =>
            {
                float above = y - up >= 0 ? m.A[(y - up) * W + x] : 0;
                float ledge = Math.Max(0, m.A[y * W + x] - above);
                float clump = M.Smooth(.0f, .45f, sn.Fbm(x / (5 * u), y / (2.2f * u), 3) + .1f);
                float s = M.Clamp01(ledge * 1.5f * (.55f + clump) + clump * .08f);
                return Lerp(dark.Darker(.15f * sn.Fbm(x / (20 * u), y / (20 * u), 2) + .05f), snow, s);
            });
        }

        static void Cabin(Canvas c, Random r, Noise n, float cx, float gy, float u, Live? live)
        {
            int W = c.W, H = c.H;
            float w = r.Range(100, 118) * u, h = w * .6f, rh = w * .55f;
            float L = cx - w / 2, R = cx + w / 2, eave = gy - h;

            // smoke first, so the chimney sits in front of it
            float chx = cx + w * .24f, chTop = eave - rh * .55f - 30 * u;
            var smoke = new Mask(W, H);
            float sxp = chx, syp = chTop - 6 * u, drift = r.Range(.4f, 1.1f);
            for (int i = 0; i < 26; i++)
            {
                float t = i / 25f;
                smoke.Disc(sxp + n.At(i * .4f + 3) * 6 * u * t, syp, (5 + 22 * t) * u, 4 * u, (1 - t) * .85f);
                syp -= (10 + 4 * t) * u;
                sxp += drift * (6 + 10 * t) * u;
            }
            smoke.Blur(4 * u);
            Live.Animated(live, c, () => c.Paint(smoke, Hex("#E9EDF3"), .75f));
            if (live != null) live.Info["chimney"] = new[] { chx, chTop - 6 * u, drift };

            // chimney
            var chim = new Mask(W, H).Polygon(Pts.Rect(chx - 7 * u, chTop, 14 * u, rh * .55f + 30 * u));
            c.Paint(chim, Hex("#5C4A45"));
            c.Paint(new Mask(W, H).Ellipse(chx, chTop - 1 * u, 10 * u, 4.5f * u, u), Hex("#F4F6FA"));

            // gable wall in warm wood, with plank lines
            var wall = new Mask(W, H).Polygon(Pts.Of((L, gy), (L, eave), (cx, eave - rh), (R, eave), (R, gy)));
            c.Paint(wall, (x, y) =>
            {
                float plank = MathF.Abs(((y - gy) / (7.5f * u)) % 1);
                var col = Lerp(Hex("#7A5440"), Hex("#64432F"), M.Smooth(.86f, 1, plank));
                return col.Darker(.08f * n.Fbm(x / (4 * u), y / (40 * u), 2) + .04f);
            });

            // the lit window and door
            float ww = w * .3f, wh = h * .42f, wx = cx - ww / 2 - w * .12f, wy = eave - wh * .15f;
            var win = new Mask(W, H).Polygon(Pts.Rect(wx, wy, ww, wh));
            if (live != null) live.Info["window"] = new[] { wx, wy, ww, wh, gy };
            c.Paint(win, (x, y) => Lerp(Hex("#FFD58A"), Hex("#F2A65A"), (y - wy) / wh));
            var bars = new Mask(W, H)
                .Line(wx + ww / 2, wy, wx + ww / 2, wy + wh, 2 * u)
                .Line(wx, wy + wh / 2, wx + ww, wy + wh / 2, 2 * u);
            bars.Polygon(Pts.Rect(wx - 2.5f * u, wy + wh, ww + 5 * u, 3.5f * u));
            c.Paint(bars, Hex("#4A3329"));
            var door = new Mask(W, H).Polygon(Pts.Rect(cx + w * .12f, gy - h * .78f, w * .22f, h * .78f));
            c.Paint(door, Hex("#4B3226"));

            // roof edge and a thick quilt of snow on it
            var roof = new Mask(W, H).Stroke(Pts.Of((L - 13 * u, eave + 9 * u), (cx, eave - rh - 4 * u), (R + 13 * u, eave + 9 * u)), 8 * u, 8 * u);
            c.Paint(roof, Hex("#3C2C27"));
            var snowCap = new Mask(W, H).Stroke(Pts.Of((L - 16 * u, eave + 3 * u), (cx, eave - rh - 12 * u), (R + 16 * u, eave + 3 * u)), 11 * u, 11 * u);
            snowCap = snowCap.Warp(n, 9 * u, 2.2f * u, 2);
            c.Paint(snowCap, (x, y) => Lerp(Hex("#FFFFFF"), Hex("#D3DCE8"), M.Smooth(eave - rh, eave + 6 * u, y) * .7f));

            // warm light spilling out onto the snow
            c.Glow(wx + ww / 2, wy + wh / 2, 120 * u, Hex("#FFC57A"), .38f, 2.2f);
            c.Glow(wx + ww / 2, gy + 14 * u, 110 * u, Hex("#FFD49A"), .22f, 2f, Blend.Screen, .35f);
        }

        /// <summary>A crooked little fence wandering from the cabin towards us.</summary>
        static void Fence(Canvas c, Random r, float cx, float gy, float u)
        {
            float dir = cx < c.W / 2f ? 1 : -1;
            float x0 = cx + dir * 75 * u, y0 = gy + 4 * u;
            float x1 = cx + dir * r.Range(380, 520) * u, y1 = c.H - r.Range(150, 200) * u;
            var m = new Mask(c.W, c.H);
            var caps = new Mask(c.W, c.H);
            int posts = r.Next(6, 9);
            (float x, float y, float h)? prev = null;
            for (int i = 0; i < posts; i++)
            {
                float t = MathF.Pow(i / (float)(posts - 1), 1.35f);
                float x = M.Lerp(x0, x1, t) + r.Range(-2, 2) * u, y = M.Lerp(y0, y1, t);
                float h = M.Lerp(16, 46, t) * u, wdt = M.Lerp(2.4f, 5.5f, t) * u;
                float lean = r.Range(-.08f, .08f) * h;
                m.Line(x, y, x + lean, y - h, wdt);
                caps.Ellipse(x + lean, y - h - wdt * .3f, wdt * .95f, wdt * .55f, u);
                if (prev is var (px, py, ph))
                {
                    m.Line(px, py - ph * .78f, x + lean * .8f, y - h * .78f, wdt * .55f);
                    m.Line(px, py - ph * .4f, x + lean * .4f, y - h * .4f, wdt * .55f);
                }
                prev = (x + lean, y, h);
            }
            c.Paint(m, Hex("#6A5243"));
            c.Paint(caps, Hex("#F7F9FC"));
        }

        static void Stalks(Canvas c, Random r, float[] ground, float u, Live? live)
        {
            var m = new Mask(c.W, c.H);
            var sway = live != null ? new Mask(c.W, c.H) : null;
            int clumps = r.Next(3, 7);
            for (int k = 0; k < clumps; k++)
            {
                float x0 = r.Range(0, c.W);
                int stems = r.Next(5, 12);
                for (int i = 0; i < stems; i++)
                {
                    float x = x0 + r.Range(-30, 30) * u;
                    float y = Skyline.At(ground, x) + r.Range(10, 50) * u;
                    float h = r.Range(40, 120) * u, lean = r.Range(-.25f, .25f) * h;
                    var pts = new List<(float, float)>();
                    for (int s = 0; s <= 6; s++) { float t = s / 6f; pts.Add((x + lean * t * t, y - h * t)); }
                    m.Stroke(pts, 2.2f * u, .6f * u);
                    sway?.StrokeRamp(pts, 2.2f * u, .6f * u, 0, h / (120 * u));
                    if (r.Chance(.4f))
                    {
                        m.Ellipse(pts[^1].Item1, pts[^1].Item2, 2.4f * u, 5 * u, u);
                        sway?.Ellipse(pts[^1].Item1, pts[^1].Item2, 3.4f * u, 6 * u, u, h / (120 * u));
                    }
                }
            }
            c.Paint(m, Hex("#7B6A5C"), .9f);
            if (live != null) live.Sprites["stalks"] = (m, sway, false);
        }

        static void Snowfall(Canvas c, Random r, float u)
        {
            int W = c.W, H = c.H;
            var far = new Mask(W, H);
            int nf = (int)(W * H / (900 * u * u));
            for (int i = 0; i < nf; i++) far.Disc(r.Range(0, W), r.Range(0, H), r.Range(.8f, 2f) * u, u);
            c.Paint(far, Hex("#FFFFFF"), .75f);

            var mid = new Mask(W, H);
            int nm = nf / 6;
            for (int i = 0; i < nm; i++) mid.Disc(r.Range(0, W), r.Range(0, H), r.Range(2.5f, 4.5f) * u, 1.8f * u);
            c.Paint(mid, Hex("#FFFFFF"), .85f);

            var near = new Mask(W, H);
            int nn = Math.Max(4, nf / 160);
            for (int i = 0; i < nn; i++) near.Disc(r.Range(0, W), r.Range(0, H), r.Range(8, 16) * u, 8 * u, r.Range(.4f, .8f));
            c.Paint(near, Hex("#FFFFFF"), .4f);
        }
    }
}
