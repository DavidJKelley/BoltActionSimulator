using System.Globalization;
using System.Text;

// The Windows game draws and builds its windows with WPF, which phones do not have. This folder has the small part of WPF that the
// game uses, with the same names. Drawings become lists of commands for a canvas, and controls become HTML. So the phone runs the
// same source files as the Windows game, and a change there counts here as well.

namespace System.Windows
{
    /// <summary>A point.</summary>
    public struct Point(double x, double y)
    {
        public double X { get; set; } = x;
        public double Y { get; set; } = y;
        public static Point operator +(Point p, Vector v) => new(p.X + v.X, p.Y + v.Y);
        public static Point operator -(Point p, Vector v) => new(p.X - v.X, p.Y - v.Y);
        public static Vector operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    }

    /// <summary>The way from one point to another.</summary>
    public struct Vector(double x, double y)
    {
        public double X { get; set; } = x;
        public double Y { get; set; } = y;
        public readonly double Length => Math.Sqrt(X * X + Y * Y);
        public static Vector operator *(Vector v, double k) => new(v.X * k, v.Y * k);
        public static Vector operator *(double k, Vector v) => v * k;
        public static Vector operator /(Vector v, double k) => new(v.X / k, v.Y / k);
        public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y);
        public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y);
    }

    /// <summary>A width and a height.</summary>
    public struct Size(double width, double height)
    {
        public double Width { get; set; } = width;
        public double Height { get; set; } = height;
    }

    /// <summary>A rectangle.</summary>
    public struct Rect
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public Rect(double x, double y, double width, double height) => (X, Y, Width, Height) = (x, y, Math.Max(0, width), Math.Max(0, height));
        public Rect(Point a, Point b) : this(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) { }
        public Rect(Point at, Size size) : this(at.X, at.Y, size.Width, size.Height) { }
        public Rect(Size size) : this(0, 0, size.Width, size.Height) { }
        public readonly bool IntersectsWith(Rect r) => r.X <= X + Width && r.X + r.Width >= X && r.Y <= Y + Height && r.Y + r.Height >= Y;
    }

    /// <summary>A rectangle of whole pixels.</summary>
    public readonly record struct Int32Rect(int X, int Y, int Width, int Height);

    /// <summary>The room around a control.</summary>
    public readonly record struct Thickness(double Left, double Top, double Right, double Bottom)
    {
        public Thickness(double all) : this(all, all, all, all) { }
    }

    /// <summary>Upright or slanted letters.</summary>
    public readonly record struct FontStyle(string Css);
    /// <summary>How bold letters are.</summary>
    public readonly record struct FontWeight(int Css);
    /// <summary>How wide letters are.</summary>
    public readonly record struct FontStretch(int Css);
    /// <summary>The styles that the shared code names.</summary>
    public static class FontStyles { public static readonly FontStyle Normal = new("normal"); }
    /// <summary>The weights that the shared code names.</summary>
    public static class FontWeights { public static readonly FontWeight Normal = new(400), SemiBold = new(600), Bold = new(700); }
    /// <summary>The widths that the shared code names.</summary>
    public static class FontStretches { public static readonly FontStretch Normal = new(5); }
    /// <summary>The direction of writing.</summary>
    public enum FlowDirection { LeftToRight }
    /// <summary>What happens to a line that is too long.</summary>
    public enum TextTrimming { None, CharacterEllipsis }
    /// <summary>Whether a text goes on in the next line.</summary>
    public enum TextWrapping { NoWrap, Wrap }
    /// <summary>The side a text keeps to.</summary>
    public enum TextAlignment { Left, Right, Center }

    /// <summary>Something that WPF can make unchangeable. That makes no difference here.</summary>
    public abstract class Freezable { public void Freeze() { } }
}

