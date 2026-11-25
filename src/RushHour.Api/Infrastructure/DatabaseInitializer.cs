using Dapper;
using Npgsql;

namespace RushHour.Api.Infrastructure;

/// <summary>
/// Creates the schema on startup. Idempotent (CREATE TABLE IF NOT EXISTS) and retries a few
/// times, because in docker-compose the API can boot before PostgreSQL is accepting connections.
/// </summary>
public sealed class DatabaseInitializer(NpgsqlDataSource dataSource, ILogger<DatabaseInitializer> logger)
{
    private const string Schema =
        """
        CREATE TABLE IF NOT EXISTS events (
            id       TEXT PRIMARY KEY,
            name     TEXT NOT NULL,
            capacity INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS inventory (
            event_id  TEXT PRIMARY KEY REFERENCES events (id),
            available INTEGER NOT NULL CHECK (available >= 0)
        );

        -- Phase 2: one row per reserved ticket. The primary key is the overselling guard when Redis
        -- decides: the same ticket number cannot be recorded twice for an event, and distinct numbers
        -- never wait on each other's lock.
        CREATE TABLE IF NOT EXISTS reservations (
            event_id      TEXT NOT NULL REFERENCES events (id),
            ticket_number INTEGER NOT NULL CHECK (ticket_number >= 0),
            reserved_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
            PRIMARY KEY (event_id, ticket_number)
        );
        """;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        const int maxAttempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = await dataSource.OpenConnectionAsync(ct);
                await connection.ExecuteAsync(new CommandDefinition(Schema, cancellationToken: ct));
                logger.LogInformation("Database schema is ready.");
                return;
            }
            catch (NpgsqlException) when (attempt < maxAttempts)
            {
                logger.LogWarning("Database not ready (attempt {Attempt}/{Max}); retrying in 2s...", attempt, maxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }
}
