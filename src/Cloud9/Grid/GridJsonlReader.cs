using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ZstdSharp;

namespace Cloud9.Grid;

internal sealed class GridJsonlReader(IOptions<GridOptions> options)
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async IAsyncEnumerable<JsonElement> ReadAsync(string path,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var filePath = ResolveFilePath(path);

        await using var file = new FileStream(filePath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan
        });
        if (file.Length == 0)
        {
            throw new InvalidDataException($"'{path}' is empty. Expected a Zstandard frame.");
        }

        using var decompressed = new DecompressionStream(file);
        using var reader = new StreamReader(decompressed, StrictUtf8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var lineNumber = 0L;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            JsonElement value;
            try
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    yield break;
                }

                lineNumber++;
                value = JsonElement.Parse(line);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Invalid JSON in '{path}' at line {lineNumber}.", exception);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException($"'{path}' contains invalid UTF-8 data.", exception);
            }
            catch (Exception exception) when (exception is ZstdException or EndOfStreamException)
            {
                throw new InvalidDataException($"'{path}' contains invalid or truncated Zstandard data.", exception);
            }

            yield return value;
        }
    }

    private string ResolveFilePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var dataPath = options.Value.DataPath;
        var filePath = Path.GetFullPath(path, dataPath);
        var relativePath = Path.GetRelativePath(dataPath, filePath);
        if (Path.IsPathRooted(relativePath) || relativePath == ".."
            || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new ArgumentException("The file must be inside Grid:DataPath.");
        }

        if (!filePath.EndsWith(".jsonl.zst", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Expected a .jsonl.zst file.");
        }

        return filePath;
    }
}
