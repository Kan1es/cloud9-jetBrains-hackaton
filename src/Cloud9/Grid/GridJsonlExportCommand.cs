using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal static class GridJsonlExportCommand
{
    public const string ReconstructName = "reconstruct-grid-match";
    public const string ExtractName = "extract-grid-events";

    private static readonly JsonSerializerOptions OutputOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static Task<int> ReconstructAsync(IServiceProvider services, string path) =>
        WriteAsync(token => services.GetRequiredService<GridMatchReconstructor>().ReadAsync(path, token),
            "match reconstruction", "reconstruct the GRID match");

    public static Task<int> ExtractAsync(IServiceProvider services, string path) =>
        WriteAsync(token => services.GetRequiredService<GridRoundExtractor>().ReadAsync(path, token),
            "event extraction", "extract GRID events");

    private static async Task<int> WriteAsync<T>(
        Func<CancellationToken, IAsyncEnumerable<T>> read, string description, string operation)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, args) =>
        {
            args.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;

        try
        {
            await foreach (var item in read(cancellation.Token))
            {
                Console.WriteLine(JsonSerializer.Serialize(item, OutputOptions));
            }
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine($"GRID {description} canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or OptionsValidationException)
        {
            Console.Error.WriteLine($"Could not {operation}: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
