using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BoltAction.Core.Online;

/// <summary>The two copies of the game no longer agree, or the other one sent something impossible.</summary>
public sealed class OutOfStepException(string message) : Exception(message);

/// <summary>Dice both copies roll alike: the API gives them a new seed after every decision.</summary>
public sealed class SharedDice(int seed) : Dice(seed)
{
    private Random _random = new(seed);
    /// <summary>Starts the dice again from a seed.</summary>
    public void Reseed(int seed) => _random = new(seed);
    public override int D6() => _random.Next(1, 7);
    public override int Pick(int count) => _random.Next(count);
}

/// <summary>
/// One match as this computer takes part in it. Both computers run the whole game; only the players' decisions travel. A game that
/// was closed is caught up by running all its decisions again.
/// </summary>
public sealed class OnlineSession(OnlineClient client, Ticket ticket) : IDisposable
{
    private readonly CancellationTokenSource _closed = new();
    private readonly object _lock = new();
    private readonly List<Move> _moves = [];
    private CancellationTokenSource _repoll = new();
    private TaskCompletionSource _news = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _next, _waitingFor = -1;
    private DateTime _stateAt;

    /// <summary>The match and this player's place in it.</summary>
    public Ticket Ticket { get; } = ticket;
    /// <summary>The side this player has.</summary>
    public int Side => Ticket.Side;
    /// <summary>The files of the match; null until somebody has joined.</summary>
    public MatchSetup? Setup { get; private set; }
    /// <summary>The last thing the API said about the match.</summary>
    public MatchState? State { get; private set; }
    /// <summary>False while the API cannot be reached; the session keeps trying.</summary>
    public bool Connected { get; private set; } = true;
    /// <summary>The dice of the match; null until it starts.</summary>
    public SharedDice? Dice { get; private set; }
    /// <summary>The game is running through decisions made before it was opened here.</summary>
    public bool CatchingUp { get { lock (_lock) return _next < _caughtUpAt; } }
    private int _caughtUpAt;

    /// <summary>The other player's name.</summary>
    public string Opponent => State?.Opponent ?? "your opponent";
    /// <summary>What is left of the time of the side that must decide, counted on from the last news.</summary>
    public TimeSpan? TimeLeft => State?.SecondsLeft is { } s ? TimeSpan.FromSeconds(Math.Max(0, s - (DateTime.UtcNow - _stateAt).TotalSeconds)) : null;
    /// <summary>The other player has run out of time, so this one may claim the win.</summary>
    public bool CanClaim => State is { Phase: MatchPhase.Playing } s && s.Owes == 1 - Side && TimeLeft == TimeSpan.Zero;

    /// <summary>Something about the match or the connection changed. Raised on any thread.</summary>
    public event Action? Changed;

    /// <summary>Follows the match until the session is closed or the match is over.</summary>
    public void Open() => _ = Task.Run(Follow);

