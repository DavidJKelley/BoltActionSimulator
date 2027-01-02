using BoltAction.Core;

namespace BoltAction.App;

/// <summary>The kinds of questions. They match the methods of IPlayer.</summary>
public enum PromptKind { Reserves, Deploy, Order, Move, Target, Confirm, Choose, Point }

/// <summary>A question the game has for the person at the screen. The window shows it and completes the answer.</summary>
public sealed class Prompt(PromptKind kind, string text, Func<Task<object?>> byComputer)
{
    /// <summary>What kind of question it is.</summary>
    public PromptKind Kind { get; } = kind;
    /// <summary>The question in words.</summary>
    public string Text { get; } = text;
    /// <summary>The unit it is about.</summary>
    public Unit? Unit { get; init; }
    /// <summary>The enemy it is about.</summary>
    public Unit? Enemy { get; init; }
    /// <summary>Units that can be given an order, or held in reserve.</summary>
    public IReadOnlyList<Unit> Units { get; init; } = [];
    /// <summary>Units chosen to stay in reserve.</summary>
    public HashSet<Unit> Reserves { get; } = [];
    /// <summary>The fewest units to choose.</summary>
    public int Min { get; init; }
    /// <summary>The most units to choose.</summary>
    public int Max { get; init; }
    /// <summary>The player may pass.</summary>
    public bool Optional { get; init; }
    /// <summary>Where the unit can go.</summary>
    public MoveOptions? Move { get; init; }
    /// <summary>What the unit can fire at.</summary>
    public IReadOnlyList<TargetOption> Targets { get; init; } = [];
    /// <summary>The answers to a question with a list of them.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];
    /// <summary>The point is for smoke, not for a barrage.</summary>
    public bool Smoke { get; init; }
    /// <summary>The words on the button that agrees.</summary>
    public string Yes { get; init; } = "Yes";
    /// <summary>The words on the button that declines.</summary>
    public string No { get; init; } = "No";

    private readonly TaskCompletionSource<object?> _answer = new();
    /// <summary>Done when there is an answer.</summary>
    public Task<object?> Answered => _answer.Task;
    /// <summary>Gives the answer, and the game goes on.</summary>
    public void Answer(object? value) => _answer.TrySetResult(value);
    /// <summary>The game was ended, so there will be no answer.</summary>
    public void Cancel() => _answer.TrySetCanceled();
    /// <summary>Lets the computer answer for the player.</summary>
    public async Task LetComputerAnswer() => Answer(await byComputer());
}

/// <summary>Passes the game's questions to the window, or to the computer when auto-play is on.</summary>
public sealed class HumanPlayer(int seed, Action<Prompt?> show) : IPlayer
{
    private readonly ComputerPlayer _deputy = new(seed);
    private Prompt? _open;

    /// <summary>The computer plays this side too.</summary>
    public bool Auto { get; private set; }
    /// <summary>The computer played this side in at least a part of the game.</summary>
    public bool WasAuto { get; private set; }

    /// <summary>Lets the computer take over, with the question that is open, or gives the side back.</summary>
    public async Task SetAuto(bool on)
    {
        Auto = on;
        WasAuto |= on;
        if (on && _open is { } p) await p.LetComputerAnswer();
    }

    /// <summary>Ends the question that is open.</summary>
    public void Cancel() => _open?.Cancel();

    /// <summary>Shows a question and waits for the answer.</summary>
    private async Task<T> Ask<T>(Prompt p)
    {
        if (Auto)
        {
            await p.LetComputerAnswer();
            return (T)(await p.Answered)!;
        }
        _open = p;
        show(p);
        var answer = (T)(await p.Answered)!;
        _open = null;
        show(null);
        return answer;
    }

    private static Func<Task<object?>> By<T>(Func<Task<T>> f) => async () => await f();

    /// <summary>Asks for units to hold back.</summary>
    public Task<IReadOnlyCollection<Unit>> ChooseReserves(Game g, int side, int min, int max) => max == 0
        ? _deputy.ChooseReserves(g, side, min, max)
        : Ask<IReadOnlyCollection<Unit>>(new(PromptKind.Reserves,
            min > 0 ? $"Choose {min} to {max} units to hold in reserve" : $"Choose up to {max} units to hold in reserve, or none",
            By(() => _deputy.ChooseReserves(g, side, min, max)))
        { Min = min, Max = max, Units = g.UnitsOf(side).Where(u => u.Transport is null && u.SpotterFor is null).ToList() });

    /// <summary>Asks where a unit is set up.</summary>
    public Task<Placement> Deploy(Game g, Unit u) =>
        Ask<Placement>(new(PromptKind.Deploy, $"Deploy {u.Name}", By(() => _deputy.Deploy(g, u))) { Unit = u });

