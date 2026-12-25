using System.Xml.Linq;
using BoltAction.Core;
using Xunit.Abstractions;

namespace BoltAction.Tests;

/// <summary>Any number of points and order dice can be played, not only the usual 1250 points.</summary>
public class BigBattleTests(ITestOutputHelper output)
{
    /// <summary>The platoons of a sample army over and over, until it has so many order dice.</summary>
    internal static string Large(string file, int dice, int points)
    {
        var root = XElement.Load(Path.Combine(FullGameTests.Data, "Armies", file));
        var platoons = root.Elements("Platoon").ToList();
        root.Elements("Platoon").Remove();
        root.SetAttributeValue("pointsLimit", points);
        root.SetAttributeValue("orderDiceLimit", dice);
        for (var n = 1; dice > 0; n++)
            foreach (var p in platoons)
            {
                var copy = new XElement(p);
                copy.SetAttributeValue("name", $"{(string?)p.Attribute("name")} {n}");
                foreach (var u in copy.Elements("Unit").ToList())
                {
                    if (dice-- <= 0) { u.Remove(); continue; }
                    foreach (var a in new[] { "id", "startsIn" }) if (u.Attribute(a) is { } id) id.Value = $"n{n}-{id.Value}";
                }
                if (copy.Elements("Unit").Any()) root.Add(copy);
            }
        return root.ToString();
    }

    [Theory]
    [InlineData("1-Crossroads.xml", 3)]
    [InlineData("11-City-Ruins.xml", 4)]
    public async Task Forty_order_dice_a_side_play_a_whole_game(string field, int seed)
    {
        Army Read(string f) => ArmyFile.Read(XElement.Parse(Large(f, 40, 5000)));
        Army a = Read("US-Infantry.xml"), b = Read("German-Grenadiers.xml");
        Assert.Equal(40, a.Units.Count(u => u.SpotterFor is null));
        Assert.Equal(40, b.Units.Count(u => u.SpotterFor is null));
        Assert.DoesNotContain(a.Warnings, w => w.Contains("limit of 40"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var g = new Game(Battlefield.Load(Path.Combine(FullGameTests.Data, "Battlefields", field)), a, b, new ComputerPlayer(seed), new ComputerPlayer(seed + 1),
            RuleSettings.Load(Path.Combine(FullGameTests.Data, "RuleSettings.xml")), new Dice(seed));
        await g.PlayAsync();
        Assert.True(g.Over);
        output.WriteLine($"{a.Points} against {b.Points} points, {g.Turn} turns, {g.Score(0)} : {g.Score(1)}, {g.Log.Count} events, {clock.Elapsed.TotalSeconds:0.0} s");
    }

    [Fact]
    public void A_whole_platoon_can_be_copied()
    {
        var root = XElement.Load(Path.Combine(FullGameTests.Data, "Armies", "US-Infantry.xml"));
        var before = ArmyFile.Read(root);
        foreach (var p in root.Elements("Platoon").ToList())
            Templates.CopyPlatoon(p);
        var after = ArmyFile.Read(root);
        Assert.Equal(before.Points * 2, after.Points);
        Assert.Equal(before.Units.Count * 2, after.Units.Count);
        Assert.Equal(after.Units.Count, after.Units.Select(u => u.Id).Distinct().Count());
        Assert.Equal(before.Units.Count(u => u.StartsIn is not null) * 2, after.Units.Count(u => u.StartsIn is not null));
    }
}
