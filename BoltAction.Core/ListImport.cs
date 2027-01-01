using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>An army made from a printed list, and what the player should look at.</summary>
/// <param name="Units">How many units the list has.</param>
/// <param name="Exact">How many of them are in the army with the points that the list gives.</param>
public sealed record ImportedList(XElement Army, IReadOnlyList<string> Notes, int Units, int Exact)
{
    /// <summary>What the player is told after the import.</summary>
    public string Summary => (Exact == Units ? $"All {Units} units were read" : $"{Exact} of {Units} units were found in the army book") + " and cost what the list says." +
        (Notes.Count == 0 ? "" : "\n\nPlease look at:\n" + string.Join("\n", Notes.Take(14).Select(n => "• " + n)) + (Notes.Count > 14 ? $"\n… and {Notes.Count - 14} more." : ""));
}

/// <summary>
/// Turns army lists that other army builders print as PDF into armies. Names, quality and options are looked up in the army books;
/// the points of each unit show whether its options were understood. What was not is reported, never guessed.
/// </summary>
public static partial class ListImport
{
    /// <summary>A unit as the list describes it.</summary>
    private sealed class Listed
    {
        /// <summary>Its name in the list.</summary>
        public required string Name;
        /// <summary>The unit of the army book that the name stands for; null when none fits.</summary>
        public BookEntry? Entry;
        /// <summary>Its quality, if the list gives one.</summary>
        public Quality? Quality;
        /// <summary>Its cost, if the list gives one.</summary>
        public int? Points;
        /// <summary>The lines below its name.</summary>
        public readonly List<string> Text = [];
        /// <summary>Options that have a line and a price of their own.</summary>
        public readonly List<(string Text, int Cost)> Priced = [];
        /// <summary>The unit's name is that of one of the entry's options, such as another rocket launcher.</summary>
        public BookOption? Variant;
    }

    /// <summary>A platoon of the list.</summary>
    private sealed class Group { public required string Name, Type; public readonly List<Listed> Units = []; }

    [GeneratedRegex(@"\b(Inexperienced|Inexp|Regular|Reg|Veteran|Vet)\b\.?")] private static partial Regex QualityWord();
    [GeneratedRegex(@"[(\[]?\s*\b(\d[\d,]*)\s*(?:pts|points|pt)\b\.?\s*[)\]]?", RegexOptions.IgnoreCase)] private static partial Regex PointsWord();
    [GeneratedRegex(@"\b(Rifle|Infantry|Engineers?|Heavy Weapons?|Artillery|Armou?red|Tank|Recce|Reconnaissance)\s+Platoon\b", RegexOptions.IgnoreCase)] private static partial Regex PlatoonWord();
    [GeneratedRegex(@"^\s*(?:Unit\s+)?Options?\s*:\s*", RegexOptions.IgnoreCase)] private static partial Regex OptionsLabel();
    [GeneratedRegex(@"^\s*(Composition|Weapons?|Special Rules?|Damage Value|Transport|Tow|Cost|Notes?|Name|Page \d+)\b\s*:?", RegexOptions.IgnoreCase)] private static partial Regex OtherLabel();
    [GeneratedRegex(@"(?:^|\s)(?:x\s*(\d+)|(\d+)\s*x)(?=\s|$)|^\+?\s*(\d+)\s+", RegexOptions.IgnoreCase)] private static partial Regex CountWord();

    [GeneratedRegex(@"\((?:\d ?){2,5}(?=pts)", RegexOptions.IgnoreCase)] private static partial Regex SplitPoints();

    /// <summary>Easy Army: a name, the book and page it is from in brackets, and the price at the end of the line.</summary>
    [GeneratedRegex(@"^(?<name>.+?)\s*\((?:[^()]|\([^()]*\))*\bpage\s*\d+\s*\)\s*(?<rest>.*?)\s*(?<cost>-?\d+)\s*$", RegexOptions.IgnoreCase)] private static partial Regex PageLine();
    /// <summary>Roman numbers whose I was recognised as an L or a 1.</summary>
    [GeneratedRegex(@"\b(?=[Il1]*[Il])I[l1I]{1,2}(?=\s|$|,)|\b[l1]V\b")] private static partial Regex Roman();

