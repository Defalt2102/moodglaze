using System;
using System.Linq;
using System.Threading;
using System.Windows;
using Moodglaze.Art;
using Moodglaze.Core;
using Moodglaze.UI;
using Forms = System.Windows.Forms;

namespace Moodglaze
{
    public partial class App : Application
    {
        const string MutexName = "Moodglaze.SingleInstance.v1";
        const string ShowEventName = "Moodglaze.ShowMenu.v1";

        Mutex? _mutex;
        EventWaitHandle? _showEvent;
        Forms.NotifyIcon? _tray;
        MoodWindow? _window;
        MoodEngine? _engine;
        LiveDesktop? _live;
        readonly Updater _updater = new();
        DateTime _lastHidden;

        public App()
        {
            // write down every step of waking up, so a silent failure leaves a trace
            Diagnostics.Log($"starting Moodglaze {typeof(App).Assembly.GetName().Version} on {Environment.OSVersion}, .NET {Environment.Version}");
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Diagnostics.Crash(e.ExceptionObject as Exception, "app domain");
            DispatcherUnhandledException += (_, e) =>
            {
                Diagnostics.Crash(e.Exception, "ui thread");
                e.Handled = true;
                Shutdown(1);
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                Diagnostics.Log("background task failed: " + e.Exception);
                e.SetObserved();
            };
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            Diagnostics.Log("resources loaded");
            _mutex = new Mutex(true, MutexName, out bool first);
            if (!first)
            {
                // already on the sill: just ask that one to open its menu
                Diagnostics.Log("another Moodglaze is already running; asking it to open its menu");
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown();
                return;
            }

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var listener = new Thread(() =>
            {
                while (_showEvent.WaitOne())
                    Dispatcher.BeginInvoke(() => ShowMenu());
            }) { IsBackground = true, Name = "show-listener" };
            listener.Start();

            UI.Theme.Apply();

            _engine = new MoodEngine(SettingsStore.Load());
            _engine.Live = _live = new LiveDesktop(_engine.Settings);
            Diagnostics.Log($"WebView2 for live scenes: {LiveDesktop.BrowserVersion ?? "not installed"}");
            _engine.Changed += UpdateTrayText;
            _engine.Resume();

            Diagnostics.Log("settings loaded");
            CreateTray();
            Diagnostics.Log("tray icon created");

            _updater.Changed += UpdateTrayText;
            _updater.Start();

            bool quiet = e.Args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase));
            if (!_engine.Settings.FirstRunDone)
            {
                _engine.Settings.FirstRunDone = true;
                _engine.Save();
                ShowMenu(intro: true);
            }
            else if (!quiet) ShowMenu();
        }

        void CreateTray()
        {
            var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/moodglaze.ico"))!.Stream;
            _tray = new Forms.NotifyIcon
            {
                Icon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize),
                Visible = true,
            };
            UpdateTrayText();
            _tray.MouseUp += (_, args) =>
            {
                if (args.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right) ToggleMenu();
            };
        }

        void UpdateTrayText()
        {
            if (_tray == null) return;
            var mood = _engine?.Current;
            var text = mood == null ? "Moodglaze" : $"Moodglaze · {mood.Name}";
            if (_updater.Ready != null) text += " · update ready";
            _tray.Text = text.Length > 63 ? text[..63] : text;
        }

        void ToggleMenu()
        {
            if (_window is { IsVisible: true }) { _window.Tuck(); return; }
            // a click on the tray icon steals focus first and hides the menu; don't instantly reopen it
            if ((DateTime.Now - _lastHidden).TotalMilliseconds < 300) return;
            ShowMenu();
        }

        void ShowMenu(bool intro = false)
        {
            if (_engine == null) return;
            if (_window == null)
            {
                _window = new MoodWindow(_engine, _updater);
                _window.Tucked += () => _lastHidden = DateTime.Now;
                _window.QuitRequested += Quit;
            }
            _window.Present(intro);
            Diagnostics.Log("menu shown");
        }

        void Quit()
        {
            StopLive();
            _updater.ApplyOnExit();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            Shutdown();
        }

        /// <summary>Takes the live scene off the desktop and has Explorer draw the still painting again.</summary>
        void StopLive()
        {
            if (_live == null) return;
            bool was = _live.Mood != null;
            _live.Dispose();
            _live = null;
            if (!was) return;
            try
            {
                var wall = ThemeApplier.CurrentWallpaper();
                if (System.IO.File.Exists(wall)) ThemeApplier.SetWallpaper(wall);
            }
            catch (Exception) { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            StopLive();
            _tray?.Dispose();
            _mutex?.Dispose();
            base.OnExit(e);
        }
    }
}

namespace Moodglaze
{
    public static class Diagnostics
    {
        static readonly string LogFile = System.IO.Path.Combine(Core.Paths.Root, "log.txt");
        static bool _crashShown;

        public static void Log(string line)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Core.Paths.Root);
                var info = new System.IO.FileInfo(LogFile);
                if (info.Exists && info.Length > 512 * 1024) info.Delete();
                System.IO.File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
            }
            catch { }
        }

        public static void Crash(Exception? ex, string where)
        {
            Log($"CRASH ({where}): {ex}");
            if (_crashShown) return;
            _crashShown = true;
            try
            {
                System.Windows.Forms.MessageBox.Show(
                    "Moodglaze stumbled while starting up and has to close.\n\n" +
                    (ex?.GetBaseException().Message ?? "unknown error") +
                    "\n\nThe details are written to:\n" + LogFile,
                    "Moodglaze", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
            }
            catch { }
        }
    }
}
