using Cloud9.Components;
using Cloud9.Grid;
using Microsoft.Extensions.Options;
using MudBlazor.Services;

var runGridCommand = args is [GridReadCommand.Name or GridMetadataCommand.Name or GridReconstructCommand.Name, ..];
if (args is [GridReadCommand.Name or GridReconstructCommand.Name, ..] && args.Length != 2)
{
    Console.Error.WriteLine($"Usage: {args[0]} <file.jsonl.zst>");
    return 2;
}

if (args is [GridMetadataCommand.Name, ..] && args.Length != 1)
{
    Console.Error.WriteLine($"Usage: {GridMetadataCommand.Name}");
    return 2;
}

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

var app = builder.Build();

if (runGridCommand)
{
    await using (app)
    {
        return args[0] switch
        {
            GridReadCommand.Name => await GridReadCommand.RunAsync(app.Services, args[1]),
            GridReconstructCommand.Name => await GridReconstructCommand.RunAsync(app.Services, args[1]),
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
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
return 0;
