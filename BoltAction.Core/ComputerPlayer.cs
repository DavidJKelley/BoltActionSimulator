namespace BoltAction.Core;

/// <summary>How well the computer plays.</summary>
public enum Skill { Easy, Normal, Hard }

/// <summary>What the computer opponent holds important. The numbers of the hard one were found by letting it play against itself.</summary>
public sealed record Judgement
{
    /// <summary>How many units it thinks through before it gives an order, and how many places for each to go.</summary>
    public int Units { get; init; } = 3;
    /// <summary>How many places it looks at closely for each unit that moves.</summary>
    public int Places { get; init; } = 12;
    /// <summary>What a unit is worth besides its points, in a game where units are counted.</summary>
    public double PerUnit { get; init; }
    /// <summary>How much of the way a unit is to fleeing makes pins count more.</summary>
    public double Breaking { get; init; }
    /// <summary>The share of a unit's worth that one pin costs it.</summary>
    public double Pin { get; init; } = 0.06;
    /// <summary>What next turn's shooting counts beside this turn's.</summary>
    public double Later { get; init; } = 0.45;
    /// <summary>Added to what it is worth to take a pin off a unit.</summary>
    public double Rally { get; init; }
    /// <summary>What enemy fire counts, from units that have yet to act and from the others, and the charge of men close by.</summary>
    public double Fear { get; init; } = 0.4;
    /// <summary>What fire counts from enemies that have acted already.</summary>
    public double FearLater { get; init; } = 0.2;
    /// <summary>What the charge of enemy infantry close by counts.</summary>
    public double FearCharge { get; init; }
    /// <summary>How much the urgency of a unit counts beside the value of what it would do.</summary>
    public double Hurry { get; init; } = 0.5;
    /// <summary>What it is worth to spoil the turn of a unit that has yet to act.</summary>
    public double First { get; init; } = 0.15;
    /// <summary>What the goal of the game counts, at first and in the last turns.</summary>
    public double Goal { get; init; } = 1;
    /// <summary>What the goal of the game counts in the last two turns.</summary>
    public double GoalLate { get; init; } = 1;
    /// <summary>What an Ambush order is worth for each enemy unit that has yet to act.</summary>
    public double Ambush { get; init; } = 1.2;
    /// <summary>How much it likes the chance to win an assault.</summary>
    public double Charge { get; init; } = 1;
    /// <summary>How much it dislikes the chance to lose one.</summary>
    public double ChargeRisk { get; init; } = 1;
    /// <summary>The share of its worth a unit has to be about to lose before it throws itself down.</summary>
    public double Duck { get; init; } = 0.22;
    /// <summary>How far chance spoils its judgement.</summary>
    public double Blunder { get; init; }
    /// <summary>What a victory point is worth, in army points. With 0 it only has a rough idea of what the game is about.</summary>
    public double Win { get; init; }
    /// <summary>What a turn costs that a unit still needs to reach something, as the share that is left of its value.</summary>
    public double Wait { get; init; } = 0.75;
    /// <summary>What units that score, or that hold what scores, are worth on top, in victory points.</summary>
    public double Stake { get; init; } = 1;
    /// <summary>How little it hurries where only the end of the game counts: 1 for not at all.</summary>
    public double Patience { get; init; } = 0.7;

    /// <summary>The judgement that goes with a level of skill.</summary>
    public static Judgement Of(Skill s) => s switch { Skill.Easy => new() { Units = 1, Places = 4, Blunder = 3 }, Skill.Normal => new(), _ => Best };
    /// <summary>The strongest one: it weighs everything in victory points.</summary>
    public static readonly Judgement Best = new() { Win = 120, Patience = 0.8 };
}

/// <summary>
/// The computer opponent. For each unit it compares orders by what they are expected to gain: damage done now and next turn,
/// ground towards the scenario's goal, and danger from the enemy. All values are in army points.
/// It sees the whole table, as a person does, and uses the same forecasts that are shown to the player. It never looks at dice to come.
/// </summary>
public sealed partial class ComputerPlayer(int seed, Judgement how) : IPlayer
{
    /// <summary>A computer player of a certain skill. With the same seed it makes the same choices.</summary>
    public ComputerPlayer(int seed = 0, Skill skill = Skill.Hard) : this(seed, Judgement.Of(skill)) { }

