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

        public Mood? Current => Settings.Find(Settings.CurrentMoodId);

        public void Save() => SettingsStore.Save(Settings);

        /// <summary>Resume the last mood's rotation after a restart, without re-touching colours.</summary>
        public void Resume()
        {
            if (Current != null) Schedule();
        }

        public async Task ApplyAsync(Mood mood)
        {
            Settings.Original ??= ThemeApplier.Capture();
            Settings.CurrentMoodId = mood.Id;
            Save();

            await Task.Run(() =>
            {
                ThemeApplier.ApplyColours(mood, Settings);
            });
            // a picture that still has to be painted shouldn't hold the colours back
            var picture = NextPictureAsync();
            await Task.WhenAny(picture, Task.Delay(1200));
            Schedule();
            Changed?.Invoke();
        }

        public async Task RestoreOriginalAsync()
        {
            _timer.Stop();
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
            if (mood == null) return;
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
            if (mood == null || !Settings.ChangeWallpaper) return;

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
