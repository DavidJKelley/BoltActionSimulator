using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>An article of the English Wikipedia.</summary>
public sealed record Article(string Title, Uri Page);

/// <summary>The history behind the army book units, read from Data\Wiki.xml.</summary>
public sealed class Wiki
{
    /// <summary>Every link starts with this.</summary>
    public const string Site = "https://en.wikipedia.org/wiki/";
    private readonly Dictionary<string, Article> _articles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The articles by the key of the unit.</summary>
    public IReadOnlyDictionary<string, Article> Articles => _articles;

    /// <param name="entry">The key of the unit in the army books, such as "germany/tiger-i".</param>
    public Article? Find(string? entry) => entry is not null && _articles.TryGetValue(entry, out var a) ? a : null;

    /// <summary>The file may be missing or broken: then no unit has a link, and the game goes on.</summary>
    public static Wiki Load(string path)
    {
        try { return File.Exists(path) ? Read(XElement.Load(path)) : new(); }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Reads the links from XML.</summary>
    public static Wiki Read(XElement root)
    {
        var wiki = new Wiki();
        foreach (var u in root.Elements("Unit"))
            // Everything is escaped, so that a title can never lead out of the site
            if (u.Text("entry") is { } entry && u.Text("article") is { Length: > 0 } title)
                wiki._articles[entry] = new(title, new Uri(Site + Uri.EscapeDataString(title.Replace(' ', '_')) + (u.Text("section") is { Length: > 0 } s ? "#" + Uri.EscapeDataString(s.Replace(' ', '_')) : "")));
        return wiki;
    }
}
