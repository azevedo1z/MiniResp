using RushHour.Api.Abstractions;
using RushHour.Api.Endpoints;
using RushHour.Api.Infrastructure;
using Npgsql;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Missing connection string 'Postgres'.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(postgresConnectionString));

builder.Services.AddSingleton<IInventoryStore, PostgresInventoryStore>();
builder.Services.AddSingleton<IEventCatalog, PostgresEventCatalog>();
builder.Services.AddSingleton<DatabaseInitializer>();

// Redis is reachable and ready to inject, but NOT on the hot path yet.
// It enters the design once it is measured the database struggling under load, not before.
// AbortOnConnectFail=false lets the API boot even when Redis isn't up.
var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnectionString))
{
    var options = ConfigurationOptions.Parse(redisConnectionString);
    options.AbortOnConnectFail = false;
    builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(options));
}

var app = builder.Build();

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
        redis = redisStatus
    });
});

app.MapEventEndpoints();
app.MapReservationEndpoints();

app.Run();
