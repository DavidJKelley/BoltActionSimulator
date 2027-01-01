using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BoltAction.Installer;

/// <summary>
/// Setup.exe [/silent] [/dir="folder"] [/nodesktop], and Uninstall.exe [/silent] [/ownfiles]. The uninstaller works from a copy in the
/// folder for temporary files, because a program cannot delete itself.
/// </summary>
public static class Program
{
    /// <summary>Opens the window to install or remove the game, or does either without one when told so on the command line.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);
        string? Value(string flag) => args.FirstOrDefault(a => a.StartsWith(flag, StringComparison.OrdinalIgnoreCase))?.Substring(flag.Length).Trim('"');
        var silent = Has("/silent");
        try
        {
            if (!Environment.Is64BitOperatingSystem || Environment.OSVersion.Version.Build < 14393 && Environment.OSVersion.Version.Major <= 10)
                throw new SetupException("The game needs a 64-bit Windows 10 or 11.");
            if (Package.HasPayload)
            {
                if (!silent) return new Application().Run(new SetupWindow(Value("/dir=")));
                Package.Install(Package.FolderFor(Value("/dir=") ?? Package.DefaultFolder), !Has("/nodesktop"));
                return 0;
            }

            var me = Assembly.GetExecutingAssembly().Location;
            if (Value("/from=") is not { } folder)
            {
                var copy = Path.Combine(Path.GetTempPath(), $"BoltActionUninstall-{Guid.NewGuid():N}.exe");
                File.Copy(me, copy);
                using var p = Process.Start(new ProcessStartInfo(copy, $"/from=\"{Path.GetDirectoryName(me)}\" {string.Join(" ", args)}") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
                return 0;
            }
            try
            {
                // Until the first process has gone
                for (var i = 0; i < 50 && Busy(Path.Combine(folder, Package.Uninstaller)); i++) System.Threading.Thread.Sleep(100);
                if (!silent) return new Application().Run(new RemoveWindow(folder));
                Package.Uninstall(folder, Has("/ownfiles"));
                return 0;
            }
            finally
            {
                // The copy goes away as soon as it has ended
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & del \"{me}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })?.Dispose();
            }
        }
        catch (Exception ex) when (ex is SetupException or IOException or UnauthorizedAccessException)
        {
            if (!silent) MessageBox.Show(ex.Message, Package.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
            return 1;
        }
    }

    private static bool Busy(string path)
    {
        if (!File.Exists(path)) return false;
        try { using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }
}

/// <summary>The look that both windows share: the battle on top, and the dark hull of the game below it.</summary>
public abstract class PlainWindow : Window
{
    /// <summary>A brush from a colour code.</summary>
    protected static Brush C(string hex) => (Brush)new BrushConverter().ConvertFromString(hex);
    /// <summary>The middle of the window.</summary>
    protected readonly StackPanel Body = new() { Margin = new(28, 20, 28, 0) };
    /// <summary>The row of buttons below it.</summary>
    protected readonly StackPanel Buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(28, 0, 28, 22) };
    /// <summary>What the program says about its progress.</summary>
    protected readonly TextBlock Said = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20, Foreground = C("#A9B4C6") };
    /// <summary>Files are being copied or removed, so the window must stay open.</summary>
    protected bool Working;

