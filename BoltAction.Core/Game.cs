namespace BoltAction.Core;

/// <summary>
/// One game: the table, both forces, and the turn sequence. It asks the two players for decisions and applies the rules.
/// Split over several files: Sight, Shooting, Assault and Scoring.
/// </summary>
public sealed partial class Game
{
    private readonly IPlayer[] _players;
    private readonly Func<GameEvent, Task>? _onEvent;

    /// <summary>The table and its scenario.</summary>
    public Battlefield Field { get; }
    /// <summary>The army at the bottom of the table, side 0, and the one at the top, side 1.</summary>
    public Army[] Armies { get; }
    /// <summary>The rule values this game is played with.</summary>
    public RuleSettings Settings { get; }
    /// <summary>Where every roll comes from.</summary>
    public Dice Dice { get; }
    /// <summary>The units of both sides, those that are lost too.</summary>
    public List<Unit> Units { get; } = [];
    /// <summary>The turn being played, from 1.</summary>
    public int Turn { get; private set; }
    /// <summary>The last turn; one more is played when the extra-turn roll succeeds.</summary>
    public int LastTurn { get; private set; }
    /// <summary>The game has ended.</summary>
    public bool Over { get; private set; }
    /// <summary>The winning side, or null for a draw. Valid once the game is over.</summary>
    public int? Winner { get; private set; }
    /// <summary>Everything that happened so far.</summary>
    public List<GameEvent> Log { get; } = [];

    /// <summary>Sets up a game. An army and a battlefield can be used for one game only, because the game changes them.</summary>
    public Game(Battlefield field, Army player, Army computer, IPlayer playerSide, IPlayer computerSide,
        RuleSettings settings, Dice dice, Func<GameEvent, Task>? onEvent = null)
    {
        (Field, Armies, Settings, Dice, _onEvent) = (field, [player, computer], settings, dice, onEvent);
        _players = [playerSide, computerSide];
        LastTurn = field.Scenario.Turns;
        for (var side = 0; side < 2; side++)
            foreach (var u in Armies[side].Units)
            {
                u.Side = side;
                u.StartingStrength = u.Strength;
                _ = u.Kind;
                Units.Add(u);
                Records.Add(u, new UnitRecord());
            }
    }

    /// <summary>Puts a game that was read from a file where it ended. It can be looked at, but not played on.</summary>
    internal void Restore(int turn, int lastTurn, bool over, int? winner) => (Turn, LastTurn, Over, Winner) = (turn, lastTurn, over, winner);

    /// <summary>A side's units; without those that are destroyed unless all are asked for.</summary>
    public IEnumerable<Unit> UnitsOf(int side, bool all = false) => Units.Where(u => u.Side == side && (all || !u.Destroyed));
    /// <summary>The name of a side's army.</summary>
    public string SideName(int side) => Armies[side].Name;

    /// <summary>Logs an event, and waits until whoever watches has shown it.</summary>
    private async Task Say(EventKind kind, string text, Unit? actor = null, Unit? target = null)
    {
        var e = new GameEvent(kind, text, actor, target);
        Log.Add(e);
        if (_onEvent is not null) await _onEvent(e);
    }

    // ======================================================================== Setup and turns

    /// <summary>Plays the whole game.</summary>
    public async Task PlayAsync()
    {
        await Setup();
        while (true)
        {
            Turn++;
            await Say(EventKind.Turn, $"Turn {Turn}");
            await StartOfTurn();
            await OrdersPhase();
            await TurnEnd();
            RecordTurn();
            if (await IsFinished()) break;
        }
        await EndOfGame();
        // What was still in reserve is lost, and counts with the last turn
        ValueLeft.RemoveAt(ValueLeft.Count - 1);
        RecordTurn();
        Over = true;
        Winner = DecideWinner();
        await Say(EventKind.Score, (Winner is { } w ? $"{SideName(w)} wins. " : "The game is a draw. ") + Result);
    }

    /// <summary>Whether an army's special rule applies to this unit.</summary>
    internal bool ArmyRule(Unit u, string rule) => !u.Has(Rules.NoNationalRules) && Armies[u.Side].Has(rule);
    /// <summary>Whether a unit with a certain rule is on the table within range.</summary>
    private bool Near(Unit u, string rule, double range, bool friends = true) => UnitsOf(friends ? u.Side : 1 - u.Side).Any(o =>
        o != u && o.Has(rule) && (o.Transport ?? o).OnTable && (o.Transport ?? o).DistanceTo(u.Transport ?? u) <= range);
    /// <summary>Whether a unit has the shirkers' rule and nobody is there to drive it on.</summary>
    internal bool IsShirker(Unit u) => u.Has(Rules.Shirkers) && !Near(u, Rules.ChainedDogs, 6);

    /// <summary>Whether a unit fights on whatever happens: a fanatic with two men or more.</summary>
    internal bool IsFanatic(Unit u) => !u.IsVehicle && (u.Strength >= 2 || u.Has(Rules.NeverYields) && u.Strength > 0) &&
        (u.Has(Rules.Fanatics) || ArmyRule(u, Rules.DeathBeforeDishonour) || ArmyRule(u, Rules.Dogged) && u.Strength <= 3 && u.Has(Rules.Stubborn));

    /// <summary>Whether a unit ignores its pins in a morale check.</summary>
    private bool IsStubborn(Unit u) => u.Has(Rules.Stubborn) || IsFanatic(u) || !u.IsVehicle && (ArmyRule(u, Rules.FreeFrench) || ArmyRule(u, Rules.Dogged) && u.Strength <= 3);
    /// <summary>What a unit's pins count for its morale. They weigh double on shirkers.</summary>
    internal int PinWeight(Unit u) => u.Pins * (IsShirker(u) ? 2 : 1);

    /// <summary>Puts pins on a unit and whoever rides in it.</summary>
    /// <param name="attack">From an enemy's attack, which strains unreliable machines further.</param>
    /// <param name="rolled">The number was rolled for, so steadfast troops take one fewer.</param>
    private void AddPins(Unit u, int pins, bool attack = false, bool rolled = false)
    {
        if (pins <= 0 || u.Destroyed) return;
        if (rolled && pins > 1 && !u.IsVehicle && ArmyRule(u, Rules.Steadfast)) pins--;
        if (attack && (u.Has(Rules.Unreliable) || u.Has(Rules.JustACart))) pins++;
        u.Pins += pins;
        foreach (var r in u.Riders) AddPins(r, pins);
    }

