using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Moodglaze.Core
{
    /// <summary>
    /// Finds the layer of the desktop that sits between the wallpaper and the icons, and slips a window into it.
    /// Up to Windows 11 23H2 that's a WorkerW window of its own; from 24H2 on, the WorkerW is a child of Progman
    /// and the live window has to sit between it and the icons, inside Progman.
    /// </summary>
    static class DesktopLayer
    {
        public sealed record Spot(IntPtr Parent, IntPtr Above, bool Inside24H2);

        public static IntPtr Progman => FindWindow("Progman", null);

        /// <summary>Asks Explorer for the layer and returns where a live window belongs, or null if there's no desktop yet.</summary>
        public static Spot? Find()
        {
            var progman = Progman;
            if (progman == IntPtr.Zero) return null;

            // 0x052C asks Progman to make the WorkerW behind the icons (the same thing it does for slideshow fades)
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), SMTO_NORMAL, 1000, out _);
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);

            var innerWorker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            var innerIcons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (innerWorker != IntPtr.Zero && innerIcons != IntPtr.Zero)
                return new Spot(progman, innerIcons, true);

            IntPtr worker = IntPtr.Zero;
            EnumWindows((top, _) =>
            {
                if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            if (worker != IntPtr.Zero) return new Spot(worker, IntPtr.Zero, false);
            return null;
        }

        /// <summary>Makes the window a child of the desktop layer, covering the given part of the screen (in physical pixels).</summary>
        public static void Attach(IntPtr hwnd, Spot spot, Rectangle screen)
        {
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            style &= ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_SYSMENU);
            style |= WS_CHILD | WS_CLIPSIBLINGS | WS_CLIPCHILDREN;
            SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));

            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            ex |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            // inside 24H2's Progman nothing has a surface of its own, so the window needs one
            if (spot.Inside24H2) ex |= WS_EX_LAYERED;
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
            if (spot.Inside24H2) SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

            SetParent(hwnd, spot.Parent);
            Place(hwnd, spot, screen, show: false);
        }

        /// <summary>Shows the window once there is something in it, so it never flashes empty.</summary>
        public static void Show(IntPtr hwnd) => ShowWindow(hwnd, SW_SHOWNOACTIVATE);

        public static void Place(IntPtr hwnd, Spot spot, Rectangle screen, bool show)
        {
            var r = new RECT { Left = screen.Left, Top = screen.Top, Right = screen.Right, Bottom = screen.Bottom };
            MapWindowPoints(IntPtr.Zero, spot.Parent, ref r, 2);
            // just below the icons inside Progman; on older Windows, on top within the WorkerW
            var after = spot.Inside24H2 ? spot.Above : HWND_TOP;
            SetWindowPos(hwnd, after, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                SWP_NOACTIVATE | SWP_FRAMECHANGED | (show ? SWP_SHOWWINDOW : 0));
        }

        public static bool StillThere(IntPtr hwnd, Spot spot) =>
            IsWindow(hwnd) && IsWindow(spot.Parent) && GetParent(hwnd) == spot.Parent;

        // ---------- what's covering which screen ----------

        /// <summary>
        /// For each screen, whether something fills it: a maximized window, or a full-screen app in front.
        /// One pass over the windows serves every screen.
        /// </summary>
        public static bool[] Covered(IReadOnlyList<Rectangle> screens)
        {
            var covered = new bool[screens.Count];
            if (screens.Count == 0) return covered;
            var front = GetForegroundWindow();
            uint ourPid = (uint)Environment.ProcessId;
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                bool zoomed = IsZoomed(h);
                if (!zoomed && h != front) return true; // cheap checks first: most windows stop here
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == ourPid) return true;
                if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
                var cls = ClassOf(h);
                if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
                if (!GetWindowRect(h, out var r)) return true;
                var mon = MonitorFromWindow(h, MONITOR_DEFAULTTONULL);
                if (mon == IntPtr.Zero) return true;
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(mon, ref info)) return true;
                var m = info.rcMonitor;
                bool fills = r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
                if (!zoomed && !fills) return true;
                for (int i = 0; i < screens.Count; i++)
                {
                    var sc = screens[i];
                    if (m.Left == sc.Left && m.Top == sc.Top && m.Right == sc.Right && m.Bottom == sc.Bottom) covered[i] = true;
                }
                return true;
            }, IntPtr.Zero);
            return covered;
        }

        /// <summary>A game in exclusive full screen, or presentation mode: every screen can rest.</summary>
        public static bool EverythingBusy()
        {
            try
            {
                if (SHQueryUserNotificationState(out int state) != 0) return false;
                return state is 3 /* D3D full screen */ or 4 /* presentation mode */;
            }
            catch (Exception) { return false; }
        }

        static string ClassOf(IntPtr h)
        {
            var sb = new StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        // ---------- Win32 ----------

        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        const long WS_POPUP = 0x80000000L, WS_CHILD = 0x40000000L, WS_CAPTION = 0x00C00000L, WS_THICKFRAME = 0x00040000L,
            WS_SYSMENU = 0x00080000L, WS_CLIPSIBLINGS = 0x04000000L, WS_CLIPCHILDREN = 0x02000000L;
        const long WS_EX_NOACTIVATE = 0x08000000L, WS_EX_TOOLWINDOW = 0x00000080L, WS_EX_LAYERED = 0x00080000L;
        const uint LWA_ALPHA = 0x2;
        const uint SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040, SWP_FRAMECHANGED = 0x0020;
        static readonly IntPtr HWND_TOP = IntPtr.Zero;
        const uint SMTO_NORMAL = 0;
        const int SW_SHOWNOACTIVATE = 4;
        const uint MONITOR_DEFAULTTONULL = 0;
        const int DWMWA_CLOAKED = 14;

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO info);
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref RECT r, uint count);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    }
}
