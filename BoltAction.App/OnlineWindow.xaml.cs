using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using BoltAction.Core;
using BoltAction.Core.Online;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>Finds another person to play: by code, or whoever is available.</summary>
public partial class OnlineWindow : Window
{
    private readonly OnlineSettings _settings = OnlineSettings.Load();
    private OnlineClient? _client;
    private OnlineSession? _waiting;
    private bool _open = true;

    /// <summary>The match that started; the window closes with it.</summary>
    public OnlineSession? Session { get; private set; }

    /// <summary>Opens with the choices of the last game.</summary>
    public OnlineWindow(GameSetup? last)
    {
        InitializeComponent();
        static List<Option> Files(string folder, bool army)
        {
            var path = Path.Combine(App.DataFolder, folder);
            if (!Directory.Exists(path)) return [];
            return Directory.GetFiles(path, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, army)).Where(r => r.Ok)
                .Select(r => new Option(r.FilePath, army ? $"{r.Name}, {r.Army!.Points} points" : r.Name)).ToList();
        }
        void Fill(ComboBox box, List<Option> options, string? select) => (box.ItemsSource, box.SelectedItem) = (options, options.FirstOrDefault(o => o.Value == select) ?? options.FirstOrDefault());
        Fill(ArmyBox, Files("Armies", true), last?.Mine);
        Fill(FieldBox, Files("Battlefields", false), last?.Field);
        (TypeBox.ItemsSource, TypeBox.SelectedIndex) = (GameTypeChoice.All("As the battlefield has it", dice: true), 0);
        var times = Protocol.MoveTimes.Select(s => new Option(s.ToString(), Time(s))).ToList();
        (TimeBox.ItemsSource, TimeBox.SelectedItem) = (times, times[1]);
        (NameBox.Text, ServerBox.Text) = (_settings.Name, _settings.Server);
        ShowId();
        ServerBox.TextChanged += (_, _) => { ShowId(); ResumePanel.Visibility = Visibility.Collapsed; };
        Loaded += async (_, _) => { if (_settings.Players.Count > 0) await ShowOpenGames(); };
    }

    private static string Time(int seconds) => seconds >= 86400 ? "1 day" : $"{seconds / 60} minutes";

    private void ShowId()
    {
        PlayerKey? p = null;
        try { p = _settings.Players.GetValueOrDefault(OnlineClient.Address(ServerBox.Text).ToString()); } catch (FormatException) { }
        IdText.Text = p is null ? "You get a player ID the first time you play on this server." : $"Your player ID here: {p.Id}";
    }

    /// <summary>Connects to the server in the box; the first time, it gives this player an id.</summary>
    private async Task<OnlineClient> Connect()
    {
        var address = OnlineClient.Address(ServerBox.Text);
        (_settings.Name, _settings.Server) = (NameBox.Text.Trim(), ServerBox.Text.Trim());
        var known = _settings.Players.GetValueOrDefault(address.ToString());
        _client = new OnlineClient(address, known);
        try { if (known is not null) await _client.Matches(); }
        catch (OnlineException ex) when (ex.Status == System.Net.HttpStatusCode.Unauthorized) { known = null; } // the server was set up anew
        if (known is null) _settings.Players[address.ToString()] = await _client.Register();
        _settings.Save();
        ShowId();
        return _client;
    }

    /// <summary>Runs a call to the server; problems are shown at the bottom.</summary>
    private async Task Try(string doing, Func<Task> act)
    {
        StatusText.Text = doing;
        Ways.IsEnabled = Choices.IsEnabled = false;
        try
        {
            await act();
            if (StatusText.Text == doing) StatusText.Text = "";
        }
        catch (Exception ex) when (ex is OnlineException or FormatException or IOException or UnauthorizedAccessException or InvalidDataException) { StatusText.Text = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { StatusText.Text = $"The server at {ServerBox.Text} does not answer. Is the address right, and is it running?"; }
        finally { Ways.IsEnabled = Choices.IsEnabled = true; }
    }

    private string PlayerName => NameBox.Text.Trim() is { Length: > 0 } n ? n : throw new FormatException("Enter your name first.");

    private ArmyEntry Army()
    {
        var path = (ArmyBox.SelectedItem as Option)?.Value ?? throw new FormatException("Choose an army.");
        var army = ArmyFile.Load(path);
        return new(army.Name, army.Points, File.ReadAllText(path));
    }

    private GameOffer Offer()
    {
        var path = (FieldBox.SelectedItem as Option)?.Value ?? throw new FormatException("Choose a battlefield.");
        var type = GameTypeChoice.Settle(TypeBox);
        var field = GameSetup.Load(path, type);
        var xml = GameTypes.Set(File.ReadAllText(path), type);
        var rules = Path.Combine(App.DataFolder, "RuleSettings.xml");
        return new(Protocol.Version, PlayerName, Army(), $"{field.Name}, {GameTypes.Name(field.Scenario.Victory)}", xml, File.Exists(rules) ? File.ReadAllText(rules) : "<RuleSettings/>",
            int.Parse(((Option)TimeBox.SelectedItem).Value!));
    }

    private async void Invite_Click(object sender, RoutedEventArgs e) => await Try("Asking for a code…", async () =>
    {
        var offer = Offer();
        Follow(await (await Connect()).Invite(offer));
    });

    private async void Available_Click(object sender, RoutedEventArgs e) => await Try("Looking for somebody…", async () =>
    {
        var offer = Offer();
        Follow(await (await Connect()).Available(offer));
    });

    private async void Join_Click(object sender, RoutedEventArgs e) => await Try("Looking up the code…", async () =>
    {
        var code = CodeBox.Text.Trim() is { Length: > 0 } c ? c : throw new FormatException("Enter the code you were sent.");
        var join = new JoinRequest(Protocol.Version, PlayerName, Army());
        var client = await Connect();
        var o = await client.Look(code);
        if (HelmDialog.Show(this, $"{o.PlayerName} (player {o.PlayerId}) plays {o.ArmyName}, {o.Points} points, on {o.FieldName}.\nYou play {join.Army.Name}, {join.Army.Points} points.\n" +
                $"Time for each decision: {Time(o.MoveSeconds)}.", "Join this game?", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Follow(await client.Join(code, join));
    });

    /// <summary>Lists the games on this server that can be taken up again.</summary>
    private async Task ShowOpenGames() => await Try("", async () =>
    {
        if (!_settings.Players.ContainsKey(OnlineClient.Address(ServerBox.Text).ToString())) return;
        var client = await Connect();
        var open = await client.Matches();
        Resumes.Children.Clear();
        foreach (var m in open)
        {
            var row = new DockPanel { Margin = new(0, 4, 0, 4) };
            var leave = new Button { Content = m.Playing ? "Resign" : "Withdraw", Margin = new(8, 0, 0, 0) };
            var go = new Button { Content = m.Playing ? "Continue" : "Wait again", Margin = new(8, 0, 0, 0) };
            leave.Click += async (_, _) =>
            {
                if (m.Playing && HelmDialog.Show(this, $"{m.Opponent} wins the game.", "Resign?", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                await Try("Leaving the game…", () => client.Leave(m.MatchId));
                await ShowOpenGames();
            };
            go.Click += (_, _) => Follow(new(m.MatchId, m.Side, m.Code));
            DockPanel.SetDock(leave, Dock.Right);
            DockPanel.SetDock(go, Dock.Right);
            row.Children.Add(leave);
            row.Children.Add(go);
            row.Children.Add(new TextBlock
            {
                Text = m.Playing ? $"{m.Opponent}, {m.FieldName}" : m.Code is null ? $"Waiting for anybody, {m.FieldName}" : $"Code {m.Code}, {m.FieldName}",
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            });
            Resumes.Children.Add(row);
        }
        ResumePanel.Visibility = open.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    });

    // ======================================================================== Waiting

    /// <summary>Waits until the other player is there and the game can start.</summary>
    private async void Follow(Ticket t)
    {
        var s = _waiting = new OnlineSession(_client!, t);
        s.Changed += () => Dispatcher.InvokeAsync(() =>
        {
            if (_waiting == s) StatusText.Text = s.Connected ? "" : "The connection is lost. Trying again…";
        });
        (Ways.Visibility, Waiting.Visibility, Choices.IsEnabled) = (Visibility.Collapsed, Visibility.Visible, false);
        var known = t.Code is not null && t.Side == 0;
        WaitTitle.Text = t.Side == 1 ? "Starting the game" : known ? "Send this code to the other player" : "Waiting for another player";
        CodeText.Text = t.Code ?? "";
        CodeText.Visibility = CopyButton.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
        WaitHint.Text = t.Side == 1 ? "" : known ? "The game starts when they join. The code works once, for a day. You can close this window and come back to it."
            : "The game starts as soon as somebody else can play. Keep this window open.";
        s.Open();
        bool started;
        try { started = await s.Started(); }
        catch (OperationCanceledException) { return; }
        if (_waiting != s || !_open) return;
        if (started)
        {
            (Session, _waiting) = (s, null);
            DialogResult = true;
            return;
        }
        s.Dispose();
        ShowWays();
        StatusText.Text = "The game was withdrawn.";
    }

    private void ShowWays()
    {
        _waiting = null;
        (Ways.Visibility, Waiting.Visibility, Choices.IsEnabled) = (Visibility.Visible, Visibility.Collapsed, true);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(CodeText.Text); StatusText.Text = "Copied."; }
        catch (ExternalException) { StatusText.Text = "The clipboard is in use. Select the code and press Ctrl+C."; }
    }

    private async void Withdraw_Click(object sender, RoutedEventArgs e)
    {
        if (_waiting is not { } s) return;
        ShowWays();
        s.Dispose();
        await Try("Withdrawing…", s.Leave);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _open = false;
        if (_waiting is not { } s) return;
        s.Dispose();
        // A code stays good without this window; an offer to anybody does not
        if (s.Ticket is { Code: null, Side: 0 }) _ = Task.Run(async () => { try { await s.Leave(); } catch (Exception ex) when (ex is HttpRequestException or OnlineException or TaskCanceledException) { } });
    }
}
