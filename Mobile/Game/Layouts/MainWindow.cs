using System.Windows.Controls;
using BoltAction.Core;

namespace BoltAction.App;

// The phone's layouts of the windows take the place of the XAML files. The names are those the code of the Windows game uses.

/// <summary>The game's main screen on the phone. What it does is in the Windows version's MainWindow.xaml.cs.</summary>
public partial class MainWindow
{
    private readonly TextBlock TurnText = new() { Class = "big" }, DiceText = new() { Class = "small" }, ScoreText = new() { Class = "big" }, GameTypeText = new() { Class = "small" }, KillText = new() { Class = "big" }, KillUnitsText = new() { Class = "small" };
    private readonly ProgressBar TurnBar = new() { Foreground = UnitRow.Theme("AmberBrush") };
    private readonly TextBlock StatusText = new() { Class = "status" }, FieldText = Ui.Hint(""), UnitText = Ui.Body(), ShopText = Ui.Body(), OnlineText = new() { Class = "onlinetext" }, PromptText = new() { Class = "question" }, PromptHint = Ui.Hint("");
    private readonly ListBox MyList = new() { Class = "grow" }, EnemyList = new() { Class = "grow" }, LogList = new() { Class = "grow log" };
    private readonly ContentControl MyHeader = Ui.Header("YOUR ARMY", "CyanBrush"), EnemyHeader = Ui.Header("ENEMY ARMY", "RoseBrush");
    private readonly WrapPanel Choices = new() { Class = "choices" };
    private readonly Border Backdrop = new() { Class = "scene" };
    private readonly PhoneTable Table = new() { Class = "table" };
    private Button AgainTile = null!, AutoTile = null!, SpeedTile = null!, FilmTile = null!, MyExport = null!, EnemyExport = null!, ResignButton = null!, ClaimButton = null!;
    private StackPanel OnlinePanel = null!;

    private Tabs _pages = null!;
    private const int Battle = 0, Army = 1, Menu = 3;

