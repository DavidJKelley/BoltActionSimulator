namespace BoltAction.Core;

/// <summary>Whether something can be seen, and the cover it has.</summary>
public readonly record struct SightLine(bool Visible, Cover Cover);

/// <summary>Line of sight, cover, shooting, and what hits do to men and vehicles.</summary>
public sealed partial class Game
{
    /// <summary>A weapon about to fire: a man's, or a gun.</summary>
    private sealed record Source(Weapon Weapon, Figure? Man, Gun? Gun, Vec2 From)
    {
        /// <summary>A vehicle's main gun, or an artillery piece itself.</summary>
        public bool Main(Unit u) => Gun is { Mount: not Mount.Coaxial and not Mount.Pintle } && !Weapon.MachineGun && u.Guns.Find(g => !g.Weapon.MachineGun) == Gun;
    }

    /// <summary>How a weapon can engage a target.</summary>
    private readonly record struct Aim(double Distance, bool Indirect, Unit? Spotter);

    // ======================================================================== Line of sight and cover

    /// <summary>What one unit sees of another: whether any of it is visible, and the save its surroundings give.</summary>
    public SightLine Look(Unit from, Unit to, bool quick = false)
    {
        if (quick) return Line(from.NearestPoint(to.Position), to.NearestPoint(from.Position), from, to);
        int seen = 0, soft = 0, hard = 0, total = 0;
        foreach (var p in to.TargetPoints())
        {
            total++;
            var end = to.Building is null ? p : to.NearestPoint(from.Position);
            var line = Line(from.NearestPoint(end), end, from, to);
            if (!line.Visible) { hard++; continue; }
            seen++;
            if (line.Cover == Cover.Hard) hard++;
            if (line.Cover == Cover.Soft) soft++;
        }
        if (seen == 0) return new(false, Cover.None);
        // A unit has cover when at least half of it does.
        var cover = hard * 2 >= total ? Cover.Hard : (hard + soft) * 2 >= total ? Cover.Soft : Cover.None;
        return new(true, cover);
    }

    /// <summary>Friends so close to the line of fire that some men cannot shoot past them.</summary>
    private List<Unit> InTheWay(Unit u, Unit target) => UnitsOf(u.Side).Where(f => f != u && f != target && f.OnTable && f.Building is null &&
        Geo.DistanceToSegment(f.Position, u.Position, target.Position) <= f.Radius + u.Radius + 1).ToList();

    /// <summary>Whether a friend stands so close to the line that this weapon cannot fire past.</summary>
    private static bool Blocked(Vec2 from, Vec2 to, List<Unit> friends, Weapon w) => friends.Any(f =>
        !(f.Closed && !w.Heavy) && (f.IsVehicle ? Geo.Intersects(f.Hull, from, to) || f.Hull.Any(c => Geo.DistanceToSegment(c, from, to) < 1)
            : Enumerable.Range(0, f.Figures.Count).Any(i => Geo.DistanceToSegment(f.FigureAt(i), from, to) < 1)));

    /// <summary>Follows a line over the table: terrain can block it or give cover, and so can units in between.</summary>
    private SightLine Line(Vec2 a, Vec2 b, Unit from, Unit to)
    {
        var cover = to.Building?.Cover ?? Cover.None;
        foreach (var t in Field.Terrain)
        {
            if (t == from.Building || t == to.Building || t.Cover == Cover.None && t.Sight == Sight.Open || !t.Touches(a, b)) continue;
            switch (t.Sight)
            {
                case Sight.Blocks: return new(false, Cover.None);
                case Sight.Dense:
                    bool aIn = t.Contains(a), bIn = t.Contains(b);
                    if (!aIn && !bIn) return new(false, Cover.None);
                    // Men at the edge fire out freely; from deeper inside, the terrain hampers their fire as well.
                    if (bIn || !NearEdge(t, a, b)) cover = Max(cover, t.Cover);
                    break;
                default:
                    var inside = t.Contains(b);
                    if (!inside && (t.Contains(a) || Geo.Distance(t.Shape, a) <= 1.5 && Geo.Distance(t.Shape, b) > 1.5)) break;
                    cover = Max(cover, t.Cover);
                    break;
            }
        }
        if (cover != Cover.Hard)
            foreach (var u in Units)
            {
                if (u == from || u == to || !u.OnTable || u.Building is not null || Geo.DistanceToSegment(u.Position, a, b) > u.Radius) continue;
                var between = u.IsVehicle ? Geo.Intersects(u.Hull, a, b)
                    : Enumerable.Range(0, u.Figures.Count).Any(i => Geo.DistanceToSegment(u.FigureAt(i), a, b) < 0.5);
                if (between) cover = Max(cover, u.IsVehicle && u.Armoured ? Cover.Hard : Cover.Soft);
            }
        return new(true, cover);
    }

    /// <summary>Whether a point inside terrain is close enough to its edge to look out.</summary>
    private static bool NearEdge(Terrain t, Vec2 inside, Vec2 towards)
    {
        var d = towards - inside;
        return d.Length <= 1.5 || !t.Contains(inside + d * (1.5 / d.Length));
    }

    /// <summary>The better of two kinds of cover.</summary>
    private static Cover Max(Cover a, Cover b) => a > b ? a : b;

    /// <summary>Whether a target lies within 45 degrees either side of a heading relative to the unit's front.</summary>
    private static bool InArc(Unit u, double relative, Unit target)
    {
        var to = target.NearestPoint(u.Position) - u.Position;
        return to.Length < 0.1 || Geo.AngleBetween(u.Facing + relative, to.Angle) <= Math.PI / 4 + 1e-6;
    }

    // ======================================================================== Who can fire at what

    /// <summary>The weapons a unit brings to bear on a target, with the ammunition that suits it.</summary>
    private IEnumerable<Source> Sources(Unit u, Unit target, bool advancing)
    {
        if (u.Has(Rules.Medic) && !u.IsVehicle || u.OnMotorcycles && advancing) yield break;
        for (var i = 0; i < u.Figures.Count; i++)
            if (u.Figures[i].Weapon is { } w && !u.IsVehicle)
            {
                if (u.OnHorses) { if (w.Id is not ("Pistol" or "CavalryCarbine") || u.Has(Rules.Lances)) continue; w = Pistol; }
                // The scope takes a steady aim
                else if (w.Sniper && (advancing || target.DistanceTo(u) < w.MinRange)) w = Rifle;
                yield return new(w, u.Figures[i], null, u.FigureAt(i));
            }
        foreach (var g in u.Guns) yield return new(Load(u, g, target), null, g, u.Position);
    }

