using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>What would happen if the player clicked here.</summary>
public sealed record Preview(Vec2 At, double Facing, bool Valid, string Label, IReadOnlyList<Vec2>? Path = null, bool Ghost = true);

/// <summary>Draws the table from above: terrain, zones, objectives and units, and what the current question allows.</summary>
public class TableView : FrameworkElement
{
    private const double Edge = 10;
    private static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>The battlefield that is shown.</summary>
    public Battlefield? Field { get; set; }
    /// <summary>The game that is shown; null for an empty table.</summary>
    public Game? Game { get; set; }
    /// <summary>The unit that is selected.</summary>
    public Unit? Selected { get; set; }
    /// <summary>The unit under the mouse.</summary>
    public Unit? Hovered { get; private set; }
    /// <summary>The question that is open, which decides what is highlighted.</summary>
    public Prompt? Prompt { get; set; }
    /// <summary>The latest event; fire and assaults are drawn as a line.</summary>
    public GameEvent? LastEvent { get; set; }
    /// <summary>How long an event stays before the next one, in milliseconds. Movement and shots keep up with it.</summary>
    public int Pace { get; set; } = 450;

    /// <summary>What a click at a point, with an optional dragged heading, would do.</summary>
    public Func<Vec2, double?, Preview?>? PreviewAt { get; set; }
    /// <summary>A click at a point. After a drag it also has the direction that was drawn.</summary>
    public event Action<Vec2, double?>? Clicked;
    /// <summary>The mouse is over another unit, or over none.</summary>
    public event Action<Unit?>? HoverChanged;

    /// <summary>Pixels for each inch.</summary>
    protected double _scale = 10;
    private Point _origin;
    private Vec2? _mouse, _pressed;

    /// <summary>An empty table.</summary>
    public TableView() => ClipToBounds = true;

    /// <summary>A brush of the theme.</summary>
    protected static Brush B(string key) => UnitRow.Theme(key);
    /// <summary>A brush of the theme, made transparent.</summary>
    protected static Brush Alpha(string key, double a) => Alpha(B(key), a);

    private static Brush Alpha(Brush brush, double a)
    {
        var b = brush.Clone();
        b.Opacity = a;
        b.Freeze();
        return b;
    }

    /// <summary>A pen, made once and kept.</summary>
    protected static Pen P(Brush b, double width, DashStyle? dash = null)
    {
        var p = new Pen(b, width) { DashStyle = dash ?? DashStyles.Solid };
        p.Freeze();
        return p;
    }

    /// <summary>The side of the person at this screen, drawn in cyan.</summary>
    public int Viewpoint { get; set; }

    private string Side(int side) => side == Viewpoint ? "CyanBrush" : "RoseBrush";

    // ======================================================================== Mouse

    /// <summary>From the screen to the table.</summary>
    protected Vec2 Inches(Point p) => new((p.X - _origin.X) / _scale, (p.Y - _origin.Y) / _scale);
    /// <summary>From the table to the screen.</summary>
    protected Point At(Vec2 v) => new(_origin.X + v.X * _scale, _origin.Y + v.Y * _scale);

    /// <summary>The unit drawn at a point, if any.</summary>
    public Unit? UnitAt(Vec2 p) => Game?.Units.Where(u => u.OnTable && u.DistanceTo(p) <= 0.9)
        .OrderBy(u => u.DistanceTo(p)).ThenBy(u => u.Position.DistanceTo(p)).FirstOrDefault();

