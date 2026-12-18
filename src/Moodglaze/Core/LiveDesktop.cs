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

        /// <summary>
        /// Paints whatever layers are missing, then plays the mood's scene on every screen. When pages are
        /// already on the desktop, the new scene fades in over the old one in the same page (the old scene's
        /// GPU memory is let go of as it fades), and while the layers are painted, the mood's still painting
        /// stands in.
        /// </summary>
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

            var screens = Screens();
            var sizes = screens.Select(s => (s.Bounds.Width, s.Bounds.Height)).Distinct().ToList();
            bool reuse = InPlace(screens);
            if (sizes.Any(s => !PaintedArt.LiveReady(mood, s.Width, s.Height)))
            {
                if (reuse && StillUrl(mood) is string still)
                    foreach (var st in _stages) st.Play($"stage.still({Js(still)})");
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
            if (InPlace(Screens()))
            {
                foreach (var st in _stages) st.Play(SceneScript(mood, st.Bounds));
                Diagnostics.Log($"live scene swapped to {mood.Id} in place");
            }
            else await BuildAsync(gen);
        }

        /// <summary>True when there is a page on every screen, each still in its place on the desktop.</summary>
        bool InPlace(List<Forms.Screen> screens) =>
            _spot != null && !_building && _stages.Count == screens.Count &&
            screens.All(sc => _stages.Any(st => st.Bounds == sc.Bounds)) &&
            _stages.All(st => st.View != null && DesktopLayer.StillThere(st.Hwnd, _spot));

        static string SceneScript(Mood mood, Rectangle b) =>
            $"stage.scene({Js(PaintedArt.LiveUrlPath(mood, b.Width, b.Height))})";

        /// <summary>The mood's still painting, as the stage page finds it, if it has been painted.</summary>
        static string? StillUrl(Mood mood)
        {
            var slot = PaintedArt.Slots(mood)[0];
            if (!File.Exists(slot)) return null;
            var rel = Path.GetRelativePath(PaintedArt.Root, slot).Split(Path.DirectorySeparatorChar);
            return "../" + string.Join("/", rel.Select(Uri.EscapeDataString));
        }

        static string Js(string s) => System.Text.Json.JsonSerializer.Serialize(s);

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
                        if (!e.IsSuccess) { Diagnostics.Log($"live stage page didn't load: {e.WebErrorStatus}"); return; }
                        stage.Loaded();
                        stage.Paused = null; // tell the fresh page how things stand
                        UpdatePause();
                    };
                    core.WebMessageReceived += (_, e) =>
                    {
                        // the page has something to show: only now does the window appear, so it never flashes empty
                        if (e.TryGetWebMessageAsString() == "shown" && !stage.Form.IsDisposed) DesktopLayer.Show(stage.Hwnd);
                    };
                    core.ProcessFailed += (_, e) =>
                    {
                        Diagnostics.Log($"live scene browser stopped: {e.ProcessFailedKind}");
                        ScheduleRebuild(3);
                    };
                    stage.Play(SceneScript(mood, b));
                    core.Navigate($"https://{HostName}/runtime/stage.html");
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
            var covered = all ? null : DesktopLayer.Covered(_stages.Select(s => s.Bounds).ToList());
            for (int i = 0; i < _stages.Count; i++)
            {
                var stage = _stages[i];
                bool rest = all || covered![i];
                if (stage.Paused == rest || stage.View == null) continue;
                stage.Paused = rest;
                try
                {
                    stage.Run($"stage.pause({(rest ? "true" : "false")})");
                    // a resting page gives back what memory it can
                    stage.View.CoreWebView2.MemoryUsageTargetLevel =
                        rest ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
                }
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
            bool _loaded;
            string? _play;

            /// <summary>What the page should show (a stage.scene or stage.still call); sent once the page is there.</summary>
            public void Play(string script)
            {
                _play = script;
                if (_loaded) Run(script);
            }

            public void Loaded()
            {
                _loaded = true;
                if (_play != null) Run(_play);
            }

            public void Run(string script)
            {
                if (!_loaded || View == null) return;
                try { _ = View.CoreWebView2.ExecuteScriptAsync(script); } catch (Exception) { }
            }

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