    /// <summary>Everything before the first turn: objectives, units in transports, reserves and deployment.</summary>
    private async Task Setup()
    {
        PlaceRandomObjectives();
        var s = Field.Scenario;
        foreach (var u in Units)
        {
            u.Mounted = u.Has(Rules.Bicycles) || u.Has(Rules.Cavalry) || u.Has(Rules.Motorcycles);
            u.Calls = !u.IsObserver ? 0 : u.Has(Rules.AirObserver) && ArmyRule(u, Rules.AirSuperiority) || u.Has(Rules.ArtilleryObserver) && ArmyRule(u, Rules.LeFeuTue) ? 2 : 1;
            if (u.Type == UnitType.Infantry && u.Quality == Quality.Inexperienced && (ArmyRule(u, Rules.MixedQualityArmy) || ArmyRule(u, Rules.SharedKnowledge))) u.SpecialRules.Add(Rules.Green);
            if (u.Has(Rules.Vengeance) && Armies[1 - u.Side].Units.Any(e => e.Name.Contains("Waffen-SS", StringComparison.OrdinalIgnoreCase) || e.Has(Rules.Fanatics) && e.Has(Rules.MixedQuality))) u.SpecialRules.Add(Rules.Fanatics);
        }
        foreach (var u in Units.Where(u => u.StartsIn is not null))
        {
            var t = Units.First(x => x.Side == u.Side && x.Id.Equals(u.StartsIn, StringComparison.OrdinalIgnoreCase));
            t.Riders.Add(u);
            (u.Transport, u.Place) = (t, Place.Aboard);
        }

        var first = Dice.Pick(2);
        foreach (var side in new[] { first, 1 - first })
        {
            // Units riding in a transport arrive with it, and a spotter with his gun.
            var own = UnitsOf(side).Where(u => u.Transport is null && u.SpotterFor is null).ToList();
            var (min, max) = s.ReserveLimits(side, own.Count);
            var reserves = max == 0 ? [] : await _players[side].ChooseReserves(this, side, min, max);
            // An officer who is hunted has to be there
            var chosen = own.Where(u => reserves.Contains(u) && u != Hunted()).Take(max).ToHashSet();
            foreach (var u in own.OrderBy(u => u.Points)) if (chosen.Count < min && u != Hunted()) chosen.Add(u);
            foreach (var u in own) u.Place = chosen.Contains(u) ? Place.Reserve : s.ArrivesInFirstWave(side) && !MayInfiltrate(u) ? Place.FirstWave : Place.OffTable;
            foreach (var u in UnitsOf(side).Where(u => u.SpotterFor is not null)) u.Place = u.SpotterFor!.Place is Place.Reserve or Place.Aboard && !s.ArrivesInFirstWave(side) ? Place.Reserve : Place.OffTable;
            if (chosen.Count > 0) await Say(EventKind.Info, $"{SideName(side)} holds {chosen.Count} unit(s) in reserve.");
            if (s.AllowsOutflanking && !Armies[1 - side].Has(Rules.RovingPatrols))
                foreach (var u in own.Where(u => u.Place == Place.Reserve))
                    u.Flank = await _players[side].Choose(this, u, Question.Outflank, ["Own table edge", "Outflank on the left", "Outflank on the right"]) switch { 1 => -1, 2 => 1, _ => 0 };
        }

        // Dice decide who places next; infiltrators go last.
        foreach (var infiltrators in new[] { false, true })
            while (Units.Where(u => u.Place == Place.OffTable && MayInfiltrate(u) == infiltrators).ToList() is { Count: > 0 } waiting)
            {
                var unit = waiting[Dice.Pick(waiting.Count)];
                var own = waiting.Where(u => u.Side == unit.Side).ToList();
                unit = own[0];
                var p = await _players[unit.Side].Deploy(this, unit);
                if (!CanDeploy(unit, p)) throw new InvalidOperationException($"{unit.Name} cannot deploy at {p.Position}.");
                Put(unit, p.Position, p.Facing, p.Building, spot => MaySetUp(unit, spot));
                await Say(EventKind.Move, $"{unit.Name} deploys.", unit);
            }
        await StartOfGame();
    }

    /// <summary>What happens once everybody is set up: bombardments, ambushes in waiting and the scouts' free move.</summary>
    private async Task StartOfGame()
    {
        await Bombard();
        foreach (var u in Units.Where(u => u.OnTable && !u.IsVehicle && u.Weapons.Any(w => !w.Mortar)).ToList())
        {
            if (!u.Has(Rules.StartsInAmbush) && !ArmyRule(u, Rules.AmbushDrills) && !ArmyRule(u, Rules.BattlefieldKnowledge) &&
                !(ArmyRule(u, Rules.DefensiveStrategy) && u.Quality != Quality.Inexperienced)) continue;
            u.Order = Order.Ambush;
            if (await _players[u.Side].KeepOrder(this, u)) await Say(EventKind.Order, $"{u.Name} starts the game on Ambush.", u);
            else u.Order = null;
        }
        foreach (var u in Units.Where(u => u.Type == UnitType.Infantry && ArmyRule(u, Rules.BattlefieldKnowledge) && !u.Has(Rules.Fieldcraft)))
        {
            u.SpecialRules.Add(Rules.Fieldcraft);
            _guided.Add(u);
        }
        foreach (var u in Units.Where(u => u.OnTable && u.Has(Rules.EarlyRun)).ToList())
        {
            var order = u.Order;
            await Move(u, Order.Run);
            u.MovedThisTurn = false;
            u.Order = order;
        }
    }

    /// <summary>Units with Fieldcraft for the first turn only.</summary>
    private readonly HashSet<Unit> _guided = [];
    /// <summary>Whether a unit may set up outside its zone.</summary>
    private bool MayInfiltrate(Unit u) => u.Has(Rules.Infiltrator) && u.Transport is null && !Armies[1 - u.Side].Has(Rules.RovingPatrols);

    /// <summary>Whether a point is in the unit's deployment zone or, for infiltrators, far enough from the enemy.</summary>
    private bool MaySetUp(Unit u, Vec2 at)
    {
        if (at.X < 0 || at.Y < 0 || at.X > Field.Width || at.Y > Field.Height) return false;
        // Nobody starts next to the briefcase or the enemy's base
        if (Field.Scenario.Victory == VictoryCondition.TopSecret && Field.Objectives.Any(o => o.Position.DistanceTo(at) <= 12) ||
            Field.Scenario.Victory == VictoryCondition.Demolition && Field.Objectives.Any(o => o.Owner == 1 - u.Side && o.Position.DistanceTo(at) <= 18)) return false;
        if (Field.InZone(u.Side, at)) return true;
        return MayInfiltrate(u) && UnitsOf(1 - u.Side).Where(e => e.OnTable).All(e => e.DistanceTo(at) > Settings.InfiltratorDistance);
    }

    /// <summary>Whether a unit may be set up there.</summary>
    public bool CanDeploy(Unit u, Placement p)
    {
        bool Allowed(Vec2 at) => MaySetUp(u, at);
        if (p.Building is { } b)
            return u.Type != UnitType.Vehicle && !u.OnHorses && !u.OnMotorcycles && b.Ground == Ground.Building && b.Garrison is null && Allowed(Geo.Centroid(b.Shape));
        if (!CanStand(u, p.Position, p.Facing, deploying: true)) return false;
        return u.IsVehicle ? Geo.Rectangle(p.Position, u.HullLength, u.HullWidth, p.Facing).All(Allowed) : Allowed(p.Position);
    }

    /// <summary>Places a unit on the table or in a building and forms it up, with whoever rides in it.</summary>
    internal void Put(Unit u, Vec2 at, double facing, Terrain? building = null, Func<Vec2, bool>? allowed = null)
    {
        if (u.Building is not null) u.Building.Garrison = null;
        u.Building = building;
        u.Place = Place.OnTable;
        u.Facing = facing;
        if (building is not null)
        {
            building.Garrison = u;
            u.FormUp(Geo.Centroid(building.Shape));
        }
        else u.FormUp(at, spot => SpotFree(u, spot) && allowed?.Invoke(spot) != false);
        foreach (var rider in u.Riders) rider.Position = u.Position;
    }

