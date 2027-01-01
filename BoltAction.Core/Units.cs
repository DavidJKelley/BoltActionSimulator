namespace BoltAction.Core;

/// <summary>How experienced troops are. It sets their morale and how hard they are to hurt.</summary>
public enum Quality { Inexperienced, Regular, Veteran }
/// <summary>The three sorts of units that the rules tell apart.</summary>
public enum UnitType { Infantry, Artillery, Vehicle }
/// <summary>What a vehicle moves on. It decides which ground it can cross.</summary>
public enum Drive { Tracked, HalfTracked, Wheeled }
/// <summary>The six orders a unit can be given.</summary>
public enum Order { Fire, Advance, Run, Ambush, Rally, Down }
/// <summary>Where a vehicle's weapon sits and which of its four arcs it covers.</summary>
public enum Mount { Turret, Coaxial, Pintle, Hull, Left, Right, Rear, FrontLeft, FrontRight, RearLeft, RearRight, FrontRear, NotRear, NotFront, NotLeft, NotRight }
/// <summary>Where a unit is: not set up yet, waiting to come on, in reserve, on the table, or in a transport.</summary>
public enum Place { OffTable, FirstWave, Reserve, OnTable, Aboard }

/// <summary>The special rules an army file can name. RuleText says what each one does and whether the engine applies it.</summary>
public static class Rules
{
    /// <summary>The names of the rules, as army files spell them.</summary>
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
    /// <summary>What he is called in the army file, such as NCO.</summary>
    public required string Name { get; init; }
    /// <summary>What he fights with; null for a loader.</summary>
    public Weapon? Weapon { get; set; }
    /// <summary>A second, one-shot weapon such as a Panzerfaust.</summary>
    public Weapon? Extra { get; set; }
    /// <summary>He leads the unit. Its morale suffers when he falls.</summary>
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
    /// <summary>The weapon itself.</summary>
    public required Weapon Weapon { get; set; }
    /// <summary>Where it is mounted.</summary>
    public Mount Mount { get; init; } = Mount.Hull;
    /// <summary>Set when the turret jams: the heading the weapon is stuck at, relative to the vehicle's front.</summary>
    public double? JammedAt { get; set; }
    /// <summary>It turns with the turret.</summary>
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

/// <summary>A unit: what its army file says about it, and how it is doing in the game.</summary>
public sealed class Unit
{
    /// <summary>Names the unit within its army file.</summary>
    public required string Id { get; init; }
    /// <summary>Its name on the table and in the log.</summary>
    public required string Name { get; init; }
    /// <summary>Infantry, artillery or vehicle.</summary>
    public UnitType Type { get; init; }
    /// <summary>Its experience, which can grow during a game.</summary>
    public Quality Quality { get; set; }
    /// <summary>What it costs.</summary>
    public int Points { get; init; }
    /// <summary>The platoon it belongs to.</summary>
    public string Platoon { get; init; } = "";
    /// <summary>The place in a platoon that the unit fills, as in its army book entry.</summary>
    public string? Slot { get; init; }
    /// <summary>The key of its army book entry, such as "germany/tiger-i"; none for a unit made by hand.</summary>
    public string? Entry { get; init; }
    /// <summary>Its rules, by the names in Rules.</summary>
    public HashSet<string> SpecialRules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The men who are left.</summary>
    public List<Figure> Figures { get; set; } = [];
    /// <summary>The artillery piece, or the weapons on the vehicle.</summary>
    public List<Gun> Guns { get; set; } = [];

