using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace BoltAction.Core;

/// <summary>A piece of text on a page, with nothing between its letters wider than a space. Points from the top left.</summary>
public sealed record PdfPiece(double X, double Y, double Width, double Size, bool Bold, string Text);

/// <summary>A line of a page, from left to right.</summary>
public sealed record PdfLine(int Page, double Y, IReadOnlyList<PdfPiece> Pieces)
{
    /// <summary>The whole line, with two spaces between its pieces.</summary>
    public string Text => string.Join("  ", Pieces.Select(p => p.Text));
}

/// <summary>A picture on a page: a JPEG file, or its pixels in rows with one (grey) or three (red, green, blue) bytes each.</summary>
public sealed record PdfPicture(byte[] Data, bool Jpeg, int Width, int Height);

/// <summary>A word that was recognised in a picture, in pixels from its top left. Words of one line have the same Line.</summary>
public sealed record PictureWord(int Line, double X, double Y, double Width, double Height, string Text);

/// <summary>
/// Reads the text out of a PDF. It knows what programs that print lists write: compressed streams, embedded fonts with a table of
/// their letters, and the standard encodings. For pages that are pictures it needs someone who can read those.
/// </summary>
public sealed class PdfText
{
    private const int MostBytes = 60_000_000;

    /// <summary>A name such as /Page.</summary>
    private sealed record Name(string Value);
    /// <summary>Stands for another object of the file.</summary>
    private sealed record Ref(int Id);
    /// <summary>An instruction for drawing, or a word of the file's structure.</summary>
    private sealed record Op(string Value);
    /// <summary>An object with data behind it, and where the data starts.</summary>
    private sealed record Stream(Dictionary<string, object?> Dict, int Start);

    private readonly byte[] _data;
    private readonly Dictionary<int, object?> _objects = [];
    private readonly Dictionary<object, Font> _fonts = new(ReferenceEqualityComparer.Instance);
    private int _spent;

    private readonly Func<PdfPicture, IReadOnlyList<PictureWord>>? _look;

    private PdfText(byte[] data, Func<PdfPicture, IReadOnlyList<PictureWord>>? look) => (_data, _look) = (data, look);

    /// <summary>The lines of a file, from top to bottom and page by page.</summary>
    public static IReadOnlyList<PdfLine> Read(string path, Func<PdfPicture, IReadOnlyList<PictureWord>>? look = null) => Read(File.ReadAllBytes(path), look);

