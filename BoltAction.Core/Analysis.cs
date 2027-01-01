using System.Globalization;
using System.Text;

namespace BoltAction.Core;

/// <summary>How sure the result of a run is: it may well be luck, one army is probably better, or it certainly is.</summary>
public enum Verdict { TooClose, Edge, Clear }

/// <summary>
/// Sums up a run of games between two armies: who won, how sure that is, and what the winner did better. Every reason comes from
/// what the games recorded. It has to show in most games, and where it can be checked, the army has to win more often with it than without.
/// </summary>
public sealed class Analysis
{
    private const int FewGames = 5;

    private readonly SimulationSetup _setup;
    private readonly Army[] _armies;
    private readonly IReadOnlyList<GameResult> _games;

    /// <summary>The games each army won: the first army's, then the second's.</summary>
    public int[] Wins { get; }
    /// <summary>The games that nobody won.</summary>
    public int Draws { get; }
    /// <summary>How sure it is that the army with more wins is the better one.</summary>
    public Verdict Verdict { get; }
    /// <summary>The army with more wins; null when both have the same number.</summary>
    public int? Leader { get; }
    /// <summary>Everything that was found, written out with its charts.</summary>
    public Report Report { get; }

    /// <summary>Works everything out at once; the results are in the properties.</summary>
    public Analysis(SimulationSetup setup, Army first, Army second, IReadOnlyList<GameResult> games)
    {
        if (games.Count == 0) throw new ArgumentException("There are no games to analyse.");
        (_setup, _armies, _games) = (setup, [first, second], games);
        Wins = [games.Count(g => g.Winner == 0), games.Count(g => g.Winner == 1)];
        Draws = games.Count - Wins.Sum();
        Leader = Wins[0] == Wins[1] ? null : Wins[0] > Wins[1] ? 0 : 1;
        var luck = LuckChance(Wins[0], Wins[1]);
        Verdict = luck < 0.05 ? Verdict.Clear : luck < 0.2 ? Verdict.Edge : Verdict.TooClose;
        Report = Write();
    }

    /// <summary>An army's name; the same list against itself, or two of one name, get a number.</summary>
    private string Name(int army) => _armies[0].Name == _armies[1].Name ? $"{_armies[army].Name} ({(army == 0 ? "first" : "second")})" : _armies[army].Name;

    // ======================================================================== Statistics

    /// <summary>How likely equal armies would be to split their wins at least this unevenly (two-sided sign test, draws left out).</summary>
    public static double LuckChance(int a, int b)
    {
        var n = a + b;
        if (n == 0) return 1;
        double term = Math.Pow(0.5, n), tail = 0;
        for (var k = 0; k <= Math.Min(a, b); k++)
        {
            tail += term;
            term = term * (n - k) / (k + 1);
        }
        return Math.Min(1, 2 * tail);
    }

    /// <summary>The range the true share of wins probably lies in (Wilson, 95%).</summary>
    public static (double Low, double High) ShareRange(int wins, int n)
    {
        const double z = 1.96;
        double p = wins / (double)n, d = 1 + z * z / n;
        double mid = (p + z * z / (2 * n)) / d, half = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
        return (mid - half, mid + half);
    }

    // ======================================================================== Reasons

    /// <summary>Something an army can do better than the other. The value is higher when it did better.</summary>
    /// <param name="Notable">The difference in a single game that is worth naming.</param>
    private sealed record Factor(string Lead, double Notable, Func<GameResult, int, double> Value, Func<double, double, string> Text);

    /// <summary>Adds up something over all units of an army in one game.</summary>
    private static double Sum(GameResult g, int army, Func<UnitRecord, double> of) => g.Units[army].Sum(u => of(u.Record));
    /// <summary>The points of enemy units that an army destroyed in one way.</summary>
    private static double Destroyed(GameResult g, int army, LossCause how) => Sum(g, army, r => r.Destroyed.GetValueOrDefault(how));

