namespace BoltAction.Core;

/// <summary>Assaults: men against men, men against vehicles, and tanks against everybody.</summary>
public sealed partial class Game
{
    /// <summary>Whether a unit under assault may still fire at the attacker as it comes in.</summary>
    private bool CanReact(Unit u, double distance) => (u.Order is null && distance > Settings.ReactionFireMinDistance || u.Order == Order.Ambush) && u.Weapons.Any() && !u.NeedsReload;

    /// <summary>Carries out an assault: the defender's fire, the charge, and the fight.</summary>
    private async Task Assault(Unit u, MoveOptions.AssaultOption option)
    {
        var enemy = option.Target;
        using var blame = Blame(u, LossCause.Assault);
        Records[u].Assaults++;
        await Say(EventKind.Assault, $"{u.Name} assaults {enemy.Name}.", u, enemy);

        // The target reacts while the attackers are still where they started
        _charged = true;
        try
        {
            if (CanReact(enemy, option.Distance) && Targets(enemy, false).Any(t => t.Target == u) &&
                await _players[enemy.Side].OpportunityFire(this, enemy, u))
            {
                enemy.Order = Order.Fire;
                await Shoot(enemy, u, false);
                if (u.Destroyed || u.Order == Order.Down) return;
            }
        }
        finally { _charged = false; }

        if (u.IsVehicle) { if (enemy.IsVehicle) await Ram(u, enemy, option); else await TankAssault(u, enemy, option); return; }
        if (enemy.Building is null) Put(u, option.Approach.Path[^1], option.Approach.Facing);
        else { LeaveBuilding(u); u.FormUp(option.Approach.Path[^1]); }
        u.MovedThisTurn = true;
        if (u.Has(Rules.Kamikaze) || u.Has(Rules.SuicideCharge)) { await BlowUp(u, enemy); return; }
        if (enemy.IsVehicle && enemy.Riders.Any(r => r.Type == UnitType.Infantry))
        {
            // The men aboard jump down, and the largest unit takes on the attackers
            var riders = enemy.Riders.Where(r => r.Type == UnitType.Infantry).ToList();
            foreach (var r in riders)
            {
                enemy.Riders.Remove(r);
                r.Transport = null;
                await GetOut(enemy, r, hurt: false);
            }
            if (riders.Where(r => !r.Destroyed).MaxBy(r => r.Strength) is { } fighters)
            {
                fighters.Order = Order.Fire;
                await CloseQuarters(u, fighters, false);
                return;
            }
        }
        if (enemy.IsVehicle) await AssaultVehicle(u, enemy); else await CloseQuarters(u, enemy, option.CrossesObstacle);
    }

    /// <summary>Men with charges strapped on: they are lost, and so may their target be.</summary>
    private async Task BlowUp(Unit u, Unit enemy)
    {
        if (u.Has(Rules.SuicideCharge))
        {
            if (enemy.IsVehicle && enemy.Armoured) { if (enemy.Open) AddPins(enemy, Dice.D3(), attack: true); }
            else
            {
                AddPins(enemy, Dice.D3(), attack: true);
                var hits = Dice.D6() + Dice.D6();
                if (enemy.IsVehicle) await DamageVehicle(enemy, [.. Enumerable.Repeat(new ArmourHit(0, 7, false, false), hits)], false);
                else await TakeCasualties(enemy, Enumerable.Range(0, hits).Count(_ => Dice.D6() >= enemy.WoundOn), enemy.Strength, false, false);
            }
        }
        else if (enemy.IsVehicle) { AddPins(enemy, 1, attack: true); await DamageVehicle(enemy, [new(8, 7, false, false)], false); }
        else await CloseQuarters(u, enemy, false);
        if (!enemy.Destroyed) await CheckRout(enemy);
        if (!u.Destroyed) await Destroy(u, $"{u.Name} is lost in the explosion.");
    }

    /// <summary>Takes a unit out of the building it is in.</summary>
    private static void LeaveBuilding(Unit u)
    {
        if (u.Building is null) return;
        u.Building.Garrison = null;
        u.Building = null;
    }

    /// <summary>Whether the defender strikes first: in a building, or attacked over an obstacle or rough ground, and not Down.</summary>
    public static bool DefenderStrikesFirst(Unit attacker, Unit defender, bool crosses) =>
        defender.Order != Order.Down && (crosses || defender.Building is not null) &&
        !(defender.Building is not null && attacker.Has(Rules.Engineers));

