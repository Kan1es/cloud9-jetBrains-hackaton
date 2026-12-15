namespace Cloud9.Grid;

internal sealed class GridOptions
{
    public const string SectionName = "Grid";

    public string DataPath { get; set; } = string.Empty;

    public string DatabasePath { get; set; } = "data/grid/grid.duckdb";
}
