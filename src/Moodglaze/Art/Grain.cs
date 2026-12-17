using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Moodglaze.Art
{
    /// <summary>Tileable paper grain, so nothing in the app is perfectly flat.</summary>
    public static class Grain
    {
        static BitmapSource? _tile;

        static BitmapSource Tile
        {
            get
            {
                if (_tile != null) return _tile;
                const int size = 160;
                var px = new byte[size * size * 4];
                var rnd = new Random(1987);
                for (int i = 0; i < size * size; i++)
                {
                    // mostly faint flecks, the odd darker fibre
                    double n = rnd.NextDouble();
                    byte a = (byte)(n < .92 ? n * 70 : 110 + rnd.Next(80));
                    bool light = rnd.NextDouble() < .35;
                    byte v = light ? (byte)255 : (byte)40;
                    // premultiplied BGRA
                    byte pv = (byte)(v * a / 255);
                    px[i * 4 + 0] = pv; px[i * 4 + 1] = (byte)(pv * .95); px[i * 4 + 2] = (byte)(pv * .9); px[i * 4 + 3] = a;
                }
                var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
                bmp.Freeze();
                return _tile = bmp;
            }
        }

        public static Brush Brush(double opacity, int tileSize = 160)
        {
            tileSize = Math.Max(24, tileSize);
            var b = new ImageBrush(Tile)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, tileSize, tileSize),
                ViewportUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.Fill,
                Opacity = opacity,
            };
            b.Freeze();
            return b;
        }
    }
}
