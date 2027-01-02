using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using BoltAction.Core.Online;

namespace BoltAction.Core;

/// <summary>A match that was read from a file.</summary>
/// <param name="Replay">Everything that happened, to be watched like a game that was just played.</param>
/// <param name="Game">The code that stands for the game. It is the same in a shared result.</param>
/// <param name="Engine">The version of the rules engine it was played with.</param>
/// <param name="Played">Who made the decisions of each side: "person", or "computer" with its level.</param>
/// <param name="Side">The side of the player who saved the file.</param>
public sealed record RecordedMatch(Replay Replay, string Game, DateOnly Day, int Engine, string[] Played, int Side);

/// <summary>
/// Writes a game into an XML file that can be traded, and reads it again. The file is complete in itself: both armies and the battlefield
/// in the format of their own files, the rule values, the result, and the table after every event. It needs no server, and a later version
/// of the rules reads it the same way, because nothing is played again. It names no players, and armies and units get their names from the army book.
/// </summary>
public static class MatchFile
{
    /// <summary>The version of the format. Raise it when older programs cannot read the file any more.</summary>
    public const int Format = 1;
    /// <summary>The largest file that is read, in characters.</summary>
    private const int MaxSize = 40_000_000;

    /// <summary>The maps that come with the game. Another one is a player's own picture, and its name is theirs.</summary>
    private static readonly string[] Maps = ["Autumn", "City", "Desert", "Farmland", "Grassland", "Jungle", "Mud", "Snow", "Steppe", "Plain"];

