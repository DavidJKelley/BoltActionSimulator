namespace BoltAction.Core;

/// <summary>A legal move: the route, its length, and the heading the unit ends on.</summary>
public sealed record MovePlan(IReadOnlyList<Vec2> Path, double Length, double Facing);

/// <summary>Everything a unit may do with an Advance or Run move.</summary>
public sealed class MoveOptions
{
    private const double Reach = 1.6;
    private readonly Game _game;
    private readonly bool _run, _entering;
    private readonly double _range;
    private readonly List<Vec2> _starts;
    private readonly List<Terrain> _near;
    private readonly List<Unit> _enemies;
    private readonly Dictionary<(int X, int Y), (double Cost, (int X, int Y)? From, int Start)> _field = [];

    /// <summary>The unit that moves.</summary>
    public Unit Unit { get; }
    /// <summary>Advance or Run.</summary>
    public Order Order { get; }
    /// <summary>Grid points, an inch apart, that the unit can reach.</summary>
    public IReadOnlyList<Vec2> Destinations { get; }
    /// <summary>The empty buildings it can enter.</summary>
    public IReadOnlyList<Terrain> Buildings { get; private set; } = [];
    /// <summary>The vehicles it can board, or that can tow it.</summary>
    public IReadOnlyList<Unit> Transports { get; private set; } = [];
    /// <summary>The enemies it can assault.</summary>
    public IReadOnlyList<AssaultOption> Assaults { get; private set; } = [];
    /// <summary>How far it can go, in inches, off the road.</summary>
    public double Range => _range;
    /// <summary>The unit comes on from its table edge rather than from where it stands.</summary>
    public bool Entering => _entering;

    /// <summary>An enemy that can be assaulted, and the way to it. Crossing an obstacle or rough ground lets the defender strike first.</summary>
    public sealed record AssaultOption(Unit Target, double Distance, bool CrossesObstacle, MovePlan Approach);

    /// <summary>Works out where the unit can go. This is the most expensive thing the engine does, so it is made once for each order.</summary>
    internal MoveOptions(Game game, Unit unit, Order order, Unit? assaulting = null)
    {
        (_game, Unit, Order) = (game, unit, order);
        _run = order == Order.Run;
        _entering = unit.Place is Place.FirstWave or Place.Reserve;
        _range = Game.Speed(unit, _run);
        _enemies = game.UnitsOf(1 - unit.Side).Where(e => e.OnTable && e.Building is null && e != assaulting && !e.Has(Rules.Spotter)).ToList();

        if (_entering) _starts = game.EntryPoints(unit).ToList();
        else if (unit.Transport is { } t) _starts = Around(t.Hull, 0.6);
        else if (unit.Building is { } b) _starts = Around(b.Shape, 0.6);
        else _starts = [unit.Position];

        var origin = _entering ? game.Field.Centre : _starts[0];
        var span = _entering ? 200 : _range * 2 + 12;
        _near = game.Field.Terrain.Where(x => x.Ground != Ground.Open && (assaulting?.Building is null || x != assaulting.Building) && Geo.Distance(x.Shape, origin) <= span).ToList();

        var canMove = _range > 0 && !(unit.IsVehicle && unit.Immobilised);
        if (unit.Type == UnitType.Artillery && unit.Place == Place.OnTable) FindTransports();
        if (!canMove) { Destinations = []; return; }
        if (unit.IsVehicle && !_entering) Destinations = VehicleDestinations();
        else
        {
            Flood();
            Destinations = _field.Keys.Select(k => new Vec2(k.X, k.Y)).Concat(AlongTheRoad()).Where(p => game.CanStand(unit, p)).ToList();
        }
        if (assaulting is null) FindSpecialMoves();
    }

