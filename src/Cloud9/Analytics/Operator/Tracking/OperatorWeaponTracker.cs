using System.Runtime.CompilerServices;
using System.Text.Json;
using Cloud9.Grid;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Analytics.Operator.Tracking;

internal sealed class OperatorWeaponTracker(GridJsonlReader reader)
{
    public async IAsyncEnumerable<OperatorPossession> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        string? seriesId = null;
        var session = new Session(1);
        long previousSequence = 0;
        var ended = false;
        var valorant = false;

        await foreach (var packet in reader.ReadAsync(path, token))
        {
            var events = Property(packet, "events");
            var sequence = Property(packet, "sequenceNumber");
            var timestamp = Property(packet, "occurredAt");
            var packetSeries = Text(packet, "seriesId");
            if (events.ValueKind != JsonValueKind.Array || sequence.ValueKind != JsonValueKind.Number
                || !sequence.TryGetInt64(out var number) || number < 1 || timestamp.ValueKind != JsonValueKind.String
                || !timestamp.TryGetDateTimeOffset(out var when) || string.IsNullOrEmpty(packetSeries)
                || (seriesId is not null && packetSeries != seriesId))
            {
                throw new InvalidDataException("Invalid GRID envelope in weapon tracking input.");
            }

            if (ended)
            {
                if (number != 1 || events.GetArrayLength() == 0 || Text(events[0], "type") != "grid-started-feed")
                {
                    throw new InvalidDataException("The next GRID session must start at sequence 1.");
                }
                session = new Session(session.Number + 1);
                previousSequence = 0;
                ended = false;
            }
            if (number <= previousSequence)
            {
                throw new InvalidDataException($"Out-of-order GRID sequence {number} in session {session.Number}.");
            }
            previousSequence = number;
            seriesId = packetSeries;
            var index = 0;
            foreach (var item in events.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                var type = Text(item, "type") ?? throw new InvalidDataException("GRID event is missing its type.");
                var id = Text(item, "id") ?? throw new InvalidDataException("GRID event is missing its ID.");
                var reference = new GridEventReference(id, new(number, index++, when));
                var state = Property(item, "seriesState");
                var actor = Property(item, "actor");
                var target = Property(item, "target");
                var series = state.ValueKind == JsonValueKind.Object ? state
                    : Text(actor, "type") == "series" ? Property(actor, "state")
                    : Text(target, "type") == "series" ? Property(target, "state") : default;
                if (Text(Property(series, "title"), "nameShortened") is { } title)
                {
                    if (!title.Equals("val", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException($"Expected a VALORANT GRID series, found '{title}'.");
                    }
                    valorant = true;
                }
                session.Apply(type, item, state, reference, Text(packet, "correlationId"));
                if (type == "grid-ended-feed")
                {
                    ended = true;
                    if (valorant)
                    {
                        foreach (var interval in session.Build(seriesId, token))
                        {
                            yield return interval;
                        }
                    }
                }
            }
        }

        if (!valorant)
        {
            throw new InvalidDataException("The GRID stream does not identify a VALORANT series.");
        }
        if (!ended && seriesId is not null)
        {
            foreach (var interval in session.Build(seriesId, token))
            {
                yield return interval;
            }
        }
    }

    private sealed class Session(int number)
    {
        private readonly List<RoundEvidence> rounds = [];
        private readonly Dictionary<string, string> maps = new(StringComparer.Ordinal);
        private RoundEvidence? current;
        private bool? valid;

        public int Number => number;

