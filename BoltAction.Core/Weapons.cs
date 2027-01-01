namespace BoltAction.Core;

/// <summary>A weapon's line in the third edition weapons chart.</summary>
public sealed record Weapon
{
    /// <summary>The name that army files use.</summary>
    public required string Id { get; init; }
    /// <summary>The name for people.</summary>
    public required string Name { get; init; }
    /// <summary>How far it fires, in inches.</summary>
    public double Range { get; init; }
    /// <summary>The distance below which it cannot fire, in inches.</summary>
    public double MinRange { get; init; }
    /// <summary>Shots at the full rate of fire.</summary>
    public int Shots { get; init; } = 1;
    /// <summary>Penetration: added to the roll to wound or to damage.</summary>
    public int Pen { get; init; }
    /// <summary>Diameter of the HE template in inches; 0 when the weapon has no HE shell.</summary>
    public int He { get; init; }
    /// <summary>Heavy weapons pin armour and take the armour modifiers for range and facing.</summary>
    public bool Heavy { get; init; }
    /// <summary>Fires on the move without a penalty, and is good in an assault.</summary>
    public bool Assault { get; init; }
    /// <summary>Needs a second man to serve it.</summary>
    public bool Team { get; init; }
    /// <summary>Fires to the front only, and not after moving.</summary>
    public bool Fixed { get; init; }
    /// <summary>Penetrates as well at long range as close by.</summary>
    public bool ShapedCharge { get; init; }
    /// <summary>Is used up when it has fired.</summary>
    public bool OneShot { get; init; }
    /// <summary>Ignores cover and frightens its target.</summary>
    public bool Flamethrower { get; init; }
    /// <summary>Mortars: indirect fire only.</summary>
    public bool Mortar { get; init; }
    /// <summary>Howitzers: direct fire, or indirect fire between IndirectMin and IndirectMax.</summary>
    public bool Howitzer { get; init; }
    /// <summary>The shortest distance for indirect fire.</summary>
    public double IndirectMin { get; init; }
    /// <summary>The longest distance for indirect fire.</summary>
    public double IndirectMax { get; init; }
    /// <summary>+1 to hit vehicles when the firer has not moved.</summary>
    public bool AntiTankGun { get; init; }
    /// <summary>Picks its target: easier to hit with, and no saves from cover.</summary>
    public bool Sniper { get; init; }
    /// <summary>Fires fewer shots from a vehicle.</summary>
    public bool MachineGun { get; init; }
    /// <summary>Counts as a rifle for the national rules about them.</summary>
    public bool Rifle { get; init; }
    /// <summary>Heavy guns cannot be moved by their crew.</summary>
    public bool Immobile { get; init; }

    /// <summary>Pen added up to half range, and (in place of the usual -1) beyond it.</summary>
    public int ShortPen { get; init; }
    /// <summary>Added to the penetration beyond half range.</summary>
    public int LongPen { get; init; } = -1;
    /// <summary>Where the ShortPen ends, when that is not at half range.</summary>
    public double ShortRange { get; init; }
    /// <summary>A rocket launcher: always needs a 6, and hits every enemy unit within 6" of its target.</summary>
    public bool MultipleLauncher { get; init; }
    /// <summary>D6 pins, 4D6 hits in buildings, and a second try for every failed damage roll: the largest shells.</summary>
    public bool Huge { get; init; }
    /// <summary>A mine dog: hits a stationary vehicle on a 5 or 6, and one of its own side's on a 1.</summary>
    public bool Dog { get; init; }
    /// <summary>Must be reloaded with a Rally order after firing.</summary>
    public bool SlowReload { get; init; }
    /// <summary>The kind of gun this counts as for towing.</summary>
    public string TowAs { get => field ?? Id; init; }

    /// <summary>The longest distance it can fire at in any way.</summary>
    public double MaxRange => Math.Max(Range, IndirectMax);
    public override string ToString() => Name;
}

