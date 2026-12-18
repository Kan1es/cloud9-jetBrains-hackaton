using System.Runtime.CompilerServices;
using System.Text.Json;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Grid;

internal sealed class GridRoundExtractor(GridMatchReconstructor reconstructor)
{
    public async IAsyncEnumerable<GridExtractedRound> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default, string? expectedSeriesId = null)
    {
        RoundExtraction? pending = null;
        var rounds = new List<RoundExtraction>();
        var reversed = new HashSet<string>(StringComparer.Ordinal);
        var feedEnded = false;
        await foreach (var item in reconstructor.ReadEventsAsync(path, cancellationToken))
        {
            var state = item.State;
            if (expectedSeriesId is not null && state.SeriesId != expectedSeriesId)
            {
                throw new InvalidDataException("The event file belongs to a different GRID series.");
            }
            feedEnded = state.SessionResult is not null;
            if (state.ReversedEventId is { } reversedId)
            {
                reversed.Add(reversedId);
            }
            if (state.EventType == "series-!started-game")
            {
                rounds.RemoveAll(round => round.GameId == state.TargetId);
                pending = pending?.GameId == state.TargetId ? null : pending;
                continue;
            }
            if (state.EventType == "game-!started-round")
            {
                rounds.RemoveAll(round => round.GameId == state.ActorId && round.RoundId == state.TargetId);
                pending = pending is not null && pending.GameId == state.ActorId && pending.RoundId == state.TargetId
                    ? null : pending;
                continue;
            }
            if (state.SessionResult is { } result)
            {
                foreach (var completed in rounds)
                {
                    yield return completed.Build(reversed, result.Valid, result.Finished);
                }
                rounds.Clear();
                reversed.Clear();
                pending = null;
                continue;
            }

            if (state.EventType == "game-!ended-round")
            {
                pending = rounds.LastOrDefault(round => round.GameId == state.ActorId && round.RoundId == state.TargetId);
                continue;
            }
            if (pending is not null && (state.EventType == "game-started-round" || !pending.Matches(state.Game, state.Round)))
            {
                pending = null;
            }

            if (state.Game is not { } game || state.Round is not { } round)
            {
                continue;
            }

            var source = new GridEventReference(state.EventId, state.Cursor);
            if (pending is null)
            {
                pending = new(state.SeriesId, game, round, source);
                rounds.Add(pending);
            }
            pending.Add(item, game, round, source);
            if (round.Phase == GridRoundPhase.Finished)
            {
                pending = null;
            }
        }

        if (expectedSeriesId is not null && !feedEnded)
        {
            throw new InvalidDataException("The last GRID session did not end. The previous analytics import has been preserved.");
        }

        foreach (var round in rounds)
        {
            yield return round.Build(reversed, null, false);
        }
    }

    private sealed class RoundExtraction(
        string seriesId, GridGameState game, GridRoundState round, GridEventReference started)
    {
        private readonly List<GridKill> kills = [];
        private readonly List<GridAbilityCast> casts = [];
        private GridGameState currentGame = game;
        private GridRoundState currentRound = round;
        private readonly List<GridEventReference> liveStarts = [];
        private GridEventReference? ended;

        public string GameId => currentGame.Id;
        public string RoundId => currentRound.Id;

        public bool Matches(GridGameState? game, GridRoundState? round) =>
            currentGame.Id == game?.Id && currentRound.Id == round?.Id;

        public void Add(GridMatchEvent item, GridGameState game, GridRoundState round, GridEventReference source)
        {
            currentGame = game;
            currentRound = round;
            switch (item.State.EventType)
            {
                case "round-ended-freezetime" when item.State.ActorId == round.Id:
                    liveStarts.Add(source);
                    break;
                case "game-ended-round" when round.Phase == GridRoundPhase.Finished:
                    ended = source;
                    break;
                case "player-killed-player":
                case "player-teamkilled-player":
                case "player-selfkilled-player":
                    kills.Add(ReadKill(item, game, source));
                    break;
                case "player-used-ability":
                    var ability = Property(item.Target, "state");
                    casts.Add(new(source, ReadPlayer(item.Actor, game),
                        item.State.TargetId ?? Text(ability, "id"), Text(ability, "name"), round.Phase));
                    break;
            }
        }

        public GridExtractedRound Build(HashSet<string> reversed, bool? sessionValid, bool sessionFinished) => new(
            seriesId, GameId, currentGame.Map, RoundId, currentRound.Number, started,
            liveStarts.Where(source => !reversed.Contains(source.Id)).Select(source => (GridEventReference?)source).FirstOrDefault(),
            ended is { } end && !reversed.Contains(end.Id) ? end : null, currentRound.WinnerTeamId,
            [.. kills.Where(kill => !reversed.Contains(kill.Source.Id))],
            [.. casts.Where(cast => !reversed.Contains(cast.Source.Id))], started.Cursor.Session, sessionValid, sessionFinished,
            [.. currentGame.Players.Values.OrderBy(player => player.Id, StringComparer.Ordinal).Select(player =>
                new GridRoundPlayer(player.Id, player.Name, player.TeamId,
                    player.TeamId is { } team ? currentGame.Teams.GetValueOrDefault(team)?.Side : null, player.Agent))]);
    }

    private static GridKill ReadKill(GridMatchEvent item, GridGameState game, GridEventReference source)
    {
        var type = item.State.EventType;
        var killer = ReadPlayer(item.Actor, game);
        var victim = ReadPlayer(item.Target, game);
        if (type == "player-selfkilled-player")
        {
            return new(source, type, killer, victim ?? killer, null);
        }

        var delta = Property(Property(item.Actor, "stateDelta"), "game");
        var weaponCounts = Property(delta, type == "player-teamkilled-player" ? "weaponTeamKills" : "weaponKills");
        return new(source, type, killer, victim, ReadWeaponId(weaponCounts));
    }

    private static GridEventPlayer? ReadPlayer(JsonElement entity, GridGameState game)
    {
        var state = Property(entity, "state");
        var id = Text(entity, "id") ?? Text(state, "id");
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var player = game.Players.GetValueOrDefault(id);
        var gameState = Property(state, "game");
        var position = Position(gameState);
        var teamId = Text(state, "teamId") ?? player?.TeamId;
        return new(id, Text(state, "name") ?? player?.Name, teamId,
            Text(Property(gameState, "character"), "name") ?? player?.Agent,
            position is { } sample ? new(sample.X, sample.Y) : null,
            Text(state, "side") ?? (teamId is null ? null : game.Teams.GetValueOrDefault(teamId)?.Side));
    }

    private static string? ReadWeaponId(JsonElement counts)
    {
        if (counts.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? weaponId = null;
        foreach (var count in counts.EnumerateObject())
        {
            if (count.Value.ValueKind != JsonValueKind.Number || !count.Value.TryGetDouble(out var amount) || amount <= 0)
            {
                continue;
            }
            if (weaponId is not null || amount != 1)
            {
                return null;
            }
            weaponId = count.Name;
        }
        return weaponId;
    }
}