    /// <summary>Asks the API for news again and again, and keeps trying when the connection is lost.</summary>
    private async Task Follow()
    {
        var pause = 1;
        while (!_closed.IsCancellationRequested)
        {
            CancellationToken repoll;
            int have, waiting;
            lock (_lock)
            {
                if (_repoll.IsCancellationRequested) _repoll = new();
                (repoll, have, waiting) = (_repoll.Token, _moves.Count, _waitingFor);
            }
            using var either = CancellationTokenSource.CreateLinkedTokenSource(repoll, _closed.Token);
            try
            {
                // After a failure, ask for an answer at once
                var s = await client.Poll(Ticket.MatchId, have, waiting, Connected ? State?.Version ?? -1 : -1, either.Token);
                if (s.Phase == MatchPhase.Playing && Setup is null)
                {
                    var setup = await client.Setup(Ticket.MatchId, _closed.Token);
                    (Dice, _caughtUpAt, Setup) = (new SharedDice(setup.Seed), s.Moves.Length, setup);
                }
                lock (_lock) for (var i = have; i < have + s.Moves.Length; i++) if (i == _moves.Count) _moves.Add(s.Moves[i - have]);
                (State, _stateAt, Connected, pause) = (s, DateTime.UtcNow, true, 1);
                News();
                if (s.Phase == MatchPhase.Over) return;
            }
            catch (OperationCanceledException) when (either.IsCancellationRequested) { }
            catch (OnlineException ex) when (ex.Status is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
            {
                State = new(-1, MatchPhase.Over, [], State?.Opponent, null, null, null, MatchEnd.Cancelled, null);
                News();
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or OnlineException or IOException)
            {
                Connected = false;
                Changed?.Invoke();
                try { await Task.Delay(TimeSpan.FromSeconds(pause), _closed.Token); } catch (OperationCanceledException) { return; }
                pause = Math.Min(10, pause * 2);
            }
        }
    }

    /// <summary>Wakes up whoever waits for something to happen.</summary>
    private void News()
    {
        TaskCompletionSource old;
        lock (_lock) (old, _news) = (_news, new(TaskCreationOptions.RunContinuationsAsynchronously));
        old.TrySetResult();
        Changed?.Invoke();
    }

    /// <summary>Waits until the match starts. False when it was withdrawn or timed out instead.</summary>
    public async Task<bool> Started(CancellationToken cancel = default)
    {
        while (true)
        {
            Task news;
            lock (_lock) news = _news.Task;
            if (State?.Phase is { } phase and not MatchPhase.Waiting) return phase == MatchPhase.Playing;
            await news.WaitAsync(cancel);
        }
    }

    // ======================================================================== The game

    /// <summary>Sets up the game with the files both players sent.</summary>
    /// <param name="me">Answers for this player.</param>
    public Game NewGame(IPlayer me, Func<GameEvent, Task>? onEvent = null)
    {
        var s = Setup ?? throw new InvalidOperationException("The match has not started.");
        IPlayer Player(int side) => new OnlinePlayer(this, side, side == Side ? me : null);
        try
        {
            return new(Battlefield.Read(Parse(s.FieldXml)), ArmyFile.Read(Parse(s.Armies[0].Xml)), ArmyFile.Read(Parse(s.Armies[1].Xml)),
                Player(0), Player(1), RuleSettings.Read(Parse(s.RulesXml)), Dice!, onEvent);
        }
        catch (Exception ex) when (ex is XmlException or XmlMistakeException) { throw new InvalidDataException("The files of this match have a mistake: " + ex.Message, ex); }
    }

    /// <summary>Reads XML that came from somebody else: no document types, so no entities that grow or point elsewhere.</summary>
    private static XElement Parse(string xml)
    {
        using var r = XmlReader.Create(new StringReader(xml), new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Protocol.MaxFile });
        return XElement.Load(r, LoadOptions.SetLineInfo);
    }

    /// <summary>The next decision of the game: from the list, from this player, or from the other one.</summary>
    internal async Task<Decision> Next(Game game, int side, Func<Task<Decision>>? ask)
    {
        _closed.Token.ThrowIfCancellationRequested();
        var check = Fingerprint(game);
        int index;
        lock (_lock) index = _next;
        if (Move(index) is not { } move)
        {
            if (ask is not null) move = await Send(index, await ask() with { Check = check });
            else
            {
                CancellationTokenSource poll;
                lock (_lock) (_waitingFor, poll) = (index, _repoll);
                _ = poll.CancelAsync(); // ask again, now saying what this game waits for
                while (true)
                {
                    Task news;
                    lock (_lock) news = _news.Task;
                    if (Move(index) is { } arrived) { move = arrived; break; }
                    if (State?.Phase == MatchPhase.Over) throw new OperationCanceledException();
                    await news.WaitAsync(_closed.Token);
                }
            }
        }
        lock (_lock) _next = index + 1;
        if (move.Side != side || move.Decision.Check != check)
            throw new OutOfStepException("The two games no longer match. Both players need the same version of the game.");
        Dice!.Reseed(move.Seed);
        return move.Decision;
    }

    /// <summary>A decision of the game, if it has arrived.</summary>
    private Move? Move(int index) { lock (_lock) return index < _moves.Count ? _moves[index] : null; }

    /// <summary>Sends a decision, for as long as it takes. Sending it twice does no harm.</summary>
    private async Task<Move> Send(int index, Decision d)
    {
        for (var pause = 1; ; pause = Math.Min(10, pause * 2))
        {
            _closed.Token.ThrowIfCancellationRequested();
            try
            {
                var move = await client.Decide(Ticket.MatchId, new(index, d), _closed.Token);
                lock (_lock) if (_moves.Count == index) _moves.Add(move);
                return move;
            }
            catch (OnlineException ex) when (ex.Status == HttpStatusCode.Conflict) { throw new OutOfStepException(ex.Message); }
            catch (OnlineException ex) when (ex.Status is HttpStatusCode.Gone or HttpStatusCode.NotFound) { throw new OperationCanceledException(ex.Message); }
            catch (OnlineException ex) when (ex.Status is HttpStatusCode.BadRequest) { throw new OutOfStepException(ex.Message); }
            catch (Exception ex) when (ex is HttpRequestException or OnlineException or IOException || ex is OperationCanceledException && !_closed.IsCancellationRequested)
            {
                Connected = false;
                Changed?.Invoke();
                await Task.Delay(TimeSpan.FromSeconds(pause), _closed.Token);
            }
        }
    }

