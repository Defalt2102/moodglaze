using System;
using System.Diagnostics;
using System.IO;
using Moodglaze.Art;
using Moodglaze.Art.Engine;

// usage: ArtPreview <outDir> [scene|all] [width] [height] [seeds]
//   e.g. ArtPreview out Golden 1920 1080 1,2,3
string outDir = args.Length > 0 ? args[0] : "preview";
string which = args.Length > 1 ? args[1] : "all";
int w = args.Length > 2 ? int.Parse(args[2]) : 1920;
int h = args.Length > 3 ? int.Parse(args[3]) : 1080;
var seeds = (args.Length > 4 ? args[4] : "1").Split(',');
Directory.CreateDirectory(outDir);

foreach (ArtScene scene in Enum.GetValues<ArtScene>())
{
    if (which != "all" && !scene.ToString().Equals(which, StringComparison.OrdinalIgnoreCase)) continue;
    foreach (var s in seeds)
    {
        int seed = int.Parse(s);
        var sw = Stopwatch.StartNew();
        var c = Wallpapers.Paint(scene, w, h, seed);
        var px = c.ToBgra();
        var path = Path.Combine(outDir, $"{scene}-{seed}-{c.W}x{c.H}.png");
        Png.Save(path, px, c.W, c.H);
        Console.WriteLine($"{path}  {sw.ElapsedMilliseconds} ms");
    }
}
