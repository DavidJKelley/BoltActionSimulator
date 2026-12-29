using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using BoltAction.Core;
using MfflManager.Theming;
using Microsoft.Win32;

namespace BoltAction.App;

/// <summary>What the army builder and the scenario builder share: new, open, save, undo and the question about unsaved work.</summary>
public abstract class EditorWindow : Window
{
    protected EditDocument Doc { get; private set; } = null!;

    /// <summary>The last file saved in this window; null when nothing was.</summary>
    public string? SavedPath { get; private set; }

    protected abstract string Kind { get; }
    protected abstract string Folder { get; }
    protected abstract string RootName { get; }
    protected abstract EditDocument NewDocument();
    /// <summary>Shows the document. Replaced is true when elements were added, removed or read again.</summary>
    protected abstract void ShowDocument(bool replaced);
    /// <summary>Another document was opened.</summary>
    protected abstract void DocumentOpened();
    protected abstract void Say(string text);

    protected void Begin(string? path)
    {
        if (path is null || !TryLoad(path)) Use(NewDocument());
    }

    private void Use(EditDocument doc)
    {
        Doc = doc;
        doc.Changed += Changed;
        DocumentOpened();
        Changed(true);
        Say(doc.FilePath is { } p ? $"Opened {Path.GetFileName(p)}" : $"A new {Kind}. It is not saved yet.");
    }

    /// <summary>Shows a document that was made outside the window.</summary>
    protected void Take(EditDocument doc) => Use(doc);

    private void Changed(bool replaced)
    {
        ShowDocument(replaced);
        ShowTitle();
    }

    private void ShowTitle() =>
        Title = $"{(Kind == "army" ? "Army builder" : "Scenario builder")} · {(string?)Doc.Root.Attribute("name") ?? "no name"}{(Doc.Dirty ? " *" : "")}";

    private static bool FileTrouble(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException;

    public bool TryLoad(string path)
    {
        try
        {
            Use(EditDocument.Load(path, RootName));
            return true;
        }
        catch (Exception ex) when (FileTrouble(ex))
        {
            HelmDialog.Show(this, ex.Message, "The file cannot be opened", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    public bool SaveTo(string path)
    {
        try { Doc.Save(path); }
        catch (Exception ex) when (FileTrouble(ex))
        {
            HelmDialog.Show(this, ex.Message, "The file could not be saved", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        SavedPath = path;
        ShowTitle();
        var listed = string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Folder), StringComparison.OrdinalIgnoreCase);
        Say($"Saved {Path.GetFileName(path)}" + (listed ? "" : $". The New game screen only lists files in {Folder}"));
        return true;
    }

    private bool Save(bool ask)
    {
        var path = Doc.FilePath;
        if (ask || path is null)
        {
            Directory.CreateDirectory(Folder);
            var name = (string?)Doc.Root.Attribute("name") ?? Kind;
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
            var dialog = new SaveFileDialog
            {
                Filter = "XML files (*.xml)|*.xml", Title = $"Save the {Kind}", InitialDirectory = Folder,
                FileName = path is null ? name.Trim().Replace(' ', '-') + ".xml" : Path.GetFileName(path)
            };
            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
        }
        return SaveTo(path);
    }

    /// <summary>Asks what to do with unsaved work. False when the player wants to stay.</summary>
    protected bool MayLeave() => !Doc.Dirty || HelmDialog.Show(this, $"Save the changes to this {Kind}?", "Unsaved changes",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => Save(false),
            MessageBoxResult.No => true,
            _ => false
        };

    protected void New_Click(object sender, RoutedEventArgs e)
    {
        if (MayLeave()) Use(NewDocument());
    }

    protected void Open_Click(object sender, RoutedEventArgs e)
    {
        if (!MayLeave()) return;
        Directory.CreateDirectory(Folder);
        var dialog = new OpenFileDialog { Filter = "XML files (*.xml)|*.xml", Title = $"Open a file ({Kind})", InitialDirectory = Folder };
        if (dialog.ShowDialog(this) == true) TryLoad(dialog.FileName);
    }

    protected void Save_Click(object sender, RoutedEventArgs e) => Save(false);
    protected void SaveAs_Click(object sender, RoutedEventArgs e) => Save(true);
    protected void Undo_Click(object sender, RoutedEventArgs e) => Doc.Undo();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.S: Save(false); break;
            case Key.Z: Doc.Undo(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && !MayLeave()) e.Cancel = true;
    }
}
