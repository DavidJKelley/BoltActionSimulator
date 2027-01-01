namespace BoltAction.Core;

/// <summary>What cost an army its men and units.</summary>
public enum LossCause { Shooting, Assault, Broke, Fled, FriendlyFire, Other }

/// <summary>What one unit did and suffered in a game. Values are in army points: a squad that loses half its men loses half its points.</summary>
public sealed class UnitRecord
{
    /// <summary>Counts over the whole game. Orders are those that were carried out.</summary>
    public int Orders, FailedOrders, Shots, Hits, PinsDealt, Assaults, MenKilled, UnitsDestroyed;
    /// <summary>The value of the enemies this unit killed, or broke with its attack, by how it did it.</summary>
    public readonly Dictionary<LossCause, double> Destroyed = [];
    /// <summary>The value the unit lost itself.</summary>
    public double Lost;
    /// <summary>What ended the unit; null while it is still there.</summary>
    public LossCause? EndedBy;
    /// <summary>Whose attack ended it, if it was one.</summary>
    public Unit? EndedByUnit;
    /// <summary>The turn in which it was lost.</summary>
    public int? EndedOnTurn;
}

/// <summary>Keeps count of what every unit does, for the analysis of a run of games.</summary>
public sealed partial class Game
{
    /// <summary>What every unit did so far.</summary>
    public Dictionary<Unit, UnitRecord> Records { get; } = [];
    /// <summary>For the end of every turn, the value each side has left.</summary>
    public List<double[]> ValueLeft { get; } = [];

    /// <summary>Whose attack is being resolved; losses are put down to it.</summary>
    private (Unit By, LossCause How)? _blame;

    /// <summary>Puts the blame back where it was when an attack is over.</summary>
    private readonly struct BlameScope(Game game, (Unit, LossCause)? before) : IDisposable
    {
        /// <summary>Called at the end of the using block.</summary>
        public void Dispose() => game._blame = before;
    }

    /// <summary>Puts losses down to a unit's attack until the result is disposed of.</summary>
    private BlameScope Blame(Unit by, LossCause how)
    {
        var before = _blame;
        _blame = (by, how);
        return new(this, before);
    }

    /// <summary>Counts men who fell, at their share of the unit's points.</summary>
    private void RecordCasualties(Unit u, int men)
    {
        if (men <= 0) return;
        RecordLoss(u, u.Points * men / (double)Math.Max(1, u.StartingStrength), null);
        if (_blame is { } b && b.By.Side != u.Side) Records[b.By].MenKilled += men;
    }

    /// <summary>Counts a unit that is gone: what is left of its points is lost with it.</summary>
    private void RecordDestroyed(Unit u, LossCause? how)
    {
        var r = Records[u];
        r.EndedBy = RecordLoss(u, u.Points - r.Lost, how);
        r.EndedOnTurn = Turn;
        if (_blame is not { } b || b.By == u) return;
        r.EndedByUnit = b.By;
        if (b.By.Side != u.Side) Records[b.By].UnitsDestroyed++;
    }

    /// <summary>Adds to what a unit lost and to what the attacker destroyed, and says what the cause was.</summary>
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

    /// <summary>Notes what both sides have left at the end of a turn.</summary>
    private void RecordTurn() => ValueLeft.Add([.. Enumerable.Range(0, 2).Select(side => Units.Where(u => u.Side == side).Sum(u => u.Points - Records[u].Lost))]);
}
