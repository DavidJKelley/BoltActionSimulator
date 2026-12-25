using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>
/// Paints the table as it looks from above: a picture of the ground from Data\Maps, and terrain in colours that suit it.
/// How the ground looks has no effect on the rules.
/// </summary>
public static class MapPainter
{
    /// <summary>The map without a picture: dark, with flat shapes.</summary>
    public const string Plain = "Plain";

    /// <summary>The size of the table that a ground picture shows, in inches.</summary>
    private const double PictureWidth = 72, PictureHeight = 48;

    internal sealed record Palette(string[] Trees, string[] Bushes, string Trunk, string Road, string Rut, string Water, string Shore, string Hill, string[] Roofs, string Stone, bool Snow = false, bool FlatRoofs = false);

    private static readonly string[] Roofs = ["#8C4A34", "#7A3F30", "#5B5E66", "#94604A"];
    private static readonly Palette Green = new(["#2F4F22", "#3B5F2A", "#48702F", "#2A471F"], ["#3E5F28", "#53763A"], "#4A3826", "#9A8560", "#7E6B4B", "#3F6B80", "#8FA68A", "#7F9A4E", Roofs, "#9C978A");
    private static readonly Dictionary<string, Palette> Palettes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Autumn"] = Green with { Trees = ["#A8622A", "#C08A34", "#8A4524", "#6E6A30"], Bushes = ["#7C6A32", "#9A6A30"], Hill = "#978A4E" },
        ["Steppe"] = Green with { Trees = ["#5E6A32", "#6E7638", "#4F5A2C"], Bushes = ["#7F7A40", "#96904E"], Hill = "#BBA865", Road = "#B49E70", Rut = "#968058" },
        ["Jungle"] = Green with { Trees = ["#1E4A1E", "#2C6126", "#3C7A2E", "#1A3D1C"], Bushes = ["#2C5C24", "#447A30"], Hill = "#4F6E34", Road = "#7C6244", Rut = "#5F4A33", Water = "#4A6A58", Roofs = ["#A08A52", "#8C7646", "#B29A60"] },
        ["Desert"] = Green with { Trees = ["#6A7434", "#7E8640", "#566028"], Bushes = ["#8A8450", "#A0935C"], Hill = "#D9BC84", Road = "#CDB183", Rut = "#B0935F", Water = "#4C8A90", Shore = "#8C9A5C", Roofs = ["#D8C09A", "#C9AD82", "#E2CDA8"], Stone = "#C2A67C", FlatRoofs = true },
        ["Snow"] = Green with { Trees = ["#35503E", "#2C4536", "#42604A"], Bushes = ["#7F8E86", "#A3B0AC"], Hill = "#E3EAF0", Road = "#B9BCBC", Rut = "#8E8C86", Water = "#A9C6D8", Shore = "#D5E2EA", Roofs = ["#DDE5EC", "#D2DCE5"], Stone = "#A7ADB2", Snow = true },
        ["Mud"] = Green with { Trees = ["#4A4A2C", "#5A5634", "#3E3C26"], Bushes = ["#5C5834", "#6A6238"], Hill = "#7E6A4C", Road = "#6B5640", Rut = "#46382A", Water = "#59666A", Shore = "#6E5F48", Stone = "#857B6C" },
        ["City"] = Green with { Hill = "#8C8878", Road = "#55565A", Rut = "#7A7B7E", Water = "#4A6470", Shore = "#8B8A84", Stone = "#A09A90" }
    };

    internal static Palette Colours(string map) => Palettes.GetValueOrDefault(map, Green);

    // ======================================================================== The ground

    private static string Folder => Path.Combine(App.DataFolder, "Maps");

    /// <summary>The maps to choose from: every picture in Data\Maps, and the plain dark table.</summary>
    public static IReadOnlyList<string> Maps => Directory.Exists(Folder)
        ? [.. Directory.EnumerateFiles(Folder).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.OrdinalIgnoreCase), Plain]
        : [Plain];

    private static readonly Dictionary<string, BitmapSource?> Pictures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The picture of a map, or null when there is none and the table stays dark.</summary>
    public static BitmapSource? Ground(string map)
    {
        if (Pictures.TryGetValue(map, out var known)) return known;
        BitmapSource? found = null;
        // Only a name counts: a battlefield from another player must not read files elsewhere
        if (!map.Equals(Plain, StringComparison.OrdinalIgnoreCase) && Maps.Contains(map, StringComparer.OrdinalIgnoreCase))
            foreach (var ending in new[] { ".jpg", ".jpeg", ".png" })
                if (Path.Combine(Folder, map + ending) is var path && File.Exists(path))
                    try
                    {
                        var b = new BitmapImage();
                        b.BeginInit();
                        (b.CacheOption, b.UriSource) = (BitmapCacheOption.OnLoad, new Uri(path));
                        b.EndInit();
                        b.Freeze();
                        found = b;
                        break;
                    }
                    catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException) { }
        return Pictures[map] = found;
    }

    private static readonly (string Key, BitmapSource Picture)?[] Recent = new (string, BitmapSource)?[4];
    private static int _next;

    /// <summary>The ground with all its terrain as one picture, kept until something on it changes.</summary>
    /// <param name="flat">Leave out what stands up from the ground, for the 3D view.</param>
    public static BitmapSource Table(Battlefield f, BitmapSource ground, double scale, double dpi, bool flat = false)
    {
        var key = $"{flat}|{f.Map}|{f.Width}|{f.Height}|{scale:0.###}|{dpi}|" + string.Join(";", f.Terrain.Where(t => t.Type != TerrainType.Smoke).Select(Key));
        if (Recent.FirstOrDefault(r => r?.Key == key) is { } hit) return hit.Picture;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            var brush = new ImageBrush(ground) { TileMode = TileMode.FlipXY, Viewport = new Rect(0, 0, PictureWidth, PictureHeight), ViewportUnits = BrushMappingMode.Absolute };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            dc.DrawRectangle(brush, null, new Rect(0, 0, f.Width, f.Height));
            var palette = Palettes.GetValueOrDefault(f.Map, Green);
            foreach (var t in f.Terrain.Where(t => t.Type != TerrainType.Smoke).OrderBy(t => t.Type switch { TerrainType.Hill => 0, TerrainType.Water => 1, TerrainType.Road => 2, TerrainType.Building => 4, _ => 3 })) Paint(dc, t, palette, flat);
        }
        int w = Math.Max(1, (int)Math.Ceiling(f.Width * scale * dpi)), h = Math.Max(1, (int)Math.Ceiling(f.Height * scale * dpi));
        var picture = new RenderTargetBitmap(w, h, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        Recent[_next] = (key, picture);
        _next = (_next + 1) % Recent.Length;
        return picture;
    }

    private static string Key(Terrain t) => t.Type + string.Join(",", t.Shape.Select(p => $"{p.X:0.##} {p.Y:0.##}"));

    // ======================================================================== Terrain

    private static readonly Dictionary<(string, double), Brush> Brushes = [];

    private static Brush B(string colour, double opacity = 1)
    {
        if (Brushes.TryGetValue((colour, opacity), out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour)) { Opacity = opacity };
        b.Freeze();
        return Brushes[(colour, opacity)] = b;
    }

    private static Color Tone(string colour, double by)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour);
        byte T(byte v) => (byte)Math.Clamp(v * by, 0, 255);
        return Color.FromRgb(T(c.R), T(c.G), T(c.B));
    }

    private static string Shade(string colour, double by) => Tone(colour, by).ToString();

    private static Pen Line(string colour, double width, double opacity = 1) => new(B(colour, opacity), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static StreamGeometry Shape(IEnumerable<Vec2> points, bool smooth = false)
    {
        var p = points.Select(v => new Point(v.X, v.Y)).ToList();
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            if (!smooth) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p.Skip(1).ToList(), true, true); }
            else
            {
                Point Mid(int i) => new((p[i].X + p[(i + 1) % p.Count].X) / 2, (p[i].Y + p[(i + 1) % p.Count].Y) / 2);
                c.BeginFigure(Mid(p.Count - 1), true, true);
                for (var i = 0; i < p.Count; i++) c.QuadraticBezierTo(p[i], Mid(i), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    /// <summary>The outline with extra corners that wander a little, for edges that nature made.</summary>
    private static StreamGeometry Natural(Terrain t, Random r, double grow = 0, double wander = 0.35)
    {
        var points = new List<Vec2>();
        var c = Geo.Centroid(t.Shape);
        for (var i = 0; i < t.Shape.Count; i++)
        {
            Vec2 a = t.Shape[i], b = t.Shape[(i + 1) % t.Shape.Count];
            var n = Math.Max(1, (int)(a.DistanceTo(b) / 1.3));
            for (var k = 0; k < n; k++)
            {
                var p = a + (b - a) * (k / (double)n);
                points.Add(p + Vec2.FromAngle((p - c).Angle, grow + (r.NextDouble() - 0.5) * 2 * wander));
            }
        }
        return Shape(points, true);
    }

    /// <summary>Points spread over a shape, at least some distance apart.</summary>
    internal static List<Vec2> Spread(Terrain t, Random r, double apart, double inside = 0)
    {
        var found = new List<Vec2>();
        var box = t.Box;
        var tries = Math.Min(4000, (int)((box.MaxX - box.MinX) * (box.MaxY - box.MinY) / (apart * apart) * 14) + 20);
        for (var i = 0; i < tries; i++)
        {
            var p = new Vec2(box.MinX + r.NextDouble() * (box.MaxX - box.MinX), box.MinY + r.NextDouble() * (box.MaxY - box.MinY));
            if (!t.Contains(p) || inside > 0 && Enumerable.Range(0, 4).Any(k => !t.Contains(p + Vec2.FromAngle(k * Math.PI / 2, inside))) && box.MaxX - box.MinX > 3 && box.MaxY - box.MinY > 3) continue;
            if (found.All(q => q.DistanceTo(p) >= apart)) found.Add(p);
        }
        return found;
    }

    /// <summary>The middle line of a long piece such as a road or a hedge, and its thickness.</summary>
    internal static (Vec2 A, Vec2 B, double Width)? Along(Terrain t)
    {
        if (t.Shape.Count != 4) return null;
        double first = t.Shape[0].DistanceTo(t.Shape[1]), second = t.Shape[1].DistanceTo(t.Shape[2]);
        var s = first >= second ? t.Shape : [t.Shape[1], t.Shape[2], t.Shape[3], t.Shape[0]];
        return ((s[0] + s[3]) * 0.5, (s[1] + s[2]) * 0.5, Math.Min(first, second));
    }

    private static void Paint(DrawingContext dc, Terrain t, Palette c, bool flat)
    {
        if (flat && t.Type is (TerrainType.Hedge or TerrainType.Wall or TerrainType.AntiTankObstacle or TerrainType.Building or TerrainType.Hill))
        {
            if (t.Type != TerrainType.Hill) dc.DrawGeometry(B(Shade(c.Rut, 0.8), 0.45), null, Shape(Grown(t.Shape, 0.25)));
            return;
        }
        // The same piece always looks the same
        var r = new Random(Key(t).Aggregate(17, (h, x) => unchecked(h * 31 + x)));
        switch (t.Type)
        {
            case TerrainType.Woods:
                dc.DrawGeometry(B(Shade(c.Trees[0], 0.55), 0.45), null, Natural(t, r, 0.15));
                if (flat) break;
                foreach (var p in Spread(t, r, 1.25, 0.35).OrderBy(p => p.Y)) Tree(dc, p, 0.85 + 0.45 * r.NextDouble(), c.Trees[r.Next(c.Trees.Length)], c.Snow, r);
                break;

            case TerrainType.Rough:
                dc.DrawGeometry(B(Shade(c.Hill, 0.72), 0.45), null, Natural(t, r, 0.1));
                if (flat) break;
                foreach (var p in Spread(t, r, 1.15, 0.3))
                    if (r.Next(3) == 0) Rock(dc, p, 0.18 + 0.28 * r.NextDouble(), c.Stone, r);
                    else Bush(dc, p, 0.25 + 0.25 * r.NextDouble(), c.Bushes[r.Next(c.Bushes.Length)], r);
                break;

            case TerrainType.Hedge:
                if (Along(t) is { } hedge)
                {
                    var n = Math.Max(2, (int)(hedge.A.DistanceTo(hedge.B) / 0.42));
                    var size = Math.Max(0.34, hedge.Width * 0.62);
                    dc.DrawLine(Line("#000000", size * 1.7, 0.28), At(hedge.A + new Vec2(0.15, 0.18)), At(hedge.B + new Vec2(0.15, 0.18)));
                    for (var i = 0; i <= n; i++) Bush(dc, hedge.A + (hedge.B - hedge.A) * (i / (double)n), size * (0.85 + 0.3 * r.NextDouble()), c.Bushes[r.Next(c.Bushes.Length)], r, false);
                }
                else { dc.DrawGeometry(B(c.Bushes[0]), null, Natural(t, r)); foreach (var p in Spread(t, r, 0.5)) Bush(dc, p, 0.35, c.Bushes[r.Next(c.Bushes.Length)], r, false); }
                break;

            case TerrainType.Wall:
                dc.DrawGeometry(B("#000000", 0.35), null, Shape(t.Shape.Select(p => p + new Vec2(0.14, 0.18))));
                dc.DrawGeometry(B(Shade(c.Stone, 0.62)), null, Shape(t.Shape));
                if (Along(t) is { } wall)
                {
                    var length = wall.A.DistanceTo(wall.B);
                    var turn = (wall.B - wall.A).Angle;
                    for (var x = 0.05; x < length - 0.1;)
                    {
                        var w = Math.Min(length - x, 0.35 + 0.4 * r.NextDouble());
                        dc.DrawGeometry(B(Shade(c.Stone, 0.88 + 0.28 * r.NextDouble())), null, Shape(Geo.Rectangle(wall.A + Vec2.FromAngle(turn, x + w / 2), w - 0.06, Math.Max(0.12, wall.Width - 0.1), turn)));
                        x += w;
                    }
                }
                break;

            case TerrainType.AntiTankObstacle:
                foreach (var p in Along(t) is { } teeth ? Enumerable.Range(0, Math.Max(2, (int)(teeth.A.DistanceTo(teeth.B) / 1.1))).Select(i => teeth.A + (teeth.B - teeth.A) * ((i + 0.5) / Math.Max(2, (int)(teeth.A.DistanceTo(teeth.B) / 1.1)))) : Spread(t, r, 1.1))
                {
                    const double s = 0.36;
                    dc.DrawGeometry(B("#000000", 0.35), null, Shape(Geo.Rectangle(p + new Vec2(0.16, 0.2), 2 * s, 2 * s, 0)));
                    Point m = At(p), nw = new(p.X - s, p.Y - s), ne = new(p.X + s, p.Y - s), se = new(p.X + s, p.Y + s), sw = new(p.X - s, p.Y + s);
                    Face(dc, "#C9C7C0", nw, ne, m); Face(dc, "#B1AFA8", nw, sw, m); Face(dc, "#8A8882", ne, se, m); Face(dc, "#74726C", sw, se, m);
                }
                break;

            case TerrainType.Road:
                dc.DrawGeometry(B(Shade(c.Road, 0.85), 0.55), null, Shape(Grown(t.Shape, 0.12)));
                dc.DrawGeometry(B(c.Road, 0.92), null, Shape(t.Shape));
                if (Along(t) is { } road && road.A.DistanceTo(road.B) > road.Width * 1.2)
                    foreach (var side in new[] { -1, 1 })
                    {
                        var off = Vec2.FromAngle((road.B - road.A).Angle + Math.PI / 2, side * road.Width * 0.22);
                        dc.DrawLine(new Pen(B(c.Rut, 0.55), Math.Max(0.16, road.Width * 0.13)), At(road.A + off), At(road.B + off));
                    }
                foreach (var p in Spread(t, r, 0.9)) dc.DrawEllipse(B(r.Next(2) == 0 ? Shade(c.Road, 1.1) : c.Rut, 0.4), null, At(p), 0.1 + 0.16 * r.NextDouble(), 0.07 + 0.1 * r.NextDouble());
                break;

            case TerrainType.Water:
                var water = Natural(t, r, 0, 0.12);
                dc.DrawGeometry(null, Line(c.Shore, 0.75, 0.85), water);
                dc.DrawGeometry(B(c.Water), Line(Shade(c.Water, 1.3), 0.22, 0.6), water);
                dc.PushClip(water);
                foreach (var p in Spread(t, r, 1.2))
                {
                    var w = 0.35 + 0.7 * r.NextDouble();
                    dc.DrawLine(Line(Shade(c.Water, r.Next(3) == 0 ? 0.8 : 1.35), 0.07, 0.6), At(p - new Vec2(w / 2, 0)), At(p + new Vec2(w / 2, 0.05)));
                }
                dc.Pop();
                break;

            case TerrainType.Hill:
                var middle = Geo.Centroid(t.Shape);
                dc.DrawGeometry(B("#000000", 0.18), null, Shape(t.Shape.Select(p => p + new Vec2(0.4, 0.5)), t.Shape.Count > 6));
                for (var i = 0; i < 4; i++)
                {
                    var step = Shape(t.Shape.Select(p => middle + (p - middle) * (1 - i * 0.2)), true);
                    if (i == 0) step = Shape(t.Shape, t.Shape.Count > 6);
                    dc.DrawGeometry(new LinearGradientBrush(Tone(c.Hill, 1.14 + 0.03 * i), Tone(c.Hill, 0.74 + 0.05 * i), 45) { Opacity = i == 0 ? 0.6 : 0.42 }, Line(Shade(c.Hill, 0.6), 0.07, 0.55), step);
                }
                break;

            case TerrainType.Building:
                Building(dc, t, c, r);
                break;

            case TerrainType.Ruin:
                dc.DrawGeometry(B("#6F665A", 0.75), null, Shape(t.Shape));
                if (flat) break;
                foreach (var p in Spread(t, r, 0.55)) Rock(dc, p, 0.1 + 0.2 * r.NextDouble(), r.Next(4) == 0 ? "#8C4A34" : "#9A9284", r, false);
                for (var i = 0; i < t.Shape.Count; i++)
                {
                    // Broken walls: stretches of them still stand
                    Vec2 a = t.Shape[i], b = t.Shape[(i + 1) % t.Shape.Count];
                    var length = a.DistanceTo(b);
                    for (var x = 0.0; x < length;)
                    {
                        var w = Math.Min(length - x, 0.6 + 1.6 * r.NextDouble());
                        Vec2 from = a + (b - a) * (x / length), to = a + (b - a) * ((x + w) / length);
                        dc.DrawLine(new Pen(B("#000000", 0.35), 0.4), At(from + new Vec2(0.14, 0.18)), At(to + new Vec2(0.14, 0.18)));
                        dc.DrawLine(new Pen(B(Shade("#B5AA98", 0.85 + 0.25 * r.NextDouble())), 0.34), At(from), At(to));
                        x += w + (r.Next(3) == 0 ? 0.5 + r.NextDouble() : 0);
                    }
                }
                break;

            case TerrainType.Wreck:
                dc.DrawGeometry(B("#1A1512", 0.45), null, Natural(t, r, 0.6, 0.4));
                if (flat) break;
                dc.DrawGeometry(B("#3A332E"), Line("#14100E", 0.12), Shape(t.Shape));
                foreach (var p in Spread(t, r, 0.7)) dc.DrawEllipse(B(r.Next(2) == 0 ? "#6B4630" : "#211C19", 0.8), null, At(p), 0.2 + 0.25 * r.NextDouble(), 0.15 + 0.2 * r.NextDouble());
                break;
        }
    }

    private static Point At(Vec2 v) => new(v.X, v.Y);

    private static IEnumerable<Vec2> Grown(IReadOnlyList<Vec2> shape, double by)
    {
        var c = Geo.Centroid(shape);
        return shape.Select(p => p + Vec2.FromAngle((p - c).Angle, by * 1.4));
    }

    private static void Face(DrawingContext dc, string colour, params Point[] points)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(points[0], true, true); c.PolyLineTo(points.Skip(1).ToList(), false, false); }
        dc.DrawGeometry(B(colour), null, g);
    }

    private static void Tree(DrawingContext dc, Vec2 p, double size, string colour, bool snow, Random r)
    {
        dc.DrawEllipse(B("#000000", 0.3), null, new(p.X + size * 0.32, p.Y + size * 0.38), size * 0.98, size * 0.92);
        var turn = r.NextDouble() * 6.28;
        for (var i = 0; i < 6; i++)
        {
            var q = p + Vec2.FromAngle(turn + i * Math.PI / 3, size * 0.5);
            dc.DrawEllipse(B(Shade(colour, 0.72 + 0.16 * r.NextDouble())), null, At(q), size * 0.52, size * 0.52);
        }
        for (var i = 0; i < 5; i++)
        {
            var q = p + Vec2.FromAngle(turn + 0.5 + i * 1.257, size * 0.32) - new Vec2(size * 0.1, size * 0.12);
            dc.DrawEllipse(B(Shade(colour, 0.95 + 0.25 * r.NextDouble())), null, At(q), size * 0.33, size * 0.33);
        }
        dc.DrawEllipse(snow ? B("#EEF3F7", 0.85) : B(Shade(colour, 1.4), 0.75), null, new(p.X - size * 0.22, p.Y - size * 0.25), size * (snow ? 0.46 : 0.28), size * (snow ? 0.4 : 0.26));
    }

    private static void Bush(DrawingContext dc, Vec2 p, double size, string colour, Random r, bool shadow = true)
    {
        if (shadow) dc.DrawEllipse(B("#000000", 0.28), null, new(p.X + size * 0.3, p.Y + size * 0.36), size, size * 0.9);
        dc.DrawEllipse(B(Shade(colour, 0.75)), null, At(p), size, size);
        for (var i = 0; i < 3; i++) dc.DrawEllipse(B(Shade(colour, 0.95 + 0.3 * r.NextDouble())), null, At(p + Vec2.FromAngle(r.NextDouble() * 6.28, size * 0.42)), size * 0.42, size * 0.4);
    }

    private static void Rock(DrawingContext dc, Vec2 p, double size, string colour, Random r, bool shadow = true)
    {
        var turn = r.NextDouble() * 6.28;
        List<Vec2> Points(double k) => [.. Enumerable.Range(0, 6).Select(i => p + Vec2.FromAngle(turn + i * Math.PI / 3, size * k * (i % 2 == 0 ? 1 : 0.8)))];
        if (shadow) dc.DrawEllipse(B("#000000", 0.35), null, new(p.X + size * 0.4, p.Y + size * 0.45), size, size * 0.85);
        dc.DrawGeometry(B(Shade(colour, 0.75 + 0.2 * r.NextDouble())), null, Shape(Points(1)));
        dc.DrawGeometry(B(Shade(colour, 1.12)), null, Shape(Points(0.55).Select(q => q - new Vec2(size * 0.18, size * 0.2))));
    }

    private static void Building(DrawingContext dc, Terrain t, Palette c, Random r)
    {
        var roof = c.Roofs[r.Next(c.Roofs.Length)];
        dc.DrawGeometry(B("#000000", 0.38), null, Shape(t.Shape.Select(p => p + new Vec2(0.45, 0.55))));
        if (c.FlatRoofs || Along(t) is not { } ridge)
        {
            // A flat roof behind a low parapet
            var centre = Geo.Centroid(t.Shape);
            dc.DrawGeometry(B(Shade(roof, 1.06)), Line(Shade(roof, 0.6), 0.1), Shape(t.Shape));
            var inner = Shape(t.Shape.Select(p => p + Vec2.FromAngle((centre - p).Angle, 0.5)));
            dc.DrawGeometry(B(Shade(roof, 0.86)), Line(Shade(roof, 0.65), 0.1), inner);
            var hatch = centre + new Vec2(-0.8, 0.5);
            dc.DrawRectangle(B(Shade(roof, 0.55)), null, new Rect(hatch.X - 0.35, hatch.Y - 0.35, 0.7, 0.7));
            return;
        }
        var turn = (ridge.B - ridge.A).Angle;
        double length = ridge.A.DistanceTo(ridge.B), half = ridge.Width / 2;
        var across = Vec2.FromAngle(turn + Math.PI / 2, 1);
        foreach (var side in new[] { -1, 1 })
        {
            // The slope that faces the light, from the top left, is the brighter one
            var bright = across.X * side + across.Y * side < 0 ? 1.12 : 0.78;
            var outer = across * (half * side);
            dc.DrawGeometry(B(Shade(roof, bright)), null, Shape([ridge.A, ridge.B, ridge.B + outer, ridge.A + outer]));
            for (var d = 0.4; d < half; d += 0.4) dc.DrawLine(new Pen(B(Shade(roof, bright * 0.8), 0.7), 0.05), At(ridge.A + across * (d * side)), At(ridge.B + across * (d * side)));
            for (var x = 0.5; x < length; x += 0.5)
                for (var d = 0.0; d < half - 0.1; d += 0.4)
                    if (r.Next(3) == 0) dc.DrawLine(new Pen(B(Shade(roof, bright * 0.8), 0.6), 0.04), At(ridge.A + Vec2.FromAngle(turn, x) + across * (d * side)), At(ridge.A + Vec2.FromAngle(turn, x) + across * (Math.Min(half, d + 0.4) * side)));
        }
        dc.DrawLine(new Pen(B(Shade(roof, 0.6)), 0.16), At(ridge.A), At(ridge.B));
        dc.DrawGeometry(null, new Pen(B(Shade(roof, 0.5)), 0.1), Shape(t.Shape));
        if (length < 3) return;
        var chimney = ridge.A + Vec2.FromAngle(turn, length * 0.25) + across * (half * 0.35);
        dc.DrawRectangle(B("#000000", 0.35), null, new Rect(chimney.X - 0.1, chimney.Y - 0.05, 0.6, 0.6));
        dc.DrawRectangle(B("#7C4636"), new Pen(B("#3A2018"), 0.08), new Rect(chimney.X - 0.25, chimney.Y - 0.25, 0.5, 0.5));
    }

    /// <summary>A cloud of smoke, drawn over whatever stands in it.</summary>
    public static void Smoke(DrawingContext dc, Terrain t, Func<Vec2, Point> at, double scale)
    {
        var c = Geo.Centroid(t.Shape);
        var r = new Random(3);
        var radius = (t.Box.MaxX - t.Box.MinX) / 2;
        for (var i = 0; i < 26; i++)
        {
            var p = c + Vec2.FromAngle(i * 2.4, radius * 0.75 * Math.Sqrt(i / 26.0));
            var size = radius * (0.25 + 0.15 * r.NextDouble()) * scale;
            var puff = new RadialGradientBrush(Color.FromArgb(150, 232, 232, 228), Color.FromArgb(0, 200, 200, 196));
            dc.DrawEllipse(puff, null, at(p), size, size);
        }
    }
}
