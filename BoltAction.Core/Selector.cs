namespace BoltAction.Core;

/// <summary>The rulebook's platoon selectors: what each kind of platoon must and may contain.</summary>
public static class Selector
{
    /// <summary>One line of a selector. Slots that belong together share a line.</summary>
    public sealed record Line(string Name, string[] Slots, int Min, int Max);

    /// <summary>The kinds of platoon.</summary>
    public static readonly string[] Types = ["Rifle", "Engineer", "Heavy Weapons", "Artillery", "Armoured", "Recce"];

    /// <summary>The officer that nearly every platoon needs.</summary>
    private static readonly Line Commander = new("platoon commander", ["Commander"], 1, 1);
    /// <summary>The lines of each kind of platoon.</summary>
    private static readonly Dictionary<string, Line[]> ByType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Rifle"] =
        [
            Commander, new("infantry squad", ["Squad"], 2, 4), new("medic", ["Medic"], 0, 1), new("forward observer", ["Observer"], 0, 1),
            new("sniper team", ["Sniper"], 0, 1), new("anti-tank team", ["AntiTank"], 0, 1), new("light mortar team", ["LightMortar"], 0, 2)
        ],
        ["Engineer"] = [Commander, new("engineer squad", ["Engineer"], 2, 4), new("flamethrower team", ["Flamethrower"], 0, 3)],
        ["Heavy Weapons"] =
        [
            Commander, new("machine gun or mortar team", ["MachineGun", "Mortar", "LightMortar"], 2, 8), new("mortar team", ["Mortar", "LightMortar"], 0, 5),
            new("machine gun team", ["MachineGun"], 0, 5), new("anti-tank team", ["AntiTank"], 0, 3)
        ],
        ["Artillery"] = [Commander, new("gun", ["Artillery"], 1, 4)],
        ["Armoured"] = [new("vehicle", ["Vehicle", "ArmouredCar"], 2, 5)],
        ["Recce"] = [Commander, new("infantry squad", ["Squad"], 1, 4), new("forward observer", ["Observer"], 0, 1), new("anti-tank team", ["AntiTank"], 0, 1)]
    };

    /// <summary>What a platoon of this type is made of, or null when there is no such type.</summary>
    public static IReadOnlyList<Line>? Of(string type) => ByType.GetValueOrDefault(type.Replace("Platoon", "", StringComparison.OrdinalIgnoreCase).Trim());

    /// <summary>The slot a unit fills. Light mortars have a place of their own, and squads of engineers count as engineers.</summary>
    public static string? SlotOf(Unit u) => u.Slot is not null
        ? u.Slot == "Mortar" && u.Weapons.All(w => !w.Fixed) ? "LightMortar" : u.Slot == "Squad" && u.Has(Rules.Engineers) ? "Engineer" : u.Slot
        : u.Has(Rules.CompanyCommander) ? "CompanyCommander" : u.Has(Rules.PlatoonCommander) ? "Commander" : u.Has(Rules.Medic) ? "Medic" : u.IsObserver ? "Observer"
        : u.Type == UnitType.Artillery ? "Artillery" : u.IsVehicle ? u.TransportCapacity > 0 && u.Weapons.All(w => w.MachineGun) ? "Transport" : "Vehicle"
        : u.Weapons.Any(w => w.Sniper) ? "Sniper" : u.Weapons.Any(w => w.Mortar) && u.Figures.Count <= 5 ? u.HasFixedWeapon ? "Mortar" : "LightMortar"
        : u.HasFixedWeapon ? "MachineGun" : u.Figures.Count <= 3 && u.Weapons.Any(w => w.Flamethrower) ? "Flamethrower"
        : u.Figures.Count <= 3 && u.Weapons.Any(w => w.Heavy) ? "AntiTank" : u.Figures.Count >= 4 ? u.Has(Rules.Engineers) ? "Engineer" : "Squad" : null;

    /// <summary>Compares a platoon with its selector and adds what is wrong to the warnings.</summary>
    public static void Check(string name, string type, List<Unit> units, List<string> warnings)
    {
        if (Of(type) is not { } lines) return;
        // The company commander belongs to no platoon, and each unit may have its transport
        var armour = type.StartsWith("Armoured", StringComparison.OrdinalIgnoreCase);
        string? In(Unit u) => armour && u.IsVehicle && u.Has(Rules.CommandVehicle) ? "Vehicle" : SlotOf(u);
        var slots = units.Select(u => (Unit: u, Slot: In(u))).Where(x => x.Slot is not (null or "CompanyCommander" or "Transport" or "Ambulance")).ToList();
        foreach (var l in lines)
        {
            var n = slots.Count(x => l.Slots.Contains(x.Slot));
            if (n < l.Min) warnings.Add($"{name} needs {(l.Min == 1 ? "a" : l.Min)} {l.Name}{(l.Min == 1 ? "" : "s")}{(n > 0 ? $", and has {n}" : "")}.");
            if (n > l.Max) warnings.Add($"{name} has {n} {l.Name}s, and may have {l.Max}.");
        }
        foreach (var x in slots.Where(x => x.Slot != "Support" && !lines.Any(l => l.Slots.Contains(x.Slot)))) warnings.Add($"{x.Unit.Name} has no place in a {type} platoon.");
        var transports = units.Where(u => In(u) is "Transport" or "Ambulance").ToList();
        var men = units.Count(u => !u.IsVehicle);
        if (transports.Count > men) warnings.Add($"{name} has {transports.Count} transports for {men} units: one each at most.");
        if (armour && !units.Any(u => u.IsVehicle && u.Has(Rules.CommandVehicle))) warnings.Add($"{name} needs a command vehicle.");
        if (type.StartsWith("Recce", StringComparison.OrdinalIgnoreCase))
        {
            var foot = units.Where(u => u.Type == UnitType.Infantry && !u.Has(Rules.Cavalry) && !u.Has(Rules.Motorcycles) && !u.Has(Rules.CompanyCommander)).Sum(u => u.Seats);
            if (transports.Where(t => t.Has(Rules.Recce)).Sum(t => t.TransportCapacity) < foot) warnings.Add($"{name} needs Recce transports for all of its men ({foot}).");
        }
    }
}
