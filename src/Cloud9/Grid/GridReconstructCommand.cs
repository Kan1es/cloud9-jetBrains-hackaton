using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal static class GridReconstructCommand
{
    public const string Name = "reconstruct-grid-match";

    private static readonly JsonSerializerOptions OutputOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static async Task<int> RunAsync(IServiceProvider services, string path)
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
            var reconstructor = services.GetRequiredService<GridMatchReconstructor>();
            await foreach (var state in reconstructor.ReadAsync(path, cancellation.Token))
            {
                Console.WriteLine(JsonSerializer.Serialize(state, OutputOptions));
            }
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("GRID match reconstruction canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or OptionsValidationException)
        {
            Console.Error.WriteLine($"Could not reconstruct the GRID match: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