    /// <summary>Asks for the next unit and its order.</summary>
    public Task<(Unit Unit, Order Order)?> ChooseOrder(Game g, int side, IReadOnlyList<Unit> units, bool optional) =>
        Ask<(Unit, Order)?>(new(PromptKind.Order,
            optional ? "\"You men, snap to action!\" Give a nearby unit an order" : "Your order die: choose a unit and an order",
            By(() => _deputy.ChooseOrder(g, side, units, optional))) { Units = units, Optional = optional });

    /// <summary>Asks where a unit goes.</summary>
    public Task<MoveChoice?> ChooseMove(Game g, Unit u, MoveOptions options) =>
        Ask<MoveChoice?>(new(PromptKind.Move, $"Move {u.Name} ({options.Order}, up to {options.Range:0.#}\")",
            By(() => _deputy.ChooseMove(g, u, options))) { Unit = u, Move = options });

    /// <summary>Asks for a target.</summary>
    public Task<Unit?> ChooseTarget(Game g, Unit u, IReadOnlyList<TargetOption> targets) =>
        Ask<Unit?>(new(PromptKind.Target, $"Choose a target for {u.Name}", By(() => _deputy.ChooseTarget(g, u, targets))) { Unit = u, Targets = targets });

    /// <summary>Asks whether a unit goes Down under fire.</summary>
    public Task<bool> ReactToFire(Game g, Unit u, Unit shooter) => Confirm(
        $"{shooter.Name} fires at {u.Name} ({Describe(u, g.ForecastShot(shooter, u, false))} expected). " +
        (u.IsVehicle ? "Make an escape move? It uses this turn's order." : "Go Down? It uses this turn's order."),
        u, shooter, u.IsVehicle ? "Escape" : "Go Down", "Stand", () => _deputy.ReactToFire(g, u, shooter));

    /// <summary>Asks whether a unit on Ambush fires.</summary>
    public Task<bool> OpportunityFire(Game g, Unit u, Unit enemy) => Confirm(
        $"{enemy.Name} {(u.Order == Order.Ambush ? "moves through the ambush of" : "assaults")} {u.Name}. " +
        $"Fire ({Describe(enemy, g.ForecastShot(u, enemy, false))} expected)?",
        u, enemy, "Fire", "Hold fire", () => _deputy.OpportunityFire(g, u, enemy));

    /// <summary>Asks whether a unit keeps its order for the next turn.</summary>
    public Task<bool> KeepOrder(Game g, Unit u) => u.Order == Order.Ambush
        ? Confirm($"{u.Name} is still on Ambush. Keep it for next turn, or try to fire now ({g.Settings.AmbushEndOfTurnRoll}+)?",
            u, null, "Keep Ambush", "End it", () => _deputy.KeepOrder(g, u))
        : Confirm($"{u.Name} is Down with {u.Pins} pin(s). Stay Down through next turn and lose them all?",
            u, null, "Stay Down", "Get up", () => _deputy.KeepOrder(g, u));

    /// <summary>Asks one of the questions with a list of answers.</summary>
    public Task<int> Choose(Game g, Unit u, Question q, IReadOnlyList<string> options) => Ask<int>(new(PromptKind.Choose, q switch
    {
        Question.Outflank => $"How does {u.Name} arrive?",
        Question.Observer => $"What does {u.Name} do?",
        Question.Dismount => $"{u.Name} can dismount and fight on foot. Do they?",
        Question.Pintle => $"Open the hatch of {u.Name} to fire the machine gun on its mount? The crew can then be pinned by small arms.",
        Question.Intelligence => $"{u.Name} can use what they have learned about the enemy, once in the game. Now?",
        _ => u.Name
    }, By(() => _deputy.Choose(g, u, q, options))) { Unit = u, Options = options });

    /// <summary>Asks for the spot for a barrage or smoke.</summary>
    public Task<Vec2> ChoosePoint(Game g, Unit u, bool smoke) =>
        Ask<Vec2>(new(PromptKind.Point, $"{u.Name}: where should the {(smoke ? "smoke" : "barrage")} land?", By(() => _deputy.ChoosePoint(g, u, smoke))) { Unit = u, Smoke = smoke });

    private Task<bool> Confirm(string text, Unit u, Unit? enemy, string yes, string no, Func<Task<bool>> auto) =>
        Ask<bool>(new(PromptKind.Confirm, text, By(auto)) { Unit = u, Enemy = enemy, Yes = yes, No = no });

    /// <summary>A forecast in a few words.</summary>
    public static string Describe(Unit target, Forecast f) =>
        target.IsVehicle ? $"{f.DestroyChance:P0} to destroy" : $"{f.Casualties:0.0} casualties";
}
