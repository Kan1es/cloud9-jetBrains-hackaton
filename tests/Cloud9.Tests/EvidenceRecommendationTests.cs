using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cloud9.AI;
using Cloud9.Analytics.Reports;
using Cloud9.Infrastructure.Evidence;
using Microsoft.Extensions.Options;
using static Cloud9.Tests.GridFixture;

namespace Cloud9.Tests;

public sealed class EvidenceRecommendationTests
{
    [Fact]
    public async Task ReordersOnlyVerifiedRecommendationsUsingStructuredLocalResponse()
    {
        var report = Report();
        using var handler = new ModelHandler("""
            { "order": [{ "id":"r2", "evidenceIds":["/second"], "supportingRounds":1 },
                { "id":"r1", "evidenceIds":["/first"], "supportingRounds":1 }] }
            """);
        using var http = Client(handler);
        var result = await Service(http).PrioritizeAsync(report, default);

        Assert.Equal(new[] { report.Recommendations[1], report.Recommendations[0] }, result.Recommendations);
        Assert.Same(report.Insights, result.Insights);
        Assert.True(handler.Called);
    }

    [Theory]
    [InlineData(true, "{\"order\":[{\"id\":\"r2\",\"evidenceIds\":[\"/first\"],\"supportingRounds\":1},{\"id\":\"r1\",\"evidenceIds\":[\"/second\"],\"supportingRounds\":1}]}")]
    [InlineData(true, "{\"order\":[{\"id\":\"r2\",\"evidenceIds\":[\"/invented\"],\"supportingRounds\":1},{\"id\":\"r1\",\"evidenceIds\":[\"/first\"],\"supportingRounds\":1}]}")]
    [InlineData(true, "{\"order\":[{\"id\":\"r2\",\"evidenceIds\":[\"/second\"],\"supportingRounds\":99},{\"id\":\"r1\",\"evidenceIds\":[\"/first\"],\"supportingRounds\":1}]}")]
    [InlineData(true, "{\"order\":[{\"id\":\"r3\",\"evidenceIds\":[\"/second\"],\"supportingRounds\":1},{\"id\":\"r1\",\"evidenceIds\":[\"/first\"],\"supportingRounds\":1}]}")]
    [InlineData(true, "{\"order\":[{\"id\":\"r2\",\"evidenceIds\":[\"/second\"],\"supportingRounds\":\"1\"},{\"id\":\"r1\",\"evidenceIds\":[\"/first\"],\"supportingRounds\":1}]}")]
    [InlineData(true, "invalid")]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public async Task FallsBackWhenDisabledUnavailableOrInvalid(bool configured, string? content)
    {
        var report = Report();
        using var handler = new ModelHandler(content);
        using var http = Client(handler);
        var result = await Service(http, configured ? "test-local" : null).PrioritizeAsync(report, default);
        Assert.Same(report, result);
        Assert.Equal(configured, handler.Called);
    }

    private static EvidenceRecommendationService Service(HttpClient http, string? model = "test-local") =>
        new(new(http, Options.Create(new LocalScoutingOptions { Model = model })));

    private static HttpClient Client(HttpMessageHandler handler) =>
        new(handler, disposeHandler: false) { BaseAddress = new Uri("http://127.0.0.1:11434/") };

    private static AntiStratReport Report()
    {
        var first = new EvidenceEventId(new("42", 1, "g", "r"), "first");
        var second = first with { EventId = "second" };
        var insight = new ReportInsight(ReportSection.Utility, "flash", "ascent", 2, 3,
            [new(first, new(1, 0, At(1)), "cast", "p", null, "/first"),
                new(second, new(2, 0, At(2)), "cast", "p", null, "/second")]);
        return new("42", "a", "ascent", [], [insight], [new("Review the first cast", [first]),
            new("Review the second cast", [second])], true, true);
    }

    private sealed class ModelHandler(string? content) : HttpMessageHandler
    {
        public bool Called { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Called = true;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/chat", request.RequestUri!.AbsolutePath);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
            Assert.Equal("test-local", body.GetProperty("model").GetString());
            Assert.False(body.GetProperty("stream").GetBoolean());
            Assert.Equal("object", body.GetProperty("format").GetProperty("type").GetString());
            return content is null
                ? new(HttpStatusCode.ServiceUnavailable)
                : new(HttpStatusCode.OK) { Content = JsonContent.Create(new { done = true, message = new { content } }) };
        }
    }
}
