namespace BoltAction.Core;

public enum Quality { Inexperienced, Regular, Veteran }
public enum UnitType { Infantry, Artillery, Vehicle }
public enum Drive { Tracked, HalfTracked, Wheeled }
public enum Order { Fire, Advance, Run, Ambush, Rally, Down }
/// <summary>Where a vehicle's weapon sits and which of its four arcs it covers.</summary>
public enum Mount { Turret, Coaxial, Pintle, Hull, Left, Right, Rear, FrontLeft, FrontRight, RearLeft, RearRight, FrontRear, NotRear, NotFront, NotLeft, NotRight }
public enum Place { OffTable, FirstWave, Reserve, OnTable, Aboard }

/// <summary>The special rules an army file can name. RuleText says what each one does and whether the engine applies it.</summary>
public static class Rules
{
    public const string PlatoonCommander = "PlatoonCommander", NotOneStepBack = "NotOneStepBack", Vengeance = "Vengeance", PanzerAce = "PanzerAce", DogMines = "DogMines", CompanyCommander = "CompanyCommander", Commissar = "Commissar", Medic = "Medic",
        Chaplain = "Chaplain", InspiringPresence = "InspiringPresence", ArtilleryObserver = "ArtilleryObserver", AirObserver = "AirObserver", Spotter = "Spotter",
        Transport = "Transport", CommandVehicle = "CommandVehicle", Engineers = "Engineers", ToughFighters = "ToughFighters", Stubborn = "Stubborn",
        Fanatics = "Fanatics", NeverYields = "NeverYields", Green = "Green", PartyIndoctrination = "PartyIndoctrination", Shirkers = "Shirkers",
        ChainedDogs = "ChainedDogs", Fieldcraft = "Fieldcraft", Infiltrator = "Infiltrator", BehindEnemyLines = "BehindEnemyLines",
        StartsInAmbush = "StartsInAmbush", EarlyRun = "EarlyRun", TankHunters = "TankHunters", ToughTankHunters = "ToughTankHunters",
        ImprovisedAntiTank = "ImprovisedAntiTank", IronDiscipline = "IronDiscipline", IndependentNco = "IndependentNco", HoldsPositions = "HoldsPositions",
        RerollMoves = "RerollMoves", StrictDiscipline = "StrictDiscipline", MilitaryPolice6 = "MilitaryPolice6", MilitaryPolice12 = "MilitaryPolice12",
        Motorised = "Motorised", MixedQuality = "MixedQuality", Unpredictable = "Unpredictable", MiliziaVolontaria = "MiliziaVolontaria", BattleFlag = "BattleFlag",
        Bugle = "Bugle", Intelligence = "Intelligence", Sabotage = "Sabotage", Paranoia = "Paranoia", CommunicationsVehicle = "CommunicationsVehicle",
        NoNationalRules = "NoNationalRules", Bicycles = "Bicycles", Cavalry = "Cavalry", NoMountedAssault = "NoMountedAssault", Lances = "Lances",
        Motorcycles = "Motorcycles", StubbornMules = "StubbornMules", BodyArmour = "BodyArmour", SquadOfficer = "SquadOfficer", Suicide = "Suicide",
        Kamikaze = "Kamikaze", SuicideCharge = "SuicideCharge", Sniper = "Sniper", GunShield = "GunShield", RotatingPlatform = "RotatingPlatform",
        Immobile = "Immobile", AntiTankShellLight = "AntiTankShellLight", AntiTankShellMedium = "AntiTankShellMedium", AntiTankShellHeavy = "AntiTankShellHeavy",
        AntiTankShellSuperHeavy = "AntiTankShellSuperHeavy", AntiTankShellLowVelocity = "AntiTankShellLowVelocity", AlsoLightHowitzer = "AlsoLightHowitzer",
        ImprovedBallistics = "ImprovedBallistics", BigShell = "BigShell", Littlejohn = "Littlejohn", Stielgranate = "Stielgranate",
        ImprovisedRole = "ImprovisedRole", Outdated = "Outdated", PoorMaintenance = "PoorMaintenance", NoOptics = "NoOptics", OpenTopped = "OpenTopped",
        Recce = "Recce", Flak = "Flak", Fast = "Fast", Slow = "Slow", PitifullySlow = "PitifullySlow", SlowLoad = "SlowLoad", TurnOnTheSpot = "TurnOnTheSpot",
        Amphibious = "Amphibious", StationaryFiringPlatform = "StationaryFiringPlatform", OneManTurret = "OneManTurret", BusyTurret = "BusyTurret",
        CrewCarriedMg = "CrewCarriedMg", PassengerMg = "PassengerMg", OneFlamethrower = "OneFlamethrower", NoFlameBonus = "NoFlameBonus",
        GyroStabilisers = "GyroStabilisers", ReinforcedFrontArmour = "ReinforcedFrontArmour", ReinforcedRearArmour = "ReinforcedRearArmour",
        ArmouredAllRound = "ArmouredAllRound", NoTopBonus = "NoTopBonus", Schurzen = "Schurzen", FrontalPlating = "FrontalPlating", OpenToPins = "OpenToPins",
        WeakSides = "WeakSides", Vulnerable = "Vulnerable", EasilyCatchesFire = "EasilyCatchesFire", HastilyRepaired = "HastilyRepaired",
        FactoryCrew = "FactoryCrew", Unreliable = "Unreliable", JustACart = "JustACart", ArmouredBoat = "ArmouredBoat", Breakdowns = "Breakdowns",
        RemoteControlled = "RemoteControlled", FerreaMole = "FerreaMole", Waterborne = "Waterborne", Skis = "Skis", LzSignals = "LzSignals", DualMode = "DualMode",
        HeavyCharge = "HeavyCharge", Culin = "Culin", NoCommandUpgrade = "NoCommandUpgrade", Dozer = "Dozer", HitlersBuzzSaw = "HitlersBuzzSaw",
        Blitzkrieg = "Blitzkrieg", InitiativeTraining = "InitiativeTraining", FireAndManeuver = "FireAndManeuver", AirSuperiority = "AirSuperiority",
        ModernCommunications = "ModernCommunications", GreatPatrioticWar = "GreatPatrioticWar", ForTheMotherland = "ForTheMotherland",
        LackOfRadios = "LackOfRadios", MassedBatteries = "MassedBatteries", FlyingTank = "FlyingTank", DeathBeforeDishonour = "DeathBeforeDishonour",
        BanzaiCharge = "BanzaiCharge", FixBayonets = "FixBayonets", ArtillerySupport = "ArtillerySupport", ComeOnLads = "ComeOnLads", AlzoZero = "AlzoZero",
        MixedQualityArmy = "MixedQualityArmy", DefensiveStrategy = "DefensiveStrategy", ConflictingLoyalties = "ConflictingLoyalties",
        GermanMachineGuns = "GermanMachineGuns", Vendetta = "Vendetta", InterAlliedSupport = "InterAlliedSupport", BatailleConduite = "BatailleConduite",
        Colmater = "Colmater", LeFeuTue = "LeFeuTue", VichyLoyalty = "VichyLoyalty", FreeFrench = "FreeFrench", NeverGiveUp = "NeverGiveUp",
        AggressivePatrolling = "AggressivePatrolling", AmbushDrills = "AmbushDrills", Dogged = "Dogged", HighlyMotivated = "HighlyMotivated", Pangas = "Pangas",
        SuperiorEndurance = "SuperiorEndurance", SharedKnowledge = "SharedKnowledge", Steadfast = "Steadfast", TurnTheFlank = "TurnTheFlank",
        RovingPatrols = "RovingPatrols", TrainedHuntsmen = "TrainedHuntsmen", Sisu = "Sisu", Motti = "Motti", BattlefieldKnowledge = "BattlefieldKnowledge",
        NoHopeOfRetreat = "NoHopeOfRetreat";

