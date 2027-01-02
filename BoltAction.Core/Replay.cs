namespace BoltAction.Core;

/// <summary>A unit as it was at one moment.</summary>
public sealed record UnitMoment(Place Place, Vec2 At, double Facing, Order? Order, int Pins, bool Gone, bool Destroyed, bool Mounted, Terrain? Building, (Figure Man, Vec2 At)[] Men)
{
    /// <summary>The unit could be seen on the table.</summary>
    public bool OnTable => Place == Place.OnTable && !Gone;
    /// <summary>Whether nothing about the unit changed between two moments.</summary>
    public bool Same(UnitMoment o) => Place == o.Place && At == o.At && Facing == o.Facing && Order == o.Order && Pins == o.Pins && Gone == o.Gone && Destroyed == o.Destroyed && Mounted == o.Mounted &&
        Building == o.Building && Men.AsSpan().SequenceEqual(o.Men);
}

/// <summary>A piece of terrain as it was at one moment: buildings burn down and smoke drifts.</summary>
public readonly record struct TerrainMoment(Terrain Piece, TerrainType Type, bool Burning);

/// <summary>The table right after something happened.</summary>
/// <param name="Units">In the order of Game.Units.</param>
/// <param name="Scores">Victory points, kill points and points of side 0, then of side 1.</param>
public sealed record Moment(GameEvent Event, int Turn, int LastTurn, UnitMoment[] Units, TerrainMoment[] Terrain, int[] Scores);

/// <summary>Remembers a game event by event, so that it can be watched again.</summary>
public sealed class Replay(Game game)
{
    private readonly List<Moment> _moments = [];

    /// <summary>The game that is remembered.</summary>
    public Game Game { get; } = game;
    /// <summary>Every moment so far, one for each event.</summary>
    public IReadOnlyList<Moment> Moments => _moments;
    /// <summary>The men every unit had at the start, in the order of Game.Units. A match file names them by their place here.</summary>
    public Figure[][] Men { get; } = [.. game.Units.Select(u => u.Figures.ToArray())];
    /// <summary>The terrain at the start.</summary>
    public Terrain[] Terrain { get; } = [.. game.Field.Terrain];

    /// <summary>Adds a moment that was read from a file.</summary>
    internal void Add(Moment m) => _moments.Add(m);

    /// <summary>The turns that were played to their end.</summary>
    public int TurnsDone => Game.Over ? Game.Turn : Math.Max(0, Game.Turn - 1);

    /// <summary>Call it for every event, before the game goes on.</summary>
    public void Add(GameEvent e)
    {
        var last = _moments.Count > 0 ? _moments[^1] : null;
        var units = new UnitMoment[Game.Units.Count];
        for (var i = 0; i < units.Length; i++)
        {
            var u = Game.Units[i];
            var now = new UnitMoment(u.Place, u.Position, u.Facing, u.Order, u.Pins, u.Destroyed || u.Exited, u.Destroyed, u.Mounted, u.Building, [.. u.Figures.Select((f, n) => (f, u.FigureAt(n)))]);
            // Most units stay as they were: they share the memory
            units[i] = last is not null && last.Units[i].Same(now) ? last.Units[i] : now;
        }
        TerrainMoment[] terrain = [.. Game.Field.Terrain.Select(t => new TerrainMoment(t, t.Type, t.Type == TerrainType.Building && t.Ground == Ground.Impassable))];
        if (last is not null && last.Terrain.AsSpan().SequenceEqual(terrain)) terrain = last.Terrain;
        int[] scores = [.. new[] { 0, 1 }.SelectMany(s => new[] { Game.Score(s), Game.KillPoints(s), Game.PointsDestroyed(s) })];
        if (last is not null && last.Scores.AsSpan().SequenceEqual(scores)) scores = last.Scores;
        _moments.Add(new(e, Game.Turn, Game.LastTurn, units, terrain, scores));
    }
}
