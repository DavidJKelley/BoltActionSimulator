using System.Windows.Controls;
using System.Windows.Media;
using BoltAction.App;
using BoltAction.Mobile;

namespace System.Windows
{
    /// <summary>The buttons of a question, as in WPF.</summary>
    public enum MessageBoxButton { OK, OKCancel, YesNo, YesNoCancel }
    /// <summary>The sign on a question, as in WPF.</summary>
    public enum MessageBoxImage { None, Information, Question, Warning, Error }
    /// <summary>The answer to a question, as in WPF.</summary>
    public enum MessageBoxResult { None, OK, Cancel, Yes, No }
    /// <summary>Copies through the phone.</summary>
    public static class Clipboard { public static void SetText(string text) => Bridge.Phone.Copy(text); }
}

namespace MfflManager.Theming
{
    /// <summary>A question or a message in a box over the screen.</summary>
    public static class HelmDialog
    {
        /// <summary>Asks a question and waits for the answer.</summary>
        public static MessageBoxResult Show(Window? owner, string text, string caption, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
        {
            MessageBoxResult[] choices = buttons switch
            {
                MessageBoxButton.OKCancel => [MessageBoxResult.OK, MessageBoxResult.Cancel],
                MessageBoxButton.YesNo => [MessageBoxResult.Yes, MessageBoxResult.No],
                MessageBoxButton.YesNoCancel => [MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel],
                _ => [MessageBoxResult.OK]
            };
            // The back button gives the answer that changes nothing
            var result = choices[^1];
            var w = new Window { Box = true, Title = caption, Owner = owner, Class = image switch { MessageBoxImage.Error => "error", MessageBoxImage.Warning => "warning", _ => "" } };
            var bar = Ui.Box("answers");
            foreach (var c in choices)
            {
                var b = new Button { Content = c.ToString(), Class = c == choices[0] ? "main" : null };
                b.Click += (_, _) => { result = c; w.Close(); };
                bar.Children.Add(b);
            }
            w.Content = Ui.Box("boxed", new ScrollViewer { Content = new TextBlock { Text = text } }, bar);
            w.ShowDialog();
            return result;
        }
    }
}

namespace Microsoft.Win32
{
    /// <summary>Chooses one of the game's own files, or any file on the phone.</summary>
    public sealed class OpenFileDialog
    {
        /// <summary>The endings to choose from, as Windows writes them.</summary>
        public string Filter { get; set; } = "";
        /// <summary>The heading.</summary>
        public string Title { get; set; } = "";
        /// <summary>The folder that is listed.</summary>
        public string? InitialDirectory { get; set; }
        /// <summary>The file that was chosen.</summary>
        public string FileName { get; private set; } = "";

        /// <summary>Lists the files of the folder, and the phone's own files behind a button.</summary>
        public bool? ShowDialog(Window owner)
        {
            var w = new Window { Title = Title, Owner = owner, Class = "picker" };
            var all = Ui.Box("page");
            // Files that came from elsewhere are copied: the phone lends them only once
            var other = new FileButton { Content = "Choose a file on this phone", Accept = string.Join(",", Filter.Split('|')[^1].Split(';').Select(f => f.TrimStart('*'))) };
            other.Chosen += (name, bytes) =>
            {
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
                var folder = InitialDirectory ?? App.PassingFolder;
                var (stem, ending) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
                if (InitialDirectory is not null) stem = BoltAction.Core.Templates.Unique(stem, Directory.GetFiles(folder).Select(Path.GetFileNameWithoutExtension));
                FileName = Path.Combine(folder, stem + ending);
                File.WriteAllBytes(FileName, bytes);
                w.DialogResult = true;
            };
            all.Children.Add(other);
            if (InitialDirectory is { } own)
            {
                var list = new ListBox { ItemsSource = Directory.GetFiles(own, "*.xml").Order(FileRow.InOrder).Select(p => new FileRow(p, own.EndsWith("Armies"))).ToList(), Class = "grow" };
                list.Tapped += () => { if (list.SelectedItem is FileRow r) { FileName = r.FilePath; w.DialogResult = true; } };
                all.Children.Add(list);
            }
            w.Content = all;
            return w.ShowDialog();
        }
    }

    /// <summary>Asks for a name; the file goes to the game's own files.</summary>
    public sealed class SaveFileDialog
    {
        /// <summary>The ending of the file, as Windows writes it.</summary>
        public string Filter { get; set; } = "";
        /// <summary>The heading.</summary>
        public string Title { get; set; } = "";
        /// <summary>The folder to save in.</summary>
        public string InitialDirectory { get; set; } = "";
        /// <summary>The name to start with, and then the one that was chosen.</summary>
        public string FileName { get; set; } = "";

        /// <summary>Asks for a name.</summary>
        public bool? ShowDialog(Window owner)
        {
            var w = new Window { Box = true, Title = Title, Owner = owner };
            var box = new TextBox { Text = Path.GetFileNameWithoutExtension(FileName), Tag = "Name of the file" };
            var note = new TextBlock { Class = "warn", Visibility = Visibility.Collapsed };
            var save = new Button { Content = "Save", Class = "main" };
            var asked = "";
            box.TextChanged += (_, _) => (asked, save.Content, note.Visibility) = ("", "Save", Visibility.Collapsed);
            save.Click += (_, _) =>
            {
                var name = box.Text.Trim();
                foreach (var c in Path.GetInvalidFileNameChars().Append('/').Append('\\').Append(':')) name = name.Replace(c, ' ');
                name = name.Trim().TrimEnd('.');
                if (name.Length == 0) return;
                var path = Path.Combine(InitialDirectory, name + ".xml");
                if (File.Exists(path) && asked != path)
                {
                    (asked, note.Text, note.Visibility, save.Content) = (path, "There is a file with this name. Replace it?", Visibility.Visible, "Replace it");
                    return;
                }
                FileName = path;
                w.DialogResult = true;
            };
            var cancel = new Button { Content = "Cancel" };
            cancel.Click += (_, _) => w.Close();
            w.Content = Ui.Box("boxed", box, note, Ui.Box("answers", save, cancel));
            return w.ShowDialog();
        }
    }
}