    /// <summary>The value an army lost up to the end of a turn.</summary>
    private static double LostBy(GameResult g, int army, int turn) =>
        g.Units[army].Sum(u => u.Points) - g.ValueLeft[Math.Min(turn, g.ValueLeft.Count) - 1][army];

    /// <summary>What can make the difference between two armies: how to measure it, the smallest gap worth a mention, and how to say it.</summary>
    private static readonly Factor[] Factors =
    [
        new("Firepower.", 50, (g, a) => Destroyed(g, a, LossCause.Shooting), (x, y) => $"Its shooting destroyed {x:0} points a game, against {y:0}."),
        new("Close quarters.", 50, (g, a) => Destroyed(g, a, LossCause.Assault), (x, y) => $"Its assaults destroyed {x:0} points a game, against {y:0}."),
        new("Breaking the enemy.", 50, (g, a) => Destroyed(g, a, LossCause.Broke), (x, y) => $"Enemy units worth {x:0} points a game broke under its attacks, against {y:0}."),
        new("Pinning.", 5, (g, a) => Sum(g, a, r => r.PinsDealt), (x, y) => $"It put {x:0.0} pins a game on the enemy, against {y:0.0}."),
        new("Early losses.", 50, (g, a) => -LostBy(g, a, 2), (x, y) => $"It had lost {0 - x:0} points by the end of turn 2, against {0 - y:0}."),
        new("Obeying orders.", 2, (g, a) => -Sum(g, a, r => r.FailedOrders), (x, y) => $"It failed {0 - x:0.0} orders a game, against {0 - y:0.0}."),
        new("Doing more.", 5, (g, a) => Sum(g, a, r => r.Orders), (x, y) => $"Its units carried out {x:0.0} orders a game, against {y:0.0}."),
        new("Fewer losses without enemy action.", 50, (g, a) => -g.Units[a].Where(u => u.Record.EndedBy is LossCause.Fled or LossCause.FriendlyFire or LossCause.Other).Sum(u => u.Points),
            (x, y) => $"Units worth {0 - x:0} points a game fled, were abandoned or were shot by their own side, against {0 - y:0}."),
        new("Objectives.", 0.5, (g, a) => g.Score[a].Objectives, (x, y) => $"It scored {x:0.0} victory points a game from objectives, against {y:0.0}."),
        new("Reaching the enemy's zone.", 0.5, (g, a) => g.Score[a].Zone, (x, y) => $"It scored {x:0.0} victory points a game in the enemy's zone, against {y:0.0}."),
        new("Points for destroyed units.", 0.5, (g, a) => g.Score[a].Kills, (x, y) => $"It scored {x:0.0} victory points a game for destroyed units, against {y:0.0}.")
    ];

    /// <summary>With one game there is nothing to average.</summary>
    private string PerGame(string text) => _games.Count == 1 ? text.Replace(" a game", "") : text;

    /// <summary>What an army did better, the most telling first.</summary>
    internal List<(string Lead, string Text)> Reasons(int army)
    {
        var found = new List<(double Weight, string Lead, string Text)>();
        var n = _games.Count;
        foreach (var f in Factors)
        {
            var lead = _games.Select(g => (By: f.Value(g, army) - f.Value(g, 1 - army), Won: g.Winner == army)).ToList();
            double x = _games.Average(g => f.Value(g, army)), y = _games.Average(g => f.Value(g, 1 - army)), mean = x - y;
            if (mean <= 0) continue;
            var text = f.Text(x, y);
            double weight;
            if (n < FewGames)
            {
                // Too few games to test anything: name the big differences
                weight = mean / f.Notable;
                if (weight < 1) continue;
            }
            else
            {
                // The difference has to stand out from the ups and downs between games
                var spread = Math.Sqrt(lead.Sum(d => (d.By - mean) * (d.By - mean)) / (n - 1));
                weight = spread < 1e-9 ? 10 : Math.Min(10, mean / (spread / Math.Sqrt(n)));
                if (weight < 2.5) continue;
                List<bool> ahead = lead.Where(d => d.By > 0).Select(d => d.Won).ToList(), rest = lead.Where(d => d.By <= 0).Select(d => d.Won).ToList();
                if (ahead.Count >= 3 && rest.Count >= 3)
                {
                    double link = ahead.Count(w => w) / (double)ahead.Count - rest.Count(w => w) / (double)rest.Count;
                    if (link <= 0) continue; // it does not win more often when it does this better
                    weight *= 1 + link;
                    text += $" It won {ahead.Count(w => w)} of the {ahead.Count} games in which it did better at this, and {rest.Count(w => w)} of the other {rest.Count}.";
                }
                else text += $" It did better at this in {ahead.Count} of {n} games.";
            }
            found.Add((weight, f.Lead, PerGame(text)));
        }
        return found.OrderByDescending(r => r.Weight).Take(5).Select(r => (r.Lead, r.Text)).ToList();
    }

