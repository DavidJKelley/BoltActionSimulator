using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BoltAction.App;

/// <summary>
/// The animated picture shown while the game loads: a tank battle at dusk in the Helm frame. Everything is a function of
/// <see cref="Time"/>, so the same moment always looks the same. The pictures in Splash were rendered for this game.
/// </summary>
public sealed class SplashView : FrameworkElement
{
    /// <summary>The size it is drawn in.</summary>
    public const double FullWidth = 1160, FullHeight = 700;
    private const double ArtWidth = 1440, ArtHeight = 720;
    private static readonly Rect Art = new(12, 48, 1136, 568);
    private static readonly Point Muzzle = new(0.6672 * ArtWidth + 8, 0.3836 * ArtHeight);
    private static readonly double[] Shots = [1.3, 4.1, 7.6, 10.2];

    private readonly BitmapSource _scene = Picture("scene.jpg"), _flash = Picture("flash.jpg"), _tank = Picture("tank.png"), _far = Picture("far.png"),
        _smoke = Picture("smoke.png"), _soot = Picture("soot.png"), _dust = Picture("dust.png"), _fire = Picture("fire.png");
    private readonly Dictionary<Color, Brush> _brushes = [];
    private DrawingContext _dc = null!;

    // The theme's colours. This window has a thread of its own, so it cannot share the application's resources.
    private static readonly Color Void = Hex("#07090D"), Hull = Hex("#0E121A"), Track = Hex("#1C2432"), Line = Hex("#263042"), Ink = Hex("#E7ECF5"), Dim = Hex("#8A94A8"),
        Amber = Hex("#FFA94D"), Cyan = Hex("#5CCFEA"), CyanDeep = Hex("#2B6577"), Violet = Hex("#A897FF"), Rose = Hex("#FF7385"), Sand = Hex("#E8C48A");

    /// <summary>Seconds since the picture appeared.</summary>
    public double Time { get; set; }
    /// <summary>What is being loaded, and how much of it is done, from 0 to 1.</summary>
    public string Status { get; set; } = "Starting";
    /// <summary>How much has been loaded, from 0 to 1.</summary>
    public double Progress { get; set; }
    /// <summary>1 shows the picture, 0 leaves it dark.</summary>
    public double Light { get; set; } = 1;
    private double _bar;
    private readonly bool _framed;

    /// <param name="framed">Without the frame only the battle is shown, for a window with a frame of its own.</param>
    public SplashView(bool framed = true)
    {
        _framed = framed;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        (Width, Height) = framed ? (FullWidth, FullHeight) : (Art.Width, Art.Height);
    }

