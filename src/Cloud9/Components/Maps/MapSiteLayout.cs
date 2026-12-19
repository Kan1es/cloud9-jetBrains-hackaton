namespace Cloud9.Components.Maps;

internal static class MapSiteLayout
{
    // Centers of the highlighted plant areas in the shipped artwork, in A/B/C order.
    private static readonly Dictionary<string, TacticalMapPosition[]> Centers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abyss"] = [new(.9000, .4170), new(.0804, .3766)],
        ["ascent"] = [new(.8500, .3116), new(.2061, .2714)],
        ["bind"] = [new(.6716, .7255), new(.7236, .2922)],
        ["breeze"] = [new(.5546, .8980), new(.7115, .1395)],
        ["corrode"] = [new(.8081, .3984), new(.2345, .4001)],
        ["fracture"] = [new(.4942, .8754), new(.4770, .1000)],
        ["haven"] = [new(.8575, .3763), new(.5005, .3941), new(.1593, .3579)],
        ["icebox"] = [new(.1923, .7276), new(.7832, .6140)],
        ["lotus"] = [new(.6823, .8862), new(.5693, .4711), new(.5361, .1162)],
        ["pearl"] = [new(.6842, .8487), new(.5984, .1858)],
        ["split"] = [new(.9057, .3275), new(.1794, .3215)],
        ["summit"] = [new(.9160, .4350), new(.1300, .3060)],
        ["sunset"] = [new(.6232, .8205), new(.5819, .1333)]
    };

    public static TacticalMapPosition Position(ValorantMapDefinition map, ValorantMapCallout callout)
    {
        if (callout.IsSite && callout.Label.Length == 1 && Centers.TryGetValue(map.Id, out var sites))
        {
            var index = char.ToUpperInvariant(callout.Label[0]) - 'A';
            if (index >= 0 && index < sites.Length)
            {
                return sites[index];
            }
        }

        return map.WorldToNormalized(callout.WorldX, callout.WorldY);
    }
}
