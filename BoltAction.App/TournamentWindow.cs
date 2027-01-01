using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BoltAction.Core;
using MfflManager.Theming;
using Microsoft.Win32;

namespace BoltAction.App;

/// <summary>Lets several armies all play each other and ranks them.</summary>
public sealed class TournamentWindow : Window
{
    private readonly StackPanel _armies = new(), _fields = new(), _result = new() { Margin = new(0, 0, 16, 20) };
    private readonly StackPanel _choices = new();
    private readonly ComboBox _games = new() { ItemsSource = new[] { 2, 4, 10, 20, 50 }, SelectedItem = 10 }, _type = new(), _pair = new() { MinWidth = 330, IsEnabled = false };
    private readonly TextBox _seed = new() { Tag = "Random", MinHeight = 30, ToolTip = "A whole number repeats an earlier run exactly" };
    private readonly ProgressBar _progress = new() { Height = 6, BorderThickness = new(0) };
    private readonly TextBlock _said = new() { FontSize = 12, Margin = new(0, 6, 0, 10), TextWrapping = TextWrapping.Wrap, MinHeight = 50 }, _status = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _run = new() { Content = "Start the tournament", IsDefault = true }, _look = new() { Content = "Look closer", IsEnabled = false, Margin = new(8, 0, 16, 0) },
        _open = new() { Content = "Open the saved file", IsEnabled = false }, _save = new() { Content = "Save the result…", IsEnabled = false, Margin = new(8, 0, 0, 0), ToolTip = "As a page for the browser, or with every game for a spreadsheet" };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private CancellationTokenSource? _stop;
    private Tournament? _tournament;
    private bool _saved = true, _closing, _closer;
    private string? _path;
    /// <summary>Seconds for a game, from the last run.</summary>
    private static double _pace = 8.0 / Math.Max(1, Environment.ProcessorCount - 1);

