using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Moodglaze.UI
{
    /// <summary>
    /// The menu's colours, in Windows 11's own light and dark palettes, and the Mica backdrop behind them.
    /// The menu follows whatever light/dark mode Windows is in, so it changes along with a mood.
    /// </summary>
    public static class Theme
    {
        static readonly Dictionary<string, (uint light, uint dark)> Palette = new()
        {
            ["Text"] = (0xE4000000, 0xFFFFFFFF),
            ["TextSoft"] = (0x9E000000, 0xC5FFFFFF),
            ["TextFaint"] = (0x72000000, 0x87FFFFFF),
            ["CardFill"] = (0xB3FFFFFF, 0x0DFFFFFF),
            ["CardHover"] = (0xE6FFFFFF, 0x17FFFFFF),
            ["CardStroke"] = (0x14000000, 0x17FFFFFF),
            ["Divider"] = (0x14000000, 0x15FFFFFF),
            ["ControlFill"] = (0xB3FFFFFF, 0x0FFFFFFF),
            ["ControlHover"] = (0x0A000000, 0x12FFFFFF),
            ["Surface"] = (0xFFF3F3F3, 0xFF202020),
            ["Veil"] = (0xF0F3F3F3, 0xF0202020),
        };

        public static bool Dark { get; private set; }

        /// <summary>True where Windows can draw Mica behind a window (Windows 11 22H2 and later).</summary>
        public static bool MicaAvailable => Environment.OSVersion.Version.Build >= 22621;

        public static bool SystemIsDark()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Puts the palette for the current light/dark mode into the app's resources.</summary>
        public static void Apply()
        {
            Dark = SystemIsDark();
            var res = Application.Current.Resources;
            foreach (var (key, (light, dark)) in Palette)
            {
                uint c = Dark ? dark : light;
                var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c));
                b.Freeze();
                res[key] = b;
            }
        }

        /// <summary>Gives the window Mica (or a plain surface where there is none) and matching dark or light chrome.</summary>
        public static void Backdrop(Window w)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = Dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int round = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

            if (MicaAvailable)
            {
                if (HwndSource.FromHwnd(hwnd) is { CompositionTarget: { } target }) target.BackgroundColor = Colors.Transparent;
                var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
                int mica = DWMSBT_MAINWINDOW;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(int));
                w.Background = Brushes.Transparent;
            }
            else
            {
                w.SetResourceReference(Window.BackgroundProperty, "Surface");
            }
        }

        /// <summary>White or near-black, whichever reads better on this colour.</summary>
        public static Color OnColour(Color c)
        {
            double l = .2126 * Lin(c.R) + .7152 * Lin(c.G) + .0722 * Lin(c.B);
            return l > .36 ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
            static double Lin(byte v) { double s = v / 255.0; return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }
        }

        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        const int DWMWCP_ROUND = 2;
        const int DWMSBT_MAINWINDOW = 2; // Mica

        [StructLayout(LayoutKind.Sequential)]
        struct MARGINS { public int Left, Right, Top, Bottom; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
    }
}
