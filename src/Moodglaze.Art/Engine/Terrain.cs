using System;
using System.Threading.Tasks;

namespace Moodglaze.Art.Engine
{
    public static class Terrain
    {
        /// <summary>
        /// For every pixel under a skyline, where the skyline is met by climbing diagonally up-left
        /// and up-right. Whichever side meets it higher is uphill, so comparing the two tells which
        /// way a mountain face turns, and the ridge lines fall naturally from each summit.
        /// </summary>
        public static (float[] left, float[] right) FallLines(float[] topPx, int w, int h, float run)
        {
            var left = new float[w * h];
            var right = new float[w * h];
            int span = (int)(h * run) + 2;
            Parallel.For(-span, w + span, x0 =>
            {
                Walk(topPx, w, h, x0, run, left);
                Walk(topPx, w, h, x0, -run, right);
            });
            return (left, right);
        }

        static void Walk(float[] top, int w, int h, int x0, float dx, float[] o)
        {
            float last = 0;
            for (int y = 0; y < h; y++)
            {
                float fx = x0 + y * dx;
                int x = (int)MathF.Round(fx);
                if (x < 0 || x >= w) { last = y; continue; }
                if (y < top[x]) last = y + 1;
                else o[y * w + x] = last;
            }
        }
    }
}
