using System.Runtime.CompilerServices;
using Cloud9.Grid;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Analytics.Strategies.Features;

internal sealed class RoundFeatureExtractor(GridRoundExtractor extractor, GridMatchReconstructor reconstructor)
{
    public async IAsyncEnumerable<RoundFeatures> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken token = default, bool includeStrategyPositions = false)
    {
        var rounds = new List<GridExtractedRound>();
        await foreach (var round in extractor.ReadAsync(path, token))
        {
            if (round.SessionValid != false)
            {
                rounds.Add(round);
            }
        }
        if (rounds.Count == 0)
        {
            yield break;
        }

        var anchors = new HashSet<GridEventReference>();
        foreach (var round in rounds)
        {
            anchors.Add(round.Started);
            if (round.LiveStarted is { } live) anchors.Add(live);
            if (round.Ended is { } end) anchors.Add(end);
        }
        var states = new Dictionary<GridEventReference, RoundStateFeatures>();
        var plants = new Dictionary<(int Session, string Game, string Round), List<RoundPlant>>();
        var positions = new Dictionary<(int Session, string Game, string Round), List<RoundPositionObservation>>();
        var reverted = new HashSet<(int Session, string EventId)>();
        await foreach (var item in reconstructor.ReadEventsAsync(path, token))
        {
            var state = item.State;
            if (state.ReversedEventId is { } reversed) reverted.Add((state.Cursor.Session, reversed));
            if (state.Game is not { } game || state.Round is not { } round)
            {
                continue;
            }

            var source = new GridEventReference(state.EventId, state.Cursor);
            if (anchors.Contains(source))
            {
                states[source] = Snapshot(source, game, round);
            }
            if (includeStrategyPositions && round.Phase == GridRoundPhase.Live && round.Spike == GridSpikeStatus.NotPlanted)
            {
                var key = (state.Cursor.Session, game.Id, round.Id);
                foreach (var player in game.Players.Values)
                {
                    if (player.TeamId is not { } team || player.Alive == false
                        || player.LastKnownPosition is not { } point || point.LastChangedAt != source.Cursor)
                    {
                        continue;
                    }
                    if (!positions.TryGetValue(key, out var observations)) positions.Add(key, observations = []);
                    observations.Add(new(source, player.Id, team, new(point.X, point.Y)));
                }
            }
            if (state.EventType is "player-completed-plantBomb" or "team-completed-plantBomb")
            {
                var key = (state.Cursor.Session, game.Id, round.Id);
                if (!plants.TryGetValue(key, out var events)) plants.Add(key, events = []);
                var player = state.EventType == "player-completed-plantBomb" ? state.ActorId : null;
                var team = player is null ? state.ActorId : game.Players.GetValueOrDefault(player)?.TeamId;
                var actorState = Property(item.Actor, "state");
                var point = player is null ? null : Position(Property(actorState, "round")) ?? Position(Property(actorState, "game"));
                events.Add(new(source, null, player, team, point is { } xy ? new(xy.X, xy.Y) : null));
            }
        }

        foreach (var round in rounds)
        {
            token.ThrowIfCancellationRequested();
            var live = round.LiveStarted?.Cursor;
            var candidates = plants.GetValueOrDefault((round.Session, round.GameId, round.RoundId)) ?? [];
            var plant = candidates.FirstOrDefault(candidate =>
                Compare(candidate.Source.Cursor, round.Started.Cursor) >= 0
                && (round.Ended is not { } end || Compare(candidate.Source.Cursor, end.Cursor) < 0)
                && !reverted.Contains((round.Session, candidate.Source.Id)));
            var features = new RoundFeatures(round, round.Ended is { } ending ? Time(ending.Cursor, live) : null,
                states.GetValueOrDefault(round.Started),
                round.LiveStarted is { } start ? states.GetValueOrDefault(start) : null,
                round.Ended is { } finish ? states.GetValueOrDefault(finish) : null,
                [.. round.Kills.Select(kill => new TimedRoundKill(kill, Time(kill.Source.Cursor, live), IsLive(kill.Source.Cursor, live)))],
                [.. round.Casts.Select(cast => new TimedRoundCast(cast, Time(cast.Source.Cursor, live), IsLive(cast.Source.Cursor, live)))],
                plant is null ? null : plant with { RoundTimeMs = Time(plant.Source.Cursor, live) });
            if (live is { } liveCursor && plant is not null
                && positions.TryGetValue((round.Session, round.GameId, round.RoundId), out var observations))
            {
                features = features with
                {
                    StrategyPositions = [.. observations.Where(sample => Compare(sample.Source.Cursor, liveCursor) >= 0
                        && Compare(sample.Source.Cursor, plant.Source.Cursor) < 0
                        && !reverted.Contains((round.Session, sample.Source.Id)))]
                };
            }
            yield return features;
        }
    }

    private static RoundStateFeatures Snapshot(GridEventReference source, GridGameState game, GridRoundState round) =>
        new(source, round.Phase, round.Spike,
            [.. game.Teams.Values.OrderBy(team => team.Id, StringComparer.Ordinal)
                .Select(team => new RoundTeamFeatures(team.Id, team.Side, team.Score))],
            [.. game.Players.Values.OrderBy(player => player.Id, StringComparer.Ordinal)
                .Select(player => new RoundPlayerFeatures(player.Id, player.TeamId, player.Agent, player.Alive, player.Health,
                    player.LastKnownPosition))]);

    private static long? Time(GridEventCursor cursor, GridEventCursor? live) => live is { } start
        ? (long)(cursor.OccurredAt - start.OccurredAt).TotalMilliseconds : null;

    private static bool? IsLive(GridEventCursor cursor, GridEventCursor? live) =>
        live is { } start ? Compare(cursor, start) >= 0 : null;

    private static int Compare(GridEventCursor first, GridEventCursor second) =>
        (first.SequenceNumber, first.EventIndex).CompareTo((second.SequenceNumber, second.EventIndex));
}
