using System;

namespace Moodglaze.Art.Engine
{
    /// <summary>The tooth of the paper everything is painted on; shared so pigment settles in the same pits.</summary>
    public sealed class Paper
    {
        readonly Noise _fine, _coarse;
        readonly float _u;

        public Paper(int seed, float u)
        {
            _fine = new Noise(seed * 31 + 7);
            _coarse = new Noise(seed * 17 + 3);
            _u = u;
        }

        /// <summary>-1..1: negative is a pit where pigment gathers.</summary>
        public float Tooth(int x, int y) =>
            _fine.Fbm(x / (2.6f * _u), y / (2.6f * _u), 3) * .75f + (Hash.At(x, y, 11) - .5f) * .5f;

        /// <summary>Slow, cloudy unevenness in the sheet.</summary>
        public float Cloud(int x, int y) => _coarse.Fbm(x / (140f * _u), y / (140f * _u), 3);

        /// <summary>Long fibres, for cut paper.</summary>
        public float Fibre(int x, int y) => _fine.Fbm(x / (9f * _u), y / (1.6f * _u), 2) * .5f + _fine.Fbm(x / (1.6f * _u), y / (9f * _u), 2) * .5f;
    }

    public sealed class WashStyle
    {
        /// <summary>How far the wet edge wanders, in units.</summary>
        public float Wander = 9;
        public float WanderScale = 70;
        /// <summary>Wet-in-wet softness, in units; 0 is a crisp dry edge.</summary>
        public float Soft = 0;
        /// <summary>Pigment that dries darker at the rim of a wash.</summary>
        public float Edge = .9f;
        public float EdgeWidth = 7;
        /// <summary>Slow blooms and back-runs inside the wash.</summary>
        public float Bloom = .35f;
        public float BloomScale = 160;
        /// <summary>Pigment settling into the paper's pits.</summary>
        public float Granulation = .35f;

        public static WashStyle Wet => new() { Soft = 6, Edge = .35f, Bloom = .5f, Wander = 14 };
        public static WashStyle Crisp => new() { Soft = 0, Edge = 1.1f, Wander = 5, WanderScale = 40, Bloom = .25f };
    }

    public static class Watercolour
    {
        /// <summary>Lay one wash of <paramref name="pigment"/> over <paramref name="shape"/>.</summary>
        public static void Wash(Canvas c, Mask shape, Rgb pigment, float density, Paper paper, int seed,
            WashStyle? style = null, Func<int, int, float>? densityAt = null)
        {
            var s = style ?? new WashStyle();
            float u = c.U;
            var n = new Noise(seed);
            var m = s.Wander > 0 ? shape.Warp(n, s.WanderScale * u, s.Wander * u, 4) : shape.Clone();
            if (s.Soft > 0) m.Blur(s.Soft * u);
            var rim = m.Clone().Blur(s.EdgeWidth * u);
            float inv = 1f / (s.BloomScale * u);
            var d = Mask.FromFunc(c.W, c.H, (x, y) =>
            {
                int i = y * c.W + x;
                float a = m.A[i];
                if (a <= .001f) return 0;
                float edge = Math.Max(0, a - rim.A[i]) * 4;
                float bloom = 1 + s.Bloom * n.Fbm(x * inv, y * inv, 3);
                float gran = 1 - s.Granulation * paper.Tooth(x, y) * .6f;
                float k = densityAt?.Invoke(x, y) ?? 1;
                return Math.Max(0, a * density * bloom * gran * (1 + s.Edge * edge) * k);
            });
            c.Glaze(d, pigment);
        }

        /// <summary>The bare sheet: warm white with a slow, cloudy unevenness.</summary>
        public static void Sheet(Canvas c, Rgb paperColour, Paper paper)
        {
            c.Rows(y =>
            {
                for (int x = 0; x < c.W; x++)
                {
                    float k = 1 + paper.Cloud(x, y) * .018f + paper.Tooth(x, y) * .012f;
                    c.Set(y * c.W + x, paperColour * k);
                }
            });
        }
    }

    public static class Gouache
    {
        /// <summary>An opaque, matte shape with a hand-cut edge and the faint drag of a flat brush.</summary>
        public static void Shape(Canvas c, Mask shape, Rgb colour, Noise n, float wobble = 1.6f, float streak = .035f,
            Func<int, int, Rgb>? shade = null)
        {
            float u = c.U;
            var m = wobble > 0 ? shape.Warp(n, 22 * u, wobble * u, 2) : shape;
            float sx = 1f / (240 * u), sy = 1f / (5.5f * u);
            c.Paint(m, (x, y) =>
            {
                var col = shade?.Invoke(x, y) ?? colour;
                float k = 1 + streak * n.Fbm(x * sx, y * sy, 3) + .02f * n.Fbm(x / (90 * u), y / (90 * u), 2);
                return col * k;
            });
        }
    }

    public static class PaperCut
    {
        /// <summary>
        /// A layer of cut paper: it throws a soft shadow onto whatever is behind it, then lies on top
        /// with its fibres showing and a sliver of light along the cut edge.
        /// </summary>
        public static void Layer(Canvas c, Mask shape, Rgb colour, Paper paper, float shadow = .5f, float shadowSize = 10,
            float lift = 5, float rimLight = .1f, Func<int, int, Rgb>? shade = null)
        {
            if (c.Muted) return;
            float u = c.U;
            int W = c.W, H = c.H;
            var soft = shape.Clone().Blur(shadowSize * u);
            int off = (int)(lift * u);
            int rimOff = Math.Max(1, (int)(2.2f * u));
            c.Rows(y =>
            {
                int ys = Math.Min(H - 1, y + off);
                int yr = Math.Max(0, y - rimOff);
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float a = shape.A[i];
                    float sh = soft.A[ys * W + x] * shadow * (1 - a);
                    var under = c.Get(i) * (1 - sh);
                    if (a > 0)
                    {
                        var col = shade?.Invoke(x, y) ?? colour;
                        float tex = 1 + paper.Fibre(x, y) * .045f + paper.Cloud(x, y) * .03f;
                        col *= tex;
                        float rim = Math.Max(0, a - shape.A[yr * W + x]);
                        col = col.Lighter(rim * rimLight);
                        under = Rgb.Lerp(under, col, a);
                    }
                    c.Set(i, under);
                }
            });
        }
    }
}
