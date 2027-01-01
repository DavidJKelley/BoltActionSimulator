using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoltAction.App.Sound;
using BoltAction.Core;
using UnitOrder = BoltAction.Core.Order;

namespace BoltAction.App.Film;

/// <summary>What the camera does: go where things happen, or show the whole table.</summary>
public enum Camera { Action, Table }

/// <summary>
/// The film of a game: takes what was recorded, gives every event its time, and draws the battle at any second of it.
/// The same second always gives the same picture, so the film can be wound back and forth, and saved.
/// </summary>
public sealed partial class GameFilm : IDisposable
{
    /// <summary>What an event looks like in the film.</summary>
    private enum Act { Other, Title, Move, Shoot, Result, Strike, Barrage, Fight, Hurt, End }

    /// <summary>One event on the screen.</summary>
    private sealed record Shot(int Index, Act Act, double Start, double Length, int Actor, int Target) { public double End => Start + Length; }
    /// <summary>Something that is drawn for a while: tracers, a blast, smoke.</summary>
    private sealed record Happening(double Start, double End, Action<double> Draw);

    private readonly Moment[] _moments;
    private readonly List<Shot> _shots = [];
    private readonly List<Happening> _effects = [];
    private readonly Unit[] _units;
    private readonly string[] _names, _nations;
    private readonly string _place;
    private readonly int _side;
    private readonly Effect _won;
    private readonly UnitMoment[] _nowhere;
    /// <summary>The way each unit heads, and the way its gun points, after every moment.</summary>
    private readonly double[][] _body, _aim;

    /// <summary>The turns of the film: 0 is the set-up.</summary>
    public IReadOnlyList<(int Turn, double Start, double End)> Turns { get; }
    /// <summary>How long the film is, in seconds.</summary>
    public double Length { get; }

    /// <summary>Plans the whole film of a recorded game, seen from one side.</summary>
    public GameFilm(Replay replay, int side)
    {
        _moments = [.. replay.Moments];
        _units = [.. replay.Game.Units];
        _nations = [replay.Game.Armies[0].Nation, replay.Game.Armies[1].Nation];
        _won = replay.Game.Winner is not { } w ? Effect.Whistle : w == side ? Effect.Victory : Effect.Defeat;
        (_side, _names, _place) = (side, [replay.Game.Armies[0].Name, replay.Game.Armies[1].Name], $"{replay.Game.Field.Name} · {GameTypes.Name(replay.Game.Field.Scenario.Victory)}");
        _nowhere = [.. _units.Select(u => new UnitMoment(Place.OffTable, default, u.Facing, null, 0, false, false, false, null, []))];
        (_body, _aim) = Headings();
        PlanShots();
        Length = _shots.Count > 0 ? _shots[^1].End : 0;
        Turns = [.. _shots.GroupBy(s => _moments[s.Index].Turn).Select(g => (g.Key, g.First().Start, g.Last().End))];
        BuildCountry(replay.Game.Field);
        PlanEffects();
        PlanCamera();
        _gpu.SetModels(_box.M.Vertices, _box.M.Indices);
    }

    /// <summary>Gives back what the graphics card holds.</summary>
    public void Dispose() => _gpu.Dispose();

    private UnitMoment[] Before(int moment) => moment > 0 ? _moments[moment - 1].Units : _nowhere;
    private int IndexOf(Unit? u) => u is null ? -1 : Array.IndexOf(_units, u);

    /// <summary>Where a unit is to be seen: its own place, or the middle of the house it is in.</summary>
    private static Vec2 Spot(UnitMoment u) => u.Building is { } b ? Geo.Centroid(b.Shape) : u.At;

    // ======================================================================== The script