    // ======================================================================== Units

    /// <summary>What one unit did in an average game of the run.</summary>
    private sealed record UnitSum(string Name, int Points, double Destroyed, double Pins, double Lost, double Survived, double Failed, double Hits, IReadOnlyList<GameResult> LostIn);

    /// <summary>The averages of every unit of an army over all of the games.</summary>
    private List<UnitSum> Units(int army) => _games.SelectMany(g => g.Units[army].Select(u => (Game: g, Unit: u))).GroupBy(x => x.Unit.Id).Select(x =>
    {
        double Mean(Func<UnitRecord, double> of) => x.Average(u => of(u.Unit.Record));
        double shots = x.Sum(u => u.Unit.Record.Shots), tests = x.Sum(u => u.Unit.Record.Orders + u.Unit.Record.FailedOrders);
        return new UnitSum(x.First().Unit.Name, x.First().Unit.Points, Mean(r => r.Destroyed.Values.Sum()), Mean(r => r.PinsDealt), Mean(r => r.Lost),
            Mean(r => r.EndedBy is null ? 1 : 0), tests > 0 ? x.Sum(u => u.Unit.Record.FailedOrders) / tests : 0, shots > 0 ? x.Sum(u => u.Unit.Record.Hits) / shots : 0,
            x.Where(u => u.Unit.Record.EndedBy is not null).Select(u => u.Game).ToList());
    }).ToList();

    /// <summary>What a unit destroyed as a share of its own cost.</summary>
    private static string Return(UnitSum u) => u.Points > 0 ? $"{u.Destroyed / u.Points:P0}" : "";

    /// <summary>The units of an army that did most for its result, as sentences for the report.</summary>
    private IEnumerable<(string, string)> UnitReasons(int army)
    {
        var n = _games.Count;
        var best = Units(army).MaxBy(u => u.Destroyed)!;
        if (best.Destroyed > 0)
            yield return ("Its hardest hitter:", $"{best.Name} destroyed {best.Destroyed:0} points a game" +
                (best.Points > 0 ? $" for its cost of {best.Points}" : "") + (n > 1 ? $", and was still there at the end of {best.Survived:P0} of the games." : "."));
        if (Units(army).Where(u => u.Points > 0 && u.Destroyed > 0).MaxBy(u => u.Destroyed / u.Points) is { } value && value != best)
            yield return ("Its best value:", $"{value.Name} destroyed {Return(value)} of its cost of {value.Points} points a game.");
        if (Units(1 - army).MaxBy(u => u.Lost) is { Lost: > 0 } worst)
            yield return ("The other side's biggest loss:", $"{worst.Name}, {worst.Lost:0} of its {worst.Points} points a game" + (n > 1 ? $", destroyed in {worst.LostIn.Count} of {n} games." : "."));
    }

    // ======================================================================== The report

