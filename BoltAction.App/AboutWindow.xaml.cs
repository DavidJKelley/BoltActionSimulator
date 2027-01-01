using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BoltAction.App;

/// <summary>What this game is, in front of the battle from the splash screen.</summary>
public partial class AboutWindow : Window
{
    private readonly SplashView _view = new(framed: false) { Light = 0 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>Builds the window.</summary>
    public AboutWindow()
    {
        InitializeComponent();
        Picture.Child = _view;
        VersionText.Text = $"Version {typeof(App).Assembly.GetName().Version?.ToString(2)}";

        static int Files(string folder) => Directory.Exists(Path.Combine(App.DataFolder, folder)) ? Directory.GetFiles(Path.Combine(App.DataFolder, folder), "*.xml").Length : 0;
        var books = ArmyWindow.Books;
        var facts = new[] { (books.Count, "army books"), (books.Sum(b => b.Entries.Count), "units"), (Files("Armies"), "armies"), (Files("Battlefields"), "battlefields") };
        foreach (var (count, name) in facts)
        {
            Facts.ColumnDefinitions.Add(new());
            var fact = new StackPanel();
            fact.Children.Add(new TextBlock { Text = $"{count:#,0}", FontSize = 22, FontWeight = FontWeights.SemiBold });
            fact.Children.Add(new TextBlock { Text = name, FontSize = 11.5, Foreground = UnitRow.Theme("DimBrush") });
            Grid.SetColumn(fact, Facts.ColumnDefinitions.Count - 1);
            Facts.Children.Add(fact);
        }

        CompositionTarget.Rendering += Frame;
        Closed += (_, _) => CompositionTarget.Rendering -= Frame;
    }

    private void Frame(object? sender, EventArgs e)
    {
        var t = _clock.Elapsed.TotalSeconds;
        // A still picture for those who have switched animations off in Windows
        if (!Drift.Allowed && _view.Light >= 1) return;
        (_view.Time, _view.Light) = Drift.Allowed ? (t, t / 0.6) : (2.6, 1);
        _view.InvalidateVisual();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
