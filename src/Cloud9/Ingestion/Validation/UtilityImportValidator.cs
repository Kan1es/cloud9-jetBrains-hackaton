using Cloud9.Ingestion.Abilities;

namespace Cloud9.Ingestion.Validation;

internal static class UtilityImportValidator
{
    public static void Validate(UtilitySeries series, CancellationToken token)
    {
        var rounds = new HashSet<(int Session, string Game, string Round)>();
        foreach (var round in series.Rounds)
        {
            token.ThrowIfCancellationRequested();
            if (round.SeriesId != series.SeriesId || round.Session < 1 || round.EndedAt < round.StartedAt
                || !rounds.Add((round.Session, round.GameId, round.RoundId)))
            {
                throw new InvalidDataException($"Invalid or duplicate utility round '{round.RoundId}'.");
            }
        }

        var players = new HashSet<(int Session, string Game, string Round, string Player)>();
        foreach (var player in series.RoundPlayers)
        {
            token.ThrowIfCancellationRequested();
            if (player.SeriesId != series.SeriesId || !rounds.Contains((player.Session, player.GameId, player.RoundId))
                || !players.Add((player.Session, player.GameId, player.RoundId, player.PlayerId)))
            {
                throw new InvalidDataException($"Duplicate player or missing round for '{player.PlayerId}'.");
            }
        }

        var casts = new HashSet<(int Session, string Game, string Cast)>();
        var events = new HashSet<(int Session, string Game, string Event)>();
        foreach (var cast in series.Casts)
        {
            token.ThrowIfCancellationRequested();
            if (cast.SeriesId != series.SeriesId || cast.Session < 1 || !casts.Add((cast.Session, cast.GameId, cast.Id))
                || (cast.GridEventId is { } eventId && !events.Add((cast.Session, cast.GameId, eventId))))
            {
                throw new InvalidDataException($"Invalid or duplicate utility cast '{cast.Id}'.");
            }
            if (cast.RoundId is { } round && !rounds.Contains((cast.Session, cast.GameId, round)))
            {
                throw new InvalidDataException($"Utility cast '{cast.Id}' references missing round '{round}'.");
            }
        }
    }
}
