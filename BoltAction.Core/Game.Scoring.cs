namespace BoltAction.Core;

/// <summary>Objectives, victory points, and how the game ends.</summary>
public sealed partial class Game
{
    private int? _suddenWinner;
    private readonly int[] _bonus = new int[2];

    private int? SuddenWinner() => _suddenWinner;
    private bool _bothBlown;

    /// <summary>Manhunt: the officer the attacker is after, the highest in rank and the most expensive.</summary>
    public Unit? Hunted() => Field.Scenario.Victory != VictoryCondition.Manhunt ? null :
        _hunted ??= UnitsOf(1 - Field.Scenario.Attacker, all: true).Where(u => u.IsCommander).OrderByDescending(u => u.Has(Rules.CompanyCommander)).ThenByDescending(u => u.Points).FirstOrDefault();
    private Unit? _hunted;

    /// <summary>Where a unit in reserve or in the first wave may come onto the table.</summary>
    public IEnumerable<Vec2> EntryPoints(Unit u)
    {
        if (u.Flank != 0) return Field.FlankPoints(u.Side, u.Flank).Concat(Field.EntryPoints(u.Side)).Where(p => Turn >= 5 || !Field.InZone(1 - u.Side, p));
        if (u.Place == Place.Reserve && Field.Scenario.ReservesFromAnyEdge) return Field.EdgePoints();
        var own = Field.EntryPoints(u.Side).ToList();
        return own.Count > 0 ? own : Field.EdgePoints();
    }

    /// <summary>Key Positions: D3+4 markers, more than 12" apart and more than 6" from the table's edges.</summary>
    private void PlaceRandomObjectives()
    {
        if (!Field.Scenario.RandomObjectives || Field.Objectives.Count > 0) return;
        var wanted = Dice.D3() + 4;
        for (var tries = 0; tries < 4000 && Field.Objectives.Count < wanted; tries++)
        {
            var p = new Vec2(7 + Dice.Pick((int)Field.Width - 13), 7 + Dice.Pick((int)Field.Height - 13));
            if (Field.Objectives.Any(o => o.Position.DistanceTo(p) <= 12) || Field.Terrain.Any(t => t.Ground == Ground.Impassable && t.Contains(p))) continue;
            Field.Objectives.Add(new Objective { Name = $"Position {Field.Objectives.Count + 1}", Position = p });
        }
    }

    /// <summary>Whether a unit can take an objective: infantry or artillery, on foot or riding in a transport.</summary>
    private static bool Holds(Unit u, Objective o) =>
        u.OnTable && u.Counts && (!u.IsVehicle || u.Riders.Any(r => r.Counts)) && u.DistanceTo(o.Position) <= 3;

    /// <summary>The side that holds an objective: the only one near it, with a unit that can take it.</summary>
    private int? Controller(Objective o)
    {
        var sides = Units.Where(u => u.OnTable && u.DistanceTo(o.Position) <= 3 && !(u.IsTransport && u.Riders.Count == 0)).Select(u => u.Side).Distinct().ToList();
        return sides.Count == 1 && UnitsOf(sides[0]).Any(u => Holds(u, o)) ? sides[0] : null;
    }

    /// <summary>What one objective is worth in this scenario.</summary>
    private int WorthOf(Objective o) => (Field.Scenario.Victory == VictoryCondition.GrandTactical ? o.Kind == ObjectiveKind.Position ? 3 : 5 : Field.Scenario.PointsPerObjective) *
        (Field.Scenario.Attrition ? Size / Field.Objectives.Count : 1);

    /// <summary>The points size of the game.</summary>
    private int Size => Armies.Max(a => a.Points);

    /// <summary>How many victory points a side must be ahead to win.</summary>
    public int LeadToWin => Field.Scenario.Attrition ? Math.Max(1, Field.Scenario.WinMargin * Size / 10) : Field.Scenario.WinMargin;

    /// <summary>The enemy units that count as destroyed by a side.</summary>
    private IEnumerable<Unit> KilledBy(int side) => Units.Where(u => u.Side != side && u.Destroyed && u.Counts);

    /// <summary>What the enemy units that were destroyed cost, whatever the scenario scores for.</summary>
    public int PointsDestroyed(int side) => KilledBy(side).Sum(u => u.Points);
    /// <summary>How many enemy units were destroyed, whatever the scenario scores for.</summary>
    public int KillPoints(int side) => KilledBy(side).Count();

    /// <summary>The final score. A draw may still be decided by the rulebook's tie-breaker: at least two more units destroyed.</summary>
    public string Result
    {
        get
        {
            var first = Winner ?? 0;
            var lead = KillPoints(0) - KillPoints(1);
            return $"Victory points {Score(first)} to {Score(1 - first)}, kill points {KillPoints(first)} to {KillPoints(1 - first)}, points {PointsDestroyed(first)} to {PointsDestroyed(1 - first)}." +
                (Winner is null && Math.Abs(lead) >= 2 ? $" {SideName(lead > 0 ? 0 : 1)} destroyed more units, which the tie-breaker calls a winning draw." : "");
        }
    }

