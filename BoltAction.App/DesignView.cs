using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>How a piece is drawn with the mouse.</summary>
public enum DrawShape { Rectangle, Circle, Outline }

/// <summary>What the next drag on the table draws: a kind of terrain, an Objective, or a Zone of one side.</summary>
public sealed record Tool(string Element, DrawShape Shape = DrawShape.Rectangle, string? Side = null)
{
    /// <summary>Pieces that are drawn as a line from end to end.</summary>
    public static bool IsLine(string element) => element is "Hedge" or "Wall" or "AntiTankObstacle" or "Road";
    /// <summary>How wide a piece that is drawn as a line gets, in inches.</summary>
    public static double Thickness(string element) => element switch { "Road" => 3, "AntiTankObstacle" => 1, _ => 0.5 };
    /// <summary>The size of a piece that is placed with a single click, in inches.</summary>
    public static (double Width, double Height) Size(string element) => element switch
    {
        "Building" => (6, 5), "Ruin" => (6, 5), "Hill" => (10, 8), "Zone" => (24, 12), _ => (8, 6)
    };
}

/// <summary>The table in the scenario builder: draws, picks, moves and reshapes the pieces in the XML.</summary>
public sealed class DesignView : TableView
{
    /// <summary>What the mouse has hold of.</summary>
    private enum Grip { None, Draw, Move, Corner, Turn, Radius, End, Point }

    private const double Near = 9; // pixels

    private EditDocument? _doc;
    private XElement? _selected;
    private Tool? _tool;
    private Grip _grip;
    private int _index;
    private bool _moved;
    private Vec2 _pressed, _mouse, _anchor, _opposite;
    private object _step = new();
    private readonly List<Vec2> _outline = [];

    /// <summary>The grid that points jump to, in inches; 0 for none.</summary>
    public double Snap { get; set; } = 1;
    /// <summary>Draws a new piece where the player drew it. The view only knows its shape.</summary>
    public event Action<XElement>? Drawn;
    /// <summary>Another piece was picked, or none.</summary>
    public event Action<XElement?>? Picked;
    /// <summary>A drag ended, so fields that show positions are out of date.</summary>
    public event Action? Reshaped;
    /// <summary>A tool was taken or put away.</summary>
    public event Action? ToolChanged;
    /// <summary>The player pressed Delete.</summary>
    public event Action? DeleteAsked;

    /// <summary>An empty table.</summary>
    public DesignView() => (Focusable, FocusVisualStyle) = (true, null);

    /// <summary>The tool in hand; null to pick and move pieces.</summary>
    public Tool? Tool
    {
        get => _tool;
        set
        {
            _tool = value;
            _outline.Clear();
            _grip = Grip.None;
            Cursor = value is null ? null : Cursors.Cross;
            ToolChanged?.Invoke();
            InvalidateVisual();
        }
    }

    /// <summary>Shows the document. A field of null means that it has a mistake, and the last good picture stays.</summary>
    public void Show(EditDocument doc, Battlefield? field, XElement? selected)
    {
        _doc = doc;
        if (field is not null) Field = field;
        _selected = selected;
        InvalidateVisual();
    }

    /// <summary>Everything on the table that can be picked: objectives over terrain over zones.</summary>
    public static IEnumerable<XElement> Pieces(XElement root) =>
        (root.Element("Objectives")?.Elements("Objective") ?? [])
        .Concat(root.Element("Terrain")?.Elements() ?? [])
        .Concat((string?)root.Element("Deployment")?.Attribute("zones") == "Custom" ? root.Element("Deployment")!.Elements("Zone") : []);

    // ======================================================================== Points and grips

    private Vec2 Round(Vec2 p) => Snap <= 0 ? p : new(Math.Round(p.X / Snap) * Snap, Math.Round(p.Y / Snap) * Snap);

    private Vec2 OnTable(Vec2 p) => Field is { } f ? new(Math.Clamp(p.X, 0, f.Width), Math.Clamp(p.Y, 0, f.Height)) : p;

    private static bool IsLine(XElement e) => Tool.IsLine(e.Name.LocalName);