    private readonly Random _random = new(seed);
    private readonly Dictionary<Unit, MoveChoice?> _plans = [];
    /// <summary>The game it is thinking about.</summary>
    private Game? _at;

    /// <summary>An order with what it seems to be worth, and the move that goes with it.</summary>
    private sealed record Plan(Order Order, double Value, MoveChoice? Move = null);

    // ======================================================================== Setup

    /// <summary>Holds back as few units as it may, and those that move fast before guns and weapon teams.</summary>
    public Task<IReadOnlyCollection<Unit>> ChooseReserves(Game game, int side, int min, int max)
    {
        // Mobile units arrive best from reserve; guns belong on the table.
        IReadOnlyCollection<Unit> list = game.UnitsOf(side).Where(u => u.Transport is null && u.SpotterFor is null && u != game.Hunted())
            .OrderBy(u => u.HasFixedWeapon || u.Type == UnitType.Artillery ? 2 : u.IsVehicle ? 0 : u.IsCommander ? 1.5 : 1).ThenBy(u => u.Points).Take(min).ToList();
        return Task.FromResult(list);
    }

    /// <summary>Looks over the whole deployment zone for a place with a good view, cover, and friends nearby but not too close.</summary>
    public Task<Placement> Deploy(Game game, Unit u)
    {
        var field = game.Field;
        var enemyCentre = Average(field.Zones[1 - u.Side].Select(Geo.Centroid));
        var friends = game.UnitsOf(u.Side).Where(f => f != u && f.OnTable).ToList();
        var watch = WatchPoints(game, u.Side).ToList();

        double Value(Vec2 p, bool inside)
        {
            double facing = (enemyCentre - p).Angle, v = _random.NextDouble() * 6;
            var seen = watch.Count(w => (!u.HasFixedWeapon || Geo.AngleBetween(facing, (w - p).Angle) <= Math.PI / 4) && Open(field, p, w));
            v += seen * (u.HasFixedWeapon || u.IsVehicle ? 40.0 : 16.0) / Math.Max(1, watch.Count);
            if (inside) v += u.HasFixedWeapon ? 25 : 8;
            else if (field.Terrain.Any(t => t.Cover != Cover.None && t.Sight != Sight.Blocks && (t.Contains(p) || Geo.Distance(t.Shape, p) < 2.5))) v += u.IsVehicle ? 6 : 14;
            if (friends.Count > 0) v -= Math.Max(0, 7 - friends.Min(f => f.DistanceTo(p))) * 2.5;
            if (u.IsCommander && friends.Count > 0) v += friends.Count(f => f.DistanceTo(p) < 6) * 6;
            return v + Goal(game, u, p) * 0.5;
        }

        Placement? best = null;
        var bestValue = double.MinValue;
        void Try(Placement p)
        {
            if (!game.CanDeploy(u, p)) return;
            var v = Value(p.Building is null ? p.Position : Geo.Centroid(p.Building.Shape), p.Building is not null);
            if (v > bestValue) (best, bestValue) = (p, v);
        }

        foreach (var step in new[] { 3.0, 1.0, 0.5 })
        {
            for (var x = step; x < field.Width; x += step)
                for (var y = step; y < field.Height; y += step)
                {
                    var p = new Vec2(x, y);
                    Try(new(p, (enemyCentre - p).Angle));
                    if (step < 3 && u.IsVehicle) Try(new(p, 0));
                }
            if (step == 3 && !u.IsVehicle)
                foreach (var b in field.Terrain.Where(t => t.Ground == Ground.Building))
                    Try(new(Geo.Centroid(b.Shape), (enemyCentre - Geo.Centroid(b.Shape)).Angle, b));
            if (best is not null) break;
        }
        return Task.FromResult(best ?? throw new InvalidOperationException($"There is no room to deploy {u.Name}."));
    }

