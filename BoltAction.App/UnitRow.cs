using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>A unit as a line in a force list.</summary>
public sealed class UnitRow(Unit unit, bool mine) : INotifyPropertyChanged
{
    public Unit Unit { get; } = unit;
    public string Name => Unit.Name;
    public ImageSource Symbol => UnitSymbol.Image(Unit.Kind, mine);
    public string Kind => UnitKinds.Name(Unit.Kind);
    public string Detail => $"{Unit.Quality} · " +
        (Unit.IsVehicle ? $"damage value {Unit.DamageValue}+" : $"{Unit.Strength} of {Unit.StartingStrength} men");
    public bool InReserve { get; set; }
    public bool CanAct { get; set; }
    public string Status => InReserve ? "To reserve" : Unit.Status;
    public string Pins => Unit.Destroyed || Unit.Pins == 0 ? "" : Unit.Pins.ToString();
    public Visibility PinsShown => Pins == "" ? Visibility.Collapsed : Visibility.Visible;
    public double Opacity => Unit.Destroyed ? 0.4 : 1;
    public Brush StatusBrush => Theme(Unit.Destroyed ? "FaintBrush" : CanAct || InReserve ? "AmberBrush" : Unit.Order is { } o ? OrderBrushKey(o) : "DimBrush");
    public Brush MarkBrush => CanAct ? Theme("AmberBrush") : Brushes.Transparent;

    public static string OrderBrushKey(Order o) => o switch
    {
        Order.Fire => "RoseBrush", Order.Advance => "CyanBrush", Order.Run => "MintBrush",
        Order.Ambush => "VioletBrush", Order.Rally => "SandBrush", _ => "DimBrush"
    };

    public static Brush Theme(string key) => (Brush)Application.Current.FindResource(key);

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>A line of the battle log.</summary>
public sealed record LogRow(string Text, Brush Brush, FontWeight Weight)
{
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