    /// <summary>The points of a piece that the mouse can take hold of.</summary>
    private IEnumerable<(Grip Grip, int Index, Vec2 At)> Grips(XElement e)
    {
        if (ShapeEdit.IsPoint(e) || ShapeEdit.Outline(e) is not { } points) yield break;
        if (ShapeEdit.IsOutline(e))
            for (var i = 0; i < points.Count; i++) yield return (Grip.Point, i, points[i]);
        else if (ShapeEdit.IsCircle(e))
        {
            Vec2 centre = ShapeEdit.Anchor(e), arm = new(ShapeEdit.Get(e, "radius"), 0);
            yield return (Grip.Radius, 0, OnTable(centre + arm) == centre + arm ? centre + arm : centre - arm);
        }
        else if (IsLine(e))
        {
            var (a, b) = ShapeEdit.Ends(e);
            yield return (Grip.End, 0, a);
            yield return (Grip.End, 1, b);
        }
        else
        {
            for (var i = 0; i < 4; i++) yield return (Grip.Corner, i, points[i]);
            if (e.Name.LocalName == "Zone") yield break;
            var c = Geo.Centroid(points);
            var up = Vec2.FromAngle((ShapeEdit.Get(e, "rotation") - 90) * Math.PI / 180, ShapeEdit.Get(e, "height") / 2 + 22 / _scale);
            yield return (Grip.Turn, 0, OnTable(c + up) == c + up ? c + up : c - up);
        }
    }

    private XElement? PieceAt(Vec2 p)
    {
        if (_doc is null) return null;
        static double Area(IReadOnlyList<Vec2> s) => (s.Max(v => v.X) - s.Min(v => v.X)) * (s.Max(v => v.Y) - s.Min(v => v.Y));
        var hits = Pieces(_doc.Root).Select(e => (Piece: e, Shape: ShapeEdit.Outline(e))).Where(x => x.Shape is not null &&
            (ShapeEdit.IsPoint(x.Piece) ? x.Shape[0].DistanceTo(p) <= Math.Max(0.8, Near / _scale) : Geo.Distance(x.Shape, p) <= 4 / _scale)).ToList();
        return hits.OrderBy(x => ShapeEdit.IsPoint(x.Piece) ? 0 : x.Piece.Name.LocalName == "Zone" ? 2 : 1).ThenBy(x => Area(x.Shape!)).Select(x => x.Piece).FirstOrDefault();
    }

    // ======================================================================== Mouse and keys

    protected override void OnMouseMove(MouseEventArgs e) => Drag(Inches(e.GetPosition(this)));

    protected override void OnMouseLeave(MouseEventArgs e) { }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Down(Inches(e.GetPosition(this)), e.ClickCount > 1);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        Up(Inches(e.GetPosition(this)));
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        // Another window took the mouse in the middle of a drag
        if (_grip != Grip.None && Mouse.LeftButton == MouseButtonState.Released) Up(_mouse);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => Tool = null;

    /// <summary>The mouse goes down: draw with the tool, take hold of a grip, or pick a piece.</summary>
    public void Down(Vec2 at, bool twice = false)
    {
        (_mouse, _pressed, _moved, _step) = (at, at, false, new object());
        if (Tool is { } tool)
        {
            if (tool.Shape != DrawShape.Outline || tool.Element == "Objective") { _grip = Grip.Draw; return; }
            var p = Round(OnTable(at));
            if (twice || _outline.Count >= 3 && p.DistanceTo(_outline[0]) * _scale <= Near) FinishOutline();
            else if (_outline.Count == 0 || _outline[^1] != p) _outline.Add(p);
            InvalidateVisual();
            return;
        }
        if (_selected is { } s && Grips(s).Where(g => g.At.DistanceTo(at) * _scale <= Near).OrderBy(g => g.At.DistanceTo(at)).ToList() is { Count: > 0 } grips)
        {
            (_grip, _index, _) = grips[0];
            if (_grip == Grip.Corner) _opposite = ShapeEdit.Outline(s)![(_index + 2) % 4];
            if (_grip == Grip.End) _opposite = _index == 0 ? ShapeEdit.Ends(s).B : ShapeEdit.Ends(s).A;
            return;
        }
        var piece = PieceAt(at);
        if (piece != _selected) Picked?.Invoke(_selected = piece);
        if (piece is null) return;
        (_grip, _anchor) = (Grip.Move, ShapeEdit.Anchor(piece));
    }

