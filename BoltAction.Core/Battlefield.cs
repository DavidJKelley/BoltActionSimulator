using System.Globalization;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>How well something protects against fire. Hard cover saves more often than soft cover.</summary>
public enum Cover { None, Soft, Hard }
/// <summary>The kinds of terrain a battlefield file can use. Wrecks and smoke only appear during a game.</summary>
public enum TerrainType { Woods, Rough, Ruin, Building, Hedge, Wall, AntiTankObstacle, Road, Water, Hill, Wreck, Smoke }
/// <summary>What terrain does to a line of sight: nothing, hide what is behind it but not what is inside, or block it.</summary>
public enum Sight { Open, Dense, Blocks }
/// <summary>What terrain does to movement. MoveOptions.Allows has the table.</summary>
public enum Ground { Open, Rough, Obstacle, Building, Impassable, Road }
/// <summary>Whether the armies are set up on the table, come on in the first turn, or start with half their units in reserve.</summary>
public enum DeploymentType { PreparedPositions, MeetingEngagement, FogOfWar }
/// <summary>The game types. GameTypes says what each one is called and how it is won.</summary>
public enum VictoryCondition { SeekAndDestroy, KillPoints, KeyPositions, Breakthrough, TopSecret, Demolition, HoldUntilRelieved, GrandTactical, Envelopment, Manhunt, PointDefence, LandGrab, Surrounded }
/// <summary>What an objective is: ground to take, documents to bring home, a base to blow up, or the one point that decides the battle.</summary>
public enum ObjectiveKind { Position, Documents, Base, Strategic }

/// <summary>A piece of terrain: an outline and what it does to movement, sight and saves.</summary>
public sealed class Terrain
{
    /// <summary>What the log calls it.</summary>
    public required string Name { get; init; }
    /// <summary>What kind of terrain it is. A building that collapses becomes a ruin.</summary>
    public TerrainType Type { get; set; }
    /// <summary>The corners of its outline, in inches.</summary>
    public required IReadOnlyList<Vec2> Shape { get; init; }
    /// <summary>The cover it gives to units in it or behind it.</summary>
    public Cover Cover { get; set; }
    /// <summary>What it does to lines of sight.</summary>
    public Sight Sight { get; set; }
    /// <summary>What it does to movement. A building that burns becomes impassable.</summary>
    public Ground Ground { get; set; }
    /// <summary>Stops tracked vehicles too (dragon's teeth, bocage).</summary>
    public bool AntiTank { get; init; }
    /// <summary>The unit inside a building.</summary>
    public Unit? Garrison { get; set; }

    private (double MinX, double MinY, double MaxX, double MaxY)? _box;
    /// <summary>The rectangle around the outline, for quick checks that something is nowhere near.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Box =>
        _box ??= (Shape.Min(p => p.X), Shape.Min(p => p.Y), Shape.Max(p => p.X), Shape.Max(p => p.Y));

    /// <summary>Whether a point lies inside the outline.</summary>
    public bool Contains(Vec2 p) => p.X >= Box.MinX && p.X <= Box.MaxX && p.Y >= Box.MinY && p.Y <= Box.MaxY && Geo.Contains(Shape, p);

    /// <summary>Whether a line crosses the terrain or has an end in it.</summary>
    public bool Touches(Vec2 a, Vec2 b)
    {
        if (Math.Max(a.X, b.X) < Box.MinX || Math.Min(a.X, b.X) > Box.MaxX || Math.Max(a.Y, b.Y) < Box.MinY || Math.Min(a.Y, b.Y) > Box.MaxY) return false;
        return Geo.Intersects(Shape, a, b);
    }

    /// <summary>What a kind of terrain does unless the file says otherwise.</summary>
    public static (Cover Cover, Sight Sight, Ground Ground) Defaults(TerrainType t) => t switch
    {
        TerrainType.Woods => (Cover.Soft, Sight.Dense, Ground.Rough),
        TerrainType.Rough => (Cover.Soft, Sight.Open, Ground.Rough),
        TerrainType.Ruin => (Cover.Hard, Sight.Dense, Ground.Rough),
        TerrainType.Building => (Cover.Hard, Sight.Blocks, Ground.Building),
        TerrainType.Hedge => (Cover.Soft, Sight.Open, Ground.Obstacle),
        TerrainType.Wall => (Cover.Hard, Sight.Open, Ground.Obstacle),
        TerrainType.AntiTankObstacle => (Cover.Hard, Sight.Open, Ground.Obstacle),
        TerrainType.Road => (Cover.None, Sight.Open, Ground.Road),
        TerrainType.Water => (Cover.None, Sight.Open, Ground.Impassable),
        TerrainType.Smoke => (Cover.Soft, Sight.Dense, Ground.Open),
        TerrainType.Hill => (Cover.None, Sight.Blocks, Ground.Impassable),
        _ => (Cover.Hard, Sight.Open, Ground.Impassable)
    };
}

