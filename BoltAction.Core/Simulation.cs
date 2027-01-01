using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>Two armies to play against each other, the battlefields to do it on, and how often.</summary>
public sealed record SimulationSetup(string FirstArmy, string SecondArmy, IReadOnlyList<string> Fields, string RuleSettings, int Games, int Seed)
{
    /// <summary>The game type to play on all of the battlefields; null leaves each its own.</summary>
    public VictoryCondition? GameType { get; init; }
}

/// <summary>What one unit did in one game.</summary>
public sealed record UnitResult(string Id, string Name, int Points, UnitRecord Record);

/// <summary>One finished game. Everything in pairs is ordered by army - the first, then the second - whichever side of the table it had.</summary>
public sealed record GameResult(int Number, string Field, bool FirstArmyAtBottom, int? Winner, int Turns, bool Wipeout,
    (int Kills, int Objectives, int Zone)[] Score, IReadOnlyList<UnitResult>[] Units, IReadOnlyList<double[]> ValueLeft)
{
    /// <summary>The game type it was played with.</summary>
    public VictoryCondition GameType { get; init; }
    /// <summary>How many enemy units each army destroyed, whatever the game type scores for.</summary>
    public int[] KillPoints { get; init; } = [0, 0];
    /// <summary>What those units cost.</summary>
    public int[] Points { get; init; } = [0, 0];
    /// <summary>The victory points.</summary>
    public int Total(int army) => Score[army].Kills + Score[army].Objectives + Score[army].Zone;
}

/// <summary>Plays many games between two armies, the computer on both sides, on all but one of the processor's cores.</summary>
public static class Simulation
{
    /// <param name="finished">Called after every game, from any thread.</param>
    /// <returns>The games that were finished, in order: all of them unless the run was cancelled.</returns>
    public static async Task<IReadOnlyList<GameResult>> Run(SimulationSetup setup, Action<GameResult>? finished = null, CancellationToken cancel = default) =>
        (await RunAll([setup], finished is null ? null : (_, g) => finished(g), cancel))[0];

    /// <summary>Several simulations at once. All of them get their first games before any gets its last, so that a run that is stopped is still fair.</summary>
    internal static async Task<IReadOnlyList<IReadOnlyList<GameResult>>> RunAll(IReadOnlyList<SimulationSetup> setups, Action<int, GameResult>? finished, CancellationToken cancel)
    {
        if (setups.Any(s => s.Fields.Count == 0)) throw new ArgumentException("Choose at least one battlefield.");
        // Every game gets its own copies; reading the files once keeps a change to them out of a run that has started
        var armies = setups.SelectMany(s => new[] { s.FirstArmy, s.SecondArmy }).Distinct().ToDictionary(p => p, p => { ArmyFile.Load(p); return File.ReadAllText(p); });
        var fields = setups.SelectMany(s => s.Fields.Select(f => (Path: f, s.GameType))).Distinct().ToDictionary(f => f, f => { Battlefield.Load(f.Path); return GameTypes.Set(File.ReadAllText(f.Path), f.GameType); });
        foreach (var r in setups.Select(s => s.RuleSettings).Distinct()) RuleSettings.Load(r);

        var results = setups.Select(s => new GameResult?[s.Games]).ToArray();
        // The armies change sides after every game, and the battlefield after every two
        var order = (from two in Enumerable.Range(0, (setups.Max(s => s.Games) + 1) / 2) from s in Enumerable.Range(0, setups.Count) from i in new[] { two * 2, two * 2 + 1 } where i < setups[s].Games select (Setup: s, Game: i)).ToArray();
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = cancel };
        try
        {
            await Parallel.ForAsync(0, order.Length, options, async (n, _) =>
            {
                try
                {
                    var (s, i) = order[n];
                    var setup = setups[s];
                    var game = await Play([armies[setup.FirstArmy], armies[setup.SecondArmy]], fields[(setup.Fields[i / 2 % setup.Fields.Count], setup.GameType)], setup.RuleSettings, i, SeedOf(setup, i), cancel);
                    results[s][i] = game;
                    finished?.Invoke(s, game);
                }
                catch (OperationCanceledException) { } // stopped in the middle of this game
            });
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        return [.. results.Select(r => (IReadOnlyList<GameResult>)r.OfType<GameResult>().ToList())];
    }

    /// <summary>One game of a run, to be played again where it can be watched. It goes exactly as it did in the run.</summary>
    /// <param name="number">The game's number, from 1.</param>
    public static Game Replay(SimulationSetup setup, int number, Func<GameEvent, Task> onEvent) => Create(
        [File.ReadAllText(setup.FirstArmy), File.ReadAllText(setup.SecondArmy)], GameTypes.Set(File.ReadAllText(setup.Fields[(number - 1) / 2 % setup.Fields.Count]), setup.GameType),
        setup.RuleSettings, number - 1, SeedOf(setup, number - 1), onEvent);

    /// <summary>Every game of a run has a seed of its own that only depends on the run's seed and its number.</summary>
    private static int SeedOf(SimulationSetup setup, int number) => unchecked(setup.Seed + number * 7919);

    /// <summary>Sets up one game of a run from the texts of its files.</summary>
    private static Game Create(string[] armies, string field, string settings, int number, int seed, Func<GameEvent, Task> onEvent)
    {
        Army Read(int side) => ArmyFile.Read(XElement.Parse(armies[side ^ (number % 2)]));
        return new(Battlefield.Read(XElement.Parse(field)), Read(0), Read(1), new ComputerPlayer(seed), new ComputerPlayer(seed + 1), RuleSettings.Load(settings), new Dice(seed), onEvent);
    }

    /// <summary>Plays one game and notes its result by army.</summary>
    private static async Task<GameResult> Play(string[] armies, string field, string settings, int number, int seed, CancellationToken cancel)
    {
        var flip = number % 2;
        var game = Create(armies, field, settings, number, seed, _ =>
        {
            cancel.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });
        await game.PlayAsync();

        T[] ByArmy<T>(Func<int, T> ofSide) => [ofSide(flip), ofSide(1 - flip)];
        return new(number + 1, game.Field.Name, flip == 0, game.Winner ^ flip, game.Turn,
            game.Winner is { } w && !game.UnitsOf(1 - w).Any(), ByArmy(game.ScoreParts),
            ByArmy<IReadOnlyList<UnitResult>>(side => game.Armies[side].Units.Select(u => new UnitResult(u.Id, u.Name, u.Points, game.Records[u])).ToList()),
            game.ValueLeft.Select(v => new[] { v[flip], v[1 - flip] }).ToList())
        { GameType = game.Field.Scenario.Victory, KillPoints = ByArmy(game.KillPoints), Points = ByArmy(game.PointsDestroyed) };
    }
}