    private static readonly Weapon Rifle = WeaponChart.Find("Rifle")!, Pistol = WeaponChart.Find("Pistol")!, LightHowitzer = WeaponChart.Find("LightHowitzer")!;
    /// <summary>Anti-tank guns with the Littlejohn adaptor: more penetration and no shell.</summary>
    private static readonly Dictionary<Weapon, Weapon> Tapered = WeaponChart.All.Where(w => w.AntiTankGun).ToDictionary(w => w, w => w with { Pen = 5, He = 0 });
    /// <summary>Anti-tank guns with a stick grenade: a shaped charge at half the range.</summary>
    private static readonly Dictionary<Weapon, Weapon> Stick = WeaponChart.All.Where(w => w.AntiTankGun).ToDictionary(w => w, w => w with { Pen = 6, He = 0, ShapedCharge = true, Range = w.Range / 2, AntiTankGun = false });
    /// <summary>Anti-tank rounds that some howitzers carry, by the rule that gives them.</summary>
    private static readonly (string Rule, Weapon Shell)[] Shells =
    [
        (Rules.AntiTankShellSuperHeavy, WeaponChart.Find("SuperHeavyAntiTankGun")!), (Rules.AntiTankShellHeavy, WeaponChart.Find("HeavyAntiTankGun")!),
        (Rules.AntiTankShellMedium, WeaponChart.Find("MediumAntiTankGun")!), (Rules.AntiTankShellLight, WeaponChart.Find("LightAntiTankGun")!),
        (Rules.AntiTankShellLowVelocity, WeaponChart.Find("LowVelocityAntiTankGun")!)
    ];

    /// <summary>The round a gun fires at this target. Some guns have a better one against armour or against men.</summary>
    private static Weapon Load(Unit u, Gun g, Unit target)
    {
        var w = g.Weapon;
        if (target.IsVehicle && target.Armoured)
        {
            if (w.Howitzer && u.SpecialRules.Count > 0)
                foreach (var (rule, shell) in Shells)
                    if (u.Has(rule) && target.DistanceTo(u) <= shell.Range) return shell;
            if (w.AntiTankGun && u.Has(Rules.Stielgranate) && w.Pen < 6 && target.DistanceTo(u) <= w.Range / 2) return Stick.GetValueOrDefault(w, w);
        }
        else if (w.AntiTankGun && u.Has(Rules.AlsoLightHowitzer) && !target.IsVehicle) return LightHowitzer;
        return w.AntiTankGun && u.Has(Rules.Littlejohn) && !g.Worn ? Tapered.GetValueOrDefault(w, w) : w;
    }

    /// <summary>The unit fires at men who are charging it: distance does not matter.</summary>
    private bool _charged;

    /// <summary>Whether this weapon can fire at the target now, and how.</summary>
    private Aim? AimAt(Unit u, Source s, Unit target, bool advancing, SightLine look, List<Unit> friends)
    {
        var w = s.Weapon;
        var from = u.Building is null ? s.From : u.NearestPoint(target.Position);
        var distance = target.DistanceTo(from);

        if (target.IsVehicle && target.Closed && !w.Heavy && !target.Has(Rules.OpenToPins)) return null;
        if (w.Fixed && !u.IsVehicle && u.MovedThisTurn) return null;
        if (!InMountArc(u, s, target)) return null;

        if (!w.Mortar && look.Visible && (_charged || distance <= w.Range && distance >= w.MinRange) && !Blocked(from, target.NearestPoint(from), friends, w))
            return new(_charged ? Math.Min(distance, w.Range) : distance, false, null);
        if (!(w.Mortar || w.Howitzer)) return null;

        double min = w.Mortar ? w.MinRange : w.IndirectMin, max = w.Mortar ? w.Range : w.IndirectMax;
        if (_charged && w.Mortar && look.Visible) return new(distance, true, null);
        if (distance < min || distance > max || u.MovedThisTurn || advancing || u.Order == Order.Ambush || u.Building is not null) return null;
        if (w.MultipleLauncher && UnitsOf(u.Side).Any(f => f.OnTable && f.DistanceTo(target) <= 6)) return null;
        if (look.Visible) return new(distance, true, null);
        if (u.Quality == Quality.Inexperienced) return null;
        // Zeroed in, it needs nobody's eyes until the target or the gun moves
        if (u.RangedIn is { Needs: 2 } r && r.Target == target && r.TargetAt.DistanceTo(target.Position) < 2 && r.From == u.Position) return new(distance, true, r.Spotter);
        var spotter = UnitsOf(u.Side).Where(o => o != u && (o.SpotterFor == u || o.IsObserver) && (o.Directed is null || o.Directed == u) &&
            (o.OnTable || o.Place == Place.Aboard) && Look(o.Transport ?? o, target).Visible).MaxBy(o => (o == u.RangedIn?.Spotter ? 2 : 0) + (o.SpotterFor == u ? 1 : 0));
        return spotter is null ? null : new(distance, true, spotter);
    }

    /// <summary>Whether two of a vehicle's weapons cannot both fire in one turn.</summary>
    private static bool Clash(Unit u, Gun a, Gun b)
    {
        if (!u.IsVehicle || a == b) return false;
        bool Main(Gun g) => g.Mount == Mount.Turret && !g.Weapon.MachineGun;
        return u.IsTransport && u.Riders.Count == 0 ||
            a.InTurret && b.InTurret && (u.Has(Rules.OneManTurret) || u.Has(Rules.BusyTurret)) ||
            a.Mount == Mount.Coaxial && Main(b) || b.Mount == Mount.Coaxial && Main(a) ||
            u.Has(Rules.CrewCarriedMg) && a.Weapon.MachineGun != b.Weapon.MachineGun ||
            u.Has(Rules.OneFlamethrower) && a.Weapon.Flamethrower && b.Weapon.Flamethrower;
    }

    /// <summary>The weapons that fire at a target. Of weapons that exclude each other, the more useful one is used.</summary>
    private List<(Source Src, Aim Aim)> Engage(Unit u, Unit target, bool advancing, SightLine look, ICollection<Gun>? fired)
    {
        var friends = InTheWay(u, target);
        var list = new List<(Source Src, Aim Aim)>();
        foreach (var s in Sources(u, target, advancing))
        {
            if (s.Gun is { } gun && (fired is not null && fired.Any(f => f == gun || Clash(u, f, gun)) || s.Weapon.MachineGun && u.Has(Rules.PassengerMg) && u.Riders.Count == 0)) continue;
            if (AimAt(u, s, target, advancing, look, friends) is { } aim) list.Add((s, aim));
        }
        if (!u.IsVehicle || list.Count < 2) return list;
        double Value((Source Src, Aim Aim) x)
        {
            var w = x.Src.Weapon;
            var hit = Chance(ScoreToHit(u, x.Src, target, x.Aim, advancing));
            if (target.IsVehicle && target.Armoured) return hit * Shots(u, w) * Math.Clamp(7 + ArmourPen(u, x.Src, target, x.Aim, out _) - target.DamageValue, 0.01, 6);
            var men = w.He > 0 ? target.IsVehicle ? 1 : Math.Min(target.Strength, 1 + w.He * 1.5) : w.Flamethrower ? 4 : Shots(u, w);
            return hit * men * Chance(Math.Max(2, target.WoundOn - Math.Max(w.Pen, w.He)));
        }
        var chosen = new List<(Source Src, Aim Aim)>();
        foreach (var x in list.OrderByDescending(Value))
            if (chosen.All(c => !Clash(u, c.Src.Gun!, x.Src.Gun!))) chosen.Add(x);
        return chosen;
    }

    /// <summary>Whether the weapon's mount lets it point at the target.</summary>
    private static bool InMountArc(Unit u, Source s, Unit target)
    {
        if (u.Building is not null) return true;
        if (!u.IsVehicle) return !s.Weapon.Fixed || u.Has(Rules.RotatingPlatform) || InArc(u, 0, target);
        var g = s.Gun!;
        if (g.JammedAt is { } jam) return InArc(u, jam, target);
        return g.Mount is Mount.Turret or Mount.Coaxial or Mount.Pintle || g.Arcs.Any(a => InArc(u, a, target));
    }

