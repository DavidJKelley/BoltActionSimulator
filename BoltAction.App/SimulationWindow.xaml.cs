using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BoltAction.App.Sound;
using BoltAction.Core;
using MfflManager.Theming;
using Microsoft.Win32;

namespace BoltAction.App;

/// <summary>Plays two armies against each other many times and shows which is stronger, and why.</summary>
public partial class SimulationWindow : Window
{
    private static string Folder => Path.Combine(App.DataFolder, "Analyses");

    private CancellationTokenSource? _stop;
    private Analysis? _analysis;
    private bool _saved = true, _closing;
    private string? _savedPath;

    /// <summary>Opens with the choices of the last game.</summary>
    public SimulationWindow(GameSetup? last)
    {
        InitializeComponent();
        static List<FileRow> Rows(string folder, bool army)
        {
            var path = Path.Combine(App.DataFolder, folder);
            return Directory.Exists(path) ? Directory.GetFiles(path, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, army)).Where(r => r.Ok).ToList() : [];
        }
        var armies = Rows("Armies", true).Select(r => new Option(r.FilePath, $"{r.Name}, {r.Army!.Points} points")).ToList();
        FirstBox.ItemsSource = SecondBox.ItemsSource = armies;
        FirstBox.SelectedItem = armies.FirstOrDefault(a => a.Value == last?.Mine) ?? armies.FirstOrDefault();
        SecondBox.SelectedItem = armies.FirstOrDefault(a => a.Value == last?.Enemy) ?? armies.ElementAtOrDefault(1) ?? armies.FirstOrDefault();
        foreach (var f in Rows("Battlefields", false))
            Fields.Children.Add(new CheckBox { Content = f.Name, Tag = f.FilePath, IsChecked = true, Margin = new(0, 4, 0, 4), ToolTip = f.Detail });
        foreach (CheckBox c in Fields.Children) c.Click += (_, _) => ShowReady();
        GamesBox.ItemsSource = new[] { 1, 10, 20, 50, 100, 200 };
        GamesBox.SelectedItem = 20;
        (TypeBox.ItemsSource, TypeBox.SelectedIndex) = (GameTypeChoice.All("As each battlefield has it", dice: false), 0);
        ReportPanel.Children.Add(Form.Hint("Choose two armies and run the simulation. The computer plays both sides, and the analysis appears here."));
        ShowReady();
    }

    private void Changed(object sender, SelectionChangedEventArgs e) => ShowReady();

    private List<string> Ticked => Fields.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToList();

    private void ShowReady()
    {
        if (_stop is not null) return;
        var ready = FirstBox.SelectedItem is not null && SecondBox.SelectedItem is not null && Ticked.Count > 0;
        RunButton.IsEnabled = ready;
        ProgressText.Text = ready ? "" : Ticked.Count == 0 ? "Tick at least one battlefield." : "There are no armies to choose from.";
    }

    /// <summary>Starts the run, or stops the one that is going on.</summary>
    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (_stop is not null)
        {
            _stop.Cancel();
            RunButton.IsEnabled = false;
            return;
        }
        int seed;
        if (SeedBox.Text.Trim() is "") seed = Random.Shared.Next(1_000_000);
        else if (!int.TryParse(SeedBox.Text.Trim(), out seed))
        {
            ProgressText.Text = "The seed must be a whole number, or empty.";
            return;
        }
        if (!MayDrop()) return;
        await Simulate(new(((Option)FirstBox.SelectedItem).Value!, ((Option)SecondBox.SelectedItem).Value!, Ticked,
            Path.Combine(App.DataFolder, "RuleSettings.xml"), (int)GamesBox.SelectedItem, seed) { GameType = GameTypeChoice.Of(TypeBox) });
    }

    /// <summary>Plays the games in the background and shows the analysis.</summary>
    public async Task Simulate(SimulationSetup setup)
    {
        using var stop = _stop = new CancellationTokenSource();
        (RunButton.Content, Choices.IsEnabled, Fields.IsEnabled) = ("Stop", false, false);
        (Progress.Value, Progress.Maximum) = (0, setup.Games);
        ProgressText.Text = "The first games are being played…";
        StatusText.Text = "";
        var clock = Stopwatch.StartNew();
        int done = 0, first = 0, second = 0;
        // Created on this thread, so it reports back to it
        var progress = new Progress<GameResult>(g =>
        {
            if (_stop != stop) return;
            done++;
            if (g.Winner == 0) first++;
            if (g.Winner == 1) second++;
            Progress.Value = done;
            ShowTally(g, first, second, done - first - second);
            var left = clock.Elapsed / done * (setup.Games - done);
            ProgressText.Text = $"{done} of {setup.Games} game{(setup.Games == 1 ? "" : "s")}: {first} to {second}, {done - first - second} drawn." +
                (done < setup.Games ? $" About {(left.TotalMinutes >= 1.5 ? $"{left.TotalMinutes:0} minutes" : $"{Math.Max(1, left.TotalSeconds):0} seconds")} left." : "");
        });
        try
        {
            Army a = ArmyFile.Load(setup.FirstArmy), b = ArmyFile.Load(setup.SecondArmy);
            StopWatching();
            WatchButton.IsEnabled = false;
            StartWatching(setup, a, b);
            var games = await Task.Run(() => Simulation.Run(setup, ((IProgress<GameResult>)progress).Report, stop.Token));
            if (_closing) return;
            if (games.Count == 0) { ProgressText.Text = "Stopped before a game was finished."; return; }
            _analysis = new Analysis(setup, a, b, games);
            _run = (setup, a, b, games);
            (_saved, _savedPath, OpenButton.IsEnabled, SaveButton.IsEnabled) = (false, null, false, true);
            ReportView.Show(ReportPanel, _analysis.Report);
            ReportScroll.ScrollToTop();
            ProgressText.Text = $"{games.Count} of {setup.Games} game{(setup.Games == 1 ? "" : "s")} played in {(clock.Elapsed.TotalMinutes >= 1.5 ? $"{clock.Elapsed.TotalMinutes:0.0} minutes" : $"{clock.Elapsed.TotalSeconds:0} seconds")}.";
            StatusText.Text = "The analysis is not saved yet.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or AggregateException)
        {
            ProgressText.Text = "The simulation did not finish.";
            HelmDialog.Show(this, ex.Message, "The simulation stopped", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            StopWatching();
            WatchButton.IsEnabled = _analysis is not null;
            _stop = null;
            (RunButton.Content, RunButton.IsEnabled, Choices.IsEnabled, Fields.IsEnabled) = ("Run the simulation", true, true, true);
        }
    }

    // ======================================================================== Watching

    private string[] _names = ["", ""];
    private CancellationTokenSource? _watching;
    private (SimulationSetup Setup, Army First, Army Second, IReadOnlyList<GameResult> Games)? _run;

    private void StartWatching(SimulationSetup setup, Army a, Army b)
    {
        _names = a.Name == b.Name ? [a.Name + " (first)", b.Name + " (second)"] : [a.Name, b.Name];
        (LivePanel.Visibility, ReportScroll.Visibility, ResultHeader.Content) = (Visibility.Visible, Visibility.Collapsed, "THE BATTLE");
        Finished.Children.Clear();
        ShowTally(null, 0, 0, 0);
        _watching = new();
        _ = Watch(setup, _watching.Token);
    }

    private void StopWatching()
    {
        _watching?.Cancel();
        _watching = null;
        (LivePanel.Visibility, ReportScroll.Visibility, ResultHeader.Content, WatchButton.Content) = (Visibility.Collapsed, Visibility.Visible, "ANALYSIS", "Watch the battles");
    }

    /// <summary>After a run: from the analysis to its games and back.</summary>
    private void Watch_Click(object sender, RoutedEventArgs e)
    {
        if (_watching is not null) { StopWatching(); return; }
        if (_run is not { } run) return;
        StartWatching(run.Setup, run.First, run.Second);
        WatchButton.Content = "Back to the analysis";
        foreach (var g in run.Games) ShowTally(g, _analysis!.Wins[0], _analysis.Wins[1], _analysis.Draws);
    }

    /// <summary>The score so far as a bar that shifts with every game, and a mark for the game that just ended.</summary>
    private void ShowTally(GameResult? game, int first, int second, int draws)
    {
        Tally.ColumnDefinitions.Clear();
        Tally.Children.Clear();
        // Nobody has won yet: an empty bar
        var none = first + second + draws == 0;
        foreach (var (count, brush) in new[] { (first, ChartView.First), (draws, ChartView.Neutral), (second, ChartView.Second), (none ? 1 : 0, UnitRow.Theme("Hull3Brush")) })
        {
            Tally.ColumnDefinitions.Add(new() { Width = new(count, GridUnitType.Star) });
            var part = new Border { Background = brush, Margin = new(0, 0, 2, 0) };
            Grid.SetColumn(part, Tally.ColumnDefinitions.Count - 1);
            Tally.Children.Add(part);
        }
        FirstTally.Text = $"{_names[0]}: {first}";
        SecondTally.Text = $"{(draws > 0 ? $"Draws: {draws}     " : "")}{_names[1]}: {second}";
        if (game is null) return;
        Finished.Children.Add(new Border
        {
            Width = 12, Height = 12, CornerRadius = new(6), Margin = new(0, 0, 4, 4), Background = game.Winner switch { 0 => ChartView.First, 1 => ChartView.Second, _ => ChartView.Neutral },
            ToolTip = $"Game {game.Number}, {game.Field}, {GameTypes.Name(game.GameType)}\n{_names[0]} against {_names[1]}\nVictory points {game.Total(0)} : {game.Total(1)}\nKill points {game.KillPoints[0]} : {game.KillPoints[1]}\nPoints {game.Points[0]} : {game.Points[1]}"
        });
    }

    /// <summary>Plays the games of the run once more at a speed that can be followed, one after the other, until the run is over.</summary>
    private async Task Watch(SimulationSetup setup, CancellationToken stop)
    {
        try
        {
            for (var n = 1; n <= setup.Games; n++)
            {
                // The armies swap edges after every game; the first one stays cyan
                var side = (n - 1) % 2;
                Game game = null!;
                game = Simulation.Replay(setup, n, async e =>
                {
                    stop.ThrowIfCancellationRequested();
                    LiveTable.LastEvent = e;
                    LiveText.Text = e.Text;
                    LiveScore.Text = game.Turn == 0 ? "Setting up" : $"Turn {game.Turn} of {game.LastTurn}   ·   Victory points {game.Score(side)} : {game.Score(1 - side)}   ·   Kill points {game.KillPoints(side)} : {game.KillPoints(1 - side)}   ·   Points {game.PointsDestroyed(side):#,0} : {game.PointsDestroyed(1 - side):#,0}";
                    LiveTable.InvalidateVisual();
                    BattleSounds.Hear(game, e, side);
                    var wait = game.Turn == 0 ? 8 : e.Kind switch { EventKind.Turn => 250, EventKind.Fire or EventKind.Assault => 170, EventKind.Move => 130, EventKind.Damage => 110, _ => 35 };
                    await Task.Delay(wait, stop);
                });
                (LiveTable.Field, LiveTable.Game, LiveTable.LastEvent, LiveTable.Viewpoint, LiveTable.Pace) = (game.Field, game, null, side, 150);
                LiveTitle.Text = $"Watching game {n} of {setup.Games}: {game.Field.Name}, {GameTypes.Name(game.Field.Scenario.Victory)}";
                await game.PlayAsync();
                await Task.Delay(1200, stop);
            }
        }
        catch (OperationCanceledException) { } // the run is over
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException) { LiveText.Text = ex.Message; }
    }

    // ======================================================================== Saving

    private void Save_Click(object sender, RoutedEventArgs e) => Save();

    /// <summary>Asks for a name and saves the report.</summary>
    private bool Save()
    {
        if (_analysis is null) return true;
        Directory.CreateDirectory(Folder);
        var name = $"{_analysis.Report.Subtitle.Split(',')[0]} {DateTime.Now:yyyy-MM-dd HHmm}";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        var dialog = new SaveFileDialog
        {
            Title = "Save the analysis", InitialDirectory = Folder, FileName = name + ".html",
            Filter = "Report for the browser (*.html)|*.html|Figures for a spreadsheet (*.csv)|*.csv"
        };
        return dialog.ShowDialog(this) == true && SaveTo(dialog.FileName);
    }

    /// <summary>Saves the report as a web page.</summary>
    public bool SaveTo(string path)
    {
        if (_analysis is null) return false;
        var figures = Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);
        // Excel reads a CSV file as UTF-8 only with a byte order mark
        try { File.WriteAllText(path, figures ? _analysis.ToCsv() : _analysis.Report.ToHtml(), new UTF8Encoding(figures)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(this, ex.Message, "The analysis could not be saved", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        (_saved, _savedPath, OpenButton.IsEnabled) = (true, path, true);
        StatusText.Text = $"Saved {path}";
        return true;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_savedPath is null) return;
        try { Process.Start(new ProcessStartInfo(_savedPath) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException) { StatusText.Text = ex.Message; }
    }

    /// <summary>Asks about an analysis that would be lost. False when the player wants to keep looking at it.</summary>
    private bool MayDrop() => _saved || HelmDialog.Show(this, "Save this analysis first?", "The analysis is not saved",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Save(),
            MessageBoxResult.No => true,
            _ => false
        };

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (!MayDrop()) { e.Cancel = true; return; }
        _closing = true;
        _watching?.Cancel();
        _stop?.Cancel();
    }
}