    /// <summary>The mouse moves: reshape or move what it has hold of.</summary>
    public void Drag(Vec2 at)
    {
        _mouse = at;
        // A click is not a drag
        if (_grip != Grip.None && !_moved && at.DistanceTo(_pressed) * _scale > 3) _moved = true;
        if (_moved && _grip != Grip.Draw && _selected is { } s) _doc!.Change(() => Reshape(s, OnTable(at)), _step);
        InvalidateVisual();
    }

    /// <summary>Changes the piece as the grip is dragged to a point.</summary>
    private void Reshape(XElement e, Vec2 at)
    {
        switch (_grip)
        {
            case Grip.Move:
                var to = Round(_anchor + (at - OnTable(_pressed)));
                ShapeEdit.MoveTo(e, ShapeEdit.IsPoint(e) ? OnTable(to) : to);
                break;
            case Grip.Corner:
                ShapeEdit.SetCorners(e, _opposite, at, Snap);
                break;
            case Grip.End:
                var thickness = Math.Min(ShapeEdit.Get(e, "width"), ShapeEdit.Get(e, "height"));
                var (a, b) = _index == 0 ? (Round(at), _opposite) : (_opposite, Round(at));
                if (a.DistanceTo(b) >= 1) ShapeEdit.SetEnds(e, a, b, thickness);
                break;
            case Grip.Radius:
                var r = at.DistanceTo(ShapeEdit.Anchor(e));
                e.SetAttributeValue("radius", ShapeEdit.Text(Math.Max(0.5, Snap > 0 ? Math.Round(r / Snap) * Snap : r)));
                break;
            case Grip.Turn:
                // Follow the mouse, in steps of 5 degrees unless the grid is off
                var before = ShapeEdit.Get(e, "rotation");
                var angle = (at - Geo.Centroid(ShapeEdit.Outline(e)!)).Angle * 180 / Math.PI + 90;
                if (Math.Abs(Math.IEEERemainder(angle - before, 360)) > 90) angle += 180; // the grip is on the other side
                angle = Math.IEEERemainder(Snap > 0 ? Math.Round(angle / 5) * 5 : Math.Round(angle), 360);
                e.SetAttributeValue("rotation", angle == 0 ? null : ShapeEdit.Text(angle));
                break;
            case Grip.Point:
                var points = ShapeEdit.Outline(e)!.ToList();
                points[_index] = Round(at);
                ShapeEdit.SetOutline(e, points);
                break;
        }
    }

    /// <summary>The mouse is let go: the new piece or the changed shape is done.</summary>
    public void Up(Vec2 at)
    {
        _mouse = at;
        var grip = _grip;
        _grip = Grip.None;
        if (grip == Grip.Draw && Tool is { } tool)
        {
            var piece = Draw(tool, OnTable(_pressed), OnTable(at));
            Tool = null;
            Drawn?.Invoke(piece);
        }
        else if (grip != Grip.None && _moved) Reshaped?.Invoke();
        InvalidateVisual();
    }

    /// <summary>The piece between two points; a plain click gives one of a usual size.</summary>
    private XElement Draw(Tool tool, Vec2 from, Vec2 to)
    {
        var e = new XElement(tool.Element);
        if (tool.Side is not null) e.SetAttributeValue("side", tool.Side);
        Vec2 a = Round(from), b = Round(to);
        var click = from.DistanceTo(to) < 1;
        if (tool.Element == "Objective") ShapeEdit.MoveTo(e, OnTable(b));
        else if (Tool.IsLine(tool.Element) && tool.Shape == DrawShape.Rectangle)
            ShapeEdit.SetEnds(e, a, click || a == b ? a + new Vec2(8, 0) : b, Tool.Thickness(tool.Element));
        else if (tool.Shape == DrawShape.Circle)
        {
            ShapeEdit.MoveTo(e, a);
            e.SetAttributeValue("radius", ShapeEdit.Text(click ? 4 : Math.Max(1, Math.Round(a.DistanceTo(to) * 2) / 2)));
        }
        else
        {
            var (w, h) = Tool.Size(tool.Element);
            if (click) (a, to) = (Round(from - new Vec2(w / 2, h / 2)), Round(from - new Vec2(w / 2, h / 2)) + new Vec2(w, h));
            ShapeEdit.SetCorners(e, a, to, Snap);
        }
        return e;
    }