    /// <summary>Points just outside a shape, where men get out of a building or a vehicle.</summary>
    private List<Vec2> Around(IReadOnlyList<Vec2> shape, double gap)
    {
        var centre = Geo.Centroid(shape);
        var list = new List<Vec2>();
        for (int i = 0, j = shape.Count - 1; i < shape.Count; j = i++)
        {
            var steps = Math.Max(1, (int)shape[i].DistanceTo(shape[j]));
            for (var s = 0; s < steps; s++)
            {
                var p = shape[j] + (shape[i] - shape[j]) * ((s + 0.5) / steps);
                var outward = p - centre;
                list.Add(p + outward * (gap / Math.Max(0.1, outward.Length)));
            }
        }
        return list.Where(p => p.X >= 0 && p.Y >= 0 && p.X <= _game.Field.Width && p.Y <= _game.Field.Height).ToList();
    }

    /// <summary>Whether the unit may cross from a to b on this order.</summary>
    private bool CanCross(Vec2 a, Vec2 b)
    {
        foreach (var t in _near)
            if (!Allows(t, Unit, _run) && t.Touches(a, b)) return false;
        foreach (var e in _enemies)
        {
            var clearance = 1 + (Unit.IsVehicle ? Unit.HullWidth / 2 : 0.5) + (e.IsVehicle ? 0 : 0.5);
            var d = e.DistanceTo(b);
            if (d < clearance && d < e.DistanceTo(a)) return false;
        }
        return true;
    }

    /// <summary>The playsheet's terrain table.</summary>
    public static bool Allows(Terrain t, Unit u, bool run)
    {
        switch (t.Ground)
        {
            case Ground.Open or Ground.Road: return true;
            case Ground.Impassable when t.Type == TerrainType.Water && u.Has(Rules.Amphibious): return !run;
            case Ground.Impassable or Ground.Building: return false;
            case Ground.Rough:
                if (u.IsVehicle) return u.Drive != Drive.Wheeled && !run;
                if (u.Type == UnitType.Artillery || u.OnMotorcycles) return false;
                return !run || u.Has(Rules.Fieldcraft);
            default:
                if (u.IsVehicle) return u.Drive != Drive.Wheeled && !t.AntiTank;
                return u.Type != UnitType.Artillery && !u.OnMotorcycles && !run;
        }
    }

    // ---- Men: shortest routes over a one-inch grid

    /// <summary>The steps from one grid point to others nearby. There are 16 directions, so that ways come out nearly straight.</summary>
    private static readonly (int X, int Y, double D)[] Steps = (
        from x in Enumerable.Range(-2, 5) from y in Enumerable.Range(-2, 5)
        where (x != 0 || y != 0) && Math.Abs(x) + Math.Abs(y) <= 3 && !(x % 2 == 0 && y % 2 == 0)
        select (x, y, Math.Sqrt(x * x + y * y))).ToArray();

    /// <summary>Finds the shortest way to every point within reach, from the nearest outwards (Dijkstra's algorithm).</summary>
    private void Flood()
    {
        var queue = new PriorityQueue<(int, int), double>();
        for (var s = 0; s < _starts.Count; s++)
        {
            var from = _starts[s];
            for (var x = (int)Math.Floor(from.X) - 1; x <= from.X + 2; x++)
                for (var y = (int)Math.Floor(from.Y) - 1; y <= from.Y + 2; y++)
                {
                    var p = new Vec2(x, y);
                    var d = p.DistanceTo(from);
                    if (d <= Reach) Offer((x, y), d, null, s, from, p, queue);
                }
        }
        var done = new HashSet<(int, int)>();
        while (queue.TryDequeue(out var k, out _))
        {
            if (!done.Add(k)) continue;
            var (cost, _, start) = _field[k];
            var at = new Vec2(k.Item1, k.Item2);
            foreach (var (dx, dy, d) in Steps)
            {
                var n = (k.Item1 + dx, k.Item2 + dy);
                if (cost + d <= _range && !done.Contains(n)) Offer(n, cost + d, k, start, at, new Vec2(n.Item1, n.Item2), queue);
            }
        }
    }