    /// <summary>Answers the smaller questions with simple rules of thumb.</summary>
    public Task<int> Choose(Game game, Unit unit, Question question, IReadOnlyList<string> options)
    {
        double Nearest() => game.UnitsOf(1 - unit.Side).Where(e => e.OnTable).Select(e => e.DistanceTo(unit)).DefaultIfEmpty(99).Min();
        return Task.FromResult(question switch
        {
            Question.Outflank => unit.Has(Rules.BehindEnemyLines) || unit.Has(Rules.Recce) || unit.OnHorses ? 1 + _random.Next(2) : 0,
            Question.Observer => CallValue(game, unit) > 0 ? 1 : 0,
            Question.Dismount => unit.OnMotorcycles && Nearest() <= 20 || unit.OnHorses && unit.Has(Rules.NoMountedAssault) && Nearest() <= 18 ? 1 : 0,
            // An open hatch invites small-arms fire
            Question.Pintle => Nearest() > 24 ? 1 : 0,
            _ => 1
        });
    }

    /// <summary>Calls barrages where the enemy stands closest together.</summary>
    public Task<Vec2> ChoosePoint(Game game, Unit unit, bool smoke) => Task.FromResult(BestMark(game, unit)?.At ?? unit.NearestPoint(game.Field.Centre));

    /// <summary>Where a barrage would hurt most: enemies close together and no friends nearby.</summary>
    private (Vec2 At, double Value)? BestMark(Game game, Unit unit)
    {
        (Vec2, double)? best = null;
        foreach (var p in game.UnitsOf(1 - unit.Side).Where(e => e.OnTable).Select(e => e.Position).Where(p => game.Sees(unit, p)))
        {
            double Caught(int side) => game.UnitsOf(side).Where(u => u.OnTable).Sum(u => Math.Clamp((12 - u.DistanceTo(p)) / 6, 0, 1) * Worth(u));
            var value = (Caught(1 - unit.Side) - 1.5 * Caught(unit.Side)) * 0.3;
            if (value > 0 && (best is null || value > best.Value.Item2)) best = (p, value);
        }
        return best;
    }

    /// <summary>What it is worth for an observer to call for support now.</summary>
    private double CallValue(Game game, Unit u) => u.Calls <= 0 || !u.OnTable || game.Turn >= game.LastTurn ? 0
        : u.Has(Rules.AirObserver) ? game.UnitsOf(1 - u.Side).Where(e => e.OnTable && !e.Has(Rules.Spotter) && game.Look(u, e).Visible).Select(e => Worth(e) * 0.4).DefaultIfEmpty(0).Max()
        : BestMark(game, u)?.Value ?? 0;

    /// <summary>The middle of some points.</summary>
    private static Vec2 Average(IEnumerable<Vec2> points)
    {
        var list = points.ToList();
        return list.Aggregate(new Vec2(0, 0), (a, b) => a + b) * (1.0 / list.Count);
    }

    /// <summary>Places worth covering: the middle of the table, the objectives and the enemy's zone.</summary>
    private static IEnumerable<Vec2> WatchPoints(Game game, int side)
    {
        var f = game.Field;
        for (var x = 6.0; x < f.Width; x += 12)
            for (var y = 6.0; y < f.Height; y += 9)
                if (!f.InZone(side, new(x, y))) yield return new(x, y);
        foreach (var o in f.Objectives) yield return o.Position;
    }

    /// <summary>Whether no terrain comes between two points.</summary>
    private static bool Open(Battlefield f, Vec2 a, Vec2 b) =>
        !f.Terrain.Any(t => t.Sight != Sight.Open && !t.Contains(a) && !t.Contains(b) && t.Touches(a, b));

    // ======================================================================== Orders

    /// <summary>Ranks the units by urgency, thinks the first few through, and gives the best order. The move that belongs to it is kept for ChooseMove.</summary>
    public Task<(Unit Unit, Order Order)?> ChooseOrder(Game game, int side, IReadOnlyList<Unit> units, bool optional)
    {
        _at = game;
        // Units with a good shot, in danger, or able to give extra orders go first; the best few are looked at closely.
        var ranked = units.Select(u => (Unit: u, Rank: Urgency(game, u, units))).OrderByDescending(x => x.Rank).Take(how.Units).ToList();
        (Unit Unit, Plan Plan, double Total)? best = null;
        foreach (var (u, rank) in ranked)
        {
            var plan = Think(game, u);
            var total = plan.Value + rank * how.Hurry;
            if (best is null || total > best.Value.Total) best = (u, plan, total);
        }
        var (unit, chosen, _) = best!.Value;
        _plans[unit] = chosen.Move;
        return Task.FromResult<(Unit, Order)?>((unit, chosen.Order));
    }