    /// <summary>The unit's possible targets with the expected result of firing at each.</summary>
    public List<TargetOption> Targets(Unit u, bool advancing) => Targets(u, advancing, null);

    /// <summary>The targets left for the weapons of a vehicle that have not fired yet.</summary>
    private List<TargetOption> Targets(Unit u, bool advancing, HashSet<Gun>? fired)
    {
        var list = new List<TargetOption>();
        if (!u.Weapons.Any() && u.Figures.All(f => f.Extra is null)) return list;
        foreach (var e in UnitsOf(1 - u.Side).Where(e => e.OnTable))
        {
            var look = Look(u, e);
            var weapons = Engage(u, e, advancing, look, fired);
            var count = weapons.Count + LooseExtras(u, e, look).Count;
            if (count > 0) list.Add(new(e, u.DistanceTo(e), look.Cover, count, ForecastShot(u, e, advancing, fired, look, weapons)));
        }
        return list;
    }

    /// <summary>Men who would use their one-shot anti-tank weapon: only against vehicles and buildings.</summary>
    private static List<(Figure Man, double Distance)> LooseExtras(Unit u, Unit target, SightLine look)
    {
        var list = new List<(Figure, double)>();
        if (!look.Visible || u.Mounted && !u.OnBicycles || !(target.IsVehicle || target.Building is not null)) return list;
        for (var i = 0; i < u.Figures.Count; i++)
            if (u.Figures[i].Extra is { } x && !(x.Dog && (!target.IsVehicle || target.MovedThisTurn)))
            {
                var d = target.DistanceTo(u.Building is null ? u.FigureAt(i) : u.NearestPoint(target.Position));
                if (d <= x.Range) list.Add((u.Figures[i], d));
            }
        return list;
    }

    // ======================================================================== The numbers

    /// <summary>The D6 score a weapon needs to hit, with everything that makes it harder or easier. 7 or more takes a six and another six.</summary>
    private int ScoreToHit(Unit u, Source s, Unit target, Aim aim, bool advancing)
    {
        var w = s.Weapon;
        if (w.Dog) return 5;
        if (w.MultipleLauncher) return 6;
        if (aim.Indirect) return RangedInScore(u, target, aim) ?? 6;
        var needs = 4;
        if (aim.Distance <= 6) needs -= 2;
        if (u.Pins > 0) needs++;
        if (u.Quality == Quality.Inexperienced) needs++;
        if (advancing && !(u.IsVehicle && u.Has(Rules.GyroStabilisers) && u.Quality == Quality.Veteran && !w.MachineGun)) needs++;
        if (w.Sniper) needs--;
        if (w.AntiTankGun && target.IsVehicle && !advancing) needs--;
        if (u.ShortHanded(w)) needs++;
        if (u.Has(Rules.NoOptics) && s.Main(u)) needs++;
        if (w.Rifle && u.Order == Order.Ambush && ArmyRule(u, Rules.TrainedHuntsmen)) needs--;
        return Math.Max(2, needs);
    }

    /// <summary>The score an indirect weapon has worked its way down to; null when it starts anew.</summary>
    private static int? RangedInScore(Unit u, Unit target, Aim aim) =>
        u.RangedIn is { } r && r.Target == target && r.TargetAt.DistanceTo(target.Position) < 2 && r.From == u.Position && r.Spotter == aim.Spotter ? r.Needs : null;

    /// <summary>The chance to roll a score on a D6.</summary>
    private static double Chance(int needs) => needs > 6 ? 1 / 36.0 : (7 - Math.Max(2, needs)) / 6.0;

    /// <summary>Rolls to hit; a score of 7 or more takes a six followed by another six.</summary>
    private bool Hits(int needs, out int d)
    {
        d = Dice.D6();
        return d != 1 && (needs <= 6 ? d >= needs : d == 6 && Dice.D6() == 6);
    }

    /// <summary>How often a weapon fires. Machine guns on vehicles fire half their shots.</summary>
    private int Shots(Unit u, Weapon w)
    {
        var shots = u.IsVehicle && w.MachineGun ? (w.Shots + 1) / 2 : w.Shots;
        if (w.MachineGun && !w.Heavy && (ArmyRule(u, Rules.HitlersBuzzSaw) || ArmyRule(u, Rules.GermanMachineGuns))) shots++;
        return shots;
    }

    /// <summary>Bonus rifle shots from national rules: one per three men firing rifles.</summary>
    private int BonusRifleShots(Unit u, int rifles) => !u.IsVehicle && ArmyRule(u, Rules.FireAndManeuver) ? rifles / 3 : 0;

    /// <summary>The D6 score that saves a casualty, or 7 when there is no save.</summary>
    private int SaveScore(Unit target, Cover cover, Weapon w, bool indirect, bool pointBlank, bool shellInBuilding)
    {
        if (w.Flamethrower || w.Sniper || w.Dog || shellInBuilding || indirect) return 7;
        var down = IsDown(target) && !pointBlank;
        var save = cover switch { Cover.Soft => 5, Cover.Hard => 4, _ => 7 };
        if (save < 7)
        {
            if (target.IsCommander && ArmyRule(target, Rules.ComeOnLads)) save++;
            if (target.OnHorses) save++;
            if (target.Has(Rules.Infiltrator) && target.Order is not (Order.Advance or Order.Run)) save--;
        }
        if (down) save = save >= 7 ? 5 : save - 2;
        return Math.Max(2, save);
    }

    /// <summary>Whether a unit hugs the ground. Riders cannot, and a spotter always does.</summary>
    private static bool IsDown(Unit u) => !u.IsVehicle && !u.OnHorses && !u.OnMotorcycles && (u.Order == Order.Down || u.Has(Rules.Spotter));

    /// <summary>The cover a target has against one weapon: a gun shield helps against small arms from the front.</summary>
    private Cover CoverFrom(Unit u, Unit target, SightLine look, Weapon w) =>
        target.Type == UnitType.Artillery && !w.Heavy && target.Has(Rules.GunShield) && InArc(target, 0, u) ? Max(look.Cover, Settings.GunShieldCover) : look.Cover;

    /// <summary>
    /// The men a round template of the given size catches when placed to best effect without touching the firer's friends,
    /// and the other enemy units it clips.
    /// </summary>
    private (int Caught, List<(Unit Unit, int Men)> Clipped) Template(Unit u, Unit target, int size)
    {
        if (target.IsVehicle) return (1, []);
        var reach = size / 2.0 + 0.5 - 1e-6;
        var men = Enumerable.Range(0, target.Figures.Count).Select(target.FigureAt).ToList();
        var centres = new List<Vec2>(men);
        for (var i = 0; i < men.Count; i++)
            for (var j = i + 1; j < men.Count; j++)
            {
                if (men[i].DistanceTo(men[j]) > size + 1) continue;
                centres.Add((men[i] + men[j]) * 0.5);
                for (var k = j + 1; k < men.Count; k++)
                    if (men[k].DistanceTo(men[i]) <= size + 1) centres.Add((men[i] + men[j] + men[k]) * (1 / 3.0));
            }
        var friends = UnitsOf(u.Side).Where(f => f.OnTable && f != u && f.Building is null && f.Position.DistanceTo(target.Position) < f.Radius + target.Radius + size).ToList();
        var best = (Count: 0, At: target.Position);
        foreach (var c in centres)
        {
            var count = men.Count(m => m.DistanceTo(c) < reach);
            if (count > best.Count && friends.All(f => f.DistanceTo(c) >= reach)) best = (count, c);
        }
        if (best.Count == 0) return (1, []);
        var clipped = UnitsOf(target.Side).Where(o => o != target && o.OnTable && !o.IsVehicle && o.Building is null)
            .Select(o => (o, Enumerable.Range(0, o.Figures.Count).Count(i => o.FigureAt(i).DistanceTo(best.At) < reach))).Where(x => x.Item2 > 0).ToList();
        return (best.Count, clipped);
    }

