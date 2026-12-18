using System.Globalization;

namespace Cloud9.Web.Components.DataDisplay.Tables;

public sealed record AnalyticsColumn<TRow>(
    string Heading,
    Func<TRow, IComparable?> Value,
    string? Format = null,
    bool Numeric = false,
    bool Sortable = true)
{
    internal string? FormatValue(TRow row, CultureInfo culture) => Value(row) switch
    {
        null => null,
        IFormattable value => value.ToString(Format, culture),
        var value => value.ToString()
    };
}