    /// <summary>Puts the report together: the verdict, the reasons, the charts, the tables and the notes.</summary>
    private Report Write()
    {
        var n = _games.Count;
        var decided = Wins.Sum();
        var blocks = new List<Block>();
        string title;
        if (Leader is not { } top) title = n == 1 ? "The game is a draw" : "Too close to call: no army won more games";
        else
        {
            title = n == 1 ? $"{Name(top)} won the game" : Verdict switch
            {
                Verdict.Clear => $"{Name(top)} is the stronger army",
                Verdict.Edge => $"{Name(top)} may have an edge",
                _ => "Too close to call"
            };
        }
        blocks.Add(new WinBar(Name(0), Wins[0], Draws, Name(1), Wins[1]));
        string[] names = [Name(0), Name(1)];
        double Mean(Func<GameResult, double> of) => _games.Average(of);
        blocks.Add(AnalysisCharts.Tiles(
            (n == 1 ? "Victory points" : "Average victory points", $"{Mean(g => g.Total(0)):0.#} : {Mean(g => g.Total(1)):0.#}", $"{names[0]} : {names[1]}"),
            (n == 1 ? "Kill points" : "Average kill points", $"{Mean(g => g.KillPoints[0]):0.#} : {Mean(g => g.KillPoints[1]):0.#}", $"Points {Mean(g => g.Points[0]):0} : {Mean(g => g.Points[1]):0}"),
            (n == 1 ? "Turns played" : "Average length", $"{Mean(g => g.Turns):0.#} turns", $"{_games.Min(g => g.Turns)} to {_games.Max(g => g.Turns)} turns"),
            ("Armies wiped out", _games.Count(g => g.Wipeout).ToString(), $"in {n} game{(n == 1 ? "" : "s")}")));
        blocks.Add(new Paragraph("Victory points are what the game type scores and decide who wins. Kill points are the number of enemy units destroyed, and points are what those units cost.", true));
        blocks.Add(new Paragraph(Sure(n, decided)));
        if (n > 1 && decided > 0)
        {
            var (low, high) = ShareRange(Wins[Leader ?? 0], decided);
            blocks.Add(AnalysisCharts.Range(names[Leader ?? 0], Leader ?? 0, Wins[Leader ?? 0] / (double)decided, low, high));
        }

        // Why
        if (Leader is { } winner && (Verdict != Verdict.TooClose || n < FewGames))
        {
            var reasons = Reasons(winner);
            blocks.Add(new Heading($"What made {Name(winner)} win"));
            if (reasons.Count > 0) blocks.Add(new Bullets(reasons));
            else blocks.Add(new Paragraph("No single thing stands out: neither army was steadily better at any of what the games record."));
            blocks.Add(new Bullets(UnitReasons(winner).Select(r => (r.Item1, PerGame(r.Item2))).ToList()));
            blocks.Add(new Paragraph(HowItEnded(winner)));
            if (reasons.Count > 0) blocks.Add(new Paragraph(n < FewGames ? "These are the biggest differences in so few games. Play more to see which of them last."
                : "These differences held across the games and went with winning. That makes them likely reasons, not proven ones.", true));
        }
        else
        {
            blocks.Add(new Heading("What each army did better"));
            for (var army = 0; army < 2; army++)
            {
                var reasons = Reasons(army);
                blocks.Add(reasons.Count > 0 ? new Bullets([(Name(army) + ".", ""), .. reasons]) : new Bullets([(Name(army) + ".", "Nothing steady enough to name.")]));
            }
        }

        // Pictures first; the same figures, and more, are in the tables below them
        var kinds = new (string Label, Func<GameResult, int, double> Of, string Format)[]
        {
            ("Victory points", (g, a) => g.Total(a), "0.0"),
            ("Kill points (units destroyed)", (g, a) => g.KillPoints[a], "0.0"),
            ("Points (their cost)", (g, a) => g.Points[a], "0"),
            ("Points destroyed by shooting", (g, a) => Destroyed(g, a, LossCause.Shooting), "0"),
            ("Points destroyed in assaults", (g, a) => Destroyed(g, a, LossCause.Assault), "0"),
            ("Points that broke under its attacks", (g, a) => Destroyed(g, a, LossCause.Broke), "0"),
            ("Pins put on the enemy", (g, a) => Sum(g, a, r => r.PinsDealt), "0.0"),
            ("Shots fired", (g, a) => Sum(g, a, r => r.Shots), "0"),
            ("Hits", (g, a) => Sum(g, a, r => r.Hits), "0"),
            ("Assaults", (g, a) => Sum(g, a, r => r.Assaults), "0.0"),
            ("Orders carried out", (g, a) => Sum(g, a, r => r.Orders), "0.0"),
            ("Orders failed", (g, a) => Sum(g, a, r => r.FailedOrders), "0.0")
        };
        var turns = _games.Max(g => g.ValueLeft.Count);
        double Left(int army, int turn) => turn == 0 ? Mean(g => g.Units[army].Sum(u => u.Points)) : Mean(g => g.ValueLeft[Math.Min(turn, g.ValueLeft.Count) - 1][army]);

        if (n > 1)
        {
            blocks.Add(new Heading("Game by game"));
            blocks.Add(new Paragraph("The lead in victory points in each game.", true));
            blocks.Add(AnalysisCharts.Games(names, _games, "victory points", g => g.Total(0) - g.Total(1)));
            var opposed = _games.Count(g => g.Winner is { } w && g.KillPoints[w] < g.KillPoints[1 - w]);
            blocks.Add(new Paragraph("The lead in kill points in the same games." + (opposed > 0 ? $" In {opposed} of them the winner had fewer kill points than the loser." : ""), true));
            blocks.Add(AnalysisCharts.Games(names, _games, "kill points", g => g.KillPoints[0] - g.KillPoints[1]));
        }

        blocks.Add(new Heading(n == 1 ? "Head to head" : "Head to head, per game"));
        blocks.Add(AnalysisCharts.HeadToHead(names, [.. kinds.Select(k => (k.Label, Mean(g => k.Of(g, 0)), Mean(g => k.Of(g, 1)), k.Format))]));

        blocks.Add(new Heading("Strength left, turn by turn"));
        blocks.Add(new Paragraph("Army points still fighting at the end of each turn." + (_games.Any(g => g.ValueLeft.Count < turns) ? " Games that ended sooner count with their last turn." : ""), true));
        blocks.Add(AnalysisCharts.Strength(names, [.. Enumerable.Range(0, 2).Select(a => Enumerable.Range(0, turns + 1).Select(t => Left(a, t)).ToArray())]));

        // Both armies on one scale, so that their units can be compared
        const int shown = 15;
        List<UnitSum>[] units = [.. Enumerable.Range(0, 2).Select(a => Units(a).OrderByDescending(u => u.Destroyed).ToList())];
        var most = units.SelectMany(l => l.Take(shown)).Max(u => Math.Max(u.Destroyed, u.Points));
        for (var army = 0; army < 2; army++)
        {
            blocks.Add(new Heading($"Units of {names[army]}"));
            if (units[army].Count > shown) blocks.Add(new Paragraph($"The {shown} that destroyed the most, out of {units[army].Count}.", true));
            blocks.Add(AnalysisCharts.Units(army, [.. units[army].Take(shown).Select(u => (u.Name, u.Destroyed, (double)u.Points,
                $"{u.Name}, {u.Points} points\nDestroyed: {u.Destroyed:0} points{(n > 1 ? " a game" : "")}{(u.Points > 0 ? $", {Return(u)} of its cost" : "")}\nLost: {u.Lost:0} points{(n > 1 ? " a game" : "")}\n" +
                (n > 1 ? $"Survived {u.Survived:P0} of the games" : u.Survived > 0 ? "Survived" : "Destroyed")))], most));
        }
        blocks.Add(new Paragraph("Officers, medics and spotters help others, which these figures do not show.", true));

        (string Label, int First, int Draws, int Second) Split(string label, IEnumerable<GameResult> of)
        {
            var g = of.ToList();
            return (label, g.Count(x => x.Winner == 0), g.Count(x => x.Winner is null), g.Count(x => x.Winner == 1));
        }
        List<(string Label, int First, int Draws, int Second)> splits =
        [
            .. _games.GroupBy(g => g.Field).Select(f => Split(f.Key, f)),
            Split($"{names[0]} on the near edge", _games.Where(g => g.FirstArmyAtBottom)),
            Split($"{names[1]} on the near edge", _games.Where(g => !g.FirstArmyAtBottom))
        ];
        if (n > 1)
        {
            blocks.Add(new Heading("By battlefield and table edge"));
            blocks.Add(AnalysisCharts.Splits(names, splits));
        }

        // Tables
        var tables = new List<Block>
        {
            new Heading(n == 1 ? "The armies" : "The armies per game"),
            new Table(["", names[0], names[1]],
            [
                ["Points in the list", _armies[0].Points.ToString(), _armies[1].Points.ToString()],
                ["Order dice", _armies[0].Units.Count(u => u.SpotterFor is null).ToString(), _armies[1].Units.Count(u => u.SpotterFor is null).ToString()],
                .. kinds.Select(k => new[] { k.Label, Mean(g => k.Of(g, 0)).ToString(k.Format), Mean(g => k.Of(g, 1)).ToString(k.Format) })
            ]),
            new Heading("Points left at the end of each turn"),
            new Table(["", .. Enumerable.Range(1, turns).Select(t => $"Turn {t}")],
                [.. Enumerable.Range(0, 2).Select(a => (IReadOnlyList<string>)[names[a], .. Enumerable.Range(1, turns).Select(t => Left(a, t).ToString("0"))])])
        };
        for (var army = 0; army < 2; army++)
        {
            tables.Add(new Heading($"Units of {names[army]}"));
            tables.Add(new Table(["Unit", "Cost", n == 1 ? "Destroyed" : "Destroyed per game", "Of its cost", "Pins dealt", "Hits", "Orders failed", n == 1 ? "Lost" : "Lost per game", "Survived"],
                [.. units[army].Select(u => (IReadOnlyList<string>)[u.Name, u.Points.ToString(), u.Destroyed.ToString("0"), Return(u),
                    u.Pins.ToString("0.0"), u.Hits > 0 ? $"{u.Hits:P0}" : "", $"{u.Failed:P0}", u.Lost.ToString("0"), $"{u.Survived:P0}"])]));
        }
        tables.Add(new Paragraph("Destroyed and lost are in army points.", true));
        if (n > 1)
        {
            tables.Add(new Heading("By battlefield and table edge"));
            tables.Add(new Table(["", "Games", names[0], names[1], "Draws"],
                [.. splits.Select(s => (IReadOnlyList<string>)[s.Label, (s.First + s.Draws + s.Second).ToString(), s.First.ToString(), s.Second.ToString(), s.Draws.ToString()])]));
        }
        tables.Add(new Heading("The games"));
        tables.Add(new Table(["Battlefield", "Game type", "Game", "Winner", "Victory points", "Kill points", "Points", "Turns", "Ended"],
            [.. _games.Select(g => (IReadOnlyList<string>)[g.Field, GameTypes.Name(g.GameType), g.Number.ToString(), g.Winner is { } w ? Name(w) : "Draw", $"{g.Total(0)} : {g.Total(1)}", $"{g.KillPoints[0]} : {g.KillPoints[1]}", $"{g.Points[0]} : {g.Points[1]}", g.Turns.ToString(),
                g.Wipeout ? "Army wiped out" : "On points"])]));
        blocks.Add(new Details("All the figures in tables", tables));

        blocks.Add(new Heading("How to read this"));
        blocks.Add(new Bullets(Notes().ToList()));
        return new(title, $"{Name(0)} against {Name(1)}, {n} game{(n == 1 ? "" : "s")}", blocks);
    }

