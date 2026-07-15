using RushHour.Api.Domain;

namespace RushHour.Api.Abstractions;

/// <summary>
/// Durable source of truth for event metadata (name, capacity, ...).
/// </summary>
public interface IEventCatalog
{
    Task<Event> CreateAsync(string name, int capacity, CancellationToken ct = default);

    Task<Event?> GetAsync(string id, CancellationToken ct = default);
}
