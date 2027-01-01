using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace BoltAction.Installer;

/// <summary>Something that the person can put right, said in words for them.</summary>
public sealed class SetupException(string message) : Exception(message);

/// <summary>
/// Puts the game on the computer and takes it away again. A list of the installed files with their hashes is kept beside them: a file
/// under Data that no longer has its hash was changed by the player, and is never overwritten or deleted.
/// </summary>
public static class Package
{
    public const string Name = "Bolt Action battle simulator", Program = "BoltActionGame.exe", Uninstaller = "Uninstall.exe";
    private const string ListFile = "installed.txt", Staging = ".new", Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BoltActionSimulator";

    /// <summary>The version this setup program brings.</summary>
    public static Version Version { get; } = Assembly.GetExecutingAssembly().GetName().Version;
    /// <summary>The game's files are inside this program. Without them it only removes the game.</summary>
    public static bool HasPayload => Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") is not null;
    /// <summary>Where the game is installed already, or else a folder that needs no administrator.</summary>
    public static string DefaultFolder => InstalledFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);

    /// <summary>Where the game is installed now; null when it is not.</summary>
    public static string? InstalledFolder
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue("InstallLocation") is string folder && IsInstalled(folder) ? folder : null;
        }
    }

    /// <summary>Whether a folder holds the game.</summary>
    public static bool IsInstalled(string folder) => File.Exists(Path.Combine(folder, ListFile));

    /// <summary>The folder to use when somebody picks one: a folder with other things in it gets a folder of its own for the game.</summary>
    public static string FolderFor(string picked)
    {
        picked = Path.GetFullPath(picked.Trim());
        return IsInstalled(picked) || !Directory.Exists(picked) || Directory.EnumerateFileSystemEntries(picked).All(e => Path.GetFileName(e) is "Data" or Staging) ? picked : Path.Combine(picked, Name);
    }

    // ======================================================================== Installing

    /// <returns>How many files of the player were kept.</returns>
    public static int Install(string folder, bool desktop, Action<double>? progress = null)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\');
        if (Path.GetPathRoot(folder).TrimEnd('\\') == folder || FolderFor(folder) != folder) throw new SetupException("Choose a folder of its own for the game.");
        CloseGame(folder);
        var old = ReadList(folder);
        var staging = Path.Combine(folder, Staging);
        var list = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var kept = 0;
        try
        {
            // First everything goes to a folder of its own, so that a full disk does not leave half a game
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);
            using (var zip = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip") ?? throw new SetupException("This file has no game inside.")))
            {
                double total = zip.Entries.Sum(e => e.Length), done = 0;
                foreach (var entry in zip.Entries)
                {
                    var path = Inside(staging, entry.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var from = entry.Open())
                    using (var to = File.Create(path)) from.CopyTo(to);
                    list[entry.FullName.Replace('/', '\\')] = Hash(path);
                    progress?.Invoke((done += entry.Length) / total * 0.9);
                }
            }

            foreach (var pair in list)
            {
                var target = Inside(folder, pair.Key);
                var known = old.TryGetValue(pair.Key, out var was);
                if (IsData(pair.Key))
                {
                    // Changed by the player, or a sample that they deleted
                    var changed = File.Exists(target) && Hash(target) is var now && now != pair.Value && now != was;
                    if (changed) kept++;
                    if (changed || known && !File.Exists(target) && IsSample(pair.Key)) continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target)) { File.SetAttributes(target, FileAttributes.Normal); File.Delete(target); }
                File.Move(Path.Combine(staging, pair.Key), target);
            }
            // What the new version no longer has
            foreach (var pair in old.Where(p => !list.ContainsKey(p.Key))) Remove(folder, pair.Key, pair.Value);
            File.WriteAllLines(Path.Combine(folder, ListFile), list.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Value} {p.Key}"), Encoding.UTF8);
            Directory.Delete(staging, true);
        }
        catch (UnauthorizedAccessException) { throw new SetupException($"Windows does not let this installer write to {folder}. Choose another folder."); }
        catch (IOException ex) { throw new SetupException("The files could not be written. " + ex.Message); }
        progress?.Invoke(0.95);

        var program = Path.Combine(folder, Program);
        Shortcut(StartMenu, program);
        if (desktop) Shortcut(Desktop, program);
        using (var key = Registry.CurrentUser.CreateSubKey(Key))
        {
            var uninstall = Path.Combine(folder, Uninstaller);
            key.SetValue("DisplayName", Name);
            key.SetValue("DisplayVersion", Version.ToString(3));
            key.SetValue("DisplayIcon", program);
            key.SetValue("InstallLocation", folder);
            key.SetValue("UninstallString", $"\"{uninstall}\"");
            key.SetValue("QuietUninstallString", $"\"{uninstall}\" /silent");
            key.SetValue("EstimatedSize", (int)(list.Keys.Select(k => new FileInfo(Path.Combine(folder, k))).Where(f => f.Exists).Sum(f => f.Length) / 1024), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        progress?.Invoke(1);
        return kept;
    }

    // ======================================================================== Uninstalling

    /// <summary>The armies, battlefields, analyses and other files that the player made or changed.</summary>
    public static List<string> OwnFiles(string folder)
    {
        var list = ReadList(folder);
        var data = Path.Combine(folder, "Data");
        return !Directory.Exists(data) ? [] : [.. Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
            .Where(p => !list.TryGetValue(p.Substring(folder.Length).TrimStart('\\'), out var hash) || Hash(p) != hash)];
    }

    /// <summary>Takes away what was installed, and nothing else. The player's own files stay unless they say otherwise.</summary>
    public static void Uninstall(string folder, bool ownFiles)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\');
        if (!IsInstalled(folder)) throw new SetupException("The game is not installed in this folder.");
        CloseGame(folder);
        try
        {
            if (ownFiles) foreach (var file in OwnFiles(folder)) File.Delete(file);
            foreach (var pair in ReadList(folder)) Remove(folder, pair.Key, pair.Value);
            File.Delete(Path.Combine(folder, ListFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new SetupException("Not everything could be removed. " + ex.Message); }
        DropEmpty(folder);

        foreach (var link in new[] { StartMenu, Desktop })
            if (File.Exists(link) && string.Equals(TargetOf(link), Path.Combine(folder, Program), StringComparison.OrdinalIgnoreCase)) File.Delete(link);
        using (var key = Registry.CurrentUser.OpenSubKey(Key))
            if (!string.Equals(key?.GetValue("InstallLocation") as string, folder, StringComparison.OrdinalIgnoreCase)) return;
        Registry.CurrentUser.DeleteSubKeyTree(Key, false);
    }

    private static void Remove(string folder, string name, string hash)
    {
        var path = Inside(folder, name);
        if (!File.Exists(path) || IsData(name) && Hash(path) != hash) return;
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
    }

    private static void DropEmpty(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var d in Directory.GetDirectories(folder)) DropEmpty(d);
        try { if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
        catch (IOException) { } // open in a window of the Explorer
    }

    // ======================================================================== Files

    private static bool IsData(string name) => name.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase);
    private static bool IsSample(string name) => name.StartsWith(@"Data\Armies\", StringComparison.OrdinalIgnoreCase) || name.StartsWith(@"Data\Battlefields\", StringComparison.OrdinalIgnoreCase);

    /// <summary>A name from a list can never lead out of the folder.</summary>
    private static string Inside(string folder, string name)
    {
        var path = Path.GetFullPath(Path.Combine(folder, name));
        return path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? path : throw new SetupException("The list of files is damaged.");
    }

    private static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var file = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }

    private static Dictionary<string, string> ReadList(string folder)
    {
        var list = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(folder, ListFile);
        if (File.Exists(path))
            foreach (var line in File.ReadAllLines(path))
                if (line.IndexOf(' ') is var at and > 0) list[line.Substring(at + 1)] = line.Substring(0, at);
        return list;
    }

    private static void CloseGame(string folder)
    {
        var program = Path.Combine(folder, Program);
        if (!File.Exists(program)) return;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Program)))
            using (p)
            {
                try { if (!string.Equals(p.MainModule.FileName, program, StringComparison.OrdinalIgnoreCase)) continue; }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { continue; }
                throw new SetupException("The game is still running. Close it, and try again.");
            }
    }

    // ======================================================================== Shortcuts

    private static string StartMenu => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
    private static string Desktop => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");

    private static dynamic Link(string path) => ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"))).CreateShortcut(path);
    private static string TargetOf(string path) => Link(path).TargetPath;

    /// <summary>Makes a shortcut to a program.</summary>
    private static void Shortcut(string path, string program)
    {
        // Without a shortcut the game still works
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var link = Link(path);
            link.TargetPath = program;
            link.WorkingDirectory = Path.GetDirectoryName(program);
            link.Description = "Play Bolt Action armies against the computer";
            link.Save();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException) { }
    }
}
