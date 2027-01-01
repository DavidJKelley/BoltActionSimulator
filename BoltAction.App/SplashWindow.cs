using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BoltAction.App;

/// <summary>
/// Shows <see cref="SplashView"/> while the game loads. It has a thread of its own, so that the battle keeps moving while the
/// main thread builds the main window. A click or a key ends it as soon as everything is loaded.
/// </summary>
public sealed class SplashWindow : Window
{
    /// <summary>How long the picture stays at least, in seconds, unless somebody clicks.</summary>
    private const double Shortest = 6.5;

    private readonly SplashView _view = new() { Light = 0 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _loaded, _skip;
    private double _leaving = double.NaN;

    /// <summary>A window without a frame, as large as the screen allows.</summary>
    private SplashWindow()
    {
        Title = "Bolt Action battle simulator";
        (WindowStyle, ResizeMode, Background) = (WindowStyle.None, ResizeMode.NoResize, Brushes.Black);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var room = SystemParameters.WorkArea;
        var scale = Math.Min(1.25, Math.Min(room.Width * 0.8 / SplashView.FullWidth, room.Height * 0.85 / SplashView.FullHeight));
        (Width, Height) = (Math.Round(SplashView.FullWidth * scale), Math.Round(SplashView.FullHeight * scale));
        Content = new Viewbox { Child = _view, Stretch = Stretch.Fill };
        MouseDown += (_, _) => _skip = true;
        KeyDown += (_, e) => _skip |= e.Key is not (Key.System or Key.LeftAlt or Key.RightAlt);
        CompositionTarget.Rendering += Frame;
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= Frame;
            _done.TrySetResult();
            Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        };
    }

    /// <summary>Opens it on a thread of its own. Null when it cannot be shown; the game starts without it then.</summary>
    public static Task<SplashWindow?> Open(Action<Window>? prepare = null)
    {
        var opened = new TaskCompletionSource<SplashWindow?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var w = new SplashWindow();
                w.Dispatcher.UnhandledException += (_, e) => { e.Handled = true; w._done.TrySetResult(); w.Close(); };
                prepare?.Invoke(w);
                w.Show();
                opened.TrySetResult(w);
                Dispatcher.Run();
            }
            catch (Exception) { opened.TrySetResult(null); }
        }) { IsBackground = true, Name = "Splash" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return opened.Task;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var t = _view.Time = _clock.Elapsed.TotalSeconds;
        if (_loaded && double.IsNaN(_leaving) && (_skip || t > Shortest)) _leaving = t;
        _view.Light = double.IsNaN(_leaving) ? t / 0.6 : 1 - (t - _leaving) / 0.35;
        if (t > _leaving + 0.35) _done.TrySetResult();
        _view.InvalidateVisual();
    }

    /// <summary>Says what is loading. Can be called from any thread.</summary>
    public void Report(string status, double progress) => Dispatcher.BeginInvoke(() => (_view.Status, _view.Progress) = (status, progress));

    /// <summary>Everything is loaded: comes back once the picture has been seen, or somebody clicked.</summary>
    public Task Finish()
    {
        Dispatcher.BeginInvoke(() => { (_view.Status, _view.Progress, _loaded) = ("Ready", 1, true); });
        return _done.Task;
    }

    /// <summary>Closes the window from any thread.</summary>
    public void End() => Dispatcher.BeginInvoke(Close);
}