        public void Apply(string type, JsonElement item, JsonElement state, GridEventReference source, string? correlation)
        {
            valid = Property(state, "valid").ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => valid
            };
            var actor = Property(item, "actor");
            var target = Property(item, "target");
            var actorId = Text(actor, "id");
            var targetId = Text(target, "id");
            if (Text(actor, "type") == "game" && actorId is not null
                && Text(Property(Property(actor, "state"), "map"), "name") is { } actorMap)
            {
                maps[actorId] = actorMap;
            }
            if (Text(target, "type") == "game" && targetId is not null
                && Text(Property(Property(target, "state"), "map"), "name") is { } targetMap)
            {
                maps[targetId] = targetMap;
            }
            switch (type)
            {
                case "game-started-round" when actorId is not null && targetId is not null:
                    Close(source, OperatorPossessionChange.RoundBoundary);
                    current = new RoundEvidence(actorId, targetId) { Map = maps.GetValueOrDefault(actorId) };
                    rounds.Add(current);
                    break;
                case "series-started-game":
                    Close(source, OperatorPossessionChange.RoundBoundary);
                    var started = Items(state, "games").FirstOrDefault(entry => Text(entry, "id") == targetId);
                    if (targetId is not null && Text(Property(started, "map"), "name") is { } map)
                    {
                        maps[targetId] = map;
                    }
                    break;
                case "series-!started-game":
                    rounds.RemoveAll(round => round.GameId == targetId);
                    if (current?.GameId == targetId) current = null;
                    return;
                case "game-!started-round":
                    rounds.RemoveAll(round => round.GameId == actorId && round.RoundId == targetId);
                    if (current is { } active && active.GameId == actorId && active.RoundId == targetId) current = null;
                    return;
            }

            if (current is null)
            {
                return;
            }

            var explicitChange = GetExplicitChange(type, actorId, targetId, target, source);
            if (explicitChange is { } change && type.Contains("-!", StringComparison.Ordinal))
            {
                current.Reverse(change.PlayerId, change.Reason, correlation);
                explicitChange = null;
            }

            var game = Items(state, "games").FirstOrDefault(entry => Text(entry, "id") == current.GameId);
            if (Text(Property(game, "map"), "name") is { } currentMap)
            {
                maps[current.GameId] = currentMap;
                current.Map = currentMap;
            }
            var full = Property(item, "includesFullState").ValueKind == JsonValueKind.True;
            foreach (var team in Items(game, "teams"))
            {
                foreach (var player in Items(team, "players"))
                {
                    if (Text(player, "id") is not { } playerId || playerId == explicitChange?.PlayerId)
                    {
                        continue;
                    }
                    if (Property(player, "alive").ValueKind == JsonValueKind.False)
                    {
                        current.Add(new(playerId, false, source, OperatorPossessionChange.Inventory), correlation);
                    }
                    else if (HasOperator(Property(player, "inventory"), full) is { } possession)
                    {
                        current.Add(new(playerId, possession, source, OperatorPossessionChange.Inventory), correlation);
                    }
                }
            }

            if (explicitChange is { } observed)
            {
                current.Add(observed, correlation);
            }
            else if (!type.Contains("-!", StringComparison.Ordinal) && actorId is not null && Text(actor, "type") == "player"
                && HasOperator(Property(Property(Property(actor, "state"), "game"), "inventory"), complete: false) is { } held)
            {
                current.Add(new(actorId, held, source, OperatorPossessionChange.Inventory), correlation);
            }

            if ((type == "game-ended-round" && targetId == current.RoundId && actorId == current.GameId)
                || (type == "series-ended-game" && targetId == current.GameId))
            {
                Close(source, OperatorPossessionChange.RoundBoundary);
            }
            if (type == "grid-ended-feed")
            {
                Close(source, OperatorPossessionChange.FeedBoundary);
            }
        }

        private void Close(GridEventReference source, OperatorPossessionChange reason)
        {
            if (current is { } round)
            {
                round.End = source;
                round.EndReason = reason;
                current = null;
            }
        }

