using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal static class GridAbilitySupplementCommand
{
    public const string Name = "import-grid-ability-supplement";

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
            var importer = services.GetRequiredService<GridAbilitySupplementImporter>();
            var result = await importer.ImportAsync(path, cancellation.Token);
            Console.WriteLine($"Imported {result.Casts} ability cast(s) for GRID series {result.SeriesId} into '{result.DatabasePath}'.");
            Console.WriteLine($"With GRID event IDs: {result.LinkedCasts}; supplement only: {result.Casts - result.LinkedCasts}.");
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine("GRID Ability Supplement import canceled.");
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or OptionsValidationException or DuckDBException)
        {
            Console.Error.WriteLine($"Could not import GRID Ability Supplement: {exception.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
