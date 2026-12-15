using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal static class GridReadCommand
{
    public const string Name = "read-grid-file";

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
            var reader = services.GetRequiredService<GridJsonlReader>();
            var count = 0L;
            await foreach (var _ in reader.ReadAsync(path, cancellation.Token))
            {
                count++;
            }

            Console.WriteLine($"Read {count} JSONL record(s) from '{path}'.");
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("GRID file reading canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or OptionsValidationException)
        {
            Console.Error.WriteLine($"Could not read the GRID file: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
