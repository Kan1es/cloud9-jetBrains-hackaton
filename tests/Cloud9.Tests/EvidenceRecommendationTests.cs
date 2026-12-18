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
    [LocalOllamaFact]
    public async Task ValidatesRealLocalModelAndFallsBackForUnavailableModel()
    {
        var report = Report();
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = new Uri("http://127.0.0.1:11434/"),
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 32 * 1024
        };
        var model = Environment.GetEnvironmentVariable(LocalOllamaFactAttribute.ModelVariable);
        var result = await Service(http, model).PrioritizeAsync(report, default);
        Assert.NotSame(report, result);
        Assert.Equal(report.Recommendations.OrderBy(item => item.Text), result.Recommendations.OrderBy(item => item.Text));

        var fallback = await Service(http, "cloud9-missing-test-model-" + Guid.NewGuid().ToString("N"))
            .PrioritizeAsync(report, default);
        Assert.Same(report, fallback);
    }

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
            var schema = body.GetProperty("format");
            Assert.Equal("object", schema.GetProperty("type").GetString());
            var order = schema.GetProperty("properties").GetProperty("order");
            Assert.Equal(2, order.GetProperty("minItems").GetInt32());
            Assert.Equal(2, order.GetProperty("maxItems").GetInt32());
            var first = order.GetProperty("items").GetProperty("anyOf")[0].GetProperty("properties");
            Assert.Equal("r1", first.GetProperty("id").GetProperty("const").GetString());
            Assert.Equal(1, first.GetProperty("supportingRounds").GetProperty("const").GetInt32());
            Assert.Equal("/first", first.GetProperty("evidenceIds").GetProperty("items").GetProperty("enum")[0].GetString());
            return content is null
                ? new(HttpStatusCode.ServiceUnavailable)
                : new(HttpStatusCode.OK) { Content = JsonContent.Create(new { done = true, message = new { content } }) };
        }
    }
}

public sealed class LocalOllamaFactAttribute : FactAttribute
{
    internal const string ModelVariable = "CLOUD9_TEST_OLLAMA_MODEL";

    public LocalOllamaFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ModelVariable)))
        {
            Skip = $"Set {ModelVariable} to a model available on local Ollama.";
        }
    }
}
