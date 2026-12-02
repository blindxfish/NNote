using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace NNote
{
    /// <summary>"#RRGGBB" → frozen SolidColorBrush. ConverterParameter is an optional opacity (0..1).</summary>
    public sealed class ColorToBrushConverter : IValueConverter
    {
        private static readonly Dictionary<(string, byte), SolidColorBrush> Cache = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double opacity = 1;
            if (parameter is string p && double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var o))
                opacity = o;
            return Brush(value as string, opacity);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();

        public static SolidColorBrush Brush(string? hex, double opacity = 1)
        {
            hex = NoteColors.Normalize(hex);
            byte alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
            if (Cache.TryGetValue((hex, alpha), out var cached)) return cached;

            var color = System.Windows.Media.Color.FromArgb(
                alpha,
                System.Convert.ToByte(hex.Substring(1, 2), 16),
                System.Convert.ToByte(hex.Substring(3, 2), 16),
                System.Convert.ToByte(hex.Substring(5, 2), 16));
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Cache[(hex, alpha)] = brush;
            return brush;
        }
    }
}
