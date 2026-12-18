using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Moodglaze.Core
{
    public sealed class MoodPrefs
    {
        /// <summary>Minutes between wallpaper changes; 0 means never.</summary>
        public int IntervalMinutes { get; set; } = 60;

        /// <summary>Whether Moodglaze's own paintings join this mood's rotation.</summary>
        public bool IncludePainted { get; set; } = true;

        /// <summary>Whether the mood's painting moves, as a live scene behind the desktop icons.</summary>
        public bool Live { get; set; } = true;
    }

    public sealed class AppSettings
    {
        public string? CurrentMoodId { get; set; }
        public List<Mood> CustomMoods { get; set; } = new();
        public Dictionary<string, MoodPrefs> Prefs { get; set; } = new();

        public bool ChangeWallpaper { get; set; } = true;
        public bool ChangeLightDark { get; set; } = true;
        public bool ChangeAccent { get; set; } = true;
        public bool TintTaskbar { get; set; } = true;

        /// <summary>Live scenes hold still while the PC runs on its battery.</summary>
        public bool PauseOnBattery { get; set; } = true;

        public bool FirstRunDone { get; set; }
        public ThemeSnapshot? Original { get; set; }

        [JsonIgnore]
        public IEnumerable<Mood> AllMoods => MoodLibrary.BuiltIn.Concat(CustomMoods);

        public Mood? Find(string? id) => id == null ? null : AllMoods.FirstOrDefault(m => m.Id == id);

        public MoodPrefs PrefsFor(string id)
        {
            if (!Prefs.TryGetValue(id, out var p)) Prefs[id] = p = new MoodPrefs();
            return p;
        }
    }

    public static class Paths
    {
        public static string Root { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Moodglaze");

        public static string SettingsFile => Path.Combine(Root, "settings.json");
        public static string Pictures => Path.Combine(Root, "pictures");
        public static string Backdrops => Path.Combine(Root, "backdrops");

        public static string PicturesFor(string moodId)
        {
            var dir = Path.Combine(Pictures, moodId);
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static class SettingsStore
    {
        static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
        };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(Paths.SettingsFile))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Paths.SettingsFile), Options) ?? new AppSettings();
            }
            catch (Exception)
            {
                // a crumpled settings file shouldn't stop the app; keep a copy and start fresh
                try { File.Copy(Paths.SettingsFile, Paths.SettingsFile + ".bak", true); } catch { }
            }
            return new AppSettings();
        }

        public static void Save(AppSettings s)
        {
            Directory.CreateDirectory(Paths.Root);
            var tmp = Paths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options));
            File.Move(tmp, Paths.SettingsFile, true);
        }
    }
}
