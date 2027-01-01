using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>Explains the symbols on the table.</summary>
public sealed class SymbolsWindow : Window
{
    /// <summary>Builds the window.</summary>
    public SymbolsWindow()
    {
        (Title, Width, SizeToContent, ShowInTaskbar, WindowStartupLocation, ResizeMode) = ("Unit symbols", 780, SizeToContent.Height, false, WindowStartupLocation.CenterOwner, ResizeMode.NoResize);
        Style = (Style)FindResource("HelmWindow");
        TextBlock Words(string text, double top = 0) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new(0, top, 0, 8) };
        FrameworkElement Plate(UnitKind k, bool mine) => new Image { Source = UnitSymbol.Image(k, mine), Width = 48, Height = 30, Margin = new(0, 0, 10, 0) };

        var grid = new UniformGrid { Columns = 3, Margin = new(0, 6, 0, 10) };
        foreach (var k in Enum.GetValues<UnitKind>())
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 5, 0, 5) };
            line.Children.Add(Plate(k, true));
            line.Children.Add(new TextBlock { Text = UnitKinds.Name(k), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 });
            grid.Children.Add(line);
        }
        var sides = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 10) };
        foreach (var (mine, text) in new[] { (true, "Your unit: blue and rounded"), (false, "Enemy unit: red and pointed") })
        {
            sides.Children.Add(Plate(UnitKind.Tank, mine));
            sides.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 34, 0), FontSize = 12.5 });
        }
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        var all = new StackPanel { Margin = new(22, 18, 22, 18) };
        foreach (UIElement e in new UIElement[]
        {
            sides, grid,
            Words("The rim of a symbol shows the order the unit has this turn: Fire, Advance, Run, Ambush, Rally or Down, in the colours of the order's name. An amber circle counts pins."),
            Words("On the table, men with a special weapon carry it in their hands, the leader has an amber ring, and vehicles are drawn from above: tanks with tracks and a turret, trucks with a cab and a canvas cover, half-tracks with an open back."),
            Words("In a big battle only the symbols are shown. Point at a unit, or select it, to see its name."),
            close
        }) all.Children.Add(e);
        Content = all;
    }
}
