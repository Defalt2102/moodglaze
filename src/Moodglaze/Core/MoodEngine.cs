using System;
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
            await NextPictureAsync();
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
            if (!Settings.ChangeWallpaper || !File.Exists(path)) return;
            _lastPicture = path;
            await Task.Run(() => ThemeApplier.SetWallpaper(path));
            Schedule(); // the clock starts over from this picture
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

            var pics = PictureStore.List(mood.Id);
            if (pics.Count == 0)
            {
                var c = mood.Backdrop;
                _lastPicture = null;
                await Task.Run(() => ThemeApplier.SetSolidBackdrop(c));
                return;
            }

            var choices = pics.Count > 1 ? pics.Where(p => p != _lastPicture).ToList() : pics;
            var pick = choices[_rnd.Next(choices.Count)];
            _lastPicture = pick;
            await Task.Run(() => ThemeApplier.SetWallpaper(pick));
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