    /// <summary>How much a unit gains by acting before the others: a good shot, danger, or orders to pass on.</summary>
    private double Urgency(Game game, Unit u, IReadOnlyList<Unit> units)
    {
        if (u.Place == Place.Reserve) return -20 + 4 * game.Turn;
        if (u.Place == Place.Aboard) return 10;
        var rank = BestShot(game, u, false) + Danger(game, u) * 0.5;
        if (u.IsCommander) rank += 8 * units.Count(f => f != u && f.OnTable && f.DistanceTo(u) <= (u.Has(Rules.CompanyCommander) ? 12 : 6));
        if (u.Passengers is not null) rank += 15;
        return rank;
    }

    /// <summary>Finds a unit's best order and what to do with it.</summary>
    private Plan Think(Game game, Unit u)
    {
        var plans = Plans(game, u);
        if (how.Blunder > 0) return plans.OrderByDescending(p => p.Value + _random.NextDouble() * how.Blunder * 45).First();
        return plans.OrderByDescending(p => p.Value).First();
    }

    /// <summary>What a unit can do, with what it seems to be worth.</summary>
    private List<Plan> Plans(Game game, Unit u)
    {
        var plans = new List<Plan>();
        var legal = game.LegalOrders(u);
        var onTable = u.Place == Place.OnTable;
        var here = onTable ? Standing(game, u) : -30;
        double chance(Order o) => game.OrderChance(u, o);

        foreach (var order in legal)
            switch (order)
            {
                case Order.Fire:
                    var shot = Math.Max(BestShot(game, u, false), CallValue(game, u));
                    if (shot > 0) plans.Add(new(order, here + shot * chance(order)));
                    break;
                case Order.Ambush:
                    // Worth it when there is nothing to fire at now but the enemy still has units to move
                    var moving = game.UnitsOf(1 - u.Side).Count(e => e.Order is null && e.Place != Place.Aboard);
                    if (u.Weapons.Any(w => w.Range >= 18)) plans.Add(new(order, here + Math.Min(moving, 5) * how.Ambush * chance(order)));
                    break;
                case Order.Rally:
                    if (u.Pins > 0) plans.Add(new(order, here + ((u.Pins >= 3 ? 0.11 : 0.05) + how.Rally) * u.Pins * Worth(u) * chance(order)));
                    break;
                case Order.Down:
                    var saved = 0.0;
                    if (onTable)
                    {
                        var before = Danger(game, u);
                        var old = u.Order;
                        u.Order = Order.Down;
                        saved = before - Danger(game, u);
                        u.Order = old;
                    }
                    plans.Add(new(order, here + saved * 0.7 + (u.Place == Place.Aboard ? 28 : 0)));
                    break;
                default:
                    if (BestMove(game, u, order) is { } m) plans.Add(m with { Value = onTable ? here + (m.Value - here) * chance(order) : m.Value });
                    break;
            }
        // An unarmed truck that stays where it is
        if (plans.Count == 0) plans.Add(new(legal.Contains(Order.Rally) ? Order.Rally : legal[0], here));
        return plans;
    }

    /// <summary>What it is worth to be where the unit is now: next turn's shooting, the scenario's goal, and the danger.</summary>
    private double Standing(Game game, Unit u) => how.Later * BestShot(game, u, false) + Goal(game, u, u.Position) - Danger(game, u);

