using System.Runtime.CompilerServices;
using Cloud9.Analytics.Strategies.Features;
using Cloud9.Grid;

namespace Cloud9.Analytics.Players.Advanced;

internal sealed record TradeEvent(GridEventReference Death, GridEventReference Retaliation, string TradedPlayerId,
    string TraderId, string OpponentId, long LatencyMs);

internal sealed record ClutchOpportunity(GridEventReference Source, string PlayerId, string TeamId, int OpponentsAlive,
    bool? Success);

internal sealed record RoundTradeClutchMetrics(string SeriesId, int Session, string GameId, string RoundId, string? Map,
    bool HasRoundClock, int TradeEligibleDeaths, IReadOnlyList<TradeEvent> Trades,
    bool HasClutchBaseline, IReadOnlyList<ClutchOpportunity> Clutches);

internal sealed class TradeClutchService(RoundFeatureExtractor extractor, GridMatchReconstructor reconstructor)
{
    public const int DefaultTradeWindowMs = 5000;

    public async IAsyncEnumerable<RoundTradeClutchMetrics> ReadAsync(string path, int tradeWindowMs = DefaultTradeWindowMs,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tradeWindowMs);
        var rounds = new List<RoundFeatures>();
        await foreach (var round in extractor.ReadAsync(path, token))
        {
            if (round.Round.SessionValid == true && round.Round.Ended is not null)
            {
                rounds.Add(round);
            }
        }

        var trackers = new Dictionary<(int Session, string GameId, string RoundId), ClutchTracker>();
        foreach (var round in rounds)
        {
            if (round.AtLiveStart is { } live && ClutchTracker.Create(round, live) is { } tracker)
            {
                trackers.Add(Key(round.Round), tracker);
            }
        }
        if (trackers.Count > 0)
        {
            await foreach (var state in reconstructor.ReadAsync(path, token))
            {
                if (state.Game is { } game && state.Round is { } round
                    && trackers.TryGetValue((state.Cursor.Session, game.Id, round.Id), out var tracker))
                {
                    tracker.Observe(state, game);
                }
            }
        }

