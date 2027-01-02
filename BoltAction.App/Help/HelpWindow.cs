using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BoltAction.App.Film;

namespace BoltAction.App.Help;

/// <summary>The help: its pages on the left, the chosen one on the right. It stays open beside the window it was asked for in.</summary>
public sealed class HelpWindow : Window
{
    private static HelpWindow? _open;
    private readonly ListBox _list = new() { BorderThickness = new(0), Background = Brushes.Transparent };
    private readonly TextBox _find = new() { Tag = "Find a word", Margin = new(0, 0, 0, 10), MinHeight = 30 };
    private readonly TextBlock _none = new() { Text = "No page has these words.", TextWrapping = TextWrapping.Wrap, Margin = new(4, 4, 0, 0), Visibility = Visibility.Collapsed };
    private readonly StackPanel _page = new() { Margin = new(26, 20, 30, 26), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroll;
    private readonly Button _back = new() { Content = "Back", IsEnabled = false, ToolTip = "The page before (Alt+Left)" };
    private readonly Stack<string> _before = [];
    private string? _now;
    private bool _filling;

    /// <summary>F1 and the help buttons open the help in every window.</summary>
    public static void Register() => CommandManager.RegisterClassCommandBinding(typeof(Window), new CommandBinding(ApplicationCommands.Help, (s, e) =>
    {
        e.Handled = true;
        if (s is not HelpWindow) Open((Window)s);
    }));

    /// <summary>The page that belongs to what somebody does in a window.</summary>
    public static string TopicOf(Window? w) => w switch
    {
        MainWindow m => m.HelpTopic,
        NewGameWindow => "setup", OnlineWindow => "online", ArmyWindow => "army", FieldWindow => "scenario", SimulationWindow => "simulation", TournamentWindow => "tournament",
        FilmWindow => "film", SymbolsWindow => "symbols", SettingsWindow => "settings", MatchWindow => "match", TotalsWindow => "sharing", AboutWindow => "start",
        { Owner: { } o } => TopicOf(o),
        _ => "start"
    };

    /// <summary>Shows the help at a topic. A window that is open already is used again.</summary>
    public static HelpWindow Open(Window owner, string? topic = null)
    {
        topic ??= TopicOf(owner);
        if (_open is { } old && old.Owner != owner) old.Close();
        if (_open is null)
        {
            _open = new HelpWindow { Owner = owner };
            _open.Go(topic);
            _open.Show();
        }
        else
        {
            _open.Go(topic);
            if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
            _open.Activate();
        }
        return _open;
    }

    /// <summary>Builds the window.</summary>
    public HelpWindow()
    {
        (Title, Width, Height, MinWidth, MinHeight, ShowInTaskbar, WindowStartupLocation) = ("Help", 940, 720, 620, 400, false, WindowStartupLocation.CenterOwner);
        Style = (Style)FindResource("HelmWindow");

        var left = new DockPanel { Margin = new(16, 16, 12, 16) };
        DockPanel.SetDock(_find, Dock.Top);
        DockPanel.SetDock(_none, Dock.Top);
        left.Children.Add(_find);
        left.Children.Add(_none);
        left.Children.Add(_list);
        System.Windows.Automation.AutomationProperties.SetName(_find, "Find a word in the help");
        System.Windows.Automation.AutomationProperties.SetName(_list, "Pages");
        _find.TextChanged += (_, _) =>
        {
            Fill();
            // The first page with the words, unless the one on the screen has them
            if (_find.Text.Length > 0 && _now is not null && !HelpBook.Find(_now).Has(_find.Text) && HelpBook.Pages.FirstOrDefault(p => p.Has(_find.Text)) is { } first) Go(first.Id);
        };
        _list.SelectionChanged += (_, _) => { if (!_filling && _list.SelectedItem is ListBoxItem { Tag: string id }) Go(id); };

        var close = new Button { Content = "Close", IsCancel = true, Margin = new(8, 0, 0, 0) };
        close.Click += (_, _) => Close();
        _back.Click += (_, _) => Back();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_back);
        buttons.Children.Add(close);
        var bar = new Border { Child = buttons, Padding = new(16, 10, 16, 12), BorderThickness = new(0, 1, 0, 0), BorderBrush = Theme("LineBrush"), Background = Theme("HullBrush") };

        _scroll = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = true };
        var side = new Border { Child = left, Width = 250, Background = Theme("HullBrush"), BorderBrush = Theme("LineBrush"), BorderThickness = new(0, 0, 1, 0) };
        DockPanel.SetDock(bar, Dock.Bottom);
        DockPanel.SetDock(side, Dock.Left);
        var all = new DockPanel();
        all.Children.Add(bar);
        all.Children.Add(side);
        all.Children.Add(new Border { Child = _scroll, Background = Theme("VoidBrush") });
        Content = all;

        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt) { Back(); e.Handled = true; }
        };
        Closed += (_, _) => { if (_open == this) _open = null; };
        Fill();
    }

    private Brush Theme(string key) => (Brush)FindResource(key);

    /// <summary>Lists the pages that hold the words looked for.</summary>
    private void Fill()
    {
        _filling = true;
        _list.Items.Clear();
        string? group = null;
        foreach (var p in HelpBook.Pages.Where(p => p.Has(_find.Text)))
        {
            if (p.Group != group)
                _list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = group = p.Group, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme("AmberBrush") }, IsEnabled = false, Focusable = false, Margin = new(0, _list.Items.Count == 0 ? 0 : 10, 0, 0) });
            _list.Items.Add(new ListBoxItem { Content = p.Title, Tag = p.Id, IsSelected = p.Id == _now });
        }
        _none.Visibility = _list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _filling = false;
    }

    private void Back()
    {
        if (!_before.TryPop(out var id)) return;
        _now = null;
        Go(id);
    }

    /// <summary>Turns to a page.</summary>
    public void Go(string id)
    {
        var page = HelpBook.Find(id);
        if (page.Id == _now) return;
        if (_now is not null) _before.Push(_now);
        _now = page.Id;
        _back.IsEnabled = _before.Count > 0;
        if (!page.Has(_find.Text)) _find.Clear();
        _filling = true;
        foreach (var i in _list.Items.OfType<ListBoxItem>()) if (i.Tag as string == page.Id) { _list.SelectedItem = i; _list.ScrollIntoView(i); }
        _filling = false;

        _page.Children.Clear();
        _page.Children.Add(new TextBlock { Text = page.Title, FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = Theme("AmberBrush"), Margin = new(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
        foreach (var l in page.Lines)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 21, Margin = new(0, 0, 0, 8) };
            Write(text.Inlines, l.Text);
            if (l.Kind == LineKind.Header) (text.FontSize, text.FontWeight, text.Foreground, text.Margin) = (16, FontWeights.SemiBold, Theme("CyanBrush"), new(0, 12, 0, 6));
            if (l.Kind is LineKind.Text or LineKind.Header) { _page.Children.Add(text); continue; }
            var row = new DockPanel();
            text.Margin = new(0, 0, 0, 5);
            row.Children.Add(new TextBlock { Text = l.Kind == LineKind.Bullet ? "•" : $"{l.Number}.", Width = l.Kind == LineKind.Bullet ? 18 : 26, FontSize = 14, LineHeight = 21, Foreground = Theme("AmberBrush") });
            row.Children.Add(text);
            _page.Children.Add(row);
        }
        _scroll.ScrollToTop();
    }

    /// <summary>Writes a line with its bold words and links.</summary>
    private void Write(InlineCollection to, string text)
    {
        var at = 0;
        foreach (System.Text.RegularExpressions.Match m in HelpBook.Marks().Matches(text))
        {
            if (m.Index > at) to.Add(new Run(text[at..m.Index]));
            at = m.Index + m.Length;
            if (m.Groups[1].Success)
            {
                var id = m.Groups[1].Value;
                var link = new Hyperlink(new Run(m.Groups[2].Value)) { Foreground = Theme("CyanBrush") };
                link.Click += (_, _) => Go(id);
                to.Add(link);
            }
            else if (m.Groups[3].Success) to.Add(new Run(m.Groups[3].Value) { FontWeight = FontWeights.SemiBold });
            else to.Add(new Run(m.Groups[4].Value) { Foreground = Theme("SandBrush") });
        }
        if (at < text.Length) to.Add(new Run(text[at..]));
    }
}
