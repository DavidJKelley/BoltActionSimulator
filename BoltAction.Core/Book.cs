using System.Globalization;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>An army list of a nation: Germany has one, France three.</summary>
public sealed record BookForce(string Name, string[] Rules);

/// <summary>An option of a unit: what it costs and what it changes.</summary>
public sealed class BookOption
{
    /// <summary>Names the option within its unit, in army files too.</summary>
    public required string Id { get; init; }
    /// <summary>The option as the army builder shows it.</summary>
    public required string Text { get; init; }
    /// <summary>The cost for each quality; a cost that is the same for all is repeated.</summary>
    public required int[] Costs { get; init; }
    /// <summary>The cost counts for every man in the unit.</summary>
    public bool PerModel { get; init; }
    /// <summary>How often it can be taken; null for as many times as there are men.</summary>
    public int? Max { get; init; } = 1;
    /// <summary>Of the options in one group only one can be taken.</summary>
    public string? Group { get; init; }
    /// <summary>Texts of options, one of which must be taken first.</summary>
    public string[] Needs { get; init; } = [];
    /// <summary>The qualities it is offered to: inexperienced, regular, veteran.</summary>
    public bool[] For { get; init; } = [true, true, true];
    /// <summary>What it changes about the unit, as elements that Build carries out.</summary>
    public required XElement[] Effects { get; init; }
}

/// <summary>A unit in an army book.</summary>
public sealed class BookEntry
{
    /// <summary>The nation of the book it is in.</summary>
    public required string Book { get; init; }
    /// <summary>Names the unit within its book.</summary>
    public required string Id { get; init; }
    /// <summary>The unit's name.</summary>
    public required string Name { get; init; }
    /// <summary>The place in a platoon that it fills. Selector knows them.</summary>
    public required string Slot { get; init; }
    /// <summary>Infantry, artillery or vehicle.</summary>
    public UnitType Type { get; init; }
    /// <summary>The cost for each quality; null where the unit is not available at it.</summary>
    public required int?[] Costs { get; init; }
    /// <summary>When in the war it was in use, if the book says so.</summary>
    public string? Period { get; init; }
    /// <summary>The army lists that may use it; empty for all of the nation's.</summary>
    public string[] Forces { get; init; } = [];
    /// <summary>What can be bought for it.</summary>
    public required IReadOnlyList<BookOption> Options { get; init; }
    /// <summary>Remarks for the player that the game does not apply by itself.</summary>
    public string[] Notes { get; init; } = [];
    /// <summary>The entry as it is in the file.</summary>
    public required XElement Source { get; init; }

    /// <summary>The entry's name across all books, such as "germany/tiger-i".</summary>
    public string Key => $"{Book}/{Id}";
    /// <summary>The quality a new unit gets: Regular where there is a choice.</summary>
    public Quality DefaultQuality => Costs[1] is not null ? Quality.Regular : Costs[2] is not null ? Quality.Veteran : Quality.Inexperienced;
    /// <summary>The lowest cost of the unit without options.</summary>
    public int Cheapest => Costs.Where(c => c is not null).Min()!.Value;

    /// <summary>A soldier while the options are being worked out.</summary>
    private sealed class Man { public required string Name; public string? Weapon, Extra; public bool Leader, Tough; }

