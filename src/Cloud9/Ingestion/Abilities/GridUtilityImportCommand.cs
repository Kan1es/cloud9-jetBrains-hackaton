using Cloud9.Grid;
using Cloud9.Infrastructure.DuckDB;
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
            var replay = services.GetRequiredService<GridReplayReader>();
            if (replay.FindFeed(seriesId) is not { } feedPath)
            {
                Console.Error.WriteLine($"GRID event file not found for series '{seriesId}'.");
                return 1;
            }
            var settings = services.GetRequiredService<IOptions<GridOptions>>().Value;
            var supplementPath = Path.Combine("val-ability-supplements", $"{seriesId}.jsonl.zst");
            if (File.Exists(Path.Combine(settings.DataPath, supplementPath)))
            {
                var importer = services.GetRequiredService<GridAbilitySupplementImporter>();
                await importer.ImportAsync(supplementPath, cancellation.Token, expectedSeriesId: seriesId);
            }

            var normalizer = services.GetRequiredService<GridAbilityNormalizer>();
            var series = await normalizer.NormalizeAsync(seriesId, feedPath, cancellation.Token);
            services.GetRequiredService<UtilityStorage>().ReplaceSeries(series, cancellation.Token);
            Console.WriteLine($"Imported {series.Casts.Count} utility casts from {series.Rounds.Count} valid rounds for series {seriesId}.");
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
