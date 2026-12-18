using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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
            _ = LoadPaintingAsync();
        }

        /// <summary>Swap the quick vignette for the mood's own miniature painting once it's ready.</summary>
        async Task LoadPaintingAsync()
        {
            var mood = Mood;
            var painting = await PaintedArt.StampAsync(mood);
            if (painting == null || mood != Mood) return;
            _image = painting;
            Raise(nameof(Image));
        }

        public string Name => Mood.Name;
        public string? Hint => string.IsNullOrWhiteSpace(Mood.Whisper) ? null : Mood.Whisper;
        public ImageSource Image => _image;

        public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

        public void Refresh(Mood mood)
        {
            Mood = mood;
            _image = Paint(mood);
            Raise(nameof(Image)); Raise(nameof(Name));
            _ = LoadPaintingAsync();
        }

        public static int StableHash(string s) => PaintedArt.StableHash(s);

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

        /// <summary>One of Moodglaze's own paintings, rather than a picture tucked in by hand.</summary>
        public bool IsPainted { get; }
        public bool HasThumb => Thumb != null;
        public string Caption { get; }

        public PictureVM(string path, int index, string? medium = null)
        {
            Path = path;
            IsPainted = medium != null;
            Tilt = index % 2 == 0 ? -2.2 : 1.8;
            Caption = IsPainted
                ? (File.Exists(path) ? $"Made by Moodglaze, in {medium}" : $"Not made yet; click to make it now ({medium})")
                : System.IO.Path.GetFileName(path);
            if (!File.Exists(path)) return;
            try { Thumb = PaintedArt.Load(path, 180); }
            catch (Exception) { Thumb = null; }
        }
    }

    public sealed class SceneOptionVM
    {
        public SceneKind Kind { get; init; }
        public ImageSource Image { get; init; } = null!;
        public string Label { get; init; } = "";
    }
}
