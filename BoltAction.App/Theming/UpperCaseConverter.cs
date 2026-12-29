using System.Globalization;
using System.Windows.Data;

namespace MfflManager.Theming;

/// <summary>Shows header text in capitals, the way the Helm theme labels sections.</summary>
public sealed class UpperCaseConverter : IValueConverter
{
    /// <summary>Upper-cases a string.</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s ? s.ToUpper(culture) : value;

    /// <summary>One-way converter: not supported.</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