    /// <summary>The bonus for hitting a vehicle's side (+1) or rear (+2); indirect fire hits the top (+1).</summary>
    private static int FacingBonus(Vec2 from, Unit vehicle, bool indirect)
    {
        if (indirect) return 1;
        var a = Geo.AngleBetween(vehicle.Facing, (from - vehicle.Position).Angle);
        return a <= Math.PI / 4 ? 0 : a >= Math.PI * 3 / 4 ? 2 : 1;
    }

    /// <summary>What is added to the damage roll against a vehicle.</summary>
    private static int ArmourPen(Unit u, Source s, Unit vehicle, Aim aim, out bool shell)
    {
        var w = s.Weapon;
        shell = w.He > 0 && w.Pen == 0;
        var pen = shell ? HeTable.Pen(w.He) : w.Pen;
        if (w.Dog) return pen;
        if (shell && w.Howitzer && u.Has(Rules.BigShell)) pen = 5;
        if (u.Has(Rules.PanzerAce) && s.Main(u)) pen++;
        var top = aim.Indirect || w.Flamethrower;
        var facing = FacingBonus(u.Position, vehicle, false);
        if (vehicle.SoftSkin) return !w.Heavy && facing == 0 && vehicle.Has(Rules.FrontalPlating) ? -10 : pen;

        if (vehicle.Has(Rules.ArmouredAllRound)) { }
        else if (top) pen += vehicle.Has(Rules.NoTopBonus) ? 0 : 1;
        else if (facing == 0) pen -= vehicle.Has(Rules.ReinforcedFrontArmour) ? 1 : 0;
        else if (vehicle.Has(Rules.NoTopBonus)) pen += facing == 2 ? 1 : 0;
        else
        {
            pen += facing == 2 && vehicle.Has(Rules.ReinforcedRearArmour) ? 1 : facing;
            if (vehicle.Has(Rules.Vulnerable)) pen++;
            if (facing == 1 && vehicle.Has(Rules.WeakSides)) pen++;
            if (facing == 1 && vehicle.Has(Rules.Schurzen) && (w.ShapedCharge || w.Pen is > 0 and <= 4 || aim.Distance <= 6)) pen--;
        }
        if (w.Flamethrower) return pen;
        if (!aim.Indirect && !w.ShapedCharge)
        {
            if (aim.Distance > w.Range / 2) pen += w.LongPen;
            else if (aim.Distance <= (w.ShortRange > 0 ? w.ShortRange : w.Range / 2)) pen += w.ShortPen + (u.Has(Rules.ImprovedBallistics) && s.Main(u) ? 1 : 0);
        }
        if (!shell && !w.ShapedCharge && aim.Distance <= 6) pen++;
        return pen;
    }

    // ======================================================================== Expected results (used by the computer and shown to the player)

    /// <summary>The average result of a unit's fire at a target from where it stands.</summary>
    public Forecast ForecastShot(Unit u, Unit target, bool advancing) => ForecastShot(u, target, advancing, null);

    private Forecast ForecastShot(Unit u, Unit target, bool advancing, HashSet<Gun>? fired, SightLine? known = null, List<(Source Src, Aim Aim)>? weapons = null)
    {
        var look = known ?? Look(u, target);
        double hits = 0, casualties = 0, pins = 0, survive = 1, noHit = 1;
        var rifles = 0;
        (double Hit, double Kill) rifle = default;
        var down = IsDown(target);

        void Add(Source s, Aim aim, int shots)
        {
            var w = s.Weapon;
            var cover = CoverFrom(u, target, look, w);
            var hit = Chance(ScoreToHit(u, s, target, aim, advancing));
            hits += shots * hit;
            noHit *= Math.Pow(1 - hit, shots);
            if (target.IsVehicle)
            {
                var pen = ArmourPen(u, s, target, aim, out _);
                var save = SaveScore(target, cover, w, aim.Indirect, false, false);
                var through = hit * (save > 6 ? 1 : 1 - Chance(save));
                double kill = 0, harm = 0;
                for (var d = 2; d <= 6; d++)
                {
                    var over = d + pen - target.DamageValue;
                    if (over < 0) continue;
                    if (target.SoftSkin) { kill += 1 / 6.0; continue; }
                    kill += (over == 0 ? 0.05 : over < 3 ? 0.55 : 0.8) / 6;
                    harm += 1 / 6.0;
                }
                survive *= Math.Pow(1 - through * kill, shots);
                pins += shots * through * harm;
                return;
            }
            var size = Math.Max(ShellSize(w), HeInBuilding(w, target));
            if (size > 0)
            {
                var inside = target.Building is not null;
                var caught = (inside ? HeTable.AverageBuildingHits(size) : Math.Min(Template(u, target, size).Caught, target.Strength)) * (down ? 0.6 : 1);
                var save = SaveScore(target, cover, w, aim.Indirect, aim.Distance <= 6, inside);
                var wound = Chance(Math.Max(2, target.WoundOn - HeTable.Pen(size)));
                if (w.Huge) wound = 1 - (1 - wound) * (1 - wound);
                casualties += shots * hit * caught * wound * (save > 6 ? 1 : 1 - Chance(save));
                pins += (HeTable.AveragePins(size) - 1) * hit;
                return;
            }
            if (w.Flamethrower)
            {
                casualties += hit * (3.5 + (u.IsVehicle ? Settings.VehicleFlamethrowerBonusHits : 0)) * Chance(Math.Max(2, target.WoundOn - w.Pen));
                pins += 2 * hit;
                survive *= 1 - hit * (1 - ChanceAtMost(Math.Max(2, MoraleValue(target) - 3)));
                return;
            }
            var saves = SaveScore(target, cover, w, false, aim.Distance <= 6, false);
            var dead = hit * Chance(Math.Max(2, target.WoundOn - w.Pen)) * (saves > 6 ? 1 : 1 - Chance(saves));
            casualties += shots * dead;
            if (w.Rifle) { rifles++; rifle = (hit, dead); }
        }

        var extras = LooseExtras(u, target, look);
        foreach (var (src, aim) in weapons ?? Engage(u, target, advancing, look, fired))
            if (src.Man is null || extras.All(x => x.Man != src.Man)) Add(src, aim, Shots(u, src.Weapon));
        foreach (var x in extras) Add(new(x.Man.Extra!, x.Man, null, u.Position), new(x.Distance, false, null), 1);
        var bonus = BonusRifleShots(u, rifles);
        hits += bonus * rifle.Hit;
        casualties += bonus * rifle.Kill;

        if (hits <= 0) return Forecast.None;
        pins += 1 - noHit;
        if (target.IsVehicle) return new(hits, 0, pins, 1 - survive);
        casualties = Math.Min(casualties, target.Strength);
        // Losing half its men forces a morale check
        var share = casualties / Math.Max(1, target.Strength);
        var wiped = share >= 0.95 ? 0.6 : share >= 0.4 ? 0.35 * (1 - ChanceAtMost(MoraleValue(target))) : 0;
        return new(hits, casualties, pins, 1 - survive * (1 - wiped));
    }

