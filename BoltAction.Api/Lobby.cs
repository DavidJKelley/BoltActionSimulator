using System.Security.Cryptography;
using System.Text;
using BoltAction.Core.Online;

namespace BoltAction.Api;

/// <summary>A request that cannot be met; the status and the message go to the caller.</summary>
public sealed class Refused(int status, string message) : Exception(message)
{
    /// <summary>The HTTP status of the answer.</summary>
    public int Status { get; } = status;
}

/// <summary>Somebody who uses the server. There are no accounts: the id and a secret key are all there is.</summary>
public sealed class Player
{
    /// <summary>Names the player, and is part of every call.</summary>
    public required string Id { get; init; }
    /// <summary>The key itself is not kept.</summary>
    public required string KeyHash { get; init; }
    /// <summary>When the player registered.</summary>
    public DateTimeOffset Created { get; init; }
}

/// <summary>One side of a match.</summary>
public sealed class Seat
{
    /// <summary>The player on this side.</summary>
    public required string PlayerId { get; init; }
    /// <summary>The name the other player sees.</summary>
    public required string Name { get; init; }
    /// <summary>The army, as its file was sent.</summary>
    public required ArmyEntry Army { get; init; }
    /// <summary>This player's game has reported its end.</summary>
    public bool Finished { get; set; }

    // Not kept over a restart: clocks then start again
    /// <summary>When the player last asked for news. Not kept over a restart.</summary>
    internal DateTimeOffset? Seen;
    /// <summary>The decision this player's game waits for; -1 while it waits for none.</summary>
    internal int WaitingFor = -1;
    /// <summary>Since when it has been waiting, for the time limit.</summary>
    internal DateTimeOffset WaitingSince;
}

/// <summary>A game between two players, with every decision so far.</summary>
public sealed class Match
{
    /// <summary>Names the match.</summary>
    public required string Id { get; init; }
    /// <summary>Null when the offer is for whoever is available.</summary>
    public string? Code { get; init; }
    /// <summary>The version of the rules engine that both games must have.</summary>
    public required int Protocol { get; init; }
    /// <summary>The battlefield's name.</summary>
    public required string FieldName { get; init; }
    /// <summary>The battlefield file.</summary>
    public required string FieldXml { get; init; }
    /// <summary>The rule values both games use.</summary>
    public required string RulesXml { get; init; }
    /// <summary>The time limit for a decision, in seconds.</summary>
    public required int MoveSeconds { get; init; }
    /// <summary>The first seed for the dice.</summary>
    public required int Seed { get; init; }
    /// <summary>The player who made the offer, then the one who joined.</summary>
    public required List<Seat> Seats { get; init; }
    /// <summary>Every decision so far, each with the seed for the dice that follow it.</summary>
    public List<Move> Moves { get; init; } = [];
    /// <summary>Whether the match waits for a player, is being played, or has ended.</summary>
    public MatchPhase Phase { get; set; }
    /// <summary>How it ended.</summary>
    public MatchEnd? End { get; set; }
    /// <summary>The side that won; null for a draw or a match that was called off.</summary>
    public int? Winner { get; set; }
    /// <summary>The last thing that happened: created, joined, a decision, or the end.</summary>
    public DateTimeOffset Last { get; set; }

    /// <summary>Goes up with every change, so that a waiting call knows that there is news.</summary>
    internal int Version;
    /// <summary>Wakes the calls that wait for news.</summary>
    internal TaskCompletionSource News = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// Players, offers and matches. It does not know the rules: it passes on decisions in order, draws the dice, and keeps the clocks.
/// Everything is in memory and written to files, so it runs as one instance.
/// </summary>
public sealed class Lobby
{
    /// <summary>Somebody not heard from for this long is not matched any more. A poll lasts 20 seconds.</summary>
    private static readonly TimeSpan Gone = TimeSpan.FromSeconds(45);
    private const int MaxOpenPerPlayer = 5, MaxPlayers = 20_000, MaxMatches = 2_000, MaxMoves = 5_000;
    // Without letters and digits that look alike
    private const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly object _lock = new();
    private readonly Store _store;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Player> _players;
    private readonly Dictionary<string, Match> _matches;

    /// <summary>Reads the players and matches that were kept from before.</summary>
    public Lobby(Store store, TimeProvider time)
    {
        (_store, _time) = (store, time);
        _players = store.Load<Player>("players").ToDictionary(p => p.Id);
        _matches = store.Load<Match>("matches").ToDictionary(m => m.Id);
        // Everyone gets a moment to come back after a restart
        foreach (var s in _matches.Values.SelectMany(m => m.Seats)) s.Seen = Now;
    }