    private void FinishOutline()
    {
        if (_outline.Count < 3 || Tool is not { } tool) return;
        var e = new XElement(tool.Element);
        if (tool.Side is not null) e.SetAttributeValue("side", tool.Side);
        ShapeEdit.SetOutline(e, _outline.ToList());
        Tool = null;
        Drawn?.Invoke(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var step = Snap > 0 ? Snap : 0.25;
        switch (e.Key)
        {
            case Key.Escape when Tool is not null: Tool = null; break;
            case Key.Enter when Tool is not null: FinishOutline(); break;
            case Key.Delete: DeleteAsked?.Invoke(); break;
            case Key.Left: Nudge(-step, 0); break;
            case Key.Right: Nudge(step, 0); break;
            case Key.Up: Nudge(0, -step); break;
            case Key.Down: Nudge(0, step); break;
            default: e.Handled = false; break;
        }
    }

    private void Nudge(double dx, double dy)
    {
        if (_selected is not { } s || _doc is null) return;
        var to = ShapeEdit.Anchor(s) + new Vec2(dx, dy);
        _doc.Change(() => ShapeEdit.MoveTo(s, ShapeEdit.IsPoint(s) ? OnTable(to) : to), (s, "nudge"));
        Reshaped?.Invoke();
    }

    // ======================================================================== Drawing

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Field is null || _doc is null) return;
        if (_selected is { } s && ShapeEdit.Outline(s) is { } shape)
        {
            var pen = P(B("AmberBrush"), 2);
            if (ShapeEdit.IsPoint(s)) dc.DrawEllipse(null, pen, At(shape[0]), 13, 13);
            else dc.DrawGeometry(null, pen, Shape(shape));
            foreach (var g in Grips(s))
            {
                if (g.Grip == Grip.Turn) dc.DrawLine(P(B("AmberBrush"), 1), At(Geo.Centroid(shape)), At(g.At));
                if (g.Grip is Grip.Turn or Grip.Radius) dc.DrawEllipse(B("AmberBrush"), P(B("VoidBrush"), 1.5), At(g.At), 6, 6);
                else dc.DrawRectangle(B("AmberBrush"), P(B("VoidBrush"), 1.5), new Rect(At(g.At) - new Vector(5, 5), new Size(10, 10)));
            }
            if (_moved && _grip != Grip.None) DrawTag(dc, At(_mouse) + new Vector(0, -24), Measure(s), "AmberBrush");
        }

        if (Tool is not { } tool) return;
        if (_outline.Count > 0)
        {
            var points = _outline.Append(Round(OnTable(_mouse))).ToList();
            dc.DrawGeometry(Alpha("AmberBrush", 0.15), P(B("AmberBrush"), 1.5, DashStyles.Dash), Shape(points));
            foreach (var p in _outline) dc.DrawRectangle(B("AmberBrush"), null, new Rect(At(p) - new Vector(4, 4), new Size(8, 8)));
        }
        else if (_grip == Grip.Draw && Draw(tool, OnTable(_pressed), OnTable(_mouse)) is var piece && ShapeEdit.Outline(piece) is { } drawn)
        {
            if (drawn.Count == 1) dc.DrawEllipse(null, P(B("AmberBrush"), 2), At(drawn[0]), 9, 9);
            else dc.DrawGeometry(Alpha("AmberBrush", 0.15), P(B("AmberBrush"), 1.5, DashStyles.Dash), Shape(drawn));
            DrawTag(dc, At(_mouse) + new Vector(0, -24), Measure(piece), "AmberBrush");
        }
        else if (Snap > 0)
        {
            var c = At(Round(OnTable(_mouse)));
            dc.DrawEllipse(B("AmberBrush"), null, c, 3, 3);
        }
    }

    private static string Measure(XElement e) =>
        ShapeEdit.IsPoint(e) || ShapeEdit.IsOutline(e) ? $"{ShapeEdit.Anchor(e).X:0.#}, {ShapeEdit.Anchor(e).Y:0.#}"
        : ShapeEdit.IsCircle(e) ? $"radius {ShapeEdit.Get(e, "radius"):0.#}\""
        : $"{ShapeEdit.Get(e, "width"):0.#} x {ShapeEdit.Get(e, "height"):0.#}\"" + (ShapeEdit.Get(e, "rotation") is var r and not 0 ? $", {r:0}°" : "");
}
