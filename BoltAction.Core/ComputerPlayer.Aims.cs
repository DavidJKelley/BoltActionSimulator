namespace BoltAction.Core;

/// <summary>What the game type asks for: where a unit wins victory points, and which units have some at stake.</summary>
public sealed partial class ComputerPlayer
{
    /// <summary>An objective that is won by standing on it.</summary>
    private static bool Holdable(Objective o) => o.Kind is ObjectiveKind.Position or ObjectiveKind.Strategic;
    /// <summary>The victory points an objective brings, as a share of the lead that wins the game.</summary>
    private static double PointsOf(Game game, Objective o) => game.Field.Scenario.Victory switch
    {
        VictoryCondition.GrandTactical => o.Kind == ObjectiveKind.Strategic ? 5 : 3, VictoryCondition.HoldUntilRelieved => 3, VictoryCondition.PointDefence => 2,
        _ => Math.Max(1, game.Field.Scenario.PointsPerObjective)
    } / (double)Math.Max(1, Math.Min(game.LeadToWin, 2));

    /// <summary>The victory points that go with a unit's death: for the kill, and for what it holds. They count more as the end comes nearer.</summary>
    private static double StakeOf(Game game, Unit u)
    {
        if (!u.Counts) return 0;
        var s = game.Field.Scenario;
        var lead = Math.Max(1, Math.Min(game.LeadToWin, 2));
        var attacks = !s.OneSided || u.Side == s.Attacker;
        double kill = s.Victory == VictoryCondition.Envelopment && attacks ? 2 : s.PointsPerUnitDestroyed, held = 0;
        if (u == game.Hunted()) return 1;
        if (u.OnTable)
        {
            if (attacks && s.PointsPerUnitInEnemyZone > 0 && game.Field.InZone(1 - u.Side, u.Position)) held += s.PointsPerUnitInEnemyZone;
            foreach (var o in game.Field.Objectives)
            {
                if (o.Kind == ObjectiveKind.Documents) { if (o.Carrier == u) held += 3; }
                else if (o.Destroyed || u.DistanceTo(o.Position) > 3) continue;
                else if (o.Kind == ObjectiveKind.Base) held += o.Owner != u.Side && !u.IsVehicle ? 2 : 0;
                else held += PointsOf(game, o) * lead * 0.6;
            }
        }
        return (kill + held * (0.3 + 0.7 * game.Turn / game.LastTurn)) / lead;
    }

