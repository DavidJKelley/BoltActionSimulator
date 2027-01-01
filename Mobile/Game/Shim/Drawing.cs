using System.Collections.Concurrent;
using System.Text;
using BoltAction.Mobile;

namespace System.Windows.Media
{
    /// <summary>Something the page keeps under a number until nobody here needs it any more.</summary>
    public abstract class Kept : Freezable
    {
        private static int _last;
        private static readonly ConcurrentQueue<int> Gone = new();
        public int Id { get; } = Interlocked.Increment(ref _last);
        ~Kept() => Gone.Enqueue(Id);

        /// <summary>The numbers the page can forget.</summary>
        internal static string? Forget()
        {
            if (Gone.IsEmpty) return null;
            var ids = new List<int>();
            while (Gone.TryDequeue(out var id)) ids.Add(id);
            return string.Join(",", ids);
        }
    }

    /// <summary>Something drawn that can be shown again without drawing it anew.</summary>
    public abstract class Drawing : Kept
    {
        internal string Commands = "";
        /// <summary>The numbers of the drawings and pictures used inside: they live as long as this one.</summary>
        internal object[] Uses = [];
        private int _sent;

        internal void Send()
        {
            if (_sent == Page.Epoch) return;
            _sent = Page.Epoch;
            foreach (var u in Uses) if (u is Drawing d) d.Send(); else if (u is ImageSource i) i.Send();
            Bridge.Send($"[\"dd\",{Id},[{Commands}]]");
        }
    }

    /// <summary>A drawing that is made of instructions.</summary>
    public sealed class DrawingGroup : Drawing { public DrawingContext Open() => new(dc => (Commands, Uses) = (dc.Commands, dc.Uses)); }

    /// <summary>Takes drawing commands down as JSON for the canvas of the page.</summary>
    public sealed class DrawingContext(Action<DrawingContext> done) : IDisposable
    {
        private readonly StringBuilder _all = new();
        private readonly HashSet<object> _uses = [];
        internal string Commands => _all.ToString();
        internal object[] Uses => [.. _uses];

        private void Put(string command) { if (_all.Length > 0) _all.Append(','); _all.Append('[').Append(command).Append(']'); }
        private static string N(double v) => Num.Text(v);
        private string J(Brush? b)
        {
            if (b is ImageBrush i) { i.Image.Send(); _uses.Add(i.Image); }
            return b?.Json ?? "0";
        }
        private static string J(Pen? p) => p?.Json ?? "0";

        public void PushTransform(Transform t) { var m = t.Value; Put(FormattableString.Invariant($"\"s\",{m.M11:0.#####},{m.M12:0.#####},{m.M21:0.#####},{m.M22:0.#####},{m.X:0.##},{m.Y:0.##}")); }
        public void PushOpacity(double o) => Put($"\"o\",{N(Math.Clamp(o, 0, 1))}");
        public void PushClip(Geometry g) => Put($"\"c\",\"{g.Path}\"");
        public void Pop() => Put("\"p\"");

        public void DrawGeometry(Brush? fill, Pen? pen, Geometry g) => Put($"\"g\",{J(fill)},{J(pen)},\"{g.Path}\"{(g.FillRule == FillRule.EvenOdd ? ",1" : "")}");
        public void DrawEllipse(Brush? fill, Pen? pen, Point c, double rx, double ry) { if (rx > 0 && ry > 0) Put($"\"e\",{J(fill)},{J(pen)},{N(c.X)},{N(c.Y)},{N(rx)},{N(ry)}"); }
        public void DrawRectangle(Brush? fill, Pen? pen, Rect r) => DrawRoundedRectangle(fill, pen, r, 0, 0);
        public void DrawRoundedRectangle(Brush? fill, Pen? pen, Rect r, double rx, double ry) => Put($"\"r\",{J(fill)},{J(pen)},{N(r.X)},{N(r.Y)},{N(r.Width)},{N(r.Height)}{(rx > 0 ? "," + N(rx) : "")}");
        public void DrawLine(Pen pen, Point a, Point b) => Put($"\"l\",{J(pen)},{N(a.X)},{N(a.Y)},{N(b.X)},{N(b.Y)}");
        public void DrawText(FormattedText t, Point at) => Put($"\"t\",{N(at.X)},{N(at.Y)},{t.Json}");

