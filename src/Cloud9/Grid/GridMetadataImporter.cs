using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal sealed class GridMetadataImporter(IOptions<GridOptions> options)
{
    private static readonly (string Name, string Columns)[] Tables =
    [
        ("teams", """
            title, team_id, name, other_names, series_count::INTEGER AS series_count,
            events, first_seen::TIMESTAMPTZ AS first_seen, last_seen::TIMESTAMPTZ AS last_seen
            """),
        ("players", """
            title, player_id, name, other_names, latest_team_id, latest_team_name, team_ids,
            series_count::INTEGER AS series_count, first_seen::TIMESTAMPTZ AS first_seen,
            last_seen::TIMESTAMPTZ AS last_seen
            """),
        ("games", """
            title, series_id, game_id, game_number::INTEGER AS game_number, map, patch,
            started_at::TIMESTAMPTZ AS started_at, finished::BOOLEAN AS finished, winner_team_id,
            team1_id, team1_name, team1_side, team1_score::INTEGER AS team1_score,
            team2_id, team2_name, team2_side, team2_score::INTEGER AS team2_score,
            session::INTEGER AS session, session_valid::BOOLEAN AS session_valid
            """),
        ("rosters", """
            title, series_id, game_id, game_number::INTEGER AS game_number, team_id, team_name,
            side, player_id, player_name, character_id, character_name, participation_status,
            session::INTEGER AS session
            """)
    ];

    public GridMetadataImportResult Import()
    {
        var settings = options.Value;
        var metadataDirectory = Path.Combine(settings.DataPath, "meta");
        var imports = Tables.Select(table => (
            table.Name,
            table.Columns,
            SourcePath: Path.Combine(metadataDirectory, $"{table.Name}.csv"))).ToArray();

        foreach (var import in imports)
        {
            if (!File.Exists(import.SourcePath))
            {
                throw new FileNotFoundException($"GRID metadata file not found: '{import.SourcePath}'.", import.SourcePath);
            }
        }

        var databaseDirectory = Path.GetDirectoryName(settings.DatabasePath)
            ?? throw new ArgumentException("Grid:DatabasePath must name a database file.");
        Directory.CreateDirectory(databaseDirectory);

        var connectionString = new DuckDBConnectionStringBuilder { DataSource = settings.DatabasePath };
        using var connection = new DuckDBConnection(connectionString.ConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        var counts = new Dictionary<string, long>();
        foreach (var import in imports)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                CREATE OR REPLACE TABLE {import.Name} AS
                SELECT {import.Columns}
                FROM read_csv($source, header = true, delim = ',', all_varchar = true)
                WHERE title = 'val'
                """;
            command.Parameters.Add(new DuckDBParameter("source", import.SourcePath));

            try
            {
                command.ExecuteNonQuery();
            }
            catch (DuckDBException exception)
            {
                throw new InvalidDataException($"Could not import '{import.SourcePath}': {exception.Message}", exception);
            }

            command.Parameters.Clear();
            command.CommandText = $"SELECT count(*) FROM {import.Name}";
            counts.Add(import.Name, (long)command.ExecuteScalar()!);
        }

        transaction.Commit();
        return new GridMetadataImportResult(settings.DatabasePath, counts);
    }
}

internal sealed record GridMetadataImportResult(string DatabasePath, IReadOnlyDictionary<string, long> RowCounts);
