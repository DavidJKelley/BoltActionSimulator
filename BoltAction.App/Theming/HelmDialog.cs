using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MfflManager.Theming;

/// <summary>Drop-in replacement for MessageBox.Show that uses the Helm look.</summary>
public static class HelmDialog
{
    /// <summary>Shows a themed message box and returns the button pressed.</summary>
    public static MessageBoxResult Show(Window? owner, string text, string caption,
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        var app = Application.Current;
        Brush R(string key) => (Brush)app.FindResource(key);

        var (glyph, accent, sound) = image switch
        {
            MessageBoxImage.Error => ("", "RoseBrush", SystemSounds.Hand),
            MessageBoxImage.Warning => ("", "AmberBrush", SystemSounds.Exclamation),
            MessageBoxImage.Question => ("", "VioletBrush", SystemSounds.Question),
            MessageBoxImage.Information => ("", "CyanBrush", SystemSounds.Asterisk),
            _ => ("", "CyanBrush", null)
        };

        var choices = buttons switch
        {
            MessageBoxButton.OKCancel => new[] { MessageBoxResult.OK, MessageBoxResult.Cancel },
            MessageBoxButton.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
            MessageBoxButton.YesNoCancel => new[] { MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel },
            _ => new[] { MessageBoxResult.OK }
        };
        // Closing the window with X or Esc: Cancel if offered, else No, else OK (same as MessageBox).
        var result = choices.Contains(MessageBoxResult.Cancel) ? MessageBoxResult.Cancel
                   : choices.Contains(MessageBoxResult.No) ? MessageBoxResult.No : MessageBoxResult.OK;

        var win = new Window
        {
            Title = caption, Width = 480, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = owner is null, Style = (Style)app.FindResource("HelmWindow"),
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        if (owner is { IsLoaded: true }) win.Owner = owner;

        var icon = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = R(accent),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 16, 0),
            Child = new TextBlock
            {
                Text = glyph, FontFamily = (FontFamily)app.FindResource("IconFont"), FontSize = 20,
                Foreground = R("VoidBrush"), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        var message = new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20,
            VerticalAlignment = VerticalAlignment.Center, Foreground = R("TextBrush")
        };
        var body = new DockPanel { Margin = new Thickness(24, 18, 24, 18) };
        DockPanel.SetDock(icon, Dock.Left);
        body.Children.Add(icon);
        body.Children.Add(message);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (int i = 0; i < choices.Length; i++)
        {
            var choice = choices[i];
            var b = new Button
            {
                Content = choice.ToString(), MinWidth = 92, Margin = new Thickness(8, 0, 0, 0),
                IsDefault = i == 0, IsCancel = choice == result && choices.Length > 1
            };
            b.Click += (_, _) => { result = choice; win.Close(); };
            bar.Children.Add(b);
        }
        var footer = new Border
        {
            Background = R("HullBrush"), BorderBrush = R("LineBrush"), BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12, 24, 12), Child = bar
        };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var stripe = new Border { Height = 3, Background = R(accent) };
        DockPanel.SetDock(stripe, Dock.Top);
        root.Children.Add(stripe);
        root.Children.Add(body);
        win.Content = root;

        win.Loaded += (_, _) => ((Button)bar.Children[0]).Focus();
        sound?.Play();
        win.ShowDialog();
        return result;
    }
}
