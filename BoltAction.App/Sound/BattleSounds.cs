using BoltAction.Core;

namespace BoltAction.App.Sound;

/// <summary>Which sounds belong to what happens in a game.</summary>
public static class BattleSounds
{
    /// <summary>The event that tells of shots, and not of what they did.</summary>
    public static bool Firing(GameEvent e) => e.Kind == EventKind.Fire && e.Actor is not null && e.Target is not null &&
        (e.Text.Contains(" fires at ") || e.Text.Contains("springs its ambush") || e.Text.Contains("fires from ambush"));

    /// <summary>Whether an event is an attack from the air.</summary>
    public static bool Strike(GameEvent e) => e.Kind == EventKind.Fire && (e.Text.StartsWith("Aircraft attack") || e.Text.StartsWith("The aircraft"));
    /// <summary>Whether an event is a barrage.</summary>
    public static bool Barrage(GameEvent e) => e.Kind == EventKind.Fire && (e.Text.StartsWith("The barrage") || e.Text.Contains("bombardment falls"));

    /// <summary>The sound of a weapon.</summary>
    public static Effect Of(Weapon w) => w.Flamethrower ? Effect.Flame : w.MultipleLauncher ? Effect.Rocket : w.Mortar ? Effect.Mortar : w.MachineGun ? Effect.MachineGun
        : w.Pen > 0 && w.Heavy || w.AntiTankGun || w.Howitzer ? w.ShapedCharge && !w.AntiTankGun && !w.Howitzer ? Effect.Rocket : Effect.Cannon : Effect.Rifle;

    /// <summary>The guns and small arms a unit has, the loudest first.</summary>
    private static IEnumerable<Effect> Of(Unit u) => u.Guns.Select(g => Of(g.Weapon)).Concat(u.IsVehicle || u.Type == UnitType.Artillery ? [] : u.Figures.Where(m => m.Weapon is not null).Select(m => Of(m.Weapon!)))
        .Distinct().OrderBy(e => e is Effect.Rifle ? 2 : e is Effect.MachineGun ? 1 : 0);

    /// <summary>Lets an event of the game on the table be heard.</summary>
    /// <param name="side">The side of the person who listens; null for a game that is only watched.</param>
    public static void Hear(Game game, GameEvent e, int? side)
    {
        if (!AppSettings.Current.Sound) return;
        var width = game.Field.Width;
        double Where(Unit? u) => u is null || !u.OnTable ? 0 : u.Position.X / width * 2 - 1;
        var at = Where(e.Actor);
        if (side == 1) at = -at;
        // Setting up is quiet
        if (game.Turn == 0) { if (e.Kind == EventKind.Move) Speaker.Play(e.Actor?.IsVehicle == true ? Effect.Engine : Effect.March, 0.18, at); return; }
        switch (e.Kind)
        {
            case EventKind.Turn: Speaker.Play(Effect.Whistle, 0.5); Speaker.Play(Effect.Dice, 0.4, 0, 0.55); break;
            case EventKind.Order: Speaker.Play(Effect.Order, 0.28, at); break;
            case EventKind.Move when e.Actor is { } u: Speaker.Play(u.IsVehicle ? Effect.Engine : Effect.March, u.IsVehicle ? 0.55 : 0.4, at); break;
            case EventKind.Fire when Firing(e):
                var n = 0;
                foreach (var shot in Of(e.Actor!).Take(3)) Speaker.Play(shot, shot is Effect.Cannon ? 0.8 : 0.6, at, 0.09 * n++);
                if (n > 0 && Of(e.Actor!).First() is Effect.Cannon or Effect.Mortar or Effect.Rocket) Speaker.Play(Effect.Explosion, 0.5, Where(e.Target) * (side == 1 ? -1 : 1), 0.45);
                break;
            case EventKind.Fire when Strike(e): Speaker.Play(Effect.Plane, 0.8); if (!e.Text.Contains("flies by")) Speaker.Play(Effect.Explosion, 0.8, 0, 1.1); break;
            case EventKind.Fire when Barrage(e): for (var i = 0; i < 4; i++) Speaker.Play(Effect.Explosion, 0.7 - i * 0.08, i % 2 == 0 ? -0.4 : 0.4, 0.05 + i * 0.27); break;
            case EventKind.Fire when !e.Text.Contains("no hits"): Speaker.Play(Effect.Hit, 0.45, at); break;
            case EventKind.Assault: Speaker.Play(Effect.Clash, 0.6, at); break;
            case EventKind.Damage when e.Actor is { Destroyed: true, IsVehicle: true }: Speaker.Play(Effect.Explosion, 1, at); break;
            case EventKind.Damage: Speaker.Play(Effect.Hit, 0.55, at); break;
            case EventKind.Score when game.Over: Speaker.Play(side is null || game.Winner == side ? Effect.Victory : game.Winner is null ? Effect.Whistle : Effect.Defeat, 0.55); break;
        }
    }
}
