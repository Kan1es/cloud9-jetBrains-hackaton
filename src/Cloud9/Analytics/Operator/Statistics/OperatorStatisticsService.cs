using System.Text.Json;
using Cloud9.Analytics.Operator.Tracking;
using Cloud9.Grid;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Analytics.Operator.Statistics;

internal sealed class OperatorStatisticsService(GridJsonlReader reader, GridRoundExtractor extractor, OperatorWeaponTracker tracker)
{
    public async Task<IReadOnlyList<OperatorPlayerStatistics>> AnalyzeAsync(string path, CancellationToken token = default,
        Func<GridExtractedRound, bool>? include = null)
    {
        var rounds = new List<GridExtractedRound>();
        await foreach (var round in extractor.ReadAsync(path, token))
        {
            if (round.SessionValid == true && round.Ended is not null && include?.Invoke(round) != false)
            {
                rounds.Add(round);
            }
        }
        if (rounds.Count == 0)
        {
            return [];
        }

        var possession = new Dictionary<(string SeriesId, int Session, string GameId, string RoundId), List<OperatorPossession>>();
        await foreach (var interval in tracker.ReadAsync(path, token))
        {
            var key = (interval.SeriesId, interval.Session, interval.GameId, interval.RoundId);
            if (!possession.TryGetValue(key, out var intervals))
            {
                possession.Add(key, intervals = []);
            }
            intervals.Add(interval);
        }

        var rosters = await ReadRostersAsync(path, rounds, token);
        var players = new Dictionary<string, PlayerEvidence>(StringComparer.Ordinal);
        foreach (var round in rounds)
        {
            token.ThrowIfCancellationRequested();
            var key = (round.SeriesId, round.Session, round.GameId, round.RoundId);
            var roster = rosters.GetValueOrDefault(key);
            var intervals = possession.GetValueOrDefault(key) ?? [];
            var kills = round.Kills.Where(kill => kill.Type == "player-killed-player").ToArray();
            var opening = round.LiveStarted is { } live
                ? kills.FirstOrDefault(kill => Compare(kill.Source.Cursor, live.Cursor) >= 0)
                : null;
            var openingKnown = opening?.Killer is not null && opening.Victim is not null;
            var participantIds = (roster?.Keys ?? Enumerable.Empty<string>())
                .Concat(intervals.Select(interval => interval.PlayerId))
                .Concat(kills.SelectMany(kill => new[] { kill.Killer?.Id, kill.Victim?.Id }).OfType<string>())
                .Distinct(StringComparer.Ordinal);

            foreach (var playerId in participantIds)
            {
                if (!players.TryGetValue(playerId, out var player))
                {
                    players.Add(playerId, player = new());
                }

                var held = intervals.Where(interval => interval.PlayerId == playerId).ToArray();
                var snapshot = roster?.GetValueOrDefault(playerId);
                bool? openingKill = openingKnown ? opening!.Killer!.Id == playerId : null;
                bool? openingDeath = openingKnown ? opening!.Victim!.Id == playerId : null;
                player.Rounds.Add(new(round.SeriesId, round.Session, round.GameId, round.RoundId, round.Map,
                    held.Length > 0, snapshot?.HasInventory == true, openingKill, openingDeath,
                    DuringPossession(openingKill, opening, held, died: false),
                    DuringPossession(openingDeath, opening, held, died: true), snapshot?.Economy));

                foreach (var kill in kills)
                {
                    var weaponKnown = kill.WeaponId is not null;
                    var isOperator = string.Equals(kill.WeaponId, "operator", StringComparison.OrdinalIgnoreCase);
                    if (kill.Killer?.Id == playerId)
                    {
                        player.EnemyKills++;
                        if (weaponKnown) player.KillsWithKnownWeapon++;
                        if (isOperator) player.ConfirmedKills.Add(new(round.SeriesId, round.Session, round.GameId, round.RoundId, kill));
                    }
                    if (kill.Victim?.Id == playerId)
                    {
                        player.EnemyDeaths++;
                        if (weaponKnown) player.DeathsWithKnownWeapon++;
                        if (isOperator) player.ConfirmedDeaths.Add(new(round.SeriesId, round.Session, round.GameId, round.RoundId, kill));
                    }
                }
            }
        }

        return [.. players.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry =>
            new OperatorPlayerStatistics(entry.Key, entry.Value.Rounds, entry.Value.ConfirmedKills, entry.Value.ConfirmedDeaths,
                entry.Value.EnemyKills, entry.Value.EnemyDeaths, entry.Value.KillsWithKnownWeapon, entry.Value.DeathsWithKnownWeapon))];
    }

    private async Task<Dictionary<(string SeriesId, int Session, string GameId, string RoundId),
        Dictionary<string, RosterEntry>>> ReadRostersAsync(string path, IReadOnlyList<GridExtractedRound> rounds,
        CancellationToken token)
    {
        var anchors = new Dictionary<(int Session, long SequenceNumber, int EventIndex), (GridExtractedRound Round, bool BuyEnd)>();
        foreach (var round in rounds)
        {
            AddAnchor(round.Started, round, buyEnd: false);
            if (round.LiveStarted is { } live) AddAnchor(live, round, buyEnd: true);
        }

        var result = new Dictionary<(string SeriesId, int Session, string GameId, string RoundId), Dictionary<string, RosterEntry>>();
        var session = 1;
        var ended = false;
        await foreach (var packet in reader.ReadAsync(path, token))
        {
            var sequence = Property(packet, "sequenceNumber").GetInt64();
            if (ended)
            {
                session++;
                ended = false;
            }

            var events = Property(packet, "events");
            for (var index = 0; index < events.GetArrayLength(); index++)
            {
                var item = events[index];
                ended = Text(item, "type") == "grid-ended-feed";
                if (!anchors.TryGetValue((session, sequence, index), out var anchor))
                {
                    continue;
                }

                var round = anchor.Round;
                var game = Items(Property(item, "seriesState"), "games").FirstOrDefault(entry => Text(entry, "id") == round.GameId);
                var key = (round.SeriesId, round.Session, round.GameId, round.RoundId);
                if (!result.TryGetValue(key, out var roster))
                {
                    result.Add(key, roster = new(StringComparer.Ordinal));
                }

                foreach (var player in Items(game, "teams").SelectMany(team => Items(team, "players")))
                {
                    if (Text(player, "id") is not { } id)
                    {
                        continue;
                    }

                    var previous = roster.GetValueOrDefault(id);
                    var hasInventory = Property(Property(player, "inventory"), "items").ValueKind == JsonValueKind.Array;
                    var economy = anchor.BuyEnd
                        ? new OperatorEconomy(Number(player, "money"), Number(player, "loadoutValue"), Number(player, "netWorth"))
                        : previous?.Economy;
                    roster[id] = new(hasInventory || previous?.HasInventory == true, economy);
                }
            }
        }
        return result;

        void AddAnchor(GridEventReference source, GridExtractedRound round, bool buyEnd) =>
            anchors[(source.Cursor.Session, source.Cursor.SequenceNumber, source.Cursor.EventIndex)] = (round, buyEnd);
    }

    private static bool? DuringPossession(bool? involved, GridKill? opening, OperatorPossession[] intervals, bool died)
    {
        if (involved != true)
        {
            return involved;
        }
        if (intervals.Length == 0)
        {
            return null;
        }
        var source = opening!.Source.Cursor;
        return intervals.Any(interval => Compare(source, interval.Start.Cursor) >= 0
            && (interval.End is not { } end || Compare(source, end.Cursor) < 0
                || (died && end == opening.Source && interval.EndReason == OperatorPossessionChange.Death)));
    }

    private static int Compare(GridEventCursor first, GridEventCursor second) =>
        (first.SequenceNumber, first.EventIndex).CompareTo((second.SequenceNumber, second.EventIndex));

    private static IEnumerable<JsonElement> Items(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private sealed record RosterEntry(bool HasInventory, OperatorEconomy? Economy);

    private sealed class PlayerEvidence
    {
        public List<OperatorRoundStatistics> Rounds { get; } = [];
        public List<OperatorWeaponEvent> ConfirmedKills { get; } = [];
        public List<OperatorWeaponEvent> ConfirmedDeaths { get; } = [];
        public int EnemyKills { get; set; }
        public int EnemyDeaths { get; set; }
        public int KillsWithKnownWeapon { get; set; }
        public int DeathsWithKnownWeapon { get; set; }
    }
}
