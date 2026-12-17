using System;
using Moodglaze.Core;
using Velopack;

namespace Moodglaze
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Velopack must run first: during install, update and uninstall it calls the app
            // with special arguments, handles them here and exits.
            VelopackApp.Build()
                .OnBeforeUninstallFastCallback(_ => OnUninstall())
                .Run();

            Migration.FromWindowsill();

            var app = new App();
            app.InitializeComponent();
            app.Run();
        }

        /// <summary>When Moodglaze is uninstalled, leave the desktop as it was found.</summary>
        static void OnUninstall()
        {
            try
            {
                var settings = SettingsStore.Load();
                if (settings.Original != null) ThemeApplier.Restore(settings.Original);
            }
            catch { }
            try { StartWithWindows.Set(false); } catch { }
        }
    }
}
