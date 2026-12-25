using System.Windows;
using System.Windows.Controls;
using Run = System.Windows.Documents.Run;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>Shows a report in the window, piece by piece. The saved file is made from the same report.</summary>
public static class ReportView
{
    private static Style Style(string key) => (Style)Application.Current.FindResource(key);
    private static Brush B(string key) => UnitRow.Theme(key);

    public static void Show(Panel panel, Report report)
    {
        panel.Children.Clear();
        panel.Children.Add(new TextBlock { Text = report.Title, Style = Style("Hero"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = report.Subtitle, Foreground = B("DimBrush"), Margin = new(0, 2, 0, 0) });
        foreach (var b in report.Blocks) panel.Children.Add(Draw(b));
    }

    private static UIElement Draw(Block block) => block switch
    {
        Heading h => Form.Header(h.Text.ToUpperInvariant(), "SandBrush"),
        Paragraph p => new TextBlock { Text = p.Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new(0, 8, 0, 0), LineHeight = 20, Foreground = B(p.Muted ? "DimBrush" : "TextBrush"), FontSize = p.Muted ? 12 : 13.5 },
        Bullets l => List(l),
        Table t => TableOf(t),
        WinBar w => Bar(w),
        Chart c => ChartView.Show(c),
        Details d => More(d),
        _ => new UIElement()
    };

    /// <summary>Opens on a click. The tables are only made then.</summary>
    private static Expander More(Details d)
    {
        var e = new Expander { Header = d.Title, Margin = new(0, 24, 0, 0), Foreground = B("DimBrush") };
        e.Expanded += (_, _) =>
        {
            if (e.Content is not null) return;
            var panel = new StackPanel();
            foreach (var b in d.Blocks) panel.Children.Add(Draw(b));
            e.Content = panel;
        };
        return e;
    }

    private static StackPanel List(Bullets l)
    {
        var panel = new StackPanel { Margin = new(0, 4, 0, 0) };
        foreach (var (lead, text) in l.Items)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 5, 0, 0), LineHeight = 20, FontSize = 13.5 };
            line.Inlines.Add(new Run(lead + " ") { FontWeight = FontWeights.SemiBold, Foreground = B("AmberBrush") });
            line.Inlines.Add(new Run(text));
            panel.Children.Add(line);
        }
        return panel;
    }

    private static Grid TableOf(Table t)
    {
        var g = new Grid { Margin = new(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        for (var c = 0; c < t.Columns.Count; c++) g.ColumnDefinitions.Add(new() { Width = GridLength.Auto, MinWidth = c == 0 ? 220 : 64 });
        for (var r = 0; r <= t.Rows.Count; r++)
        {
            g.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var line = new Border { BorderBrush = B("LineBrush"), BorderThickness = new(0, 0, 0, 1) };
            Grid.SetRow(line, r);
            Grid.SetColumnSpan(line, t.Columns.Count);
            g.Children.Add(line);
            var cells = r == 0 ? t.Columns : t.Rows[r - 1];
            for (var c = 0; c < cells.Count; c++)
            {
                var cell = new TextBlock
                {
                    Text = cells[c], Margin = new(c == 0 ? 0 : 14, 5, 0, 5), TextWrapping = TextWrapping.Wrap, MaxWidth = c == 0 ? 320 : r == 0 ? 110 : 200,
                    FontSize = r == 0 ? 11 : 12.5, Foreground = B(r == 0 ? "DimBrush" : "TextBrush"), VerticalAlignment = r == 0 ? VerticalAlignment.Bottom : VerticalAlignment.Center,
                    TextAlignment = c == 0 ? TextAlignment.Left : TextAlignment.Right
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                g.Children.Add(cell);
            }
        }
        return g;
    }

    /// <summary>The same colours as on the table: cyan for the first army, rose for the second.</summary>
    internal static StackPanel Bar(WinBar w)
    {
        var bar = new Grid { Height = 22, Margin = new(0, 14, 0, 6) };
        var key = new WrapPanel();
        foreach (var (name, count, brush) in new[] { (w.First, w.FirstWins, ChartView.First), ("Draws", w.Draws, ChartView.Neutral), (w.Second, w.SecondWins, ChartView.Second) })
        {
            bar.ColumnDefinitions.Add(new() { Width = new(count, GridUnitType.Star) });
            var part = new Border { Background = brush, Margin = new(0, 0, 2, 0) };
            Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(part);
            key.Children.Add(new Border { Width = 14, Height = 6, CornerRadius = new(3), Background = brush, VerticalAlignment = VerticalAlignment.Center });
            key.Children.Add(new TextBlock { Text = $"{name}: {count}", Margin = new(7, 0, 24, 0), FontWeight = FontWeights.SemiBold });
        }
        var panel = new StackPanel();
        panel.Children.Add(bar);
        panel.Children.Add(key);
        return panel;
    }
}
