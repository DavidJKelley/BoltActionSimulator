using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>A line in the army list or in the list of units to add.</summary>
public sealed record ArmyLine(XElement Element, string Name, string Detail, string Points, double Left, Brush Brush, BookEntry? Entry = null)
{
    /// <summary>How far the line is set in.</summary>
    public Thickness Indent => new(Left, 0, 0, 0);

    /// <summary>What a slot of the platoon selectors is called.</summary>
    public static string Slot(string slot) => slot switch
    {
        "CompanyCommander" => "Company commander", "Commander" => "Platoon commander", "Observer" => "Forward observer", "Squad" => "Infantry squad", "Engineer" => "Engineer squad",
        "MachineGun" => "Machine gun", "AntiTank" => "Anti-tank team", "Vehicle" => "Tank or gun carrier", "ArmouredCar" => "Armoured car", "Transport" => "Transport or tow", _ => slot
    };

    /// <summary>A unit in an army book, with its price at the quality most armies take.</summary>
    public static ArmyLine Book(BookEntry e)
    {
        string[] letters = ["Inexp", "Reg", "Vet"];
        return new(e.Source, e.Name, Slot(e.Slot) + " · " + string.Join(", ", e.Costs.Select((c, i) => c is null ? null : $"{letters[i]} {c}").OfType<string>()) +
            (e.Period is { } p ? $" · {p}" : ""), (e.Costs[(int)e.DefaultQuality] ?? 0).ToString(), 0, UnitRow.Theme("TextBrush"), e);
    }

    /// <summary>The line for a unit.</summary>
    public static ArmyLine Unit(XElement u, double left)
    {
        var men = u.Elements("Model").Sum(m => ArmyWindow.Number(m, "count", 1));
        var what = (string?)u.Attribute("type") == "Vehicle" ? $"damage value {(string?)u.Attribute("damageValue")}+" : men == 1 ? "1 man" : $"{men} men";
        return new(u, (string?)u.Attribute("name") ?? "(no name)", $"{(string?)u.Attribute("quality")}, {what}", ArmyWindow.Number(u, "points", 0).ToString(), left, UnitRow.Theme("TextBrush"));
    }
}

/// <summary>Designs an army: its platoons, units, men, weapons and rules, with the points and the list checks always in view.</summary>
public partial class ArmyWindow : EditorWindow
{
    private static readonly string[] PlatoonTypes = Selector.Types;
    /// <summary>Reads the army books ahead of time.</summary>
    public static void ReadBooks() => _ = AllBooks.Value;
    private static readonly Lazy<IReadOnlyList<Book>> AllBooks = new(() => BoltAction.Core.Book.LoadAll(Path.Combine(App.DataFolder, "Books")));

    private XElement _selected = null!;
    private Army? _army;
    private TextBlock? _summary;
    private bool _syncing;

    protected override string Kind => "army";
    protected override string Folder => Path.Combine(App.DataFolder, "Armies");
    protected override string RootName => "Army";
    protected override EditDocument NewDocument() => new("""<Army name="New army" pointsLimit="1250"><Platoon type="Rifle" name="Rifle Platoon"/></Army>""");
    protected override void Say(string text) => StatusText.Text = text;

    /// <summary>Opens the army builder with a file, or with a new army.</summary>
    public ArmyWindow(string? path)
    {
        InitializeComponent();
        FillSources();
        Begin(path);
    }

    /// <summary>A whole number from an attribute, or the fallback when it is none.</summary>
    internal static int Number(XElement e, string name, int fallback) => int.TryParse((string?)e.Attribute(name), out var n) ? n : fallback;

    /// <summary>The army books, read once.</summary>
    internal static IReadOnlyList<Book> Books => AllBooks.Value;
    /// <summary>The army book this army is built from.</summary>
    private Book? OwnBook => Books.FirstOrDefault(b => b.Nation == (string?)Doc.Root.Attribute("book"));

    private IEnumerable<XElement> Platoons => Doc.Root.Elements("Platoon");
    private IEnumerable<XElement> Units => Platoons.Elements("Unit");

    // ======================================================================== The document

    protected override void DocumentOpened()
    {
        _selected = Doc.Root;
        ShowOwnBook();
    }

    protected override void ShowDocument(bool replaced)
    {
        // After an undo the elements are new ones: find the one in the same place
        if (_selected.Document != Doc.Root.Document) _selected = Doc.Find(EditDocument.PathOf(_selected)) ?? Doc.Root;
        ShowList();
        ShowChecks();
        if (replaced) ShowForm();
        ShowSummary();
        UndoTile.IsEnabled = Doc.CanUndo;
    }

