using System;
using System.Threading.Tasks;

namespace Moodglaze.Art.Engine
{
    /// <summary>Gaussian-like blur from three box passes; cost doesn't grow with the radius.</summary>
    public static class Blur
    {
        public static void Gaussian(float[] data, int w, int h, float sigma)
        {
            if (sigma < .5f) return;
            foreach (int r in BoxRadii(sigma, 3))
            {
                if (r < 1) continue;
                Horizontal(data, w, h, r);
                Vertical(data, w, h, r);
            }
        }

        static int[] BoxRadii(float sigma, int n)
        {
            double wIdeal = Math.Sqrt(12 * sigma * sigma / n + 1);
            int wl = (int)Math.Floor(wIdeal); if (wl % 2 == 0) wl--;
            int wu = wl + 2;
            double mIdeal = (12 * sigma * sigma - n * wl * wl - 4 * n * wl - 3 * n) / (-4 * wl - 4);
            int m = (int)Math.Round(mIdeal);
            var radii = new int[n];
            for (int i = 0; i < n; i++) radii[i] = ((i < m ? wl : wu) - 1) / 2;
            return radii;
        }

        static void Horizontal(float[] d, int w, int h, int r)
        {
            Parallel.For(0, h, () => new float[w], (y, _, tmp) =>
            {
                int row = y * w;
                float inv = 1f / (2 * r + 1);
                float first = d[row], last = d[row + w - 1];
                float acc = first * (r + 1);
                for (int i = 0; i < r; i++) acc += d[row + Math.Min(i, w - 1)];
                for (int x = 0; x < w; x++)
                {
                    int add = x + r, sub = x - r - 1;
                    acc += add < w ? d[row + add] : last;
                    acc -= sub >= 0 ? d[row + sub] : first;
                    tmp[x] = acc * inv;
                }
                Array.Copy(tmp, 0, d, row, w);
                return tmp;
            }, _ => { });
        }

        static void Vertical(float[] d, int w, int h, int r)
        {
            Parallel.For(0, w, () => new float[h], (x, _, tmp) =>
            {
                float inv = 1f / (2 * r + 1);
                float first = d[x], last = d[(h - 1) * w + x];
                float acc = first * (r + 1);
                for (int i = 0; i < r; i++) acc += d[Math.Min(i, h - 1) * w + x];
                for (int y = 0; y < h; y++)
                {
                    int add = y + r, sub = y - r - 1;
                    acc += add < h ? d[add * w + x] : last;
                    acc -= sub >= 0 ? d[sub * w + x] : first;
                    tmp[y] = acc * inv;
                }
                for (int y = 0; y < h; y++) d[y * w + x] = tmp[y];
                return tmp;
            }, _ => { });
        }
    }
}
