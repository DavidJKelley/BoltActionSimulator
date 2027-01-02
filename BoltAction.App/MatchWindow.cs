using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BoltAction.Core;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>A match from a file: the result, what every unit did, and the log. It can be watched in 3D, and its armies can be taken out. Needs no server.</summary>
public sealed class MatchWindow : Window
{
    private readonly TextBlock _done = new() { TextWrapping = TextWrapping.Wrap, Margin = new(24, 0, 24, 0), Foreground = UnitRow.Theme("DimBrush") };

    /// <summary>Builds the window.</summary>
    public MatchWindow(RecordedMatch match)
    {
        (Title, Width, Height, ShowInTaskbar, WindowStartupLocation) = ("Match", 760, 720, false, WindowStartupLocation.CenterOwner);
        Style = (Style)FindResource("HelmWindow");
        var g = match.Replay.Game;
        var buttons = new WrapPanel { Margin = new(24, 14, 24, 8) };
        void Add(string text, string tip, Action act)
        {
            var b = new Button { Content = text, ToolTip = tip, Margin = new(0, 0, 8, 6) };
            b.Click += (_, _) => act();
            buttons.Children.Add(b);
        }
        Add("Watch in 3D", "The whole match as a film", () => Film.FilmWindow.Open(this, match.Replay, match.Side, false));
        for (var s = 0; s < 2; s++)
        {
            var army = g.Armies[s];
            Add($"Export {army.Name}…", "Saves this army, to play it yourself", () => { if (ListFile.Export(this, army.Source!) is { } done) _done.Text = done; });
        }
        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Top);
        DockPanel.SetDock(_done, Dock.Top);
        root.Children.Add(buttons);
        root.Children.Add(_done);
        root.Children.Add(new ScrollViewer { Content = new TextBlock { Text = Describe(match), TextWrapping = TextWrapping.Wrap, Margin = new(24, 8, 24, 18) } });
        Content = root;
    }

    /// <summary>The match in words: the result, the units by what they destroyed, and the log.</summary>
    internal static string Describe(RecordedMatch match)
    {
        var g = match.Replay.Game;
        var scores = match.Replay.Moments[^1].Scores;
        var t = new StringBuilder();
        t.AppendLine($"{g.Armies[0].Name} against {g.Armies[1].Name}");
        t.AppendLine($"{GameTypes.Name(g.Field.Scenario.Victory)}, {(match.Day == default ? "" : $"{match.Day:d MMMM yyyy}, ")}{g.Turn} {(g.Turn == 1 ? "turn" : "turns")}");
        t.AppendLine(!g.Over ? "The game was broken off." : g.Winner is { } w ? $"{g.Armies[w].Name} won." : "The game was a draw.");
        for (var s = 0; s < 2; s++)
        {
            t.AppendLine().AppendLine($"{g.Armies[s].Name.ToUpperInvariant()}: {g.Armies[s].Points:#,0} points, played by {(match.Played[s] is { Length: > 0 } by ? $"a {by}" : "somebody")}");
            t.AppendLine($"Victory points {scores[s * 3]}, kill points {scores[s * 3 + 1]}, points destroyed {scores[s * 3 + 2]:#,0}");
            foreach (var (u, r) in g.Units.Where(u => u.Side == s && u.SpotterFor is null).Select(u => (u, g.Records[u])).OrderByDescending(x => x.Item2.Destroyed.Values.Sum()))
                t.AppendLine($"•  {u.Name}, {u.Points} points: destroyed {r.Destroyed.Values.Sum():0}, lost {r.Lost:0}, {r.Shots} shots, {r.Hits} hits" + (r.EndedOnTurn is { } turn ? $". Gone in turn {turn}" : ""));
        }
        t.AppendLine().AppendLine("THE LOG");
        foreach (var m in match.Replay.Moments) t.AppendLine(m.Event.Kind == EventKind.Turn ? $"\n{m.Event.Text}" : m.Event.Text);
        return t.ToString();
    }

    /// <summary>Asks for a match file and shows it, or says what is wrong with it.</summary>
    public static void Choose(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Open a match", Filter = "Match file (*.xml)|*.xml" };
        if (dialog.ShowDialog(owner) != true) return;
        RecordedMatch match;
        try { match = MatchFile.Load(dialog.FileName); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            HelmDialog.Show(owner, ex.Message, "This match cannot be opened", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        new MatchWindow(match) { Owner = owner }.ShowDialog();
    }
}
