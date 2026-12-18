using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Mvc;

namespace Cloud9.Web.Services.ApiClients;

internal sealed class Cloud9ApiTransport : IDisposable
{
    private readonly HttpClient http;

    public Cloud9ApiTransport(IHttpClientFactory factory, NavigationManager navigation)
    {
        http = factory.CreateClient(nameof(Cloud9ApiTransport));
        http.BaseAddress = new Uri(navigation.BaseUri, UriKind.Absolute);
    }

    public async Task<T> GetAsync<T>(string path, CancellationToken token)
    {
        using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
        {
            ProblemDetails? problem = null;
            if (response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json")
            {
                try
                {
                    problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken: token);
                }
                catch (JsonException)
                {
                    // Some upstream error responses do not follow the Problem Details format.
                }
            }
            throw new Cloud9ApiException(response.StatusCode, problem?.Title ?? response.ReasonPhrase, problem?.Detail);
        }

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: token)
                ?? throw new InvalidDataException("The Cloud9 API returned an empty JSON value.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The Cloud9 API returned an invalid JSON response.", exception);
        }
    }

    public void Dispose() => http.Dispose();
}

internal sealed class Cloud9ApiException(HttpStatusCode status, string? title, string? detail)
    : HttpRequestException(detail ?? title ?? $"The Cloud9 API returned HTTP {(int)status}.", null, status)
{
    public string? Title { get; } = title;
    public string? Detail { get; } = detail;
}
