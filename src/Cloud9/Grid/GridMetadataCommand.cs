using DuckDB.NET.Data;
using Microsoft.Extensions.Options;

namespace Cloud9.Grid;

internal static class GridMetadataCommand
{
    public const string Name = "import-grid-metadata";

    public static int Run(IServiceProvider services)
    {
        try
        {
            var result = services.GetRequiredService<GridMetadataImporter>().Import();
            Console.WriteLine($"Imported GRID metadata into '{result.DatabasePath}'.");
            foreach (var (table, count) in result.RowCounts)
            {
                Console.WriteLine($"{table}: {count} row(s)");
            }

            return 0;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or OptionsValidationException or DuckDBException)
        {
            Console.Error.WriteLine($"Could not import GRID metadata: {exception.Message}");
            return 1;
        }
    }
}