    /// <summary>The documents change hands when a unit reaches them.</summary>
    private async Task AfterActivation(Unit u)
    {
        if (!u.OnTable) return;
        if (Field.Objectives.FirstOrDefault(o => o.Kind == ObjectiveKind.Documents) is not { } secret) return;
        if (secret.Carrier is { Destroyed: false } c) secret.Position = (c.Transport ?? c).Position;
        else secret.Carrier = null;
        if (secret.Carrier is null && u.Type == UnitType.Infantry && u.Counts && !_home.Contains(secret) && u.DistanceTo(secret.Position) <= 1.5)
        {
            secret.Carrier = u;
            secret.HeldBy = u.Side;
            await Say(EventKind.Score, $"{u.Name} picks up {secret.Name}.", u);
        }
        // Getting it back to the unit's own table edge wins the game
        if (secret.Carrier is { } carrier && (carrier.Transport ?? carrier) == u && !_home.Contains(secret) && Field.EntryPoints(u.Side).Any(p => u.DistanceTo(p) <= 1.5))
        {
            _home.Add(secret);
            _bonus[u.Side] += WorthOf(secret);
            if (Field.Scenario.Victory == VictoryCondition.TopSecret) _suddenWinner = u.Side;
            await Say(EventKind.Score, $"{u.Name} brings {secret.Name} home.", u);
        }
    }
    private readonly HashSet<Objective> _home = [];

    /// <summary>What the game type does at the end of a turn: objectives change hands and bases blow up.</summary>
    private async Task ScoreTurnEnd()
    {
        foreach (var o in Field.Objectives.Where(o => o.Kind is ObjectiveKind.Position or ObjectiveKind.Strategic))
        {
            var holder = Controller(o);
            // The one position that must be held counts only while somebody stands on it
            if (holder is null && (o.Kind == ObjectiveKind.Strategic || o.HeldBy is null) || holder == o.HeldBy) { if (o.Kind == ObjectiveKind.Strategic) o.HeldBy = holder; continue; }
            if (holder is null) continue;
            o.HeldBy = holder;
            await Say(EventKind.Score, $"{SideName(holder.Value)} takes {o.Name}.");
        }

        var blown = new List<int>();
        foreach (var o in Field.Objectives.Where(o => o.Kind == ObjectiveKind.Base && !o.Destroyed))
        {
            var side = 1 - o.Owner!.Value;
            foreach (var u in UnitsOf(side).Where(u => u.OnTable && !u.IsVehicle && u.Counts && u.Order != Order.Down && u.DistanceTo(o.Position) <= 3).ToList())
            {
                var roll = Dice.D6();
                if (roll < Field.Scenario.DemolitionOn) { await Say(EventKind.Score, $"{u.Name} sets charges at {o.Name}, but they fail ({roll}).", u); continue; }
                o.Destroyed = true;
                _bonus[side] += WorthOf(o);
                blown.Add(side);
                await Say(EventKind.Score, $"{u.Name} blows up {o.Name}.", u);
                break;
            }
        }
        if (Field.Scenario.Victory != VictoryCondition.Demolition || blown.Count == 0) return;
        if (blown.Count == 1) _suddenWinner = blown[0]; else _bothBlown = true;
    }

    /// <summary>A side's victory points as things stand.</summary>
    public int Score(int side)
    {
        var (kills, objectives, zone) = ScoreParts(side);
        return kills + objectives + zone;
    }

    /// <summary>A side's victory points by where they come from: units destroyed, objectives, and units in the enemy's zone.</summary>
    public (int Kills, int Objectives, int Zone) ScoreParts(int side)
    {
        var s = Field.Scenario;
        var attacks = !s.OneSided || side == s.Attacker;
        int points = _bonus[side] + Field.Objectives.Where(o => o.Kind is ObjectiveKind.Position or ObjectiveKind.Strategic && o.HeldBy == side).Sum(WorthOf), zone = 0;
        // The man himself is the only prize in a manhunt
        if (s.Victory == VictoryCondition.Manhunt && (attacks ? _suddenWinner == side : Hunted() is { Destroyed: false })) points = s.PointsPerObjective;
        int Each(Unit u) => s.Attrition ? u.Points : 1;
        foreach (var u in UnitsOf(side, all: true).Where(u => u.Counts && !u.Destroyed))
        {
            var at = u.Transport ?? u;
            if (u.Exited) { if (attacks) zone += s.PointsPerUnitExited * Each(u); }
            else if (!at.OnTable) continue;
            else if (Field.InZone(1 - side, at.Position)) { if (attacks) zone += s.PointsPerUnitInEnemyZone * Each(u); }
            else if (s.Victory == VictoryCondition.LandGrab && !Field.InZone(side, at.Position) && Field.IsNeutralQuarter(at.Position)) zone += Each(u);
        }
        var kill = s.Victory == VictoryCondition.Envelopment && !attacks ? 2 : s.PointsPerUnitDestroyed;
        return (kill * KilledBy(side).Sum(Each), points, zone);
    }

    /// <summary>The winning side when the game is over, or null for a draw.</summary>
    private int? DecideWinner()
    {
        if (_suddenWinner is not null) return _suddenWinner;
        var s = Field.Scenario;
        if (s.Victory == VictoryCondition.Manhunt) return Hunted() is { Destroyed: true } ? null : 1 - s.Attacker;
        if (s.Victory == VictoryCondition.PointDefence)
            return Field.Objectives.Count(o => o.HeldBy == s.Attacker) switch { 0 => 1 - s.Attacker, 1 => null, _ => s.Attacker };
        // With kill points only the count decides, even when one army is gone
        if (s.Victory != VictoryCondition.KillPoints && UnitsOf(0).Any() != UnitsOf(1).Any()) return UnitsOf(0).Any() ? 0 : 1;
        var lead = Score(0) - Score(1);
        return Math.Abs(lead) < LeadToWin ? null : lead > 0 ? 0 : 1;
    }
}
