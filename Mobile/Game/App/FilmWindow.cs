using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BoltAction.App.Sound;
using BoltAction.Core;
using BoltAction.Mobile;
using MfflManager.Theming;

namespace BoltAction.App.Film;

/// <summary>Plays the 3D film of a game, whole or turn by turn.</summary>
public sealed class FilmWindow : Window
{
    /// <summary>The picture, with the names and scores over it.</summary>
    private sealed class Screen : FrameworkElement
    {
        /// <summary>The window whose film is drawn here.</summary>
        public FilmWindow? Owner;
        internal override string PageKind => "film";
        internal override bool Draws => true;
        protected override void OnRender(DrawingContext dc)
        {
            if (Owner?._film is { } film && ActualWidth > 0) film.DrawWords(dc, Owner._time, Owner.View, ActualWidth, ActualHeight, Owner._names.IsChecked == true, 1);
        }
        internal override void Got(string what, JsonElement m)
        {
            if (what == "look") Owner?.Look(m.GetProperty("turn").GetDouble(), m.GetProperty("tilt").GetDouble(), m.GetProperty("near").GetDouble(), m.GetProperty("x").GetDouble(), m.GetProperty("y").GetDouble());
            else if (what == "nogl") Owner?.Note("This phone cannot show the 3D view.");
            else base.Got(what, m);
            Owner?.Dirty();
        }
    }

    private sealed record Part(string Name, double Start, double End) { public override string ToString() => Name; }

    private GameFilm _film = null!;
    private readonly Screen _screen = new() { Class = "screen" };
    private readonly Button _play, _reset;
    private readonly TextBlock _clockText = new() { Class = "time" }, _note = Ui.Hint("Drag to look around, drag with two fingers to move, and pinch to come nearer.");
    private readonly Slider _line = new() { Class = "grow", ToolTip = "Place in the film" };
    private readonly ComboBox _part = new() { ToolTip = "Which turns to show" }, _camera = new() { ToolTip = "Camera" }, _speed = new() { ToolTip = "Speed" };
    private readonly CheckBox _names = new() { Content = "All symbols", ToolTip = "Show the symbol of every unit, not only of those that act" };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _time, _last;
    private bool _playing = true, _setting, _dirty = true;

    private Camera View => _camera.SelectedIndex == 1 ? Camera.Table : Camera.Action;

    /// <summary>Builds the screen.</summary>
    private FilmWindow()
    {
        Title = "The battle in 3D";
        Class = "filming";
        GameFilm.LeastScale = 0.72;
        _screen.Owner = this;
        _play = Ui.Button("Pause", (_, _) => Play(!_playing), "main");
        _reset = Ui.Button("Camera back", (_, _) => Reset(), "link");
        _reset.Visibility = Visibility.Hidden;
        (_camera.ItemsSource, _camera.SelectedIndex) = (new[] { "Follows the action", "The whole table" }, 0);
        (_speed.ItemsSource, _speed.SelectedIndex) = (new[] { "0.5x", "1x", "2x", "4x" }, 1);
        _names.Click += (_, _) => Dirty();
        Content = Ui.Box("film", _screen, Ui.Box("controls", Ui.Box("line", _play, _line, _clockText), Ui.Box("picks", _part, _camera, _speed), Ui.Box("line", _names, _reset), _note));
    }

