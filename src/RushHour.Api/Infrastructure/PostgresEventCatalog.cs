using Dapper;
using Npgsql;
using RushHour.Api.Abstractions;
using RushHour.Api.Domain;

namespace RushHour.Api.Infrastructure;

/// <summary>Durable event metadata in PostgreSQL; the source of truth, shared by every instance.</summary>
public sealed class PostgresEventCatalog(NpgsqlDataSource dataSource) : IEventCatalog
{
    public async Task<Event> CreateAsync(string name, int capacity, CancellationToken ct = default)
    {
        var @event = new Event(Guid.NewGuid().ToString("N"), name, capacity);

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO events (id, name, capacity) VALUES (@Id, @Name, @Capacity)",
            @event, cancellationToken: ct));

        return @event;
    }

    public async Task<Event?> GetAsync(string id, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<Event>(new CommandDefinition(
            "SELECT id, name, capacity FROM events WHERE id = @id",
            new { id }, cancellationToken: ct));
    }
}