    private static string Text(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
    private static string Text(Vec2 p) => $"{Text(p.X)},{Text(p.Y)}";
    private static XAttribute? Flag(string name, bool on) => on ? new(name, "true") : null;

    // ======================================================================== Writing

    /// <summary>Makes the file of a game that was recorded, finished or not.</summary>
    /// <param name="side">The side of the player who saves it.</param>
    /// <param name="played">For each side "person", or "computer" with its level.</param>
    public static XDocument Write(Replay replay, int side, string[] played, string game, DateOnly day, IReadOnlyList<Book> books)
    {
        var g = replay.Game;
        var names = new Names(g, books);
        XElement[] armies = [CleanArmy(g, 0, names, books), CleanArmy(g, 1, names, books)];
        var root = new XElement("Match", new XAttribute("format", Format), new XAttribute("engine", Protocol.Version), new XAttribute("game", game), new XAttribute("day", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XAttribute("savedBy", side + 1),
            new XElement("Result", new XAttribute("finished", g.Over), new XAttribute("winner", !g.Over ? "none" : g.Winner is { } w ? $"{w + 1}" : "draw"), new XAttribute("turns", g.Turn), new XAttribute("lastTurn", g.LastTurn),
                Enumerable.Range(0, 2).Select(s => new XElement("Side", new XAttribute("n", s + 1), new XAttribute("army", names.Army(s)), new XAttribute("played", played[s]),
                    new XAttribute("victoryPoints", g.Score(s)), new XAttribute("killPoints", g.KillPoints(s)), new XAttribute("pointsDestroyed", g.PointsDestroyed(s)))),
                g.Units.Select((u, i) => Record(g.Records[u], i, u, names))),
            new XComment(" The armies and the battlefield are as in their own files. Side 1 is at the bottom of the table, and is called player in the battlefield. "),
            armies, CleanField(g.Field), Rules(g.Settings),
            new XElement("Objectives", g.Field.Objectives.Select(o => new XElement("Objective", new XAttribute("name", o.Name), new XAttribute("kind", o.Kind), new XAttribute("x", Text(o.Position.X)), new XAttribute("y", Text(o.Position.Y)),
                o.HeldBy is { } h ? new XAttribute("heldBy", h + 1) : null))),
            new XComment(" What happened. Units are numbered as in Result, and men and terrain in the order of their files, from 0. Only what changed is written. Distances are inches from the top left corner; facing is in radians. "),
            Events(replay, names));
        // What was written must be the same armies
        for (var s = 0; s < 2; s++)
            if (!ArmyFile.Read(armies[s]).Units.Select(u => (u.Points, u.Type, u.Strength)).SequenceEqual(g.Armies[s].Units.Select(u => (u.Points, u.Type, u.StartingStrength))))
                throw new InvalidDataException("This army cannot be written into a match file.");
        return new(new XDeclaration("1.0", "utf-8", null), root);
    }

    private static XElement Record(UnitRecord r, int i, Unit u, Names names) => new("Unit", new XAttribute("n", i), new XAttribute("side", u.Side + 1), new XAttribute("name", names.Of(u)), new XAttribute("points", u.Points),
        new XAttribute("orders", r.Orders), new XAttribute("failedOrders", r.FailedOrders), new XAttribute("shots", r.Shots), new XAttribute("hits", r.Hits), new XAttribute("pinsDealt", r.PinsDealt), new XAttribute("assaults", r.Assaults),
        new XAttribute("menKilled", r.MenKilled), new XAttribute("unitsDestroyed", r.UnitsDestroyed), new XAttribute("lost", Text(r.Lost)), new XAttribute("destroyed", Text(r.Destroyed.Values.Sum())),
        r.EndedBy is { } end ? new XAttribute("endedBy", end) : null, r.EndedOnTurn is { } turn ? new XAttribute("endedOnTurn", turn) : null);

    private static XElement Rules(RuleSettings s) => new("RuleSettings", typeof(RuleSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Select(p => new XElement(p.Name, p.GetValue(s) is bool b ? b ? "true" : "false" : Convert.ToString(p.GetValue(s), CultureInfo.InvariantCulture))));

    /// <summary>Every event with what it changed.</summary>
    private static IEnumerable<XElement> Events(Replay replay, Names names)
    {
        var g = replay.Game;
        var pieces = replay.Terrain.ToList();
        Moment? last = null;
        XElement? turn = null;
        foreach (var m in replay.Moments)
        {
            if (turn is null || m.Turn != last!.Turn)
            {
                if (turn is not null) yield return turn;
                turn = new("Turn", new XAttribute("n", m.Turn));
            }
            var e = new XElement("Event", new XAttribute("kind", m.Event.Kind), m.Event.Actor is { } a ? new XAttribute("unit", g.Units.IndexOf(a)) : null, m.Event.Target is { } t ? new XAttribute("target", g.Units.IndexOf(t)) : null,
                last?.LastTurn != m.LastTurn ? new XAttribute("lastTurn", m.LastTurn) : null, last is null || !last.Scores.AsSpan().SequenceEqual(m.Scores) ? new XAttribute("scores", string.Join(' ', m.Scores)) : null,
                new XAttribute("text", names.In(m.Event)));
            for (var i = 0; i < m.Units.Length; i++)
                if (last is null || !last.Units[i].Same(m.Units[i])) e.Add(State(m.Units[i], last?.Units[i], i));
            if (last is null || !last.Terrain.AsSpan().SequenceEqual(m.Terrain))
            {
                foreach (var x in m.Terrain.Where(x => !pieces.Contains(x.Piece)))
                {
                    e.Add(new XElement("NewTerrain", new XAttribute("n", pieces.Count), new XAttribute("type", x.Type), new XAttribute("name", names.In(x.Piece.Name)), new XAttribute("points", string.Join(' ', x.Piece.Shape.Select(Text)))));
                    pieces.Add(x.Piece);
                }
                e.Add(new XElement("Terrain", m.Terrain.Select(x => new XElement("Piece", new XAttribute("n", pieces.IndexOf(x.Piece)), new XAttribute("type", x.Type), Flag("burning", x.Burning)))));
            }
            turn.Add(e);
            last = m;
        }
        if (turn is not null) yield return turn;

        XElement State(UnitMoment now, UnitMoment? before, int i) => new("Unit", new XAttribute("n", i), new XAttribute("place", now.Place), new XAttribute("x", Text(now.At.X)), new XAttribute("y", Text(now.At.Y)), new XAttribute("facing", Text(now.Facing)),
            now.Order is { } o ? new XAttribute("order", o) : null, now.Pins > 0 ? new XAttribute("pins", now.Pins) : null, Flag("gone", now.Gone), Flag("destroyed", now.Destroyed), Flag("mounted", now.Mounted),
            now.Building is { } b ? new XAttribute("building", pieces.IndexOf(b)) : null,
            before is null || !before.Men.AsSpan().SequenceEqual(now.Men) ? new XAttribute("men", string.Join(' ', now.Men.Select(x => $"{Array.IndexOf(replay.Men[i], x.Man)}:{Text(x.At)}"))) : null);
    }

    /// <summary>The names in a file: those of the army books in place of those that players typed.</summary>
    private sealed class Names
    {
        private readonly Game _game;
        private readonly Dictionary<Unit, string> _units = [];
        private readonly string[] _armies;
        private readonly Dictionary<string, string> _all = new(StringComparer.Ordinal);
        private readonly Regex? _typed;

        public Names(Game g, IReadOnlyList<Book> books)
        {
            _game = g;
            _armies = [.. g.Armies.Select(a => books.FirstOrDefault(b => b.Nation == (string?)a.Source?.Attribute("book"))?.Title ?? "Army")];
            if (_armies[0] == _armies[1]) _armies = [_armies[0] + " (side 1)", _armies[1] + " (side 2)"];
            foreach (var army in g.Armies)
                foreach (var same in army.Units.Where(u => u.SpotterFor is null || !u.Name.EndsWith(" spotter")).GroupBy(u => Book.Find(books, u.Entry)?.Name ?? UnitKinds.Name(u.Kind)))
                {
                    var n = 0;
                    foreach (var u in same) _units[u] = same.Count() > 1 ? $"{same.Key} {++n}" : same.Key;
                }
            foreach (var u in g.Units.Where(u => !_units.ContainsKey(u))) _units[u] = _units[u.SpotterFor!] + " spotter";

            foreach (var u in g.Units) _all.TryAdd(u.Name, _units[u]);
            for (var s = 0; s < 2; s++) _all.TryAdd(g.Armies[s].Name, _armies[s]);
            foreach (var w in g.Armies.SelectMany(a => a.Source?.Element("Weapons")?.Elements("Weapon") ?? [])) _all.TryAdd(w.Text("name") ?? w.Text("id") ?? "", "own weapon");
            _all.Remove("");
            if (_all.Any(x => x.Key != x.Value))
                _typed = new(@"(?<!\w)(" + string.Join('|', _all.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)) + @")(?!\w)", RegexOptions.CultureInvariant);
        }

        public string Army(int side) => _armies[side];
        public string Of(Unit u) => _units[u];
        /// <summary>An event's words. When two units have the same name, it is the one the event is about.</summary>
        public string In(GameEvent e) => In(e.Text, e.Actor, e.Target);
        public string In(string text, Unit? actor = null, Unit? target = null) => _typed?.Replace(text, m =>
            actor?.Name == m.Value ? _units[actor] : target?.Name == m.Value ? _units[target] : _all[m.Value]) ?? text;
    }

    /// <summary>An army's file without anything a player typed: only what the game reads, and names from the army book.</summary>
    private static XElement CleanArmy(Game g, int side, Names names, IReadOnlyList<Book> books)
    {
        var army = g.Armies[side];
        var source = army.Source ?? throw new InvalidDataException("This army has no file.");
        var book = books.FirstOrDefault(b => b.Nation == source.Text("book"));
        var nation = books.Any(b => b.Title == army.Nation) ? army.Nation : book?.Title;
        static IEnumerable<XAttribute> Keep(XElement e, params string[] names) => names.Select(n => e.Attribute(n)).OfType<XAttribute>().Select(a => new XAttribute(a));
        static XAttribute? KnownRules(XElement e) => e.List("rules").Select(ArmyFile.Current).Select(RuleText.Find).OfType<RuleInfo>().Select(r => r.Id).ToList() is { Count: > 0 } known ? new("rules", string.Join(", ", known)) : null;

        var own = (source.Element("Weapons")?.Elements("Weapon") ?? []).Select((w, i) => (Old: w.Required("id"), New: $"own{i + 1}", Source: w)).ToList();
        XAttribute? Weapon(XElement e, string name) => e.Text(name) is not { } id ? null : new(name, own.FirstOrDefault(w => w.Old.Equals(id, StringComparison.OrdinalIgnoreCase)).New ?? id);

        var root = new XElement("Army", new XAttribute("name", names.Army(side)), nation is null ? null : new XAttribute("nation", nation), book is null ? null : new XAttribute("book", book.Nation),
            book?.Forces.FirstOrDefault(f => f.Name == source.Text("force")) is { } force ? new XAttribute("force", force.Name) : null, KnownRules(source), Keep(source, "pointsLimit", "orderDiceLimit"));
        if (own.Count > 0) root.Add(new XElement("Weapons", own.Select((w, i) => new XElement("Weapon", new XAttribute("id", w.New), new XAttribute("name", $"Own weapon {i + 1}"), Keep(w.Source, "basedOn", "range", "minRange", "shots", "pen", "he")))));

        var ids = army.Units.Select((u, i) => (u.Id, New: $"u{i + 1}")).ToDictionary(x => x.Id, x => x.New, StringComparer.OrdinalIgnoreCase);
        var slots = books.SelectMany(b => b.Entries).Select(e => e.Slot).ToHashSet();
        var at = 0;
        foreach (var (p, number) in source.Elements("Platoon").Select((p, i) => (p, i + 1)))
        {
            var type = p.Text("type") is { } t && Selector.Of(t) is not null ? t : "Rifle";
            var platoon = new XElement("Platoon", new XAttribute("type", type), new XAttribute("name", $"{type} platoon {number}"));
            foreach (var e in p.Elements("Unit"))
            {
                var u = army.Units[at++];
                if (e.Flag("spotter")) at++;
                var entry = Book.Find(books, u.Entry);
                var options = entry is null || e.Text("options") is null ? [] : BookEntry.ReadChoices(e.Text("options")).Where(c => entry.Options.Any(o => o.Id == c.Key)).Select(c => c.Value == 1 ? c.Key : $"{c.Key}:{c.Value}").ToList();
                var tow = u.Tow.Where(w => WeaponChart.Find(w) is not null).ToList();
                platoon.Add(new XElement("Unit", new XAttribute("id", ids[u.Id]), new XAttribute("name", names.Of(u)), Keep(e, "type", "quality", "points", "damageValue", "drive", "length", "width", "transport", "fullSize", "spotter"),
                    u.Slot is { } slot && slots.Contains(slot) ? new XAttribute("slot", slot) : null, entry is null ? null : new XAttribute("entry", entry.Key), options.Count > 0 ? new XAttribute("options", string.Join(", ", options)) : null,
                    tow.Count > 0 ? new XAttribute("tow", string.Join(' ', tow)) : null, u.StartsIn is { } inside ? new XAttribute("startsIn", ids[inside]) : null, KnownRules(e),
                    e.Elements("Model").Select(m => new XElement("Model", Keep(m, "count", "leader", "tough"), Weapon(m, "weapon"), Weapon(m, "extra"))),
                    e.Elements("Weapon").Select(w => new XElement("Weapon", Weapon(w, "type"), Keep(w, "mount", "count")))));
            }
            root.Add(platoon);
        }
        return root;
    }

    /// <summary>The battlefield's file without its name, description and comments. The names of places stay: the log speaks of them.</summary>
    private static XElement CleanField(Battlefield f)
    {
        var field = new XElement(f.Source ?? throw new InvalidDataException("This battlefield has no file."));
        field.DescendantNodes().OfType<XComment>().Remove();
        field.Elements().Where(e => e.Name.LocalName is not ("Deployment" or "Scenario" or "Terrain" or "Objectives")).Remove();
        field.Attributes().Where(a => a.Name.LocalName is not ("name" or "width" or "height" or "map")).Remove();
        if (!Maps.Contains(f.Map, StringComparer.OrdinalIgnoreCase)) field.SetAttributeValue("map", null);
        field.SetAttributeValue("name", GameTypes.Name(f.Scenario.Victory) + " battlefield");
        return field;
    }

    // ======================================================================== Reading

    /// <summary>Reads a match file. Whatever is wrong with it is reported as InvalidDataException.</summary>
    public static RecordedMatch Load(string path)
    {
        // It may come from anybody: no document types, so no entities that grow or point elsewhere
        try
        {
            using var r = XmlReader.Create(path, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxSize });
            return Read(XElement.Load(r, LoadOptions.SetLineInfo));
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException) { throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex); }
    }