    /// <summary>Says in words how sure the result is and where it would probably settle.</summary>
    private string Sure(int n, int decided)
    {
        if (n == 1) return "One game is mostly dice. Play a run of games to see which army is stronger.";
        if (decided == 0) return $"All {n} games were draws.";
        var army = Leader ?? 0;
        var (low, high) = ShareRange(Wins[army], decided);
        var range = $"Of the games with a winner, {Name(army)} won {Wins[army] / (double)decided:P0}; with endless games that would probably settle between {low:P0} and {high:P0}.";
        return range + " " + Verdict switch
        {
            Verdict.Clear => "Equal armies would seldom differ this much by luck.",
            Verdict.Edge => $"Equal armies would differ this much in about {LuckChance(Wins[0], Wins[1]):P0} of such runs, so play more games to be sure.",
            _ => "Equal armies often differ this much by luck. More games may still separate them."
        };
    }

    /// <summary>Says whether the winner won on points or by destroying everything, and on which tables it did not do well.</summary>
    private string HowItEnded(int winner)
    {
        var won = _games.Where(g => g.Winner == winner).ToList();
        var wiped = won.Count(g => g.Wipeout);
        var text = won.Count == 1 ? wiped == 1 ? "It won by destroying the whole enemy army." : "It won on points."
            : wiped == 0 ? $"All {won.Count} wins came on points." : $"Of its {won.Count} wins, {wiped} came from destroying the whole enemy army.";
        var against = _games.GroupBy(g => g.Field).Where(f => f.Count() >= 4 && f.Count(g => g.Winner == 1 - winner) > f.Count(g => g.Winner == winner)).Select(f => f.Key).ToList();
        return against.Count == 0 ? text : $"{text} It did not come out ahead everywhere: {Name(1 - winner)} won more games on {string.Join(" and ", against)}.";
    }

