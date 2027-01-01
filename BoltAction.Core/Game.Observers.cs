namespace BoltAction.Core;

/// <summary>Barrages, smoke, air strikes and preparatory bombardments: what falls from the sky.</summary>
public sealed partial class Game
{
    /// <summary>A barrage or smoke screen that was called and has not landed yet.</summary>
    private sealed class Barrage { public required Unit Caller; public Vec2 At; public bool Smoke; }
    /// <summary>An air strike that was called and has not arrived yet.</summary>
    private sealed class Strike { public required Unit Caller; public required Unit Target; }

    private readonly List<Barrage> _barrages = [];
    private readonly List<Strike> _strikes = [];
    private readonly bool[] _intelligence = new bool[2];

    /// <summary>Where barrages have been called and not landed yet.</summary>
    public IEnumerable<(Vec2 At, bool Smoke, int Side)> Called => _barrages.Select(b => (b.At, b.Smoke, b.Caller.Side));

    /// <summary>Whether an observer can see a point on the table.</summary>
    public bool Sees(Unit u, Vec2 p) => p.X >= 0 && p.Y >= 0 && p.X <= Field.Width && p.Y <= Field.Height && Line(u.NearestPoint(p), p, u, u).Visible;

    /// <summary>A Fire order lets an observer call for support. True when he did; otherwise he may still use his own weapon.</summary>
    private async Task<bool> Observe(Unit u)
    {
        var air = u.Has(Rules.AirObserver);
        var options = air ? new[] { "Do not call", "Call an air strike" } : ["Do not call", "Call a barrage", "Call a smoke screen"];
        var answer = await _players[u.Side].Choose(this, u, Question.Observer, options);
        if (answer <= 0) return false;
        if (air)
        {
            var targets = UnitsOf(1 - u.Side).Where(e => e.OnTable && !e.Has(Rules.Spotter)).Select(e => (Unit: e, Look: Look(u, e))).Where(x => x.Look.Visible)
                .Select(x => new TargetOption(x.Unit, u.DistanceTo(x.Unit), x.Look.Cover, 1, new(1, x.Unit.IsVehicle ? 0 : x.Unit.Strength * 0.4, 2, x.Unit.IsVehicle ? 0.4 : 0.2))).ToList();
            if (targets.Count == 0 || await _players[u.Side].ChooseTarget(this, u, targets) is not { } target) return false;
            _strikes.Add(new() { Caller = u, Target = target });
            await Say(EventKind.Fire, $"{u.Name} calls an air strike on {target.Name}.", u, target);
        }
        else
        {
            var at = await _players[u.Side].ChoosePoint(this, u, answer == 2);
            if (!Sees(u, at)) throw new InvalidOperationException($"{u.Name} cannot see {at}.");
            _barrages.Add(new() { Caller = u, At = at, Smoke = answer == 2 });
            await Say(EventKind.Fire, $"{u.Name} calls {(answer == 2 ? "smoke" : "a barrage")}.", u);
        }
        u.Calls--;
        return true;
    }

    /// <summary>What happens before the first order of a turn: smoke drifts, intelligence is used, and barrages and aircraft may arrive.</summary>
    private async Task StartOfTurn()
    {
        // Smoke drifts and clears
        foreach (var smoke in Field.Terrain.Where(t => t.Type == TerrainType.Smoke).ToList())
        {
            var roll = Dice.D6();
            if (roll > 3) continue;
            Field.Terrain.Remove(smoke);
            if (roll > 1) Field.Terrain.Add(Cloud(Geo.Centroid(smoke.Shape) + Vec2.FromAngle(Dice.Pick(24) * Math.PI / 12, Dice.D6())));
        }

        foreach (var side in new[] { 0, 1 })
            if (Turn > 1 && !_intelligence[side] && _firstDie is null && UnitsOf(side).FirstOrDefault(u => u.OnTable && u.Has(Rules.Intelligence)) is { } spy &&
                await _players[side].Choose(this, spy, Question.Intelligence, ["Wait", "Use the intelligence now"]) == 1)
            {
                _intelligence[side] = true;
                var roll = Dice.D6() + (spy.Quality == Quality.Veteran ? 1 : spy.Quality == Quality.Inexperienced ? -1 : 0);
                if (roll >= 4) _firstDie = side;
                await Say(EventKind.Info, roll >= 4 ? $"{spy.Name}: good intelligence. {SideName(side)} acts first." : $"{spy.Name}: the intelligence is worthless.", spy);
            }

        foreach (var b in _barrages.ToList())
        {
            var side = b.Caller.Side;
            var roll = Dice.D6();
            if (Armies[side].Has(Rules.MassedBatteries) || Armies[side].Has(Rules.ArtillerySupport)) roll = Math.Max(roll, Dice.D6());
            else if (roll <= 3 && Armies[side].Has(Rules.InterAlliedSupport)) roll = Dice.D6();
            if (roll is 2 or 3)
            {
                await Say(EventKind.Info, $"The {(b.Smoke ? "smoke" : "barrage")} is delayed ({roll}).");
                // The caller may correct the aim by up to 12"
                var near = UnitsOf(1 - side).Where(e => e.OnTable && e.Position.DistanceTo(b.At) <= 12).Select(e => e.Position).OrderByDescending(p => UnitsOf(1 - side).Count(e => e.OnTable && e.DistanceTo(p) <= 8) - 2 * UnitsOf(side).Count(f => f.OnTable && f.DistanceTo(p) <= 10)).ToList();
                if (!b.Smoke && near.Count > 0) b.At = near[0];
                continue;
            }
            if (roll == 1)
            {
                var to = b.At + Vec2.FromAngle(Dice.Pick(24) * Math.PI / 12, Dice.D6() + Dice.D6() + Dice.D6());
                b.At = new(Math.Clamp(to.X, 0, Field.Width), Math.Clamp(to.Y, 0, Field.Height));
                await Say(EventKind.Info, "The shells fall far from the mark.");
            }
            _barrages.Remove(b);
            if (b.Smoke) { Field.Terrain.Add(Cloud(b.At)); await Say(EventKind.Info, "A smoke screen lands."); }
            else await Shell(b);
        }

        foreach (var s in _strikes.ToList()) await FlyIn(s);
    }

