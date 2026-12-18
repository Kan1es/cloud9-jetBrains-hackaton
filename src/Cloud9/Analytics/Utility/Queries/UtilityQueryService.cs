using Cloud9.Infrastructure.DuckDB;
using Cloud9.Ingestion.Abilities;
using DuckDB.NET.Data;

namespace Cloud9.Analytics.Utility.Queries;

internal sealed class UtilityQueryService(UtilityStorage storage)
{
    private const string CastOrder = """
        ORDER BY occurred_at DESC, series_id, session, game_id,
            sequence_number DESC NULLS LAST, event_index DESC NULLS LAST, id
        """;
    private const string CastSelect = """
        SELECT id, series_id, session, game_id, round_id, round_number, map, team_id, player_id, player_name,
            agent, side, ability_id, ability_name, slot, charges_consumed, occurred_at, round_time_ms, buy_phase,
            quality, position_source, is_estimated_position, x, y, z, view_x, view_y, view_z,
            grid_event_id, sequence_number, event_index, supplement_source_line
        FROM utility_casts c
        """;

    public UtilityPage<UtilityCast> ListCasts(UtilityFilter filter, int limit, int offset, bool requireRound,
        CancellationToken token)
    {
        var rows = Read(command =>
        {
            AddPage(command, limit, offset);
            return $"""
                {CastSelect}
                WHERE {CastFilter(command, filter)} {(requireRound ? "AND c.round_id IS NOT NULL" : "")}
                {CastOrder} LIMIT $limit OFFSET $offset
                """;
        }, ReadCast, token);
        return Page(rows, limit, offset);
    }

    public IReadOnlyList<UtilityCast> ListClusteringCasts(UtilityFilter filter, CancellationToken token) =>
        Read(command => $"""
            {CastSelect}
            WHERE {CastFilter(command, filter)} AND c.map IS NOT NULL AND c.ability_id IS NOT NULL
                AND c.x IS NOT NULL AND c.y IS NOT NULL AND c.view_x IS NOT NULL AND c.view_y IS NOT NULL
            {CastOrder}
            """, ReadCast, token);

    public UtilityPage<UtilityRound> ListRounds(UtilityFilter filter, int limit, int offset, CancellationToken token)
    {
        var rows = Read(command =>
        {
            AddPage(command, limit, offset);
            return $"""
                SELECT r.series_id, r.session, r.game_id, r.round_id, r.round_number, r.map,
                    r.started_at, r.live_started_at, r.ended_at, r.winner_team_id
                FROM utility_rounds r WHERE {RoundFilter(command, filter)}
                ORDER BY r.started_at DESC, r.series_id, r.session, r.game_id, r.round_id
                LIMIT $limit OFFSET $offset
                """;
        }, row => new UtilityRound(row.GetString(0), row.GetInt32(1), row.GetString(2), row.GetString(3),
            Optional<int>(row, 4), Text(row, 5), row.GetFieldValue<DateTimeOffset>(6), Optional<DateTimeOffset>(row, 7),
            row.GetFieldValue<DateTimeOffset>(8), Text(row, 9)), token);
        return Page(rows, limit, offset);
    }

    public UtilityPage<UtilityAbility> ListAbilities(UtilityFilter filter, int limit, int offset, CancellationToken token)
    {
        var rows = Read(command =>
        {
            AddPage(command, limit, offset);
            return $"""
                SELECT c.ability_id, max(c.ability_name), c.agent, max(c.slot), count(*)
                FROM utility_casts c WHERE c.ability_id IS NOT NULL AND {CastFilter(command, filter)}
                GROUP BY c.ability_id, c.agent ORDER BY count(*) DESC, c.ability_id, c.agent
                LIMIT $limit OFFSET $offset
                """;
        }, row => new UtilityAbility(row.GetString(0), Text(row, 1), Text(row, 2), Text(row, 3), row.GetInt64(4)), token);
        return Page(rows, limit, offset);
    }

    public UtilityUsage GetUsage(UtilityFilter filter, CancellationToken token) =>
        Read(command => $"""
            WITH eligible AS (
                SELECT r.series_id, r.session, r.game_id, r.round_id FROM utility_rounds r
                WHERE {RoundFilter(command, filter)}
            ), usage AS (
                SELECT series_id, session, game_id, round_id, count(*) AS cast_count
                FROM utility_casts c JOIN eligible USING (series_id, session, game_id, round_id)
                WHERE {CastFilter(command, filter)}
                GROUP BY series_id, session, game_id, round_id
            )
            SELECT (SELECT count(*) FROM eligible), count(*), coalesce(sum(cast_count), 0)::BIGINT FROM usage
            """, row => new UtilityUsage(row.GetInt64(0), row.GetInt64(1), row.GetInt64(2)), token)
            .SingleOrDefault() ?? new(0, 0, 0);

    public IReadOnlyList<UtilityTimingBucket> ListTimings(UtilityFilter filter, int bucketMs, CancellationToken token) =>
        Read(command =>
        {
            command.Parameters.Add(new DuckDBParameter("bucket", bucketMs));
            return $"""
                WITH buckets AS (
                    SELECT floor(c.round_time_ms::DOUBLE / $bucket)::BIGINT * $bucket AS start_ms
                    FROM utility_casts c WHERE c.round_time_ms IS NOT NULL AND {CastFilter(command, filter)}
                )
                SELECT start_ms, start_ms + $bucket, count(*) FROM buckets GROUP BY start_ms ORDER BY start_ms
                """;
        }, row => new UtilityTimingBucket(row.GetInt64(0), row.GetInt64(1), row.GetInt64(2)), token);

