using System.Globalization;
using Cloud9.Web.Components.DataDisplay.Tables;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cloud9.Tests;

public sealed class AnalyticsTableTests
{
    private static readonly AnalyticsColumn<Metric> Number = new("Score", row => row.Score, "N1", Numeric: true);
    private static readonly Metric[] Rows = [new(null), new(10), new(2), new(3), new(2)];

    [Fact]
    public void SortsAllRowsBeforePagingAndKeepsMissingValuesLast()
    {
        var state = new AnalyticsTableState<Metric>();
        state.SortBy(Number);
        Assert.Equal(new double?[] { 2, 2 }, Visible(state));
        state.Move(1, Rows.Length, 2);
        Assert.Equal(new double?[] { 3, 10 }, Visible(state));
        state.Move(1, Rows.Length, 2);
        Assert.Equal(new double?[] { null }, Visible(state));

        state.SortBy(Number);
        Assert.Equal(0, state.Page);
        Assert.Equal(new double?[] { 10, 3 }, Visible(state));
        state.Move(2, Rows.Length, 2);
        Assert.Equal(new double?[] { null }, Visible(state));
    }

    [Fact]
    public void KeepsPageInBoundsWhenResultsShrinkAndResetsRemovedSort()
    {
        var state = new AnalyticsTableState<Metric>();
        state.SortBy(Number);
        state.Move(3, Rows.Length, 2);
        Assert.Equal(2, state.Page);
        state.Update([Number], count: 3, pageSize: 2);
        Assert.Equal(1, state.Page);
        state.Update([], count: 0, pageSize: 2);
        Assert.Equal(0, state.Page);
        Assert.Null(state.Column);
    }

    [Fact]
    public async Task RendersFormattedValuesMissingCellsAndEmptyStates()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            async Task<string> Render(Metric[]? rows)
            {
                var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(AnalyticsTable<Metric>.Label)] = "Operator statistics",
                    [nameof(AnalyticsTable<Metric>.Columns)] = new[] { Number },
                    [nameof(AnalyticsTable<Metric>.Rows)] = rows,
                    [nameof(AnalyticsTable<Metric>.PageSize)] = 2,
                    [nameof(AnalyticsTable<Metric>.Culture)] = CultureInfo.InvariantCulture
                });
                return (await renderer.RenderComponentAsync<AnalyticsTable<Metric>>(parameters)).ToHtmlString();
            }

            var html = await Render(Rows);
            Assert.Contains("10.0", html);
            Assert.Contains("aria-label=\"Data unavailable\"", html);
            Assert.Contains("aria-label=\"Next page\"", html);
            Assert.Contains("No results", await Render([]));
            Assert.Contains("Data unavailable", await Render(null));
        });
    }

    private static IEnumerable<double?> Visible(AnalyticsTableState<Metric> state) =>
        state.VisibleRows(Rows, 2, CultureInfo.InvariantCulture).Select(row => row.Score);

    private sealed record Metric(double? Score);
}
