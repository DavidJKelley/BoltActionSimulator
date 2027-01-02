using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using BoltAction.Core.Online;

namespace BoltAction.App;

/// <summary>How the armies do in the results that players shared on a server.</summary>
public sealed class TotalsWindow : Window
{
    /// <summary>Opens the window, and asks the server.</summary>
    public TotalsWindow(Uri server)
    {
        (Title, Width, Height, ShowInTaskbar, WindowStartupLocation) = ("Shared results", 560, 620, false, WindowStartupLocation.CenterOwner);
        Style = (Style)FindResource("HelmWindow");
        var text = new TextBlock { Text = "Asking the server…", TextWrapping = TextWrapping.Wrap, Margin = new(24, 18, 24, 18) };
        Content = new ScrollViewer { Content = text };
        Loaded += async (_, _) =>
        {
            try
            {
                using var client = new OnlineClient(server);
                text.Text = Describe(await client.Totals());
            }
            catch (Exception ex) when (ex is OnlineException or HttpRequestException or OperationCanceledException) { text.Text = ex is OnlineException ? ex.Message : "The server does not answer. Try again later."; }
        };
    }

    /// <summary>The totals in words.</summary>
    internal static string Describe(ResultTotals all)
    {
        static string Title(string nation) => ArmyWindow.Books.FirstOrDefault(b => b.Nation == nation)?.Title ?? nation;
        static string Line(int games, int won, int draw, int lost) => $"{100.0 * won / games:0}% won. {games} {(games == 1 ? "game" : "games")}: {won} won, {draw} drawn, {lost} lost";
        if (all.Games == 0) return "Nobody has shared a result on this server yet.";
        var t = new StringBuilder($"{all.Games} shared {(all.Games == 1 ? "game" : "games")}. Counted here: {all.Counted}, those with the usual rules and two armies from the army books.\n");
        foreach (var n in all.Nations.OrderByDescending(n => (double)n.Won / n.Games).ThenByDescending(n => n.Games))
        {
            t.Append($"\n{Title(n.Nation).ToUpperInvariant()}\n{Line(n.Games, n.Won, n.Draw, n.Lost)}\n");
            foreach (var p in all.Pairs.Where(p => p.Nation == n.Nation).OrderByDescending(p => p.Games)) t.Append($"•  against {Title(p.Against)}: {Line(p.Games, p.Won, p.Draw, p.Lost)}\n");
        }
        return t.ToString();
    }
}
