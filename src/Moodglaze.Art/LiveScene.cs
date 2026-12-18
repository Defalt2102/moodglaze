using System;
using System.Collections.Generic;
using System.Text.Json;
using Moodglaze.Art.Engine;

namespace Moodglaze.Art
{
    /// <summary>
    /// Where the layers of a live scene are saved. The app saves with its own encoders; the preview tool with <see cref="Png"/>.
    /// Each method gets a name without an extension and returns the file name it chose.
    /// </summary>
    public interface IPictureWriter
    {
        /// <summary>A picture with no transparency (BGRA, alpha ignored).</summary>
        string Opaque(string name, byte[] bgra, int w, int h);
        /// <summary>A picture with straight (not premultiplied) alpha.</summary>
        string Clear(string name, byte[] bgra, int w, int h);
        /// <summary>One grey channel, a byte a pixel.</summary>
        string Grey(string name, byte[] grey, int w, int h);
        void Text(string name, string text);
    }

    /// <summary>
    /// Paints a mood's place as layers a live wallpaper can move: the still plate with every moving thing
    /// left out, the moving things cut out as sprites, masks of land and water, and a scene.json saying
    /// where the sun, the clouds and the rest are, so the runtime can animate them.
    /// </summary>
    public static class LiveScene
    {
        /// <summary>Layers are painted no wider than this; the screen scales them up, which only softens paint.</summary>
        public const int MaxWidth = 2560;

        /// <summary>Bumped when the layout of the layers changes, so old exports are painted again.</summary>
        public const int Version = 1;

        public static void Export(ArtScene scene, int width, int height, int seed, IPictureWriter writer, Rgb? tint = null, float tintAmount = 0)
        {
            if (width > MaxWidth)
            {
                height = (int)Math.Round(height * (MaxWidth / (double)width));
                width = MaxWidth;
            }
            var plateLive = new Live { Plate = true };
            var plate = Wallpapers.Paint(scene, width, height, seed, tint, tintAmount, plateLive);
            var fullLive = new Live { Plate = false };
            var full = Wallpapers.Paint(scene, width, height, seed, tint, tintAmount, fullLive);
            int W = plate.W, H = plate.H;

            var doc = new Dictionary<string, object>
            {
                ["version"] = Version,
                ["scene"] = scene.ToString(),
                ["w"] = W,
                ["h"] = H,
                ["u"] = plate.U,
                ["seed"] = seed,
                ["tint"] = tint.HasValue && tintAmount > 0 ? tint.Value.ToString() : null!,
                ["tintAmount"] = tint.HasValue ? tintAmount : 0,
                ["base"] = writer.Opaque("base", plate.ToBgra(), W, H),
            };

            var images = new Dictionary<string, string>();
            foreach (var (name, img) in plateLive.Images)
            {
                if (tint.HasValue && tintAmount > 0) img.Tint(tint.Value, tintAmount);
                images[name] = writer.Opaque(name, img.ToBgra(), img.W, img.H);
            }
            doc["images"] = images;

            var masks = new Dictionary<string, string>();
            foreach (var (name, m) in plateLive.Masks)
                masks[name] = writer.Grey("mask-" + name, Bytes(m.A), W, H);
            doc["masks"] = masks;

            var sprites = new Dictionary<string, object>();
            foreach (var (name, (shape, sway, fromPlate)) in fullLive.Sprites)
            {
                var box = Bounds(shape, W, H);
                if (box.w <= 0) continue;
                var px = Cut(fromPlate ? plate : full, plate, shape, box, fromPlate);
                var entry = new Dictionary<string, object>
                {
                    ["file"] = writer.Clear("sprite-" + name, px, box.w, box.h),
                    ["x"] = box.x, ["y"] = box.y, ["w"] = box.w, ["h"] = box.h,
                };
                if (sway != null)
                {
                    var soft = sway.Clone().Blur(1.5f * plate.U);
                    var s = new byte[box.w * box.h];
                    for (int y = 0; y < box.h; y++)
                        for (int x = 0; x < box.w; x++)
                        {
                            int i = (box.y + y) * W + box.x + x;
                            s[y * box.w + x] = Byte(Math.Max(sway.A[i], soft.A[i]));
                        }
                    entry["sway"] = writer.Grey("sway-" + name, s, box.w, box.h);
                }
                sprites[name] = entry;
            }
            doc["sprites"] = sprites;
            doc["info"] = plateLive.Info;

            writer.Text("scene.json", JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false }));
        }

        static (int x, int y, int w, int h) Bounds(Mask m, int W, int H)
        {
            int x0 = W, y0 = H, x1 = -1, y1 = -1;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (m.A[y * W + x] > .004f)
                    {
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
            if (x1 < 0) return (0, 0, 0, 0);
            return (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        /// <summary>
        /// Cuts a sprite out so that laying it over the plate gives back the full painting exactly:
        /// with the shape as alpha a, the colour is (full - (1 - a) * plate) / a.
        /// </summary>
        static byte[] Cut(Canvas src, Canvas plate, Mask shape, (int x, int y, int w, int h) box, bool fromPlate)
        {
            int W = plate.W;
            var px = new byte[box.w * box.h * 4];
            for (int y = 0; y < box.h; y++)
                for (int x = 0; x < box.w; x++)
                {
                    int i = (box.y + y) * W + box.x + x, o = (y * box.w + x) * 4;
                    float a = M.Clamp01(shape.A[i]);
                    byte ab = Byte(a);
                    float r = src.R[i], g = src.G[i], b = src.B[i];
                    // fully clear pixels keep the colour behind them, so smooth scaling doesn't drag in black
                    if (ab == 0) { px[o] = Byte(plate.B[i]); px[o + 1] = Byte(plate.G[i]); px[o + 2] = Byte(plate.R[i]); continue; }
                    if (!fromPlate && a < .999f)
                    {
                        float k = 1 - a;
                        r = (r - k * plate.R[i]) / a;
                        g = (g - k * plate.G[i]) / a;
                        b = (b - k * plate.B[i]) / a;
                    }
                    px[o] = Byte(b); px[o + 1] = Byte(g); px[o + 2] = Byte(r); px[o + 3] = ab;
                }
            return px;
        }

        static byte[] Bytes(float[] a)
        {
            var b = new byte[a.Length];
            for (int i = 0; i < a.Length; i++) b[i] = Byte(a[i]);
            return b;
        }

        static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
    }
}