    private DateTimeOffset Now => _time.GetUtcNow();
    private static string Random(int n) => RandomNumberGenerator.GetString(Letters, n);
    private static int Seed() => RandomNumberGenerator.GetInt32(int.MaxValue);
    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    // ======================================================================== Players

    /// <summary>Makes a new player. The key is only given out here.</summary>
    public PlayerKey Register()
    {
        lock (_lock)
        {
            if (_players.Count >= MaxPlayers) throw new Refused(503, "The server is full.");
            string id, key = RandomNumberGenerator.GetHexString(48);
            do id = $"{Random(4)}-{Random(4)}"; while (_players.ContainsKey(id));
            var p = new Player { Id = id, KeyHash = Hash(key), Created = Now };
            _players.Add(id, p);
            _store.Save("players", id, p);
            return new(id, key);
        }
    }

    /// <summary>The player an Authorization header belongs to.</summary>
    public string Who(string? header)
    {
        if (header?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true && header[7..].Split(':', 2) is [var id, var key])
            lock (_lock)
                if (_players.TryGetValue(id, out var p) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(key)), Encoding.ASCII.GetBytes(p.KeyHash)))
                    return id;
        throw new Refused(401, "The server does not know this player.");
    }

    // ======================================================================== Offers

    /// <summary>Offers a game and gives the code for it.</summary>
    public Ticket Invite(string player, GameOffer offer)
    {
        lock (_lock)
        {
            string code;
            do code = $"{Random(4)}-{Random(4)}"; while (_matches.Values.Any(m => m.Code == code));
            return Offer(player, offer, code);
        }
    }

    /// <summary>Puts a game on offer, with a code to join it.</summary>
    private Ticket Offer(string player, GameOffer o, string? code)
    {
        Tidy();
        CheckArmy(o.Protocol, o.PlayerName, o.Army);
        if (!Protocol.MoveTimes.Contains(o.MoveSeconds)) throw new Refused(400, "That time limit is not offered.");
        if (o.FieldXml is not { Length: > 0 and <= Protocol.MaxFile } || o.RulesXml is not { Length: <= Protocol.MaxFile } || o.FieldName is not { Length: <= 200 })
            throw new Refused(400, "The battlefield file is missing or too large.");
        if (_matches.Values.Count(m => m.Phase != MatchPhase.Over && SideOf(m, player) is not null) >= MaxOpenPerPlayer) throw new Refused(409, $"You already have {MaxOpenPerPlayer} games open. Finish or leave one first.");
        if (_matches.Count >= MaxMatches) throw new Refused(503, "The server is full.");
        var m = new Match
        {
            Id = RandomNumberGenerator.GetHexString(24, true), Code = code, Protocol = o.Protocol, FieldName = o.FieldName, FieldXml = o.FieldXml, RulesXml = o.RulesXml,
            MoveSeconds = o.MoveSeconds, Seed = Seed(), Last = Now, Seats = [new() { PlayerId = player, Name = Clean(o.PlayerName), Army = o.Army, Seen = Now }]
        };
        _matches.Add(m.Id, m);
        Changed(m, true);
        return new(m.Id, 0, code);
    }

    private static void CheckArmy(int protocol, string? name, ArmyEntry? army)
    {
        if (protocol != Protocol.Version) throw new Refused(409, "Your version of the game does not fit this server's. Update both.");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 40) throw new Refused(400, "Enter a name of up to 40 characters.");
        if (army?.Xml is not { Length: > 0 and <= Protocol.MaxFile } || army.Name is not { Length: <= 200 }) throw new Refused(400, "The army file is missing or too large.");
    }

    private static string Clean(string name) => new([.. name.Trim().Where(c => !char.IsControl(c))]);

    private Match Offered(string code)
    {
        code = new([.. code.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit)]);
        return _matches.Values.FirstOrDefault(m => m.Code?.Replace("-", "") == code && m.Phase == MatchPhase.Waiting)
            ?? throw new Refused(404, "No game is waiting under this code. It may have been withdrawn or already used.");
    }

    /// <summary>What a code stands for, before joining.</summary>
    public OfferInfo Look(string code)
    {
        lock (_lock)
        {
            Tidy();
            var m = Offered(code);
            return new(m.Seats[0].Name, m.Seats[0].PlayerId, m.Seats[0].Army.Name, m.Seats[0].Army.Points, m.FieldName, m.MoveSeconds);
        }
    }

    /// <summary>Takes the free side of an offered game, which then starts.</summary>
    public Ticket Join(string player, string code, JoinRequest join)
    {
        lock (_lock)
        {
            Tidy();
            return Join(player, Offered(code), join);
        }
    }

    private Ticket Join(string player, Match m, JoinRequest j)
    {
        CheckArmy(j.Protocol, j.PlayerName, j.Army);
        if (m.Protocol != j.Protocol) throw new Refused(409, "The other player has a different version of the game.");
        if (m.Seats[0].PlayerId == player) throw new Refused(409, "This is your own code. Send it to the other player.");
        m.Seats.Add(new() { PlayerId = player, Name = Clean(j.PlayerName), Army = j.Army, Seen = Now });
        (m.Phase, m.Last) = (MatchPhase.Playing, Now);
        // Whoever sent a code may have closed the game since: no time runs until it is back
        if (Now - m.Seats[0].Seen > Gone) m.Seats[0].Seen = null;
        Changed(m, true);
        return new(m.Id, 1, m.Code);
    }

    /// <summary>Pairs the player with the one who has been available longest, or makes them available themselves.</summary>
    public Ticket Available(string player, GameOffer o)
    {
        lock (_lock)
        {
            Tidy();
            foreach (var old in _matches.Values.Where(m => m.Phase == MatchPhase.Waiting && m.Code is null && m.Seats[0].PlayerId == player).ToList()) Over(old, MatchEnd.Cancelled, null);
            var waiting = _matches.Values.Where(m => m.Phase == MatchPhase.Waiting && m.Code is null && m.Protocol == o.Protocol && Now - m.Seats[0].Seen < Gone).MinBy(m => m.Last);
            return waiting is null ? Offer(player, o, null) : Join(player, waiting, new(o.Protocol, o.PlayerName, o.Army));
        }
    }

    // ======================================================================== Matches

    private static int? SideOf(Match m, string player) => m.Seats.FindIndex(s => s.PlayerId == player) is >= 0 and var i ? i : null;

    private (Match Match, int Side) Find(string player, string id) =>
        _matches.TryGetValue(id, out var m) && SideOf(m, player) is { } side ? (m, side) : throw new Refused(404, "This game is not on the server any more.");

    /// <summary>A player's matches that are not over.</summary>
    public MatchInfo[] Matches(string player)
    {
        lock (_lock)
        {
            Tidy();
            return [.. _matches.Values.Where(m => m.Phase != MatchPhase.Over && SideOf(m, player) is { } s && !m.Seats[s].Finished).OrderByDescending(m => m.Last)
                .Select(m => (Match: m, Side: SideOf(m, player)!.Value))
                .Select(x => new MatchInfo(x.Match.Id, x.Side, x.Match.Code, x.Match.Seats.ElementAtOrDefault(1 - x.Side)?.Name, x.Match.FieldName, x.Match.Phase == MatchPhase.Playing, x.Match.Moves.Count))];
        }
    }

    /// <summary>Everything both games need to set up the same battle.</summary>
    public MatchSetup Setup(string player, string id)
    {
        lock (_lock)
        {
            var (m, _) = Find(player, id);
            if (m.Seats.Count < 2) throw new Refused(409, "Nobody has joined yet.");
            return new(m.Seed, m.FieldXml, m.RulesXml, [.. m.Seats.Select(s => s.Army)], [.. m.Seats.Select(s => s.Name)], [.. m.Seats.Select(s => s.PlayerId)], m.MoveSeconds);
        }
    }

    /// <summary>Answers when there is news for the caller, or after <paramref name="hold"/>.</summary>
    public async Task<MatchState> Poll(string player, string id, int have, int waitingFor, int version, TimeSpan hold, CancellationToken cancel)
    {
        var until = Now + hold;
        var first = true;
        while (true)
        {
            Task news;
            TimeSpan wait;
            lock (_lock)
            {
                var (m, side) = Find(player, id);
                // Only at first: a poll the game has given up on must not undo what a newer one said
                if (first) Hear(m, side, waitingFor);
                first = false;
                if (m.Version != version || m.Moves.Count > have || m.Phase == MatchPhase.Over || Now >= until) return State(m, side, have);
                (news, wait) = (m.News.Task, until - Now);
            }
            await Task.WhenAny(news, Task.Delay(wait, _time, cancel));
            cancel.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Notes that a player's game is there, and which decision it waits for.</summary>
    private void Hear(Match m, int side, int waitingFor)
    {
        var s = m.Seats[side];
        var back = s.Seen is null || Now - s.Seen > Gone;
        if (s.Seen is null) foreach (var x in m.Seats) x.WaitingSince = Now;
        s.Seen = Now;
        if (s.WaitingFor != waitingFor) (s.WaitingFor, s.WaitingSince) = (waitingFor, Now);
        else if (!back) return;
        Changed(m, false);
    }

    /// <summary>
    /// The side that must decide and the time it has left. The API cannot tell from the rules whose decision is next. It knows from
    /// the games: one that waits for the next decision says so, and then the other one owes it.
    /// </summary>
    private (int Side, TimeSpan Left)? Clock(Match m)
    {
        if (m.Phase != MatchPhase.Playing || m.Seats.Any(s => s.Finished || s.Seen is null)) return null;
        var waiting = m.Seats.Select(s => s.WaitingFor == m.Moves.Count).ToArray();
        if (waiting[0] == waiting[1]) return null;
        var waiter = waiting[0] ? 0 : 1;
        return (1 - waiter, m.Seats[waiter].WaitingSince + TimeSpan.FromSeconds(m.MoveSeconds) - Now);
    }

    private MatchState State(Match m, int side, int have)
    {
        var other = m.Seats.ElementAtOrDefault(1 - side);
        var clock = Clock(m);
        return new(m.Version, m.Phase, [.. m.Moves.Skip(Math.Max(0, have))], other?.Name, other is null ? null : other.Seen is { } seen ? (int)(Now - seen).TotalSeconds : int.MaxValue,
            clock?.Side, clock is { } c ? (int)Math.Ceiling(Math.Max(0, c.Left.TotalSeconds)) : null, m.End, m.Winner);
    }

    /// <summary>Adds a player's decision to the match, with a new seed for the dice. Only the next decision in the order is accepted.</summary>
    public Move Decide(string player, string id, MovePost post)
    {
        lock (_lock)
        {
            var (m, side) = Find(player, id);
            var d = post.Decision;
            if (d?.Kind is not { Length: <= 20 } || d.Check is not { Length: <= 32 } || d.Units?.Length > 200 || d.Order?.Length > 20) throw new Refused(400, "The decision cannot be read.");
            // The same decision again, because the answer to the first time got lost
            if (m.Moves.Count > 0 && post.Index == m.Moves.Count - 1 && m.Moves[^1] is var last && last.Side == side && last.Decision.Check == d.Check && last.Decision.Kind == d.Kind) return last;
            if (m.Phase != MatchPhase.Playing) throw new Refused(410, "The game is over.");
            if (post.Index != m.Moves.Count) throw new Refused(409, "The two games no longer match.");
            if (m.Moves.Count >= MaxMoves) throw new Refused(409, "The game is too long.");
            var move = new Move(side, Seed(), d);
            m.Moves.Add(move);
            m.Last = Now;
            m.Seats[side].Seen = Now;
            Changed(m, true);
            return move;
        }
    }

    /// <summary>Withdraws an offer, or resigns a game that is being played.</summary>
    public void Leave(string player, string id)
    {
        lock (_lock)
        {
            var (m, side) = Find(player, id);
            if (m.Phase == MatchPhase.Waiting) Over(m, MatchEnd.Cancelled, null);
            else if (m.Phase == MatchPhase.Playing) Over(m, m.Moves.Count == 0 ? MatchEnd.Cancelled : MatchEnd.Resigned, m.Moves.Count == 0 ? null : 1 - side);
        }
    }

    /// <summary>Ends a game whose other player took too long.</summary>
    public void Claim(string player, string id)
    {
        lock (_lock)
        {
            var (m, side) = Find(player, id);
            if (m.Phase == MatchPhase.Over) return;
            if (Clock(m) is not { } c || c.Side == side || c.Left > TimeSpan.Zero) throw new Refused(409, "The other player still has time.");
            Over(m, MatchEnd.TimedOut, side);
        }
    }

    /// <summary>Notes the result one game reports. The match ends when both have.</summary>
    public void Finish(string player, string id, int? winner)
    {
        lock (_lock)
        {
            var (m, side) = Find(player, id);
            if (m.Phase != MatchPhase.Playing) return;
            m.Seats[side].Finished = true;
            if (m.Seats.All(s => s.Finished)) Over(m, MatchEnd.Finished, winner is 0 or 1 ? winner : null);
            else Changed(m, true);
        }
    }

    private void Over(Match m, MatchEnd end, int? winner)
    {
        (m.Phase, m.End, m.Winner, m.Last) = (MatchPhase.Over, end, winner, Now);
        Changed(m, true);
    }

    private void Changed(Match m, bool save)
    {
        m.Version++;
        if (save) _store.Save("matches", m.Id, m);
        var old = m.News;
        m.News = new(TaskCreationOptions.RunContinuationsAsynchronously);
        old.TrySetResult();
    }

    /// <summary>Drops what nobody will come back to.</summary>
    private void Tidy()
    {
        foreach (var m in _matches.Values.ToList())
        {
            var age = Now - m.Last;
            var drop = m.Phase switch
            {
                MatchPhase.Waiting when m.Code is null => Now - (m.Seats[0].Seen ?? m.Last) > Gone * 2,
                MatchPhase.Waiting => age > TimeSpan.FromDays(1),
                MatchPhase.Playing => age > TimeSpan.FromDays(14),
                _ => age > TimeSpan.FromHours(1)
            };
            if (!drop) continue;
            _matches.Remove(m.Id);
            _store.Delete("matches", m.Id);
        }
    }
}
