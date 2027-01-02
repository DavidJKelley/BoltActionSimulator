using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Match files: what was played comes back as it was, without anything that players typed.</summary>
public class MatchFileTests
{
    private static readonly IReadOnlyList<Book> Books = Book.LoadAll(Path.Combine(FullGameTests.Data, "Books"));
    private static readonly string[] Played = ["person", "computer (Hard)"];
    private static readonly DateOnly Day = new(2027, 1, 2);

    private static async Task<Replay> Play(string field, string a, string b, int seed, Action<XElement>? change = null, VictoryCondition? type = null, string? map = null)
    {
        XElement Army(string file)
        {
            var x = XElement.Load(Path.Combine(FullGameTests.Data, "Armies", file + ".xml"));
            change?.Invoke(x);
            return x;
        }
        var table = XElement.Parse(GameTypes.Set(File.ReadAllText(Path.Combine(FullGameTests.Data, "Battlefields", field + ".xml")), type));
        if (map is not null) table.SetAttributeValue("map", map);
        Replay r = null!;
        var g = new Game(Battlefield.Read(table), ArmyFile.Read(Army(a)), ArmyFile.Read(Army(b)),
            new ComputerPlayer(seed, Skill.Normal), new ComputerPlayer(seed + 1, Skill.Normal), new RuleSettings { MedicRoll = 5 }, new Dice(seed), e => { r.Add(e); return Task.CompletedTask; });
        r = new(g);
        await g.PlayAsync();
        return r;
    }