    /// <summary>What a spot is worth for winning the game, in army points.</summary>
    private double Aims(Game game, Unit u, Vec2 p, double pull, int left, List<Unit> enemies)
    {
        var field = game.Field;
        var s = field.Scenario;
        var lead = Math.Max(1, Math.Min(game.LeadToWin, 2));
        var attacks = !s.OneSided || u.Side == s.Attacker;
        var run = Math.Max(1, Game.Speed(u, true));
        var holder = u.Counts && (!u.IsVehicle || u.Passengers is not null);
        var reach = Math.Min(u.Radius, 2.5);
        // What is left of a prize that is some way off: nothing when the game ends before the unit gets there
        double Share(double distance)
        {
            if (distance <= 0) return 1;
            var turns = Math.Ceiling(distance / run);
            return turns > left ? 0 : Math.Pow(how.Wait, turns) * (1 - 0.15 * (distance / run - turns + 1));
        }
        // Where only the end of the game counts, there is no hurry: it is enough to be able to get there in time
        double InTime(double distance)
        {
            var spare = left - (distance <= 0 ? 0 : Math.Ceiling(distance / run));
            return spare < 0 ? 0 : left == 0 ? 1 : spare >= 2 ? how.Patience : spare == 1 ? how.Patience + (1 - how.Patience) * 0.4 : how.Patience + (1 - how.Patience) * 0.3;
        }
        double value = 0, drift = 0;

        if (holder && field.Objectives.Any(Holdable))
        {
            double best = 0, near = 99;
            foreach (var o in field.Objectives.Where(Holdable))
            {
                var d = Math.Max(0, p.DistanceTo(o.Position) - reach - 2);
                near = Math.Min(near, d);
                var others = game.UnitsOf(u.Side).Count(f => f != u && f.OnTable && !f.IsVehicle && f.Counts && f.DistanceTo(o.Position) <= Math.Max(3, d));
                var worth = PointsOf(game, o);
                var threat = enemies.Any(e => !e.IsVehicle && e.DistanceTo(o.Position) < 15);
                // One that is ours stays ours until somebody takes it, except the one that must be held
                if (o.HeldBy == u.Side && o.Kind == ObjectiveKind.Position) worth *= threat ? 0.6 : 0.15;
                best = Math.Max(best, worth * (o.Kind == ObjectiveKind.Strategic ? InTime(d) : Share(d)) * Math.Pow(0.45, others));
            }
            value += how.Win * best * pull;
            drift = -near * 0.4 * pull;
        }
        else if (field.Objectives.Where(Holdable).Any(o => o.HeldBy != u.Side && p.DistanceTo(o.Position) <= 3 + u.Radius * 0.5 && enemies.Any(e => e.DistanceTo(o.Position) <= 3)))
            value += how.Win * 0.4;

        if (attacks && u.Counts && s.PointsPerUnitInEnemyZone + s.PointsPerUnitExited > 0)
        {
            var d = field.Zones[1 - u.Side].Min(z => Geo.Contains(z, p) ? 0 : Geo.Distance(z, p));
            var zone = s.PointsPerUnitInEnemyZone * (s.PointsPerUnitExited > 0 ? Share(d) : InTime(d));
            if (s.Victory == VictoryCondition.LandGrab && d > 0 && !field.InZone(u.Side, p) && field.IsNeutralQuarter(p)) zone = Math.Max(zone, InTime(0));
            if (s.PointsPerUnitExited > 0)
            {
                var edge = u.Side == 0 && field.EntryPoints(1).Any() ? field.EntryPoints(1).Min(e => e.DistanceTo(p)) : field.EntryPoints(1 - u.Side).Select(e => e.DistanceTo(p)).DefaultIfEmpty(99).Min();
                zone = Math.Max(zone, s.PointsPerUnitExited * Share(edge) * 0.9);
            }
            value += how.Win * zone / lead * (u.Type == UnitType.Artillery ? 0.2 : 1);
            drift -= d * 0.4 * pull;
        }

        switch (s.Victory)
        {
            case VictoryCondition.TopSecret:
                var secret = field.Objectives[0];
                if (secret.Carrier == u) value += how.Win * 3 * Share(field.EntryPoints(u.Side).Min(e => e.DistanceTo(p)) - 1.5) - field.EntryPoints(u.Side).Min(e => e.DistanceTo(p)) * 2;
                else if (secret.Carrier?.Side == u.Side) drift -= Math.Max(0, p.DistanceTo(secret.Position) - 8) * 0.5;
                else
                {
                    var d = Math.Max(0, p.DistanceTo(secret.Position) - 1.5 - Math.Max(0, reach - 0.5));
                    value += u.Type == UnitType.Infantry && u.Counts ? how.Win * 1.5 * Share(d) * pull : 0;
                    drift -= d * pull;
                }
                break;
            case VictoryCondition.Demolition:
                foreach (var o in field.Objectives.Where(o => !o.Destroyed && o.Owner is not null))
                {
                    var d = Math.Max(0, p.DistanceTo(o.Position) - reach - 2);
                    if (o.Owner != u.Side) { value += holder && !u.IsVehicle ? how.Win * 2 * Share(d) * pull : 0; drift -= d * 0.8 * pull; }
                    else if (pull < 0.5 || enemies.Any(e => !e.IsVehicle && e.DistanceTo(o.Position) < 16)) { value += how.Win * 0.3 * (d <= 6 ? 1 : 0); drift -= d * 0.5; }
                }
                break;
            case VictoryCondition.Manhunt when game.Hunted() is { Destroyed: false } officer:
                if (u == officer) value += Math.Min(26, enemies.Where(e => e.CanAssault).Select(e => e.DistanceTo(p)).DefaultIfEmpty(26).Min()) * how.Win / 20;
                else if (attacks) drift -= Math.Max(0, officer.Position.DistanceTo(p) - (u.CanAssault && !u.IsVehicle ? 0 : 12)) * 1.5 * pull;
                else drift -= Math.Max(0, officer.Position.DistanceTo(p) - 8) * 0.4 * pull;
                break;
        }
        if (value + drift != 0) return value + drift;
        if (enemies.Count == 0) return -p.DistanceTo(field.Centre) * 0.5 * pull;
        // Get into effective range of something, no closer
        var range = u.Weapons.Select(w => Math.Min(w.Range, 24)).DefaultIfEmpty(24).Max() * 0.75;
        return -Math.Max(0, enemies.Min(e => e.DistanceTo(p)) - range) * 0.9 * pull;
    }
}
