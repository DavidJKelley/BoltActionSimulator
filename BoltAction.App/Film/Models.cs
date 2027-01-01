using System.Numerics;
using BoltAction.Core;

namespace BoltAction.App.Film;

/// <summary>Puts models together from boxes, tubes and balls. Models face along X, with Y up. One unit is an inch on the table.</summary>
public sealed class Modeller
{
    private readonly List<Vertex> _vertices = [];
    private readonly List<int> _indices = [];
    private int _firstVertex, _firstIndex;
    private Matrix4x4 _place = Matrix4x4.Identity;

    /// <summary>The corners of all models together.</summary>
    public Vertex[] Vertices => [.. _vertices];
    /// <summary>Three corners for each triangle.</summary>
    public int[] Indices => [.. _indices];

    /// <summary>What the build adds becomes one model.</summary>
    public Mesh Make(Action build)
    {
        (_firstVertex, _firstIndex, _place) = (_vertices.Count, _indices.Count, Matrix4x4.Identity);
        build();
        return new(_firstIndex, _indices.Count - _firstIndex, _firstVertex);
    }

    /// <summary>Builds something at another place, turned or scaled.</summary>
    public void With(Matrix4x4 place, Action build)
    {
        var old = _place;
        _place = place * old;
        build();
        _place = old;
    }

    /// <summary>A fixed colour, or with paint one that is multiplied with the colour of the instance.</summary>
    public static uint Rgb(double r, double g, double b, bool paint = false) => (uint)(Math.Clamp(r, 0, 1) * 255) | (uint)(Math.Clamp(g, 0, 1) * 255) << 8 | (uint)(Math.Clamp(b, 0, 1) * 255) << 16 | (paint ? 0xFF000000 : 0);
    /// <summary>A shade that takes the colour of the instance.</summary>
    public static uint Paint(double light) => Rgb(light, light, light, true);
    /// <summary>A colour from a code such as #A5A39C, darker or lighter.</summary>
    public static uint Hex(string c, double by = 1) => Rgb(Convert.ToInt32(c[1..3], 16) / 255.0 * by, Convert.ToInt32(c[3..5], 16) / 255.0 * by, Convert.ToInt32(c[5..7], 16) / 255.0 * by);

    /// <summary>Adds a corner.</summary>
    public int Add(Vector3 at, Vector3 normal, uint colour)
    {
        _vertices.Add(new() { At = Vector3.Transform(at, _place), Normal = Vector3.Normalize(Vector3.TransformNormal(normal, _place)), Colour = colour });
        return _vertices.Count - 1 - _firstVertex;
    }
    /// <summary>Adds a triangle.</summary>
    public void Triangle(int a, int b, int c) { _indices.Add(a); _indices.Add(b); _indices.Add(c); }

    /// <summary>A flat face with its light side away from a point inside the body.</summary>
    public void Face(Vector3 inside, uint colour, params Vector3[] p)
    {
        var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
        if (n.LengthSquared() < 1e-12f) return;
        if (Vector3.Dot(n, p[0] - inside) < 0) n = -n;
        var first = p.Select(v => Add(v, n, colour)).ToArray();
        for (var i = 2; i < p.Length; i++) Triangle(first[0], first[i - 1], first[i]);
    }

    /// <summary>A box with straight sides.</summary>
    public void Box(Vector3 middle, Vector3 size, uint colour) => Block(middle, size, size, colour);

    /// <summary>A box whose top is smaller or larger than its bottom.</summary>
    public void Block(Vector3 middle, Vector3 bottom, Vector3 top, uint colour, float shift = 0)
    {
        float h = bottom.Y / 2;
        Vector3 P(int x, int y, int z) { var s = y < 0 ? bottom : top; return middle + new Vector3(x * s.X / 2 + (y > 0 ? shift : 0), y * h, z * s.Z / 2); }
        foreach (var s in new[] { -1, 1 })
        {
            Face(middle, colour, P(s, -1, -1), P(s, 1, -1), P(s, 1, 1), P(s, -1, 1));
            Face(middle, colour, P(-1, s, -1), P(1, s, -1), P(1, s, 1), P(-1, s, 1));
            Face(middle, colour, P(-1, -1, s), P(1, -1, s), P(1, 1, s), P(-1, 1, s));
        }
    }

    /// <summary>A side view (X and Y) drawn out to both sides.</summary>
    public void Slab(float width, uint colour, uint side, float z, params (double X, double Y)[] outline)
    {
        var inside = new Vector3((float)outline.Average(p => p.X), (float)outline.Average(p => p.Y), z);
        Vector3 At((double X, double Y) p, int s) => new((float)p.X, (float)p.Y, z + s * width / 2);
        foreach (var s in new[] { -1, 1 }) Face(inside, side, [.. outline.Select(p => At(p, s))]);
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            Face(inside, colour, At(a, -1), At(b, -1), At(b, 1), At(a, 1));
        }
    }

    /// <summary>A round tube between two points.</summary>
    public void Tube(Vector3 a, Vector3 b, float ra, float rb, uint colour, int sides = 6)
    {
        var along = Vector3.Normalize(b - a);
        var u = Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var v = Vector3.Cross(along, u);
        int fa = Add(a, -along, colour), fb = Add(b, along, colour);
        int[] first = [], start = [];
        for (var i = 0; i <= sides; i++)
        {
            var angle = i * MathF.Tau / sides;
            var n = u * MathF.Cos(angle) + v * MathF.Sin(angle);
            int[] now = [Add(a + n * ra, n, colour), Add(b + n * rb, n, colour), Add(a + n * ra, -along, colour), Add(b + n * rb, along, colour)];
            if (i > 0)
            {
                Triangle(first[0], first[1], now[1]); Triangle(first[0], now[1], now[0]);
                Triangle(fa, first[2], now[2]); Triangle(fb, first[3], now[3]);
            }
            else start = now;
            first = now;
        }
    }

    /// <summary>A ball, squashed or cut off as needed.</summary>
    public void Ball(Vector3 at, Vector3 r, uint colour, int around = 7, int up = 4, float from = -1, Func<Vector3, uint>? paint = null)
    {
        int[]? below = null;
        for (var j = 0; j <= up; j++)
        {
            var angle = MathF.Asin(from) + (MathF.PI / 2 - MathF.Asin(from)) * j / up;
            var ring = new int[around + 1];
            for (var i = 0; i <= around; i++)
            {
                var turn = i * MathF.Tau / around;
                var n = new Vector3(MathF.Cos(angle) * MathF.Cos(turn), MathF.Sin(angle), MathF.Cos(angle) * MathF.Sin(turn));
                ring[i] = Add(at + n * r, n / r, paint?.Invoke(n) ?? colour);
            }
            if (below is not null) for (var i = 0; i < around; i++) { Triangle(below[i], ring[i], ring[i + 1]); Triangle(below[i], ring[i + 1], below[i + 1]); }
            below = ring;
        }
    }

    /// <summary>A wheel with its axle across the vehicle.</summary>
    public void Wheel(float x, float y, float z, float r, float width, uint tyre, uint hub)
    {
        Tube(new(x, y, z - width / 2), new(x, y, z + width / 2), r, r, tyre, 12);
        Tube(new(x, y, z - width / 2 - 0.02f), new(x, y, z + width / 2 + 0.02f), r * 0.55f, r * 0.55f, hub, 10);
    }
}

