using System.Globalization;
using System.Reflection;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>
/// Rule values that players like to change by agreement. The defaults are the third edition rulebook's.
/// They are read from Data\RuleSettings.xml, so house rules need no rebuild.
/// </summary>
public sealed class RuleSettings
{
    /// <summary>A passed order test removes one pin before the order is carried out (as in second edition).</summary>
    public bool PassedOrderTestRemovesPin { get; set; } = true;
    /// <summary>An order test of two ones clears every pin (community reference sheet).</summary>
    public bool DoubleOneClearsPins { get; set; } = true;
    /// <summary>A target can only fire at an assaulting unit that starts further away than this, in inches.</summary>
    public double ReactionFireMinDistance { get; set; } = 6;
    /// <summary>A unit takes a morale check when one attack removes at least this share of its models.</summary>
    public double MoraleCheckCasualtyShare { get; set; } = 0.5;
    /// <summary>Added to the D6 hits of a flamethrower on a vehicle.</summary>
    public int VehicleFlamethrowerBonusHits { get; set; } = 1;
    /// <summary>D6 needed to fire a unit that is still on Ambush at the end of the turn.</summary>
    public int AmbushEndOfTurnRoll { get; set; } = 4;
    /// <summary>Medic: D6 needed to ignore a casualty from small arms within 6".</summary>
    public int MedicRoll { get; set; } = 6;
    /// <summary>Gun shields count as this cover against small arms from the front.</summary>
    public Cover GunShieldCover { get; set; } = Cover.Soft;
    /// <summary>D6 needed to hit a stationary vehicle in an assault, one that advanced, and one that ran.</summary>
    public int AssaultHitStationaryVehicle { get; set; } = 4;
    /// <summary>The same for a vehicle that advanced.</summary>
    public int AssaultHitAdvancedVehicle { get; set; } = 6;
    /// <summary>The same for a vehicle that ran.</summary>
    public int AssaultHitRunningVehicle { get; set; } = 6;
    /// <summary>A building comes down when one HE shell scores this many hits.</summary>
    public int BuildingCollapseHits { get; set; } = 10;
    /// <summary>Hits each unit aboard takes when its transport is destroyed: a D6 when true.</summary>
    public bool PassengersHitWhenTransportDestroyed { get; set; } = true;
    /// <summary>Distance beyond which infiltrators may deploy from the enemy, in inches.</summary>
    public double InfiltratorDistance { get; set; } = 12;

    /// <summary>Every value is the usual one: no house rules.</summary>
    public bool AreUsual()
    {
        var usual = new RuleSettings();
        return typeof(RuleSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).All(p => Equals(p.GetValue(this), p.GetValue(usual)));
    }

    /// <summary>Reads settings; elements that are missing keep their default.</summary>
    public static RuleSettings Load(string path)
    {
        if (!File.Exists(path)) return new();
        try { return Read(XDocument.Load(path).Root!); }
        catch (InvalidDataException ex) { throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex); }
    }

    /// <summary>Reads settings from XML. Every element has the name of one of the properties here.</summary>
    public static RuleSettings Read(XElement root)
    {
        var settings = new RuleSettings();
        foreach (var e in root.Elements())
        {
            var p = typeof(RuleSettings).GetProperty(e.Name.LocalName, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new InvalidDataException($"unknown setting '{e.Name.LocalName}'.");
            try
            {
                object value = p.PropertyType.IsEnum
                    ? Enum.Parse(p.PropertyType, e.Value.Trim(), true)
                    : Convert.ChangeType(e.Value.Trim(), p.PropertyType, CultureInfo.InvariantCulture);
                p.SetValue(settings, value);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                throw new InvalidDataException($"'{e.Value}' is not valid for {p.Name}.");
            }
        }
        return settings;
    }
}
