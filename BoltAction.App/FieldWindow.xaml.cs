using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>A piece of the battlefield as a line in the list.</summary>
public sealed record PieceLine(XElement Element, string Name, string Detail, Brush Brush);

/// <summary>Designs a battlefield: terrain, objectives and deployment zones drawn on the table, and the scenario played on it.</summary>
public partial class FieldWindow : EditorWindow
{
    private static readonly string[] TerrainNames = Enum.GetNames<TerrainType>().Where(n => n is not ("Wreck" or "Smoke")).ToArray();

    /// <summary>The selected piece; the root element stands for the battlefield itself.</summary>
    private XElement _selected = null!;
    private Battlefield? _field;
    private DrawShape _shape = DrawShape.Rectangle;
    private bool _syncing;

    protected override string Kind => "battlefield";
    protected override string Folder => Path.Combine(App.DataFolder, "Battlefields");
    protected override string RootName => "Battlefield";
    protected override EditDocument NewDocument() => Templates.NewBattlefield();
    protected override void Say(string text) => StatusText.Text = text;

    /// <summary>Opens the scenario builder with a file, or with an empty table.</summary>
    public FieldWindow(string? path)
    {
        InitializeComponent();
        foreach (var n in TerrainNames) AddTool(n == "AntiTankObstacle" ? "Tank traps" : n, new(n));
        AddTool("Objective", new("Objective"));
        AddTool("Your zone", new("Zone", Side: "player"));
        AddTool("Enemy zone", new("Zone", Side: "computer"));
        ShapeBox.ItemsSource = Enum.GetNames<DrawShape>();
        ShapeBox.SelectedIndex = 0;
        SnapBox.ItemsSource = new Option[] { new("1", "1 inch"), new("0.5", "Half inch"), new("0", "Off") };
        SnapBox.SelectedIndex = 0;
        TypeBox.ItemsSource = GameTypes.All.Select(v => new Option(v.ToString(), GameTypes.Name(v))).ToList();

        Table.Drawn += AddPiece;
        Table.Picked += p => Select(p ?? Doc.Root);
        Table.Reshaped += ShowForm;
        Table.ToolChanged += ShowTool;
        Table.DeleteAsked += Remove;
        Begin(path);
        ShowTool();
    }

    private XElement? Piece => _selected == Doc.Root ? null : _selected;

    /// <summary>One of the battlefield's sections, added when the file has none.</summary>
    private XElement Section(string name)
    {
        if (Doc.Root.Element(name) is not { } e) Doc.Root.Add(e = new XElement(name));
        return e;
    }

    // ======================================================================== Drawing tools

    private void AddTool(string text, Tool tool)
    {
        var b = Form.Button(text, () => { }, tool.Element == "Zone" ? "Draws your own deployment zone. It must touch a table edge" : null);
        (b.Padding, b.Margin, b.Width, b.FontSize) = (new(4, 5, 4, 5), new(0, 0, 6, 6), 112, 12);
        b.Tag = tool;
        b.Click += (_, _) => Table.Tool = Table.Tool?.Element == tool.Element && Table.Tool.Side == tool.Side ? null : tool with { Shape = tool.Element == "Objective" ? DrawShape.Rectangle : _shape };
        Palette.Children.Add(b);
    }

    /// <summary>Marks the tool in hand and says how to use it.</summary>
    private void ShowTool()
    {
        var tool = Table.Tool;
        foreach (Button b in Palette.Children)
        {
            var on = b.Tag is Tool t && t.Element == tool?.Element && t.Side == tool.Side;
            (b.Background, b.Foreground) = (UnitRow.Theme(on ? "AmberBrush" : "Hull3Brush"), UnitRow.Theme(on ? "VoidBrush" : "TextBrush"));
        }
        HintText.Text = tool switch
        {
            null when Piece is null => "Choose something to draw on the left, or click a piece on the table to move or change it.",
            null when ShapeEdit.IsPoint(Piece!) => "Drag it to move it. The arrow keys move it one step on the grid, Delete removes it.",
            null => "Drag the piece to move it, or its amber grips to change its size, corners or angle. The arrow keys move it, Delete removes it.",
            { Element: "Objective" } => "Click where the objective goes. Esc stops.",
            { Shape: DrawShape.Outline } => "Click the corners one by one. Double-click, press Enter or click the first corner again to finish. Esc stops.",
            { Shape: DrawShape.Circle } => "Press at the centre and drag outward. Esc stops.",
            _ when Tool.IsLine(tool.Element) => "Press at one end and drag to the other. Esc stops.",
            _ => "Drag from one corner to the opposite one, or click for a piece of a usual size. Esc stops."
        };
    }