    /// <summary>The rules the engine applies. Any other rule in an army file is reported when it is loaded.</summary>
    public static readonly HashSet<string> Known = RuleText.All.Where(r => r.Applied).Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
}

/// <summary>One soldier: what he carries and where he stands in the unit's formation.</summary>
public sealed class Figure
{
    public required string Name { get; init; }
    public Weapon? Weapon { get; set; }
    /// <summary>A second, one-shot weapon such as a Panzerfaust.</summary>
    public Weapon? Extra { get; set; }
    public bool Leader { get; init; }

    /// <summary>Fights as a tough fighter whatever he carries.</summary>
    public bool Tough { get; init; }

    /// <summary>Casualties come off cheapest first, so the special weapons and the leader last longest.</summary>
    public int KeepValue => (Weapon?.Id) switch
    {
        null => 0, "Pistol" => 1, "Rifle" or "CavalryCarbine" => 2, "Shotgun" => 3, "SMG" or "AssaultRifle" or "AutomaticRifle" => 4, _ => 8
    } + (Extra is null ? 0 : 2) + (Leader ? 5 : 0);
}

/// <summary>A gun: the artillery piece itself, or a weapon mounted on a vehicle.</summary>
public sealed class Gun
{
    public required Weapon Weapon { get; set; }
    public Mount Mount { get; init; } = Mount.Hull;
    /// <summary>Set when the turret jams: the heading the weapon is stuck at, relative to the vehicle's front.</summary>
    public double? JammedAt { get; set; }
    public bool InTurret => Mount is Mount.Turret or Mount.Coaxial;
    /// <summary>The Littlejohn adaptor is worn out: the gun fires as it did without it.</summary>
    public bool Worn { get; set; }