/// <summary>A marker on the table that the game type scores for.</summary>
public sealed class Objective
{
    /// <summary>What the log and the table call it.</summary>
    public required string Name { get; init; }
    /// <summary>What can be done with it.</summary>
    public ObjectiveKind Kind { get; init; }
    /// <summary>Where it is now; documents move with their carrier.</summary>
    public Vec2 Position { get; set; }
    /// <summary>For Demolition: the side whose base this is.</summary>
    public int? Owner { get; init; }
    /// <summary>The side that took it last, or that stands on it; null for nobody.</summary>
    public int? HeldBy { get; set; }
    /// <summary>The unit that carries the documents.</summary>
    public Unit? Carrier { get; set; }
    /// <summary>The base was blown up.</summary>
    public bool Destroyed { get; set; }
}

/// <summary>How the game is set up, how long it lasts and how it is scored. Every number can be set in the XML.</summary>
public sealed class Scenario
{
    /// <summary>The game type.</summary>
    public VictoryCondition Victory { get; init; }
    /// <summary>How the armies come onto the table.</summary>
    public DeploymentType Deployment { get; init; }
    /// <summary>The turns that are played for certain.</summary>
    public int Turns { get; init; } = 6;
    /// <summary>D6 score for one extra turn; 7 for never.</summary>
    public int ExtraTurnOn { get; init; } = 4;
    /// <summary>Victory points needed over the opponent to win rather than draw.</summary>
    public int WinMargin { get; init; } = 1;
    /// <summary>Victory by attrition: units score as many points as they cost, objectives share out the size of the game, and every point needed to win is a tenth of it.</summary>
    public bool Attrition { get; init; }
    /// <summary>Victory points for each enemy unit destroyed.</summary>
    public int PointsPerUnitDestroyed { get; init; }
    /// <summary>Victory points for each objective held at the end.</summary>
    public int PointsPerObjective { get; init; }
    /// <summary>Victory points for each unit in the enemy's zone at the end.</summary>
    public int PointsPerUnitInEnemyZone { get; init; }
    /// <summary>For each unit that left the table over the enemy's edge.</summary>
    public int PointsPerUnitExited { get; init; }
    /// <summary>In the story scenarios one side attacks and the other defends.</summary>
    public int Attacker { get; init; }
    /// <summary>A preparatory bombardment may fall on the defenders before the first turn.</summary>
    public bool Bombardment { get; init; }
    /// <summary>Demolition: D6 score at the end of a turn to blow up the base.</summary>
    public int DemolitionOn { get; init; } = 4;
    /// <summary>Objectives rolled and scattered at the start when the file lists none.</summary>
    public bool RandomObjectives { get; init; }

    /// <summary>One side attacks a defender who is already in position.</summary>
    public bool OneSided => GameTypes.HasAttacker(Victory);
    private bool HalfAndHalf => Victory is VictoryCondition.Manhunt or VictoryCondition.Surrounded;
    /// <summary>Units in reserve may come on from anywhere along the table's edge.</summary>
    public bool ReservesFromAnyEdge => HalfAndHalf;
    /// <summary>Units in reserve may be sent round a flank.</summary>
    public bool AllowsOutflanking => !HalfAndHalf && Victory is not (VictoryCondition.Envelopment or VictoryCondition.LandGrab);

    /// <summary>Whether a side's units come on from the edge in the first turn rather than being set up.</summary>
    public bool ArrivesInFirstWave(int side) => OneSided ? side == Attacker : Victory != VictoryCondition.LandGrab && Deployment != DeploymentType.PreparedPositions;

    /// <summary>The fewest and most units a side may hold in reserve.</summary>
    public (int Min, int Max) ReserveLimits(int side, int units) =>
        Victory == VictoryCondition.Breakthrough ? (0, 0)
        : HalfAndHalf ? side == Attacker ? (units / 2, units / 2) : (units - units / 2, units - units / 2)
        : Deployment == DeploymentType.FogOfWar && !OneSided ? (units / 2, units / 2) : (0, units / 2);
}