    private List<T> Read<T>(Func<DuckDBCommand, string> sql, Func<DuckDBDataReader, T> map, CancellationToken token)
    {
        using var connection = storage.OpenReadConnection(token);
        if (connection is null)
        {
            return [];
        }
        using var command = connection.CreateCommand();
        command.CommandText = sql(command);
        token.ThrowIfCancellationRequested();
        using var cancellation = token.Register(command.Cancel);
        try
        {
            using var rows = command.ExecuteReader();
            var result = new List<T>();
            while (rows.Read())
            {
                token.ThrowIfCancellationRequested();
                result.Add(map(rows));
            }
            return result;
        }
        catch (DuckDBException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
    }

    private static string CastFilter(DuckDBCommand command, UtilityFilter filter) =>
        Conditions(command,
            ("c.series_id = ", filter.SeriesId), ("c.session = ", filter.Session), ("c.game_id = ", filter.GameId),
            ("c.round_id = ", filter.RoundId), ("lower(c.map) = ", filter.Map?.ToLowerInvariant()),
            ("c.team_id = ", filter.TeamId), ("c.player_id = ", filter.PlayerId),
            ("lower(c.agent) = ", filter.Agent?.ToLowerInvariant()), ("c.ability_id = ", filter.AbilityId),
            ("lower(c.side) = ", filter.Side?.ToLowerInvariant()), ("c.quality = ", filter.Quality),
            ("c.round_time_ms >= ", filter.FromMs), ("c.round_time_ms <= ", filter.ToMs),
            ("c.buy_phase = ", filter.BuyPhase), ("(c.x IS NOT NULL AND c.y IS NOT NULL) = ", filter.HasPosition));

    private static string RoundFilter(DuckDBCommand command, UtilityFilter filter)
    {
        var scope = Conditions(command,
            ("r.series_id = ", filter.SeriesId), ("r.session = ", filter.Session), ("r.game_id = ", filter.GameId),
            ("r.round_id = ", filter.RoundId), ("lower(r.map) = ", filter.Map?.ToLowerInvariant()));
        var players = Conditions(command, ("p.team_id = ", filter.TeamId), ("p.player_id = ", filter.PlayerId),
            ("lower(p.agent) = ", filter.Agent?.ToLowerInvariant()), ("lower(p.side) = ", filter.Side?.ToLowerInvariant()));
        if (filter.AbilityId is { } ability && filter.Agent is null)
        {
            var parameter = AddValue(command, ability);
            var agents = $"SELECT DISTINCT lower(agent) FROM utility_casts WHERE ability_id = {parameter} AND agent IS NOT NULL";
            players += $" AND (NOT EXISTS ({agents}) OR lower(p.agent) IN ({agents}))";
        }
        return players == "TRUE" ? scope : $"""
            {scope} AND EXISTS (
                SELECT 1 FROM utility_round_players p
                WHERE p.series_id = r.series_id AND p.session = r.session AND p.game_id = r.game_id
                    AND p.round_id = r.round_id AND {players}
            )
            """;
    }

    private static string Conditions(DuckDBCommand command, params (string Comparison, object? Value)[] terms) =>
        string.Join(" AND ", terms.Where(term => term.Value is not null)
            .Select(term => term.Comparison + AddValue(command, term.Value!)).Prepend("TRUE"));

    private static string AddValue(DuckDBCommand command, object value)
    {
        var name = $"filter{command.Parameters.Count}";
        command.Parameters.Add(new DuckDBParameter(name, value));
        return "$" + name;
    }

    private static void AddPage(DuckDBCommand command, int limit, int offset)
    {
        command.Parameters.Add(new DuckDBParameter("limit", limit + 1));
        command.Parameters.Add(new DuckDBParameter("offset", offset));
    }

    private static UtilityPage<T> Page<T>(List<T> rows, int limit, int offset)
    {
        var hasMore = rows.Count > limit;
        if (hasMore)
        {
            rows.RemoveAt(limit);
        }
        return new(rows, limit, offset, hasMore);
    }

    private static UtilityCast ReadCast(DuckDBDataReader row) => new(
        row.GetString(0), row.GetString(1), row.GetInt32(2), row.GetString(3), Text(row, 4), Optional<int>(row, 5),
        Text(row, 6), Text(row, 7), Text(row, 8), Text(row, 9), Text(row, 10), Text(row, 11), Text(row, 12),
        Text(row, 13), Text(row, 14), Optional<int>(row, 15), row.GetFieldValue<DateTimeOffset>(16),
        Optional<long>(row, 17), Optional<bool>(row, 18), row.GetString(19), row.GetString(20), row.GetBoolean(21),
        row.IsDBNull(22) ? null : new(row.GetDouble(22), row.GetDouble(23), Optional<double>(row, 24)),
        row.IsDBNull(25) ? null : new(row.GetDouble(25), row.GetDouble(26), row.GetDouble(27)),
        Text(row, 28), Optional<long>(row, 29), Optional<int>(row, 30), Optional<long>(row, 31));

    private static string? Text(DuckDBDataReader row, int ordinal) => row.IsDBNull(ordinal) ? null : row.GetString(ordinal);

    private static T? Optional<T>(DuckDBDataReader row, int ordinal) where T : struct =>
        row.IsDBNull(ordinal) ? null : row.GetFieldValue<T>(ordinal);
}