    /// <summary>A new smoke screen.</summary>
    private static Terrain Cloud(Vec2 at)
    {
        var d = Terrain.Defaults(TerrainType.Smoke);
        return new()
        {
            Name = "Smoke", Type = TerrainType.Smoke, Shape = [.. Enumerable.Range(0, 16).Select(i => at + Vec2.FromAngle(i * Math.PI / 8, 6))],
            Cover = d.Cover, Sight = d.Sight, Ground = d.Ground
        };
    }

    /// <summary>A barrage lands: every unit near the mark, friend or enemy, is pinned or hit.</summary>
    private async Task Shell(Barrage b)
    {
        await Say(EventKind.Fire, "The barrage lands.");
        using var blame = Blame(b.Caller, LossCause.Shooting);
        foreach (var u in Units.Where(u => u.OnTable).ToList())
        {
            if (u.Destroyed || !u.OnTable || u.DistanceTo(b.At) > Dice.D6() + 6) continue;
            await FirstFire(u);
            if (!u.IsVehicle && u.Order is null && !u.Has(Rules.Spotter) && await _players[u.Side].ReactToFire(this, u, b.Caller)) u.Order = Order.Down;
            if (Dice.D6() == 6) await Land(b.Caller, u, "HeavyHowitzer");
            else
            {
                AddPins(u, Dice.D3(), attack: true, rolled: true);
                await Say(EventKind.Damage, $"{u.Name} is pinned by the barrage.", u);
                await CheckRout(u);
            }
        }
    }

    /// <summary>A shell or bomb that hits its target for certain, from above.</summary>
    private async Task Land(Unit caller, Unit target, string weapon)
    {
        var v = new Volley();
        FireWeapon(caller, target, new(WeaponChart.Find(weapon)!, null, null, target.Position), new(100, true, null), 1, false, new(true, Cover.None), v, sure: true);
        // Shells from the sky do not range in the caller's own weapon
        caller.RangedIn = null;
        await Resolve(caller, target, v, target.Strength);
    }

