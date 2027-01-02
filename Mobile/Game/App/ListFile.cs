using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;
using BoltAction.Core;
using BoltAction.Mobile;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>Reads lists that army builders print as PDF, and hands lists to other apps.</summary>
internal static class ListFile
{
    /// <summary>Reads a list from a PDF, or tells the player why it cannot be read.</summary>
    public static ImportedList? Read(Window owner, string path)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try { return Task.Run(() => ListImport.FromPdf(path, ArmyWindow.Books, PictureReader.Read)).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Mouse.OverrideCursor = null;
            HelmDialog.Show(owner, ex.Message, "The list could not be imported", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        finally { Mouse.OverrideCursor = null; }
    }

    /// <summary>Asks which kind of file, makes it and offers it to other apps. Says what was made, or null.</summary>
    public static string? Export(Window owner, XElement army)
    {
        string? ending = null;
        var w = new Window { Box = true, Title = "Export the army list", Owner = owner };
        Button Kind(string text, string end) => Ui.Button(text, (_, _) => { ending = end; w.Close(); }, "wide");
        w.Content = Ui.Box("boxed", Kind("PDF, to read and to print", ".pdf"), Kind("Army file, for this game on another phone or in Windows", ".xml"), Ui.Box("answers", Ui.Button("Cancel", (_, _) => w.Close())));
        w.ShowDialog();
        if (ending is null) return null;

        var name = (string?)army.Attribute("name") ?? "Army";
        foreach (var c in Path.GetInvalidFileNameChars().Append('/').Append('\\').Append(':')) name = name.Replace(c, ' ');
        var path = Path.Combine(App.PassingFolder, name.Trim() + ending);
        try
        {
            if (ending == ".xml") new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement(army)).Save(path);
            else File.WriteAllBytes(path, ListExport.ToPdf(army, ArmyWindow.Books));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            HelmDialog.Show(owner, ex.Message, "The list could not be exported", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        Bridge.Phone.Share(path);
        return $"Made {Path.GetFileName(path)}";
    }

    /// <summary>Makes a match file and offers it to other apps. Says what was made, or null.</summary>
    public static string? SaveMatch(Window owner, XDocument match, string name)
    {
        var path = Path.Combine(App.PassingFolder, name);
        try { match.Save(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(owner, ex.Message, "The match could not be saved", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        Bridge.Phone.Share(path);
        return $"Made {name}";
    }

    /// <summary>Tells the player how the import went and what to check.</summary>
    public static void Tell(Window owner, ImportedList list) => HelmDialog.Show(owner, list.Summary, $"{(string?)list.Army.Attribute("name")} imported",
        MessageBoxButton.OK, list.Exact == list.Units ? MessageBoxImage.Information : MessageBoxImage.Warning);
}
