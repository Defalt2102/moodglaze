using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Moodglaze.Core
{
    /// <summary>
    /// The heart of the app: applies a mood and keeps that mood's pictures turning over.
    /// </summary>
    public sealed class MoodEngine
    {
        public AppSettings Settings { get; }
        public event Action? Changed;

        readonly DispatcherTimer _timer = new();
        readonly Random _rnd = new();
        string? _lastPicture;

        public MoodEngine(AppSettings settings)
        {
            Settings = settings;
            _timer.Tick += (_, _) => NextPicture();
        }

        /// <summary>True while the desktop waits for a painting to be finished.</summary>
        public bool Painting { get; private set; }

        /// <summary>Plays live scenes behind the icons; set by the app.</summary>
        public LiveDesktop? Live
        {
            get => _live;
            set
            {
                _live = value;
                if (value != null) value.Changed += () => Changed?.Invoke();
            }
        }
        LiveDesktop? _live;

        /// <summary>True while a live scene's layers are being painted.</summary>
        public bool PreparingLive => Live?.Preparing == true;

        /// <summary>Whether this mood should play as a live scene right now.</summary>
        public bool LiveWanted(Mood m) =>
            Live != null && Settings.ChangeWallpaper && Settings.PrefsFor(m.Id).Live && LiveDesktop.Available;

        public Mood? Current => Settings.Find(Settings.CurrentMoodId);

        public void Save() => SettingsStore.Save(Settings);

        /// <summary>Resume the last mood's rotation after a restart, without re-touching colours.</summary>
        public void Resume()
        {
            if (Current is not Mood mood) return;
            if (LiveWanted(mood)) _ = ShowLiveAsync(mood);
            Schedule();
        }

        public async Task ApplyAsync(Mood mood)
        {
            Settings.Original ??= ThemeApplier.Capture();
            ThemeApplier.CaptureMissing(Settings.Original);
            Settings.CurrentMoodId = mood.Id;
            Save();

            await Task.Run(() =>
            {
                ThemeApplier.ApplyColours(mood, Settings);
            });
            // a picture that still has to be painted shouldn't hold the colours back
            Task picture;
            if (LiveWanted(mood)) picture = ShowLiveAsync(mood);
            else { HideLive(); picture = NextPictureAsync(); }
            await Task.WhenAny(picture, Task.Delay(1200));
            Schedule();
            Changed?.Invoke();
        }

        public async Task RestoreOriginalAsync()
        {
            _timer.Stop();
            Live?.Hide();
            var snap = Settings.Original;
            Settings.CurrentMoodId = null;
            Settings.Original = null;
            Save();
            if (snap != null) await Task.Run(() => ThemeApplier.Restore(snap));
            Changed?.Invoke();
        }

        public void Schedule()
        {
            _timer.Stop();
            var mood = Current;
            if (mood == null || LiveWanted(mood)) return; // a live scene doesn't turn over
            int minutes = Settings.PrefsFor(mood.Id).IntervalMinutes;
            if (minutes <= 0) return;
            _timer.Interval = TimeSpan.FromMinutes(minutes);
            _timer.Start();
        }

        /// <summary>Show one particular picture right now.</summary>
        public async Task ShowPictureAsync(string path)
        {
            var mood = Current;
            if (!Settings.ChangeWallpaper) return;
            if (mood != null && LiveWanted(mood))
            {
                if (PaintedArt.IsPainting(path)) return; // it's already there, moving
                // choosing one of your own pictures means you'd rather see it than the live scene
                Settings.PrefsFor(mood.Id).Live = false;
                Save();
                HideLive();
                Changed?.Invoke();
            }
            if (mood != null && PaintedArt.IsPainting(path) && !File.Exists(path))
            {
                Painting = true; Changed?.Invoke();
                try { path = await PaintedArt.EnsureAsync(mood, path) ?? path; }
                finally { Painting = false; Changed?.Invoke(); }
            }
            if (!File.Exists(path)) return;
            _lastPicture = path;
            await Task.Run(() => ThemeApplier.SetWallpaper(path));
            Schedule(); // the clock starts over from this picture
        }

        /// <summary>
        /// Everything in the mood's rotation: its paintings (painted or still to paint), if it wants them,
        /// and the pictures tucked in by hand.
        /// </summary>
        public List<string> Rotation(Mood mood)
        {
            var all = new List<string>();
            if (Settings.PrefsFor(mood.Id).IncludePainted) all.AddRange(PaintedArt.Slots(mood));
            all.AddRange(PictureStore.List(mood.Id));
            return all;
        }

        /// <summary>
        /// The live scene: the mood's painting becomes the real wallpaper (it's what shows while the scene
        /// rests, and on the lock screen), then the scene starts moving on top of it.
        /// </summary>
        async Task ShowLiveAsync(Mood mood)
        {
            _timer.Stop();
            var slot = PaintedArt.Slots(mood)[0];
            if (!File.Exists(slot)) { Painting = true; Changed?.Invoke(); }
            string? painted;
            try { painted = await PaintedArt.EnsureAsync(mood, slot); }
            finally { if (Painting) { Painting = false; Changed?.Invoke(); } }
            if (Current?.Id != mood.Id || !LiveWanted(mood)) return;
            if (painted != null && !string.Equals(ThemeApplier.CurrentWallpaper(), painted, StringComparison.OrdinalIgnoreCase))
            {
                _lastPicture = painted;
                await Task.Run(() => ThemeApplier.SetWallpaper(painted));
            }
            if (Live != null) await Live.ShowAsync(mood);
        }

        void HideLive()
        {
            if (Live?.Mood == null) return;
            Live.Hide();
        }

        /// <summary>After the live toggle (or the wallpaper option) changed: start or stop the scene to match.</summary>
        public async Task RefreshLiveAsync()
        {
            if (Current is not Mood mood) { HideLive(); return; }
            if (LiveWanted(mood)) { await ShowLiveAsync(mood); return; }
            bool was = Live?.Mood != null;
            HideLive();
            if (was && Settings.ChangeWallpaper)
            {
                // let Explorer draw the still wallpaper again where the scene was
                var wall = ThemeApplier.CurrentWallpaper();
                if (File.Exists(wall)) await Task.Run(() => ThemeApplier.SetWallpaper(wall));
            }
            Schedule();
        }

        /// <summary>Re-apply only the colours of the current mood, e.g. after a setting changed.</summary>
        public async Task ReapplyColoursAsync()
        {
            var mood = Current;
            if (mood == null) return;
            await Task.Run(() => ThemeApplier.ApplyColours(mood, Settings));
        }

        public async void NextPicture() => await NextPictureAsync();

        public async Task NextPictureAsync()
        {
            var mood = Current;
            if (mood == null || !Settings.ChangeWallpaper || LiveWanted(mood)) return;

            var pics = Rotation(mood);
            if (pics.Count == 0)
            {
                var c = mood.Backdrop;
                _lastPicture = null;
                await Task.Run(() => ThemeApplier.SetSolidBackdrop(c));
                return;
            }

            var choices = pics.Count > 1 ? pics.Where(p => p != _lastPicture).ToList() : pics;
            // a painting that's ready wins over one that would keep the desktop waiting
            var ready = choices.Where(File.Exists).ToList();
            if (_lastPicture != null && ready.Count > 0 && _rnd.NextDouble() < .75) choices = ready;
            else if (_lastPicture == null && ready.Count > 0) choices = ready;

            var pick = choices[_rnd.Next(choices.Count)];
            if (PaintedArt.IsPainting(pick))
            {
                string? painted;
                if (!File.Exists(pick)) { Painting = true; Changed?.Invoke(); }
                try { painted = await PaintedArt.EnsureAsync(mood, pick); }
                finally { if (Painting) { Painting = false; Changed?.Invoke(); } }
                if (painted == null)
                {
                    var others = pics.Where(File.Exists).ToList();
                    if (others.Count == 0) { await Task.Run(() => ThemeApplier.SetSolidBackdrop(mood.Backdrop)); return; }
                    painted = others[_rnd.Next(others.Count)];
                }
                pick = painted;
                if (Current?.Id != mood.Id) return; // the mood changed while we painted
            }
            _lastPicture = pick;
            await Task.Run(() => ThemeApplier.SetWallpaper(pick));

            // have the next one ready before it's wanted
            if (Settings.PrefsFor(mood.Id).IncludePainted) PaintedArt.PaintOneMoreLater(mood);
        }
    }

    public static class StartWithWindows
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "Moodglaze";

        /// <summary>
        /// When installed, the app lives in ...\Moodglaze\current\, which is replaced on every update.
        /// The stable launcher one folder up is what Windows should start.
        /// </summary>
        static string? LaunchPath()
        {
            var exe = Environment.ProcessPath;
            if (exe == null) return null;
            var dir = Path.GetDirectoryName(exe);
            if (dir != null && Path.GetFileName(dir).Equals("current", StringComparison.OrdinalIgnoreCase))
            {
                var stub = Path.Combine(Path.GetDirectoryName(dir)!, Path.GetFileName(exe));
                if (File.Exists(stub)) return stub;
            }
            return File.Exists(exe) ? exe : null;
        }

        public static bool IsOn
        {
            get
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey);
                return k?.GetValue(Name) is string;
            }
        }

        public static void Set(bool on)
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (on && LaunchPath() is string exe)
                k.SetValue(Name, $"\"{exe}\" --quiet");
            else
                k.DeleteValue(Name, false);
        }
    }
}
