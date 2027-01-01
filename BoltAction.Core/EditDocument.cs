using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>A mistake in an army or battlefield file, with the element it is in.</summary>
public sealed class XmlMistakeException(XElement element, string problem)
    : Exception($"Line {((IXmlLineInfo)element).LineNumber}, <{element.Name.LocalName}>: {problem}")
{
    /// <summary>The element that was changed.</summary>
    public XElement Element { get; } = element;
    /// <summary>The mistake without the line number, for a screen where lines mean nothing.</summary>
    public string Problem { get; } = problem;
}

/// <summary>
/// An army or battlefield file being edited. It changes the XML itself, so comments and anything the
/// editors do not know about survive.
/// </summary>
public sealed class EditDocument
{
    private const int MaxUndo = 200;
    private readonly List<string> _undo = [];
    private object? _lastKey;
    private XDocument _xml;

    /// <summary>The outermost element.</summary>
    public XElement Root => _xml.Root!;
    /// <summary>Where the document was loaded from or saved last; null for a new one.</summary>
    public string? FilePath { get; private set; }
    /// <summary>There are changes that have not been saved.</summary>
    public bool Dirty { get; private set; }
    /// <summary>There is a step to take back.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Something changed. True when elements were replaced, so that a view has to look them up again.</summary>
    public event Action<bool>? Changed;

    /// <summary>A new document that has no file yet.</summary>
    public EditDocument(string xml) => _xml = XDocument.Parse(xml);

    /// <summary>A document that came from somewhere else and has not been saved.</summary>
    public static EditDocument Unsaved(XElement root) => new(root.ToString()) { Dirty = true };

    /// <summary>A document that came from a file.</summary>
    private EditDocument(XDocument xml, string path) => (_xml, FilePath) = (xml, path);

    /// <summary>Opens a file to edit it. Comments and formatting stay as they are.</summary>
    public static EditDocument Load(string path, string rootName)
    {
        Xml.Load(path, rootName); // reports a wrong or broken file by name
        return new(XDocument.Load(path), path);
    }

    /// <summary>Changes the document as one undo step. Changes in a row with the same key count as one step.</summary>
    public void Change(Action act, object? key = null, bool replaced = false)
    {
        if (key is null || !key.Equals(_lastKey))
        {
            _undo.Add(_xml.ToString());
            if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        }
        _lastKey = key;
        act();
        Dirty = true;
        Changed?.Invoke(replaced);
    }

    /// <summary>Sets an attribute; an empty value removes it.</summary>
    public void Set(XElement e, string attribute, string? value)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value;
        if (e.Attribute(attribute)?.Value == value) return;
        Change(() => e.SetAttributeValue(attribute, value), (e, attribute));
    }

    /// <summary>Ends a run of changes that count as one undo step.</summary>
    public void EndStep() => _lastKey = null;

    /// <summary>Takes back the last step.</summary>
    public void Undo()
    {
        if (!CanUndo) return;
        var declaration = _xml.Declaration;
        _xml = XDocument.Parse(_undo[^1]);
        _xml.Declaration = declaration;
        _undo.RemoveAt(_undo.Count - 1);
        _lastKey = null;
        Dirty = true;
        Changed?.Invoke(true);
    }

    /// <summary>Writes the document to a file, which becomes its file from now on.</summary>
    public void Save(string path)
    {
        _xml.Declaration ??= new("1.0", "utf-8", null);
        // Write beside the old file first, so that a failure leaves it whole
        var temporary = path + ".tmp";
        _xml.Save(temporary);
        File.Move(temporary, path, true);
        FilePath = path;
        Dirty = false;
        _lastKey = null;
    }

    /// <summary>Where an element is, as child positions from the root; used to find it again after an undo.</summary>
    public static IReadOnlyList<int> PathOf(XElement e) =>
        e.AncestorsAndSelf().Reverse().Skip(1).Select(x => x.ElementsBeforeSelf().Count()).ToList();

    /// <summary>The element at the end of a path of child numbers; null when it is gone.</summary>
    public XElement? Find(IEnumerable<int> path)
    {
        XElement? e = Root;
        foreach (var i in path) e = e?.Elements().ElementAtOrDefault(i);
        return e;
    }
}