    /// <summary>Whether one man can stand at a point.</summary>
    private bool SpotFree(Unit u, Vec2 p)
    {
        if (p.X < 0.5 || p.Y < 0.5 || p.X > Field.Width - 0.5 || p.Y > Field.Height - 0.5) return false;
        if (Field.Terrain.Any(t => t.Ground is Ground.Building or Ground.Impassable && t.Contains(p))) return false;
        return Units.All(o => o == u || !o.OnTable || o.Building is not null || o.DistanceTo(p) >= (o.IsVehicle ? 0.6 : 1.0));
    }

    /// <summary>Whether a unit may end its move, or be set up, at a point.</summary>
    public bool CanStand(Unit u, Vec2 p, double? facing = null, bool deploying = false)
    {
        var outline = u.IsVehicle ? Geo.Rectangle(p, u.HullLength, u.HullWidth, facing ?? u.Facing) : null;
        IEnumerable<Vec2> spots = outline is null ? [p] : [p, .. outline];
        foreach (var s in spots)
        {
            if (s.X < 0 || s.Y < 0 || s.X > Field.Width || s.Y > Field.Height) return false;
            foreach (var t in Field.Terrain)
            {
                if (!t.Contains(s)) continue;
                // Guns can be set up in rough ground, dug in, although they cannot move into it.
                var ok = MoveOptions.Allows(t, u, false) || t.Ground == Ground.Rough && deploying && u.Type == UnitType.Artillery;
                if (!ok || u.IsVehicle && t.Ground == Ground.Obstacle && t.AntiTank) return false;
            }
        }
        foreach (var o in Units)
        {
            if (o == u || !o.OnTable || o.Building is not null) continue;
            var enemy = o.Side != u.Side;
            if (outline is not null)
            {
                var gap = o.IsVehicle
                    ? Math.Min(o.Hull.Append(o.Position).Min(c => Geo.Distance(outline, c)), outline.Append(p).Min(c => Geo.Distance(o.Hull, c)))
                    : Enumerable.Range(0, o.Figures.Count).Min(i => Geo.Distance(outline, o.FigureAt(i))) - 0.5;
                if (gap < (enemy ? 1 : 0.05)) return false;
            }
            else if (o.DistanceTo(p) < (o.IsVehicle ? 0.5 : 1.0) + (enemy ? 1 : 0)) return false;
        }
        return true;
    }

    /// <summary>Draws order dice one by one until nobody has one left or the game is decided.</summary>
    private async Task OrdersPhase()
    {
        foreach (var u in Units) { u.MovedThisTurn = u.ArrivedThisTurn = u.Boarded = false; u.Directed = null; }
        var drawn = new bool[2];
        while (true)
        {
            var bag = Units.Where(HasDieInBag).ToList();
            if (bag.Count == 0) return;
            var side = _firstDie is { } forced && bag.Any(u => u.Side == forced) ? forced : bag[Dice.Pick(bag.Count)].Side;
            _firstDie = null;
            var own = bag.Where(u => u.Side == side).ToList();
            if (!drawn[side])
            {
                // A gun that is slow to load never goes first: the die goes back in the bag.
                drawn[side] = true;
                if (own.All(u => u.Has(Rules.SlowLoad))) continue;
                own.RemoveAll(u => u.Has(Rules.SlowLoad));
            }
            var choice = await _players[side].ChooseOrder(this, side, own, optional: false)
                ?? throw new InvalidOperationException("An order must be given.");
            await Activate(choice.Unit, choice.Order);
            if (_suddenWinner is not null || Units.All(u => u.Side != 0 || u.Destroyed) || Units.All(u => u.Side != 1 || u.Destroyed)) return;
        }
    }
    private int? _firstDie;

    /// <summary>Whether a unit still has an order die to be drawn this turn.</summary>
    public bool HasDieInBag(Unit u) =>
        !u.Destroyed && !u.Exited && u.Order is null && u.SpotterFor is null && (u.Place is Place.OnTable or Place.FirstWave || u.Place == Place.Reserve && Turn >= (u.Flank == 0 ? 2 : 3) ||
        u.Place == Place.Aboard && u.Transport!.OnTable);

    /// <summary>The orders a unit can be given now.</summary>
    public IReadOnlyList<Order> LegalOrders(Unit u)
    {
        if (u.Place is Place.FirstWave or Place.Reserve)
        {
            var arrive = new List<Order> { Order.Advance, Order.Run };
            if (Speed(u, false) <= 0) arrive.Remove(Order.Advance);
            if (u.Place == Place.Reserve || Speed(u, true) <= 0) arrive.Add(Order.Down);
            return arrive;
        }
        if (u.Place == Place.Aboard)
        {
            if (u.Transport!.Order == Order.Run) return [Order.Rally, Order.Down];
            return Speed(u, false) <= 0 ? [Order.Run, Order.Rally, Order.Down] : [Order.Advance, Order.Run, Order.Rally, Order.Down];
        }
        var list = new List<Order> { Order.Fire, Order.Advance, Order.Run, Order.Ambush, Order.Rally, Order.Down };
        if (u.IsVehicle) list.Remove(Order.Down);
        if (Speed(u, true) <= 0 || Turn == 1 && Armies[1 - u.Side].Has(Rules.DefensiveStrategy)) list.Remove(Order.Run);
        if (u.Boarded) { list.Remove(Order.Advance); list.Remove(Order.Run); }
        var armed = u.Weapons.Any() || u.Figures.Any(f => f.Extra is not null);
        if (!armed && u.Calls == 0 || u.NeedsReload || u.Has(Rules.Outdated) && u.LastFired == Turn - 1 && Turn > 1) list.Remove(Order.Fire);
        if (!u.Weapons.Any(w => !w.Mortar) || !list.Contains(Order.Fire)) list.Remove(Order.Ambush);
        if (!armed && Speed(u, false) <= 0) list.Remove(Order.Advance);
        return list;
    }