    /// <summary>Everything that matters about the game, in a few characters.</summary>
    internal static string Fingerprint(Game g)
    {
        var b = new StringBuilder().Append(g.Turn).Append(';').Append(g.Score(0)).Append(';').Append(g.Score(1));
        foreach (var u in g.Units)
            b.Append('|').Append((int)u.Place).Append(',').Append(u.Order is { } o ? (int)o : -1).Append(',').Append(u.Strength).Append(',').Append(u.Pins).Append(',')
                .Append(u.Destroyed ? 1 : u.Exited ? 2 : 0).Append(',').Append((long)Math.Round(u.Position.X * 100)).Append(',').Append((long)Math.Round(u.Position.Y * 100));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())), 0, 8);
    }

    /// <summary>Tells the API how the game ended.</summary>
    public async Task Finish(int? winner)
    {
        for (var i = 0; i < 5; i++)
            try { await client.Finish(Ticket.MatchId, winner, _closed.Token); return; }
            catch (Exception ex) when (ex is HttpRequestException or OnlineException or IOException) { await Task.Delay(1000); }
            catch (OperationCanceledException) { return; }
    }

    /// <summary>Withdraws the offer, or resigns the game.</summary>
    public Task Leave() => client.Leave(Ticket.MatchId);
    /// <summary>Claims the win on time.</summary>
    public Task Claim() => client.Claim(Ticket.MatchId);

    /// <summary>Stops following the match; it stays open on the API and can be resumed.</summary>
    public void Dispose() => _closed.Cancel();
}

/// <summary>One side of an online game: turns the engine's questions into decisions that can be sent, and back.</summary>
/// <param name="me">Who answers here; null for the other player's side.</param>
internal sealed class OnlinePlayer(OnlineSession session, int side, IPlayer? me) : IPlayer
{
    /// <summary>Gets the next decision, which must be of the kind the engine asks for.</summary>
    private Task<Decision> Next(Game g, string kind, Func<IPlayer, Task<Decision>> ask) => Checked(session.Next(g, side, me is null ? null : () => ask(me)), kind);

    /// <summary>Refuses a decision of another kind than expected.</summary>
    private static async Task<Decision> Checked(Task<Decision> next, string kind)
    {
        var d = await next;
        return d.Kind == kind ? d : throw Impossible();
    }

    /// <summary>What is thrown when the other game sends something the rules do not allow.</summary>
    private static OutOfStepException Impossible() => new("The other game sent a decision that is not possible.");
    /// <summary>The unit with a number in the game's list.</summary>
    private static Unit UnitAt(Game g, int i) => i >= 0 && i < g.Units.Count ? g.Units[i] : throw Impossible();
    /// <summary>The piece of terrain with a number in the game's list.</summary>
    private static Terrain? TerrainAt(Game g, int? i) => i is not { } n ? null : n >= 0 && n < g.Field.Terrain.Count ? g.Field.Terrain[n] : throw Impossible();
    /// <summary>The number of a piece of terrain.</summary>
    private static int? Index(Game g, Terrain? t) => t is null ? null : g.Field.Terrain.IndexOf(t);
    /// <summary>The number of a unit, as the decision carries it.</summary>
    private static int[] Index(Game g, Unit u) => [g.Units.IndexOf(u)];

    /// <summary>Sends the units held back as their numbers, in order.</summary>
    public async Task<IReadOnlyCollection<Unit>> ChooseReserves(Game g, int side, int min, int max)
    {
        var d = await Next(g, "Reserves", async p => new("Reserves", "", (await p.ChooseReserves(g, side, min, max)).Select(u => g.Units.IndexOf(u)).Order().ToArray()));
        return (d.Units ?? []).Select(i => UnitAt(g, i)).ToList();
    }