    private static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    /// <summary>A picture that is built into the program.</summary>
    internal static BitmapSource Picture(string name)
    {
        using var stream = Application.GetResourceStream(new Uri($"/BoltActionGame;component/Splash/{name}", UriKind.Relative))!.Stream;
        var b = new BitmapImage();
        b.BeginInit();
        (b.CacheOption, b.StreamSource) = (BitmapCacheOption.OnLoad, stream);
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// <summary>Makes a brush unchangeable, which draws faster.</summary>
    internal static T Frozen<T>(T brush) where T : Freezable
    {
        brush.Freeze();
        return brush;
    }

    private Brush Solid(Color c)
    {
        if (_brushes.TryGetValue(c, out var b)) return b;
        b = new SolidColorBrush(c);
        b.Freeze();
        return _brushes[c] = b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        _dc = dc;
        if (!_framed) dc.PushTransform(new TranslateTransform(-Art.X, -Art.Y));
        else dc.DrawRectangle(Solid(Void), null, new(0, 0, FullWidth, FullHeight));
        dc.PushClip(new RectangleGeometry(Art));
        Battle();
        Title();
        if (Light < 1) dc.DrawRectangle(Solid(Color.FromArgb((byte)(255 * (1 - Math.Clamp(Light, 0, 1))), Void.R, Void.G, Void.B)), null, Art);
        dc.Pop();
        if (_framed) Frame();
        else dc.Pop();
    }

    // ======================================================================== The battle

    private static double Noise(double n) => Math.Abs(Math.Sin(n * 127.1 + 311.7) * 43758.5453) % 1;
    private static double Ease(double a, double b, double x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>How long ago the last of a list of moments was; after the list they come every few seconds.</summary>
    private double Since(double[] moments)
    {
        var last = moments[^1];
        if (Time >= last) return (Time - last) % 3.7;
        return moments.Where(m => m <= Time).Select(m => Time - m).DefaultIfEmpty(99).Min();
    }

    private void Battle()
    {
        var shot = Since(Shots);
        // The ground shakes with every shot, while the camera moves in slowly
        var shake = 7 * Math.Exp(-shot * 5);
        var scale = Art.Width / ArtWidth * (1.035 + 0.075 * (1 - Math.Exp(-Time / 9)));
        var m = new Matrix();
        m.Translate(-ArtWidth * 0.52, -ArtHeight * 0.5);
        m.Scale(scale, scale);
        m.Translate(Art.X + Art.Width * 0.52 + shake * Math.Sin(shot * 61) * scale, Art.Y + Art.Height / 2 + shake * Math.Cos(shot * 47) * scale * 0.7);
        _dc.PushTransform(new MatrixTransform(m));

        var all = new Rect(0, 0, ArtWidth, ArtHeight);
        _dc.DrawImage(_scene, all);
        Planes();
        Column(1062, 462, 1.1, 40);
        Column(120, 478, 0.7, 7);
        Explosions();
        Tracers();
        FarTanks();
        _dc.DrawImage(_tank, all); // what is behind the tank stays behind it

        // The muzzle flash lights up the whole picture for a moment
        var flash = shot < 0.03 ? shot / 0.03 : Math.Exp(-(shot - 0.03) * 9);
        if (flash > 0.01)
        {
            _dc.PushOpacity(Math.Min(1, flash * 1.1));
            _dc.DrawImage(_flash, all);
            _dc.Pop();
        }
        Muzzleblast(shot, flash);
        Exhaust();
        Mist();
        Embers();
        _dc.Pop();
    }

    private void Puff(BitmapSource picture, double x, double y, double size, double opacity, double turn)
    {
        if (opacity <= 0.004 || size <= 0) return;
        var m = new Matrix();
        m.Rotate(turn);
        m.Translate(x, y);
        _dc.PushTransform(new MatrixTransform(m));
        _dc.PushOpacity(Math.Min(1, opacity));
        _dc.DrawImage(picture, new(-size / 2, -size / 2, size, size));
        _dc.Pop();
        _dc.Pop();
    }

    private void Glow(double x, double y, double radius, Color c, double strength)
    {
        if (strength <= 0.004) return;
        var b = new RadialGradientBrush(Color.FromArgb((byte)(255 * Math.Min(1, strength)), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        b.Freeze();
        _dc.DrawEllipse(b, null, new(x, y), radius, radius);
    }

    /// <summary>A fire far away, with a column of smoke leaning in the wind.</summary>
    private void Column(double x, double y, double size, int seed)
    {
        const double life = 11;
        const int count = 26;
        Glow(x, y - 8 * size, 105 * size, Hex("#FF7A1E"), 0.42 + 0.12 * Math.Sin(Time * 11 + seed) * Math.Sin(Time * 7.3));
        for (var i = 0; i < count; i++)
        {
            var age = ((Time + 40 + i * life / count) % life) / life;
            var n = Noise(i + seed);
            Puff(_soot, x - (95 * age * age + 14 * Math.Sin(age * 5 + n * 6)) * size, y - (250 * Math.Pow(age, 0.8) + 6) * size, (34 + 150 * age) * size, 0.8 * Ease(0, 0.07, age) * (1 - Ease(0.35, 1, age)), n * 360 + age * 40);
        }
        for (var i = 0; i < 7; i++)
        {
            var age = (Time * 1.5 + i / 7.0) % 1;
            Puff(_fire, x + (Noise(i * 3 + seed) - 0.5) * 34 * size, y - 44 * age * size, (30 * (1 - age) + 14) * size, 0.85 * Ease(0, 0.15, age) * (1 - age), Noise(i + seed) * 360);
        }
    }

    /// <summary>Shells land along the horizon.</summary>
    private void Explosions()
    {
        for (var i = 0; i < 4; i++)
        {
            const double every = 5.2;
            var clock = Time + 60 - i * 1.3 - 0.45;
            var (round, age) = (Math.Floor(clock / every), clock % every);
            var n = Noise(round * 7 + i);
            var x = new[] { 40.0, 1050, 250, 1400 }[i] + n * 110;
            var size = 0.75 + 0.4 * Noise(round * 3 + i + 9);
            Glow(x, 470, 210 * size, Hex("#FFB45A"), 0.95 * Math.Exp(-age * 7));
            for (var k = 0; k < 9; k++)
            {
                var a = (k - 4) * 0.17 + (Noise(k + round) - 0.5) * 0.12;
                var rise = (95 + 70 * Noise(k * 5 + round)) * (1 - Math.Exp(-age * 2.6)) * size;
                Puff(k % 3 == 0 ? _soot : _dust, x + Math.Sin(a) * rise - age * 9, 478 - Math.Cos(a) * rise + age * age * 3, (26 + 58 * (1 - Math.Exp(-age * 1.5))) * size, 0.85 * (1 - Ease(0.7, 3.6, age)), k * 47);
            }
            for (var k = 0; k < 4; k++) Puff(_fire, x + (Noise(k + round * 2) - 0.5) * 26, 468 - age * 90 - k * 6, 62 * size, 1 - Ease(0.05, 0.4, age), k * 80);
        }
    }

    /// <summary>Bursts of tracers over the field.</summary>
    private void Tracers()
    {
        for (var i = 0; i < 5; i++)
        {
            var clock = Time + 30 + i * 0.83;
            var (burst, age) = (Math.Floor(clock / 2.9), clock % 2.9);
            if (Noise(burst * 5 + i) < 0.25) continue;
            var left = Noise(burst + i * 3) < 0.4;
            double y0 = 462 - 12 * Noise(burst * 2 + i), slope = -0.02 - 0.1 * Noise(burst * 9 + i);
            for (var k = 0; k < 6; k++)
            {
                var d = (age - k * 0.075) * 1500;
                if (d is < 0 or > 1700) continue;
                Point At(double s) => new(left ? -60 + s : ArtWidth + 60 - s, y0 + slope * s + s * s * 0.000025);
                var pen = new Pen(Solid(left ? Hex("#FFD9A0") : Hex("#FF8A5C")), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                _dc.DrawLine(pen, At(d), At(d + 46));
            }
        }
    }

    /// <summary>The rest of the platoon comes up behind.</summary>
    private void FarTanks()
    {
        foreach (var (x0, y, size, speed, seed) in new[] { (118.0, 474.0, 0.17, 5.0, 3), (-90, 488, 0.29, 8, 8) })
        {
            var x = x0 + speed * Time;
            double w = ArtWidth * size, h = ArtHeight * size;
            for (var i = 0; i < 6; i++)
            {
                var age = (Time * 0.45 + i / 6.0) % 1;
                Puff(_dust, x + w * 0.24 - age * 70 * size * 4, y - 6 - age * 60 * size * 3, (18 + 60 * age) * size * 4.2, 0.5 * Ease(0, 0.1, age) * (1 - age), i * 60);
            }
            _dc.PushOpacity(0.86);
            _dc.DrawImage(_far, new(x, y - h * 0.81 + 0.7 * Math.Sin(Time * 9 + seed), w, h));
            _dc.Pop();
            var shot = (Time + seed * 0.9) % 5.6;
            Glow(x + w * 0.668, y - h * 0.427, 46 * size * 4, Hex("#FFC070"), Math.Exp(-shot * 9));
            if (shot < 0.12) Puff(_fire, x + w * 0.685, y - h * 0.43, 46 * size * 4, 1, seed * 50);
        }
    }

    /// <summary>Three aircraft that cross the sky.</summary>
    private void Planes()
    {
        var x = 660 + Time * 62;
        for (var i = 0; i < 3; i++)
        {
            var (px, py, s) = (x - new[] { 0, 62, 88 }[i], 165 - x * 0.05 + new[] { 0, 30, -26 }[i] + 2 * Math.Sin(Time * 1.4 + i), 1.0 - i * 0.08);
            if (px is < -80 or > ArtWidth + 80) continue;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                Point P(double u, double v) => new(px + u * s, py + v * s);
                c.BeginFigure(P(20, 0), true, true);
                c.PolyLineTo([P(12, -2.6), P(7, -3), P(-3, -25), P(-8, -25), P(-4, -2.6), P(-15, -1.4), P(-19, -8), P(-22, -8), P(-20.5, 0), P(-22, 7), P(-19, 7), P(-15, 1.4), P(-4, 2.6), P(-6, 19), P(-1, 19), P(7, 3), P(12, 2.6)], true, true);
            }
            g.Freeze();
            _dc.DrawGeometry(Solid(Color.FromArgb(225, 38, 24, 32)), null, g);
        }
    }

    /// <summary>The tank's shot: the flash and the smoke that rolls out of the muzzle.</summary>
    private void Muzzleblast(double shot, double flash)
    {
        var (x, y) = (Muzzle.X, Muzzle.Y);
        Glow(x + 20, y, 420, Hex("#FFAA4A"), 0.75 * flash);
        // Smoke rolls out of the muzzle and drifts away
        if (shot < 3.7)
            for (var i = 0; i < 16; i++)
            {
                var n = Noise(i * 11);
                var a = i < 9 ? -0.05 + (n - 0.5) * 0.7 : (i % 2 == 0 ? -1.9 : 1.7) + (n - 0.5) * 0.8;
                var reach = (i < 9 ? 60 + 170 * Noise(i * 5) : 40 + 70 * n) * (1 - Math.Exp(-shot * 4.5));
                Puff(_smoke, x + Math.Cos(a) * reach - shot * 26, y + Math.Sin(a) * reach - shot * 17, 46 + 175 * (1 - Math.Exp(-shot * 1.4)), 0.62 * Ease(0, 0.05, shot) * (1 - Ease(0.5, 3.4, shot)), n * 360 + shot * 14);
            }
        if (shot < 0.3)
        {
            var fade = 1 - Ease(0.06, 0.3, shot);
            var grow = 0.55 + 0.45 * Ease(0, 0.07, shot);
            foreach (var side in new[] { -1, 1 })
                for (var i = 0; i < 6; i++) Puff(_fire, x - 26 - i * 9, y + side * (12 + i * 13) * grow, (112 - i * 13) * grow, fade * 0.9, i * 50 + side * 20);
            for (var i = 0; i < 9; i++) Puff(_fire, x + 6 + i * 17 * grow, y + 2 + (Noise(i) - 0.5) * 26, (190 - i * 15) * grow, fade, i * 73);
            Glow(x + 12, y, 110 * grow, Hex("#FFF4D0"), fade);
        }
        // Sparks
        if (shot < 1)
            for (var i = 0; i < 26; i++)
            {
                double a = (Noise(i * 2.3) - 0.5) * 1.5, v = 260 + 520 * Noise(i * 7.7), d = v * (1 - Math.Exp(-shot * 2.6)) / 2.6 + 30;
                var p = new Point(x + Math.Cos(a) * d, y + Math.Sin(a) * d + 150 * shot * shot);
                _dc.DrawEllipse(Solid(Color.FromArgb((byte)(255 * (1 - Ease(0.35, 1, shot))), 255, 205, 120)), null, p, 1.7, 1.7);
            }
        // Dust jumps up under the gun
        if (shot < 3)
            for (var i = 0; i < 9; i++)
                Puff(_dust, 620 + i * 62 - shot * 18, 585 - 34 * (1 - Math.Exp(-shot * 3)) * (0.6 + Noise(i)), 90 + 95 * (1 - Math.Exp(-shot * 2)), 0.4 * Ease(0, 0.12, shot) * (1 - Ease(0.5, 2.8, shot)), i * 40);
    }

    private void Exhaust()
    {
        for (var i = 0; i < 9; i++)
        {
            var age = (Time * 0.42 + i / 9.0) % 1;
            Puff(_smoke, 348 - 95 * age, 398 - 85 * age, 20 + 95 * age, 0.3 * Ease(0, 0.12, age) * (1 - age), i * 41 + age * 60);
        }
    }

    /// <summary>Battle smoke drifts over the ground in front.</summary>
    private void Mist()
    {
        for (var i = 0; i < 8; i++)
        {
            var x = ArtWidth + 260 - (Time * (20 + 9 * Noise(i)) + i * 245) % (ArtWidth + 520);
            Puff(_smoke, x, 640 + 55 * Noise(i * 3), 420 + 160 * Noise(i * 5), 0.15, i * 70 + Time * 2);
        }
    }

    private void Embers()
    {
        for (var i = 0; i < 64; i++)
        {
            double n = Noise(i * 1.7), depth = 0.4 + Noise(i * 4.1), life = 4 + 4 * n, age = (Time + 20 + i * 0.77) % life / life;
            var x = 1500 - Noise(i * 9.3 + Math.Floor((Time + 20 + i * 0.77) / life)) * 1500 - age * 190 * depth + 14 * Math.Sin(Time * 2 + i);
            var y = 740 - age * 640 * depth * (0.5 + n);
            var glow = Ease(0, 0.1, age) * (1 - Ease(0.6, 1, age)) * (0.65 + 0.35 * Math.Sin(Time * 9 + i * 2));
            _dc.DrawEllipse(Solid(Color.FromArgb((byte)(8 * Math.Floor(28 * glow)), 255, 158, 66)), null, new(x, y), 1.7 * depth, 1.7 * depth);
        }
    }

    // ======================================================================== The frame

    private FormattedText Text(string s, double size, Color c, FontWeight weight, bool display = false) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(display ? "Segoe UI Variable Display, Segoe UI" : "Segoe UI Variable Text, Segoe UI"),
            FontStyles.Normal, weight, FontStretches.Normal), size, Solid(c), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Spaced(string s, double x, double y, double size, Color c, FontWeight weight, double gap)
    {
        foreach (var letter in s)
        {
            var t = Text(letter.ToString(), size, c, weight, true);
            _dc.DrawText(t, new(x, y));
            x += t.WidthIncludingTrailingWhitespace + gap;
        }
    }

    private void Title()
    {
        _dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(200, 7, 9, 13), Color.FromArgb(0, 7, 9, 13)), null, new(Art.X + 130, Art.Y + 50), 560, 270);
        var show = Ease(0.35, 1.3, Time);
        _dc.PushOpacity(show);
        double x = Art.X + 34 - 18 * (1 - show), y = Art.Y + 26;
        Pill(Amber, x, y + 9, 7, 82, 3.5);
        Spaced("BOLT ACTION", x + 22, y - 6, 52, Ink, FontWeights.Bold, 3.5);
        Spaced("BATTLE SIMULATOR", x + 25, y + 63, 19, Amber, FontWeights.SemiBold, 7.2);
        _dc.Pop();
    }

    private void Pill(Color c, double x, double y, double w, double h, double r) => _dc.DrawRoundedRectangle(Solid(c), null, new(x, y, w, h), r, r);

    /// <summary>The panel with the title, with one round corner.</summary>
    private void Tab(Color c, double x, double y, double w, double h, double r)
    {
        var g = new StreamGeometry();
        using (var d = g.Open())
        {
            d.BeginFigure(new(x, y), true, true);
            d.LineTo(new(x + w - r, y), true, false);
            d.ArcTo(new(x + w, y + r), new(r, r), 0, false, SweepDirection.Clockwise, true, false);
            d.LineTo(new(x + w, y + h - r), true, false);
            d.ArcTo(new(x + w - r, y + h), new(r, r), 0, false, SweepDirection.Clockwise, true, false);
            d.LineTo(new(x, y + h), true, false);
        }
        _dc.DrawGeometry(Solid(c), null, g);
    }

    private void Frame()
    {
        // The title bar, the pills and the strip along the bottom are those of every other window
        Tab(Amber, 0, 11, 78, 26, 13);
        var bolt = Text("BOLT", 11.5, Void, FontWeights.Bold);
        _dc.DrawText(bolt, new(64 - bolt.Width, 24 - bolt.Height / 2));
        Tab(Sand, 82, 11, 10, 26, 5);
        var title = Text("Bolt Action battle simulator", 14, Ink, FontWeights.Normal, true);
        _dc.DrawText(title, new(106, 24 - title.Height / 2));
        var x = FullWidth - 134;
        foreach (var (c, w) in new[] { (Cyan, 58), (Violet, 14), (Sand, 30), (Rose, 8) }) { Pill(c, x, 21, w, 6, 3); x += w + 4; }

        // Corners around the picture
        var line = new Pen(Solid(Line), 1);
        _dc.DrawRectangle(null, line, new(Art.X - 0.5, Art.Y - 0.5, Art.Width + 1, Art.Height + 1));
        const double arm = 30;
        foreach (var (cx, cy, dx, dy, c) in new[] { (Art.Left, Art.Top, 1, 1, Amber), (Art.Right, Art.Top, -1, 1, Cyan), (Art.Left, Art.Bottom, 1, -1, Cyan), (Art.Right, Art.Bottom, -1, -1, Amber) })
        {
            _dc.DrawRectangle(Solid(c), null, new(new Point(cx - dx * 2, cy - dy * 2), new Point(cx + dx * arm, cy + dy)));
            _dc.DrawRectangle(Solid(c), null, new(new Point(cx - dx * 2, cy - dy * 2), new Point(cx + dx, cy + dy * arm)));
        }

        // Loading
        _dc.DrawRectangle(Solid(Hull), line, new(12.5, 628.5, FullWidth - 25, 52));
        Tab(Cyan, 13, 637, 86, 22, 11);
        var tag = Text("LOADING", 10.5, Void, FontWeights.Bold);
        _dc.DrawText(tag, new(53 - tag.Width / 2, 648 - tag.Height / 2));
        var status = Text(Status, 13, Ink, FontWeights.Normal);
        _dc.DrawText(status, new(112, 648 - status.Height / 2));
        _bar += (Math.Clamp(Progress, 0, 1) - _bar) * 0.12;
        if (Progress >= 1 && _bar > 0.995) _bar = 1;
        var percent = Text($"{_bar * 100:0}%", 13, Dim, FontWeights.SemiBold);
        _dc.DrawText(percent, new(FullWidth - 26 - percent.Width, 648 - percent.Height / 2));
        Pill(Track, 24, 667, FullWidth - 48, 6, 3);
        if (_bar > 0.006) Pill(Amber, 24, 667, (FullWidth - 48) * _bar, 6, 3);

        const double bottom = FullHeight - 5;
        foreach (var (c, from, to) in new[] { (Amber, 0.0, 96.0), (CyanDeep, 100, FullWidth - 194), (Violet, FullWidth - 190, FullWidth - 154), (Sand, FullWidth - 150, FullWidth) })
            _dc.DrawRectangle(Solid(c), null, new(from, bottom, to - from, 5));
        _dc.DrawRectangle(null, line, new(0.5, 0.5, FullWidth - 1, FullHeight - 1));
    }
}
