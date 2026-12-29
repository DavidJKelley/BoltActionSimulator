using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BoltAction.Core.Online;

/// <summary>The API refused something; the message is for the player.</summary>
public sealed class OnlineException(string message, HttpStatusCode status) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>Calls the API.</summary>
public sealed class OnlineClient : IDisposable
{
    private readonly HttpClient _http;

    public PlayerKey? Player { get; private set; }

    public OnlineClient(Uri server, PlayerKey? player = null)
    {
        // Longer than the API holds a poll open
        _http = new() { BaseAddress = server, Timeout = TimeSpan.FromSeconds(45) };
        Use(player);
    }

    private void Use(PlayerKey? player)
    {
        Player = player;
        _http.DefaultRequestHeaders.Authorization = player is null ? null : new AuthenticationHeaderValue("Bearer", $"{player.Id}:{player.Key}");
    }

    /// <summary>Checks an address typed by the player. The key travels with every call, so it must be encrypted outside the own network.</summary>
    public static Uri Address(string text)
    {
        text = text.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new FormatException("The server's address is not a web address.");
        if (uri.Scheme == "http" && !IsLocal(uri)) throw new FormatException("The server's address must start with https://.");
        return uri;
    }

    private static bool IsLocal(Uri uri)
    {
        if (uri.IsLoopback) return true;
        return IPAddress.TryParse(uri.Host, out var ip) && ip.GetAddressBytes() is { Length: 4 } b &&
               (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and < 32);
    }

    public async Task<PlayerKey> Register(CancellationToken cancel = default)
    {
        var key = await Post<PlayerKey>("api/players", new { }, cancel);
        Use(key);
        return key;
    }

    public Task<Ticket> Invite(GameOffer offer, CancellationToken cancel = default) => Post<Ticket>("api/invites", offer, cancel);
    public Task<OfferInfo> Look(string code, CancellationToken cancel = default) => Get<OfferInfo>($"api/invites/{Uri.EscapeDataString(code)}", cancel);
    public Task<Ticket> Join(string code, JoinRequest join, CancellationToken cancel = default) => Post<Ticket>($"api/invites/{Uri.EscapeDataString(code)}/join", join, cancel);
    /// <summary>Plays whoever is available, or waits for the next one who is.</summary>
    public Task<Ticket> Available(GameOffer offer, CancellationToken cancel = default) => Post<Ticket>("api/available", offer, cancel);

    public Task<MatchInfo[]> Matches(CancellationToken cancel = default) => Get<MatchInfo[]>("api/matches", cancel);
    public Task<MatchSetup> Setup(string match, CancellationToken cancel = default) => Get<MatchSetup>($"api/matches/{match}/setup", cancel);
    /// <summary>The match's state; the API holds the answer back until something changes, for up to 20 seconds.</summary>
    /// <param name="waitingFor">The number of the decision this game waits for from the other player, or -1.</param>
    public Task<MatchState> Poll(string match, int have, int waitingFor, int version, CancellationToken cancel = default) =>
        Get<MatchState>($"api/matches/{match}?have={have}&waitingFor={waitingFor}&version={version}", cancel);
    public Task<Move> Decide(string match, MovePost move, CancellationToken cancel = default) => Post<Move>($"api/matches/{match}/decisions", move, cancel);
    /// <summary>Withdraws an offer, or resigns a game.</summary>
    public Task Leave(string match, CancellationToken cancel = default) => Post<JsonElement>($"api/matches/{match}/leave", new { }, cancel);
    public Task Claim(string match, CancellationToken cancel = default) => Post<JsonElement>($"api/matches/{match}/claim", new { }, cancel);
    public Task Finish(string match, int? winner, CancellationToken cancel = default) => Post<JsonElement>($"api/matches/{match}/finish", new FinishPost(winner), cancel);

    private async Task<T> Get<T>(string path, CancellationToken cancel)
    {
        using var r = await _http.GetAsync(path, cancel).ConfigureAwait(false);
        return await Read<T>(r, cancel).ConfigureAwait(false);
    }

    private async Task<T> Post<T>(string path, object body, CancellationToken cancel)
    {
        using var r = await _http.PostAsJsonAsync(path, body, cancel).ConfigureAwait(false);
        return await Read<T>(r, cancel).ConfigureAwait(false);
    }

    private static async Task<T> Read<T>(HttpResponseMessage r, CancellationToken cancel)
    {
        try
        {
            if (r.IsSuccessStatusCode) return (await r.Content.ReadFromJsonAsync<T>(cancel).ConfigureAwait(false))!;
            var problem = r.Content.Headers.ContentType?.MediaType == "application/json" ? await r.Content.ReadFromJsonAsync<Problem>(cancel).ConfigureAwait(false) : null;
            throw new OnlineException(problem?.Message ?? (r.StatusCode == HttpStatusCode.TooManyRequests ? "Too many requests. Wait a minute." : $"The server answered {(int)r.StatusCode}."), r.StatusCode);
        }
        catch (JsonException) { throw new OnlineException("That address does not answer like a Bolt Action server.", HttpStatusCode.BadGateway); }
    }

    public void Dispose() => _http.Dispose();
}
