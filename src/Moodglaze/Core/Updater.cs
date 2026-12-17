using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace Moodglaze.Core
{
    /// <summary>
    /// Looks for new releases on GitHub, downloads them quietly in the background,
    /// and installs them when the user says so (or when the app is closed).
    /// </summary>
    public sealed class Updater
    {
        const string RepoUrl = "https://github.com/Defalt2102/moodglaze";

        readonly UpdateManager _manager = new(new GithubSource(RepoUrl, null, false));
        readonly DispatcherTimer _daily = new() { Interval = TimeSpan.FromHours(12) };
        bool _checking;

        public UpdateInfo? Ready { get; private set; }
        public event Action? Changed;

        /// <summary>False for a loose copy of the .exe; only installed copies can update themselves.</summary>
        public bool CanUpdate => _manager.IsInstalled;

        public string CurrentVersion =>
            _manager.CurrentVersion?.ToString() ?? typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "?";

        public string? ReadyVersion => Ready?.TargetFullRelease.Version.ToString();

        public Updater()
        {
            _daily.Tick += async (_, _) => await CheckAsync();
        }

        public void Start()
        {
            if (!CanUpdate) return;
            _daily.Start();
            // give the desktop a moment to settle after logging in
            var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            first.Tick += async (_, _) => { first.Stop(); await CheckAsync(); };
            first.Start();
        }

        /// <returns>true if a newer version is downloaded and waiting.</returns>
        public async Task<bool> CheckAsync()
        {
            if (!CanUpdate || _checking) return Ready != null;
            _checking = true;
            try
            {
                var info = await _manager.CheckForUpdatesAsync();
                if (info != null)
                {
                    await _manager.DownloadUpdatesAsync(info);
                    Ready = info;
                    Diagnostics.Log($"update {ReadyVersion} downloaded and waiting");
                    Changed?.Invoke();
                }
            }
            catch (Exception ex)
            {
                // offline, GitHub busy, ... it will simply try again later
                Diagnostics.Log("update check failed: " + ex.GetBaseException().Message);
            }
            finally { _checking = false; }
            return Ready != null;
        }

        /// <summary>Install now and reopen.</summary>
        public void ApplyAndRestart()
        {
            if (Ready == null) return;
            Diagnostics.Log($"installing {ReadyVersion} and restarting");
            _manager.ApplyUpdatesAndRestart(Ready.TargetFullRelease);
        }

        /// <summary>Called on quit: a waiting update is installed once the app has closed.</summary>
        public void ApplyOnExit()
        {
            if (Ready == null) return;
            try { _manager.WaitExitThenApplyUpdates(Ready.TargetFullRelease, silent: true, restart: false); }
            catch (Exception ex) { Diagnostics.Log("could not queue update: " + ex.Message); }
        }
    }
}
