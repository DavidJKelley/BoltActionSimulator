using System.Windows;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>The small silhouettes that show what a unit is, on a plate in its side's colour: yours rounded, the enemy's pointed.</summary>
public static class UnitSymbol
{
    /// <summary>The size of a plate before scaling.</summary>
    public const double Width = 32, Height = 20;

    /// <summary>The outline of each symbol, and the lines over it.</summary>
    private static readonly Dictionary<UnitKind, (Geometry Fill, Geometry? Lines)> Shapes = new()
    {
        // Filled outlines, then lines, in a box of 32 by 20 that faces right
        [UnitKind.Infantry] = Of(Man(8, 4.5) + Man(16, 3) + Man(24, 4.5)),
        [UnitKind.Engineers] = Of("M9,3 C14,0.5 19,1.5 23,6 L21.6,7.2 C18,4.6 14,4.2 10,5 Z", "M16,4.5 L10,17"),
        [UnitKind.Officer] = Of("M16,2 L18.3,7.6 L24.4,8 L19.7,11.9 L21.2,17.8 L16,14.5 L10.8,17.8 L12.3,11.9 L7.6,8 L13.7,7.6 Z"),
        [UnitKind.Medic] = Of("M13.4,2.5 H18.6 V7.4 H23.5 V12.6 H18.6 V17.5 H13.4 V12.6 H8.5 V7.4 H13.4 Z"),
        [UnitKind.Observer] = Of("M7,14 A4,4 0 1 1 15,14 A4,4 0 1 1 7,14 Z M17,14 A4,4 0 1 1 25,14 A4,4 0 1 1 17,14 Z M9.5,9.5 L11,3 H14 L15,12 Z M22.5,9.5 L21,3 H18 L17,12 Z"),
        [UnitKind.Sniper] = Of("M14.6,10 A1.4,1.4 0 1 1 17.4,10 A1.4,1.4 0 1 1 14.6,10 Z", "M10,10 A6,6 0 1 1 22,10 A6,6 0 1 1 10,10 Z M16,1.5 V6.5 M16,13.5 V18.5 M7.5,10 H12.5 M19.5,10 H24.5"),
        [UnitKind.MachineGun] = Of("M7,6 H18 V10 H7 Z M18,7 H28 V8.8 H18 Z M4,7 H7 V11 H4 Z M10,10 H14 V13.5 H10 Z", "M14,10 L8,17.5 M15,10 L21,17.5"),
        [UnitKind.Mortar] = Of("M9,15.5 L19.6,2.6 L23,5.4 L12.4,18.2 Z M5,16 H15 V18.4 H5 Z", "M18,9 L24.5,18"),
        [UnitKind.AntiTankTeam] = Of("M4,7 H22 V10.6 H4 Z M2,5.4 H5 V12.2 H2 Z M22,5.4 L29.5,8.8 L22,12.2 Z M10,10.6 H12.6 V16.5 H10 Z M16,10.6 H18.4 V15 H16 Z"),
        [UnitKind.Flamethrower] = Of("M16.5,1.5 C17.5,6 23,8 22.6,13 C22.3,16.8 19.4,18.6 16,18.6 C12.4,18.6 9.4,16.6 9.4,12.8 C9.4,9.8 11.6,8.6 12,6 C13.4,7 14,8 14.2,9.4 C15.8,7.6 16.8,4.8 16.5,1.5 Z"),
        [UnitKind.Cavalry] = Of("M10,18 C5,11 8,2 16,2 C24,2 27,11 22,18 L18.6,16.6 C22,12 20.6,6 16,6 C11.4,6 10,12 13.4,16.6 Z"),
        [UnitKind.Cyclists] = Of("M13,7 H19 L18,9.4 H14 Z", "M5,13 A3.9,3.9 0 1 1 12.8,13 A3.9,3.9 0 1 1 5,13 Z M19.2,13 A3.9,3.9 0 1 1 27,13 A3.9,3.9 0 1 1 19.2,13 Z M9,13 L14,8 L18.5,13 L22,5 M22,5 H25 M23,13 L21,6"),
        [UnitKind.AntiTankGun] = Of("M14,7.4 H30 V9.4 H14 Z M12.4,3.5 H15 V13.5 H12.4 Z M8.6,14 A4,4 0 1 1 16.6,14 A4,4 0 1 1 8.6,14 Z", "M11,11 L2.5,17"),
        [UnitKind.FieldGun] = Of("M12,8 L24.4,1.2 L26.4,4.6 L14,12 Z M8.6,13.6 A4.6,4.6 0 1 1 17.8,13.6 A4.6,4.6 0 1 1 8.6,13.6 Z", "M11,11 L2.5,17.4"),
        [UnitKind.AntiAircraftGun] = Of("M9,12 H22 V15 H9 Z M6,16 H25 V18.2 H6 Z", "M13,12 L20,2 M17,12 L24,2"),
        [UnitKind.RocketLauncher] = Of("M6,15.6 H25 V18.2 H6 Z", "M7,13 L22,2.6 M10,15 L25,5 M13.5,16 L27.4,7.6"),
        [UnitKind.Tank] = Of("M3.5,9 H27 L29,12 H2.5 Z M10,3.6 H19 L21,9 H8.6 Z M19,5 H30.5 V6.8 H19 Z M5,12.6 H27 A2.9,2.9 0 0 1 27,18.4 H5 A2.9,2.9 0 0 1 5,12.6 Z"),
        [UnitKind.AssaultGun] = Of("M3,12 L6,5.4 H17 L22.5,9 H28 L29,12 Z M18,6.2 H31 V8 H18 Z M5,12.6 H27 A2.9,2.9 0 0 1 27,18.4 H5 A2.9,2.9 0 0 1 5,12.6 Z"),
        [UnitKind.ArmouredCar] = Of("M2.5,13.4 L5,7.6 H23 L29.5,10.4 V13.4 Z M10,3 H18 L19.5,7.6 H9 Z M18,4.2 H27 V5.8 H18 Z " + Wheel(9, 15, 3.4) + Wheel(23, 15, 3.4)),
        [UnitKind.ArmouredTransport] = Of("M2.5,5.4 H17 L19,8.4 H28 L29.5,12 H2.5 Z M4.4,12.8 H15.6 A2.7,2.7 0 0 1 15.6,18.2 H4.4 A2.7,2.7 0 0 1 4.4,12.8 Z " + Wheel(25, 15, 3.2), "M12,5 V2.6 H19"),
        [UnitKind.Truck] = Of("M2.5,3 H18 V13.4 H2.5 Z M19,6 H24 L25.6,9.4 H29.5 V13.4 H19 Z " + Wheel(8, 15.2, 3.2) + Wheel(24.4, 15.2, 3.2)),
        [UnitKind.Car] = Of("M4,8.6 H18 L20.4,8.6 H28 V13.4 H4 Z " + Wheel(9, 14.8, 3.2) + Wheel(23.4, 14.8, 3.2), "M17,8.6 L15.4,4 M7,8.6 V6 H11"),
        [UnitKind.Ambulance] = Of("M2.5,3 H18 V13.4 H2.5 Z M19,6 H24 L25.6,9.4 H29.5 V13.4 H19 Z M9,4.4 V7 H6.4 V9.4 H9 V12 H11.4 V9.4 H14 V7 H11.4 V4.4 Z " + Wheel(8, 15.8, 2.8) + Wheel(24.4, 15.2, 3.2), null, FillRule.EvenOdd)
    };

