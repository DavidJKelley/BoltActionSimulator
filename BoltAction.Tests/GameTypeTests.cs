using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>The rulebook's game types on every battlefield, and victory points beside kill points.</summary>
public class GameTypeTests
{
    private static string In(params string[] path) => Path.Combine([AppContext.BaseDirectory, "Data", .. path]);
    private static string[] Fields => Directory.GetFiles(In("Battlefields"), "*.xml");

    public static TheoryData<VictoryCondition> Types => [.. GameTypes.All];

    private static async Task<Game> Play(XElement field, int seed = 5)
    {
        var g = new Game(Battlefield.Read(field), ArmyFile.Load(In("Armies", "US-Infantry.xml")), ArmyFile.Load(In("Armies", "German-Grenadiers.xml")),
            new ComputerPlayer(seed), new ComputerPlayer(seed + 1), RuleSettings.Load(In("RuleSettings.xml")), new Dice(seed));
        await g.PlayAsync();
        return g;
    }

    [Theory, MemberData(nameof(Types))]
    public void EveryTypeFitsEveryBattlefield(VictoryCondition type)
    {
        foreach (var path in Fields)
        {
            var before = XElement.Parse(File.ReadAllText(path));
            var root = XElement.Parse(GameTypes.Set(before.ToString(), type));
            var f = Battlefield.Read(root);
            Assert.Equal(type, f.Scenario.Victory);
            Assert.Equal(before.Element("Terrain")!.ToString(), root.Element("Terrain")!.ToString());
            Assert.All(f.Objectives, o => Assert.DoesNotContain(f.Terrain, t => t.Ground == Ground.Impassable && t.Contains(o.Position)));
            if (type == VictoryCondition.PointDefence)
            {
                Assert.Equal(3, f.Objectives.Count);
                Assert.All(f.Objectives, o => Assert.True(f.InZone(1 - f.Scenario.Attacker, o.Position)));
                Assert.All(f.Objectives, o => Assert.All(f.Objectives.Where(x => x != o), x => Assert.True(x.Position.DistanceTo(o.Position) >= 23.9)));
            }
            if (type == VictoryCondition.Demolition) Assert.All(f.Objectives, o => Assert.True(f.InZone(o.Owner!.Value, o.Position)));
        }
    }

    [Fact]
    public void TypesCanBeChangedOneAfterTheOther()
    {
        foreach (var path in Fields)
        {
            var root = XElement.Parse(File.ReadAllText(path));
            foreach (var type in GameTypes.All.Concat(GameTypes.All.Reverse())) { GameTypes.Set(root, type); Battlefield.Read(root); }
        }
    }

    [Fact]
    public void ABattlefieldKeepsItsOwnTypeAsItIs()
    {
        var xml = File.ReadAllText(In("Battlefields", "1-Crossroads.xml"));
        Assert.Same(xml, GameTypes.Set(xml, null));
        Assert.Same(xml, GameTypes.Set(xml, VictoryCondition.KeyPositions));
    }

    [Theory, MemberData(nameof(Types))]
    public async Task EveryTypeIsPlayedToItsEnd(VictoryCondition type)
    {
        var root = XElement.Parse(File.ReadAllText(In("Battlefields", "2-Hedgerows.xml")));
        GameTypes.Set(root, type);
        var g = await Play(root);
        Assert.True(g.Over);
        for (var side = 0; side < 2; side++)
        {
            var killed = g.Units.Where(u => u.Side != side && u.Destroyed && u.Counts).ToList();
            Assert.Equal(killed.Sum(u => u.Points), g.PointsDestroyed(side));
            Assert.Equal(killed.Count, g.KillPoints(side));
        }
        Assert.Contains("kill points", g.Log[^1].Text);
        Assert.Contains("ictory points", g.Log[^1].Text);
        if (type is VictoryCondition.KillPoints)
        {
            Assert.Equal((g.KillPoints(0), g.KillPoints(1)), (g.Score(0), g.Score(1)));
            var lead = g.KillPoints(0) - g.KillPoints(1);
            Assert.Equal(lead == 0 ? null : lead > 0 ? 0 : 1, g.Winner);
        }
        if (type is VictoryCondition.KeyPositions) Assert.Equal(g.Field.Objectives.Count(o => o.HeldBy == 0), g.Score(0));
        if (type is VictoryCondition.Manhunt or VictoryCondition.TopSecret or VictoryCondition.Demolition && g.Winner is { } w) Assert.True(g.Score(w) >= g.Score(1 - w));
    }

