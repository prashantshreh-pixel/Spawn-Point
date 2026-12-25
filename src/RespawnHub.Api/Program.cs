using Microsoft.EntityFrameworkCore;
using RespawnHub.Api.Data;
using RespawnHub.Api.Endpoints;
using RespawnHub.Api.Hubs;
using RespawnHub.Api.IoT;
using RespawnHub.Shared.Constants;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var useInMemory = builder.Configuration.GetValue<bool>("Database:UseInMemory")
                  || string.IsNullOrWhiteSpace(connectionString);

builder.Services.AddDbContext<RespawnDbContext>(options =>
{
    if (useInMemory)
    {
        var dbName = builder.Configuration.GetValue<string>("Database:InMemoryDatabaseName") ?? "RespawnHubDev";
        options.UseInMemoryDatabase(dbName);
    }
    else
    {
        options.UseNpgsql(connectionString);
    }
});

builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddIoTAutomation(builder.Configuration);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RespawnDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    await db.Database.EnsureCreatedAsync();
    await RespawnDbSeeder.SeedAsync(db);

    logger.LogInformation(
        "RespawnHub database initialized using {Provider}.",
        useInMemory ? "EF Core InMemory" : "PostgreSQL (Npgsql)");
}

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.MapPodEndpoints();
app.MapDashboardEndpoints();
app.MapSessionEndpoints();
app.MapExtensionRequestEndpoints();
app.MapMenuAndOrderEndpoints();
app.MapHub<LoungeHub>(LoungeHubConstants.HubUrl);

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program
{
}
