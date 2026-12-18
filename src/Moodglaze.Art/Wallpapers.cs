using System;
using Moodglaze.Art.Engine;
using Moodglaze.Art.Scenes;

namespace Moodglaze.Art
{
    /// <summary>The six painted places a mood can be.</summary>
    public enum ArtScene { Rain, Golden, Forest, Night, Snow, Seaside }

    /// <summary>
    /// Paints a mood's wallpaper. Every seed is a different painting of the same place,
    /// and the same seed always paints the same picture.
    /// </summary>
    public static class Wallpapers
    {
        /// <summary>How many paintings each mood keeps in its rotation: one, which can also come alive (see <see cref="LiveScene"/>).</summary>
        public const int Variations = 1;

        /// <summary>Painting at more than this many pixels across only costs time; Windows scales the rest.</summary>
        public const int MaxWidth = 3840;

        public static Canvas Paint(ArtScene scene, int width, int height, int seed, Rgb? tint = null, float tintAmount = 0, Live? live = null)
        {
            if (width > MaxWidth)
            {
                height = (int)Math.Round(height * (MaxWidth / (double)width));
                width = MaxWidth;
            }
            width = Math.Max(64, width); height = Math.Max(64, height);
            var c = new Canvas(width, height);
            switch (scene)
            {
                case ArtScene.Golden: GoldenHour.Paint(c, seed, live); break;
                case ArtScene.Snow: SnowedIn.Paint(c, seed, live); break;
                case ArtScene.Forest: ForestHush.Paint(c, seed, live); break;
                case ArtScene.Night: MidnightTea.Paint(c, seed, live); break;
                case ArtScene.Rain: RainyWindow.Paint(c, seed, live); break;
                case ArtScene.Seaside: SlowSunday.Paint(c, seed, live); break;
            }
            if (tint.HasValue && tintAmount > 0) c.Tint(tint.Value, tintAmount);
            return c;
        }

        /// <summary>How each place is painted, in a word or two.</summary>
        public static string Medium(ArtScene scene) => scene switch
        {
            ArtScene.Rain => "watercolour",
            ArtScene.Seaside => "watercolour",
            ArtScene.Forest => "cut paper",
            ArtScene.Night => "gouache",
            _ => "oils",
        };
    }
}