    /// <summary>Fights hand to hand, round after round, until one of the two units is gone.</summary>
    internal async Task CloseQuarters(Unit attacker, Unit defender, bool crosses)
    {
        var defended = DefenderStrikesFirst(attacker, defender, crosses);
        var building = defender.Building;
        if (defended) await Say(EventKind.Assault, $"{defender.Name} holds a defensive position and strikes first.", defender, attacker);

        for (var round = 1; round <= 50 && attacker.Strength > 0 && defender.Strength > 0; round++)
        {
            int lostA, lostD;
            if (defended && round == 1)
            {
                lostA = Fall(attacker, Strikes(defender, attacker));
                lostD = Fall(defender, Strikes(attacker, defender));
            }
            else
            {
                int onDefender = Strikes(attacker, defender), onAttacker = Strikes(defender, attacker);
                lostD = Fall(defender, onDefender);
                lostA = Fall(attacker, onAttacker);
            }
            using (Blame(attacker, LossCause.Assault)) RecordCasualties(defender, lostD);
            using (Blame(defender, LossCause.Assault)) RecordCasualties(attacker, lostA);
            await Say(EventKind.Assault, $"Close quarters, round {round}: {attacker.Name} loses {lostA}, {defender.Name} loses {lostD}.", attacker, defender);
            if (attacker.Strength == 0 || defender.Strength == 0) break;
            if (lostA == lostD) continue;
            var loser = lostA > lostD ? attacker : defender;
            if (IsFanatic(loser) || loser == defender && loser.Strength >= 2 && (ArmyRule(loser, Rules.NeverGiveUp) || defended && round == 1 && loser.Has(Rules.HoldsPositions)))
            {
                await Say(EventKind.Assault, $"{loser.Name} are fanatics and fight on.", loser);
                continue;
            }
            using (Blame(loser == attacker ? defender : attacker, LossCause.Assault))
                await Destroy(loser, $"{loser.Name} loses the assault and is destroyed.");
            break;
        }
        foreach (var x in new[] { attacker, defender })
            if (x.Strength == 0)
                using (Blame(x == attacker ? defender : attacker, LossCause.Assault))
                    await Destroy(x, $"{x.Name} is destroyed in close quarters.");
        if (defender.Destroyed && defender == Hunted())
        {
            _suddenWinner = attacker.Side;
            await Say(EventKind.Score, $"{defender.Name} is captured.", attacker, defender);
        }

        // The winner regroups up to D6": here it takes the ground it fought for.
        if (attacker.Destroyed) return;
        if (building is { Garrison: null, Ground: Ground.Building } && defender.Destroyed && !attacker.OnHorses) Put(attacker, building.Shape[0], attacker.Facing, building);
        else Put(attacker, defender.Destroyed && CanStand(attacker, defender.Position) ? defender.Position : Nearest(attacker, attacker.Position), attacker.Facing);
        await Say(EventKind.Assault, $"{attacker.Name} regroups with {Count(attacker.Strength, "man", "men")} left.", attacker);
    }

    private int Strikes(Unit by, Unit at)
    {
        var hits = 0;
        for (var i = 0; i < CloseDice(by); i++)
            if (Dice.D6() >= at.WoundOn || (i >= by.Figures.Count ? AllTough(by) : IsToughFighter(by, by.Figures[i])) && Dice.D6() >= at.WoundOn) hits++;
        return hits;
    }

    /// <summary>The attacks a unit makes in close quarters.</summary>
    private int CloseDice(Unit u) => u.Strength * (u.OnHorses && u.Has(Rules.Lances) ? 2 : 1) + (ArmyRule(u, Rules.FixBayonets) ? u.Strength / 3 : 0);
    private bool AllTough(Unit u) => u.Has(Rules.ToughFighters) || u.OnHorses || !u.IsVehicle && !u.IsCommander && ArmyRule(u, Rules.Pangas);
    private bool IsToughFighter(Unit u, Figure f) => f.Tough || f.Weapon?.Assault == true || AllTough(u);

    private static int Fall(Unit u, int hits)
    {
        var dead = Math.Min(hits, u.Figures.Count);
        for (var i = 0; i < dead; i++)
        {
            var man = u.NextToFall();
            if (man.Leader && u.Figures.Count > 1) u.LeaderLost = true;
            HandOver(u, man);
        }
        return dead;
    }

    /// <summary>Men assaulting a vehicle: one D6 per man to hit, then one damage roll with the hits as its bonus.</summary>
    private async Task AssaultVehicle(Unit u, Unit v)
    {
        var armed = u.Has(Rules.TankHunters);
        var needs = !v.MovedThisTurn || v.Immobilised || v.Order is null or Order.Down ? Settings.AssaultHitStationaryVehicle
            : v.Order == Order.Run ? Settings.AssaultHitRunningVehicle : Settings.AssaultHitAdvancedVehicle;
        var again = u.Has(Rules.ImprovisedAntiTank);
        var hits = Enumerable.Range(0, u.Strength * (u.Has(Rules.ToughTankHunters) ? 2 : 1)).Count(_ => Dice.D6() >= needs || again && Dice.D6() >= needs);
        await Say(EventKind.Assault, $"{u.Name} scores {Count(hits, "hit")} on {v.Name}.", u, v);
        if (hits > 0)
        {
            var d = Dice.D6();
            if (d > 1 && !v.Closed && d + hits >= v.DamageValue) await Destroy(v, $"{v.Name} is destroyed.");
            // Without anti-tank weapons men can do no more than superficial damage to armour.
            else if (d > 1 && v.Closed && d + hits >= v.DamageValue)
            {
                if (!armed || again || d + hits == v.DamageValue) await Superficial(v, Dice.D6());
                else for (var i = 0; i < (d + hits - v.DamageValue >= 3 ? 2 : 1) && !v.Destroyed; i++) await FullDamage(v, Dice.D6());
            }
            if (!v.Destroyed && v.Immobilised && !await PassesMoraleCheck(v, "the assault")) await Destroy(v, $"{v.Name} is abandoned and destroyed.");
            if (!v.Destroyed) await CheckRout(v);
        }
        if (!u.Destroyed) Put(u, Nearest(u, u.Position), u.Facing);
    }