    /// <summary>Notes a way to a grid point if it is shorter than the one known so far.</summary>
    private void Offer((int X, int Y) key, double cost, (int, int)? from, int start, Vec2 a, Vec2 b, PriorityQueue<(int, int), double> queue)
    {
        if (b.X < 0.5 || b.Y < 0.5 || b.X > _game.Field.Width - 0.5 || b.Y > _game.Field.Height - 0.5) return;
        if (cost > _range || _field.TryGetValue(key, out var old) && old.Cost <= cost || !CanCross(a, b)) return;
        _field[key] = (cost, from, start);
        queue.Enqueue(key, cost);
    }

    /// <summary>The route to a point for men, or for anything coming on from the table edge.</summary>
    private MovePlan? Route(Vec2 to)
    {
        // Straight there if nothing is in the way
        var direct = _starts.OrderBy(s => s.DistanceTo(to)).Take(3).FirstOrDefault(s => s.DistanceTo(to) <= _range + 1e-6 && Clear(s, to), new Vec2(-1, -1));
        if (direct.X < 0 && Rides && _starts.FirstOrDefault(s => s.DistanceTo(to) <= _range * 2 && AllOnRoad(s, to) && Clear(s, to), direct) is { X: >= 0 } road) direct = road;
        if (direct.X >= 0) return new([direct, to], direct.DistanceTo(to), (to - direct).Length > 0.1 ? (to - direct).Angle : Unit.Facing);

        (int, int)? best = null;
        var bestCost = _range + 1e-6;
        for (var x = (int)Math.Floor(to.X) - 1; x <= to.X + 2; x++)
            for (var y = (int)Math.Floor(to.Y) - 1; y <= to.Y + 2; y++)
            {
                var p = new Vec2(x, y);
                if (_field.TryGetValue((x, y), out var n) && n.Cost + p.DistanceTo(to) < bestCost && p.DistanceTo(to) <= Reach && CanCross(p, to))
                    (best, bestCost) = ((x, y), n.Cost + p.DistanceTo(to));
            }
        if (best is null) return null;
        var path = new List<Vec2> { to };
        var start = 0;
        for (var k = best; k is { } key; k = _field[key].From)
        {
            path.Add(new Vec2(key.Item1, key.Item2));
            start = _field[key].Start;
        }
        path.Add(_starts[start]);
        path.Reverse();
        var last = path[^1] - path[^2];
        return new(path, bestCost, last.Length > 0.1 ? last.Angle : Unit.Facing);
    }

    /// <summary>Two wheels go twice as fast along a road.</summary>
    private bool Rides => _run && (Unit.OnBicycles || Unit.OnMotorcycles);

    /// <summary>The points that riders reach only because they stay on a road.</summary>
    private IEnumerable<Vec2> AlongTheRoad()
    {
        if (!Rides || _starts.Count != 1 || !AllOnRoad(_starts[0], _starts[0])) yield break;
        for (var a = 0; a < 72; a++)
            for (var d = _range + 1; d <= _range * 2; d++)
            {
                var p = _starts[0] + Vec2.FromAngle(a * Math.PI / 36, d);
                if (AllOnRoad(_starts[0], p) && Clear(_starts[0], p)) yield return p;
            }
    }

