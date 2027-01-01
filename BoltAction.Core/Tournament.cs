using System.Globalization;
using System.Text;

namespace BoltAction.Core;

/// <summary>Several armies that all play each other, equally often.</summary>
/// <param name="Games">Games for each pairing.</param>
public sealed record TournamentSetup(IReadOnlyList<string> Armies, IReadOnlyList<string> Fields, string RuleSettings, int Games, int Seed)
{
    /// <summary>The game type to play on all of the battlefields; null leaves each its own.</summary>
    public VictoryCondition? GameType { get; init; }

    /// <summary>Every army against every other one once, by their places in the list.</summary>
    public IReadOnlyList<(int First, int Second)> Pairs { get; } =
        [.. from a in Enumerable.Range(0, Armies.Count) from b in Enumerable.Range(a + 1, Armies.Count - a - 1) select (a, b)];

    /// <summary>One pairing as a simulation of its own. Each pairing goes on with the battlefields where the one before stopped, so that all of them are used.</summary>
    public SimulationSetup Of(int pair)
    {
        var from = pair * ((Games + 1) / 2) % Fields.Count;
        return new(Armies[Pairs[pair].First], Armies[Pairs[pair].Second], [.. Fields.Skip(from), .. Fields.Take(from)], RuleSettings, Games, unchecked(Seed + pair * 104_729)) { GameType = GameType };
    }
}

/// <summary>How an army did over a tournament.</summary>
/// <param name="Score">The share of the points it won: one for a win, half for a draw.</param>
/// <param name="Low">The true share is probably between Low and High.</param>
public sealed record Standing(int Army, string Name, int Points, int Wins, int Draws, int Losses, double Score, double Low, double High, double Kills, double Lost)
{
    /// <summary>The games the army played.</summary>
    public int Games => Wins + Draws + Losses;
}

/// <summary>The outcome of a tournament: a ranking, and how each army did against each other one.</summary>
public sealed class Tournament
{
    private readonly TournamentSetup _setup;
    private readonly Army[] _armies;
    private readonly string[] _names;

    /// <summary>The games of each pairing, in the order of the setup's pairs.</summary>
    public IReadOnlyList<IReadOnlyList<GameResult>> Games { get; }
    /// <summary>Best first.</summary>
    public IReadOnlyList<Standing> Standings { get; }
    /// <summary>The ranking and the findings, with charts.</summary>
    public Report Report { get; }

    /// <param name="finished">Called after every game with the number of its pairing, from any thread.</param>
    public static async Task<Tournament?> Run(TournamentSetup setup, Action<int, GameResult>? finished = null, CancellationToken cancel = default)
    {
        if (setup.Armies.Count < 2) throw new ArgumentException("Choose at least two armies.");
        var armies = setup.Armies.Select(ArmyFile.Load).ToArray();
        var games = await Simulation.RunAll([.. Enumerable.Range(0, setup.Pairs.Count).Select(setup.Of)], finished, cancel);
        return games.All(g => g.Count == 0) ? null : new(setup, armies, games);
    }

    /// <summary>Works out the ranking and the report from games that were played.</summary>
    public Tournament(TournamentSetup setup, IReadOnlyList<Army> armies, IReadOnlyList<IReadOnlyList<GameResult>> games)
    {
        (_setup, _armies, Games) = (setup, [.. armies], games);
        _names = [.. _armies.Select((a, i) => _armies.Take(i).Count(o => o.Name == a.Name) is var n and > 0 ? $"{a.Name} ({n + 1})" : a.Name)];
        Standings = [.. Enumerable.Range(0, _armies.Length).Select(Stand).OrderByDescending(s => s.Score).ThenByDescending(s => s.Kills - s.Lost)];
        Report = Write();
    }

    /// <summary>An army's name; a second army of the same name gets a number.</summary>
    public string Name(int army) => _names[army];

    /// <summary>An army's games, with its own number in each: 0 or 1.</summary>
    private IEnumerable<(GameResult Game, int Me, int Other)> Of(int army)
    {
        for (var p = 0; p < _setup.Pairs.Count; p++)
        {
            var (a, b) = _setup.Pairs[p];
            if (a == army || b == army)
                foreach (var g in Games[p]) yield return (g, a == army ? 0 : 1, a == army ? b : a);
        }
    }

