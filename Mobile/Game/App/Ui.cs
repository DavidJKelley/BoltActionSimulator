using System.Windows.Controls;
using System.Windows.Media;
using BoltAction.Mobile;

namespace BoltAction.App;

/// <summary>Short ways to put a window together.</summary>
internal static class Ui
{
    /// <summary>Controls in a row or column; the style sheet says which.</summary>
    public static StackPanel Box(string css, params UIElement[] kids)
    {
        var p = new StackPanel { Class = css };
        foreach (var k in kids) p.Children.Add(k);
        return p;
    }

    /// <summary>A page behind a tab.</summary>
    public static Tab Tab(string title, string css, params UIElement[] kids)
    {
        var t = new Tab { Title = title, Class = css };
        foreach (var k in kids) t.Children.Add(k);
        return t;
    }

    /// <summary>Pages with a row of tabs.</summary>
    public static Tabs Tabs(string css, params Tab[] pages)
    {
        var t = new Tabs { Class = css };
        foreach (var p in pages) t.Children.Add(p);
        return t;
    }

    /// <summary>The coloured heading of a section.</summary>
    public static ContentControl Header(string text, string brush) => new() { Content = text, Style = (Style)Application.Current.FindResource("SectionHeader"), Background = UnitRow.Theme(brush) };
    /// <summary>The small heading above a field.</summary>
    public static TextBlock Label(string text) => new() { Text = text, Style = (Style)Application.Current.FindResource("Label") };
    /// <summary>A remark in small letters.</summary>
    public static TextBlock Hint(string text) => new() { Text = text, Style = (Style)Application.Current.FindResource("Hint") };
    /// <summary>Plain text.</summary>
    public static TextBlock Body(string text = "") => new() { Text = text, Style = (Style)Application.Current.FindResource("Body") };
    /// <summary>Something that can be longer than the screen.</summary>
    public static ScrollViewer Scroll(UIElement what, string? css = null) => new() { Content = what, Class = css };

    /// <summary>A button with a picture over its word.</summary>
    public static Button Tile(string icon, string text, string brush, RoutedEventHandler click, string? tip = null)
    {
        var b = new Button { Icon = icon, Content = text, Style = (Style)Application.Current.FindResource("Tile"), Background = UnitRow.Theme(brush), ToolTip = tip };
        b.Click += click;
        return b;
    }

    /// <summary>A button.</summary>
    public static Button Button(string text, RoutedEventHandler click, string? css = null, string? tip = null)
    {
        var b = new Button { Content = text, Class = css, ToolTip = tip };
        b.Click += click;
        return b;
    }

    /// <summary>A panel with a background.</summary>
    public static Border Card(string css, UIElement child) => new() { Child = child, Class = css };

    /// <summary>What the lines of the lists look like: n name, d detail, and what else there is.</summary>
    public static string Line(object o)
    {
        static string C(Brush b) => Num.Quote(b.Css);
        var j = new Json();
        switch (o)
        {
            case UnitRow u:
                var picture = (DrawingImage)u.Symbol;
                picture.Send();
                j.Text("n", u.Name).Text("d", u.Detail).Number("i", picture.Drawing.Id).Raw("m", C(u.MarkBrush)).Text("s", u.Status).Raw("sc", C(u.StatusBrush));
                if (u.Pins != "") j.Text("p", u.Pins);
                if (u.Opacity < 1) j.Number("o", u.Opacity);
                break;
            case FileRow f: j.Text("n", f.Name).Text("d", f.Detail).Raw("dc", C(f.DetailBrush)); break;
            case OwnFile { Row: var own }: j.Text("n", own.Name).Text("d", $"{Path.GetFileName(own.FilePath)} · {own.Detail}"); break;
            case ArmyLine a:
                j.Text("n", a.Name).Raw("nc", C(a.Brush)).Text("d", a.Detail).Text("r", a.Points);
                if (a.Left > 0) j.Number("x", a.Left);
                break;
            case PieceLine p: j.Text("n", p.Name).Raw("nc", C(p.Brush)).Text("d", p.Detail); break;
            case LogRow l: j.Text("t", l.Text).Raw("nc", C(l.Brush)).Flag("b", l.Weight.Css >= 600); break;
            default: j.Text("n", o.ToString()); break;
        }
        return j.ToString();
    }
}
