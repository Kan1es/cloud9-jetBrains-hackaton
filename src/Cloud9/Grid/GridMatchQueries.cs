using System.Text.Json;
using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal sealed class GridMatchQueries(IOptions<GridOptions> options)
{
    public IReadOnlyList<GridMatchSummary> ListMatches(int limit, int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT series_id, min(started_at) AS started_at, count(*) AS game_count,
                first(team1_id ORDER BY session, game_number, game_id), first(team1_name ORDER BY session, game_number, game_id),
                first(team2_id ORDER BY session, game_number, game_id), first(team2_name ORDER BY session, game_number, game_id)
            FROM games
            WHERE title = 'val' AND series_id IS NOT NULL AND game_id IS NOT NULL
            GROUP BY series_id
            ORDER BY started_at DESC NULLS LAST, series_id
            LIMIT $limit OFFSET $offset
            """;
        command.Parameters.Add(new DuckDBParameter("limit", limit));
        command.Parameters.Add(new DuckDBParameter("offset", offset));

        var matches = new List<GridMatchSummary>();
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            matches.Add(new(rows.GetString(0), Optional<DateTimeOffset>(rows, 1), rows.GetInt64(2),
                new(Text(rows, 3), Text(rows, 4)), new(Text(rows, 5), Text(rows, 6))));
        }
        return matches;
    }

    public IReadOnlyList<GridMatchGame> ListGames(string seriesId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT game_id, game_number, map, started_at, finished, winner_team_id, session, session_valid,
                team1_id, team1_name, team1_side, team1_score, team2_id, team2_name, team2_side, team2_score
            FROM games
            WHERE title = 'val' AND series_id = $series_id AND game_id IS NOT NULL
            ORDER BY session, game_number, game_id
            """;
        command.Parameters.Add(new DuckDBParameter("series_id", seriesId));

        var games = new List<GridMatchGame>();
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            games.Add(new(rows.GetString(0), Optional<int>(rows, 1), Text(rows, 2), Optional<DateTimeOffset>(rows, 3),
                Optional<bool>(rows, 4), Text(rows, 5), Optional<int>(rows, 6), Optional<bool>(rows, 7),
                new(Text(rows, 8), Text(rows, 9), Text(rows, 10), Optional<int>(rows, 11)),
                new(Text(rows, 12), Text(rows, 13), Text(rows, 14), Optional<int>(rows, 15))));
        }
        return games;
    }

    public bool GameExists(string seriesId, string gameId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM games WHERE title = 'val' AND series_id = $series_id AND game_id = $game_id
            )
            """;
        command.Parameters.Add(new DuckDBParameter("series_id", seriesId));
        command.Parameters.Add(new DuckDBParameter("game_id", gameId));
        return (bool)command.ExecuteScalar()!;
    }

    public IReadOnlyList<GridSupplementCast> ListSupplementCasts(string seriesId, string gameId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(options.Value.DatabasePath))
        {
            return [];
        }
        using var connection = CreateConnection();
        connection.Open();
        return ListSupplementCasts(connection, null, seriesId, gameId, cancellationToken);
    }

    internal static IReadOnlyList<GridSupplementCast> ListSupplementCasts(DuckDBConnection connection,
        DuckDBTransaction? transaction, string seriesId, string gameId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM duckdb_tables()
                WHERE database_name = current_database() AND schema_name = 'main' AND table_name = 'ability_supplements'
            )
            """;
        if (!(bool)command.ExecuteScalar()!)
        {
            return [];
        }

        command.CommandText = """
            SELECT source_line, grid_event_id, in_grid, occurred_at, player_id, ability, slot, charges_consumed,
                quality, frame_before::VARCHAR, frame_after::VARCHAR, interpolated::VARCHAR
            FROM ability_supplements
            WHERE series_id = $series_id AND game_id = $game_id
            ORDER BY source_line
            """;
        command.Parameters.Add(new DuckDBParameter("series_id", seriesId));
        command.Parameters.Add(new DuckDBParameter("game_id", gameId));

        var casts = new List<GridSupplementCast>();
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            casts.Add(new(rows.GetInt64(0), Text(rows, 1), rows.GetBoolean(2), rows.GetFieldValue<DateTimeOffset>(3),
                rows.GetString(4), Text(rows, 5), rows.GetString(6), rows.GetInt32(7), rows.GetString(8),
                Json(rows, 9), Json(rows, 10), Json(rows, 11)));
        }
        return casts;
    }

    private DuckDBConnection CreateConnection()
    {
        if (!File.Exists(options.Value.DatabasePath))
        {
            throw new FileNotFoundException("The GRID database has not been imported.");
        }
        var connectionString = new DuckDBConnectionStringBuilder
        {
            DataSource = options.Value.DatabasePath
        };
        return new(connectionString.ConnectionString);
    }

    private static string? Text(DuckDBDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static T? Optional<T>(DuckDBDataReader reader, int ordinal) where T : struct =>
        reader.IsDBNull(ordinal) ? null : reader.GetFieldValue<T>(ordinal);

    private static JsonElement? Json(DuckDBDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : JsonElement.Parse(reader.GetString(ordinal));
}

internal sealed record GridMatchPage(IReadOnlyList<GridMatchSummary> Items, int Limit, int Offset);
internal sealed record GridMatchDetails(string SeriesId, bool HasReplay, IReadOnlyList<GridMatchGame> Games);

internal sealed record GridMatchSummary(
    string SeriesId, DateTimeOffset? StartedAt, long GameCount, GridMatchTeam Team1, GridMatchTeam Team2);

internal sealed record GridMatchTeam(string? Id, string? Name);

internal sealed record GridMatchGame(
    string GameId, int? GameNumber, string? Map, DateTimeOffset? StartedAt, bool? Finished, string? WinnerTeamId,
    int? Session, bool? SessionValid, GridGameTeam Team1, GridGameTeam Team2);

internal sealed record GridGameTeam(string? Id, string? Name, string? Side, int? Score);

internal sealed record GridSupplementCast(
    long SourceLine, string? GridEventId, bool InGrid, DateTimeOffset OccurredAt, string PlayerId, string? Ability,
    string Slot, int ChargesConsumed, string Quality, JsonElement? FrameBefore, JsonElement? FrameAfter, JsonElement? Interpolated);
