using Microsoft.Extensions.Options;
using Polly;
using Polly.CircuitBreaker;
using RushHour.Api.Abstractions;

namespace RushHour.Api.Infrastructure;

public static class InventoryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IInventoryStore"/> chosen by "Inventory:Store" (default Postgres),
    /// so both phases can be measured with the same load test. Returns the chosen backend.
    /// </summary>
    public static InventoryBackend AddInventoryStore(this IServiceCollection services, IConfiguration configuration)
    {
        var backend = configuration.GetValue("Inventory:Store", InventoryBackend.Postgres);

        if (backend == InventoryBackend.Postgres)
        {
            services.AddSingleton<IInventoryStore, PostgresInventoryStore>();
            return backend;
        }

        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Redis")))
            throw new InvalidOperationException("Inventory:Store is Redis, but connection string 'Redis' is missing.");

        services.Configure<RedisResilienceOptions>(configuration.GetSection(RedisResilienceOptions.SectionName));
        services.AddResiliencePipeline(RedisInventoryStore.PipelineKey, (pipeline, context) =>
        {
            var options = context.ServiceProvider.GetRequiredService<IOptions<RedisResilienceOptions>>().Value;

            // The breaker is added first, so it wraps the timeout and counts timeouts as failures.
            pipeline
                .AddCircuitBreaker(new CircuitBreakerStrategyOptions
                {
                    FailureRatio = options.FailureRatio,
                    MinimumThroughput = options.MinimumThroughput,
                    SamplingDuration = options.SamplingDuration,
                    BreakDuration = options.BreakDuration
                })
                .AddTimeout(options.Timeout);
        });
        services.AddSingleton<IInventoryStore, RedisInventoryStore>();

        return backend;
    }
}
