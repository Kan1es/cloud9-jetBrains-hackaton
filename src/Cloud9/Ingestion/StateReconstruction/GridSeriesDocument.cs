using System.Text.Json;
using System.Text.Json.Nodes;
using static Cloud9.Grid.GridJson;

namespace Cloud9.Grid;

internal sealed class GridSeriesDocument
{
    private JsonObject root = new();
    private JsonElement finalSnapshot;

    public void Apply(JsonElement state, JsonElement delta, bool full)
    {
        if (state.ValueKind == JsonValueKind.Object)
        {
            var update = JsonNode.Parse(state.GetRawText())!.AsObject();
            if (full)
            {
                root = update;
                finalSnapshot = state;
            }
            else
            {
                Merge(root, update);
            }
        }
        else if (delta.ValueKind == JsonValueKind.Object)
        {
            Merge(root, JsonNode.Parse(delta.GetRawText())!.AsObject());
        }
    }

    public void RemoveGame(string id) => Remove(root["games"] as JsonArray, id);

    public void RemoveRound(string gameId, string roundId) =>
        Remove(Find(root["games"] as JsonArray, gameId)?["segments"] as JsonArray, roundId);

    public GridSessionResult Finish(bool feedEnded)
    {
        var finished = root["finished"]?.GetValue<bool>() == true;
        var valid = root["valid"]?.GetValue<bool>();
        var warnings = new List<string>();
        if (!feedEnded)
        {
            warnings.Add("The GRID feed did not end.");
        }
        if (!finished || Property(finalSnapshot, "finished").ValueKind != JsonValueKind.True)
        {
            warnings.Add("The GRID feed has no final series snapshot.");
        }

        var wins = new Dictionary<string, int>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var games = root["games"] as JsonArray ?? [];
        foreach (var game in games.OfType<JsonObject>())
        {
            var id = Id(game);
            var teams = (game["teams"] as JsonArray ?? []).OfType<JsonObject>().ToArray();
            var winners = teams.Where(team => team["won"]?.GetValue<bool>() == true).ToArray();
            var winner = winners.Length == 1 ? winners[0] : null;
            var winnerScore = winner?["score"]?.GetValue<int>();
            if (id is null || !ids.Add(id) || game["finished"]?.GetValue<bool>() != true
                || Id(winner) is not { } winnerId || winnerScore is null || teams.Length != 2
                || teams.Any(team => team["score"] is null || team["score"]!.GetValue<int>() < 0
                    || (team != winner && team["score"]!.GetValue<int>() >= winnerScore)))
            {
                warnings.Add($"Invalid or incomplete final result for game '{id}'.");
                continue;
            }
            wins[winnerId] = wins.GetValueOrDefault(winnerId) + 1;
        }

        var seriesTeams = (root["teams"] as JsonArray ?? []).OfType<JsonObject>().ToArray();
        if (finished && (ids.Count == 0 || seriesTeams.Length != 2
            || seriesTeams.Count(team => team["won"]?.GetValue<bool>() == true) != 1
            || seriesTeams.Any(team => Id(team) is not { } id
                || team["score"]?.GetValue<int>() != wins.GetValueOrDefault(id)
                || (team["won"]?.GetValue<bool>() == true && wins.GetValueOrDefault(id) <= ids.Count / 2))))
        {
            warnings.Add("The final series score or winner does not agree with the recorded games.");
        }

        return new(valid, finished, feedEnded, warnings);
    }

    private static void Merge(JsonObject current, JsonObject update)
    {
        foreach (var (key, incoming) in update)
        {
            if (current[key] is JsonObject destination && incoming is JsonObject source)
            {
                Merge(destination, source);
            }
            else if (current[key] is JsonArray existing && incoming is JsonArray entries
                && entries.All(entry => Id(entry) is not null) && existing.All(entry => Id(entry) is not null))
            {
                var byId = existing.Cast<JsonObject>().ToDictionary(entry => Id(entry)!);
                foreach (var entry in entries.Cast<JsonObject>())
                {
                    if (byId.TryGetValue(Id(entry)!, out var previous))
                    {
                        Merge(previous, entry);
                    }
                    else
                    {
                        var added = entry.DeepClone().AsObject();
                        existing.Add(added);
                        byId.Add(Id(added)!, added);
                    }
                }
            }
            else
            {
                current[key] = incoming?.DeepClone();
            }
        }
    }

    private static JsonObject? Find(JsonArray? array, string id) =>
        array?.OfType<JsonObject>().FirstOrDefault(entry => Id(entry) == id);

    private static void Remove(JsonArray? array, string id)
    {
        if (Find(array, id) is { } entry)
        {
            array!.Remove(entry);
        }
    }

    private static string? Id(JsonNode? node) =>
        (node as JsonObject)?["id"] is JsonValue value && value.TryGetValue<string>(out var id) ? id : null;
}