    /// <summary>Works out one army's place in the ranking.</summary>
    private Standing Stand(int army)
    {
        var all = Of(army).ToList();
        int wins = all.Count(x => x.Game.Winner == x.Me), draws = all.Count(x => x.Game.Winner is null);
        var (low, high) = Range(Share(all), all.Count);
        return new(army, _names[army], _armies[army].Points, wins, draws, all.Count - wins - draws, Share(all), low, high,
            all.Count == 0 ? 0 : all.Average(x => x.Game.KillPoints[x.Me]), all.Count == 0 ? 0 : all.Average(x => x.Game.KillPoints[1 - x.Me]));
    }

    /// <summary>The share of the points an army won: 1 for a win, a half for a draw.</summary>
    private static double Share(IReadOnlyCollection<(GameResult Game, int Me, int Other)> games) =>
        games.Count == 0 ? 0.5 : games.Average(x => x.Game.Winner is not { } w ? 0.5 : w == x.Me ? 1 : 0);

    /// <summary>The share of the points an army won against another; null when they have not played.</summary>
    public double? Against(int army, int other) => army == other || Of(army).Where(x => x.Other == other).ToList() is not { Count: > 0 } games ? null : Share(games);

    /// <summary>The range in which the true share lies with 95% certainty (Wilson score interval).</summary>
    private static (double Low, double High) Range(double p, int n)
    {
        if (n == 0) return (0, 1);
        const double z = 1.96;
        double d = 1 + z * z / n, mid = (p + z * z / (2 * n)) / d, half = z * Math.Sqrt(p * (1 - p) / n + z * z / (4.0 * n * n)) / d;
        return (Math.Max(0, mid - half), Math.Min(1, mid + half));
    }

    /// <summary>Whether luck alone could have put one above the other.</summary>
    private static bool Close(Standing a, Standing b) => Math.Abs(a.Score - b.Score) < Math.Sqrt(Math.Pow((a.High - a.Low) / 2, 2) + Math.Pow((b.High - b.Low) / 2, 2));

    // ======================================================================== The report

    /// <summary>A share in percent.</summary>
    private static string Percent(double share) => share.ToString("0%", CultureInfo.InvariantCulture);

    /// <summary>Puts the report together.</summary>
    private Report Write()
    {
        var played = Games.Sum(g => g.Count);
        var full = _setup.Pairs.Count * _setup.Games;
        var blocks = new List<Block> { new Bullets(Findings()), new Heading("Ranking"),
            new Paragraph("The score is the share of the points an army won: one for a win, half for a draw. Two equal armies would get 50% each. The thin line is the range in which the true score probably lies.", true),
            Ranking(), new Heading("Army against army"),
            new Paragraph("Read along a row: the army's score against each of the others. Blue is a good opponent for it, red a bad one.", true), Cross() };
        blocks.Add(new Heading("Figures"));
        blocks.Add(new Table(["Army", "Points", "Score", "Probably between", "Won", "Drawn", "Lost", "Units destroyed a game", "Units lost a game"],
            [.. Standings.Select((s, i) => (IReadOnlyList<string>)[$"{i + 1}. {s.Name}", $"{s.Points:#,0}", Percent(s.Score), $"{Percent(s.Low)} and {Percent(s.High)}", $"{s.Wins}", $"{s.Draws}", $"{s.Losses}", $"{s.Kills:0.0}", $"{s.Lost:0.0}"])]));
        var types = Games.SelectMany(g => g).Select(g => g.GameType).Distinct().Order().ToList();
        if (types.Count > 1)
            blocks.Add(new Details("Score by game type",
            [
                new Paragraph("These rest on few games each. Take them as a hint.", true),
                new Table(["Army", .. types.Select(GameTypes.Name)], [.. Standings.Select(s => (IReadOnlyList<string>)[s.Name, .. types.Select(t => Of(s.Army).Where(x => x.Game.GameType == t).ToList() is { Count: > 0 } g ? Percent(Share(g)) : "-")])])
            ]));
        blocks.Add(new Paragraph($"The computer played both sides of every game on its highest level. The armies swapped table edges after every game. Seed {_setup.Seed} repeats this run."
            + (played < full ? $" The run was stopped after {played:#,0} of {full:#,0} games." : ""), true));
        return new($"{Standings[0].Name} comes first", $"{_armies.Length} armies, {_setup.Pairs.Count} pairings, {played:#,0} games on {_setup.Fields.Count} battlefield{(_setup.Fields.Count == 1 ? "" : "s")}", blocks);
    }

