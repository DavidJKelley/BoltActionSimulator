using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Every unit of every army book, with every option, has to load and play.</summary>
public class BooksTests
{
    private static readonly IReadOnlyList<Book> Books = Book.LoadAll(Path.Combine(AppContext.BaseDirectory, "Data", "Books"));

    public static TheoryData<string> Nations => [.. Books.Select(b => b.Nation)];

    private static IEnumerable<(string What, XElement Unit, List<string> Problems)> Variants(BookEntry e)
    {
        foreach (var q in Enum.GetValues<Quality>().Where(q => e.Costs[(int)q] is not null))
        {
            var problems = new List<string>();
            yield return ($"{e.Key} {q}", e.Build("x", q, new Dictionary<string, int>(), problems), problems);
            foreach (var o in e.Options.Where(o => o.For[(int)q]))
            {
                problems = [];
                // As many men as possible, so that there is somebody to take the option
                var chosen = e.Options.Where(x => x.Group is null && x.Needs.Length == 0 && x.For[(int)q] && x.Effects.Any(f => f.Name.LocalName == "Men" && f.Int("count", 1) > 0)).ToDictionary(x => x.Id, x => x.Max ?? 1);
                if (o.Needs.Length > 0 && e.Options.FirstOrDefault(x => o.Needs.Contains(x.Text) || o.Needs.Contains(x.Id)) is { } first) chosen[first.Id] = 1;
                if (chosen.Keys.Any(k => !e.Options.Single(x => x.Id == k).For[(int)q])) continue;
                chosen[o.Id] = o.Max ?? 1;
                var unit = e.Build("x", q, chosen, problems);
                // Some options change a weapon that another option brings
                foreach (var x in e.Options.Where(x => x != o && x.For[(int)q] && !chosen.ContainsKey(x.Id)))
                {
                    if (problems.Count == 0) break;
                    problems = [];
                    unit = e.Build("x", q, new Dictionary<string, int>(chosen) { [x.Id] = x.Max ?? 1 }, problems);
                }
                yield return ($"{e.Key} {q} + {o.Text}", unit, problems);
            }
        }
    }

    private static Army ArmyOf(string rules, params XElement[] units)
    {
        for (var i = 0; i < units.Length; i++) units[i].SetAttributeValue("id", $"u{i}");
        return ArmyFile.Read(new XElement("Army", new XAttribute("name", "Test"), new XAttribute("rules", rules), new XElement("Platoon", new XAttribute("type", "Rifle"), units.Cast<object>().ToArray())));
    }

    [Fact]
    public void There_are_18_books_and_1234_units()
    {
        Assert.Equal(18, Books.Count);
        Assert.Equal(1234, Books.Sum(b => b.Entries.Count));
    }

    [Theory, MemberData(nameof(Nations))]
    public void Every_unit_and_option_loads(string nation)
    {
        var wrong = new List<string>();
        var book = Books.Single(b => b.Nation == nation);
        foreach (var r in book.Forces.SelectMany(f => f.Rules)) if (RuleText.Find(r) is not { Army: true }) wrong.Add($"army rule {r}");
        foreach (var e in book.Entries)
            foreach (var (what, xml, problems) in Variants(e))
            {
                wrong.AddRange(problems.Select(p => $"{what}: {p}"));
                try
                {
                    var unit = ArmyOf("", xml).Units[0];
                    wrong.AddRange(unit.SpecialRules.Where(r => RuleText.Find(r) is null).Select(r => $"{what}: unknown rule {r}"));
                    if (unit.Points <= 0) wrong.Add($"{what}: no points");
                }
                catch (Exception ex) { wrong.Add($"{what}: {ex.Message}"); }
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count} problems:\n" + string.Join("\n", wrong.Take(60)));
    }

    [Theory, MemberData(nameof(Nations))]
    public async Task Every_unit_plays(string nation)
    {
        var book = Books.Single(b => b.Nation == nation);
        var fields = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Data", "Battlefields"), "*.xml").Order().ToArray();
        var units = book.Entries.Where(e => e.Slot != "x").Select((e, i) =>
        {
            // The dearest version of the unit, with every option that can be had together
            var q = e.DefaultQuality;
            var chosen = new Dictionary<string, int>();
            foreach (var o in e.Options.Where((_, n) => (n + i) % 3 != 0))
                if (o.For[(int)q] && o.Needs.Length == 0)
                {
                    chosen[o.Id] = 1;
                    var problems = new List<string>();
                    e.Build("x", q, chosen, problems);
                    if (problems.Count > 0) chosen.Remove(o.Id);
                }
            return e.Build("x", q, chosen);
        }).ToList();
        var wrong = new List<string>();
        var games = units.Chunk(9).Select((chunk, n) => (chunk, n)).ToList();
        await Parallel.ForEachAsync(games, async (g, _) =>
        {
            Army Side(int s) => ArmyOf(string.Join(",", book.Forces[(g.n + s) % book.Forces.Count].Rules), [.. g.chunk.Select(u => new XElement(u))]);
            try
            {
                var game = new Game(Battlefield.Load(fields[g.n % fields.Length]), Side(0), Side(1), new ComputerPlayer(g.n), new ComputerPlayer(g.n + 1), new RuleSettings(), new Dice(g.n));
                await game.PlayAsync();
                Assert.True(game.Over);
            }
            catch (Exception ex) { lock (wrong) wrong.Add($"game {g.n} ({string.Join(", ", g.chunk.Select(u => (string?)u.Attribute("name")))}): {ex.GetType().Name} {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault()}"); }
        });
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
