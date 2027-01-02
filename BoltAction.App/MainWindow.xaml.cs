using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Net.Http;
using System.Windows.Threading;
using BoltAction.App.Sound;
using BoltAction.Core;
using BoltAction.Core.Online;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>The battle: both forces, the table, the current question and the log.</summary>
public partial class MainWindow : Window
{
    private readonly ObservableCollection<UnitRow> _mine = [], _enemy = [];
    private readonly ObservableCollection<LogRow> _log = [];
    private GameSetup? _setup;
    private Game? _game;
    private Replay? _replay;
    /// <summary>The player's answer when the game stops between two turns.</summary>
    private TaskCompletionSource? _pause;
    private HumanPlayer? _me;
    private Prompt? _prompt;
    private Unit? _selected;
    /// <summary>The unit in the unit box: it stays there on the way to its link.</summary>
    private Unit? _shown;
    private bool _placeAll, _syncing;
    /// <summary>The code that stands for the game in a shared result and a match file, the day it began, and who plays each side.</summary>
    private string _code = "";
    private DateOnly _day;
    private Skill? _computer;
    private OnlineSession? _online;
    /// <summary>Why an online game ended before its last turn.</summary>
    private string? _onlineEnd;
    /// <summary>This player's side: 0, except for the one who joined an online game.</summary>
    private int _side;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private (string Name, int Delay) _speed = ("NORMAL", 450);

    /// <summary>Builds the window and connects the table to it.</summary>
    public MainWindow()
    {
        InitializeComponent();
        (MyList.ItemsSource, EnemyList.ItemsSource, LogList.ItemsSource) = (_mine, _enemy, _log);
        Table.PreviewAt = PreviewAt;
        Table.Clicked += Table_Clicked;
        Table.HoverChanged += u => ShowUnit(u ?? _selected ?? _shown);
        AgainTile.IsEnabled = AutoTile.IsEnabled = FilmTile.IsEnabled = false;
        _clock.Tick += (_, _) => ShowOnline();
        ShowPrompt(null);
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _game = null;
        _pause?.TrySetCanceled();
        _me?.Cancel();
        _online?.Dispose();
    }

    // ======================================================================== Command deck

    private async void New_Click(object sender, RoutedEventArgs e)
    {
        if (!MayLeave()) return;
        var dialog = new NewGameWindow(_setup) { Owner = this };
        if (dialog.ShowDialog() == true) await Start(dialog.Setup!);
    }

    private async void Again_Click(object sender, RoutedEventArgs e)
    {
        if (_setup is { } s && MayLeave()) await Start(s);
    }

    private async void Auto_Click(object sender, RoutedEventArgs e)
    {
        if (_me is not { } me) return;
        var on = !me.Auto;
        AutoTile.Content = on ? "TAKE OVER" : "AUTO-PLAY";
        await me.SetAuto(on);
        if (on) _pause?.TrySetResult();
        if (_prompt is null) ShowPrompt(null);
    }

    private void Film_Click(object sender, RoutedEventArgs e) => ShowFilm(_game is { Over: false });

    private void ShowFilm(bool lastTurn)
    {
        if (_replay is { Moments.Count: > 0 } r) Film.FilmWindow.Open(this, r, _side, lastTurn);
    }

