using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using System.Windows.Media;

namespace Moodglaze.Core
{
    /// <summary>One registry value as it was before Moodglaze touched anything.</summary>
    public sealed class RegEntry
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>dword, string, binary or missing</summary>
        public string Kind { get; set; } = "missing";
        public string? Value { get; set; }
    }

    public sealed class ThemeSnapshot
    {
        public List<RegEntry> Entries { get; set; } = new();
        public string Wallpaper { get; set; } = "";
        public DateTime TakenAt { get; set; } = DateTime.Now;
    }

    public static class ThemeApplier
    {
        const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        const string Dwm = @"Software\Microsoft\Windows\DWM";
        const string Accent = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
        const string Desktop = @"Control Panel\Desktop";
        const string ColorsKey = @"Control Panel\Colors";

        static readonly (string key, string name)[] Watched =
        {
            (Personalize, "AppsUseLightTheme"), (Personalize, "SystemUsesLightTheme"), (Personalize, "ColorPrevalence"),
            (Personalize, "EnableTransparency"),
            (Dwm, "AccentColor"), (Dwm, "ColorizationColor"), (Dwm, "ColorizationAfterglow"), (Dwm, "ColorPrevalence"),
            (Accent, "AccentColorMenu"), (Accent, "StartColorMenu"), (Accent, "AccentPalette"),
            (Desktop, "WallpaperStyle"), (Desktop, "TileWallpaper"), (Desktop, "AutoColorization"),
            (ColorsKey, "Background"),
        };

        // ---------- snapshot / restore ----------

        public static ThemeSnapshot Capture()
        {
            var snap = new ThemeSnapshot { Wallpaper = CurrentWallpaper() };
            CaptureMissing(snap);
            return snap;
        }

        /// <summary>
        /// Adds to the snapshot any value it doesn't hold yet, as it is now. A snapshot from an older Moodglaze
        /// lacks values it has since learned to change; this catches them before they are first changed.
        /// Returns true if anything was added.
        /// </summary>
        public static bool CaptureMissing(ThemeSnapshot snap)
        {
            bool added = false;
            foreach (var (key, name) in Watched)
            {
                if (snap.Entries.Exists(x => x.Key == key && x.Name == name)) continue;
                added = true;
                var e = new RegEntry { Key = key, Name = name };
                using var k = Registry.CurrentUser.OpenSubKey(key);
                var v = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                switch (v)
                {
                    case int i: e.Kind = "dword"; e.Value = unchecked((uint)i).ToString(); break;
                    case string s: e.Kind = "string"; e.Value = s; break;
                    case byte[] b: e.Kind = "binary"; e.Value = Convert.ToBase64String(b); break;
                }
                snap.Entries.Add(e);
            }
            return added;
        }

        public static void Restore(ThemeSnapshot snap)
        {
            foreach (var e in snap.Entries)
            {
                using var k = Registry.CurrentUser.CreateSubKey(e.Key, true);
                if (k == null) continue;
                switch (e.Kind)
                {
                    case "dword": k.SetValue(e.Name, unchecked((int)uint.Parse(e.Value!)), RegistryValueKind.DWord); break;
                    case "string": k.SetValue(e.Name, e.Value ?? "", RegistryValueKind.String); break;
                    case "binary": k.SetValue(e.Name, Convert.FromBase64String(e.Value!), RegistryValueKind.Binary); break;
                    default: k.DeleteValue(e.Name, false); break;
                }
            }

            var bg = snap.Entries.Find(x => x.Key == ColorsKey && x.Name == "Background");
            if (bg?.Value is string rgb && TryParseRgb(rgb, out var c)) SetDesktopColor(c, persist: false);
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, snap.Wallpaper ?? "", SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            Broadcast();
        }

        // ---------- mood ----------

        public static void ApplyColours(Mood mood, AppSettings s)
        {
            using (var p = Registry.CurrentUser.CreateSubKey(Personalize, true))
            {
                if (s.ChangeLightDark)
                {
                    int light = mood.Dark ? 0 : 1;
                    p.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
                    p.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
                }

                // every mood looks through frosted glass: the taskbar, Start and menus show the wallpaper softly
                p.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);

                // Windows only lets the taskbar and Start take the accent while they are dark
                bool systemDark = (p.GetValue("SystemUsesLightTheme") as int? ?? 1) == 0;
                if (s.ChangeAccent)
                    p.SetValue("ColorPrevalence", s.TintTaskbar && systemDark ? 1 : 0, RegistryValueKind.DWord);
            }

            if (s.ChangeAccent) SetAccent(mood.AccentColor);
            Broadcast();
        }

        static void SetAccent(Color accent)
        {
            // eight shades, light to dark, as Windows expects in AccentPalette
            var shades = new[]
            {
                Tones.Shade(accent, .30), Tones.Shade(accent, .20), Tones.Shade(accent, .10), accent,
                Tones.Shade(accent, -.10), Tones.Shade(accent, -.20), Tones.Shade(accent, -.30), Tones.Shade(accent, -.40),
            };
            var palette = new byte[32];
            for (int i = 0; i < 8; i++)
            {
                palette[i * 4] = shades[i].R; palette[i * 4 + 1] = shades[i].G; palette[i * 4 + 2] = shades[i].B; palette[i * 4 + 3] = 0xFF;
            }

            using (var a = Registry.CurrentUser.CreateSubKey(Accent, true))
            {
                a.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
                a.SetValue("AccentColorMenu", Abgr(accent), RegistryValueKind.DWord);
                a.SetValue("StartColorMenu", Abgr(shades[5]), RegistryValueKind.DWord);
            }
            using (var d = Registry.CurrentUser.CreateSubKey(Dwm, true))
            {
                d.SetValue("AccentColor", Abgr(accent), RegistryValueKind.DWord);
                int argb = unchecked((int)(0xC4000000u | ((uint)accent.R << 16) | ((uint)accent.G << 8) | accent.B));
                d.SetValue("ColorizationColor", argb, RegistryValueKind.DWord);
                d.SetValue("ColorizationAfterglow", argb, RegistryValueKind.DWord);
            }
            using (var desk = Registry.CurrentUser.CreateSubKey(Desktop, true))
                desk.SetValue("AutoColorization", "0", RegistryValueKind.String);
        }

        static int Abgr(Color c) => unchecked((int)(0xFF000000u | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R));

        // ---------- wallpaper ----------

        public static void SetWallpaper(string path)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Desktop, true))
            {
                k.SetValue("WallpaperStyle", "10", RegistryValueKind.String); // fill
                k.SetValue("TileWallpaper", "0", RegistryValueKind.String);
            }
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        /// <summary>A plain, calm desktop in the mood's colour, used until pictures are added.</summary>
        public static void SetSolidBackdrop(Color c)
        {
            SetDesktopColor(c, persist: true);
            SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, "", SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        static void SetDesktopColor(Color c, bool persist)
        {
            if (persist)
                using (var k = Registry.CurrentUser.CreateSubKey(ColorsKey, true))
                    k.SetValue("Background", $"{c.R} {c.G} {c.B}", RegistryValueKind.String);
            SetSysColors(1, new[] { COLOR_DESKTOP }, new[] { c.R | (c.G << 8) | (c.B << 16) });
        }

        public static string CurrentWallpaper()
        {
            var sb = new StringBuilder(520);
            SystemParametersInfo(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0);
            return sb.ToString();
        }

        static bool TryParseRgb(string s, out Color c)
        {
            c = default;
            var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3) return false;
            if (!byte.TryParse(parts[0], out var r) || !byte.TryParse(parts[1], out var g) || !byte.TryParse(parts[2], out var b)) return false;
            c = Color.FromRgb(r, g, b);
            return true;
        }

        static void Broadcast()
        {
            foreach (var area in new[] { "ImmersiveColorSet", "WindowsThemeElement" })
                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, IntPtr.Zero, area, SMTO_ABORTIFHUNG, 300, out _);
            SendMessageTimeout(HWND_BROADCAST, WM_THEMECHANGED, IntPtr.Zero, null, SMTO_ABORTIFHUNG, 300, out _);
        }

        // ---------- native ----------

        const uint SPI_GETDESKWALLPAPER = 0x0073, SPI_SETDESKWALLPAPER = 0x0014;
        const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;
        const int COLOR_DESKTOP = 1;
        static readonly IntPtr HWND_BROADCAST = new(0xffff);
        const uint WM_SETTINGCHANGE = 0x001A, WM_THEMECHANGED = 0x031A, SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, string vparam, uint winIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SystemParametersInfo(uint action, uint param, StringBuilder vparam, uint winIni);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetSysColors(int count, int[] elements, int[] rgbValues);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string? lParam,
            uint flags, uint timeout, out IntPtr result);
    }
}
