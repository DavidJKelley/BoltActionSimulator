using BoltAction.Core;
using Xunit.Abstractions;

namespace BoltAction.Tests;

/// <summary>Batches of games and the analysis of them.</summary>
public class SimulationTests(ITestOutputHelper output)
{
    private static string In(string folder, string file) => Path.Combine(FullGameTests.Data, folder, file);

    private static SimulationSetup Setup(int games) => new(In("Armies", "US-Infantry.xml"), In("Armies", "German-Grenadiers.xml"),
        [In("Battlefields", "1-Crossroads.xml"), In("Battlefields", "2-Hedgerows.xml")], Path.Combine(FullGameTests.Data, "RuleSettings.xml"), games, 42);

    private static Analysis Analyse(SimulationSetup s, IReadOnlyList<GameResult> games) => new(s, ArmyFile.Load(s.FirstArmy), ArmyFile.Load(s.SecondArmy), games);

    [Fact]
    public async Task A_run_balances_sides_and_accounts_for_every_loss()
    {
        var setup = Setup(6);
        var games = await Simulation.Run(setup);
        Assert.Equal(6, games.Count);
        Assert.Equal(3, games.Count(g => g.FirstArmyAtBottom));
        Assert.Equal(2, games.Select(g => g.Field).Distinct().Count());
        foreach (var g in games)
            for (var a = 0; a < 2; a++)
            {
                // The units kept the army they came from, whichever side it played
                Assert.Equal(ArmyFile.Load(a == 0 ? setup.FirstArmy : setup.SecondArmy).Units.Select(u => u.Name), g.Units[a].Select(u => u.Name));
                double lost = g.Units[a].Sum(u => u.Record.Lost), points = g.Units[a].Sum(u => u.Points);
                Assert.Equal(points - lost, g.ValueLeft[^1][a], 3);
                Assert.All(g.Units[a], u => Assert.InRange(u.Record.Lost, 0, u.Points + 0.001));
                Assert.All(g.Units[a].Where(u => u.Record.EndedBy is not null), u => Assert.Equal(u.Points, u.Record.Lost, 3));
                Assert.True(g.Units[1 - a].Sum(u => u.Record.Destroyed.Values.Sum()) <= lost + 0.001);
            }
        // Most of what was lost must be put down to an enemy
        Assert.True(games.Sum(g => g.Units.Sum(a => a.Sum(u => u.Record.Destroyed.Values.Sum()))) > 0.7 * games.Sum(g => g.Units.Sum(a => a.Sum(u => u.Record.Lost))));

        var again = await Simulation.Run(setup);
        var (one, two) = (Analyse(setup, games), Analyse(setup, again));
        Assert.Equal(one.Report.ToHtml(), two.Report.ToHtml());
        Assert.Equal(1 + games.Sum(g => g.Units.Sum(a => a.Count)), one.ToCsv().Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        output.WriteLine(one.Report.Title);
    }

    [Fact]
    public async Task A_run_can_be_stopped()
    {
        using var stop = new CancellationTokenSource();
        var games = await Simulation.Run(Setup(200), _ => stop.Cancel(), stop.Token);
        Assert.InRange(games.Count, 1, 199);
    }

    [Theory]
    [InlineData(6, 0, 0.03125)]
    [InlineData(8, 2, 0.109375)]
    [InlineData(5, 5, 1)]
    [InlineData(0, 0, 1)]
    public void The_chance_of_luck_is_the_sign_test(int a, int b, double expected) => Assert.Equal(expected, Analysis.LuckChance(a, b), 6);

    /// <summary>A made-up game in which one army wins and destroys this much by shooting.</summary>
    private static GameResult Game(int number, int? winner, double firstShoots, double secondShoots)
    {
        static UnitResult Unit(string name, double destroyed)
        {
            var r = new UnitRecord();
            r.Destroyed[LossCause.Shooting] = destroyed;
            return new(name, name, 500, r);
        }
        return new(number, "Field", number % 2 == 1, winner, 6, false, [(winner == 0 ? 3 : 0, 0, 0), (winner == 1 ? 3 : 0, 0, 0)],
            [[Unit("A", firstShoots)], [Unit("B", secondShoots)]], [[500 - secondShoots, 500 - firstShoots]]);
    }

    [Fact]
    public void A_steady_winner_is_named_with_its_reason()
    {
        var a = Analyse(Setup(10), Enumerable.Range(1, 10).Select(i => Game(i, i == 10 ? 1 : 0, 200 + i * 5, 100 + i % 3 * 10)).ToList());
        Assert.Equal((0, Verdict.Clear), (a.Leader, a.Verdict));
        Assert.Contains(a.Reasons(0), r => r.Lead == "Firepower.");
        Assert.DoesNotContain(a.Reasons(1), r => r.Lead == "Firepower.");
        Assert.Contains("stronger", a.Report.Title);
    }

    [Fact]
    public void Even_results_are_too_close_to_call()
    {
        var a = Analyse(Setup(10), Enumerable.Range(1, 10).Select(i => Game(i, i <= 6 ? 0 : 1, 100 + i % 4 * 30, 100 + i % 3 * 40)).ToList());
        Assert.Equal(Verdict.TooClose, a.Verdict);
        Assert.Contains("Too close", a.Report.Title);
        Assert.DoesNotContain(a.Report.Blocks, b => b is Heading h && h.Text.StartsWith("What made"));
    }

    [Fact]
    public void Doing_something_more_but_winning_less_with_it_is_no_reason()
    {
        // The first army always wins, except in the games where it shoots best
        var a = Analyse(Setup(12), Enumerable.Range(1, 12).Select(i => i <= 8 ? Game(i, 1, 300, 100) : Game(i, 0, 90, 100)).ToList());
        Assert.DoesNotContain(a.Reasons(0), r => r.Lead == "Firepower.");
    }
}
