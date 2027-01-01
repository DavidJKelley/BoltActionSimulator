using BoltAction.Core;
using BoltAction.Mobile;

namespace BoltAction.App;

/// <summary>
/// The table for fingers. A tap finds the unit near it, as a finger is less exact than a mouse. What cannot be taken back is first
/// shown on the table and done when the player says so: a spot can be turned from by dragging, or be changed by tapping elsewhere.
/// </summary>
public sealed class PhoneTable : TableView
{
    private const double Reach = 26; // points around a finger
    private (Vec2 From, Vec2? To)? _open;
    private Unit? _aimed;
    private bool _drop;
    private bool? _awake;

    /// <summary>A game was put on the table.</summary>
    public event Action? Started;
    /// <summary>What waits for the player's yes changed, or the picture did.</summary>
    public event Action? Shown;
    /// <summary>A tap that is meant for the game, not one that only moved the view.</summary>
    public new event Action<Vec2, double?>? Clicked;

    /// <summary>An empty table.</summary>
    public PhoneTable() => base.Clicked += (p, facing) => { if (!_drop) Clicked?.Invoke(p, facing); };

    /// <summary>The battlefield that is shown.</summary>
    public new Battlefield? Field { get => base.Field; set { base.Field = value; Started?.Invoke(); } }
    /// <summary>The question that is open.</summary>
    public new Prompt? Prompt
    {
        get => base.Prompt;
        set { if (base.Prompt != value) { base.Prompt = value; _asked++; Drop(); } }
    }

    /// <summary>What a yes would do now, whether it can be done; null when nothing waits.</summary>
    public (string Text, bool Ok)? Waiting
    {
        get
        {
            if (_aimed is { } enemy) return ($"Fire at {enemy.Name}", true);
            if (_open is not { } o || PreviewAt?.Invoke(o.From, Facing(o)) is not { } p) return null;
            return (Prompt?.Kind, p.Valid) switch
            {
                (PromptKind.Deploy, true) => (p.Label.Length > 0 ? p.Label : "Place it here", true),
                (PromptKind.Deploy, false) => ("It cannot be placed there", false),
                (PromptKind.Point, false) => ("That spot is out of sight", false),
                (_, true) => (p.Label.EndsWith('"') ? "Move " + p.Label : p.Label.Length > 0 ? p.Label : "Do it", true),
                _ => ("It cannot get there", false)
            };
        }
    }

    private static double? Facing((Vec2 From, Vec2? To) o) => o.To is { } to && o.From.DistanceTo(to) > 1 ? (to - o.From).Angle : null;

    /// <summary>The player says yes to what is shown.</summary>
    public void Do()
    {
        if (_aimed is { } enemy)
        {
            _aimed = null;
            Press(enemy.Position);
            Release(enemy.Position);
        }
        else if (_open is { } o)
        {
            _open = null;
            Release(o.To ?? o.From);
        }
        Shown?.Invoke();
    }

    /// <summary>Forgets the spot that was tapped.</summary>
    public void Drop()
    {
        if (_open is { } o)
        {
            (_open, _drop) = (null, true);
            Release(o.From);
            _drop = false;
        }
        _aimed = null;
        OnMouseLeave(new(default));
        Shown?.Invoke();
    }

    private bool Placing => Prompt?.Kind is PromptKind.Deploy or PromptKind.Move or PromptKind.Point;

    private int _asked;

    /// <summary>The page has to know where a spot can be turned from, and what to look at from nearby.</summary>
    internal override string Extra
    {
        get
        {
            string Spot(Vec2 v) => $"{Num.Text(At(v).X)},{Num.Text(At(v).Y)}";
            var parts = new List<string>();
            if (_open is { } o && Prompt?.Kind != PromptKind.Point) parts.Add($"\"a\":[{Spot(o.From)}]");
            if (Prompt?.Move is { } m) parts.Add($"\"f\":[{_asked},{Spot(m.Unit.Position)}]");
            return "{" + string.Join(",", parts) + "}";
        }
    }

    internal override void OnTouch(string what, Point at, int times)
    {
        if (Field is not { } f) return;
        var p = Inches(at);
        switch (what)
        {
            case "aim" when _open is { } o:
                _open = (o.From, p);
                Moved(p);
                break;
            case "tap" when p.X < -1 || p.Y < -1 || p.X > f.Width + 1 || p.Y > f.Height + 1: Drop(); break;
            case "tap" when Placing: Place(new(Math.Clamp(p.X, 0, f.Width), Math.Clamp(p.Y, 0, f.Height)), at); break;
            case "tap": Point(p); break;
        }
        Shown?.Invoke();
    }

    private void Place(Vec2 p, Point at)
    {
        // The same spot again is a yes
        if (_open is { } before && (At(before.From) - at).Length < Reach * 0.7 && Waiting is { Ok: true }) { Do(); return; }
        // Units that can be assaulted or boarded are easier to hit
        if (Prompt?.Move is { } m && Nearest(m.Assaults.Select(a => a.Target).Concat(m.Transports), p, Reach * 0.6) is { } unit) p = unit.Position;
        Drop();
        _open = (p, null);
        Press(p);
        Moved(p);
    }

    /// <summary>Aims at the target nearest to a tap, or fires at it on the second tap; otherwise selects the unit nearest to it.</summary>
    private void Point(Vec2 p)
    {
        if (Prompt?.Kind == PromptKind.Target)
        {
            var target = Nearest(Prompt.Targets.Select(t => t.Target), p, Reach);
            if (target is not null && target == _aimed) { Do(); return; }
            Drop();
            if ((_aimed = target) is not null) Moved(target!.Position);
            return;
        }
        var unit = (Prompt?.Kind == PromptKind.Order ? Nearest(Prompt.Units.Where(u => u.OnTable), p, Reach * 0.7) : null) ?? (Game is null ? null : Nearest(Game.Units.Where(u => u.OnTable), p, Reach));
        if (unit is null) return;
        Press(unit.Position);
        Release(unit.Position);
    }

    /// <summary>With the whole table on a phone there is room for the symbols only. The names come when the player looks nearer.</summary>
    protected override bool Crowded => base.Crowded || _scale < 9;

    private Unit? Nearest(IEnumerable<Unit> units, Vec2 p, double points) =>
        units.Where(u => u.DistanceTo(p) * _scale <= points).OrderBy(u => u.DistanceTo(p)).ThenBy(u => u.Position.DistanceTo(p)).FirstOrDefault();

    protected override void OnRender(System.Windows.Media.DrawingContext dc)
    {
        base.OnRender(dc);
        var play = Game is { Over: false };
        Shown?.Invoke();
        if (_awake != play) Bridge.Phone.KeepAwake((_awake = play).Value);
    }
}