        public void DrawImage(ImageSource image, Rect r)
        {
            image.Send();
            _uses.Add(image);
            Put($"\"i\",{image.Shown.Id},{N(r.X)},{N(r.Y)},{N(r.Width)},{N(r.Height)}");
        }

        /// <summary>Drawings are sent once, and then only named.</summary>
        public void DrawDrawing(Drawing? d)
        {
            if (d is null || d.Commands.Length == 0) return;
            d.Send();
            _uses.Add(d);
            Put($"\"d\",{d.Id}");
        }

        public void Dispose() => done(this);
    }

    /// <summary>Draws into a picture instead of onto the screen.</summary>
    public sealed class DrawingVisual
    {
        internal string Commands = "";
        internal object[] Uses = [];
        public DrawingContext RenderOpen() => new(dc => (Commands, Uses) = (dc.Commands, dc.Uses));
    }

    /// <summary>A picture. The page is sent it once and then knows it by its number.</summary>
    public abstract class ImageSource : Kept
    {
        internal virtual void Send() { }
        /// <summary>The picture that the page knows it by.</summary>
        internal virtual ImageSource Shown => this;
        internal object[] Uses = [];
    }

    /// <summary>A drawing used as a picture in a list: the page shows it as an SVG of the same drawing.</summary>
    public sealed class DrawingImage(Drawing d) : ImageSource
    {
        internal Drawing Drawing { get; } = d;
        internal override void Send() => Drawing.Send();
    }

    /// <summary>How sharp the screen is.</summary>
    public readonly record struct DpiScale(double PixelsPerDip) { public double DpiScaleX => PixelsPerDip; }
    /// <summary>Tells how sharp the screen is.</summary>
    public static class VisualTreeHelper { public static DpiScale GetDpi(object visual) => new(Bridge.Dpi); }
    /// <summary>How pictures are scaled. The page decides that by itself.</summary>
    public enum BitmapScalingMode { HighQuality, LowQuality, Linear }
    /// <summary>Without a meaning here.</summary>
    public static class RenderOptions { public static void SetBitmapScalingMode(object o, BitmapScalingMode m) { } }
    /// <summary>The order of the colours in a picture.</summary>
    public enum PixelFormat { Pbgra32, Bgr32 }
    /// <summary>The formats that the shared code names.</summary>
    public static class PixelFormats { public const PixelFormat Pbgra32 = PixelFormat.Pbgra32, Bgr32 = PixelFormat.Bgr32; }

    /// <summary>Raised for every picture the page is ready to show.</summary>
    public static class CompositionTarget
    {
        public static event EventHandler? Rendering;
        internal static bool Wanted => Rendering is not null;
        internal static void Raise() => Rendering?.Invoke(null, EventArgs.Empty);
    }
}

namespace System.Windows.Media.Imaging
{
    /// <summary>A picture made of pixels.</summary>
    public abstract class BitmapSource : ImageSource
    {
        public virtual int PixelWidth => 1024;
        public virtual int PixelHeight => 1024;

        /// <summary>The pixels stay in the page. What is copied is the number of the picture, which the 3D view gives back to the page.</summary>
        public void CopyPixels(Int32Rect part, byte[] to, int stride, int offset) => Array.Copy(Picture.Mark(Root), to, Picture.MarkLength);
        internal virtual BitmapSource Root => this;
        internal override ImageSource Shown => Root;
    }

    /// <summary>Tells a picture's number from real pixels.</summary>
    internal static class Picture
    {
        private static readonly byte[] Start = "picture:"u8.ToArray();
        public static int MarkLength => Start.Length + 4;
        private static readonly Dictionary<int, WeakReference<BitmapSource>> Marked = [];
        public static byte[] Mark(BitmapSource b) { b.Send(); lock (Marked) Marked[b.Id] = new(b); return [.. Start, .. BitConverter.GetBytes(b.Id)]; }
        public static int? Of(byte[] pixels) => pixels.AsSpan(0, Start.Length).SequenceEqual(Start) ? BitConverter.ToInt32(pixels, Start.Length) : null;
        /// <summary>The picture itself, for one who may have to send it again.</summary>
        public static BitmapSource? Find(int id) { lock (Marked) return Marked.TryGetValue(id, out var r) && r.TryGetTarget(out var b) ? b : null; }
    }