    /// <summary>The platoons and units at the left, with their points.</summary>
    private void ShowList()
    {
        var lines = new List<ArmyLine>
        {
            new(Doc.Root, (string?)Doc.Root.Attribute("name") ?? "(no name)", "Army name, limits, national rules and own weapons", "", 0, UnitRow.Theme("AmberBrush"))
        };
        foreach (var p in Platoons)
        {
            var units = p.Elements("Unit").ToList();
            lines.Add(new(p, (string?)p.Attribute("name") ?? "Platoon", $"{(string?)p.Attribute("type") ?? "Rifle"} platoon, {units.Count} unit(s)",
                units.Sum(u => Number(u, "points", 0)).ToString(), 0, UnitRow.Theme("CyanBrush")));
            lines.AddRange(units.Select(u => ArmyLine.Unit(u, 16)));
        }
        _syncing = true;
        ArmyList.ItemsSource = lines;
        ArmyList.SelectedItem = lines.FirstOrDefault(l => l.Element == _selected);
        if (ArmyList.SelectedItem is { } line) ArmyList.ScrollIntoView(line);
        _syncing = false;
        CopyButton.IsEnabled = _selected.Name.LocalName is "Unit" or "Platoon";
        UpButton.IsEnabled = DownButton.IsEnabled = RemoveButton.IsEnabled = _selected != Doc.Root;
    }

    private void ShowChecks()
    {
        int points = Units.Sum(u => Number(u, "points", 0)), dice = Units.Count();
        Meter(PointsText, PointsBar, points, Number(Doc.Root, "pointsLimit", 0), "AmberBrush");
        Meter(DiceText, DiceBar, dice, Number(Doc.Root, "orderDiceLimit", 0), "MintBrush");

        foreach (var (box, name) in new[] { (PointsLimit, "pointsLimit"), (DiceLimit, "orderDiceLimit") })
            if (box.Text != ((string?)Doc.Root.Attribute(name) ?? "")) box.Text = (string?)Doc.Root.Attribute(name) ?? "";

        List<string> lines;
        string brush;
        try
        {
            _army = ArmyFile.Read(Doc.Root);
            List<string> warnings = [.. _army.Warnings, .. Book.Check(Books, Doc.Root)];
            lines = warnings.Count == 0 ? ["The list is ready to play."] : [.. warnings.Select(w => "⚠ " + w), "It can be played as it is."];
            brush = warnings.Count == 0 ? "MintBrush" : "AmberBrush";
        }
        catch (XmlMistakeException ex)
        {
            _army = null;
            var unit = ex.Element.AncestorsAndSelf("Unit").FirstOrDefault();
            lines = Units.Any() ? [(unit is null ? "" : (string?)unit.Attribute("name") + ": ") + ex.Problem, "The army cannot be played until this is put right."]
                : ["Add units from the list above: a platoon commander and at least two infantry squads to begin with."];
            brush = Units.Any() ? "RoseBrush" : "AmberBrush";
        }
        ChecksText.Text = string.Join("\n", lines);
        ChecksHeader.Background = UnitRow.Theme(brush);

        static void Meter(TextBlock text, ProgressBar bar, int value, int limit, string brush)
        {
            text.Text = $"{value} of";
            bar.Value = limit > 0 ? Math.Min(1, value / (double)limit) : 0;
            bar.Foreground = UnitRow.Theme(limit > 0 && value > limit ? "RoseBrush" : brush);
        }
    }

