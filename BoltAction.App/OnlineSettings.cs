using System.IO;
using System.Text.Json;
using BoltAction.Core.Online;

namespace BoltAction.App;

/// <summary>This player's name, server and ids, kept for the Windows user. Every server gives its own id.</summary>
public sealed class OnlineSettings
{
    /// <summary>
    /// Starting the game with "--player 2" gives it another identity, so that two copies on one computer can play each other.
    /// </summary>
    public static string FilePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BoltActionGame",
        Environment.GetCommandLineArgs() is var a && Array.IndexOf(a, "--player") is > 0 and var i && i + 1 < a.Length && a[i + 1].All(char.IsAsciiLetterOrDigit)
            ? $"online-{a[i + 1]}.json" : "online.json");

    public string Name { get; set; } = "";
    public string Server { get; set; } = "http://localhost:5080";
    public Dictionary<string, PlayerKey> Players { get; set; } = [];

    public static OnlineSettings Load()
    {
        try { return JsonSerializer.Deserialize<OnlineSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