    [Fact]
    public async Task ObjectivesShareOutTheSizeOfTheGameByAttrition()
    {
        var root = XElement.Parse(File.ReadAllText(In("Battlefields", "1-Crossroads.xml")));
        root.Element("Scenario")!.SetAttributeValue("scoring", "attrition");
        var g = await Play(root);
        var size = g.Armies.Max(a => a.Points);
        Assert.Equal(g.Field.Objectives.Count(o => o.HeldBy == 0) * (size / 5), g.Score(0));
        Assert.Equal(size / 10, g.LeadToWin);
        root.Element("Scenario")!.SetAttributeValue("scoring", "applause");
        Assert.ThrowsAny<Exception>(() => Battlefield.Read(root));
    }

    [Fact]
    public async Task ASimulationPlaysTheChosenTypeAndReportsBothScores()
    {
        string first = In("Armies", "US-Infantry.xml"), second = In("Armies", "German-Grenadiers.xml");
        var setup = new SimulationSetup(first, second, [In("Battlefields", "1-Crossroads.xml")], In("RuleSettings.xml"), 2, 3) { GameType = VictoryCondition.SeekAndDestroy };
        var games = await Simulation.Run(setup);
        Assert.All(games, g => Assert.Equal(VictoryCondition.SeekAndDestroy, g.GameType));
        var analysis = new Analysis(setup, ArmyFile.Load(first), ArmyFile.Load(second), games);
        Assert.Contains("Kill points,Points", analysis.ToCsv().Split('\n')[0]);
        Assert.All(games, g => Assert.Equal(g.Total(0), g.KillPoints[0]));
        var replay = Simulation.Replay(setup, 2, _ => Task.CompletedTask);
        await replay.PlayAsync();
        // The armies have swapped sides in the second game
        Assert.Equal(games[1].Points, new[] { replay.PointsDestroyed(1), replay.PointsDestroyed(0) });
        Assert.Equal(games[1].KillPoints, new[] { replay.KillPoints(1), replay.KillPoints(0) });
    }

    [Fact]
    public void UnitsAreKnownByWhatTheyAre()
    {
        var us = ArmyFile.Load(In("Armies", "US-Infantry.xml")).Units;
        UnitKind Kind(string name) => us.First(u => u.Name.StartsWith(name)).Kind;
        Assert.Equal(UnitKind.Officer, Kind("Platoon Commander"));
        Assert.Equal(UnitKind.Infantry, Kind("US Army Rifle Squad"));
        Assert.Equal(UnitKind.MachineGun, Kind("Medium Machine Gun"));
        Assert.Equal(UnitKind.Mortar, Kind("Medium Mortar Team (M1)"));
        Assert.Equal(UnitKind.AntiTankTeam, Kind("Bazooka"));
        Assert.Equal(UnitKind.AntiTankGun, Kind("37mm"));
        Assert.Equal(UnitKind.Tank, Kind("M4 Sherman"));
        Assert.Equal(UnitKind.Medic, Kind("Medic"));
        // Every slot of the army books that has a symbol of its own gets it
        foreach (var u in Directory.GetFiles(In("Armies"), "*.xml").SelectMany(f => ArmyFile.Load(f).Units))
            Assert.Equal(u.Slot switch { "AntiTank" => UnitKind.AntiTankTeam, "Sniper" => UnitKind.Sniper, "MachineGun" => UnitKind.MachineGun, "Mortar" => UnitKind.Mortar, "Medic" => UnitKind.Medic, "Commander" => UnitKind.Officer, "ArmouredCar" => UnitKind.ArmouredCar, _ => u.Kind }, u.Kind);
    }
}
