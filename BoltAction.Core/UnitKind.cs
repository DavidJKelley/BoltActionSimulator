namespace BoltAction.Core;

/// <summary>What a unit is at a glance: the symbol it gets on the table and in the lists.</summary>
public enum UnitKind
{
    Infantry, Engineers, Officer, Medic, Observer, Sniper, MachineGun, Mortar, AntiTankTeam, Flamethrower, Cavalry, Cyclists,
    AntiTankGun, FieldGun, AntiAircraftGun, RocketLauncher, Tank, AssaultGun, ArmouredCar, ArmouredTransport, Truck, Car, Ambulance
}

/// <summary>Tells what kind of unit something is from its weapons, its rules and its place in the list.</summary>
public static class UnitKinds
{
    /// <summary>The name of a kind for the legend.</summary>
    public static string Name(UnitKind k) => k switch
    {
        UnitKind.Infantry => "Infantry squad", UnitKind.MachineGun => "Machine gun", UnitKind.AntiTankTeam => "Anti-tank team", UnitKind.Cyclists => "Motorcycles, bicycles",
        UnitKind.AntiTankGun => "Anti-tank gun", UnitKind.FieldGun => "Howitzer, field gun", UnitKind.AntiAircraftGun => "Automatic cannon, flak", UnitKind.RocketLauncher => "Rocket launcher",
        UnitKind.AssaultGun => "Assault gun, tank destroyer", UnitKind.ArmouredCar => "Armoured car", UnitKind.ArmouredTransport => "Armoured transport", UnitKind.Truck => "Truck, tow",
        UnitKind.Car => "Light car", _ => k.ToString()
    };

    /// <summary>Whether a weapon is an automatic cannon.</summary>
    private static bool Cannon(Weapon w) => w.Id.Contains("Autocannon", StringComparison.OrdinalIgnoreCase);

    /// <summary>The kind of a unit.</summary>
    public static UnitKind Of(Unit u)
    {
        var weapons = u.Weapons.ToList();
        if (u.IsVehicle)
        {
            if (u.Slot == "Ambulance" || u.Has(Rules.Medic)) return UnitKind.Ambulance;
            if (weapons.Any(w => w.MultipleLauncher)) return UnitKind.RocketLauncher;
            if (u.IsTransport || u.Slot == "Transport")
                return u.Armoured ? UnitKind.ArmouredTransport : u.Drive == Drive.Wheeled && (u.HullLength < 4 || u.TransportCapacity is > 0 and <= 5) ? UnitKind.Car : UnitKind.Truck;
            if (u.Slot == "ArmouredCar" && u.Armoured) return UnitKind.ArmouredCar;
            var gun = u.Guns.FirstOrDefault()?.Weapon;
            if (u.Guns.Any(g => g.InTurret && u.Drive == Drive.Tracked && u.Armoured)) return UnitKind.Tank;
            if (u.Has(Rules.Flak) || gun is not null && Cannon(gun) && !u.Armoured) return UnitKind.AntiAircraftGun;
            if (u.Drive == Drive.Tracked && u.Armoured) return gun is null || gun.MachineGun && !u.IsTank ? UnitKind.ArmouredTransport : gun.MachineGun ? UnitKind.Tank : UnitKind.AssaultGun;
            if (u.Drive == Drive.HalfTracked) return gun is { MachineGun: false } ? UnitKind.AssaultGun : UnitKind.ArmouredTransport;
            return u.Armoured ? UnitKind.ArmouredCar : gun is { MachineGun: false } ? UnitKind.AssaultGun : u.HullLength < 4 ? UnitKind.Car : UnitKind.Truck;
        }
        if (u.Type == UnitType.Artillery)
        {
            var gun = weapons.FirstOrDefault();
            return gun is null ? UnitKind.FieldGun : gun.MultipleLauncher ? UnitKind.RocketLauncher : gun.Mortar ? UnitKind.Mortar : gun.MachineGun ? UnitKind.MachineGun
                : Cannon(gun) ? UnitKind.AntiAircraftGun : gun.AntiTankGun ? UnitKind.AntiTankGun : UnitKind.FieldGun;
        }
        if (u.Has(Rules.Medic) || u.Has(Rules.Chaplain)) return UnitKind.Medic;
        if (u.IsObserver || u.Has(Rules.Spotter)) return UnitKind.Observer;
        if (u.IsCommander || u.Slot is "Commander" or "CompanyCommander") return UnitKind.Officer;
        // A weapon makes the unit only in a team that is there to serve it
        var team = Math.Max(u.StartingStrength, u.Strength) <= 5;
        if (u.Has(Rules.Sniper) || team && weapons.Any(w => w.Sniper)) return UnitKind.Sniper;
        if (weapons.Any(w => w.Mortar && (team || w.Fixed))) return UnitKind.Mortar;
        if (weapons.Any(w => w.MachineGun && (w.Fixed || team && w.Team))) return UnitKind.MachineGun;
        if (team && weapons.Any(w => w.Flamethrower)) return UnitKind.Flamethrower;
        if (u.Slot == "AntiTank" || team && weapons.Any(w => w.Heavy && w.Pen > 0 && !w.OneShot)) return UnitKind.AntiTankTeam;
        if (u.Has(Rules.Cavalry)) return UnitKind.Cavalry;
        if (u.Has(Rules.Motorcycles) || u.Has(Rules.Bicycles)) return UnitKind.Cyclists;
        return u.Has(Rules.Engineers) || u.Slot == "Engineer" ? UnitKind.Engineers : UnitKind.Infantry;
    }
}
