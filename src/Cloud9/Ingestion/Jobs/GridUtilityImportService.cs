using System.Text.Json.Serialization;
using Cloud9.Grid;
using Cloud9.Infrastructure.DuckDB;
using Cloud9.Ingestion.Abilities;
using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Ingestion.Jobs;

[JsonConverter(typeof(JsonStringEnumConverter<ImportStage>))]
internal enum ImportStage { ReadingSupplement, Normalizing, Writing }
internal sealed record UtilityImportResult(int Casts, int Rounds);

internal interface IUtilityImportRunner
{
    Task<UtilityImportResult> RunAsync(string seriesId, Action<ImportStage> progress, CancellationToken token);
}

internal sealed class GridUtilityImportService(GridReplayReader replay, GridAbilitySupplementImporter supplements,
    GridAbilityNormalizer normalizer, UtilityStorage storage, IOptions<GridOptions> options) : IUtilityImportRunner
{
    private readonly SemaphoreSlim writer = new(1, 1);

    public async Task<UtilityImportResult> RunAsync(string seriesId, Action<ImportStage> progress, CancellationToken token)
    {
        await writer.WaitAsync(token);
        try
        {
            var feed = replay.FindFeed(seriesId) ?? throw new FileNotFoundException($"GRID event file not found for series '{seriesId}'.");
            using var connection = storage.OpenWriteConnection();
            using var transaction = connection.BeginTransaction();
            var supplement = Path.Combine("val-ability-supplements", $"{seriesId}.jsonl.zst");
            if (File.Exists(Path.Combine(options.Value.DataPath, supplement)))
            {
                progress(ImportStage.ReadingSupplement);
                await supplements.ImportAsync(supplement, connection, transaction, token, seriesId);
            }
            progress(ImportStage.Normalizing);
            var series = await normalizer.NormalizeAsync(seriesId, feed,
                gameId => GridMatchQueries.ListSupplementCasts(connection, transaction, seriesId, gameId, token), token);
            if (series.Rounds.Count == 0)
            {
                throw new InvalidDataException("The GRID feed has no valid completed rounds to import.");
            }
            progress(ImportStage.Writing);
            storage.ReplaceSeries(series, connection, transaction, token);
            if (series.Casts.Any(cast => cast.SupplementSourceLine is not null))
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    SELECT EXISTS (
                        SELECT 1 FROM utility_casts c
                        WHERE c.series_id = $series AND c.supplement_source_line IS NOT NULL AND NOT EXISTS (
                            SELECT 1 FROM ability_supplements s
                            WHERE s.series_id = c.series_id AND s.game_id = c.game_id
                                AND s.source_line = c.supplement_source_line
                                AND s.grid_event_id IS NOT DISTINCT FROM c.grid_event_id
                        )
                    )
                    """;
                command.Parameters.Add(new DuckDBParameter("series", seriesId));
                if (command.ExecuteScalar() is true) throw new InvalidDataException("A utility cast references a missing supplement.");
            }
            token.ThrowIfCancellationRequested();
            transaction.Commit();
            return new(series.Casts.Count, series.Rounds.Count);
        }
        finally
        {
            writer.Release();
        }
    }
}
