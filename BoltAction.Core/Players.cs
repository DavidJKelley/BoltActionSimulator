namespace BoltAction.Core;

/// <summary>Where a unit deploys: a spot, or a building it occupies.</summary>
public sealed record Placement(Vec2 Position, double Facing, Terrain? Building = null);

/// <summary>What a unit does with its move. At most one of Assault, Enter, Embark and Exit (leaving the table) may be set.</summary>
public sealed record MoveChoice(Vec2 To, double? Facing = null, Unit? Assault = null, Terrain? Enter = null, Unit? Embark = null, bool Exit = false);

/// <summary>A target a unit can fire at, with what the shooting is expected to do.</summary>
public sealed record TargetOption(Unit Target, double Distance, Cover Cover, int Weapons, Forecast Forecast);

/// <summary>The average result of an attack.</summary>
public sealed record Forecast(double Hits, double Casualties, double Pins, double DestroyChance)
{
    /// <summary>An attack that does nothing.</summary>
    public static readonly Forecast None = new(0, 0, 0, 0);
}

/// <summary>Choices that come up now and then. The answers are numbered; 0 is always the first one listed here.</summary>
public enum Question
{
    /// <summary>How a unit in reserve arrives: from its own edge, round the left flank, or round the right.</summary>
    Outflank,
    /// <summary>What an observer does with a Fire order: spot only, call a barrage, call smoke, or call an air strike.</summary>
    Observer,
    /// <summary>Whether riders stay mounted or get off and fight on foot.</summary>
    Dismount,
    /// <summary>Whether a closed vehicle keeps its hatches shut, or fires its pintle weapon and counts as open-topped this turn.</summary>
    Pintle,
    /// <summary>Whether to wait, or use the intelligence officer now to get the first order.</summary>
    Intelligence
}

/// <summary>Makes one side's decisions: the person at the screen, or the computer.</summary>
public interface IPlayer
{
    /// <summary>Which units to hold in reserve; between min and max of them.</summary>
    Task<IReadOnlyCollection<Unit>> ChooseReserves(Game game, int side, int min, int max);
    Task<Placement> Deploy(Game game, Unit unit);
    /// <summary>The next unit to activate and its order. Null only when optional ("You men, snap to action!").</summary>
    Task<(Unit Unit, Order Order)?> ChooseOrder(Game game, int side, IReadOnlyList<Unit> units, bool optional);
    /// <summary>Where the unit moves; null to stay where it is.</summary>
    Task<MoveChoice?> ChooseMove(Game game, Unit unit, MoveOptions options);
    /// <summary>What to fire at; null to hold fire.</summary>
    Task<Unit?> ChooseTarget(Game game, Unit unit, IReadOnlyList<TargetOption> targets);
    /// <summary>Whether a unit under fire goes Down (or, with the Recce rule, escapes).</summary>
    Task<bool> ReactToFire(Game game, Unit unit, Unit shooter);
    /// <summary>Whether a unit fires at an enemy that assaults it or moves through its ambush.</summary>
    Task<bool> OpportunityFire(Game game, Unit unit, Unit enemy);
    /// <summary>Whether a unit keeps its Down or Ambush order into the next turn.</summary>
    Task<bool> KeepOrder(Game game, Unit unit);
    /// <summary>Answers a question with the number of one of the options.</summary>
    Task<int> Choose(Game game, Unit unit, Question question, IReadOnlyList<string> options);
    /// <summary>Where on the table an observer calls down a barrage or smoke.</summary>
    Task<Vec2> ChoosePoint(Game game, Unit unit, bool smoke);
}

/// <summary>What an event is about. The log and the sounds go by it.</summary>
public enum EventKind { Info, Turn, Order, Move, Fire, Damage, Morale, Assault, Score }

/// <summary>Something that happened, for the log and the table view.</summary>
public sealed record GameEvent(EventKind Kind, string Text, Unit? Actor = null, Unit? Target = null);
