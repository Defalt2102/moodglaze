using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Moodglaze.Art;
using Moodglaze.Art.Engine;

namespace Moodglaze.Core
{
    /// <summary>
    /// The live side of the paintings: each mood's one painting, painted again as layers the live
    /// wallpaper can move, once per screen size, under painted\&lt;mood&gt;\live-…\.
    /// </summary>
    public static partial class PaintedArt
    {
        /// <summary>The folder the live wallpaper's page and three.js are copied to, next to the layers.</summary>
        public static string RuntimeFolder => Path.Combine(Root, "runtime");

        static string LiveName(Mood m, int w, int h) => $"live-{Key(m)}-l{LiveScene.Version}-{w}x{h}";

        public static string LiveFolder(Mood m, int w, int h) => Path.Combine(FolderFor(m), LiveName(m, w, h));

        /// <summary>The folder as the page sees it, relative to the runtime folder.</summary>
        public static string LiveUrlPath(Mood m, int w, int h) => $"../{Uri.EscapeDataString(m.Id)}/{LiveName(m, w, h)}/";

        public static bool LiveReady(Mood m, int w, int h) => File.Exists(Path.Combine(LiveFolder(m, w, h), "scene.json"));

        /// <summary>Paints the mood's live layers for a screen of this size, if they aren't there yet.</summary>
        public static async Task<bool> EnsureLiveAsync(Mood m, int w, int h)
        {
            if (LiveReady(m, w, h)) return true;
            var dir = LiveFolder(m, w, h);
            var scene = SceneOf(m);
            int seed = Seed(m, 0); // the same place as the still painting
            Rgb? tint = m.IsCustom ? Rgb.Hex(m.Accent) : null;

            await OneAtATime.WaitAsync();
            try
            {
                if (LiveReady(m, w, h)) return true;
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(FolderFor(m));
                    var tmp = dir + ".tmp";
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    Directory.CreateDirectory(tmp);
                    if (Rendered(m)) WriteRenderedScene(m, tmp, w, h, seed, tint);
                    else LiveScene.Export(scene, w, h, seed, new LayerWriter(tmp), tint, .3f);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.Move(tmp, dir);
                    GC.Collect();
                });
                Diagnostics.Log($"painted live layers for {m.Id} at {w}x{h}");
                return true;
            }
            catch (Exception ex)
            {
                Diagnostics.Log($"couldn't paint live layers for {m.Id} at {w}x{h}: {ex}");
                return false;
            }
            finally
            {
                OneAtATime.Release();
            }
        }

        /// <summary>A rendered scene needs no layers: only what to render, and the still to show until it has.</summary>
        static void WriteRenderedScene(Mood m, string dir, int w, int h, int seed, Rgb? tint)
        {
            var doc = new Dictionary<string, object>
            {
                ["version"] = 1, ["scene"] = SceneOf(m).ToString(), ["render"] = "3d",
                ["w"] = w, ["h"] = h, ["seed"] = seed,
                ["base"] = "../" + Uri.EscapeDataString(Path.GetFileName(Slots(m)[0])),
            };
            if (tint is Rgb t) { doc["tint"] = m.Accent; doc["tintAmount"] = .3; }
            File.WriteAllText(Path.Combine(dir, "scene.json"), System.Text.Json.JsonSerializer.Serialize(doc));
        }

        /// <summary>
        /// A frame of a rendered scene, taken in a browser no one sees, saved as this file.
        /// False if WebView2 is missing or the render failed; the painter then paints it instead.
        /// </summary>
        static async Task<bool> CaptureAsync(Mood m, string file, int w, int h, double atSeconds)
        {
            if (!LiveDesktop.Available) return false;
            var (sw, sh) = ScreenSize();
            if (!await EnsureLiveAsync(m, sw, sh)) return false;
            var app = System.Windows.Application.Current;
            if (app == null) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            bool ok = await app.Dispatcher.InvokeAsync(() =>
                SceneCapture.RenderAsync(LiveUrlPath(m, sw, sh), w, h, file, atSeconds)).Task.Unwrap();
            Diagnostics.Log(ok ? $"rendered {Path.GetFileName(file)}" : $"couldn't render {Path.GetFileName(file)}; painting it instead");
            return ok;
        }

        /// <summary>Removes the mood's live layers made for an older look or for screens no longer here.</summary>
        public static void TidyLive(Mood m, IEnumerable<(int w, int h)> sizes)
        {
            var dir = FolderFor(m);
            if (!Directory.Exists(dir)) return;
            var keep = new HashSet<string>(sizes.Select(s => LiveFolder(m, s.w, s.h)), StringComparer.OrdinalIgnoreCase);
            foreach (var d in Directory.EnumerateDirectories(dir, "live-*"))
                if (!keep.Contains(d))
                    try { Directory.Delete(d, true); } catch (Exception) { }
        }

        /// <summary>
        /// Copies the live wallpaper's page next to the paintings, so the page and its layers share one
        /// origin (WebGL refuses pictures from another). Only files that differ are written.
        /// </summary>
        public static bool EnsureRuntime()
        {
            try
            {
                var from = Path.Combine(AppContext.BaseDirectory, "Live");
                if (!Directory.Exists(from)) { Diagnostics.Log("the live runtime is missing from " + from); return false; }
                foreach (var src in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var dst = Path.Combine(RuntimeFolder, Path.GetRelativePath(from, src));
                    var bytes = File.ReadAllBytes(src);
                    if (File.Exists(dst) && new FileInfo(dst).Length == bytes.Length && File.ReadAllBytes(dst).AsSpan().SequenceEqual(bytes)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    File.WriteAllBytes(dst, bytes);
                }
                return true;
            }
            catch (Exception ex)
            {
                Diagnostics.Log("couldn't copy the live runtime: " + ex.Message);
                return false;
            }
        }

        /// <summary>Saves layers with WPF's encoders: opaque ones as JPEG, the rest as PNG.</summary>
        sealed class LayerWriter : IPictureWriter
        {
            readonly string _dir;
            public LayerWriter(string dir) => _dir = dir;

            public string Opaque(string name, byte[] bgra, int w, int h)
            {
                var enc = new JpegBitmapEncoder { QualityLevel = 92 };
                enc.Frames.Add(BitmapFrame.Create(Bitmap(bgra, w, h, PixelFormats.Bgr32, w * 4)));
                return Save(name + ".jpg", enc);
            }

            public string Clear(string name, byte[] bgra, int w, int h)
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(Bitmap(bgra, w, h, PixelFormats.Bgra32, w * 4)));
                return Save(name + ".png", enc);
            }

            public string Grey(string name, byte[] grey, int w, int h)
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(Bitmap(grey, w, h, PixelFormats.Gray8, w)));
                return Save(name + ".png", enc);
            }

            public void Text(string name, string text) => File.WriteAllText(Path.Combine(_dir, name), text);

            static BitmapSource Bitmap(byte[] px, int w, int h, PixelFormat f, int stride)
            {
                var bmp = BitmapSource.Create(w, h, 96, 96, f, null, px, stride);
                bmp.Freeze();
                return bmp;
            }

            string Save(string file, BitmapEncoder enc)
            {
                using (var fs = File.Create(Path.Combine(_dir, file))) enc.Save(fs);
                return file;
            }
        }
    }
}