    /// <summary>The quarters the mount covers: headings relative to the vehicle's front.</summary>
    public IReadOnlyList<double> Arcs => Mount switch
    {
        Mount.Hull => [0], Mount.Left => [-Quarter], Mount.Right => [Quarter], Mount.Rear => [Math.PI],
        Mount.FrontLeft => [0, -Quarter], Mount.FrontRight => [0, Quarter], Mount.RearLeft => [Math.PI, -Quarter], Mount.RearRight => [Math.PI, Quarter],
        Mount.FrontRear => [0, Math.PI], Mount.NotRear => [0, -Quarter, Quarter], Mount.NotFront => [Math.PI, -Quarter, Quarter],
        Mount.NotLeft => [0, Quarter, Math.PI], Mount.NotRight => [0, -Quarter, Math.PI], _ => []
    };
    private const double Quarter = Math.PI / 2;
}

public sealed class Unit
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public UnitType Type { get; init; }
    public Quality Quality { get; set; }
    public int Points { get; init; }
    public string Platoon { get; init; } = "";
    /// <summary>The place in a platoon that the unit fills, as in its army book entry.</summary>
    public string? Slot { get; init; }
    /// <summary>The key of its army book entry, such as "germany/tiger-i"; none for a unit made by hand.</summary>
    public string? Entry { get; init; }
    public HashSet<string> SpecialRules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Figure> Figures { get; set; } = [];
    public List<Gun> Guns { get; set; } = [];

    // Vehicles
    /// <summary>Damage value: 3 to 6 soft-skin, 7 armoured car or carrier, up to 11 super-heavy tank.</summary>
    public int DamageValue { get; init; }
    public Drive Drive { get; init; }
    /// <summary>The guns the vehicle can tow, as weapon ids.</summary>
    public HashSet<string> Tow { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public double HullLength { get; init; } = 5;
    public double HullWidth { get; init; } = 2.5;
    public int TransportCapacity { get; init; }
    public string? StartsIn { get; init; }
    /// <summary>Bought at the largest size its entry allows: with ten men or more it is steadier until its first casualty.</summary>
    public bool FullSize { get; init; }
    /// <summary>For a spotter: the mortar or gun he belongs to.</summary>
    public Unit? SpotterFor { get; internal set; }

    // State during a game
    public int Side { get; set; }
    public Place Place { get; set; }
    public Vec2 Position { get; set; }
    public double Facing { get; set; }
    private int _pins;
    public int Pins
    {
        get => _pins;
        // Men who come under fire leave their bicycles
        set { if (value > _pins && Has(Rules.Bicycles)) Mounted = false; _pins = Math.Max(0, value); }
    }
    public Order? Order { get; set; }
    public bool Destroyed { get; set; }
    public Terrain? Building { get; set; }
    public Unit? Transport { get; set; }
    /// <summary>The units aboard: infantry, or one gun with its crew.</summary>
    public List<Unit> Riders { get; private set; } = [];
    public Unit? Passengers => Riders.Count > 0 ? Riders[0] : null;
    /// <summary>Still on its horses, bicycles or motorcycles.</summary>
    public bool Mounted { get; set; }
    /// <summary>The crew fired a pintle weapon from an open hatch: open-topped until the turn ends.</summary>
    public bool Exposed { get; set; }
    /// <summary>How the unit arrives from reserve: -1 round the left flank, 1 round the right, 0 from its own edge.</summary>
    public int Flank { get; set; }
    /// <summary>Barrages or air strikes the observer can still call.</summary>
    public int Calls { get; set; }
    public int LastFired { get; set; } = -1;
    public bool FiredAt { get; set; }
    /// <summary>Somebody got aboard this turn, so the vehicle stays where it is.</summary>
    public bool Boarded { get; set; }
    public bool ArrivedThisTurn { get; set; }
    /// <summary>A rocket launcher that needs a Rally order before it can fire again.</summary>
    public bool NeedsReload { get; set; }
    /// <summary>Half the men are gone and the Finns have dug in their heels.</summary>
    public bool Hardened { get; set; }
    public int MoraleBonus { get; set; }
    /// <summary>It is about to break down for good.</summary>
    public bool Failing { get; set; }
    public bool Scratched { get; set; }
    /// <summary>The unit left the table on purpose, over the enemy's edge.</summary>
    public bool Exited { get; set; }
    /// <summary>The last order test of this activation: what was rolled and the morale it was rolled against.</summary>
    public (int Roll, int Needs)? LastTest { get; set; }
    public int StartingStrength { get; set; }
    public bool LeaderLost { get; set; }
    public bool Immobilised { get; set; }
    public int SteeringHits { get; set; }
    public int EngineHits { get; set; }
    public bool MovedThisTurn { get; set; }
    public bool GreenTested { get; set; }
    /// <summary>For an observer or spotter: the unit whose fire he directed this turn. He can help only one.</summary>
    internal Unit? Directed { get; set; }
    /// <summary>What an indirect weapon is ranged in on, from where, and the score it now needs.</summary>
    public (Unit Target, Vec2 TargetAt, Vec2 From, Unit? Spotter, int Needs)? RangedIn { get; set; }

    /// <summary>What the unit is at a glance. It stays the same when the men with the weapons fall.</summary>
    public UnitKind Kind => _kind ??= UnitKinds.Of(this);
    private UnitKind? _kind;

    public bool Has(string rule) => SpecialRules.Contains(rule);
    public bool OnTable => Place == Place.OnTable && !Destroyed && !Exited;
    public bool IsVehicle => Type == UnitType.Vehicle;
    public bool SoftSkin => IsVehicle && DamageValue <= 6;
    public bool Armoured => IsVehicle && DamageValue >= 7;
    public bool Open => Has(Rules.OpenTopped) || Exposed;
    /// <summary>A closed armoured vehicle.</summary>
    public bool Closed => Armoured && !Open;
    /// <summary>What the rules call a tank: fully tracked and fully enclosed armour.</summary>
    public bool IsTank => Closed && Drive == Drive.Tracked;
    public bool IsCommander => Has(Rules.PlatoonCommander) || Has(Rules.CompanyCommander);
    public bool IsObserver => Has(Rules.ArtilleryObserver) || Has(Rules.AirObserver);
    public bool OnHorses => Mounted && Has(Rules.Cavalry);
    public bool OnMotorcycles => Mounted && Has(Rules.Motorcycles);
    public bool OnBicycles => Mounted && Has(Rules.Bicycles);
    /// <summary>Medics, spotters and the like: nobody scores for them, and they cannot take objectives.</summary>
    public bool Counts => !((Has(Rules.Medic) || Has(Rules.Chaplain)) && !IsVehicle || Has(Rules.Spotter) || Has(Rules.Suicide));
    /// <summary>A transport or tow in the army list's sense, not a combat vehicle with room for men.</summary>
    public bool IsTransport => IsVehicle && Has(Rules.Transport);

    /// <summary>Whether another unit can get aboard: men as long as there is room, or one gun if nobody else is on it.</summary>
    public bool RoomFor(Unit u) => IsVehicle && !Destroyed && !u.IsVehicle && !u.OnHorses && !u.OnMotorcycles && (u.Type == UnitType.Artillery
        ? Riders.Count == 0 && !u.Has(Rules.Immobile) && u.Guns.Count > 0 && Tow.Contains(u.Guns[0].Weapon.TowAs)
        : Riders.All(r => r.Type == UnitType.Infantry) && Riders.Sum(r => r.Seats) + u.Seats <= TransportCapacity);
    public int Strength => IsVehicle ? 1 : Figures.Count;
    /// <summary>Men the unit needs room for in a transport.</summary>
    public int Seats => Figures.Count;
    public IEnumerable<Weapon> Weapons =>
        Guns.Select(g => g.Weapon).Concat(Figures.Where(f => f.Weapon is not null).Select(f => f.Weapon!));
    public bool HasFixedWeapon => Type == UnitType.Artillery || (!IsVehicle && Figures.Any(f => f.Weapon?.Fixed == true));
    public bool CanAssault => IsVehicle ? IsTank && !Immobilised : Type == UnitType.Infantry && !HasFixedWeapon && !OnMotorcycles && !Has(Rules.Medic) && !Has(Rules.Spotter) &&
        !(OnHorses && Has(Rules.NoMountedAssault));
    public int BaseMorale => MoraleBonus + Quality switch { Quality.Inexperienced => 8, Quality.Regular => 9, _ => 10 };
    /// <summary>D6 score that kills a man of this quality.</summary>
    public int WoundOn => (Has(Rules.BodyArmour) ? 1 : 0) + Quality switch { Quality.Inexperienced => 3, Quality.Regular => 4, _ => 5 };

    /// <summary>Weapons in this unit that lack a second man to serve them.</summary>
    public bool ShortHanded(Weapon w) => !IsVehicle && w.Team && StartingStrength > 1 && (Type == UnitType.Artillery ? Figures.Count < 2
        : Figures.Count(f => f.Weapon is null) < Figures.Count(f => f.Weapon?.Team == true));

    /// <summary>The next man to fall when the owner may choose: the least useful one, but loaders only once there are spare ones.</summary>
    public Figure NextToFall()
    {
        var teams = Figures.Count(f => f.Weapon?.Team == true);
        var spare = Figures.Count(f => f.Weapon is null) > teams;
        return Figures.OrderBy(f => f.KeepValue + (f.Weapon is null && !spare && teams > 0 ? 6 : 0)).First();
    }

    // ---- Formation: men stand on a loose hexagonal pattern, 1" bases with 1" gaps, so HE catches as few as possible.
    private static readonly Vec2[] Pattern = BuildPattern();

    private static Vec2[] BuildPattern()
    {
        const double gap = 2.0;
        var list = new List<Vec2>();
        for (var q = -4; q <= 4; q++)
            for (var r = -4; r <= 4; r++)
                list.Add(new Vec2(gap * (q + r / 2.0), gap * r * Math.Sqrt(3) / 2));
        return list.OrderBy(v => Math.Round(v.Length, 3)).ThenBy(v => v.Angle).ToArray();
    }

    /// <summary>Where the men stand relative to Position when terrain or other units broke up the pattern.</summary>
    private Vec2[]? _offsets;

    /// <summary>Distance from the unit's centre to the outer edge of its bases.</summary>
    public double Radius => IsVehicle ? Math.Max(HullLength, HullWidth) / 2
        : FigureOffset(Math.Max(1, Figures.Count) - 1).Length + 0.5;

    public Vec2 FigureOffset(int index) =>
        _offsets is not null && index < _offsets.Length ? _offsets[index] : Pattern[Math.Min(index, Pattern.Length - 1)];

    /// <summary>Forms the unit up around p, leaving out spots where a man cannot stand.</summary>
    public void FormUp(Vec2 p, Func<Vec2, bool>? canStand = null)
    {
        Position = p;
        if (IsVehicle || canStand is null) { _offsets = null; return; }
        var spots = Pattern.Where((o, i) => i == 0 || canStand(p + o)).Take(Figures.Count).ToArray();
        _offsets = spots.Length == Figures.Count ? spots : null;
    }
    public Vec2 FigureAt(int index) => Position + FigureOffset(index);

    public Vec2[] Hull => Geo.Rectangle(Position, HullLength, HullWidth, Facing);

    /// <summary>The points an enemy can draw a line to: every man, or a vehicle's centre and corners.</summary>
    public IReadOnlyList<Vec2> TargetPoints()
    {
        if (IsVehicle) return [Position, .. Hull];
        if (Building is not null) return [Geo.Centroid(Building.Shape)];
        var points = new Vec2[Math.Max(1, Figures.Count)];
        for (var i = 0; i < points.Length; i++) points[i] = FigureAt(i);
        return points;
    }

    /// <summary>The unit's nearest point to p: the hull, the building it is in, or the closest base.</summary>
    public Vec2 NearestPoint(Vec2 p)
    {
        if (IsVehicle) return Geo.ClosestOnPolygon(Hull, p);
        if (Building is not null) return Geo.ClosestOnPolygon(Building.Shape, p);
        var best = Position;
        var bestD = double.MaxValue;
        for (var i = 0; i < Math.Max(1, Figures.Count); i++)
        {
            var f = FigureAt(i);
            var d = f.DistanceTo(p);
            if (d < bestD) { bestD = d; best = f; }
        }
        return best;
    }

    public double DistanceTo(Vec2 p) => NearestPoint(p).DistanceTo(p);

    /// <summary>Closest distance between two units.</summary>
    public double DistanceTo(Unit other)
    {
        var a = NearestPoint(other.Position);
        var b = other.NearestPoint(a);
        return NearestPoint(b).DistanceTo(b);
    }

    public string Status => Destroyed ? "Destroyed" : Place switch
    {
        Place.Reserve => "Reserve", Place.FirstWave => "First wave", Place.Aboard => "In " + Transport?.Name,
        Place.OffTable => "Not deployed", _ => Order?.ToString() ?? "Waiting"
    };

    public override string ToString() => Name;
}

/// <summary>An army as defined in its XML file.</summary>
public sealed class Army
{
    public required string Name { get; init; }
    public string Nation { get; init; } = "";
    public HashSet<string> ArmyRules { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string Name, string Type)> Platoons { get; init; } = [];
    public List<Unit> Units { get; init; } = [];
    /// <summary>Things the player should know: unusual list structure, rules that are not simulated.</summary>
    public List<string> Warnings { get; init; } = [];
    public int Points => Units.Sum(u => u.Points);
    /// <summary>The army file it was made from.</summary>
    public System.Xml.Linq.XElement? Source { get; init; }
    public bool Has(string rule) => ArmyRules.Contains(rule);
}