/// <summary>The built-in weapons. Ranges, shots, penetration and HE sizes are those of Warlord's third edition playsheet.</summary>
public static class WeaponChart
{
    private static readonly Dictionary<string, Weapon> ById = new Weapon[]
    {
        // Small arms
        new() { Id = "Rifle", Name = "Rifle", Range = 24, Rifle = true },
        new() { Id = "Pistol", Name = "Pistol", Range = 6 },
        new() { Id = "SMG", Name = "Submachine gun", Range = 12, Shots = 2, Assault = true },
        new() { Id = "AutomaticRifle", Name = "Automatic rifle", Range = 30, Shots = 2 },
        new() { Id = "AssaultRifle", Name = "Assault rifle", Range = 18, Shots = 2, Assault = true },
        new() { Id = "Shotgun", Name = "Shotgun", Range = 18, Assault = true },
        new() { Id = "LMG", Name = "Light machine gun", Range = 36, Shots = 4, Team = true, MachineGun = true },
        new() { Id = "MMG", Name = "Medium machine gun", Range = 36, Shots = 6, Team = true, Fixed = true, MachineGun = true },
        new() { Id = "SniperRifle", Name = "Sniper rifle", Range = 36, MinRange = 12, Pen = 1, Team = true, Sniper = true },
        // Heavy weapons
        new() { Id = "HMG", Name = "Heavy machine gun", Range = 48, Shots = 6, Pen = 1, Heavy = true, Team = true, Fixed = true, MachineGun = true },
        new() { Id = "LightAutocannon", Name = "Light automatic cannon", Range = 48, Shots = 2, Pen = 2, He = 1, Heavy = true, Team = true, Fixed = true },
        new() { Id = "HeavyAutocannon", Name = "Heavy automatic cannon", Range = 72, Shots = 2, Pen = 3, He = 1, Heavy = true, Team = true, Fixed = true, Immobile = true },
        new() { Id = "AntiTankRifle", Name = "Anti-tank rifle", Range = 48, Pen = 2, Heavy = true, Team = true },
        new() { Id = "PIAT", Name = "PIAT", Range = 12, Pen = 5, Heavy = true, Team = true, ShapedCharge = true },
        new() { Id = "Bazooka", Name = "Bazooka", Range = 24, Pen = 5, Heavy = true, Team = true, ShapedCharge = true },
        new() { Id = "Panzerschreck", Name = "Panzerschreck", Range = 24, Pen = 6, Heavy = true, Team = true, ShapedCharge = true },
        new() { Id = "Panzerfaust", Name = "Panzerfaust", Range = 12, Pen = 6, Heavy = true, ShapedCharge = true, OneShot = true },
        new() { Id = "LightAntiTankGun", Name = "Light anti-tank gun", Range = 48, Pen = 4, He = 1, Heavy = true, Team = true, Fixed = true, AntiTankGun = true },
        new() { Id = "MediumAntiTankGun", Name = "Medium anti-tank gun", Range = 60, Pen = 5, He = 1, Heavy = true, Team = true, Fixed = true, AntiTankGun = true },
        new() { Id = "HeavyAntiTankGun", Name = "Heavy anti-tank gun", Range = 72, Pen = 6, He = 2, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, Immobile = true },
        new() { Id = "SuperHeavyAntiTankGun", Name = "Super-heavy anti-tank gun", Range = 84, Pen = 7, He = 3, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, Immobile = true },
        new() { Id = "Flamethrower", Name = "Flamethrower", Range = 6, Pen = 2, Heavy = true, Team = true, Flamethrower = true },
        new() { Id = "VehicleFlamethrower", Name = "Vehicle flamethrower", Range = 12, Pen = 2, Heavy = true, Flamethrower = true },
        new() { Id = "LightMortar", Name = "Light mortar", MinRange = 12, Range = 36, He = 1, Heavy = true, Team = true, Mortar = true },
        new() { Id = "MediumMortar", Name = "Medium mortar", MinRange = 12, Range = 60, He = 2, Heavy = true, Team = true, Fixed = true, Mortar = true },
        new() { Id = "HeavyMortar", Name = "Heavy mortar", MinRange = 12, Range = 72, He = 3, Heavy = true, Team = true, Fixed = true, Mortar = true },
        new() { Id = "LightHowitzer", Name = "Light howitzer", Range = 48, He = 2, Heavy = true, Team = true, Fixed = true, Howitzer = true, IndirectMin = 30, IndirectMax = 60 },
        new() { Id = "MediumHowitzer", Name = "Medium howitzer", Range = 60, He = 3, Heavy = true, Team = true, Fixed = true, Howitzer = true, IndirectMin = 36, IndirectMax = 72 },
        new() { Id = "HeavyHowitzer", Name = "Heavy howitzer", Range = 72, He = 4, Heavy = true, Team = true, Fixed = true, Howitzer = true, IndirectMin = 42, IndirectMax = 84, Immobile = true },
        // Weapons from the army books
        new() { Id = "CavalryCarbine", Name = "Cavalry carbine", Range = 24, Rifle = true },
        new() { Id = "Lewis", Name = "Lewis gun", Range = 36, Shots = 4, Team = true, MachineGun = true },
        new() { Id = "VickersK", Name = "Vickers K light machine gun", Range = 36, Shots = 5, Team = true, MachineGun = true },
        new() { Id = "Sturmpistole", Name = "Sturmpistole", Range = 6, Pen = 3, Heavy = true, ShapedCharge = true },
        new() { Id = "GrB39", Name = "GrB-39 grenade launcher", Range = 24, Pen = 3, He = 1, Heavy = true, Team = true, ShapedCharge = true },
        new() { Id = "VBLauncher", Name = "VB rifle grenade launcher", MinRange = 6, Range = 18, He = 1, Heavy = true, Mortar = true },
        new() { Id = "GrenadeDischarger", Name = "Grenade discharger", MinRange = 6, Range = 36, He = 1, Heavy = true, Team = true, Mortar = true },
        new() { Id = "Ampulomet", Name = "Ampulomet", Range = 24, He = 2, Heavy = true, Team = true, Fixed = true, TowAs = "LightAntiTankGun" },
        new() { Id = "SolothurnRifle", Name = "20mm anti-tank rifle", Range = 48, Shots = 2, Pen = 2, Heavy = true, Team = true, Fixed = true },
        new() { Id = "EW141", Name = "EW 141 gun", Range = 36, Shots = 2, Pen = 2, ShortPen = 2, ShortRange = 12, LongPen = -2, Heavy = true, Team = true, Fixed = true },
        new() { Id = "MaceThrower", Name = "Mace thrower", Range = 36, Pen = 7, He = 3, Heavy = true, Team = true, Fixed = true, ShapedCharge = true },
        new() { Id = "Puppchen", Name = "Püppchen launcher", Range = 30, Pen = 6, Heavy = true, Team = true, Fixed = true, ShapedCharge = true, TowAs = "LightAntiTankGun" },
        new() { Id = "Panzerbuchse", Name = "Squeeze-bore anti-tank gun", Range = 48, Pen = 4, ShortPen = 2, ShortRange = 12, LongPen = -2, He = 1, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, TowAs = "LightAntiTankGun" },
        new() { Id = "LowVelocityAntiTankGun", Name = "Low-velocity anti-tank gun", Range = 48, Pen = 3, He = 1, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, TowAs = "LightAntiTankGun" },
        new() { Id = "MediumAntiTankGun75", Name = "Medium anti-tank gun (2\" HE)", Range = 60, Pen = 5, He = 2, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, TowAs = "MediumAntiTankGun" },
        new() { Id = "HeavyAntiTankGunHe3", Name = "Heavy anti-tank gun (3\" HE)", Range = 72, Pen = 6, He = 3, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, Immobile = true, TowAs = "HeavyAntiTankGun" },
        new() { Id = "SuperHeavyAntiTankGunLightHe", Name = "Super-heavy anti-tank gun (1\" HE)", Range = 84, Pen = 7, He = 1, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, Immobile = true, TowAs = "SuperHeavyAntiTankGun" },
        new() { Id = "SuperHeavyAntiTankGun128", Name = "128mm anti-tank gun", Range = 84, Pen = 7, LongPen = 0, He = 3, Heavy = true, Team = true, Fixed = true, AntiTankGun = true, Immobile = true, TowAs = "SuperHeavyAntiTankGun" },
        new() { Id = "SpigotMortar", Name = "Blacker Bombard", Range = 24, He = 2, Heavy = true, Team = true, Fixed = true, TowAs = "LightAntiTankGun" },
        new() { Id = "Petard", Name = "Petard mortar", Range = 36, He = 4, Heavy = true, Howitzer = true, IndirectMin = 21, IndirectMax = 42 },
        new() { Id = "RocketMortar", Name = "380mm rocket mortar", Range = 36, He = 4, Heavy = true, Howitzer = true, IndirectMin = 42, IndirectMax = 42, Huge = true },
        new() { Id = "SuperHeavyMortar", Name = "Super-heavy mortar", MinRange = 12, Range = 72, He = 4, Heavy = true, Team = true, Fixed = true, Mortar = true, Immobile = true, TowAs = "HeavyHowitzer" },
        new() { Id = "SuperHeavyHowitzer", Name = "Super-heavy howitzer", Range = 72, He = 4, Heavy = true, Team = true, Fixed = true, Howitzer = true, IndirectMin = 48, IndirectMax = 84, Immobile = true, Huge = true, TowAs = "HeavyHowitzer" },
        new() { Id = "MultipleLauncher", Name = "Multiple rocket launcher", MinRange = 36, Range = 72, He = 3, Heavy = true, Team = true, Fixed = true, Mortar = true, MultipleLauncher = true, TowAs = "LightHowitzer" },
        new() { Id = "HeavyMultipleLauncher", Name = "Heavy rocket launcher", MinRange = 36, Range = 72, He = 4, Heavy = true, Team = true, Fixed = true, Mortar = true, MultipleLauncher = true, SlowReload = true, TowAs = "LightHowitzer" },
        new() { Id = "DogMine", Name = "Dog mine", Range = 18, Pen = 3, Heavy = true, OneShot = true, Dog = true },
        new() { Id = "DemolitionCharge", Name = "Demolition charge", Range = 3, He = 3, Heavy = true, OneShot = true },
    }.ToDictionary(w => w.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every weapon of the chart.</summary>
    public static IEnumerable<Weapon> All => ById.Values;

    /// <summary>The weapon with this id, or null.</summary>
    public static Weapon? Find(string id) => ById.GetValueOrDefault(id.Trim());
}

/// <summary>What an HE shell of a given template size does. Size 5 stands for the largest shells: a 4" template with more pins and hits.</summary>
public static class HeTable
{
    /// <summary>Added to the roll to wound or damage.</summary>
    public static int Pen(int size) => Math.Min(size, 4);
    /// <summary>Rolls for the pins that a hit puts on its target.</summary>
    public static int RollPins(int size, Dice d) => size > 4 ? d.D6() : size <= 2 ? d.D2() : d.D3();
    /// <summary>The average of RollPins, for forecasts.</summary>
    public static double AveragePins(int size) => size > 4 ? 3.5 : size <= 2 ? 1.5 : 2;
    /// <summary>Rolls for the hits on a unit inside a building.</summary>
    public static int RollBuildingHits(int size, Dice d) => size switch
    {
        1 => d.D3(),
        2 => d.D6(),
        3 => d.D6() + d.D6(),
        > 4 => d.D6() + d.D6() + d.D6() + d.D6(),
        _ => d.D6() + d.D6() + d.D6()
    };
    /// <summary>The average of RollBuildingHits, for forecasts.</summary>
    public static double AverageBuildingHits(int size) => size switch { 1 => 2, 2 => 3.5, 3 => 7, > 4 => 14, _ => 10.5 };
}

/// <summary>All of the game's dice come from here, so a game with the same seed plays out the same way.</summary>
public class Dice(int seed)
{
    private readonly Random _random = new(seed);
    /// <summary>A die with six sides.</summary>
    public virtual int D6() => _random.Next(1, 7);
    /// <summary>A D6 halved.</summary>
    public int D3() => (D6() + 1) / 2;
    /// <summary>A D6 that gives 1 or 2.</summary>
    public int D2() => (D6() + 2) / 3;
    /// <summary>A number from 0 to one below count, for drawing dice and other choices.</summary>
    public virtual int Pick(int count) => _random.Next(count);
}