    /// <summary>The template of a weapon's shell; the very largest shells count as size 5.</summary>
    private static int ShellSize(Weapon w) => w.Huge ? 5 : w.He;

    /// <summary>Shaped charges act as a 2" HE shell against a unit in a building.</summary>
    private static int HeInBuilding(Weapon w, Unit target) => target.Building is not null && w.ShapedCharge ? 2 : 0;

    // ======================================================================== Firing

    /// <summary>Lets a unit fire: men at one target, a vehicle's weapons at one target after another.</summary>
    private async Task FirePhase(Unit u, bool advancing)
    {
        if (!u.Weapons.Any() && u.Figures.All(f => f.Extra is null) || u.NeedsReload) return;
        if (u.IsVehicle && u.Closed && u.Guns.Any(g => g.Mount == Mount.Pintle) && Targets(u, advancing, null).Count > 0 &&
            await _players[u.Side].Choose(this, u, Question.Pintle, ["Keep the hatches shut", "Man the pintle weapon"]) == 1) u.Exposed = true;
        var fired = new HashSet<Gun>();
        if (u.IsVehicle && u.Closed) foreach (var g in u.Guns.Where(g => g.Mount == Mount.Pintle)) fired.Add(g);
        var shots = 0;
        while (u.OnTable && u.Order is Order.Fire or Order.Advance)
        {
            var targets = Targets(u, advancing, fired);
            if (targets.Count == 0)
            {
                if (shots == 0) await Say(EventKind.Fire, $"{u.Name} has no target.", u);
                return;
            }
            var target = await _players[u.Side].ChooseTarget(this, u, targets);
            if (target is null) return;
            if (targets.All(t => t.Target != target)) throw new InvalidOperationException($"{u.Name} cannot fire at {target.Name}.");
            shots++;
            await Shoot(u, target, advancing, fired);
            if (!u.IsVehicle) return;
        }
    }

    /// <summary>The shooting procedure: the target reacts, then hits, pins, damage, saves, casualties and morale.</summary>
    internal async Task Shoot(Unit u, Unit target, bool advancing, HashSet<Gun>? fired = null)
    {
        using var blame = Blame(u, LossCause.Shooting);
        await Say(EventKind.Fire, $"{u.Name} fires at {target.Name}.", u, target);
        await FirstFire(target);
        u.LastFired = Turn;

        // Weapons are committed before the target reacts
        var look = Look(u, target);
        var extras = LooseExtras(u, target, look).Select(x => x.Man).ToList();
        var sources = Engage(u, target, advancing, look, fired).Select(x => x.Src).Where(s => s.Man is null || !extras.Contains(s.Man)).ToList();
        foreach (var s in sources) if (s.Gun is not null) fired?.Add(s.Gun);

        if (await Reacts(target, u)) look = Look(u, target);

        var men = target.Strength;
        var volley = new Volley();
        var friends = InTheWay(u, target);
        foreach (var s in sources)
            if (AimAt(u, s, target, advancing, look, friends) is { } aim) FireWeapon(u, target, s, aim, Shots(u, s.Weapon), advancing, look, volley);
        foreach (var m in extras)
        {
            var w = m.Extra!;
            var i = u.Figures.IndexOf(m);
            var d = target.DistanceTo(u.Building is null ? u.FigureAt(i) : u.NearestPoint(target.Position));
            m.Extra = null;
            if (look.Visible && d <= w.Range) FireWeapon(u, target, new(w, m, null, u.Position), new(d, false, null), 1, advancing, look, volley);
        }
        var rifles = sources.Where(s => s.Weapon.Rifle).ToList();
        if (BonusRifleShots(u, rifles.Count) is > 0 and var bonus && AimAt(u, rifles[0], target, advancing, look, friends) is { } rifleAim)
            FireWeapon(u, target, rifles[0], rifleAim, bonus, advancing, look, volley);
        await Resolve(u, target, volley, men);

        // A salvo of rockets falls on everybody near the target
        if (sources.FirstOrDefault(s => s.Weapon.MultipleLauncher) is { } salvo)
        {
            foreach (var other in UnitsOf(target.Side).Where(o => o != target && o.OnTable && o.DistanceTo(target) <= 6).ToList())
            {
                if (other.Destroyed) continue;
                await FirstFire(other);
                await Reacts(other, u);
                if (!other.OnTable) continue;
                var more = new Volley();
                FireWeapon(u, other, salvo, new(u.DistanceTo(other), true, null), 1, advancing, Look(u, other), more);
                if (more.Hits > 0) await Resolve(u, other, more, other.Strength);
            }
            AddPins(u, 1);
            if (salvo.Weapon.SlowReload) u.NeedsReload = true;
        }
        // Mine dogs do not always run at the enemy
        for (var i = 0; i < volley.StrayDogs; i++)
            if (UnitsOf(u.Side).Where(f => f.OnTable && f.IsVehicle && !f.MovedThisTurn).MinBy(f => f.DistanceTo(u)) is { } friend)
            {
                await Say(EventKind.Damage, $"A mine dog runs to {friend.Name} instead.", u, friend);
                await DamageVehicle(friend, [new(3, 7, false, false)], false);
            }

        // Flamethrowers strain their crew and run dry
        if (sources.Any(s => s.Weapon.Flamethrower) && !u.Destroyed)
        {
            AddPins(u, 1);
            foreach (var s in sources.Where(s => s.Weapon.Flamethrower))
                if (Dice.D6() <= (u.Has(Rules.PoorMaintenance) ? 3 : 2))
                {
                    if (s.Man is not null) s.Man.Weapon = null; else u.Guns.Remove(s.Gun!);
                    await Say(EventKind.Fire, $"{u.Name}'s flamethrower is out of fuel.", u);
                }
            await CheckRout(u);
        }
        if (u.Has(Rules.ImprovisedRole)) { AddPins(u, 1); await CheckRout(u); }
    }

    /// <summary>Lets a unit under fire go Down, or drive off if it can. True when it did.</summary>
    private async Task<bool> Reacts(Unit target, Unit from)
    {
        var escapes = target.IsVehicle ? target.Has(Rules.Recce) && target.Riders.All(r => r.Type != UnitType.Artillery) : target.OnHorses || target.OnMotorcycles;
        if (target.Order is not null || target.Side == from.Side || target.Has(Rules.Spotter) || target.IsVehicle && !escapes) return false;
        if (!await _players[target.Side].ReactToFire(this, target, from)) return false;
        if (escapes) await Escape(target, from);
        else
        {
            target.Order = Order.Down;
            await Say(EventKind.Order, $"{target.Name} goes Down.", target);
        }
        return true;
    }

