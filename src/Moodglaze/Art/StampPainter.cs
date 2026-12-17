using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Moodglaze.Core;

namespace Moodglaze.Core
{
    public sealed class ScenePalette
    {
        public Color SkyTop, SkyBottom, Haze, Light, Backdrop;
        public Color[] Ridges = Array.Empty<Color>();
        public double LightX, LightY, LightSize;
        public bool Moon, Stars, Rain, Snow, Fireflies, Birds, Water, Pines, Clouds;
        public double Mist;

        static readonly Dictionary<SceneKind, Func<ScenePalette>> Presets = new()
        {
            [SceneKind.Rain] = () => new ScenePalette
            {
                SkyTop = C("#36424D"), SkyBottom = C("#7D8C95"), Haze = C("#9AA7AE"), Light = C("#C9D2D6"),
                LightX = .72, LightY = .30, LightSize = .0, Ridges = new[] { C("#64737C"), C("#4B5963"), C("#35414A") },
                Rain = true, Clouds = true, Mist = .55, Backdrop = C("#46535C"),
            },
            [SceneKind.Golden] = () => new ScenePalette
            {
                SkyTop = C("#E59C62"), SkyBottom = C("#F8DFB3"), Haze = C("#FBE9C8"), Light = C("#FFF4DA"),
                LightX = .64, LightY = .52, LightSize = .12, Ridges = new[] { C("#E6AE7E"), C("#C98A60"), C("#8E5B44") },
                Birds = true, Mist = .35, Backdrop = C("#C98A60"),
            },
            [SceneKind.Forest] = () => new ScenePalette
            {
                SkyTop = C("#2B3B34"), SkyBottom = C("#93A895"), Haze = C("#BAC8B4"), Light = C("#EEF1DF"),
                LightX = .30, LightY = .36, LightSize = .075, Ridges = new[] { C("#728B76"), C("#4F6956"), C("#2F4639") },
                Pines = true, Fireflies = true, Mist = .65, Backdrop = C("#3F5847"),
            },
            [SceneKind.Night] = () => new ScenePalette
            {
                SkyTop = C("#121833"), SkyBottom = C("#3A4470"), Haze = C("#4D5580"), Light = C("#F4E4BC"),
                LightX = .70, LightY = .27, LightSize = .085, Ridges = new[] { C("#2A3253"), C("#1B213A") },
                Moon = true, Stars = true, Water = true, Mist = .25, Backdrop = C("#1E2440"),
            },
            [SceneKind.Snow] = () => new ScenePalette
            {
                SkyTop = C("#AEBCCA"), SkyBottom = C("#EAEFF3"), Haze = C("#F5F7F9"), Light = C("#FFFFFF"),
                LightX = .72, LightY = .30, LightSize = .07, Ridges = new[] { C("#D9E1E8"), C("#BCC8D3"), C("#93A4B5") },
                Pines = true, Snow = true, Mist = .5, Backdrop = C("#AFBCC9"),
            },
            [SceneKind.Seaside] = () => new ScenePalette
            {
                SkyTop = C("#EFB5A3"), SkyBottom = C("#FCE8D6"), Haze = C("#FFF2E6"), Light = C("#FFF7EC"),
                LightX = .36, LightY = .56, LightSize = .11, Ridges = new[] { C("#E3AB9B"), C("#C68B7E") },
                Water = true, Birds = true, Mist = .3, Backdrop = C("#D99C8C"),
            },
        };

        static Color C(string hex) => Tones.Parse(hex);

        public static ScenePalette For(Mood mood)
        {
            var p = Presets[mood.Scene]();
            if (!mood.IsCustom) return p;

            // custom moods: wash the preset with the chosen accent so every stamp feels like its own
            var a = mood.AccentColor;
            Color T(Color c, double k) => Tones.Mix(c, a, k);
            p.SkyTop = T(p.SkyTop, .30); p.SkyBottom = T(p.SkyBottom, .18); p.Haze = T(p.Haze, .12);
            for (int i = 0; i < p.Ridges.Length; i++) p.Ridges[i] = T(p.Ridges[i], .28);
            p.Backdrop = T(p.Backdrop, .40);
            return p;
        }
    }
}

namespace Moodglaze.Art
{
    /// <summary>
    /// Paints small layered landscapes for the mood stamps: ridges, mist, a sun or moon,
    /// and a little weather. Seeded, so a mood always looks like itself.
    /// </summary>
    public static class StampPainter
    {
        public static BitmapSource Paint(Mood mood, int pixelWidth, int pixelHeight, int seed)
        {
            var p = ScenePalette.For(mood);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
                Draw(dc, pixelWidth, pixelHeight, p, seed);
            var bmp = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }

