using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>A choice in a drop-down list. A null value removes the attribute, so that its default counts.</summary>
public sealed record Option(string? Value, string Text)
{
    public override string ToString() => Text;

    /// <summary>The names of an enum as choices.</summary>
    public static IEnumerable<Option> Of<T>() where T : struct, Enum =>
        Enum.GetNames<T>().Select(n => new Option(n, FileRow.Spaced(n)));
}

/// <summary>Builds the input fields of the editors. Every field writes straight to one attribute in the XML.</summary>
public static class Form
{
    /// <summary>A field for an attribute.</summary>
    public static TextBox Text(EditDocument doc, XElement e, string attribute, string? placeholder = null, string? tip = null) =>
        Text((string?)e.Attribute(attribute) ?? "", v => doc.Set(e, attribute, v), doc, placeholder, tip);

    /// <summary>A field that calls a function with every change.</summary>
    public static TextBox Text(string value, Action<string> set, EditDocument doc, string? placeholder = null, string? tip = null)
    {
        // Undo belongs to the document, not to the field
        var box = new TextBox { Text = value, Tag = placeholder, ToolTip = tip, IsUndoEnabled = false, MinHeight = 30 };
        box.TextChanged += (_, _) => set(box.Text);
        box.LostKeyboardFocus += (_, _) => doc.EndStep();
        return box;
    }

    /// <summary>A list to choose an attribute's value from. A value that is not in the list is shown as it is.</summary>
    public static ComboBox Choice(EditDocument doc, XElement e, string attribute, IEnumerable<Option> options, string? fallback = null,
        string? tip = null, Action<string?>? set = null)
    {
        var list = options.ToList();
        var value = (string?)e.Attribute(attribute) ?? fallback;
        var current = list.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
        if (current is null) list.Insert(0, current = new(value, value is null ? "Choose…" : value));
        return Choice(list, current, set ?? (v => doc.Set(e, attribute, v)), tip);
    }

