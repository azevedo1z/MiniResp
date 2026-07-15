using Dapper;
using Npgsql;
using RushHour.Api.Abstractions;

namespace RushHour.Api.Infrastructure;

/// <summary>
/// Inventory in PostgreSQL. InitializeAsync and GetAvailableAsync are plain data access.
/// TryReserveAsync; the anti-overselling hot path is intentionally left to implementation.
/// </summary>
public sealed class PostgresInventoryStore(NpgsqlDataSource dataSource) : IInventoryStore
{
    public async Task InitializeAsync(string eventId, int capacity, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO inventory (event_id, available) VALUES (@eventId, @capacity)",
            new { eventId, capacity }, cancellationToken: ct));
    }

    public async Task<int?> GetAvailableAsync(string eventId, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            "SELECT available FROM inventory WHERE event_id = @eventId",
            new { eventId }, cancellationToken: ct));
    }

    public Task<ReserveResult> TryReserveAsync(string eventId, int quantity, CancellationToken ct = default)
    {
        // THE TASK: implement the anti-overselling reservation.
        // It must decrement `available` by `quantity` only when enough is left, atomically, so that
        // concurrent requests across every instance sharing this row, never oversell.
        // Return: Reserved (with the new remaining), SoldOut (with the current value), or NotFound.
        throw new NotImplementedException();
    }
}
