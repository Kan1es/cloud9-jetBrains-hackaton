using System.Diagnostics;
using Cloud9.Infrastructure.DuckDB;
using DuckDB.NET.Data;
using Xunit.Abstractions;

namespace Cloud9.Tests;

public sealed class DuckDbCatalogProfileTests(ITestOutputHelper output)
{
    private const string PreviousProbe = """
        SELECT count(*) = 3 FROM information_schema.tables
        WHERE table_catalog = current_database() AND table_schema = 'main'
            AND table_name IN ('utility_rounds', 'utility_round_players', 'utility_casts')
        """;

    [Fact]
    public void ComparesCatalogProbesOnOneDatabase()
    {
        using var fixture = new GridFixture();
        var source = Environment.GetEnvironmentVariable("CLOUD9_PROFILE_DUCKDB");
        if (source is null)
        {
            new UtilityStorage(fixture.Options).ReplaceSeries(UtilityFixtures.Series(), default);
            source = fixture.Options.Value.DatabasePath;
        }
        using var connection = new DuckDBConnection(new DuckDBConnectionStringBuilder
        {
            DataSource = source, AccessMode = DuckDBAccessMode.ReadOnly
        }.ConnectionString);
        connection.Open();
        using var previous = connection.CreateCommand();
        previous.CommandText = PreviousProbe;
        using var current = connection.CreateCommand();
        current.CommandText = UtilityStorage.CatalogProbe;
        Assert.Equal(true, previous.ExecuteScalar());
        Assert.Equal(previous.ExecuteScalar(), current.ExecuteScalar());
        if (Environment.GetEnvironmentVariable("CLOUD9_PROFILE_DUCKDB") is null) return;

        const int runs = 100;
        for (var index = 0; index < 10; index++)
        {
            previous.ExecuteScalar();
            current.ExecuteScalar();
        }
        var before = new Stopwatch();
        var after = new Stopwatch();
        for (var index = 0; index < runs; index++)
        {
            Measure(previous, before);
            Measure(current, after);
        }
        output.WriteLine($"Mean of {runs} runs on the same connection: information_schema {before.Elapsed.TotalMilliseconds / runs:F3} ms; "
            + $"duckdb_tables() {after.Elapsed.TotalMilliseconds / runs:F3} ms.");

        static void Measure(DuckDBCommand query, Stopwatch clock)
        {
            clock.Start();
            query.ExecuteScalar();
            clock.Stop();
        }
    }
}
