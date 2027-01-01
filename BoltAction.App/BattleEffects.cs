using System.Windows;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>What flies, burns and explodes over the table. Positions are in inches, times in seconds.</summary>
public sealed class BattleEffects
{
    /// <summary>The things that can be seen on the table for a moment.</summary>
    private enum Kind { Tracers, Shell, Mortar, Hit, Blast, Clash, Ring, Dust }

    /// <summary>One of them, with its place and its time.</summary>
    private sealed record Effect(Kind Kind, Vec2 From, Vec2 To, double Start, double Length, double Size, Brush? Brush, int Seed);

    private static readonly ImageSource Smoke = SplashView.Picture("smoke.png"), Soot = SplashView.Picture("soot.png"), Dust = SplashView.Picture("dust.png"), Fire = SplashView.Picture("fire.png");
    private static readonly Brush Glow = SplashView.Frozen(new RadialGradientBrush(Color.FromArgb(210, 255, 205, 120), Color.FromArgb(0, 255, 150, 60)));
    private static readonly Brush Hot = SplashView.Frozen(new SolidColorBrush(Color.FromRgb(255, 226, 160))), Dark = SplashView.Frozen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)));
    private static readonly Pen Tracer = Line(2.2), Shell = Line(4);

    private readonly List<Effect> _all = [];
    private int _seed;

    /// <summary>Something is still to be seen.</summary>
    public bool Any => _all.Count > 0;
    /// <summary>Takes everything away.</summary>
    public void Clear() => _all.Clear();
    /// <summary>Drops what is over.</summary>
    public void Forget(double now) => _all.RemoveAll(e => now > e.Start + e.Length);

    private static Pen Line(double width)
    {
        var p = new Pen(Hot, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    private static double Noise(double n) => Math.Abs(Math.Sin(n * 127.1 + 311.7) * 43758.5453) % 1;
    private static double Out(double x) => 1 - Math.Pow(1 - Math.Clamp(x, 0, 1), 3);

    private void Add(Kind kind, Vec2 from, Vec2 to, double start, double length, double size, Brush? brush = null) => _all.Add(new(kind, from, to, start, length, size, brush, _seed++));

    /// <summary>A unit fires: a stream of tracers, or a shell with a blast where it lands.</summary>
    /// <param name="pace">1 at normal speed, less when the game runs faster.</param>
    public void Shoot(Unit by, Vec2 from, Vec2 to, double now, double pace)
    {
        var heavy = by.Guns.Count > 0;
        if (by.Weapons.Any(w => w.Mortar))
        {
            Add(Kind.Mortar, from, to, now, 0.75 * pace, 1);
            Add(Kind.Blast, to, to, now + 0.72 * pace, 1.5, 1.5);
        }
        else if (heavy)
        {
            var muzzle = from + Vec2.FromAngle((to - from).Angle, by.IsVehicle ? by.HullLength * 0.6 : 1.8);
            Add(Kind.Hit, muzzle, muzzle, now, 0.35, 1.7);
            Add(Kind.Shell, muzzle, to, now, 0.28 * pace, 1);
            Add(Kind.Blast, to, to, now + 0.25 * pace, 1.3, 1.25);
        }
        else Add(Kind.Tracers, from, to, now, 0.75 * pace, Math.Min(12, 3 + by.Strength));
    }

    /// <summary>Hits on a unit.</summary>
    public void Struck(Vec2 at, double now) => Add(Kind.Hit, at, at, now, 0.45, 1.5);
    /// <summary>Two units in close quarters.</summary>
    public void Fight(Vec2 a, Vec2 b, double now) => Add(Kind.Clash, a, b, now, 0.8, 1);
    /// <summary>The ring around a unit that got an order.</summary>
    public void Ordered(Vec2 at, double radius, Brush brush, double now) => Add(Kind.Ring, at, at, now, 0.7, radius, brush);
    /// <summary>Dust behind a unit that moves.</summary>
    public void Raise(Vec2 at, double now) => Add(Kind.Dust, at, at, now, 1, 1.6);
    /// <summary>The end of a unit: a blast for a vehicle or a gun, dust for men.</summary>
    public void Destroyed(Unit u, Vec2 at, double now)
    {
        if (u.IsVehicle || u.Type == UnitType.Artillery) Add(Kind.Blast, at, at, now, 2.2, 3);
        else Add(Kind.Dust, at, at, now, 1.4, 2.4);
    }

    private static void Puff(DrawingContext dc, ImageSource picture, Point at, double size, double opacity)
    {
        if (opacity <= 0.01 || size <= 0) return;
        dc.PushOpacity(Math.Min(1, opacity));
        dc.DrawImage(picture, new(at.X - size / 2, at.Y - size / 2, size, size));
        dc.Pop();
    }

    /// <summary>Smoke from a burning wreck. It never stops.</summary>
    public static void Burn(DrawingContext dc, Vec2 at, double time, Func<Vec2, Point> place, double scale)
    {
        for (var i = 0; i < 6; i++)
        {
            var age = (time * 0.16 + i / 6.0 + Noise(at.X)) % 1;
            var p = place(at + new Vec2(2.6 * age * age + 0.25 * Math.Sin(age * 7 + i), -3.6 * age));
            Puff(dc, Soot, p, (1.1 + 3.2 * age) * scale, 0.55 * Math.Min(1, age * 6) * (1 - age));
        }
        Puff(dc, Fire, place(at), (1.5 + 0.25 * Math.Sin(time * 11)) * scale, 0.7);
    }

    /// <summary>Draws everything as it looks now.</summary>
    public void Draw(DrawingContext dc, double now, Func<Vec2, Point> place, double scale)
    {
        foreach (var e in _all)
        {
            var t = (now - e.Start) / e.Length;
            if (t is < 0 or > 1) continue;
            Point a = place(e.From), b = place(e.To);
            var way = b - a;
            switch (e.Kind)
            {
                case Kind.Tracers:
                    if (way.Length < 1) break;
                    var along = way / way.Length;
                    var across = new Vector(-along.Y, along.X);
                    for (var i = 0; i < e.Size; i++)
                    {
                        // Every tracer leaves a little later than the one before, and not quite straight
                        var s = (t - i * 0.6 / e.Size) / 0.4;
                        if (s is < 0 or > 1) continue;
                        var start = a + across * ((Noise(e.Seed + i) - 0.5) * 1.4 * scale);
                        var end = b + across * ((Noise(e.Seed * 3 + i * 7) - 0.5) * 1.8 * scale);
                        var dir = end - start;
                        var head = start + dir * s;
                        dc.DrawLine(Tracer, start + dir * Math.Max(0, s - Math.Min(0.3, 1.6 * scale / dir.Length)), head);
                        if (s < 0.2) Puff(dc, Fire, start, 1.1 * scale, 0.9);
                        if (s > 0.85) Puff(dc, Dust, end, 1.3 * scale, 0.8);
                    }
                    break;
                case Kind.Shell:
                    dc.DrawLine(Shell, a + way * Math.Max(0, t - 0.18), a + way * t);
                    break;
                case Kind.Mortar:
                    // High over the table: the shell climbs, and its shadow stays on the ground
                    var ground = a + way * t;
                    var lift = 4 * t * (1 - t) * Math.Min(7, 2 + way.Length / scale * 0.18) * scale;
                    dc.DrawEllipse(Dark, null, ground, 0.3 * scale, 0.2 * scale);
                    Puff(dc, Smoke, ground - new Vector(0, lift), 0.9 * scale, 0.6);
                    dc.DrawEllipse(Hot, null, ground - new Vector(0, lift), 0.28 * scale, 0.28 * scale);
                    break;
                case Kind.Hit:
                    Puff(dc, Dust, a, e.Size * (0.8 + Out(t)) * scale, 0.8 * (1 - t));
                    Puff(dc, Fire, a, e.Size * (0.7 + 0.5 * t) * scale, 1 - t * 1.6);
                    break;
                case Kind.Blast:
                    var r = e.Size * scale;
                    if (t < 0.25) dc.DrawEllipse(Glow, null, a, 3.2 * r * (1 - t * 2), 3.2 * r * (1 - t * 2));
                    for (var i = 0; i < 8; i++)
                    {
                        var angle = i * Math.PI / 4 + Noise(e.Seed + i);
                        var p = a + new Vector(Math.Cos(angle), Math.Sin(angle)) * (r * (0.35 + 0.8 * Noise(e.Seed + i * 5)) * Out(t * 1.4)) + new Vector(0.6, -0.9) * (t * r);
                        Puff(dc, i % 2 == 0 ? Soot : Dust, p, r * (1 + 1.5 * Out(t)), 0.85 * (1 - t));
                    }
                    for (var i = 0; i < 4; i++) Puff(dc, Fire, a + new Vector(Noise(e.Seed + i) - 0.5, Noise(e.Seed + i * 9) - 0.5) * r, r * (1.2 + 1.6 * Out(t * 3)), 1 - t * 3.2);
                    break;
                case Kind.Clash:
                    var middle = a + way * 0.5;
                    for (var i = 0; i < 7; i++)
                    {
                        var s = t * 1.7 - i * 0.1;
                        if (s is < 0 or > 1) continue;
                        var p = middle + new Vector(Noise(e.Seed + i) - 0.5, Noise(e.Seed + i * 3) - 0.5) * (2.8 * scale);
                        Puff(dc, i % 3 == 0 ? Dust : Fire, p, (0.7 + s) * scale, 1 - s);
                    }
                    break;
                case Kind.Ring:
                    dc.PushOpacity(1 - t);
                    var pen = new Pen(e.Brush, 3);
                    dc.DrawEllipse(null, pen, a, (e.Size + 1.6 * Out(t)) * scale, (e.Size + 1.6 * Out(t)) * scale);
                    dc.Pop();
                    break;
                case Kind.Dust:
                    for (var i = 0; i < 5; i++)
                        Puff(dc, i % 2 == 0 ? Smoke : Dust, a + new Vector(Noise(e.Seed + i) - 0.5, Noise(e.Seed + i * 7) - 0.5 - t * 0.5) * (e.Size * scale), e.Size * (0.6 + 0.8 * Out(t)) * scale, 0.7 * (1 - t));
                    break;
            }
        }
    }
}