/// <summary>A table with its terrain, deployment zones and scenario, as defined in its XML file.</summary>
public sealed class Battlefield
{
    /// <summary>The name shown in the lists.</summary>
    public required string Name { get; init; }
    /// <summary>A few words on the battlefield for the player who chooses it.</summary>
    public string Description { get; init; } = "";
    /// <summary>The name of the ground picture, such as Desert. It only changes how the table looks.</summary>
    public string Map { get; init; } = "Grassland";
    /// <summary>The length of the long edge, in inches.</summary>
    public double Width { get; init; } = 72;
    /// <summary>The length of the short edge, in inches.</summary>
    public double Height { get; init; } = 48;
    /// <summary>The pieces of terrain. Wrecks and smoke are added during the game.</summary>
    public List<Terrain> Terrain { get; init; } = [];
    /// <summary>The markers the game is about.</summary>
    public List<Objective> Objectives { get; init; } = [];
    /// <summary>Deployment zones of side 0 (you) and side 1 (the computer).</summary>
    public required IReadOnlyList<Vec2>[][] Zones { get; init; }
    /// <summary>Radius around the table's centre where nobody deploys (table quarters).</summary>
    public double NeutralCentre { get; init; }
    /// <summary>The game type and its numbers.</summary>
    public required Scenario Scenario { get; init; }

    /// <summary>The battlefield file it was made from.</summary>
    public XElement? Source { get; init; }

    /// <summary>The middle of the table.</summary>
    public Vec2 Centre => new(Width / 2, Height / 2);

    /// <summary>Whether a point lies in a side's deployment zone.</summary>
    public bool InZone(int side, Vec2 p) =>
        p.X >= 0 && p.Y >= 0 && p.X <= Width && p.Y <= Height &&
        p.DistanceTo(Centre) >= NeutralCentre && Zones[side].Any(z => Geo.Contains(z, p));

    /// <summary>Points along the table edge where a side's units come on: the edges of its deployment zone.</summary>
    public IEnumerable<Vec2> EntryPoints(int side) => EdgePoints().Where(p => InZone(side, p));

    /// <summary>Every point along the table's edge.</summary>
    public IEnumerable<Vec2> EdgePoints()
    {
        for (var x = 0.5; x < Width; x++) { yield return new(x, 0.05); yield return new(x, Height - 0.05); }
        for (var y = 0.5; y < Height; y++) { yield return new(0.05, y); yield return new(Width - 0.05, y); }
    }

    /// <summary>The short table edge on a side's left (-1) or right (1), seen from its own zone.</summary>
    public IEnumerable<Vec2> FlankPoints(int side, int flank)
    {
        var bottom = Zones[side].Average(z => Geo.Centroid(z).Y) >= Height / 2;
        var x = bottom == flank < 0 ? 0.05 : Width - 0.05;
        for (var y = 0.5; y < Height; y++) yield return new(x, y);
    }

    /// <summary>Land Grab: the two quarters that belong to nobody at the start.</summary>
    public bool IsNeutralQuarter(Vec2 p) => Enumerable.Range(0, 2).All(side =>
    {
        var home = Geo.Centroid(Zones[side][0]);
        return home.X < Width / 2 != p.X < Width / 2 || home.Y < Height / 2 != p.Y < Height / 2;
    });