    /// <summary>The best place to go, building to enter or enemy to assault with an order to move; null when there is nothing to do.</summary>
    private Plan? BestMove(Game game, Unit u, Order order)
    {
        var options = new MoveOptions(game, u, order);
        var run = order == Order.Run;
        Plan? best = null;
        void Offer(double value, MoveChoice? move)
        {
            if (best is null || value > best.Value) best = new(order, value, move);
        }

        // Points in the bank
        if (options.CanExit) Offer(how.Win > 0 ? how.Win * game.Field.Scenario.PointsPerUnitExited * (game.LastTurn - game.Turn <= 1 ? 1.2 : 0.8) : 60 + 20 * game.Field.Scenario.PointsPerUnitExited, new(u.Position, Exit: true));
        foreach (var a in options.Assaults) Offer(AssaultValue(game, u, a), new(a.Target.Position, Assault: a.Target));

        var enemies = game.UnitsOf(1 - u.Side).Where(e => e.OnTable).ToList();
        double? Face(Vec2 p) => enemies.Count == 0 ? null
            : (enemies.OrderBy(e => e.DistanceTo(p) - (e.Weapons.Any(w => w.Heavy) ? 6 : 0)).First().Position - p).Angle;

        // A quick look at every spot, then a closer one at the most promising and a few others
        var spots = options.Destinations.Select(p => (P: p, V: Goal(game, u, p) + Shelter(game, u, p) + _random.NextDouble() * 3)).OrderByDescending(x => x.V).ToList();
        var picks = Spread(spots.Select(s => s.P), how.Places, 2).Concat(Spread(spots.Select(s => s.P).OrderBy(_ => _random.Next()), Math.Min(8, how.Places), 4)).Distinct().ToList();
        foreach (var p in picks)
        {
            var facing = Face(p);
            if (options.Plan(p, facing) is not { } plan) continue;
            Offer(At(game, u, p, plan.Facing, null, () => After(game, u, run)), new(p, facing));
        }
        foreach (var b in options.Buildings)
        {
            var c = Geo.Centroid(b.Shape);
            Offer(At(game, u, c, u.Facing, b, () => After(game, u, run: true)) + 4, new(c, Enter: b));
        }
        // Turning on the spot brings a gun to bear
        if (!run && u.OnTable && u.HasFixedWeapon && u.Building is null)
            foreach (var e in enemies)
            {
                var facing = (e.Position - u.Position).Angle;
                Offer(At(game, u, u.Position, facing, null, () => BestShot(game, u, true) + Standing(game, u)), new(u.Position, facing));
            }
        return best;
    }

    /// <summary>The first points of a list that are not too close to each other.</summary>
    private static List<Vec2> Spread(IEnumerable<Vec2> points, int count, double gap)
    {
        var list = new List<Vec2>();
        foreach (var p in points)
        {
            if (list.Count == count) break;
            if (list.All(q => q.DistanceTo(p) >= gap)) list.Add(p);
        }
        return list;
    }

    /// <summary>Evaluates something as if the unit stood elsewhere.</summary>
    private static double At(Game game, Unit u, Vec2 p, double facing, Terrain? building, Func<double> value)
    {
        var old = (u.Position, u.Facing, u.Building, u.Place);
        (u.Position, u.Facing, u.Building, u.Place) = (p, facing, building, Place.OnTable);
        try { return value(); }
        finally { (u.Position, u.Facing, u.Building, u.Place) = old; }
    }

    /// <summary>What it is worth to stand where the unit would end its move, with the shot it has left.</summary>
    private double After(Game game, Unit u, bool run)
    {
        var moved = u.MovedThisTurn;
        var shot = 0.0;
        if (!run)
        {
            u.MovedThisTurn = true;
            shot = BestShot(game, u, true);
        }
        u.MovedThisTurn = false;
        var value = shot + Standing(game, u);
        u.MovedThisTurn = moved;
        // Keep near an officer's voice
        if (!u.IsCommander && !u.IsVehicle && u.Pins > 0 && game.UnitsOf(u.Side).Any(o => o.IsCommander && o.OnTable && o.DistanceTo(u) <= 6)) value += 4;
        return value;
    }