    private void InitializeComponent()
    {
        Title = "Bolt Action";
        Class = "game";
        Closed += Window_Closed;

        AgainTile = Ui.Tile("again", "REMATCH", "SandBrush", Again_Click);
        AutoTile = Ui.Tile("auto", "AUTO-PLAY", "CyanBrush", Auto_Click, "Let the computer play your side too, until you switch it off");
        SpeedTile = Ui.Tile("speed", "NORMAL", "CyanBrush", Speed_Click, "How long each event stays on screen: slow, normal or fast");
        FilmTile = Ui.Tile("film", "3D REPLAY", "CyanBrush", Film_Click, "Watch the last turn, or the whole game so far, as a 3D film");
        MyExport = Ui.Button("Export…", Export_Click, "link");
        EnemyExport = Ui.Button("Export…", Export_Click, "link");
        (MyExport.IsEnabled, EnemyExport.IsEnabled) = (false, false);
        ResignButton = Ui.Button("Resign", Resign_Click, "link");
        ClaimButton = Ui.Button("Claim the win", Claim_Click);
        OnlinePanel = Ui.Box("online", OnlineText, ClaimButton, ResignButton);
        OnlinePanel.Visibility = Visibility.Collapsed;

        MyList.SelectionChanged += List_SelectionChanged;
        EnemyList.SelectionChanged += List_SelectionChanged;
        MyList.MouseDoubleClick += MyList_DoubleClick;
        MyList.TapIsDouble = () => _prompt?.Kind == PromptKind.Reserves;

        // What a tap on the table would do waits for a yes
        var yes = Ui.Button("", (_, _) => Table.Do(), "main");
        var no = Ui.Button("Cancel", (_, _) => Table.Drop());
        var ask = Ui.Box("ask", yes, no);
        var unit = Ui.Button("", (_, _) => _pages.Selected = Army, "unitline");
        Table.Shown += () =>
        {
            var w = Table.Waiting;
            ask.Visibility = w is null ? Visibility.Collapsed : Visibility.Visible;
            if (w is { } now) (yes.Content, yes.IsEnabled) = (now.Text, now.Ok);
            var u = Table.Hovered ?? _selected;
            unit.Visibility = w is null && u is not null && _game is not null ? Visibility.Visible : Visibility.Collapsed;
            if (u is not null) unit.Content = $"{u.Name} · {(u.IsVehicle ? $"{u.DamageValue}+" : $"{u.Strength} of {u.StartingStrength} men")} · {u.Status}{(u.Pins > 0 ? $" · {u.Pins} pin(s)" : "")}";
        };
        Table.Started += () => _pages.Selected = Battle;
        ask.Visibility = unit.Visibility = Visibility.Collapsed;

        var deck = Ui.Box("deck",
            Ui.Box("meter", Ui.Label("TURN"), TurnText, DiceText, TurnBar), Ui.Box("meter", Ui.Label("VICTORY POINTS"), ScoreText, GameTypeText), Ui.Box("meter", Ui.Label("KILL POINTS"), KillText, KillUnitsText));
        var board = Ui.Box("board", Backdrop, Table, Ui.Box("over", unit, ask));

        var menu = Ui.Box("menu",
            Ui.Header("GAME", "AmberBrush"), Ui.Box("tiles", Ui.Tile("play", "NEW GAME", "AmberBrush", New_Click), Ui.Tile("people", "PLAY A PERSON", "AmberBrush", Online_Click), AgainTile, Ui.Tile("film", "OPEN MATCH", "AmberBrush", Match_Click)),
            Ui.Header("DESIGN", "MintBrush"), Ui.Box("tiles", Ui.Tile("army", "ARMY BUILDER", "MintBrush", Armies_Click), Ui.Tile("map", "SCENARIOS", "MintBrush", Fields_Click)),
            Ui.Header("REFERENCE", "VioletBrush"), Ui.Box("tiles", Ui.Tile("help", "HELP", "VioletBrush", (_, _) => Help.HelpWindow.Open(this)), Ui.Tile("symbols", "SYMBOLS", "VioletBrush", Symbols_Click),
                Ui.Tile("settings", "SETTINGS", "VioletBrush", Settings_Click), Ui.Tile("files", "FILES", "VioletBrush", Files_Click), Ui.Tile("about", "ABOUT", "VioletBrush", About_Click)),
            FieldText);

        _pages = Ui.Tabs("pages",
            Ui.Tab("Battle", "battle", Ui.Box("quick", AutoTile, SpeedTile, FilmTile), board),
            Ui.Tab("Armies", "page", Ui.Tabs("seg", Ui.Tab("Yours", "page", Ui.Box("headline", MyHeader, MyExport), MyList), Ui.Tab("The enemy's", "page", Ui.Box("headline", EnemyHeader, EnemyExport), EnemyList)),
                Ui.Scroll(Ui.Box("card", UnitText, ShopText), "unitcard")),
            Ui.Tab("Log", "page", LogList),
            Ui.Tab("Menu", "page", Ui.Scroll(menu, "grow")));
        _pages.Selected = Menu;
        ShopText.Visibility = Visibility.Collapsed;

        Content = Ui.Box("root", deck, _pages, Ui.Box("prompt", OnlinePanel, PromptText, PromptHint, Choices, StatusText));
    }

    /// <summary>The back button of the phone: to the battle first, and then out of the game. True when it did something here.</summary>
    internal override bool Back()
    {
        if (_game is not null && _pages.Selected != Battle) { _pages.Selected = Battle; return true; }
        // An accidental press must not end a game
        return _game is { Over: false } && MfflManager.Theming.HelmDialog.Show(this, "The game may not be here when you come back.", "Leave the game?", MessageBoxButton.OKCancel) != MessageBoxResult.OK;
    }
}
