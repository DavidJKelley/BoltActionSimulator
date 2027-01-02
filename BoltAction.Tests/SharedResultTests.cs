using System.Xml.Linq;
using BoltAction.App;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>The record of a game that a player agreed to share, and that nothing is kept without that.</summary>
[Collection("Settings file")]
public class SharedResultTests
{
    private static readonly IReadOnlyList<Book> Books = Book.LoadAll(Path.Combine(FullGameTests.Data, "Books"));

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static async Task<Game> Play(Action<XElement>? change = null)
    {
        XElement Army(string file)
        {
            var x = XElement.Load(Path.Combine(FullGameTests.Data, "Armies", file));
            change?.Invoke(x);
            return x;
        }
        var g = new Game(Battlefield.Load(Path.Combine(FullGameTests.Data, "Battlefields", "1-Crossroads.xml")), ArmyFile.Read(Army("US-Infantry.xml")), ArmyFile.Read(Army("German-Grenadiers.xml")),
            new ComputerPlayer(5, Skill.Normal), new ComputerPlayer(6, Skill.Normal), RuleSettings.Load(Path.Combine(FullGameTests.Data, "RuleSettings.xml")), new Dice(5));
        await g.PlayAsync();
        return g;
    }

    [Fact]
    public async Task ARecordTellsTheResultFromThePlayersSide()
    {
        var g = await Play();
        var day = new DateOnly(2027, 1, 2);
        var (a, b) = (SharedResult.Of(g, 0, Books, Skill.Hard, false, SharedResult.NewCode(null), day), SharedResult.Of(g, 1, Books, Skill.Hard, true, SharedResult.NewCode(null), day));
        Assert.Equal(("usa", "germany"), (a.Mine.Nation, a.Enemy.Nation));
        Assert.Equal((g.Score(0), g.KillPoints(1), g.Armies[0].Points), (a.Mine.VictoryPoints, a.Enemy.KillPoints, a.Mine.Points));
        Assert.Equal(2, (int)a.Outcome + (int)b.Outcome);
        Assert.Equal(g.Winner switch { 0 => SharedOutcome.Won, 1 => SharedOutcome.Lost, _ => SharedOutcome.Draw }, a.Outcome);
        Assert.Equal((day, false, g.Turn, 0, 1), (a.Day, a.HouseRules, a.Turns, a.Side, b.Side));
        Assert.NotEqual(a.Game, b.Game);
        Assert.Equal(a.Mine.OrderDice, a.Mine.Units!.Length);
        Assert.All(a.Mine.Units, u => Assert.StartsWith("usa/", u.Entry));
        Assert.Contains(a.Mine.Units.Concat(a.Enemy.Units!), u => u.Destroyed > 0);
        Assert.Equal(a.ToJson(), SharedResult.FromJson(a.ToJson())!.ToJson());
        Assert.Null(SharedResult.FromJson("{ nonsense"));
    }

