using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Moodglaze.Art;
using Moodglaze.Art.Engine;

namespace Moodglaze.Core
{
    /// <summary>
    /// The paintings Moodglaze makes for each mood. They are painted on this PC, at the screen's own size,
    /// the first time they're needed, and kept under %AppData%\Moodglaze\painted.
    /// </summary>
    public static partial class PaintedArt
    {
        /// <summary>Raise this whenever the scenes are repainted differently, so old paintings are replaced.</summary>
        const int ArtVersion = 1;

        public const int StampWidth = 368, StampHeight = 400;

        static readonly SemaphoreSlim OneAtATime = new(1, 1);

        /// <summary>Called (on a worker thread) whenever a new painting has been finished.</summary>
        public static event Action<string>? Painted;

        public static string Root => Path.Combine(Paths.Root, "painted");

        static ArtScene SceneOf(Mood m) => m.Scene switch
        {
            SceneKind.Rain => ArtScene.Rain,
            SceneKind.Golden => ArtScene.Golden,
            SceneKind.Forest => ArtScene.Forest,
            SceneKind.Night => ArtScene.Night,
            SceneKind.Snow => ArtScene.Snow,
            _ => ArtScene.Seaside,
        };

        public static string Medium(Mood m) => Rendered(m) ? "light and mist" : Wallpapers.Medium(SceneOf(m));

        /// <summary>Scenes rendered in 3D in the browser rather than painted: their stills are frames of the render.</summary>
        public static bool Rendered(Mood m) => SceneOf(m) == ArtScene.Forest;

        /// <summary>string.GetHashCode changes every run; paintings must not.</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s) { h ^= c; h *= 16777619; }
                return (int)(h & 0x7fffffff);
            }
        }

        /// <summary>Everything that changes how a mood is painted; a custom mood repaints when its scene or accent changes.</summary>
        static string Key(Mood m) => (m.IsCustom
            ? $"v{ArtVersion}-{m.Scene}-{m.Accent.TrimStart('#').ToLowerInvariant()}"
            : $"v{ArtVersion}") + (Rendered(m) ? "-3d" : "");

        static int Seed(Mood m, int variation) => (StableHash(m.Id) % 100_000) * 16 + variation + 1;

        static string FolderFor(Mood m) => Path.Combine(Root, m.Id);

        public static (int w, int h) ScreenSize()
        {
            var b = System.Windows.Forms.Screen.PrimaryScreen?.Bounds;
            int w = b?.Width ?? 1920, h = b?.Height ?? 1080;
            if (w < 640 || h < 480) { w = 1920; h = 1080; }
            return (w, h);
        }

        /// <summary>Where each of the mood's paintings lives (or will live) at the current screen size.</summary>
        public static List<string> Slots(Mood m)
        {
            var (w, h) = ScreenSize();
            var dir = FolderFor(m);
            return Enumerable.Range(0, Wallpapers.Variations)
                .Select(v => Path.Combine(dir, $"{Key(m)}-{v + 1}-{w}x{h}.jpg"))
                .ToList();
        }

        public static bool IsPainting(string path) =>
            path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        public static List<string> Finished(Mood m) => Slots(m).Where(File.Exists).ToList();

        /// <summary>Paints the picture for this slot if it isn't there yet. Returns null if it can't be painted.</summary>
        public static async Task<string?> EnsureAsync(Mood m, string slot)
        {
            if (File.Exists(slot)) return slot;
            int variation = Slots(m).IndexOf(slot);
            if (variation < 0) return null;
            var (w, h) = ScreenSize();
            var scene = SceneOf(m);
            int seed = Seed(m, variation);
            Rgb? tint = m.IsCustom ? Rgb.Hex(m.Accent) : null;

            if (Rendered(m)) Tidy(m);
            if (Rendered(m) && await CaptureAsync(m, slot, w, h, 40 + variation * 37))
            {
                Painted?.Invoke(slot);
                return slot;
            }

            await OneAtATime.WaitAsync();
            try
            {
                if (File.Exists(slot)) return slot;
                await Task.Run(() =>
                {
                    Tidy(m);
                    var canvas = Wallpapers.Paint(scene, w, h, seed, tint, .3f);
                    SaveJpeg(canvas, slot);
                    canvas = null;
                    GC.Collect(); // a 4K painting leaves a lot of large arrays behind
                });
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                OneAtATime.Release();
            }
            Painted?.Invoke(slot);
            return slot;
        }

        /// <summary>Paint one more of the mood's pictures in the background, if any are still missing.</summary>
        public static void PaintOneMoreLater(Mood m)
        {
            var next = Slots(m).FirstOrDefault(s => !File.Exists(s));
            if (next != null) _ = EnsureAsync(m, next);
        }

        /// <summary>Removes paintings made for an older look or another screen size.</summary>
        static void Tidy(Mood m)
        {
            var dir = FolderFor(m);
            Directory.CreateDirectory(dir);
            var keep = new HashSet<string>(Slots(m), StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(dir, "*.jpg"))
                if (!keep.Contains(f))
                    try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static void Forget(string moodId)
        {
            try
            {
                var dir = Path.Combine(Root, moodId);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (Exception) { }
        }

        static BitmapSource ToBitmap(Canvas c)
        {
            var px = c.ToBgra();
            var bmp = BitmapSource.Create(c.W, c.H, 96, 96, PixelFormats.Bgr32, null, px, c.W * 4);
            bmp.Freeze();
            return bmp;
        }

        static void SaveJpeg(Canvas c, string path)
        {
            var enc = new JpegBitmapEncoder { QualityLevel = 93 };
            enc.Frames.Add(BitmapFrame.Create(ToBitmap(c)));
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, path, true);
        }

        // ---------- the little paintings on the stamps ----------

        static string StampPath(Mood m) => Path.Combine(Root, "stamps", $"{m.Id}-{Key(m)}.png");

        /// <summary>The mood's miniature painting for its stamp, painted once and kept.</summary>
        public static async Task<BitmapSource?> StampAsync(Mood m)
        {
            var path = StampPath(m);
            var scene = SceneOf(m);
            int seed = Seed(m, 0);
            Rgb? tint = m.IsCustom ? Rgb.Hex(m.Accent) : null;
            try
            {
                if (!File.Exists(path) && Rendered(m))
                    await CaptureAsync(m, path, StampWidth, StampHeight, 40);
                return await Task.Run(() =>
                {
                    if (File.Exists(path)) return Load(path);
                    var canvas = Wallpapers.Paint(scene, StampWidth, StampHeight, seed, tint, .3f);
                    var bmp = ToBitmap(canvas);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var fs = File.Create(tmp)) enc.Save(fs);
                    File.Move(tmp, path, true);
                    return bmp;
                });
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static BitmapSource Load(string path, int decodeWidth = 0)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad; // don't keep the file locked
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
    }
}
