using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Moodglaze.Art;
using Moodglaze.Core;

namespace Moodglaze.UI
{
    public abstract class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class StampVM : Bindable
    {
        public Mood Mood { get; private set; }
        public double Tilt { get; }
        public string Denomination { get; }

        ImageSource _image;
        bool _isSelected;

        public StampVM(Mood mood, int index)
        {
            Mood = mood;
            var r = new Random(StableHash(mood.Id) ^ 0x5f3759df);
            Tilt = (r.NextDouble() - .5) * 5.0;
            Denomination = (new[] { "5", "8", "12", "15", "20", "25", "30", "40" })[index % 8];
            _image = Paint(mood);
        }

        public string Name => Mood.Name;
        public ImageSource Image => _image;

        public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

        public void Refresh(Mood mood)
        {
            Mood = mood;
            _image = Paint(mood);
            Raise(nameof(Image)); Raise(nameof(Name));
        }

        /// <summary>string.GetHashCode changes every run; stamps should look the same every day.</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s) { h ^= c; h *= 16777619; }
                return (int)(h & 0x7fffffff);
            }
        }

        public static ImageSource Paint(Mood mood) =>
            StampPainter.Paint(mood, 184, 200, StableHash(mood.Id) % 10_000);
    }

    /// <summary>The empty, dashed stamp that starts the mood maker.</summary>
    public sealed class MakerStampVM { }

    public sealed class PictureVM
    {
        public string Path { get; }
        public ImageSource? Thumb { get; }
        public double Tilt { get; }

        public PictureVM(string path, int index)
        {
            Path = path;
            Tilt = index % 2 == 0 ? -2.2 : 1.8;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad; // don't keep the file locked
                bmp.DecodePixelWidth = 180;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                Thumb = bmp;
            }
            catch (Exception) { Thumb = null; }
        }

        public string FileName => System.IO.Path.GetFileName(Path);
    }

    public sealed class SceneOptionVM
    {
        public SceneKind Kind { get; init; }
        public ImageSource Image { get; init; } = null!;
        public string Label { get; init; } = "";
    }
}