    // Vehicles
    /// <summary>Damage value: 3 to 6 soft-skin, 7 armoured car or carrier, up to 11 super-heavy tank.</summary>
    public int DamageValue { get; init; }
    /// <summary>What the vehicle moves on.</summary>
    public Drive Drive { get; init; }
    /// <summary>The guns the vehicle can tow, as weapon ids.</summary>
    public HashSet<string> Tow { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The length of the vehicle, in inches.</summary>
    public double HullLength { get; init; } = 5;
    /// <summary>The width of the vehicle, in inches.</summary>
    public double HullWidth { get; init; } = 2.5;
    /// <summary>How many men it can carry.</summary>
    public int TransportCapacity { get; init; }
    /// <summary>The id of the transport it starts the game in.</summary>
    public string? StartsIn { get; init; }
    /// <summary>Bought at the largest size its entry allows: with ten men or more it is steadier until its first casualty.</summary>
    public bool FullSize { get; init; }
    /// <summary>For a spotter: the mortar or gun he belongs to.</summary>
    public Unit? SpotterFor { get; internal set; }

    // State during a game
    /// <summary>0 for the army at the bottom of the table, 1 for the one at the top.</summary>
    public int Side { get; set; }
    /// <summary>Where it is in the game.</summary>
    public Place Place { get; set; }
    /// <summary>The middle of the unit, in inches from the table's top left corner.</summary>
    public Vec2 Position { get; set; }
    /// <summary>Its heading in radians: 0 is right, and a quarter turn is down the table.</summary>
    public double Facing { get; set; }
    private int _pins;
    /// <summary>Pin markers. Each one takes 1 off its morale.</summary>
    public int Pins
    {
        get => _pins;
        // Men who come under fire leave their bicycles
        set { if (value > _pins && Has(Rules.Bicycles)) Mounted = false; _pins = Math.Max(0, value); }
    }
    /// <summary>This turn's order; null while its order die is in the bag.</summary>
    public Order? Order { get; set; }
    /// <summary>It is out of the game.</summary>
    public bool Destroyed { get; set; }
    /// <summary>The building it is in.</summary>
    public Terrain? Building { get; set; }
    /// <summary>The vehicle it rides in or is towed by.</summary>
    public Unit? Transport { get; set; }
    /// <summary>The units aboard: infantry, or one gun with its crew.</summary>
    public List<Unit> Riders { get; private set; } = [];
    /// <summary>The first of the units aboard.</summary>
    public Unit? Passengers => Riders.Count > 0 ? Riders[0] : null;
    /// <summary>Still on its horses, bicycles or motorcycles.</summary>
    public bool Mounted { get; set; }
    /// <summary>The crew fired a pintle weapon from an open hatch: open-topped until the turn ends.</summary>
    public bool Exposed { get; set; }
    /// <summary>How the unit arrives from reserve: -1 round the left flank, 1 round the right, 0 from its own edge.</summary>
    public int Flank { get; set; }
    /// <summary>Barrages or air strikes the observer can still call.</summary>
    public int Calls { get; set; }
    /// <summary>The turn in which it fired last.</summary>
    public int LastFired { get; set; } = -1;
    /// <summary>It has come under fire in this game.</summary>
    public bool FiredAt { get; set; }
    /// <summary>Somebody got aboard this turn, so the vehicle stays where it is.</summary>
    public bool Boarded { get; set; }
    /// <summary>It came onto the table this turn.</summary>
    public bool ArrivedThisTurn { get; set; }
    /// <summary>A rocket launcher that needs a Rally order before it can fire again.</summary>
    public bool NeedsReload { get; set; }
    /// <summary>Half the men are gone and the Finns have dug in their heels.</summary>
    public bool Hardened { get; set; }
    /// <summary>Added to its morale by what happened in the game.</summary>
    public int MoraleBonus { get; set; }
    /// <summary>It is about to break down for good.</summary>
    public bool Failing { get; set; }
    /// <summary>An armoured boat has used up the protection of its hull.</summary>
    public bool Scratched { get; set; }
    /// <summary>The unit left the table on purpose, over the enemy's edge.</summary>
    public bool Exited { get; set; }
    /// <summary>The last order test of this activation: what was rolled and the morale it was rolled against.</summary>
    public (int Roll, int Needs)? LastTest { get; set; }
    /// <summary>The men it started the game with.</summary>
    public int StartingStrength { get; set; }
    /// <summary>Its leader has fallen.</summary>
    public bool LeaderLost { get; set; }
    /// <summary>The vehicle cannot move any more.</summary>
    public bool Immobilised { get; set; }
    /// <summary>How often the steering was hit.</summary>
    public int SteeringHits { get; set; }
    /// <summary>How often the engine was hit.</summary>
    public int EngineHits { get; set; }
    /// <summary>It moved this turn, which matters for fixed weapons and for hitting it in an assault.</summary>
    public bool MovedThisTurn { get; set; }
    /// <summary>Green troops have had their first losses and the test that goes with them.</summary>
    public bool GreenTested { get; set; }
    /// <summary>For an observer or spotter: the unit whose fire he directed this turn. He can help only one.</summary>
    internal Unit? Directed { get; set; }
    /// <summary>What an indirect weapon is ranged in on, from where, and the score it now needs.</summary>
    public (Unit Target, Vec2 TargetAt, Vec2 From, Unit? Spotter, int Needs)? RangedIn { get; set; }

    /// <summary>What the unit is at a glance. It stays the same when the men with the weapons fall.</summary>
    public UnitKind Kind => _kind ??= UnitKinds.Of(this);
    private UnitKind? _kind;

    /// <summary>Whether it has a rule.</summary>
    public bool Has(string rule) => SpecialRules.Contains(rule);
    /// <summary>It is on the table, also inside a building, but not in a transport.</summary>
    public bool OnTable => Place == Place.OnTable && !Destroyed && !Exited;
    /// <summary>It is a vehicle.</summary>
    public bool IsVehicle => Type == UnitType.Vehicle;
    /// <summary>A vehicle without armour.</summary>
    public bool SoftSkin => IsVehicle && DamageValue <= 6;
    /// <summary>A vehicle with armour.</summary>
    public bool Armoured => IsVehicle && DamageValue >= 7;
    /// <summary>An open-topped vehicle, which small arms can pin.</summary>
    public bool Open => Has(Rules.OpenTopped) || Exposed;
    /// <summary>A closed armoured vehicle.</summary>
    public bool Closed => Armoured && !Open;
    /// <summary>What the rules call a tank: fully tracked and fully enclosed armour.</summary>
    public bool IsTank => Closed && Drive == Drive.Tracked;
    /// <summary>A platoon or company commander.</summary>
    public bool IsCommander => Has(Rules.PlatoonCommander) || Has(Rules.CompanyCommander);
    /// <summary>An artillery or air observer.</summary>
    public bool IsObserver => Has(Rules.ArtilleryObserver) || Has(Rules.AirObserver);
    /// <summary>Cavalry that has not dismounted.</summary>
    public bool OnHorses => Mounted && Has(Rules.Cavalry);
    /// <summary>Motorcyclists who have not dismounted.</summary>
    public bool OnMotorcycles => Mounted && Has(Rules.Motorcycles);
    /// <summary>Cyclists who have not left their bicycles.</summary>
    public bool OnBicycles => Mounted && Has(Rules.Bicycles);
    /// <summary>Medics, spotters and the like: nobody scores for them, and they cannot take objectives.</summary>
    public bool Counts => !((Has(Rules.Medic) || Has(Rules.Chaplain)) && !IsVehicle || Has(Rules.Spotter) || Has(Rules.Suicide));
    /// <summary>A transport or tow in the army list's sense, not a combat vehicle with room for men.</summary>
    public bool IsTransport => IsVehicle && Has(Rules.Transport);

    /// <summary>Whether another unit can get aboard: men as long as there is room, or one gun if nobody else is on it.</summary>
    public bool RoomFor(Unit u) => IsVehicle && !Destroyed && !u.IsVehicle && !u.OnHorses && !u.OnMotorcycles && (u.Type == UnitType.Artillery
        ? Riders.Count == 0 && !u.Has(Rules.Immobile) && u.Guns.Count > 0 && Tow.Contains(u.Guns[0].Weapon.TowAs)
        : Riders.All(r => r.Type == UnitType.Infantry) && Riders.Sum(r => r.Seats) + u.Seats <= TransportCapacity);
    /// <summary>The men who are left; 1 for a vehicle.</summary>
    public int Strength => IsVehicle ? 1 : Figures.Count;
    /// <summary>Men the unit needs room for in a transport.</summary>
    public int Seats => Figures.Count;
    /// <summary>Every weapon of the unit, one for each man or gun that has it.</summary>
    public IEnumerable<Weapon> Weapons =>
        Guns.Select(g => g.Weapon).Concat(Figures.Where(f => f.Weapon is not null).Select(f => f.Weapon!));
    /// <summary>It has a weapon that cannot be fired after moving.</summary>
    public bool HasFixedWeapon => Type == UnitType.Artillery || (!IsVehicle && Figures.Any(f => f.Weapon?.Fixed == true));
    /// <summary>It can charge the enemy.</summary>
    public bool CanAssault => IsVehicle ? IsTank && !Immobilised : Type == UnitType.Infantry && !HasFixedWeapon && !OnMotorcycles && !Has(Rules.Medic) && !Has(Rules.Spotter) &&
        !(OnHorses && Has(Rules.NoMountedAssault));
    /// <summary>Its morale without officers and pins. It breaks when it has as many pins.</summary>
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

    /// <summary>The places in a formation, from the middle outwards.</summary>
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

    /// <summary>Where a man stands, from the middle of the unit.</summary>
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
    /// <summary>Where a man stands on the table.</summary>
    public Vec2 FigureAt(int index) => Position + FigureOffset(index);

    /// <summary>The corners of the vehicle.</summary>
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

    /// <summary>How far the unit is from a point.</summary>
    public double DistanceTo(Vec2 p) => NearestPoint(p).DistanceTo(p);

    /// <summary>Closest distance between two units.</summary>
    public double DistanceTo(Unit other)
    {
        var a = NearestPoint(other.Position);
        var b = other.NearestPoint(a);
        return NearestPoint(b).DistanceTo(b);
    }

    /// <summary>What the lists show about the unit.</summary>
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
    /// <summary>The army's name.</summary>
    public required string Name { get; init; }
    /// <summary>The nation as the file gives it.</summary>
    public string Nation { get; init; } = "";
    /// <summary>The national rules, by the names in Rules.</summary>
    public HashSet<string> ArmyRules { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The platoons with their kinds, in the order of the file.</summary>
    public List<(string Name, string Type)> Platoons { get; init; } = [];
    /// <summary>All units of the army, spotters included.</summary>
    public List<Unit> Units { get; init; } = [];
    /// <summary>Things the player should know: unusual list structure, rules that are not simulated.</summary>
    public List<string> Warnings { get; init; } = [];
    /// <summary>What the army costs.</summary>
    public int Points => Units.Sum(u => u.Points);
    /// <summary>The army file it was made from.</summary>
    public System.Xml.Linq.XElement? Source { get; init; }
    /// <summary>Whether the army has a national rule.</summary>
    public bool Has(string rule) => ArmyRules.Contains(rule);
}
