using Cloud9.Components;
using Cloud9.Grid;
using Microsoft.Extensions.Options;
using MudBlazor.Services;

var readGridFile = args is [GridReadCommand.Name, ..];
if (readGridFile && args.Length != 2)
{
    Console.Error.WriteLine($"Usage: {GridReadCommand.Name} <file.jsonl.zst>");
    return 2;
}

var builder = WebApplication.CreateBuilder(readGridFile ? [] : args);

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
    })
    .Validate(options => !string.IsNullOrWhiteSpace(options.DataPath), "Grid:DataPath must be set.")
    .ValidateOnStart();
builder.Services.AddSingleton<GridJsonlReader>();

var app = builder.Build();

if (readGridFile)
{
    await using (app)
    {
        return await GridReadCommand.RunAsync(app.Services, args[1]);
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
