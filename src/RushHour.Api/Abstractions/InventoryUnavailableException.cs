namespace RushHour.Api.Abstractions;

/// <summary>
/// The inventory backend cannot decide right now (unreachable, timed out, or circuit open).
/// Callers must fail closed: never sell without a decision. <see cref="RetryAfter"/> hints
/// when it is worth trying again.
/// </summary>
public sealed class InventoryUnavailableException(string message, TimeSpan retryAfter, Exception? innerException = null)
    : Exception(message, innerException)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
