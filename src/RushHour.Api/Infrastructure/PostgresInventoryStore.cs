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
    private sealed record ReserveRow(int? NewlyAvailable, int PreviouslyAvailable);

    /// <summary>
    /// Relational CAS. The UPDATE only fires when enough is left, so concurrent requests
    /// serialize on the row and PostgreSQL re-evaluates the WHERE against the committed value.
    /// The outer SELECT filters by event_id alone: no row at all means the event does not exist,
    /// and (single-statement snapshot) it reads the pre-update value, which is exactly what a
    /// rejected reservation should report.
    /// </summary>
    private const string ReserveSql =
        """
        WITH updated_inventory AS (
            UPDATE inventory
            SET available = available - @quantity
            WHERE event_id = @eventId AND available >= @quantity
            RETURNING available
        )
        SELECT
            (SELECT available FROM updated_inventory) AS "NewlyAvailable",
            available AS "PreviouslyAvailable"
        FROM inventory
        WHERE event_id = @eventId
        """;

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

    public async Task<ReserveResult> TryReserveAsync(string eventId, int quantity, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ReserveRow>(new CommandDefinition(
            ReserveSql, new { eventId, quantity }, cancellationToken: ct));

        return row switch
        {
            null => new ReserveResult(ReserveStatus.NotFound, 0),
            { NewlyAvailable: int newlyAvailable } => new ReserveResult(ReserveStatus.Reserved, newlyAvailable),
            { PreviouslyAvailable: var previouslyAvailable } => new ReserveResult(ReserveStatus.SoldOut, previouslyAvailable)
        };
    }
}
