using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BoltAction.Core;
using BoltAction.Core.Online;

namespace BoltAction.Api;

/// <summary>
/// The results that players agreed to share. They come without a player's id and are not linked to one. Everybody can see the totals;
/// single games only go to whoever has the key that the server was set up with.
/// </summary>
public sealed partial class ResultPool
{
    private const int MaxResults = 50_000, MaxPoints = 100_000;
    /// <summary>The largest result that is accepted, in characters.</summary>
    public const int MaxLength = 100_000;

    private readonly object _lock = new();
    private readonly Store _store;
    private readonly string? _key;
    private readonly Dictionary<string, SharedResult> _results;
    private ResultTotals? _totals;

    /// <param name="key">Opens the single games; without one nobody can read them through the API.</param>
    public ResultPool(Store store, string? key)
    {
        (_store, _key) = (store, string.IsNullOrWhiteSpace(key) ? null : key);
        _results = store.Load<SharedResult>("results").Where(Sound).DistinctBy(IdOf).ToDictionary(IdOf);
    }

    private static string IdOf(SharedResult r) => $"{r.Game}-{r.Side}";

    /// <summary>Keeps a result. The same one again changes nothing, so a game can safely send it twice.</summary>
    public void Add(string json)
    {
        if (json.Length > MaxLength || SharedResult.FromJson(json) is not { } r || !Sound(r)) throw new Refused(400, "This is not a result that this server takes.");
        lock (_lock)
        {
            if (_results.ContainsKey(IdOf(r))) return;
            if (_results.Count >= MaxResults) throw new Refused(503, "The server is full.");
            _store.Save("results", IdOf(r), r);
            _results.Add(IdOf(r), r);
            _totals = null;
        }
    }

    /// <summary>What everybody can see.</summary>
    public ResultTotals Totals() { lock (_lock) return _totals ??= ResultTotals.Of(_results.Values); }

    /// <summary>Every single result, for whoever has the key.</summary>
    public SharedResult[] All(string? header)
    {
        if (_key is null) throw new Refused(404, "This server does not give out single results.");
        if (header?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) != true ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])), SHA256.HashData(Encoding.UTF8.GetBytes(_key)))) throw new Refused(401, "The key is not right.");
        lock (_lock) return [.. _results.Values];
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\z")] private static partial Regex Code();
    [GeneratedRegex(@"^[a-z]{2,20}\z")] private static partial Regex Nation();
    [GeneratedRegex(@"^[a-z]{2,20}/[a-z0-9-]{1,120}\z")] private static partial Regex Entry();

    /// <summary>Whether a result can be one that the game made. Free text is never accepted, so that none can get in by mistake.</summary>
    private static bool Sound(SharedResult r) =>
        r is { Format: SharedResult.CurrentFormat, Engine: > 0 and < 10_000, Side: 0 or 1, Turns: > 0 and < 100, Game: not null, Mine: not null, Enemy: not null } && Code().IsMatch(r.Game) &&
        r.Day >= new DateOnly(2026, 1, 1) && r.Day <= DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)) &&
        Enum.IsDefined(r.GameType) && Enum.IsDefined(r.Outcome) && (r.Computer is not { } c || Enum.IsDefined(c)) && Sound(r.Mine) && Sound(r.Enemy);

    private static bool Sound(SharedSide s) => (s.Nation is null || Nation().IsMatch(s.Nation)) && Small(s.Points) && Small(s.OrderDice) && Math.Abs((long)s.VictoryPoints) <= MaxPoints && Small(s.KillPoints) && Small(s.PointsDestroyed) &&
        (s.Units is null || s.Units.Length <= 300 && s.Units.All(u => u is not null && (u.Entry is null || Entry().IsMatch(u.Entry)) && Enum.IsDefined(u.Kind) && Enum.IsDefined(u.Quality) && Small(u.Points) && Small(u.Lost) && Small(u.Destroyed)));

    private static bool Small(int n) => n is >= 0 and <= MaxPoints;
}
