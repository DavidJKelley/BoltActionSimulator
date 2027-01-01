using System.Globalization;
using System.Net;
using System.Text;

namespace BoltAction.Core;

/// <summary>What a mark is painted with. The window and the web page each have their own colours for these.</summary>
public enum Ink { Text, Dim, Grid, Neutral, First, Second, FirstTrack, SecondTrack, Surface }

/// <summary>The end of a bar that shows its value: it is rounded, and the bar grows towards it.</summary>
public enum BarEnd { None, Right, Left, Top, Bottom }

/// <summary>Something that is drawn in a chart. Charts are drawn twice, as SVG here and by WPF in ReportView.</summary>
public abstract record Mark;
/// <summary>A bar, with its rounded end.</summary>
public sealed record Bar(double X, double Y, double W, double H, Ink Ink, BarEnd End = BarEnd.None) : Mark;
/// <summary>A line through several points.</summary>
public sealed record Stroke(IReadOnlyList<(double X, double Y)> Points, Ink Ink, double Width = 1, bool Dashed = false) : Mark;
/// <summary>A filled circle.</summary>
public sealed record Dot(double X, double Y, double R, Ink Ink) : Mark;
/// <param name="Anchor">0 starts at X, 0.5 is centred on it, 1 ends there. Y is the middle of the line.</param>
public sealed record Words(double X, double Y, string Text, double Size = 12, Ink Ink = Ink.Text, double Anchor = 0, bool Bold = false) : Mark;
/// <summary>An area that explains itself when the mouse is over it.</summary>
public sealed record Hit(double X, double Y, double W, double H, string Tip) : Mark;

/// <summary>A picture of figures, laid out on a sheet that is <see cref="Width"/> wide. Drawn by the window and as SVG in the saved page.</summary>
public sealed record Chart(string About, double Height, IReadOnlyList<Mark> Marks) : Block
{
    /// <summary>How wide every chart is, in units of its own; it is scaled to fit.</summary>
    public const double Width = 860;

    /// <summary>Shortens a text that is too long, with an ellipsis at its end.</summary>
    public static string Ends(string s, int most) => s.Length <= most ? s : s[..(most - 1)].TrimEnd() + "…";

    /// <summary>A round step for an axis with about four lines.</summary>
    public static double Step(double top)
    {
        if (top <= 0) return 1;
        var raw = top / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return new[] { 1, 2, 2.5, 5, 10 }.First(f => f * power >= raw - 1e-9) * power;
    }

    /// <summary>The chart as a picture for a web page. The colours are classes that the report's style sheet fills in.</summary>
    public string ToSvg()
    {
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string E(string s) => WebUtility.HtmlEncode(s);
        var b = new StringBuilder($"<div class=\"scroll\"><svg class=\"chart\" viewBox=\"0 0 {N(Width)} {N(Height)}\" role=\"img\" aria-label=\"{E(About)}\">");
        foreach (var m in Marks)
            b.Append(m switch
            {
                Bar r when r.W <= 0 || r.H <= 0 => "",
                Bar r => $"<path class=\"i{r.Ink}\" d=\"{Outline(r)}\"/>",
                Stroke p => $"<polyline class=\"s{p.Ink}\" fill=\"none\" stroke-width=\"{N(p.Width)}\"{(p.Dashed ? " stroke-dasharray=\"6 4\"" : " stroke-linejoin=\"round\" stroke-linecap=\"round\"")} points=\"{string.Join(' ', p.Points.Select(q => $"{N(q.X)},{N(q.Y)}"))}\"/>",
                Dot d => $"<circle class=\"i{d.Ink}\" cx=\"{N(d.X)}\" cy=\"{N(d.Y)}\" r=\"{N(d.R)}\"/>",
                Words l => $"<text class=\"i{l.Ink}\" x=\"{N(l.X)}\" y=\"{N(l.Y + l.Size * 0.36)}\" font-size=\"{N(l.Size)}\"{(l.Bold ? " font-weight=\"600\"" : "")}{(l.Anchor switch { 0 => "", 1 => " text-anchor=\"end\"", _ => " text-anchor=\"middle\"" })}>{E(l.Text)}</text>",
                Hit h => $"<rect class=\"hit\" x=\"{N(h.X)}\" y=\"{N(h.Y)}\" width=\"{N(h.W)}\" height=\"{N(h.H)}\"><title>{E(h.Tip)}</title></rect>",
                _ => ""
            });
        return b.Append("</svg></div>").ToString();
    }

    /// <summary>A bar with two rounded corners at its end, as path data for SVG and WPF alike.</summary>
    public static string Outline(Bar b)
    {
        FormattableString Path(double x, double y, double w, double h, double r) => b.End switch
        {
            BarEnd.Right => $"M{x},{y} H{x + w - r} A{r},{r} 0 0 1 {x + w},{y + r} V{y + h - r} A{r},{r} 0 0 1 {x + w - r},{y + h} H{x} Z",
            BarEnd.Left => $"M{x + w},{y} H{x + r} A{r},{r} 0 0 0 {x},{y + r} V{y + h - r} A{r},{r} 0 0 0 {x + r},{y + h} H{x + w} Z",
            BarEnd.Top => $"M{x},{y + h} V{y + r} A{r},{r} 0 0 1 {x + r},{y} H{x + w - r} A{r},{r} 0 0 1 {x + w},{y + r} V{y + h} Z",
            BarEnd.Bottom => $"M{x},{y} V{y + h - r} A{r},{r} 0 0 0 {x + r},{y + h} H{x + w - r} A{r},{r} 0 0 0 {x + w},{y + h - r} V{y} Z",
            _ => $"M{x},{y} H{x + w} V{y + h} H{x} Z"
        };
        static double R(double v) => Math.Round(v, 2);
        return FormattableString.Invariant(Path(R(b.X), R(b.Y), R(b.W), R(b.H), R(Math.Min(4, Math.Min(b.W, b.H) / 2))));
    }
}
