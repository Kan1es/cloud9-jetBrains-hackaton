using System.Net;
using System.Net.Http.Json;
using Cloud9.Analytics.Utility.Queries;
using Cloud9.Grid;
using Cloud9.Web.Services.ApiClients;
using Microsoft.AspNetCore.Components;

namespace Cloud9.Tests;

public sealed class ApiClientTests
{
    [Fact]
    public async Task SendsEncodedFiltersAndReadsTypedResult()
    {
        using var transport = Transport((request, _) =>
        {
            Assert.Equal("/api/utility/usage", request.RequestUri!.AbsolutePath);
            Assert.Contains("map=map%20%26%20name", request.RequestUri.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(new UtilityUsage(4, 2, 3)) });
        });
        Assert.Equal(0.5, (await new UtilityApiClient(transport).GetUsageAsync(new() { Map = "map & name" })).Frequency);
    }

    [Fact]
    public async Task MapsProblemDetailsAndCancelsBothClients()
    {
        using var transport = Transport((_, token) =>
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                { Content = JsonContent.Create(new { title = "Missing match", detail = "No local GRID data." }) });
        });
        var metadata = new ValorantApiClient(transport);
        var error = await Assert.ThrowsAsync<Cloud9ApiException>(() => metadata.GetMatchAsync("42"));
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Equal("No local GRID data.", error.Detail);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => metadata.GetMatchesAsync(token: cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new UtilityApiClient(transport).GetCastsAsync(new(), token: cancel.Token));
    }

    [Fact]
    public async Task DeserializesMetadataWithTheSameTypesAsTheApi()
    {
        using var transport = Transport((request, _) =>
        {
            Assert.Equal("/api/matches", request.RequestUri!.AbsolutePath);
            var matches = new GridMatchPage([new("42", null, 2, new("a", "Alpha"), new("b", "Beta"))], 50, 0);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(matches) });
        });
        Assert.Equal("42", Assert.Single((await new ValorantApiClient(transport).GetMatchesAsync()).Items).SeriesId);
    }

    private static Cloud9ApiTransport Transport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Factory(send), new Navigation());

    private sealed class Factory(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler(send));
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class Navigation : NavigationManager
    {
        public Navigation() => Initialize("https://test.invalid/", "https://test.invalid/");
    }
}
