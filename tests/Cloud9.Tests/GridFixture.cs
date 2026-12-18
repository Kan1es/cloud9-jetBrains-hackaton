using System.Text.Json;
using Cloud9.Grid;
using Microsoft.Extensions.Options;
using ZstdSharp;

namespace Cloud9.Tests;

internal sealed class GridFixture : IDisposable
{
    private static readonly DateTimeOffset Epoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public GridFixture()
    {
        var root = Directory.CreateTempSubdirectory("cloud9-tests-");
        Options = Microsoft.Extensions.Options.Options.Create(new GridOptions
        {
            DataPath = root.FullName,
            DatabasePath = Path.Combine(root.FullName, "test.duckdb")
        });
        Reader = new GridJsonlReader(Options);
        Reconstructor = new GridMatchReconstructor(Reader);
        Extractor = new GridRoundExtractor(Reconstructor);
    }

    public static DateTimeOffset At(int second) => Epoch.AddSeconds(second);
    public IOptions<GridOptions> Options { get; }
    public GridJsonlReader Reader { get; }
    public GridMatchReconstructor Reconstructor { get; }
    public GridRoundExtractor Extractor { get; }

    public void Write(string file, IEnumerable<object> lines)
    {
        using var output = File.Create(Path.Combine(Options.Value.DataPath, file));
        using var compressed = new CompressionStream(output);
        using var writer = new StreamWriter(compressed);
        foreach (var line in lines)
        {
            writer.WriteLine(JsonSerializer.Serialize(line));
        }
    }

    public static object Packet(int sequence, int time, string type, string id, object? actor = null,
        object? target = null, object? state = null, bool full = false, string? correlation = null) =>
        new { seriesId = "42", sequenceNumber = sequence, occurredAt = At(time), correlationId = correlation,
            events = new[] { new { id, type, actor, target, seriesState = state, includesFullState = full } } };

    public static object Entity(string type, string id, object? state = null) => new { type, id, state };

    public static object Title => new { id = "42", title = new { nameShortened = "val" } };

    public static object Result(string game, bool valid, int seriesScore = 1) => new
    {
        id = "42",
        title = new { nameShortened = "val" },
        valid,
        finished = true,
        teams = new[] { new { id = "a", score = seriesScore, won = true }, new { id = "b", score = 0, won = false } },
        games = new[] { new { id = game, finished = true,
            teams = new[] { new { id = "a", score = 13, won = true }, new { id = "b", score = 2, won = false } } } }
    };

    public void Dispose() => Directory.Delete(Options.Value.DataPath, recursive: true);
}
