using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoltAction.Core;
using BoltAction.Mobile;

namespace BoltAction.App;

/// <summary>The smoke that drifts behind the Windows game's windows is left out here. Whether things may move is asked in many places.</summary>
public static class Drift
{
    /// <summary>False when the player asked the phone for less movement.</summary>
    public static bool Allowed { get; internal set; } = true;
}

/// <summary>The pictures of smoke and fire. The loading screen itself belongs to the page.</summary>
public static class SplashView
{
    /// <summary>A picture that is built into the app.</summary>
    public static BitmapSource Picture(string name)
    {
        var b = new BitmapImage { StreamSource = typeof(SplashView).Assembly.GetManifestResourceStream("Splash/" + name) };
        b.EndInit();
        return b;
    }

    /// <summary>Makes something unchangeable.</summary>
    public static T Frozen<T>(T made) where T : Freezable { made.Freeze(); return made; }
}

/// <summary>Windows can read the words in a picture of a page. Phones need a list that holds text.</summary>
internal static class PictureReader
{
    /// <summary>The words in a picture, which the phone version does not read.</summary>
    public static IReadOnlyList<PictureWord> Read(PdfPicture picture) =>
        throw new InvalidDataException("This list is a picture of a page. The phone cannot read pictures: import it in the Windows game, and send the army file from there.");
}

/// <summary>Playing many games at once is left out of the phone version. Nothing here leads to these windows.</summary>
internal sealed class SimulationWindow(GameSetup? last) : Window;
/// <summary>Never opened: the phone version plays one game at a time.</summary>
internal sealed class TournamentWindow(GameSetup? last) : Window;

/// <summary>Windows opens links and folders by starting them. Here a link opens in the browser, and the folder with the files is a window.</summary>
internal static class Process
{
    /// <summary>Opens a link in the browser, or the screen with the game's files.</summary>
    public static IDisposable? Start(ProcessStartInfo what)
    {
        if (what.Address == App.DataFolder) new FilesWindow().ShowDialog();
        else Bridge.Phone.OpenLink(what.Address);
        return null;
    }
}
/// <summary>What to open, as the shared code says it.</summary>
internal sealed class ProcessStartInfo(string address) { public string Address { get; } = address; public bool UseShellExecute { get; set; } }
