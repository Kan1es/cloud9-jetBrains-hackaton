namespace Cloud9.Web.Components.DataDisplay.EventFeed;

public enum ReplayFeedEventKind { Kill, Ability, Spike }

public sealed record ReplayFeedEvent(ReplayFeedEventKind Kind, string Description, long? TimeMs,
    long SequenceNumber = 0, int EventIndex = 0)
{
    internal long? SeekTimeMs => TimeMs is >= 0 ? TimeMs : null;
}
