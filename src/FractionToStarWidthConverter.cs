using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SimpleAudioMixer;

/// <summary>
/// Turns a 0..1 fraction into a star-sized <see cref="GridLength"/> so a two-column Grid
/// can render a proportional "fill" bar (level meters, gain readouts) purely in XAML,
/// with no ActualWidth math in code-behind. This app's meters always use
/// Minimum="0" Maximum="1", so the bound value already *is* the fraction.
/// Pass ConverterParameter="Invert" for the remainder column.
/// </summary>
public sealed class FractionToStarWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture)
    {
        double fraction = value is double d ? d : 0.0;
        fraction = Math.Clamp(fraction, 0.0, 1.0);

        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
            fraction = 1.0 - fraction;

        // A little floor keeps the fill segment's rounded corners from collapsing oddly
        // at the very ends (fully empty/full) rather than affecting the visible width.
        return new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