    /// <summary>Reads a battlefield file. A mistake in it is reported with the file's name and the line.</summary>
    public static Battlefield Load(string path)
    {
        try { return Read(Xml.Load(path, "Battlefield")); }
        catch (XmlMistakeException ex)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    /// <param name="complete">False for a battlefield still being designed, which may miss objectives.</param>
    public static Battlefield Read(XElement root, bool complete = true)
    {
        double w = root.Number("width", 72), h = root.Number("height", 48);
        if (w is < 24 or > 144 || h is < 24 or > 96) throw Xml.Error(root, "the table must be 24 to 144 inches wide and 24 to 96 deep.");
        var (zones, centre) = ReadZones(root, w, h);
        var field = new Battlefield
        {
            Name = root.Required("name"), Description = root.Element("Description")?.Value.Trim() ?? "", Map = root.Text("map") ?? "Grassland",
            Width = w, Height = h, Zones = zones, NeutralCentre = centre, Scenario = ReadScenario(root), Source = root,
            Terrain = root.Element("Terrain")?.Elements().Select(ReadTerrain).ToList() ?? []
        };
        foreach (var o in root.Element("Objectives")?.Elements("Objective") ?? [])
        {
            var p = new Vec2(o.Number("x"), o.Number("y"));
            if (p.X < 0 || p.Y < 0 || p.X > w || p.Y > h) throw Xml.Error(o, "the objective is off the table.");
            var owner = o.Text("owner") switch
            {
                null => (int?)null, "player" => 0, "computer" => 1,
                var v => throw Xml.Error(o, $"owner=\"{v}\" must be player or computer.")
            };
            var kind = o.Choice<ObjectiveKind>("kind", owner is not null ? ObjectiveKind.Base : field.Scenario.Victory switch
            {
                VictoryCondition.TopSecret => ObjectiveKind.Documents, VictoryCondition.HoldUntilRelieved => ObjectiveKind.Strategic, _ => ObjectiveKind.Position
            });
            if (kind == ObjectiveKind.Base && owner is null) throw Xml.Error(o, "a base needs an owner: player or computer.");
            field.Objectives.Add(new Objective
            {
                Name = o.Text("name") ?? $"Objective {field.Objectives.Count + 1}", Position = p, Owner = owner, Kind = kind,
                HeldBy = field.Scenario.Victory == VictoryCondition.PointDefence ? 1 - field.Scenario.Attacker : null
            });
        }
        if (complete) Check(root, field);
        return field;
    }

    /// <summary>Checks that the battlefield has the objectives and zones that its game type needs.</summary>
    private static void Check(XElement root, Battlefield f)
    {
        var s = f.Scenario;
        var count = f.Objectives.Count;
        if (s.Victory == VictoryCondition.KeyPositions && count == 0 && !s.RandomObjectives)
            throw Xml.Error(root, "KeyPositions needs <Objectives>, or randomObjectives=\"true\" on <Scenario>.");
        if (s.Victory is VictoryCondition.TopSecret or VictoryCondition.HoldUntilRelieved && count != 1)
            throw Xml.Error(root, $"{s.Victory} needs exactly one <Objective>.");
        if (s.Victory == VictoryCondition.Demolition && !(f.Objectives.Any(o => o.Owner == 0) && f.Objectives.Any(o => o.Owner == 1)))
            throw Xml.Error(root, "Demolition needs an <Objective owner=\"player\"> and an <Objective owner=\"computer\">.");
        if (s.Victory == VictoryCondition.PointDefence && count != 3) throw Xml.Error(root, "PointDefence needs three <Objective>s in the defender's zone.");
        if (s.Victory == VictoryCondition.GrandTactical && count == 0) throw Xml.Error(root, "GrandTactical needs <Objectives>.");
        for (var side = 0; side < 2; side++)
            if (!f.EntryPoints(side).Any() && !(s.ReservesFromAnyEdge && side != s.Attacker)) throw Xml.Error(root, "each deployment zone must touch a table edge.");
    }

    /// <summary>Reads the scenario. Points that the file leaves out are the usual ones for the game type.</summary>
    private static Scenario ReadScenario(XElement root)
    {
        var e = root.Element("Scenario") ?? throw Xml.Error(root, "a <Scenario> element is missing.");
        var v = e.Choice<VictoryCondition>("victory");
        var (kill, objective, zone, exit, margin) = v switch
        {
            VictoryCondition.SeekAndDestroy or VictoryCondition.Surrounded => (1, 0, 0, 0, 2),
            VictoryCondition.KillPoints => (1, 0, 0, 0, 1),
            VictoryCondition.KeyPositions => (0, 1, 0, 0, 1),
            VictoryCondition.Breakthrough => (0, 0, 1, 3, 2),
            VictoryCondition.GrandTactical => (1, 3, 1, 3, 2),
            VictoryCondition.Envelopment => (1, 0, 2, 3, 2),
            VictoryCondition.LandGrab => (1, 0, 3, 0, 2),
            _ => (0, 1, 0, 0, 1)
        };
        var s = new Scenario
        {
            Victory = v, Deployment = e.Choice<DeploymentType>("deployment", DeploymentType.PreparedPositions),
            Turns = e.Int("turns", v == VictoryCondition.Manhunt ? 7 : 6), ExtraTurnOn = e.Int("extraTurnOn", 4), WinMargin = e.Int("winMargin", margin),
            PointsPerUnitDestroyed = e.Int("pointsPerUnitDestroyed", kill), PointsPerObjective = e.Int("pointsPerObjective", objective),
            PointsPerUnitInEnemyZone = e.Int("pointsPerUnitInEnemyZone", zone), DemolitionOn = e.Int("demolitionOn", 4),
            Attrition = e.Text("scoring") switch
            {
                null or "victoryPoints" => false, "attrition" => true, _ => throw Xml.Error(e, "scoring must be victoryPoints or attrition.")
            },
            RandomObjectives = e.Flag("randomObjectives"), PointsPerUnitExited = e.Int("pointsPerUnitExited", exit),
            Attacker = e.Text("attacker") switch { null or "player" => 0, "computer" => 1, _ => throw Xml.Error(e, "attacker must be player or computer.") },
            Bombardment = e.Text("bombardment") is null ? v >= VictoryCondition.Envelopment : e.Flag("bombardment")
        };
        if (s.Turns is < 1 or > 20) throw Xml.Error(e, "turns must be 1 to 20.");
        if (s.WinMargin < 1) throw Xml.Error(e, "winMargin must be 1 or more.");
        return s;
    }

    /// <summary>The deployment zones of both sides, and the radius in the middle where nobody deploys.</summary>
    private static (IReadOnlyList<Vec2>[][], double) ReadZones(XElement root, double w, double h)
    {
        static Vec2[] Rect(double x0, double y0, double x1, double y1) => [new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)];
        var e = root.Element("Deployment");
        var depth = e?.Number("depth", 12) ?? 12;
        if (depth <= 0 || depth > h / 2) throw Xml.Error(e!, "depth must be more than 0 and at most half the table.");
        switch (e?.Text("zones") ?? "LongEdges")
        {
            case "LongEdges":
                return ([[Rect(0, h - depth, w, h)], [Rect(0, 0, w, depth)]], 0);
            case "Quarters":
                return ([[Rect(0, h / 2, w / 2, h)], [Rect(w / 2, 0, w, h / 2)]], 12);
            case "Centre":
                // The defender holds the middle, the attacker comes from the long edge
                var middle = Enumerable.Range(0, 24).Select(i => new Vec2(w / 2, h / 2) + Vec2.FromAngle(i * Math.PI / 12, 12)).ToArray();
                var attacker = root.Element("Scenario")?.Text("attacker") == "computer" ? 1 : 0;
                return (attacker == 0 ? [[Rect(0, h - 6, w, h)], [middle]] : [[middle], [Rect(0, 0, w, 6)]], 0);
            case "Custom":
                IReadOnlyList<Vec2>[] Of(string who)
                {
                    var list = e!.Elements("Zone").Where(z => z.Text("side") == who).Select(ReadShape).ToArray();
                    return list.Length > 0 ? list : throw Xml.Error(e, $"Custom zones need a <Zone side=\"{who}\">.");
                }
                return ([Of("player"), Of("computer")], 0);
            case var other:
                throw Xml.Error(e!, $"zones=\"{other}\" must be LongEdges, Quarters, Centre or Custom.");
        }
    }

