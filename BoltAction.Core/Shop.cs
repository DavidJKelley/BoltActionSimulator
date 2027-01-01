using System.Xml.Linq;

namespace BoltAction.Core;

/// <summary>A page in Warlord Games' own store.</summary>
public sealed record Product(string Title, Uri Page);

/// <summary>Where the models of the army book units are sold, read from Data\Shop.xml. Units that are not sold have no product.</summary>
public sealed class Shop
{
    /// <summary>Every link starts with this.</summary>
    public const string Site = "https://store.warlordgames.com/products/";
    private readonly Dictionary<string, Product> _products = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The products by the key of the unit.</summary>
    public IReadOnlyDictionary<string, Product> Products => _products;

    /// <param name="entry">The key of the unit in the army books, such as "germany/tiger-i".</param>
    public Product? Find(string? entry) => entry is not null && _products.TryGetValue(entry, out var p) ? p : null;

    /// <summary>The file may be missing or broken: then no unit has a link, and the game goes on.</summary>
    public static Shop Load(string path)
    {
        try { return File.Exists(path) ? Read(XElement.Load(path)) : new(); }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Reads the links from XML.</summary>
    public static Shop Read(XElement root)
    {
        var shop = new Shop();
        foreach (var u in root.Elements("Unit"))
            // Only a plain product name: a link can never lead out of the store
            if (u.Text("entry") is { } entry && u.Text("product") is { Length: > 0 } product && product.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                shop._products[entry] = new(u.Text("title") ?? product, new Uri(Site + product));
        return shop;
    }
}
