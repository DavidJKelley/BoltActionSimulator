using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoltAction.Core;
using UnitOrder = BoltAction.Core.Order;

namespace BoltAction.App.Film;

/// <summary>Draws the units, the effects, the titles and the map of the film.</summary>
public sealed partial class GameFilm
{
    private readonly Gpu _gpu = new();
    private readonly ModelBox _box = new();
    private readonly Dictionary<Mesh, List<Instance>> _copies = [];
    private readonly List<Sprite> _sprites = [];
    private readonly List<(Mesh Mesh, Matrix4x4 At, Vector3 Tint)> _country = [];
    private readonly List<(Mesh Whole, Mesh Ruin, Terrain Piece)> _houses = [];
    private readonly Dictionary<Terrain, (Machine Model, Vec2 At, double Facing, Vector3 Paint)> _wrecks = [];
    private Mesh _ground = null!;
    private double _width, _height;
    private Terrain[] _hills = [], _water = [];
    private View _sky = new();

    private static Vector3 Rgb(string c) => new(Convert.ToInt32(c[1..3], 16) / 255f, Convert.ToInt32(c[3..5], 16) / 255f, Convert.ToInt32(c[5..7], 16) / 255f);
    private static Matrix4x4 Stand(Vector3 at, double facing, float size = 1) => Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY((float)-facing) * Matrix4x4.CreateTranslation(at);
    private void Add(Mesh mesh, in Matrix4x4 at, Vector3 tint, float glow = 0) => (CollectionsMarshal.GetValueRefOrAddDefault(_copies, mesh, out _) ??= []).Add(new(at, tint, glow));

    // ======================================================================== The country

    private double High(Vec2 p)
    {
        var y = 0.0;
        foreach (var h in _hills) if (h.Contains(p)) { var d = Math.Min(1, Geo.ClosestOnEdge(h.Shape, p).DistanceTo(p) / 4); y = Math.Max(y, 2.4 * d * d * (3 - 2 * d)); }
        foreach (var w in _water) if (w.Contains(p)) y = Math.Min(y, -0.35 * Math.Min(1, Geo.ClosestOnEdge(w.Shape, p).DistanceTo(p) / 0.8));
        // Beyond the table the land rises gently
        var outside = Math.Max(Math.Max(-p.X, p.X - _width), Math.Max(-p.Y, p.Y - _height));
        if (outside > 3) { var k = Math.Min(1, (outside - 3) / 60); y += k * (5 + 5 * Math.Sin(p.X * 0.043 + 1.3) * Math.Cos(p.Y * 0.037) + 3 * Math.Sin(p.X * 0.021 - p.Y * 0.03)); }
        return y;
    }
    private Vector3 Ground(Vec2 p, double up) => new((float)p.X, (float)(High(p) + up), (float)p.Y);