/// <summary>What a man is doing.</summary>
public enum Pose { Stand, Aim, Kneel, StepA, StepB, Prone }
/// <summary>What he wears on his head.</summary>
public enum Hat { Helmet, Dish, Cap, Medic }
/// <summary>What he carries.</summary>
public enum Arms { None, Rifle, Smg, MachineGun, Launcher, Pistol, Tripod, Mortar, Flamer }

/// <summary>A vehicle or gun: the part that stands and the part that turns.</summary>
/// <param name="Muzzle">Where shells leave the main gun, from the pivot when it sits in the turret.</param>
public sealed record Machine(Mesh Body, Mesh? Turret, Vector3 Pivot, Vector3 Muzzle, float Height);

/// <summary>The models of the film. Each is made once, when it is first needed.</summary>
public sealed class ModelBox
{
    private readonly Dictionary<object, object> _made = [];
    /// <summary>Builds the models.</summary>
    public Modeller M { get; } = new();

    private T Once<T>(object key, Func<T> make) where T : class { if (!_made.TryGetValue(key, out var m)) _made[key] = m = make(); return (T)m; }

    private static readonly uint Skin = Modeller.Hex("#C99A78"), Boot = Modeller.Hex("#2B221B"), Wood = Modeller.Hex("#6B4527"), Steel = Modeller.Hex("#34373B"), Rubber = Modeller.Hex("#1E1D1C"),
        Track = Modeller.Hex("#3A342E"), Glass = Modeller.Hex("#1A2228"), Canvas = Modeller.Hex("#7D7452"), White = Modeller.Hex("#E9E6DF"), Red = Modeller.Hex("#B3262A");
    private static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);

    /// <summary>The round base, in the colour of the side.</summary>
    public Mesh Base => Once("base", () => M.Make(() => { M.Tube(V(0, 0, 0), V(0, 0.07, 0), 0.47f, 0.44f, Modeller.Paint(1), 14); M.Tube(V(0, 0.07, 0), V(0, 0.085, 0), 0.38f, 0.38f, Modeller.Hex("#5B5138"), 12); }));
    /// <summary>The ring under a unit that acts.</summary>
    public Mesh Ring => Once("ring", () => M.Make(() =>
    {
        for (var i = 0; i < 48; i++)
        {
            Vector3 P(int k, float r) => new(MathF.Cos(k * MathF.Tau / 48) * r, 0, MathF.Sin(k * MathF.Tau / 48) * r);
            M.Face(-Vector3.UnitY, Modeller.Paint(1), P(i, 0.93f), P(i + 1, 0.93f), P(i + 1, 1), P(i, 1));
        }
    }));
    /// <summary>A stick of one inch along X: a tracer, or a piece of something that flies.</summary>
    public Mesh Stick => Once("stick", () => M.Make(() => M.Box(V(0.5, 0, 0), V(1, 1, 1), Modeller.Paint(1))));
    /// <summary>A supply crate, for objectives.</summary>
    public Mesh Crate => Once("crate", () => M.Make(() =>
    {
        M.Box(V(0, 0.35, 0), V(1, 0.7, 0.7), Modeller.Hex("#7A6440")); M.Box(V(0, 0.72, 0), V(1.06, 0.06, 0.76), Modeller.Hex("#5B4A2F"));
        M.Tube(V(0, 0.7, 0), V(0, 3, 0), 0.04f, 0.03f, Steel); M.Slab(0.03f, Modeller.Paint(1), Modeller.Paint(1), 0, (0.03, 2.2), (1.1, 2.3), (1.1, 2.95), (0.03, 3));
    }));

    /// <summary>A soldier.</summary>
    public Mesh Man(Pose pose, Hat hat, Arms arms) => Once((pose, hat, arms), () => M.Make(() =>
    {
        void Body()
        {
            uint coat = Modeller.Paint(1), trousers = Modeller.Paint(0.82), gear = Modeller.Paint(0.6);
            var kneel = pose == Pose.Kneel;
            float down = kneel ? -0.27f : 0, lean = pose is Pose.StepA or Pose.StepB ? 0.12f : pose is Pose.Aim or Pose.Kneel ? 0.05f : 0;
            float a = pose switch { Pose.StepA => 0.27f, Pose.StepB => -0.27f, Pose.Aim => 0.16f, _ => 0.03f };
            Vector3 hip = V(0, 0.56 + down, 0), neck = V(lean, 0.95 + down, 0);
            if (kneel)
            {
                M.Tube(hip + V(0, 0, -0.08), V(0.26, 0.32, -0.1), 0.085f, 0.07f, trousers); M.Tube(V(0.26, 0.32, -0.1), V(0.24, 0.05, -0.1), 0.065f, 0.06f, Boot);
                M.Tube(hip + V(0, 0, 0.08), V(0.02, 0.06, 0.1), 0.085f, 0.07f, trousers); M.Tube(V(0.02, 0.06, 0.1), V(-0.28, 0.06, 0.1), 0.065f, 0.06f, Boot);
            }
            else foreach (var (side, x) in new[] { (-0.09f, a), (0.09f, -a) })
            {
                var knee = V(x * 0.7 + 0.05, 0.3, side);
                M.Tube(hip + V(0, 0, side), knee, 0.09f, 0.07f, trousers);
                M.Tube(knee, V(x, 0.05, side), 0.068f, 0.06f, Boot);
                M.Box(V(x + 0.05, 0.035, side), V(0.2, 0.07, 0.1), Boot);
            }
            M.Tube(hip - V(0, 0.06, 0), neck, 0.13f, 0.155f, coat, 8);
            M.Tube(hip, hip + V(0, 0.05, 0), 0.142f, 0.142f, gear, 8);
            M.Box(neck + V(-0.17, -0.16, 0), V(0.12, 0.24, 0.22), arms == Arms.Flamer ? Steel : gear);
            var head = neck + V(0.02, 0.14, 0);
            M.Ball(head, V(0.085, 0.1, 0.08), Skin, 7, 4);
            switch (hat)
            {
                case Hat.Dish: M.Tube(head + V(0, 0.03, 0), head + V(0, 0.055, 0), 0.165f, 0.13f, gear, 10); M.Ball(head + V(0, 0.04, 0), V(0.11, 0.085, 0.11), gear, 8, 3, 0); break;
                case Hat.Cap: M.Tube(head + V(0, 0.04, 0), head + V(0, 0.1, 0), 0.09f, 0.125f, coat, 9); M.Tube(head + V(0, 0.1, 0), head + V(0, 0.115, 0), 0.125f, 0.11f, coat, 9); M.Box(head + V(0.1, 0.04, 0), V(0.08, 0.015, 0.13), Boot); break;
                default:
                    var shell = hat == Hat.Medic ? White : gear;
                    M.Ball(head + V(0, 0.015, 0), V(0.125, 0.12, 0.118), shell, 9, 3, 0); M.Tube(head + V(0, 0.0, 0), head + V(0, 0.025, 0), 0.138f, 0.124f, shell, 9);
                    if (hat == Hat.Medic) { M.Box(head + V(0.1, 0.08, 0), V(0.05, 0.03, 0.1), Red); M.Box(head + V(0.1, 0.08, 0), V(0.05, 0.1, 0.03), Red); }
                    break;
            }
            // Arms and what they hold
            Vector3 left = neck + V(0, -0.05, -0.17), right = neck + V(0, -0.05, 0.17);
            var aim = pose is Pose.Aim or Pose.Kneel;
            var crew = arms is Arms.None or Arms.Tripod or Arms.Mortar or Arms.Pistol;
            var level = aim ? -0.02 : -0.3;
            Vector3 grip = neck + V(0.17, level, 0.08), fore = neck + V(0.42, level + (aim ? 0.01 : 0.07), 0.0);
            if (crew) { fore = neck + V(0.16, -0.38, -0.2); grip = arms == Arms.Pistol ? neck + V(0.4, -0.03, 0.14) : neck + V(0.18, -0.36, 0.2); }
            foreach (var (shoulder, hand, out1) in new[] { (left, fore, -0.05f), (right, grip, 0.05f) })
            {
                var elbow = (shoulder + hand) / 2 + V(0, -0.07, out1);
                M.Tube(shoulder, elbow, 0.062f, 0.052f, coat); M.Tube(elbow, hand, 0.052f, 0.043f, coat); M.Ball(hand, V(0.045, 0.045, 0.045), Skin, 5, 3);
            }
            var way = crew ? Vector3.UnitX : Vector3.Normalize(fore - grip);
            if (!crew) way = Vector3.Normalize(new(way.X, way.Y, way.Z * 0.35f));
            Vector3 On(double d, double up = 0) => grip + way * (float)d + V(0, up, 0);
            switch (arms)
            {
                case Arms.Rifle: M.Tube(On(-0.16, -0.03), On(0.3), 0.034f, 0.026f, Wood, 5); M.Tube(On(0.05, 0.01), On(0.62, 0.01), 0.018f, 0.014f, Steel, 5); break;
                case Arms.Smg: M.Tube(On(-0.12), On(0.12), 0.03f, 0.026f, Wood, 5); M.Tube(On(0.05), On(0.42), 0.026f, 0.018f, Steel, 5); M.Box(On(0.16, -0.1), V(0.04, 0.17, 0.03), Steel); break;
                case Arms.MachineGun: M.Tube(On(-0.18), On(0.1), 0.04f, 0.036f, Wood, 5); M.Tube(On(0.05), On(0.72), 0.036f, 0.022f, Steel, 6); M.Box(On(0.16, 0.06), V(0.08, 0.1, 0.05), Steel); M.Tube(On(0.6), On(0.56, -0.2) + V(0, 0, 0.08), 0.012f, 0.012f, Steel, 4); M.Tube(On(0.6), On(0.56, -0.2) - V(0, 0, 0.08), 0.012f, 0.012f, Steel, 4); break;
                case Arms.Launcher: M.Tube(On(-0.5, 0.06), On(0.7, 0.06), 0.052f, 0.052f, Modeller.Hex("#4B4F33"), 8); M.Tube(On(0.7, 0.06), On(0.86, 0.06), 0.09f, 0.02f, Steel, 7); break;
                case Arms.Flamer: M.Tube(On(-0.05), On(0.6), 0.028f, 0.03f, Steel, 6); break;
                case Arms.Pistol: M.Box(grip + V(0.1, 0.03, 0), V(0.16, 0.035, 0.03), Steel); break;
            }
        }
        if (pose == Pose.Prone) M.With(Matrix4x4.CreateRotationZ(-MathF.PI / 2 + 0.1f) * Matrix4x4.CreateTranslation(-0.5f, 0.19f, 0), Body); else Body();
    }));

    /// <summary>The weapon that stands on the ground in front of its crew.</summary>
    public Mesh Stand(Arms arms) => Once(("stand", arms), () => M.Make(() =>
    {
        if (arms == Arms.Mortar)
        {
            M.Tube(V(0, 0.04, 0), V(0.42, 0.85, 0), 0.075f, 0.065f, Steel, 9); M.Box(V(-0.03, 0.03, 0), V(0.36, 0.06, 0.36), Steel);
            foreach (var s in new[] { -1, 1 }) M.Tube(V(0.33, 0.66, 0), V(0.62, 0, 0.2 * s), 0.02f, 0.02f, Steel, 4);
            return;
        }
        M.Tube(V(-0.12, 0.45, 0), V(0.22, 0.45, 0), 0.055f, 0.055f, Steel, 7); M.Tube(V(0.2, 0.45, 0), V(0.85, 0.45, 0), 0.042f, 0.03f, Steel, 7); M.Box(V(0.02, 0.42, 0.14), V(0.16, 0.16, 0.14), Modeller.Hex("#4C5135"));
        foreach (var (x, z) in new[] { (0.4, 0.0), (-0.3, 0.27), (-0.3, -0.27) }) M.Tube(V(0.03, 0.42, 0), V(x, 0, z), 0.024f, 0.02f, Steel, 5);
    }));

    /// <summary>A horse, standing or in its stride.</summary>
    public Mesh Horse(bool step) => Once(("horse", step), () => M.Make(() =>
    {
        uint coat = Modeller.Hex("#5E3F28"), dark = Modeller.Hex("#2E2018");
        M.Ball(V(0, 0.72, 0), V(0.42, 0.2, 0.17), coat, 8, 5); M.Tube(V(0.3, 0.78, 0), V(0.56, 1.12, 0), 0.13f, 0.08f, coat); M.Tube(V(0.52, 1.13, 0), V(0.78, 0.98, 0), 0.08f, 0.05f, coat);
        M.Tube(V(-0.4, 0.8, 0), V(-0.56, 0.4, 0), 0.05f, 0.02f, dark);
        foreach (var (x, z, s) in new[] { (0.26, 0.09, 1), (0.26, -0.09, -1), (-0.28, 0.09, -1), (-0.28, -0.09, 1) }) M.Tube(V(x, 0.62, z), V(x + (step ? 0.18 : -0.06) * s, 0, z), 0.065f, 0.035f, coat, 5);
    }));
    /// <summary>A bicycle or motorcycle.</summary>
    public Mesh Bike(bool motor) => Once(("bike", motor), () => M.Make(() =>
    {
        foreach (var x in new[] { -0.42f, 0.42f }) M.Wheel(x, 0.22f, 0, 0.22f, motor ? 0.1f : 0.04f, Rubber, Steel);
        M.Tube(V(-0.42, 0.22, 0), V(0.3, 0.5, 0), 0.03f, 0.03f, Steel, 5); M.Tube(V(0.42, 0.22, 0), V(0.28, 0.62, 0), 0.025f, 0.025f, Steel, 5); M.Tube(V(0.28, 0.62, -0.18), V(0.28, 0.62, 0.18), 0.02f, 0.02f, Steel, 5);
        M.Box(V(-0.12, 0.48, 0), V(0.3, 0.07, 0.14), Boot);
        if (motor) { M.Box(V(0, 0.27, 0), V(0.3, 0.24, 0.17), Modeller.Paint(0.9)); M.Ball(V(0.12, 0.48, 0), V(0.18, 0.09, 0.1), Modeller.Paint(1), 7, 4); }
    }));

    /// <summary>An aircraft.</summary>
    public Mesh Plane => Once("plane", () => M.Make(() =>
    {
        uint c = Modeller.Paint(1), d = Modeller.Paint(0.75);
        M.Tube(V(-3, 0.1, 0), V(1.6, 0, 0), 0.14f, 0.42f, c, 10); M.Tube(V(1.6, 0, 0), V(2.1, 0, 0), 0.42f, 0.2f, d, 10); M.Ball(V(0.1, 0.36, 0), V(0.7, 0.28, 0.24), Glass, 8, 4);
        M.Block(V(0.5, -0.08, 0), V(1.35, 0.1, 7.6), V(1.2, 0.1, 7.5), c); M.Block(V(-2.7, 0.15, 0), V(0.7, 0.07, 2.6), V(0.6, 0.07, 2.5), c); M.Slab(0.07f, c, c, 0, (-3.1, 0.1), (-2.3, 0.1), (-2.7, 1), (-3.1, 1));
        M.Tube(V(2.1, 0, 0), V(2.13, 0, 0), 1.05f, 1.05f, Modeller.Rgb(0.2, 0.2, 0.2), 16);
    }));

    // ======================================================================== Vehicles and guns

    private static (float Length, float Radius) Barrel(Weapon w) => w.MachineGun ? (0.55f, 0.035f)
        : w.Flamethrower ? (0.5f, 0.06f) : w.Howitzer ? (0.9f + 0.12f * w.He, 0.075f + 0.02f * w.He) : (0.8f + 0.24f * Math.Clamp(w.Pen, 1, 8), 0.042f + 0.009f * Math.Clamp(w.Pen, 1, 8));

    private void Gun(Vector3 at, Weapon w, float up = 0)
    {
        var (length, r) = Barrel(w);
        var way = V(Math.Cos(up), Math.Sin(up), 0);
        M.Tube(at, at + way * length, r * 1.15f, r, w.MachineGun ? Steel : Modeller.Paint(0.85), 8);
        if (!w.MachineGun) M.Tube(at + way * (length - 0.02f), at + way * (length + 0.16f), r * 1.45f, r * 1.45f, Modeller.Paint(0.6), 8);
    }

    /// <summary>A vehicle or gun made to a unit's measures, with its moving parts apart.</summary>
    public Machine Machine(Unit u) => Once(("machine", u.Kind, u.Drive, Math.Round(u.HullLength, 1), Math.Round(u.HullWidth, 1), u.Open, string.Join(",", u.Guns.Select(g => g.Weapon.Id + g.Mount))), () => u.IsVehicle ? Vehicle(u) : Piece(u));

    private Machine Vehicle(Unit u)
    {
        float l = (float)u.HullLength, w = (float)u.HullWidth, h = Math.Clamp(w * 0.42f, 0.7f, 1.3f);
        uint paint = Modeller.Paint(1), shade = Modeller.Paint(0.85), dark = Modeller.Paint(0.65);
        var guns = u.Guns;
        var main = guns.FirstOrDefault(g => g.InTurret) ?? guns.FirstOrDefault(g => !g.Weapon.MachineGun) ?? guns.FirstOrDefault();
        var turret = guns.Any(g => g.InTurret) && u.Kind != UnitKind.RocketLauncher;
        float deck = 0, front = l / 2;
        Vector3 muzzle = V(front, h, 0);

        void Tracks(float from, float to, float r, float band)
        {
            foreach (var s in new[] { -1, 1 })
            {
                var z = s * (w / 2 - band / 2);
                M.Slab(band, Track, Track, z, (from + r * 0.5, 0.02), (to - r * 0.7, 0.02), (to, r * 0.9), (to - r * 0.25, r * 1.75), (from + r * 0.2, r * 1.75), (from, r * 0.9));
                var n = Math.Max(3, (int)((to - from) / (r * 1.25f)));
                for (var i = 0; i < n; i++) M.Tube(V(from + r * 0.75 + (to - from - r * 1.5) * i / (n - 1), r * 0.62, z + s * (band / 2 - 0.02)), V(from + r * 0.75 + (to - from - r * 1.5) * i / (n - 1), r * 0.62, z + s * (band / 2 + 0.05)), r * 0.52f, r * 0.48f, dark, 9);
            }
        }
        void Wheels(float r, params float[] xs) { foreach (var x in xs) foreach (var s in new[] { -1, 1 }) M.Wheel(x, r, s * (w / 2 - 0.16f), r, 0.26f, Rubber, shade); }
        void Badge(float x, float y, float z) { M.Tube(V(x, y, z), V(x, y, z + (z > 0 ? 0.02 : -0.02)), 0.2f, 0.2f, White, 10); }

        var body = M.Make(() =>
        {
            switch (u.Kind)
            {
                case UnitKind.Tank or UnitKind.AssaultGun when u.Drive == Drive.Tracked:
                {
                    float r = h * 0.52f, band = w * 0.2f;
                    Tracks(-l / 2, l / 2, r, band);
                    deck = h * 1.25f;
                    M.Slab(w - band * 2 + 0.02f, shade, dark, 0, (-l / 2 + 0.1, h * 0.35), (l / 2 - 0.35, h * 0.25), (l / 2 - 0.05, h * 0.62), (l / 2 - 0.75, deck), (-l / 2 + 0.15, deck));
                    M.Slab(w - 0.06f, paint, shade, 0, (-l / 2 + 0.05, h * 0.92), (l / 2 - 0.35, h * 0.92), (l / 2 - 0.75, deck), (-l / 2 + 0.1, deck));
                    M.Box(V(-l * 0.36, deck + 0.03, 0), V(l * 0.2, 0.06, w * 0.5), dark);
                    foreach (var s in new[] { -1, 1 }) { M.Tube(V(-l / 2 - 0.05, h, s * w * 0.18), V(-l / 2 + 0.25, h, s * w * 0.18), 0.07f, 0.07f, Steel); M.Box(V(-0.1, deck + 0.05, s * (w / 2 - 0.2)), V(l * 0.3, 0.1, 0.16), Wood); }
                    if (!turret)
                    {
                        var top = h * 0.62f;
                        if (u.Open)
                        {
                            foreach (var s in new[] { -1, 1 }) M.Box(V(-0.15 * l, deck + top / 2, s * (w * 0.42)), V(l * 0.5, top, 0.07), paint);
                            M.Box(V(0.1 * l, deck + top / 2, 0), V(0.08, top, w * 0.84), paint);
                        }
                        else { M.Block(V(-0.02 * l, deck + top / 2, 0), V(l * 0.52, top, w * 0.9), V(l * 0.4, top, w * 0.7), paint, -0.06f); M.Tube(V(-0.1 * l, deck + top, w * 0.18), V(-0.1 * l, deck + top + 0.14, w * 0.18), 0.22f, 0.2f, shade, 10); }
                        if (main is not null) { var at = V(l * 0.2, deck + top * 0.45, 0); M.Ball(at, V(0.26, 0.24, 0.3), shade, 8, 5); Gun(at, main.Weapon); muzzle = at + V(Barrel(main.Weapon).Length + 0.2, 0, 0); }
                    }
                    else if (guns.Any(g => !g.InTurret && g.Weapon.MachineGun)) { M.Ball(V(l / 2 - 0.55, h * 1.02, w * 0.22), V(0.12, 0.12, 0.12), shade, 6, 4); M.Tube(V(l / 2 - 0.5, h * 1.02, w * 0.22), V(l / 2 - 0.15, h * 1.02, w * 0.22), 0.025f, 0.025f, Steel, 5); }
                    Badge(-l * 0.1f, h * 1.08f, w / 2 - 0.02f); Badge(-l * 0.1f, h * 1.08f, -w / 2 + 0.02f);
                    break;
                }
                case UnitKind.ArmouredTransport or UnitKind.AssaultGun or UnitKind.Tank:
                {
                    var tracked = u.Drive == Drive.Tracked;
                    float r = h * 0.4f, band = w * 0.18f;
                    if (tracked) Tracks(-l / 2, l / 2, r, band); else if (u.Drive == Drive.HalfTracked) { Tracks(-l / 2, l * 0.12f, r, band); Wheels(r * 0.95f, l * 0.34f); } else Wheels(h * 0.42f, -l * 0.32f, l * 0.32f);
                    float low = h * 0.6f, high = h * 1.35f;
                    deck = low + 0.1f;
                    M.Slab(w * 0.84f, shade, dark, 0, (-l / 2 + 0.05, low * 0.6), (l / 2 - 0.1, low * 0.6), (l / 2, low), (-l / 2, low));
                    if (!tracked) M.Slab(w * 0.62f, paint, shade, 0, (l * 0.12, low), (l / 2, low), (l / 2 - 0.05, h * 0.95), (l * 0.12, h * 1.1));
                    var end = tracked ? l * 0.42f : l * 0.16f;
                    foreach (var s in new[] { -1, 1 }) M.Slab(0.06f, paint, paint, s * w * 0.42f, (-l / 2, low), (end, low), (end - 0.15, high), (-l / 2 + 0.05, high));
                    M.Face(V(0, low, 0), paint, V(end, low, -w * 0.42), V(end - 0.15, high, -w * 0.42), V(end - 0.15, high, w * 0.42), V(end, low, w * 0.42));
                    M.Box(V(-l / 2 + 0.03, (low + high) / 2, 0), V(0.06, high - low, w * 0.84), paint);
                    M.Box(V((end - l / 2) / 2, low + 0.02, 0), V(end + l / 2 - 0.1, 0.04, w * 0.8), Boot);
                    foreach (var s in new[] { -1, 1 }) M.Box(V((end - l / 2) / 2, low + 0.17, s * w * 0.32), V((end + l / 2) * 0.8, 0.08, 0.22), Wood);
                    if (main is not null) { var at = V(end - 0.35, high + 0.12, 0); M.Tube(at - V(0, 0.3, 0), at, 0.03f, 0.03f, Steel, 5); Gun(at, main.Weapon); if (!main.Weapon.MachineGun) M.Box(at + V(0.15, 0, 0), V(0.05, 0.5, 0.8), paint); muzzle = at + V(Barrel(main.Weapon).Length, 0, 0); }
                    Badge(-l * 0.15f, h * 0.98f, w * 0.45f); Badge(-l * 0.15f, h * 0.98f, -w * 0.45f);
                    break;
                }
                case UnitKind.ArmouredCar:
                {
                    var r = h * 0.44f;
                    if (l > 4.6f) Wheels(r, -l * 0.36f, -l * 0.13f, l * 0.13f, l * 0.36f); else Wheels(r, -l * 0.31f, l * 0.31f);
                    deck = h * 1.3f;
                    M.Slab(w * 0.72f, paint, shade, 0, (-l / 2, h * 0.75), (-l * 0.42, h * 0.4), (l * 0.42, h * 0.4), (l / 2, h * 0.78), (l * 0.22, deck), (-l * 0.3, deck));
                    foreach (var s in new[] { -1, 1 }) foreach (var x in new[] { -l * 0.31, l * 0.31 }) M.Box(V(x, h * 0.93, s * (w / 2 - 0.16)), V(l * 0.24, 0.05, 0.32), shade);
                    if (!turret && main is not null) { var at = V(l * 0.1, deck + 0.15, 0); Gun(at, main.Weapon); muzzle = at + V(Barrel(main.Weapon).Length, 0, 0); }
                    break;
                }
                default:
                {
                    var car = u.Kind == UnitKind.Car;
                    var r = car ? h * 0.36f : h * 0.42f;
                    if (u.Drive == Drive.Wheeled) { if (l > 5) Wheels(r, -l * 0.36f, -l * 0.17f, l * 0.33f); else Wheels(r, -l * 0.31f, l * 0.31f); }
                    else { Tracks(-l / 2, u.Drive == Drive.HalfTracked ? l * 0.1f : l * 0.45f, r, w * 0.18f); if (u.Drive == Drive.HalfTracked) Wheels(r, l * 0.33f); }
                    var bed = r * 1.5f;
                    M.Box(V(0, bed - 0.06, 0), V(l * 0.96, 0.12, w * 0.7), dark);
                    float nose = car ? 0.1f : 0.16f, cab = car ? 0f : l * 0.02f, high = car ? h * 0.62f : h * 0.82f;
                    M.Block(V(l * (nose + 0.5) / 2, bed + h * 0.24, 0), V(l * (0.5 - nose), h * 0.48, w * 0.5), V(l * (0.5 - nose) - 0.08, h * 0.48, w * 0.42), paint);
                    M.Box(V(l * 0.485, bed + h * 0.2, 0), V(0.03, h * 0.34, w * 0.34), Steel);
                    foreach (var s in new[] { -1, 1 }) { M.Box(V(l * 0.33, r * 2.05, s * (w / 2 - 0.16)), V(r * 2.3, 0.05, 0.3), paint); M.Ball(V(l * 0.49, bed + h * 0.3, s * w * 0.27), V(0.07, 0.09, 0.09), White, 6, 4); }
                    if (car)
                    {
                        M.Box(V(-l * 0.18, bed + h * 0.17, 0), V(l * 0.6, h * 0.34, w * 0.72), paint); M.Box(V(-l * 0.18, bed + h * 0.35, 0), V(l * 0.5, 0.03, w * 0.6), Boot);
                        foreach (var x in new[] { -0.02, -0.28 }) M.Box(V(l * x, bed + h * 0.5, 0), V(0.1, h * 0.35, w * 0.56), Canvas);
                        M.Box(V(l * 0.11, bed + h * 0.62, 0), V(0.03, h * 0.42, w * 0.62), Glass);
                    }
                    else
                    {
                        M.Block(V(l * 0.07, bed + high / 2, 0), V(l * 0.2, high, w * 0.72), V(l * 0.16, high, w * 0.66), paint, -0.04f); M.Box(V(l * 0.158, bed + high * 0.72, 0), V(0.03, high * 0.32, w * 0.52), Glass);
                        foreach (var s in new[] { -1, 1 }) M.Box(V(l * 0.07, bed + high * 0.72, s * w * 0.35), V(l * 0.11, high * 0.3, 0.03), Glass);
                        float rear = -l * 0.5f, load = l * 0.46f;
                        var cargo = V(rear + load / 2, bed, 0);
                        M.Box(cargo + V(0, 0.05, 0), V(load, 0.1, w * 0.86), dark);
                        if (u.Kind == UnitKind.RocketLauncher)
                            for (var i = 0; i < 6; i++) M.With(Matrix4x4.CreateRotationZ(0.42f) * Matrix4x4.CreateTranslation(cargo + V(0, h * 0.75, -w * 0.32 + i * w * 0.128)), () => { M.Tube(V(-l * 0.24, 0, 0), V(l * 0.27, 0, 0), 0.035f, 0.035f, Steel, 5); M.Tube(V(-0.2, 0.1, 0), V(l * 0.22, 0.1, 0), 0.07f, 0.02f, paint, 6); });
                        else if (main is not null && !main.Weapon.MachineGun)
                        {
                            foreach (var s in new[] { -1, 1 }) M.Box(cargo + V(0, 0.22, s * w * 0.42), V(load, 0.34, 0.05), paint);
                            var at = cargo + V(0.1, h * 0.7, 0); M.Tube(cargo, at, 0.16f, 0.1f, shade); Gun(at, main.Weapon, u.Kind == UnitKind.AntiAircraftGun ? 0.5f : 0.05f); M.Box(at + V(0.2, 0, 0), V(0.05, 0.55, 0.8), paint); muzzle = at + V(Barrel(main.Weapon).Length, 0.2, 0);
                        }
                        else
                        {
                            foreach (var s in new[] { -1, 1 }) M.Box(cargo + V(0, 0.2, s * w * 0.42), V(load, 0.3, 0.05), Wood);
                            var cover = u.Kind == UnitKind.Ambulance ? paint : Canvas;
                            M.With(Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(cargo), () => M.Slab(load * 0.98f, cover, cover, 0, (-w * 0.42, 0.3), (w * 0.42, 0.3), (w * 0.42, h * 0.8), (w * 0.28, h * 1.05), (-w * 0.28, h * 1.05), (-w * 0.42, h * 0.8)));
                            if (u.Kind == UnitKind.Ambulance) foreach (var s in new[] { -1, 1 }) { M.Box(cargo + V(0, h * 0.58, s * w * 0.425), V(0.75, 0.75, 0.03), White); M.Box(cargo + V(0, h * 0.58, s * w * 0.435), V(0.55, 0.17, 0.03), Red); M.Box(cargo + V(0, h * 0.58, s * w * 0.435), V(0.17, 0.55, 0.03), Red); }
                        }
                    }
                    deck = bed + high;
                    if (main is { Weapon.MachineGun: true }) { var at = V(l * (car ? -0.05 : 0.05), bed + high + 0.2, 0); M.Tube(at - V(0, 0.3, 0), at, 0.03f, 0.03f, Steel, 5); Gun(at, main.Weapon); muzzle = at + V(0.6, 0, 0); }
                    break;
                }
            }
        });
        if (!turret || main is null) return new(body, null, default, muzzle, deck + 0.8f);

        var big = u.Kind == UnitKind.Tank;
        float size = big ? Math.Min(w * 0.68f, l * 0.42f) : w * 0.5f, tall = big ? h * 0.62f : h * 0.45f;
        var top = M.Make(() =>
        {
            M.With(Matrix4x4.CreateRotationX(-MathF.PI / 2), () => { });
            // Eight corners, narrower at the top
            Vector3 P(int i, float y, float k) { var a = (i + 0.5f) * MathF.Tau / 8; return V(MathF.Cos(a) * size * 0.66 * k - (big ? 0.08 : 0), y, MathF.Sin(a) * size * 0.56 * k); }
            var inside = V(0, tall / 2, 0);
            for (var i = 0; i < 8; i++) M.Face(inside, paint, P(i, 0, 1), P(i + 1, 0, 1), P(i + 1, tall, 0.84f), P(i, tall, 0.84f));
            if (u.Open) M.Face(inside, Boot, [.. Enumerable.Range(0, 8).Select(i => P(i, tall * 0.8f, 0.84f))]);
            else M.Face(inside, shade, [.. Enumerable.Range(0, 8).Select(i => P(i, tall, 0.84f))]);
            if (big && !u.Open) { M.Tube(V(-size * 0.2, tall, size * 0.2), V(-size * 0.2, tall + 0.16, size * 0.2), 0.2f, 0.18f, shade, 10); M.Box(V(-size * 0.66, tall * 0.5, 0), V(0.3, tall * 0.55, size * 0.6), shade); }
            M.Box(V(size * 0.55, tall * 0.5, 0), V(0.2, tall * 0.66, size * 0.5), shade);
            Gun(V(size * 0.6, tall * 0.5, 0), main.Weapon);
        });
        return new(body, top, V(big ? l * 0.02 : 0, deck, 0), V(size * 0.6 + Barrel(main.Weapon).Length + 0.2, tall * 0.5, 0), deck + tall);
    }

    /// <summary>A gun without its crew.</summary>
    private Machine Piece(Unit u)
    {
        var w = u.Guns.FirstOrDefault()?.Weapon ?? u.Weapons.FirstOrDefault();
        if (w is null || w.Mortar || w.MachineGun) return new(Stand(w?.Mortar == true ? Arms.Mortar : Arms.Tripod), null, default, V(0.85, w?.Mortar == true ? 0.9 : 0.45, 0), 1.2f);
        var (length, r) = Barrel(w);
        uint paint = Modeller.Paint(1), shade = Modeller.Paint(0.8);
        var heavy = w.Pen >= 6 || w.He >= 3;
        float wheel = heavy ? 0.48f : 0.36f, up = u.Kind switch { UnitKind.AntiAircraftGun => 0.6f, UnitKind.FieldGun => 0.35f, UnitKind.RocketLauncher => 0.5f, _ => 0.03f };
        Vector3 muzzle = default;
        var body = M.Make(() =>
        {
            var at = V(0.1, wheel + 0.2, 0);
            if (u.Kind == UnitKind.AntiAircraftGun)
            {
                foreach (var a in new[] { 0.0, 1.57, 3.14, 4.71 }) M.Tube(V(0, 0.12, 0), V(Math.Cos(a) * 1.1, 0.05, Math.Sin(a) * 1.1), 0.09f, 0.07f, shade);
                M.Tube(V(0, 0, 0), V(0, 0.6, 0), 0.24f, 0.16f, paint, 8); at = V(0, 0.7, 0);
            }
            else
            {
                foreach (var s in new[] { -1, 1 }) { M.Wheel(0, wheel, s * 0.55f, wheel, 0.14f, Rubber, shade); M.Tube(V(0, wheel, s * 0.12), V(-1.7, 0.08, s * 0.5), 0.07f, 0.06f, paint); }
                M.Tube(V(0, wheel, -0.55), V(0, wheel, 0.55), 0.06f, 0.06f, shade);
                if (u.Kind != UnitKind.RocketLauncher) M.Block(V(0.24, wheel + 0.3, 0), V(0.05, 0.8, 1.15), V(0.05, 0.8, 0.95), paint, -0.12f);
            }
            if (u.Kind == UnitKind.RocketLauncher)
                M.With(Matrix4x4.CreateRotationZ(up) * Matrix4x4.CreateTranslation(at), () => { foreach (var y in new[] { 0.0, 0.2 }) foreach (var z in new[] { -0.2, 0, 0.2 }) M.Tube(V(-0.6, y, z), V(0.7, y, z), 0.09f, 0.09f, paint, 8); });
            else { M.Box(at, V(0.55, 0.22, 0.26), shade); Gun(at, w, up); }
            muzzle = at + V(Math.Cos(up), Math.Sin(up), 0) * (length + 0.15f);
        });
        return new(body, null, default, muzzle, 1.4f);
    }

    // ======================================================================== The country

    /// <summary>One of several trees.</summary>
    public Mesh Tree(int kind) => Once(("tree", kind), () => M.Make(() =>
    {
        // 0 to 2 broad trees, 3 a fir, 4 a palm; the leaves take the colour of the instance
        var r = new Random(kind + 3);
        uint bark = Modeller.Hex("#4A3826");
        if (kind == 3)
        {
            M.Tube(V(0, 0, 0), V(0, 0.8, 0), 0.12f, 0.1f, bark, 6);
            for (var i = 0; i < 4; i++) M.Tube(V(0, 0.45 + i * 0.62, 0), V(0, 1.45 + i * 0.66, 0), 0.92f - i * 0.2f, 0.03f, Modeller.Paint(0.78 + i * 0.1), 8);
        }
        else if (kind == 4)
        {
            M.Tube(V(0, 0, 0), V(0.18, 1.3, 0), 0.12f, 0.09f, bark); M.Tube(V(0.18, 1.3, 0), V(0.5, 2.6, 0), 0.09f, 0.07f, bark);
            for (var i = 0; i < 8; i++) { var a = i * 0.785 + 0.2; Vector3 top = V(0.5, 2.6, 0), mid = top + V(Math.Cos(a) * 0.65, 0.22, Math.Sin(a) * 0.65), end = top + V(Math.Cos(a) * 1.25, -0.4, Math.Sin(a) * 1.25), side = V(-Math.Sin(a) * 0.17, 0, Math.Cos(a) * 0.17); M.Face(mid - V(0, 1, 0), Modeller.Paint(1), top, mid - side, mid + side); M.Face(mid - V(0, 1, 0), Modeller.Paint(0.85), mid - side, end, mid + side); }
        }
        else
        {
            M.Tube(V(0, 0, 0), V(0, 1.4, 0), 0.15f, 0.09f, bark, 6);
            for (var i = 0; i < 6; i++)
            {
                var a = i * 1.05 + kind; var d = i == 5 ? 0 : 0.5;
                var size = 0.62 + 0.2 * r.NextDouble();
                M.Ball(V(Math.Cos(a) * d, 1.5 + 0.35 * r.NextDouble() + (i == 5 ? 0.65 : 0), Math.Sin(a) * d), V(size, size * 0.82, size), 0, 7, 5, -1, n => Modeller.Paint(0.78 + 0.22 * n.Y + 0.1 * r.NextDouble()));
            }
        }
    }));
    /// <summary>A bush.</summary>
    public Mesh Bush => Once("bush", () => M.Make(() => { var r = new Random(8); for (var i = 0; i < 4; i++) M.Ball(V(r.NextDouble() * 0.7 - 0.35, 0.3, r.NextDouble() * 0.7 - 0.35), V(0.42, 0.42, 0.42), 0, 6, 4, -0.5f, n => Modeller.Paint(0.75 + 0.25 * n.Y + 0.12 * r.NextDouble())); }));
    /// <summary>A rock.</summary>
    public Mesh Rock => Once("rock", () => M.Make(() => { var r = new Random(4); M.Ball(V(0, 0.1, 0), V(0.5, 0.42, 0.4), 0, 5, 3, -0.4f, _ => Modeller.Paint(0.7 + 0.3 * r.NextDouble())); }));
    /// <summary>A concrete block against tanks.</summary>
    public Mesh Tooth => Once("tooth", () => M.Make(() => M.Block(V(0, 0.45, 0), V(0.8, 0.9, 0.8), V(0.2, 0.9, 0.2), Modeller.Hex("#A5A39C"))));

    /// <summary>Walls on an outline, with windows and a door, under a roof.</summary>
    public Mesh House(IReadOnlyList<Vec2> shape, (Vec2 A, Vec2 B, double Width)? ridge, string wall, string roof, bool flat, float high) => M.Make(() =>
    {
        var c = Geo.Centroid(shape);
        var inside = V(c.X, high / 2, c.Y);
        Vector3 At(Vec2 p, double y) => V(p.X, y, p.Y);
        uint plaster = Modeller.Hex(wall), frame = Modeller.Hex(wall, 0.72), tiles = Modeller.Hex(roof);
        var door = true;
        for (var i = 0; i < shape.Count; i++)
        {
            Vec2 a = shape[i], b = shape[(i + 1) % shape.Count];
            var length = a.DistanceTo(b);
            M.Face(inside, plaster, At(a, -0.3), At(b, -0.3), At(b, high), At(a, high));
            var way = (b - a) * (1 / length);
            var off = Vec2.FromAngle(way.Angle + Math.PI / 2, 0.03);
            if (((a + b) * 0.5 + off - c).Length < ((a + b) * 0.5 - c).Length) off *= -1;
            void Hole(double x, double wide, double from, double to, uint colour)
            {
                M.Face(inside, frame, At(a + way * (x - wide / 2 - 0.08) + off, from - 0.08), At(a + way * (x + wide / 2 + 0.08) + off, from - 0.08), At(a + way * (x + wide / 2 + 0.08) + off, to + 0.08), At(a + way * (x - wide / 2 - 0.08) + off, to + 0.08));
                M.Face(inside, colour, At(a + way * (x - wide / 2) + off * 1.6, from), At(a + way * (x + wide / 2) + off * 1.6, from), At(a + way * (x + wide / 2) + off * 1.6, to), At(a + way * (x - wide / 2) + off * 1.6, to));
            }
            var n = (int)(length / 1.7);
            for (var k = 0; k < n; k++)
            {
                var x = (k + 0.5) * length / n;
                for (var floor = 0; floor * 1.6 + 1.3 < high; floor++)
                    if (door && floor == 0 && k == n / 2) { Hole(x, 0.62, 0, 1.15, Wood); door = false; }
                    else Hole(x, 0.5, floor * 1.6 + 0.55, floor * 1.6 + 1.15, Glass);
            }
        }
        if (flat || ridge is not { } r)
        {
            M.Face(V(c.X, 0, c.Y), Modeller.Hex(roof, 0.9), [.. shape.Select(p => At(p, high - 0.2))]);
            for (var i = 0; i < shape.Count; i++)
            {
                Vec2 a = shape[i], b = shape[(i + 1) % shape.Count], ia = a + Vec2.FromAngle((c - a).Angle, 0.28), ib = b + Vec2.FromAngle((c - b).Angle, 0.28);
                M.Face(V(c.X, 0, c.Y), plaster, At(a, high), At(b, high), At(ib, high), At(ia, high)); M.Face(At(a, high / 2), plaster, At(ia, high), At(ib, high), At(ib, high - 0.2), At(ia, high - 0.2));
            }
            return;
        }
        var turn = (r.B - r.A).Angle;
        Vec2 over = Vec2.FromAngle(turn, 0.3), side = Vec2.FromAngle(turn + Math.PI / 2, r.Width / 2);
        double top = high + r.Width * 0.36, eaves = high - 0.14;
        foreach (var end in new[] { r.A, r.B }) M.Face(inside, plaster, At(end - side, high), At(end + side, high), At(end, top - 0.05));
        foreach (var s in new[] { -1, 1 }) M.Face(V(c.X, 0, c.Y), Modeller.Hex(roof, s < 0 ? 1.08 : 0.92), At(r.A - over, top), At(r.B + over, top), At(r.B + over + side * (s * 1.1), eaves), At(r.A - over + side * (s * 1.1), eaves));
        for (var d = 0.12; d < 1.1; d += 0.14)
            foreach (var s in new[] { -1, 1 }) { double y = top + (eaves - top) * d / 1.1 + 0.02; M.Tube(At(r.A - over + side * (s * d), y), At(r.B + over + side * (s * d), y), 0.03f, 0.03f, Modeller.Hex(roof, 0.78), 4); }
        M.Tube(At(r.A - over, top), At(r.B + over, top), 0.09f, 0.09f, Modeller.Hex(roof, 0.7), 5);
        if (r.A.DistanceTo(r.B) > 3) { var p = r.A + Vec2.FromAngle(turn, r.A.DistanceTo(r.B) * 0.25) + side * 0.35; M.Box(At(p, top + 0.1), V(0.5, 1.3, 0.5), Modeller.Hex("#7C4636")); M.Box(At(p, top + 0.76), V(0.58, 0.1, 0.58), Modeller.Hex("#3A2018")); }
    });

    /// <summary>What is left of a house: broken walls and rubble.</summary>
    public Mesh Ruin(IReadOnlyList<Vec2> shape, IEnumerable<Vec2> rubble, int seed) => M.Make(() =>
    {
        var r = new Random(seed);
        uint wall = Modeller.Hex("#A89E8D"), dark = Modeller.Hex("#857A6A"), brick = Modeller.Hex("#80503E");
        var c = Geo.Centroid(shape);
        for (var i = 0; i < shape.Count; i++)
        {
            Vec2 a = shape[i], b = shape[(i + 1) % shape.Count];
            double length = a.DistanceTo(b), y = 1 + 1.4 * r.NextDouble();
            for (var x = 0.0; x < length - 0.05;)
            {
                var w = Math.Min(length - x, 0.4 + 0.5 * r.NextDouble());
                var from = Math.Min(x, length - x) < 0.8 ? 1.2 : 0.25;
                y = Math.Clamp(y + (r.NextDouble() - 0.5) * 1.5, from, 2.7);
                var m = a + (b - a) * ((x + w / 2) / length);
                M.With(Matrix4x4.CreateRotationY(-(float)(b - a).Angle) * Matrix4x4.CreateTranslation(V(m.X, y / 2 - 0.1, m.Y)), () => { M.Box(default, V(w, y + 0.2, 0.26), wall); M.Box(V(0, y / 2 + 0.12, 0), V(w, 0.05, 0.27), brick); });
                x += w;
            }
        }
        foreach (var p in rubble) M.With(Matrix4x4.CreateRotationY((float)r.NextDouble() * 6) * Matrix4x4.CreateTranslation(V(p.X, 0.04, p.Y)), () => M.Box(default, V(0.2 + 0.3 * r.NextDouble(), 0.15 + 0.2 * r.NextDouble(), 0.2 + 0.2 * r.NextDouble()), r.Next(3) == 0 ? brick : dark));
    });

    /// <summary>A wall between two points that follows the ground.</summary>
    public Mesh StoneWall(Vec2 a, Vec2 b, double width, string stone, Func<Vec2, double> ground) => M.Make(() =>
    {
        var r = new Random(6);
        var length = a.DistanceTo(b);
        for (var row = 0; row < 3; row++)
            for (var x = row * 0.2; x < length - 0.05;)
            {
                var w = Math.Min(length - x, 0.35 + 0.35 * r.NextDouble());
                var p = a + (b - a) * ((x + w / 2) / length);
                M.With(Matrix4x4.CreateRotationY(-(float)(b - a).Angle) * Matrix4x4.CreateTranslation(V(p.X, ground(p) + 0.12 + row * 0.24, p.Y)), () => M.Box(default, V(w - 0.03, 0.25, Math.Max(0.3, width) * (1 - row * 0.12)), Modeller.Hex(stone, 0.75 + 0.35 * r.NextDouble())));
                x += w;
            }
    });

    /// <summary>The ground as one sheet: fine on the table, coarse to the horizon.</summary>
    public Mesh Ground(double width, double height, Func<Vec2, double> at) => M.Make(() =>
    {
        static List<double> Steps(double size)
        {
            var list = new List<double>();
            for (var d = 160.0; d > 1; d *= 0.8) list.Add(-d);
            var n = (int)Math.Ceiling(size / 0.75);
            for (var i = 0; i <= n; i++) list.Add(size * i / n);
            for (var d = 1.05; d < 170; d *= 1.25) list.Add(size + d);
            return list;
        }
        List<double> xs = Steps(width), ys = Steps(height);
        foreach (var y in ys)
            foreach (var x in xs)
            {
                double Y(double dx, double dy) => at(new(x + dx, y + dy));
                M.Add(V(x, Y(0, 0), y), V(Y(-0.3, 0) - Y(0.3, 0), 0.6, Y(0, -0.3) - Y(0, 0.3)), 0);
            }
        for (var j = 0; j + 1 < ys.Count; j++)
            for (var i = 0; i + 1 < xs.Count; i++)
            {
                var k = j * xs.Count + i;
                M.Triangle(k, k + 1, k + xs.Count); M.Triangle(k + 1, k + xs.Count + 1, k + xs.Count);
            }
    });
}
