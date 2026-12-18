using System;
using System.Collections.Generic;

namespace Moodglaze.Art.Engine
{
    /// <summary>Point lists for strokes and polygons.</summary>
    public static class Pts
    {
        public static List<(float x, float y)> Quad((float x, float y) a, (float x, float y) b, (float x, float y) c, int steps = 12)
        {
            var o = new List<(float, float)>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, s = 1 - t;
                o.Add((s * s * a.x + 2 * s * t * b.x + t * t * c.x, s * s * a.y + 2 * s * t * b.y + t * t * c.y));
            }
            return o;
        }

        public static List<(float x, float y)> Of(params (float x, float y)[] p) => new(p);

        /// <summary>A little gull or swallow, two curved wings.</summary>
        public static List<(float x, float y)> Bird(float x, float y, float s, float flap)
        {
            var left = Quad((x - s, y - s * (.3f - flap)), (x - s * .45f, y - s * (.75f - flap * .5f)), (x, y), 8);
            var right = Quad((x, y), (x + s * .45f, y - s * (.75f - flap * .5f)), (x + s, y - s * (.3f - flap)), 8);
            left.AddRange(right.GetRange(1, right.Count - 1));
            return left;
        }

        public static List<(float x, float y)> Rect(float x, float y, float w, float h) =>
            Of((x, y), (x + w, y), (x + w, y + h), (x, y + h));
    }
}
