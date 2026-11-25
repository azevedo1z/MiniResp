using RushHour.Api.Abstractions;
using RushHour.Api.Endpoints;
using RushHour.Api.Infrastructure;
using Npgsql;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Missing connection string 'Postgres'.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(postgresConnectionString));

builder.Services.AddSingleton<IEventCatalog, PostgresEventCatalog>();
builder.Services.AddSingleton<DatabaseInitializer>();

// Redis is on the hot path only when Inventory:Store is Redis (Phase 2).
// AbortOnConnectFail=false lets the API boot even when Redis isn't up.
// BacklogPolicy.FailFast makes commands fail at once while disconnected, instead of queuing
// until a timeout: with fail closed, an outage should turn into a fast 503.
var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    var options = ConfigurationOptions.Parse(redisConnectionString);
    options.AbortOnConnectFail = false;
    options.BacklogPolicy = BacklogPolicy.FailFast;
    builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(options));
}

var inventoryBackend = builder.Services.AddInventoryStore(builder.Configuration);

builder.Services.AddExceptionHandler<InventoryUnavailableExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();

await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync();

app.MapGet("/health", (IServiceProvider services) =>
{
    var redis = services.GetService<IConnectionMultiplexer>();
    var redisStatus = redis is null
        ? "not-configured"
        : redis.IsConnected ? "connected" : "disconnected";

    return Results.Ok(new
    {
        status = "healthy",
        instance = Environment.MachineName,
        inventoryStore = inventoryBackend.ToString(),
        redis = redisStatus
    });
});

app.MapEventEndpoints();
app.MapReservationEndpoints();

app.Run();
