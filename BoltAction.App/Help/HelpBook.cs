using System.IO;
using System.Text.RegularExpressions;
using BoltAction.Core;

namespace BoltAction.App.Help;

public enum LineKind { Text, Header, Bullet, Number }

/// <summary>A paragraph. Number is its place in a numbered list.</summary>
public sealed record HelpLine(LineKind Kind, string Text, int Number = 0);

public sealed record HelpPage(string Id, string Title, string Group, IReadOnlyList<HelpLine> Lines)
{
    /// <summary>Whether every word of a search is on the page.</summary>
    public bool Has(string search) => search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w =>
        Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || Lines.Any(l => l.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
}

/// <summary>The pages of the help, read from Help.txt. In the text, **words** are bold, *words* stand out, and [[page|words]] is a link.</summary>
public static partial class HelpBook
{
    private static readonly Lazy<IReadOnlyList<HelpPage>> Book = new(() =>
    {
        using var stream = typeof(HelpBook).Assembly.GetManifestResourceStream("Help.txt")!;
        return Read(new StreamReader(stream).ReadToEnd());
    });
    public static IReadOnlyList<HelpPage> Pages => Book.Value;
    public static HelpPage Find(string id) => Pages.FirstOrDefault(p => p.Id == id) ?? Pages[0];

    [GeneratedRegex(@"\[\[(\w+)\|([^\]]+)\]\]|\*\*(.+?)\*\*|\*(.+?)\*")] public static partial Regex Marks();

    public static IReadOnlyList<HelpPage> Read(string text)
    {
        text = text.Replace("{gametypes}", string.Join('\n', GameTypes.All.Select(v => $"- **{GameTypes.Name(v)}**: {GameTypes.Goal(v)}")));
        var pages = new List<HelpPage>();
        var lines = new List<HelpLine>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("=== "))
            {
                var p = line[4..].Split('|', StringSplitOptions.TrimEntries);
                pages.Add(new(p[0], p[1], p[2], lines = []));
            }
            else if (line.StartsWith("# ")) lines.Add(new(LineKind.Header, line[2..]));
            else if (line.StartsWith("- ")) lines.Add(new(LineKind.Bullet, line[2..]));
            else if (line.IndexOf(". ") is > 0 and < 3 and var dot && int.TryParse(line[..dot], out var n)) lines.Add(new(LineKind.Number, line[(dot + 2)..], n));
            else lines.Add(new(LineKind.Text, line));
        }
        return pages;
    }
}