namespace System.Windows.Media
{
    /// <summary>A colour.</summary>
    public readonly record struct Color(byte A, byte R, byte G, byte B)
    {
        public static Color FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);
        public static Color FromRgb(byte r, byte g, byte b) => new(255, r, g, b);
        public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
        public string Css(double opacity = 1) => A == 255 && opacity >= 1 ? $"#{R:x2}{G:x2}{B:x2}" : FormattableString.Invariant($"rgba({R},{G},{B},{Math.Round(A / 255.0 * opacity, 3)})");
    }

    /// <summary>Reads colour codes.</summary>
    public static class ColorConverter
    {
        public static object ConvertFromString(string s)
        {
            byte At(int i) => Convert.ToByte(s.Substring(i, 2), 16);
            return s.Length == 9 ? new Color(At(1), At(3), At(5), At(7)) : new Color(255, At(1), At(3), At(5));
        }
    }

    // ==================================================================== Brushes and pens

    /// <summary>Fills a shape.</summary>
    public abstract class Brush : Freezable
    {
        public double Opacity { get; set; } = 1;
        public Brush Clone() => (Brush)MemberwiseClone();
        /// <summary>The brush as JSON: a colour, or an object the page makes a gradient or a pattern of.</summary>
        public abstract string Json { get; }
        public virtual string Css => "transparent";
    }

    /// <summary>Fills with one colour.</summary>
    public sealed class SolidColorBrush(Color color) : Brush
    {
        public Color Color { get; } = color;
        public override string Css => Color.Css(Opacity);
        public override string Json => $"\"{Css}\"";
    }

    /// <summary>A colour at a place in a gradient.</summary>
    public readonly record struct GradientStop(Color Color, double Offset);
    /// <summary>The colours of a gradient.</summary>
    public sealed class GradientStopCollection : List<GradientStop>;

    /// <summary>Fills with colours that change along a line.</summary>
    public sealed class LinearGradientBrush : Brush
    {
        private readonly GradientStopCollection _stops;
        private readonly double _angle;
        public LinearGradientBrush(GradientStopCollection stops, double angle) => (_stops, _angle) = (stops, angle);
        public LinearGradientBrush(Color a, Color b, double angle) => (_stops, _angle) = (new GradientStopCollection { new(a, 0), new(b, 1) }, angle);
        public override string Json => $$"""{"l":{{Num.Text(_angle)}},"s":{{RadialGradientBrush.Stops(_stops, Opacity)}}}""";
    }

    /// <summary>Fills with colours that change from the middle outwards.</summary>
    public sealed class RadialGradientBrush(Color inside, Color outside) : Brush
    {
        internal static string Stops(IEnumerable<GradientStop> stops, double opacity) => "[" + string.Join(",", stops.Select(s => $"[{Num.Text(s.Offset)},\"{s.Color.Css(opacity)}\"]")) + "]";
        public override string Json => $$"""{"r":1,"s":{{Stops([new(inside, 0), new(outside, 1)], Opacity)}}}""";
    }

    /// <summary>Whether a picture is repeated.</summary>
    public enum TileMode { None, FlipXY }
    /// <summary>How the place of a picture is measured.</summary>
    public enum BrushMappingMode { Absolute }
    /// <summary>Fills with a picture.</summary>
    public sealed class ImageBrush(Imaging.BitmapSource image) : Brush
    {
        internal Imaging.BitmapSource Image => image;
        public TileMode TileMode { get; set; }
        public Rect Viewport { get; set; }
        public BrushMappingMode ViewportUnits { get; set; }
        public override string Json => $$"""{"i":{{image.Shown.Id}},"w":{{Num.Text(Viewport.Width)}},"h":{{Num.Text(Viewport.Height)}}}""";
    }

    /// <summary>The brushes that the shared code names.</summary>
    public static class Brushes
    {
        public static readonly Brush Black = new SolidColorBrush(new(255, 0, 0, 0)), White = new SolidColorBrush(new(255, 255, 255, 255)), Transparent = new SolidColorBrush(new(0, 0, 0, 0));
    }

    /// <summary>The pattern of a broken line.</summary>
    public sealed class DashStyle(params double[] dashes) { public double[] Dashes { get; } = dashes; }
    /// <summary>The patterns that the shared code names.</summary>
    public static class DashStyles { public static readonly DashStyle Solid = new(), Dash = new(2, 2), Dot = new(0.6, 2); }
    /// <summary>How a line ends.</summary>
    public enum PenLineCap { Flat, Round }
    /// <summary>How a line turns a corner.</summary>
    public enum PenLineJoin { Miter, Round }

    /// <summary>Draws a line.</summary>
    public sealed class Pen(Brush? brush, double thickness) : Freezable
    {
        public DashStyle DashStyle { get; set; } = DashStyles.Solid;
        public PenLineCap StartLineCap { get; set; }
        public PenLineCap EndLineCap { get; set; }
        public PenLineJoin LineJoin { get; set; }
        internal string Json => $"[{brush?.Json ?? "0"},{Num.Text(thickness)},{(EndLineCap == PenLineCap.Round ? 1 : 0)}{(DashStyle.Dashes.Length > 0 ? "," + Num.Text(DashStyle.Dashes[0] * thickness) + "," + Num.Text(DashStyle.Dashes[1] * thickness) : "")}]";
    }

    // ==================================================================== Transforms and shapes

    /// <summary>Moves, turns and scales what is drawn.</summary>
    public struct Matrix
    {
        public double M11 = 1, M12, M21, M22 = 1, X, Y;
        public Matrix() { }
        public Matrix(double a, double b, double c, double d, double x, double y) => (M11, M12, M21, M22, X, Y) = (a, b, c, d, x, y);
        public void Translate(double x, double y) => (X, Y) = (X + x, Y + y);
        public void RotateAt(double degrees, double cx, double cy)
        {
            var (s, c) = Math.SinCos(degrees * Math.PI / 180);
            var (a, b, d, e, x, y) = (M11, M12, M21, M22, X - cx, Y - cy);
            this = new(a * c - b * s, a * s + b * c, d * c - e * s, d * s + e * c, x * c - y * s + cx, x * s + y * c + cy);
        }
    }

    /// <summary>A change of place, angle or size.</summary>
    public abstract class Transform : Freezable { public Matrix Value; }
    /// <summary>A change given as a matrix.</summary>
    public sealed class MatrixTransform : Transform
    {
        public MatrixTransform(Matrix m) => Value = m;
        public MatrixTransform(double a, double b, double c, double d, double x, double y) => Value = new(a, b, c, d, x, y);
    }
    /// <summary>A change of place.</summary>
    public sealed class TranslateTransform : Transform { public TranslateTransform(double x, double y) => Value = new(1, 0, 0, 1, x, y); }
    /// <summary>A change of size.</summary>
    public sealed class ScaleTransform : Transform
    {
        public ScaleTransform(double x, double y) => Value = new(x, 0, 0, y, 0, 0);
        public ScaleTransform(double x, double y, double cx, double cy) => Value = new(x, 0, 0, y, cx - x * cx, cy - y * cy);
    }

    /// <summary>What counts as inside where outlines overlap.</summary>
    public enum FillRule { EvenOdd, Nonzero }

    /// <summary>A shape, kept as the text of an SVG path.</summary>
    public abstract class Geometry : Freezable
    {
        internal string Path = "";
        public FillRule FillRule { get; set; } = FillRule.Nonzero;
        public static Geometry Parse(string data) => new PathGeometry { Path = data };
    }
    /// <summary>A copy of another shape.</summary>
    public sealed class PathGeometry : Geometry { public static PathGeometry CreateFromGeometry(Geometry g) => new() { Path = g.Path }; }
    /// <summary>A rectangle.</summary>
    public sealed class RectangleGeometry : Geometry
    {
        public RectangleGeometry(Rect r) : this(r, 0, 0) { }
        public RectangleGeometry(Rect r, double rx, double ry)
        {
            string N(double v) => Num.Text(v);
            var (l, t, w, h) = (r.X, r.Y, r.Width, r.Height);
            Path = rx <= 0 ? $"M{N(l)} {N(t)}h{N(w)}v{N(h)}h{N(-w)}z"
                : $"M{N(l + rx)} {N(t)}h{N(w - 2 * rx)}a{N(rx)} {N(ry)} 0 0 1 {N(rx)} {N(ry)}v{N(h - 2 * ry)}a{N(rx)} {N(ry)} 0 0 1 {N(-rx)} {N(ry)}h{N(2 * rx - w)}a{N(rx)} {N(ry)} 0 0 1 {N(-rx)} {N(-ry)}v{N(2 * ry - h)}a{N(rx)} {N(ry)} 0 0 1 {N(rx)} {N(-ry)}z";
        }
    }

    /// <summary>A shape made of lines and curves.</summary>
    public sealed class StreamGeometry : Geometry { public StreamGeometryContext Open() => new(this); }
    /// <summary>Draws the lines and curves of a shape.</summary>
    public sealed class StreamGeometryContext(StreamGeometry to) : IDisposable
    {
        private readonly StringBuilder _path = new();
        private bool _closed;
        private void Put(char c, params Point[] points)
        {
            _path.Append(c);
            for (var i = 0; i < points.Length; i++) _path.Append(i > 0 ? " " : "").Append(Num.Text(points[i].X)).Append(' ').Append(Num.Text(points[i].Y));
        }
        public void BeginFigure(Point at, bool filled, bool closed) { End(); Put('M', at); _closed = closed; }
        public void PolyLineTo(IList<Point> points, bool stroked, bool smooth) { foreach (var p in points) Put('L', p); }
        public void QuadraticBezierTo(Point by, Point at, bool stroked, bool smooth) => Put('Q', by, at);
        private void End() { if (_closed) _path.Append('z'); _closed = false; }
        public void Dispose() { End(); to.Path = _path.ToString(); }
    }

    // ==================================================================== Letters

    /// <summary>A font.</summary>
    public sealed class FontFamily(string name) { public string Name { get; } = name; }
    /// <summary>A font with its style and weight.</summary>
    public sealed class Typeface(FontFamily family, FontStyle style, FontWeight weight, FontStretch stretch)
    {
        public FontFamily Family { get; } = family;
        public FontWeight Weight { get; } = weight;
        public FontStyle Style { get; } = style;
        public FontStretch Stretch { get; } = stretch;
    }

    /// <summary>A line of text. The page measures its letters once, when it opens, so that the size is known here.</summary>
    public sealed class FormattedText(string text, CultureInfo culture, FlowDirection flow, Typeface face, double size, Brush brush, double dpi)
    {
        /// <summary>The width of each letter at a size of one, for normal and for bold text.</summary>
        internal static readonly Dictionary<char, double>[] Letters = [[], []];

        public TextTrimming Trimming { get; set; }
        public int MaxLineCount { get; set; }
        public double MaxTextWidth { get; set; }
        internal double Full => text.Sum(c => Letters[face.Weight.Css >= 600 ? 1 : 0].TryGetValue(c, out var w) ? w : 0.56) * size;
        public double Width => MaxTextWidth > 0 ? Math.Min(Full, MaxTextWidth) : Full;
        public double Height => size * 1.33;

        /// <summary>The text with as many letters as fit.</summary>
        internal string Shown
        {
            get
            {
                if (MaxTextWidth <= 0 || Full <= MaxTextWidth) return text;
                return text[..Math.Max(1, (int)(text.Length * MaxTextWidth / Full) - 1)].TrimEnd() + "…";
            }
        }
        internal string Json => $"{Num.Quote(Shown)},{Num.Text(size)},{face.Weight.Css},{brush.Json}";
    }

    /// <summary>Numbers and words as the page reads them.</summary>
    public static class Num
    {
        public static string Text(double v)
        {
            if (!double.IsFinite(v)) return "0";
            v = Math.Round(v, 2);
            return v == 0 ? "0" : v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>A text as JSON.</summary>
        public static string Quote(string? s)
        {
            var b = new StringBuilder((s?.Length ?? 0) + 2).Append('"');
            foreach (var c in s ?? "")
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    default: if (c < 32 || c > 126) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break;
                }
            return b.Append('"').ToString();
        }
    }
}