    [Theory]
    [InlineData("1-Crossroads", "US-Infantry", "German-Grenadiers", null)]
    [InlineData("11-City-Ruins", "Soviet-Guards", "Romanian-Army", VictoryCondition.TopSecret)]
    [InlineData("7-Desert-Pass", "British-Infantry", "Italian-Bersaglieri", VictoryCondition.Manhunt)]
    public async Task AMatchComesBackAsItWasPlayed(string field, string a, string b, VictoryCondition? type)
    {
        var played = await Play(field, a, b, 5, type: type);
        var path = Path.GetTempFileName();
        try
        {
            MatchFile.Write(played, 1, Played, "abc", Day, Books).Save(path);
            Assert.InRange(new FileInfo(path).Length, 10_000, 5_000_000);
            var m = MatchFile.Load(path);
            var (g, old) = (m.Replay.Game, played.Game);
            Assert.Equal(("abc", Day, 1, old.Winner, old.Turn, true, old.Armies[0].Points, old.Field.Scenario.Victory, 5), (m.Game, m.Day, m.Side, g.Winner, g.Turn, g.Over, g.Armies[0].Points, g.Field.Scenario.Victory, g.Settings.MedicRoll));
            Assert.Equal(Played, m.Played);
            Assert.Equal(old.Field.Objectives.Count, g.Field.Objectives.Count);
            Assert.Equal(played.Moments.Count, m.Replay.Moments.Count);
            foreach (var (x, y) in played.Moments.Zip(m.Replay.Moments))
            {
                Assert.Equal((x.Turn, x.LastTurn, x.Event.Kind), (y.Turn, y.LastTurn, y.Event.Kind));
                Assert.Equal(x.Scores, y.Scores);
                Assert.Equal(x.Event.Actor is { } u ? old.Units.IndexOf(u) : -1, y.Event.Actor is { } v ? g.Units.IndexOf(v) : -1);
                Assert.Equal(x.Terrain.Select(t => (t.Type, t.Burning)), y.Terrain.Select(t => (t.Type, t.Burning)));
                foreach (var (p, q) in x.Units.Zip(y.Units))
                {
                    Assert.Equal((p.Place, p.Order, p.Pins, p.Gone, p.Destroyed, p.Mounted, p.Men.Length, p.Building is null), (q.Place, q.Order, q.Pins, q.Gone, q.Destroyed, q.Mounted, q.Men.Length, q.Building is null));
                    Assert.True(p.At.DistanceTo(q.At) < 0.02 && p.Men.Zip(q.Men).All(z => z.First.At.DistanceTo(z.Second.At) < 0.02));
                }
            }
            foreach (var (x, y) in old.Units.Zip(g.Units)) Assert.Equal((old.Records[x].Shots, old.Records[x].EndedOnTurn), (g.Records[y].Shots, g.Records[y].EndedOnTurn));
            Assert.Equal(old.Field.Map, g.Field.Map);
            // The armies and the battlefield in it can be played
            await new Game(Battlefield.Read(g.Field.Source!), ArmyFile.Read(g.Armies[0].Source!), ArmyFile.Read(g.Armies[1].Source!), new ComputerPlayer(1, Skill.Easy), new ComputerPlayer(2, Skill.Easy), new(), new Dice(1)).PlayAsync();
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task NamesThatPlayersTypedAreLeftOut()
    {
        var r = await Play("1-Crossroads", "US-Infantry", "German-Grenadiers", 7, x =>
        {
            x.SetAttributeValue("name", "Zebedee's finest");
            x.SetAttributeValue("nation", "Zebedee land");
            x.SetAttributeValue("zebedee", "x");
            x.SetAttributeValue("rules", x.Attribute("rules")!.Value + ", ZebedeeRule");
            x.AddFirst(new XComment("by Zebedee"), new XElement("Weapons", new XElement("Weapon", new XAttribute("id", "ZebedeeGun"), new XAttribute("name", "Zebedee's gun"), new XAttribute("basedOn", "Rifle"))));
            foreach (var p in x.Elements("Platoon")) p.SetAttributeValue("name", "Zebedee platoon " + p.ElementsBeforeSelf().Count());
            var n = 0;
            foreach (var u in x.Descendants("Unit").ToList())
            {
                u.SetAttributeValue("name", $"Zebedee {++n}");
                u.SetAttributeValue("id", "zebedee" + n);
                if (n % 3 == 0) u.SetAttributeValue("entry", "usa/zebedee");
            }
            foreach (var m in x.Descendants("Model")) { m.SetAttributeValue("name", "Zebedee"); if ((string?)m.Attribute("weapon") == "Rifle") m.SetAttributeValue("weapon", "zebedeegun"); }
        }, map: "Zebedee meadow");
        var file = MatchFile.Write(r, 0, Played, "abc", Day, Books);
        Assert.DoesNotContain("zebedee", file.ToString(), StringComparison.OrdinalIgnoreCase);
        var g = MatchFile.Read(file.Root!).Replay.Game;
        Assert.Equal(("United States", "Germany"), (g.Armies[0].Name, g.Armies[1].Name));
        Assert.Contains(file.Descendants("Event"), e => e.Attribute("text")!.Value.Contains("Own weapon") || e.Attribute("text")!.Value.Contains("Medic"));
    }

    [Fact]
    public async Task ADamagedFileIsReportedAndNeverCrashes()
    {
        var root = MatchFile.Write(await Play("1-Crossroads", "US-Infantry", "German-Grenadiers", 5), 0, Played, "abc", Day, Books).Root!;
        void Bad(Action<XElement> damage)
        {
            var x = new XElement(root);
            damage(x);
            Assert.Throws<InvalidDataException>(() => MatchFile.Read(x));
        }
        Bad(x => x.Name = "Army");
        Bad(x => x.SetAttributeValue("format", MatchFile.Format + 1));
        foreach (var part in new[] { "Army", "Battlefield", "RuleSettings", "Result", "Turn" }) Bad(x => x.Elements(part).Remove());
        XElement First(XElement x) => x.Descendants("Event").First();
        Bad(x => First(x).Elements("Unit").First().Remove());
        Bad(x => First(x).SetAttributeValue("scores", "1 2"));
        Bad(x => First(x).SetAttributeValue("unit", 999));
        Bad(x => First(x).SetAttributeValue("kind", "Dance"));
        foreach (var (name, value) in new[] { ("x", "NaN"), ("x", "99999"), ("men", "0:1"), ("men", "99:1,1"), ("men", "0:a,b"), ("n", "-1"), ("building", "999") }) Bad(x => First(x).Elements("Unit").First().SetAttributeValue(name, value));

        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<!DOCTYPE Match [<!ENTITY a \"b\">]><Match>&a;</Match>");
            Assert.Throws<InvalidDataException>(() => MatchFile.Load(path));
        }
        finally { File.Delete(path); }
    }
}