    private Vec2 Nearest(Unit u, Vec2 want, double within = 12)
    {
        for (var r = 0.0; r <= within; r += 0.5)
            for (var a = 0; a < 16; a++)
            {
                var p = want + Vec2.FromAngle(a * Math.PI / 8, r);
                if (CanStand(u, p)) return p;
            }
        return want;
    }

    /// <summary>A tank drives over men: they pass a morale check and scatter, or are destroyed. Guns are crushed.</summary>
    private async Task TankAssault(Unit u, Unit enemy, MoveOptions.AssaultOption option)
    {
        if (enemy.Type == UnitType.Artillery) await Destroy(enemy, $"{enemy.Name} is overrun and destroyed.");
        else if (!ArmyRule(enemy, Rules.DeathBeforeDishonour) && !await PassesMoraleCheck(enemy, "the tank assault"))
            await Destroy(enemy, $"{enemy.Name} breaks before the tank and is destroyed.");

        var plan = option.Approach;
        if (!enemy.Destroyed)
        {
            // Those who stood their ground let it pass
            var side = Vec2.FromAngle(plan.Facing + Math.PI / 2, u.HullLength / 2 + enemy.Radius + 1);
            var old = enemy.Position;
            foreach (var p in new[] { old + side, old - side, old + side * 1.6, old - side * 1.6 })
                if (CanStand(enemy, p)) { Put(enemy, p, enemy.Facing); break; }
        }
        DriveUp(u, plan);
        await Say(EventKind.Assault, $"{u.Name} rolls through.", u);
    }

    /// <summary>Moves a vehicle as far along an assault move as there is room.</summary>
    private void DriveUp(Unit u, MovePlan plan)
    {
        for (var k = 1.0; k > 0; k -= 0.1)
        {
            var p = u.Position + (plan.Path[^1] - u.Position) * k;
            if (!CanStand(u, p, plan.Facing)) continue;
            Put(u, p, plan.Facing);
            break;
        }
        u.MovedThisTurn = true;
    }

    /// <summary>One vehicle rams another: a die each plus the damage value, and the lower total takes the damage.</summary>
    private async Task Ram(Unit u, Unit v, MoveOptions.AssaultOption option)
    {
        DriveUp(u, option.Approach);
        if (v.SoftSkin) { await Destroy(v, $"{v.Name} is crushed."); return; }
        int a = Dice.D6() + u.DamageValue, b = Dice.D6() + v.DamageValue;
        await Say(EventKind.Assault, $"{u.Name} rams {v.Name}: {a} against {b}.", u, v);
        async Task Hurt(Unit x, bool full)
        {
            if (full) await FullDamage(x, Dice.D6()); else await Superficial(x, Dice.D6());
        }
        if (a <= b) await Hurt(u, u.DamageValue <= v.DamageValue);
        else if (u.DamageValue <= v.DamageValue) await Hurt(u, false);
        using (Blame(u, LossCause.Assault))
            if (b <= a) await Hurt(v, v.DamageValue <= u.DamageValue);
            else if (v.DamageValue <= u.DamageValue) await Hurt(v, false);
        foreach (var x in new[] { u, v }.Where(x => !x.Destroyed))
        {
            AddPins(x, 1);
            x.Order = Order.Down;
            await CheckRout(x);
        }
    }

    /// <summary>The chances in an assault between men, from a quick run of the fight: attacker wins, defender wins.</summary>
    public (double Win, double Lose) ForecastAssault(Unit attacker, Unit defender, bool crosses)
    {
        double p = 1 - (attacker.WoundOn - 1) / 6.0, q = 1 - (defender.WoundOn - 1) / 6.0;
        double Tough(Unit u) => u.Figures.Count(f => IsToughFighter(u, f)) / (double)Math.Max(1, u.Strength);
        // p: chance a defender's blow kills an attacker; q: the reverse
        p += Tough(defender) * p * (1 - p);
        q += Tough(attacker) * q * (1 - q);
        var first = DefenderStrikesFirst(attacker, defender, crosses);
        double a = attacker.Strength, d = defender.Strength, more = CloseDice(attacker) / Math.Max(1, a), less = CloseDice(defender) / Math.Max(1, d);
        var lossA = Math.Min(a, d * less * p);
        var lossD = Math.Min(d, (first ? Math.Max(0, a - lossA) : a) * more * q);
        // A normal approximation of the difference in losses
        var spread = Math.Sqrt(Math.Max(0.25, d * p * (1 - p) + a * q * (1 - q)));
        var win = 1 / (1 + Math.Exp(-1.7 * (lossD - lossA) / spread));
        return (win, 1 - win);
    }
}