    /// <summary>Gives a unit an order: the test, then the action, then an officer's snap to action.</summary>
    /// <param name="commanded">The order came from an officer, so an officer who gets it cannot pass on more.</param>
    internal async Task Activate(Unit u, Order order, bool commanded = false)
    {
        if (!HasDieInBag(u) || !LegalOrders(u).Contains(order)) throw new InvalidOperationException($"{u.Name} cannot be given {order}.");
        u.LastTest = null;

        if (u.Place == Place.Reserve && order != Order.Down)
        {
            var needs = Math.Clamp(MoraleValue(u) + ReserveBonus(u), 2, 11);
            var roll = Dice.D6() + Dice.D6();
            if (roll > needs)
            {
                Records[u].FailedOrders++;
                u.Order = Order.Down;
                await Say(EventKind.Order, $"{u.Name} does not arrive from reserve ({roll}, needed {needs} or less).", u);
                return;
            }
            await Say(EventKind.Order, $"{u.Name} arrives from reserve ({roll}, needed {needs} or less).", u);
        }
        else if (u.Place is Place.Reserve or Place.FirstWave or Place.Aboard && order == Order.Down)
        {
            u.Order = Order.Down;
            await Say(EventKind.Order, u.Place == Place.Aboard ? $"{u.Name} stays aboard." : $"{u.Name} stays in reserve.", u);
            return;
        }
        else if (!await PassesOrderTest(u, order)) { Records[u].FailedOrders++; if (order != Order.Fire) u.RangedIn = null; await AfterActivation(u); return; }
        if (order != Order.Fire) u.RangedIn = null;

        if (u.Has(Rules.RemoteControlled) && u.OnTable && Dice.D6() is <= 2 and var link)
        {
            await Say(EventKind.Order, $"{u.Name}: the radio link fails ({link}).", u);
            if (link == 2) await ReverseAway(u, always: true);
            if (!u.Destroyed) u.Order = Order.Down;
            return;
        }

        Records[u].Orders++;
        u.Order = order;
        if (order != Order.Run && u.OnBicycles) u.Mounted = false;
        await Say(EventKind.Order, $"{u.Name}: {order}.", u);
        switch (order)
        {
            case Order.Fire:
                if (u.Calls > 0 && u.OnTable && await Observe(u)) break;
                await FirePhase(u, false);
                break;
            case Order.Advance:
                var held = await Move(u, order);
                if (u.OnTable && u.Order == Order.Advance && !held) await FirePhase(u, true);
                break;
            case Order.Run: await Move(u, order); break;
            case Order.Rally:
                await Say(EventKind.Morale, u.Pins > 0 ? $"{u.Name} rallies and loses all {u.Pins} pin(s)." : $"{u.Name} rallies.", u);
                u.Pins = 0;
                u.NeedsReload = false;
                break;
        }
        await AfterActivation(u);
        if (u.Destroyed || u.Exited || u.Order == Order.Down) return;
        if (u.Has(Rules.InspiringPresence) && UnitsOf(u.Side).Where(f => f != u && f.OnTable && f.Pins > 0 && f.DistanceTo(u) <= 6).MaxBy(f => f.Pins) is { } friend &&
            Dice.D6() + (u.Quality == Quality.Veteran ? 1 : u.Quality == Quality.Inexperienced ? -1 : 0) >= 4)
        {
            friend.Pins--;
            await Say(EventKind.Morale, $"{u.Name} steadies {friend.Name}, which loses a pin.", u, friend);
        }
        if (!commanded && (u.IsCommander || u.Has(Rules.CommandVehicle) && u.IsVehicle) && u.Place is Place.OnTable or Place.Aboard) await SnapToAction(u);
    }

    /// <summary>What the test to arrive from reserve is changed by: usually -1.</summary>
    private int ReserveBonus(Unit u)
    {
        var bonus = -1;
        var foot = u.Type == UnitType.Infantry;
        if (ArmyRule(u, Rules.ModernCommunications) || !u.IsVehicle && ArmyRule(u, Rules.FreeFrench) || u.Has(Rules.NoMountedAssault) ||
            u.IsVehicle && UnitsOf(u.Side).Any(v => v.OnTable && v.Has(Rules.CommunicationsVehicle)) ||
            u.Flank != 0 && (u.Has(Rules.BehindEnemyLines) || foot && ArmyRule(u, Rules.AggressivePatrolling) || ArmyRule(u, Rules.Motti) || ArmyRule(u, Rules.BattlefieldKnowledge))) bonus = 0;
        if (u.IsVehicle && ArmyRule(u, Rules.TurnTheFlank)) bonus++;
        if (ArmyRule(u, Rules.Colmater) && _helped.Add((u.Side, u.Platoon))) bonus++;
        if (UnitsOf(1 - u.Side).Any(e => e.Has(Rules.Sabotage))) bonus--;
        return bonus;
    }
    private readonly HashSet<(int, string)> _helped = [];

    /// <summary>You men, snap to action! An officer or a command vehicle hands out extra order dice nearby.</summary>
    private async Task SnapToAction(Unit officer)
    {
        var company = officer.Has(Rules.CompanyCommander);
        var vehicle = !officer.IsCommander;
        var extra = vehicle ? 1 : (company ? 4 : 2) + (ArmyRule(officer, Rules.Blitzkrieg) && officer.Quality != Quality.Inexperienced ? 1 : 0);
        var at = officer.Transport ?? officer;
        var range = vehicle ? ArmyRule(officer, Rules.LackOfRadios) ? 6 : 12 : company ? 12 : 6;
        while (extra-- > 0)
        {
            if (!at.OnTable) return;
            var near = UnitsOf(officer.Side).Where(x => x != officer && HasDieInBag(x) && (x.OnTable || x.Place == Place.Aboard) &&
                (x.Transport ?? x) is var place && (place == at || !(officer.Transport?.Closed ?? false) && !(x.Transport?.Closed ?? false) && at.DistanceTo(place) <= range) &&
                (vehicle ? x.IsVehicle && !x.Has(Rules.CommandVehicle) : !x.Has(Rules.CompanyCommander) && (company || !x.Has(Rules.PlatoonCommander) && !(x.IsVehicle && x.Has(Rules.CommandVehicle))))).ToList();
            if (near.Count == 0) return;
            var choice = await _players[officer.Side].ChooseOrder(this, officer.Side, near, optional: true);
            if (choice is not { } c) return;
            await Say(EventKind.Order, $"{officer.Name}: \"You men, snap to action!\"", officer, c.Unit);
            await Activate(c.Unit, c.Order, commanded: true);
            if (officer.Destroyed) return;
        }
    }

    // ======================================================================== Order tests and morale

    /// <summary>The unit's morale: quality, officers nearby, a lost leader, and pins.</summary>
    public int MoraleValue(Unit u, bool ignorePins = false)
    {
        var at = u.Transport ?? u;
        var officer = 0;
        foreach (var o in UnitsOf(u.Side))
        {
            if (o.IsCommander)
            {
                var company = o.Has(Rules.CompanyCommander);
                var carrier = o.Transport ?? o;
                // From inside a closed vehicle an officer reaches only those in it
                var near = o == u || carrier == at || carrier.OnTable && at.OnTable && !(o.Transport?.Closed ?? false) && !(u.Transport?.Closed ?? false) && carrier.DistanceTo(at) <= (company ? 12 : 6);
                if (near) officer = Math.Max(officer, (company ? 4 : 2) + (ArmyRule(o, Rules.ComeOnLads) ? 1 : 0));
            }
            if (u.IsVehicle && o.IsVehicle && o.Has(Rules.CommandVehicle) && (o == u || o.OnTable && u.OnTable && o.DistanceTo(u) <= (ArmyRule(o, Rules.LackOfRadios) ? 6 : 12))) officer = Math.Max(officer, 1);
        }
        if (Near(u, Rules.BattleFlag, 12)) officer++;
        if (u.Quality == Quality.Inexperienced && Near(u, Rules.Bugle, 36, friends: false)) officer--;
        return Math.Clamp(u.BaseMorale + officer - (LeaderMissed(u) ? 1 : 0) - (ignorePins ? 0 : PinWeight(u)), 2, 11);
    }

    /// <summary>Whether a unit's morale suffers from the loss of its leader.</summary>
    private bool LeaderMissed(Unit u) => u.LeaderLost && !(ArmyRule(u, Rules.InitiativeTraining) && u.Quality != Quality.Inexperienced);

    /// <summary>Whether the order needs a test, and the chance to pass it.</summary>
    public double OrderChance(Unit u, Order order)
    {
        if (!NeedsTest(u, order)) return 1;
        var p = ChanceAtMost(TestNeeds(u, order));
        return Rerolls(u, order) > 0 ? 1 - (1 - p) * (1 - p) : p;
    }

