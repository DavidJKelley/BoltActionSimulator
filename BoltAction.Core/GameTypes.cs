using System.Globalization;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>The game types of the rulebook, what each is about, and how to set one up on any battlefield.</summary>
public static class GameTypes
{
    /// <summary>Every game type, in the order of the lists.</summary>
    public static IReadOnlyList<VictoryCondition> All { get; } = Enum.GetValues<VictoryCondition>();

    /// <summary>The rulebook's story scenarios, most with an attacker and a defender; the others give both sides the same task.</summary>
    public static bool IsStory(VictoryCondition v) => v >= VictoryCondition.Envelopment;

    /// <summary>One of the two sides attacks, the other is in position.</summary>
    public static bool HasAttacker(VictoryCondition v) => v is VictoryCondition.Envelopment or VictoryCondition.Manhunt or VictoryCondition.PointDefence or VictoryCondition.Surrounded;

    /// <summary>The name of a game type.</summary>
    public static string Name(VictoryCondition v) => v switch
    {
        VictoryCondition.SeekAndDestroy => "Seek and Destroy", VictoryCondition.KillPoints => "Kill Points", VictoryCondition.KeyPositions => "Key Positions",
        VictoryCondition.TopSecret => "Top Secret", VictoryCondition.HoldUntilRelieved => "Hold Until Relieved", VictoryCondition.GrandTactical => "Grand Tactical",
        VictoryCondition.PointDefence => "Point Defence", VictoryCondition.LandGrab => "Land Grab", _ => v.ToString()
    };

    /// <summary>What wins the game, in a sentence or two.</summary>
    public static string Goal(VictoryCondition v) => v switch
    {
        VictoryCondition.SeekAndDestroy => "A victory point for every enemy unit destroyed, whatever it cost.",
        VictoryCondition.KillPoints => "Destroy more enemy units than you lose. Every unit is one kill point, whatever it cost, and one more than the enemy is enough to win.",
        VictoryCondition.KeyPositions => "Hold more objectives than the enemy at the end. Infantry or artillery takes one within 3\" of it, with no enemy that close.",
        VictoryCondition.Breakthrough => "Get units into the enemy's zone (1 victory point each) or off his table edge (3 each).",
        VictoryCondition.TopSecret => "Infantry must pick up the documents in the middle and carry them to its own table edge. That wins at once.",
        VictoryCondition.Demolition => "Blow up the enemy's base and guard your own. Infantry or artillery within 3\" of it rolls 4+ at the end of a turn. That wins at once.",
        VictoryCondition.HoldUntilRelieved => "Hold the one objective in the middle at the end, with no enemy near it.",
        VictoryCondition.GrandTactical => "Everything at once: positions, the strategic objective, documents, bases, breaking through and units destroyed.",
        VictoryCondition.Envelopment => "The attacker scores for units that reach the defender's zone (2) or leave over his edge (3), and 1 for each unit destroyed. The defender scores 2 for each unit destroyed.",
        VictoryCondition.Manhunt => "The attacker must catch the defender's highest officer in an assault. If he dies any other way, the game is a draw.",
        VictoryCondition.PointDefence => "The defender starts with three objectives. The attacker needs two of them to win, and one for a draw.",
        VictoryCondition.LandGrab => "Units in the enemy's quarter score 3, units in the two empty quarters 1, and every unit destroyed 1.",
        _ => "The defender is in the middle with the enemy all round. A victory point for every unit destroyed."
    };

    /// <summary>The rulebook's roll of a die for one of its six battle scenarios.</summary>
    public static VictoryCondition Roll(Random dice) => dice.Next(1, 7) switch
    {
        1 => VictoryCondition.SeekAndDestroy, 2 => VictoryCondition.KeyPositions, 3 => VictoryCondition.Breakthrough,
        4 => VictoryCondition.TopSecret, 5 => VictoryCondition.Demolition, _ => VictoryCondition.HoldUntilRelieved
    };

    /// <summary>The game type of a battlefield file, or null when it has none.</summary>
    private static VictoryCondition? Of(XElement root) =>
        Enum.TryParse<VictoryCondition>((string?)root.Element("Scenario")?.Attribute("victory"), true, out var v) ? v : null;

    /// <summary>A battlefield file's text with another game type on it; null leaves it as it is.</summary>
    public static string Set(string xml, VictoryCondition? type)
    {
        if (type is not { } v) return xml;
        var root = XElement.Parse(xml);
        if (Of(root) == v) return xml;
        Set(root, v);
        return root.ToString();
    }