    /// <summary>Saves the game that ended as a match file.</summary>
    private void SaveMatch()
    {
        if (_replay is not { Moments.Count: > 0 } r) return;
        var played = new string[2];
        played[_side] = _me?.WasAuto == true ? "person with AUTO-PLAY" : "person";
        played[1 - _side] = _computer is { } skill ? $"computer ({skill})" : "person";
        try
        {
            var file = MatchFile.Write(r, _side, played, _code, _day, ArmyWindow.Books);
            if (ListFile.SaveMatch(this, file, $"Match {_day:yyyy-MM-dd} {GameTypes.Name(r.Game.Field.Scenario.Victory)}.xml") is { } done) StatusText.Text = done;
        }
        catch (InvalidDataException ex) { HelmDialog.Show(this, ex.Message, "The match could not be saved", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Match_Click(object sender, RoutedEventArgs e) => MatchWindow.Choose(this);
    private void Simulate_Click(object sender, RoutedEventArgs e) => new SimulationWindow(_setup) { Owner = this }.ShowDialog();
    private void Tournament_Click(object sender, RoutedEventArgs e) => new TournamentWindow(_setup) { Owner = this }.ShowDialog();
    private void Armies_Click(object sender, RoutedEventArgs e) => new ArmyWindow(_setup?.Mine) { Owner = this }.ShowDialog();
    private void Fields_Click(object sender, RoutedEventArgs e) => new FieldWindow(_setup?.Field) { Owner = this }.ShowDialog();

    private void Speed_Click(object sender, RoutedEventArgs e)
    {
        _speed = _speed.Name switch { "NORMAL" => ("FAST", 40), "FAST" => ("SLOW", 1300), _ => ("NORMAL", 450) };
        SpeedTile.Content = _speed.Name;
        Table.Pace = _speed.Delay;
    }

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
    private void Symbols_Click(object sender, RoutedEventArgs e) => new SymbolsWindow { Owner = this }.ShowDialog();
    private void Files_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(App.DataFolder) { UseShellExecute = true });

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_game is { } game && game.Armies[sender == MyExport ? _side : 1 - _side].Source is { } army && ListFile.Export(this, army) is { } done) StatusText.Text = done;
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => new SettingsWindow { Owner = this }.ShowDialog();

    /// <summary>The page of the help for the question on the screen.</summary>
    public string HelpTopic => _pause is not null ? "film" : _prompt?.Kind switch
    {
        PromptKind.Reserves or PromptKind.Deploy => "setup", PromptKind.Order => "orders", PromptKind.Move => "moving", PromptKind.Target => "firing",
        PromptKind.Point => "firing", PromptKind.Confirm or PromptKind.Choose => "orders",
        _ => _game switch { null => "start", { Over: true } => "scores", _ => "turn" }
    };

    // ======================================================================== The game

    /// <summary>Loads the files and plays the game to its end, or until another one starts.</summary>
    public async Task Start(GameSetup setup)
    {
        _setup = setup;
        var seed = setup.Seed ?? Random.Shared.Next();
        var skill = AppSettings.Current.Skill;
        await Run(new HumanPlayer(seed, ShowPrompt), 0, null, (me, onEvent) => new Game(setup.LoadField(), ArmyFile.Load(setup.Mine), ArmyFile.Load(setup.Enemy),
            me, new ComputerPlayer(seed + 1, skill), RuleSettings.Load(Path.Combine(App.DataFolder, "RuleSettings.xml")), new Dice(seed), onEvent), skill);
    }

    /// <summary>Plays an online match that has started.</summary>
    public Task Start(OnlineSession session) =>
        Run(new HumanPlayer(Random.Shared.Next(), ShowPrompt), session.Side, session, (me, onEvent) => session.NewGame(me, onEvent));

    private async Task Run(HumanPlayer me, int side, OnlineSession? online, Func<IPlayer, Func<GameEvent, Task>, Game> create, Skill? computer = null)
    {
        Game game = null!;
        try { game = create(me, e => OnEvent(game, e)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            online?.Dispose();
            HelmDialog.Show(this, ex.Message, "The game cannot start", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var old = _me;
        _online?.Dispose();
        (_game, _me, _selected, _shown, _placeAll) = (game, me, null, null, false);
        (_side, _online, _onlineEnd, Table.Viewpoint) = (side, online, null, side);
        (_code, _day, _computer) = (SharedResult.NewCode(online?.Ticket.MatchId), DateOnly.FromDateTime(DateTime.Now), computer);
        old?.Cancel();
        _pause?.TrySetCanceled();
        _replay = new Replay(game);
        FilmTile.IsEnabled = true;
        if (online is not null) online.Changed += () => Dispatcher.InvokeAsync(() => OnlineChanged(online));
        _clock.IsEnabled = online is not null;
        (Table.Game, Table.Field, Table.LastEvent) = (game, game.Field, null);
        Backdrop.Visibility = Visibility.Collapsed;
        _log.Clear();
        Fill(_mine, side);
        Fill(_enemy, 1 - side);
        MyHeader.Content = $"{game.Armies[side].Name} · {game.Armies[side].Points} PTS";
        (MyExport.IsEnabled, EnemyExport.IsEnabled) = (true, true);
        EnemyHeader.Content = $"{game.Armies[1 - side].Name} · {game.Armies[1 - side].Points} PTS";
        FieldText.Text = $"{game.Field.Name} · {GameTypes.Name(game.Field.Scenario.Victory)}: {GameTypes.Goal(game.Field.Scenario.Victory)}";
        AutoTile.IsEnabled = true;
        AgainTile.IsEnabled = online is null;
        AutoTile.Content = "AUTO-PLAY";
        ShowPrompt(null);

        try
        {
            await game.PlayAsync();
            ResultSharing.Keep(() => SharedResult.Of(game, side, ArmyWindow.Books, computer, me.WasAuto, _code, _day));
            _ = ResultSharing.Send();
            AutoTile.IsEnabled = false;
            ShowPrompt(null);
            if (online is not null) await online.Finish(game.Winner);
        }
        catch (OperationCanceledException) { } // another game started, the window closed, or the other player left
        catch (Exception ex) when (online is not null && ex is OutOfStepException or InvalidOperationException && online is not null)
        {
            if (_game != game) return;
            EndOnline(ex is OutOfStepException ? ex.Message : "The other game sent a decision that is not possible.");
        }

        void Fill(ObservableCollection<UnitRow> rows, int side)
        {
            rows.Clear();
            foreach (var u in game.Units.Where(u => u.Side == side)) rows.Add(new(u, side == _side));
        }
    }

    /// <summary>Shows an event of the game: the log, the effects, the sounds, and a pause to follow it.</summary>
    private async Task OnEvent(Game game, GameEvent e)
    {
        if (_game != game || _onlineEnd is not null) throw new OperationCanceledException();
        if (e.Kind == EventKind.Turn && game.Turn > 1) await TurnBreak(game);
        _replay!.Add(e);
        _log.Add(LogRow.From(e));
        LogList.ScrollIntoView(_log[^1]);
        StatusText.Text = e.Text;
        Table.LastEvent = e;
        RefreshAll();
        if (_online?.CatchingUp == true) return;
        BattleSounds.Hear(game, e, _side);
        // Setting up is quick; the battle gets time to be read
        await Task.Delay(e.Kind == EventKind.Turn ? _speed.Delay * 2 : game.Turn == 0 ? _speed.Delay / 6 : _speed.Delay);
        if (_game != game) throw new OperationCanceledException();
    }

    /// <summary>Between two turns the player can look at what happened. Not in a game with somebody who waits, or when the computer plays.</summary>
    private async Task TurnBreak(Game game)
    {
        if (!AppSettings.Current.StopAfterTurns || _online is not null || _me?.Auto != false) return;
        var turn = game.Turn - 1;
        _pause = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ShowPrompt(null);
        PromptText.Text = $"Turn {turn} is over";
        PromptHint.Text = "Go on, or watch it again in 3D first.";
        Choice($"Go on with turn {turn + 1}", "AmberBrush", null, () => _pause?.TrySetResult());
        Choice($"Watch turn {turn} in 3D", "CyanBrush", null, () => ShowFilm(true));
        if (turn > 1) Choice("Watch all turns so far", null, null, () => ShowFilm(false));
        Choice("Do not stop after turns", null, "The game goes on by itself. 3D REPLAY shows the turns at any time, and SETTINGS switches this on again", () => { AppSettings.Current.StopAfterTurns = false; AppSettings.Current.Save(); _pause?.TrySetResult(); });
        try { await _pause.Task; }
        finally { _pause = null; }
        if (_game != game) throw new OperationCanceledException();
        ShowPrompt(null);
    }

    // ======================================================================== Playing a person

    private async void Online_Click(object sender, RoutedEventArgs e)
    {
        if (!MayLeave()) return;
        var dialog = new OnlineWindow(_setup) { Owner = this };
        if (dialog.ShowDialog() == true) await Start(dialog.Session!);
    }

    /// <summary>Asks before an online game is put aside. It stays open on the server.</summary>
    private bool MayLeave() => _online is null || _onlineEnd is not null || _game is not { Over: false } || HelmDialog.Show(this,
        $"{Opponent} is still playing. Your game stays under PLAY A PERSON, but your time runs on.", "Leave this game for now?", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;

    /// <summary>What the player on the other side is called.</summary>
    private string Opponent => _online?.Opponent ?? "The computer";

    private void OnlineChanged(OnlineSession s)
    {
        if (_online != s) return;
        if (s.State is { Phase: MatchPhase.Over, End: not MatchEnd.Finished } m && _game is { Over: false } && _onlineEnd is null)
            EndOnline(m.End switch
            {
                MatchEnd.Resigned => m.Winner == _side ? $"{Opponent} resigned. You win!" : "You resigned.",
                MatchEnd.TimedOut => m.Winner == _side ? $"{Opponent} ran out of time. You win!" : "Your time ran out, and the other player claimed the win.",
                _ => "The game was called off."
            });
        ShowOnline();
    }

    /// <summary>Stops an online game before its last turn. The table stays as it was.</summary>
    private void EndOnline(string why)
    {
        _onlineEnd = why;
        AutoTile.IsEnabled = false;
        _me?.Cancel();
        _online?.Dispose();
        ShowPrompt(null);
        ShowOnline();
    }

    /// <summary>The line about the other player and the connection.</summary>
    private void ShowOnline()
    {
        OnlinePanel.Visibility = _online is null ? Visibility.Collapsed : Visibility.Visible;
        if (_online is not { } s) return;
        var over = _onlineEnd is not null || _game?.Over == true;
        ClaimButton.Visibility = !over && s.CanClaim ? Visibility.Visible : Visibility.Collapsed;
        ResignButton.Visibility = over ? Visibility.Collapsed : Visibility.Visible;
        var left = s.TimeLeft is { } t ? $"{(int)t.TotalHours:0}:{t:mm\\:ss}" : null;
        OnlineText.Text = over ? $"The game with {Opponent} is over"
            : !s.Connected ? "The connection is lost. Trying again…"
            : $"Playing {Opponent}" + (s.State?.OpponentAway is > 60 ? ", who is not connected" : "") +
              (left is null ? "" : s.State!.Owes == _side ? $"  ·  you have {left} to decide" : $"  ·  they have {left} to decide");
        if (_prompt is null && !over) PromptText.Text = s.CatchingUp ? "Catching up with the game" : s.State?.Owes == 1 - _side ? $"Waiting for {Opponent}" : "The battle goes on";
    }

    private async void Resign_Click(object sender, RoutedEventArgs e)
    {
        if (_online is { } s && HelmDialog.Show(this, $"{Opponent} wins the game.", "Resign?", MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK) await Tell(s.Leave);
    }

    private async void Claim_Click(object sender, RoutedEventArgs e)
    {
        if (_online is { } s) await Tell(s.Claim);
    }

    private async Task Tell(Func<Task> call)
    {
        try { await call(); }
        catch (Exception ex) when (ex is OnlineException or HttpRequestException or TaskCanceledException) { StatusText.Text = ex is OnlineException ? ex.Message : "The server does not answer. Try again."; }
    }

    /// <summary>Shows the state of the game everywhere.</summary>
    private void RefreshAll()
    {
        foreach (var r in _mine.Concat(_enemy))
        {
            r.CanAct = _prompt is { Kind: PromptKind.Order } p && p.Units.Contains(r.Unit);
            r.InReserve = _prompt?.Reserves.Contains(r.Unit) == true;
            r.Refresh();
        }
        (Table.Prompt, Table.Selected) = (_prompt, _selected);
        Table.InvalidateVisual();
        ShowScore();
        ShowUnit(Table.Hovered ?? _selected);
    }

    /// <summary>The panel with the turn, the victory points, the kills and the dice in the bag.</summary>
    private void ShowScore()
    {
        if (_game is not { } g)
        {
            (TurnText.Text, ScoreText.Text, GameTypeText.Text, KillText.Text, KillUnitsText.Text, DiceText.Text, TurnBar.Value) = ("No game", "", "", "", "", "", 0);
            return;
        }
        TurnText.Text = g.Turn == 0 ? "Set-up" : $"{g.Turn} of {g.LastTurn}";
        TurnBar.Value = g.Turn / (double)g.LastTurn;
        // The same colours as the units on the table
        void Show(TextBlock text, int mine, int theirs)
        {
            text.Inlines.Clear();
            text.Inlines.Add(new Run($"You {mine:#,0}") { Foreground = UnitRow.Theme("CyanBrush") });
            text.Inlines.Add(new Run("  :  "));
            text.Inlines.Add(new Run($"{theirs:#,0}") { Foreground = UnitRow.Theme("RoseBrush") });
        }
        Show(ScoreText, g.Score(_side), g.Score(1 - _side));
        Show(KillText, g.KillPoints(_side), g.KillPoints(1 - _side));
        GameTypeText.Text = $"{GameTypes.Name(g.Field.Scenario.Victory)}";
        GameTypeText.ToolTip = GameTypes.Goal(g.Field.Scenario.Victory);
        KillUnitsText.Text = $"Points  {g.PointsDestroyed(_side):#,0} : {g.PointsDestroyed(1 - _side):#,0}";
        int Dice(int side) => g.Units.Count(u => u.Side == side && g.HasDieInBag(u));
        DiceText.Text = g.Over ? "Game over" : g.Turn == 0 ? "" : $"Dice in the bag  {Dice(_side)} : {Dice(1 - _side)}";
    }

    // ======================================================================== Questions

    /// <summary>Shows the game's question with its buttons, or how the game stands when there is none.</summary>
    private void ShowPrompt(Prompt? p)
    {
        _prompt = p;
        Choices.Children.Clear();
        if (p is null)
        {
            PromptText.Text = _game switch
            {
                null => "Choose two armies and a battlefield",
                _ when _onlineEnd is not null => _onlineEnd,
                { Over: true, Winner: { } w } g => $"{(w == _side ? "Victory!" : $"Defeat. {Opponent} wins.")} {g.Result}",
                { Over: true } g => $"The game is a draw. {g.Result}",
                _ => _me?.Auto == true ? _online is null ? "The computer plays both sides" : "The computer plays your side" : "The battle goes on"
            };
            PromptHint.Text = _game switch
            {
                null => "NEW GAME starts one against the computer, PLAY A PERSON one against somebody else.",
                { Over: true } or not null when _online is not null && (_onlineEnd is not null || _game.Over) => "PLAY A PERSON starts another one.",
                { Over: true } => "REMATCH plays it again. NEW GAME changes the armies or the battlefield.",
                _ => _me?.Auto == true ? "TAKE OVER gives you back your side." : ""
            };
            if (_game?.Over == true || _onlineEnd is not null && _replay is { TurnsDone: > 0 })
            {
                Choice("Watch the battle in 3D", "AmberBrush", "The whole game as a film, which you can save as a video", () => ShowFilm(false));
                Choice("Only the last turn", null, null, () => ShowFilm(true));
                Choice("Save the match…", null, "A file with the whole game, for others to watch and analyze", SaveMatch);
            }
            RefreshAll();
            return;
        }

        PromptText.Text = p.Text;
        if (p.Unit is not null) _selected = p.Unit;
        switch (p.Kind)
        {
            case PromptKind.Reserves:
                PromptHint.Text = "Double-click units in your list to hold them back. They can come on from turn 2 with a morale test.";
                Choice("Start deployment", "AmberBrush", null, () =>
                {
                    if (p.Reserves.Count < p.Min) PromptHint.Text = $"Choose at least {p.Min} units: {p.Reserves.Count} chosen so far.";
                    else p.Answer(p.Reserves.ToList());
                });
                Choice("Choose for me", null, "Let the computer decide", () => _ = p.LetComputerAnswer());
                break;

            case PromptKind.Deploy:
                PromptHint.Text = "Click a spot in your zone, or a building there. Press and drag to choose which way it faces.";
                Choice("Place it for me", null, null, () => _ = p.LetComputerAnswer());
                Choice("Place all for me", null, "The computer sets up the rest of your army", () => { _placeAll = true; _ = p.LetComputerAnswer(); });
                if (_placeAll) Dispatcher.InvokeAsync(p.LetComputerAnswer);
                break;

            case PromptKind.Order:
                if (_selected is null || !p.Units.Contains(_selected)) _selected = p.Units.Count == 1 ? p.Units[0] : null;
                ShowOrders(p);
                break;

            case PromptKind.Move:
                var m = p.Move!;
                PromptHint.Text = m.Entering ? "The unit comes on from your table edge. Click where it goes."
                    : "Click where it goes; press and drag to set its facing." + (m.Assaults.Count > 0 ? " Ringed enemies can be assaulted." : "") +
                      (m.Buildings.Count > 0 ? " Buildings with a bright outline can be entered." : "");
                Choice(m.Entering ? "Stay off the table" : p.Unit!.Place == Place.Aboard ? "Stay aboard" : "Stay here", null, null, () => p.Answer(null));
                if (m.CanExit) Choice("Leave the table", "MintBrush", "Moves off the enemy's table edge, for its victory points", () => p.Answer(new MoveChoice(p.Unit!.Position, Exit: true)));
                Choice("Move it for me", null, null, () => _ = p.LetComputerAnswer());
                break;

            case PromptKind.Target:
                PromptHint.Text = "Click a target on the table or below. The numbers are averages, before the target reacts.";
                foreach (var t in p.Targets.OrderByDescending(TableView.Weight).Take(6))
                    Choice($"{t.Target.Name}: {HumanPlayer.Describe(t.Target, t.Forecast)}", null,
                        $"{t.Distance:0.#}\" away, {(t.Cover == Cover.None ? "no" : t.Cover.ToString().ToLowerInvariant())} cover. On average {t.Forecast.Hits:0.0} hits, {t.Forecast.Pins:0.0} pins and {t.Forecast.DestroyChance:P0} to destroy",
                        () => p.Answer(t.Target));
                Choice("Hold fire", "SandBrush", null, () => p.Answer(null));
                break;

            case PromptKind.Choose:
                PromptHint.Text = "";
                for (var i = 0; i < p.Options.Count; i++)
                {
                    var answer = i;
                    Choice(p.Options[i], null, null, () => p.Answer(answer));
                }
                Choice("Choose for me", null, "Let the computer decide", () => _ = p.LetComputerAnswer());
                break;

            case PromptKind.Point:
                PromptHint.Text = $"Click a spot that {p.Unit!.Name} can see. It lands next turn or later.";
                Choice("Choose for me", null, "Let the computer decide", () => _ = p.LetComputerAnswer());
                break;

            case PromptKind.Confirm:
                PromptHint.Text = "";
                Choice(p.Yes, "AmberBrush", null, () => p.Answer(true));
                Choice(p.No, null, null, () => p.Answer(false));
                break;
        }
        SyncList();
        RefreshAll();
    }

    /// <summary>The buttons for the orders the selected unit can be given.</summary>
    private void ShowOrders(Prompt p)
    {
        Choices.Children.Clear();
        if (_selected is { } u && p.Units.Contains(u))
        {
            PromptHint.Text = $"Orders for {u.Name}. The percentage is its chance to obey.";
            foreach (var o in _game!.LegalOrders(u))
                Choice($"{o.ToString().ToUpperInvariant()}  {(u.Place == Place.Reserve && o != Order.Down ? Game.ChanceAtMost(Math.Clamp(_game.MoraleValue(u) - 1, 2, 11)) : _game.OrderChance(u, o)):P0}",
                    UnitRow.OrderBrushKey(o), OrderHelp(o), () => p.Answer((u, o)));
        }
        else PromptHint.Text = "Units marked in amber are waiting for an order: click one in your list or on the table.";
        if (p.Optional) Choice("No more orders", null, "The officer gives no further orders", () => p.Answer(null));
    }

    private static string OrderHelp(Order o) => o switch
    {
        Order.Fire => "Fire without moving, at full effect",
        Order.Advance => "Move, then fire with -1 to hit. Fixed weapons can only turn and fire",
        Order.Run => "Move at double pace, or assault. No firing",
        Order.Ambush => "Wait, and fire at an enemy as it moves",
        Order.Rally => "Do nothing and remove pins. The test ignores pins",
        _ => "Take cover: harder to kill, and no test is needed"
    };

    private void Choice(string text, string? accent, string? tip, Action act)
    {
        var b = new Button { Content = text, ToolTip = tip, Margin = new Thickness(0, 0, 8, 6), MinWidth = 84 };
        if (accent is not null) (b.Background, b.Foreground) = (UnitRow.Theme(accent), UnitRow.Theme("VoidBrush"));
        b.Click += (_, _) => act();
        Choices.Children.Add(b);
    }

    // ======================================================================== Selecting

    private void SyncList()
    {
        _syncing = true;
        MyList.SelectedItem = _mine.FirstOrDefault(r => r.Unit == _selected);
        EnemyList.SelectedItem = _enemy.FirstOrDefault(r => r.Unit == _selected);
        if (MyList.SelectedItem is not null) MyList.ScrollIntoView(MyList.SelectedItem);
        _syncing = false;
    }

    private void Select(Unit u)
    {
        _selected = u;
        SyncList();
        if (_prompt is { Kind: PromptKind.Order } p) ShowOrders(p);
        RefreshAll();
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && ((ListBox)sender).SelectedItem is UnitRow r) Select(r.Unit);
    }

    private void MyList_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (MyList.SelectedItem is not UnitRow { Unit: var u } || _prompt is not { Kind: PromptKind.Reserves } p) return;
        if (!p.Units.Contains(u)) { PromptHint.Text = $"{u.Name} arrives with its transport."; return; }
        if (!p.Reserves.Remove(u))
        {
            if (p.Reserves.Count >= p.Max) { PromptHint.Text = $"No more than {p.Max} units can be held in reserve."; return; }
            p.Reserves.Add(u);
        }
        PromptHint.Text = $"{p.Reserves.Count} in reserve (at least {p.Min}, at most {p.Max}).";
        RefreshAll();
    }

    /// <summary>The panel with a unit's state, weapons and rules.</summary>
    private void ShowUnit(Unit? u)
    {
        _shown = u;
        UnitLinks.Show(ShopText, _game is null ? null : u?.Entry);
        if (u is null || _game is not { } g)
        {
            UnitText.Text = "Point at a unit, or select one, to see its weapons and state.";
            return;
        }
        var lines = new List<string>
        {
            $"{u.Name} · {u.Points} points · {u.Platoon}",
            $"{UnitKinds.Name(u.Kind)} · {u.Quality.ToString().ToLowerInvariant()} " + (u.IsVehicle ? $"vehicle, damage value {u.DamageValue}+" : $"{u.Type.ToString().ToLowerInvariant()}, {u.Strength} of {u.StartingStrength} men"),
            $"Morale {g.MoraleValue(u)}{(u.Pins > 0 ? $" with {u.Pins} pin(s)" : "")} · {u.Status}"
        };
        lines.AddRange(u.Weapons.GroupBy(w => w.Id).Select(x => (x.Count() > 1 ? $"{x.Count()} x " : "") + Form.Stats(x.First())));
        lines.AddRange(u.Figures.Where(f => f.Extra is not null).GroupBy(f => f.Extra!.Name).Select(x => $"{x.Count()} x {x.Key} (one shot)"));
        if (u.SpecialRules.Count > 0) lines.Add("Rules: " + string.Join(", ", u.SpecialRules.Select(RuleText.NameOf)));
        if (u.Riders.Count > 0) lines.Add($"{(u.Riders[0].Type == UnitType.Artillery ? "Tows" : "Carries")} {string.Join(" and ", u.Riders.Select(r => r.Name))}");
        if (u.Immobilised) lines.Add("Immobilised");
        if (u.LeaderLost) lines.Add("Its leader has fallen");
        UnitText.Text = string.Join("\n", lines);
    }

    // ======================================================================== The table

    /// <summary>What a click at this point would do, for the picture under the mouse.</summary>
    private Preview? PreviewAt(Vec2 p, double? facing)
    {
        if (_prompt is not { Unit: { } u } q || _game is not { } g) return null;
        if (q.Kind == PromptKind.Deploy)
        {
            var place = PlacementAt(p, facing, u);
            var ok = g.CanDeploy(u, place);
            return new(place.Position, place.Facing, ok, ok && place.Building is { } house ? $"Occupy {house.Name}" : "", Ghost: place.Building is null);
        }
        if (q.Kind == PromptKind.Point) return new(p, 0, g.Sees(u, p), q.Smoke ? "Smoke here" : "Barrage here", Ghost: false);
        if (q.Kind != PromptKind.Move) return null;
        var m = q.Move!;
        if (MoveAt(p, facing, m) is not { } c) return new(p, facing ?? u.Facing, false, "");
        if (c.Assault is { } e)
        {
            var a = m.Assaults.First(x => x.Target == e);
            var text = "Assault" + (u.IsVehicle || e.IsVehicle ? "" : $": {g.ForecastAssault(u, e, a.CrossesObstacle).Win:P0} to win") +
                (!u.IsVehicle && !e.IsVehicle && Game.DefenderStrikesFirst(u, e, a.CrossesObstacle) ? ", defender strikes first" : "");
            return new(e.Position, 0, true, text, a.Approach.Path, false);
        }
        if (c.Enter is { } b) return new(Geo.Centroid(b.Shape), 0, true, $"Enter {b.Name}", null, false);
        if (c.Embark is { } t) return new(t.Position, 0, true, $"Board {t.Name}", null, false);
        if (c.To == u.Position && !u.IsVehicle) return new(u.Position, c.Facing ?? u.Facing, true, "Turn");
        var plan = m.Plan(c.To, c.Facing)!;
        return new(c.To, plan.Facing, true, plan.Length > 0 ? $"{plan.Length:0.#}\"" : "Turn", plan.Path);
    }

    /// <summary>A placement where the player points; without a dragged heading the unit faces the enemy's zone.</summary>
    private Placement PlacementAt(Vec2 p, double? facing, Unit u)
    {
        var f = _game!.Field;
        var house = u.IsVehicle ? null : f.Terrain.FirstOrDefault(t => t.Ground == Ground.Building && t.Contains(p));
        var enemy = f.Zones[1 - _side].MinBy(z => Geo.Distance(z, p))!;
        return new(house is null ? p : Geo.Centroid(house.Shape), facing ?? (Geo.ClosestOnPolygon(enemy, p) - p).Angle, house);
    }

    /// <summary>What clicking a point means for the unit that moves; null when it cannot do anything there.</summary>
    private static MoveChoice? MoveAt(Vec2 p, double? facing, MoveOptions m)
    {
        var u = m.Unit;
        if (m.Assaults.Where(a => a.Target.DistanceTo(p) <= 1).MinBy(a => a.Target.DistanceTo(p)) is { Target: var enemy }) return new(enemy.Position, Assault: enemy);
        if (m.Transports.FirstOrDefault(t => t.DistanceTo(p) <= 0.5) is { } transport) return new(transport.Position, Embark: transport);
        if (m.Buildings.FirstOrDefault(b => b.Contains(p)) is { } house) return new(p, Enter: house);
        if (u.OnTable && u.Building is null && (p.DistanceTo(u.Position) <= 1 || u.IsVehicle && Geo.Contains(u.Hull, p)))
            return facing is null ? null : new(u.Position, facing);
        if (m.Plan(p, facing) is not null) return new(p, facing);
        // Close enough to a spot that works
        foreach (var d in m.Destinations.Where(d => d.DistanceTo(p) <= 1.5).OrderBy(d => d.DistanceTo(p)).Take(4))
            if (m.Plan(d, facing) is not null) return new(d, facing);
        return null;
    }

    /// <summary>Answers the question with a click on the table, or selects a unit.</summary>
    private void Table_Clicked(Vec2 p, double? facing)
    {
        if (_game is not { } g) return;
        var unit = Table.UnitAt(p);
        switch (_prompt?.Kind)
        {
            case PromptKind.Deploy:
                var place = PlacementAt(p, facing, _prompt.Unit!);
                if (g.CanDeploy(_prompt.Unit!, place)) _prompt.Answer(place);
                else PromptHint.Text = "It cannot be placed there: stay inside your zone, clear of other units and impassable terrain.";
                break;
            case PromptKind.Move:
                if (MoveAt(p, facing, _prompt.Move!) is { } move) _prompt.Answer(move);
                else PromptHint.Text = "It cannot get there with this order.";
                break;
            case PromptKind.Point:
                if (g.Sees(_prompt.Unit!, p)) _prompt.Answer(p);
                else PromptHint.Text = $"{_prompt.Unit!.Name} cannot see that spot.";
                break;
            case PromptKind.Target:
                if (_prompt.Targets.FirstOrDefault(t => t.Target == unit) is { } target) _prompt.Answer(target.Target);
                else PromptHint.Text = unit is null ? "Click one of the marked targets." : $"{unit.Name} is no target: out of range, sight or arc, or this weapon cannot hurt it.";
                break;
            default:
                if (unit is not null) Select(unit);
                break;
        }
    }
}
