namespace RushHour.Api.Domain;

/// <summary>
/// An event whose tickets are sold under heavy contention.
/// Kept intentionally small; sections, pricing, schedule and others can be added as the design grows.
/// </summary>
public sealed record Event(string Id, string Name, int Capacity);