    /// <summary>The highest roll that passes an order test.</summary>
    private int TestNeeds(Unit u, Order order) => MoraleValue(u, order == Order.Rally) +
        (ArmyRule(u, Rules.HighlyMotivated) && u.OnTable && UnitsOf(1 - u.Side).Any(e => e.OnTable && e.DistanceTo(u) <= 12) ? 1 : 0);

    /// <summary>How often a failed order test may be taken again.</summary>
    private int Rerolls(Unit u, Order order)
    {
        if (u.Type == UnitType.Infantry && u.FullSize && u.StartingStrength >= 10 && u.Strength == u.StartingStrength) return 1;
        if (order is Order.Advance or Order.Run && (u.Has(Rules.RerollMoves) || u.Has(Rules.FerreaMole)) || u.Place == Place.Aboard && u.Has(Rules.Motorised)) return 1;
        if (order == Order.Rally && (Near(u, Rules.MilitaryPolice6, 6) || Near(u, Rules.MilitaryPolice12, 12)) || Near(u, Rules.StrictDiscipline, 6)) return 1;
        return order == Order.Run && u.OnTable && ArmyRule(u, Rules.BanzaiCharge) && new MoveOptions(this, u, order).Assaults.Count > 0 ? 1 : 0;
    }

    /// <summary>The chance of rolling n or less on two dice.</summary>
    public static double ChanceAtMost(int n)
    {
        var ways = 0;
        for (var a = 1; a <= 6; a++) for (var b = 1; b <= 6; b++) if (a + b <= n) ways++;
        return ways / 36.0;
    }

    /// <summary>Whether an order has to be tested for.</summary>
    private bool NeedsTest(Unit u, Order order) => order != Order.Down && (u.OnTable || u.Place == Place.Aboard) &&
        (u.Pins > 0 || u.Has(Rules.FactoryCrew) || order == Order.Advance && u.Has(Rules.OneManTurret) || IsShirker(u));

    /// <summary>Takes the order test. True when the order is carried out; otherwise whatever happens instead is done.</summary>
    private async Task<bool> PassesOrderTest(Unit u, Order order)
    {
        if (!NeedsTest(u, order)) return true;

        // National rules that shed a pin before the test
        if (u.Pins > 0 && !u.IsVehicle && u.OnTable && (ArmyRule(u, Rules.Vendetta) || ArmyRule(u, Rules.ForTheMotherland) && u.Quality == Quality.Inexperienced) &&
            UnitsOf(1 - u.Side).Any(e => e.OnTable && e.DistanceTo(u) <= 12) && Dice.D6() >= 4)
        {
            u.Pins--;
            await Say(EventKind.Morale, $"{u.Name} shakes off a pin.", u);
            if (!NeedsTest(u, order)) return true;
        }

        var rerolls = Rerolls(u, order);
        var commissar = rerolls == 0 && u.Type == UnitType.Infantry && u.Strength >= 3 && Near(u, Rules.NotOneStepBack, 6);
        while (true)
        {
            var needs = TestNeeds(u, order);
            int a = Dice.D6(), b = Dice.D6();
            u.LastTest = (a + b, needs);
            if (a + b == 12)
            {
                if (u.Place != Place.Aboard) { await Fubar(u); return false; }
                u.Order = Order.Down;
                await Say(EventKind.Morale, $"{u.Name} rolls double six and stays where it is.", u);
                return false;
            }
            if (a == b && u.Has(Rules.StubbornMules))
            {
                AddPins(u, 1);
                u.Order = Order.Down;
                await Say(EventKind.Morale, $"{u.Name}: the mules refuse to move (double {a}).", u);
                return false;
            }
            if (a + b == 2 && Settings.DoubleOneClearsPins)
            {
                u.Pins = 0;
                await Say(EventKind.Morale, $"{u.Name} rolls double one: the order succeeds and all pins are removed.", u);
                return true;
            }
            if (a + b <= needs)
            {
                if (Settings.PassedOrderTestRemovesPin && order != Order.Rally && u.Pins > 0) u.Pins -= u.Has(Rules.IronDiscipline) ? 2 : 1;
                await Say(EventKind.Morale, $"{u.Name} passes its order test ({a + b}, needed {needs} or less).", u);
                return true;
            }
            if (rerolls-- > 0) { await Say(EventKind.Morale, $"{u.Name} takes a failed order test again ({a + b}, needed {needs} or less).", u); continue; }
            if (commissar)
            {
                commissar = false;
                HandOver(u, u.NextToFall());
                RecordCasualties(u, 1);
                await Say(EventKind.Morale, $"Not one step back! {u.Name} loses a man and tries its order test again.", u);
                continue;
            }
            await Say(EventKind.Morale, $"{u.Name} fails its order test ({a + b}, needed {needs} or less) and goes Down.", u);
            if (u.IsVehicle) await ReverseAway(u);
            else if (u.OnTable && u.Quality == Quality.Inexperienced && (u.Has(Rules.MixedQuality) || u.Has(Rules.Unpredictable)))
            {
                var mood = Dice.D6();
                if (mood <= 2) { AddPins(u, Dice.D3()); await Say(EventKind.Morale, $"{u.Name} loses its nerve.", u); }
                else if (mood >= 5 && await RushForward(u)) return false;
            }
            if (!u.Destroyed) u.Order = Order.Down;
            return false;
        }
    }

    /// <summary>Hotheads run at the nearest enemy they can see, and assault it if they can reach it.</summary>
    private async Task<bool> RushForward(Unit u)
    {
        if (UnitsOf(1 - u.Side).Where(e => e.OnTable && Look(u, e).Visible).MinBy(e => e.DistanceTo(u)) is not { } enemy || Speed(u, true) <= 0) return false;
        u.Order = Order.Run;
        await Say(EventKind.Order, $"{u.Name} rushes at {enemy.Name} against orders.", u, enemy);
        var options = new MoveOptions(this, u, Order.Run);
        if (options.Assaults.FirstOrDefault(a => a.Target == enemy) is { } assault)
        {
            if (await RunAmbushes(u, assault.Approach, enemy) && !enemy.Destroyed) await Assault(u, assault);
            return true;
        }
        if (options.Destinations.Count == 0) return true;
        var to = options.Destinations.MinBy(d => d.DistanceTo(enemy.Position));
        if (options.Plan(to) is not { } plan || !await RunAmbushes(u, plan, null)) return true;
        Put(u, to, plan.Facing);
        u.MovedThisTurn = true;
        return true;
    }

    /// <summary>A vehicle that fails its order test backs away from an enemy to its front.</summary>
    private async Task ReverseAway(Unit u, bool always = false)
    {
        if (u.Immobilised || Speed(u, false) <= 0 || !always && !UnitsOf(1 - u.Side).Any(e => e.OnTable && InArc(u, 0, e) && Look(u, e).Visible)) return;
        var distance = Speed(u, false) * (u.Has(Rules.Recce) ? 1 : 0.5);
        var back = Vec2.FromAngle(u.Facing + Math.PI);
        var to = u.Position;
        for (var d = 0.5; d <= distance; d += 0.5)
        {
            var p = u.Position + back * d;
            if (p.X < 0 || p.Y < 0 || p.X > Field.Width || p.Y > Field.Height)
            {
                await Destroy(u, $"{u.Name} reverses off the table and is lost.", true, LossCause.Fled);
                return;
            }
            if (!CanStand(u, p) && Inside(p, u)) break;
            to = p;
        }
        if (to.DistanceTo(u.Position) < 0.4) return;
        // Stay whole on the table when the hull's end would hang over the edge
        Put(u, to, u.Facing);
        u.MovedThisTurn = true;
        await Say(EventKind.Move, $"{u.Name} reverses {distance:0.#}\" at most, away from the enemy.", u);
    }

