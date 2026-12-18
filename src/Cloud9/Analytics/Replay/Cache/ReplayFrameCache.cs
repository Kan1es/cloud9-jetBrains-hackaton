using Cloud9.Analytics.Replay.Frames;
using Cloud9.Grid;
using Microsoft.Extensions.Caching.Memory;

namespace Cloud9.Analytics.Replay.Cache;

internal sealed class ReplayFrameCache(GridReplayReader reader, ReplayFrameGenerator generator) : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 100_000 });

    public async Task<RoundReplay?> ReadAsync(ReplayRoundKey key, CancellationToken token = default)
    {
        var version = await reader.ReadFeedVersionAsync(key.SeriesId, token);
        if (version is null) return null;
        var cacheKey = (key, version);
        if (cache.TryGetValue<RoundReplay>(cacheKey, out var existing)) return existing;

        var replay = await generator.ReadAsync(key, token);
        if (replay is null) return null;
        if (version != await reader.ReadFeedVersionAsync(key.SeriesId, token))
        {
            throw new IOException("The GRID feed changed while the replay was being read.");
        }

        cache.Set(cacheKey, replay, new MemoryCacheEntryOptions
        {
            Size = Math.Max(1L, replay.Keyframes.Sum(frame => (long)frame.Players.Count + 1) + replay.Timeline.Count),
            SlidingExpiration = TimeSpan.FromMinutes(15)
        });
        return replay;
    }

    public void Dispose() => cache.Dispose();
}
