using Cloud9.Web.Components.DataDisplay.EventFeed;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cloud9.Tests;

public sealed class ReplayEventFeedTests
{
    [Fact]
    public async Task RendersEventsInReplayOrderWithSequenceTieBreaksAndMissingTimesLast()
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var events = new ReplayFeedEvent[]
        {
            new(ReplayFeedEventKind.Spike, "missing timestamp", null),
            new(ReplayFeedEventKind.Spike, "Spike planted", 64200, 25, 2),
            new(ReplayFeedEventKind.Ability, "Flash thrown", 64200, 25, 1),
            new(ReplayFeedEventKind.Kill, "Opening elimination", 8010, 12)
        };
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ReplayEventFeed.Events)] = events,
                [nameof(ReplayEventFeed.OnSeek)] = EventCallback.Factory.Create<long>(this, _ => { })
            });
            return (await renderer.RenderComponentAsync<ReplayEventFeed>(parameters)).ToHtmlString();
        });

        var kill = html.IndexOf("Opening elimination", StringComparison.Ordinal);
        var ability = html.IndexOf("Flash thrown", StringComparison.Ordinal);
        var spike = html.IndexOf("Spike planted", StringComparison.Ordinal);
        var missing = html.IndexOf("missing timestamp", StringComparison.Ordinal);
        Assert.True(kill >= 0 && kill < ability && ability < spike && spike < missing);
        Assert.Contains("Seek to 1:04", html);
        Assert.Contains("Time unavailable", html);
    }

    [Fact]
    public async Task SeeksWithExactMillisecondsAndSkipsMissingTime()
    {
        var received = new List<long>();
        var component = new ReplayEventFeed();
        ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(ReplayEventFeed.OnSeek)] = EventCallback.Factory.Create<long>(this, received.Add)
        }).SetParameterProperties(component);

        await component.SeekAsync(new(ReplayFeedEventKind.Kill, "Round start", 0));
        await component.SeekAsync(new(ReplayFeedEventKind.Ability, "Ability", 64234));
        await component.SeekAsync(new(ReplayFeedEventKind.Spike, "Unknown time", null));
        Assert.Equal(new long[] { 0, 64234 }, received);
    }
}
