using System;
using System.Collections.Generic;

namespace Moodglaze.Art.Engine
{
    /// <summary>
    /// Painting a scene for the live wallpaper. The scene is painted twice: once as a still plate, with
    /// everything that moves left out, and once in full, so the moving parts can be cut out as sprites.
    /// Animated extras (clouds, birds, snow, drops...) are left out of both and drawn live instead;
    /// the scene leaves notes about them in <see cref="Info"/>.
    /// </summary>
    public sealed class Live
    {
        /// <summary>True while painting the still plate, false while painting the pass the sprites are cut from.</summary>
        public bool Plate { get; init; }

        /// <summary>Greyscale maps the animation needs, such as where the sky is.</summary>
        public readonly Dictionary<string, Mask> Masks = new();

        /// <summary>Moving parts: their shape, and optionally how far each pixel may sway (0 at the root, 1 at the tip).</summary>
        public readonly Dictionary<string, (Mask shape, Mask? sway, bool fromPlate)> Sprites = new();

        /// <summary>Extra full pictures, such as the sharp view a raindrop refracts.</summary>
        public readonly Dictionary<string, Canvas> Images = new();

        /// <summary>Positions, sizes and colours, in pixels and #hex, for the animation.</summary>
        public readonly Dictionary<string, object> Info = new();

        /// <summary>Paint something that will move: never painted into either pass, only noted.</summary>
        public void Animated(Canvas c, Action paint)
        {
            bool was = c.Muted;
            c.Muted = true;
            try { paint(); } finally { c.Muted = was; }
        }

        /// <summary>Paint something that becomes a sprite: left out of the plate, painted in the full pass.</summary>
        public void Moving(Canvas c, Action paint)
        {
            if (Plate) Animated(c, paint);
            else paint();
        }

        /// <summary>Runs <paramref name="paint"/> normally when there's no live painting, otherwise mutes it.</summary>
        public static void Animated(Live? live, Canvas c, Action paint)
        {
            if (live == null) paint(); else live.Animated(c, paint);
        }

        public static void Moving(Live? live, Canvas c, Action paint)
        {
            if (live == null) paint(); else live.Moving(c, paint);
        }

        public static string Hex(Rgb c) => c.ToString();
    }
}