/// <summary>Moves, resizes and mirrors the shapes in a battlefield file.</summary>
public static class ShapeEdit
{
    /// <summary>A number as it is written to the file: at most two decimals, and a point whatever Windows is set to.</summary>
    public static string Text(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The shape is a list of corners.</summary>
    public static bool IsOutline(XElement e) => e.Attribute("points") is not null;
    /// <summary>The shape is a circle.</summary>
    public static bool IsCircle(XElement e) => !IsOutline(e) && e.Attribute("radius") is not null;
    /// <summary>The element is a single point: an objective.</summary>
    public static bool IsPoint(XElement e) => e.Name.LocalName == "Objective";

    /// <summary>A number from an attribute; 0 when there is none or it makes no sense yet.</summary>
    public static double Get(XElement e, string name) =>
        double.TryParse(e.Attribute(name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : 0;

    /// <summary>Writes a number to an attribute.</summary>
    private static void Put(XElement e, string name, double v) => e.SetAttributeValue(name, Text(v));

    /// <summary>The outline on the table, or null while its numbers make no sense.</summary>
    public static IReadOnlyList<Vec2>? Outline(XElement e)
    {
        try { return IsPoint(e) ? [new(Get(e, "x"), Get(e, "y"))] : Battlefield.ReadShape(e); }
        catch (XmlMistakeException) { return null; }
    }

    /// <summary>Writes the corners of an outline.</summary>
    public static void SetOutline(XElement e, IEnumerable<Vec2> points) =>
        e.SetAttributeValue("points", string.Join(" ", points.Select(p => $"{Text(p.X)},{Text(p.Y)}")));

    /// <summary>The point that moving snaps to the grid: the top left corner, a circle's centre, an outline's first corner.</summary>
    public static Vec2 Anchor(XElement e) => IsOutline(e) ? Outline(e)?[0] ?? default : new(Get(e, "x"), Get(e, "y"));

    /// <summary>Moves a shape so that its anchor is at a point.</summary>
    public static void MoveTo(XElement e, Vec2 anchor)
    {
        if (IsOutline(e))
        {
            if (Outline(e) is { } points) SetOutline(e, points.Select(p => p + (anchor - points[0])).ToList());
            return;
        }
        Put(e, "x", anchor.X);
        Put(e, "y", anchor.Y);
    }

    /// <summary>Sets a rectangle from two opposite corners on the table, keeping its rotation.</summary>
    public static void SetCorners(XElement e, Vec2 fixedCorner, Vec2 dragged, double snap)
    {
        var turn = Get(e, "rotation") * Math.PI / 180;
        var d = dragged - fixedCorner;
        double Size(double v) => Math.CopySign(Math.Max(snap > 0 ? snap : 0.3, snap > 0 ? Math.Round(Math.Abs(v) / snap) * snap : Math.Abs(v)), v);
        var w = Size(d.X * Math.Cos(turn) + d.Y * Math.Sin(turn));
        var h = Size(-d.X * Math.Sin(turn) + d.Y * Math.Cos(turn));
        var centre = fixedCorner + (Vec2.FromAngle(turn, w) + Vec2.FromAngle(turn + Math.PI / 2, h)) * 0.5;
        Put(e, "width", Math.Abs(w));
        Put(e, "height", Math.Abs(h));
        Put(e, "x", centre.X - Math.Abs(w) / 2);
        Put(e, "y", centre.Y - Math.Abs(h) / 2);
    }

    /// <summary>The ends of a hedge, wall or road: the middles of a rectangle's two short sides.</summary>
    public static (Vec2 A, Vec2 B) Ends(XElement e)
    {
        double w = Get(e, "width"), h = Get(e, "height"), turn = Get(e, "rotation") * Math.PI / 180;
        var centre = new Vec2(Get(e, "x") + w / 2, Get(e, "y") + h / 2);
        var half = w >= h ? Vec2.FromAngle(turn, w / 2) : Vec2.FromAngle(turn + Math.PI / 2, h / 2);
        return (centre - half, centre + half);
    }

    /// <summary>Lays a rectangle of some thickness from one point to another.</summary>
    public static void SetEnds(XElement e, Vec2 a, Vec2 b, double thickness)
    {
        var length = Math.Max(a.DistanceTo(b), 0.5);
        var centre = (a + b) * 0.5;
        Put(e, "x", centre.X - length / 2);
        Put(e, "y", centre.Y - thickness / 2);
        Put(e, "width", length);
        Put(e, "height", thickness);
        var degrees = Math.Round((b - a).Angle * 180 / Math.PI, 2);
        e.SetAttributeValue("rotation", degrees == 0 ? null : Text(degrees));
    }

    /// <summary>Turns the piece half around the table's centre, so that both sides get the same terrain.</summary>
    public static void Mirror(XElement e, double tableWidth, double tableHeight)
    {
        foreach (var name in new[] { "owner", "side" })
            if (e.Attribute(name) is { } side) side.Value = side.Value == "player" ? "computer" : "player";
        if (IsOutline(e))
        {
            if (Outline(e) is { } points) SetOutline(e, points.Select(p => new Vec2(tableWidth - p.X, tableHeight - p.Y)).ToList());
            return;
        }
        Put(e, "x", tableWidth - Get(e, "x") - Get(e, "width"));
        Put(e, "y", tableHeight - Get(e, "y") - Get(e, "height"));
    }
}

/// <summary>Starting points for new armies, units and battlefields.</summary>
public static class Templates
{
    /// <summary>Common units. Their points are left at 0, because only the Army Book has them.</summary>
    public static IReadOnlyList<XElement> Units { get; } = XElement.Parse("""
        <Units>
          <Unit name="Platoon Commander" type="Infantry" quality="Regular" points="0" rules="PlatoonCommander">
            <Model name="Officer" weapon="SMG" leader="true"/><Model name="Runner" weapon="Rifle" count="1"/>
          </Unit>
          <Unit name="Infantry Squad" type="Infantry" quality="Regular" points="0">
            <Model name="NCO" weapon="SMG" leader="true"/><Model name="Gunner" weapon="LMG"/><Model name="Loader" weapon="None"/><Model name="Rifleman" weapon="Rifle" count="7"/>
          </Unit>
          <Unit name="Medic" type="Infantry" quality="Regular" points="0" rules="Medic"><Model name="Medic" weapon="None"/></Unit>
          <Unit name="Forward Observer" type="Infantry" quality="Regular" points="0" rules="ArtilleryObserver"><Model name="Observer" weapon="Pistol"/></Unit>
          <Unit name="Machine Gun Team" type="Infantry" quality="Regular" points="0"><Model name="Gunner" weapon="MMG"/><Model name="Crew" weapon="None" count="2"/></Unit>
          <Unit name="Light Mortar Team" type="Infantry" quality="Regular" points="0"><Model name="Gunner" weapon="LightMortar"/><Model name="Crew" weapon="None"/></Unit>
          <Unit name="Medium Mortar Team" type="Infantry" quality="Regular" points="0" spotter="true"><Model name="Gunner" weapon="MediumMortar"/><Model name="Crew" weapon="None" count="2"/></Unit>
          <Unit name="Sniper Team" type="Infantry" quality="Veteran" points="0"><Model name="Sniper" weapon="SniperRifle"/><Model name="Assistant" weapon="Rifle"/></Unit>
          <Unit name="Anti-tank Team" type="Infantry" quality="Regular" points="0"><Model name="Gunner" weapon="Bazooka"/><Model name="Loader" weapon="Rifle"/></Unit>
          <Unit name="Flamethrower Team" type="Infantry" quality="Regular" points="0"><Model name="Gunner" weapon="Flamethrower"/><Model name="Assistant" weapon="Rifle"/></Unit>
          <Unit name="Anti-tank Gun" type="Artillery" quality="Regular" points="0" rules="GunShield"><Model name="Crew" weapon="None" count="4"/><Weapon type="MediumAntiTankGun"/></Unit>
          <Unit name="Howitzer" type="Artillery" quality="Regular" points="0" rules="GunShield"><Model name="Crew" weapon="None" count="4"/><Weapon type="LightHowitzer"/></Unit>
          <Unit name="Medium Tank" type="Vehicle" quality="Regular" points="0" damageValue="9" drive="Tracked" length="4.2" width="2">
            <Weapon type="MediumAntiTankGun" mount="Turret"/><Weapon type="MMG" mount="Coaxial"/><Weapon type="MMG" mount="Hull"/>
          </Unit>
          <Unit name="Armoured Car" type="Vehicle" quality="Regular" points="0" damageValue="7" drive="Wheeled" length="3.4" width="1.6" rules="Recce">
            <Weapon type="LightAutocannon" mount="Turret"/><Weapon type="MMG" mount="Coaxial"/>
          </Unit>
          <Unit name="Half-track" type="Vehicle" quality="Regular" points="0" damageValue="7" drive="HalfTracked" length="4.2" width="1.6" transport="12" rules="OpenTopped">
            <Weapon type="MMG" mount="Pintle"/>
          </Unit>
          <Unit name="Truck" type="Vehicle" quality="Regular" points="0" damageValue="6" drive="Wheeled" length="4.3" width="1.6" transport="12"/>
        </Units>
        """).Elements().ToList();

    /// <summary>An army to start from: a rifle platoon with an officer and two squads.</summary>
    public static EditDocument NewArmy()
    {
        var doc = new EditDocument("""<Army name="New army" pointsLimit="1250" orderDiceLimit="18"><Platoon type="Rifle" name="Rifle Platoon"/></Army>""");
        var platoon = doc.Root.Element("Platoon")!;
        foreach (var i in new[] { 0, 1, 1 }) AddUnit(platoon, Units[i]);
        return doc;
    }

    /// <summary>An empty table to start from.</summary>
    public static EditDocument NewBattlefield() => new("""
        <Battlefield name="New battlefield" width="72" height="48">
          <Description></Description>
          <Deployment zones="LongEdges" depth="12"/>
          <Scenario victory="SeekAndDestroy" deployment="PreparedPositions" turns="6"/>
          <Terrain/>
          <Objectives/>
        </Battlefield>
        """);

    /// <summary>Adds a copy of a unit to a platoon with a name and id of its own, bringing along the special weapons it uses.</summary>
    public static XElement AddUnit(XElement platoon, XElement source, XElement? after = null)
    {
        var army = platoon.Parent!;
        var unit = new XElement(source);
        var others = army.Elements("Platoon").Elements("Unit").ToList();

        unit.SetAttributeValue("name", Unique((string?)source.Attribute("name") ?? "Unit", others.Select(u => (string?)u.Attribute("name"))));
        unit.SetAttributeValue("id", Unique("unit 1", others.Select(u => (string?)u.Attribute("id"))));
        unit.SetAttributeValue("startsIn", null); // its transport has room for one unit only

        var from = source.Ancestors("Army").FirstOrDefault();
        if (from is not null && from != army) BringWeapons(unit, from, army);
        if (after is null) platoon.Add(unit); else after.AddAfterSelf(unit);
        return unit;
    }

    /// <summary>Adds a copy of a whole platoon behind it. Units that ride together in it do so in the copy as well.</summary>
    public static XElement CopyPlatoon(XElement platoon)
    {
        var army = platoon.Parent!;
        var copy = new XElement("Platoon", platoon.Attributes());
        copy.SetAttributeValue("name", Unique((string?)platoon.Attribute("name") ?? "Platoon", army.Elements("Platoon").Select(p => (string?)p.Attribute("name"))));
        platoon.AddAfterSelf(copy);
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pairs = platoon.Elements("Unit").ToList().Select(u => (From: u, To: AddUnit(copy, u))).ToList();
        foreach (var (from, to) in pairs) if ((string?)from.Attribute("id") is { } id) ids[id] = (string)to.Attribute("id")!;
        foreach (var (from, to) in pairs)
            if ((string?)from.Attribute("startsIn") is { } id) to.SetAttributeValue("startsIn", ids.GetValueOrDefault(id));
        return copy;
    }

    /// <summary>Brings along the army's own weapons that a copied unit uses. One whose name means something else here gets a new name.</summary>
    private static void BringWeapons(XElement unit, XElement from, XElement army)
    {
        static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        foreach (var weapon in from.Elements("Weapons").Elements("Weapon"))
        {
            var id = (string?)weapon.Attribute("id");
            var uses = unit.Elements().Attributes().Where(a => a.Name.LocalName is "weapon" or "extra" or "type" && Same(a.Value, id)).ToList();
            if (uses.Count == 0) continue;
            var own = army.Elements("Weapons").Elements("Weapon").ToList();
            if (own.Any(w => XNode.DeepEquals(w, weapon))) continue;
            var copy = new XElement(weapon);
            if (own.Any(w => Same((string?)w.Attribute("id"), id)))
            {
                var name = Unique(id!, own.Select(w => (string?)w.Attribute("id")));
                copy.SetAttributeValue("id", name);
                foreach (var a in uses) a.Value = name;
            }
            if (army.Element("Weapons") is not { } list) army.Add(list = new XElement("Weapons"));
            list.Add(copy);
        }
    }

    /// <summary>The name itself, or the first of "name 2", "name 3" and so on that is free.</summary>
    public static string Unique(string name, IEnumerable<string?> taken)
    {
        var used = taken.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(name)) return name;
        var stem = name.TrimEnd("0123456789".ToCharArray()).TrimEnd('#', ' ');
        // The 40 of a Pak 40 is not a count
        var mark = " ";
        if (int.TryParse(name.AsSpan(stem.Length).Trim(" #"), out var number) && number >= 20 && !used.Contains(stem) && !name.Contains('#')) (stem, mark) = (name, " #");
        else if (name.Contains(" #")) mark = " #";
        for (var i = 2; ; i++)
            if (!used.Contains($"{stem}{mark}{i}")) return $"{stem}{mark}{i}";
    }
}
