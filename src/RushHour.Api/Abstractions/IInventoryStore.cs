namespace RushHour.Api.Abstractions;

public enum ReserveStatus
{
    Reserved,
    SoldOut,
    NotFound
}

public readonly record struct ReserveResult(ReserveStatus Status, int Remaining);

/// <summary>
/// The hot path: decrement available inventory atomically under contention.
/// This is THE seam for system-design decisions; process-local, distributed lock,
/// optimistic CAS, Redis atomic decrement / Lua script, etc. The async signature
/// is deliberate so a network-backed implementation slots in without touching callers.
/// </summary>
public interface IInventoryStore
{
    Task InitializeAsync(string eventId, int capacity, CancellationToken ct = default);

    Task<int?> GetAvailableAsync(string eventId, CancellationToken ct = default);

    Task<ReserveResult> TryReserveAsync(string eventId, int quantity, CancellationToken ct = default);
}
