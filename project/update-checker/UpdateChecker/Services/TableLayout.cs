using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace UpdateChecker.Services;

public static class TableLayout
{
    public static double StatusWidth(IEnumerable<string> values, FontFamily font, double fontSize) =>
        Math.Max(90, values.Select(value => HeaderWidth(value, font, fontSize) + 14).DefaultIfEmpty(90).Max());
    public static double HeaderWidth(string text, FontFamily font, double fontSize) => Math.Ceiling(
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            fontSize, Brushes.White, 1).WidthIncludingTrailingWhitespace + 20);
}