        public IEnumerable<OperatorPossession> Build(string seriesId, CancellationToken token)
        {
            if (valid == false)
            {
                yield break;
            }
            foreach (var round in rounds)
            {
                token.ThrowIfCancellationRequested();
                foreach (var interval in round.Build(seriesId, Number))
                {
                    yield return interval;
                }
            }
        }
    }

    private sealed class RoundEvidence(string gameId, string roundId)
    {
        private readonly List<(Observation Change, string? Correlation)> observations = [];

        public string GameId => gameId;
        public string RoundId => roundId;
        public string? Map { get; set; }
        public GridEventReference? End { get; set; }
        public OperatorPossessionChange? EndReason { get; set; }

        public void Add(Observation change, string? correlation) => observations.Add((change, correlation));

        public void Reverse(string player, OperatorPossessionChange reason, string? correlation)
        {
            var index = correlation is null ? -1 : observations.FindLastIndex(entry =>
                entry.Change.PlayerId == player && entry.Change.Reason == reason && entry.Correlation == correlation);
            if (index < 0)
            {
                index = observations.FindLastIndex(entry => entry.Change.PlayerId == player && entry.Change.Reason == reason);
            }
            if (index >= 0)
            {
                observations.RemoveAt(index);
            }
        }

        public IEnumerable<OperatorPossession> Build(string seriesId, int session)
        {
            var owners = new Dictionary<string, Observation>(StringComparer.Ordinal);
            foreach (var (change, _) in observations)
            {
                if (change.Held)
                {
                    owners.TryAdd(change.PlayerId, change);
                }
                else if (owners.Remove(change.PlayerId, out var gain) && gain.Source != change.Source)
                {
                    yield return Interval(gain, change.Source, change.Reason);
                }
            }
            foreach (var gain in owners.Values)
            {
                if (gain.Source != End)
                {
                    yield return Interval(gain, End, EndReason);
                }
            }

            OperatorPossession Interval(Observation gain, GridEventReference? end, OperatorPossessionChange? loss) =>
                new(seriesId, session, GameId, RoundId, Map, gain.PlayerId, gain.Source, gain.Reason, end, loss);
        }
    }

    private static Observation? GetExplicitChange(string type, string? actor, string? target, JsonElement targetEntity,
        GridEventReference source)
    {
        var action = type.Replace("-!", "-", StringComparison.Ordinal);
        if (action is "player-killed-player" or "player-teamkilled-player" or "player-selfkilled-player")
        {
            var victim = action == "player-selfkilled-player" ? actor : target;
            return victim is null ? null : new(victim, false, source, OperatorPossessionChange.Death);
        }
        if (actor is null || Text(targetEntity, "type") != "item"
            || !IsOperator(Text(Property(targetEntity, "state"), "id") ?? target))
        {
            return null;
        }

        return action switch
        {
            "player-pickedUp-item" => new(actor, true, source, OperatorPossessionChange.Pickup),
            "player-purchased-item" => new(actor, true, source, OperatorPossessionChange.Purchase),
            "player-dropped-item" => new(actor, false, source, OperatorPossessionChange.Drop),
            "player-sold-item" => new(actor, false, source, OperatorPossessionChange.Sale),
            _ => null
        };
    }

    private static bool? HasOperator(JsonElement inventory, bool complete)
    {
        if (Property(inventory, "items") is not { ValueKind: JsonValueKind.Array } items)
        {
            return null;
        }
        var found = false;
        foreach (var item in items.EnumerateArray())
        {
            if (!IsOperator(Text(item, "id"))) continue;
            found = true;
            if (Number(item, "quantity") is { } quantity ? quantity > 0
                : Property(item, "statePath") is not { ValueKind: JsonValueKind.Array } path || path.GetArrayLength() > 0)
            {
                return true;
            }
        }
        return found || complete ? false : null;
    }

    private static bool IsOperator(string? id) => string.Equals(id, "operator", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<JsonElement> Items(JsonElement source, string key) =>
        Property(source, key) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private readonly record struct Observation(string PlayerId, bool Held, GridEventReference Source, OperatorPossessionChange Reason);
}
