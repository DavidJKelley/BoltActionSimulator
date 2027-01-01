using System.Windows.Controls;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>The list of game types in the windows that start games.</summary>
public static class GameTypeChoice
{
    private const string Dice = "dice";

    /// <param name="own">The first line, which leaves the game type to the battlefield.</param>
    public static List<Option> All(string own, bool dice)
    {
        var list = new List<Option> { new(null, own) };
        if (dice) list.Add(new(Dice, "Roll a die, as in the rulebook"));
        list.AddRange(GameTypes.All.Select(v => new Option(v.ToString(), GameTypes.Name(v))));
        return list;
    }

    /// <summary>The dice shall choose the game type.</summary>
    public static bool IsDice(ComboBox box) => (box.SelectedItem as Option)?.Value == Dice;

    /// <summary>The chosen type; null for the battlefield's own, and for the die that is not rolled yet.</summary>
    public static VictoryCondition? Of(ComboBox box) => Enum.TryParse<VictoryCondition>((box.SelectedItem as Option)?.Value, out var v) ? v : null;

    /// <summary>The type to play now: rolls the die when that was chosen.</summary>
    public static VictoryCondition? Settle(ComboBox box) => IsDice(box) ? GameTypes.Roll(Random.Shared) : Of(box);
}
