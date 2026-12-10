using StackExchange.Redis;

namespace MiniResp.Conformance;

public sealed class ClientConformanceTests(ReferenceServer reference)
{
    public static TheoryData<string> Targets => ["miniresp-tcp", "miniresp-in-memory", "reference"];

    [Theory]
    [MemberData(nameof(Targets))]
    public async Task Multiplexer_round_trips_strings_hashes_and_transactions_on_every_target(string target)
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var multiplexer = await ConnectAsync(target, server);
        var database = multiplexer.GetDatabase();
        var key = new RedisKey($"smoke:{Guid.NewGuid():N}");
        var timeToLive = TimeSpan.FromSeconds(30);

        Assert.True(await database.StringSetAsync(key, "value", timeToLive));
        Assert.Equal("value", await database.StringGetAsync(key));
        var ttl = Assert.NotNull(await database.KeyTimeToLiveAsync(key));
        Assert.InRange(ttl, TimeSpan.FromMilliseconds(1), timeToLive);
        Assert.True(await database.KeyDeleteAsync(key));
        Assert.False((await database.StringGetAsync(key)).HasValue);

        var hashKey = new RedisKey($"{key}:hash");
        await database.HashSetAsync(hashKey, [new("name", "ada"), new("visits", 1)]);
        Assert.Equal(2, await database.HashIncrementAsync(hashKey, "visits"));
        Assert.Equal("ada", await database.HashGetAsync(hashKey, "name"));
        Assert.Equal(2, (await database.HashGetAllAsync(hashKey)).Length);

        var transaction = database.CreateTransaction();
        transaction.AddCondition(Condition.KeyNotExists(key));
        _ = transaction.StringSetAsync(key, "from transaction");
        _ = transaction.HashSetAsync(hashKey, "name", "grace");
        Assert.True(await transaction.ExecuteAsync());
        Assert.Equal("from transaction", await database.StringGetAsync(key));

        var conflicting = database.CreateTransaction();
        conflicting.AddCondition(Condition.StringEqual(key, "stale value"));
        _ = conflicting.StringSetAsync(key, "never");
        _ = conflicting.HashSetAsync(hashKey, "name", "never");
        Assert.False(await conflicting.ExecuteAsync());
        Assert.Equal("from transaction", await database.StringGetAsync(key));
        Assert.Equal("grace", await database.HashGetAsync(hashKey, "name"));
    }

    private async Task<ConnectionMultiplexer> ConnectAsync(string target, MiniRespServer server) => target switch
    {
        "miniresp-tcp" => await ConnectionMultiplexer.ConnectAsync(server.EndPoint.ToString()),
        "miniresp-in-memory" => await ConnectionMultiplexer.ConnectAsync(InMemoryConfiguration(server)),
        "reference" => await ConnectionMultiplexer.ConnectAsync(ReferenceConfiguration()),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };

    private ConfigurationOptions ReferenceConfiguration()
    {
        var configuration = new ConfigurationOptions();
        configuration.EndPoints.Add(reference.EndPoint);
        return configuration;
    }

    private static ConfigurationOptions InMemoryConfiguration(MiniRespServer server) =>
        StackExchangeRedis.MiniRespServerExtensions.CreateInMemoryConfiguration(server);
}
