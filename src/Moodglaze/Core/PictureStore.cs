using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Moodglaze.Core
{
    /// <summary>Each mood keeps its own folder of pictures under %AppData%\Moodglaze\pictures.</summary>
    public static class PictureStore
    {
        static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".bmp", ".jfif", ".gif", ".tif", ".tiff" };

        public static bool IsPicture(string path) => Allowed.Contains(Path.GetExtension(path));

        public static List<string> List(string moodId)
        {
            var dir = Paths.PicturesFor(moodId);
            return Directory.EnumerateFiles(dir)
                .Where(IsPicture)
                .OrderBy(f => File.GetCreationTimeUtc(f))
                .ToList();
        }

        /// <summary>Copies pictures into the mood's folder, so they stay even if the originals move.</summary>
        public static List<string> Add(string moodId, IEnumerable<string> files)
        {
            var dir = Paths.PicturesFor(moodId);
            var added = new List<string>();
            foreach (var src in files)
            {
                if (!File.Exists(src) || !IsPicture(src)) continue;
                var name = Path.GetFileNameWithoutExtension(src);
                var ext = Path.GetExtension(src);
                var dest = Path.Combine(dir, name + ext);
                for (int i = 2; File.Exists(dest); i++) dest = Path.Combine(dir, $"{name} ({i}){ext}");
                File.Copy(src, dest);
                added.Add(dest);
            }
            return added;
        }

        /// <summary>Removes a picture by sending it to the Recycle Bin, never deleting it outright.</summary>
        public static void Remove(string path)
        {
            if (!File.Exists(path)) return;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }

        public static void ForgetMood(string moodId)
        {
            var dir = Path.Combine(Paths.Pictures, moodId);
            if (!Directory.Exists(dir)) return;
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }
}
