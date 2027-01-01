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

    /// <summary>The name that other players see.</summary>
    public string Name { get; set; } = "";
    /// <summary>The address used last.</summary>
    public string Server { get; set; } = "http://localhost:5080";
    /// <summary>This player's key on each server.</summary>
    public Dictionary<string, PlayerKey> Players { get; set; } = [];

    /// <summary>Reads the settings; a missing or damaged file gives empty ones.</summary>
    public static OnlineSettings Load()
    {
        try { return JsonSerializer.Deserialize<OnlineSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>Writes the settings.</summary>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
