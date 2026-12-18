using Cloud9.Grid;

namespace Cloud9.Analytics.Operator.Tracking;

internal sealed record OperatorPossession(
    string SeriesId,
    int Session,
    string GameId,
    string RoundId,
    string? Map,
    string PlayerId,
    GridEventReference Start,
    OperatorPossessionChange StartReason,
    GridEventReference? End,
    OperatorPossessionChange? EndReason);

internal enum OperatorPossessionChange
{
    Inventory,
    Pickup,
    Purchase,
    Drop,
    Sale,
    Death,
    RoundBoundary,
    FeedBoundary
}