    /// <summary>Builds the empty window.</summary>
    protected PlainWindow(string title)
    {
        (Title, Width, Height, ResizeMode, WindowStartupLocation) = (Package.Name, 640, 500, ResizeMode.CanMinimize, WindowStartupLocation.CenterScreen);
        (Background, Foreground, FontFamily, FontSize) = (C("#0E121A"), C("#E6ECF5"), new("Segoe UI"), 13.5);
        var picture = new BitmapImage();
        picture.BeginInit();
        (picture.StreamSource, picture.CacheOption, picture.DecodePixelWidth) = (Assembly.GetExecutingAssembly().GetManifestResourceStream("scene.jpg"), BitmapCacheOption.OnLoad, 1280);
        picture.EndInit();
        var top = new Grid { Height = 190, ClipToBounds = true };
        top.Children.Add(new Image { Source = picture, Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 14, 18, 26), Color.FromArgb(235, 14, 18, 26), 90) });
        top.Children.Add(new TextBlock { Text = title, FontSize = 25, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(28, 0, 28, 10) });
        var all = new DockPanel { Background = Background };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(Buttons, Dock.Bottom);
        all.Children.Add(top);
        all.Children.Add(Buttons);
        all.Children.Add(Body);
        Body.Children.Add(Said);
        Content = all;
        Closing += (_, e) => e.Cancel = Working;
    }

    /// <summary>Adds a button to the row at the bottom.</summary>
    protected Button Add(string text, bool main, Action act)
    {
        var b = Make(text, main, act);
        Buttons.Children.Add(b);
        return b;
    }

    /// <summary>Makes a button; the main one stands out.</summary>
    protected static Button Make(string text, bool main, Action act)
    {
        var b = new Button { Content = text, MinWidth = 96, Padding = new(18, 7, 18, 7), Margin = new(10, 0, 0, 0), IsDefault = main, FontWeight = FontWeights.SemiBold,
            Background = C(main ? "#FFA94D" : "#1C2432"), Foreground = C(main ? "#10141C" : "#E6ECF5"), BorderBrush = C(main ? "#FFA94D" : "#3A475E") };
        // The colours stay under the mouse, which Windows' own button would paint light blue
        var frame = new FrameworkElementFactory(typeof(Border));
        foreach (var (to, from) in new[] { (Border.BackgroundProperty, BackgroundProperty), (Border.BorderBrushProperty, BorderBrushProperty), (Border.BorderThicknessProperty, BorderThicknessProperty), (Border.PaddingProperty, PaddingProperty) })
            frame.SetValue(to, new TemplateBindingExtension(from));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        var words = new FrameworkElementFactory(typeof(ContentPresenter));
        words.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        frame.AppendChild(words);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
        foreach (var (on, value, faint) in new[] { (IsMouseOverProperty, true, 0.85), (IsEnabledProperty, false, 0.4) })
            template.Triggers.Add(new Trigger { Property = on, Value = value, Setters = { new Setter(OpacityProperty, faint) } });
        b.Template = template;
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>Adds a box to tick.</summary>
    protected CheckBox Tick(string text, bool on)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, Foreground = Foreground, Margin = new(0, 14, 0, 0) };
        Body.Children.Add(box);
        return box;
    }

    /// <summary>Starts a program or opens a folder.</summary>
    protected static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Directory.Exists(path) ? path : Path.GetDirectoryName(path) })?.Dispose();
}

/// <summary>Installs the game: the folder, the shortcuts, and a button to start it afterwards.</summary>
public sealed class SetupWindow : PlainWindow
{
    private readonly TextBox _folder = new() { Padding = new(8, 6, 8, 6), Background = C("#151B26"), Foreground = C("#E6ECF5"), BorderBrush = C("#3A475E"), CaretBrush = C("#E6ECF5") };
    private readonly ProgressBar _bar = new() { Height = 6, Maximum = 1, BorderThickness = new(0), Background = C("#1C2432"), Foreground = C("#FFA94D"), Margin = new(0, 18, 0, 0), Visibility = Visibility.Hidden };
    private readonly CheckBox _desktop;
    private readonly DockPanel _row = new() { Margin = new(0, 14, 0, 0) };
    private readonly Button _go, _cancel;