    /// <summary>One piece of terrain: its kind, its shape, and what the file changes about it.</summary>
    private static Terrain ReadTerrain(XElement e)
    {
        if (!Enum.TryParse<TerrainType>(e.Name.LocalName, true, out var type) || type is TerrainType.Wreck or TerrainType.Smoke)
            throw Xml.Error(e, $"unknown terrain. Use {string.Join(", ", Enum.GetNames<TerrainType>().Where(n => n is not ("Wreck" or "Smoke")))}.");
        var d = Core.Terrain.Defaults(type);
        return new Terrain
        {
            Name = e.Text("name") ?? type.ToString(), Type = type, Shape = ReadShape(e),
            Cover = e.Choice<Cover>("cover", d.Cover), Sight = e.Choice<Sight>("sight", d.Sight),
            Ground = e.Choice<Ground>("ground", d.Ground), AntiTank = type == TerrainType.AntiTankObstacle || e.Flag("antiTank")
        };
    }

    /// <summary>A rectangle (x, y, width, height, optional rotation in degrees), a circle (x, y, radius), or points="x,y x,y ...".</summary>
    public static Vec2[] ReadShape(XElement e)
    {
        if (e.Text("points") is { } text)
        {
            var points = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(pair =>
            {
                var xy = pair.Split(',');
                return xy.Length == 2 && double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                       double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                    ? new Vec2(x, y) : throw Xml.Error(e, $"'{pair}' in points is not x,y.");
            }).ToArray();
            return points.Length >= 3 ? points : throw Xml.Error(e, "points needs at least three corners.");
        }
        double px = e.Number("x"), py = e.Number("y");
        if (e.Text("radius") is not null)
        {
            var r = e.Number("radius");
            if (r <= 0) throw Xml.Error(e, "radius must be more than 0.");
            return Enumerable.Range(0, 16).Select(i => new Vec2(px, py) + Vec2.FromAngle(i * Math.PI / 8, r)).ToArray();
        }
        double w = e.Number("width"), h = e.Number("height");
        if (w <= 0 || h <= 0) throw Xml.Error(e, "width and height must be more than 0.");
        return Geo.Rectangle(new Vec2(px + w / 2, py + h / 2), w, h, e.Number("rotation", 0) * Math.PI / 180);
    }
}
