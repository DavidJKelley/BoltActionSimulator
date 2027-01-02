using System.IO;
using System.Net;
using System.Net.Http;
using BoltAction.Core;
using BoltAction.Core.Online;

namespace BoltAction.App;

/// <summary>
/// Sharing the results of games, which only happens after the player named a server and agreed. Results wait in a folder beside the settings
/// until they are sent. Without this the game never calls a server for results, and when the server is away, nothing else notices.
/// </summary>
public static class ResultSharing
{
    /// <summary>
    /// The version of <see cref="Explanation"/>. Raise it when more is shared, or when who can see the results changes: sharing is then off
    /// for everyone until they agree to the new text.
    /// </summary>
    public const int Terms = 2;
    /// <summary>The server that is offered to players who have not named one. Fill it in when there is one for everybody.</summary>
    public const string UsualServer = "";
    /// <summary>More do not wait: the oldest make room.</summary>
    private const int MaxWaiting = 500;

    private static int _sending;

    /// <summary>What is shared and what is not.</summary>
    public const string Explanation =
        "The result of every game you finish is sent to a server and pooled with those of other players. Everybody can see the totals, such as how often each army wins. Single results can only be read by whoever runs the server.\n\n" +
        "Shared: the day, the game type, the number of turns, your side of the table, which side attacked, who won and the scores, whether you played a person or the computer and on which level, whether the computer played for you, the version of the game, and whether the rules were changed. " +
        "For each army, its nation, points and order dice, and for each unit its entry in the army book, its kind, quality and points, what it lost and what it destroyed. A code stands for the game.\n\n" +
        "Not shared: your name, your player id, and every name you typed for an army, a unit or a battlefield. When you play a person, the units of that person's army are left out. " +
        "Games you break off, SIMULATE and TOURNAMENT are not shared.\n\n" +
        "You can switch this off at any time. Results that were not sent yet are then deleted. Those that were sent cannot be taken back, because nothing in them says that they are yours.";

    /// <summary>Where results wait.</summary>
    public static string Folder => Path.Combine(Path.GetDirectoryName(AppSettings.FilePath)!, "SharedResults");

    /// <summary>The player agreed to the text as it is now, and to the server.</summary>
    public static bool On => AppSettings.Current.SharingTerms == Terms && AppSettings.Current.SharingServer.Length > 0;

    /// <summary>Notes that the player agreed to share with a server. Kept at once.</summary>
    public static void Agree(Uri server)
    {
        (AppSettings.Current.SharingServer, AppSettings.Current.SharingTerms) = (server.ToString(), Terms);
        AppSettings.Current.Save();
    }

    /// <summary>Switches sharing off and deletes what waits.</summary>
    public static void Stop()
    {
        AppSettings.Current.SharingTerms = 0;
        AppSettings.Current.Save();
        foreach (var f in Waiting()) Delete(f);
    }

    private static void Delete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The files of the results that wait, the newest first.</summary>
    public static IReadOnlyList<string> Waiting()
    {
        try { return Directory.Exists(Folder) ? [.. new DirectoryInfo(Folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName)] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Keeps a result if the player agreed. The record is only made then. A game never fails because of this.</summary>
    public static void Keep(Func<SharedResult> result)
    {
        if (!On) return;
        try
        {
            var r = result();
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, r.Game + ".json"), r.ToJson());
            foreach (var old in Waiting().Skip(MaxWaiting)) Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException) { }
    }

    /// <summary>Sends what waits, in the background. What cannot be sent waits for the next time.</summary>
    public static async Task Send()
    {
        if (!On || Interlocked.Exchange(ref _sending, 1) == 1) return;
        try
        {
            var server = AppSettings.Current.SharingServer;
            using var client = new OnlineClient(OnlineClient.Address(server));
            foreach (var f in Waiting())
            {
                // The player may have switched it off or chosen another server meanwhile
                if (!On || AppSettings.Current.SharingServer != server) return;
                try { await client.Share(await File.ReadAllTextAsync(f)); }
                catch (OnlineException ex) when (ex.Status == HttpStatusCode.BadRequest) { } // it will never be taken
                Delete(f);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OnlineException or OperationCanceledException or IOException or UnauthorizedAccessException or FormatException) { }
        finally { Volatile.Write(ref _sending, 0); }
    }
}