    /// <summary>What an assault is expected to gain: the enemy's worth against the unit's own, and the fire on the way in.</summary>
    private double AssaultValue(Game game, Unit u, MoveOptions.AssaultOption a)
    {
        var e = a.Target;
        var reaction = e.Order is null && a.Distance > game.Settings.ReactionFireMinDistance ? Loss(u, Shot(game, e, u, false)) : 0;
        if (u.IsVehicle && e.IsVehicle) return (e.SoftSkin ? 0.95 : 0.35 + (u.DamageValue - e.DamageValue) * 0.12) * Worth(e) - (e.SoftSkin ? 0 : 0.35 * Worth(u)) - Danger(game, u);
        if (u.IsVehicle)
        {
            var kill = e.Type == UnitType.Artillery ? 0.95 : 1 - Game.ChanceAtMost(game.MoraleValue(e));
            return kill * Worth(e) - reaction + Goal(game, u, e.Position) - Danger(game, u);
        }
        if (e.IsVehicle)
        {
            var chance = !e.Closed ? 0.6 : u.Has(Rules.Kamikaze) ? 0.5 : u.Has(Rules.TankHunters) ? Math.Clamp(u.Strength / 2.0 - (e.DamageValue - 6) * 0.8, 0, 5) * 0.12 : 0.03;
            return chance * Worth(e) - reaction + Goal(game, u, e.Position) - Danger(game, u);
        }
        var (win, lose) = game.ForecastAssault(u, e, a.CrossesObstacle);
        if (how.Win > 0 && e == game.Hunted()) return win * how.Win * 5 - lose * Worth(u);
        // Even the winner of a close fight is worn down
        return how.Charge * win * Worth(e) - how.ChargeRisk * lose * Worth(u) - 0.25 * Worth(u) * Math.Min(1, e.Strength / (double)u.Strength) - reaction + Goal(game, u, e.Position);
    }

    /// <summary>Carries out the move that was planned with the order, or finds another one when that is no longer possible.</summary>
    public Task<MoveChoice?> ChooseMove(Game game, Unit unit, MoveOptions options)
    {
        if (!_plans.Remove(unit, out var plan) || !Valid(plan, options)) plan = BestMove(game, unit, options.Order)?.Move;
        return Task.FromResult(plan);
    }

    /// <summary>Whether a planned move can still be made.</summary>
    private static bool Valid(MoveChoice? m, MoveOptions o) => m is not null && (
        m.Assault is not null ? o.Assaults.Any(a => a.Target == m.Assault)
        : m.Exit ? o.CanExit
        : m.Enter is not null ? o.Buildings.Contains(m.Enter)
        : m.Embark is not null ? o.Transports.Contains(m.Embark)
        : !o.Unit.IsVehicle && o.Unit.OnTable && m.To == o.Unit.Position || o.Plan(m.To, m.Facing) is not null);

    // ======================================================================== Shooting and reactions

    /// <summary>Fires at the target where the shot is worth most.</summary>
    public Task<Unit?> ChooseTarget(Game game, Unit unit, IReadOnlyList<TargetOption> targets)
    {
        var best = targets.OrderByDescending(t => Gain(t.Target, t.Forecast) * (how.Blunder > 0 ? 1 - 0.3 * how.Blunder * _random.NextDouble() : 1)).First();
        return Task.FromResult(best.Forecast.Hits > 0 ? best.Target : null);
    }

    /// <summary>Goes Down when the fire is dangerous and hugging the ground helps against it.</summary>
    public Task<bool> ReactToFire(Game game, Unit unit, Unit shooter)
    {
        if (unit.IsVehicle || unit.OnHorses || unit.OnMotorcycles) return Task.FromResult(true);
        var up = Loss(unit, Shot(game, shooter, unit, false)) / Worth(unit);
        unit.Order = Order.Down;
        var down = Loss(unit, Shot(game, shooter, unit, false)) / Worth(unit);
        unit.Order = null;
        // Going Down costs the unit its turn, so only when the fire is dangerous and it helps
        return Task.FromResult(up > how.Duck && up - down > 0.07);
    }

    /// <summary>Fires from ambush at anything that is worth the shot.</summary>
    public Task<bool> OpportunityFire(Game game, Unit unit, Unit enemy) => Task.FromResult(Gain(enemy, Shot(game, unit, enemy, false)) > 2);

    /// <summary>Stays on Ambush while there is nothing good to fire at, and stays Down with many pins.</summary>
    public Task<bool> KeepOrder(Game game, Unit unit) => Task.FromResult(unit.Order == Order.Ambush
        ? BestShot(game, unit, false) < 4 && !unit.IsCommander
        : unit.Pins >= 4);

    // ======================================================================== Values

