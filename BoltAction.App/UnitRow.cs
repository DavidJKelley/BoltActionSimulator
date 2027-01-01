using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>A unit as a line in a force list.</summary>
public sealed class UnitRow(Unit unit, bool mine) : INotifyPropertyChanged
{
    /// <summary>The unit.</summary>
    public Unit Unit { get; } = unit;
    /// <summary>Its name.</summary>
    public string Name => Unit.Name;
    /// <summary>Its symbol, in the colour of its side.</summary>
    public ImageSource Symbol => UnitSymbol.Image(Unit.Kind, mine);
    /// <summary>The kind of unit, for the tip over the symbol.</summary>
    public string Kind => UnitKinds.Name(Unit.Kind);
    /// <summary>Its quality and strength.</summary>
    public string Detail => $"{Unit.Quality} · " +
        (Unit.IsVehicle ? $"damage value {Unit.DamageValue}+" : $"{Unit.Strength} of {Unit.StartingStrength} men");
    /// <summary>The player chose it for the reserve.</summary>
    public bool InReserve { get; set; }
    /// <summary>It can be given an order now.</summary>
    public bool CanAct { get; set; }
    /// <summary>What it is doing.</summary>
    public string Status => InReserve ? "To reserve" : Unit.Status;
    /// <summary>Its pins; empty for none.</summary>
    public string Pins => Unit.Destroyed || Unit.Pins == 0 ? "" : Unit.Pins.ToString();
    /// <summary>Hides the mark for pins when there are none.</summary>
    public Visibility PinsShown => Pins == "" ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>Lost units are faint.</summary>
    public double Opacity => Unit.Destroyed ? 0.4 : 1;
    /// <summary>The colour of its state or order.</summary>
    public Brush StatusBrush => Theme(Unit.Destroyed ? "FaintBrush" : CanAct || InReserve ? "AmberBrush" : Unit.Order is { } o ? OrderBrushKey(o) : "DimBrush");
    /// <summary>The mark beside units that can act.</summary>
    public Brush MarkBrush => CanAct ? Theme("AmberBrush") : Brushes.Transparent;

    /// <summary>The theme's colour for an order.</summary>
    public static string OrderBrushKey(Order o) => o switch
    {
        Order.Fire => "RoseBrush", Order.Advance => "CyanBrush", Order.Run => "MintBrush",
        Order.Ambush => "VioletBrush", Order.Rally => "SandBrush", _ => "DimBrush"
    };

    /// <summary>A brush of the theme.</summary>
    public static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Tells the list to draw the row again.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>The unit may have changed.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>A line of the battle log.</summary>
public sealed record LogRow(string Text, Brush Brush, FontWeight Weight)
{
    /// <summary>The line in the log for an event.</summary>
    public static LogRow From(GameEvent e) => new(e.Text, UnitRow.Theme(e.Kind switch
    {
        EventKind.Turn => "AmberBrush",
        EventKind.Fire => "TextBrush",
        EventKind.Damage or EventKind.Assault => "RoseBrush",
        EventKind.Morale => "VioletBrush",
        EventKind.Score => "MintBrush",
        EventKind.Order => "CyanBrush",
        _ => "DimBrush"
    }), e.Kind is EventKind.Turn or EventKind.Score ? FontWeights.SemiBold : FontWeights.Normal);
}
