using Cloud9.Grid;
using Cloud9.Infrastructure.DuckDB;
using DuckDB.NET.Data;

namespace Cloud9.Analytics.DataQuality;

internal sealed record DatasetQualityReport(string SeriesId, int Sessions, int ValidSessions, int InvalidSessions,
    int UnknownSessions, long ImportedRounds, long ImportedCasts, long CastsWithoutRound, long CastsWithoutPosition,
    long CastsWithoutDirection, long CastsWithoutTiming, IReadOnlyDictionary<string, long> CastQuality);

internal sealed class DatasetQualityService(GridReplayReader replay, GridMatchReconstructor reconstructor, UtilityStorage storage)
{
    public async Task<DatasetQualityReport?> ReadAsync(string seriesId, CancellationToken token)
    {
        if (replay.FindFeed(seriesId) is not { } path) return null;

        var sessions = new Dictionary<int, bool?>();
        await foreach (var state in reconstructor.ReadAsync(path, token))
        {
            if (state.SeriesId != seriesId) throw new InvalidDataException("The event file belongs to a different GRID series.");
            sessions.TryAdd(state.Cursor.Session, null);
            if (state.SessionResult is { } result) sessions[state.Cursor.Session] = result.Valid;
        }

        var quality = new Dictionary<string, long>(StringComparer.Ordinal);
        var report = new DatasetQualityReport(seriesId, sessions.Count, sessions.Values.Count(value => value == true),
            sessions.Values.Count(value => value == false), sessions.Values.Count(value => value is null), 0, 0, 0, 0, 0, 0, quality);
        using var connection = storage.OpenReadConnection(token);
        if (connection is null) return report;
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.Add(new DuckDBParameter("series", seriesId));
        command.CommandText = "SELECT count(*) FROM utility_rounds WHERE series_id = $series";
        report = report with { ImportedRounds = (long)command.ExecuteScalar()! };
        command.CommandText = """
            SELECT quality, count(*), count(*) FILTER (WHERE round_id IS NULL),
                count(*) FILTER (WHERE x IS NULL OR y IS NULL),
                count(*) FILTER (WHERE view_x IS NULL OR view_y IS NULL OR view_z IS NULL),
                count(*) FILTER (WHERE round_time_ms IS NULL)
            FROM utility_casts WHERE series_id = $series GROUP BY quality ORDER BY quality
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            quality.Add(reader.GetString(0), reader.GetInt64(1));
            report = report with
            {
                ImportedCasts = report.ImportedCasts + reader.GetInt64(1),
                CastsWithoutRound = report.CastsWithoutRound + reader.GetInt64(2),
                CastsWithoutPosition = report.CastsWithoutPosition + reader.GetInt64(3),
                CastsWithoutDirection = report.CastsWithoutDirection + reader.GetInt64(4),
                CastsWithoutTiming = report.CastsWithoutTiming + reader.GetInt64(5)
            };
        }
        return report;
    }
}
