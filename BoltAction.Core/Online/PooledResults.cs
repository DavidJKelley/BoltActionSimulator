namespace BoltAction.Core.Online;

/// <summary>How an army did in the results that players shared.</summary>
/// <param name="Nation">The army book, such as "usa".</param>
public sealed record NationTotal(string Nation, int Games, int Won, int Draw, int Lost);

/// <summary>How one army did against another.</summary>
public sealed record PairTotal(string Nation, string Against, int Games, int Won, int Draw, int Lost);

/// <summary>What everybody can see of the shared results: sums, and no single game.</summary>
/// <param name="Games">All shared games; one that both players shared counts once.</param>
/// <param name="Counted">Those that are in the lists: with the usual rule values, and two armies from the army books.</param>
public sealed record ResultTotals(int Games, int Counted, NationTotal[] Nations, PairTotal[] Pairs)
{
    /// <summary>Adds results up.</summary>
    public static ResultTotals Of(IEnumerable<SharedResult> results)
    {
        var games = results.DistinctBy(r => r.Game).ToList();
        var counted = games.Where(r => !r.HouseRules && r.Mine.Nation is not null && r.Enemy.Nation is not null).ToList();
        // Every game counts for both armies
        var sides = counted.SelectMany(r => new (string Nation, string Against, SharedOutcome Outcome)[] { (r.Mine.Nation!, r.Enemy.Nation!, r.Outcome), (r.Enemy.Nation!, r.Mine.Nation!, SharedOutcome.Won - (int)r.Outcome) }).ToList();
        static (int Games, int Won, int Draw, int Lost) Sum(IEnumerable<SharedOutcome> all)
        {
            var by = all.ToLookup(o => o);
            int Count(SharedOutcome o) => by[o].Count();
            return (Count(SharedOutcome.Won) + Count(SharedOutcome.Draw) + Count(SharedOutcome.Lost), Count(SharedOutcome.Won), Count(SharedOutcome.Draw), Count(SharedOutcome.Lost));
        }
        return new(games.Count, counted.Count,
            [.. sides.GroupBy(s => s.Nation).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => { var (n, w, d, l) = Sum(g.Select(s => s.Outcome)); return new NationTotal(g.Key, n, w, d, l); })],
            [.. sides.GroupBy(s => (s.Nation, s.Against)).OrderBy(g => g.Key.Nation, StringComparer.Ordinal).ThenBy(g => g.Key.Against, StringComparer.Ordinal).Select(g => { var (n, w, d, l) = Sum(g.Select(s => s.Outcome)); return new PairTotal(g.Key.Nation, g.Key.Against, n, w, d, l); })]);
    }
}
