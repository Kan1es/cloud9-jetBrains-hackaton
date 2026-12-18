using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Grid;

internal sealed class GridMatchReconstructor(GridJsonlReader reader)
{
    public async IAsyncEnumerable<GridMatchState> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var item in ReadEventsAsync(path, cancellationToken))
        {
            yield return item.State;
        }
    }

    public async IAsyncEnumerable<GridMatchEvent> ReadEventsAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var match = new Match();
        string? seriesId = null;
        long previousSequence = 0;
        var isValorant = false;
        var session = 1;
        var feedEnded = false;
        var document = new GridSeriesDocument();
        var eventsByKey = new Dictionary<(string Type, string? Actor, string? Target, string? Game),
            List<(string EventId, string? CorrelationId)>>();

        await foreach (var packet in reader.ReadAsync(path, cancellationToken))
        {
            var sequence = Property(packet, "sequenceNumber");
            var timestamp = Property(packet, "occurredAt");
            var events = Property(packet, "events");
            var packetSeries = Text(packet, "seriesId");
            if (sequence.ValueKind != JsonValueKind.Number || !sequence.TryGetInt64(out var number)
                || number < 1 || timestamp.ValueKind != JsonValueKind.String
                || !timestamp.TryGetDateTimeOffset(out var occurredAt) || events.ValueKind != JsonValueKind.Array
                || string.IsNullOrEmpty(packetSeries) || (seriesId is not null && packetSeries != seriesId))
            {
                throw new InvalidDataException($"Invalid GRID series packet after sequence {previousSequence}.");
            }

            if (feedEnded)
            {
                if (number != 1 || events.GetArrayLength() == 0 || Text(events[0], "type") != "grid-started-feed")
                {
                    throw new InvalidDataException("A new GRID session must begin with grid-started-feed at sequence 1.");
                }

                session++;
                match = new Match();
                document = new GridSeriesDocument();
                eventsByKey.Clear();
                previousSequence = 0;
                feedEnded = false;
            }
            if (number <= previousSequence)
            {
                throw new InvalidDataException($"Out-of-order GRID sequence {number} in session {session}.");
            }

            seriesId = packetSeries;
            previousSequence = number;
            var correlationId = Text(packet, "correlationId");
            var eventIndex = 0;
            foreach (var item in events.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var cursor = new GridEventCursor(number, eventIndex++, occurredAt, session);
                var id = Text(item, "id");
                var type = Text(item, "type");
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(type))
                {
                    throw new InvalidDataException($"Missing event ID or type at sequence {number}, index {cursor.EventIndex}.");
                }

                var actor = Property(item, "actor");
                var target = Property(item, "target");
                var series = Property(item, "seriesState");
                if (series.ValueKind != JsonValueKind.Object)
                {
                    series = Text(actor, "type") == "series" ? Property(actor, "state")
                        : Text(target, "type") == "series" ? Property(target, "state")
                        : default;
                }

                if (Text(Property(series, "title"), "nameShortened") is { } title)
                {
                    if (!title.Equals("val", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException($"Expected a VALORANT GRID series, found '{title}'.");
                    }

                    isValorant = true;
                }

                if (!isValorant)
                {
                    continue;
                }

                var actorId = Text(actor, "id");
                var targetId = Text(target, "id");
                var reversalIndex = type.IndexOf("-!", StringComparison.Ordinal);
                var gameId = Text(actor, "type") == "game" ? actorId
                    : Text(target, "type") == "game" ? targetId : match.Game?.Id ?? match.LastClosedGameId;
                var key = (reversalIndex < 0 ? type : type.Remove(reversalIndex + 1, 1), actorId, targetId, gameId);
                string? reversed = null;
                if (reversalIndex < 0)
                {
                    if (!eventsByKey.TryGetValue(key, out var history))
                    {
                        eventsByKey.Add(key, history = []);
                    }
                    history.Add((id, correlationId));
                }
                else if (eventsByKey.TryGetValue(key, out var history) && history.Count > 0)
                {
                    var index = correlationId is null ? -1 : history.FindLastIndex(entry => entry.CorrelationId == correlationId);
                    if (index < 0)
                    {
                        index = history.Count - 1;
                    }
                    reversed = history[index].EventId;
                    history.RemoveAt(index);
                }

                document.Apply(series, Property(item, "seriesStateDelta"), Boolean(item, "includesFullState") == true);
                if (type == "series-!started-game" && targetId is not null)
                {
                    document.RemoveGame(targetId);
                }
                if (type == "game-!started-round" && actorId is not null && targetId is not null)
                {
                    document.RemoveRound(actorId, targetId);
                }

                match.Apply(type, actor, target, series, cursor);
                feedEnded = type == "grid-ended-feed";
                var state = new GridMatchState(seriesId, match.Finished, match.Teams, cursor,
                    id, type, actorId, targetId, match.Game, match.Round, reversed,
                    feedEnded ? document.Finish(feedEnded: true) : null);
                yield return new GridMatchEvent(state, actor, target);
                match.CloseEndedScopes(type, targetId);
            }
        }

        if (!isValorant)
        {
            throw new InvalidDataException("The GRID stream does not identify a VALORANT series.");
        }
    }

    private sealed class Match
    {
        private GridGameState? lastClosedGame;
        private GridRoundState? lastClosedRound;

        public bool Finished { get; private set; }
        public ImmutableDictionary<string, GridTeamState> Teams { get; private set; } =
            ImmutableDictionary<string, GridTeamState>.Empty;
        public GridGameState? Game { get; private set; }
        public GridRoundState? Round { get; private set; }
        public string? LastClosedGameId => lastClosedGame?.Id;

        public void Apply(string type, JsonElement actor, JsonElement target, JsonElement series, GridEventCursor cursor)
        {
            Finished = type == "tournament-ended-series" || (Boolean(series, "finished") ?? Finished);
            foreach (var team in Items(series, "teams"))
            {
                Teams = MergeTeam(Teams, Text(team, "id"), team);
            }

            var actorId = Text(actor, "id");
            var targetId = Text(target, "id");
            var actorState = Property(actor, "state");
            var targetState = Property(target, "state");
            if (type == "team-won-series" && actorId is not null)
            {
                Teams = MergeTeam(Teams, actorId, Property(actorState, "series"), Text(actorState, "name"), won: true);
            }

            if (type == "series-started-game")
            {
                Game = new(RequiredId(targetId, type));
                Round = null;
                lastClosedRound = null;
            }
            else if (type == "game-started-round")
            {
                var gameId = RequiredId(actorId, type);
                Game = Game is { } current && current.Id == gameId ? ResetRound(current) : new(gameId);
                Round = new(RequiredId(targetId, type), Integer(targetState, "sequenceNumber"));
            }
            else if (type == "series-!ended-game" && Game is null && lastClosedGame is { } closed && closed.Id == targetId)
            {
                Game = closed with { Finished = false };
            }
            else if (type == "game-!ended-round" && Round is null && Game?.Id == actorId
                && lastClosedRound is { } ended && ended.Id == targetId)
            {
                Round = ended with { Phase = ended.WinnerTeamId is null ? GridRoundPhase.Live : GridRoundPhase.PostRound };
            }

            if (Game is not { } game)
            {
                return;
            }

            // Participant state.game and state.round are scoped stats for that participant; their IDs are participant IDs.
            if (Text(actor, "type") == "game" && actorId == game.Id)
            {
                game = MergeGame(game, actorState, cursor);
            }
            if (Text(target, "type") == "game" && targetId == game.Id)
            {
                game = MergeGame(game, targetState, cursor);
            }

            var gameState = FindById(series, "games", game.Id);
            game = MergeGame(game, gameState, cursor);
            game = MergeParticipant(game, actor, cursor);
            game = MergeParticipant(game, target, cursor);

            if (Round is { } round)
            {
                var segment = FindById(gameState, "segments", round.Id);
                (game, round) = MergeRound(game, round, segment, cursor);
                if (Text(target, "type") == "round" && targetId == round.Id)
                {
                    (game, round) = MergeRound(game, round, targetState, cursor);
                }

                Round = type switch
                {
                    "round-ended-freezetime" when actorId == round.Id => round with { Phase = GridRoundPhase.Live },
                    "round-!ended-freezetime" when actorId == round.Id => round with { Phase = GridRoundPhase.FreezeTime },
                    "team-won-round" when targetId == round.Id => round with
                    {
                        Phase = GridRoundPhase.PostRound,
                        WinnerTeamId = actorId ?? round.WinnerTeamId
                    },
                    "game-ended-round" when actorId == game.Id && targetId == round.Id =>
                        round with { Phase = GridRoundPhase.Finished },
                    "team-!won-round" when targetId == round.Id =>
                        round with { Phase = GridRoundPhase.Live, WinnerTeamId = null },
                    "player-completed-plantBomb" or "team-completed-plantBomb" when round.Spike == GridSpikeStatus.NotPlanted =>
                        round with { Spike = GridSpikeStatus.Planted },
                    "player-completed-defuseBomb" or "team-completed-defuseBomb" when round.Spike != GridSpikeStatus.Exploded =>
                        round with { Spike = GridSpikeStatus.Defused },
                    "player-completed-explodeBomb" or "team-completed-explodeBomb" when round.Spike != GridSpikeStatus.Defused =>
                        round with { Spike = GridSpikeStatus.Exploded },
                    "player-!completed-plantBomb" or "team-!completed-plantBomb" =>
                        round with { Spike = GridSpikeStatus.NotPlanted },
                    "player-!completed-defuseBomb" or "team-!completed-defuseBomb"
                        or "player-!completed-explodeBomb" or "team-!completed-explodeBomb" =>
                        round with { Spike = GridSpikeStatus.Planted },
                    _ => round
                };

                var victimId = type switch
                {
                    "player-killed-player" or "player-teamkilled-player" => targetId,
                    "player-selfkilled-player" => actorId,
                    _ => null
                };
                if (victimId is not null)
                {
                    var victim = game.Players.GetValueOrDefault(victimId) ?? new(victimId);
                    game = game with { Players = game.Players.SetItem(victimId, victim with { Alive = false, Health = 0 }) };
                }
            }

            Game = type switch
            {
                "team-won-game" when targetId == game.Id && actorId is not null => game with
                {
                    Teams = MergeTeam(game.Teams, actorId, Property(actorState, "game"), Text(actorState, "name"), won: true)
                },
                "series-ended-game" when targetId == game.Id => game with { Finished = true },
                _ => game
            };
        }

        public void CloseEndedScopes(string type, string? targetId)
        {
            if (Round is { } round && targetId == round.Id
                && (type == "game-!started-round" || (type == "game-ended-round" && round.Phase == GridRoundPhase.Finished)))
            {
                lastClosedRound = type == "game-ended-round" ? round : null;
                Round = null;
            }
            if (type is "series-ended-game" or "series-!started-game" && Game is { } game && targetId == game.Id)
            {
                lastClosedGame = type == "series-ended-game" ? game : null;
                Round = null;
                Game = null;
            }
        }
    }

    private static GridGameState ResetRound(GridGameState game) => game with
    {
        Teams = game.Teams.ToImmutableDictionary(team => team.Key, team => team.Value with { Side = null }),
        Players = game.Players.ToImmutableDictionary(
            player => player.Key,
            player => player.Value with { Alive = null, Health = null, LastKnownPosition = null })
    };

    private static GridGameState MergeGame(GridGameState game, JsonElement state, GridEventCursor cursor)
    {
        game = game with
        {
            Number = Integer(state, "sequenceNumber") ?? game.Number,
            Map = Text(Property(state, "map"), "name") ?? game.Map,
            Finished = Boolean(state, "finished") ?? game.Finished
        };
        foreach (var team in Items(state, "teams"))
        {
            game = MergeGameTeam(game, Text(team, "id"), team, cursor);
        }
        return game;
    }

    private static (GridGameState Game, GridRoundState Round) MergeRound(
        GridGameState game, GridRoundState round, JsonElement state, GridEventCursor cursor)
    {
        round = round with { Number = Integer(state, "sequenceNumber") ?? round.Number };
        foreach (var team in Items(state, "teams"))
        {
            var teamId = Text(team, "id");
            if (teamId is null)
            {
                continue;
            }

            if (Boolean(team, "won") == true)
            {
                round = round with { WinnerTeamId = teamId };
            }
            if (Text(team, "side") is { } side)
            {
                var current = game.Teams.GetValueOrDefault(teamId) ?? new(teamId);
                game = game with { Teams = game.Teams.SetItem(teamId, current with { Side = side }) };
            }
            foreach (var player in Items(team, "players"))
            {
                game = MergePlayer(game, Text(player, "id"), teamId, player, cursor);
            }
        }
        return (game, round);
    }

    private static GridGameState MergeParticipant(GridGameState game, JsonElement entity, GridEventCursor cursor)
    {
        var state = Property(entity, "state");
        var id = Text(entity, "id");
        var name = Text(state, "name");
        var gameState = Property(state, "game");
        if (Text(entity, "type") == "team")
        {
            return MergeGameTeam(game, id, gameState, cursor, name, Text(state, "side"));
        }
        if (Text(entity, "type") == "player")
        {
            var teamId = Text(state, "teamId") ?? (id is null ? null : game.Players.GetValueOrDefault(id)?.TeamId);
            if (teamId is not null && Text(state, "side") is { } side)
            {
                game = MergeGameTeam(game, teamId, default, cursor, side: side);
            }
            game = MergePlayer(game, id, teamId, gameState, cursor, name);
            return MergePlayer(game, id, null, Property(state, "round"), cursor);
        }
        return game;
    }

    private static GridGameState MergeGameTeam(GridGameState game, string? teamId, JsonElement state,
        GridEventCursor cursor, string? name = null, string? side = null)
    {
        game = game with { Teams = MergeTeam(game.Teams, teamId, state, name, side) };
        foreach (var player in Items(state, "players"))
        {
            game = MergePlayer(game, Text(player, "id"), teamId, player, cursor);
        }
        return game;
    }

    private static ImmutableDictionary<string, GridTeamState> MergeTeam(
        ImmutableDictionary<string, GridTeamState> teams, string? id, JsonElement state,
        string? name = null, string? side = null, bool? won = null)
    {
        if (id is null)
        {
            return teams;
        }

        var team = teams.GetValueOrDefault(id) ?? new(id);
        return teams.SetItem(id, team with
        {
            Name = Text(state, "name") ?? name ?? team.Name,
            Score = Integer(state, "score") ?? team.Score,
            Side = Text(state, "side") ?? side ?? team.Side,
            Won = won ?? Boolean(state, "won") ?? team.Won
        });
    }

    private static GridGameState MergePlayer(GridGameState game, string? id, string? teamId,
        JsonElement state, GridEventCursor cursor, string? name = null)
    {
        if (id is null)
        {
            return game;
        }

        var player = game.Players.GetValueOrDefault(id) ?? new(id);
        var lastPosition = player.LastKnownPosition;
        var position = Property(state, "position");
        var x = Number(position, "x") ?? lastPosition?.X;
        var y = Number(position, "y") ?? lastPosition?.Y;
        if (x is { } nextX && y is { } nextY
            && (lastPosition is null || lastPosition.X != nextX || lastPosition.Y != nextY))
        {
            lastPosition = new(nextX, nextY, cursor);
        }
        return game with
        {
            Players = game.Players.SetItem(id, player with
            {
                Name = Text(state, "name") ?? name ?? player.Name,
                TeamId = teamId ?? player.TeamId,
                Agent = Text(Property(state, "character"), "name") ?? player.Agent,
                Alive = Boolean(state, "alive") ?? player.Alive,
                Health = Number(state, "currentHealth") ?? player.Health,
                LastKnownPosition = lastPosition
            })
        };
    }

    private static string RequiredId(string? id, string type) =>
        !string.IsNullOrEmpty(id) ? id : throw new InvalidDataException($"Missing scope ID for '{type}'.");

    private static IEnumerable<JsonElement> Items(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static JsonElement FindById(JsonElement source, string key, string id) =>
        Items(source, key).FirstOrDefault(item => Text(item, "id") == id);

    private static int? Integer(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number)
            ? number : null;

    private static bool? Boolean(JsonElement source, string key) => Property(source, key).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
}

internal readonly record struct GridMatchEvent(GridMatchState State, JsonElement Actor, JsonElement Target);