    /// <summary>Reads a match from its XML.</summary>
    public static RecordedMatch Read(XElement root)
    {
        try { return ReadMatch(root); }
        catch (Exception ex) when (ex is XmlMistakeException or FormatException or OverflowException) { throw new InvalidDataException(ex.Message, ex); }
    }

    private static RecordedMatch ReadMatch(XElement root)
    {
        if (root.Name.LocalName != "Match") throw Xml.Error(root, "this is not a match file.");
        if (root.Int("format") > Format) throw Xml.Error(root, "this match was saved by a newer version of the game.");
        XElement Part(string name) => root.Element(name) ?? throw Xml.Error(root, $"<{name}> is missing.");
        var armies = root.Elements("Army").Select(ArmyFile.Read).ToArray();
        if (armies.Length != 2) throw Xml.Error(root, "a match needs two armies.");
        var field = Battlefield.Read(Part("Battlefield"), complete: false);
        var game = new Game(field, armies[0], armies[1], new ComputerPlayer(), new ComputerPlayer(), RuleSettings.Read(Part("RuleSettings")), new Dice(0));
        field.Objectives.Clear();
        foreach (var o in Part("Objectives").Elements("Objective"))
            field.Objectives.Add(new() { Name = o.Text("name") ?? "", Kind = o.Choice<ObjectiveKind>("kind"), Position = At(o), HeldBy = o.Text("heldBy") is null ? null : Side(o, "heldBy") });

        var result = Part("Result");
        var replay = new Replay(game);
        foreach (var e in result.Elements("Unit"))
        {
            var r = game.Records[game.Units[Number(e, "n", game.Units.Count)]];
            (r.Orders, r.FailedOrders, r.Shots, r.Hits, r.PinsDealt, r.Assaults, r.MenKilled, r.UnitsDestroyed, r.Lost) = (e.Int("orders", 0), e.Int("failedOrders", 0), e.Int("shots", 0), e.Int("hits", 0), e.Int("pinsDealt", 0), e.Int("assaults", 0),
                e.Int("menKilled", 0), e.Int("unitsDestroyed", 0), e.Number("lost", 0));
            // How it was done is not in the file, only how much
            if (e.Number("destroyed", 0) is > 0 and var worth) r.Destroyed[LossCause.Other] = worth;
            if (e.Text("endedBy") is not null) r.EndedBy = e.Choice<LossCause>("endedBy");
            if (e.Text("endedOnTurn") is not null) r.EndedOnTurn = e.Int("endedOnTurn");
        }
        ReadEvents(root, replay);
        if (replay.Moments.Count == 0) throw Xml.Error(root, "nothing happens in this match.");
        game.Restore(result.Int("turns"), result.Int("lastTurn"), result.Flag("finished"), result.Text("winner") is "1" or "2" ? Side(result, "winner") : null);
        var played = result.Elements("Side").Select(s => s.Text("played") ?? "").ToArray();
        return new(replay, root.Text("game") ?? "", DateOnly.TryParseExact(root.Text("day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : default, root.Int("engine", 0),
            played.Length == 2 ? played : ["", ""], root.Text("savedBy") is null ? 0 : Side(root, "savedBy"));
    }

    private static int Number(XElement e, string name, int count) => e.Int(name) is var i && i >= 0 && i < count ? i : throw Xml.Error(e, $"{name}=\"{i}\" does not exist.");
    private static int Side(XElement e, string name) => e.Int(name) is var n and (1 or 2) ? n - 1 : throw Xml.Error(e, $"{name} must be 1 or 2.");
    private static Vec2 At(XElement e) => Near(e, e.Number("x"), e.Number("y"));
    private static Vec2 Near(XElement e, double x, double y) => Math.Abs(x) < 1000 && Math.Abs(y) < 1000 ? new(x, y) : throw Xml.Error(e, "this is far off the table.");

    private static void ReadEvents(XElement root, Replay replay)
    {
        var units = replay.Game.Units;
        var pieces = replay.Terrain.ToList();
        var now = new UnitMoment[units.Count];
        TerrainMoment[] terrain = [];
        int[] scores = new int[6];
        var lastTurn = replay.Game.LastTurn;
        foreach (var turn in root.Elements("Turn"))
            foreach (var e in turn.Elements("Event"))
            {
                // Every moment keeps its own list; units that did not change are shared
                now = [.. now];
                foreach (var t in e.Elements("NewTerrain"))
                {
                    if (t.Int("n") != pieces.Count) throw Xml.Error(t, "the terrain is out of order.");
                    pieces.Add(new() { Name = t.Text("name") ?? "", Type = t.Choice<TerrainType>("type"), Shape = Battlefield.ReadShape(t).Select(p => Near(t, p.X, p.Y)).ToArray() });
                }
                if (e.Element("Terrain") is { } table) terrain = [.. table.Elements("Piece").Select(p => new TerrainMoment(pieces[Number(p, "n", pieces.Count)], p.Choice<TerrainType>("type"), p.Flag("burning")))];
                foreach (var u in e.Elements("Unit")) { var i = Number(u, "n", units.Count); now[i] = State(u, i); }
                if (now.Any(u => u is null)) throw Xml.Error(e, "the first event must have every unit.");
                if (e.Text("scores") is { } s && (scores = [.. s.Split(' ').Select(x => int.Parse(x, CultureInfo.InvariantCulture))]).Length != 6) throw Xml.Error(e, "scores needs six numbers.");
                lastTurn = e.Int("lastTurn", lastTurn);
                Unit? Who(string name) => e.Text(name) is null ? null : units[Number(e, name, units.Count)];
                replay.Add(new Moment(new(e.Choice<EventKind>("kind"), e.Text("text") ?? "", Who("unit"), Who("target")), turn.Int("n"), lastTurn, now, terrain, scores));
            }

        UnitMoment State(XElement u, int i) => new(u.Choice<Place>("place"), At(u), u.Number("facing"), u.Text("order") is null ? null : u.Choice<Order>("order"), u.Int("pins", 0), u.Flag("gone"), u.Flag("destroyed"), u.Flag("mounted"),
            u.Text("building") is null ? null : pieces[Number(u, "building", pieces.Count)], u.Attribute("men") is not { } men ? now[i]?.Men ?? [] : [.. men.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => Man(u, i, m))]);

        (Figure, Vec2) Man(XElement u, int i, string text) =>
            text.Split(':', ',') is [var n, var x, var y] && int.Parse(n, CultureInfo.InvariantCulture) is >= 0 and var k && k < replay.Men[i].Length
                ? (replay.Men[i][k], Near(u, double.Parse(x, CultureInfo.InvariantCulture), double.Parse(y, CultureInfo.InvariantCulture))) : throw Xml.Error(u, $"'{text}' is not a man and his place.");
    }
}
