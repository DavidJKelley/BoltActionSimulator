using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace BoltAction.App;

/// <summary>
/// A little movement behind a window: battle smoke that drifts by and embers that rise. The graphics card moves the pictures, so
/// it costs next to nothing. It stays still when animations are switched off in Windows.
/// </summary>
public sealed class Drift : Canvas
{
    private static readonly ImageSource Smoke = SplashView.Picture("smoke.png");
    private static readonly Brush Ember = SplashView.Frozen(new RadialGradientBrush(Color.FromRgb(0xFF, 0xC8, 0x7A), Color.FromArgb(0, 0xFF, 0x8A, 0x2E)));

    /// <summary>How well it can be seen: 1 suits a background with controls on it.</summary>
    public double Strength { get; set; } = 1;

    /// <summary>Windows is set to show animations.</summary>
    public static bool Allowed => SystemParameters.ClientAreaAnimation;

    /// <summary>Starts when the window is shown and stops when it is closed.</summary>
    public Drift()
    {
        (IsHitTestVisible, ClipToBounds) = (false, true);
        IsVisibleChanged += (_, _) => Fill();
        SizeChanged += (_, e) =>
        {
            // Not at every step while a window is being resized
            if (Children.Count == 0 || Math.Abs(e.NewSize.Width - _filled.Width) > 200 || Math.Abs(e.NewSize.Height - _filled.Height) > 150) Fill();
        };
    }

    private Size _filled;

    private void Fill()
    {
        Children.Clear();
        if (!IsVisible || !Allowed || ActualWidth < 50 || ActualHeight < 50) return;
        double w = ActualWidth, h = ActualHeight;
        _filled = new(w, h);
        var r = new Random(5);

        for (var i = 0; i < 7; i++)
        {
            var size = 380 + 320 * r.NextDouble();
            var puff = new Image { Source = Smoke, Width = size, Height = size, Opacity = (0.10 + 0.06 * r.NextDouble()) * Strength, RenderTransformOrigin = new(0.5, 0.5) };
            RenderOptions.SetBitmapScalingMode(puff, BitmapScalingMode.LowQuality);
            SetTop(puff, h * (0.15 + 0.85 * r.NextDouble()) - size / 2);
            var (move, turn) = (new TranslateTransform(), new RotateTransform(r.Next(360)));
            puff.RenderTransform = new TransformGroup { Children = { turn, move } };
            Children.Add(puff);
            var time = 70 + 60 * r.NextDouble();
            Forever(move, TranslateTransform.XProperty, w + 20, -size - 20, time, r.NextDouble());
            Forever(turn, RotateTransform.AngleProperty, turn.Angle, turn.Angle + (r.Next(2) == 0 ? 360 : -360), 160 + 80 * r.NextDouble(), 0);
        }

        for (var i = 0; i < 26; i++)
        {
            var size = 3 + 4 * r.NextDouble();
            var ember = new Ellipse { Width = size, Height = size, Fill = Ember, Opacity = 0 };
            SetLeft(ember, w * r.NextDouble());
            var move = new TranslateTransform();
            ember.RenderTransform = move;
            Children.Add(ember);
            double time = 11 + 12 * r.NextDouble(), start = r.NextDouble(), rise = h * (0.45 + 0.55 * r.NextDouble());
            Forever(move, TranslateTransform.YProperty, h + 10, h - rise, time, start);
            Forever(move, TranslateTransform.XProperty, 0, -60 - 110 * r.NextDouble(), time, start);
            var glow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(time), RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-time * start) };
            var bright = Math.Min(1, (0.35 + 0.35 * r.NextDouble()) * Strength);
            foreach (var (at, value) in new[] { (0.0, 0.0), (0.12, bright), (0.45, bright * 0.55), (0.6, bright), (1, 0) }) glow.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromPercent(at)));
            Timeline.SetDesiredFrameRate(glow, 20);
            ember.BeginAnimation(OpacityProperty, glow);
        }

        static void Forever(Animatable what, DependencyProperty property, double from, double to, double seconds, double start)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-seconds * start) };
            Timeline.SetDesiredFrameRate(a, 30);
            what.BeginAnimation(property, a);
        }
    }
}
