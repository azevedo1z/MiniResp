namespace RushHour.Api.Infrastructure;

/// <summary>Which <c>IInventoryStore</c> decides reservations (setting "Inventory:Store").</summary>
public enum InventoryBackend
{
    /// <summary>Phase 1: conditional UPDATE on one inventory row per event.</summary>
    Postgres,

    /// <summary>Phase 2: Redis decides, PostgreSQL records one row per ticket.</summary>
    Redis
}