    /// <summary>An air strike arrives, waits or goes wrong; flak may drive it off before it attacks.</summary>
    private async Task FlyIn(Strike s)
    {
        var side = s.Caller.Side;
        if (!s.Target.OnTable)
        {
            if (UnitsOf(1 - side).Where(e => e.OnTable && s.Caller.OnTable && Look(s.Caller, e).Visible).MinBy(e => e.DistanceTo(s.Target.Position)) is not { } next) { _strikes.Remove(s); return; }
            s.Target = next;
        }
        var roll = Dice.D6();
        if (roll is 2 or 3) { await Say(EventKind.Info, $"No aircraft yet ({roll})."); return; }
        _strikes.Remove(s);
        using var blame = Blame(s.Caller, LossCause.Shooting);
        var target = s.Target;
        if (roll == 1)
        {
            // The pilot mistakes his target: the opponent points him at somebody else
            if (UnitsOf(side).Where(f => f.OnTable && f.DistanceTo(target) <= 12 && !f.Has(Rules.Spotter)).MaxBy(f => f.Points) is not { } wrong)
            {
                AddPins(target, Dice.D3(), attack: true, rolled: true);
                await Say(EventKind.Fire, $"The aircraft flies by; {target.Name} is pinned.", s.Caller, target);
                await CheckRout(target);
                return;
            }
            target = wrong;
        }
        await Say(EventKind.Fire, $"Aircraft attack {target.Name}!", s.Caller, target);

        // Flak on both sides opens fire; the pilot's own side usually holds back in time
        var from = target.Position + Vec2.FromAngle(Dice.Pick(24) * Math.PI / 12, 18);
        var hits = 0;
        foreach (var f in Units.Where(f => f.OnTable && f.Order != Order.Down && (f.Has(Rules.Flak) || f.IsVehicle && f.Guns.Any(g => g.Mount == Mount.Pintle && g.Weapon.MachineGun))).ToList())
        {
            if (f.Side == side && Dice.D6() >= f.Quality switch { Quality.Inexperienced => 4, Quality.Regular => 3, _ => 2 }) continue;
            var guns = f.Guns.Where(g => (f.Has(Rules.Flak) || g.Mount == Mount.Pintle && g.Weapon.MachineGun) && !g.Weapon.Howitzer && !g.Weapon.Mortar && Math.Min(f.DistanceTo(from), f.DistanceTo(target)) <= g.Weapon.Range).ToList();
            var scored = 0;
            foreach (var g in guns)
                for (var i = 0; i < Shots(f, g.Weapon); i++)
                    if (Dice.D6() >= (f.Pins > 0 ? 6 : 5)) scored += g.Weapon.He > 0 ? HeTable.RollBuildingHits(g.Weapon.He, Dice) : 1;
            hits += scored;
            if (guns.Count > 0) await Say(EventKind.Fire, $"{f.Name} fires at the aircraft: {Count(scored, "hit")}.", f);
        }
        if (hits >= (Armies[side].Has(Rules.FlyingTank) ? 5 : 3)) { await Say(EventKind.Info, "The aircraft is driven off."); return; }

        foreach (var u in Units.Where(u => u.OnTable && u.DistanceTo(target) <= 6).ToList())
        {
            AddPins(u, Dice.D3(), attack: true, rolled: true);
            if (u != target) await CheckRout(u);
        }
        await FirstFire(target);
        var kind = Dice.D6();
        if (Armies[side].Has(Rules.FlyingTank) && kind >= 4) kind = 5;
        if (kind <= 2)
        {
            var shots = Dice.D6() + Dice.D6();
            await Say(EventKind.Fire, $"A strafing run: {shots} hits on {target.Name}.", s.Caller, target);
            if (target.IsVehicle)
                await DamageVehicle(target, [.. Enumerable.Repeat(new ArmourHit(target.Armoured && !target.Has(Rules.ArmouredAllRound) && !target.Has(Rules.NoTopBonus) ? 3 : 2, 7, true, false), shots)], false);
            else await TakeCasualties(target, Enumerable.Range(0, shots).Count(_ => Dice.D6() is > 1 and var d && d + 2 >= target.WoundOn), target.Strength, false, false);
            if (!target.Destroyed) await CheckRout(target);
        }
        else await Land(s.Caller, target, kind <= 4 ? "MediumHowitzer" : "HeavyHowitzer");
    }

    /// <summary>Some scenarios open with a bombardment of the units already on the table.</summary>
    private async Task Bombard()
    {
        var s = Field.Scenario;
        if (!s.Bombardment) return;
        for (var side = 0; side < 2; side++)
        {
            if (s.OneSided && side != s.Attacker) continue;
            if (Dice.D6() == 1) { await Say(EventKind.Info, $"{SideName(side)}'s bombardment does not come."); continue; }
            await Say(EventKind.Fire, $"{SideName(side)}'s bombardment falls on the enemy positions.");
            var caller = UnitsOf(side).First();
            using var blame = Blame(caller, LossCause.Other);
            foreach (var u in UnitsOf(1 - side).Where(u => u.OnTable).ToList())
            {
                var roll = Dice.D6();
                if (roll == 1) continue;
                AddPins(u, roll <= 3 ? 1 : 2, attack: true);
                if (roll < 6 || u == Hunted()) continue;
                if (u.IsVehicle) await DamageVehicle(u, [new(u.Armoured ? 4 : 3, 7, true, false)], false);
                else if (Dice.D6() is > 1 and var d && d + 3 >= u.WoundOn)
                {
                    await Say(EventKind.Damage, $"{u.Name} loses a man to the bombardment.", u);
                    await TakeCasualties(u, 1, u.Strength, false, false);
                }
            }
        }
    }
}
