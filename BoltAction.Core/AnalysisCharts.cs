namespace BoltAction.Core;

/// <summary>The charts of an analysis. Cyan is always the first army and rose the second, as on the table.</summary>
internal static class AnalysisCharts
{
    private const double W = Chart.Width;
    private static Ink Side(int army) => army == 0 ? Ink.First : Ink.Second;
    private static Ink Track(int army) => army == 0 ? Ink.FirstTrack : Ink.SecondTrack;

    private static void Legend(List<Mark> m, double y, params (string Name, Ink Ink)[] items)
    {
        var x = 0.0;
        foreach (var (name, ink) in items)
        {
            m.Add(new Bar(x, y - 3, 14, 6, ink));
            m.Add(new Words(x + 21, y, name, 12, Ink.Dim));
            x += 21 + name.Length * 6.6 + 26;
        }
    }

    /// <summary>The headline figures.</summary>
    public static Chart Tiles(params (string Label, string Value, string Note)[] tiles)
    {
        var m = new List<Mark>();
        const double gap = 24;
        var w = (W - gap * (tiles.Length - 1)) / tiles.Length;
        for (var i = 0; i < tiles.Length; i++)
        {
            var x = i * (w + gap);
            m.Add(new Stroke([(x, 4), (x + w, 4)], Ink.Grid));
            m.Add(new Words(x, 20, tiles[i].Label, 12, Ink.Dim));
            m.Add(new Words(x, 47, tiles[i].Value, 27, Ink.Text, 0, true));
            m.Add(new Words(x, 73, Chart.Ends(tiles[i].Note, (int)(w / 5.8)), 11.5, Ink.Dim));
        }
        return new(string.Join("; ", tiles.Select(t => $"{t.Label}: {t.Value}")), 84, m);
    }

    /// <summary>Where the true share of wins probably lies, against an even match.</summary>
    public static Chart Range(string name, int army, double share, double low, double high)
    {
        double X(double v) => 30 + v * (W - 60);
        var m = new List<Mark> { new Stroke([(X(0), 44), (X(1), 44)], Ink.Grid) };
        for (var i = 0; i <= 4; i++) m.Add(new Words(X(i / 4.0), 62, $"{i * 25}%", 11, Ink.Dim, 0.5));
        m.Add(new Bar(X(low), 38, X(high) - X(low), 12, Track(army)));
        m.Add(new Stroke([(X(0.5), 26), (X(0.5), 52)], Ink.Dim, 1.5, true));
        m.Add(new Words(X(0.5), 16, "Even match 50%", 11, Ink.Dim, 0.5));
        m.Add(new Dot(X(share), 44, 8, Ink.Surface));
        m.Add(new Dot(X(share), 44, 6, Side(army)));
        if (Math.Abs(share - 0.5) > 0.1) m.Add(new Words(X(share), 24, $"{share:P0}", 14, Ink.Text, 0.5, true));
        m.Add(new Hit(X(low) - 8, 28, X(high) - X(low) + 16, 28, $"{name} won {share:P0} of the games with a winner.\nThe true share is probably between {low:P0} and {high:P0}."));
        return new($"{name} won {share:P0}; the true share is probably between {low:P0} and {high:P0}", 72, m);
    }

