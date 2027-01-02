using System.Windows;
using System.Windows.Controls;
using BoltAction.App.Sound;
using BoltAction.Core;
using MfflManager.Theming;
using Noise = BoltAction.App.Sound.Effect;

namespace BoltAction.App;

/// <summary>What the player can switch: sound, the computer opponent, the stop after every turn and sharing results. Every change counts at once and is kept.</summary>
public sealed class SettingsWindow : Window
{
    /// <summary>Builds the window.</summary>
    public SettingsWindow()
    {
        var s = AppSettings.Current;
        (Title, Width, SizeToContent, ShowInTaskbar, WindowStartupLocation, ResizeMode) = ("Settings", 560, SizeToContent.Height, false, WindowStartupLocation.CenterOwner, ResizeMode.NoResize);
        Style = (Style)FindResource("HelmWindow");
        var all = new StackPanel { Margin = new(24, 18, 24, 18) };
        void Header(string text, double top) => all.Children.Add(new ContentControl { Style = (Style)FindResource("SectionHeader"), Content = text, Margin = new(0, top, 0, 8) });
        TextBlock Hint(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = UnitRow.Theme("DimBrush"), Margin = new(0, 4, 0, 0) };

        Header("SOUND", 0);
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = s.Volume, IsMoveToPointEnabled = true, SmallChange = 5, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(volume, "Volume");
        var number = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var test = new Button { Content = "Try it", Margin = new(12, 0, 0, 0) };
        test.Click += (_, _) =>
        {
            Speaker.Stop();
            Speaker.Play(Noise.MachineGun, 0.6, -0.6);
            Speaker.Play(Noise.Cannon, 0.8, 0.5, 0.9);
            Speaker.Play(Noise.Explosion, 0.8, -0.2, 1.4);
        };
        var row = new DockPanel { Margin = new(0, 10, 0, 0) };
        var word = new TextBlock { Text = "Volume", Width = 70, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(test, Dock.Right);
        DockPanel.SetDock(number, Dock.Right);
        foreach (var c in new UIElement[] { word, test, number, volume }) row.Children.Add(c);
        void Show() => (number.Text, row.IsEnabled) = ($"{s.Volume:0}%", s.Sound);
        volume.ValueChanged += (_, e) => { s.Volume = Math.Round(e.NewValue); Show(); };
        all.Children.Add(Form.Check("Sound effects", s.Sound, on => { s.Sound = on; if (!on) Speaker.Stop(); Show(); }));
        all.Children.Add(row);
        all.Children.Add(Hint("In the game, in the 3D film, and in films you save."));
        Show();

        Header("THE COMPUTER OPPONENT", 20);
        var note = Hint("");
        var skill = SkillBox(note);
        all.Children.Add(skill);
        all.Children.Add(note);

        Header("THE GAME", 20);
        all.Children.Add(Form.Check("Stop after every turn", s.StopAfterTurns, on => s.StopAfterTurns = on));
        all.Children.Add(Hint("The game waits until you go on, so that you can watch the turn again in 3D."));

        Header("SHARED RESULTS", 20);
        AddSharing(all, Hint);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 18, 0, 0) };
        var help = new Button { Content = "Help", ToolTip = "F1" };
        help.Click += (_, _) => Help.HelpWindow.Open(this);
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true, Margin = new(8, 0, 0, 0) };
        close.Click += (_, _) => Close();
        buttons.Children.Add(help);
        buttons.Children.Add(close);
        all.Children.Add(buttons);
        Content = all;
        Closed += (_, _) => s.Save();
    }

    private readonly TextBox _server = new() { Text = AppSettings.Current.SharingServer is { Length: > 0 } s ? s : ResultSharing.UsualServer, Tag = "https://…", MinHeight = 30 };
    private CheckBox _sharing = null!;

    /// <summary>The part about sharing results: the server, the box that switches it on, and what it means.</summary>
    private void AddSharing(StackPanel all, Func<string, TextBlock> hint)
    {
        System.Windows.Automation.AutomationProperties.SetName(_server, "Server for shared results");
        var row = new DockPanel { Margin = new(0, 2, 0, 4) };
        var word = new TextBlock { Text = "Server", Width = 70, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(word, Dock.Left);
        row.Children.Add(word);
        row.Children.Add(_server);
        _sharing = Form.Check("Share the results of my games", ResultSharing.On, on =>
        {
            if (!on) ResultSharing.Stop();
            else if (Server() is { } server && HelmDialog.Show(this, $"Your results go to {server.Host}.\n\n{ResultSharing.Explanation}", "Share your results?", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) ResultSharing.Agree(server);
            _sharing.IsChecked = ResultSharing.On;
        });
        // The player agreed to one server, not to any other
        _server.TextChanged += (_, _) => { if (ResultSharing.On) { ResultSharing.Stop(); _sharing.IsChecked = false; } };
        all.Children.Add(row);
        all.Children.Add(_sharing);
        all.Children.Add(hint("Off unless you switch it on. Pools your results with those of other players, to see which armies do well. The game needs no server for anything but this and PLAY A PERSON."));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 0) };
        var what = new Button { Content = "What is shared?" };
        what.Click += (_, _) => ShowShared();
        var totals = new Button { Content = "See the totals", Margin = new(8, 0, 0, 0) };
        totals.Click += (_, _) => { if (Server() is { } server) new TotalsWindow(server) { Owner = this }.ShowDialog(); };
        buttons.Children.Add(what);
        buttons.Children.Add(totals);
        all.Children.Add(buttons);
    }

    /// <summary>The server in the field, or null after telling the player what is wrong with it.</summary>
    private Uri? Server()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_server.Text)) return Core.Online.OnlineClient.Address(_server.Text);
            HelmDialog.Show(this, "Type the address of the server that collects the results first. Ask the person who runs it.", "No server", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (FormatException ex) { HelmDialog.Show(this, ex.Message, "The server", MessageBoxButton.OK, MessageBoxImage.Warning); }
        return null;
    }

    /// <summary>Explains what is shared, and shows the newest result that waits, word for word.</summary>
    private void ShowShared()
    {
        var text = ResultSharing.Explanation;
        var waiting = ResultSharing.Waiting();
        try { text += waiting.Count == 0 ? "\n\nNo result waits to be sent." : $"\n\nResults that wait to be sent: {waiting.Count}. The newest one, word for word:\n\n{System.IO.File.ReadAllText(waiting[0])}"; }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        new Window
        {
            Title = "What is shared", Width = 560, Height = 620, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, Style = (Style)FindResource("HelmWindow"),
            Content = new ScrollViewer { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(24, 18, 24, 18) } }
        }.ShowDialog();
    }

    /// <summary>A list to choose how well the computer plays, with a line that explains the choice. It keeps what is chosen.</summary>
    public static ComboBox SkillBox(TextBlock note)
    {
        var box = new ComboBox { ItemsSource = Enum.GetValues<Skill>(), SelectedItem = AppSettings.Current.Skill, HorizontalAlignment = HorizontalAlignment.Left, Width = 170 };
        System.Windows.Automation.AutomationProperties.SetName(box, "How well the computer plays");
        void Explain() => note.Text = AppSettings.Current.Skill switch
        {
            Skill.Easy => "Makes mistakes. Good for learning the game. Counts from the next game.",
            Skill.Normal => "Gives every unit a sensible order, one at a time. Counts from the next game.",
            _ => "Plays for the victory points of every game type. Counts from the next game."
        };
        box.SelectionChanged += (_, _) => { AppSettings.Current.Skill = (Skill)box.SelectedItem; Explain(); };
        Explain();
        return box;
    }
}
