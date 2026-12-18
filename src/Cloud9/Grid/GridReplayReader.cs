using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal sealed class GridReplayReader(GridRoundExtractor extractor, IOptions<GridOptions> options)
{
    public static bool IsSeriesId([NotNullWhen(true)] string? seriesId) =>
        !string.IsNullOrEmpty(seriesId) && seriesId.All(char.IsAsciiDigit);

    public string? FindFeed(string seriesId)
    {
        if (!IsSeriesId(seriesId))
        {
            return null;
        }

        var fileName = $"events_{seriesId}_grid.jsonl.zst";
        var datasetPath = Path.Combine("val", fileName);
        var dataPath = options.Value.DataPath;
        if (File.Exists(Path.Combine(dataPath, datasetPath)))
        {
            return datasetPath;
        }
        return File.Exists(Path.Combine(dataPath, fileName)) ? fileName : null;
    }

    public async IAsyncEnumerable<GridExtractedRound> ReadGameRoundsAsync(string path, string seriesId, string gameId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var round in extractor.ReadAsync(path, cancellationToken))
        {
            if (round.SeriesId != seriesId)
            {
                throw new InvalidDataException("The event file belongs to a different GRID series.");
            }
            if (round.GameId == gameId)
            {
                yield return round;
            }
        }
    }

    internal async Task<string?> ReadFeedVersionAsync(string seriesId, CancellationToken token)
    {
        if (FindFeed(seriesId) is not { } path) return null;
        try
        {
            await using var file = new FileStream(Path.Combine(options.Value.DataPath, path), FileMode.Open,
                FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Convert.ToHexString(await SHA256.HashDataAsync(file, token));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