    private void Limit_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { IsKeyboardFocusWithin: true } box) Doc.Set(Doc.Root, box == PointsLimit ? "pointsLimit" : "orderDiceLimit", box.Text);
    }

    private void Limit_Typing(object sender, TextCompositionEventArgs e) => e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void Limit_Done(object sender, KeyboardFocusChangedEventArgs e) => Doc.EndStep();

    private void Select(XElement e)
    {
        Doc.EndStep();
        _selected = e;
        ShowList();
        ShowForm();
        FormScroll.ScrollToTop();
        ShowSummary();
    }

    private void ArmyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && ArmyList.SelectedItem is ArmyLine l) Select(l.Element);
    }

    // ======================================================================== The form

    private void ShowForm()
    {
        FormPanel.Children.Clear();
        _summary = null;
        switch (_selected.Name.LocalName)
        {
            case "Unit": UnitForm(_selected); break;
            case "Platoon": PlatoonForm(_selected); break;
            default: ArmyForm(Doc.Root); break;
        }
    }

    private void Add(params UIElement[] parts)
    {
        foreach (var p in parts) FormPanel.Children.Add(p);
    }

    private void ArmyForm(XElement e)
    {
        FormHeader.Content = "ARMY";
        var lists = Books.SelectMany(b => b.Forces.Select(f => new Option($"{b.Nation}/{f.Name}", b.Forces.Count == 1 ? b.Title : $"{b.Title}: {f.Name}"))).ToList();
        var chosen = lists.FirstOrDefault(o => o.Value == $"{(string?)e.Attribute("book")}/{(string?)e.Attribute("force")}") ?? new(null, "Choose an army book…");
        if (chosen.Value is null) lists.Insert(0, chosen);
        Add(Form.Row((Form.Field("Name", Form.Text(Doc, e, "name")), 1), (Form.Field("Army book", Form.Choice(lists, chosen, ChooseForce, "Sets the national rules and the units you can add")), 1)),
            Form.Header("NATIONAL RULES", "VioletBrush"), NationalRules(e),
            Form.Header("OWN WEAPONS", "SandBrush"),
            Form.Hint("For a weapon that differs from the weapons chart. Empty fields take the value of the weapon it is based on."));

        var weapons = e.Element("Weapons")?.Elements("Weapon").ToList() ?? [];
        if (weapons.Count > 0) Add(Columns(("Name", 2), ("Based on", 2), ("Range", 58), ("Shots", 58), ("Pen", 58), ("HE", 58), ("", 34)));
        foreach (var w in weapons)
        {
            var basis = WeaponChart.Find((string?)w.Attribute("basedOn") ?? "");
            Add(Form.Row((Form.Text(Doc, w, "name", (string?)w.Attribute("id")), 2),
                (Form.Choice(Doc, w, "basedOn", WeaponChart.All.Select(x => new Option(x.Id, x.Name)), set: v => Doc.Change(() => w.SetAttributeValue("basedOn", v), replaced: true)), 2),
                (Form.Text(Doc, w, "range", basis?.Range.ToString("0"), "Range in inches"), 58), (Form.Text(Doc, w, "shots", basis?.Shots.ToString()), 58),
                (Form.Text(Doc, w, "pen", basis?.Pen.ToString(), "Penetration"), 58), (Form.Text(Doc, w, "he", basis?.He.ToString(), "Size of the HE template, 0 to 4 inches"), 58),
                (Form.Remove("Remove this weapon", () => RemoveWeapon(w)), 34)));
        }
        Add(Form.Button("Add a weapon", () => Doc.Change(() =>
        {
            if (e.Element("Weapons") is not { } list) e.Add(list = new XElement("Weapons"));
            var id = Templates.Unique("Own1", list.Elements().Select(x => (string?)x.Attribute("id"))).Replace(" ", "");
            list.Add(new XElement("Weapon", new XAttribute("id", id), new XAttribute("basedOn", "MediumAntiTankGun"), new XAttribute("name", "Own weapon")));
        }, replaced: true)));
    }

    /// <summary>The army's own rules and what they do; every other nation's are a click away.</summary>
    private StackPanel NationalRules(XElement e)
    {
        var own = ((string?)e.Attribute("rules") ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var panel = new StackPanel();
        foreach (var r in own) panel.Children.Add(new TextBlock { Text = $"{RuleText.NameOf(r)}: {RuleList.Describe(r)}", Style = (Style)FindResource("Body"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 2) });
        if (own.Length == 0) panel.Children.Add(Form.Hint("None. Choose an army book above, or tick the rules yourself."));
        panel.Children.Add(new Expander { Header = "Change the rules by hand", Margin = new(0, 6, 0, 0), Foreground = UnitRow.Theme("DimBrush"), Content = Form.Rules(Doc, e, RuleList.Army) });
        return panel;
    }

    /// <summary>Takes another army list of a nation, and keeps the units.</summary>
    private void ChooseForce(string? key)
    {
        if (key?.Split('/', 2) is not [var nation, var name] || Books.FirstOrDefault(b => b.Nation == nation) is not { } book || book.Forces.FirstOrDefault(f => f.Name == name) is not { } force) return;
        Doc.Change(() =>
        {
            var e = Doc.Root;
            e.SetAttributeValue("nation", book.Title);
            e.SetAttributeValue("book", nation);
            e.SetAttributeValue("force", name);
            e.SetAttributeValue("rules", string.Join(", ", force.Rules));
        }, replaced: true);
        ShowOwnBook();
    }

    /// <summary>Removes one of the army's own weapons; whoever carried it gets the one it was based on.</summary>
    private void RemoveWeapon(XElement w) => Doc.Change(() =>
    {
        string? id = (string?)w.Attribute("id"), basis = (string?)w.Attribute("basedOn") ?? "Rifle";
        foreach (var a in Units.Elements().Attributes().Where(a => a.Name.LocalName is "weapon" or "extra" or "type" &&
                     string.Equals(a.Value, id, StringComparison.OrdinalIgnoreCase)).ToList()) a.Value = basis;
        w.Remove();
    }, replaced: true);

    /// <summary>The fields of a platoon.</summary>
    private void PlatoonForm(XElement e)
    {
        FormHeader.Content = "PLATOON";
        Add(Form.Row((Form.Field("Name", Form.Text(Doc, e, "name")), 2),
                (Form.Field("Type", Form.Choice(Doc, e, "type", PlatoonTypes.Select(t => new Option(t, t)), "Rifle")), 1)),
            Form.Hint("Every army needs a Rifle Platoon. Of every other type it can have as many as it has Rifle Platoons."), Form.Header("WHAT IT IS MADE OF", "MintBrush"));
        if (Selector.Of((string?)e.Attribute("type") ?? "Rifle") is not { } lines) return;
        var name = (string?)e.Attribute("name");
        var slots = _army?.Units.Where(u => u.Platoon == name && u.SpotterFor is null).Select(Selector.SlotOf).ToList() ?? [];
        foreach (var l in lines)
        {
            var n = slots.Count(x => l.Slots.Contains(x));
            Add(Form.Row((new TextBlock { Text = char.ToUpper(l.Name[0]) + l.Name[1..], Style = (Style)FindResource("Body") }, 2),
                (new TextBlock { Text = l.Min == l.Max ? $"{l.Min}" : l.Min == 0 ? $"up to {l.Max}" : $"{l.Min} to {l.Max}", Style = (Style)FindResource("Body"), Foreground = UnitRow.Theme("DimBrush") }, 1),
                (new TextBlock { Text = $"{n} chosen", Style = (Style)FindResource("Body"), Foreground = UnitRow.Theme(n < l.Min || n > l.Max ? "RoseBrush" : n > 0 ? "MintBrush" : "DimBrush") }, 1)));
        }
        Add(Form.Hint("Each unit can have a transport or a tow as well. A company commander can go in any platoon."));
    }

    private static Grid Columns(params (string Text, double Width)[] columns) =>
        Form.Row(columns.Select(c => ((FrameworkElement)Form.Label(c.Text), c.Width)).ToArray());

    /// <summary>The weapons a man or a mount can have: the army's own first, then the weapons chart.</summary>
    private IEnumerable<Option> Weapons(string? none)
    {
        if (none is not null) yield return new(none == "None" ? "None" : null, none);
        foreach (var w in Doc.Root.Elements("Weapons").Elements("Weapon"))
            yield return new((string?)w.Attribute("id"), (string?)w.Attribute("name") ?? (string?)w.Attribute("id") ?? "?");
        foreach (var w in WeaponChart.All) yield return new(w.Id, w.Name);
    }

    /// <summary>The fields of a unit.</summary>
    private void UnitForm(XElement e)
    {
        var type = Enum.TryParse<UnitType>((string?)e.Attribute("type"), true, out var t) ? t : UnitType.Infantry;
        if (Book.Find(Books, (string?)e.Attribute("entry")) is { } entry)
        {
            BookForm(e, entry, type);
            return;
        }
        FormHeader.Content = type == UnitType.Artillery ? "ARTILLERY UNIT" : $"{type.ToString().ToUpperInvariant()} UNIT";
        Add(Form.Row((Form.Field("Name", Form.Text(Doc, e, "name")), 2),
            (Form.Field("Quality", Form.Choice(Doc, e, "quality", Option.Of<Quality>())), 1),
            (Form.Field("Points", Form.Text(Doc, e, "points", "0", "The cost with all options, from your Army Book")), 90)));

        if (type == UnitType.Vehicle) VehicleFields(e);
        else MenFields(e, type);

        string[] Has() => ((string?)e.Attribute("rules") ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var pick = new Option(null, "Add another rule…");
        Add(Form.Header("SPECIAL RULES", "VioletBrush"), Form.Rules(Doc, e, RuleList.For(type).Union(Has(), StringComparer.OrdinalIgnoreCase)),
            Form.Choice([pick, .. RuleList.Units.Select(r => new Option(r, RuleText.NameOf(r)))], pick, r => { if (r is not null) Doc.Change(() => e.SetAttributeValue("rules", string.Join(", ", Has().Append(r).Distinct())), replaced: true); }));
        ShowInGame();
    }

    private void ShowInGame() => Add(Form.Header("IN THE GAME", "MintBrush"), _summary = new TextBlock { Style = (Style)FindResource("Body"), FontSize = 12, TextWrapping = TextWrapping.Wrap });

    /// <summary>A unit from an army book: its quality and its options, with the points worked out.</summary>
    private void BookForm(XElement e, BookEntry entry, UnitType type)
    {
        var quality = Enum.TryParse<Quality>((string?)e.Attribute("quality"), true, out var found) ? found : entry.DefaultQuality;
        var chosen = BookEntry.ReadChoices((string?)e.Attribute("options"));
        FormHeader.Content = ArmyLine.Slot(entry.Slot).ToUpperInvariant();
        var points = new TextBlock { Text = (string?)e.Attribute("points"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = UnitRow.Theme("SandBrush"), Margin = new(4, 2, 0, 0) };
        var qualities = Enum.GetValues<Quality>().Where(q => entry.Costs[(int)q] is not null).Select(q => new Option(q.ToString(), $"{q} ({entry.Costs[(int)q]})")).ToList();
        Add(Form.Row((Form.Field("Name", Form.Text(Doc, e, "name")), 2),
                (Form.Field("Quality", Form.Choice(qualities, qualities.FirstOrDefault(o => o.Value == quality.ToString()) ?? qualities[0], v => Rebuild(e, entry, Enum.Parse<Quality>(v!), chosen))), 1),
                (Form.Field("Points", points), 90)),
            Form.Hint($"{entry.Name}, from the army book of {Books.First(b => b.Nation == entry.Book).Title}." + (entry.Forces.Length > 0 ? $" Only for: {string.Join(", ", entry.Forces)}." : "") +
                (entry.Period is { } p ? $" Period: {string.Join(", ", p.Split('/').Select(x => x switch { "E" => "early war", "M" => "mid war", "L" => "late war", _ => x }))}." : "")));
        if (type != UnitType.Vehicle) StartsIn(e);

        if (entry.Options.Count > 0) Add(Form.Header("OPTIONS", "CyanBrush"));
        foreach (var o in entry.Options)
        {
            if (!o.For[(int)quality] && !chosen.ContainsKey(o.Id)) continue;
            var cost = o.Costs[(int)quality];
            var price = (cost == 0 ? "free" : $"{cost:+0;-0}") + (o.PerModel ? " a man" : o.Max is 1 ? "" : " each");
            void Take(int n)
            {
                var next = new Dictionary<string, int>(chosen);
                if (n > 0) next[o.Id] = n; else next.Remove(o.Id);
                // One of a group takes the place of another
                if (n > 0 && o.Group is not null) foreach (var other in entry.Options.Where(x => x != o && x.Group == o.Group)) next.Remove(other.Id);
                Rebuild(e, entry, quality, next);
            }
            FrameworkElement input;
            var now = chosen.GetValueOrDefault(o.Id);
            if (o.Max == 1) input = Form.Check("", now > 0, on => Take(on ? 1 : 0));
            else
            {
                var most = o.Max ?? e.Elements("Model").Sum(m => Number(m, "count", 1));
                var counts = Enumerable.Range(0, Math.Max(most, now) + 1).Select(i => new Option(i.ToString(), i.ToString())).ToList();
                input = Form.Choice(counts, counts[now], v => Take(int.Parse(v!)));
            }
            input.VerticalAlignment = VerticalAlignment.Center;
            var ready = o.Needs.Length == 0 || now > 0 || entry.Options.Any(x => chosen.ContainsKey(x.Id) && (o.Needs.Contains(x.Text, StringComparer.OrdinalIgnoreCase) || o.Needs.Contains(x.Id)));
            input.IsEnabled = ready;
            var text = new TextBlock { Text = o.Text + (ready ? "" : $" (needs {string.Join(" or ", o.Needs)})"), Style = (Style)FindResource("Body"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Opacity = ready ? 1 : 0.5 };
            var rules = o.Effects.Where(x => x.Name.LocalName == "Rule").SelectMany(x => ((string?)x.Attribute("add") ?? "").Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)).ToList();
            if (rules.Count > 0) text.ToolTip = string.Join("\n", rules.Select(r => $"{RuleText.NameOf(r)}: {RuleList.Describe(r)}"));
            Add(Form.Row((input, 58), (text, 4), (new TextBlock { Text = price, Style = (Style)FindResource("Body"), Foreground = UnitRow.Theme("SandBrush"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }, 90)));
        }
        var problems = new List<string>();
        entry.Build("x", quality, chosen, problems);
        if (problems.Count > 0) Add(new TextBlock { Text = string.Join("\n", problems), Foreground = UnitRow.Theme("RoseBrush"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) });
        foreach (var n in entry.Notes) Add(Form.Hint(n));
        var shop = new TextBlock { Style = (Style)FindResource("Body"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 8) };
        UnitLinks.Show(shop, entry.Key);
        Add(shop);
        ShowInGame();
        _summary!.Margin = new(0, 0, 0, 14);
        Add(Form.Button("Change it by hand", () => Doc.Change(() => { e.SetAttributeValue("entry", null); e.SetAttributeValue("options", null); }, replaced: true),
            "Cuts it loose from the army book, so that you can change its men, weapons, rules and points freely"));
    }

    /// <summary>Works a book unit out again with another quality or other options; its name and its transport stay.</summary>
    private void Rebuild(XElement e, BookEntry entry, Quality quality, Dictionary<string, int> chosen) => Doc.Change(() =>
    {
        var fresh = entry.Build((string?)e.Attribute("id") ?? "unit", quality, chosen);
        fresh.SetAttributeValue("name", (string?)e.Attribute("name"));
        fresh.SetAttributeValue("startsIn", (string?)e.Attribute("startsIn"));
        e.ReplaceAttributes(fresh.Attributes());
        e.ReplaceNodes(fresh.Elements());
    }, replaced: true);

    private void StartsIn(XElement e)
    {
        var carriers = Units.Where(u => u != e && u.Attribute("id") is not null && (Number(u, "transport", 0) > 0 || !string.IsNullOrEmpty((string?)u.Attribute("tow"))))
            .Select(u => new Option((string?)u.Attribute("id"), (string?)u.Attribute("name") ?? "?"));
        Add(Form.Field("Starts the game in", Form.Choice(Doc, e, "startsIn", carriers.Prepend(new(null, "No transport")))));
    }

    private void MenFields(XElement e, UnitType type)
    {
        if (type == UnitType.Artillery)
        {
            Add(Form.Header("GUN", "RoseBrush"));
            foreach (var g in e.Elements("Weapon").Take(1)) Add(Form.Choice(Doc, g, "type", Weapons(null)));
        }
        StartsIn(e);
        Add(Form.Check("Has a spotter", (string?)e.Attribute("spotter") == "true", on => Doc.Set(e, "spotter", on ? "true" : null), "A man on his own who sees for a mortar or howitzer"));

        Add(Form.Header("MEN", "CyanBrush"));
        Add(Columns(("Men", 52), ("Name", 1.2), ("Weapon", 1.5), ("One-shot extra", 1.2), ("Leader", 56), ("", 34)));
        foreach (var m in e.Elements("Model").ToList())
        {
            var leader = Form.Check("", (string?)m.Attribute("leader") is { } l && bool.TryParse(l, out var on) && on,
                v => Doc.Set(m, "leader", v ? "true" : null), "The NCO or officer: his loss costs the unit 1 morale");
            leader.Margin = new(12, 0, 0, 0);
            leader.VerticalAlignment = VerticalAlignment.Center;
            Add(Form.Row((Form.Text(Doc, m, "count", "1"), 52), (Form.Text(Doc, m, "name", "Soldier"), 1.2),
                (Form.Choice(Doc, m, "weapon", Weapons("None"), "Rifle"), 1.5),
                (Form.Choice(Doc, m, "extra", Weapons("No extra").Where(o => o.Value is null || IsOneShot(o.Value))), 1.2),
                (leader, 56), (Form.Remove("Remove these men", () => Doc.Change(m.Remove, replaced: true)), 34)));
        }
        Add(Form.Button("Add men", () => Doc.Change(() =>
        {
            var man = new XElement("Model", new XAttribute("name", "Soldier"), new XAttribute("weapon", type == UnitType.Artillery ? "None" : "Rifle"), new XAttribute("count", 1));
            if (e.Elements("Model").LastOrDefault() is { } last) last.AddAfterSelf(man); else e.AddFirst(man);
        }, replaced: true)));
    }

    private bool IsOneShot(string id) => (WeaponChart.Find(id) ??
        WeaponChart.Find((string?)Doc.Root.Elements("Weapons").Elements("Weapon").FirstOrDefault(w => (string?)w.Attribute("id") == id)?.Attribute("basedOn") ?? ""))?.OneShot == true;

    /// <summary>The fields that only vehicles have.</summary>
    private void VehicleFields(XElement e)
    {
        Option[] armour = [new("6", "6+ soft-skin"), new("7", "7+ armoured car or carrier"), new("8", "8+ light tank"), new("9", "9+ medium tank"), new("10", "10+ heavy tank"), new("11", "11+ super-heavy tank"), new("3", "3+ skiff or cart"), new("4", "4+"), new("5", "5+"), new("12", "12+")];
        Add(Form.Row((Form.Field("Damage value", Form.Choice(Doc, e, "damageValue", armour)), 1.4),
                (Form.Field("Drive", Form.Choice(Doc, e, "drive", Option.Of<Drive>())), 1)),
            Form.Row((Form.Field("Length (inches)", Form.Text(Doc, e, "length", "5")), 1), (Form.Field("Width (inches)", Form.Text(Doc, e, "width", "2.5")), 1),
                (Form.Field("Carries men", Form.Text(Doc, e, "transport", "0")), 1)),
            Form.Header("WEAPONS", "RoseBrush"));
        var guns = e.Elements("Weapon").ToList();
        if (guns.Count > 0) Add(Columns(("Weapon", 2), ("Mount", 1), ("Number", 64), ("", 34)));
        foreach (var g in guns)
            Add(Form.Row((Form.Choice(Doc, g, "type", Weapons(null)), 2), (Form.Choice(Doc, g, "mount", Option.Of<Mount>(), "Turret"), 1),
                (Form.Text(Doc, g, "count", "1"), 64), (Form.Remove("Remove this weapon", () => Doc.Change(g.Remove, replaced: true)), 34)));
        Add(Form.Button("Add a weapon", () => Doc.Change(() => e.Add(new XElement("Weapon", new XAttribute("type", "MMG"), new XAttribute("mount", "Hull"))), replaced: true)));
    }

    /// <summary>How the game reads the selected unit.</summary>
    private void ShowSummary()
    {
        if (_summary is null) return;
        var unit = _army?.Units.Where(u => !u.Id.EndsWith(" spotter")).ElementAtOrDefault(Units.ToList().IndexOf(_selected));
        if (unit is null) { _summary.Text = "See the checks on the right."; return; }
        var lines = new List<string> { $"Morale {unit.BaseMorale}, " + (unit.IsVehicle ? $"damaged on {unit.DamageValue}+" : $"{unit.Strength} men, casualties on {unit.WoundOn}+") };
        if (unit.IsVehicle && unit.TransportCapacity > 0) lines.Add($"Carries {unit.TransportCapacity} men");
        lines.AddRange(unit.Weapons.Concat(unit.Figures.Where(f => f.Extra is not null).Select(f => f.Extra!)).GroupBy(w => w.Id).Select(g => $"{g.Count()} x {Form.Stats(g.First())}"));
        lines.AddRange(unit.SpecialRules.Select(r => $"{RuleText.NameOf(r)}: {RuleList.Describe(r)}"));
        _summary.Text = string.Join("\n", lines);
    }

    // ======================================================================== Changing the list

    private void AddPlatoon_Click(object sender, RoutedEventArgs e)
    {
        var platoon = new XElement("Platoon", new XAttribute("type", "Rifle"),
            new XAttribute("name", Templates.Unique("Rifle Platoon", Platoons.Select(p => (string?)p.Attribute("name")))));
        Doc.Change(() =>
        {
            if (Platoons.LastOrDefault() is { } last) last.AddAfterSelf(platoon); else Doc.Root.AddFirst(platoon);
            _selected = platoon;
        }, replaced: true);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_selected.Name.LocalName == "Platoon") Doc.Change(() => _selected = Templates.CopyPlatoon(_selected), replaced: true);
        else AddUnit(_selected);
    }

    private void AddUnit(XElement source) => Doc.Change(() =>
    {
        var platoon = _selected.AncestorsAndSelf("Platoon").FirstOrDefault() ?? Platoons.LastOrDefault();
        if (platoon is null) Doc.Root.AddFirst(platoon = new XElement("Platoon", new XAttribute("type", "Rifle"), new XAttribute("name", "Rifle Platoon")));
        _selected = Templates.AddUnit(platoon, source, _selected.Name.LocalName == "Unit" ? _selected : null);
    }, replaced: true);

    private void Up_Click(object sender, RoutedEventArgs e) => Shift(-1);
    private void Down_Click(object sender, RoutedEventArgs e) => Shift(1);

    /// <summary>Moves the selected platoon or unit up or down.</summary>
    private void Shift(int by)
    {
        var e = _selected;
        XElement? Next(XElement x, string name) => by < 0 ? x.ElementsBeforeSelf(name).LastOrDefault() : x.ElementsAfterSelf(name).FirstOrDefault();
        var beside = Next(e, e.Name.LocalName);
        var platoon = beside is null && e.Name.LocalName == "Unit" ? Next(e.Parent!, "Platoon") : null;
        if (beside is null && platoon is null) return;
        Doc.Change(() =>
        {
            e.Remove();
            if (beside is not null) { if (by < 0) beside.AddBeforeSelf(e); else beside.AddAfterSelf(e); }
            else if (by < 0) platoon!.Add(e);
            else platoon!.AddFirst(e);
        }, replaced: true);
    }

    /// <summary>Removes what is selected.</summary>
    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var gone = _selected;
        if (gone == Doc.Root) return;
        Doc.Change(() =>
        {
            _selected = gone.ElementsAfterSelf(gone.Name).FirstOrDefault() ?? gone.ElementsBeforeSelf(gone.Name).LastOrDefault() ?? gone.Parent!;
            // Units that started in it go on foot
            var ids = gone.DescendantsAndSelf("Unit").Select(u => (string?)u.Attribute("id")).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            gone.Remove();
            foreach (var u in Units.Where(u => (string?)u.Attribute("startsIn") is { } id && ids.Contains(id)).ToList()) u.SetAttributeValue("startsIn", null);
        }, replaced: true);
    }

    // ======================================================================== Units to add

    private const string Common = "common";

    private void FillSources()
    {
        var sources = Books.Select(b => new Option("book:" + b.Nation, b.Title)).Append(new(Common, "Blank units to fill in")).ToList();
        if (Directory.Exists(Folder)) sources.AddRange(Directory.GetFiles(Folder, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, true))
            .Where(r => r.Ok).Select(r => new Option(r.FilePath, "My army: " + r.Name)));
        SlotBox.ItemsSource = Books.SelectMany(b => b.Entries).Select(e => e.Slot).Distinct().OrderBy(Rank).Select(s => new Option(s, ArmyLine.Slot(s))).Prepend(new(null, "All kinds")).ToList();
        SlotBox.SelectedIndex = 0;
        SourceBox.ItemsSource = sources;
        SourceBox.SelectedIndex = 0;
    }

    private static int Rank(string slot) => Array.IndexOf(["CompanyCommander", "Commander", "Squad", "Engineer", "Medic", "Observer", "MachineGun", "Mortar", "Sniper", "AntiTank", "Flamethrower", "Support", "Artillery", "Vehicle", "ArmouredCar", "Transport", "Ambulance"], slot);

    /// <summary>Offers the units of the army's own book.</summary>
    private void ShowOwnBook()
    {
        if (OwnBook is { } b) SourceBox.SelectedItem = SourceBox.Items.OfType<Option>().FirstOrDefault(o => o.Value == "book:" + b.Nation) ?? SourceBox.SelectedItem;
        ShowSources();
    }

    private void Source_Changed(object sender, SelectionChangedEventArgs e) => ShowSources();
    private void Slot_Changed(object sender, SelectionChangedEventArgs e) => ShowSources();
    private void Find_Changed(object sender, TextChangedEventArgs e) => ShowSources();

    /// <summary>The places a new unit can come from: the army book and the other army files.</summary>
    private void ShowSources()
    {
        if (SourceBox.SelectedItem is not Option { Value: { } from } || Doc is null) return;
        try
        {
            var slot = (SlotBox.SelectedItem as Option)?.Value;
            IEnumerable<ArmyLine> lines;
            if (from.StartsWith("book:"))
            {
                var book = Books.First(b => b.Nation == from[5..]);
                var force = book == OwnBook ? (string?)Doc.Root.Attribute("force") : null;
                lines = book.For(force).Where(e => slot is null || e.Slot == slot).OrderBy(e => Rank(e.Slot)).Select(ArmyLine.Book);
            }
            else lines = (from == Common ? Templates.Units : EditDocument.Load(from, RootName).Root.Elements("Platoon").Elements("Unit")).Where(u => slot is null || (string?)u.Attribute("slot") == slot).Select(u => ArmyLine.Unit(u, 0));
            var words = FindBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            SourceList.ItemsSource = lines.Where(l => words.All(w => l.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { Say(ex.Message); }
    }

    private void AddLine()
    {
        if (SourceList.SelectedItem is not ArmyLine l) { Say("Choose a unit in the list first."); return; }
        // The first unit decides which book the army is from
        if (l.Entry is { } entry && Doc.Root.Attribute("book") is null && !Units.Any() && Books.First(b => b.Nation == entry.Book) is { Forces: [var first, ..] } book)
            ChooseForce($"{book.Nation}/{(entry.Forces.FirstOrDefault() ?? first.Name)}");
        AddUnit(l.Entry?.Build("unit", l.Entry.DefaultQuality, new Dictionary<string, int>()) ?? l.Element);
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        if (!MayLeave()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Army lists as PDF (*.pdf)|*.pdf", Title = "Import a list from Warlord's army builder or Easy Army" };
        if (dialog.ShowDialog(this) == true) Import(dialog.FileName, true);
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (ListFile.Export(this, Doc.Root) is { } done) Say(done);
    }

    /// <summary>Opens a printed list as a new army that is not saved yet.</summary>
    internal void Import(string path, bool tell)
    {
        if (ListFile.Read(this, path) is not { } list) return;
        Take(EditDocument.Unsaved(list.Army));
        if (tell) ListFile.Tell(this, list);
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AddLine();
    private void SourceList_DoubleClick(object sender, MouseButtonEventArgs e) => AddLine();
}
