using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Xml.Linq;
using BoltAction.Core;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>Reads lists that army builders print as PDF, and writes such lists.</summary>
internal static class ListFile
{
    /// <summary>Reads a list from a PDF, or tells the player why it cannot be read.</summary>
    public static ImportedList? Read(Window owner, string path)
    {
        // Some lists are pictures of pages; recognising their text takes a second or two
        var cursor = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Wait;
        try { return Task.Run(() => ListImport.FromPdf(path, ArmyWindow.Books, PictureReader.Read)).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Mouse.OverrideCursor = cursor;
            HelmDialog.Show(owner, ex.Message, "The list could not be imported", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        finally { Mouse.OverrideCursor = cursor; }
    }

    /// <summary>Asks where, and writes the army as PDF or as an army file. Says what was written, or null.</summary>
    public static string? Export(Window owner, XElement army)
    {
        var name = (string?)army.Attribute("name") ?? "Army";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export the army list", FileName = name + ".pdf", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Filter = "List to read and print (*.pdf)|*.pdf|Army file (*.xml)|*.xml"
        };
        return dialog.ShowDialog(owner) == true && ExportTo(owner, army, dialog.FileName) ? $"Exported {dialog.FileName}" : null;
    }

    /// <summary>Writes an army as a PDF.</summary>
    public static bool ExportTo(Window owner, XElement army, string path)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase)) new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement(army)).Save(path);
            else File.WriteAllBytes(path, ListExport.ToPdf(army, ArmyWindow.Books));
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            HelmDialog.Show(owner, ex.Message, "The list could not be exported", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>Asks where, and writes a match file. Says what was written, or null.</summary>
    public static string? SaveMatch(Window owner, XDocument match, string name)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Save the match", FileName = name, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Filter = "Match file (*.xml)|*.xml" };
        if (dialog.ShowDialog(owner) != true) return null;
        try { match.Save(dialog.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HelmDialog.Show(owner, ex.Message, "The match could not be saved", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return $"Saved {dialog.FileName}";
    }

    /// <summary>Tells the player how the import went and what to check.</summary>
    public static void Tell(Window owner, ImportedList list) => HelmDialog.Show(owner, list.Summary, $"{(string?)list.Army.Attribute("name")} imported",
        MessageBoxButton.OK, list.Exact == list.Units ? MessageBoxImage.Information : MessageBoxImage.Warning);
}