    /// <summary>Whether the unit can go straight from a to b.</summary>
    private bool Clear(Vec2 a, Vec2 b)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(a.DistanceTo(b)));
        for (var i = 0; i < steps; i++)
            if (!CanCross(a + (b - a) * ((double)i / steps), a + (b - a) * ((i + 1.0) / steps))) return false;
        return true;
    }

    // ---- Vehicles: one straight leg with pivots before and after it

    /// <summary>How often a vehicle may turn during its move.</summary>
    private int Pivots => Math.Max(0, (_run && !Unit.Has(Rules.TurnOnTheSpot) ? 1 : 2) - Unit.SteeringHits);

    /// <summary>Points all round a vehicle that it can reach.</summary>
    private List<Vec2> VehicleDestinations()
    {
        var list = new List<Vec2>();
        for (var a = 0; a < 24; a++)
            for (var d = 1.5; d <= _range * 2; d += 1.5)
            {
                var p = Unit.Position + Vec2.FromAngle(Unit.Facing + a * Math.PI / 12, d);
                if (Plan(p) is not null) list.Add(p);
            }
        return list;
    }

    /// <summary>A vehicle's move to a point, forwards or in reverse, if it has enough pivots and range for it.</summary>
    private MovePlan? Leg(Vec2 to, double? facing)
    {
        var leg = to - Unit.Position;
        if (leg.Length < 0.3)
        {
            var want = facing ?? Unit.Facing;
            var turned = Turn(Unit.Facing, want, Pivots);
            return Unit.Immobilised ? null : new([Unit.Position, Unit.Position], 0, turned);
        }
        // A vehicle that Runs has to cover at least the distance of an Advance
        if (_run && leg.Length < _range / 2 - 1e-6) return null;
        var turn = Geo.AngleBetween(Unit.Facing, leg.Angle);
        var onRoad = Unit.Drive != Drive.Tracked && AllOnRoad(Unit.Position, to);
        var range = onRoad ? _range * 2 : _range;

        // Straight back in reverse
        if (turn > Math.PI * 0.95 && !_run && leg.Length <= (Unit.Has(Rules.Recce) ? range : range / 2) && WideClear(Unit.Position, to))
            return new([Unit.Position, to], leg.Length, Turn(Unit.Facing, facing ?? Unit.Facing, Pivots));

        var needed = turn < 0.06 ? 0 : turn <= Math.PI / 2 + 1e-6 ? 1 : 2;
        if (needed > Pivots || leg.Length > range + 1e-6 || !WideClear(Unit.Position, to)) return null;
        return new([Unit.Position, to], leg.Length, Turn(leg.Angle, facing ?? leg.Angle, Pivots - needed));
    }

    /// <summary>Turns from one heading towards another with a number of pivots of up to 90 degrees.</summary>
    private static double Turn(double from, double want, int pivots)
    {
        var d = Math.IEEERemainder(want - from, 2 * Math.PI);
        return from + Math.Clamp(d, -pivots * Math.PI / 2, pivots * Math.PI / 2);
    }

    /// <summary>Whether a line stays on a road.</summary>
    private bool AllOnRoad(Vec2 a, Vec2 b)
    {
        var roads = _near.Where(t => t.Ground == Ground.Road).ToList();
        if (roads.Count == 0) return false;
        for (var i = 0; i <= 8; i++)
            if (!roads.Any(r => r.Contains(a + (b - a) * (i / 8.0)))) return false;
        return true;
    }

    /// <summary>Whether there is room for the vehicle's width along a line.</summary>
    private bool WideClear(Vec2 a, Vec2 b)
    {
        var side = Vec2.FromAngle((b - a).Angle + Math.PI / 2, Unit.HullWidth * 0.4);
        return Clear(a, b) && Clear(a + side, b + side) && Clear(a - side, b - side);
    }

    // ---- Shared

    /// <summary>The move to a point, or null when the unit cannot get there.</summary>
    public MovePlan? Plan(Vec2 to, double? facing = null)
    {
        if (_range <= 0) return null;
        if (!_entering && Unit.IsVehicle) return Leg(to, facing) is { } leg && (leg.Length == 0 || _game.CanStand(Unit, to, leg.Facing)) ? leg : null;
        if (!_game.CanStand(Unit, to)) return null;
        return Route(to) is { } r ? r with { Facing = facing ?? r.Facing } : null;
    }

    /// <summary>Whether the unit can leave the table over the enemy's edge with this move.</summary>
    public bool CanExit { get; private set; }

    /// <summary>Transports with room, that have not moved this turn.</summary>
    private void FindTransports() => Transports = _game.UnitsOf(Unit.Side).Where(t => t.OnTable && t.Order is not (Order.Advance or Order.Run) && !t.MovedThisTurn && t.RoomFor(Unit) &&
        (Unit.Type == UnitType.Artillery && _range <= 0 ? Unit.DistanceTo(t) <= 2 : ReachShape(t.Hull))).ToList();

    /// <summary>Finds what the unit can enter, board or assault, and whether it can leave the table.</summary>
    private void FindSpecialMoves()
    {
        if (Unit.Type == UnitType.Infantry && !Unit.OnHorses && !Unit.OnMotorcycles)
            Buildings = _game.Field.Terrain.Where(t => t.Ground == Ground.Building && t.Garrison is null && t != Unit.Building && ReachShape(t.Shape)).ToList();
        if (Unit.Transport is null && !_entering && !Unit.IsVehicle) FindTransports();
        var s = _game.Field.Scenario;
        if (s.PointsPerUnitExited > 0 && !_entering && (!s.OneSided || s.Attacker == Unit.Side))
        {
            var edge = _game.Field.EntryPoints(1 - Unit.Side).ToList();
            CanExit = edge.Any(e => Unit.DistanceTo(e) <= 1.5) || Destinations.Any(d => edge.Any(e => e.DistanceTo(d) <= 1.5 + (Unit.IsVehicle ? Unit.HullLength / 2 : 0)));
        }
        if (!_run || !Unit.CanAssault || _entering || Unit.Transport is not null) return;
        var list = new List<AssaultOption>();
        foreach (var e in _game.UnitsOf(1 - Unit.Side).Where(e => e.OnTable && !e.Has(Rules.Spotter)))
        {
            if (Unit.DistanceTo(e) > _range || !_game.Look(Unit, e).Visible) continue;
            // Nobody catches a vehicle at full speed on foot
            if (Unit.IsVehicle ? e.Building is not null : e.IsVehicle && e.Order == Order.Run && e.MovedThisTurn) continue;
            if (ApproachTo(e) is { } option) list.Add(option);
        }
        Assaults = list;
    }

    /// <summary>Whether the unit can get next to a shape.</summary>
    private bool ReachShape(IReadOnlyList<Vec2> shape) =>
        _starts.Any(s => Geo.Distance(shape, s) <= Math.Min(_range, 1 + Unit.Radius)) ||
        _field.Keys.Any(k => Geo.Distance(shape, new Vec2(k.X, k.Y)) <= 1.2);

    /// <summary>
    /// The way into contact. Infantry charge at Run speed over open ground, or at Advance speed when rough ground or an
    /// obstacle is in the way, which gives the defender the advantage.
    /// </summary>
    private AssaultOption? ApproachTo(Unit e)
    {
        foreach (var order in Unit.IsVehicle ? [Order.Run] : new[] { Order.Run, Order.Advance })
        {
            var way = new MoveOptions(_game, Unit, order, e);
            var contact = e.NearestPoint(Unit.Position);
            if (Unit.IsVehicle)
            {
                var back = Unit.Position - contact;
                if (back.Length < 0.1) return null;
                if (way.Leg(contact, null) is { } leg && leg.Length >= way._range / 2) return new(e, leg.Length, false, leg);
                return null;
            }
            // Men reach contact when any of them does, so the unit's own depth and the enemy's count towards the distance.
            var reach = Unit.Radius + 0.5;
            var from = way._starts.OrderBy(s => s.DistanceTo(contact)).First();
            var stop = from.DistanceTo(contact) <= reach ? from : contact + (from - contact) * (reach / from.DistanceTo(contact));
            var gap = Unit.DistanceTo(e);
            if (gap <= way._range && way.Clear(from, contact))
                return new(e, gap, order == Order.Advance, new([from, stop], gap, (contact - from).Angle));
            var near = way._field.Where(n => new Vec2(n.Key.X, n.Key.Y).DistanceTo(contact) <= reach)
                .OrderBy(n => n.Value.Cost + new Vec2(n.Key.X, n.Key.Y).DistanceTo(contact)).Select(n => (Vec2?)new Vec2(n.Key.X, n.Key.Y)).FirstOrDefault();
            if (near is { } end && way.Route(end) is { } route)
                return new(e, route.Length, order == Order.Advance, route);
        }
        return null;
    }
}