    private static string F(FormattableString s) => FormattableString.Invariant(s) + " ";
    private static string Wheel(double x, double y, double r) => F($"M{x - r},{y} A{r},{r} 0 1 1 {x + r},{y} A{r},{r} 0 1 1 {x - r},{y} Z");
    /// <summary>A soldier: helmet and shoulders down to the knees.</summary>
    private static string Man(double x, double y) => F($"M{x - 2.4},{y + 1.6} A2.4,2.4 0 0 1 {x + 2.4},{y + 1.6} L{x + 3},{y + 2.4} H{x - 3} Z M{x - 1.6},{y + 2.6} H{x + 1.6} V{y + 4.4} H{x + 3.2} V{y + 9.4} H{x + 1.9} V{y + 13} H{x - 1.9} V{y + 9.4} H{x - 3.2} V{y + 4.4} H{x - 1.6} Z");

    private static (Geometry, Geometry?) Of(string fill, string? lines = null, FillRule rule = FillRule.Nonzero)
    {
        static Geometry Read(string data, FillRule rule)
        {
            var g = PathGeometry.CreateFromGeometry(Geometry.Parse(data));
            g.FillRule = rule;
            g.Freeze();
            return g;
        }
        return (Read(fill, rule), lines is null ? null : Read(lines, FillRule.Nonzero));
    }

    private static readonly Geometry Rounded = Frozen(new RectangleGeometry(new Rect(0, 0, Width, Height), 5, 5));
    private static readonly Geometry Pointed = Frozen(Geometry.Parse("M4,0 H28 L32,10 L28,20 H4 L0,10 Z"));
    private static Geometry Frozen(Geometry g) { g.Freeze(); return g; }

    /// <summary>Draws a plate with its top left corner at a point.</summary>
    /// <param name="edge">The colour of its rim, such as that of the unit's order.</param>
    public static void Draw(DrawingContext dc, UnitKind kind, bool mine, Point at, double scale = 1, Brush? edge = null)
    {
        var (fill, lines) = Shapes[kind];
        var ink = UnitRow.Theme("VoidBrush");
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, at.X, at.Y));
        var plate = mine ? Rounded : Pointed;
        dc.DrawGeometry(null, new Pen(ink, 4), plate);
        dc.DrawGeometry(UnitRow.Theme(mine ? "CyanBrush" : "RoseBrush"), edge is null ? null : new Pen(edge, 2), plate);
        // The enemy's plate is narrower at its ends
        if (!mine) dc.PushTransform(new ScaleTransform(0.86, 0.86, Width / 2, Height / 2)); else dc.PushTransform(new ScaleTransform(0.92, 0.92, Width / 2, Height / 2));
        if (lines is not null) dc.DrawGeometry(null, new Pen(ink, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, lines);
        dc.DrawGeometry(ink, null, fill);
        dc.Pop();
        dc.Pop();
    }

    private static readonly Dictionary<(UnitKind, bool), ImageSource> Images = [];

    /// <summary>The same plate as a picture for lists.</summary>
    public static ImageSource Image(UnitKind kind, bool mine)
    {
        if (Images.TryGetValue((kind, mine), out var known)) return known;
        var g = new DrawingGroup();
        using (var dc = g.Open()) Draw(dc, kind, mine, new(0, 0));
        var image = new DrawingImage(g);
        image.Freeze();
        return Images[(kind, mine)] = image;
    }
}
