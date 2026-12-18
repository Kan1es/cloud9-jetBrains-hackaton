using Cloud9.Infrastructure.DuckDB;

namespace Cloud9.Tests;

public sealed class UtilityStorageTests
{
    [Fact]
    public void ReimportReplacesRowsAndSupportsMapAndTeamQueries()
    {
        using var fixture = new GridFixture();
        var storage = new UtilityStorage(fixture.Options);
        var series = UtilityFixtures.Series();
        storage.ReplaceSeries(series, default);
        storage.ReplaceSeries(series, default);
        using var db = storage.OpenReadConnection(default)!;
        using var command = db.CreateCommand();
        command.CommandText = "SELECT count(*) FROM utility_casts WHERE map = 'ascent' AND team_id = 'a'";
        Assert.Equal(2L, command.ExecuteScalar());
        command.CommandText = "SELECT count(*) FROM utility_rounds";
        Assert.Equal(2L, command.ExecuteScalar());
    }
}
