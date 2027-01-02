using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>XML helpers that report the file and line of a mistake.</summary>
internal static class Xml
{
    /// <summary>Loads a file and checks the name of its outermost element.</summary>
    public static XElement Load(string path, string rootName)
    {
        try
        {
            var root = XDocument.Load(path, LoadOptions.SetLineInfo).Root!;
            if (root.Name.LocalName != rootName)
                throw new InvalidDataException($"{Path.GetFileName(path)}: expected <{rootName}>, found <{root.Name.LocalName}>.");
            return root;
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    /// <summary>An error that names the line the element is on.</summary>
    public static XmlMistakeException Error(XElement e, string message) => new XmlMistakeException(e, message);

    /// <summary>An attribute without spaces around it; null when it is missing or empty.</summary>
    public static string? Text(this XElement e, string name)
    {
        var v = e.Attribute(name)?.Value.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    /// <summary>An attribute that has to be there.</summary>
    public static string Required(this XElement e, string name) =>
        e.Text(name) ?? throw Error(e, $"the attribute '{name}' is missing.");

    /// <summary>A number; without a fallback the attribute has to be there.</summary>
    public static double Number(this XElement e, string name, double? fallback = null)
    {
        var v = e.Text(name);
        if (v is null) return fallback ?? throw Error(e, $"the attribute '{name}' is missing.");
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            ? d : throw Error(e, $"{name}=\"{v}\" is not a number.");
    }

    /// <summary>A whole number; without a fallback the attribute has to be there.</summary>
    public static int Int(this XElement e, string name, int? fallback = null)
    {
        var d = e.Number(name, fallback);
        return d == Math.Floor(d) && Math.Abs(d) < 1e6 ? (int)d : throw Error(e, $"{name}=\"{d}\" must be a whole number.");
    }

    /// <summary>An attribute that is true or false; false when it is missing.</summary>
    public static bool Flag(this XElement e, string name) => e.Text(name) switch
    {
        null => false,
        var v when bool.TryParse(v, out var b) => b,
        var v => throw Error(e, $"{name}=\"{v}\" must be true or false.")
    };

    /// <summary>An attribute that has to be one of the names of an enum, in any case of letters.</summary>
    public static T Choice<T>(this XElement e, string name, T? fallback = null) where T : struct, Enum
    {
        var v = e.Text(name);
        if (v is null) return fallback ?? throw Error(e, $"the attribute '{name}' is missing.");
        return Enum.TryParse<T>(v, true, out var r) && Enum.IsDefined(r)
            ? r : throw Error(e, $"{name}=\"{v}\" must be one of {string.Join(", ", Enum.GetNames<T>())}.");
    }

    /// <summary>The parts of an attribute that holds several words, separated by commas or semicolons.</summary>
    public static IEnumerable<string> List(this XElement e, string name) =>
        (e.Text(name) ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Reads an army from XML. The format is described in Data\README.md.</summary>
public static class ArmyFile
{
    /// <summary>Rules that go by another name since the rulebook was put in.</summary>
    internal static string Current(string rule) => rule switch
    {
        "Observer" => Rules.ArtilleryObserver, "AntiTankGrenades" => Rules.TankHunters, "ToughAsOldBoots" => Rules.FixBayonets, "RapidFire" => Rules.ArtillerySupport, _ => rule
    };

    /// <summary>Reads an army file. A mistake in it is reported with the file's name and the line.</summary>
    public static Army Load(string path)
    {
        try { return Read(Xml.Load(path, "Army")); }
        catch (XmlMistakeException ex)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    /// <summary>Makes an army from its XML, and notes what is unusual about the list in its warnings.</summary>
    public static Army Read(XElement root)
    {
        var army = new Army { Name = root.Required("name"), Nation = root.Text("nation") ?? "", Source = root };
        foreach (var r in root.List("rules").Select(Current))
        {
            army.ArmyRules.Add(r);
            if (!Rules.Known.Contains(r)) army.Warnings.Add($"Army rule '{r}' is not simulated.");
        }

        var custom = root.Element("Weapons")?.Elements("Weapon").Select(ReadWeapon)
            .ToDictionary(w => w.Id, StringComparer.OrdinalIgnoreCase) ?? [];

        foreach (var p in root.Elements("Platoon"))
        {
            var type = p.Text("type") ?? "Rifle";
            var name = p.Text("name") ?? type + " platoon";
            army.Platoons.Add((name, type));
            foreach (var u in p.Elements("Unit"))
            {
                var unit = ReadUnit(u, name, custom, army);
                army.Units.Add(unit);
                if (u.Flag("spotter")) army.Units.Add(new Unit
                {
                    Id = unit.Id + " spotter", Name = unit.Name + " spotter", Type = UnitType.Infantry, Quality = unit.Quality, Platoon = name, SpotterFor = unit, Entry = unit.Entry,
                    SpecialRules = { Rules.Spotter, Rules.Infiltrator }, Figures = { new Figure { Name = "Spotter" } }
                });
            }
        }
        if (army.Units.Count == 0) throw Xml.Error(root, "the army has no <Platoon> with <Unit> elements.");

        var duplicate = army.Units.GroupBy(u => u.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) throw Xml.Error(root, $"two units have the id '{duplicate.Key}'.");
        // Older lists have the mortar's spotter as a unit of its own
        foreach (var s in army.Units.Where(u => u.Has(Rules.Spotter) && u.SpotterFor is null).ToList())
            s.SpotterFor = army.Units.FirstOrDefault(u => u.Weapons.Any(w => w.Mortar || w.Howitzer) && army.Units.All(o => o.SpotterFor != u));
        CheckTransports(root, army);
        CheckList(army, root.Int("pointsLimit", 0), root.Int("orderDiceLimit", 0));
        return army;
    }

    /// <summary>A weapon of the army's own: a new one, or one from the chart with some numbers changed.</summary>
    private static Weapon ReadWeapon(XElement e)
    {
        var id = e.Required("id");
        var basis = e.Text("basedOn") is { } b
            ? WeaponChart.Find(b) ?? throw Xml.Error(e, $"basedOn=\"{b}\" is not a weapon in the weapons chart.")
            : new Weapon { Id = id, Name = id };
        var w = basis with
        {
            Id = id, Name = e.Text("name") ?? id,
            Range = e.Number("range", basis.Range), MinRange = e.Number("minRange", basis.MinRange),
            Shots = e.Int("shots", basis.Shots), Pen = e.Int("pen", basis.Pen), He = e.Int("he", basis.He),
            Heavy = basis.Heavy || e.Int("pen", 0) > 0 || e.Int("he", 0) > 0
        };
        if (w.Range <= 0) throw Xml.Error(e, "a weapon needs a range.");
        if (w.Shots is < 1 or > 40) throw Xml.Error(e, "shots must be 1 to 40.");
        if (w.He is < 0 or > 4) throw Xml.Error(e, "he must be 0 to 4 (the template's diameter in inches).");
        return w;
    }

    /// <summary>One unit with its men, its guns and its rules.</summary>
    private static Unit ReadUnit(XElement e, string platoon, Dictionary<string, Weapon> custom, Army army)
    {
        Weapon? FindWeapon(XElement at, string? id)
        {
            if (id is null || id.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
            return custom.GetValueOrDefault(id) ?? WeaponChart.Find(id)
                ?? throw Xml.Error(at, $"unknown weapon '{id}'. Known: {string.Join(", ", WeaponChart.All.Select(w => w.Id))}.");
        }

        var name = e.Required("name");
        var type = e.Choice<UnitType>("type");
        var dv = 0;
        if (type == UnitType.Vehicle)
        {
            dv = e.Int("damageValue");
            if (dv is < 3 or > 12) throw Xml.Error(e, "damageValue must be 3 to 12: 6 for a soft-skin, 7 for an armoured car, 11 for a super-heavy tank.");
        }
        var unit = new Unit
        {
            Id = e.Text("id") ?? $"{name} #{army.Units.Count + 1}", Name = name, Type = type, Platoon = platoon,
            Quality = e.Choice<Quality>("quality"), Points = e.Int("points"), DamageValue = dv,
            Drive = type == UnitType.Vehicle ? e.Choice<Drive>("drive") : Drive.Tracked,
            HullLength = e.Number("length", 5), HullWidth = e.Number("width", 2.5),
            TransportCapacity = e.Int("transport", 0), StartsIn = e.Text("startsIn"), Slot = e.Text("slot"), Entry = e.Text("entry"), FullSize = e.Flag("fullSize"),
            Tow = new((e.Text("tow") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase)
        };
        if (unit.HullLength is < 1 or > 14 || unit.HullWidth is < 1 or > 8) throw Xml.Error(e, "the hull's length or width is out of range.");
        foreach (var r in e.List("rules").Select(Current))
        {
            unit.SpecialRules.Add(r);
            if (!Rules.Known.Contains(r)) army.Warnings.Add($"{name}: the rule '{r}' is not simulated.");
        }

        foreach (var m in e.Elements("Model"))
        {
            var count = m.Int("count", 1);
            if (count is < 1 or > 30) throw Xml.Error(m, "count must be 1 to 30.");
            for (var i = 0; i < count; i++)
                unit.Figures.Add(new Figure
                {
                    Name = m.Text("name") ?? "Soldier", Weapon = FindWeapon(m, m.Text("weapon") ?? "Rifle"),
                    Extra = FindWeapon(m, m.Text("extra") ?? (unit.Has(Rules.DogMines) ? "DogMine" : null)), Leader = m.Flag("leader"), Tough = m.Flag("tough")
                });
        }
        foreach (var g in e.Elements("Weapon"))
        {
            var count = g.Int("count", 1);
            if (count is < 1 or > 10) throw Xml.Error(g, "count must be 1 to 10.");
            for (var i = 0; i < count; i++)
                unit.Guns.Add(new Gun
                {
                    Weapon = FindWeapon(g, g.Required("type")) ?? throw Xml.Error(g, "a mounted weapon cannot be None."),
                    Mount = g.Choice<Mount>("mount", type == UnitType.Artillery ? Mount.Hull : Mount.Turret)
                });
        }

        if (type != UnitType.Vehicle && unit.Figures.Count is 0 or > 30) throw Xml.Error(e, "the unit needs 1 to 30 <Model> men.");
        if (type == UnitType.Artillery && unit.Guns.Count is 0 or > 4) throw Xml.Error(e, "an artillery unit needs a <Weapon>.");
        if (type == UnitType.Vehicle && unit.Slot is "Transport") unit.SpecialRules.Add(Rules.Transport);
        if (type == UnitType.Infantry && unit.Guns.Count > 0) throw Xml.Error(e, "infantry weapons belong on <Model weapon=\"...\">.");
        return unit;
    }

    /// <summary>Checks that the units that start in a transport fit into it.</summary>
    private static void CheckTransports(XElement root, Army army)
    {
        foreach (var g in army.Units.Where(u => u.StartsIn is not null).GroupBy(u => u.StartsIn!, StringComparer.OrdinalIgnoreCase))
        {
            var u = g.First();
            var t = army.Units.FirstOrDefault(x => x.Id.Equals(g.Key, StringComparison.OrdinalIgnoreCase))
                ?? throw Xml.Error(root, $"{u.Name} starts in '{u.StartsIn}', which is not the id of a unit.");
            if (g.FirstOrDefault(x => x.IsVehicle || x.Has(Rules.Cavalry) || x.Has(Rules.Motorcycles)) is { } odd) throw Xml.Error(root, $"{odd.Name}: only men on foot and guns can start in a transport.");
            if (g.FirstOrDefault(x => x.Type == UnitType.Artillery) is { } gun)
            {
                if (g.Count() > 1) throw Xml.Error(root, $"{t.Name} tows {gun.Name}, so it can carry nobody else.");
                if (!t.RoomFor(gun)) throw Xml.Error(root, $"{t.Name} cannot tow {gun.Name}.");
            }
            else if (g.Sum(x => x.Seats) is var men && men > t.TransportCapacity) throw Xml.Error(root, $"{string.Join(" and ", g.Select(x => x.Name))} ({men} men) do not fit in {t.Name} ({t.TransportCapacity}).");
        }
    }

    /// <summary>Compares the list with the rulebook's force selection. These are warnings: any list can be played.</summary>
    private static void CheckList(Army army, int pointsLimit, int diceLimit)
    {
        var own = army.Units.Where(u => u.SpotterFor is null).ToList();
        if (pointsLimit > 0 && army.Points > pointsLimit) army.Warnings.Add($"The army is {army.Points} points, over its limit of {pointsLimit}.");
        if (diceLimit > 0 && own.Count > diceLimit) army.Warnings.Add($"The army has {own.Count} order dice, over its limit of {diceLimit}.");
        foreach (var u in own.Where(u => u.Points <= 0)) army.Warnings.Add($"{u.Name} has no points yet: take them from your Army Book.");

        bool IsRifle(string t) => t.Contains("Rifle", StringComparison.OrdinalIgnoreCase);
        var rifle = army.Platoons.Count(p => IsRifle(p.Type));
        if (rifle == 0) army.Warnings.Add("The army has no Rifle Platoon, which every army must include.");
        foreach (var g in army.Platoons.Where(p => !IsRifle(p.Type)).GroupBy(p => p.Type, StringComparer.OrdinalIgnoreCase))
            if (g.Count() > rifle) army.Warnings.Add($"{g.Count()} {g.Key} platoons but only {rifle} Rifle Platoon(s): each type is limited to the number of Rifle Platoons.");
        if (own.Count(u => u.Has(Rules.CompanyCommander)) > 1) army.Warnings.Add("The army has more than one Company Commander.");
        foreach (var p in army.Platoons.Distinct()) Selector.Check(p.Name, p.Type, own.Where(u => u.Platoon == p.Name).ToList(), army.Warnings);
    }
}
