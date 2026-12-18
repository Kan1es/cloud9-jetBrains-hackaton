using Cloud9.Ingestion.Jobs;
using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Ingestion.Abilities;

internal static class GridUtilityImportCommand
{
    public const string Name = "import-grid-utility";

    public static async Task<int> RunAsync(IServiceProvider services, string seriesId)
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
            var result = await services.GetRequiredService<IUtilityImportRunner>().RunAsync(seriesId, _ => { }, cancellation.Token);
            Console.WriteLine($"Imported {result.Casts} utility casts from {result.Rounds} valid rounds for series {seriesId}.");
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("GRID utility import canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or OptionsValidationException or DuckDBException)
        {
            Console.Error.WriteLine($"Could not import GRID utility: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