    /// <summary>Opens with the choices of the last game.</summary>
    public TournamentWindow(GameSetup? last)
    {
        (Title, Width, Height, MinWidth, MinHeight, ShowInTaskbar, WindowStartupLocation) = ("Tournament", 1440, 880, 1080, 620, false, WindowStartupLocation.CenterOwner);
        Style = (Style)FindResource("HelmWindow");
        (_progress.Background, _progress.Foreground, _said.Foreground, _save.Style) = (UnitRow.Theme("Hull3Brush"), UnitRow.Theme("AmberBrush"), UnitRow.Theme("DimBrush"), (Style)FindResource("CyanButton"));
        foreach (var r in Rows("Armies", true)) Tick(_armies, r.FilePath, $"{r.Name}, {r.Army!.Points:#,0}", null, r.FilePath == last?.Mine || r.FilePath == last?.Enemy);
        foreach (var r in Rows("Battlefields", false)) Tick(_fields, r.FilePath, r.Name, r.Detail, true);
        (_type.ItemsSource, _type.SelectedIndex) = (GameTypeChoice.All("As each battlefield has it", dice: false), 0);
        _games.SelectionChanged += (_, _) => ShowReady();

        // Left: what to play
        var left = new DockPanel();
        var foot = new StackPanel { Margin = new(0, 14, 0, 0) };
        foot.Children.Add(_progress);
        foot.Children.Add(_said);
        var buttons = new DockPanel();
        var help = new Button { Content = "Help", ToolTip = "What you can do here (F1)", Margin = new(8, 0, 0, 0) };
        help.Click += (_, _) => Help.HelpWindow.Open(this);
        DockPanel.SetDock(help, Dock.Right);
        buttons.Children.Add(help);
        buttons.Children.Add(_run);
        foot.Children.Add(buttons);
        DockPanel.SetDock(foot, Dock.Bottom);
        left.Children.Add(foot);
        _choices.Children.Add(Head("ARMIES", "CyanBrush", _armies));
        _choices.Children.Add(_armies);
        _choices.Children.Add(Form.Row((Form.Field("Games per pairing", _games), 1), (Form.Field("Seed", _seed), 1)));
        _choices.Children.Add(Form.Field("Game type", _type));
        _choices.Children.Add(Head("BATTLEFIELDS", "AmberBrush", _fields));
        _choices.Children.Add(_fields);
        left.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new(0, 0, 14, 0), Child = _choices } });

        // Right: the outcome
        _result.Children.Add(Form.Hint("Tick the armies that take part. Each of them plays each other one, the computer on both sides, and the ranking appears here."));
        _scroll.Content = _result;
        var right = new DockPanel();
        var title = Form.Header("RESULT", "MintBrush");
        title.Margin = new(0, 0, 0, 8);
        DockPanel.SetDock(title, Dock.Top);
        right.Children.Add(title);
        right.Children.Add(_scroll);
        var middle = new Grid { Margin = new(16, 14, 16, 12) };
        foreach (var w in new GridLength[] { new(330), new(20), new(1, GridUnitType.Star) }) middle.ColumnDefinitions.Add(new() { Width = w });
        Grid.SetColumn(right, 2);
        middle.Children.Add(left);
        middle.Children.Add(right);

        var strip = new DockPanel();
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in new UIElement[] { _pair, _look, _open, _save }) tools.Children.Add(c);
        DockPanel.SetDock(tools, Dock.Right);
        strip.Children.Add(tools);
        strip.Children.Add(_status);
        var bottom = new Border { Background = UnitRow.Theme("HullBrush"), BorderBrush = UnitRow.Theme("LineBrush"), BorderThickness = new(0, 1, 0, 0), Padding = new(20, 10, 20, 10), Child = strip };
        DockPanel.SetDock(bottom, Dock.Bottom);
        var all = new DockPanel();
        all.Children.Add(bottom);
        all.Children.Add(middle);
        Content = all;

        System.Windows.Automation.AutomationProperties.SetName(_pair, "Pairing to look at");
        _run.Click += async (_, _) => await Start();
        _look.Click += (_, _) => Look(!_closer);
        _pair.SelectionChanged += (_, _) => { if (_closer) Look(true); };
        _save.Click += (_, _) => Save();
        _open.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(_path!) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is Win32Exception or FileNotFoundException) { _status.Text = ex.Message; }
        };
        ShowReady();
    }

    private static List<FileRow> Rows(string folder, bool army) => Path.Combine(App.DataFolder, folder) is var path && Directory.Exists(path)
        ? [.. Directory.GetFiles(path, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, army)).Where(r => r.Ok)] : [];

    private void Tick(Panel panel, string path, string text, string? tip, bool on)
    {
        var box = new CheckBox { Content = text, Tag = path, IsChecked = on, Margin = new(0, 4, 0, 4), ToolTip = tip };
        box.Click += (_, _) => ShowReady();
        panel.Children.Add(box);
    }

    /// <summary>A heading with buttons that tick everything below it, or nothing.</summary>
    private DockPanel Head(string text, string brush, Panel boxes)
    {
        var line = new DockPanel { Margin = new(0, text == "ARMIES" ? 0 : 18, 0, 4) };
        foreach (var (name, on) in new[] { ("None", false), ("All", true) })
        {
            var b = new Button { Content = name, Style = (Style)FindResource("LinkButton"), Margin = new(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, ToolTip = on ? "Tick all of them" : "Tick none of them" };
            b.Click += (_, _) => { foreach (CheckBox c in boxes.Children) c.IsChecked = on; ShowReady(); };
            DockPanel.SetDock(b, Dock.Right);
            line.Children.Add(b);
        }
        var head = Form.Header(text, brush);
        head.Margin = new(0);
        line.Children.Add(head);
        return line;
    }

    private static List<string> Ticked(Panel panel) => [.. panel.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag)];

    private static string Time(double seconds) => seconds >= 90 ? $"{seconds / 60:0} minutes" : $"{Math.Max(1, seconds):0} seconds";

    private void ShowReady()
    {
        if (_stop is not null) return;
        int armies = Ticked(_armies).Count, games = armies * (armies - 1) / 2 * (int)_games.SelectedItem;
        var fields = Ticked(_fields).Count > 0;
        _run.IsEnabled = armies > 1 && fields;
        _said.Text = armies < 2 ? "Tick at least two armies." : !fields ? "Tick at least one battlefield."
            : $"{armies} armies, {armies * (armies - 1) / 2} pairing{(armies == 2 ? "" : "s")}, {games:#,0} games. That takes about {Time(games * _pace)}.";
    }

    /// <summary>Checks the choices and starts the tournament, or stops the one that is going on.</summary>
    private async Task Start()
    {
        if (_stop is not null)
        {
            _stop.Cancel();
            _run.IsEnabled = false;
            return;
        }
        int seed;
        if (_seed.Text.Trim() is "") seed = Random.Shared.Next(1_000_000);
        else if (!int.TryParse(_seed.Text.Trim(), out seed)) { _said.Text = "The seed must be a whole number, or empty."; return; }
        if (!MayDrop()) return;
        await Play(new(Ticked(_armies), Ticked(_fields), Path.Combine(App.DataFolder, "RuleSettings.xml"), (int)_games.SelectedItem, seed) { GameType = GameTypeChoice.Of(_type) });
    }

    /// <summary>Plays every army against every other one and shows the ranking.</summary>
    public async Task Play(TournamentSetup setup)
    {
        using var stop = _stop = new CancellationTokenSource();
        var total = setup.Pairs.Count * setup.Games;
        (_run.Content, _run.IsEnabled, _choices.IsEnabled, _progress.Value, _progress.Maximum, _said.Text, _status.Text) = ("Stop", true, false, 0, total, "The first games are being played…", "");
        var clock = Stopwatch.StartNew();
        var done = 0;
        var progress = new Progress<int>(_ =>
        {
            if (_stop != stop) return;
            _progress.Value = ++done;
            _said.Text = $"{done:#,0} of {total:#,0} games played." + (done < total ? $" About {Time(clock.Elapsed.TotalSeconds / done * (total - done))} left." : "");
        });
        try
        {
            var t = await Task.Run(() => Tournament.Run(setup, (pair, _) => ((IProgress<int>)progress).Report(pair), stop.Token));
            if (_closing) return;
            if (t is null) { _said.Text = "Stopped before a game was finished."; return; }
            var played = t.Games.Sum(g => g.Count);
            if (played >= 20) _pace = clock.Elapsed.TotalSeconds / played;
            (_tournament, _saved, _path, _open.IsEnabled, _save.IsEnabled, _closer) = (t, false, null, false, true, false);
            _pair.ItemsSource = setup.Pairs.Select((p, i) => new Option(i.ToString(), $"{t.Name(p.First)} against {t.Name(p.Second)}")).ToList();
            _pair.SelectedIndex = 0;
            (_pair.IsEnabled, _look.IsEnabled) = (true, true);
            Look(false);
            _said.Text = $"{played:#,0} of {total:#,0} games played in {Time(clock.Elapsed.TotalSeconds)}.";
            _status.Text = "The result is not saved yet.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or AggregateException)
        {
            _said.Text = "The tournament did not finish.";
            HelmDialog.Show(this, ex.Message, "The tournament stopped", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _stop = null;
            (_run.Content, _run.IsEnabled, _choices.IsEnabled) = ("Start the tournament", Ticked(_armies).Count > 1 && Ticked(_fields).Count > 0, true);
        }
    }

    /// <summary>Shows one pairing with its reasons, or the whole tournament again.</summary>
    private void Look(bool closer)
    {
        if (_tournament is null) return;
        _closer = closer;
        _look.Content = closer ? "Back to the ranking" : "Look closer";
        if (!closer) ReportView.Show(_result, _tournament.Report);
        else if (_tournament.Closer(Math.Max(0, _pair.SelectedIndex)) is { } a) ReportView.Show(_result, a.Report);
        else { _result.Children.Clear(); _result.Children.Add(Form.Hint("No game of this pairing was finished.")); }
        _scroll.ScrollToTop();
    }

    // ======================================================================== Saving

    private bool Save()
    {
        if (_tournament is null) return true;
        var folder = Path.Combine(App.DataFolder, "Analyses");
        Directory.CreateDirectory(folder);
        var dialog = new SaveFileDialog
        {
            Title = "Save the result", InitialDirectory = folder, FileName = $"Tournament {DateTime.Now:yyyy-MM-dd HHmm}.html",
            Filter = "Page for the browser (*.html)|*.html|Every game, for a spreadsheet (*.csv)|*.csv"
        };
        return dialog.ShowDialog(this) == true && SaveTo(dialog.FileName);
    }

    /// <summary>Saves the report as a web page.</summary>
    public bool SaveTo(string path)
    {
        if (_tournament is null) return false;
        var figures = Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);
        // Excel reads a CSV file as UTF-8 only with a byte order mark
        try { File.WriteAllText(path, figures ? _tournament.ToCsv() : _tournament.Report.ToHtml(), new UTF8Encoding(figures)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(this, ex.Message, "The result could not be saved", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        (_saved, _path, _open.IsEnabled, _status.Text) = (true, path, true, $"Saved {path}");
        return true;
    }

    private bool MayDrop() => _saved || HelmDialog.Show(this, "Save this result first?", "The tournament is not saved", MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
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
        _stop?.Cancel();
    }
}