        static void Draw(DrawingContext dc, double w, double h, ScenePalette p, int seed)
        {
            var rnd = new Random(seed);
            double u = h / 100.0;
            double horizon = p.Water ? h * .64 : h;

            // sky
            var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            sky.GradientStops.Add(new GradientStop(p.SkyTop, 0));
            sky.GradientStops.Add(new GradientStop(Tones.Mix(p.SkyTop, p.SkyBottom, .55), .45));
            sky.GradientStops.Add(new GradientStop(p.SkyBottom, .85));
            sky.GradientStops.Add(new GradientStop(p.Haze, 1));
            dc.DrawRectangle(sky, null, new Rect(0, 0, w, h));

            if (p.Stars)
            {
                int n = (int)(w * h / 260);
                for (int i = 0; i < n; i++)
                {
                    double x = rnd.NextDouble() * w, y = Math.Pow(rnd.NextDouble(), 1.4) * h * .55;
                    double r = (rnd.NextDouble() * .5 + .2) * u;
                    var b = new SolidColorBrush(Tones.WithAlpha(p.Light, .25 + rnd.NextDouble() * .6));
                    dc.DrawEllipse(b, null, new Point(x, y), r, r);
                }
            }

            // sun / moon with a soft halo
            if (p.LightSize > 0)
            {
                var c = new Point(p.LightX * w, p.LightY * h);
                double r = p.LightSize * h;
                var glow = new RadialGradientBrush();
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Light, .45), 0));
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Light, .12), .45));
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Light, 0), 1));
                dc.DrawEllipse(glow, null, c, r * 4.2, r * 4.2);

                Geometry disc = new EllipseGeometry(c, r, r);
                if (p.Moon)
                    disc = Geometry.Combine(disc, new EllipseGeometry(new Point(c.X + r * .55, c.Y - r * .35), r * .95, r * .95),
                        GeometryCombineMode.Exclude, null);
                dc.DrawGeometry(new SolidColorBrush(p.Light), null, disc);
            }

            if (p.Clouds) DrawClouds(dc, w, h, p, rnd, u);
            if (p.Birds) DrawBirds(dc, w, h, p, rnd, u);

            // ridges, far to near, with mist settling between them
            int layers = p.Ridges.Length;
            for (int i = 0; i < layers; i++)
            {
                double t = layers == 1 ? 1 : i / (double)(layers - 1);
                double baseY, amp;
                if (p.Water) { baseY = horizon - h * (.10 - .05 * t); amp = h * (.07 + .03 * t); }
                else { baseY = h * (.52 + .26 * t); amp = h * (.08 + .07 * t); }

                var noise = new Noise1D(rnd.Next());
                double freq = 1.0 / (w * (.22 + .18 * t));
                var ridgePoints = new List<Point>();
                var fig = new PathFigure { StartPoint = new Point(0, p.Water ? horizon : h), IsClosed = true };
                int steps = 90;
                for (int s = 0; s <= steps; s++)
                {
                    double x = w * s / steps;
                    double y = baseY - amp * noise.Fbm(x * freq);
                    ridgePoints.Add(new Point(x, y));
                    fig.Segments.Add(new LineSegment(new Point(x, y), true));
                }
                fig.Segments.Add(new LineSegment(new Point(w, p.Water ? horizon : h), true));
                var geo = new PathGeometry(new[] { fig });
                var fill = new SolidColorBrush(p.Ridges[i]);
                dc.DrawGeometry(fill, null, geo);

                if (p.Pines && i > 0) DrawPines(dc, ridgePoints, p.Ridges[i], rnd, u * (0.9 + t * 1.4));

                // mist band hugging the bottom of the ridge just drawn
                if (i < layers - 1 && p.Mist > 0)
                {
                    double top = baseY - amp * .3, bottom = p.Water ? horizon : h;
                    var mist = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                    mist.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Haze, 0), 0));
                    mist.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Haze, .55 * p.Mist), .5));
                    mist.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Haze, .2 * p.Mist), 1));
                    dc.DrawRectangle(mist, null, new Rect(0, top, w, Math.Max(1, bottom - top)));
                }
            }

            if (p.Water) DrawWater(dc, w, h, horizon, p, rnd, u);
            if (p.Fireflies) DrawFireflies(dc, w, h, p, rnd, u);
            if (p.Rain) DrawRain(dc, w, h, p, rnd, u);
            if (p.Snow) DrawSnow(dc, w, h, rnd, u);

            // a whisper of vignette, like an old print
            var vig = new RadialGradientBrush { RadiusX = .75, RadiusY = .75 };
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(0, 30, 20, 10), .55));
            vig.GradientStops.Add(new GradientStop(Color.FromArgb(60, 30, 20, 10), 1));
            dc.DrawRectangle(vig, null, new Rect(0, 0, w, h));

            // paper grain
            dc.DrawRectangle(Grain.Brush(.10, (int)(u * 60)), null, new Rect(0, 0, w, h));
        }

        static void DrawClouds(DrawingContext dc, double w, double h, ScenePalette p, Random rnd, double u)
        {
            for (int c = 0; c < 4; c++)
            {
                double cx = rnd.NextDouble() * w, cy = h * (.12 + rnd.NextDouble() * .3);
                var col = Tones.WithAlpha(Tones.Mix(p.SkyTop, p.Haze, .3 + rnd.NextDouble() * .4), .55);
                var b = new SolidColorBrush(col);
                for (int k = 0; k < 6; k++)
                {
                    double rx = (10 + rnd.NextDouble() * 16) * u, ry = rx * (.35 + rnd.NextDouble() * .15);
                    dc.DrawEllipse(b, null, new Point(cx + (rnd.NextDouble() - .5) * 40 * u, cy + (rnd.NextDouble() - .5) * 6 * u), rx, ry);
                }
            }
        }

        static void DrawBirds(DrawingContext dc, double w, double h, ScenePalette p, Random rnd, double u)
        {
            var pen = new Pen(new SolidColorBrush(Tones.WithAlpha(Tones.Shade(p.Ridges[^1], -.15), .75)), .9 * u)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            double bx = w * (.18 + rnd.NextDouble() * .25), by = h * (.22 + rnd.NextDouble() * .1);
            for (int i = 0; i < 3; i++)
            {
                double s = (2.2 + rnd.NextDouble() * 1.6) * u;
                double x = bx + i * 7 * u + rnd.NextDouble() * 4 * u, y = by + (rnd.NextDouble() - .5) * 8 * u;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(x - s, y - s * .3), false, false);
                    ctx.QuadraticBezierTo(new Point(x - s * .45, y - s * .75), new Point(x, y), true, true);
                    ctx.QuadraticBezierTo(new Point(x + s * .45, y - s * .75), new Point(x + s, y - s * .3), true, true);
                }
                dc.DrawGeometry(null, pen, g);
            }
        }

        static void DrawPines(DrawingContext dc, List<Point> ridge, Color color, Random rnd, double scale)
        {
            var b = new SolidColorBrush(Tones.Shade(color, -.04));
            double x = rnd.NextDouble() * 6 * scale;
            double w = ridge[^1].X;
            while (x < w)
            {
                double y = RidgeY(ridge, x) + scale * 1.5;
                double th = (6 + rnd.NextDouble() * 7) * scale, tw = th * .36;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(x, y - th), true, true);
                    for (int tier = 1; tier <= 3; tier++)
                    {
                        double ty = y - th + th * tier / 3.0, tx = tw * (.45 + tier * .2);
                        ctx.LineTo(new Point(x + tx, ty), true, true);
                        if (tier < 3) ctx.LineTo(new Point(x + tx * .45, ty), true, true);
                    }
                    for (int tier = 3; tier >= 1; tier--)
                    {
                        double ty = y - th + th * tier / 3.0, tx = tw * (.45 + tier * .2);
                        if (tier < 3) ctx.LineTo(new Point(x - tx * .45, ty), true, true);
                        ctx.LineTo(new Point(x - tx, ty), true, true);
                    }
                }
                dc.DrawGeometry(b, null, g);
                x += (2.5 + rnd.NextDouble() * (rnd.NextDouble() < .25 ? 14 : 5)) * scale;
            }
        }

        static double RidgeY(List<Point> ridge, double x)
        {
            for (int i = 1; i < ridge.Count; i++)
                if (ridge[i].X >= x)
                {
                    var a = ridge[i - 1]; var b = ridge[i];
                    double t = (x - a.X) / Math.Max(1e-6, b.X - a.X);
                    return a.Y + (b.Y - a.Y) * t;
                }
            return ridge[^1].Y;
        }

        static void DrawWater(DrawingContext dc, double w, double h, double horizon, ScenePalette p, Random rnd, double u)
        {
            var water = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            water.GradientStops.Add(new GradientStop(Tones.Shade(p.SkyBottom, -.06), 0));
            water.GradientStops.Add(new GradientStop(Tones.Shade(p.SkyTop, -.04), 1));
            dc.DrawRectangle(water, null, new Rect(0, horizon, w, h - horizon));

            // a path of broken light across the water
            double lx = p.LightX * w;
            for (int i = 0; i < 26; i++)
            {
                double t = i / 26.0;
                double y = horizon + 1.5 * u + t * (h - horizon);
                double len = (4 + rnd.NextDouble() * 10) * u * (0.6 + t);
                double x = lx + (rnd.NextDouble() - .5) * (6 + 22 * t) * u;
                var pen = new Pen(new SolidColorBrush(Tones.WithAlpha(p.Light, .55 - .35 * t)), (.5 + t * .9) * u)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, new Point(x - len / 2, y), new Point(x + len / 2, y));
            }
            var shore = new Pen(new SolidColorBrush(Tones.WithAlpha(p.Haze, .5)), .6 * u);
            dc.DrawLine(shore, new Point(0, horizon), new Point(w, horizon));
        }

        static void DrawFireflies(DrawingContext dc, double w, double h, ScenePalette p, Random rnd, double u)
        {
            var warm = Color.FromRgb(0xF6, 0xE3, 0x9A);
            for (int i = 0; i < 14; i++)
            {
                var c = new Point(rnd.NextDouble() * w, h * (.62 + rnd.NextDouble() * .34));
                var glow = new RadialGradientBrush();
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(warm, .85), 0));
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(warm, .2), .35));
                glow.GradientStops.Add(new GradientStop(Tones.WithAlpha(warm, 0), 1));
                double r = (2 + rnd.NextDouble() * 2.2) * u;
                dc.DrawEllipse(glow, null, c, r, r);
            }
        }

        static void DrawRain(DrawingContext dc, double w, double h, ScenePalette p, Random rnd, double u)
        {
            int n = (int)(w * h / 90);
            for (int i = 0; i < n; i++)
            {
                double x = rnd.NextDouble() * (w + 20 * u), y = rnd.NextDouble() * h;
                double len = (4 + rnd.NextDouble() * 9) * u;
                var pen = new Pen(new SolidColorBrush(Tones.WithAlpha(p.Light, .12 + rnd.NextDouble() * .25)), (.25 + rnd.NextDouble() * .35) * u);
                dc.DrawLine(pen, new Point(x, y), new Point(x - len * .28, y + len));
            }
            // droplets resting on the glass
            for (int i = 0; i < 22; i++)
            {
                var c = new Point(rnd.NextDouble() * w, rnd.NextDouble() * h);
                double r = (.6 + Math.Pow(rnd.NextDouble(), 2) * 2.4) * u;
                var drop = new RadialGradientBrush { GradientOrigin = new Point(.35, .3) };
                drop.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Light, .55), 0));
                drop.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.Light, .08), .7));
                drop.GradientStops.Add(new GradientStop(Tones.WithAlpha(p.SkyTop, .35), 1));
                dc.DrawEllipse(drop, null, c, r, r * 1.12);
            }
        }

        static void DrawSnow(DrawingContext dc, double w, double h, Random rnd, double u)
        {
            int n = (int)(w * h / 160);
            for (int i = 0; i < n; i++)
            {
                double r = (.3 + Math.Pow(rnd.NextDouble(), 2.5) * 1.3) * u;
                var b = new SolidColorBrush(Color.FromArgb((byte)(120 + rnd.Next(135)), 255, 255, 255));
                dc.DrawEllipse(b, null, new Point(rnd.NextDouble() * w, rnd.NextDouble() * h), r, r);
            }
        }
    }

    /// <summary>Smooth 1-D value noise, a few octaves deep, for hill lines.</summary>
    sealed class Noise1D
    {
        readonly double[] _v = new double[256];
        public Noise1D(int seed)
        {
            var r = new Random(seed);
            for (int i = 0; i < _v.Length; i++) _v[i] = r.NextDouble();
        }

        double Sample(double x)
        {
            int i = (int)Math.Floor(x);
            double f = x - i;
            double a = _v[i & 255], b = _v[(i + 1) & 255];
            double t = f * f * (3 - 2 * f);
            return a + (b - a) * t;
        }

        public double Fbm(double x)
        {
            double sum = 0, amp = .6, freq = 1, norm = 0;
            for (int o = 0; o < 4; o++)
            {
                sum += Sample(x * freq + o * 17.3) * amp;
                norm += amp; amp *= .45; freq *= 2.1;
            }
            return sum / norm;
        }
    }
}