    /// <summary>Whether the whole hull is on the table.</summary>
    private bool Inside(Vec2 p, Unit u) =>
        Geo.Rectangle(p, u.HullLength, u.HullWidth, u.Facing).All(c => c.X >= 0 && c.Y >= 0 && c.X <= Field.Width && c.Y <= Field.Height);

    /// <summary>A double six: the unit fires at its own side or panics.</summary>
    private async Task Fubar(Unit u)
    {
        var roll = Dice.D6() - (UnitsOf(1 - u.Side).Any(e => e.Has(Rules.Paranoia)) ? 2 : 0);
        if (roll <= 3 && !(u.Building is null && u.HasFixedWeapon && u.MovedThisTurn))
        {
            var target = UnitsOf(u.Side).Where(f => f != u && f.OnTable && f.SpotterFor is null && UnitsOf(1 - u.Side).Any(e => e.OnTable && e.DistanceTo(f) <= 12))
                .Select(f => (Unit: f, Shot: ForecastShot(u, f, false)))
                .Where(x => x.Shot.Hits > 0).OrderByDescending(x => x.Shot.Casualties + x.Shot.DestroyChance * 5).Select(x => x.Unit).FirstOrDefault();
            if (target is not null)
            {
                u.Order = Order.Fire;
                await Say(EventKind.Order, $"FUBAR! {u.Name} fires on its own side: {target.Name}.", u, target);
                await Shoot(u, target, false);
                return;
            }
            if (!u.IsVehicle)
            {
                u.Order = Order.Down;
                await Say(EventKind.Order, $"FUBAR! {u.Name} finds nobody to fire at and goes Down.", u);
                return;
            }
        }
        if (u.IsVehicle)
        {
            await Say(EventKind.Order, $"FUBAR! {u.Name} panics.", u);
            await ReverseAway(u);
            if (!u.Destroyed) u.Order = Order.Down;
            return;
        }

        var enemy = UnitsOf(1 - u.Side).Where(e => e.OnTable && Look(u, e).Visible).OrderBy(e => e.DistanceTo(u)).FirstOrDefault();
        if (enemy is null || Speed(u, true) <= 0)
        {
            u.Order = Order.Down;
            await Say(EventKind.Order, $"FUBAR! {u.Name} panics and goes Down.", u);
            return;
        }
        u.Order = Order.Run;
        await Say(EventKind.Order, $"FUBAR! {u.Name} panics and runs for the table edge.", u);
        var edge = Edges(u.Position).OrderBy(e => e.DistanceTo(u.Position)).First();
        if (edge.DistanceTo(u.Position) - u.Radius <= Speed(u, true) && u.Building is null)
        {
            await Destroy(u, $"{u.Name} flees the table and is lost.", true, LossCause.Fled);
            return;
        }
        var options = new MoveOptions(this, u, Order.Run);
        var to = options.Destinations.OrderBy(d => d.DistanceTo(edge)).Cast<Vec2?>().FirstOrDefault();
        if (to is { } p && p.DistanceTo(edge) < u.Position.DistanceTo(edge) && options.Plan(p) is { } plan)
        {
            Put(u, p, plan.Facing);
            u.MovedThisTurn = true;
            await Say(EventKind.Move, $"{u.Name} runs {plan.Length:0.#}\".", u);
        }
    }

    /// <summary>The nearest point on each of the four table edges.</summary>
    private IEnumerable<Vec2> Edges(Vec2 p) => [new(0, p.Y), new(Field.Width, p.Y), new(p.X, 0), new(p.X, Field.Height)];

    /// <summary>A morale check: 2D6 against the unit's morale. A unit that fails is destroyed.</summary>
    /// <param name="steadied">The unit ignores its pins for this check.</param>
    private async Task<bool> PassesMoraleCheck(Unit u, string reason, bool steadied = false)
    {
        var bonus = 0;
        if (ArmyRule(u, Rules.VichyLoyalty) && !u.IsVehicle)
        {
            var mood = Dice.D6();
            if (mood == 6) { await Say(EventKind.Morale, $"{u.Name} stands loyal and needs no morale check for {reason}.", u); return true; }
            if (mood == 1) bonus = -1;
            steadied |= mood >= 4;
        }
        var needs = Math.Max(2, MoraleValue(u, steadied || IsStubborn(u)) + bonus);
        var again = !u.IsVehicle && (ArmyRule(u, Rules.GreatPatrioticWar) || ArmyRule(u, Rules.SuperiorEndurance)) || ArmyRule(u, Rules.NoHopeOfRetreat) ||
            u.Type == UnitType.Artillery && ArmyRule(u, Rules.AlzoZero) || u.Type == UnitType.Infantry && u.Order == Order.Ambush && ArmyRule(u, Rules.TrainedHuntsmen);
        for (var tries = again ? 2 : 1; tries > 0; tries--)
        {
            var roll = Dice.D6() + Dice.D6();
            if (roll <= needs)
            {
                await Say(EventKind.Morale, $"{u.Name} passes a morale check for {reason} ({roll}, needed {needs} or less).", u);
                return true;
            }
            await Say(EventKind.Morale, $"{u.Name} fails a morale check for {reason} ({roll}, needed {needs} or less).", u);
        }
        return false;
    }

    /// <param name="how">What ended it, when that is not simply the attack being resolved.</param>
    /// <param name="left">The unit left the table: no wreck, and nobody aboard gets out.</param>
    /// <param name="routed">The crew ran: whoever is aboard gets out unhurt.</param>
    private async Task Destroy(Unit u, string text, bool left = false, LossCause? how = null, bool routed = false)
    {
        if (u.Destroyed) return;
        u.Destroyed = true;
        RecordDestroyed(u, how);
        if (u.Building is not null) u.Building.Garrison = null;
        u.Building = null;
        foreach (var o in Field.Objectives.Where(o => o.Carrier == u)) o.Carrier = null;
        await Say(EventKind.Damage, text, u);
        var riders = u.Riders.ToList();
        u.Riders.Clear();
        foreach (var r in riders)
        {
            r.Transport = null;
            if (u.Place == Place.OnTable && !left) await GetOut(u, r, hurt: !routed);
            else await Destroy(r, $"{r.Name} is lost with its transport.", true);
        }
        foreach (var spotter in Units.Where(s => s.SpotterFor == u && !s.Destroyed)) await Destroy(spotter, $"{spotter.Name} leaves the battle.", true);
        if (u.IsVehicle && u.Place == Place.OnTable && !left && !routed)
        {
            var d = Terrain.Defaults(TerrainType.Wreck);
            Field.Terrain.Add(new Terrain { Name = u.Name + " wreck", Type = TerrainType.Wreck, Shape = u.Hull, Cover = u.Armoured ? d.Cover : Cover.Soft, Sight = d.Sight, Ground = d.Ground });
        }
    }