    /// <summary>Works out where every unit and its gun point after every moment.</summary>
    private (double[][], double[][]) Headings()
    {
        var body = new double[_moments.Length][];
        var aim = new double[_moments.Length][];
        for (var k = 0; k < _moments.Length; k++)
        {
            double[] b = k > 0 ? body[k - 1] : [.. _units.Select(u => u.Side == 0 ? -Math.PI / 2 : Math.PI / 2)], a = k > 0 ? aim[k - 1] : b;
            double[] nb = [.. b], na = [.. a];
            var (old, now, e) = (Before(k), _moments[k].Units, _moments[k].Event);
            for (var i = 0; i < _units.Length; i++)
            {
                if (!now[i].OnTable) continue;
                var fixedPart = _units[i].IsVehicle || _units[i].Type == UnitType.Artillery;
                if (fixedPart) { if (!old[i].OnTable || old[i].Facing != now[i].Facing || k == 0) na[i] = now[i].Facing; nb[i] = now[i].Facing; }
                else if (!old[i].OnTable && _moments[k].Turn == 0) na[i] = nb[i] = now[i].Facing;
                else if (old[i].OnTable && (now[i].At - old[i].At).Length > 0.5) na[i] = nb[i] = (now[i].At - old[i].At).Angle;
            }
            if (e.Kind is EventKind.Fire or EventKind.Assault && IndexOf(e.Actor) is >= 0 and var x && IndexOf(e.Target) is >= 0 and var y && x != y && now[x].Place == Place.OnTable)
            {
                var way = Spot(now[y]) - Spot(now[x]);
                if (way.Length > 0.3)
                {
                    na[x] = way.Angle;
                    if (!_units[x].IsVehicle) nb[x] = way.Angle;
                }
            }
            (body[k], aim[k]) = (nb, na);
        }
        return (body, aim);
    }

    /// <summary>Gives every event its time in the film.</summary>
    private void PlanShots()
    {
        var at = 0.0;
        for (var k = 0; k < _moments.Length; k++)
        {
            var m = _moments[k];
            var e = m.Event;
            Unit[] who = [];
            var act = e.Kind switch
            {
                EventKind.Turn => Act.Title, EventKind.Score => Act.End, EventKind.Assault => Act.Fight, EventKind.Damage => Act.Hurt, EventKind.Move => Act.Move,
                EventKind.Fire when BattleSounds.Firing(e) => Act.Shoot,
                EventKind.Fire when BattleSounds.Strike(e) => Act.Strike,
                EventKind.Fire when BattleSounds.Barrage(e) => Act.Barrage,
                EventKind.Fire => Act.Result, _ => Act.Other
            };
            var length = act switch { Act.Title => 2, Act.End => 6, Act.Fight => 1.5, Act.Hurt => 1, Act.Move => 0.8, Act.Shoot => 1.5, Act.Strike => 2.8, Act.Barrage => 2.6, Act.Result => 0.8, _ => e.Kind == EventKind.Info ? 0.4 : 0.5 };
            // A move takes the time it needs
            var (old, now) = (Before(k), m.Units);
            var far = 0.0;
            var lost = false;
            for (var i = 0; i < _units.Length; i++)
            {
                if (old[i].OnTable && now[i].OnTable) far = Math.Max(far, Spot(old[i]).DistanceTo(Spot(now[i])));
                lost |= old[i].OnTable && now[i].Destroyed;
            }
            if (far > 0.3) length = Math.Max(length, Math.Min(2.6, 0.5 + far / 7));
            if (lost) length = Math.Max(length, 1.9);
            if (m.Turn == 0) length = e.Kind == EventKind.Move ? 0.28 : 0.4;
            if (k == 0) length = 3.2;
            _shots.Add(new(k, act, at, length, IndexOf(e.Actor), IndexOf(e.Target)));
            at += length;
        }
    }

    // ======================================================================== What is heard

    /// <summary>A sound and the second it starts. Side is -1 on the left and 1 on the right.</summary>
    public readonly record struct Cue(double At, Effect Effect, double Loud, double Side);
    private readonly List<Cue> _cues = [];
    private void Hear(double when, Effect e, double loud, Vec2? at = null) => _cues.Add(new(when, e, loud, at is { } p ? (p.X / _width * 2 - 1) * (_side == 0 ? 0.8 : -0.8) : 0));