    /// <summary>
    /// Changes the game type of a battlefield. The points become those of the type, and the objectives and deployment zones it needs
    /// are put where the rulebook has them; what fits already stays. The terrain is not touched.
    /// </summary>
    public static void Set(XElement root, VictoryCondition v)
    {
        var before = Of(root);
        XElement Section(string name)
        {
            if (root.Element(name) is not { } e) root.Add(e = new XElement(name));
            return e;
        }
        XElement s = Section("Scenario"), zones = Section("Deployment"), list = Section("Objectives");
        foreach (var a in new[] { "winMargin", "scoring", "pointsPerUnitDestroyed", "pointsPerObjective", "pointsPerUnitInEnemyZone", "pointsPerUnitExited", "demolitionOn", "randomObjectives", "bombardment" })
            s.SetAttributeValue(a, null);
        s.SetAttributeValue("victory", v.ToString());
        if (v == VictoryCondition.Manhunt) s.SetAttributeValue("turns", 7);
        else if (before == VictoryCondition.Manhunt) s.SetAttributeValue("turns", 6);
        s.SetAttributeValue("attacker", HasAttacker(v) ? (string?)s.Attribute("attacker") ?? "player" : null);
        // Nobody may be held back in a breakthrough
        if (v == VictoryCondition.Breakthrough && (string?)s.Attribute("deployment") == "FogOfWar") s.SetAttributeValue("deployment", "MeetingEngagement");

        void Zones(string kind)
        {
            zones.RemoveNodes();
            zones.SetAttributeValue("zones", kind);
            zones.SetAttributeValue("depth", kind == "LongEdges" ? 12 : null);
        }
        var laid = (string?)zones.Attribute("zones") ?? "LongEdges";
        var depth = double.TryParse((string?)zones.Attribute("depth") ?? "12", NumberStyles.Float, CultureInfo.InvariantCulture, out var inches) ? inches : 12;
        if (v == VictoryCondition.LandGrab) { if (laid != "Quarters") Zones("Quarters"); }
        else if (v == VictoryCondition.Surrounded) { if (laid != "Centre") Zones("Centre"); }
        else if (laid == "Centre" || HasAttacker(v) && laid == "Quarters" || v == VictoryCondition.PointDefence && laid == "LongEdges" && depth < 10) Zones("LongEdges");

        // Without its objectives the battlefield can be read whatever it still lacks
        var old = list.Elements("Objective").ToList();
        list.RemoveNodes();
        var f = Battlefield.Read(root, complete: false);
        if (Enumerable.Range(0, 2).Any(side => !f.EntryPoints(side).Any()) && laid == "Custom" && v != VictoryCondition.Surrounded)
        {
            Zones("LongEdges");
            f = Battlefield.Read(root, complete: false);
        }

        Vec2 At(XElement o) => new(o.Number("x"), o.Number("y"));
        void Put(string name, Vec2 p, string? owner = null, ObjectiveKind? kind = null) => list.Add(new XElement("Objective", new XAttribute("name", name),
            new XAttribute("x", Math.Round(p.X, 1)), new XAttribute("y", Math.Round(p.Y, 1)),
            owner is null ? null : new XAttribute("owner", owner), kind is null ? null : new XAttribute("kind", kind)));
        // The nearest place to where it belongs that men can reach
        Vec2 Spot(Vec2 wanted, Func<Vec2, bool>? ok = null)
        {
            for (var r = 0.0; r < Math.Max(f.Width, f.Height); r += 1)
                for (var i = 0; i < (r == 0 ? 1 : 16); i++)
                {
                    var p = wanted + Vec2.FromAngle(i * Math.PI / 8, r);
                    if (p.X < 1 || p.Y < 1 || p.X > f.Width - 1 || p.Y > f.Height - 1 || f.Terrain.Any(t => t.Ground == Ground.Impassable && t.Contains(p))) continue;
                    if (ok is null || ok(p)) return p;
                }
            return wanted;
        }
        void Base(int side, string name, string owner)
        {
            var home = Geo.Centroid(f.Zones[side][0]);
            Put(name, Spot(home, p => f.InZone(side, p) && Math.Abs(p.Y - f.Height / 2) <= 20), owner);
        }
        // Ground that was there to be taken and belongs to nobody
        var ground = before is VictoryCondition.PointDefence ? [] : old.Where(o => o.Attribute("owner") is null && (string?)o.Attribute("kind") is null or "Position").ToList();
        var middle = ground.FirstOrDefault(o => At(o).DistanceTo(f.Centre) <= 4);

        switch (v)
        {
            case VictoryCondition.KeyPositions:
                if (ground.Count >= 3) list.Add(ground); else s.SetAttributeValue("randomObjectives", "true");
                break;
            case VictoryCondition.HoldUntilRelieved:
                Put(before != VictoryCondition.TopSecret && middle is not null ? (string?)middle.Attribute("name") ?? "Strategic objective" : "Strategic objective", middle is null ? Spot(f.Centre) : At(middle));
                break;
            case VictoryCondition.TopSecret:
                Put("Documents", Spot(f.Centre));
                break;
            case VictoryCondition.Demolition:
                Base(0, "Your base", "player");
                Base(1, "Enemy base", "computer");
                break;
            case VictoryCondition.PointDefence:
                var defender = (string?)s.Attribute("attacker") == "computer" ? 0 : 1;
                var held = new List<Vec2>();
                var apart = Math.Min(24, f.Width / 3);
                foreach (var x in new[] { 1 / 6.0, 0.5, 5 / 6.0 })
                {
                    held.Add(Spot(new(f.Width * x, Geo.Centroid(f.Zones[defender][0]).Y),
                        p => f.InZone(defender, p) && p.Y >= 6 && p.Y <= f.Height - 6 && held.All(h => h.DistanceTo(p) >= apart - 0.01)));
                    Put(new[] { "Left post", "Middle post", "Right post" }[held.Count - 1], held[^1]);
                }
                break;
            case VictoryCondition.GrandTactical:
                var positions = ground.Where(o => o != middle).ToList();
                if (positions.Count >= 3) list.Add(positions);
                else
                    foreach (var (x, y) in new[] { (1 / 6.0, 0.5), (0.36, 0.22), (0.64, 0.22), (0.64, 0.78), (0.36, 0.78), (5 / 6.0, 0.5) })
                        Put($"Position {list.Elements().Count() + 1}", Spot(new(f.Width * x, f.Height * y)));
                Put("Strategic objective", Spot(f.Centre + new Vec2(-2, 0)), kind: ObjectiveKind.Strategic);
                Put("Documents", Spot(f.Centre + new Vec2(2, 0)), kind: ObjectiveKind.Documents);
                Base(0, "Your base", "player");
                Base(1, "Enemy base", "computer");
                break;
        }
    }
}
