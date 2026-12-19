using Cloud9.Components.Maps;
using Cloud9.Scouting;
using Cloud9.Components.Pages;

namespace Cloud9.Components.Replay;

internal record Sample(int Ms, double X, double Y);
internal record DemoPlayer(string Team, string Name, string Agent, int Damage, Sample[] Frames)
{
    public TacticalMapPosition? At(int ms)
    {
        var before = Frames.LastOrDefault(frame => frame.Ms <= ms);
        if (before is null) return null;
        if (before.Ms == ms) return new(before.X, before.Y);
        var after = Frames.FirstOrDefault(frame => frame.Ms > ms);
        if (after is null || after.Ms - before.Ms > 2000) return null;
        double fraction = (ms - before.Ms) / (double)(after.Ms - before.Ms);
        return new(before.X + fraction * (after.X - before.X), before.Y + fraction * (after.Y - before.Y), true);
    }
}

internal record DemoRound(int Focus, string Event, DemoPlayer[] Players)
{
    public int[] Times => [0, Focus, Focus + 1000, Focus + 3000];

    public static DemoRound? Find(string series, int session, string game, int round)
    {
        if (session != 1 || game != "ascent-1") return null;
        var evidence = DemoScouting.Get(false).Findings.Concat(DemoScouting.Get(true).Findings)
            .SelectMany(item => item.Evidence)
            .FirstOrDefault(item => $"demo-{item.Match.Date:yyyyMMdd}" == series && item.Round == round);
        var focus = evidence is null ? (series, round) switch
        {
            ("demo-20261110", 1) => 18000,
            ("demo-20261110", 2) => 34000,
            ("demo-20261110", 4) => 17000,
            ("demo-20261110", 6) => 64000,
            _ => 0
        } : (int)evidence.Elapsed.TotalMilliseconds;
        if (focus == 0) return null;
        var anchor = MockScoutingMap.Layers.SelectMany(layer => layer.Events)
            .FirstOrDefault(item => item.Id == evidence?.MapEventId)?.Position;
        if (anchor?.IsEstimated == true) anchor = null;
        double x = anchor?.X ?? .55, y = anchor?.Y ?? .48;
        return new(focus, evidence?.Note ?? "Demo site entry",
        [
            new("Defense", "Nova", "Killjoy", 0, [new(0,.45,.25), new(focus - 1000,x-.02,y), new(focus,x,y),
                new(focus+1000,x+.01,y), new(focus+3000,x+.04,y)]),
            new("Attack", "Echo", "Jett", 45, [new(0,.5,.75), new(focus-1000,x,y+.09), new(focus,x,y+.07),
                new(focus+1000,x,y+.06)])
        ]);
    }
}
