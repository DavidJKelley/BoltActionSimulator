using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>Draws a chart in the window. Bars grow when they appear, and everything explains itself under the mouse.</summary>
public static class ChartView
{
    private static Brush C(string hex) => SplashView.Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));

    // Cyan and rose a step darker than in the rest of the window: these two can be told apart with every kind of colour vision
    /// <summary>The colours of the first army, the second army, and what belongs to neither.</summary>
    public static readonly Brush First = C("#2FA8C6"), Second = C("#E0566B"), Neutral = C("#566074");
    private static readonly Brush FirstTrack = C("#17404D"), SecondTrack = C("#55252E"), Grid = C("#1F2838"), Over = C("#12E7ECF5");

    /// <summary>The brush for an ink of a chart.</summary>
    public static Brush Paint(Ink ink) => ink switch
    {
        Ink.First => First, Ink.Second => Second, Ink.Neutral => Neutral, Ink.FirstTrack => FirstTrack, Ink.SecondTrack => SecondTrack, Ink.Grid => Grid,
        Ink.Dim => UnitRow.Theme("DimBrush"), Ink.Surface => UnitRow.Theme("VoidBrush"), _ => UnitRow.Theme("TextBrush")
    };

    /// <summary>A chart as a control, with its title.</summary>
    public static FrameworkElement Show(Chart chart)
    {
        var sheet = new Canvas { Width = Chart.Width, Height = chart.Height };
        var bars = 0;
        foreach (var m in chart.Marks)
            switch (m)
            {
                case Bar { W: > 0, H: > 0 } b:
                    var bar = new System.Windows.Shapes.Path { Data = Geometry.Parse(Chart.Outline(b)), Fill = Paint(b.Ink) };
                    if (b.End != BarEnd.None && Drift.Allowed) Grow(bar, b, Math.Min(400, bars++ * 12));
                    sheet.Children.Add(bar);
                    break;
                case Stroke s:
                    var line = new Polyline { Points = new(s.Points.Select(p => new Point(p.X, p.Y))), Stroke = Paint(s.Ink), StrokeThickness = s.Width, StrokeLineJoin = PenLineJoin.Round };
                    if (s.Dashed) line.StrokeDashArray = [6 / s.Width, 4 / s.Width];
                    sheet.Children.Add(line);
                    break;
                case Dot d:
                    var dot = new Ellipse { Width = 2 * d.R, Height = 2 * d.R, Fill = Paint(d.Ink) };
                    Canvas.SetLeft(dot, d.X - d.R);
                    Canvas.SetTop(dot, d.Y - d.R);
                    sheet.Children.Add(dot);
                    break;
                case Words w:
                    var text = new TextBlock { Text = w.Text, FontSize = w.Size, Foreground = Paint(w.Ink), FontWeight = w.Bold ? FontWeights.SemiBold : FontWeights.Normal };
                    text.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                    Canvas.SetLeft(text, w.X - text.DesiredSize.Width * w.Anchor);
                    Canvas.SetTop(text, w.Y - text.DesiredSize.Height / 2);
                    sheet.Children.Add(text);
                    break;
                case Hit h:
                    var area = new Rectangle { Width = h.W, Height = h.H, Fill = Brushes.Transparent, ToolTip = h.Tip };
                    ToolTipService.SetInitialShowDelay(area, 80);
                    ToolTipService.SetBetweenShowDelay(area, 0);
                    ToolTipService.SetShowDuration(area, 60000);
                    area.MouseEnter += (_, _) => area.Fill = Over;
                    area.MouseLeave += (_, _) => area.Fill = Brushes.Transparent;
                    Canvas.SetLeft(area, h.X);
                    Canvas.SetTop(area, h.Y);
                    sheet.Children.Add(area);
                    break;
            }
        System.Windows.Automation.AutomationProperties.SetName(sheet, chart.About);
        return new Viewbox { Child = sheet, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 10, 0, 4) };
    }

    private static void Grow(UIElement e, Bar b, int wait)
    {
        var across = b.End is BarEnd.Left or BarEnd.Right;
        var scale = new ScaleTransform(across ? 0 : 1, across ? 1 : 0, b.End == BarEnd.Left ? b.X + b.W : b.X, b.End == BarEnd.Top ? b.Y + b.H : b.Y);
        e.RenderTransform = scale;
        scale.BeginAnimation(across ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(550)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
}