    private void Shape_Changed(object sender, SelectionChangedEventArgs e)
    {
        _shape = Enum.Parse<DrawShape>((string)ShapeBox.SelectedItem);
        if (Table.Tool is { Element: not "Objective" } t) Table.Tool = t with { Shape = _shape };
    }

    private void Snap_Changed(object sender, SelectionChangedEventArgs e) => Table.Snap = ((Option)SnapBox.SelectedItem).Value switch { "1" => 1, "0.5" => 0.5, _ => 0 };

    /// <summary>Puts a newly drawn piece into the document, with a name and what its kind needs.</summary>
    private void AddPiece(XElement piece) => Doc.Change(() =>
    {
        switch (piece.Name.LocalName)
        {
            case "Objective":
                var others = Section("Objectives").Elements("Objective").ToList();
                piece.SetAttributeValue("name", Templates.Unique("Objective 1", others.Select(o => (string?)o.Attribute("name"))));
                if (Victory == VictoryCondition.Demolition) piece.SetAttributeValue("owner", others.Any(o => (string?)o.Attribute("owner") == "player") ? "computer" : "player");
                Section("Objectives").Add(piece);
                break;
            case "Zone":
                var deployment = Section("Deployment");
                // The first zone drawn for a side takes the place of its standard zone; later ones are added to it
                var first = (string?)deployment.Attribute("zones") != "Custom";
                UseCustomZones();
                if (first) deployment.Elements("Zone").Where(z => (string?)z.Attribute("side") == (string?)piece.Attribute("side")).Remove();
                deployment.Add(piece);
                break;
            default:
                Section("Terrain").Add(piece);
                break;
        }
        _selected = piece;
    }, replaced: true);

    /// <summary>Turns the standard zones into zones of the battlefield's own, to be changed on the table.</summary>
    private void UseCustomZones()
    {
        var e = Section("Deployment");
        if ((string?)e.Attribute("zones") == "Custom") return;
        for (var side = 0; side < 2 && _field is not null; side++)
        {
            var name = side == 0 ? "player" : "computer";
            if (e.Elements("Zone").Any(z => (string?)z.Attribute("side") == name)) continue;
            foreach (var z in _field.Zones[side])
            {
                var zone = new XElement("Zone", new XAttribute("side", name));
                ShapeEdit.SetCorners(zone, z[0], z[2], 0);
                e.Add(zone);
            }
        }
        e.SetAttributeValue("zones", "Custom");
    }

    private void Copy_Click(object sender, RoutedEventArgs e) => AddCopy(c =>
    {
        var to = ShapeEdit.Anchor(c) + new Vec2(2, 2);
        ShapeEdit.MoveTo(c, ShapeEdit.IsPoint(c) ? new(Math.Min(to.X, ShapeEdit.Get(Doc.Root, "width")), Math.Min(to.Y, ShapeEdit.Get(Doc.Root, "height"))) : to);
    });

    private void Mirror_Click(object sender, RoutedEventArgs e) => AddCopy(c => ShapeEdit.Mirror(c, _field?.Width ?? 72, _field?.Height ?? 48));

    private void AddCopy(Action<XElement> place)
    {
        if (Piece is not { } p) return;
        Doc.Change(() =>
        {
            var copy = new XElement(p);
            place(copy);
            if (copy.Attribute("name") is { } name) name.Value = Templates.Unique(name.Value, DesignView.Pieces(Doc.Root).Select(x => (string?)x.Attribute("name")));
            p.AddAfterSelf(copy);
            _selected = copy;
        }, replaced: true);
    }

    private void Remove_Click(object sender, RoutedEventArgs e) => Remove();

    private void Remove()
    {
        if (Piece is not { } p) return;
        Doc.Change(() =>
        {
            _selected = Doc.Root;
            p.Remove();
        }, replaced: true);
    }

    // ======================================================================== The document

    protected override void DocumentOpened()
    {
        _selected = Doc.Root;
        _field = null;
        Table.Tool = null;
    }

