using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>
/// Prints an army list as PDF, laid out like the lists of Warlord's army builder: a front page, a page or more for each platoon, the
/// special rules, and a list of models to pick. The army file is inside the PDF, so that it can be imported again without a loss.
/// </summary>
public sealed class ListExport
{
    // ======================================================================== The list

    /// <exception cref="InvalidDataException">The army cannot be read.</exception>
    public static byte[] ToPdf(XElement source, IReadOnlyList<Book> books)
    {
        Army army;
        try { army = ArmyFile.Read(source); }
        catch (XmlMistakeException ex) { throw new InvalidDataException(ex.Message, ex); }
        var page = new ListExport();
        var units = army.Units.Where(u => u.SpotterFor is null || !u.Id.EndsWith(" spotter", StringComparison.Ordinal)).ToList();
        var explained = new SortedDictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        var book = books.FirstOrDefault(b => b.Nation == source.Text("book"));

        // The front page
        page.Centred(army.Name, 15, true, 24);
        page.Centred(army.Nation.Length > 0 ? army.Nation : book?.Title ?? "", 11.5, true, 34);
        var dice = units.Count(u => u.SpotterFor is null);
        page.Pair($"{dice} Order Dice", $"{army.Points}pts", 10.5, false, false);
        page.Space(12);
        if (army.ArmyRules.Count > 0)
        {
            page.Line("Army Special Rules", 12.5, true);
            if (source.Text("force") is { } force) page.Line($"({force})", 10, slanted: true);
            foreach (var r in army.ArmyRules)
            {
                page.Need(50);
                page.Space(8);
                page.Line(RuleText.NameOf(r), 11.5);
                page.Space(2);
                page.Flow(RuleText.Find(r)?.Text ?? "", 10);
            }
        }

        var next = 0;
        var number = 0;
        foreach (var p in source.Elements("Platoon"))
        {
            var here = p.Elements("Unit").Select(x => (Source: x, Unit: units[next++])).ToList();
            var type = p.Text("type") ?? "Rifle";
            page.NewPage();
            page.Line($"Platoon #{++number}", 12, true);
            page.Line($"{type} Platoon ({here.Sum(x => x.Unit.Points)} pts)", 10.5);
            // What the platoon cannot do without comes first
            var must = new HashSet<Unit>();
            foreach (var l in Selector.Of(type) ?? []) must.UnionWith(here.Select(x => x.Unit).Where(u => l.Slots.Contains(Selector.SlotOf(u))).Take(l.Min));
            foreach (var (title, part) in new[] { ("Required", here.Where(x => must.Contains(x.Unit))), ("Optional", here.Where(x => !must.Contains(x.Unit))) })
            {
                if (!part.Any()) continue;
                page.Need(110);
                page.Space(12);
                page.Centred(title, 11.5, true, 16);
                foreach (var (x, u) in part) page.Unit(x, u, Book.Find(books, u.Entry), explained);
            }
        }

        page.NewPage();
        page.Line("Special Rules", 12, true);
        page.Space(4);
        page.Table(["Name", "Description"], [100, Wide - 100], explained.Select(r => new[] { r.Key, r.Value }), 8.5);
        page.NewPage();
        page.Line("Pick List", 12, true);
        page.Space(4);
        page.Table(["UNIT NAME", "COUNT"], [Wide - 90, 90], Picks(units), 9, bold: true);
        return page.File(source, army.Name);
    }

    /// <summary>The models to take out of their boxes for some units: men by weapon, then guns and vehicles.</summary>
    private static IEnumerable<string[]> Picks(List<Unit> units)
    {
        var men = from u in units where !u.IsVehicle from f in u.Figures group f by Man(u, f) into g orderby g.Key select (g.Key, Count: g.Count());
        var guns = from u in units where u.Type != UnitType.Infantry group u by u.Name into g orderby g.Key select (g.Key, Count: g.Count());
        return men.Concat(guns).Select(x => new[] { x.Key, x.Count.ToString(CultureInfo.InvariantCulture) });

        static string Man(Unit u, Figure f) => (f.Name is "Man" ? "Soldier" : f.Name) + (f.Weapon is null ? "" : $" with {f.Weapon.Name}") + (f.Extra is null ? "" : $" and {f.Extra.Name}") +
            (u.Type == UnitType.Artillery && f.Weapon is null ? $" for {u.Name}" : "");
    }