    /// <summary>What the reader should keep in mind about this run.</summary>
    private IEnumerable<(string, string)> Notes()
    {
        yield return ("The computer plays both armies", "in the same way. A list that needs a particular plan can do better, or worse, in a person's hands.");
        yield return ("The rules", "are the game's own. RULES.md lists which could not be confirmed for third edition.");
        if (_games.Count < _setup.Games) yield return ("The run was stopped", $"after {_games.Count} of {_setup.Games} games.");
        int a = _armies[0].Points, b = _armies[1].Points;
        if (Math.Abs(a - b) > 0.03 * Math.Max(a, b)) yield return ("The lists are not equal:", $"{a} points against {b}.");
        foreach (var army in new[] { 0, 1 })
            if (_armies[army].Units.Count(u => u.Points <= 0 && u.SpotterFor is null) is > 0 and var free)
                yield return ($"{Name(army)} has {free} unit{(free == 1 ? "" : "s")} without points,", "so destroying them counts for nothing in the figures.");
        yield return ("To repeat this run,", $"use the same files and number of games with seed {_setup.Seed}.");
    }

    // ======================================================================== Raw figures

    /// <summary>One line per unit per game, for a spreadsheet.</summary>
    public string ToCsv()
    {
        static string Q(string s) => s.AsSpan().ContainsAny(",\"\n") ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        var b = new StringBuilder("Game,Battlefield,Turns,Army,Table edge,Result,Victory points,Kill points,Points,Game type,Unit,Cost,Destroyed by shooting,Destroyed in assaults,Broken,Men killed,Units destroyed,Pins dealt,Shots,Hits,Assaults,Orders,Orders failed,Points lost,Lost to,Lost on turn\r\n");
        foreach (var g in _games)
            for (var a = 0; a < 2; a++)
                foreach (var u in g.Units[a])
                {
                    var r = u.Record;
                    b.AppendJoin(',', g.Number, Q(g.Field), g.Turns, Q(Name(a)), g.FirstArmyAtBottom == (a == 0) ? "Near" : "Far",
                        g.Winner is null ? "Draw" : g.Winner == a ? "Win" : "Loss", g.Total(a), g.KillPoints[a], g.Points[a], GameTypes.Name(g.GameType), Q(u.Name), u.Points,
                        N(r.Destroyed.GetValueOrDefault(LossCause.Shooting)), N(r.Destroyed.GetValueOrDefault(LossCause.Assault)), N(r.Destroyed.GetValueOrDefault(LossCause.Broke)),
                        r.MenKilled, r.UnitsDestroyed, r.PinsDealt, r.Shots, r.Hits, r.Assaults, r.Orders, r.FailedOrders, N(r.Lost), r.EndedBy?.ToString() ?? "", r.EndedOnTurn?.ToString() ?? "").Append("\r\n");
                }
        return b.ToString();
    }
}
