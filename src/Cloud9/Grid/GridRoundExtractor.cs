using System.Runtime.CompilerServices;
using System.Text.Json;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Grid;

internal sealed class GridRoundExtractor(GridMatchReconstructor reconstructor)
{
    public async IAsyncEnumerable<GridExtractedRound> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        RoundExtraction? pending = null;
        await foreach (var item in reconstructor.ReadEventsAsync(path, cancellationToken))
        {
            var state = item.State;
            if (pending is not null && (state.EventType == "game-started-round" || !pending.Matches(state.Game, state.Round)))
            {
                yield return pending.Build();
                pending = null;
            }

            if (state.Game is not { } game || state.Round is not { } round)
            {
                continue;
            }

            var source = new GridEventReference(state.EventId, state.Cursor);
            pending ??= new(state.SeriesId, game, round, source);
            pending.Add(item, game, round, source);
            if (round.Phase == GridRoundPhase.Finished)
            {
                yield return pending.Build();
                pending = null;
            }
        }

        if (pending is not null)
        {
            yield return pending.Build();
        }
    }

    private sealed class RoundExtraction(
        string seriesId, GridGameState game, GridRoundState round, GridEventReference started)
    {
        private readonly List<GridKill> kills = [];
        private readonly List<GridAbilityCast> casts = [];
        private GridGameState currentGame = game;
        private GridRoundState currentRound = round;
        private GridEventReference? liveStarted;
        private GridEventReference? ended;

        public bool Matches(GridGameState? game, GridRoundState? round) =>
            currentGame.Id == game?.Id && currentRound.Id == round?.Id;

        public void Add(GridMatchEvent item, GridGameState game, GridRoundState round, GridEventReference source)
        {
            currentGame = game;
            currentRound = round;
            switch (item.State.EventType)
            {
                case "round-ended-freezetime" when item.State.ActorId == round.Id:
                    liveStarted ??= source;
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
                        item.State.TargetId ?? Text(ability, "id"), Text(ability, "name")));
                    break;
            }
        }

        public GridExtractedRound Build() => new(seriesId, currentGame.Id, currentGame.Map,
            currentRound.Id, currentRound.Number, started, liveStarted, ended, currentRound.WinnerTeamId,
            [.. kills], [.. casts]);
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
        return new(id, Text(state, "name") ?? player?.Name, Text(state, "teamId") ?? player?.TeamId,
            Text(Property(gameState, "character"), "name") ?? player?.Agent,
            position is { } sample ? new(sample.X, sample.Y) : null);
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