    /// <param name="look">Recognises the words in a picture. It is asked about the large ones, on pages with hardly any text.</param>
    /// <exception cref="InvalidDataException">It is not a PDF, or one that cannot be read.</exception>
    public static IReadOnlyList<PdfLine> Read(byte[] data, Func<PdfPicture, IReadOnlyList<PictureWord>>? look = null)
    {
        if (data.AsSpan(0, Math.Min(1024, data.Length)).IndexOf("%PDF-"u8) < 0) throw new InvalidDataException("This is not a PDF file.");
        try { return new PdfText(data, look).Lines(); }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or InvalidCastException or FormatException or KeyNotFoundException or OverflowException or NullReferenceException)
        {
            throw new InvalidDataException("This PDF is damaged, or of a kind that cannot be read.", ex);
        }
    }

    // ======================================================================== Objects

    /// <summary>Finds the objects of the file, then its pages, then the lines on them.</summary>
    private List<PdfLine> Lines()
    {
        // Every object says its own number, so the table at the end of the file is not needed
        for (var i = 0; i < _data.Length - 3; i++)
        {
            if (_data[i] != 'o' || _data[i + 1] != 'b' || _data[i + 2] != 'j' || i > 0 && _data[i - 1] == 'd') continue;
            var at = i - 1;
            if (Number() is null || Number() is not { } id) continue;
            var r = new Reader(_data, i + 3);
            var value = r.Value();
            if (value is Dictionary<string, object?> d && r.AtStream() is { } start) value = new Stream(d, start);
            _objects[id] = value;

            int? Number()
            {
                while (at >= 0 && Reader.White(_data[at])) at--;
                var end = at;
                while (at >= 0 && _data[at] is >= (byte)'0' and <= (byte)'9') at--;
                return end == at || end - at > 9 ? null : int.Parse(Encoding.ASCII.GetString(_data, at + 1, end - at), CultureInfo.InvariantCulture);
            }
        }
        if (_objects.Values.Any(o => o is Stream s && s.Dict.ContainsKey("Encrypt")) || _data.AsSpan().IndexOf("/Encrypt"u8) >= 0) throw new InvalidDataException("This PDF is locked. Save it again without protection.");
        foreach (var s in _objects.Values.OfType<Stream>().Where(s => Is(s.Dict, "Type", "ObjStm")).ToList())
        {
            var body = Bytes(s);
            var r = new Reader(body, 0);
            var index = Enumerable.Range(0, (int)Num(s.Dict, "N")).Select(_ => (Id: (int)(double)r.Value()!, At: (int)(double)r.Value()!)).ToList();
            foreach (var (id, at) in index) _objects.TryAdd(id, new Reader(body, (int)Num(s.Dict, "First") + at).Value());
        }

        var pages = new List<Dictionary<string, object?>>();
        var root = _objects.Values.OfType<Dictionary<string, object?>>().LastOrDefault(d => Is(d, "Type", "Catalog"));
        if (root is not null) Tree(Get(root, "Pages"), null, null, 0);
        if (pages.Count == 0) throw new InvalidDataException("This PDF has no pages that can be read.");
        var lines = new List<PdfLine>();
        for (var i = 0; i < pages.Count; i++) lines.AddRange(Layout(i, pages[i]));
        return lines;

        void Tree(object? node, object? resources, object? box, int depth)
        {
            if (node is not Dictionary<string, object?> d || depth > 40 || pages.Count > 300) return;
            resources = Get(d, "Resources") ?? resources;
            box = Get(d, "MediaBox") ?? box;
            if (Get(d, "Kids") is List<object?> kids) foreach (var k in kids) Tree(Resolve(k), resources, box, depth + 1);
            else pages.Add(new(d) { ["Resources"] = resources, ["MediaBox"] = box });
        }
    }

    /// <summary>The object that a reference stands for.</summary>
    private object? Resolve(object? o)
    {
        for (var i = 0; i < 20 && o is Ref r; i++) o = _objects.GetValueOrDefault(r.Id);
        return o;
    }

    /// <summary>A value of a dictionary, followed to the object it stands for.</summary>
    private object? Get(Dictionary<string, object?>? d, string key) => d is null ? null : Resolve(d.GetValueOrDefault(key));
    /// <summary>A number of a dictionary.</summary>
    private double Num(Dictionary<string, object?> d, string key, double otherwise = 0) => Get(d, key) is double v ? v : otherwise;
    /// <summary>Whether a value of a dictionary is a certain name.</summary>
    private bool Is(Dictionary<string, object?> d, string key, string name) => Get(d, key) is Name n && n.Value == name;
    /// <summary>The dictionary of an object, also when it has data.</summary>
    private static Dictionary<string, object?>? Dict(object? o) => o as Dictionary<string, object?> ?? (o as Stream)?.Dict;

    /// <summary>The data of a stream with its compression undone. For a picture, JPEG data is left as it is.</summary>
    private byte[] Bytes(Stream s, bool picture = false)
    {
        var length = Get(s.Dict, "Length") is double l ? (int)l : -1;
        // The length can be wrong; the stream ends where it says so
        if (length < 0 || s.Start + length > _data.Length || _data.AsSpan(s.Start + length, Math.Min(20, _data.Length - s.Start - length)).IndexOf("endstream"u8) < 0)
            length = _data.AsSpan(s.Start).IndexOf("endstream"u8);
        if (length < 0) return [];
        var body = _data.AsSpan(s.Start, length).ToArray();
        var filters = Get(s.Dict, "Filter") switch { List<object?> many => many.Select(Resolve).ToList(), { } one => [one], _ => [] };
        var parms = Get(s.Dict, "DecodeParms") switch { List<object?> many => many.Select(Resolve).ToList(), { } one => [one], _ => new List<object?>() };
        for (var i = 0; i < filters.Count; i++)
        {
            switch ((filters[i] as Name)?.Value)
            {
                case "FlateDecode" or "Fl": body = Predict(Inflate(body), parms.ElementAtOrDefault(i) as Dictionary<string, object?>); break;
                case "ASCII85Decode" or "A85": body = Ascii85(body); break;
                case "ASCIIHexDecode" or "AHx": body = Convert.FromHexString(new string([.. body.TakeWhile(b => b != '>').Where(b => !Reader.White(b)).Select(b => (char)b)])); break;
                case "DCTDecode" or "DCT" when picture && i == filters.Count - 1: return body;
                default: return []; // a picture
            }
        }
        return body;
    }

    /// <summary>Undoes Deflate compression, up to a limit so that a small file cannot fill the memory.</summary>
    private byte[] Inflate(byte[] body)
    {
        using var from = new ZLibStream(new MemoryStream(body), CompressionMode.Decompress);
        var to = new MemoryStream();
        var buffer = new byte[65536];
        try
        {
            for (int n; (n = from.Read(buffer)) > 0;)
            {
                // A small file can unpack to an enormous one
                if ((_spent += n) > MostBytes) throw new InvalidDataException("This PDF is too large.");
                to.Write(buffer, 0, n);
            }
        }
        catch (InvalidDataException) when (_spent <= MostBytes) { } // cut off: use what there is
        return to.ToArray();
    }

    /// <summary>Undoes the step before compression that stores each row as the difference to others.</summary>
    private byte[] Predict(byte[] body, Dictionary<string, object?>? parms)
    {
        if (parms is null || Num(parms, "Predictor", 1) < 10) return body;
        int step = Math.Max(1, (int)(Num(parms, "Colors", 1) * Num(parms, "BitsPerComponent", 8) / 8)), row = (int)Math.Ceiling(Num(parms, "Columns", 1) * Num(parms, "Colors", 1) * Num(parms, "BitsPerComponent", 8) / 8);
        var rows = body.Length / (row + 1);
        var result = new byte[rows * row];
        for (var y = 0; y < rows; y++)
            for (var x = 0; x < row; x++)
            {
                int to = y * row + x, left = x >= step ? result[to - step] : 0, up = y > 0 ? result[to - row] : 0, corner = x >= step && y > 0 ? result[to - row - step] : 0;
                int p = left + up - corner, a = Math.Abs(p - left), b = Math.Abs(p - up), c = Math.Abs(p - corner);
                result[to] = (byte)(body[y * (row + 1) + 1 + x] + body[y * (row + 1)] switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => a <= b && a <= c ? left : b <= c ? up : corner, _ => 0 });
            }
        return result;
    }

    /// <summary>Undoes the encoding of data as printable letters, five for every four bytes.</summary>
    private static byte[] Ascii85(byte[] body)
    {
        var result = new List<byte>();
        var group = new List<uint>();
        foreach (var b in body)
        {
            if (b == '~') break;
            if (Reader.White(b)) continue;
            if (b == 'z' && group.Count == 0) { result.AddRange([0, 0, 0, 0]); continue; }
            group.Add((uint)(b - 33));
            if (group.Count == 5) Flush(4);
        }
        if (group.Count > 1) { var n = group.Count - 1; while (group.Count < 5) group.Add(84); Flush(n); }
        return [.. result];

        void Flush(int n)
        {
            var v = group.Aggregate(0u, (sum, d) => unchecked(sum * 85 + d));
            for (var i = 0; i < n; i++) result.Add((byte)(v >> 24 - 8 * i));
            group.Clear();
        }
    }

    /// <summary>Reads the values that PDF files are written in.</summary>
    private sealed class Reader(byte[] d, int at)
    {
        /// <summary>Whether a byte counts as a space.</summary>
        public static bool White(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;
        /// <summary>Whether a byte ends a word.</summary>
        private static bool Special(byte b) => White(b) || b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'/' or (byte)'%' or (byte)'{' or (byte)'}';
        private static readonly object End = new();

        /// <summary>Nothing is left but spaces and comments.</summary>
        public bool Done { get { Skip(); return at >= d.Length; } }

        /// <summary>Goes past spaces and comments.</summary>
        private void Skip()
        {
            while (at < d.Length)
                if (White(d[at])) at++;
                else if (d[at] == '%') while (at < d.Length && d[at] is not (10 or 13)) at++;
                else break;
        }

        /// <summary>Where the stream that follows a dictionary starts.</summary>
        public int? AtStream()
        {
            Skip();
            if (at + 8 > d.Length || !d.AsSpan(at, 6).SequenceEqual("stream"u8)) return null;
            at += 6;
            if (d[at] == 13) at++;
            if (d[at] == 10) at++;
            return at;
        }

        /// <summary>Behind a picture inside a page's drawing instructions.</summary>
        public void PassPicture()
        {
            var end = d.AsSpan(at).IndexOf(" EI"u8) is var a and >= 0 ? a : d.AsSpan(at).IndexOf("\nEI"u8);
            at = end < 0 ? d.Length : at + end + 3;
        }

        /// <summary>The next value: a number, name, text, list, dictionary, reference or instruction.</summary>
        public object? Value(int depth = 0)
        {
            var v = Next(depth);
            if (v is not double id || id < 0 || id != Math.Floor(id)) return v == End ? null : v;
            // "12 0 R" stands for another object
            var back = at;
            Skip();
            var start = at;
            while (at < d.Length && d[at] is >= (byte)'0' and <= (byte)'9') at++;
            if (at > start && at < d.Length && White(d[at])) { Skip(); if (at < d.Length && d[at] == 'R' && (at + 1 == d.Length || Special(d[at + 1]))) { at++; return new Ref((int)id); } }
            at = back;
            return v;
        }

        /// <summary>The next value, before looking whether a number starts a reference.</summary>
        private object? Next(int depth)
        {
            if (depth > 60) throw new FormatException();
            Skip();
            if (at >= d.Length) return End;
            switch (d[at])
            {
                case (byte)'/':
                    at++;
                    var name = new StringBuilder();
                    while (at < d.Length && !Special(d[at]))
                        if (d[at] == '#' && at + 2 < d.Length) { name.Append((char)Convert.ToByte(Encoding.ASCII.GetString(d, at + 1, 2), 16)); at += 3; }
                        else name.Append((char)d[at++]);
                    return new Name(name.ToString());
                case (byte)'(': return Text();
                case (byte)'[':
                    at++;
                    var list = new List<object?>();
                    while (true)
                    {
                        Skip();
                        if (at >= d.Length) return list;
                        if (d[at] == ']') { at++; return list; }
                        list.Add(Value(depth + 1));
                    }
                case (byte)'<' when at + 1 < d.Length && d[at + 1] == '<':
                    at += 2;
                    var dict = new Dictionary<string, object?>();
                    while (true)
                    {
                        Skip();
                        if (at >= d.Length) return dict;
                        if (d[at] == '>') { at = Math.Min(d.Length, at + 2); return dict; }
                        if (Value(depth + 1) is Name key) dict[key.Value] = Value(depth + 1);
                    }
                case (byte)'<':
                    at++;
                    var hex = new StringBuilder();
                    while (at < d.Length && d[at] != '>') { if (Uri.IsHexDigit((char)d[at])) hex.Append((char)d[at]); at++; }
                    at++;
                    if (hex.Length % 2 == 1) hex.Append('0');
                    return Convert.FromHexString(hex.ToString());
                case (byte)')' or (byte)']' or (byte)'>' or (byte)'{' or (byte)'}': at++; return new Op("");
            }
            var from = at;
            while (at < d.Length && !Special(d[at])) at++;
            var word = Encoding.ASCII.GetString(d, from, at - from);
            return double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : word switch { "true" => true, "false" => false, "null" => null, _ => new Op(word) };
        }

        /// <summary>A text in brackets, with its escapes undone.</summary>
        private byte[] Text()
        {
            var s = new List<byte>();
            var depth = 1;
            for (at++; at < d.Length; at++)
            {
                var b = d[at];
                if (b == '(') depth++;
                if (b == ')' && --depth == 0) { at++; break; }
                if (b != '\\') { s.Add(b); continue; }
                if (++at >= d.Length) break;
                b = d[at];
                if (b is >= (byte)'0' and <= (byte)'7')
                {
                    var v = 0;
                    for (var i = 0; i < 3 && at < d.Length && d[at] is >= (byte)'0' and <= (byte)'7'; i++) v = v * 8 + d[at++] - '0';
                    at--;
                    s.Add((byte)v);
                }
                else if (b == 13) { if (at + 1 < d.Length && d[at + 1] == 10) at++; }
                else if (b != 10) s.Add(b switch { (byte)'n' => 10, (byte)'r' => 13, (byte)'t' => 9, (byte)'b' => 8, (byte)'f' => 12, _ => b });
            }
            return [.. s];
        }
    }

    // ======================================================================== Letters

    /// <summary>What is needed of a font: which letter a code means, and how wide it is.</summary>
    private sealed class Font
    {
        /// <summary>Codes have two bytes, and the letters are bold.</summary>
        public bool Wide, Bold;
        /// <summary>The letter or letters for each code.</summary>
        public Dictionary<int, string> Letters = [];
        /// <summary>The width for each code.</summary>
        public Dictionary<int, double> Widths = [];
        /// <summary>The width of every other code.</summary>
        public double Width = 500;
        /// <summary>Glyph space to text space; type 3 fonts have a scale of their own.</summary>
        public double Unit = 0.001;
    }

    /// <summary>Reads a font of the file once.</summary>
    private Font ReadFont(Dictionary<string, object?> d)
    {
        if (_fonts.TryGetValue(d, out var f)) return f;
        f = _fonts[d] = new Font { Wide = Is(d, "Subtype", "Type0") };
        var below = f.Wide && Get(d, "DescendantFonts") is List<object?> { Count: > 0 } l ? Resolve(l[0]) as Dictionary<string, object?> : d;
        f.Bold = $"{(Get(d, "BaseFont") as Name)?.Value} {(Get(Get(below, "FontDescriptor") as Dictionary<string, object?>, "FontName") as Name)?.Value}".Contains("bold", StringComparison.OrdinalIgnoreCase);
        if (f.Wide)
        {
            f.Width = below is null ? 1000 : Num(below, "DW", 1000);
            if (Get(below, "W") is List<object?> w)
                for (var i = 0; i + 1 < w.Count;)
                {
                    var first = (int)(double)Resolve(w[i])!;
                    if (Resolve(w[i + 1]) is List<object?> each) { for (var k = 0; k < each.Count; k++) f.Widths[first + k] = (double)Resolve(each[k])!; i += 2; }
                    else { for (var k = first; k <= Math.Min((double)Resolve(w[i + 1])!, first + 70000); k++) f.Widths[k] = (double)Resolve(w[i + 2])!; i += 3; }
                }
        }
        else
        {
            if (Get(d, "Widths") is List<object?> w) for (var k = 0; k < w.Count; k++) if (Resolve(w[k]) is double v) f.Widths[(int)Num(d, "FirstChar") + k] = v;
            if (Get(d, "FontMatrix") is List<object?> { Count: 6 } m && Resolve(m[0]) is double unit && Is(d, "Subtype", "Type3")) f.Unit = unit;
            var encoding = Get(d, "Encoding");
            var mac = (encoding as Name ?? Get(encoding as Dictionary<string, object?>, "BaseEncoding") as Name)?.Value == "MacRomanEncoding";
            for (var i = 32; i < 256; i++) f.Letters[i] = i < 127 ? ((char)i).ToString() : mac ? Mac[i - 127].ToString() : i is >= 128 and < 160 ? Win[i - 128].ToString() : ((char)i).ToString();
            if (Get(encoding as Dictionary<string, object?>, "Differences") is List<object?> changes)
            {
                var code = 0;
                foreach (var c in changes.Select(Resolve))
                    if (c is double at) code = (int)at;
                    else if (c is Name glyph) f.Letters[code++] = Glyph(glyph.Value);
            }
        }
        if (Get(d, "ToUnicode") is Stream map) ReadMap(f, Bytes(map));
        return f;
    }

    private const string Win = "€ ‚ƒ„…†‡ˆ‰Š‹Œ Ž  ‘’“”•–—˜™š›œ žŸ";
    private const string Mac = " ÄÅÇÉÑÖÜáàâäãåçéèêëíìîïñóòôöõúùûü†°¢£§•¶ß®©™´¨≠ÆØ∞±≤≥¥µ∂∑∏π∫ªºΩæø¿¡¬√ƒ≈∆«»… ÀÃÕŒœ–—“”‘’÷◊ÿŸ⁄€‹›ﬁﬂ‡·‚„‰ÂÊÁËÈÍÎÏÌÓÔ ÒÚÛÙıˆ˜¯˘˙˚¸˝˛ˇ";

    /// <summary>The part of a page that shows; everything outside it is cut off.</summary>
    private readonly record struct Frame(double Left, double Bottom, double Right, double Top)
    {
        /// <summary>A frame around everything.</summary>
        public static readonly Frame All = new(double.MinValue, double.MinValue, double.MaxValue, double.MaxValue);
        /// <summary>What two frames have in common.</summary>
        public Frame And(Frame o) => new(Math.Max(Left, o.Left), Math.Max(Bottom, o.Bottom), Math.Min(Right, o.Right), Math.Min(Top, o.Top));
        /// <summary>The frame made larger to take in a point.</summary>
        public Frame With(double x, double y) => this == None ? new(x, y, x, y) : new(Math.Min(Left, x), Math.Min(Bottom, y), Math.Max(Right, x), Math.Max(Top, y));
        /// <summary>Whether a point is inside.</summary>
        public bool Has(double x, double y) => x >= Left - 1 && x <= Right + 1 && y >= Bottom && y < Top;
        /// <summary>A frame around nothing, to start from.</summary>
        public static readonly Frame None = new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
    }

    /// <summary>The letter that a glyph's name stands for.</summary>
    private static string Glyph(string name)
    {
        if (name.Length == 1) return name;
        if (name.StartsWith("uni") && name.Length >= 7 && int.TryParse(name.AsSpan(3, 4), NumberStyles.HexNumber, null, out var u)) return ((char)u).ToString();
        const string known = "space= ;zero=0;one=1;two=2;three=3;four=4;five=5;six=6;seven=7;eight=8;nine=9;hyphen=-;minus=-;period=.;comma=,;colon=:;slash=/;plus=+;parenleft=(;parenright=);" +
            "bracketleft=[;bracketright=];quotesingle=';quoteright=’;quoteleft=‘;quotedblleft=“;quotedblright=”;quotedbl=\";ampersand=&;asterisk=*;exclam=!;question=?;equal==;number=#;percent=%;" +
            "bullet=•;endash=–;emdash=—;fi=fi;fl=fl;ff=ff;underscore=_;at=@;multiply=×;adieresis=ä;odieresis=ö;udieresis=ü;Adieresis=Ä;Odieresis=Ö;Udieresis=Ü;germandbls=ß;eacute=é;egrave=è;ecircumflex=ê;agrave=à;ccedilla=ç;onehalf=½";
        var at = (";" + known).IndexOf($";{name}=", StringComparison.Ordinal);
        if (at < 0) return "";
        var rest = known[(at + name.Length + 1)..];
        return rest[..(rest.IndexOf(';', 1) is var end and > 0 ? end : rest.Length)];
    }

    /// <summary>Reads a font's table of letters.</summary>
    private static void ReadMap(Font f, byte[] map)
    {
        var r = new Reader(map, 0);
        var held = new List<object?>();
        static int Code(byte[] b) => b.Aggregate(0, (v, x) => v << 8 | x);
        static string Letters(byte[] b) => b.Length == 1 ? ((char)b[0]).ToString() : Encoding.BigEndianUnicode.GetString(b);
        while (!r.Done)
        {
            var v = r.Value();
            if (v is not Op op) { held.Add(v); continue; }
            if (op.Value == "endbfchar")
                for (var i = 0; i + 1 < held.Count; i += 2) { if (held[i] is byte[] a && held[i + 1] is byte[] b) f.Letters[Code(a)] = Letters(b); }
            if (op.Value == "endbfrange")
                for (var i = 0; i + 2 < held.Count; i += 3)
                {
                    if (held[i] is not byte[] a || held[i + 1] is not byte[] z) continue;
                    int first = Code(a), last = Math.Min(Code(z), first + 65535);
                    if (held[i + 2] is List<object?> each) { for (var k = 0; k < each.Count && first + k <= last; k++) if (each[k] is byte[] b) f.Letters[first + k] = Letters(b); }
                    else if (held[i + 2] is byte[] { Length: > 0 } b)
                        for (var k = first; k <= last; k++)
                        {
                            var c = (byte[])b.Clone();
                            var low = (c.Length > 1 ? c[^2] << 8 | c[^1] : c[^1]) + k - first;
                            c[^1] = (byte)low;
                            if (c.Length > 1) c[^2] = (byte)(low >> 8);
                            f.Letters[k] = Letters(c);
                        }
                }
            held.Clear();
        }
    }

    // ======================================================================== Pages

    /// <summary>A transformation of the page: it moves, scales and turns what is drawn.</summary>
    private readonly record struct Matrix(double A, double B, double C, double D, double E, double F)
    {
        /// <summary>The one that changes nothing.</summary>
        public static readonly Matrix One = new(1, 0, 0, 1, 0, 0);
        /// <summary>The first transformation followed by the second.</summary>
        public static Matrix operator *(Matrix m, Matrix n) => new(m.A * n.A + m.B * n.C, m.A * n.B + m.B * n.D, m.C * n.A + m.D * n.C, m.C * n.B + m.D * n.D,
            m.E * n.A + m.F * n.C + n.E, m.E * n.B + m.F * n.D + n.F);
        /// <summary>Takes the last six numbers of an instruction; null when they are not numbers.</summary>
        public static Matrix? From(IReadOnlyList<object?> v) => v.Count >= 6 && v.All(x => x is double) ? new((double)v[0]!, (double)v[1]!, (double)v[2]!, (double)v[3]!, (double)v[4]!, (double)v[5]!) : null;
    }

    /// <summary>A letter where it stands on the page.</summary>
    private sealed record Letter(double X, double Y, double Width, double Size, bool Bold, string Text);

    /// <summary>Draws a page in thought and puts its letters together to words, pieces and lines.</summary>
    private List<PdfLine> Layout(int page, Dictionary<string, object?> d)
    {
        var letters = new List<Letter>();
        var pictures = new List<(Stream Picture, Matrix At)>();
        var body = new MemoryStream();
        foreach (var part in Get(d, "Contents") is List<object?> many ? many.Select(Resolve) : [Get(d, "Contents")])
            if (part is Stream s) { body.Write(Bytes(s)); body.WriteByte(10); }
        // Some programs draw the whole list on every page, moved up, and let the edge cut it
        var sheet = Get(d, "MediaBox") is List<object?> { Count: 4 } b && b.Select(Resolve).ToList() is var n && n.All(v => v is double)
            ? Frame.None.With((double)n[0]!, (double)n[1]!).With((double)n[2]!, (double)n[3]!) : Frame.All;
        Run(body.ToArray(), Get(d, "Resources") as Dictionary<string, object?>, Matrix.One, sheet, letters, pictures, 0);
        if (_look is not null && letters.Count < 60) foreach (var (picture, at) in pictures) Look(picture, at, letters);
        var top = Get(d, "MediaBox") is List<object?> { Count: 4 } box && Resolve(box[3]) is double t ? t : 842;

        var lines = new List<PdfLine>();
        // Letters on about the same height make a line
        var rows = new List<List<Letter>>();
        foreach (var l in letters.OrderByDescending(l => l.Y))
            if (rows.LastOrDefault() is { } row && Math.Abs(row[0].Y - l.Y) <= Math.Max(1.5, 0.3 * Math.Min(row[0].Size, l.Size))) row.Add(l);
            else rows.Add([l]);
        foreach (var row in rows)
        {
            var pieces = new List<PdfPiece>();
            StringBuilder? text = null;
            Letter? first = null;
            double end = 0;
            foreach (var l in row.OrderBy(l => l.X))
            {
                var gap = l.X - end;
                if (first is null || gap > 1.1 * l.Size) { Close(); first = l; text = new(); }
                else if (gap > 0.17 * l.Size && text!.Length > 0 && text[^1] != ' ' && l.Text != " ") text.Append(' ');
                else if (gap < -0.8 * l.Width && text!.Length > 0 && text.ToString().EndsWith(l.Text, StringComparison.Ordinal)) continue; // the same letter twice, to make it bold
                text!.Append(l.Text);
                end = l.X + l.Width;
            }
            Close();
            if (pieces.Count > 0) lines.Add(new(page, top - row[0].Y, pieces));

            void Close()
            {
                var s = text?.ToString().Replace('\u00A0', ' ').Trim();
                if (first is not null && !string.IsNullOrEmpty(s)) pieces.Add(new(first.X, top - first.Y, end - first.X, first.Size, first.Bold, s));
            }
        }
        return lines;
    }

    /// <summary>Has the words in a picture recognised, and puts them where the picture is on the page.</summary>
    private void Look(Stream s, Matrix at, List<Letter> letters)
    {
        int width = (int)Num(s.Dict, "Width"), height = (int)Num(s.Dict, "Height");
        // A logo has nothing to read; a picture that stands on its side is not a page
        if (width < 300 || height < 60 || (double)width * height > 60_000_000 || at.A <= 0 || at.B != 0) return;
        var last = Get(s.Dict, "Filter") switch { List<object?> many => Resolve(many.LastOrDefault()), var one => one };
        var jpeg = last is Name { Value: "DCTDecode" or "DCT" };
        var data = Bytes(s, true);
        if (!jpeg)
        {
            if (Num(s.Dict, "BitsPerComponent") != 8 || data.Length < width * height) return;
            if (data.Length != width * height && data.Length != 3 * width * height) return;
        }
        else if (data.Length == 0) return;
        // The picture fills a square of 1 by 1 that the page stretches
        double across = at.A / width, down = Math.Abs(at.D) / height, top = Math.Max(at.F, at.F + at.D);
        foreach (var line in _look!(new(data, jpeg, width, height)).GroupBy(w => w.Line))
        {
            // The words of a line differ in height with their letters, so the line decides
            double first = line.Min(w => w.Y), size = line.Max(w => w.Y + w.Height) - first;
            foreach (var w in line) letters.Add(new(at.E + w.X * across, top - (first + size / 2) * down, w.Width * across, size * down, false, w.Text));
        }
    }

    /// <summary>Follows the drawing instructions of a page or a part of it, and notes the letters and pictures that can be seen.</summary>
    private void Run(byte[] code, Dictionary<string, object?>? resources, Matrix start, Frame shown, List<Letter> letters, List<(Stream, Matrix)> pictures, int depth)
    {
        if (depth > 12) return;
        var r = new Reader(code, 0);
        var held = new List<object?>();
        var saved = new Stack<(Matrix, Font?, double, double, double, double, double, double, Frame)>();
        var path = Frame.None;
        var cut = false;
        Matrix ctm = start, line = Matrix.One, text = Matrix.One;
        Font? font = null;
        double size = 0, gap = 0, word = 0, stretch = 1, leading = 0, rise = 0;
        double N(int i) => i < held.Count && held[i] is double v ? v : 0;

        while (!r.Done)
        {
            var v = r.Value();
            if (v is not Op op) { held.Add(v); if (held.Count > 5000) held.Clear(); continue; }
            switch (op.Value)
            {
                case "q": saved.Push((ctm, font, size, gap, word, stretch, leading, rise, shown)); break;
                case "Q": if (saved.Count > 0) (ctm, font, size, gap, word, stretch, leading, rise, shown) = saved.Pop(); break;
                case "re": Corner(N(0), N(1)); Corner(N(0) + N(2), N(1)); Corner(N(0), N(1) + N(3)); Corner(N(0) + N(2), N(1) + N(3)); break;
                case "m" or "l": Corner(N(0), N(1)); break;
                case "c": Corner(N(0), N(1)); Corner(N(2), N(3)); Corner(N(4), N(5)); break;
                case "W" or "W*": cut = true; break;
                case "n" or "f" or "F" or "f*" or "S" or "s" or "B" or "B*" or "b" or "b*":
                    if (cut && path != Frame.None) shown = shown.And(path);
                    (cut, path) = (false, Frame.None);
                    break;
                case "cm": if (Matrix.From(held) is { } m) ctm = m * ctm; break;
                case "BT": line = text = Matrix.One; break;
                case "Tf": if (held.Count >= 2 && held[^2] is Name n) { size = N(held.Count - 1); font = Get(Get(resources, "Font") as Dictionary<string, object?>, n.Value) is Dictionary<string, object?> f ? ReadFont(f) : null; } break;
                case "Tc": gap = N(0); break;
                case "Tw": word = N(0); break;
                case "Tz": stretch = N(0) / 100; break;
                case "TL": leading = N(0); break;
                case "Ts": rise = N(0); break;
                case "Td": Move(N(0), N(1)); break;
                case "TD": leading = -N(1); Move(N(0), N(1)); break;
                case "Tm": if (Matrix.From(held) is { } t) line = text = t; break;
                case "T*": Move(0, -leading); break;
                case "Tj": if (held.LastOrDefault() is byte[] a) Show(a); break;
                case "'": Move(0, -leading); if (held.LastOrDefault() is byte[] b) Show(b); break;
                case "\"": word = N(0); gap = N(1); Move(0, -leading); if (held.LastOrDefault() is byte[] c) Show(c); break;
                case "TJ":
                    if (held.LastOrDefault() is List<object?> parts)
                        foreach (var p in parts)
                            if (p is byte[] s) Show(s);
                            else if (p is double back) text = new Matrix(1, 0, 0, 1, -back / 1000 * size * stretch, 0) * text;
                    break;
                case "Do":
                    if (held.LastOrDefault() is Name x && Get(Get(resources, "XObject") as Dictionary<string, object?>, x.Value) is Stream form && Is(form.Dict, "Subtype", "Form"))
                        Run(Bytes(form), Get(form.Dict, "Resources") as Dictionary<string, object?> ?? resources,
                            (Get(form.Dict, "Matrix") is List<object?> fm && Matrix.From(fm) is { } own ? own : Matrix.One) * ctm, shown, letters, pictures, depth + 1);
                    else if (held.LastOrDefault() is Name y && Get(Get(resources, "XObject") as Dictionary<string, object?>, y.Value) is Stream image && Is(image.Dict, "Subtype", "Image")) pictures.Add((image, ctm));
                    break;
                case "ID": r.PassPicture(); break;
            }
            held.Clear();
        }

        void Corner(double x, double y) => path = path.With(x * ctm.A + y * ctm.C + ctm.E, x * ctm.B + y * ctm.D + ctm.F);

        void Move(double x, double y) => text = line = new Matrix(1, 0, 0, 1, x, y) * line;

        void Show(byte[] s)
        {
            if (font is null) return;
            for (var i = 0; i < s.Length; i += font.Wide ? 2 : 1)
            {
                var c = font.Wide ? i + 1 < s.Length ? s[i] << 8 | s[i + 1] : s[i] : s[i];
                var width = font.Widths.GetValueOrDefault(c, font.Width) * font.Unit * size;
                var at = new Matrix(1, 0, 0, 1, 0, rise) * text * ctm;
                var big = Math.Sqrt(at.C * at.C + at.D * at.D) * size;
                // Only what can be read from left to right
                if (font.Letters.GetValueOrDefault(c) is { Length: > 0 } letter && letter[0] >= ' ' && shown.Has(at.E, at.F) && Math.Abs(at.B) < 0.05 * Math.Abs(at.A) + 1e-9)
                    letters.Add(new(at.E, at.F, Math.Abs(width * stretch * at.A), big, font.Bold, letter == "\u00AD" ? "-" : letter[0] is >= '\uFB00' and <= '\uFB06' ? letter.Normalize(NormalizationForm.FormKC) : letter));
                if (letters.Count > 400_000) throw new InvalidDataException("This PDF is too long for an army list.");
                text = new Matrix(1, 0, 0, 1, (width + gap + (c == 32 && !font.Wide ? word : 0)) * stretch, 0) * text;
            }
        }
    }
}
