using Cloud9.Components.Maps;

namespace Cloud9.Tests;

public sealed class ReplaySiteLayoutTests
{
    [Fact]
    public void EveryCompetitiveMapUsesArtworkCentersForAllPlantSites()
    {
        Assert.Equal(13, ValorantMapCatalog.All.Count);
        foreach (var map in ValorantMapCatalog.All.Values)
        {
            var sites = map.Callouts!.Where(callout => callout.IsSite)
                .OrderBy(callout => callout.Label, StringComparer.Ordinal).ToArray();
            Assert.Equal(map.Id is "haven" or "lotus" ? ["A", "B", "C"] : new[] { "A", "B" }, sites.Select(site => site.Label));
            var centers = sites.Select(site => MapSiteLayout.Position(map, site)).ToArray();
            Assert.Equal(sites.Length, centers.Distinct().Count());
            Assert.All(centers, center =>
            {
                Assert.InRange(center.X, .04, .96);
                Assert.InRange(center.Y, .04, .96);
            });
        }

        var sunset = ValorantMapCatalog.Sunset;
        var siteB = sunset.Callouts!.Single(callout => callout.IsSite && callout.Label == "B");
        Assert.Equal(new TacticalMapPosition(.5819, .1333), MapSiteLayout.Position(sunset, siteB));
    }

    [Theory]
    [InlineData("KAY/O", "maps/agents/kayo.webp")]
    [InlineData("deadeye", "maps/agents/chamber.webp")]
    [InlineData("unknown", null)]
    public void ResolvesReplayAgentPortraits(string agent, string? path) =>
        Assert.Equal(path, ValorantAgentPortraits.Find(agent));
}
