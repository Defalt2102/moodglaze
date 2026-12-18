using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Moodglaze.Core
{
    /// <summary>
    /// Plays a mood's live scene behind the desktop icons: one small browser page per screen, drawing the
    /// painting's layers with three.js. The still painting stays the real wallpaper underneath, so when the
    /// scene rests, or Moodglaze closes, the desktop looks just the same.
    /// </summary>
    public sealed class LiveDesktop : IDisposable
    {
        const string HostName = "moodglaze.paint";

        readonly AppSettings _settings;
        readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromSeconds(1.5) };
        readonly List<Stage> _stages = new();
        CoreWebView2Environment? _env;
        DesktopLayer.Spot? _spot;
        Mood? _mood;
        string? _key;
        int _generation;
        bool _building, _locked;
        DateTime? _rebuildAt;
        int _failures;

        /// <summary>Raised when <see cref="Preparing"/> changes.</summary>
        public event Action? Changed;

        /// <summary>True while the live layers for the screens are being painted.</summary>
        public bool Preparing { get; private set; }

        /// <summary>The mood whose scene is (or is about to be) playing.</summary>
        public Mood? Mood => _mood;

        public LiveDesktop(AppSettings settings)
        {
            _settings = settings;
            _watch.Tick += (_, _) => Watch();
            SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;
        }

        /// <summary>The installed WebView2 version, or null if Windows doesn't have it.</summary>
        public static string? BrowserVersion
        {
            get
            {
                try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
                catch (Exception) { return null; }
            }
        }

        public static bool Available => BrowserVersion != null;

        static List<Forms.Screen> Screens() => Forms.Screen.AllScreens.Where(s => s.Bounds.Width >= 320 && s.Bounds.Height >= 240).ToList();

        /// <summary>Paints whatever layers are missing, then plays the mood's scene on every screen.</summary>
        public async Task ShowAsync(Mood mood)
        {
            // already playing this very look: nothing to do
            var key = PaintedArt.LiveUrlPath(mood, 0, 0);
            if (_mood?.Id == mood.Id && _key == key && _stages.Count > 0 && !_building && _rebuildAt == null) return;
            _key = key;
            int gen = ++_generation;
            _mood = mood;
            _rebuildAt = null;
            _watch.Start();
            if (!Available) { Diagnostics.Log("live scene skipped: WebView2 isn't installed"); return; }
            if (!PaintedArt.EnsureRuntime()) return;

            var sizes = Screens().Select(s => (s.Bounds.Width, s.Bounds.Height)).Distinct().ToList();
            if (sizes.Any(s => !PaintedArt.LiveReady(mood, s.Width, s.Height)))
            {
                SetPreparing(true);
                try
                {
                    foreach (var (w, h) in sizes)
                    {
                        await PaintedArt.EnsureLiveAsync(mood, w, h);
                        if (gen != _generation) return;
                    }
                }
                finally { if (gen == _generation) SetPreparing(false); }
            }
            PaintedArt.TidyLive(mood, sizes);
            await BuildAsync(gen);
        }

        /// <summary>Stops the scene; the still painting underneath shows again.</summary>
        public void Hide()
        {
            _generation++;
            _mood = null;
            _rebuildAt = null;
            _watch.Stop();
            SetPreparing(false);
            Teardown();
        }

        void SetPreparing(bool on)
        {
            if (Preparing == on) return;
            Preparing = on;
            Changed?.Invoke();
        }

        async Task BuildAsync(int gen)
        {
            if (_mood is not Mood mood) return;
            if (_building) { ScheduleRebuild(.5); return; } // the build under way is for an older request; go again after it
            _building = true;
            try
            {
                Teardown();
                _spot = DesktopLayer.Find();
                if (_spot == null) { Diagnostics.Log("live scene: no desktop layer yet, will try again"); return; }
                Diagnostics.Log($"live scene: desktop layer found ({(_spot.Inside24H2 ? "inside Progman, 24H2" : "WorkerW")})");

                _env ??= await CoreWebView2Environment.CreateAsync(null,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Moodglaze", "webview"),
                    new CoreWebView2EnvironmentOptions(
                        // the page sits under the icons, which cover it; it must not think it's hidden and stop drawing
                        "--disable-features=CalculateNativeWinOcclusion --disable-background-timer-throttling"));
                if (gen != _generation) return;

                foreach (var screen in Screens())
                {
                    var b = screen.Bounds;
                    if (!PaintedArt.LiveReady(mood, b.Width, b.Height)) continue;
                    var stage = new Stage(b);
                    _stages.Add(stage);
                    DesktopLayer.Attach(stage.Hwnd, _spot, b);

                    var view = await _env.CreateCoreWebView2ControllerAsync(stage.Hwnd);
                    if (gen != _generation || stage.Form.IsDisposed) { view.Close(); return; }
                    stage.View = view;
                    view.DefaultBackgroundColor = Color.FromArgb(255, 27, 26, 25);
                    view.Bounds = new Rectangle(0, 0, b.Width, b.Height);
                    view.IsVisible = true;

                    var core = view.CoreWebView2;
                    var s = core.Settings;
                    s.AreDefaultContextMenusEnabled = false;
                    s.AreDevToolsEnabled = false;
                    s.AreDefaultScriptDialogsEnabled = false;
                    s.AreBrowserAcceleratorKeysEnabled = false;
                    s.IsStatusBarEnabled = false;
                    s.IsZoomControlEnabled = false;
                    s.IsPinchZoomEnabled = false;
                    s.IsSwipeNavigationEnabled = false;
                    s.IsBuiltInErrorPageEnabled = false;
                    s.IsGeneralAutofillEnabled = false;
                    s.IsPasswordAutosaveEnabled = false;
                    core.SetVirtualHostNameToFolderMapping(HostName, PaintedArt.Root, CoreWebView2HostResourceAccessKind.Allow);
                    core.NavigationCompleted += (_, e) =>
                    {
                        if (!e.IsSuccess) Diagnostics.Log($"live scene page didn't load: {e.WebErrorStatus}");
                        stage.Paused = null; // tell the fresh page how things stand
                        UpdatePause();
                        if (!stage.Form.IsDisposed) DesktopLayer.Show(stage.Hwnd);
                    };
                    core.ProcessFailed += (_, e) =>
                    {
                        Diagnostics.Log($"live scene browser stopped: {e.ProcessFailedKind}");
                        ScheduleRebuild(3);
                    };
                    var layers = PaintedArt.LiveUrlPath(mood, b.Width, b.Height);
                    core.Navigate($"https://{HostName}/runtime/index.html?layers={Uri.EscapeDataString(layers)}");
                }
                Diagnostics.Log($"live scene playing on {_stages.Count} screen(s)");
            }
            catch (Exception ex)
            {
                Diagnostics.Log("live scene couldn't start: " + ex);
                Teardown();
                if (++_failures <= 3) ScheduleRebuild(10);
            }
            finally { _building = false; }
        }

        void Teardown()
        {
            foreach (var s in _stages) s.Dispose();
            _stages.Clear();
        }

        void ScheduleRebuild(double seconds)
        {
            if (_mood == null) return;
            _rebuildAt = DateTime.Now.AddSeconds(seconds);
        }

        void Watch()
        {
            if (_mood is not Mood mood || _building || Preparing) return;
            if (_rebuildAt is DateTime at)
            {
                if (DateTime.Now < at) return;
                _rebuildAt = null;
                _key = null;
                _ = ShowAsync(mood); // screens may have changed size, so check the layers too
                return;
            }
            // Explorer restarted (or wasn't there yet): our windows went with it
            bool lost = _stages.Count > 0 ? _stages.Any(s => _spot == null || !DesktopLayer.StillThere(s.Hwnd, _spot)) : _spot == null;
            if (lost)
            {
                if (DesktopLayer.Progman == IntPtr.Zero) return;
                if (_stages.Count > 0) Diagnostics.Log("live scene lost its place on the desktop; putting it back");
                ScheduleRebuild(_stages.Count == 0 ? 0 : 2);
                return;
            }
            UpdatePause();
        }

        void UpdatePause()
        {
            var power = Forms.SystemInformation.PowerStatus;
            bool battery = _settings.PauseOnBattery && power.PowerLineStatus == Forms.PowerLineStatus.Offline;
            bool all = _locked || battery || DesktopLayer.EverythingBusy();
            foreach (var stage in _stages)
            {
                bool rest = all || DesktopLayer.Covered(stage.Bounds);
                if (stage.Paused == rest || stage.View == null) continue;
                stage.Paused = rest;
                try { _ = stage.View.CoreWebView2.ExecuteScriptAsync($"window.moodglaze && window.moodglaze.pause({(rest ? "true" : "false")})"); }
                catch (Exception) { }
            }
        }

        /// <summary>Called when the battery setting changes, so the screens follow at once.</summary>
        public void Recheck()
        {
            if (_mood != null && !_building) UpdatePause();
        }

        void OnDisplaysChanged(object? sender, EventArgs e) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => ScheduleRebuild(1.5));

        void OnSessionSwitch(object? sender, SessionSwitchEventArgs e) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
                    _locked = true;
                else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
                    _locked = false;
                Recheck();
            });

        public void Dispose()
        {
            Hide();
            SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }

        /// <summary>One screen's window and the page inside it.</summary>
        sealed class Stage : IDisposable
        {
            public readonly Forms.Form Form;
            public readonly Rectangle Bounds;
            /// <summary>Kept apart from Form.Handle: asking a form whose window Explorer took down would make a new one.</summary>
            public readonly IntPtr Hwnd;
            public CoreWebView2Controller? View;
            public bool? Paused;

            public Stage(Rectangle bounds)
            {
                Bounds = bounds;
                Form = new StageForm { Bounds = bounds };
                Hwnd = Form.Handle; // made now, shown once it's slipped into the desktop and has a page
            }

            public void Dispose()
            {
                try { View?.Close(); } catch (Exception) { }
                View = null;
                try { Form.Dispose(); } catch (Exception) { }
            }
        }

        sealed class StageForm : Forms.Form
        {
            public StageForm()
            {
                FormBorderStyle = Forms.FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = Forms.FormStartPosition.Manual;
                BackColor = Color.FromArgb(27, 26, 25);
                Text = "Moodglaze live scene";
            }

            protected override bool ShowWithoutActivation => true;

            protected override Forms.CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x80 /* WS_EX_TOOLWINDOW */;
                    return cp;
                }
            }
        }
    }
}