    /// <exception cref="InvalidDataException">The file cannot be read, or has no army list that is in the books.</exception>
    public static ImportedList FromPdf(string path, IReadOnlyList<Book> books, Func<PdfPicture, IReadOnlyList<PictureWord>>? look = null)
    {
        var data = File.ReadAllBytes(path);
        // A list that was exported here has its army file inside
        if (ListExport.Inside(data) is { } army)
        {
            var units = army.Elements("Platoon").Elements("Unit").Count();
            return new(army, Book.Check(books, army), units, units);
        }
        return FromLines(PdfText.Read(data, look), books, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>Makes an army from the lines of a list. The book in which most of its units are found is the one that counts.</summary>
    public static ImportedList FromLines(IReadOnlyList<PdfLine> lines, IReadOnlyList<Book> books, string fileName)
    {
        // Recognised text can have a gap inside a number
        lines = [.. lines.Select(l => l with { Pieces = [.. l.Pieces.Select(p => p with { Text = Roman().Replace(SplitPoints().Replace(p.Text, m => m.Value.Replace(" ", "") + " "), m => m.Value.EndsWith('V') ? "IV" : new string('I', m.Length)) })] })];
        if (books.Count == 0) throw new InvalidDataException("The army books are missing, so the list cannot be looked up in them.");
        if (lines.Count == 0) throw new InvalidDataException("This PDF has no text in it. It may be a scan or a picture of a list.");
        var (book, groups) = Candidates(lines, books).Select(b => (Book: b, Groups: Units(lines, b))).MaxBy(x => x.Groups.Sum(g => g.Units.Count(u => u.Entry is not null)));
        if (!groups.Any(g => g.Units.Any(u => u.Entry is not null))) throw new InvalidDataException("No units of the army books were found in this PDF. Is it an army list for Bolt Action, third edition?");
        return Make(lines, books, book, groups, fileName);
    }

    // ======================================================================== What the list says

    /// <summary>The books whose nation the first lines name; all of them when none does.</summary>
    private static IEnumerable<Book> Candidates(IReadOnlyList<PdfLine> lines, IReadOnlyList<Book> books)
    {
        var head = $" {Words(string.Join(" ", lines.Take(40).Select(l => l.Text)))} ";
        int Named(Book b) => new[] { b.Title }.Concat(b.Nation switch
        {
            "gb" => ["britain", "british", "united kingdom"], "usa" => ["united states", "us", "usa", "american"], "ussr" => ["soviet", "russia", "ussr"],
            "japan" => ["japan", "japanese"], "commonwealth" => ["commonwealth"], _ => b.Forces.Count == 1 ? [b.Forces[0].Name] : Array.Empty<string>()
        }).Select(n => head.IndexOf($" {Words(n)} ", StringComparison.Ordinal)).Where(at => at >= 0).DefaultIfEmpty(int.MaxValue).Min();
        // The one named first counts when several fit equally well
        var named = books.Where(b => Named(b) < int.MaxValue).OrderBy(Named).ToList();
        return named.Count > 0 ? named : books;
    }

    /// <summary>Splits the list into platoons and units. Every line belongs to the unit above it.</summary>
    private static List<Group> Units(IReadOnlyList<PdfLine> lines, Book book)
    {
        var groups = new List<Group>();
        Listed? unit = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var text = line.Text;
            if (PlatoonWord().Match(text) is { Success: true } p && !text.Contains(':') && text.Length < 90 && Header(line, i, book) is null)
            {
                var type = p.Groups[1].Value.ToLowerInvariant() switch
                {
                    "rifle" or "infantry" => "Rifle", "artillery" => "Artillery", "recce" or "reconnaissance" => "Recce",
                    var t when t.StartsWith("eng") => "Engineer", var t when t.StartsWith("heavy") => "Heavy Weapons", _ => "Armoured"
                };
                groups.Add(new() { Type = type, Name = Unique(type + " Platoon") });
                unit = null;
                continue;
            }
            if (Header(line, i, book) is { } found)
            {
                if (groups.Count == 0) groups.Add(new() { Type = "Rifle", Name = "Rifle Platoon" });
                // The name stood alone on the line above, and this one has its points
                if (unit is { Points: null, Quality: null, Text.Count: 0 } && found.Name.StartsWith(unit.Name, StringComparison.Ordinal)) (unit.Points, unit.Quality) = (found.Points, found.Quality);
                else groups[^1].Units.Add(unit = found);
                continue;
            }
            // The rules at the end of a list belong to no unit
            if (Regex.IsMatch(text, @"^\s*((Army|Unit|\w+ Army) )?Special Rules\s*$", RegexOptions.IgnoreCase)) unit = null;
            if (unit is null) continue;
            if (PageLine().Match(text) is { Success: true } extra)
            {
                var price = int.Parse(extra.Groups["cost"].Value, CultureInfo.InvariantCulture);
                unit.Priced.Add(($"{extra.Groups["name"].Value} {extra.Groups["rest"].Value}".Trim(), price));
                unit.Points += price;
                continue;
            }
            unit.Quality ??= ReadQuality(text);
            if (unit.Points is null && PointsWord().Match(text) is { Success: true } cost) unit.Points = Number(cost.Groups[1].Value);
            unit.Text.Add(text);
        }
        return groups;

        string Unique(string name) => groups.Any(g => g.Name == name) ? Templates.Unique(name, groups.Select(g => (string?)g.Name)) : name;

        // A line that starts a unit: its name with its quality or points, or a name that is exactly in the book
        Listed? Header(PdfLine l, int at, Book b)
        {
            var whole = l.Text;
            if (PageLine().Match(whole) is { Success: true } paged)
            {
                if (ReadQuality(paged.Groups["rest"].Value) is not { } level) return null;
                return Named(b, new() { Name = paged.Groups["name"].Value.Trim(), Quality = level, Points = Number(paged.Groups["cost"].Value) });
            }
            if (whole.Length > 160 || OtherLabel().IsMatch(whole) || OptionsLabel().IsMatch(whole)) return null;
            var points = PointsWord().Match(whole);
            // The last one: "Veteran" can be part of a name
            var quality = QualityWord().Matches(whole).LastOrDefault();
            var priced = points.Success && quality is not null;
            var name = PointsWord().Replace(quality is null ? whole : whole.Remove(quality.Index, quality.Length), " ");
            name = Regex.Replace(name, @"\(\s*\)|\[\s*\]|^\s*\d+\s*x\s+|\s+x\s*\d+\s*$", " ").Trim(' ', '-', '–', ',', ':', '|', '.', '•', '*');
            if (priced)
            {
                // A long name is broken over two lines, around or below the line with the points
                bool Beside(int j) => j >= 0 && j < lines.Count && lines[j].Page == l.Page && Math.Abs(lines[j].Y - l.Y) <= 1.6 * l.Pieces[0].Size && lines[j].Pieces.Count == 1 &&
                    !lines[j].Text.Contains(':') && !PointsWord().IsMatch(lines[j].Text);
                if (name.Length == 0) name = $"{(Beside(at - 1) ? lines[at - 1].Text : "")} {(Beside(at + 1) ? lines[at + 1].Text : "")}".Trim();
                else if (Beside(at + 1) && lines[at + 1].Pieces[0].Bold == l.Pieces[0].Bold && Score(b, $"{name} {lines[at + 1].Text}").Value > Score(b, name).Value) name += " " + lines[at + 1].Text;
                if (!name.Any(char.IsLetter) || PlatoonWord().IsMatch(name) && Score(b, name).Value < 0.8) return null;
            }
            else if (name.Length < 4) return null;
            var (entry, value) = Score(b, name);
            if (!priced && (value < 0.96 || !(points.Success || quality is not null || Costed(at + 1)))) return null;
            return Named(b, new() { Name = name, Quality = ReadQuality(whole), Points = points.Success ? Number(points.Groups[1].Value) : null });
        }

        static Listed Named(Book b, Listed u)
        {
            var (entry, value) = Score(b, u.Name);
            if (value < 0.9)
                foreach (var e in b.Entries)
                    if (e.Options.FirstOrDefault(o => IsVariant(o, u.Name)) is { } o) { (u.Entry, u.Variant) = (e, o); return u; }
            u.Entry = value >= 0.66 ? entry : null;
            return u;
        }

        // The points can be on one of the lines below the name
        bool Costed(int from) => Enumerable.Range(from, 3).Any(j => j < lines.Count && (PointsWord().IsMatch(lines[j].Text) || QualityWord().IsMatch(lines[j].Text)));
    }

    /// <summary>The last quality named in a text, whole or shortened.</summary>
    private static Quality? ReadQuality(string text) => QualityWord().Matches(text).LastOrDefault() is { } m
        ? m.Value[0] switch { 'I' => Core.Quality.Inexperienced, 'V' => Core.Quality.Veteran, _ => Core.Quality.Regular } : null;

    /// <summary>A number with or without commas.</summary>
    private static int Number(string s) => int.TryParse(s.Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    // ======================================================================== Names

    /// <summary>Small letters without accents or punctuation, a space between words.</summary>
    private static string Words(string s)
    {
        var b = new StringBuilder();
        foreach (var c in s.Replace("ß", "ss").Replace('ø', 'o').Replace('ł', 'l').Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            else if (c is not ('\'' or '’') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && b.Length > 0 && b[^1] != ' ') b.Append(' ');
        return b.ToString().Trim();
    }

    /// <summary>The unit of the book whose name is most like this one, and how much.</summary>
    private static (BookEntry? Entry, double Value) Score(Book book, string name) =>
        book.Entries.Select(e => (Entry: (BookEntry?)e, Value: Math.Max(Alike(e.Name, name), 0.99 * Alike(Bare(e.Name), Bare(name))))).Append((Entry: null, Value: 0)).MaxBy(x => x.Value);

    /// <summary>Without what is said in brackets.</summary>
    private static string Bare(string s) => Regex.Replace(s, @"\([^)]*\)?", " ") is var t && t.Trim().Length > 2 ? t : s;

    /// <summary>1 for the same name, however it is spaced; the share of equal letter pairs otherwise. Other numbers make it another vehicle.</summary>
    private static double Alike(string a, string b)
    {
        string x = Words(a), y = Words(b);
        string p = x.Replace(" ", ""), q = y.Replace(" ", "");
        if (p.Length == 0 || q.Length == 0) return 0;
        if (p == q) return 1;
        static List<string> Pairs(string s) => [.. Enumerable.Range(0, Math.Max(0, s.Length - 1)).Select(i => s.Substring(i, 2))];
        static string Marks(string s) => string.Join(" ", s.Split(' ').Where(w => w.Any(char.IsDigit) || w is "i" or "ii" or "iii" or "iv" or "v" or "vi" or "vii" or "viii").Order());
        var other = Pairs(q);
        var all = p.Length + q.Length - 2.0;
        var same = Pairs(p).Count(other.Remove);
        return Math.Min(0.95, 2 * same / Math.Max(1, all)) - (Marks(x) == Marks(y) ? 0 : 0.2);
    }

    // ======================================================================== Options

    private static readonly HashSet<string> Small = ["a", "an", "the", "and", "to", "up", "of", "for", "may", "be", "have", "has", "with", "its", "their", "add", "added", "additional", "extra", "more", "one", "any", "per", "each",
        "replace", "take", "give", "given", "upgrade", "make", "nco", "leader", "officer", "squad", "loader", "unit", "all", "german", "instead", "x", "in", "or", "rifles", "nco's", "ncos", "crew"];

    /// <summary>The words of an option that say what it is.</summary>
    private static List<string> Meaning(string text)
    {
        text = Regex.Replace(text, @"\s*\((SMG|LMG|MMG|HMG|BAR|AT)\)|of its platoon", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"^.*\breplace\b.+?\bwith\b", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"^[^:]{0,14}:", "");
        var s = $" {Words(text)} ".Replace(" smg ", " submachine gun ").Replace(" sub machine gun ", " submachine gun ").Replace(" lmg ", " light machine gun ").Replace(" mmg ", " medium machine gun ").Replace(" hmg ", " heavy machine gun ")
            .Replace(" submachine guns ", " submachine gun ").Replace(" co axial ", " coaxial ").Replace(" anti tank ", " antitank ").Replace(" at ", " antitank ").Replace(" automatic cannon ", " autocannon ")
            .Replace(" soldier ", " man ").Replace(" soldiers ", " man ").Replace(" men ", " man ").Replace(" model ", " man ").Replace(" models ", " man ").Replace(" forward facing ", " front ");
        return [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Small.Contains(w) && !(w.All(char.IsDigit) && w.Length < 3)).Select(w => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w)];
    }

    /// <summary>Some options make another unit of it: "Howling Cow: crew of two" has its name in front.</summary>
    private static bool IsVariant(BookOption o, string name) => o.Text.IndexOf(':') is var at and > 5 && Words(o.Text[..at]) is var own &&
        !Regex.IsMatch(own, @"^(nco|leader|any|up to|front|rear|turret|hull|officer|option)\b") && $" {Words(name)} ".Contains($" {own} ");

    /// <summary>How well an option fits what the list says, from 0 to 1.</summary>
    private static double Fits(BookOption o, string phrase)
    {
        if (IsVariant(o, phrase)) return 1;
        List<string> a = Meaning(o.Text), b = Meaning(phrase);
        if (b.Count == 0) return 0;
        var left = a.ToList();
        var same = b.Count(left.Remove);
        var value = a.Count == 0 ? 0 : 2.0 * same / (a.Count + b.Count);
        // Who gets it: the leader or the men
        var who = Regex.Match(phrase, @"^\s*(NCO|Officer|Leader|Squad|Men|Crew)\b", RegexOptions.IgnoreCase);
        if (who.Success)
        {
            var leader = who.Value.Trim().ToLowerInvariant() is "nco" or "officer" or "leader";
            var fits = o.Text.StartsWith("Any", StringComparison.OrdinalIgnoreCase) || o.Text.StartsWith("NCO and", StringComparison.OrdinalIgnoreCase) || leader == Regex.IsMatch(o.Text, "^(Leader|NCO)", RegexOptions.IgnoreCase);
            value -= fits ? 0 : 0.12;
        }
        return value;
    }

    /// <summary>Takes the number off a phrase such as "2 panzerfausts".</summary>
    private static (string Text, int Count) Counted(string phrase)
    {
        var count = 1;
        var text = CountWord().Replace(phrase, m =>
        {
            count = Math.Clamp(Number(m.Groups.Cast<System.Text.RegularExpressions.Group>().Skip(1).First(g => g.Success).Value), 1, 40);
            return " ";
        }, 1);
        return (text.Trim(), count);
    }

    /// <summary>The options that the text below a unit's name speaks of. Labelled is true when the list has a line for them.</summary>
    private static (List<string> Phrases, bool Labelled) Phrases(Listed u)
    {
        var said = new StringBuilder();
        bool inside = false, labelled = false;
        foreach (var line in u.Text)
        {
            if (OptionsLabel().Match(line) is { Success: true } m) { inside = labelled = true; said.Append(line[m.Length..]).Append('\n'); }
            else if (OtherLabel().IsMatch(line)) inside = false;
            else if (inside) said.Append(line).Append('\n');
        }
        // A list without a line for options: every part of the text may be one
        if (!labelled) foreach (var line in u.Text.Where(l => l.Length < 200)) said.Append(Regex.Replace(line, @"[,;•·|]|\s{2,}", ",\n")).Append(",\n");
        // Commas between options have no space behind them, unless the line ends there; others can be part of the text
        var parts = Regex.Split(said.ToString(), @",(?=[^\s])|,\s*\n|;|•");
        return ([.. parts.Select(p => Regex.Replace(p, @"\s+", " ").Trim(' ', ',', '.', '-', '+')).Where(p => p.Any(char.IsLetter))], labelled);
    }

    /// <summary>Finds the options that explain both the words and the points of a unit. What could not be placed is returned beside it.</summary>
    private static (XElement Unit, List<string> Unknown) Fit(Listed u, Quality quality)
    {
        var entry = u.Entry!;
        var (phrases, labelled) = Phrases(u);
        var unknown = new List<string>();
        var asked = new List<(string Phrase, int Count, int? Cost, List<(BookOption Option, double Value)> May)>();
        void Ask(string phrase, bool split, int? cost = null)
        {
            var (text, count) = Counted(phrase);
            var may = entry.Options.Where(o => o.For[(int)quality]).Select(o => (o, Value: Fits(o, text))).Where(x => x.Value >= (cost is not null ? 0.4 : labelled ? 0.55 : 0.8)).OrderByDescending(x => x.Value).Take(3).ToList();
            if (may.Count > 0) asked.Add((phrase, count, cost, may));
            else if (split && phrase.Contains(", ")) foreach (var part in phrase.Split(", ")) Ask(part, false);
            else if (labelled || cost is not null) unknown.Add(phrase);
        }
        if (u.Variant is { } own) asked.Add((u.Name, 1, null, [(own, 1)]));
        // With a price on each option nothing needs to be looked for in the rest
        if (u.Priced.Count > 0) foreach (var (text, cost) in u.Priced) Ask(text, false, cost);
        else foreach (var p in phrases) Ask(p, true);

        // Every way to read the options, the likeliest first: the points tell which one is right
        var ways = new List<(double Value, int[] Pick)> { (0, []) };
        foreach (var a in asked)
        {
            ways = [.. ways.SelectMany(w => a.May.Select((m, i) => (w.Value + m.Value, (int[])[.. w.Pick, i])))];
            if (ways.Count > 600) ways = [.. ways.OrderByDescending(w => w.Item1).Take(600)];
        }
        XElement? best = null;
        // Six submachine guns can be the leader's and those of five men; "2 x" can also belong to the name of one option
        foreach (var spread in new[] { true, false })
        foreach (var (_, pick) in ways.OrderByDescending(w => w.Value))
        {
            var chosen = new Dictionary<string, int>();
            for (var i = 0; i < pick.Length; i++)
            {
                var left = asked[i].Count;
                var first = asked[i].May[pick[i]];
                // The price says how many: 5 men for 50 points
                if (asked[i].Cost is { } paid && first.Option.Costs[(int)quality] is var each and not 0 && !first.Option.PerModel && paid % each == 0 && paid / each > 0) left = paid / each;
                foreach (var (o, _) in asked[i].May.Where(m => m.Option == first.Option || Math.Abs(m.Value - first.Value) < 0.13).OrderByDescending(m => m.Option == first.Option))
                {
                    var n = Math.Min(left, Math.Max(0, (o.Max ?? 40) - chosen.GetValueOrDefault(o.Id)));
                    if (n > 0) chosen[o.Id] = chosen.GetValueOrDefault(o.Id) + n;
                    if ((left -= n) <= 0 || o.PerModel || !spread) break;
                }
            }
            var problems = new List<string>();
            var built = entry.Build("unit", quality, chosen, problems);
            best ??= built;
            if (problems.Count == 0 && (u.Points is null || built.Int("points") == u.Points)) return (built, unknown);
        }
        // An option can be part of the unit's description, or not be said clearly: look for the ones that explain the points
        return (u.Points is { } goal && unknown.Count == 0 ? Mentioned(u, quality, goal, best!) ?? best! : best!, unknown);
    }

    /// <summary>The unit with those options that its text mentions and that make its points right; null when there are none, or several ways.</summary>
    private static XElement? Mentioned(Listed u, Quality quality, int points, XElement asked)
    {
        var entry = u.Entry!;
        var text = Meaning(string.Join(" ", u.Text.Select(t => t.Replace(':', ' ').Replace("replace", "")))).ToHashSet();
        var chosen = BookEntry.ReadChoices(asked.Text("options"));
        var may = entry.Options.Where(o => o.For[(int)quality] && !chosen.ContainsKey(o.Id) && Meaning(o.Text) is { Count: > 0 } words && words.All(text.Contains)).Take(8).ToList();
        var found = new List<XElement>();
        void Try(int from, Dictionary<string, int> with)
        {
            if (found.Count > 1) return;
            if (from == may.Count)
            {
                var problems = new List<string>();
                var built = entry.Build("unit", quality, with, problems);
                if (problems.Count == 0 && built.Int("points") == points) found.Add(built);
                return;
            }
            Try(from + 1, with);
            for (var n = 1; n <= Math.Min(may[from].PerModel ? 1 : may[from].Max ?? 12, 12); n++) Try(from + 1, new(with) { [may[from].Id] = n });
        }
        if (may.Aggregate(1.0, (n, o) => n * (1 + Math.Min(o.PerModel ? 1 : o.Max ?? 12, 12))) < 20_000) Try(0, new(chosen));
        return found.Count == 1 ? found[0] : null;
    }

    // ======================================================================== The army

    /// <summary>Puts the army together, with a note on everything the player should check.</summary>
    private static ImportedList Make(IReadOnlyList<PdfLine> lines, IReadOnlyList<Book> books, Book book, List<Group> groups, string fileName)
    {
        var notes = new List<string>();
        var entries = groups.SelectMany(g => g.Units).Select(u => u.Entry).OfType<BookEntry>().ToList();
        var head = $" {Words(string.Join(" ", lines.Take(40).Select(l => l.Text)))} ";
        var force = book.Forces.OrderByDescending(f => entries.Count(e => e.Forces.Length == 0 || e.Forces.Contains(f.Name, StringComparer.OrdinalIgnoreCase)))
            .ThenByDescending(f => head.Contains($" {Words(f.Name)} ")).First();
        if (book.Forces.Count > 1) notes.Add($"The army list is set to {force.Name}. Choose another one in the army builder if that is wrong.");

        var army = new XElement("Army", new XAttribute("name", Title(lines, book) ?? (fileName.Count(char.IsLetter) > 2 ? fileName : $"{book.Title} list")), new XAttribute("nation", book.Title), new XAttribute("book", book.Nation), new XAttribute("force", force.Name));
        if (force.Rules.Length > 0) army.SetAttributeValue("rules", string.Join(", ", force.Rules));
        int units = 0, exact = 0;
        foreach (var g in groups)
        {
            var platoon = new XElement("Platoon", new XAttribute("type", g.Type), new XAttribute("name", g.Name));
            army.Add(platoon);
            foreach (var u in g.Units)
            {
                units++;
                var cost = u.Points is { } c ? $" ({c} points)" : "";
                if (u.Entry is not { } entry) { notes.Add($"{u.Name}{cost} was left out: it is not in the army book of {book.Title}."); continue; }
                var quality = u.Quality ?? entry.DefaultQuality;
                if (entry.Costs[(int)quality] is null) { notes.Add($"{u.Name}{cost} was left out: the army book does not have it as {quality}."); continue; }
                var (built, unknown) = Fit(u, quality);
                if (u.Variant is not null) built.SetAttributeValue("name", u.Name);
                Templates.AddUnit(platoon, built);
                if (u.Variant is null && Alike(entry.Name, u.Name) < 0.85 && Alike(Bare(entry.Name), Bare(u.Name)) < 0.85) notes.Add($"{u.Name} was taken for {entry.Name}.");
                if (u.Quality is null) notes.Add($"{u.Name}: the list does not say how experienced it is, so it is {quality}.");
                foreach (var o in unknown) notes.Add($"{u.Name}: the option \"{(o.Length > 90 ? o[..90] + "…" : o)}\" was not recognised.");
                if (u.Points is null) notes.Add($"{u.Name}: the list gives no points to check it with.");
                else if (built.Int("points") == u.Points) exact++;
                else notes.Add($"{u.Name} costs {u.Points} points in the list and {built.Int("points")} here. Check its options.");
            }
            if (!platoon.HasElements) platoon.Remove();
        }
        if (!army.Elements("Platoon").Any()) throw new InvalidDataException("None of the units in this PDF could be used:\n" + string.Join("\n", notes.Take(8)));

        var total = army.Descendants("Unit").Sum(u => u.Int("points"));
        // The total is in the heading, before the first unit
        var before = lines.TakeWhile(l => !PlatoonWord().IsMatch(l.Text)).Select(l => l.Text).Where(t => !QualityWord().IsMatch(t));
        var said = before.Select(t => PointsWord().Match(t) is { Success: true } m ? Number(m.Groups[1].Value)
            : Regex.Match(t, @"\b(?:Total )?Points\s*:?\s*(\d[\d,]*)", RegexOptions.IgnoreCase) is { Success: true } n ? Number(n.Groups[1].Value) : 0).FirstOrDefault(n => n > 100);
        army.SetAttributeValue("pointsLimit", (Math.Max(total, said) + 49) / 50 * 50);
        if (said > 0 && said != total) notes.Add($"The list has {said} points and the army {total}.");
        var dice = Regex.Match(string.Join("\n", lines.Take(40).Select(l => l.Text)), @"(\d+)\s*Order Dice|Order Dice\s*:?\s*(\d+)", RegexOptions.IgnoreCase);
        if (dice.Success && Number(dice.Groups[1].Success ? dice.Groups[1].Value : dice.Groups[2].Value) is var d && d != army.Descendants("Unit").Count())
            notes.Add($"The list has {d} order dice and the army {army.Descendants("Unit").Count()} units.");
        if (army.Descendants("Unit").Any(u => u.Int("transport", 0) > 0)) notes.Add("Lists do not say who rides in which transport: set \"Starts the game in\" in the army builder.");
        return new(army, notes, units, exact);
    }

    /// <summary>The largest writing at the top, unless it is only the nation or the name of the program.</summary>
    private static string? Title(IReadOnlyList<PdfLine> lines, Book book) => lines.Where(l => l.Page == 0).Take(6)
        .Where(l => l.Text.Length is > 2 and < 70 && !PointsWord().IsMatch(l.Text) && !Regex.IsMatch(l.Text, @"easy\s?army|warlord|order dice|platoon|special rules|bolt action|https?:", RegexOptions.IgnoreCase) && Words(l.Text) != Words(book.Title))
        .OrderByDescending(l => l.Pieces[0].Size).FirstOrDefault() is { } t && t.Pieces[0].Size > 10.5 ? t.Text : null;
}