        foreach (var features in rounds)
        {
            token.ThrowIfCancellationRequested();
            var round = features.Round;
            var trades = FindTrades(features, tradeWindowMs, out var eligible);
            var tracker = trackers.GetValueOrDefault(Key(round));
            yield return new(round.SeriesId, round.Session, round.GameId, round.RoundId, round.Map, round.LiveStarted is not null,
                eligible, trades, tracker is not null, tracker?.Build() ?? []);
        }
    }

    private static IReadOnlyList<TradeEvent> FindTrades(RoundFeatures features, int windowMs, out int eligible)
    {
        var teams = (features.AtLiveStart?.Players ?? []).Concat(features.AtStart?.Players ?? [])
            .Concat(features.AtEnd?.Players ?? []).Where(player => player.TeamId is not null)
            .ToLookup(player => player.PlayerId, StringComparer.Ordinal);
        var pending = new List<EnemyKill>();
        var trades = new List<TradeEvent>();
        eligible = 0;
        foreach (var timed in features.Kills)
        {
            var kill = timed.Event;
            if (timed.AfterFreezeTime != true || kill.Type != "player-killed-player"
                || kill.Killer is not { } killer || kill.Victim is not { } victim
                || Team(killer) is not { } killerTeam || Team(victim) is not { } victimTeam || killerTeam == victimTeam)
            {
                continue;
            }

            var current = new EnemyKill(kill.Source, killer.Id, victim.Id, killerTeam, victimTeam);
            eligible++;
            var index = pending.FindLastIndex(previous => previous.KillerId == current.VictimId
                && previous.VictimTeam == current.KillerTeam && previous.VictimId != current.KillerId
                && Latency(previous.Source, current.Source) >= 0
                && Latency(previous.Source, current.Source) <= windowMs);
            if (index >= 0)
            {
                var previous = pending[index];
                trades.Add(new(previous.Source, current.Source, previous.VictimId, current.KillerId,
                    previous.KillerId, (long)Latency(previous.Source, current.Source)));
                pending.RemoveAt(index);
            }
            pending.Add(current);
        }
        return trades;

        string? Team(GridEventPlayer player) => player.TeamId ?? teams[player.Id].FirstOrDefault()?.TeamId;
    }

    private static double Latency(GridEventReference first, GridEventReference second) =>
        (second.Cursor.OccurredAt - first.Cursor.OccurredAt).TotalMilliseconds;

    private static (int Session, string GameId, string RoundId) Key(GridExtractedRound round) =>
        (round.Session, round.GameId, round.RoundId);

    private static int Compare(GridEventCursor first, GridEventCursor second) =>
        (first.SequenceNumber, first.EventIndex).CompareTo((second.SequenceNumber, second.EventIndex));

    private sealed record EnemyKill(GridEventReference Source, string KillerId, string VictimId, string KillerTeam, string VictimTeam);

    private sealed class ClutchTracker(GridExtractedRound round, RoundStateFeatures live,
        ILookup<string, RoundPlayerFeatures> teams)
    {
        private readonly Dictionary<string, bool> latest = live.Players.ToDictionary(player => player.PlayerId, player => player.Alive!.Value);
        private readonly List<(GridEventReference Source, List<KeyValuePair<string, bool>> Changes)> frames = [];
        private readonly HashSet<string> reverted = new(StringComparer.Ordinal);

        public static ClutchTracker? Create(RoundFeatures round, RoundStateFeatures live)
        {
            if (live.Players.Any(player => player.TeamId is null || player.Alive is null))
            {
                return null;
            }
            var teams = live.Players.OrderBy(player => player.TeamId, StringComparer.Ordinal)
                .ToLookup(player => player.TeamId!, StringComparer.Ordinal);
            return teams.Count == 2 ? new(round.Round, live, teams) : null;
        }

        public void Observe(GridMatchState state, GridGameState game)
        {
            if (state.ReversedEventId is { } reversed) reverted.Add(reversed);
            if (Compare(state.Cursor, live.Source.Cursor) <= 0
                || state.Round?.Phase is GridRoundPhase.PostRound or GridRoundPhase.Finished
                || (round.Ended is { } end && Compare(state.Cursor, end.Cursor) >= 0))
            {
                return;
            }
            var changes = new List<KeyValuePair<string, bool>>();
            foreach (var player in game.Players.Values)
            {
                if (player.Alive is { } alive && latest.TryGetValue(player.Id, out var previous) && previous != alive)
                {
                    latest[player.Id] = alive;
                    changes.Add(new(player.Id, alive));
                }
            }
            if (changes.Count > 0 && !state.EventType.Contains("-!", StringComparison.Ordinal))
            {
                frames.Add((new(state.EventId, state.Cursor), changes));
            }
        }

        public IReadOnlyList<ClutchOpportunity> Build()
        {
            var opportunities = new Dictionary<string, ClutchOpportunity>(StringComparer.Ordinal);
            var alive = live.Players.Where(player => player.Alive == true).Select(player => player.PlayerId)
                .ToHashSet(StringComparer.Ordinal);
            Record(live.Source);
            foreach (var (source, changes) in frames)
            {
                if (reverted.Contains(source.Id))
                {
                    continue;
                }
                foreach (var (player, isAlive) in changes)
                {
                    if (isAlive) alive.Add(player);
                    else alive.Remove(player);
                }
                Record(source);
            }
            return [.. opportunities.Values];

            void Record(GridEventReference source)
            {
                foreach (var team in teams)
                {
                    var survivors = team.Where(player => alive.Contains(player.PlayerId)).Take(2).ToArray();
                    var enemies = alive.Count - survivors.Length;
                    if (survivors.Length == 1 && enemies > 0)
                    {
                        var player = survivors[0].PlayerId;
                        bool? success = round.WinnerTeamId is { } winner && teams.Contains(winner) ? team.Key == winner : null;
                        opportunities.TryAdd(player, new(source, player, team.Key, enemies, success));
                    }
                }
            }
        }
    }
}