    /// <summary>What a unit is worth, in army points: its cost and what it means for the game.</summary>
    private double Worth(Unit u) => Math.Max(20, u.Points) + (u.IsCommander ? 20 : 0) + (u.Counts ? how.PerUnit : 0) + (how.Win > 0 && _at is { } g ? how.Win * how.Stake * StakeOf(g, u) : 0);

    /// <summary>What an attack is expected to cost a unit, in army points.</summary>
    private double Loss(Unit u, Forecast f) =>
        Worth(u) * Math.Min(1.1, f.DestroyChance + 0.6 * (1 - f.DestroyChance) * f.Casualties / Math.Max(1, u.Strength) + how.Pin * Math.Min(f.Pins, 4) * (1 + how.Breaking * u.Pins));

    /// <summary>What a shot is worth: the damage, and the enemy's order it may spoil if that unit has yet to act.</summary>
    private double Gain(Unit target, Forecast f) => Loss(target, f) * (target.Order is null ? 1 + how.First : 1) * (_at is { } g && how.Win > 0 && target == g.Hunted() ? 0.1 : 1);

    /// <summary>What one unit's fire at another would do from where they stand.</summary>
    private Forecast Shot(Game game, Unit u, Unit target, bool advancing)
    {
        _at = game;
        return game.ForecastShot(u, target, advancing);
    }

    /// <summary>The worth of the best shot a unit has.</summary>
    private double BestShot(Game game, Unit u, bool advancing)
    {
        if (!u.Weapons.Any()) return 0;
        var best = 0.0;
        foreach (var e in game.UnitsOf(1 - u.Side))
            if (e.OnTable) best = Math.Max(best, Gain(e, Shot(game, u, e, advancing)));
        return best;
    }

    /// <summary>What the enemy's fire may cost the unit where it stands.</summary>
    private double Danger(Game game, Unit u)
    {
        var sum = 0.0;
        foreach (var e in game.UnitsOf(1 - u.Side))
            if (e.OnTable) sum += Loss(u, Shot(game, e, u, false)) * (e.Order is null or Order.Ambush ? how.Fear : how.FearLater);
        if (how.FearCharge > 0 && !u.IsVehicle)
            foreach (var e in game.UnitsOf(1 - u.Side))
                if (e.OnTable && !e.IsVehicle && e.CanAssault && e.Pins < 4 && e.DistanceTo(u) <= 12) sum += how.FearCharge * game.ForecastAssault(e, u, false).Win * Worth(u);
        return Math.Min(sum, Worth(u) * 0.8);
    }

    /// <summary>A little extra for men in cover.</summary>
    private static double Shelter(Game game, Unit u, Vec2 p) =>
        u.IsVehicle ? 0 : game.Field.Terrain.Any(t => t.Cover != Cover.None && t.Ground == Ground.Rough && t.Contains(p)) ? 8 : 0;