    private static byte[] Pixels(BitmapSource b, int width, int height)
    {
        var from = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0);
        var small = new TransformedBitmap(from, new ScaleTransform(width / (double)from.PixelWidth, height / (double)from.PixelHeight));
        var px = new byte[width * height * 4];
        small.CopyPixels(new Int32Rect(0, 0, Math.Min(width, small.PixelWidth), Math.Min(height, small.PixelHeight)), px, width * 4, 0);
        return px;
    }

    /// <summary>Makes the models of the battlefield: ground, houses, trees and the rest.</summary>
    private void BuildCountry(Battlefield f)
    {
        (_width, _height) = (f.Width, f.Height);
        _hills = [.. f.Terrain.Where(t => t.Type == TerrainType.Hill)];
        _water = [.. f.Terrain.Where(t => t.Type == TerrainType.Water)];
        // The terrain as it was before the first shot
        var kinds = f.Terrain.ToDictionary(t => t, t => t.Type);
        foreach (var t in _moments.SelectMany(m => m.Terrain).Reverse()) kinds[t.Piece] = t.Type;
        var map = MapPainter.Ground(f.Map) is not null ? f.Map : "Grassland";
        var colours = MapPainter.Colours(map);
        var picture = MapPainter.Ground(map) ?? throw new InvalidOperationException("The pictures of the ground are missing from Data\\Maps.");
        var wasWreck = new HashSet<Terrain>(_moments.Length > 0 ? _moments[0].Terrain.Where(t => t.Type == TerrainType.Wreck).Select(t => t.Piece) : []);
        var plain = new Battlefield { Name = f.Name, Width = f.Width, Height = f.Height, Map = map, Zones = f.Zones, Scenario = f.Scenario, Terrain = [.. kinds.Where(k => k.Value != TerrainType.Smoke && (k.Value != TerrainType.Wreck || wasWreck.Contains(k.Key))).Select(k => new Terrain { Name = k.Key.Name, Type = k.Value, Shape = k.Key.Shape })] };
        const int wide = 2048;
        var tall = (int)(wide * f.Height / f.Width);
        _gpu.SetGround(wide, tall, Pixels(MapPainter.Table(plain, picture, wide / f.Width, 1, flat: true), wide, tall), 1024, 683, Pixels(picture, 1024, 683));
        _gpu.SetPuffs(256, [.. new[] { "smoke.png", "soot.png", "dust.png", "fire.png" }.Select(n => Pixels(SplashView.Picture(n), 256, 256)), Glow()]);

        static byte[] Glow()
        {
            var px = new byte[256 * 256 * 4];
            for (var i = 0; i < 256 * 256; i++) { double x = (i % 256 - 127.5) / 127.5, y = (i / 256 - 127.5) / 127.5; var v = (byte)(255 * Math.Pow(Math.Max(0, 1 - Math.Sqrt(x * x + y * y)), 2)); (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = (v, v, v, v); }
            return px;
        }

        _sky = map switch
        {
            "Desert" => new() { Fog = new(0.86f, 0.77f, 0.62f), Zenith = new(0.40f, 0.56f, 0.72f), SunColour = new(1.12f, 1.02f, 0.84f), GroundLight = new(0.42f, 0.36f, 0.27f) },
            "Snow" => new() { Fog = new(0.80f, 0.85f, 0.90f), Zenith = new(0.55f, 0.65f, 0.76f), SunColour = new(0.80f, 0.78f, 0.74f), SkyLight = new(0.46f, 0.51f, 0.60f), GroundLight = new(0.36f, 0.38f, 0.42f), FogFrom = 55, FogTo = 170 },
            "Autumn" => new() { Fog = new(0.80f, 0.70f, 0.57f), Zenith = new(0.38f, 0.46f, 0.60f), SunColour = new(1.15f, 0.93f, 0.68f), Sun = Vector3.Normalize(new(0.7f, 0.55f, 0.45f)) },
            "Mud" => new() { Fog = new(0.60f, 0.60f, 0.58f), Zenith = new(0.42f, 0.44f, 0.47f), SunColour = new(0.80f, 0.77f, 0.70f), FogFrom = 50, FogTo = 170 },
            "City" => new() { Fog = new(0.64f, 0.63f, 0.62f), Zenith = new(0.38f, 0.42f, 0.50f), SunColour = new(0.95f, 0.88f, 0.76f), FogFrom = 55, FogTo = 180 },
            "Jungle" => new() { Fog = new(0.66f, 0.74f, 0.68f), Zenith = new(0.38f, 0.54f, 0.62f), FogFrom = 50, FogTo = 170 },
            _ => new() { Fog = new(0.74f, 0.79f, 0.82f), Zenith = new(0.30f, 0.47f, 0.70f) }
        };

        _ground = _box.Ground(_width, _height, High);
        var r = new Random(5);
        int Tree() => map switch { "Snow" => 3, "Desert" => 4, "Jungle" => r.Next(3) == 0 ? 4 : r.Next(3), "Steppe" => r.Next(3), _ => r.Next(7) == 0 ? 3 : r.Next(3) };
        void Plant(Vec2 p, double size) => _country.Add((_box.Tree(Tree()), Stand(Ground(p, -0.05), r.NextDouble() * 6.28, (float)size), Leaf(colours.Trees)));
        // Seen from above in the 2D map leaves are darker than in the sun
        Vector3 Leaf(string[] from) => Rgb(from[r.Next(from.Length)]) * (colours.Snow ? 1.5f : 1.3f) * (float)(0.88 + 0.24 * r.NextDouble());

        foreach (var t in plain.Terrain)
        {
            var piece = kinds.Keys.First(k => k.Shape == t.Shape);
            switch (t.Type)
            {
                case TerrainType.Woods: foreach (var p in MapPainter.Spread(t, r, 1.75, 0.5)) Plant(p, 0.85 + 0.4 * r.NextDouble()); break;
                case TerrainType.Rough:
                    foreach (var p in MapPainter.Spread(t, r, 1.5, 0.3))
                        if (r.Next(3) == 0) _country.Add((_box.Rock, Stand(Ground(p, 0), r.NextDouble() * 6, (float)(0.5 + 0.7 * r.NextDouble())), Rgb(colours.Stone))); else _country.Add((_box.Bush, Stand(Ground(p, 0), r.NextDouble() * 6, (float)(0.45 + 0.45 * r.NextDouble())), Leaf(colours.Bushes)));
                    break;
                case TerrainType.Hedge:
                    var spots = MapPainter.Along(t) is { } hedge ? Enumerable.Range(0, Math.Max(2, (int)(hedge.A.DistanceTo(hedge.B) / 0.62)) + 1).Select(i => hedge.A + (hedge.B - hedge.A) * (i / (double)Math.Max(2, (int)(hedge.A.DistanceTo(hedge.B) / 0.62)))) : MapPainter.Spread(t, r, 0.7);
                    foreach (var p in spots) _country.Add((_box.Bush, Matrix4x4.CreateScale(0.95f, (float)(1.25 + 0.3 * r.NextDouble()), 0.95f) * Stand(Ground(p, 0), r.NextDouble() * 6), Leaf(colours.Bushes)));
                    break;
                case TerrainType.Wall: if (MapPainter.Along(t) is { } wall) _country.Add((_box.StoneWall(wall.A, wall.B, wall.Width, colours.Stone, High), Matrix4x4.Identity, Vector3.One)); break;
                case TerrainType.AntiTankObstacle: foreach (var p in MapPainter.Along(t) is { } teeth ? Enumerable.Range(0, Math.Max(2, (int)(teeth.A.DistanceTo(teeth.B) / 1.1))).Select(i => teeth.A + (teeth.B - teeth.A) * ((i + 0.5) / Math.Max(2, (int)(teeth.A.DistanceTo(teeth.B) / 1.1)))) : MapPainter.Spread(t, r, 1.1)) _country.Add((_box.Tooth, Stand(Ground(p, 0), 0), Vector3.One)); break;
                case TerrainType.Building:
                    string[] walls = colours.FlatRoofs ? ["#D9C39C", "#CDB389", "#E0CFAE"] : map == "City" ? ["#9A9186", "#8F7A6A", "#A89C8C"] : map == "Jungle" ? ["#8C7348", "#A1875A"] : ["#C9BFA8", "#B8A88C", "#D3CBB8", "#A9927A"];
                    var area = (t.Box.MaxX - t.Box.MinX) * (t.Box.MaxY - t.Box.MinY);
                    _houses.Add((_box.House(t.Shape, MapPainter.Along(t), walls[r.Next(walls.Length)], colours.Roofs[r.Next(colours.Roofs.Length)], colours.FlatRoofs || map == "City" && r.Next(2) == 0, area > 45 ? 3.4f : 2.5f), _box.Ruin(t.Shape, MapPainter.Spread(t, r, 0.7), r.Next()), piece));
                    break;
                case TerrainType.Ruin: _country.Add((_box.Ruin(t.Shape, MapPainter.Spread(t, r, 0.8), r.Next()), Matrix4x4.Identity, Vector3.One)); break;
            }
        }
        for (var i = 0; i < 300; i++)
        {
            var p = new Vec2(-70 + r.NextDouble() * (_width + 140), -70 + r.NextDouble() * (_height + 140));
            var outside = Math.Max(Math.Max(-p.X, p.X - _width), Math.Max(-p.Y, p.Y - _height));
            var near = (p.Y - _height / 2) * (_side == 0 ? 1 : -1) > _height / 2; // where the camera stands
            if (outside > (near ? 45 : 7) && (Math.Sin(p.X * 0.11) + Math.Cos(p.Y * 0.13 + 1) > 0.1 || r.Next(5) == 0)) Plant(p, 1.1 + 0.8 * r.NextDouble());
        }
        foreach (var o in f.Objectives) _country.Add((_box.Crate, Stand(Ground(o.Position, 0), 0.4), new(1, 0.68f, 0.2f)));

        // Which wreck was whose
        foreach (var t in kinds.Where(k => k.Value == TerrainType.Wreck).Select(k => k.Key))
        {
            var c = Geo.Centroid(t.Shape);
            var i = Array.FindIndex(_units, u => u.IsVehicle && t.Name == u.Name + " wreck" && u.Position.DistanceTo(c) < 0.5);
            if (i >= 0) _wrecks[t] = (_box.Machine(_units[i]), c, _units[i].Facing, new(0.13f, 0.12f, 0.11f));
            else if (MapPainter.Along(t) is { } hull) _wrecks[t] = (_box.Machine(new Unit { Id = "wreck", Name = "Wreck", Type = UnitType.Vehicle, HullLength = hull.A.DistanceTo(hull.B), HullWidth = hull.Width, DamageValue = 6, Drive = Drive.Wheeled }), c, (hull.B - hull.A).Angle, new(0.16f, 0.13f, 0.11f));
        }
        // Every model must exist before the first picture
        foreach (var u in _units) Prepare(u);
        _ = (_box.Base, _box.Ring, _box.Stick, _box.Plane);
    }

    // ======================================================================== Units

    private static readonly Dictionary<string, (Vector3 Coat, Vector3 Paint, Hat Hat)> Dress = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Germany"] = (new(0.44f, 0.48f, 0.41f), new(0.70f, 0.61f, 0.42f), Hat.Helmet), ["United States"] = (new(0.55f, 0.53f, 0.38f), new(0.36f, 0.40f, 0.24f), Hat.Helmet),
        ["Great Britain"] = (new(0.60f, 0.51f, 0.36f), new(0.34f, 0.40f, 0.25f), Hat.Dish), ["British Commonwealth"] = (new(0.70f, 0.60f, 0.42f), new(0.62f, 0.54f, 0.36f), Hat.Dish),
        ["Soviet Union"] = (new(0.62f, 0.55f, 0.36f), new(0.29f, 0.40f, 0.23f), Hat.Helmet), ["Imperial Japan"] = (new(0.68f, 0.58f, 0.36f), new(0.52f, 0.48f, 0.29f), Hat.Helmet),
        ["Italy"] = (new(0.48f, 0.53f, 0.45f), new(0.68f, 0.59f, 0.40f), Hat.Helmet), ["Finland"] = (new(0.54f, 0.57f, 0.58f), new(0.40f, 0.46f, 0.35f), Hat.Helmet),
        ["France"] = (new(0.52f, 0.51f, 0.39f), new(0.42f, 0.45f, 0.30f), Hat.Helmet), ["Belgium"] = (new(0.58f, 0.53f, 0.38f), new(0.42f, 0.44f, 0.30f), Hat.Helmet),
        ["Netherlands"] = (new(0.45f, 0.51f, 0.47f), new(0.40f, 0.44f, 0.32f), Hat.Helmet), ["Greece"] = (new(0.56f, 0.54f, 0.40f), new(0.45f, 0.46f, 0.32f), Hat.Dish), ["Partisans"] = (new(0.45f, 0.38f, 0.31f), new(0.42f, 0.42f, 0.32f), Hat.Cap)
    };
    private static readonly (Vector3 Coat, Vector3 Paint, Hat Hat) Plain = (new(0.54f, 0.52f, 0.38f), new(0.42f, 0.45f, 0.30f), Hat.Helmet);
    private (Vector3 Coat, Vector3 Paint, Hat Hat) DressOf(Unit u) => Dress.GetValueOrDefault(_nations[u.Side], Plain);
    private static readonly Vector3 Own = Rgb("#4DC7E6"), Foe = Rgb("#FF5C74");

    private static Arms Holds(Unit u, Figure f) => f.Weapon switch
    {
        null => Arms.None, { Flamethrower: true } => Arms.Flamer, { Mortar: true } => Arms.Mortar, { MachineGun: true, Fixed: true } => Arms.Tripod, { MachineGun: true } => Arms.MachineGun,
        { Heavy: true } or { ShapedCharge: true } => Arms.Launcher, { Id: "Pistol" } => Arms.Pistol, { Rifle: true } or { Sniper: true } => Arms.Rifle, { Id: "SMG" or "AssaultRifle" } => Arms.Smg, { Id: "AutomaticRifle" } => Arms.MachineGun, _ => Arms.Rifle
    };
    private Hat Wears(Unit u, Figure f) => u.Has(Rules.Medic) ? Hat.Medic : u.IsCommander && f.Leader ? Hat.Cap : DressOf(u).Hat;

    private void Prepare(Unit u)
    {
        if (u.IsVehicle || u.Type == UnitType.Artillery) _box.Machine(u);
        if (u.IsVehicle) return;
        foreach (var f in _moments.SelectMany(m => m.Units[IndexOf(u)].Men.Select(x => x.Man)).Distinct().DefaultIfEmpty(new Figure { Name = "Man" }))
        {
            foreach (var p in Enum.GetValues<Pose>()) _box.Man(p, Wears(u, f), Holds(u, f));
            if (Holds(u, f) is Arms.Tripod or Arms.Mortar) _box.Stand(Holds(u, f));
        }
        if (u.Has(Rules.Cavalry)) { _box.Horse(false); _box.Horse(true); }
        if (u.Has(Rules.Motorcycles) || u.Has(Rules.Bicycles)) _box.Bike(u.Has(Rules.Motorcycles));
    }

    private static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    private static double Turn(double a, double b, double t) { var d = (b - a) % (2 * Math.PI); d = d > Math.PI ? d - 2 * Math.PI : d < -Math.PI ? d + 2 * Math.PI : d; return a + d * t; }

    private Shot At(double t)
    {
        int lo = 0, hi = _shots.Count - 1;
        while (lo < hi) { var m = (lo + hi + 1) / 2; if (_shots[m].Start <= t) lo = m; else hi = m - 1; }
        return _shots[lo];
    }

    /// <summary>Where a unit is at a moment of a shot, for its name on the screen; null when it is not to be seen.</summary>
    private Vector3? Label(int i, Shot s, double t)
    {
        var (a, b) = (Before(s.Index)[i], _moments[s.Index].Units[i]);
        if (!b.OnTable && !(a.OnTable && b.Destroyed)) return null;
        var k = Smooth((t - s.Start) / s.Length);
        var p = !b.OnTable ? Spot(a) : a.OnTable ? Spot(a) + (Spot(b) - Spot(a)) * k : Spot(b);
        return Ground(p, (b.Building ?? a.Building) is not null ? 4.4 : _units[i].IsVehicle ? _box.Machine(_units[i]).Height + 0.7 : 1.9);
    }

    private Vec2 Edge(Vec2 p)
    {
        // Just beyond the nearest edge of the table
        double l = p.X, r = _width - p.X, n = p.Y, f = _height - p.Y, least = Math.Min(Math.Min(l, r), Math.Min(n, f));
        return least == l ? new(-3, p.Y) : least == r ? new(_width + 3, p.Y) : least == n ? new(p.X, -3) : new(p.X, _height + 3);
    }

    /// <summary>Draws a unit at a moment of the film.</summary>
    private void DrawUnit(int i, Shot s, double t)
    {
        var (u, a, b) = (_units[i], Before(s.Index)[i], _moments[s.Index].Units[i]);
        var k = Math.Clamp((t - s.Start) / s.Length, 0, 1);
        var seen = a.OnTable || b.OnTable;
        if (!seen) return;
        var go = Smooth(k);
        var setUp = _moments[s.Index].Turn == 0;
        // Boarding, driving off and coming on
        if (!b.OnTable && !b.Destroyed && k > 0.85) return;
        var start = a.OnTable || a.Place == Place.Aboard ? a.At : setUp ? b.At : Edge(b.At);
        var end = b.OnTable || b.Place == Place.Aboard ? b.At : b.Destroyed ? a.At : Edge(a.At);
        var size = setUp && !a.OnTable ? (float)Math.Sqrt(Smooth(k * 1.6)) : 1f;
        var side = u.Side == _side ? Own : Foe;
        var (body, aim) = (Turn(s.Index > 0 ? _body[s.Index - 1][i] : _body[0][i], _body[s.Index][i], Smooth(k * 3)), Turn(s.Index > 0 ? _aim[s.Index - 1][i] : _aim[0][i], _aim[s.Index][i], Smooth(k * 4.5)));
        if (!a.OnTable) (body, aim) = (_body[s.Index][i], _aim[s.Index][i]);
        var dress = DressOf(u);

        if (u.IsVehicle)
        {
            if (a.OnTable) body = Turn(a.Facing, b.Facing, go);
            var at = start + (end - start) * go;
            var dead = b.Destroyed && k * s.Length > 0.2;
            var paint = dead ? new Vector3(0.13f, 0.12f, 0.11f) : dress.Paint;
            var model = _box.Machine(u);
            // It leans with the ground
            var nose = Ground(at + Vec2.FromAngle(body, u.HullLength * 0.4), 0).Y - Ground(at - Vec2.FromAngle(body, u.HullLength * 0.4), 0).Y;
            var place = Matrix4x4.CreateRotationZ((float)Math.Atan2(nose, u.HullLength * 0.8)) * Stand(Ground(at, start.DistanceTo(end) > 0.5 ? 0.02 * Math.Sin(t * 31) : 0), body, size);
            // A gun that fires throws the vehicle back a little
            if (s.Act == Act.Shoot && s.Actor == i && u.Guns.Any(g => !g.Weapon.MachineGun) && t - s.Start - 0.45 is > 0 and < 0.4 and var kick) place = Matrix4x4.CreateTranslation((float)(-0.22 * Math.Exp(-kick * 9)), 0, 0) * place;
            Add(model.Body, place, paint);
            if (model.Turret is { } turret) Add(turret, Matrix4x4.CreateRotationY((float)-(aim - body)) * Matrix4x4.CreateTranslation(model.Pivot) * place, paint);
            if (!dead) Add(_box.Ring, Matrix4x4.CreateScale((float)(u.HullLength * 0.62)) * Matrix4x4.CreateTranslation(Ground(at, 0.06)), side, 0.45f);
            return;
        }

        if (a.OnTable && a.Building is not null && (b.Building == a.Building || !b.OnTable) || !a.OnTable && b.Building is not null && k > 0.7) return; // inside a house
        var moving = start.DistanceTo(end) > 0.4 && go is > 0.01 and < 0.99;
        var heading = moving && !setUp ? (end - start).Angle : aim;
        var gun = u.Type == UnitType.Artillery;
        if (gun && u.Guns.Count > 0)
        {
            var at = start + (end - start) * go + Vec2.FromAngle(aim, 0.75);
            if (!b.Destroyed || k * s.Length < 0.2) Add(_box.Machine(u).Body, Stand(Ground(at, 0), aim, size), dress.Paint);
            else Add(_box.Machine(u).Body, Matrix4x4.CreateRotationX(0.5f) * Stand(Ground(at, 0), aim), new(0.14f, 0.13f, 0.12f));
        }
        var men = a.OnTable ? a.Men : b.Men;
        var prone = (b.Order ?? a.Order) == UnitOrder.Down && !moving;
        for (var n = 0; n < men.Length; n++)
        {
            var (man, from) = men[n];
            var to = from;
            var alive = false;
            foreach (var x in b.Men) if (ReferenceEquals(x.Man, man)) { alive = !b.Destroyed; to = x.At; break; }
            if (!a.OnTable) from = to - b.At + start; else if (!b.OnTable && !b.Destroyed) to = from - a.At + end;
            if (a.Building is not null) from = Spot(a); // out of the door one by one
            if (b.Building is not null) to = Spot(b);
            var lag = moving ? n * 0.012 : 0;
            var step = Smooth(Math.Clamp(k * (1 + 0.012 * men.Length) - lag, 0, 1));
            var p = from + (to - from) * step;
            if (gun && n == 0) p -= Vec2.FromAngle(aim, 0.35);
            var walked = from.DistanceTo(p) + n * 0.37;
            var arms = Holds(u, man);
            var steady = arms is Arms.Tripod or Arms.Mortar;
            var fires = s.Act == Act.Shoot && s.Actor == i;
            var fights = s.Act == Act.Fight && (s.Actor == i || s.Target == i);
            var pose = moving ? (int)(walked / 0.42) % 2 == 0 ? Pose.StepA : Pose.StepB : prone ? Pose.Prone : steady || gun ? Pose.Kneel : fights ? (int)(t * 4 + n) % 2 == 0 ? Pose.StepA : Pose.Aim
                : fires || b.Order is UnitOrder.Fire or UnitOrder.Ambush or UnitOrder.Advance ? n % 3 == 1 ? Pose.Kneel : Pose.Aim : n % 4 == 3 ? Pose.Kneel : Pose.Stand;
            var face = heading + (moving || fires ? 0 : 0.35 * Math.Sin(n * 2.4 + i));
            var ride = a.Mounted && b.Mounted ? u.Has(Rules.Cavalry) ? 0.5f : 0.05f : 0;
            var foot = Ground(p, moving ? 0.05 * Math.Abs(Math.Sin(walked * 7)) : 0);
            var stand = Stand(foot, face, size);
            Add(_box.Base, Stand(Ground(p, 0), 0, size), man.Leader ? Vector3.Lerp(side, Vector3.One, 0.45f) : side, 0.25f);
            if (ride > 0)
            {
                if (u.Has(Rules.Cavalry)) Add(_box.Horse(moving && (int)(walked / 0.6) % 2 == 0), stand, Vector3.One); else Add(_box.Bike(u.Has(Rules.Motorcycles)), stand, dress.Paint);
                pose = moving ? Pose.Stand : pose == Pose.Prone ? Pose.Stand : pose;
                stand = Matrix4x4.CreateTranslation(0, ride, 0) * stand;
            }
            if (!alive)
            {
                // Hit: he falls over, and is taken off when the next event starts
                var falls = Smooth((t - s.Start - 0.12 - 0.4 * ((n * 0.618) % 1)) / 0.35);
                stand = Matrix4x4.CreateRotationZ((float)(falls * 1.5)) * Matrix4x4.CreateTranslation(0, (float)(falls * 0.12), 0) * stand;
                if (falls > 0) pose = Pose.Stand;
            }
            Add(_box.Man(pose, Wears(u, man), arms), stand, dress.Coat * (float)(0.94 + 0.12 * ((n * 0.37) % 1)));
            if (steady && alive && !moving) Add(_box.Stand(arms), Stand(Ground(p + Vec2.FromAngle(aim, 0.45), 0), aim, size), Vector3.One);
        }
    }

    // ======================================================================== A picture

    /// <summary>Draws the battle at a second of the film as BGRA pixels.</summary>
    public unsafe void Draw(double t, Camera camera, int width, int height, byte* pixels, int stride)
    {
        foreach (var list in _copies.Values) list.Clear();
        _sprites.Clear();
        t = Math.Clamp(t, 0, Math.Max(0, Length - 0.001));
        foreach (var (mesh, at, tint) in _country) Add(mesh, at, tint);
        var view = See(t, camera);
        if (_shots.Count > 0)
        {
            var s = At(t);
            var terrain = _moments[s.Index].Terrain;
            foreach (var (whole, ruin, piece) in _houses)
            {
                var state = terrain.FirstOrDefault(x => x.Piece == piece);
                var fallen = state.Type == TerrainType.Ruin && state.Piece is not null;
                Add(fallen ? ruin : whole, Matrix4x4.Identity, Vector3.One);
                if (state.Burning) for (var i = 0; i < 3; i++) Burn(Geo.Centroid(piece.Shape) + Vec2.FromAngle(i * 2.1, 1.4), 2.6, t + i * 1.7, 2.2);
            }
            foreach (var x in terrain)
            {
                if (x.Type == TerrainType.Smoke) Cloud(x.Piece, t);
                else if (x.Type == TerrainType.Wreck && _wrecks.TryGetValue(x.Piece, out var w))
                {
                    var place = Stand(Ground(w.At, 0), w.Facing);
                    Add(w.Model.Body, place, w.Paint);
                    if (w.Model.Turret is { } turret) Add(turret, Matrix4x4.CreateRotationZ(0.12f) * Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(w.Model.Pivot) * place, w.Paint);
                    Burn(w.At, 0.9, t + w.At.X, 1.5);
                }
            }
            for (var i = 0; i < _units.Length; i++) DrawUnit(i, s, t);
            foreach (var e in _effects)
            {
                if (e.Start > t) break;
                if (e.End > t) e.Draw(t);
            }
            foreach (var i in new[] { s.Actor, s.Target }.Distinct())
                if (i >= 0 && Label(i, s, t) is { } top && !_units[i].IsVehicle && s.Act is not (Act.Title or Act.End))
                    Add(_box.Ring, Matrix4x4.CreateScale((float)(_units[i].Radius + 0.5)) * Matrix4x4.CreateTranslation(Ground(new(top.X, top.Z), 0.08)), i == s.Actor ? new(1, 0.72f, 0.3f) : Foe * 0.6f + new Vector3(0.4f), 0.8f);
        }
        _sprites.Sort((a, b) => Vector3.DistanceSquared(b.At, view.Eye).CompareTo(Vector3.DistanceSquared(a.At, view.Eye)));
        _gpu.Draw(view, width, height, _ground, [.. _copies.Where(c => c.Value.Count > 0).Select(c => (c.Key, c.Value))], _sprites, pixels, stride);
        _last = view;
    }
    private View _last = new();

    private void Burn(Vec2 at, double up, double t, double size)
    {
        for (var i = 0; i < 8; i++)
        {
            var age = (t * 0.17 + i / 8.0) % 1;
            Puff(Ground(at, up) + new Vector3((float)(2.2 * age * age), (float)(4.5 * age), (float)(0.3 * Math.Sin(age * 6 + i))), size * (0.6 + 2 * age), 0.6 * Math.Min(1, age * 6) * (1 - age), 1, i + age);
        }
        for (var i = 0; i < 3; i++) Puff(Ground(at, up) + new Vector3(0.3f * MathF.Sin(i * 2.1f), 0.12f * i, 0.3f * MathF.Cos(i * 2.1f)), size * (0.55 + 0.12 * Math.Sin(t * 11 + i * 2)), 0.85, 3, 0.3 * Math.Sin(t * 5 + i), 0.5);
    }

    private void Cloud(Terrain c, double t)
    {
        var at = Geo.Centroid(c.Shape);
        var r = (c.Box.MaxX - c.Box.MinX) / 2;
        for (var i = 0; i < 34; i++) Puff(Ground(at + Vec2.FromAngle(i * 2.4 + 0.05 * t, r * 0.85 * Math.Sqrt(i / 34.0)), 0.8 + 1.5 * ((i * 0.618) % 1)), r * 0.75, 0.5, 0, i + 0.08 * t);
    }

    // ======================================================================== Words over the picture

    /// <summary>Words do not get smaller than this, where 1 is a picture 720 high. A phone on its side has a very low picture.</summary>
    public static double LeastScale { get; set; }

    /// <summary>Draws names, scores and what happens. The size is that of the picture.</summary>
    public void DrawWords(DrawingContext dc, double t, Camera camera, double width, double height, bool names, double dpi)
    {
        if (_shots.Count == 0) return;
        t = Math.Clamp(t, 0, Length - 0.001);
        var s = At(t);
        var m = _moments[s.Index];
        var view = See(t, camera);
        var matrix = view.Matrix((float)(width / height));
        var k = Math.Max(height / 720, LeastScale);
        var upright = width < height * 1.2;
        var display = (FontFamily)Application.Current.FindResource("DisplayFont");
        FormattedText Text(string text, double size, Brush brush, bool bold = false, double room = 0)
        {
            var f = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(display, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), Math.Abs(size) * k, brush, dpi) { Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 };
            // On an upright phone words get smaller before they are cut off
            if (upright && room > 0 && f.Width > room && size > 0) { var fits = size * Math.Max(0.6, room / f.Width * 0.98); return Text(text, -fits, brush, bold, room); }
            if (room > 0) f.MaxTextWidth = room;
            return f;
        }
        Brush paper = UnitRow.Theme("TextBrush"), dim = UnitRow.Theme("DimBrush"), amber = UnitRow.Theme("AmberBrush"), mine = UnitRow.Theme("CyanBrush"), theirs = UnitRow.Theme("RoseBrush");

        void Name(int i, bool strong)
        {
            if (Label(i, s, t) is not { } top) return;
            var p = Vector4.Transform(new Vector4(top, 1), matrix);
            if (p.W < 0.5f) return;
            var at = new Point((p.X / p.W * 0.5 + 0.5) * width, (0.5 - p.Y / p.W * 0.5) * height);
            if (at.X < -50 || at.Y < -20 || at.X > width + 50 || at.Y > height) return;
            var u = _units[i];
            var scale = (strong ? 1 : 0.62) * k;
            double w = UnitSymbol.Width * scale, h = UnitSymbol.Height * scale;
            var text = strong ? Text(u.Name, 14, Brushes.White, true) : null;
            var all = w + (text is null ? 0 : text.Width + 12 * k);
            at.X -= all / 2;
            if (text is not null) { dc.DrawRoundedRectangle(Shade, null, new Rect(at.X + w / 2, at.Y - h, all - w / 2 + 2 * k, h), 4 * k, 4 * k); dc.DrawText(text, new(at.X + w + 6 * k, at.Y - h / 2 - text.Height / 2)); }
            UnitSymbol.Draw(dc, u.Kind, u.Side == _side, new(at.X, at.Y - h), scale);
        }
        if (s.Act is not (Act.Title or Act.End))
        {
            if (names) for (var i = 0; i < _units.Length; i++) if (i != s.Actor && i != s.Target) Name(i, false);
            if (s.Target >= 0 && s.Target != s.Actor) Name(s.Target, true);
            if (s.Actor >= 0) Name(s.Actor, true);
        }

        // The scores
        var bar = 46 * k;
        dc.DrawRectangle(Shade, null, new Rect(0, 0, width, bar));
        int[] x = m.Scores;
        void Score(int side, bool left)
        {
            var ink = side == _side ? mine : theirs;
            var name = Text(_names[side], 15, ink, true, width * 0.24);
            var score = Text(upright ? $"{x[side * 3]} victory · {x[side * 3 + 1]} kill" : $"Victory points {x[side * 3]}   ·   Kill points {x[side * 3 + 1]}", 11.5, paper, false, width * 0.3);
            dc.DrawRectangle(ink, null, new Rect(left ? 0 : width - 5 * k, 0, 5 * k, bar));
            dc.DrawText(name, new(left ? 18 * k : width - 18 * k - name.Width, 4 * k));
            dc.DrawText(score, new(left ? 18 * k : width - 18 * k - score.Width, 25 * k));
        }
        Score(_side, true);
        Score(1 - _side, false);
        var turn = Text(m.Turn == 0 ? "Set-up" : $"Turn {m.Turn} of {m.LastTurn}", 17, amber, true);
        dc.DrawText(turn, new((width - turn.Width) / 2, bar / 2 - turn.Height / 2));

        // What happens
        var local = t - s.Start;
        if (s.Index == 0 || s.Act is Act.Title or Act.End)
        {
            var fade = s.Act == Act.End && s.Index > 0 ? Rise(local, 0.4, 1.2) : Math.Min(Rise(local, 0, 0.3), 1 - Rise(local, s.Length - 0.4, s.Length));
            dc.PushOpacity(fade);
            var last = s.Act == Act.End && s.Index > 0;
            var big = last ? Text(m.Event.Text.Split(". ")[0].TrimEnd('.') + (m.Event.Text.StartsWith("The game") ? "" : "!"), 46, Brushes.White, true, width * 0.9) : s.Index == 0 ? Text($"{_names[_side]} against {_names[1 - _side]}", 40, Brushes.White, true, width * 0.92) : Text($"Turn {m.Turn}", 58, Brushes.White, true);
            var small = last ? Text($"Victory points {x[_side * 3]} to {x[(1 - _side) * 3]}   ·   Kill points {x[_side * 3 + 1]} to {x[(1 - _side) * 3 + 1]}   ·   Points {x[_side * 3 + 2]} to {x[(1 - _side) * 3 + 2]}", 19, amber, false, width * 0.92) : s.Index == 0 ? Text(_place, 20, amber) : null;
            var top = height * 0.4;
            dc.DrawRectangle(Band, null, new Rect(0, top - 18 * k, width, big.Height + (small?.Height ?? 0) + 40 * k));
            dc.DrawText(big, new((width - big.Width) / 2, top));
            if (small is not null) dc.DrawText(small, new((width - small.Width) / 2, top + big.Height + 4 * k));
            dc.Pop();
        }
        else
        {
            // A long line becomes two on an upright phone
            var words = m.Event.Text;
            var cut = upright && Text(words, 17, Brushes.White).Width > width * 0.86 ? words.LastIndexOf(' ', words.Length * 11 / 20) : -1;
            var text = Text(cut > 0 ? words[..cut] : words, 17, Brushes.White, false, width * 0.86);
            var second = cut > 0 ? Text(words[(cut + 1)..], 17, Brushes.White, false, width * 0.86) : null;
            var wide = Math.Max(text.Width, second?.Width ?? 0);
            var more = second is null ? 0 : 24 * k;
            var box = new Rect((width - wide) / 2 - 16 * k, height - 54 * k - more, wide + 32 * k, 34 * k + more);
            dc.DrawRoundedRectangle(Shade, null, box, 6 * k, 6 * k);
            dc.DrawRectangle(m.Event.Actor is null ? amber : m.Event.Actor.Side == _side ? mine : theirs, null, new Rect(box.X, box.Y + 6 * k, 3 * k, box.Height - 12 * k));
            dc.DrawText(text, new(box.X + 16 * k, box.Y + (box.Height - more) / 2 - text.Height / 2));
            if (second is not null) dc.DrawText(second, new(box.X + 16 * k, box.Y + box.Height - 17 * k - second.Height / 2));
        }
    }
    private static readonly Brush Shade = SplashView.Frozen(new SolidColorBrush(Color.FromArgb(175, 7, 9, 13)));
    private static readonly Brush Band = SplashView.Frozen(new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, 7, 9, 13), 0), new(Color.FromArgb(200, 7, 9, 13), 0.25), new(Color.FromArgb(200, 7, 9, 13), 0.75), new(Color.FromArgb(0, 7, 9, 13), 1) }, 0));
}