    /// <summary>Builds the window.</summary>
    public SetupWindow(string? folder) : base(Package.Name)
    {
        var update = Package.InstalledFolder is not null;
        Said.Text = update ? $"This updates the game to version {Package.Version.ToString(3)}. Your own armies, battlefields and settings stay as they are."
            : $"This installs version {Package.Version.ToString(3)} for your Windows account. It needs about 180 MB and no administrator.";
        _folder.Text = folder ?? Package.DefaultFolder;
        System.Windows.Automation.AutomationProperties.SetName(_folder, "Folder for the game");
        var change = Make("Change…", false, () =>
        {
            using var pick = new System.Windows.Forms.FolderBrowserDialog { Description = "Choose the folder for the game" };
            if (pick.ShowDialog() == System.Windows.Forms.DialogResult.OK) _folder.Text = Package.FolderFor(pick.SelectedPath);
        });
        DockPanel.SetDock(change, Dock.Right);
        _row.Children.Add(change);
        _row.Children.Add(_folder);
        _row.IsEnabled = !update;
        Body.Children.Add(_row);
        _desktop = Tick("Put an icon on the desktop", true);
        Body.Children.Add(_bar);
        _cancel = Add("Cancel", false, Close);
        _cancel.IsCancel = true;
        _go = Add(update ? "Update" : "Install", true, Go);
    }

    /// <summary>Installs the game and shows how far it is.</summary>
    private async void Go()
    {
        string folder;
        try { _folder.Text = folder = Package.FolderFor(_folder.Text); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException) { Said.Text = "That is not a folder that can be used. Choose another one."; return; }
        var desktop = _desktop.IsChecked == true;
        (Working, _go.IsEnabled, _cancel.IsEnabled, _row.IsEnabled, _desktop.IsEnabled, _bar.Visibility) = (true, false, false, false, false, Visibility.Visible);
        Said.Text = "Installing…";
        IProgress<double> progress = new Progress<double>(p => _bar.Value = p);
        try
        {
            var kept = await Task.Run(() => Package.Install(folder, desktop, progress.Report));
            Working = false;
            Said.Text = "The game is installed. You find it in the start menu." + (kept > 0 ? $" {kept} file{(kept == 1 ? "" : "s")} that you had changed stayed as {(kept == 1 ? "it was" : "they were")}." : "");
            (_row.Visibility, _desktop.Visibility, _bar.Visibility) = (Visibility.Collapsed, Visibility.Collapsed, Visibility.Collapsed);
            Buttons.Children.Clear();
            Add("Close", false, Close).IsCancel = true;
            Add("Play now", true, () => { Open(Path.Combine(folder, Package.Program)); Close(); });
        }
        catch (Exception ex)
        {
            Working = false;
            Said.Text = ex is SetupException ? ex.Message : "The installation stopped: " + ex.Message;
            (_go.IsEnabled, _cancel.IsEnabled, _row.IsEnabled, _desktop.IsEnabled, _bar.Visibility) = (true, true, true, true, Visibility.Hidden);
        }
    }
}

/// <summary>Removes the game, and asks whether to keep the player's files.</summary>
public sealed class RemoveWindow : PlainWindow
{
    /// <summary>Builds the window.</summary>
    public RemoveWindow(string folder) : base("Remove the game")
    {
        var own = Package.IsInstalled(folder) ? Package.OwnFiles(folder).Count : 0;
        Said.Text = $"This removes {Package.Name} from {folder}." + (own == 0 ? "" : $" {own} file{(own == 1 ? " is" : "s are")} your own: armies, battlefields or results that you made or changed. They stay in that folder.");
        var too = own == 0 ? null : Tick("Delete my own files too. They cannot be brought back.", false);
        Add("Cancel", false, Close).IsCancel = true;
        Button? go = null;
        go = Add("Remove", true, async () =>
        {
            var all = too?.IsChecked == true;
            (Working, Buttons.IsEnabled) = (true, false);
            try
            {
                await Task.Run(() => Package.Uninstall(folder, all));
                var left = Directory.Exists(Path.Combine(folder, "Data"));
                Said.Text = "The game is removed." + (left ? $" Your own files are in {Path.Combine(folder, "Data")}." : "");
                if (too is not null) too.Visibility = Visibility.Collapsed;
                Buttons.Children.Clear();
                if (left) Add("Show my files", false, () => Open(Path.Combine(folder, "Data")));
                Add("Close", true, Close).IsCancel = true;
            }
            catch (Exception ex) { Said.Text = ex.Message; }
            (Working, Buttons.IsEnabled) = (false, true);
        });
    }
}