    /// <summary>What stands out, in sentences.</summary>
    private List<(string, string)> Findings()
    {
        var list = new List<(string, string)>();
        var first = Standings[0];
        var near = Standings.Skip(1).Where(s => Close(first, s)).ToList();
        list.Add(("The strongest.", $"{first.Name} won {Percent(first.Score)} of the points: {first.Wins} won, {first.Draws} drawn, {first.Losses} lost." + (near.Count == 0 ? " No other army comes close."
            : near.Count == Standings.Count - 1 ? " But all of the others are so close that it could be luck. More games for each pairing would tell them apart."
            : $" {Names(near)} {(near.Count == 1 ? "is" : "are")} too close behind to say for sure.")));
        if (Standings.Count > 2)
        {
            var last = Standings[^1];
            list.Add(("The weakest.", $"{last.Name} won {Percent(last.Score)}."));
        }
        var worst = Standings.Take(3).SelectMany(s => Standings.Where(o => o != s && Against(s.Army, o.Army) is < 0.4).Select(o => (s, o, Share: Against(s.Army, o.Army)!.Value))).OrderBy(x => x.Share).Take(2).ToList();
        foreach (var (s, o, share) in worst) list.Add(("A bad opponent.", $"{s.Name} won only {Percent(share)} against {o.Name}, which came {Place(o)}."));
        if (_armies.Max(a => a.Points) - _armies.Min(a => a.Points) is var gap && gap > _armies.Max(a => a.Points) * 0.04)
            list.Add(("Unequal sizes.", $"The armies are between {_armies.Min(a => a.Points):#,0} and {_armies.Max(a => a.Points):#,0} points, and the larger ones have an advantage."));
        if (_setup.Games < 20) list.Add(("How sure this is.", $"With {_setup.Games} games for a pairing, the ranking says more than a single field of the table: {_setup.Games} games between two equal armies often end {Uneven(_setup.Games)}."));
        return list;

        string Place(Standing s) => (Standings.ToList().IndexOf(s) + 1) switch { 1 => "1st", 2 => "2nd", 3 => "3rd", var n => $"{n}{(n > 20 ? (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" } : "th")}" };
        static string Names(List<Standing> s) => s.Count == 1 ? s[0].Name : string.Join(", ", s.SkipLast(1).Select(x => x.Name)) + " and " + s[^1].Name;
        // About one standard deviation from even
        static string Uneven(int n) => (int)Math.Round(n / 2.0 + Math.Sqrt(n) / 2) is var most && most >= n ? $"{n} to 0" : $"{most} to {n - most}";
    }

    private const double Names = 214;

    /// <summary>The chart of the scores with their ranges.</summary>
    private Chart Ranking()
    {
        const double row = 30, top = 26, left = Names, right = Chart.Width - 60;
        double X(double share) => left + (right - left) * share;
        var bottom = top + row * Standings.Count;
        var marks = new List<Mark>();
        foreach (var at in new[] { 0, 0.25, 0.5, 0.75, 1 })
        {
            marks.Add(new Stroke([(X(at), top - 4), (X(at), bottom)], at == 0.5 ? Ink.Dim : Ink.Grid, 1, at == 0.5));
            marks.Add(new Words(X(at), 10, Percent(at), 11, Ink.Dim, 0.5));
        }
        for (var i = 0; i < Standings.Count; i++)
        {
            var s = Standings[i];
            var y = top + row * i + row / 2;
            marks.Add(new Words(0, y, $"{i + 1}", 12, Ink.Dim));
            marks.Add(new Words(24, y, Chart.Ends(s.Name, 28), 12.5, Bold: i == 0));
            marks.Add(new Bar(left, y - 8, X(s.Score) - left, 16, Ink.First, BarEnd.Right));
            marks.Add(new Stroke([(X(s.Low), y), (X(s.High), y)], Ink.Text, 1.5));
            marks.Add(new Words(Chart.Width, y, Percent(s.Score), 13, Anchor: 1, Bold: true));
            marks.Add(new Hit(0, y - row / 2, Chart.Width, row, $"{s.Name}, {s.Points:#,0} points\n{s.Wins} won, {s.Draws} drawn, {s.Losses} lost\nScore {Percent(s.Score)}, probably between {Percent(s.Low)} and {Percent(s.High)}"));
        }
        return new("Ranking: " + string.Join(", ", Standings.Select(s => $"{s.Name} {Percent(s.Score)}")), bottom + 6, marks);
    }

    /// <summary>The chart of every army against every other.</summary>
    private Chart Cross()
    {
        var n = Standings.Count;
        var cell = Math.Min(72, (Chart.Width - Names) / n);
        var row = Math.Clamp(cell * 0.6, 24, 34);
        var size = Math.Clamp(cell / 3.6, 7, 12.5);
        const double top = 26;
        var marks = new List<Mark>();
        for (var i = 0; i < n; i++)
        {
            var (s, y) = (Standings[i], top + row * i);
            marks.Add(new Words(0, y + row / 2, $"{i + 1}", 12, Ink.Dim));
            marks.Add(new Words(24, y + row / 2, Chart.Ends(s.Name, 28), 12.5));
            marks.Add(new Words(Names + cell * (i + 0.5), 12, $"{i + 1}", 12, Ink.Dim, 0.5));
            for (var k = 0; k < n; k++)
            {
                var o = Standings[k];
                var x = Names + cell * k;
                if (Against(s.Army, o.Army) is not { } share) { if (i != k) marks.Add(new Words(x + cell / 2, y + row / 2, "-", size, Ink.Dim, 0.5)); continue; }
                var (ink, text) = share switch { >= 0.7 => (Ink.First, Ink.Surface), > 0.55 => (Ink.FirstTrack, Ink.Text), >= 0.45 => (Ink.Grid, Ink.Text), > 0.3 => (Ink.SecondTrack, Ink.Text), _ => (Ink.Second, Ink.Surface) };
                marks.Add(new Bar(x + 1, y + 1, cell - 2, row - 2, ink));
                marks.Add(new Words(x + cell / 2, y + row / 2, Percent(share), size, text, 0.5, text == Ink.Surface));
                var games = Of(s.Army).Where(g => g.Other == o.Army).ToList();
                marks.Add(new Hit(x + 1, y + 1, cell - 2, row - 2, $"{s.Name} against {o.Name}\n{games.Count(g => g.Game.Winner == g.Me)} won, {games.Count(g => g.Game.Winner is null)} drawn, {games.Count(g => g.Game.Winner == 1 - g.Me)} lost"));
            }
        }
        return new("The score of each army against each other one", top + row * n + 6, marks);
    }

    /// <summary>The analysis of one pairing; null when none of its games was finished.</summary>
    public Analysis? Closer(int pair) => Games[pair].Count == 0 ? null : new(_setup.Of(pair), _armies[_setup.Pairs[pair].First], _armies[_setup.Pairs[pair].Second], Games[pair]);

    /// <summary>One line for each game.</summary>
    public string ToCsv()
    {
        static string Q(string s) => s.AsSpan().ContainsAny(",\"\n") ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
        var b = new StringBuilder("First army,Second army,Game,Battlefield,Game type,Turns,Winner,First army's victory points,Second army's victory points,First army's kill points,Second army's kill points,First army's points,Second army's points\r\n");
        for (var p = 0; p < Games.Count; p++)
            foreach (var g in Games[p])
            {
                var (one, two) = (_names[_setup.Pairs[p].First], _names[_setup.Pairs[p].Second]);
                b.AppendJoin(',', Q(one), Q(two), g.Number, Q(g.Field), GameTypes.Name(g.GameType), g.Turns, g.Winner switch { 0 => Q(one), 1 => Q(two), _ => "Draw" },
                    g.Total(0), g.Total(1), g.KillPoints[0], g.KillPoints[1], g.Points[0], g.Points[1]).Append("\r\n");
            }
        return b.ToString();
    }
}
