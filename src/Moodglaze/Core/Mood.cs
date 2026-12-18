using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Moodglaze.Core
{
    /// <summary>The little painted vignette shown on a mood's stamp.</summary>
    public enum SceneKind { Rain, Golden, Forest, Night, Snow, Seaside }

    public sealed class Mood
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Whisper { get; set; } = "";
        public bool Dark { get; set; }
        public string Accent { get; set; } = "#C8743A";
        public SceneKind Scene { get; set; } = SceneKind.Golden;
        public bool IsCustom { get; set; }

        public Color AccentColor => Tones.Parse(Accent);

        /// <summary>Colour used for a plain desktop when the mood has no pictures yet.</summary>
        public Color Backdrop
        {
            get
            {
                var p = ScenePalette.For(this);
                return p.Backdrop;
            }
        }

        public Mood Clone() => (Mood)MemberwiseClone();
    }

    public static class MoodLibrary
    {
        public static IReadOnlyList<Mood> BuiltIn { get; } = new List<Mood>
        {
            new() { Id = "rainy-window", Name = "Rainy Window", Whisper = "drops on the glass, coffee going cold", Dark = true,  Accent = "#7393A8", Scene = SceneKind.Rain },
            new() { Id = "golden-hour",  Name = "Golden Hour",  Whisper = "amber fields, nowhere to hurry",        Dark = false, Accent = "#C47A3D", Scene = SceneKind.Golden },
            new() { Id = "forest-hush",  Name = "Forest Hush",  Whisper = "fir and mist under a pale sun",         Dark = true,  Accent = "#6F8F62", Scene = SceneKind.Forest },
            new() { Id = "midnight-tea", Name = "Midnight Tea", Whisper = "moon on the lake, lamp still on",       Dark = true,  Accent = "#2C3769", Scene = SceneKind.Night },
            new() { Id = "snowed-in",    Name = "Snowed In",    Whisper = "woodsmoke and one window lit",          Dark = false, Accent = "#6A8DB0", Scene = SceneKind.Snow },
            new() { Id = "slow-sunday",  Name = "Slow Sunday",  Whisper = "peach skies, salt air, one small sail", Dark = false, Accent = "#C76E5A", Scene = SceneKind.Seaside },
        };

        /// <summary>A hand-picked set of accent colours for the mood maker.</summary>
        public static IReadOnlyList<string> AccentSwatches { get; } = new[]
        {
            "#B5523B", "#C8743A", "#C9A25E", "#8A9A5B", "#5E7D4F", "#4F7A74",
            "#6F8FA3", "#4C5B8A", "#8C6A8F", "#C0675F", "#9C7B65", "#6E6A63",
        };
    }

    public static class Tones
    {
        public static Color Parse(string hex)
        {
            try
            {
                var o = ColorConverter.ConvertFromString(hex);
                if (o is Color c) return c;
            }
            catch (FormatException) { }
            return Color.FromRgb(0xC8, 0x74, 0x3A);
        }

        public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color WithAlpha(Color c, double alpha) =>
            Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), c.R, c.G, c.B);

        /// <summary>Shift lightness in HSL space; amount in -1..1.</summary>
        public static Color Shade(Color c, double amount)
        {
            ToHsl(c, out var h, out var s, out var l);
            l = Math.Clamp(l + amount, 0, 1);
            return FromHsl(h, s, l);
        }

        public static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

        static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            if (max == min) { h = s = 0; return; }
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }

        static Color FromHsl(double h, double s, double l)
        {
            double r, g, b;
            if (s == 0) r = g = b = l;
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
                double p = 2 * l - q;
                r = Hue(p, q, h + 1.0 / 3); g = Hue(p, q, h); b = Hue(p, q, h - 1.0 / 3);
            }
            return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }

        static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
    }
}
