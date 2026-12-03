using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using Polly;
using Polly.Registry;
using RushHour.Api.Abstractions;
using StackExchange.Redis;

namespace RushHour.Api.Infrastructure;

/// <summary>
/// Phase 2. Redis decides who gets a ticket (atomic, in memory); PostgreSQL keeps the durable
/// record, one row per ticket in <c>reservations</c>, whose (event_id, ticket_number) primary key
/// rejects a ticket sold twice. Every Redis call goes through the resilience pipeline: when Redis
/// cannot answer, the store fails closed with <see cref="InventoryUnavailableException"/>.
/// </summary>
public sealed class RedisInventoryStore(
    IConnectionMultiplexer redis,
    NpgsqlDataSource dataSource,
    ResiliencePipelineProvider<string> pipelines,
    IOptions<RedisResilienceOptions> resilienceOptions,
    ILogger<RedisInventoryStore> logger) : IInventoryStore
{
    public const string PipelineKey = "redis";

    // Outcomes returned by ReserveScript as {status, value}.
    private const int ScriptKeyMissing = 0;
    private const int ScriptSoldOut = 1;
    private const int ScriptReserved = 2;

    /// <summary>
    /// The CAS, run atomically inside Redis: check what is left and decrement only if it is enough.
    /// Returns {status, remaining}: what is left now when sold out, what is left after the purchase when reserved.
    /// </summary>
    private const string ReserveScript =
        """
        local available = redis.call('GET', KEYS[1])
        if not available then
            return {0, 0}
        end

        available = tonumber(available)
        local quantity = tonumber(ARGV[1])
        if available < quantity then
            return {1, available}
        end

        return {2, redis.call('DECRBY', KEYS[1], quantity)}
        """;

    /// <summary>One row per ticket in the range lowestTicket..highestTicket.</summary>
    private const string InsertTicketsSql =
        """
        INSERT INTO reservations (event_id, ticket_number)
        SELECT @eventId, generate_series(@lowestTicket, @highestTicket)
        """;

    /// <summary>A ticket-number conflict is resolved by the next attempt, which gets fresh numbers.</summary>
    private static readonly TimeSpan TicketConflictRetryAfter = TimeSpan.FromSeconds(1);

    private readonly ResiliencePipeline _pipeline = pipelines.GetPipeline(PipelineKey);

    public Task InitializeAsync(string eventId, int capacity, CancellationToken ct = default) =>
        ExecuteRedisAsync((db, token) => db.StringSetAsync(AvailableKey(eventId), capacity).WaitAsync(token), ct);

    public async Task<int?> GetAvailableAsync(string eventId, CancellationToken ct = default)
    {
        var value = await ExecuteRedisAsync((db, token) => db.StringGetAsync(AvailableKey(eventId)).WaitAsync(token), ct);
        return value.IsNull ? null : (int)value;
    }

    /// <summary>
    /// Redis decides; only then is the sale recorded in PostgreSQL, and only after that commit is the
    /// reservation confirmed. Round 1: a missing key is reported as NotFound; rebuilding the balance
    /// from PostgreSQL when Redis lost its data is still to do.
    /// </summary>
    public async Task<ReserveResult> TryReserveAsync(string eventId, int quantity, CancellationToken ct = default)
    {
        var reply = await ExecuteRedisAsync(
            (db, token) => db.ScriptEvaluateAsync(ReserveScript, [AvailableKey(eventId)], [quantity]).WaitAsync(token),
            ct);

        var outcome = (RedisResult[]?)reply
            ?? throw new InvalidOperationException("Reserve script returned no reply.");
            
        var status = (int)outcome[0];
        var remaining = (int)outcome[1];

        return status switch
        {
            ScriptKeyMissing => new ReserveResult(ReserveStatus.NotFound, 0),
            ScriptSoldOut => new ReserveResult(ReserveStatus.SoldOut, remaining),
            ScriptReserved => await RecordTicketsAsync(eventId, remaining, quantity, ct),
            _ => throw new InvalidOperationException($"Unexpected reserve script status {status}.")
        };
    }

    /// <summary>
    /// Records the tickets Redis granted. Tickets are never handed back to Redis: with numbered tickets,
    /// an INCRBY would not return these specific numbers under concurrency. A failure here loses them
    /// (selling less than capacity), which is the safe direction.
    /// </summary>
    private async Task<ReserveResult> RecordTicketsAsync(string eventId, int remaining, int quantity, CancellationToken ct)
    {
        var lowestTicket = remaining;
        var highestTicket = remaining + quantity - 1;
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(ct);
            await connection.ExecuteAsync(new CommandDefinition(
                InsertTicketsSql, new { eventId, lowestTicket, highestTicket }, cancellationToken: ct));

            return new ReserveResult(ReserveStatus.Reserved, remaining);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            logger.LogWarning(
                "Tickets {LowestTicket}-{HighestTicket} of event {EventId} were already sold; Redis balance is out of sync.",
                lowestTicket, highestTicket, eventId);
            throw new InventoryUnavailableException(
                "Ticket numbers already sold; try again.", TicketConflictRetryAfter, ex);
        }
        catch (NpgsqlException ex) when (ex.IsTransient)
        {
            logger.LogWarning(ex,
                "Could not record tickets {LowestTicket}-{HighestTicket} of event {EventId}; {Quantity} ticket(s) lost.",
                lowestTicket, highestTicket, eventId, quantity);
            throw new InventoryUnavailableException(
                "The reservation could not be recorded; try again.", resilienceOptions.Value.BreakDuration, ex);
        }
    }

    private static RedisKey AvailableKey(string eventId) => $"inventory:{eventId}:available";

    /// <summary>
    /// Runs one Redis call under the timeout and circuit breaker. StackExchange.Redis does not observe
    /// cancellation tokens, so each call must end with <c>.WaitAsync(token)</c>: that is what lets the
    /// timeout abandon it. An abandoned call may still run on the server, so a timeout means
    /// "unknown outcome", not "did not happen".
    /// </summary>
    private async Task<T> ExecuteRedisAsync<T>(Func<IDatabase, CancellationToken, Task<T>> call, CancellationToken ct)
    {
        try
        {
            return await _pipeline.ExecuteAsync(
                static async (state, token) => await state.call(state.db, token),
                (call, db: redis.GetDatabase()),
                ct);
        }
        catch (Exception ex) when (ex is ExecutionRejectedException or RedisException or TimeoutException)
        {
            throw new InventoryUnavailableException(
                "Redis cannot decide right now; failing closed.", resilienceOptions.Value.BreakDuration, ex);
        }
    }
}