    /// <summary>A list that calls a function with the value that was chosen.</summary>
    public static ComboBox Choice(IReadOnlyList<Option> options, Option current, Action<string?> set, string? tip = null)
    {
        var box = new ComboBox { ItemsSource = options, SelectedItem = current, ToolTip = tip };
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is Option o) set(o.Value); };
        // The wheel scrolls the form, not the value under the mouse
        box.PreviewMouseWheel += (_, w) =>
        {
            if (box.IsDropDownOpen) return;
            w.Handled = true;
            (box.Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(w.MouseDevice, w.Timestamp, w.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        };
        return box;
    }

    /// <summary>A box to tick.</summary>
    public static CheckBox Check(string text, bool on, Action<bool> set, string? tip = null)
    {
        var box = new CheckBox { Content = text, IsChecked = on, ToolTip = tip, Margin = new(0, 4, 0, 4) };
        box.Click += (_, _) => set(box.IsChecked == true);
        return box;
    }

    /// <summary>Tick boxes for a comma-separated list of rules; rules that are not among the choices stay in the list.</summary>
    public static Panel Rules(EditDocument doc, XElement e, IEnumerable<string> rules)
    {
        List<string> Current() => ((string?)e.Attribute("rules") ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var panel = new WrapPanel { ItemWidth = 186 };
        foreach (var rule in rules)
            panel.Children.Add(Check(RuleText.NameOf(rule), Current().Contains(rule, StringComparer.OrdinalIgnoreCase), on =>
            {
                var list = Current().Where(r => !r.Equals(rule, StringComparison.OrdinalIgnoreCase)).ToList();
                if (on) list.Add(rule);
                doc.Set(e, "rules", string.Join(", ", list));
            }, RuleList.Describe(rule)));
        return panel;
    }

    /// <summary>A button that runs a function.</summary>
    public static Button Button(string text, Action act, string? tip = null, string? style = null)
    {
        var b = new Button { Content = text, ToolTip = tip, Margin = new(0, 0, 8, 6), HorizontalAlignment = HorizontalAlignment.Left };
        if (style is not null) b.Style = (Style)Application.Current.FindResource(style);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>The small button at the end of a row that takes the row away.</summary>
    public static Button Remove(string tip, Action act)
    {
        var b = Button("\uE74D", act, tip);
        (b.FontFamily, b.Padding, b.Margin) = ((System.Windows.Media.FontFamily)Application.Current.FindResource("IconFont"), new(0), new(0));
        return b;
    }

    /// <summary>The small heading above a field.</summary>
    public static TextBlock Label(string text) => new() { Text = text.ToUpperInvariant(), Style = Style("Label") };
    /// <summary>A remark in small letters.</summary>
    public static TextBlock Hint(string text) => new() { Text = text, Style = Style("Hint") };
    /// <summary>The coloured heading of a section.</summary>
    public static ContentControl Header(string text, string brush) =>
        new() { Content = text, Style = Style("SectionHeader"), Background = UnitRow.Theme(brush), Margin = new(0, 18, 0, 4) };

    private static Style Style(string key) => (Style)Application.Current.FindResource(key);

    /// <summary>A field with its label above it.</summary>
    public static StackPanel Field(string label, FrameworkElement input)
    {
        var p = new StackPanel();
        p.Children.Add(Label(label));
        p.Children.Add(input);
        return p;
    }

    /// <summary>Cells side by side. A width below 10 is a share of the free space, anything else a width in pixels.</summary>
    public static Grid Row(params (FrameworkElement Cell, double Width)[] cells)
    {
        var g = new Grid { Margin = new(0, 0, 0, 4) };
        for (var i = 0; i < cells.Length; i++)
        {
            var (cell, width) = cells[i];
            g.ColumnDefinitions.Add(new() { Width = width < 10 ? new(width, GridUnitType.Star) : new(width) });
            Grid.SetColumn(cell, i);
            if (i < cells.Length - 1) cell.Margin = new(cell.Margin.Left, cell.Margin.Top, 6, cell.Margin.Bottom);
            g.Children.Add(cell);
        }
        return g;
    }

    /// <summary>A weapon's line in the chart: range, shots, penetration and HE.</summary>
    public static string Stats(Weapon w) => $"{w.Name}: {w.MaxRange:0}\", {w.Shots} shot{(w.Shots == 1 ? "" : "s")}" +
        (w.Pen > 0 ? $", +{w.Pen}" : "") + (w.He > 0 ? $", HE {w.He}\"" : "");
}

/// <summary>Which special rules the editors offer; what they do comes from the engine.</summary>
public static class RuleList
{
    /// <summary>The national rules.</summary>
    public static readonly string[] Army = [.. RuleText.All.Where(r => r.Army).Select(r => r.Id)];
    /// <summary>The rules of units, by name.</summary>
    public static readonly string[] Units = [.. RuleText.All.Where(r => !r.Army).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(r => r.Id)];

    private static readonly string[] Men =
    [
        Rules.PlatoonCommander, Rules.CompanyCommander, Rules.Medic, Rules.ArtilleryObserver, Rules.AirObserver, Rules.Engineers, Rules.ToughFighters,
        Rules.Stubborn, Rules.Fanatics, Rules.Green, Rules.Shirkers, Rules.Fieldcraft, Rules.Infiltrator, Rules.TankHunters
    ];

    /// <summary>The common rules for a kind of unit; the others are in a drop-down list.</summary>
    public static string[] For(UnitType type) => type switch
    {
        UnitType.Infantry => Men,
        UnitType.Artillery => [Rules.GunShield, Rules.RotatingPlatform, Rules.Stubborn, Rules.Green, Rules.Shirkers],
        _ => [Rules.CommandVehicle, Rules.OpenTopped, Rules.Recce, Rules.OneManTurret, Rules.Slow, Rules.Fast, Rules.GyroStabilisers]
    };

    /// <summary>What a rule does, for the tip over its box.</summary>
    public static string Describe(string rule) => RuleText.Find(rule) is { } r ? r.Text + (r.Applied ? "" : " Not applied in this game.") : "This rule is not known to the game.";
}