    /// <param name="lastTurn">Start with the last turn that was played, and not with the whole game.</param>
    private void Load(Replay replay, int side, bool lastTurn)
    {
        Gpu.Canvas = _screen.Id;
        _film = new GameFilm(replay, side);
        var over = replay.Game.Over;
        _part.Items.Add(new Part(over ? "The whole game" : "All turns so far", 0, _film.Length));
        foreach (var t in _film.Turns) _part.Items.Add(new Part(t.Turn == 0 ? "Setting up" : $"Turn {t.Turn}" + (!over && t.Turn > replay.TurnsDone ? " so far" : ""), t.Start, t.End));
        var last = _film.Turns.ToList().FindLastIndex(t => t.Turn > 0 && t.Turn <= replay.TurnsDone);
        _part.SelectionChanged += (_, _) => { _time = Shown.Start; Play(true); };
        _camera.SelectionChanged += (_, _) => Reset();
        _line.ValueChanged += (_, e) =>
        {
            if (_setting) return;
            (_time, _dirty) = (Shown.Start + e.NewValue, true);
            if (!_playing) Play(false);
        };
        _part.SelectedIndex = lastTurn && last >= 0 ? last + 1 : 0;
        CompositionTarget.Rendering += Frame;
        Bridge.Phone.KeepAwake(true);
        Closed += (_, _) =>
        {
            Speaker.Stop();
            CompositionTarget.Rendering -= Frame;
            Bridge.Phone.KeepAwake(!over);
            _film.Dispose();
        };
    }

    private Part Shown => (Part)_part.SelectedItem!;
    private void Dirty() => _dirty = true;
    private void Note(string text) => _note.Text = text;

    /// <summary>Draws the next picture of the film.</summary>
    private void Frame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var gone = Math.Min(0.1, now - _last);
        _last = now;
        if (!IsVisible) return;
        if (_playing)
        {
            var before = _time;
            _time += gone * new[] { 0.5, 1, 2, 4 }[_speed.SelectedIndex];
            if (_time >= Shown.End - 0.02) { _time = Shown.End - 0.02; Play(false); }
            foreach (var c in _film.Sounds(before, _time)) Speaker.Play(c.Effect, c.Loud, c.Side);
            _dirty = true;
        }
        int w = (int)_screen.ActualWidth, h = (int)_screen.ActualHeight;
        if (!_dirty || w < 16 || h < 16) return;
        _dirty = false;
        unsafe { _film.Draw(_time, View, w, h, null, 0); }
        _screen.InvalidateVisual();
        _setting = true;
        (_line.Minimum, _line.Maximum, _line.Value) = (0, Math.Round(Shown.End - Shown.Start, 1), Math.Round(_time - Shown.Start, 1));
        _setting = false;
        _clockText.Text = $"{Clock(_time - Shown.Start)} of {Clock(Shown.End - Shown.Start)}";
    }

    private static string Clock(double t) => $"{(int)t / 60}:{(int)t % 60:00}";

    private void Play(bool on)
    {
        if (on && _time >= Shown.End - 0.05) _time = Shown.Start;
        _playing = on;
        if (!on) Speaker.Stop();
        _play.Content = on ? "Pause" : _time >= Shown.End - 0.05 ? "Play again" : "Play";
        _dirty = true;
    }

    private void Look(double turn, double tilt, double near, double x, double y)
    {
        _film.Turned += turn * 0.006;
        _film.Tilted = Math.Clamp(_film.Tilted + tilt * 0.005, -1.4, 1.4);
        _film.Nearer = Math.Clamp(_film.Nearer / near, 0.25, 3.5);
        _film.Moved += new Vector2((float)(x * 0.09 * _film.Nearer), (float)(-y * 0.12 * _film.Nearer));
        _reset.Visibility = Visibility.Visible;
    }

    private void Reset()
    {
        (_film.Turned, _film.Tilted, _film.Nearer, _film.Moved) = (0, 0, 1, default);
        _reset.Visibility = Visibility.Hidden;
        _dirty = true;
    }

    /// <summary>Opens the film over a window, or says why it cannot be shown.</summary>
    public static void Open(Window owner, Replay replay, int side, bool lastTurn)
    {
        var film = new FilmWindow { Owner = owner };
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            film.Load(replay, side, lastTurn);
        }
        catch (InvalidOperationException ex)
        {
            Mouse.OverrideCursor = null;
            HelmDialog.Show(owner, ex.Message, "The 3D view cannot start", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally { Mouse.OverrideCursor = null; }
        film.ShowDialog();
    }
}
