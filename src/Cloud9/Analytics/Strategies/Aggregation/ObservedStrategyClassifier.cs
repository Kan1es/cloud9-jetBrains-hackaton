namespace Cloud9.Analytics.Strategies.Aggregation;

internal static class ObservedStrategyClassifier
{
    public static StrategyObservation? Classify(StrategyRoundContext round)
    {
        if (round.Features.FirstPlant is { } plant && plant.TeamId == round.TeamId)
        {
            var strategy = round.PlantZone is { } zone ? $"spike-plant:{zone}" : "spike-plant";
            return new(strategy, plant.RoundTimeMs, [plant.Source.Id]);
        }
        if (round.Features.FirstEnemyKill is { Event.Killer.TeamId: { } team } opening && team == round.TeamId)
        {
            return new("opening-kill", opening.RoundTimeMs, [opening.Event.Source.Id]);
        }
        return null;
    }
}
