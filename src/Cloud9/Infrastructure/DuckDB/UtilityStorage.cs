using Cloud9.Grid;
using Cloud9.Ingestion.Abilities;
using Cloud9.Ingestion.Validation;
using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Infrastructure.DuckDB;

internal sealed class UtilityStorage(IOptions<GridOptions> options)
{
    internal const string CatalogProbe = """
        SELECT count(*) = 3 FROM duckdb_tables()
        WHERE database_name = current_database() AND schema_name = 'main'
            AND table_name IN ('utility_rounds', 'utility_round_players', 'utility_casts')
        """;

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS utility_rounds (
            series_id VARCHAR NOT NULL, session INTEGER NOT NULL, game_id VARCHAR NOT NULL, round_id VARCHAR NOT NULL,
            round_number INTEGER, map VARCHAR, started_at TIMESTAMPTZ NOT NULL, live_started_at TIMESTAMPTZ,
            ended_at TIMESTAMPTZ NOT NULL, winner_team_id VARCHAR,
            PRIMARY KEY (series_id, session, game_id, round_id)
        );
        CREATE TABLE IF NOT EXISTS utility_round_players (
            series_id VARCHAR NOT NULL, session INTEGER NOT NULL, game_id VARCHAR NOT NULL, round_id VARCHAR NOT NULL,
            player_id VARCHAR NOT NULL, player_name VARCHAR, team_id VARCHAR, side VARCHAR, agent VARCHAR,
            PRIMARY KEY (series_id, session, game_id, round_id, player_id)
        );
        CREATE TABLE IF NOT EXISTS utility_casts (
            id VARCHAR NOT NULL, series_id VARCHAR NOT NULL, session INTEGER NOT NULL, game_id VARCHAR NOT NULL,
            round_id VARCHAR, round_number INTEGER, map VARCHAR, team_id VARCHAR, player_id VARCHAR, player_name VARCHAR,
            agent VARCHAR, side VARCHAR, ability_id VARCHAR, ability_name VARCHAR, slot VARCHAR, charges_consumed INTEGER,
            occurred_at TIMESTAMPTZ NOT NULL, round_time_ms BIGINT, buy_phase BOOLEAN, quality VARCHAR NOT NULL,
            position_source VARCHAR NOT NULL, is_estimated_position BOOLEAN NOT NULL,
            x DOUBLE, y DOUBLE, z DOUBLE, view_x DOUBLE, view_y DOUBLE, view_z DOUBLE,
            grid_event_id VARCHAR, sequence_number BIGINT, event_index INTEGER, supplement_source_line BIGINT,
            PRIMARY KEY (series_id, session, game_id, id)
        );
        """;

    public void ReplaceSeries(UtilitySeries series, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var connection = OpenWriteConnection();
        using var transaction = connection.BeginTransaction();
        ReplaceSeries(series, connection, transaction, token);
        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    internal void ReplaceSeries(UtilitySeries series, DuckDBConnection connection, DuckDBTransaction transaction,
        CancellationToken token)
    {
        UtilityImportValidator.Validate(series, token);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Schema;
        command.ExecuteNonQuery();

        command.Parameters.Add(new DuckDBParameter("series", series.SeriesId));
        foreach (var table in new[] { "utility_casts", "utility_round_players", "utility_rounds" })
        {
            command.CommandText = $"DELETE FROM {table} WHERE series_id = $series";
            command.ExecuteNonQuery();
        }

        Append(connection, "utility_rounds", series.Rounds, token, static (row, value) =>
        {
            row.AppendValue(value.SeriesId).AppendValue(value.Session).AppendValue(value.GameId)
                .AppendValue(value.RoundId).AppendValue(value.RoundNumber).AppendValue(value.Map)
                .AppendValue(value.StartedAt).AppendValue(value.LiveStartedAt).AppendValue(value.EndedAt)
                .AppendValue(value.WinnerTeamId);
        });
        Append(connection, "utility_round_players", series.RoundPlayers, token, static (row, value) =>
        {
            row.AppendValue(value.SeriesId).AppendValue(value.Session).AppendValue(value.GameId)
                .AppendValue(value.RoundId).AppendValue(value.PlayerId).AppendValue(value.PlayerName)
                .AppendValue(value.TeamId).AppendValue(value.Side).AppendValue(value.Agent);
        });
        // Keep common map and ability filters clustered in newly written row groups.
        Append(connection, "utility_casts", series.Casts.OrderBy(cast => cast.Map, StringComparer.OrdinalIgnoreCase)
            .ThenBy(cast => cast.AbilityId, StringComparer.Ordinal), token, static (row, value) =>
        {
            row.AppendValue(value.Id).AppendValue(value.SeriesId).AppendValue(value.Session).AppendValue(value.GameId)
                .AppendValue(value.RoundId).AppendValue(value.RoundNumber).AppendValue(value.Map).AppendValue(value.TeamId)
                .AppendValue(value.PlayerId).AppendValue(value.PlayerName).AppendValue(value.Agent).AppendValue(value.Side)
                .AppendValue(value.AbilityId).AppendValue(value.AbilityName).AppendValue(value.Slot)
                .AppendValue(value.ChargesConsumed).AppendValue(value.OccurredAt).AppendValue(value.RoundTimeMs)
                .AppendValue(value.BuyPhase).AppendValue(value.Quality).AppendValue(value.PositionSource)
                .AppendValue(value.IsEstimatedPosition).AppendValue(value.Position?.X).AppendValue(value.Position?.Y)
                .AppendValue(value.Position?.Z).AppendValue(value.View?.X).AppendValue(value.View?.Y)
                .AppendValue(value.View?.Z).AppendValue(value.GridEventId).AppendValue(value.SequenceNumber)
                .AppendValue(value.EventIndex).AppendValue(value.SupplementSourceLine);
        });

    }

    internal DuckDBConnection OpenWriteConnection()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(options.Value.DatabasePath)!);
        return OpenConnection();
    }

    private static void Append<T>(DuckDBConnection connection, string table, IEnumerable<T> rows,
        CancellationToken token, Action<IDuckDBAppenderRow, T> write)
    {
        using var appender = connection.CreateAppender(table);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            appender.AppendRow(row, write);
        }
        appender.Close();
    }

    public DuckDBConnection? OpenReadConnection(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!File.Exists(options.Value.DatabasePath))
        {
            return null;
        }
        var connection = OpenConnection();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = CatalogProbe;
            if (command.ExecuteScalar() is true)
            {
                return connection;
            }
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        connection.Dispose();
        return null;
    }

    private DuckDBConnection OpenConnection()
    {
        var connection = new DuckDBConnection(new DuckDBConnectionStringBuilder
        {
            DataSource = options.Value.DatabasePath
        }.ConnectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
