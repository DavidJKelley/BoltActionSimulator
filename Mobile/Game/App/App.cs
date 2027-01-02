using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using BoltAction.Core;
using BoltAction.Mobile;

namespace BoltAction.App;

/// <summary>Starts the game on a phone: unpacks its files, reads them and shows the first window.</summary>
public static class App
{
    /// <summary>The armies, battlefields, books and maps. The player's own files are kept here too.</summary>
    public static string DataFolder { get; private set; } = "";
    /// <summary>For files on their way in or out.</summary>
    internal static string PassingFolder { get; private set; } = "";

    /// <param name="folder">A folder that only this app can use, and that stays when the app is updated.</param>
    internal static void Prepare(string folder)
    {
        System.Windows.Controls.ListBox.Line = Ui.Line;
        DataFolder = Path.Combine(folder, "Data");
        PassingFolder = Path.Combine(folder, "Passing");
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        AppSettings.Current = AppSettings.Load(); // the first time was before the folder was known
        OnlineSettings.FilePath = Path.Combine(folder, "online.json");
        Directory.CreateDirectory(DataFolder);
        if (Directory.Exists(PassingFolder)) Directory.Delete(PassingFolder, true);
        Directory.CreateDirectory(PassingFolder);
        if (!File.Exists(OnlineSettings.FilePath)) new OnlineSettings { Server = "" }.Save();
    }

    /// <summary>Unpacks the files of this version. A file the player changed or removed stays as it is.</summary>
    private static void Unpack()
    {
        var list = Path.Combine(Path.GetDirectoryName(DataFolder)!, "shipped.json");
        using var packed = typeof(App).Assembly.GetManifestResourceStream("data.zip")!;
        var version = Convert.ToHexString(SHA256.HashData(packed));
        Dictionary<string, string> before = [];
        try { if (File.Exists(list)) before = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(list)) ?? []; } catch (JsonException) { }
        if (before.GetValueOrDefault("") == version) return;

        packed.Position = 0;
        var now = new Dictionary<string, string> { [""] = version };
        using var zip = new ZipArchive(packed);
        foreach (var e in zip.Entries.Where(e => e.Name.Length > 0))
        {
            var name = e.FullName.Replace('\\', '/');
            using var from = e.Open();
            using var m = new MemoryStream();
            from.CopyTo(m);
            now[name] = Convert.ToHexString(SHA256.HashData(m.ToArray()));
            var path = Path.Combine(DataFolder, name.Replace('/', Path.DirectorySeparatorChar));
            var own = before.TryGetValue(name, out var old)
                ? !File.Exists(path) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != old
                : File.Exists(path) && before.Count > 0;
            if (own) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, m.ToArray());
        }
        File.WriteAllText(list, JsonSerializer.Serialize(now));
    }

    /// <summary>Opens the first window, on the game's own thread.</summary>
    internal static async void Launch()
    {
        await Task.Run(() => Load((status, progress) => { Bridge.Send($"[\"load\",{Num.Quote(status)},{Num.Text(progress)}]"); Bridge.Flush(); }));
        new MainWindow().Show();
    }

    /// <summary>Reads everything once, so that the windows open quickly. A faulty file is reported by the window that uses it.</summary>
    private static void Load(Action<string, double> report)
    {
        report("Unpacking the maps and armies", 0.02);
        Unpack();
        var steps = new (string Status, Action Read)[]
        {
            ("Reading the army books", ArmyWindow.ReadBooks), ("Unrolling the maps", () => _ = MapPainter.Maps), ("Loading the guns", Sound.Speaker.Prepare)
        };
        for (var i = 0; i < steps.Length; i++)
        {
            report(steps[i].Status, 0.2 + 0.8 * i / steps.Length);
            try { steps[i].Read(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException) { }
        }
        report("Opening the command deck", 0.98);
    }
}