    protected override void ShowDocument(bool replaced)
    {
        if (_selected.Document != Doc.Root.Document) _selected = Doc.Find(EditDocument.PathOf(_selected)) ?? Doc.Root;
        if (_selected != Doc.Root && !DesignView.Pieces(Doc.Root).Contains(_selected)) _selected = Doc.Root;
        Check();
        ShowTable();
        if (replaced) ShowForm();
        UndoTile.IsEnabled = Doc.CanUndo;
    }

    /// <summary>Shows whether the battlefield can be played, or what is missing.</summary>
    private void Check()
    {
        var (text, brush) = ("The battlefield is ready to play on.", "MintBrush");
        try
        {
            _field = Battlefield.Read(Doc.Root, complete: false);
            Battlefield.Read(Doc.Root);
        }
        catch (XmlMistakeException ex)
        {
            var name = (string?)ex.Element.Attribute("name");
            text = $"{(ex.Element == Doc.Root || name is null ? "" : name + ": ")}{ex.Problem}\nIt cannot be played on until this is put right.";
            brush = "RoseBrush";
        }
        ChecksText.Text = text;
        ChecksHeader.Background = UnitRow.Theme(brush);
    }

    /// <summary>Shows the table, the game type and the list of pieces.</summary>
    private void ShowTable()
    {
        Table.Show(Doc, _field, Piece);
        var lines = new List<PieceLine> { new(Doc.Root, (string?)Doc.Root.Attribute("name") ?? "(no name)", "The map, deployment and scoring", UnitRow.Theme("AmberBrush")) };
        lines.AddRange(DesignView.Pieces(Doc.Root).Select(e => new PieceLine(e, NameOf(e), Where(e), UnitRow.Theme(e.Name.LocalName switch
        {
            "Objective" => "AmberBrush", "Zone" => (string?)e.Attribute("side") == "player" ? "CyanBrush" : "RoseBrush", _ => "TextBrush"
        }))));
        _syncing = true;
        TypeBox.SelectedItem = ((List<Option>)TypeBox.ItemsSource).First(o => o.Value == Victory.ToString());
        GoalText.Text = GameTypes.Goal(Victory);
        PieceList.ItemsSource = lines;
        PieceList.SelectedItem = lines.FirstOrDefault(l => l.Element == _selected);
        if (PieceList.SelectedItem is { } line) PieceList.ScrollIntoView(line);
        _syncing = false;
        CopyTile.IsEnabled = MirrorTile.IsEnabled = RemoveTile.IsEnabled = Piece is not null;
    }

    private static string NameOf(XElement e) => e.Name.LocalName == "Zone"
        ? (string?)e.Attribute("side") == "player" ? "Your zone" : "Computer's zone"
        : (string?)e.Attribute("name") ?? FileRow.Spaced(e.Name.LocalName);

    private static string Where(XElement e)
    {
        var at = ShapeEdit.Outline(e) is { } s ? Geo.Centroid(s) : default;
        return $"{FileRow.Spaced(e.Name.LocalName)} at {at.X:0.#}, {at.Y:0.#}";
    }

    private void Select(XElement e)
    {
        Doc.EndStep();
        _selected = e;
        ShowTable();
        ShowForm();
        FormScroll.ScrollToTop();
        ShowTool();
    }

