using System.IO;
using System.Text.Json;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>What the player chose in the settings window, kept for the Windows user.</summary>
public sealed class AppSettings
{
    /// <summary>Where the settings are kept. The tests use another file.</summary>
    public static string FilePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BoltActionGame", "settings.json");

    /// <summary>The settings in use.</summary>
    public static AppSettings Current { get; set; } = Load();

    /// <summary>Play the sounds of the battle.</summary>
    public bool Sound { get; set; } = true;
    /// <summary>0 to 100.</summary>
    public double Volume { get; set; } = 60;
    /// <summary>The game waits after every turn, so that it can be watched in 3D.</summary>
    public bool StopAfterTurns { get; set; } = true;
    /// <summary>How well the computer opponent plays.</summary>
    public Skill Skill { get; set; } = Skill.Hard;
    /// <summary>The version of the text about sharing results that the player agreed to; 0 for none. See ResultSharing.</summary>
    public int SharingTerms { get; set; }
    /// <summary>The server for shared results, as the player agreed to it; empty for none.</summary>
    public string SharingServer { get; set; } = "";

    /// <summary>Reads the settings; a missing or damaged file gives the usual ones.</summary>
    public static AppSettings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
            s.Volume = double.IsFinite(s.Volume) ? Math.Clamp(s.Volume, 0, 100) : 60;
            s.SharingServer ??= "";
            if (!Enum.IsDefined(s.Skill)) s.Skill = Skill.Hard;
            return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>Settings that cannot be written only last until the game is closed.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
