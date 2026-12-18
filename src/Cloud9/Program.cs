using Cloud9.Api;
using Cloud9.Api.Endpoints.Operator;
using Cloud9.Api.Endpoints.Replay;
using Cloud9.Components;
using Cloud9.Grid;
using Cloud9.Infrastructure.Evidence;
using Microsoft.Extensions.Options;
using MudBlazor.Services;

var runGridFileCommand = args is [
    GridReadCommand.Name or GridJsonlExportCommand.ReconstructName or GridJsonlExportCommand.ExtractName
        or GridAbilitySupplementCommand.Name, ..];
if (runGridFileCommand && args.Length != 2)
{
    Console.Error.WriteLine($"Usage: {args[0]} <file.jsonl.zst>");
    return 2;
}

var importGridMetadata = args is [GridMetadataCommand.Name, ..];
if (importGridMetadata && args.Length != 1)
{
    Console.Error.WriteLine($"Usage: {GridMetadataCommand.Name}");
    return 2;
}

var runGridCommand = runGridFileCommand || importGridMetadata;
var builder = WebApplication.CreateBuilder(runGridCommand ? [] : args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddOptions<GridOptions>()
    .BindConfiguration(GridOptions.SectionName)
    .PostConfigure(options =>
    {
        if (!string.IsNullOrWhiteSpace(options.DataPath))
        {
            options.DataPath = Path.GetFullPath(options.DataPath, builder.Environment.ContentRootPath);
        }

        if (!string.IsNullOrWhiteSpace(options.DatabasePath))
        {
            options.DatabasePath = Path.GetFullPath(options.DatabasePath, builder.Environment.ContentRootPath);
        }
    })
    .Validate(options => !string.IsNullOrWhiteSpace(options.DataPath), "Grid:DataPath must be set.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.DatabasePath), "Grid:DatabasePath must be set.")
    .ValidateOnStart();
builder.Services.AddSingleton<GridJsonlReader>();
builder.Services.AddSingleton<GridMetadataImporter>();
builder.Services.AddSingleton<GridMatchReconstructor>();
builder.Services.AddSingleton<GridRoundExtractor>();
builder.Services.AddSingleton<GridAbilitySupplementImporter>();
builder.Services.AddSingleton<GridMatchQueries>();
builder.Services.AddSingleton<GridReplayReader>();
builder.Services.AddSingleton<PatternEvidenceService>();
builder.Services.AddOperatorAnalytics();

var app = builder.Build();

if (runGridCommand)
{
    await using (app)
    {
        return args[0] switch
        {
            GridReadCommand.Name => await GridReadCommand.RunAsync(app.Services, args[1]),
            GridJsonlExportCommand.ReconstructName => await GridJsonlExportCommand.ReconstructAsync(app.Services, args[1]),
            GridJsonlExportCommand.ExtractName => await GridJsonlExportCommand.ExtractAsync(app.Services, args[1]),
            GridAbilitySupplementCommand.Name => await GridAbilitySupplementCommand.RunAsync(app.Services, args[1]),
            _ => GridMetadataCommand.Run(app.Services)
        };
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    var gridDataPath = app.Services.GetRequiredService<IOptions<GridOptions>>().Value.DataPath;
    app.Logger.LogInformation("GRID data directory: {DataPath} (exists: {DirectoryExists})",
        gridDataPath, Directory.Exists(gridDataPath));
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapValorantEndpoints();
app.MapPatternEvidenceEndpoints();
app.MapOperatorEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
return 0;