    /// <summary>Sends where a unit is set up.</summary>
    public async Task<Placement> Deploy(Game g, Unit unit)
    {
        var d = await Next(g, "Deploy", async p =>
        {
            var x = await p.Deploy(g, unit);
            return new("Deploy", "", X: x.Position.X, Y: x.Position.Y, Facing: x.Facing, Terrain: Index(g, x.Building));
        });
        return new(new(d.X ?? throw Impossible(), d.Y ?? throw Impossible()), d.Facing ?? 0, TerrainAt(g, d.Terrain));
    }

    /// <summary>Sends a unit and its order, or nothing when an officer passes on no more.</summary>
    public async Task<(Unit Unit, Order Order)?> ChooseOrder(Game g, int side, IReadOnlyList<Unit> units, bool optional)
    {
        var d = await Next(g, "Order", async p => await p.ChooseOrder(g, side, units, optional) is { } c ? new("Order", "", Index(g, c.Unit), Order: c.Order.ToString()) : new("Order", ""));
        if (d.Units is not [var i]) return optional ? null : throw Impossible();
        var unit = UnitAt(g, i);
        return units.Contains(unit) && Enum.TryParse<Order>(d.Order, out var order) && g.LegalOrders(unit).Contains(order) ? (unit, order) : throw Impossible();
    }

    /// <summary>Sends where a unit goes, and what it enters, boards or assaults.</summary>
    public async Task<MoveChoice?> ChooseMove(Game g, Unit unit, MoveOptions options)
    {
        var d = await Next(g, "Move", async p => await p.ChooseMove(g, unit, options) is not { } m ? new("Move", "")
            : new("Move", "", (m.Assault ?? m.Embark) is { } at ? Index(g, at) : null, m.To.X, m.To.Y, m.Facing, Index(g, m.Enter), m.Assault is not null ? "Assault" : m.Exit ? "Exit" : null));
        if (d.X is not { } x || d.Y is not { } y) return null;
        var other = d.Units is [var i] ? UnitAt(g, i) : null;
        var to = new Vec2(x, y);
        if (d.Order == "Exit") return new(to, Exit: true);
        // The engine checks where a unit can go, enter, board or assault
        return d.Order == "Assault" ? new(to, d.Facing, Assault: other ?? throw Impossible()) : new(to, d.Facing, Enter: TerrainAt(g, d.Terrain), Embark: other);
    }

    /// <summary>Sends the target, or nothing to hold fire.</summary>
    public async Task<Unit?> ChooseTarget(Game g, Unit unit, IReadOnlyList<TargetOption> targets)
    {
        var d = await Next(g, "Target", async p => new("Target", "", await p.ChooseTarget(g, unit, targets) is { } t ? Index(g, t) : null));
        if (d.Units is not [var i]) return null;
        var target = UnitAt(g, i);
        return targets.Any(t => t.Target == target) ? target : throw Impossible();
    }

    /// <summary>Sends the answer to a question that is yes or no.</summary>
    private async Task<bool> Yes(Game g, string kind, Func<IPlayer, Task<bool>> ask) =>
        (await Next(g, kind, async p => new(kind, "", Yes: await ask(p)))).Yes ?? throw Impossible();

    /// <summary>Sends whether the unit reacts to fire.</summary>
    public Task<bool> ReactToFire(Game g, Unit unit, Unit shooter) => Yes(g, "React", p => p.ReactToFire(g, unit, shooter));
    /// <summary>Sends whether the unit fires from ambush or at a charge.</summary>
    public Task<bool> OpportunityFire(Game g, Unit unit, Unit enemy) => Yes(g, "Opportunity", p => p.OpportunityFire(g, unit, enemy));
    /// <summary>Sends the number of the answer that was chosen.</summary>
    public async Task<int> Choose(Game g, Unit unit, Question question, IReadOnlyList<string> options)
    {
        var d = await Next(g, "Choose", async p => new("Choose", "", [await p.Choose(g, unit, question, options)]));
        return d.Units is [var n] && n >= 0 && n < options.Count ? n : throw Impossible();
    }

    /// <summary>Sends where a barrage or smoke is called.</summary>
    public async Task<Vec2> ChoosePoint(Game g, Unit unit, bool smoke)
    {
        var d = await Next(g, "Point", async p => await p.ChoosePoint(g, unit, smoke) is var at ? new("Point", "", X: at.X, Y: at.Y) : throw Impossible());
        return new(d.X ?? throw Impossible(), d.Y ?? throw Impossible());
    }

    /// <summary>Sends whether the unit keeps its order.</summary>
    public Task<bool> KeepOrder(Game g, Unit unit) => Yes(g, "Keep", p => p.KeepOrder(g, unit));
}