    /// <summary>One unit: its cost, its men and weapons, and its rules.</summary>
    private void Unit(XElement source, Unit u, BookEntry? entry, SortedDictionary<string, string> explained)
    {
        Need(80);
        Space(8);
        Pair(u.Name, $"{u.Quality} ({u.Points} pts)", 10, true, true);
        if (u.IsVehicle)
        {
            Said("Damage Value:", $"{u.DamageValue switch { <= 6 => "Soft-skinned vehicle", 7 => "Armoured car/carrier", 8 => "Light tank", 9 => "Medium tank", 10 => "Heavy tank", _ => "Super-heavy tank" }} ({u.DamageValue}+)");
            if (u.TransportCapacity > 0) Said("Transport:", u.TransportCapacity.ToString(CultureInfo.InvariantCulture));
            if (u.Tow.Count > 0) Said("Tow:", string.Join("; ", u.Tow.Select(t => WeaponChart.Find(t)?.Name ?? t)));
        }
        else
        {
            var leaders = u.Figures.Where(f => f.Leader).GroupBy(f => f.Name).Select(g => $"{g.Count()} {g.Key}");
            var others = u.Figures.Count(f => !f.Leader) is var n and > 0 ? [$"{n} {(u.Type == UnitType.Artillery ? "crew" : n == 1 ? "Soldier" : "Soldiers")}"] : Array.Empty<string>();
            Said("Composition:", string.Join(" + ", leaders.Concat(others)) + (source.Flag("spotter") ? " + 1 Spotter" : ""));
        }

        var weapons = u.Guns.Select(g => (g.Weapon, Place: u.IsVehicle ? g.Mount.ToString() : "")).Concat(u.Figures.Where(f => f.Weapon is not null).Select(f => (Weapon: f.Weapon!, Place: "")))
            .Concat(u.Figures.Where(f => f.Extra is not null).Select(f => (Weapon: f.Extra!, Place: ""))).GroupBy(x => (x.Weapon.Id, x.Place)).Select(g => (g.First().Weapon, g.Key.Place, Count: g.Count())).ToList();
        var rules = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var r in u.SpecialRules)
        {
            rules.Add(RuleText.NameOf(r));
            explained[RuleText.NameOf(r)] = RuleText.Find(r)?.Text ?? "Has no effect in the simulator.";
        }
        if (weapons.Count > 0)
        {
            Space(4);
            Table(["Weapon", "Type", "Range", "Shots", "Pen", "Special Rules"], [Wide - 330, 46, 60, 44, 40, 140], weapons.Select(w =>
            {
                // A crew in a hull needs no second man, and a mount turns by itself
                var own = Of(w.Weapon).Where(r => !u.IsVehicle || r.Name is not ("Team weapon" or "Fixed")).ToList();
                foreach (var (name, text) in own) explained[name] = text;
                return new[] { $"{w.Count} x {w.Weapon.Name}{(w.Place.Length > 0 ? $" ({Spaced(w.Place)})" : "")}", w.Weapon.Heavy ? "H" : "S", Range(w.Weapon), w.Weapon.Shots.ToString(CultureInfo.InvariantCulture),
                    w.Weapon.Pen > 0 ? w.Weapon.Pen.ToString(CultureInfo.InvariantCulture) : "-", own.Count == 0 ? "-" : string.Join(", ", own.Select(o => o.Name)) };
            }), 9, middle: true);
        }
        if (entry is not null)
        {
            var taken = BookEntry.ReadChoices(source.Text("options")).Select(c => (Option: entry.Options.FirstOrDefault(o => o.Id.Equals(c.Key, StringComparison.OrdinalIgnoreCase)), c.Value)).Where(x => x.Option is not null);
            if (string.Join(",", taken.Select(x => x.Option!.Text.TrimEnd('.') + (x.Value > 1 ? $" x {x.Value}" : ""))) is { Length: > 0 } options) Said("Options:", options);
        }
        if (rules.Count > 0) Said("Special Rules:", string.Join(", ", rules));
        Space(6);
    }

    /// <summary>"FrontLeft" as "front left".</summary>
    private static string Spaced(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) ? $" {char.ToLowerInvariant(c)}" : char.ToLowerInvariant(c).ToString()));

    /// <summary>A weapon's range as the list shows it.</summary>
    private static string Range(Weapon w) => w.Mortar ? $"{Math.Max(w.MinRange, w.IndirectMin):0}-{w.MaxRange:0}\"" : w.MinRange > 0 ? $"{w.MinRange:0}-{w.Range:0}\"" : $"{w.Range:0}\"";

    /// <summary>What a weapon can do beyond its numbers, as names with an explanation.</summary>
    private static IEnumerable<(string Name, string Text)> Of(Weapon w)
    {
        if (w.Assault) yield return ("Assault", "No penalty for firing on the move, and its bearer fights as a tough fighter in an assault.");
        if (w.Team) yield return ("Team weapon", "Needs two men. With only one left it is harder to hit with.");
        if (w.Fixed) yield return ("Fixed", "Fires to its front only. It cannot move and fire: an Advance only turns it.");
        if (w.OneShot) yield return ("One shot", "Can be fired once in a game.");
        if (w.ShapedCharge) yield return ("Shaped charge", "Its penetration is the same at every range.");
        if (w.Flamethrower) yield return ("Flamethrower", "Ignores cover, and the target has to test its morale. It can run out of fuel.");
        if (w.Mortar) yield return ("Indirect fire", "Fires over things in the way. It ranges in on a target that stays where it is.");
        if (w.Howitzer) yield return ("Howitzer", $"Fires straight at a target, or over things in the way at {w.IndirectMin:0}-{w.IndirectMax:0}\".");
        if (w.Sniper) yield return ("Sniper", "Better to hit with, ignores the target's cover, and can pick out one man.");
        if (w.MultipleLauncher) yield return ("Multiple launcher", "Its rockets come down on every enemy unit near the target, each on a 6.");
        if (w.SlowReload) yield return ("Slow to reload", "Has to be loaded again with a Rally order after it has fired.");
        if (w.He > 0) yield return ($"HE {w.He}\"", $"Fires a shell with a blast {w.He}\" across.");
    }

    // ======================================================================== The pages

    private const double Width = 595.92, Height = 841.92, Left = 39, Wide = 518.5, Top = 42, Bottom = 52;
    private readonly List<StringBuilder> _pages = [new()];
    private double _y = Top;

    /// <summary>Starts a new page.</summary>
    private void NewPage() { _pages.Add(new()); _y = Top; }
    /// <summary>Leaves room, except at the top of a page.</summary>
    private void Space(double h) { if (_y > Top) _y += h; }
    /// <summary>Starts a new page when there is not enough room left.</summary>
    private void Need(double h) { if (_y + h > Height - Bottom) NewPage(); }

    /// <summary>A number as PDF files write it.</summary>
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <param name="font">1 upright, 2 bold, 3 slanted.</param>
    private void Write(double x, double baseline, double size, int font, string text)
    {
        if (text.Length == 0) return;
        _pages[^1].Append("BT /F").Append(font).Append(' ').Append(N(size)).Append(" Tf ").Append(N(x)).Append(' ').Append(N(Height - baseline)).Append(" Td (");
        foreach (var c in text)
        {
            var code = Code(c);
            if (code is '(' or ')' or '\\') _pages[^1].Append('\\');
            _pages[^1].Append((char)code);
        }
        _pages[^1].Append(") Tj ET\n");
    }

    /// <summary>Some text, over as many lines as it takes.</summary>
    private void Line(string text, double size, bool bold = false, bool slanted = false)
    {
        foreach (var l in Wrap(text, size, bold, Wide))
        {
            Need(size * 1.45);
            Write(Left, _y + size, size, bold ? 2 : slanted ? 3 : 1, l);
            _y += size * 1.45;
        }
    }

    /// <summary>Plain text over the whole width.</summary>
    private void Flow(string text, double size) => Line(text, size);

    /// <summary>Text in the middle of the page.</summary>
    private void Centred(string text, double size, bool bold, double advance)
    {
        foreach (var l in Wrap(text, size, bold, Wide * 0.8))
        {
            Write(Left + (Wide - Measure(l, size, bold)) / 2, _y + size, size, bold ? 2 : 1, l);
            _y += advance;
        }
    }

    /// <summary>One text at the left and another at the right of the same line.</summary>
    private void Pair(string left, string right, double size, bool bold, bool slanted)
    {
        var free = Wide - Measure(right, size, false) - 14;
        var first = true;
        foreach (var l in Wrap(left, size, bold, free))
        {
            Write(Left, _y + size, size, bold ? 2 : 1, l);
            if (first) Write(Left + Wide - Measure(right, size, false), _y + size, size, slanted ? 3 : 1, right);
            first = false;
            _y += size * 1.45;
        }
    }

    /// <summary>A bold label, and what it says behind it and on the lines below.</summary>
    private void Said(string label, string text)
    {
        const double size = 10;
        var start = Measure(label + " ", size, true);
        Space(4);
        var first = true;
        foreach (var l in Wrap(text, size, false, Wide, start))
        {
            Need(size * 1.35);
            if (first) Write(Left, _y + size, size, 2, label);
            Write(Left + (first ? start : 0), _y + size, size, 1, l);
            first = false;
            _y += size * 1.35;
        }
    }

    /// <summary>A table. Its head is repeated when it goes on over the page.</summary>
    private void Table(string[] head, double[] widths, IEnumerable<string[]> rows, double size, bool middle = false, bool bold = false)
    {
        const double pad = 4;
        var step = size * 1.3;
        void Row(string[] cells, bool header)
        {
            var parts = cells.Select((c, i) => Wrap(c, size, header && bold, widths[i] - 2 * pad)).ToArray();
            var h = parts.Max(p => p.Count) * step + 5;
            if (_y + h > Height - Bottom) { NewPage(); if (!header) Row(head, true); }
            var x = Left;
            for (var i = 0; i < cells.Length; i++)
            {
                _pages[^1].Append(header ? "0.99 0.975 0.945 rg " : "1 1 1 rg ").Append("0.8 0.8 0.8 RG 0.6 w ").Append(N(x)).Append(' ').Append(N(Height - _y - h)).Append(' ').Append(N(widths[i])).Append(' ').Append(N(h)).Append(" re B 0 0 0 rg\n");
                var centre = middle && i > 0 && i < cells.Length - 1;
                var y = _y + 2.5 + (h - 5 - parts[i].Count * step) / 2;
                foreach (var l in parts[i])
                {
                    Write(centre ? x + (widths[i] - Measure(l, size, false)) / 2 : x + pad, y + size, size, header && bold ? 2 : 1, l);
                    y += step;
                }
                x += widths[i];
            }
            _y += h;
        }
        Row(head, true);
        foreach (var r in rows) Row(r, false);
    }

    /// <summary>Breaks a text into lines that fit a width.</summary>
    private static List<string> Wrap(string text, double size, bool bold, double width, double start = 0)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(Pieces))
        {
            var longer = line.Length == 0 ? word.Text : line + (word.Joined ? "" : " ") + word.Text;
            if (line.Length > 0 && Measure(longer, size, bold) > width - (lines.Count == 0 ? start : 0)) { lines.Add(line); line = word.Text; }
            else line = longer;
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line);
        return lines;

        // Options stand behind their commas without a space, as on Warlord's lists; the line may break there
        static IEnumerable<(string Text, bool Joined)> Pieces(string w)
        {
            var parts = w.Split(',');
            for (var i = 0; i < parts.Length; i++)
                if (parts[i].Length > 0 || i < parts.Length - 1) yield return (parts[i] + (i < parts.Length - 1 ? "," : ""), i > 0);
        }
    }

    // ======================================================================== Letters

    // The widths of Helvetica, from the space on, in thousandths of the size
    private static readonly int[] Plain = [278,278,355,556,556,889,667,191,333,333,389,584,278,333,278,278,556,556,556,556,556,556,556,556,556,556,278,278,584,584,584,556,1015,667,667,722,722,667,611,778,722,278,500,667,556,833,722,778,667,778,722,667,611,722,667,944,667,667,611,278,278,278,469,556,333,556,556,500,556,556,278,556,556,222,222,500,222,833,556,556,556,556,333,500,278,556,500,722,500,500,500,334,260,334,584,350,556,350,222,556,333,1000,556,556,333,1000,667,333,1000,350,611,350,350,222,222,333,333,350,556,1000,333,1000,500,333,944,350,500,667,278,333,556,556,556,556,260,556,333,737,370,556,584,333,737,552,400,549,333,333,333,576,537,333,333,333,365,556,834,834,834,611,667,667,667,667,667,667,1000,722,667,667,667,667,278,278,278,278,722,722,778,778,778,778,778,584,778,722,722,722,722,667,667,611,556,556,556,556,556,556,889,500,556,556,556,556,278,278,278,278,556,556,556,556,556,556,556,549,611,556,556,556,556,500,556,500];
    private static readonly int[] Bold = [278,333,474,556,556,889,722,238,333,333,389,584,278,333,278,278,556,556,556,556,556,556,556,556,556,556,333,333,584,584,584,611,975,722,722,722,722,667,611,778,722,278,556,722,611,833,722,778,667,778,722,667,611,722,667,944,667,667,611,333,278,333,584,556,333,556,611,556,611,556,333,611,611,278,278,556,278,889,611,611,611,611,389,556,333,611,556,778,556,556,500,389,280,389,584,350,556,350,278,556,500,1000,556,556,333,1000,667,333,1000,350,611,350,350,278,278,500,500,350,556,1000,333,1000,556,333,944,350,500,667,278,333,556,556,556,556,280,556,333,737,370,556,584,333,737,552,400,549,333,333,333,576,556,333,333,333,365,556,834,834,834,611,722,722,722,722,722,722,1000,722,667,667,667,667,278,278,278,278,722,722,778,778,778,778,778,584,778,722,722,722,722,667,667,611,556,556,556,556,556,556,889,556,556,556,556,556,278,278,278,278,611,611,611,611,611,611,611,549,611,611,611,611,611,556,611,556];

    /// <summary>Letters of the army books' languages that the usual set does not have, with the names that fonts give them.</summary>
    private static readonly (char Letter, string Name)[] More = [('ż', "zdotaccent"), ('Ż', "Zdotaccent"), ('ł', "lslash"), ('Ł', "Lslash"), ('ą', "aogonek"), ('ę', "eogonek"), ('ć', "cacute"), ('ń', "nacute"), ('ś', "sacute"), ('ź', "zacute"),
        ('ő', "ohungarumlaut"), ('ű', "uhungarumlaut"), ('č', "ccaron"), ('ř', "rcaron"), ('ě', "ecaron"), ('ā', "amacron"), ('ō', "omacron"), ('ū', "umacron")];
    /// <summary>What stands between 128 and 159 in the Windows set.</summary>
    private const string Upper = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008dŽ\u008f\u0090‘’“”•–—˜™š›œ\u009džŸ";

    /// <summary>The letter's number in the font. The numbers from 1 on are those of the letters in More.</summary>
    private static int Code(char c)
    {
        if (c is >= ' ' and < '\u007f' or >= '\u00a0' and <= '\u00ff') return c;
        if (Upper.IndexOf(c) is var u and >= 0) return 128 + u;
        if (Array.FindIndex(More, m => m.Letter == c) is var at and >= 0) return at >= 9 ? at + 5 : at + 1;
        var bare = c.ToString().Normalize(NormalizationForm.FormD)[0];
        return bare < '\u007f' && bare > ' ' ? bare : '?';
    }

    /// <summary>How wide a text is, from the widths of the letters in Helvetica.</summary>
    private static double Measure(string text, double size, bool bold) =>
        text.Sum(c => Code(c) is >= 32 and var k ? (bold ? Bold : Plain)[k - 32] : 556) * size / 1000;

    // ======================================================================== The file

    /// <summary>Writes the PDF file. The army itself goes along as an attachment, so that it can be imported without loss.</summary>
    private byte[] File(XElement source, string name)
    {
        var latin = Encoding.Latin1;
        var file = new MemoryStream();
        var places = new SortedDictionary<int, long>();
        void Put(string s) => file.Write(latin.GetBytes(s));
        void Object(int id, string dict, byte[]? body = null)
        {
            places[id] = file.Position;
            Put($"{id} 0 obj\n{dict}\n");
            if (body is not null) { Put("stream\n"); file.Write(body); Put("\nendstream\n"); }
            Put("endobj\n");
        }
        static byte[] Zip(byte[] b) { var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Optimal, true)) z.Write(b); return m.ToArray(); }
        // Text for the reader's title bar, in the only set that has every letter
        static string Wide(string s) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(s)) + ">";

        const int first = 20;
        Put("%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n");
        Object(1, "<</Type /Catalog /Pages 2 0 R /Names <</EmbeddedFiles <</Names [(army.xml) 8 0 R]>>>>>>");
        Object(2, $"<</Type /Pages /Count {_pages.Count} /MediaBox [0 0 {N(Width)} {N(Height)}] /Resources <</Font <</F1 3 0 R /F2 4 0 R /F3 5 0 R>>>> /Kids [{string.Join(" ", _pages.Select((_, i) => $"{first + 2 * i} 0 R"))}]>>");
        var more = string.Join(" ", More.Select(m => $"{Code(m.Letter)} /{m.Name}"));
        foreach (var (id, font, widths) in new[] { (3, "Helvetica", Plain), (4, "Helvetica-Bold", Bold), (5, "Helvetica-Oblique", Plain) })
            Object(id, $"<</Type /Font /Subtype /Type1 /BaseFont /{font} /Encoding <</Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [{more}]>> /FirstChar 1 /LastChar 255 /Widths [{string.Join(" ", Enumerable.Repeat(556, 31).Concat(widths))}]>>");
        Object(6, $"<</Title {Wide(name)} /Creator (Bolt Action battle simulator)>>");
        var xml = new UTF8Encoding(false).GetBytes(new XDocument(new XDeclaration("1.0", "utf-8", null), source).ToString());
        Object(7, $"<</Type /EmbeddedFile /Subtype /text#2Fxml {Mark}{xml.Length}>>", xml);
        Object(8, $"<</Type /Filespec /F (army.xml) /UF (army.xml) /Desc {Wide(name)} /EF <</F 7 0 R>>>>");
        for (var i = 0; i < _pages.Count; i++)
        {
            var foot = $"Page {i + 1} of {_pages.Count}";
            var body = Zip(latin.GetBytes($"{_pages[i]}BT /F1 7.5 Tf {N((Width - Measure(foot, 7.5, false)) / 2)} 22 Td ({foot}) Tj ET\n"));
            Object(first + 2 * i, $"<</Type /Page /Parent 2 0 R /Contents {first + 2 * i + 1} 0 R>>");
            Object(first + 2 * i + 1, $"<</Filter /FlateDecode /Length {body.Length}>>", body);
        }
        var table = file.Position;
        var size = places.Keys.Max() + 1;
        Put($"xref\n0 {size}\n0000000000 65535 f \n");
        for (var i = 1; i < size; i++) Put(places.TryGetValue(i, out var at) ? $"{at:0000000000} 00000 n \n" : "0000000000 00000 f \n");
        Put($"trailer\n<</Size {size} /Root 1 0 R /Info 6 0 R>>\nstartxref\n{table}\n%%EOF\n");
        return file.ToArray();
    }

    private const string Mark = "/BoltActionArmy true /Length ";

    /// <summary>The army file inside a PDF that this program made; null when there is none that can be read.</summary>
    internal static XElement? Inside(byte[] pdf)
    {
        ReadOnlySpan<byte> data = pdf;
        if (data.IndexOf(Encoding.ASCII.GetBytes(Mark)) is var at && at < 0) return null;
        data = data[(at + Mark.Length)..];
        var end = data.IndexOf(">>\nstream\n"u8);
        if (end is < 1 or > 9 || !int.TryParse(Encoding.ASCII.GetString(data[..end]), NumberStyles.None, CultureInfo.InvariantCulture, out var length) || end + 10 + length > data.Length) return null;
        try
        {
            var army = XElement.Parse(new UTF8Encoding(false, true).GetString(data.Slice(end + 10, length)));
            ArmyFile.Read(army);
            return army;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or XmlMistakeException or InvalidDataException or ArgumentException) { return null; }
    }
}
