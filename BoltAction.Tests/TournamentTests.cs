using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Tournaments: who plays whom, and the ranking.</summary>
public class TournamentTests
{
    private static string In(params string[] path) => Path.Combine([FullGameTests.Data, .. path]);

    private static TournamentSetup Setup(int games) => new([In("Armies", "US-Infantry.xml"), In("Armies", "German-Grenadiers.xml"), In("Armies", "Partisan-Band.xml")],
        [In("Battlefields", "1-Crossroads.xml"), In("Battlefields", "2-Hedgerows.xml")], In("RuleSettings.xml"), games, 5);

    [Fact]
    public async Task EveryArmyPlaysEveryOther()
    {
        var setup = Setup(2);
        var t = (await Tournament.Run(setup))!;
        Assert.Equal([(0, 1), (0, 2), (1, 2)], setup.Pairs);
        Assert.All(t.Games, g => Assert.Equal(2, g.Count));
        Assert.All(t.Standings, s => Assert.Equal(4, s.Games));
        Assert.Equal(1.5, t.Standings.Sum(s => s.Score), 6);
        Assert.Equal(t.Standings.Sum(s => s.Wins), t.Standings.Sum(s => s.Losses));
        for (var a = 0; a < 3; a++)
            for (var b = 0; b < 3; b++)
                if (a != b) Assert.Equal(1, t.Against(a, b)!.Value + t.Against(b, a)!.Value, 6);
                else Assert.Null(t.Against(a, b));
        // A pairing is a simulation of its own, and can be run again as one
        var again = await Simulation.Run(setup.Of(1));
        Assert.Equal(again.Select(g => (g.Winner, g.Turns, g.Field)), t.Games[1].Select(g => (g.Winner, g.Turns, g.Field)));
        Assert.Equal(7, t.ToCsv().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        var page = t.Report.ToHtml();
        Assert.All(t.Standings, s => Assert.Contains(s.Name, page));
        Assert.Equal(2, t.Closer(0)!.Wins.Sum() + t.Closer(0)!.Draws);
    }

    [Fact]
    public async Task AStoppedTournamentKeepsItsGames()
    {
        using var stop = new CancellationTokenSource();
        var done = 0;
        var t = await Tournament.Run(Setup(30), (_, _) => { if (Interlocked.Increment(ref done) == 3) stop.Cancel(); }, stop.Token);
        Assert.InRange(t!.Games.Sum(g => g.Count), 3, 60);
        Assert.Contains("was stopped", t.Report.ToHtml());
    }

    [Fact]
    public async Task OneArmyIsNotEnough() => await Assert.ThrowsAsync<ArgumentException>(() => Tournament.Run(Setup(2) with { Armies = [In("Armies", "US-Infantry.xml")] }));
}