    /// <summary>One column a game: up when the first army won, down when the second did, as tall as the lead.</summary>
    /// <param name="unit">What the lead is counted in.</param>
    public static Chart Games(string[] names, IReadOnlyList<GameResult> games, string unit, Func<GameResult, int> Lead)
    {
        var m = new List<Mark>();
        const double left = 44, top = 34, half = 74, mid = top + half;
        Legend(m, 10, ($"{names[0]} ahead", Ink.First), ($"{names[1]} ahead", Ink.Second));
        double most = Math.Max(1, games.Max(g => Math.Abs(Lead(g))));
        var step = Math.Max(1, Chart.Step(most * 2));
        var scale = half / Math.Max(most, step);
        for (var v = step; v <= Math.Max(most, step); v += step)
            foreach (var y in new[] { mid - v * scale, mid + v * scale })
            {
                m.Add(new Stroke([(left, y), (W, y)], Ink.Grid));
                m.Add(new Words(left - 8, y, $"{v:0.#}", 11, Ink.Dim, 1));
            }
        var slot = (W - left) / games.Count;
        var w = Math.Min(24, Math.Max(1.5, slot - Math.Min(4, Math.Max(1, slot * 0.25))));
        for (var i = 0; i < games.Count; i++)
        {
            var g = games[i];
            var x = left + slot * (i + 0.5);
            var h = Math.Abs(Lead(g)) * scale;
            // Equal points are a stub on the line, in grey
            if (h < 1) m.Add(new Bar(x - w / 2, mid - 2, w, 4, g.Winner is { } s ? Side(s) : Ink.Neutral));
            else m.Add(new Bar(x - w / 2, Lead(g) > 0 ? mid - h : mid, w, h, Side(Lead(g) > 0 ? 0 : 1), Lead(g) > 0 ? BarEnd.Top : BarEnd.Bottom));
            m.Add(new Hit(x - slot / 2, top, slot, half * 2, $"Game {g.Number}, {g.Field}, {GameTypes.Name(g.GameType)}\n{names[0]} against {names[1]}\nVictory points {g.Total(0)} : {g.Total(1)}\nKill points {g.KillPoints[0]} : {g.KillPoints[1]}\nPoints {g.Points[0]} : {g.Points[1]}\n" +
                $"{(g.Winner is { } win ? $"{names[win]} won" : "A draw")} after {g.Turns} turns{(g.Wipeout ? ", the other army wiped out" : "")}"));
        }
        m.Add(new Stroke([(left, mid), (W, mid)], Ink.Dim));
        m.Add(new Words(left - 8, mid, "0", 11, Ink.Dim, 1));
        m.Add(new Words(left + slot / 2, mid + half + 16, "Game 1", 11, Ink.Dim, games.Count > 12 ? 0 : 0.5));
        if (games.Count > 1) m.Add(new Words(left + slot * (games.Count - 0.5), mid + half + 16, games[^1].Number.ToString(), 11, Ink.Dim, 0.5));
        return new($"The lead in {unit} in every game", mid + half + 26, m);
    }

    /// <summary>Two armies side by side on every measure: the bars split by each army's part of the total.</summary>
    public static Chart HeadToHead(string[] names, IReadOnlyList<(string Label, double A, double B, string Format)> rows)
    {
        const double x0 = 290, x1 = W - 60, high = 27;
        var m = new List<Mark>();
        Legend(m, 10, (names[0], Ink.First), (names[1], Ink.Second));
        var y = 34.0;
        foreach (var (label, a, b, format) in rows)
        {
            var mid = y + high / 2;
            var total = a + b;
            var cut = total > 0 ? x0 + (x1 - x0) * a / total : (x0 + x1) / 2;
            m.Add(new Words(0, mid, label, 12.5));
            m.Add(new Words(x0 - 10, mid, a.ToString(format), 12.5, Ink.Text, 1, a > b));
            m.Add(new Words(x1 + 10, mid, b.ToString(format), 12.5, Ink.Text, 0, b > a));
            if (total > 0)
            {
                m.Add(new Bar(x0, mid - 6, Math.Max(0, cut - x0 - 1), 12, Ink.First));
                m.Add(new Bar(cut + 1, mid - 6, Math.Max(0, x1 - cut - 1), 12, Ink.Second));
            }
            else m.Add(new Bar(x0, mid - 6, x1 - x0, 12, Ink.Grid));
            m.Add(new Hit(0, y, W, high, $"{label}\n{names[0]}: {a.ToString(format)}\n{names[1]}: {b.ToString(format)}"));
            y += high;
        }
        var half = (x0 + x1) / 2;
        m.Add(new Stroke([(half, 32), (half, y)], Ink.Text, 1, true));
        return new("Each army's part of the total, measure by measure", y + 4, m);
    }