    /// <summary>Whoever is aboard has to leave: next to the vehicle, and Down. From a wreck they take D6 hits first.</summary>
    private async Task GetOut(Unit transport, Unit riders, bool hurt)
    {
        riders.Position = transport.Position;
        if (hurt && Settings.PassengersHitWhenTransportDestroyed)
        {
            riders.Place = Place.OnTable;
            var before = riders.Strength;
            var dead = Enumerable.Range(0, riders.Has(Rules.Motorised) ? Dice.D3() : Dice.D6()).Count(_ => Dice.D6() >= riders.WoundOn);
            await TakeCasualties(riders, dead, before, false, false);
            if (riders.Destroyed) return;
        }
        var reach = Dice.D6();
        var spot = Enumerable.Range(0, 72).Select(i => transport.Position + Vec2.FromAngle(transport.Facing + Math.PI + i * Math.PI / 6, transport.HullLength / 2 + 1 + i / 12))
            .Where(p => p.DistanceTo(transport.Position) <= transport.HullLength / 2 + Math.Max(reach, 2) && CanStand(riders, p, deploying: true)).Cast<Vec2?>().FirstOrDefault();
        if (spot is not { } at) { await Destroy(riders, $"{riders.Name} cannot get out and is lost."); return; }
        Put(riders, at, transport.Facing);
        riders.Order = Order.Down;
        await Say(EventKind.Move, $"{riders.Name} gets out of {transport.Name} and goes Down.", riders);
    }

    // ======================================================================== Moving

    /// <summary>How far a unit can move, in inches.</summary>
    public static double Speed(Unit u, bool run)
    {
        var arriving = u.Place is Place.FirstWave or Place.Reserve or Place.Aboard;
        if (!u.IsVehicle && u.Has(Rules.Immobile) && u.Place == Place.OnTable) return 0;
        if (u.Type == UnitType.Artillery)
        {
            // Off the table or off its tow, any gun gets 6"; on it, only the lighter ones can be manhandled
            if (!run) return 0;
            return arriving || u.Figures.Count > 1 && u.Building is null && u.Guns.All(g => !g.Weapon.Immobile) ? 6 : 0;
        }
        if (u.Type == UnitType.Infantry)
        {
            if (u.OnHorses) return run ? 18 : 9;
            if (u.OnMotorcycles) return run ? 24 : 12;
            if (u.HasFixedWeapon && !run || u.Has(Rules.Spotter)) return 0;
            return run && !u.Has(Rules.BodyArmour) ? 12 : 6;
        }
        if (u.Immobilised || u.Has(Rules.Immobile) && !arriving) return 0;
        var steps = new List<double> { u.Has(Rules.Fast) || u.Drive == Drive.Wheeled ? 12 : 9, 6, 3 };
        if (u.Has(Rules.Fast) && u.Drive != Drive.Wheeled) steps.Insert(1, 9);
        if (u.Has(Rules.Slow)) steps = [6, 3];
        var speed = steps[Math.Min(u.EngineHits, steps.Count - 1)];
        return run && !u.Has(Rules.PitifullySlow) ? speed * 2 : speed;
    }

    /// <summary>Engine damage a vehicle can take before it stops for good.</summary>
    private static int EngineLimit(Unit u) => u.Has(Rules.Slow) ? 1 : u.Has(Rules.Fast) && u.Drive != Drive.Wheeled ? 3 : 2;

    /// <summary>Asks for and carries out a move. True when the unit may not fire afterwards.</summary>
    private async Task<bool> Move(Unit u, Order order)
    {
        if (order == Order.Advance && u.OnTable && (u.OnHorses || u.OnMotorcycles) &&
            await _players[u.Side].Choose(this, u, Question.Dismount, ["Stay mounted", "Dismount and fight on foot"]) == 1)
        {
            u.Mounted = false;
            await Say(EventKind.Move, $"{u.Name} dismounts.", u);
        }
        var options = new MoveOptions(this, u, order);
        var entering = options.Entering;
        if (u.Immobilised) return false;
        var choice = await _players[u.Side].ChooseMove(this, u, options);
        if (choice is null)
        {
            if (entering) { u.Order = Order.Down; await Say(EventKind.Move, $"{u.Name} stays off the table.", u); return true; }
            if (u.Place == Place.Aboard) await Say(EventKind.Move, $"{u.Name} stays aboard.", u);
            return u.Place == Place.Aboard;
        }

        if (choice.Assault is { } enemy)
        {
            var option = options.Assaults.FirstOrDefault(a => a.Target == enemy) ?? throw new InvalidOperationException($"{u.Name} cannot assault {enemy.Name}.");
            if (!await DaresAssault(u, enemy)) return true;
            if (await RunAmbushes(u, option.Approach, enemy) && !enemy.Destroyed) await Assault(u, option);
            return true;
        }
        if (choice.Exit)
        {
            if (!options.CanExit) throw new InvalidOperationException($"{u.Name} cannot leave the table.");
            u.Exited = true;
            foreach (var r in u.Riders) r.Exited = true;
            if (u.Building is not null) u.Building.Garrison = null;
            u.Building = null;
            await Say(EventKind.Score, $"{u.Name} breaks through and leaves the table.", u);
            return true;
        }
        if (choice.Enter is { } building)
        {
            if (!options.Buildings.Contains(building)) throw new InvalidOperationException($"{u.Name} cannot enter {building.Name}.");
            var door = Geo.ClosestOnPolygon(building.Shape, u.Position);
            if (!entering && u.Place == Place.OnTable && !await RunAmbushes(u, new([u.Position, door], u.Position.DistanceTo(door), u.Facing), null)) return true;
            LeaveTransport(u);
            Put(u, building.Shape[0], u.Facing, building);
            u.MovedThisTurn = true;
            await Say(EventKind.Move, $"{u.Name} enters {building.Name}.", u);
            return true;
        }
        if (choice.Embark is { } carrier)
        {
            if (!options.Transports.Contains(carrier)) throw new InvalidOperationException($"{u.Name} cannot board {carrier.Name}.");
            if (u.Building is not null) u.Building.Garrison = null;
            carrier.Riders.Add(u);
            carrier.Boarded = true;
            (u.Building, u.Transport, u.Place, u.Position) = (null, carrier, Place.Aboard, carrier.Position);
            await Say(EventKind.Move, u.Type == UnitType.Artillery ? $"{u.Name} is hitched to {carrier.Name}." : $"{u.Name} boards {carrier.Name}.", u, carrier);
            return true;
        }

        // Turning on the spot: a gun or a fixed weapon can still fire, at the penalty for moving.
        var pivotOnly = u.Place == Place.OnTable && choice.To.DistanceTo(u.Position) < 0.3;
        if (pivotOnly && !u.IsVehicle)
        {
            u.Facing = choice.Facing ?? u.Facing;
            await Say(EventKind.Move, $"{u.Name} turns.", u);
            return false;
        }
        var plan = options.Plan(choice.To, choice.Facing) ?? throw new InvalidOperationException($"{u.Name} cannot move to {choice.To}.");
        if (!entering && u.Place == Place.OnTable && !await RunAmbushes(u, plan, null)) return true;
        LeaveTransport(u);
        Put(u, choice.To, plan.Facing);
        u.MovedThisTurn = true;
        u.ArrivedThisTurn = entering;
        await Say(EventKind.Move, entering ? $"{u.Name} comes onto the table." : $"{u.Name} moves {plan.Length:0.#}\".", u);
        if (entering && Units.FirstOrDefault(s => s.SpotterFor == u && s.Place == Place.Reserve && !s.Destroyed) is { } spotter)
            Put(spotter, Nearest(spotter, u.Position + Vec2.FromAngle(plan.Facing, 3)), plan.Facing);
        if (u.Has(Rules.Breakdowns) && (u.Failing || Dice.D6() is <= 2))
        {
            if (u.Failing || Dice.D6() <= 3) await Immobilise(u);
            else u.Failing = true;
        }
        return u.HasFixedWeapon;
    }