    /// <summary>The sounds that start in a piece of the film.</summary>
    public IEnumerable<Cue> Sounds(double from, double to)
    {
        int a = 0, b = _cues.Count;
        while (a < b) { var m = (a + b) / 2; if (_cues[m].At < from) a = m + 1; else b = m; }
        for (; a < _cues.Count && _cues[a].At < to; a++) yield return _cues[a];
    }

    // ======================================================================== What flies and burns

    private readonly Random _random = new(11);
    private double Any(double from, double to) => from + _random.NextDouble() * (to - from);
    private Vec2 Near(Vec2 p, double r) => p + Vec2.FromAngle(Any(0, 6.28), r * Math.Sqrt(Any(0, 1)));

    private void Puff(Vector3 at, double size, double alpha, int picture, double turn = 0, double add = 0, Vector3? tint = null)
    {
        if (alpha > 0.01) _sprites.Add(new() { At = at, Size = (float)size, Colour = new(tint ?? Vector3.One, (float)Math.Min(1, alpha)), Picture = picture, Turn = (float)turn, Add = (float)add });
    }
    private void Bar(Vector3 a, Vector3 b, float width, Vector3 colour, float glow)
    {
        var way = b - a;
        var length = way.Length();
        if (length < 1e-3f) return;
        var x = way / length;
        var z = Vector3.Normalize(Vector3.Cross(x, MathF.Abs(x.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY));
        var y = Vector3.Cross(z, x);
        Add(_box.Stick, new Matrix4x4(way.X, way.Y, way.Z, 0, y.X * width, y.Y * width, y.Z * width, 0, z.X * width, z.Y * width, z.Z * width, 0, a.X, a.Y, a.Z, 1), colour, glow);
    }

    private static double Rise(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);
    private static Vector3 Mix(Vector3 a, Vector3 b, double t) => Vector3.Lerp(a, b, (float)t);

    private void Flash(double when, Vector3 at, double size)
    {
        var turn = Any(0, 6);
        _effects.Add(new(when, when + 0.09, _ => { Puff(at, size, 1, 3, turn, 0.8); Puff(at, size * 1.8, 0.7, 4, 0, 1, new(1, 0.75f, 0.4f)); }));
    }

    /// <summary>Plans an explosion.</summary>
    private void Blast(double when, Vec2 p, double size)
    {
        var at = Ground(p, 0.2);
        Hear(when, Effect.Explosion, Math.Clamp(0.25 + size * 0.17, 0.3, 0.9), p);
        Flash(when, at + new Vector3(0, (float)(size * 0.3), 0), size * 2.2);
        var parts = Enumerable.Range(0, 9).Select(_ => (Way: new Vector3((float)Any(-1, 1), (float)Any(0.4, 1.5), (float)Any(-1, 1)), Turn: Any(0, 6), Big: Any(0.7, 1.2))).ToArray();
        _effects.Add(new(when, when + 3.2, t =>
        {
            var s = t - when;
            foreach (var x in parts)
            {
                var spread = (float)(size * 0.75 * (1 - Math.Exp(-3.2 * s)));
                var here = at + x.Way * spread + new Vector3(0, (float)(s * 0.45), 0);
                Puff(here, size * x.Big * (0.8 + s * 0.65), 0.75 * Math.Min(1, s * 9) * (1 - Rise(s, 0.7, 3.2)), 1, x.Turn + s * 0.3);
                if (s < 0.55) Puff(at + x.Way * spread * 0.7f, size * x.Big * (0.7 + s), 1 - s / 0.55, 3, x.Turn, 0.55);
            }
            for (var i = 0; i < 7; i++)
            {
                // Earth that is thrown up and comes down again
                var w = parts[i].Way * new Vector3(3.4f, 4.6f, 3.4f) * (float)Math.Sqrt(size);
                var here = at + w * (float)s - new Vector3(0, (float)(6.5 * s * s), 0);
                if (here.Y > at.Y - 0.1f) Bar(here, here + Vector3.Normalize(w) * 0.13f, 0.1f, new(0.22f, 0.17f, 0.12f), 0);
            }
        }));
    }

    private void Dust(double when, Vec2 p, double size, double alpha = 0.6)
    {
        var at = Ground(p, 0.25);
        var turn = Any(0, 6);
        _effects.Add(new(when, when + 1.1, t => { var s = t - when; Puff(at + new Vector3(0, (float)s * 0.5f, 0), size * (0.5 + s * 0.9), alpha * (1 - s / 1.1), 2, turn); }));
    }

    private void Shell(double from, double to, Vector3 a, Vector3 b, double high = 0) => _effects.Add(new(from, to, t =>
    {
        Vector3 P(double k) => Mix(a, b, k) + new Vector3(0, (float)(high * 4 * k * (1 - k)), 0);
        var s = (t - from) / (to - from);
        if (high > 0) { Bar(P(s), P(Math.Min(1, s + 0.02)), 0.13f, new(0.15f, 0.15f, 0.15f), 0); for (var i = 1; i < 8; i++) if (s - i * 0.03 > 0) Puff(P(s - i * 0.03), 0.3 + i * 0.05, 0.35 - i * 0.04, 0); }
        else Bar(P(Math.Max(0, s - 0.3)), P(s), 0.09f, new(1, 0.86f, 0.5f), 1);
    }));

    private void Round(double when, Vector3 a, Vector3 b)
    {
        var time = Math.Max(0.07, (b - a).Length() / 95);
        var length = Math.Min(0.9f, 1.6f / Math.Max(0.1f, (b - a).Length()));
        _effects.Add(new(when, when + time, t => { var s = (t - when) / time; Bar(Mix(a, b, s * (1 - length)), Mix(a, b, s * (1 - length) + length * 0.8), 0.028f, new(1, 0.82f, 0.42f), 1); }));
    }

    /// <summary>Plans everything that flies, burns or bursts.</summary>
    private void PlanEffects()
    {
        foreach (var s in _shots)
        {
            var m = _moments[s.Index];
            var old = Before(s.Index);
            var now = m.Units;
            if (s.Act == Act.Title) { Hear(s.Start + 0.1, Effect.Whistle, 0.45); Hear(s.Start + 0.8, Effect.Dice, 0.35); }
            if (s.Act == Act.End) Hear(s.Start + 0.3, _won, 0.5);
            var walks = 0;
            for (var i = 0; i < _units.Length; i++)
            {
                if (m.Turn > 0 && now[i].OnTable && (!old[i].OnTable || Spot(old[i]).DistanceTo(Spot(now[i])) > 1) && walks++ < 2)
                    for (var t = 0.0; t < s.Length - 0.4; t += _units[i].IsVehicle ? 1.2 : 0.8) Hear(s.Start + t, _units[i].IsVehicle ? Effect.Engine : Effect.March, _units[i].IsVehicle ? 0.5 : 0.35, Spot(now[i]));
                if (!old[i].OnTable) continue;
                if (now[i].Destroyed && _units[i].IsVehicle) { Blast(s.Start + 0.15, old[i].At, _units[i].HullLength * 0.7); Blast(s.Start + 0.5, Near(old[i].At, 1.2), _units[i].HullLength * 0.45); }
                else if (now[i].Destroyed && _units[i].Type == UnitType.Artillery) Blast(s.Start + 0.15, old[i].At, 1.7);
                if (now[i].OnTable && _units[i].IsVehicle && old[i].At.DistanceTo(now[i].At) is > 1 and var way)
                    for (var d = 0.0; d < 1; d += 0.09) Dust(s.Start + s.Length * (0.1 + 0.8 * d), old[i].At + (now[i].At - old[i].At) * (d * d * (3 - 2 * d)) - Vec2.FromAngle(now[i].Facing, _units[i].HullLength * 0.45), 1.5, 0.4);
            }
            for (var i = 0; i < m.Terrain.Length; i++)
                if (s.Index > 0 && Array.FindIndex(_moments[s.Index - 1].Terrain, x => x.Piece == m.Terrain[i].Piece) is >= 0 and var was && _moments[s.Index - 1].Terrain[was] != m.Terrain[i])
                {
                    var c = Geo.Centroid(m.Terrain[i].Piece.Shape);
                    for (var n = 0; n < 5; n++) Blast(s.Start + 0.1 + n * 0.16, Near(c, 2.2), 2.2);
                }

            var target = s.Target;
            switch (s.Act)
            {
                case Act.Shoot when target >= 0 && old[s.Actor].Place == Place.OnTable: Shoot(s, old); break;
                case Act.Fight when target >= 0 && m.Event.Text.StartsWith("Close quarters"):
                    var middle = (Spot(old[s.Actor]) + Spot(old[target])) * 0.5;
                    Hear(s.Start + 0.05, Effect.Clash, 0.6, middle);
                    for (var i = 0; i < 9; i++) { var p = Near(middle, 1.8); Dust(s.Start + Any(0, 1), p, 1.7, 0.5); if (i % 2 == 0) Flash(s.Start + Any(0.1, 1.3), Ground(p, 0.8), 0.5); }
                    break;
                case Act.Strike when target >= 0: Fly(s, Spot(old[target]), !m.Event.Text.Contains("flies by")); break;
                case Act.Barrage:
                    // It falls on those whom the next events name
                    var under = _moments.Skip(s.Index + 1).TakeWhile(x => x.Event.Kind is EventKind.Damage or EventKind.Info or EventKind.Fire or EventKind.Morale).Take(12).Select(x => IndexOf(x.Event.Actor)).Where(i => i >= 0 && old[i].OnTable).Distinct().ToList();
                    for (var i = 0; i < (under.Count > 0 ? 12 : 0); i++) Blast(s.Start + 0.2 + i * 0.17, Near(Spot(old[under[i % under.Count]]), 4), Any(1.4, 2.4));
                    break;
            }
        }
        _effects.Sort((a, b) => a.Start.CompareTo(b.Start));
        _cues.Sort((a, b) => a.At.CompareTo(b.At));
    }

    /// <summary>Plans the fire of a unit: muzzle flashes, tracers, shells, and what they do to the target.</summary>
    private void Shoot(Shot s, UnitMoment[] old)
    {
        var (u, me, him) = (_units[s.Actor], old[s.Actor], old[s.Target]);
        Vec2 from = Spot(me), to = Spot(him);
        var way = to - from;
        if (way.Length < 0.3) return;
        var missed = _moments.Skip(s.Index + 1).Take(4).Any(x => x.Event.Actor == u && x.Event.Text.Contains("no hits"));
        var armour = _units[s.Target].IsVehicle;
        Vec2 Hit(double wide) => (missed ? to + Vec2.FromAngle(way.Angle + (_random.Next(2) * 2 - 1) * 1.57, 1.3 + wide) : Near(him.Men.Length > 0 && him.Building is null ? him.Men[_random.Next(him.Men.Length)].At : to, armour ? 0.7 : 0.35)) + Vec2.FromAngle(way.Angle, missed ? Any(-1, 3) : 0);
        var inside = me.Building is not null;
        // Out of the windows of a house, on the side of the enemy
        var wall = inside ? Geo.ClosestOnPolygon(me.Building!.Shape, to) : from;
        var guns = u.Guns.Count > 0 ? u.Guns.Select(g => g.Weapon) : [];
        var machine = u.Guns.Count > 0 ? _box.Machine(u) : null;
        var n = 0;
        foreach (var w in guns)
        {
            Vector3 muzzle = inside ? Ground(wall, 1) : Ground(from + Vec2.FromAngle(way.Angle, u.IsVehicle ? Math.Min(2.6, machine!.Pivot.X + machine.Muzzle.X) : 0.7 + machine!.Muzzle.X), machine!.Pivot.Y + machine.Muzzle.Y);
            if (w.MachineGun) { Hear(s.Start + 0.35 + n * 0.12, Effect.MachineGun, 0.5, from); for (var i = 0; i < 9; i++) Burst(s.Start + 0.35 + n * 0.12 + i * 0.09, muzzle, Hit(1)); }
            else if (n == 0 || w.MultipleLauncher) Heavy(w, s.Start + 0.45, muzzle, u.IsVehicle ? 1.2 : 1);
            if (++n > 2) break;
        }
        var men = u.IsVehicle || u.Type == UnitType.Artillery ? [] : me.Men;
        var rifles = 0;
        foreach (var (man, at) in men)
        {
            if (man.Weapon is not { } w) continue;
            var muzzle = Ground((inside ? Near(wall, 1) : at) + Vec2.FromAngle(way.Angle, 0.7), inside ? Any(0.7, 2.3) : 0.75);
            if (w.Mortar || w.Pen > 0 && w.Heavy || w.Flamethrower) Heavy(w, s.Start + 0.4, muzzle, 0.6);
            else
            {
                var shots = w.MachineGun ? 8 : Math.Clamp(w.Shots, 1, 3);
                var start = s.Start + 0.3 + Any(0, 0.5);
                if (w.MachineGun) Hear(start, Effect.MachineGun, 0.45, from);
                else if (rifles++ < 5) Hear(start, Effect.Rifle, 0.4, from);
                for (var i = 0; i < shots; i++) Burst(start + i * (w.MachineGun ? 0.09 : 0.22), muzzle, Hit(0.8));
            }
        }

        void Burst(double when, Vector3 a, Vec2 b)
        {
            Flash(when, a, 0.5);
            Round(when, a, Ground(b, armour ? 0.8 : 0.5));
            if (_random.Next(2) == 0) Dust(when + 0.15, b, 0.8, 0.5);
        }
        void Heavy(Weapon w, double when, Vector3 a, double size)
        {
            var b = Hit(1);
            var end = Ground(b, armour && !missed ? 1 : 0.1);
            Hear(when, BattleSounds.Of(w), 0.7, from);
            if (w.Flamethrower)
            {
                for (var i = 0; i < 26; i++)
                {
                    double go = when + i * 0.03, turn = Any(0, 6);
                    var e = end + new Vector3((float)Any(-0.8, 0.8), (float)Any(0, 0.7), (float)Any(-0.8, 0.8));
                    _effects.Add(new(go, go + 0.8, t => { var k = (t - go) / 0.8; var p = Mix(a, e, Math.Min(1, k * 1.6)); Puff(p, 0.3 + 1.6 * k, 1 - k, 3, turn, 0.6); Puff(p + new Vector3(0, 0.5f, 0), 1.6 * k, 0.4 * (1 - k), 1, turn); }));
                }
                return;
            }
            var high = w.Mortar || w.MultipleLauncher;
            var flight = high ? 0.85 : Math.Clamp((end - a).Length() / 120, 0.08, 0.3);
            for (var i = 0; i < (w.MultipleLauncher ? 5 : 1); i++)
            {
                Flash(when + i * 0.1, a, size * 1.7);
                var smoke = Any(0, 6);
                var go = when + i * 0.1;
                _effects.Add(new(go, go + 1.6, t => { var k = (t - go) / 1.6; Puff(a + new Vector3(0, (float)k * 0.6f, 0), size * (1 + 2 * k), 0.55 * (1 - k), 0, smoke); }));
                Shell(go, go + flight, a, i == 0 ? end : Ground(Near(b, 3), 0), high ? Math.Max(4, (end - a).Length() * 0.35) : 0);
                Blast(go + flight, i == 0 ? b : Near(b, 3), w.He > 0 ? 1 + w.He * 0.4 : 0.9);
            }
        }
    }

    /// <summary>Plans an aircraft that crosses the table.</summary>
    private void Fly(Shot s, Vec2 over, bool attack)
    {
        // Along the long side of the table, low over the target
        var way = _side == 0 ? 1 : -1;
        _effects.Add(new(s.Start, s.End, t =>
        {
            var k = (t - s.Start) / s.Length - 0.45;
            var at = new Vector3((float)(over.X + way * k * 110), (float)(6.5 + 60 * k * k), (float)over.Y - 1);
            Add(_box.Plane, Matrix4x4.CreateRotationZ((float)(way * 1.1 * k) * way) * Matrix4x4.CreateRotationY(way > 0 ? 0 : MathF.PI) * Matrix4x4.CreateTranslation(at), new(0.42f, 0.46f, 0.42f));
        }));
        Hear(s.Start + Math.Max(0, s.Length * 0.45 - 1.05), Effect.Plane, 0.7, over);
        if (!attack) return;
        var hit = s.Start + s.Length * 0.45;
        for (var i = 0; i < 14; i++) { var p = over + new Vec2(way * (i - 9) * 0.8, Any(-0.6, 0.6)); Dust(hit - 0.45 + i * 0.045, p, 1.1, 0.8); Round(hit - 0.5 + i * 0.045, Ground(p + new Vec2(-way * 14, 0), 7), Ground(p, 0)); }
        Blast(hit + 0.15, over, 2.6);
        Blast(hit + 0.3, Near(over, 2), 2);
    }

    // ======================================================================== The camera

    private const double Tick = 0.05;
    private Vector3[] _eye = [], _look = [];

    /// <summary>The way the player looks across the table.</summary>
    private double Ahead => _side == 0 ? -Math.PI / 2 : Math.PI / 2;

    private (Vector3 Eye, Vector3 Look) Seen(Vec2 at, double distance, double turn, double pitch, double up = 0.6)
    {
        var look = Ground(at, up);
        var back = Vec2.FromAngle(Ahead + turn + Math.PI, distance * Math.Cos(pitch));
        return (look + new Vector3((float)back.X, (float)(distance * Math.Sin(pitch)), (float)back.Y), look);
    }

    private (Vector3 Eye, Vector3 Look) WholeTable(double turn = 0) => Seen(new(_width / 2, _height / 2 - Math.Sin(Ahead) * -2), Math.Max(_width * 0.86, _height * 1.2) + 8, turn, 0.82);

    /// <summary>Plans where the camera is in every shot.</summary>
    private void PlanCamera()
    {
        static double Between(double a, double b) { var d = (b - a) % (2 * Math.PI); return d > Math.PI ? d - 2 * Math.PI : d < -Math.PI ? d + 2 * Math.PI : d; }
        var n = (int)(Length / Tick) + 2;
        (_eye, _look) = (new Vector3[n], new Vector3[n]);
        var shot = 0;
        var (eye, look) = WholeTable(-0.5);
        Vector3 eyeSpeed = default, lookSpeed = default;
        (Vector3 Eye, Vector3 Look) wanted = (eye, look);
        for (var i = 0; i < n; i++)
        {
            while (shot + 1 < _shots.Count && _shots[shot].End <= i * Tick) shot++;
            if (_shots.Count == 0) { (_eye[i], _look[i]) = (eye, look); continue; }
            var s = _shots[shot];
            var (old, now) = (Before(s.Index), _moments[s.Index].Units);
            Vec2? At(int u) => u < 0 ? null : now[u].OnTable ? Spot(now[u]) : old[u].OnTable ? Spot(old[u]) : null;
            if (_moments[s.Index].Turn == 0) wanted = WholeTable(-0.5 + 0.9 * i * Tick / Math.Max(1, _shots.Last(x => _moments[x.Index].Turn == 0).End));
            else if (s.Act is Act.Title or Act.End) wanted = WholeTable(s.Act == Act.End ? 0.1 * (i * Tick - s.Start) : 0.12);
            else if (At(s.Actor) is { } a && At(s.Target) is { } b && a.DistanceTo(b) > 1)
            {
                // From behind one of the two, a little to the side, whichever keeps the player's own edge in front
                var line = (b - a).Angle;
                if (Math.Abs(Between(Ahead, line)) > Math.PI / 2) line += Math.PI;
                var turn = Math.Clamp(Between(Ahead, line), -0.9, 0.9);
                turn += turn > 0 ? -0.38 : 0.38;
                wanted = Seen((a + b) * 0.5, Math.Clamp(a.DistanceTo(b) * 0.85 + 7, 11, 44), turn, 0.5);
            }
            else if ((At(s.Actor) ?? At(s.Target)) is { } only)
            {
                var before = s.Actor >= 0 && old[s.Actor].OnTable ? Spot(old[s.Actor]) : only;
                wanted = Seen((only + before) * 0.5, 11.5 + before.DistanceTo(only) * 0.5 + (s.Actor >= 0 ? _units[s.Actor].Radius : 0), 0.22 * Math.Sin(s.Index * 0.7), 0.52);
            }
            // Swing over smoothly, as if on a crane
            for (var step = 0; step < 5; step++)
            {
                const float dt = (float)Tick / 5, stiff = 3.1f;
                lookSpeed += ((wanted.Look - look) * stiff * stiff - lookSpeed * 2 * stiff) * dt; look += lookSpeed * dt;
                eyeSpeed += ((wanted.Eye - eye) * stiff * stiff - eyeSpeed * 2 * stiff) * dt; eye += eyeSpeed * dt;
            }
            (_eye[i], _look[i]) = (eye, look);
        }
    }

    /// <summary>What the viewer adds with the mouse: turned, tilted, nearer or moved aside.</summary>
    public double Turned, Tilted, Nearer = 1;
    /// <summary>How far the view was moved aside, in inches.</summary>
    public Vector2 Moved;

    /// <summary>The view at a moment, with what the viewer added to it.</summary>
    private View See(double t, Camera camera)
    {
        Vector3 eye, look;
        if (camera == Camera.Table || _eye.Length == 0) (eye, look) = WholeTable();
        else
        {
            var x = Math.Clamp(t / Tick, 0, _eye.Length - 1.001);
            var i = (int)x;
            (eye, look) = (Mix(_eye[i], _eye[i + 1], x - i), Mix(_look[i], _look[i + 1], x - i));
        }
        var back = eye - look;
        double distance = back.Length() * Nearer, yaw = Math.Atan2(back.Z, back.X) + Turned, pitch = Math.Clamp(Math.Asin(back.Y / back.Length()) + Tilted, 0.08, 1.5);
        look += new Vector3((float)(-Math.Sin(yaw) * Moved.X - Math.Cos(yaw) * Moved.Y), 0, (float)(Math.Cos(yaw) * Moved.X - Math.Sin(yaw) * Moved.Y));
        eye = look + new Vector3((float)(Math.Cos(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), (float)(Math.Sin(yaw) * Math.Cos(pitch))) * (float)distance;
        // Never in the ground
        eye.Y = Math.Max(eye.Y, Ground(new(eye.X, eye.Z), 1.5).Y);
        return new() { Eye = eye, Look = look, TableWidth = (float)_width, TableHeight = (float)_height, Sun = _sky.Sun, SunColour = _sky.SunColour, SkyLight = _sky.SkyLight, GroundLight = _sky.GroundLight, Fog = _sky.Fog, Zenith = _sky.Zenith, FogFrom = _sky.FogFrom, FogTo = _sky.FogTo };
    }
}