    /// <summary>What was left of each army at the end of every turn.</summary>
    public static Chart Strength(string[] names, double[][] left)
    {
        const double x0 = 52, x1 = W - 60, top = 34, bottom = 210;
        var m = new List<Mark>();
        Legend(m, 10, (names[0], Ink.First), (names[1], Ink.Second));
        var turns = left[0].Length - 1;
        var most = left.Max(l => l.Max());
        var step = Chart.Step(most);
        var max = Math.Ceiling(most / step - 1e-9) * step;
        double X(int t) => turns == 0 ? x0 : x0 + (x1 - x0) * t / turns;
        double Y(double v) => bottom - (bottom - top) * v / max;
        for (var v = 0.0; v <= max + 1e-6; v += step)
        {
            m.Add(new Stroke([(x0, Y(v)), (x1, Y(v))], v == 0 ? Ink.Dim : Ink.Grid));
            m.Add(new Words(x0 - 8, Y(v), $"{v:#,0}", 11, Ink.Dim, 1));
        }
        for (var t = 0; t <= turns; t++) m.Add(new Words(X(t), bottom + 16, t == 0 ? "Start" : $"Turn {t}", 11, Ink.Dim, 0.5));
        for (var a = 0; a < 2; a++) m.Add(new Stroke([.. left[a].Select((v, t) => (X(t), Y(v)))], Side(a), 2));
        for (var a = 0; a < 2; a++)
        {
            m.Add(new Dot(X(turns), Y(left[a][^1]), 6, Ink.Surface));
            m.Add(new Dot(X(turns), Y(left[a][^1]), 4, Side(a)));
        }
        // The last values, unless they would overlap
        if (Math.Abs(Y(left[0][^1]) - Y(left[1][^1])) >= 14)
            for (var a = 0; a < 2; a++) m.Add(new Words(X(turns) + 12, Y(left[a][^1]), $"{left[a][^1]:0}", 12.5, Ink.Text, 0, true));
        var slot = turns == 0 ? 40 : (x1 - x0) / turns;
        for (var t = 0; t <= turns; t++)
            m.Add(new Hit(X(t) - slot / 2, top, slot, bottom - top, $"{(t == 0 ? "At the start" : $"After turn {t}")}\n{names[0]}: {left[0][t]:0} points\n{names[1]}: {left[1][t]:0} points"));
        return new("Army points left at the end of each turn", bottom + 28, m);
    }

    /// <summary>What each unit destroyed, against its cost.</summary>
    public static Chart Units(int army, IReadOnlyList<(string Name, double Destroyed, double Cost, string Tip)> units, double most)
    {
        const double x0 = 270, x1 = W - 60, high = 24;
        var m = new List<Mark>();
        Legend(m, 10, ("Points destroyed", Side(army)));
        m.Add(new Stroke([(150, 3), (150, 17)], Ink.Text, 2));
        m.Add(new Words(158, 10, "What the unit costs: a bar past the line has paid for it", 12, Ink.Dim));
        var y = 30.0;
        double X(double v) => x0 + (x1 - x0) * v / Math.Max(1, most);
        foreach (var u in units)
        {
            var mid = y + high / 2;
            m.Add(new Words(x0 - 10, mid, Chart.Ends(u.Name, 40), 12, Ink.Text, 1));
            m.Add(new Bar(x0, mid - 6, X(u.Destroyed) - x0, 12, Side(army), BarEnd.Right));
            if (u.Cost > 0) m.Add(new Stroke([(X(u.Cost), mid - 9), (X(u.Cost), mid + 9)], Ink.Text, 2));
            var at = X(u.Destroyed) + 8;
            // Past the cost line when the figure would run into it
            if (u.Cost > 0 && X(u.Cost) > at - 5 && X(u.Cost) < at + 28) at = X(u.Cost) + 8;
            m.Add(new Words(at, mid, $"{u.Destroyed:0}", 12));
            m.Add(new Hit(0, y, W, high, u.Tip));
            y += high;
        }
        m.Add(new Stroke([(x0, 28), (x0, y)], Ink.Dim));
        return new("Points destroyed by each unit, against its cost", y + 4, m);
    }

    /// <summary>How the games were shared out: wins of the first army, draws, wins of the second.</summary>
    public static Chart Splits(string[] names, IReadOnlyList<(string Label, int First, int Draws, int Second)> rows)
    {
        const double x0 = 270, high = 27;
        var m = new List<Mark>();
        Legend(m, 10, (names[0], Ink.First), ("Draws", Ink.Neutral), (names[1], Ink.Second));
        var y = 34.0;
        foreach (var r in rows)
        {
            var mid = y + high / 2;
            double n = r.First + r.Draws + r.Second, x = x0;
            m.Add(new Words(x0 - 10, mid, Chart.Ends(r.Label, 40), 12, Ink.Text, 1));
            foreach (var (count, ink) in new[] { (r.First, Ink.First), (r.Draws, Ink.Neutral), (r.Second, Ink.Second) })
            {
                if (count == 0) continue;
                var w = (W - x0) * count / n;
                m.Add(new Bar(x, mid - 9, Math.Max(1, w - 2), 18, ink));
                if (w > 24) m.Add(new Words(x + 7, mid, count.ToString(), 12, ink == Ink.Neutral ? Ink.Text : Ink.Surface, 0, true));
                x += w;
            }
            m.Add(new Hit(0, y, W, high, $"{r.Label}, {n:0} game{(n == 1 ? "" : "s")}\n{names[0]} won {r.First}\n{names[1]} won {r.Second}\nDraws: {r.Draws}"));
            y += high;
        }
        return new("Wins by battlefield and table edge", y + 4, m);
    }
}
