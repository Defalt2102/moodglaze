using System;
using System.IO;
using Microsoft.Win32;

namespace Moodglaze.Core
{
    /// <summary>The app was called Windowsill before; carry its moods and pictures over.</summary>
    public static class Migration
    {
        public static void FromWindowsill()
        {
            try
            {
                var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Windowsill");
                if (Directory.Exists(legacy) && !Directory.Exists(Paths.Root))
                    Directory.Move(legacy, Paths.Root);
            }
            catch { /* the old app may still be running and holding a file; try again next start */ }

            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (run?.GetValue("Windowsill") is string)
                {
                    run.DeleteValue("Windowsill", false);
                    StartWithWindows.Set(true);
                }
            }
            catch { }
        }
    }
}
