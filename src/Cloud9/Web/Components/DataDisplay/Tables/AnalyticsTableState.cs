using System.Globalization;

namespace Cloud9.Web.Components.DataDisplay.Tables;

internal sealed class AnalyticsTableState<TRow>
{
    public AnalyticsColumn<TRow>? Column { get; private set; }
    public bool Descending { get; private set; }
    public int Page { get; private set; }

    public void SortBy(AnalyticsColumn<TRow> column)
    {
        if (!column.Sortable)
        {
            return;
        }

        Descending = column == Column && !Descending;
        Column = column;
        Page = 0;
    }

    public void Update(IReadOnlyList<AnalyticsColumn<TRow>> columns, int count, int pageSize)
    {
        if (Column is not null && !columns.Contains(Column))
        {
            Column = null;
            Descending = false;
            Page = 0;
        }

        Move(0, count, pageSize);
    }

    public void Move(int offset, int count, int pageSize) =>
        Page = Math.Clamp(Page + offset, 0, PageCount(count, pageSize) - 1);

    public static int PageCount(int count, int pageSize) => count == 0 ? 1 : (count - 1) / pageSize + 1;

    public IEnumerable<TRow> VisibleRows(IReadOnlyList<TRow> rows, int pageSize, CultureInfo culture)
    {
        IEnumerable<TRow> sorted = rows;
        if (Column is { } column)
        {
            var comparer = Comparer<IComparable?>.Create((left, right) =>
                Compare(left, right, culture, Descending));
            sorted = rows.OrderBy(column.Value, comparer);
        }

        return sorted.Skip(Page * pageSize).Take(pageSize);
    }

    private static int Compare(IComparable? left, IComparable? right, CultureInfo culture, bool descending)
    {
        if (left is null)
        {
            return right is null ? 0 : 1;
        }
        if (right is null)
        {
            return -1;
        }
        if (descending)
        {
            (left, right) = (right, left);
        }
        return left is string first && right is string second
            ? culture.CompareInfo.Compare(first, second, CompareOptions.IgnoreCase)
            : left.CompareTo(right);
    }
}