    /// <summary>Some units show what they are made of when they first come under fire.</summary>
    private async Task FirstFire(Unit u)
    {
        if (u.FiredAt) return;
        u.FiredAt = true;
        if (u.IsVehicle) return;
        var militia = u.Has(Rules.MiliziaVolontaria);
        var torn = u.Type == UnitType.Infantry && u.Quality == Quality.Inexperienced && ArmyRule(u, Rules.ConflictingLoyalties);
        if (!militia && !torn) return;
        var roll = Dice.D6();
        if (roll <= (militia ? 2 : 3)) { u.SpecialRules.Add(Rules.Shirkers); await Say(EventKind.Morale, $"{u.Name} turn out to be shirkers.", u); }
        else if (roll >= (militia ? 5 : 4)) { u.SpecialRules.Add(Rules.Fanatics); await Say(EventKind.Morale, $"{u.Name} turn out to be fanatics.", u); }
    }

    /// <summary>One hit on a vehicle: the bonus to the damage roll, the save, whether it strikes the top, and whether a failed roll is taken again.</summary>
    internal readonly record struct ArmourHit(int Pen, int Save, bool Top, bool Again, int Worse = 0);

    /// <summary>The hits scored in one round of shooting, before they are resolved.</summary>
    private sealed class Volley
    {
        /// <summary>How often was fired, and how often that hit.</summary>
        public int Shots, Hits;
        /// <summary>Wounds waiting for a save: the score needed, and whether they came from small arms (a medic can help).</summary>
        public readonly List<(int Save, bool SmallArms, bool Sniper)> Wounds = [];
        /// <summary>Hits on a vehicle.</summary>
        public readonly List<ArmourHit> ArmourHits = [];
        /// <summary>Other units that a template touched.</summary>
        public readonly List<(Unit Unit, int Size, int Hits, bool Indirect)> Clipped = [];
        /// <summary>Men under the templates, still to be capped at the size of the unit.</summary>
        public readonly List<(int Size, int Hits, int Save)> Blasts = [];
        /// <summary>The largest shell, the most hits one shell scored in a building, and the mine dogs that ran the wrong way.</summary>
        public int ShellSize, BuildingHits, StrayDogs;
        /// <summary>A flamethrower hit, a heavy weapon hit, and a hit that could have gone through the armour.</summary>
        public bool Flame, HeavyHit, CanHurt;
    }

    /// <param name="sure">The shell lands on the target whatever the dice say (barrages and air strikes).</param>
    private void FireWeapon(Unit u, Unit target, Source s, Aim aim, int shots, bool advancing, SightLine look, Volley v, bool sure = false)
    {
        var w = s.Weapon;
        var cover = CoverFrom(u, target, look, w);
        var needs = ScoreToHit(u, s, target, aim, advancing);
        var inside = target.Building is not null;
        var pointBlank = aim.Distance <= 6;
        var size = Math.Max(ShellSize(w), HeInBuilding(w, target));
        var scored = false;
        for (var i = 0; i < shots; i++)
        {
            v.Shots++;
            var hit = Hits(needs, out var die) || sure;
            if (die == 1 && w.Dog) v.StrayDogs++;
            if (die == 1 && s.Gun is { } barrel && u.Has(Rules.Littlejohn)) barrel.Worn = true;
            if (!hit) continue;
            v.Hits++;
            scored = true;
            if (target.IsVehicle)
            {
                var pen = ArmourPen(u, s, target, aim, out var shell);
                v.HeavyHit |= w.Heavy;
                v.CanHurt |= 6 + pen >= target.DamageValue;
                if (shell) v.ShellSize = Math.Max(v.ShellSize, size);
                v.Flame |= w.Flamethrower;
                v.ArmourHits.Add(new(pen, SaveScore(target, cover, w, aim.Indirect, false, false), aim.Indirect || w.Flamethrower, w.Huge, u.Has(Rules.PanzerAce) && s.Main(u) ? 1 : 0));
                continue;
            }

            var hits = 1;
            var save = SaveScore(target, cover, w, aim.Indirect, pointBlank, inside && size > 0);
            if (size > 0)
            {
                v.ShellSize = Math.Max(v.ShellSize, size);
                if (inside)
                {
                    hits = HeTable.RollBuildingHits(size, Dice);
                    if (size >= 3) v.BuildingHits = Math.Max(v.BuildingHits, hits);
                }
                else
                {
                    (hits, var clipped) = Template(u, target, size);
                    v.Clipped.AddRange(clipped.Select(c => (c.Unit, size, c.Men, aim.Indirect)));
                }
                v.Blasts.Add((size, hits, save));
                continue;
            }
            if (w.Flamethrower)
            {
                v.Flame = true;
                hits = Dice.D6() + (u.IsVehicle ? Settings.VehicleFlamethrowerBonusHits : 0);
            }
            for (var h = 0; h < hits; h++)
            {
                var d = Dice.D6();
                if (d != 1 && d + w.Pen >= target.WoundOn) v.Wounds.Add((save, !w.Heavy, w.Sniper));
            }
        }
        if (needs > 2 && aim is { Indirect: true, Spotter: { } eyes }) eyes.Directed = u;
        // Indirect fire gets closer each turn that neither side moves, until it hits; then it stays on target.
        if (aim.Indirect && !w.MultipleLauncher) u.RangedIn = (target, target.Position, u.Position, aim.Spotter, scored ? 2 : Math.Max(2, needs - 1));
    }

    /// <summary>Rolls to damage for the men caught by shells: each man once, and half of them when the unit is Down.</summary>
    private void RollBlasts(Unit target, Volley v)
    {
        var left = target.Building is null ? target.Strength : int.MaxValue;
        foreach (var (size, caught, save) in v.Blasts)
        {
            var hits = Math.Min(caught, left);
            left -= hits;
            if (IsDown(target)) hits = (hits + 1) / 2;
            for (var h = 0; h < hits; h++)
                if (Wounds() || size > 4 && Wounds()) v.Wounds.Add((save, false, false));
            bool Wounds() => Dice.D6() is > 1 and var d && d + HeTable.Pen(size) >= target.WoundOn;
        }
    }