    /// <summary>How well a spot serves the scenario.</summary>
    private double Goal(Game game, Unit u, Vec2 p)
    {
        var field = game.Field;
        var left = Math.Max(0, game.LastTurn - game.Turn);
        var holder = !u.IsVehicle || u.Passengers is not null;
        var reach = u.Radius;
        double To(Vec2 o) => Math.Max(0, p.DistanceTo(o) - Math.Min(reach, 2.5) - 2);
        // Guns and weapon teams fight from where they are rather than walk
        var pull = u.Type == UnitType.Artillery || u.HasFixedWeapon ? 0.25 : u.IsVehicle && !holder ? 0.4 : 1.0;
        var enemies = game.UnitsOf(1 - u.Side).Where(e => e.OnTable).ToList();
        var value = 0.0;
        if (how.Win > 0) { value = Aims(game, u, p, pull, left, enemies); goto Company; }

        static bool Ground(Objective o) => o.Kind is ObjectiveKind.Position or ObjectiveKind.Strategic;
        switch (field.Scenario.Victory)
        {
            case VictoryCondition.KeyPositions or VictoryCondition.PointDefence or VictoryCondition.GrandTactical when field.Objectives.Any(Ground):
                var best = double.MinValue;
                foreach (var o in field.Objectives.Where(Ground))
                {
                    var d = To(o.Position);
                    var crowd = game.UnitsOf(u.Side).Count(f => f != u && f.OnTable && !f.IsVehicle && f.DistanceTo(o.Position) < Math.Min(9, d));
                    var v = o.HeldBy == u.Side
                        ? (enemies.Any(e => e.DistanceTo(o.Position) < 15) ? 14 : 5) - d * 0.6 - crowd * 12
                        : (d <= 0 && holder && !enemies.Any(e => e.DistanceTo(o.Position) <= 3) ? 60 : 12) - d * 1.6 - crowd * 14;
                    best = Math.Max(best, v);
                }
                value = best * pull;
                break;
            case VictoryCondition.HoldUntilRelieved:
                value = (To(field.Objectives[0].Position) <= 0 ? 15 + 60.0 / (1 + left) : 0) - To(field.Objectives[0].Position) * (left <= 2 ? 2 : 1.1);
                value *= pull;
                break;
            case VictoryCondition.Manhunt when u.Side == field.Scenario.Attacker && game.Hunted() is { Destroyed: false } officer:
                value = -Math.Max(0, officer.Position.DistanceTo(p) - 6) * 1.2 * pull;
                break;
            case VictoryCondition.Breakthrough or VictoryCondition.LandGrab:
            case VictoryCondition.Envelopment when u.Side == field.Scenario.Attacker:
                var zone = field.Zones[1 - u.Side].Min(z => Geo.Contains(z, p) ? 0 : Geo.Distance(z, p));
                value = (zone <= 0 ? 10 + 50.0 / (1 + left) : 0) - zone * (left <= 2 ? 1.8 : 0.8);
                value *= u.IsVehicle ? 1 : pull;
                break;
            case VictoryCondition.TopSecret:
                var secret = field.Objectives[0];
                if (secret.Carrier == u) value = 60 - 4 * field.EntryPoints(u.Side).Min(e => e.DistanceTo(p));
                else if (secret.Carrier?.Side == u.Side) value = -Math.Max(0, p.DistanceTo(secret.Position) - 8) * 0.5;
                else value = (p.DistanceTo(secret.Position) <= 1.5 + Math.Max(0, reach - 0.5) && u.Type == UnitType.Infantry ? 50 : 0) - p.DistanceTo(secret.Position) * 1.4 * pull;
                break;
            case VictoryCondition.Demolition:
                foreach (var o in field.Objectives.Where(o => !o.Destroyed && o.Owner is not null))
                {
                    var d = To(o.Position);
                    // Half the force attacks; weapon teams and guns guard the base
                    if (o.Owner != u.Side) value += ((d <= 0 && !u.IsVehicle ? 70 : 0) - d * 1.3) * pull;
                    else if (pull < 0.5 || enemies.Any(e => e.DistanceTo(o.Position) < 14)) value -= d * 0.4;
                }
                break;
            default:
                if (enemies.Count > 0)
                {
                    // Get into effective range of something, no closer
                    var range = u.Weapons.Select(w => Math.Min(w.Range, 24)).DefaultIfEmpty(24).Max() * 0.75;
                    value = -Math.Max(0, enemies.Min(e => e.DistanceTo(p)) - range) * 0.9 * pull;
                }
                else value = -p.DistanceTo(field.Centre) * 0.5 * pull;
                break;
        }

        value *= game.LastTurn - game.Turn <= 1 ? how.GoalLate : how.Goal;
    Company:
        if (u.IsCommander)
            value += 3 * Math.Min(4, game.UnitsOf(u.Side).Count(f => f != u && f.OnTable && f.DistanceTo(p) <= (u.Has(Rules.CompanyCommander) ? 12 : 6)));
        // Crowded units are easy prey for HE
        else value -= 3 * game.UnitsOf(u.Side).Count(f => f != u && f.OnTable && !f.IsCommander && f.DistanceTo(p) < 3);
        // An empty transport too close to the enemy is lost
        if (u.IsTransport && u.Passengers is null && enemies.Count > 0)
        {
            var friend = game.UnitsOf(u.Side).Where(f => f != u && f.OnTable).Select(f => f.DistanceTo(p)).DefaultIfEmpty(99).Min();
            if (enemies.Min(e => e.DistanceTo(p)) <= friend) value -= Worth(u) * (u.SoftSkin ? 0.9 : 0.4);
        }
        return value;
    }
}
