using BoltAction.Api;
using BoltAction.Core;
using BoltAction.Core.Online;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging.Abstractions;

namespace BoltAction.Tests;

/// <summary>Remote play: whole games over a running API, and the rules of the lobby with a clock the test controls.</summary>
public sealed class OnlineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bolt-api-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private static string Read(string folder, string file) => File.ReadAllText(Path.Combine(FullGameTests.Data, folder, file));
    private static ArmyEntry Army(string file) => new(file, 1000, Read("Armies", file + ".xml"));
    private static GameOffer Offer(string name = "Ann", string army = "US-Infantry", int seconds = 120) =>
        new(Protocol.Version, name, Army(army), "Crossroads", Read("Battlefields", "1-Crossroads.xml"), Read("", "RuleSettings.xml"), seconds);
    private static JoinRequest JoinAs(string name = "Bob") => new(Protocol.Version, name, Army("German-Grenadiers"));

    // ======================================================================== Over the network

    private async Task<(WebApplication App, Uri Address)> Serve(string url = "http://127.0.0.1:0")
    {
        var app = Program.Build(["--urls", url, "--StoreFolder", _folder, "--RequestsPerMinute", "1000000", "--Logging:LogLevel:Default", "Error"]);
        await app.StartAsync();
        return (app, new Uri(app.Urls.First() + "/"));
    }

    private static async Task<string> Play(OnlineSession s, int seed, Func<Game, Task>? onEvent = null)
    {
        s.Open();
        Assert.True(await s.Started().WaitAsync(TimeSpan.FromSeconds(20)));
        Game g = null!;
        g = s.NewGame(new ComputerPlayer(seed), _ => onEvent?.Invoke(g) ?? Task.CompletedTask);
        await g.PlayAsync();
        await s.Finish(g.Winner);
        return string.Join("\n", g.Log.Select(e => e.Text));
    }

    [Fact]
    public async Task Two_copies_play_the_same_game_through_a_restart_and_a_dropped_player()
    {
        var (app, address) = await Serve();
        using OnlineClient ann = new(address), bob = new(address);
        var annKey = await ann.Register();
        await bob.Register();
        var invite = await ann.Invite(Offer());
        Assert.Equal("Ann", (await bob.Look(invite.Code!.ToLowerInvariant().Replace("-", " "))).PlayerName);
        var joined = await bob.Join(invite.Code, JoinAs());

        // Ann closes the game in turn 2 and comes back; the API restarts while she is away
        var bobs = new OnlineSession(bob, joined);
        var bobPlays = Task.Run(() => Play(bobs, 2));
        var first = new OnlineSession(ann, invite);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Play(first, 1, g => g.Turn == 2 ? throw new OperationCanceledException() : Task.CompletedTask));
        first.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
        await Task.Delay(1500);
        (app, _) = await Serve(address.ToString());

        using var back = new OnlineClient(address, annKey);
        var open = Assert.Single(await back.Matches());
        Assert.True(open.Playing && open.Decisions > 10);
        using var again = new OnlineSession(back, new(open.MatchId, open.Side, null));
        var logs = await Task.WhenAll(Play(again, 77), bobPlays).WaitAsync(TimeSpan.FromMinutes(5));
        Assert.Equal(logs[0], logs[1]);
        Assert.Contains("Turn 3", logs[0]);
        Assert.Empty(await back.Matches());
        bobs.Dispose();
        await app.DisposeAsync();
    }

    [Fact]
    public async Task Forty_order_dice_a_side_play_a_turn_online()
    {
        var (app, address) = await Serve();
        using OnlineClient ann = new(address), bob = new(address);
        await ann.Register();
        await bob.Register();
        var invite = await ann.Invite(Offer() with { Army = new("Big one", 5000, BigBattleTests.Large("US-Infantry.xml", 40, 5000)) });
        var joined = await bob.Join(invite.Code!, JoinAs() with { Army = new("Bigger", 5000, BigBattleTests.Large("German-Grenadiers.xml", 40, 5000)) });
        using OnlineSession anns = new(ann, invite), bobs = new(bob, joined);
        Task Turn(Game g) => g.Turn == 2 ? throw new OperationCanceledException() : Task.CompletedTask;
        await Task.WhenAll(Assert.ThrowsAsync<OperationCanceledException>(() => Play(anns, 1, Turn)), Assert.ThrowsAsync<OperationCanceledException>(() => Play(bobs, 2, Turn))).WaitAsync(TimeSpan.FromMinutes(3));
        await app.DisposeAsync();
    }

    [Fact]
    public async Task Resigning_and_bad_requests_reach_the_players()
    {
        var (app, address) = await Serve();
        await using var _ = app;
        using OnlineClient ann = new(address), bob = new(address), nobody = new(address, new("AAAA-AAAA", "x"));
        await ann.Register();
        await bob.Register();
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<OnlineException>(() => nobody.Matches())).Status);
        Assert.Contains("No game", (await Assert.ThrowsAsync<OnlineException>(() => bob.Look("ZZZZ-ZZZZ"))).Message);
        await Assert.ThrowsAsync<OnlineException>(() => ann.Invite(Offer() with { Protocol = 99 }));

        // The first waits, the second is matched
        var a = await ann.Available(Offer());
        using var waiting = new OnlineSession(ann, a);
        waiting.Open();
        var b = await bob.Available(Offer("Bob", "Soviet-Guards"));
        Assert.Equal((a.MatchId, 1), (b.MatchId, b.Side));
        Assert.True(await waiting.Started().WaitAsync(TimeSpan.FromSeconds(10)));
        await ann.Decide(a.MatchId, new(0, new("Order", "x")));
        await bob.Leave(b.MatchId);
        for (var i = 0; i < 100 && waiting.State!.Phase != MatchPhase.Over; i++) await Task.Delay(50);
        Assert.Equal((MatchEnd.Resigned, 0), (waiting.State!.End, waiting.State.Winner));
        Assert.Equal("Bob", waiting.Opponent);
    }

    [Theory]
    [InlineData("boltaction.azurewebsites.net", "https://boltaction.azurewebsites.net/")]
    [InlineData("http://localhost:5080", "http://localhost:5080/")]
    [InlineData("http://192.168.1.20:5080/", "http://192.168.1.20:5080/")]
    [InlineData("http://example.com", null)]
    [InlineData("ftp://example.com", null)]
    public void Addresses_are_encrypted_outside_the_own_network(string typed, string? expected)
    {
        if (expected is null) Assert.Throws<FormatException>(() => OnlineClient.Address(typed));
        else Assert.Equal(expected, OnlineClient.Address(typed).ToString());
    }

    // ======================================================================== The lobby's clocks

    /// <summary>A clock that the tests can set forward.</summary>
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private Lobby NewLobby() => new(new Store(_folder, NullLogger<Store>.Instance), _clock);
    private Task<MatchState> Poll(Lobby l, string player, Ticket t, int waitingFor = -1) => l.Poll(player, t.MatchId, 0, waitingFor, -1, TimeSpan.Zero, default);

    [Fact]
    public async Task Only_a_player_who_is_waited_for_can_run_out_of_time()
    {
        var l = NewLobby();
        string ann = l.Register().Id, bob = l.Register().Id;
        var a = l.Invite(ann, Offer());
        var b = l.Join(bob, a.Code!, JoinAs());
        l.Decide(ann, a.MatchId, new(0, new("Order", "x")));
        Assert.Null((await Poll(l, bob, b)).Owes);
        await Poll(l, ann, a, 1); // Ann waits for decision 1, so Bob owes it
        _clock.Now += TimeSpan.FromSeconds(100);
        var s = await Poll(l, ann, a, 1);
        Assert.Equal((1, 20), (s.Owes, s.SecondsLeft));
        Assert.Throws<Refused>(() => l.Claim(ann, a.MatchId));

        // Coming back does not give Bob new time
        await Poll(l, bob, b);
        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.Throws<Refused>(() => l.Claim(bob, b.MatchId));
        l.Claim(ann, a.MatchId);
        s = await Poll(l, bob, b);
        Assert.Equal((MatchPhase.Over, MatchEnd.TimedOut, 0), (s.Phase, s.End, s.Winner));
        Assert.Equal(410, Assert.Throws<Refused>(() => l.Decide(bob, b.MatchId, new(1, new("Order", "y")))).Status);
    }

    [Fact]
    public async Task Offers_lapse_and_a_player_who_left_is_not_matched()
    {
        var l = NewLobby();
        string ann = l.Register().Id, bob = l.Register().Id, cat = l.Register().Id;
        l.Available(ann, Offer());
        _clock.Now += TimeSpan.FromSeconds(50); // Ann's game no longer asks
        var b = l.Available(bob, Offer("Bob"));
        Assert.Equal(0, b.Side);
        Assert.Equal(b.MatchId, l.Available(cat, Offer("Cat")).MatchId);

        var code = l.Invite(ann, Offer());
        Assert.Throws<Refused>(() => l.Join(ann, code.Code!, JoinAs()));
        _clock.Now += TimeSpan.FromHours(3);
        l.Join(bob, code.Code!, JoinAs());
        await Poll(l, bob, new(code.MatchId, 1, null), 0);
        _clock.Now += TimeSpan.FromMinutes(10);
        Assert.Throws<Refused>(() => l.Claim(bob, code.MatchId)); // Ann has not been back since she sent the code

        var late = l.Invite(cat, Offer());
        _clock.Now += TimeSpan.FromHours(25);
        Assert.Equal(404, Assert.Throws<Refused>(() => l.Join(bob, late.Code!, JoinAs())).Status);
    }

    [Fact]
    public void Decisions_come_in_order_and_twice_is_once()
    {
        var l = NewLobby();
        string ann = l.Register().Id, bob = l.Register().Id, eve = l.Register().Id;
        var a = l.Invite(ann, Offer());
        l.Join(bob, a.Code!, JoinAs());
        Assert.Throws<Refused>(() => l.Join(eve, a.Code!, JoinAs("Eve")));
        var move = l.Decide(ann, a.MatchId, new(0, new("Order", "x")));
        Assert.Equal(move, l.Decide(ann, a.MatchId, new(0, new("Order", "x"))));
        Assert.Equal(409, Assert.Throws<Refused>(() => l.Decide(bob, a.MatchId, new(0, new("Order", "x")))).Status);
        Assert.Equal(404, Assert.Throws<Refused>(() => l.Setup(eve, a.MatchId)).Status);
        // A restart keeps players, matches and decisions
        Assert.Equal(1, NewLobby().Matches(bob).Single().Decisions);
    }
}