    /// <summary>Works out a volley: pins first, then damage, saves and casualties, then morale.</summary>
    private async Task Resolve(Unit u, Unit target, Volley v, int before)
    {
        Records[u].Shots += v.Shots;
        Records[u].Hits += v.Hits;
        if (v.Hits == 0)
        {
            await Say(EventKind.Fire, $"{Count(v.Shots, "shot")}, no hits.", u, target);
            return;
        }

        // Pins come first, before any saves
        var pinned = !target.IsVehicle || !target.Closed || target.Has(Rules.OpenToPins) || v.HeavyHit && (target.Quality != Quality.Veteran || v.CanHurt);
        if (pinned)
        {
            var pins = v.ShellSize > 0 ? HeTable.RollPins(v.ShellSize, Dice) : 1;
            if (v.Flame) pins += Dice.D3();
            var had = target.Pins;
            AddPins(target, pins, attack: true, rolled: v.ShellSize > 0 || v.Flame);
            pins = target.Pins - had;
            if (target.Side != u.Side) Records[u].PinsDealt += pins;
            await Say(EventKind.Fire, $"{Count(v.Shots, "shot")}, {Count(v.Hits, "hit")}: {target.Name} takes {Count(pins, "pin")}.", u, target);
        }
        else await Say(EventKind.Fire, $"{Count(v.Shots, "shot")}, {Count(v.Hits, "hit")}, which {target.Name} shrugs off.", u, target);

        if (target.IsVehicle)
        {
            await DamageVehicle(target, v.ArmourHits, false);
            if (v.Flame && !target.Destroyed && !await PassesMoraleCheck(target, "the flames")) await Destroy(target, $"{target.Name} is abandoned and destroyed.");
            if (!target.Destroyed) await CheckRout(target);
            return;
        }

        RollBlasts(target, v);
        var medic = target.Has(Rules.Medic) || UnitsOf(target.Side).Any(m => m.OnTable && !m.IsVehicle && m.Has(Rules.Medic) && m.DistanceTo(target) <= 6);
        int dead = 0, saved = 0;
        bool sniped = false, sheltered = false;
        foreach (var (save, small, sniper) in v.Wounds)
        {
            var d = save <= 6 ? Dice.D6() : 0;
            if (d > 1 && d >= save) { saved++; sheltered = true; continue; }
            if (medic && small && Dice.D6() >= Settings.MedicRoll) { saved++; continue; }
            dead++;
            sniped |= sniper;
        }
        if (v.Wounds.Count > 0)
            await Say(EventKind.Damage, $"{target.Name}: {Count(v.Wounds.Count, "wound")}, {saved} saved, {Count(Math.Min(dead, before), "casualty", "casualties")}.", target);
        await TakeCasualties(target, dead, before, v.Flame, sniped, sheltered && ArmyRule(target, Rules.BatailleConduite));

        foreach (var (unit, size, hits, indirect) in v.Clipped)
        {
            if (unit.Destroyed) continue;
            var strength = unit.Strength;
            var look = Look(u, unit);
            var blast = new Volley();
            blast.Blasts.Add((size, hits, SaveScore(unit, look.Cover, ClipShell, indirect || !look.Visible, false, false)));
            RollBlasts(unit, blast);
            var lost = blast.Wounds.Count(x => !(x.Save <= 6 && Dice.D6() is > 1 and var d && d >= x.Save));
            AddPins(unit, 1, attack: true);
            await Say(EventKind.Damage, $"The blast also catches {unit.Name}: {Count(lost, "casualty", "casualties")}.", unit);
            await TakeCasualties(unit, lost, strength, false, false);
        }

        if (target.Building is { } b && v.Flame && Dice.D6() >= 4) await SetOnFire(b);
        else if (v.BuildingHits >= Settings.BuildingCollapseHits && target.Building is { } c) await Collapse(c);
    }

    /// <summary>The building burns for the rest of the game: men get out, a gun inside is lost.</summary>
    private async Task SetOnFire(Terrain b)
    {
        var unit = b.Garrison;
        b.Garrison = null;
        if (unit is not null) unit.Building = null;
        b.Ground = Ground.Impassable;
        await Say(EventKind.Damage, $"{b.Name} is on fire.");
        if (unit is null || unit.Destroyed) return;
        if (unit.Type == UnitType.Artillery) { await Destroy(unit, $"{unit.Name} is lost in the fire."); return; }
        var centre = Geo.Centroid(b.Shape);
        Put(unit, Nearest(unit, centre, 24), unit.Facing);
        await Say(EventKind.Move, $"{unit.Name} gets out of the burning building.", unit);
    }

    /// <summary>Stands for the shell when a unit beside the target is saved by its cover.</summary>
    private static readonly Weapon ClipShell = new() { Id = "Shell", Name = "Shell" };

