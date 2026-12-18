using System.Text.Json;
using DuckDB.NET.Data;
using Microsoft.Extensions.Options;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Grid;

internal sealed class GridAbilitySupplementImporter(GridJsonlReader reader, IOptions<GridOptions> options)
{
    private const string CreateTable = """
        CREATE TABLE IF NOT EXISTS ability_supplements (
            series_id VARCHAR NOT NULL,
            source_line BIGINT NOT NULL,
            game_id VARCHAR NOT NULL,
            grid_event_id VARCHAR,
            in_grid BOOLEAN NOT NULL,
            occurred_at TIMESTAMPTZ NOT NULL,
            player_id VARCHAR NOT NULL,
            ability VARCHAR,
            slot VARCHAR NOT NULL,
            charges_consumed INTEGER NOT NULL,
            quality VARCHAR NOT NULL,
            frame_before JSON,
            frame_after JSON,
            interpolated JSON,
            PRIMARY KEY (series_id, source_line),
            UNIQUE (series_id, grid_event_id),
            CHECK (in_grid = (grid_event_id IS NOT NULL))
        )
        """;

    private const string InsertCast = """
        INSERT INTO ability_supplements (
            series_id, source_line, game_id, grid_event_id, in_grid, occurred_at, player_id,
            ability, slot, charges_consumed, quality, frame_before, frame_after, interpolated
        ) VALUES (
            $series_id, $source_line, $game_id, $grid_event_id, $in_grid, $occurred_at::TIMESTAMPTZ, $player_id,
            $ability, $slot, $charges_consumed, $quality, $frame_before::JSON, $frame_after::JSON, $interpolated::JSON
        )
        """;

    public async Task<GridAbilitySupplementImportResult> ImportAsync(string path, CancellationToken cancellationToken = default,
        string? expectedSeriesId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var databasePath = options.Value.DatabasePath;
        var databaseDirectory = Path.GetDirectoryName(databasePath)
            ?? throw new ArgumentException("Grid:DatabasePath must name a database file.");
        Directory.CreateDirectory(databaseDirectory);
        using var connection = new DuckDBConnection(new DuckDBConnectionStringBuilder { DataSource = databasePath }.ConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var result = await ImportAsync(path, connection, transaction, cancellationToken, expectedSeriesId);
        cancellationToken.ThrowIfCancellationRequested();
        transaction.Commit();
        return result;
    }

    internal async Task<GridAbilitySupplementImportResult> ImportAsync(string path, DuckDBConnection connection,
        DuckDBTransaction transaction, CancellationToken cancellationToken, string? expectedSeriesId)
    {
        await using var rows = reader.ReadAsync(path, cancellationToken).GetAsyncEnumerator();
        if (!await rows.MoveNextAsync())
        {
            throw new InvalidDataException("The Ability Supplement file has no records.");
        }

        var seriesId = RequiredText(rows.Current, "series_id", 1);
        if (expectedSeriesId is not null && seriesId != expectedSeriesId)
        {
            throw new InvalidDataException("The Ability Supplement file belongs to a different GRID series.");
        }
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = CreateTable;
        command.ExecuteNonQuery();

        command.CommandText = "DELETE FROM ability_supplements WHERE series_id = $series_id";
        command.Parameters.Add(new DuckDBParameter("series_id", seriesId));
        command.ExecuteNonQuery();

        command.CommandText = InsertCast;
        foreach (var name in new[]
        {
            "source_line", "game_id", "grid_event_id", "in_grid", "occurred_at", "player_id", "ability", "slot",
            "charges_consumed", "quality", "frame_before", "frame_after", "interpolated"
        })
        {
            command.Parameters.Add(new DuckDBParameter { ParameterName = name });
        }
        command.Prepare();

        long line = 0;
        long linkedCasts = 0;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (InsertRow(command, rows.Current, seriesId, ++line))
            {
                linkedCasts++;
            }
        } while (await rows.MoveNextAsync());

        return new(options.Value.DatabasePath, seriesId, line, linkedCasts);
    }

    private static bool InsertRow(DuckDBCommand command, JsonElement row, string seriesId, long line)
    {
        if (RequiredText(row, "series_id", line) != seriesId)
        {
            throw new InvalidDataException($"Ability Supplement line {line} belongs to a different GRID series.");
        }

        var eventId = OptionalText(row, "grid_event_id", line);
        var inGrid = Property(row, "in_grid");
        if (inGrid.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || inGrid.GetBoolean() != (eventId is not null))
        {
            throw InvalidField("in_grid/grid_event_id", line);
        }

        var timestamp = Property(row, "occurred_at");
        if (timestamp.ValueKind != JsonValueKind.String || !timestamp.TryGetDateTimeOffset(out _))
        {
            throw InvalidField("occurred_at", line);
        }
        var charges = Property(row, "charges_consumed");
        if (charges.ValueKind != JsonValueKind.Number || !charges.TryGetInt32(out var consumed))
        {
            throw InvalidField("charges_consumed", line);
        }

        command.Parameters["source_line"].Value = line;
        command.Parameters["game_id"].Value = RequiredText(row, "game_id", line);
        command.Parameters["grid_event_id"].Value = (object?)eventId ?? DBNull.Value;
        command.Parameters["in_grid"].Value = inGrid.GetBoolean();
        command.Parameters["occurred_at"].Value = timestamp.GetString();
        command.Parameters["player_id"].Value = RequiredText(row, "player_id", line);
        command.Parameters["ability"].Value = (object?)OptionalText(row, "ability", line) ?? DBNull.Value;
        command.Parameters["slot"].Value = RequiredText(row, "slot", line);
        command.Parameters["charges_consumed"].Value = consumed;
        command.Parameters["quality"].Value = RequiredText(row, "quality", line);
        command.Parameters["frame_before"].Value = OptionalObject(row, "frame_before", line);
        command.Parameters["frame_after"].Value = OptionalObject(row, "frame_after", line);
        command.Parameters["interpolated"].Value = OptionalObject(row, "interpolated", line);

        try
        {
            command.ExecuteNonQuery();
        }
        catch (DuckDBException exception)
        {
            throw new InvalidDataException($"Could not insert Ability Supplement line {line}: {exception.Message}", exception);
        }

        return eventId is not null;
    }

    private static string RequiredText(JsonElement row, string field, long line) =>
        OptionalText(row, field, line) ?? throw InvalidField(field, line);

    private static string? OptionalText(JsonElement row, string field, long line)
    {
        var value = Property(row, field);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }
        var text = Text(row, field);
        return !string.IsNullOrWhiteSpace(text) ? text : throw InvalidField(field, line);
    }

    private static object OptionalObject(JsonElement row, string field, long line) => Property(row, field) switch
    {
        { ValueKind: JsonValueKind.Object } value => value.GetRawText(),
        { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => DBNull.Value,
        _ => throw InvalidField(field, line)
    };

    private static InvalidDataException InvalidField(string field, long line) =>
        new($"Invalid '{field}' on Ability Supplement line {line}.");
}

internal sealed record GridAbilitySupplementImportResult(
    string DatabasePath, string SeriesId, long Casts, long LinkedCasts);
