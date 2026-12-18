using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Moodglaze.Core;

namespace Moodglaze.UI
{
    public partial class MoodWindow : Window
    {
        static readonly Color DefaultAccent = Color.FromRgb(0xC8, 0x74, 0x3A);

        readonly MoodEngine _engine;
        readonly Updater _updater;
        readonly ObservableCollection<object> _stamps = new();
        readonly ObservableCollection<PictureVM> _pile = new();

        bool _suppressTuck, _tucking, _busy, _loadingOptions;

        // mood maker state
        Mood? _editing;
        string _makerAccent = "#C8743A";
        SceneKind _makerScene = SceneKind.Golden;
        bool _deleteArmed;

        public event Action? Tucked;
        public event Action? QuitRequested;

        public MoodWindow(MoodEngine engine, Updater updater)
        {
            _engine = engine;
            _updater = updater;
            _updater.Changed += () => Dispatcher.BeginInvoke(RefreshUpdateNote);
            InitializeComponent();

            StampList.ItemsSource = _stamps;
            PileList.ItemsSource = _pile;
            BuildStamps();

            Deactivated += (_, _) => { if (!_suppressTuck) Tuck(); };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                if (MakerPage.Visibility == Visibility.Visible || SettingsPage.Visibility == Visibility.Visible) ShowMainPage();
                else if (IntroPage.Visibility == Visibility.Visible) EndIntro();
                else Tuck();
                e.Handled = true;
            };
            SizeChanged += (_, _) => PlaceNearTray();
            SourceInitialized += (_, _) => Theme.Backdrop(this);
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is Microsoft.Win32.UserPreferenceCategory.General or Microsoft.Win32.UserPreferenceCategory.Color)
                    Dispatcher.BeginInvoke(FollowSystemTheme);
            };

            DragEnter += OnDragOver; DragOver += OnDragOver;
            DragLeave += (_, _) => DropVeil.Visibility = Visibility.Collapsed;
            Drop += OnDrop;

            _engine.Changed += () => Dispatcher.BeginInvoke(Refresh);
            PaintedArt.Painted += _ => Dispatcher.BeginInvoke(RefreshPile);
        }

        // ------------------------------------------------------------ showing & hiding

        public void Present(bool intro = false)
        {
            FollowSystemTheme();
            ShowMainPage();
            if (intro) ShowIntro();
            Refresh();
            _tucking = false;
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 0;
            Show();
            PlaceNearTray();
            Activate();

            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
            var rise = new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(280))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Slide.BeginAnimation(TranslateTransform.YProperty, rise);
        }

        public void Tuck()
        {
            if (!IsVisible || _tucking) return;
            _tucking = true;
            Tucked?.Invoke();
            var fade = new DoubleAnimation(Root.Opacity, 0, TimeSpan.FromMilliseconds(90));
            fade.Completed += (_, _) =>
            {
                if (!_tucking) return; // reopened mid-fade
                Hide();
                DropVeil.Visibility = Visibility.Collapsed;
                _tucking = false;
            };
            Root.BeginAnimation(OpacityProperty, fade);
        }

        /// <summary>The menu wears Windows' own light or dark mode, which a mood may just have changed.</summary>
        void FollowSystemTheme()
        {
            bool was = Theme.Dark;
            Theme.Apply();
            if (was != Theme.Dark || IsVisible) Theme.Backdrop(this);
        }

        void PlaceNearTray()
        {
            if (!IsVisible) return;
            var wa = SystemParameters.WorkArea;
            var screen = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            const double gap = 12; // like Windows' own flyouts, a little off the taskbar and the screen edge

            bool taskbarTop = wa.Top > screen.Top;
            bool taskbarLeft = wa.Left > screen.Left;
            Left = taskbarLeft ? wa.Left + gap : wa.Right - ActualWidth - gap;
            Top = taskbarTop ? wa.Top + gap : wa.Bottom - ActualHeight - gap;
        }

        // ------------------------------------------------------------ the page

        void BuildStamps()
        {
            _stamps.Clear();
            int i = 0;
            foreach (var m in _engine.Settings.AllMoods) _stamps.Add(new StampVM(m, i++));
            _stamps.Add(new MakerStampVM());
        }

        void Refresh()
        {
            var mood = _engine.Current;

            foreach (var s in _stamps.OfType<StampVM>()) s.IsSelected = s.Mood.Id == mood?.Id;
            SetAccent(mood?.AccentColor ?? DefaultAccent);

            if (_busy) NowText.Text = "Applying…";
            else if (mood == null)
                NowText.Text = _engine.Settings.Original == null
                    ? "Pick a mood and your desktop follows."
                    : "No mood chosen.";
            else
                NowText.Text = string.IsNullOrWhiteSpace(mood.Whisper) ? mood.Name : $"{mood.Name} · {Capital(mood.Whisper)}";
            if (!_busy && mood != null && _engine.Painting)
                NowText.Text = $"Making a picture for {mood.Name}, in {PaintedArt.Medium(mood)}…";
            else if (!_busy && mood != null && _engine.PreparingLive)
                NowText.Text = $"Preparing {mood.Name}'s live scene (a minute or so)…";

            RestoreButton.IsEnabled = _engine.Settings.Original != null;
            RefreshPile();
            LoadOptions();
            RefreshUpdateNote();
        }

        void RefreshUpdateNote()
        {
            UpdateNote.Visibility = _updater.Ready != null ? Visibility.Visible : Visibility.Collapsed;
            UpdateNoteText.Text = $"Moodglaze {_updater.ReadyVersion} is ready";
            VersionText.Text = $"Moodglaze {_updater.CurrentVersion}";
            CheckUpdatesButton.Visibility = _updater.CanUpdate ? Visibility.Visible : Visibility.Collapsed;
            if (!_updater.CanUpdate) VersionText.Text += " (portable copy, updates itself only when installed)";
        }

        void ApplyUpdate_Click(object sender, RoutedEventArgs e) => _updater.ApplyAndRestart();

        async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdatesButton.IsEnabled = false;
            CheckUpdatesButton.Content = "Checking…";
            bool found = await _updater.CheckAsync();
            CheckUpdatesButton.Content = found ? "Update ready, see the moods page" : "You're up to date";
            CheckUpdatesButton.IsEnabled = true;
            RefreshUpdateNote();
        }

        void SetAccent(Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            Resources["MoodAccent"] = brush;
            var on = new SolidColorBrush(Theme.OnColour(c));
            on.Freeze();
            Resources["OnAccent"] = on;
        }

        void RefreshPile()
        {
            var mood = _engine.Current;
            _pile.Clear();
            if (mood == null)
            {
                PilePanel.Visibility = Visibility.Collapsed;
                PileHint.Visibility = Visibility.Visible;
                NextButton.IsEnabled = false;
                return;
            }

            PilePanel.Visibility = Visibility.Visible;
            PileHint.Visibility = Visibility.Collapsed;
            PileMoodName.Text = mood.Name;

            bool painted = _engine.Settings.PrefsFor(mood.Id).IncludePainted;
            var pics = PictureStore.List(mood.Id);
            int i = 0;
            if (painted)
            {
                var medium = PaintedArt.Medium(mood);
                foreach (var slot in PaintedArt.Slots(mood)) _pile.Add(new PictureVM(slot, i++, medium));
            }
            foreach (var p in pics) _pile.Add(new PictureVM(p, i++));

            string yours = pics.Count switch { 0 => "", 1 => "one of yours", _ => $"{pics.Count} of yours" };
            PileCount.Text = (painted, pics.Count) switch
            {
                (true, 0) => "Moodglaze's picture",
                (true, _) => "Moodglaze's + " + yours,
                (false, 0) => "",
                _ => pics.Count == 1 ? "1 picture" : $"{pics.Count} pictures",
            };
            PileEmpty.Visibility = !painted && pics.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PileEmpty.Text = "No pictures yet, so the desktop shows a plain wash of this mood's colour. Drop some here.";
            bool live = _engine.LiveWanted(mood);
            NextButton.IsEnabled = _engine.Rotation(mood).Count > 1 && _engine.Settings.ChangeWallpaper && !live;

            _loadingOptions = true;
            OptPainted.IsChecked = painted;
            bool canLive = LiveDesktop.Available;
            OptLive.IsChecked = canLive && _engine.Settings.PrefsFor(mood.Id).Live;
            OptLive.IsEnabled = canLive && _engine.Settings.ChangeWallpaper;
            if (!canLive) OptLiveText.Text = "Live scene (needs Microsoft Edge WebView2)";
            IntervalRow.IsEnabled = !live;
            IntervalRow.Opacity = live ? .45 : 1;
            IntervalRow.ToolTip = live ? "A live scene stays put; turn it off to change pictures again" : null;
            int minutes = _engine.Settings.PrefsFor(mood.Id).IntervalMinutes;
            (minutes switch { 15 => Every15, 60 => Every60, 1440 => Every1440, 0 => Every0, _ => Every60 }).IsChecked = true;
            _loadingOptions = false;
        }

        void LoadOptions()
        {
            _loadingOptions = true;
            var s = _engine.Settings;
            OptWallpaper.IsChecked = s.ChangeWallpaper;
            OptLightDark.IsChecked = s.ChangeLightDark;
            OptAccent.IsChecked = s.ChangeAccent;
            OptTaskbar.IsChecked = s.TintTaskbar;
            OptTaskbar.IsEnabled = s.ChangeAccent;
            OptStartup.IsChecked = StartWithWindows.IsOn;
            OptBattery.IsChecked = s.PauseOnBattery;
            _loadingOptions = false;
        }

        static string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s[1..];

        // ------------------------------------------------------------ choosing a mood

        async void Stamp_Click(object sender, RoutedEventArgs e)
        {
            if (_busy || ((FrameworkElement)sender).Tag is not StampVM vm) return;
            _busy = true;
            foreach (var s in _stamps.OfType<StampVM>()) s.IsSelected = s == vm;
            SetAccent(vm.Mood.AccentColor);
            NowText.Text = "Applying…";
            try { await _engine.ApplyAsync(vm.Mood); }
            catch (Exception ex) { NowText.Text = "Windows wouldn't allow that change: " + ex.Message; }
            finally { _busy = false; }
            Refresh();
        }

        void Stamp_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).Tag is StampVM { Mood.IsCustom: true } vm)
            {
                OpenMaker(vm.Mood);
                e.Handled = true;
            }
        }

        async void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            NowText.Text = "Restoring…";
            try { await _engine.RestoreOriginalAsync(); }
            finally { _busy = false; }
            Refresh();
            NowText.Text = "Back to your usual look. Pick a mood whenever you like.";
        }

        async void Next_Click(object sender, RoutedEventArgs e) => await _engine.NextPictureAsync();

        void Quit_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke();

        // ------------------------------------------------------------ the pile

        async void AddPictures_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Add pictures to this mood",
                Multiselect = true,
                Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.jfif;*.gif;*.tif;*.tiff",
            };
            _suppressTuck = true;
            bool ok;
            try { ok = dlg.ShowDialog(this) == true; }
            finally { _suppressTuck = false; }
            Activate();
            if (ok) await AddFilesAsync(dlg.FileNames);
        }

        async Task AddFilesAsync(IEnumerable<string> files)
        {
            var mood = _engine.Current;
            if (mood == null) return;
            var added = PictureStore.Add(mood.Id, files);
            RefreshPile();
            if (added.Count > 0) await _engine.ShowPictureAsync(added[0]);
        }

        async void Picture_Click(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).Tag is PictureVM p) await _engine.ShowPictureAsync(p.Path);
        }

        async void IncludePainted_Click(object sender, RoutedEventArgs e)
        {
            var mood = _engine.Current;
            if (_loadingOptions || mood == null) return;
            _engine.Settings.PrefsFor(mood.Id).IncludePainted = OptPainted.IsChecked == true;
            _engine.Save();
            RefreshPile();
            await _engine.NextPictureAsync();
        }

        async void Live_Click(object sender, RoutedEventArgs e)
        {
            var mood = _engine.Current;
            if (_loadingOptions || mood == null) return;
            _engine.Settings.PrefsFor(mood.Id).Live = OptLive.IsChecked == true;
            _engine.Save();
            RefreshPile();
            await _engine.RefreshLiveAsync();
            Refresh();
        }

        void RemovePicture_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).Tag is not PictureVM { IsPainted: false } p) return;
            _suppressTuck = true;
            try { PictureStore.Remove(p.Path); }
            catch (Exception) { /* the file may be in use or already gone */ }
            finally { _suppressTuck = false; }
            RefreshPile();
        }

        void PileScroll_Wheel(object sender, MouseWheelEventArgs e)
        {
            PileScroll.ScrollToHorizontalOffset(PileScroll.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        }

        void Interval_Checked(object sender, RoutedEventArgs e)
        {
            if (_loadingOptions || _engine.Current is not Mood mood) return;
            _engine.Settings.PrefsFor(mood.Id).IntervalMinutes = int.Parse((string)((FrameworkElement)sender).Tag);
            _engine.Save();
            _engine.Schedule();
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            bool ok = _engine.Current != null && MakerPage.Visibility != Visibility.Visible &&
                      e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Any(PictureStore.IsPicture);
            e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
            if (ok)
            {
                DropVeilMood.Text = $"to {_engine.Current!.Name}";
                DropVeil.Visibility = Visibility.Visible;
            }
            e.Handled = true;
        }

        async void OnDrop(object sender, DragEventArgs e)
        {
            DropVeil.Visibility = Visibility.Collapsed;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) await AddFilesAsync(files);
        }

        // ------------------------------------------------------------ little settings

        void Settings_Click(object sender, RoutedEventArgs e)
        {
            bool open = SettingsPage.Visibility != Visibility.Visible;
            SettingsPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            MainPage.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            if (!open) CheckUpdatesButton.Content = "Check for updates";
        }

        async void Option_Click(object sender, RoutedEventArgs e)
        {
            if (_loadingOptions) return;
            var s = _engine.Settings;
            s.ChangeWallpaper = OptWallpaper.IsChecked == true;
            s.ChangeLightDark = OptLightDark.IsChecked == true;
            s.ChangeAccent = OptAccent.IsChecked == true;
            s.TintTaskbar = OptTaskbar.IsChecked == true;
            OptTaskbar.IsEnabled = s.ChangeAccent;
            _engine.Save();
            await _engine.ReapplyColoursAsync();
            if (sender == OptWallpaper)
            {
                await _engine.RefreshLiveAsync();
                if (s.ChangeWallpaper) await _engine.NextPictureAsync();
            }
            RefreshPile();
        }

        void Battery_Click(object sender, RoutedEventArgs e)
        {
            if (_loadingOptions) return;
            _engine.Settings.PauseOnBattery = OptBattery.IsChecked == true;
            _engine.Save();
            _engine.Live?.Recheck();
        }

        void Startup_Click(object sender, RoutedEventArgs e)
        {
            try { StartWithWindows.Set(OptStartup.IsChecked == true); }
            catch (Exception) { OptStartup.IsChecked = StartWithWindows.IsOn; }
        }

        // ------------------------------------------------------------ the first-run intro

        static readonly (string glyph, string title, string text)[] IntroSlides =
        {
            ("\uE790", "Pick a mood", "Each mood changes your wallpaper, light or dark mode, accent colour and taskbar together, in one click."),
            ("\uE91B", "Make it yours", "Add your own pictures to any mood, or let its scene come alive behind your desktop icons."),
            ("\uE823", "Waiting in the tray", "Moodglaze lives by the clock. Click its icon whenever the day feels different."),
        };
        int _introAt;

        void ShowIntro()
        {
            _introAt = 0;
            MainPage.Visibility = Visibility.Collapsed;
            IntroPage.Visibility = Visibility.Visible;
            ShowIntroSlide();
        }

        void ShowIntroSlide()
        {
            var (glyph, title, text) = IntroSlides[_introAt];
            IntroGlyph.Text = glyph;
            IntroTitle.Text = title;
            IntroText.Text = text;
            bool last = _introAt == IntroSlides.Length - 1;
            IntroNext.Content = last ? "Pick a mood" : "Next";
            IntroSkip.Visibility = last ? Visibility.Hidden : Visibility.Visible;

            IntroDots.Children.Clear();
            for (int i = 0; i < IntroSlides.Length; i++)
            {
                var dot = new System.Windows.Shapes.Rectangle
                {
                    Width = i == _introAt ? 16 : 6, Height = 6, RadiusX = 3, RadiusY = 3, Margin = new Thickness(3, 0, 3, 0),
                };
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, i == _introAt ? "MoodAccent" : "TextFaint");
                IntroDots.Children.Add(dot);
            }

            IntroSlide.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            var slide = new TranslateTransform();
            IntroSlide.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_introAt == 0 ? 0 : 16, 0, TimeSpan.FromMilliseconds(260))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        void IntroNext_Click(object sender, RoutedEventArgs e)
        {
            if (_introAt < IntroSlides.Length - 1) { _introAt++; ShowIntroSlide(); }
            else EndIntro();
        }

        void IntroSkip_Click(object sender, RoutedEventArgs e) => EndIntro();

        void EndIntro()
        {
            IntroPage.Visibility = Visibility.Collapsed;
            MainPage.Visibility = Visibility.Visible;
            MainPage.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }

        // ------------------------------------------------------------ the mood maker

        void NewMood_Click(object sender, RoutedEventArgs e) => OpenMaker(null);

        void OpenMaker(Mood? existing)
        {
            _editing = existing;
            _deleteArmed = false;
            MakerDelete.Content = "Delete";
            MakerTitle.Text = existing == null ? "New mood" : "Edit mood";
            MakerDelete.Visibility = existing == null ? Visibility.Collapsed : Visibility.Visible;

            _loadingOptions = true;
            MakerName.Text = existing?.Name ?? "";
            MakerWhisper.Text = existing?.Whisper ?? "";
            (existing?.Dark == true ? MakerDim : MakerBright).IsChecked = true;
            _makerAccent = existing?.Accent ?? MoodLibrary.AccentSwatches[new Random().Next(MoodLibrary.AccentSwatches.Count)];
            _makerScene = existing?.Scene ?? SceneKind.Golden;
            _loadingOptions = false;

            BuildSwatches();
            BuildSceneChoices();
            UpdateMakerPreview();

            MainPage.Visibility = Visibility.Collapsed;
            SettingsPage.Visibility = Visibility.Collapsed;
            MakerPage.Visibility = Visibility.Visible;
            MakerName.Focus();
        }

        void ShowMainPage()
        {
            MakerPage.Visibility = Visibility.Collapsed;
            SettingsPage.Visibility = Visibility.Collapsed;
            IntroPage.Visibility = Visibility.Collapsed;
            MainPage.Visibility = Visibility.Visible;
            SetAccent(_engine.Current?.AccentColor ?? DefaultAccent);
        }

        Mood MakerMood() => new()
        {
            Id = _editing?.Id ?? "preview",
            Name = string.IsNullOrWhiteSpace(MakerName.Text) ? "Untitled" : MakerName.Text.Trim(),
            Whisper = MakerWhisper.Text.Trim(),
            Dark = MakerDim.IsChecked == true,
            Accent = _makerAccent,
            Scene = _makerScene,
            IsCustom = true,
        };

        void BuildSwatches()
        {
            SwatchPanel.Children.Clear();
            var swatches = MoodLibrary.AccentSwatches.ToList();
            if (!swatches.Contains(_makerAccent, StringComparer.OrdinalIgnoreCase)) swatches.Add(_makerAccent);

            foreach (var hex in swatches)
            {
                var rb = new RadioButton
                {
                    Style = (Style)FindResource("PaintDot"),
                    GroupName = "swatch",
                    Background = new SolidColorBrush(Tones.Parse(hex)),
                    Tag = hex,
                    ToolTip = hex,
                    IsChecked = string.Equals(hex, _makerAccent, StringComparison.OrdinalIgnoreCase),
                };
                rb.Checked += (_, _) => { _makerAccent = hex; BuildSceneChoices(); UpdateMakerPreview(); };
                SwatchPanel.Children.Add(rb);
            }

            var any = new Button
            {
                Style = (Style)FindResource("AddSpot"),
                Width = 26, Height = 26, Margin = new Thickness(0, 0, 6, 6),
                ToolTip = "Any colour",
                Content = new TextBlock { Text = "\uE710", Style = (Style)FindResource("Glyph"), FontSize = 10 },
            };
            any.Click += (_, _) => PickAnyColour();
            SwatchPanel.Children.Add(any);
        }

        void PickAnyColour()
        {
            var c = Tones.Parse(_makerAccent);
            using var dlg = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true,
                Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B),
            };
            _suppressTuck = true;
            try
            {
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _makerAccent = Tones.ToHex(Color.FromRgb(dlg.Color.R, dlg.Color.G, dlg.Color.B));
                    BuildSwatches();
                    BuildSceneChoices();
                    UpdateMakerPreview();
                }
            }
            finally { _suppressTuck = false; }
            Activate();
        }

        void BuildSceneChoices()
        {
            ScenePanel.Children.Clear();
            var labels = new Dictionary<SceneKind, string>
            {
                [SceneKind.Rain] = "Rain", [SceneKind.Golden] = "Golden hills", [SceneKind.Forest] = "Forest",
                [SceneKind.Night] = "Moonlit lake", [SceneKind.Snow] = "Snowfall", [SceneKind.Seaside] = "Seaside",
            };
            foreach (SceneKind kind in Enum.GetValues(typeof(SceneKind)))
            {
                var m = MakerMood(); m.Scene = kind; m.Id = "scene-" + kind;
                var rb = new RadioButton
                {
                    Style = (Style)FindResource("SceneChoice"),
                    GroupName = "scene",
                    IsChecked = kind == _makerScene,
                    ToolTip = labels[kind],
                    Content = new Image { Width = 58, Height = 44, Stretch = Stretch.UniformToFill, Source = Art.StampPainter.Paint(m, 112, 96, 7) },
                };
                var k = kind;
                rb.Checked += (_, _) => { _makerScene = k; UpdateMakerPreview(); };
                ScenePanel.Children.Add(rb);
            }
        }

        void UpdateMakerPreview()
        {
            var m = MakerMood();
            MakerPreview.ImageSource = StampVM.Paint(m);
            MakerPreviewName.Text = m.Name;
            SetAccent(m.AccentColor);
        }

        void Maker_Changed(object sender, RoutedEventArgs e)
        {
            if (_loadingOptions || MakerPreview == null) return;
            if (sender == MakerName) { MakerPreviewName.Text = string.IsNullOrWhiteSpace(MakerName.Text) ? "Untitled" : MakerName.Text.Trim(); return; }
            UpdateMakerPreview();
        }

        void MakerSave_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(MakerName.Text))
            {
                MakerName.Focus();
                var nudge = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(320) };
                foreach (var (x, t) in new[] { (-6.0, 50), (5.0, 110), (-3.0, 170), (2.0, 230), (0.0, 320) })
                    nudge.KeyFrames.Add(new LinearDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t))));
                var tt = new TranslateTransform();
                MakerName.RenderTransform = tt;
                tt.BeginAnimation(TranslateTransform.XProperty, nudge);
                return;
            }

            var made = MakerMood();
            var settings = _engine.Settings;
            if (_editing != null)
            {
                int idx = settings.CustomMoods.FindIndex(m => m.Id == _editing.Id);
                if (idx >= 0) settings.CustomMoods[idx] = made;
            }
            else
            {
                made.Id = "custom-" + Guid.NewGuid().ToString("N")[..8];
                settings.CustomMoods.Add(made);
            }
            _engine.Save();
            BuildStamps();
            ShowMainPage();

            // a brand-new mood (or the one already in use) is applied straight away
            if (_editing == null || settings.CurrentMoodId == made.Id)
            {
                var vm = _stamps.OfType<StampVM>().First(s => s.Mood.Id == made.Id);
                Stamp_Click(new FrameworkElement { Tag = vm }, e);
            }
            else Refresh();
        }

        void MakerCancel_Click(object sender, RoutedEventArgs e) => ShowMainPage();

        void MakerDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_editing == null) return;
            if (!_deleteArmed)
            {
                _deleteArmed = true;
                MakerDelete.Content = "Click again to delete (its pictures go to the Recycle Bin)";
                return;
            }

            var s = _engine.Settings;
            s.CustomMoods.RemoveAll(m => m.Id == _editing.Id);
            s.Prefs.Remove(_editing.Id);
            if (s.CurrentMoodId == _editing.Id) s.CurrentMoodId = null;
            _suppressTuck = true;
            PaintedArt.Forget(_editing.Id);
            try { PictureStore.ForgetMood(_editing.Id); }
            catch (Exception) { }
            finally { _suppressTuck = false; }
            _engine.Save();
            _engine.Schedule();
            BuildStamps();
            ShowMainPage();
            Refresh();
        }
    }
}