    protected override void OnMouseMove(MouseEventArgs e) => Moved(Inches(e.GetPosition(this)));

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        _mouse = null;
        SetHover(null);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Press(Inches(e.GetPosition(this)));
        CaptureMouse();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        Release(Inches(e.GetPosition(this)));
    }

    /// <summary>The mouse moved.</summary>
    public void Moved(Vec2 p)
    {
        _mouse = p;
        if (_pressed is null) SetHover(UnitAt(p));
        InvalidateVisual();
    }

    /// <summary>The button went down.</summary>
    public void Press(Vec2 p) => _pressed = p;

    /// <summary>The button was let go: a click, with a direction when the mouse was dragged.</summary>
    public void Release(Vec2 p)
    {
        if (_pressed is not { } from) return;
        _pressed = null;
        Clicked?.Invoke(from, Dragged(from, p));
        InvalidateVisual();
    }

    private static double? Dragged(Vec2 from, Vec2 to) => from.DistanceTo(to) > 1 ? (to - from).Angle : null;

    private void SetHover(Unit? u)
    {
        if (u == Hovered) return;
        Hovered = u;
        HoverChanged?.Invoke(u);
    }

    // ======================================================================== Drawing

    private static readonly Brush Shadow = Alpha(Brushes.Black, 0.35);

    protected override void OnRender(DrawingContext dc)
    {
        if (Field is not { } f || ActualWidth < 40 || ActualHeight < 40) return;
        dc.DrawRectangle(B("VoidBrush"), null, new Rect(RenderSize));
        _scale = Math.Min((ActualWidth - 2 * Edge) / f.Width, (ActualHeight - 2 * Edge) / f.Height);
        _origin = new((ActualWidth - f.Width * _scale) / 2, (ActualHeight - f.Height * _scale) / 2);

        if (!_frame) Record(f);
        _frame = false;
        Compose(dc, f);
    }

    /// <summary>Draws everything once. While units move, only these pieces are put together again.</summary>
    private void Record(Battlefield f)
    {
        _ground = Draw(dc => DrawGround(dc, f));
        _units.Clear();
        _badges.Clear();
        _smoke = null;
        if (Game is not null)
        {
            Follow(Game);
            var units = Game.Units.Where(u => u.OnTable).ToList();
            foreach (var u in units) _units.Add((u, Draw(dc => DrawUnit(dc, u, u.Position, u.Facing, false, 1))));
            _smoke = Draw(dc =>
            {
                foreach (var t in f.Terrain.Where(t => t.Type == TerrainType.Smoke)) MapPainter.Smoke(dc, t, At, _scale);
                foreach (var (at, smoke, side) in Game.Called) DrawCalled(dc, at, smoke, side);
            });
            _labels.Clear();
            foreach (var u in units.OrderBy(u => u == Selected ? 0 : u.SpotterFor is null ? 1 : 2)) _badges.Add((u, Draw(dc => DrawBadges(dc, u))));
        }
        _front = Draw(dc =>
        {
            DrawTargets(dc);
            DrawEffect(dc);
            DrawPreview(dc);
        });
    }

    /// <summary>Puts the picture together from its layers: ground, units on their way, and effects.</summary>
    private void Compose(DrawingContext dc, Battlefield f)
    {
        var table = new Rect(At(new(0, 0)), At(new(f.Width, f.Height)));
        dc.PushClip(new RectangleGeometry(table));
        dc.DrawDrawing(_ground);
        var now = Now;
        foreach (var t in f.Terrain) if (t.Type == TerrainType.Wreck && Moving) BattleEffects.Burn(dc, Geo.Centroid(t.Shape), now, At, _scale);
        foreach (var (u, picture) in _units)
        {
            if (_tracks.GetValueOrDefault(u) is not { } track || now >= track.Until) { dc.DrawDrawing(picture); continue; }
            var (at, facing, light) = track.Now(now);
            var (from, to) = (At(u.Position), At(at));
            var m = new Matrix();
            m.RotateAt((facing - u.Facing) * 180 / Math.PI, from.X, from.Y);
            m.Translate(to.X - from.X, to.Y - from.Y);
            if (!u.IsVehicle && u.Type != UnitType.Artillery && !u.HasFixedWeapon) { m = new Matrix(); m.Translate(to.X - from.X, to.Y - from.Y); } // men do not turn as one
            dc.PushOpacity(light);
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawDrawing(picture);
            dc.Pop();
            dc.Pop();
        }
        if (_smoke is not null) dc.DrawDrawing(_smoke);
        _effects.Draw(dc, now, At, _scale);
        foreach (var (u, picture) in _badges)
        {
            if (_tracks.GetValueOrDefault(u) is not { } track || now >= track.Until) { dc.DrawDrawing(picture); continue; }
            var (at, _, light) = track.Now(now);
            dc.PushOpacity(light);
            dc.PushTransform(new TranslateTransform((at.X - u.Position.X) * _scale, (at.Y - u.Position.Y) * _scale));
            dc.DrawDrawing(picture);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawDrawing(_front);
        dc.Pop();
    }

    private static Drawing Draw(Action<DrawingContext> draw)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open()) draw(dc);
        g.Freeze();
        return g;
    }

    private void DrawGround(DrawingContext dc, Battlefield f)
    {
        var table = new Rect(At(new(0, 0)), At(new(f.Width, f.Height)));
        var ground = MapPainter.Ground(f.Map);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x12, 0x1B, 0x19)), P(B("LineBrightBrush"), 1.5), table);
        if (ground is not null) dc.DrawImage(MapPainter.Table(f, ground, _scale, VisualTreeHelper.GetDpi(this).PixelsPerDip), table);
        var grid = ground is null ? P(Alpha("LineBrightBrush", 0.35), 1) : P(Alpha(Brushes.Black, 0.13), 1);
        for (var x = 12.0; x < f.Width; x += 12) dc.DrawLine(grid, At(new(x, 0)), At(new(x, f.Height)));
        for (var y = 12.0; y < f.Height; y += 12) dc.DrawLine(grid, At(new(0, y)), At(new(f.Width, y)));

        for (var side = 0; side < 2; side++)
            foreach (var z in f.Zones[side])
                dc.DrawGeometry(Alpha(Side(side), Prompt?.Kind == PromptKind.Deploy && side == Viewpoint ? (ground is null ? 0.10 : 0.22) : ground is null ? 0.035 : 0.07), P(Alpha(Side(side), ground is null ? 0.45 : 0.9), ground is null ? 1 : 1.5, DashStyles.Dash), Shape(z));

        foreach (var t in f.Terrain.Where(t => t.Type != TerrainType.Smoke).OrderBy(t => t.Type == TerrainType.Road ? 1 : 0)) DrawTerrain(dc, t, ground is not null);
        DrawAllowed(dc);
        foreach (var o in f.Objectives) DrawObjective(dc, o);
    }

    // ======================================================================== Movement

    /// <summary>A unit on its way from where it was drawn to where it is.</summary>
    private sealed record Track(Vec2 At, double Facing, Vec2 From, double FromFacing, double FromLight, double Start, double Until)
    {
        /// <summary>Where the unit is drawn at a moment, and how clearly.</summary>
        public (Vec2 At, double Facing, double Light) Now(double now)
        {
            if (now >= Until) return (At, Facing, 1);
            var t = Math.Clamp((now - Start) / (Until - Start), 0, 1);
            var s = t * t * (3 - 2 * t);
            return (From + (At - From) * s, FromFacing + Math.IEEERemainder(Facing - FromFacing, 2 * Math.PI) * s, FromLight + (1 - FromLight) * Math.Min(1, t * 2));
        }
    }

    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static double Now => Clock.Elapsed.TotalSeconds;

    private readonly Dictionary<Unit, Track> _tracks = [];
    private readonly BattleEffects _effects = new();
    private readonly List<(Unit Unit, Drawing Picture)> _units = [], _badges = [];
    private Drawing? _ground, _smoke, _front;
    private Game? _followed;
    private GameEvent? _shown;
    private Unit? _shooter, _target;
    private bool _frame, _running;
    private double _last;

    private bool Moving => _running && Drift.Allowed;

    /// <summary>Sees what changed since the last picture, and sets it in motion.</summary>
    private void Follow(Game game)
    {
        var now = Now;
        if (_followed != game)
        {
            (_followed, _shown, _shooter, _target) = (game, null, null, null);
            _tracks.Clear();
            _effects.Clear();
            Run();
        }
        if (!Moving) return;
        var length = Math.Clamp(Pace * 0.0013, 0.09, 0.7);
        foreach (var u in game.Units)
        {
            var old = _tracks.GetValueOrDefault(u);
            if (!u.OnTable)
            {
                if (old is null) continue;
                if (u.Destroyed) _effects.Destroyed(u, old.At, now);
                _tracks.Remove(u);
            }
            else if (old is null)
            {
                _tracks[u] = new(u.Position, u.Facing, u.Position, u.Facing, 0, now, now + length);
                if (game.Turn > 0) _effects.Raise(u.Position, now);
            }
            else if (old.At.DistanceTo(u.Position) > 0.05 || Math.Abs(old.Facing - u.Facing) > 0.02)
            {
                var (at, facing, light) = old.Now(now);
                _tracks[u] = new(u.Position, u.Facing, at, facing, light, now, now + length);
                if (u.IsVehicle) _effects.Raise(at, now);
            }
        }

        if (LastEvent == _shown || LastEvent is not { } e) return;
        _shown = e;
        var pace = Math.Clamp(Pace / 450.0, 0.25, 1.4);
        Vec2 Where(Unit u) => u.Building is { } b ? Geo.Centroid(b.Shape) : u.Position;
        switch (e.Kind)
        {
            case EventKind.Fire when e.Actor is { } a && e.Target is { } b:
                // The shots come first; the event after it tells what they did
                if ((a, b) == (_shooter, _target)) { _effects.Struck(Where(b), now); (_shooter, _target) = (null, null); }
                else { _effects.Shoot(a, Where(a), Where(b), now, pace); (_shooter, _target) = (a, b); }
                return;
            case EventKind.Assault when e.Actor is { } a && e.Target is { } b: _effects.Fight(Where(a), Where(b), now); break;
            case EventKind.Damage when e.Actor is { Destroyed: false } hurt: _effects.Struck(Where(hurt), now); break;
            case EventKind.Order when e.Actor is { OnTable: true, Building: null } u: _effects.Ordered(u.Position, u.Radius + 0.4, B(u.Order is { } o ? UnitRow.OrderBrushKey(o) : "AmberBrush"), now); break;
        }
        if (e.Kind == EventKind.Order) (_shooter, _target) = (null, null);
    }

    /// <summary>Keeps the picture moving for as long as there is a game on the screen.</summary>
    private void Run()
    {
        if (_running) return;
        _running = true;
        CompositionTarget.Rendering += Frame;
        void Stop(object s, RoutedEventArgs e)
        {
            CompositionTarget.Rendering -= Frame;
            Unloaded -= Stop;
            (_running, _followed) = (false, null);
        }
        Unloaded += Stop;
    }

    private void Frame(object? sender, EventArgs e)
    {
        if (!IsVisible || Field is null || !Drift.Allowed || _ground is null) return;
        var now = Now;
        _effects.Forget(now);
        // At full speed while something happens; smoke over the wrecks needs less
        var busy = _effects.Any || _tracks.Values.Any(t => now < t.Until + 0.05);
        if (!busy && (now - _last < 0.05 || !Field.Terrain.Any(t => t.Type == TerrainType.Wreck))) return;
        _last = now;
        _frame = true;
        InvalidateVisual();
    }

    // ======================================================================== Pieces

    /// <summary>An outline on the screen.</summary>
    protected Geometry Shape(IEnumerable<Vec2> points)
    {
        var list = points.Select(At).ToList();
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(list[0], true, true);
            c.PolyLineTo(list.Skip(1).ToList(), true, false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>The colours of a kind of terrain.</summary>
    private static (Color Fill, Color Line) Colours(TerrainType t)
    {
        static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
        return t switch
        {
            TerrainType.Woods => (C(0x90234A35), C(0xFF3F7A5A)),
            TerrainType.Rough => (C(0x90333022), C(0xFF6B613F)),
            TerrainType.Ruin => (C(0xA03A312C), C(0xFF8C7360)),
            TerrainType.Building => (C(0xFF4A3E2C), C(0xFFE8C48A)),
            TerrainType.Hedge => (C(0xFF3F7A5A), C(0xFF3F7A5A)),
            TerrainType.Wall => (C(0xFF8A94A8), C(0xFF8A94A8)),
            TerrainType.AntiTankObstacle => (C(0xFF566074), C(0xFF8A94A8)),
            TerrainType.Road => (C(0xB02C333D), C(0x00000000)),
            TerrainType.Water => (C(0xFF163B4C), C(0xFF2B6577)),
            TerrainType.Hill => (C(0xFF2B332A), C(0xFF5B6B55)),
            _ => (C(0xFF302022), C(0xFFFF7385))
        };
    }

    /// <summary>Where a barrage or a smoke screen has been called to.</summary>
    private void DrawCalled(DrawingContext dc, Vec2 at, bool smoke, int side)
    {
        var pen = P(B(smoke ? "TextBrush" : "AmberBrush"), 2, DashStyles.Dash);
        var c = At(at);
        dc.DrawEllipse(null, pen, c, 6 * _scale, 6 * _scale);
        dc.DrawLine(pen, c - new Vector(10, 0), c + new Vector(10, 0));
        dc.DrawLine(pen, c - new Vector(0, 10), c + new Vector(0, 10));
        DrawTag(dc, c + new Vector(0, -20), smoke ? "Smoke called" : "Barrage called", Side(side));
    }

    /// <summary>A piece of terrain. On a map with a picture it is already painted, and gets its outline only when it matters.</summary>
    private void DrawTerrain(DrawingContext dc, Terrain t, bool painted)
    {
        if (painted)
        {
            if (Prompt?.Move?.Buildings.Contains(t) == true) dc.DrawGeometry(null, P(B("AmberBrush"), 3), Shape(t.Shape));
            else if (t.Type is TerrainType.Woods or TerrainType.Rough or TerrainType.Ruin) dc.DrawGeometry(null, P(Alpha(Brushes.Black, 0.35), 1, DashStyles.Dot), Shape(t.Shape));
            if (t.Type is TerrainType.Road or TerrainType.Wreck or TerrainType.Water or TerrainType.Hedge or TerrainType.Wall or TerrainType.AntiTankObstacle || t.Garrison is not null) return;
            var name = Text(t.Name, 10, Alpha("TextBrush", 0.95));
            if (name.Width >= Math.Max((t.Box.MaxX - t.Box.MinX) * _scale, 60)) return;
            var at = At(Geo.Centroid(t.Shape)) - new Vector(name.Width / 2, name.Height / 2);
            dc.DrawRoundedRectangle(Alpha(Brushes.Black, 0.38), null, new Rect(at.X - 4, at.Y - 1, name.Width + 8, name.Height + 2), 4, 4);
            dc.DrawText(name, at);
            return;
        }
        var (fill, line) = Colours(t.Type);
        var pen = Prompt?.Move?.Buildings.Contains(t) == true ? P(B("AmberBrush"), 2.5)
            : P(new SolidColorBrush(line), t.Type == TerrainType.Building ? 2 : 1, t.Type == TerrainType.Ruin ? DashStyles.Dash : null);
        dc.DrawGeometry(new SolidColorBrush(fill), pen, Shape(t.Shape));
        if (t.Type is TerrainType.Road or TerrainType.Wreck or TerrainType.Water || t.Garrison is not null) return;
        var label = Text(t.Name, 10, Alpha("TextBrush", 0.5));
        if (label.Width >= Math.Max((t.Box.MaxX - t.Box.MinX) * _scale, 60)) return;
        dc.DrawText(label, At(Geo.Centroid(t.Shape)) + new Vector(-label.Width / 2, t.Box.MaxY - t.Box.MinY < 2 ? 5 : -label.Height / 2));
    }

    /// <summary>Draws an objective in the colour of the side that holds it.</summary>
    private void DrawObjective(DrawingContext dc, Objective o)
    {
        const double r = 7;
        var p = At(o.Position);
        var brush = B(o.Destroyed ? "FaintBrush" : (o.HeldBy ?? o.Owner) is { } side ? Side(side) : "AmberBrush");
        dc.DrawEllipse(null, P(Alpha(brush, 0.45), 1, DashStyles.Dot), p, 3 * _scale, 3 * _scale);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(p.X, p.Y - r), true, true);
            c.PolyLineTo([new(p.X + r, p.Y), new(p.X, p.Y + r), new(p.X - r, p.Y)], true, false);
        }
        dc.DrawGeometry(brush, P(B("VoidBrush"), 1.5), g);
        var label = Text(o.Destroyed ? o.Name + " (destroyed)" : o.Name, 10.5, brush);
        dc.DrawRoundedRectangle(Alpha("VoidBrush", 0.6), null, new Rect(p.X - label.Width / 2 - 4, p.Y - r - label.Height - 3, label.Width + 8, label.Height + 2), 4, 4);
        dc.DrawText(label, new(p.X - label.Width / 2, p.Y - r - label.Height - 2));
    }

    /// <summary>Draws a unit: its men or its vehicle, its order, its pins and its name.</summary>
    private void DrawUnit(DrawingContext dc, Unit u, Vec2 at, double facing, bool ghost, double opacity)
    {
        dc.PushOpacity(opacity);
        var colour = B(Side(u.Side));
        var can = !ghost && Prompt?.Kind == PromptKind.Order && Prompt.Units.Contains(u);
        var ring = u == Selected && !ghost ? B("TextBrush") : can ? B("AmberBrush") : null;
        if (u.Building is { } house && !ghost)
        {
            dc.DrawGeometry(Alpha(colour, 0.25), P(ring ?? colour, ring is null ? 2 : 3), Shape(house.Shape));
            var men = Text(u.Strength + (u.Strength == 1 ? " man" : " men"), 11, B("TextBrush"));
            dc.DrawText(men, At(Geo.Centroid(house.Shape)) + new Vector(-men.Width / 2, -men.Height / 2));
        }
        else if (u.IsVehicle) DrawVehicle(dc, u, at, facing, colour, ring);
        else
        {
            var r = (u.Radius + 0.35) * _scale;
            if (ring is not null) dc.DrawEllipse(null, P(ring, 2), At(at), r, r);
            if (u.HasFixedWeapon) DrawGun(dc, u, at, facing);
            for (var i = 0; i < u.Figures.Count; i++)
            {
                var man = u.Figures[i];
                var pen = man.Leader ? P(B("AmberBrush"), 2) : man.Weapon is { Team: true } || man.Extra is not null ? P(B("TextBrush"), 1.5) : P(B("VoidBrush"), 1);
                var p = At(at + u.FigureOffset(i));
                if (!ghost) dc.DrawEllipse(Shadow, null, p + new Vector(0.13 * _scale, 0.17 * _scale), 0.52 * _scale, 0.52 * _scale);
                DrawWeapon(dc, man, at + u.FigureOffset(i), facing, u.HasFixedWeapon);
                dc.DrawEllipse(colour, pen, p, 0.5 * _scale, 0.5 * _scale);
                // The helmet
                if (!ghost) dc.DrawEllipse(Alpha(Brushes.Black, 0.28), null, p, 0.27 * _scale, 0.27 * _scale);
            }
        }
        dc.Pop();
    }

    /// <summary>What a man carries, sticking out in front of him: special weapons are thicker and longer than rifles.</summary>
    private void DrawWeapon(DrawingContext dc, Figure man, Vec2 at, double facing, bool crew)
    {
        if (man.Weapon is not { } w || w.Fixed || crew) return;
        var (length, width) = w.MachineGun ? (1.35, 0.2) : w.Flamethrower || w.Mortar || w.Heavy ? (1.25, 0.34) : w.Sniper ? (1.5, 0.12) : w.Range <= 6 ? (0, 0) : w.Assault ? (0.8, 0.15) : (1.05, 0.1);
        if (length == 0) return;
        var side = Vec2.FromAngle(facing + Math.PI / 2, 0.22);
        Vec2 from = at + side - Vec2.FromAngle(facing, 0.3), to = at + side + Vec2.FromAngle(facing, length);
        dc.DrawLine(P(B("VoidBrush"), Math.Max(2.4, (width + 0.12) * _scale)), At(from), At(to));
        dc.DrawLine(P(w.Flamethrower ? B("AmberBrush") : B("TextBrush"), Math.Max(1.2, width * _scale)), At(from), At(to));
        if (!w.MachineGun) return;
        // Its bipod
        var foot = to - Vec2.FromAngle(facing, 0.2);
        dc.DrawLine(P(B("TextBrush"), 1.2), At(foot + side * 1.6), At(foot - side * 1.6));
    }

    /// <summary>A crewed weapon from above: a machine gun on its tripod, a mortar on its plate, or a gun with shield, wheels and trails.</summary>
    private void DrawGun(DrawingContext dc, Unit u, Vec2 at, double facing)
    {
        Vec2 F(double ahead, double aside = 0) => at + Vec2.FromAngle(facing, ahead) + Vec2.FromAngle(facing + Math.PI / 2, aside);
        void Bar(Vec2 a, Vec2 b, double width, string key = "TextBrush")
        {
            dc.DrawLine(P(B("VoidBrush"), width * _scale + 2), At(a), At(b));
            dc.DrawLine(P(B(key), Math.Max(1.5, width * _scale)), At(a), At(b));
        }
        switch (u.Kind)
        {
            case UnitKind.MachineGun:
                foreach (var (x, y) in new[] { (1.5, 0.75), (1.5, -0.75), (-0.2, 0.0) }) Bar(F(0.7), F(x, y), 0.08);
                Bar(F(0.4), F(1.3), 0.34);
                Bar(F(1.3), F(2.2), 0.16);
                break;
            case UnitKind.Mortar:
                dc.DrawEllipse(B("SandBrush"), P(B("VoidBrush"), 1), At(F(0.7)), 0.6 * _scale, 0.6 * _scale);
                Bar(F(1.7, 0.6), F(1.7, -0.6), 0.1);
                Bar(F(0.7), F(2), 0.36);
                break;
            default:
                var big = u.Kind == UnitKind.FieldGun ? 0.42 : u.Kind == UnitKind.AntiAircraftGun ? 0.14 : 0.2;
                Bar(F(0.4, 0.2), F(-1.4, 0.8), 0.12);
                Bar(F(0.4, -0.2), F(-1.4, -0.8), 0.12);
                foreach (var side in new[] { -1, 1 }) Bar(F(0, 1.05 * side), F(0.9, 1.05 * side), 0.3, "SandBrush");
                if (u.Kind == UnitKind.AntiAircraftGun) { Bar(F(0.4, 0.2), F(2.6, 0.2), big); Bar(F(0.4, -0.2), F(2.6, -0.2), big); }
                else if (u.Kind == UnitKind.RocketLauncher) foreach (var y in new[] { -0.5, 0, 0.5 }) Bar(F(0, y), F(1.8, y), 0.26);
                else Bar(F(0), F(u.Kind == UnitKind.FieldGun ? 2.1 : 3), big);
                Bar(F(0.8, 0.95), F(0.8, -0.95), 0.14);
                break;
        }
    }

    /// <summary>Draws a vehicle or a gun from above, by its kind.</summary>
    private void DrawVehicle(DrawingContext dc, Unit u, Vec2 at, double facing, Brush colour, Brush? ring)
    {
        var (length, width) = (u.HullLength / 2, u.HullWidth / 2);
        Vec2 F(double ahead, double aside) => at + Vec2.FromAngle(facing, ahead * length) + Vec2.FromAngle(facing + Math.PI / 2, aside * width);
        Geometry Box(double back, double front, double wide, double nose = -1) =>
            Shape([F(back, -wide), F(front, -(nose < 0 ? wide : nose)), F(front, nose < 0 ? wide : nose), F(back, wide)]);
        void Bar(Vec2 a, Vec2 b, double thick, Brush brush)
        {
            dc.DrawLine(P(B("VoidBrush"), thick * _scale + 2), At(a), At(b));
            dc.DrawLine(P(brush, thick * _scale), At(a), At(b));
        }
        var hull = Shape(Geo.Rectangle(at, u.HullLength, u.HullWidth, facing));
        var dark = P(B("VoidBrush"), 1.2);
        dc.DrawGeometry(Shadow, null, Shape(Geo.Rectangle(at + new Vec2(0.25, 0.32), u.HullLength, u.HullWidth, facing)));
        if (ring is not null) dc.DrawGeometry(null, P(ring, 6), hull);
        dc.PushOpacity(u.Immobilised ? 0.6 : 1);
        // What it runs on, which sticks out under the body
        var rubber = B("Hull3Brush");
        foreach (var side in new[] { -1, 1 })
        {
            if (u.Drive != Drive.Wheeled)
            {
                var end = u.Drive == Drive.Tracked ? 0.98 : 0.05;
                dc.DrawGeometry(rubber, dark, Shape([F(-0.98, side), F(end, side), F(end, side * 0.62), F(-0.98, side * 0.62)]));
                for (var x = -0.94; x < end; x += 0.7 / u.HullLength) dc.DrawLine(P(B("FaintBrush"), 1), At(F(x, side)), At(F(x, side * 0.66)));
            }
            var axles = u.Drive switch { Drive.Tracked => [], Drive.HalfTracked => [0.62], _ => u.HullLength > 5 ? new[] { 0.62, -0.35, -0.72 } : [0.6, -0.6] };
            foreach (var x in axles) dc.DrawGeometry(rubber, dark, Shape([F(x - 0.17, side), F(x + 0.17, side), F(x + 0.17, side * 0.66), F(x - 0.17, side * 0.66)]));
        }
        var tracked = u.Drive == Drive.Tracked;
        switch (u.Kind)
        {
            case UnitKind.Truck or UnitKind.Ambulance:
                dc.DrawGeometry(colour, dark, Box(-0.98, 1, 0.8, 0.66));
                // A canvas cover with its hoops, then the windscreen
                dc.DrawGeometry(u.Kind == UnitKind.Ambulance ? B("TextBrush") : B("SandBrush"), dark, Box(-0.98, 0.2, 0.86));
                if (u.Kind == UnitKind.Truck) for (var x = -0.7; x < 0.1; x += 0.29) dc.DrawLine(P(Alpha("VoidBrush", 0.45), 1), At(F(x, -0.86)), At(F(x, 0.86)));
                else { Bar(F(-0.7, 0), F(-0.1, 0), 0.4, B("RoseBrush")); Bar(F(-0.4, -0.5), F(-0.4, 0.5), 0.4, B("RoseBrush")); }
                dc.DrawLine(P(B("VoidBrush"), 0.3 * _scale), At(F(0.42, -0.6)), At(F(0.42, 0.6)));
                break;
            case UnitKind.Car or UnitKind.ArmouredTransport:
                dc.DrawGeometry(colour, dark, Box(-0.98, 1, tracked ? 0.62 : 0.8, tracked ? 0.55 : 0.6));
                // The open back with its benches
                dc.DrawGeometry(Alpha("VoidBrush", 0.75), null, Box(-0.86, 0.12, tracked ? 0.46 : 0.6));
                foreach (var y in new[] { -0.42, 0.42 }) dc.DrawLine(P(B("SandBrush"), 0.22 * _scale), At(F(-0.8, y)), At(F(0, y)));
                dc.DrawLine(P(B("VoidBrush"), 0.2 * _scale), At(F(0.28, -0.6)), At(F(0.28, 0.6)));
                break;
            default:
                dc.DrawGeometry(colour, dark, Box(-0.95, 1, tracked ? 0.64 : 0.78, tracked ? 0.64 : 0.5));
                break;
        }
        // The front plate, then the gun: in a turret, or in the hull
        dc.DrawLine(P(B("TextBrush"), 2.5), At(F(1, -0.5)), At(F(1, 0.5)));
        var gun = u.Guns.FirstOrDefault(g => g.Mount == Mount.Turret) ?? (u.Kind == UnitKind.ArmouredCar ? u.Guns.FirstOrDefault() : null);
        var fixedGun = u.Guns.FirstOrDefault(g => !g.InTurret);
        double Thick(Gun g) => g.Weapon.MachineGun ? 0.12 : g.Weapon.Howitzer || g.Weapon.He >= 3 ? 0.4 : 0.26;
        if (u.Kind == UnitKind.RocketLauncher)
            foreach (var y in new[] { -0.45, -0.15, 0.15, 0.45 }) Bar(F(-0.9, y), F(0.3, y), 0.2, B("TextBrush"));
        else if (gun is not null)
        {
            var aim = facing + (gun.JammedAt ?? 0);
            Bar(at, at + Vec2.FromAngle(aim, u.HullLength * (gun.Weapon.MachineGun ? 0.38 : 0.72)), Thick(gun), B("TextBrush"));
            var r = u.HullWidth * 0.36 * _scale;
            dc.DrawEllipse(B("Hull3Brush"), P(colour, 2), At(at), r, r);
            dc.DrawEllipse(colour, null, At(at - Vec2.FromAngle(aim, u.HullWidth * 0.1)), r * 0.38, r * 0.38);
        }
        else if (u.Kind == UnitKind.AssaultGun && fixedGun is not null)
        {
            dc.DrawGeometry(B("Hull3Brush"), P(colour, 2), Box(-0.6, 0.35, 0.56, 0.4));
            Bar(F(0.1, 0), F(1.45, 0), Thick(fixedGun), B("TextBrush"));
        }
        else if (u.Guns.FirstOrDefault() is { } mg) Bar(F(0.05, 0), F(0.62, 0), Math.Max(0.12, Thick(mg) * 0.7), B("TextBrush"));
        dc.Pop();
    }

    /// <summary>Where names are drawn already, so that others move out of the way.</summary>
    private readonly List<Rect> _labels = [];

    /// <summary>The unit's name, its order and its pins.</summary>
    private void DrawBadges(DrawingContext dc, Unit u)
    {
        var below = u.Building is { } b ? new Vec2(Geo.Centroid(b.Shape).X, b.Box.MaxY)
            : new Vec2(u.Position.X, u.IsVehicle ? u.Hull.Max(h => h.Y) : u.Position.Y + u.Radius);
        // In a big battle the symbols say enough, and names would only cover each other
        var full = !Crowded && !(Many && u.Kind is (UnitKind.Officer or UnitKind.Medic or UnitKind.Observer)) || u == Selected || u == Hovered || LastEvent is { } e && (e.Actor == u || e.Target == u);
        var plate = Math.Clamp(_scale / 11, 0.72, 1.15);
        var (wide, high) = (UnitSymbol.Width * plate, UnitSymbol.Height * plate);
        var rim = u.Order is { } given ? B(UnitRow.OrderBrushKey(given)) : null;
        var name = full ? Text(u.Name, 11, B("TextBrush")) : null;
        var order = u.Order is { } o && full ? Text(o.ToString().ToUpperInvariant(), 9, B(UnitRow.OrderBrushKey(o))) : null;
        var width = wide + (name is null ? 0 : name.Width + 9) + (order is null ? 0 : order.Width + 5);
        var x = KeepIn(At(below).X - width / 2, width);
        var bottom = _origin.Y + Field!.Height * _scale - high - 2;
        var y = Math.Min(At(below).Y + 3, bottom);
        // Below the unit, or above it, or a little further away
        var above = At(new(0, u.Building is { } h ? h.Box.MinY : u.IsVehicle ? u.Hull.Min(p => p.Y) : u.Position.Y - u.Radius)).Y - high - 3;
        var room = width + (u.Pins > 0 ? 24 : 6);
        foreach (var free in new[] { y, above, y + high + 3, above - high - 3, y + 2 * high + 6, above - 2 * high - 6 })
            if (free > _origin.Y && free <= bottom && !_labels.Any(l => l.IntersectsWith(new Rect(x - 3, free, room, high + 1)))) { y = free; break; }
        _labels.Add(new Rect(x - 3, y, room, high + 1));
        var line = y + high / 2;
        if (name is not null)
        {
            dc.DrawRoundedRectangle(Alpha("VoidBrush", 0.78), null, new Rect(x + wide / 2, line - 8.5, width - wide / 2 + 5, 17), 4, 4);
            dc.DrawText(name, new(x + wide + 6, line - name.Height / 2));
            if (order is not null) dc.DrawText(order, new(x + wide + name.Width + 11, line - order.Height / 2));
        }
        UnitSymbol.Draw(dc, u.Kind, u.Side == Viewpoint, new(x, y), plate, rim);
        if (u.Pins == 0) return;
        var pins = Text(u.Pins.ToString(), 11, B("VoidBrush"));
        var c = new Point(x + width + 12, line);
        dc.DrawEllipse(B("AmberBrush"), P(B("VoidBrush"), 1.5), c, 8.5, 8.5);
        dc.DrawText(pins, new(c.X - pins.Width / 2, c.Y - pins.Height / 2));
    }

    /// <summary>So many units on the table that their names would not fit.</summary>
    protected virtual bool Crowded => _units.Count > 34;
    /// <summary>Enough units to leave out the names that only repeat the symbol.</summary>
    private bool Many => _units.Count > 14;

    /// <summary>Keeps a label of some width on the table.</summary>
    private double KeepIn(double x, double width) => Math.Max(_origin.X + 6, Math.Min(x, _origin.X + Field!.Width * _scale - width - 8));

    /// <summary>Shades where the unit can go, and rings what it can assault or board.</summary>
    private void DrawAllowed(DrawingContext dc)
    {
        if (Prompt?.Move is not { } m) return;
        var dot = Alpha("CyanBrush", MapPainter.Ground(Field!.Map) is null ? 0.28 : 0.5);
        var size = m.Unit.IsVehicle && !m.Entering ? 3 : 0.42 * _scale;
        foreach (var d in m.Destinations) dc.DrawEllipse(dot, null, At(d), size, size);
        foreach (var t in m.Assaults.Select(a => a.Target).Concat(m.Transports))
        {
            var r = (t.Radius + 0.8) * _scale;
            dc.DrawEllipse(null, P(B(t.Side == m.Unit.Side ? "MintBrush" : "RoseBrush"), 3), At(t.Position), r, r);
        }
    }

    /// <summary>Marks the targets that can be fired at, the best one brightest.</summary>
    private void DrawTargets(DrawingContext dc)
    {
        if (Prompt is { Kind: PromptKind.Confirm, Unit: { } a, Enemy: { } b })
            dc.DrawLine(P(Alpha("RoseBrush", 0.8), 2, DashStyles.Dash), At(a.Position), At(b.Position));
        if (Prompt is not { Kind: PromptKind.Target, Unit: { } shooter }) return;
        var best = Prompt.Targets.Max(Weight);
        foreach (var t in Prompt.Targets.OrderBy(Weight))
        {
            var over = t.Target == Hovered;
            dc.DrawLine(P(Alpha("RoseBrush", over ? 1 : 0.4), over ? 2.5 : 1.5), At(shooter.Position), At(t.Target.Position));
            DrawTag(dc, At(t.Target.Position) + new Vector(0, -t.Target.Radius * _scale - 14), $"{t.Distance:0}\" · {HumanPlayer.Describe(t.Target, t.Forecast)}",
                Weight(t) >= best ? "AmberBrush" : "SandBrush");
        }
    }

    /// <summary>What a shot is expected to cost the enemy, in points; used to sort targets.</summary>
    public static double Weight(TargetOption t) =>
        t.Target.Points * (t.Forecast.DestroyChance + t.Forecast.Casualties / Math.Max(1, t.Target.Strength));

    private void DrawEffect(DrawingContext dc)
    {
        if (LastEvent is not { Kind: EventKind.Fire or EventKind.Assault, Actor: { } a, Target: { } b }) return;
        dc.DrawLine(P(Alpha(Side(a.Side), Moving ? 0.4 : 0.9), Moving ? 1.5 : 2.5, DashStyles.Dash), At(a.Position), At(b.Position));
        dc.DrawEllipse(null, P(B("AmberBrush"), 2), At(b.Position), (b.Radius + 0.6) * _scale, (b.Radius + 0.6) * _scale);
    }

    private void DrawPreview(DrawingContext dc)
    {
        if (_mouse is not { } m || PreviewAt?.Invoke(_pressed ?? m, _pressed is { } from ? Dragged(from, m) : null) is not { } p) return;
        var key = p.Valid ? "AmberBrush" : "FaintBrush";
        for (var i = 1; i < p.Path?.Count; i++) dc.DrawLine(P(B(key), 2, DashStyles.Dash), At(p.Path[i - 1]), At(p.Path[i]));
        if (p.Ghost && Prompt?.Unit is { } u)
        {
            DrawUnit(dc, u, p.At, p.Facing, true, p.Valid ? 0.6 : 0.25);
            if (p.Valid && (u.IsVehicle || u.HasFixedWeapon)) dc.DrawLine(P(B("AmberBrush"), 1.5), At(p.At), At(p.At + Vec2.FromAngle(p.Facing, 5)));
        }
        if (p.Label.Length > 0) DrawTag(dc, At(p.At) + new Vector(0, -34), p.Label, key);
    }

    /// <summary>A small label that stays inside the table.</summary>
    protected void DrawTag(DrawingContext dc, Point centre, string text, string key)
    {
        var t = Text(text, 11, B("VoidBrush"));
        var x = KeepIn(centre.X - t.Width / 2, t.Width);
        var y = Math.Max(centre.Y - t.Height / 2, _origin.Y + 3);
        dc.DrawRoundedRectangle(B(key), null, new Rect(x - 6, y - 2, t.Width + 12, t.Height + 4), 8, 8);
        dc.DrawText(t, new(x, y));
    }

    private FormattedText Text(string s, double size, Brush b) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
