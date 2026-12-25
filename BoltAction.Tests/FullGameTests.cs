using BoltAction.Core;
using Xunit.Abstractions;

namespace BoltAction.Tests;

/// <summary>Whole games between two computer players, on every battlefield and with every sample army.</summary>
public class FullGameTests(ITestOutputHelper output)
{
    public static readonly string Data = Path.Combine(AppContext.BaseDirectory, "Data");

    public static TheoryData<string, string, string, int> Games()
    {
        var data = new TheoryData<string, string, string, int>();
        var armies = Directory.GetFiles(Path.Combine(Data, "Armies"), "*.xml").Order().Select(p => Path.GetFileName(p)).ToList();
        // Three pairs on every battlefield, so that every army plays on several
        var i = 0;
        foreach (var f in Directory.GetFiles(Path.Combine(Data, "Battlefields"), "*.xml").Order())
            for (var n = 0; n < 3; n++, i++)
                data.Add(Path.GetFileName(f), armies[i % armies.Count], armies[(i * 5 + 7) % armies.Count], 11 + i);
        return data;
    }

    [Theory, MemberData(nameof(Games))]
    public async Task The_computer_plays_a_whole_game_against_itself(string field, string a, string b, int seed)
    {
        Game game = null!;
        Task Check(GameEvent e)
        {
            foreach (var u in game.Units.Where(u => u.OnTable))
            {
                Assert.InRange(u.Position.X, 0, game.Field.Width);
                Assert.InRange(u.Position.Y, 0, game.Field.Height);
                Assert.True(u.Pins >= 0);
                if (e.Kind == EventKind.Turn) Assert.True(u.Strength > 0, $"{u.Name} has no men left.");
                if (u.Building is { } house) Assert.Same(u, house.Garrison);
            }
            return Task.CompletedTask;
        }
        game = Create(field, a, b, seed, Check);
        await game.PlayAsync();

        Assert.True(game.Over);
        Assert.InRange(game.Turn, 1, game.Field.Scenario.Turns + 1);
        output.WriteLine($"Turn {game.Turn}, winner {game.Winner}, {game.Score(0)}-{game.Score(1)}");
    }

    [Fact]
    public async Task The_same_seed_plays_the_same_game()
    {
        async Task<string> Play()
        {
            var g = Create("1-Crossroads.xml", "US-Infantry.xml", "German-Grenadiers.xml", 5);
            await g.PlayAsync();
            return string.Join("\n", g.Log.Select(e => e.Text));
        }
        Assert.Equal(await Play(), await Play());
    }

    private static Game Create(string field, string a, string b, int seed, Func<GameEvent, Task>? check = null) => new(
        Battlefield.Load(Path.Combine(Data, "Battlefields", field)),
        ArmyFile.Load(Path.Combine(Data, "Armies", a)), ArmyFile.Load(Path.Combine(Data, "Armies", b)),
        new ComputerPlayer(seed), new ComputerPlayer(seed + 1), RuleSettings.Load(Path.Combine(Data, "RuleSettings.xml")), new Dice(seed), check);
}