    [Fact]
    public async Task NothingThePlayerTypedIsInARecord()
    {
        const string typed = "Zebedee";
        var g = await Play(x =>
        {
            foreach (var a in new[] { "name", "nation", "force" }) x.SetAttributeValue(a, typed);
            x.SetAttributeValue("book", typed);
            foreach (var p in x.Elements("Platoon")) p.SetAttributeValue("name", typed + p.ElementsBeforeSelf().Count());
            var i = 0;
            foreach (var u in x.Descendants("Unit")) { u.SetAttributeValue("name", typed); if (i++ % 2 == 0) u.SetAttributeValue("entry", "usa/" + typed); }
            foreach (var m in x.Descendants("Model")) m.SetAttributeValue("name", typed);
        });
        var r = SharedResult.Of(g, 0, Books, null, false, SharedResult.NewCode("match-7"), Today);
        Assert.DoesNotContain(typed, r.ToJson(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("match-7", r.ToJson());
        Assert.Null(r.Mine.Nation);
        Assert.Contains(r.Mine.Units!, u => u.Entry is null);
    }

    [Fact]
    public async Task AnOnlineGameIsNamedAlikeByBothAndLeavesOutTheOthersUnits()
    {
        var g = await Play();
        var (a, b) = (SharedResult.Of(g, 0, Books, null, false, SharedResult.NewCode("m1"), Today), SharedResult.Of(g, 1, Books, null, false, SharedResult.NewCode("m1"), Today));
        Assert.Equal(a.Game, b.Game);
        Assert.NotEqual(a.Game, SharedResult.Of(g, 0, Books, null, false, SharedResult.NewCode("m2"), Today).Game);
        Assert.NotNull(a.Mine.Units);
        Assert.Null(a.Enemy.Units);
        Assert.Equal("germany", a.Enemy.Nation);
    }

    [Fact]
    public void ChangedRuleValuesAreNoticed()
    {
        Assert.True(RuleSettings.Load(Path.Combine(FullGameTests.Data, "RuleSettings.xml")).AreUsual());
        Assert.False(new RuleSettings { MedicRoll = 5 }.AreUsual());
    }

    [Fact]
    public async Task ResultsAreKeptOnlyAfterThePlayerAgreed()
    {
        var (oldPath, old) = (AppSettings.FilePath, AppSettings.Current);
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            AppSettings.FilePath = Path.Combine(folder, "settings.json");
            AppSettings.Current = AppSettings.Load();
            var g = await Play();
            SharedResult Make() => SharedResult.Of(g, 0, Books, Skill.Hard, false, SharedResult.NewCode(null), Today);

            Assert.False(ResultSharing.On);
            ResultSharing.Keep(() => throw new InvalidOperationException("No record may be made."));
            Assert.False(Directory.Exists(ResultSharing.Folder));

            ResultSharing.Agree(new("https://example.test/"));
            Assert.True(AppSettings.Load().SharingTerms == ResultSharing.Terms);
            ResultSharing.Keep(Make);
            ResultSharing.Keep(Make);
            Assert.Equal(2, ResultSharing.Waiting().Count);
            Assert.NotNull(SharedResult.FromJson(File.ReadAllText(ResultSharing.Waiting()[0])));

            // Somebody who agreed to an older text has not agreed to this one
            AppSettings.Current.SharingTerms = ResultSharing.Terms - 1;
            Assert.False(ResultSharing.On);

            AppSettings.Current.SharingTerms = ResultSharing.Terms;

            // A server that is not there: the results wait, and nothing fails
            ResultSharing.Agree(new("http://127.0.0.1:9/"));
            await ResultSharing.Send();
            Assert.Equal(2, ResultSharing.Waiting().Count);

            // A server that is there takes them, and nothing waits any more
            var app = BoltAction.Api.Program.Build(["--urls", "http://127.0.0.1:0", "--StoreFolder", Path.Combine(folder, "api"), "--Logging:LogLevel:Default", "Error"]);
            await app.StartAsync();
            try
            {
                ResultSharing.Agree(new(app.Urls.First()));
                await ResultSharing.Send();
                Assert.Empty(ResultSharing.Waiting());
                using var client = new BoltAction.Core.Online.OnlineClient(new(AppSettings.Current.SharingServer));
                var totals = await client.Totals();
                Assert.Equal((2, 2), (totals.Games, totals.Counted));
                Assert.Equal(["germany", "usa"], totals.Nations.Select(n => n.Nation));
            }
            finally { await app.StopAsync(); await app.DisposeAsync(); }

            ResultSharing.Keep(Make);
            ResultSharing.Stop();
            Assert.Empty(ResultSharing.Waiting());
            Assert.Equal(0, AppSettings.Load().SharingTerms);
        }
        finally
        {
            (AppSettings.FilePath, AppSettings.Current) = (oldPath, old);
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task TheServerAddsUpAndGivesSingleGamesOnlyForTheKey()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var g = await Play();
            BoltAction.Api.Store Kept() => new(folder, Microsoft.Extensions.Logging.Abstractions.NullLogger<BoltAction.Api.Store>.Instance);
            var pool = new BoltAction.Api.ResultPool(Kept(), "secret");
            var (a, b) = (SharedResult.Of(g, 0, Books, null, false, SharedResult.NewCode("m1"), Today), SharedResult.Of(g, 1, Books, null, false, SharedResult.NewCode("m1"), Today));
            // Both players share the same game, one of them twice
            foreach (var r in new[] { a, b, a }) pool.Add(r.ToJson());
            pool.Add((a with { Game = SharedResult.NewCode(null), HouseRules = true }).ToJson());
            var totals = pool.Totals();
            Assert.Equal((2, 1), (totals.Games, totals.Counted));
            Assert.All(totals.Nations, n => Assert.Equal((1, 1), (n.Games, n.Won + n.Draw + n.Lost)));
            Assert.Equal(totals.Nations.Sum(n => n.Won), totals.Nations.Sum(n => n.Lost));
            Assert.Equal(g.Winner switch { 0 => "usa", 1 => "germany", _ => null }, totals.Nations.FirstOrDefault(n => n.Won == 1)?.Nation);

            Assert.Equal(3, pool.All("Bearer secret").Length);
            Assert.Equal(401, Assert.Throws<BoltAction.Api.Refused>(() => pool.All("Bearer wrong")).Status);
            Assert.Equal(401, Assert.Throws<BoltAction.Api.Refused>(() => pool.All(null)).Status);
            Assert.Equal(404, Assert.Throws<BoltAction.Api.Refused>(() => new BoltAction.Api.ResultPool(Kept(), null).All("Bearer secret")).Status);
            Assert.Equal(3, new BoltAction.Api.ResultPool(Kept(), "secret").All("Bearer secret").Length);

            // Nothing that could be somebody's words gets in
            foreach (var bad in new[] { "{}", "nonsense", (a with { Game = "../x" }).ToJson(), (a with { Mine = a.Mine with { Nation = "Anna Smith" } }).ToJson(), (a with { Mine = a.Mine with { Units = [a.Mine.Units![0] with { Entry = "Anna's tank" }] } }).ToJson() })
                Assert.Equal(400, Assert.Throws<BoltAction.Api.Refused>(() => pool.Add(bad)).Status);
        }
        finally { Directory.Delete(folder, true); }
    }
}
