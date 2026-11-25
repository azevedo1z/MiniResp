namespace RushHour.Api.Infrastructure;

/// <summary>
/// Timeout and circuit breaker applied to every Redis call (section "Redis:Resilience").
/// Polly validates the ranges when the pipeline is built, so bad values fail at startup.
/// </summary>
public sealed class RedisResilienceOptions
{
    public const string SectionName = "Redis:Resilience";

    /// <summary>How long a single Redis call may take before it counts as a failure.</summary>
    public TimeSpan Timeout { get; init; }

    /// <summary>Share of failed calls, within <see cref="SamplingDuration"/>, that opens the circuit.</summary>
    public double FailureRatio { get; init; }

    /// <summary>Minimum calls within <see cref="SamplingDuration"/> before the circuit may open.</summary>
    public int MinimumThroughput { get; init; }

    /// <summary>Window in which failures are counted.</summary>
    public TimeSpan SamplingDuration { get; init; }

    /// <summary>How long the circuit stays open (failing fast) before letting test calls through.</summary>
    public TimeSpan BreakDuration { get; init; }
}