    /// <summary>Without a meaning here: pictures are always read at once.</summary>
    public enum BitmapCacheOption { OnLoad }

    /// <summary>A picture from a file.</summary>
    public sealed class BitmapImage : BitmapSource
    {
        private byte[]? _data;
        private int _sent;
        public BitmapCacheOption CacheOption { get; set; }
        public Uri? UriSource { get; set; }
        public Stream? StreamSource { get; set; }
        public void BeginInit() { }
        public void EndInit()
        {
            if (UriSource is { } u) _data = File.ReadAllBytes(u.LocalPath);
            else if (StreamSource is { } s) { using var m = new MemoryStream(); s.CopyTo(m); _data = m.ToArray(); }
        }
        internal override void Send()
        {
            if (_data is null || _sent == Page.Epoch) return;
            _sent = Page.Epoch;
            Bridge.Send($"[\"im\",{Id},\"data:image/{(_data[0] == 0x89 ? "png" : "jpeg")};base64,{Convert.ToBase64String(_data)}\"]");
        }
    }

    /// <summary>A picture in another format.</summary>
    public sealed class FormatConvertedBitmap(BitmapSource from, PixelFormat format, object? palette, double threshold) : BitmapSource
    {
        internal override BitmapSource Root => from.Root;
        internal override void Send() => from.Send();
    }

    /// <summary>A picture that was scaled.</summary>
    public sealed class TransformedBitmap(BitmapSource from, Transform t) : BitmapSource
    {
        public override int PixelWidth => int.MaxValue;
        public override int PixelHeight => int.MaxValue;
        internal override BitmapSource Root => from.Root;
        internal override void Send() => from.Send();
    }

    /// <summary>A drawing painted once into a picture in the page. The same drawing at another size is the same picture.</summary>
    public sealed class RenderTargetBitmap(int width, int height, double dpiX, double dpiY, PixelFormat format) : BitmapSource
    {
        /// <summary>The longest side in pixels: enough to look sharp when it is enlarged, and little enough for an older phone.</summary>
        private const double Longest = 2400;
        private static readonly Dictionary<string, WeakReference<RenderTargetBitmap>> Known = [];
        private RenderTargetBitmap? _same;
        private string? _commands;
        private int _sent;
        private double _width, _height;

        internal override BitmapSource Root => _same ?? this;

        public void Render(DrawingVisual v)
        {
            // The first command only sets the size
            var rest = v.Commands.IndexOf("],", StringComparison.Ordinal) + 2;
            var body = v.Commands[rest..];
            var key = Convert.ToHexString(Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(body)));
            if (Known.TryGetValue(key, out var w) && w.TryGetTarget(out var same)) { _same = same; return; }
            foreach (var gone in Known.Where(k => !k.Value.TryGetTarget(out _)).Select(k => k.Key).ToList()) Known.Remove(gone);
            Known[key] = new(this);
            var scale = double.Parse(v.Commands.Split(',')[1], Globalization.CultureInfo.InvariantCulture);
            (_width, _height, _commands, Uses) = (width / (dpiX / 96) / scale, height / (dpiY / 96) / scale, body, v.Uses);
        }

        internal override void Send()
        {
            if (_same is not null) { _same.Send(); return; }
            if (_commands is null || _sent == Page.Epoch) return;
            _sent = Page.Epoch;
            foreach (var u in Uses) if (u is Drawing d) d.Send(); else if (u is ImageSource i) i.Send();
            var k = Longest / Math.Max(_width, _height);
            Bridge.Send(FormattableString.Invariant($"[\"ir\",{Id},{(int)(_width * k)},{(int)(_height * k)},{k:0.####},[{_commands}]]"));
        }
    }
}

namespace System.IO
{
    /// <summary>A picture that cannot be read. WPF brings this one along.</summary>
    public sealed class FileFormatException : FormatException;
}
