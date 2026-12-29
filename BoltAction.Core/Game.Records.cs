namespace BoltAction.Core;

/// <summary>What cost an army its men and units.</summary>
public enum LossCause { Shooting, Assault, Broke, Fled, FriendlyFire, Other }

/// <summary>What one unit did and suffered in a game. Values are in army points: a squad that loses half its men loses half its points.</summary>
public sealed class UnitRecord
{
    public int Orders, FailedOrders, Shots, Hits, PinsDealt, Assaults, MenKilled, UnitsDestroyed;
    /// <summary>The value of the enemies this unit killed, or broke with its attack, by how it did it.</summary>
    public readonly Dictionary<LossCause, double> Destroyed = [];
    public double Lost;
    public LossCause? EndedBy;
    public Unit? EndedByUnit;
    public int? EndedOnTurn;
}

public sealed partial class Game
{
    /// <summary>What every unit did so far.</summary>
    public Dictionary<Unit, UnitRecord> Records { get; } = [];
    /// <summary>For the end of every turn, the value each side has left.</summary>
    public List<double[]> ValueLeft { get; } = [];

    /// <summary>Whose attack is being resolved; losses are put down to it.</summary>
    private (Unit By, LossCause How)? _blame;

    private readonly struct BlameScope(Game game, (Unit, LossCause)? before) : IDisposable
    {
        public void Dispose() => game._blame = before;
    }

    private BlameScope Blame(Unit by, LossCause how)
    {
        var before = _blame;
        _blame = (by, how);
        return new(this, before);
    }

    private void RecordCasualties(Unit u, int men)
    {
        if (men <= 0) return;
        RecordLoss(u, u.Points * men / (double)Math.Max(1, u.StartingStrength), null);
        if (_blame is { } b && b.By.Side != u.Side) Records[b.By].MenKilled += men;
    }

    private void RecordDestroyed(Unit u, LossCause? how)
    {
        var r = Records[u];
        r.EndedBy = RecordLoss(u, u.Points - r.Lost, how);
        r.EndedOnTurn = Turn;
        if (_blame is not { } b || b.By == u) return;
        r.EndedByUnit = b.By;
        if (b.By.Side != u.Side) Records[b.By].UnitsDestroyed++;
    }

    private LossCause RecordLoss(Unit u, double value, LossCause? how)
    {
        Records[u].Lost += value;
        var cause = how ?? _blame?.How ?? LossCause.Other;
        if (_blame is not { } b || b.By == u) return cause;
        if (b.By.Side == u.Side) return LossCause.FriendlyFire;
        var by = Records[b.By].Destroyed;
        by[cause] = by.GetValueOrDefault(cause) + value;
        return cause;
    }

    private void RecordTurn() => ValueLeft.Add([.. Enumerable.Range(0, 2).Select(side => Units.Where(u => u.Side == side).Sum(u => u.Points - Records[u].Lost))]);
}
