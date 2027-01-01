using System.IO;
using System.Windows;
using BoltAction.Core;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>The program: shows the opening picture, then the main window.</summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        WindowCommands.Register();
        Help.HelpWindow.Register();
        DispatcherUnhandledException += (_, x) =>
        {
            HelmDialog.Show(MainWindow, x.Exception.Message, "Something went wrong", MessageBoxButton.OK, MessageBoxImage.Error);
            x.Handled = true;
        };
        base.OnStartup(e);
    }

    private async void App_Startup(object sender, StartupEventArgs e) => await Launch();

    /// <summary>Shows the splash screen while the game loads, and then the main window.</summary>
    /// <param name="prepare">Called with each window before it is shown.</param>
    public async Task Launch(Action<Window>? prepare = null)
    {
        var splash = await SplashWindow.Open(prepare);
        await Task.Run(() => Load((status, progress) => splash?.Report(status, progress)));
        var main = new MainWindow();
        MainWindow = main;
        prepare?.Invoke(main);
        if (splash is not null) await splash.Finish();
        main.Show();
        main.Activate();
        splash?.End();
    }

    /// <summary>Reads everything once, so that the windows open quickly. A faulty file is reported by the window that uses it.</summary>
    private static void Load(Action<string, double> report)
    {
        string[] Files(string folder) => Directory.Exists(Path.Combine(DataFolder, folder)) ? Directory.GetFiles(Path.Combine(DataFolder, folder), "*.xml") : [];
        static void Try(Action read)
        {
            try { read(); }
            catch (Exception) { }
        }
        var steps = new List<(string Status, Action Read)> { ("Reading the army books", ArmyWindow.ReadBooks) };
        steps.AddRange(Files("Armies").Select(f => ("Mustering the armies", (Action)(() => ArmyFile.Load(f)))));
        steps.AddRange(Files("Battlefields").Select(f => ("Scouting the battlefields", (Action)(() => Battlefield.Load(f)))));
        Try(() => steps.AddRange(MapPainter.Maps.Select(m => ("Unrolling the maps", (Action)(() => MapPainter.Ground(m))))));
        for (var i = 0; i < steps.Count; i++)
        {
            report(steps[i].Status, i / (double)steps.Count);
            Try(steps[i].Read);
        }
        Try(Sound.Speaker.Prepare);
        report("Opening the command deck", 0.98);
    }

    /// <summary>
    /// The Data folder: the one next to the solution when the game runs from Visual Studio, so that files added to it survive
    /// a rebuild; otherwise the copy beside the program.
    /// </summary>
    public static string DataFolder { get; } = FindData();

    private static string FindData()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "BoltActionGame.sln")) && Directory.Exists(Path.Combine(d.FullName, "Data")))
                return Path.Combine(d.FullName, "Data");
        return Path.Combine(AppContext.BaseDirectory, "Data");
    }
}
