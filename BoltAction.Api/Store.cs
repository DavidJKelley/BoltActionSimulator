using System.Text.Json;

namespace BoltAction.Api;

/// <summary>Keeps players and matches as JSON files, so that they survive a restart of the API.</summary>
public sealed class Store(string folder, ILogger<Store> log)
{
    /// <summary>On Azure App Service the home folder is kept; anywhere else the files are beside the program.</summary>
    public static string DefaultFolder => Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is not null && Environment.GetEnvironmentVariable("HOME") is { } home
        ? Path.Combine(home, "data", "boltaction") : Path.Combine(AppContext.BaseDirectory, "store");

    private string PathOf(string kind, string id) => Path.Combine(folder, kind, id + ".json");

    /// <summary>Everything of one kind that was kept.</summary>
    public IEnumerable<T> Load<T>(string kind)
    {
        var dir = Directory.CreateDirectory(Path.Combine(folder, kind));
        foreach (var f in dir.GetFiles("*.json"))
        {
            T? item = default;
            try { item = JsonSerializer.Deserialize<T>(File.ReadAllText(f.FullName)); }
            catch (JsonException ex) { log.LogError(ex, "Skipped {File}, which cannot be read", f.Name); }
            if (item is not null) yield return item;
        }
    }

    /// <summary>Keeps an item, in place of an older one with the same id.</summary>
    public void Save<T>(string kind, string id, T item)
    {
        var path = PathOf(kind, id);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(item));
        File.Move(path + ".new", path, true);
    }

    /// <summary>Throws an item away.</summary>
    public void Delete(string kind, string id) => File.Delete(PathOf(kind, id));
}
