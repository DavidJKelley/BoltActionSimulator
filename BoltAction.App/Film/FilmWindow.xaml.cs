using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BoltAction.App.Sound;
using BoltAction.Core;
using MfflManager.Theming;
using Microsoft.Win32;

namespace BoltAction.App.Film;

/// <summary>Plays the 3D film of a game, whole or turn by turn, and saves it as a video.</summary>
public partial class FilmWindow : Window
{
    /// <summary>The names and scores over the picture.</summary>
    private sealed class Words(FilmWindow owner) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth > 0) owner._film.DrawWords(dc, owner._time, owner.View, ActualWidth, ActualHeight, owner.NamesBox.IsChecked == true, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
    }

    private sealed record Part(string Name, double Start, double End) { public override string ToString() => Name; }

    private readonly GameFilm _film;
    private readonly Words _words;
    private readonly string _title;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private WriteableBitmap? _picture;
    private double _time, _last;
    private bool _playing = true, _setting, _stop, _saving, _dirty = true, _closed;
    private Point? _drag;

    private Camera View => CameraBox.SelectedIndex == 1 ? Camera.Table : Camera.Action;

    /// <param name="lastTurn">Start with the last turn that was played, and not with the whole game.</param>
    public FilmWindow(Replay replay, int side, bool lastTurn)
    {
        _film = new GameFilm(replay, side);
        InitializeComponent();
        _title = $"{replay.Game.Armies[side].Name} against {replay.Game.Armies[1 - side].Name}";
        Title = $"The battle in 3D · {_title}";
        _words = new(this) { IsHitTestVisible = false };
        Screen.Children.Add(_words);
        var over = replay.Game.Over;
        PartBox.Items.Add(new Part(over ? "The whole game" : "All turns so far", 0, _film.Length));
        foreach (var t in _film.Turns) PartBox.Items.Add(new Part(t.Turn == 0 ? "Setting up" : $"Turn {t.Turn}" + (!over && t.Turn > replay.TurnsDone ? " so far" : ""), t.Start, t.End));
        var last = _film.Turns.ToList().FindLastIndex(t => t.Turn > 0 && t.Turn <= replay.TurnsDone);
        PartBox.SelectedIndex = lastTurn && last >= 0 ? last + 1 : 0;
        CompositionTarget.Rendering += Frame;
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        (_closed, _stop) = (true, true);
        Speaker.Stop();
        CompositionTarget.Rendering -= Frame;
        if (!_saving) _film.Dispose();
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ======================================================================== Playing

    private Part Shown => (Part)PartBox.SelectedItem;

    private void Frame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var gone = Math.Min(0.1, now - _last);
        _last = now;
        if (_saving) return;
        if (_playing)
        {
            var before = _time;
            _time += gone * double.Parse((string)((ComboBoxItem)SpeedBox.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
            if (_time >= Shown.End - 0.02) { _time = Shown.End - 0.02; Play(false); }
            foreach (var c in _film.Sounds(before, _time)) Speaker.Play(c.Effect, c.Loud, c.Side);
            _dirty = true;
        }
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        // No more dots than the picture needs to look sharp
        var scale = Math.Min(dpi, 1920 / Math.Max(1, Screen.ActualWidth));
        int w = (int)(Screen.ActualWidth * scale), h = (int)(Screen.ActualHeight * scale);
        if (w < 16 || h < 16) return;
        if (_picture is null || _picture.PixelWidth != w || _picture.PixelHeight != h) { Picture.Source = _picture = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); _dirty = true; }
        if (!_dirty) return;
        _dirty = false;
        try
        {
            _picture.Lock();
            unsafe { _film.Draw(_time, View, w, h, (byte*)_picture.BackBuffer, _picture.BackBufferStride); }
            _picture.AddDirtyRect(new Int32Rect(0, 0, w, h));
        }
        catch (COMException)
        {
            // The graphics driver was restarted, for example by an update
            CompositionTarget.Rendering -= Frame;
            Note("The graphics card stopped answering. Close this window and open it again.");
        }
        finally { _picture.Unlock(); }
        _words.InvalidateVisual();
        ShowTime();
    }

    private static string Clock(double t) => $"{(int)t / 60}:{(int)t % 60:00}";

    private void ShowTime()
    {
        _setting = true;
        (Line.Minimum, Line.Maximum, Line.Value) = (0, Shown.End - Shown.Start, _time - Shown.Start);
        _setting = false;
        TimeText.Text = $"{Clock(_time - Shown.Start)} of {Clock(Shown.End - Shown.Start)}";
    }

    private void Play(bool on)
    {
        if (on && _time >= Shown.End - 0.05) _time = Shown.Start;
        _playing = on;
        if (!on) Speaker.Stop();
        PlayButton.Content = on ? "Pause" : _time >= Shown.End - 0.05 ? "Play again" : "Play";
        _dirty = true;
    }

    private void Play_Click(object sender, RoutedEventArgs e) => Play(!_playing);
    private void Line_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_setting) return;
        (_time, _dirty) = (Shown.Start + e.NewValue, true);
        if (!_playing) Play(false);
    }
    private void Part_Changed(object sender, SelectionChangedEventArgs e) { _time = Shown.Start; Play(true); }
    private void Camera_Changed(object sender, SelectionChangedEventArgs e) { if (_words is not null) Reset(); }
    private void Names_Click(object sender, RoutedEventArgs e) => _dirty = true;

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (_saving || e.OriginalSource is ComboBox or ComboBoxItem) return;
        switch (e.Key)
        {
            case Key.Space: Play(!_playing); e.Handled = true; break;
            case Key.Left or Key.Right when e.OriginalSource is not Slider: (_time, _dirty) = (Math.Clamp(_time + (e.Key == Key.Left ? -3 : 3), Shown.Start, Shown.End - 0.05), true); e.Handled = true; break;
        }
    }

    // ======================================================================== Looking around

    private void Screen_MouseDown(object sender, MouseButtonEventArgs e) { if (!_saving) { _drag = e.GetPosition(Screen); Screen.CaptureMouse(); } }
    private void Screen_MouseUp(object sender, MouseButtonEventArgs e) { _drag = null; Screen.ReleaseMouseCapture(); }
    private void Screen_MouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is not { } from || _saving) return;
        var at = e.GetPosition(Screen);
        var by = at - from;
        _drag = at;
        if (e.RightButton == MouseButtonState.Pressed) _film.Moved += new System.Numerics.Vector2((float)(by.X * 0.05 * _film.Nearer), (float)(-by.Y * 0.07 * _film.Nearer));
        else { _film.Turned += by.X * 0.006; _film.Tilted = Math.Clamp(_film.Tilted + by.Y * 0.005, -1.4, 1.4); }
        Looked();
    }
    private void Screen_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_saving) return;
        _film.Nearer = Math.Clamp(_film.Nearer * Math.Pow(0.9988, e.Delta), 0.25, 3.5);
        Looked();
    }
    private void Looked() { ResetButton.Visibility = Visibility.Visible; _dirty = true; }
    private void Reset_Click(object sender, RoutedEventArgs e) => Reset();
    private void Reset()
    {
        (_film.Turned, _film.Tilted, _film.Nearer, _film.Moved) = (0, 0, 1, default);
        ResetButton.Visibility = Visibility.Hidden;
        _dirty = true;
    }

    // ======================================================================== Saving

    private void Note(string text) => NoteText.Text = text;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = _title + (PartBox.SelectedIndex == 0 ? "" : ", " + Shown.Name.ToLowerInvariant());
        var dialog = new SaveFileDialog
        {
            Filter = "MP4 video|*.mp4", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            FileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".mp4"
        };
        if (dialog.ShowDialog(this) == true) await SaveTo(dialog.FileName);
    }
    private void Stop_Click(object sender, RoutedEventArgs e) => _stop = true;

    /// <summary>Writes the chosen part as it is shown now: the same camera, symbols and speed. In full HD with 30 pictures a second.</summary>
    public async Task SaveTo(string path)
    {
        const int width = 1920, height = 1080, rate = 30;
        var speed = double.Parse((string)((ComboBoxItem)SpeedBox.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
        var (from, to, camera, names) = (Shown.Start, Shown.End, View, NamesBox.IsChecked == true);
        var count = (int)((to - from) / speed * rate);
        (_saving, _stop) = (true, false);
        Play(false);
        foreach (var c in new UIElement[] { PlayButton, Line, PartBox, CameraBox, SpeedBox, NamesBox, SaveButton, ResetButton }) c.IsEnabled = false;
        SavePanel.Visibility = Visibility.Visible;
        string? failed = null;
        var part = path + ".part.mp4";
        var clock = Stopwatch.StartNew();
        try
        {
            var writing = Task.CompletedTask;
            var video = new VideoFile(part, width, height, rate, 8_000_000, SoundBank.Rate);
            try
            {
                var final = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                var letters = new byte[width * height * 4];
                // One picture is drawn while the one before is written
                var (mixer, sound, loud) = (new Mixer(), new short[SoundBank.Rate / rate * 2], AppSettings.Current is { Sound: true } wanted ? Math.Pow(wanted.Volume / 100, 0.5) : 0);
                byte[] pixels = new byte[width * height * 4], other = new byte[width * height * 4];
                for (var i = 0; i < count && !_stop; i++)
                {
                    var t = from + i * speed / rate;
                    unsafe { fixed (byte* p = pixels) _film.Draw(t, camera, width, height, p, width * 4); }
                    var words = new DrawingVisual();
                    using (var dc = words.RenderOpen()) _film.DrawWords(dc, t, camera, width, height, names, 1);
                    final.Clear();
                    final.Render(words);
                    final.CopyPixels(letters, width * 4, 0);
                    Lay(letters, pixels, width * 4);
                    await writing;
                    (pixels, other) = (other, pixels);
                    var ready = other;
                    foreach (var c in _film.Sounds(t, t + speed / rate)) mixer.Add(c.Effect, c.Loud * loud, c.Side, (c.At - t) / speed);
                    writing = Task.Run(() => { unsafe { fixed (byte* p = ready) video.Add(p); mixer.Mix(sound); fixed (short* q = sound) video.AddSound(q, sound.Length / 2); } });
                    if (i % 15 == 0)
                    {
                        Picture.Source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, other, width * 4);
                        _picture = null;
                        _time = t;
                        _words.InvalidateVisual();
                        SaveBar.Value = i / (double)count;
                        var left = i > 60 ? clock.Elapsed.TotalSeconds / i * (count - i) : 0;
                        SaveText.Text = left > 0 ? $"Saving the video, {Clock(left)} left" : "Saving the video";
                    }
                    // The window stays alive in between
                    if (i % 3 == 0) await Dispatcher.Yield(DispatcherPriority.Background);
                }
                await writing;
                if (!_stop) await Task.Run(video.Finish);
            }
            finally
            {
                // Never close the file under a picture that is being written
                await writing.ContinueWith(_ => { });
                video.Dispose();
            }
            if (!_stop) File.Move(part, path, true);
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OutOfMemoryException)
        {
            failed = ex is DllNotFoundException ? "Windows has no video support installed. Editions with an N need the Media Feature Pack." : ex.Message;
        }
        finally
        {
            try { File.Delete(part); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            _saving = false;
        }
        if (_closed) { _film.Dispose(); return; }
        foreach (var c in new UIElement[] { PlayButton, Line, PartBox, CameraBox, SpeedBox, NamesBox, SaveButton, ResetButton }) c.IsEnabled = true;
        SavePanel.Visibility = Visibility.Collapsed;
        (_dirty, _picture) = (true, null);
        if (failed is not null) HelmDialog.Show(this, failed, "The video could not be saved", MessageBoxButton.OK, MessageBoxImage.Error);
        Note(failed is not null ? "The video was not saved." : _stop ? "Saving was stopped. There is no video." : $"Saved: {path}");
    }

    /// <summary>Lays the words over the picture. Most of it has none.</summary>
    private static void Lay(byte[] words, byte[] picture, int row) => Parallel.For(0, picture.Length / row, y =>
    {
        var from = MemoryMarshal.Cast<byte, uint>(words.AsSpan(y * row, row));
        var to = MemoryMarshal.Cast<byte, uint>(picture.AsSpan(y * row, row));
        for (var x = 0; x < from.Length; x++)
        {
            var w = from[x];
            if (w == 0) continue;
            uint left = 255 - (w >> 24), p = to[x];
            to[x] = w + (((p & 0xFF00FF) * left >> 8) & 0xFF00FF) + (((p >> 8 & 0xFF) * left >> 8) << 8);
        }
    });

    /// <summary>Opens the film over a window, or says why it cannot be shown.</summary>
    public static void Open(Window owner, Replay replay, int side, bool lastTurn)
    {
        FilmWindow film;
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            film = new FilmWindow(replay, side, lastTurn) { Owner = owner };
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or InvalidOperationException)
        {
            Mouse.OverrideCursor = null;
            HelmDialog.Show(owner, ex.Message, "The 3D view cannot start", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally { Mouse.OverrideCursor = null; }
        film.ShowDialog();
    }
}