    /// <summary>Men need nerve to assault a closed vehicle, and tank crews to ram another tank: the order test at -3.</summary>
    private async Task<bool> DaresAssault(Unit u, Unit enemy)
    {
        if (!(u.IsVehicle ? enemy.IsTank : enemy.Closed && !u.Has(Rules.TankHunters))) return true;
        // The dice of the order test count, if there was one
        var fresh = u.LastTest is null;
        var needs = Math.Max(2, (u.LastTest?.Needs ?? MoraleValue(u)) - 3);
        var roll = u.LastTest?.Roll ?? Dice.D6() + Dice.D6();
        if (roll <= needs) { if (fresh) await Say(EventKind.Morale, $"{u.Name} dares to attack {enemy.Name} ({roll}, needed {needs} or less).", u, enemy); return true; }
        Records[u].FailedOrders++;
        u.Order = Order.Down;
        await Say(EventKind.Morale, $"{u.Name} does not dare to attack {enemy.Name} ({roll}, needed {needs} or less) and goes Down.", u, enemy);
        return false;
    }

    /// <summary>Takes a unit off the vehicle it rides in.</summary>
    private static void LeaveTransport(Unit u)
    {
        u.Transport?.Riders.Remove(u);
        u.Transport = null;
    }

    /// <summary>Lets enemy units on Ambush fire at a moving unit, at the point of its route that suits them best. False when it is stopped.</summary>
    private async Task<bool> RunAmbushes(Unit u, MovePlan plan, Unit? assaulting)
    {
        var start = (u.Position, u.Facing);
        foreach (var a in UnitsOf(1 - u.Side).Where(a => a.OnTable && a.Order == Order.Ambush).ToList())
        {
            Vec2? best = null;
            var bestValue = 0.0;
            foreach (var p in Sample(plan.Path))
            {
                u.Position = p;
                var f = ForecastShot(a, u, false);
                var value = f.Casualties + f.Pins * 0.3 + f.DestroyChance * 5;
                if (value > bestValue) (best, bestValue) = (p, value);
            }
            (u.Position, u.Facing) = start;
            if (best is not { } spot || !await _players[a.Side].OpportunityFire(this, a, u)) continue;
            u.Position = spot;
            a.Order = Order.Fire;
            await Say(EventKind.Fire, $"{a.Name} springs its ambush on {u.Name}.", a, u);
            await Shoot(a, u, false);
            if (u.Destroyed) return false;
            if (u.Order == Order.Down) { Put(u, SafeSpot(u, spot, start.Position), u.Facing); return false; }
            (u.Position, u.Facing) = start;
        }
        return !u.Destroyed;
    }

    /// <summary>Where a unit stopped on its way can stand: there, or else where it came from.</summary>
    private Vec2 SafeSpot(Unit u, Vec2 want, Vec2 fallback) => CanStand(u, want) ? want : fallback;

    /// <summary>Points along a route, about an inch and a half apart.</summary>
    private static IEnumerable<Vec2> Sample(IReadOnlyList<Vec2> path)
    {
        for (var i = 1; i < path.Count; i++)
        {
            var n = Math.Max(1, (int)(path[i].DistanceTo(path[i - 1]) / 1.5));
            for (var k = 1; k <= n; k++) yield return path[i - 1] + (path[i] - path[i - 1]) * ((double)k / n);
        }
    }

    // ======================================================================== Turn end

    /// <summary>The end of a turn: units on Ambush, objectives, abandoned transports, and the order dice go back into the bag.</summary>
    private async Task TurnEnd()
    {
        // Ambushers may try to fire, or wait; units that stay Down shed their pins.
        foreach (var u in Units.Where(u => u.OnTable && u.Order == Order.Ambush).ToList())
        {
            if (u.Destroyed || u.Order != Order.Ambush) continue;
            if (await _players[u.Side].KeepOrder(this, u)) continue;
            if (Dice.D6() >= Settings.AmbushEndOfTurnRoll && AmbushTargets(u) is { Count: > 0 } targets &&
                await _players[u.Side].ChooseTarget(this, u, targets) is { } target)
            {
                await Say(EventKind.Fire, $"{u.Name} fires from ambush at the end of the turn.", u, target);
                await Shoot(u, target, false);
            }
            if (!u.Destroyed) u.Order = null;
        }
        await ScoreTurnEnd();
        static bool Empty(Unit t) => t.IsTransport && t.Riders.Count == 0;
        foreach (var t in Units.Where(t => t.OnTable && Empty(t)).ToList())
        {
            double Nearest(int side) => UnitsOf(side).Where(o => o != t && o.OnTable && !Empty(o)).Select(o => o.DistanceTo(t)).DefaultIfEmpty(1000).Min();
            var enemy = Nearest(1 - t.Side);
            if (enemy >= Nearest(t.Side) || enemy >= 1000) continue;
            if (t.SoftSkin) await Destroy(t, $"{t.Name} is empty and closer to the enemy than to friends, and is lost.", true);
            else if (!await PassesMoraleCheck(t, "standing empty near the enemy")) await Destroy(t, $"{t.Name} is abandoned and lost.", true);
        }
        foreach (var u in _guided) u.SpecialRules.Remove(Rules.Fieldcraft);
        _guided.Clear();
        foreach (var u in Units.Where(u => !u.Destroyed))
        {
            u.Exposed = false;
            if (u.Order == Order.Ambush) continue;
            if (u.Order == Order.Down && u.OnTable && !u.IsVehicle && u.Pins > 0 && await _players[u.Side].KeepOrder(this, u))
            {
                u.Pins = 0;
                await Say(EventKind.Morale, $"{u.Name} stays Down and loses all its pins.", u);
                continue;
            }
            u.Order = null;
        }
    }

    /// <summary>Indirect weapons cannot fire from ambush.</summary>
    private List<TargetOption> AmbushTargets(Unit u) => Targets(u, false).Where(t => t.Forecast.Hits > 0).ToList();

    /// <summary>Whether the game is over, with the roll for an extra turn.</summary>
    private async Task<bool> IsFinished()
    {
        if (!UnitsOf(0).Any(u => !u.Exited) || !UnitsOf(1).Any(u => !u.Exited)) return true;
        if (SuddenWinner() is not null || _bothBlown) return true;
        if (Turn < LastTurn) return false;
        if (Turn > Field.Scenario.Turns) return true;
        var roll = Dice.D6();
        if (roll < Field.Scenario.ExtraTurnOn) { await Say(EventKind.Info, $"The game ends (rolled {roll}, {Field.Scenario.ExtraTurnOn}+ for another turn)."); return true; }
        LastTurn++;
        await Say(EventKind.Info, $"One more turn is played (rolled {roll}).");
        return false;
    }

    /// <summary>Whoever never made it onto the table is missing in action.</summary>
    private async Task EndOfGame()
    {
        foreach (var u in Units.Where(u => !u.Destroyed && u.Place is Place.Reserve or Place.FirstWave).ToList())
            await Destroy(u, $"{u.Name} never arrived and counts as lost.", true, LossCause.Other);
    }
}
