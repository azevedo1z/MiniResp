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
    IOptions<RedisResilienceOptions> resilienceOptions) : IInventoryStore
{
    public const string PipelineKey = "redis";

    private readonly ResiliencePipeline _pipeline = pipelines.GetPipeline(PipelineKey);

    public Task InitializeAsync(string eventId, int capacity, CancellationToken ct = default) =>
        ExecuteRedisAsync((db, token) => db.StringSetAsync(AvailableKey(eventId), capacity).WaitAsync(token), ct);

    public async Task<int?> GetAvailableAsync(string eventId, CancellationToken ct = default)
    {
        var value = await ExecuteRedisAsync((db, token) => db.StringGetAsync(AvailableKey(eventId)).WaitAsync(token), ct);
        return value.IsNull ? null : (int)value;
    }

    public Task<ReserveResult> TryReserveAsync(string eventId, int quantity, CancellationToken ct = default)
    {
        // THE TASK (Phase 2):
        // 1. In Redis, atomically check and decrement AvailableKey(eventId) by `quantity` (Lua script).
        //    Route the call through ExecuteRedisAsync, and end it with .WaitAsync(token) so the timeout works.
        // 2. For each ticket granted, INSERT one row into `reservations` (event_id, ticket_number), using
        //    `dataSource`. The primary key rejects a ticket number that was already sold.
        // 3. Decide what happens when the INSERT fails after the decrement, and where the right balance
        //    comes from when the key does not exist (e.g. after Redis lost its data).
        // Return: Reserved (with the new remaining), SoldOut (with the current value), or NotFound.
        throw new NotImplementedException();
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
