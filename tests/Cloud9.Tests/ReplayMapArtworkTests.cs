using Cloud9.Components.Maps;

namespace Cloud9.Tests;

public sealed class ReplayMapArtworkTests
{
    [Fact]
    public void PlacesCompetitiveMapCalloutsInsideArtworkWithoutOverlap()
    {
        Assert.Equal(13, ValorantMapCatalog.All.Count);
        foreach (var map in ValorantMapCatalog.All.Values)
        {
            var labels = MapCalloutLayout.Arrange(map);
            Assert.Equal((map.ArtworkCallouts ?? map.Callouts)!.Count, labels.Count);
            var sites = labels.Where(label => label.Callout.IsSite)
                .Select(label => label.Callout.Label).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(map.Id is "haven" or "lotus" ? ["A", "B", "C"] : new[] { "A", "B" }, sites);
            for (var index = 0; index < labels.Count; index++)
            {
                var label = labels[index];
                Assert.InRange(label.Anchor.X, 0, 1);
                Assert.InRange(label.Anchor.Y, 0, 1);
                Assert.InRange(label.X, label.HalfWidth, 1 - label.HalfWidth);
                Assert.InRange(label.Y, label.HalfHeight, 1 - label.HalfHeight);
                foreach (var previous in labels.Take(index))
                {
                    Assert.True(Math.Abs(label.X - previous.X) >= label.HalfWidth + previous.HalfWidth
                        || Math.Abs(label.Y - previous.Y) >= label.HalfHeight + previous.HalfHeight,
                        $"{map.DisplayName}: {label.Callout.Label} overlaps {previous.Callout.Label}.");
                }
            }
        }
    }

    [Theory]
    [InlineData("  KAY/O ", "maps/agents/kayo.webp")]
    [InlineData("Deadeye", "maps/agents/chamber.webp")]
    [InlineData("jett", "maps/agents/jett.webp")]
    [InlineData("unknown", null)]
    public void ResolvesAgentNamesAndGameAliases(string agent, string? path) =>
        Assert.Equal(path, ValorantAgentPortraits.Find(agent));
}