    /// <summary>Makes the unit as an army file has it, with its options worked out and its points added up.</summary>
    /// <param name="chosen">How often each option is taken.</param>
    /// <param name="problems">What the choice of options gets wrong.</param>
    public XElement Build(string id, Quality quality, IReadOnlyDictionary<string, int> chosen, List<string>? problems = null)
    {
        problems ??= [];
        var q = (int)quality;
        if (Costs[q] is null) problems.Add($"{Name} is not available as {quality}.");
        var men = Source.Elements("Model").SelectMany(m => Enumerable.Range(0, m.Int("count", 1)).Select(_ => new Man
        {
            Name = m.Text("name") ?? "Man", Weapon = Arm(m.Text("weapon")), Leader = m.Flag("leader"), Tough = m.Flag("tough")
        })).ToList();
        var common = Source.Elements("Model").LastOrDefault(m => !m.Flag("leader"))?.Text("weapon") ?? Source.Elements("Model").FirstOrDefault()?.Text("weapon");
        var guns = Source.Elements("Weapon").SelectMany(w => Enumerable.Repeat((Weapon: w.Required("type"), Mount: w.Text("mount") ?? "Hull"), w.Int("count", 1))).ToList();
        var rules = Source.List("rules").ToList();
        var set = new Dictionary<string, string>();
        foreach (var a in new[] { "damageValue", "drive", "length", "width", "transport", "tow" }) if (Source.Text(a) is { } v) set[a] = v;
        var spotter = false;
        var started = men.Count;
        var taken = Options.Where(o => chosen.GetValueOrDefault(o.Id) > 0).ToList();

        foreach (var g in taken.Where(o => o.Group is not null).GroupBy(o => o.Group))
            if (g.Count() > 1) problems.Add($"Only one of these can be taken: {string.Join(", ", g.Select(o => o.Text))}.");
        foreach (var o in taken)
        {
            if (!o.For[q]) problems.Add($"{o.Text}: not for {quality} units.");
            if (o.Needs.Length > 0 && !taken.Any(t => o.Needs.Contains(t.Text, StringComparer.OrdinalIgnoreCase) || o.Needs.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
                problems.Add($"{o.Text} needs {string.Join(" or ", o.Needs)}.");
        }

        // More men first, so that the other options can arm them
        foreach (var grow in new[] { true, false })
            foreach (var o in taken.Where(o => o.Effects.Any(e => e.Name.LocalName == "Men") == grow))
            {
                var n = chosen[o.Id];
                var limit = o.Max ?? Math.Max(1, men.Count);
                if (n > limit) { problems.Add($"{o.Text}: {n} is too many, the limit is {limit}."); n = limit; }
                (string Mount, Man? Man)? place = null;
                foreach (var e in o.Effects) Apply(o, e, n, ref place);
            }

        void Apply(BookOption o, XElement e, int n, ref (string Mount, Man? Man)? place)
        {
            var weapon = e.Text("weapon");
            switch (e.Name.LocalName)
            {
                case "Men":
                    var change = e.Int("count", 1) * n;
                    for (var i = 0; i < change; i++) men.Add(new() { Name = "Man", Weapon = Arm(weapon ?? common) });
                    for (var i = 0; i < -change && men.Count > 1; i++) men.RemoveAt(men.FindLastIndex(m => !m.Leader && m.Weapon is null) is var at and >= 0 ? at : men.Count - 1);
                    break;
                case "Swap":
                    var from = e.Text("from");
                    var to = Arm(e.Required("to"));
                    for (var i = 0; i < (e.Flag("all") ? men.Count : n); i++)
                    {
                        // The men who still carry what the squad started with change their weapons
                        var man = Who(e.Text("who") ?? "men", i).FirstOrDefault(m => from is not null ? Same(m.Weapon, from) || Same(from, "Rifle") && m.Weapon == "CavalryCarbine" : m.Weapon != to && Plain(m));
                        if (man is null) { if (!e.Flag("all")) problems.Add($"{o.Text}: nobody is left to take it."); break; }
                        if (e.Flag("loader"))
                        {
                            var mate = men.LastOrDefault(m => m != man && !m.Leader && m.Weapon is not null && Plain(m));
                            if (mate is null) { problems.Add($"{o.Text}: there is no man left to load it."); break; }
                            mate.Weapon = null;
                            mate.Name = "Loader";
                        }
                        man.Weapon = to;
                    }
                    break;
                case "Give":
                    for (var i = 0; i < (e.Flag("all") ? men.Count : n); i++)
                    {
                        if (men.OrderBy(m => m.Weapon is null || Plain(m) ? 0 : 1).FirstOrDefault(m => m.Extra is null) is not { } man) { problems.Add($"{o.Text}: nobody is left to carry it."); break; }
                        man.Extra = weapon;
                    }
                    break;
                case "Tough":
                    foreach (var m in Who(e.Text("who") ?? "men", 0).Where(m => !m.Tough).Take(n)) m.Tough = true;
                    break;
                case "Rule":
                    foreach (var r in e.List("remove")) rules.RemoveAll(x => x.Equals(r, StringComparison.OrdinalIgnoreCase));
                    foreach (var r in e.List("add")) if (!rules.Contains(r, StringComparer.OrdinalIgnoreCase)) rules.Add(r);
                    break;
                case "Remove":
                    for (var i = 0; i < (e.Flag("all") ? 10 : n); i++)
                    {
                        if (guns.Count == 0 && Type != UnitType.Vehicle)
                        {
                            if (men.FirstOrDefault(m => weapon == "main" ? WeaponChart.Find(m.Weapon ?? "")?.Team == true : Same(m.Weapon, weapon)) is not { } gunner) break;
                            place ??= ("Hull", gunner);
                            gunner.Weapon = null;
                            continue;
                        }
                        bool Fits(string w) => weapon is null or "*" || (weapon == "main" ? WeaponChart.Find(w)?.MachineGun != true : Same(w, weapon));
                        var at = guns.FindIndex(g => Fits(g.Weapon) && (e.Text("mount") is not { } m || g.Mount.Equals(m, StringComparison.OrdinalIgnoreCase)));
                        if (at < 0) at = guns.FindIndex(g => Fits(g.Weapon));
                        // The books name a variant's gun after its class
                        if (at < 0) at = guns.FindIndex(g => Same(WeaponChart.Find(g.Weapon)?.TowAs, weapon));
                        if (at < 0 && weapon == "main" && guns.Count > 0) at = 0;
                        if (at < 0) { if (i == 0 && !e.Flag("all")) problems.Add($"{o.Text}: that weapon is no longer there."); break; }
                        place ??= (guns[at].Mount, null);
                        guns.RemoveAt(at);
                    }
                    break;
                case "Add":
                    for (var i = 0; i < e.Int("count", 1) * n; i++)
                    {
                        if (guns.Count == 0 && Type == UnitType.Infantry)
                        {
                            if ((place?.Man ?? men.FirstOrDefault(m => m.Weapon is null)) is { } gunner) gunner.Weapon = Arm(weapon);
                            continue;
                        }
                        var mount = e.Text("mount") ?? "Same";
                        if (mount == "Same") mount = place?.Mount ?? (guns.Count > 0 ? guns[0].Mount : Type == UnitType.Artillery ? "Hull" : "Turret");
                        guns.Add((e.Required("weapon"), mount));
                    }
                    break;
                case "Set":
                    foreach (var a in e.Attributes())
                        if (a.Name == "allRound") { if (!rules.Contains(Rules.RotatingPlatform)) rules.Add(Rules.RotatingPlatform); }
                        else set[a.Name.LocalName] = a.Value;
                    break;
                case "Spotter": spotter = true; break;
            }
        }

        IEnumerable<Man> Who(string who, int i) => who switch
        {
            "leader" => men.Where(m => m.Leader),
            "leader+" => i == 0 ? men.OrderByDescending(m => m.Leader) : men.Where(m => !m.Leader),
            "any" => men,
            _ => men.Where(m => !m.Leader)
        };
        bool Plain(Man m) => m.Weapon is null ? Slot != "Squad" || m.Name == "Man" : WeaponChart.Find(m.Weapon) is { Team: false, Heavy: false };

        var points = (Costs[q] ?? 0) + taken.Sum(o => o.Costs[q] * Math.Min(chosen[o.Id], o.Max ?? Math.Max(1, men.Count)) * (o.PerModel ? Math.Max(1, men.Count) : 1));
        var room = Options.Where(o => o.Effects.Any(e => e.Name.LocalName == "Men" && e.Int("count", 1) > 0)).ToList();
        var full = Type == UnitType.Infantry && men.Count >= 10 && men.Count >= started + room.Sum(o => (o.Max ?? 0) * o.Effects.Where(e => e.Name.LocalName == "Men").Sum(e => e.Int("count", 1)));
        var unit = new XElement("Unit", new XAttribute("id", id), new XAttribute("name", Name), new XAttribute("type", Type), new XAttribute("quality", quality), new XAttribute("points", points),
            new XAttribute("slot", Slot), new XAttribute("entry", Key));
        if (taken.Count > 0) unit.SetAttributeValue("options", string.Join(", ", taken.Select(o => chosen[o.Id] == 1 ? o.Id : $"{o.Id}:{chosen[o.Id]}")));
        if (rules.Count > 0) unit.SetAttributeValue("rules", string.Join(", ", rules));
        if (full) unit.SetAttributeValue("fullSize", true);
        if (spotter) unit.SetAttributeValue("spotter", true);
        foreach (var (k, v) in set) if (v != "0" || k == "damageValue") unit.SetAttributeValue(k, v);
        foreach (var g in men.GroupBy(m => (m.Name, m.Weapon, m.Extra, m.Leader, m.Tough)))
        {
            var m = new XElement("Model", new XAttribute("name", g.Key.Name), new XAttribute("weapon", g.Key.Weapon ?? "None"));
            if (g.Key.Extra is not null) m.SetAttributeValue("extra", g.Key.Extra);
            if (g.Key.Leader) m.SetAttributeValue("leader", true);
            if (g.Key.Tough) m.SetAttributeValue("tough", true);
            if (g.Count() > 1) m.SetAttributeValue("count", g.Count());
            unit.Add(m);
        }
        foreach (var g in guns.GroupBy(g => g))
        {
            var w = new XElement("Weapon", new XAttribute("type", g.Key.Weapon), new XAttribute("mount", g.Key.Mount));
            if (g.Count() > 1) w.SetAttributeValue("count", g.Count());
            unit.Add(w);
        }
        return unit;
    }

    private static string? Arm(string? weapon) => weapon is null or "None" ? null : weapon;
    private static bool Same(string? a, string? b) => string.Equals(a ?? "None", b ?? "None", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the options attribute of a unit: "extra-men:5, bicycles".</summary>
    public static Dictionary<string, int> ReadChoices(string? text)
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var x = part.Split(':');
            d[x[0].Trim()] = x.Length > 1 && int.TryParse(x[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 1;
        }
        return d;
    }
}

/// <summary>An army book: a nation's army lists and units, read from Data\Books.</summary>
public sealed class Book
{
    /// <summary>The nation's short name, which is the first part of every key.</summary>
    public required string Nation { get; init; }
    /// <summary>The name the army builder shows.</summary>
    public required string Title { get; init; }
    /// <summary>The nation's army lists.</summary>
    public required IReadOnlyList<BookForce> Forces { get; init; }
    /// <summary>All units of the book.</summary>
    public required IReadOnlyList<BookEntry> Entries { get; init; }

    /// <summary>The units that an army list may use; all of them for null.</summary>
    public IEnumerable<BookEntry> For(string? force) => Entries.Where(e => force is null || e.Forces.Length == 0 || e.Forces.Contains(force, StringComparer.OrdinalIgnoreCase));
    /// <summary>The unit with this id, or null.</summary>
    public BookEntry? Find(string id) => Entries.FirstOrDefault(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>All books in a folder, by nation. The folder may be missing: armies can be played without the books.</summary>
    public static IReadOnlyList<Book> LoadAll(string folder) =>
        Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.xml").Select(Load).OrderBy(b => b.Title, StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>The unit a key such as "germany/heer-grenadier-squad" stands for.</summary>
    public static BookEntry? Find(IEnumerable<Book> books, string? key) =>
        key?.Split('/') is [var nation, var id] ? books.FirstOrDefault(b => b.Nation.Equals(nation, StringComparison.OrdinalIgnoreCase))?.Find(id) : null;

    /// <summary>Compares the units of an army that came from the books with what the books say now.</summary>
    public static List<string> Check(IReadOnlyList<Book> books, XElement army)
    {
        var said = new List<string>();
        string? nation = army.Text("book"), force = army.Text("force");
        foreach (var u in army.Elements("Platoon").Elements("Unit").Where(u => u.Text("entry") is not null))
        {
            var name = u.Text("name") ?? "Unit";
            if (Find(books, u.Text("entry")) is not { } entry) { said.Add($"{name} is not in the army books."); continue; }
            if (nation is not null && entry.Book != nation) said.Add($"{name} is from another nation's army book.");
            else if (force is not null && entry.Forces.Length > 0 && !entry.Forces.Contains(force, StringComparer.OrdinalIgnoreCase)) said.Add($"{name} is only for: {string.Join(", ", entry.Forces)}.");
            var problems = new List<string>();
            if (!Enum.TryParse<Quality>(u.Text("quality"), true, out var quality)) continue;
            var fresh = entry.Build("x", quality, BookEntry.ReadChoices(u.Text("options")), problems);
            said.AddRange(problems.Select(p => $"{name}: {p}"));
            if (fresh.Int("points") != u.Int("points", 0)) said.Add($"{name} costs {fresh.Int("points")} points in the army book, not {u.Int("points", 0)}.");
        }
        foreach (var p in army.Elements("Platoon"))
        {
            var command = p.Elements("Unit").Where(u => u.List("rules").Contains(Rules.CommandVehicle)).ToList();
            if (command.Count > 1 && command.Any(u => BookEntry.ReadChoices(u.Text("options")).ContainsKey(CommandUpgrade.Id)))
                said.Add($"{p.Text("name")} has a command vehicle already, so no other can be made one for +10 points.");
        }
        return said;
    }

    /// <summary>Reads a book. A mistake in it is reported with the file's name and the line.</summary>
    public static Book Load(string path)
    {
        try { return Read(Xml.Load(path, "Book")); }
        catch (XmlMistakeException ex) { throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex); }
    }

    /// <summary>Makes a book from its XML.</summary>
    public static Book Read(XElement root)
    {
        var nation = root.Required("nation");
        return new()
        {
            Nation = nation, Title = root.Text("title") ?? nation,
            Forces = [.. root.Elements("Force").Select(f => new BookForce(f.Required("name"), [.. f.List("rules")]))],
            Entries = [.. root.Elements("Entry").Select(e => ReadEntry(e, nation))]
        };
    }

    private static readonly string[] Qualities = ["inexperienced", "regular", "veteran"];

    /// <summary>One unit of the book with its options.</summary>
    private static BookEntry ReadEntry(XElement e, string nation) => new()
    {
        Book = nation, Id = e.Required("id"), Name = e.Required("name"), Slot = e.Required("slot"), Type = e.Choice<UnitType>("type"),
        Costs = [.. Qualities.Select(q => e.Text(q) is null ? (int?)null : e.Int(q))], Period = e.Text("period"), Forces = [.. e.List("force")],
        Notes = [.. e.Elements("Note").Select(n => n.Value.Trim())], Source = e,
        Options = [.. e.Elements("Option").Select(o => new BookOption
        {
            Id = o.Required("id"), Text = o.Required("text"), Costs = [.. Qualities.Select(q => o.Int(q, o.Int("cost", 0)))], PerModel = o.Text("per") == "model",
            Max = o.Text("max") == "all" ? null : o.Int("max", 1), Group = o.Text("group"), Needs = [.. o.List("needs")],
            For = [.. "irv".Select(c => o.Text("quality")?.Contains(c) != false)], Effects = [.. o.Elements()]
        }), .. e.Text("slot") is "Vehicle" or "ArmouredCar" && !e.List("rules").Any(r => r is Rules.CommandVehicle or Rules.NoCommandUpgrade) ? new[] { CommandUpgrade } : []]
    };

    /// <summary>The rulebook lets one vehicle of an Armoured Platoon that has no command vehicle become one.</summary>
    private static readonly BookOption CommandUpgrade = new()
    {
        Id = "platoon-command-vehicle", Text = "Command vehicle of its platoon", Costs = [10, 10, 10], Effects = [new("Rule", new XAttribute("add", Rules.CommandVehicle))]
    };
}