    /// <summary>A number with its noun, as in "1 hit" and "2 hits".</summary>
    private static string Count(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>The building becomes a ruin, and whoever is inside is lost.</summary>
    private async Task Collapse(Terrain b)
    {
        var unit = b.Garrison;
        b.Garrison = null;
        if (unit is not null) unit.Building = null;
        var d = Terrain.Defaults(TerrainType.Ruin);
        (b.Type, b.Cover, b.Sight, b.Ground) = (TerrainType.Ruin, d.Cover, d.Sight, d.Ground);
        await Say(EventKind.Damage, $"{b.Name} collapses.");
        if (unit is not null && !unit.Destroyed) await Destroy(unit, $"{unit.Name} is buried in the rubble.");
    }

    /// <summary>Removes men, then checks for a lost leader, green troops, morale and too many pins.</summary>
    private async Task TakeCasualties(Unit u, int dead, int before, bool flame, bool sniped, bool steadied = false)
    {
        if (dead > 0)
        {
            for (var i = 0; i < dead && u.Figures.Count > 0; i++)
            {
                var leader = u.Figures.FirstOrDefault(f => f.Leader);
                // A sniper picks off the leader; otherwise the least useful man falls.
                var man = sniped && i == 0 && leader is not null ? leader : u.NextToFall();
                if (man.Leader && u.Figures.Count > 1)
                {
                    if (u.Has(Rules.IndependentNco) && Dice.D6() >= 3) await Say(EventKind.Morale, $"Another man takes over {u.Name}.", u);
                    else
                    {
                        u.LeaderLost = true;
                        await Say(EventKind.Morale, $"{u.Name} loses its leader.", u);
                    }
                }
                HandOver(u, man);
            }
            RecordCasualties(u, before - u.Strength);
            if (u.Figures.Count == 0) { await Destroy(u, $"{u.Name} is destroyed."); return; }
            if (!u.Hardened && u.Strength * 2 <= u.StartingStrength && ArmyRule(u, Rules.Sisu))
            {
                u.Hardened = true;
                if (u.Quality == Quality.Veteran) u.MoraleBonus = 1; else u.Quality++;
                await Say(EventKind.Morale, $"Sisu: {u.Name} digs in its heels.", u);
            }
        }

        if (flame || dead > 0 && before - u.Strength >= before * Settings.MoraleCheckCasualtyShare)
            if (!await PassesMoraleCheck(u, flame ? "the flames" : "heavy losses", steadied)) { await Destroy(u, $"{u.Name} breaks and is destroyed.", how: LossCause.Broke); return; }

        if (dead > 0 && u.Has(Rules.Green) && !u.GreenTested)
        {
            u.GreenTested = true;
            var roll = Dice.D6();
            if (roll == 1 && (ArmyRule(u, Rules.SharedKnowledge) || Near(u, Rules.StrictDiscipline, 6))) roll = Dice.D6();
            if (roll == 1)
            {
                AddPins(u, Dice.D6());
                u.Order = Order.Down;
                await Say(EventKind.Morale, $"{u.Name} is green and panics under fire.", u);
            }
            else if (roll == 6 && u.Quality == Quality.Inexperienced)
            {
                u.Quality = Quality.Regular;
                await Say(EventKind.Morale, $"{u.Name} proves itself and becomes Regular.", u);
                if (u.Has(Rules.PartyIndoctrination) && Dice.D6() >= 5) { u.SpecialRules.Add(Rules.Fanatics); await Say(EventKind.Morale, $"{u.Name} turns fanatic.", u); }
            }
        }
        await CheckRout(u);
    }

    /// <summary>Takes a man off the table. In a weapon team, another man takes over the weapon.</summary>
    private static void HandOver(Unit u, Figure man)
    {
        u.Figures.Remove(man);
        if (man.Weapon?.Team != true) return;
        var next = u.Figures.Where(f => f.Weapon is null).FirstOrDefault() ??
            (man.Weapon.Heavy || man.Weapon.Fixed ? u.Figures.OrderBy(f => f.KeepValue).FirstOrDefault() : null);
        if (next is not null) next.Weapon = man.Weapon;
    }

    /// <summary>A unit with as many pins as its morale value breaks.</summary>
    private async Task CheckRout(Unit u)
    {
        if (u.Destroyed || IsFanatic(u)) return;
        if (PinWeight(u) >= u.BaseMorale) await Destroy(u, $"{u.Name} has {u.Pins} pins, breaks and is destroyed.", how: LossCause.Broke, routed: true);
    }

    // ======================================================================== Vehicles

    /// <summary>Rolls for damage for every hit on a vehicle: nothing, superficial, or full damage.</summary>
    internal async Task DamageVehicle(Unit t, List<ArmourHit> hits, bool superficialOnly)
    {
        foreach (var hit in hits)
        {
            if (t.Destroyed) return;
            var d = Dice.D6();
            if (hit.Again && (d == 1 || d + hit.Pen < t.DamageValue)) d = Dice.D6();
            var over = d + hit.Pen - t.DamageValue;
            if (d == 1 || over < 0) continue;
            if (hit.Save <= 6 && Dice.D6() is > 1 and var s && s >= hit.Save) { await Say(EventKind.Damage, $"{t.Name}'s cover saves it from a hit.", t); continue; }
            if (t.SoftSkin) { await Destroy(t, $"{t.Name} is destroyed."); return; }
            var extra = hit.Worse + (hit.Top && t.Open ? 1 : 0) + (t.Guns.Any(g => g.Weapon.Flamethrower) && !t.Has(Rules.NoFlameBonus) ? 1 : 0);
            int Result()
            {
                if (t.Has(Rules.ArmouredBoat) && !t.Scratched) { t.Scratched = true; return 1; }
                return Dice.D6() + extra;
            }
            if ((over == 0 || superficialOnly) && !t.Has(Rules.HastilyRepaired)) await Superficial(t, Result());
            else for (var i = 0; i < (over >= 3 && !superficialOnly ? 2 : 1) && !t.Destroyed; i++) await FullDamage(t, Result());
        }
    }

    /// <summary>A result on the table for superficial damage.</summary>
    private async Task Superficial(Unit t, int roll)
    {
        switch (roll)
        {
            case 1: await Stunned(t); break;
            case 2: await Steering(t); break;
            case 3:
                var turret = t.Guns.Where(g => g.InTurret).ToList();
                if (turret.Count == 0) { await Steering(t); break; }
                AddPins(t, 1);
                var near = UnitsOf(1 - t.Side).Where(e => e.OnTable && Look(t, e).Visible).OrderBy(e => e.DistanceTo(t)).FirstOrDefault();
                // Stuck in the quarter - front, side or rear - where the nearest enemy is
                var at = near is null ? 0 : Math.Round(Math.IEEERemainder((near.Position - t.Position).Angle - t.Facing, 2 * Math.PI) / (Math.PI / 2)) * (Math.PI / 2);
                foreach (var g in turret) g.JammedAt ??= at;
                await Say(EventKind.Damage, $"{t.Name}: superficial damage, turret jammed.", t);
                break;
            case 4:
                AddPins(t, 1);
                t.EngineHits++;
                await Say(EventKind.Damage, $"{t.Name}: superficial damage, engine damaged.", t);
                if (t.EngineHits > EngineLimit(t)) await Immobilise(t);
                break;
            case 5: await Immobilise(t); break;
            default: await OnFire(t); break;
        }
    }

    /// <summary>A result on the table for full damage.</summary>
    private async Task FullDamage(Unit t, int roll)
    {
        switch (roll)
        {
            case 1: await Stunned(t); break;
            case 2: await Immobilise(t); break;
            case 3: await OnFire(t); break;
            default: await Destroy(t, $"{t.Name} is knocked out and destroyed."); break;
        }
    }

    /// <summary>The crew is stunned: a pin, and the vehicle goes Down.</summary>
    private async Task Stunned(Unit t)
    {
        AddPins(t, 1);
        t.Order = Order.Down;
        await Say(EventKind.Damage, $"{t.Name}: crew stunned.", t);
    }

    /// <summary>The steering is hit, so the vehicle can turn less often.</summary>
    private async Task Steering(Unit t)
    {
        AddPins(t, 1);
        t.SteeringHits++;
        await Say(EventKind.Damage, $"{t.Name}: steering compromised.", t);
        if (t.SteeringHits > 2) await Immobilise(t);
    }

    /// <summary>The vehicle cannot move any more. A second time, its crew gives it up.</summary>
    private async Task Immobilise(Unit t)
    {
        if (t.Immobilised) { await Destroy(t, $"{t.Name} is hit again while immobilised; the crew abandons it and it is destroyed."); return; }
        t.Immobilised = true;
        AddPins(t, 1);
        if (t.Order is not null) t.Order = Order.Down;
        await Say(EventKind.Damage, $"{t.Name}: immobilised.", t);
        await Dismount(t);
    }

    /// <summary>The vehicle burns: its crew keeps its nerve, or leaves it for good.</summary>
    private async Task OnFire(Unit t)
    {
        AddPins(t, t.Has(Rules.EasilyCatchesFire) ? Dice.D3() : 1);
        await Say(EventKind.Damage, $"{t.Name} is on fire.", t);
        if (!await PassesMoraleCheck(t, "the fire")) { await Destroy(t, $"{t.Name} is abandoned and destroyed."); return; }
        t.Order = Order.Down;
        await Dismount(t);
    }

    /// <summary>Passengers must get out of an immobilised or burning transport.</summary>
    private async Task Dismount(Unit t)
    {
        if (t.Destroyed) return;
        foreach (var r in t.Riders.ToList())
        {
            t.Riders.Remove(r);
            r.Transport = null;
            await GetOut(t, r, hurt: false);
        }
    }

    /// <summary>A Recce vehicle or riders under fire move out of sight if they can, or at least further away.</summary>
    private async Task Escape(Unit t, Unit from)
    {
        var start = (t.Position, t.Facing);
        (Vec2 At, double Facing, double Value, Order Order)? best = null;
        foreach (var order in new[] { Order.Advance, Order.Run })
        {
            // A calm drive into dead ground is enough
            if (best is { Value: >= 100 } || order == Order.Run && Turn == 1 && Armies[from.Side].Has(Rules.DefensiveStrategy)) break;
            var options = new MoveOptions(this, t, order);
            foreach (var d in options.Destinations)
            {
                if (options.Plan(d) is not { } plan) continue;
                (t.Position, t.Facing) = (d, plan.Facing);
                var look = Look(from, t, quick: true);
                var value = (look.Visible ? 0 : 100) + (int)look.Cover * 10 + d.DistanceTo(from.Position) - start.Position.DistanceTo(from.Position);
                if (value > 0 && (best is null || value > best.Value.Value)) best = (d, plan.Facing, value, order);
                (t.Position, t.Facing) = start;
            }
        }
        (t.Position, t.Facing) = start;
        if (best is not { } b) return;
        Put(t, b.At, b.Facing);
        t.Order = b.Order;
        t.MovedThisTurn = true;
        await Say(EventKind.Move, $"{t.Name} makes an escape move.", t);
    }
}
