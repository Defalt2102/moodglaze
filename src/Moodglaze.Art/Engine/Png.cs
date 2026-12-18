using System;
using System.IO;
using System.IO.Compression;

namespace Moodglaze.Art.Engine
{
    /// <summary>A minimal PNG writer, so paintings can be saved without any imaging library.</summary>
    public static class Png
    {
        public static void Save(string path, byte[] bgra, int w, int h)
        {
            using var f = File.Create(path);
            Write(f, bgra, w, h);
        }

        public static void Write(Stream s, byte[] bgra, int w, int h) => Write(s, bgra, w, h, Kind.Rgb);

        /// <summary>What goes in the file: colour only, colour with transparency, or one grey channel.</summary>
        public enum Kind { Rgb, Rgba, Grey }

        /// <param name="data">BGRA pixels for <see cref="Kind.Rgb"/> and <see cref="Kind.Rgba"/>; one byte a pixel for <see cref="Kind.Grey"/>.</param>
        public static void Write(Stream s, byte[] data, int w, int h, Kind kind)
        {
            s.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var ihdr = new byte[13];
            BE(ihdr, 0, w); BE(ihdr, 4, h);
            ihdr[8] = 8; ihdr[9] = kind switch { Kind.Rgba => 6, Kind.Grey => 0, _ => 2 };
            Chunk(s, "IHDR", ihdr);

            int ch = kind switch { Kind.Rgba => 4, Kind.Grey => 1, _ => 3 };
            using var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            {
                var line = new byte[w * ch + 1];
                var prev = new byte[w * ch + 1];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int o = 1 + x * ch;
                        if (kind == Kind.Grey) { line[o] = data[y * w + x]; continue; }
                        int i = (y * w + x) * 4;
                        line[o] = data[i + 2]; line[o + 1] = data[i + 1]; line[o + 2] = data[i];
                        if (ch == 4) line[o + 3] = data[i + 3];
                    }
                    // the "up" filter: smooth paintings compress far better as differences from the row above
                    var f = new byte[line.Length];
                    f[0] = 2;
                    for (int k = 1; k < line.Length; k++) f[k] = (byte)(line[k] - prev[k]);
                    z.Write(f);
                    (prev, line) = (line, prev);
                }
            }
            Chunk(s, "IDAT", raw.ToArray());
            Chunk(s, "IEND", Array.Empty<byte>());
        }

        static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

        static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; BE(len, 0, data.Length);
            s.Write(len);
            var td = new byte[4 + data.Length];
            for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
            Array.Copy(data, 0, td, 4, data.Length);
            s.Write(td);
            var crc = new byte[4]; BE(crc, 0, (int)Crc(td));
            s.Write(crc);
        }

        static uint[]? _table;
        static uint Crc(byte[] d)
        {
            if (_table == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                _table = t;
            }
            uint crc = 0xFFFFFFFFu;
            foreach (var b in d) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
