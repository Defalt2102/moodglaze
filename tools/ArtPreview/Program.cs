using System;
using System.Diagnostics;
using System.IO;
using Moodglaze.Art;
using Moodglaze.Art.Engine;

// usage: ArtPreview <outDir> [scene|all] [width] [height] [seeds] [live]
//   e.g. ArtPreview out Golden 1920 1080 1,2,3
//   with "live" last, each painting is exported as live layers into <outDir>/<scene>-<seed>/
string outDir = args.Length > 0 ? args[0] : "preview";
string which = args.Length > 1 ? args[1] : "all";
int w = args.Length > 2 ? int.Parse(args[2]) : 1920;
int h = args.Length > 3 ? int.Parse(args[3]) : 1080;
var seeds = (args.Length > 4 ? args[4] : "1").Split(',');
bool live = args.Length > 5 && args[5] == "live";
Directory.CreateDirectory(outDir);

foreach (ArtScene scene in Enum.GetValues<ArtScene>())
{
    if (which != "all" && !scene.ToString().Equals(which, StringComparison.OrdinalIgnoreCase)) continue;
    foreach (var s in seeds)
    {
        int seed = int.Parse(s);
        var sw = Stopwatch.StartNew();
        if (live)
        {
            var dir = Path.Combine(outDir, $"{scene}-{seed}");
            Directory.CreateDirectory(dir);
            LiveScene.Export(scene, w, h, seed, new PngWriter(dir));
            Console.WriteLine($"{dir}  {sw.ElapsedMilliseconds} ms");
            continue;
        }
        var c = Wallpapers.Paint(scene, w, h, seed);
        var px = c.ToBgra();
        var path = Path.Combine(outDir, $"{scene}-{seed}-{c.W}x{c.H}.png");
        Png.Save(path, px, c.W, c.H);
        Console.WriteLine($"{path}  {sw.ElapsedMilliseconds} ms");
    }
}

sealed class PngWriter : IPictureWriter
{
    readonly string _dir;
    public PngWriter(string dir) => _dir = dir;
    string Save(string name, byte[] data, int w, int h, Png.Kind kind)
    {
        var file = name + ".png";
        using var f = File.Create(Path.Combine(_dir, file));
        Png.Write(f, data, w, h, kind);
        return file;
    }
    public string Opaque(string name, byte[] bgra, int w, int h) => Save(name, bgra, w, h, Png.Kind.Rgb);
    public string Clear(string name, byte[] bgra, int w, int h) => Save(name, bgra, w, h, Png.Kind.Rgba);
    public string Grey(string name, byte[] grey, int w, int h) => Save(name, grey, w, h, Png.Kind.Grey);
    public void Text(string name, string text) => File.WriteAllText(Path.Combine(_dir, name), text);
}
