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

        public static void Write(Stream s, byte[] bgra, int w, int h)
        {
            s.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var ihdr = new byte[13];
            BE(ihdr, 0, w); BE(ihdr, 4, h);
            ihdr[8] = 8; ihdr[9] = 2; // 8-bit RGB
            Chunk(s, "IHDR", ihdr);

            using var raw = new MemoryStream();
            using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
            {
                var line = new byte[w * 3 + 1];
                for (int y = 0; y < h; y++)
                {
                    line[0] = 0;
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * w + x) * 4;
                        line[1 + x * 3] = bgra[i + 2]; line[2 + x * 3] = bgra[i + 1]; line[3 + x * 3] = bgra[i];
                    }
                    z.Write(line);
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
