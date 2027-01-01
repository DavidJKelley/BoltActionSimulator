using System.Text.RegularExpressions;

namespace BoltAction.Mobile;

/// <summary>The texts of the Windows game speak of a mouse, keys and what is left or right on a wide screen. This puts them right for a phone.</summary>
internal static partial class TouchWords
{
    private static readonly (string From, string To)[] Whole =
    [
        ("Double-click units in your list to hold them back.", "Tap units in your army to hold them back."),
        ("Press and drag to choose which way it faces.", "Then drag from that spot to choose which way it faces."),
        ("Click where it goes; press and drag to set its facing.", "Tap where it goes, then drag from that spot to set its facing."),
        ("Click a target on the table or below.", "Tap a target on the table, or choose one here."),
        ("Point at a unit, or select one, to see its weapons and state.", "Tap a unit to see its weapons and state."),
        ("Double-click, press Enter or click the first corner again to finish.", "Tap the first corner again to finish."),
        (" The arrow keys move it one step on the grid, Delete removes it.", ""), (" The arrow keys move it, Delete removes it.", ""), (" Esc stops.", ""),
        ("Choose something to draw on the left, or click a piece on the table to move or change it.", "Choose something to draw below, or tap a piece on the table to move or change it."),
        ("Drag from one corner to the opposite one, or click for a piece of a usual size.", "Drag from one corner to the opposite one, or tap for a piece of a usual size."),
        ("See the checks on the right.", "See CHECKS."), ("Add units from the list above:", "Add units under ADD:"),
        (", from Data\\Maps", ""), (", which you can save as a video", ""), ("In the game, in the 3D film, and in films you save.", "In the game and in the 3D film."),
        ("Keep this window open.", "Keep this screen open."), ("You can close this window and come back to it.", "You can leave this screen and come back to it."),
        ("Point at a unit, or select it, to see its name.", "Tap a unit to see its name."), (" in your browser", ""),
        ("Select the code and press Ctrl+C.", ""), ("F1", "")
    ];

    [GeneratedRegex(@"\b([Cc])lick(ing|ed|s)?\b")] private static partial Regex Click();

    /// <summary>A text with the words for a mouse changed to those for a finger.</summary>
    public static string Of(string text)
    {
        if (text.Length < 2) return text;
        foreach (var (from, to) in Whole) if (text.Contains(from, StringComparison.Ordinal)) text = text.Replace(from, to);
        if (text.StartsWith("Files are kept in ")) return "Your files are under FILES in the menu.";
        return text.Contains("lick") ? Click().Replace(text, m => (m.Groups[1].Value == "C" ? "T" : "t") + "ap" + m.Groups[2].Value switch { "ing" => "ping", "ed" => "ped", var s => s }) : text;
    }
}