    private void PieceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && PieceList.SelectedItem is PieceLine l) Select(l.Element);
    }

    // ======================================================================== The form

    private VictoryCondition Victory => Enum.TryParse<VictoryCondition>((string?)Section("Scenario").Attribute("victory"), true, out var v) ? v : default;

    /// <summary>Another game type brings its own points, and puts the objectives and zones it needs on the table.</summary>
    private void Type_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || TypeBox.SelectedItem is not Option { Value: { } name } || Enum.Parse<VictoryCondition>(name) is var v && v == Victory) return;
        Doc.EndStep();
        try { Doc.Change(() => { _selected = Doc.Root; GameTypes.Set(Doc.Root, v); }, replaced: true); }
        catch (XmlMistakeException ex) { Doc.Undo(); Say($"The objectives could not be placed: {ex.Problem}"); return; }
        Say($"{GameTypes.Name(v)} is set up.{(Section("Objectives").HasElements ? " Drag the objectives to where you want them." : "")} Undo brings back what was there.");
    }

    private void Add(params UIElement[] parts)
    {
        foreach (var p in parts) FormPanel.Children.Add(p);
    }

    private void ShowForm()
    {
        FormPanel.Children.Clear();
        if (Piece is { } p) PieceForm(p); else TableForm(Doc.Root);
        ShowTool();
    }

    private void TableForm(XElement root)
    {
        FormHeader.Content = "MAP, DEPLOYMENT AND SCORING";
        XElement description = Section("Description"), zones = Section("Deployment"), s = Section("Scenario");
        var text = Form.Text(description.Value.Trim(), v => Doc.Change(() => description.Value = v, (description, "text")), Doc, "What the player should know");
        (text.AcceptsReturn, text.TextWrapping, text.Height) = (true, TextWrapping.Wrap, 64);
        Add(Form.Field("Name", Form.Text(Doc, root, "name")), Form.Field("Description", text),
            Form.Field("Map", Form.Choice(Doc, root, "map", MapPainter.Maps.Select(m => new Option(m, m == MapPainter.Plain ? "Plain (no picture)" : m)), "Grassland",
                "The picture of the ground, from Data\\Maps. It changes how the table looks, not the rules")),
            Form.Row((Form.Field("Table width", Form.Text(Doc, root, "width", "72", "24 to 144 inches")), 1), (Form.Field("Table depth", Form.Text(Doc, root, "height", "48", "24 to 96 inches")), 1)));

        var kind = (string?)zones.Attribute("zones") ?? "LongEdges";
        Option[] kinds = [new("LongEdges", "Along the long edges"), new("Quarters", "Opposite quarters"), new("Centre", "Defender in the middle"), new("Custom", "Drawn on the table")];
        Add(Form.Header("DEPLOYMENT", "CyanBrush"),
            Form.Field("Deployment zones", Form.Choice(Doc, zones, "zones", kinds, "LongEdges", set: v => Doc.Change(() =>
            {
                if (v == "Custom") UseCustomZones(); else zones.SetAttributeValue("zones", v);
            }, replaced: true))));
        if (kind == "LongEdges") Add(Form.Field("Zone depth", Form.Text(Doc, zones, "depth", "12", "Inches from the table edge")));
        Option[] entry = [new("PreparedPositions", "Set up on the table"), new("MeetingEngagement", "March on in turn 1"), new("FogOfWar", "At least half in reserve")];
        Add(Form.Field("How units arrive", Form.Choice(Doc, s, "deployment", entry, "PreparedPositions")));

        var v = Victory;
        Add(Form.Header("SCORING", "MintBrush"),
            Form.Field("Counted in", Form.Choice(Doc, s, "scoring", [new("victoryPoints", "Victory points"), new("attrition", "Points value (attrition)")],
                "victoryPoints", set: x => Doc.Change(() => s.SetAttributeValue("scoring", x), replaced: true))),
            Form.Hint(_field?.Scenario.Attrition == true ? "Units score the points they cost, objectives share out the size of the game, and each point needed to win is a tenth of it."
                : v == VictoryCondition.KillPoints ? "Every enemy unit destroyed is one point, whatever it cost."
                : "Kill points are always counted too, beside the victory points, but do not decide this game."));
        if (GameTypes.HasAttacker(v)) Add(Form.Field("Who attacks", Form.Choice(Doc, s, "attacker", [new("player", "You"), new("computer", "The computer")], "player")));
        var now = _field?.Scenario;
        (FrameworkElement, double) N(string label, string name, string? usual, string tip) => (Form.Field(label, Form.Text(Doc, s, name, usual, tip)), 1);
        // The usual points of each victory type show as faint text while the field is empty
        string? Usual(string name, int? value) => s.Attribute(name) is null ? value?.ToString() : "usual";
        Add(Form.Row(N("Turns", "turns", "6", "1 to 20"), N("Extra turn on", "extraTurnOn", "4", "D6 score for one more turn; 7 for never"),
                N("Win by", "winMargin", Usual("winMargin", now?.WinMargin), "Points needed over the opponent to win rather than draw")),
            Form.Row(N("Per kill", "pointsPerUnitDestroyed", Usual("pointsPerUnitDestroyed", now?.PointsPerUnitDestroyed), "Points for each enemy unit destroyed"),
                N("Per objective", "pointsPerObjective", Usual("pointsPerObjective", now?.PointsPerObjective), "Points for each objective"),
                N("In their zone", "pointsPerUnitInEnemyZone", Usual("pointsPerUnitInEnemyZone", now?.PointsPerUnitInEnemyZone), "Points for each unit in the enemy's zone at the end"),
                N("Left the table", "pointsPerUnitExited", Usual("pointsPerUnitExited", now?.PointsPerUnitExited), "Points for each unit that left over the enemy's edge")),
            Form.Check("Preparatory bombardment", now?.Bombardment == true, on => Doc.Set(s, "bombardment", on ? "true" : "false"), "Shells may fall on the enemy before the first turn"));
        if (v == VictoryCondition.Demolition) Add(Form.Field("Demolition on", Form.Text(Doc, s, "demolitionOn", "4", "D6 score to blow up the objective")));
        if (v == VictoryCondition.KeyPositions)
            Add(Form.Check("Scatter 5 to 7 objectives at random", (string?)s.Attribute("randomObjectives") == "true",
                on => Doc.Set(s, "randomObjectives", on ? "true" : null), "Only when none are placed on the table"));
    }

    private void PieceForm(XElement e)
    {
        var kind = e.Name.LocalName;
        FormHeader.Content = kind == "Zone" ? "DEPLOYMENT ZONE" : kind == "Objective" ? "OBJECTIVE" : "TERRAIN";
        if (kind == "Zone") Add(Form.Field("Whose zone", Form.Choice(Doc, e, "side", [new("player", "Yours"), new("computer", "The computer's")])),
            Form.Hint("Units come on from where the zone touches a table edge."));
        else Add(Form.Field("Name", Form.Text(Doc, e, "name", FileRow.Spaced(kind))));
        if (kind == "Objective")
            Add(Form.Field("Whose base", Form.Choice(Doc, e, "owner", [new(null, "Nobody's"), new("player", "Yours"), new("computer", "The computer's")], tip: "Only for Demolition")),
                Form.Field("Kind", Form.Choice(Doc, e, "kind", Option.Of<ObjectiveKind>().Prepend(new(null, "Usual for the scenario")))));

        if (Enum.TryParse<TerrainType>(kind, true, out var type))
        {
            var d = Terrain.Defaults(type);
            var types = TerrainNames.Select(n => new Option(n, FileRow.Spaced(n))).ToList();
            Add(Form.Field("Type", Form.Choice(types, types.First(o => o.Value!.Equals(kind, StringComparison.OrdinalIgnoreCase)),
                v => Doc.Change(() => e.Name = v!, replaced: true))));
            IEnumerable<Option> With<T>(T usual) where T : struct, Enum => Option.Of<T>().Prepend(new(null, $"Usual ({FileRow.Spaced(usual.ToString()).ToLowerInvariant()})"));
            Add(Form.Field("Cover", Form.Choice(Doc, e, "cover", With(d.Cover))),
                Form.Field("Sight", Form.Choice(Doc, e, "sight", With(d.Sight), tip: "Dense can be seen into and out of, but not through")),
                Form.Field("Movement", Form.Choice(Doc, e, "ground", With(d.Ground))));
            if (type != TerrainType.AntiTankObstacle)
                Add(Form.Check("Stops tanks", (string?)e.Attribute("antiTank") == "true", on => Doc.Set(e, "antiTank", on ? "true" : null)));
        }

        Add(Form.Header("PLACE", "SandBrush"));
        (FrameworkElement, double) N(string label, string name, string? usual = null) => (Form.Field(label, Form.Text(Doc, e, name, usual)), 1);
        if (ShapeEdit.IsOutline(e)) Add(Form.Field("Corners", Form.Text(Doc, e, "points", tip: "x,y of every corner, in inches from the top left of the table")));
        else if (kind == "Objective") Add(Form.Row(N("From left", "x"), N("From top", "y")));
        else if (ShapeEdit.IsCircle(e)) Add(Form.Row(N("Centre X", "x"), N("Centre Y", "y"), N("Radius", "radius")));
        else Add(Form.Row(N("Left", "x"), N("Top", "y")), Form.Row(N("Width", "width"), N("Depth", "height"), N("Angle", "rotation", "0")));
    }
}
