using StackExchange.Redis;

namespace MiniResp.Tests.Clients;

public sealed class StackExchangeRedisTcpTests
{
    [Fact]
    public async Task Multiplexer_connects_over_tcp_with_default_options()
    {
        await using var server = await MiniRespServer.StartAsync();

        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(server.EndPoint.ToString());

        Assert.True(multiplexer.IsConnected);
        Assert.True(await multiplexer.GetDatabase().PingAsync() >= TimeSpan.Zero);
    }

    [Fact]
    public async Task Multiplexer_negotiates_resp2_and_sees_a_standalone_primary()
    {
        await using var server = await MiniRespServer.StartAsync();

        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(server.EndPoint.ToString());

        var connectedServer = multiplexer.GetServer(server.EndPoint);
        Assert.Equal(RedisProtocol.Resp2, connectedServer.Protocol);
        Assert.Equal(ServerType.Standalone, connectedServer.ServerType);
        Assert.False(connectedServer.IsReplica);
        Assert.Equal(new Version(8, 12, 0), connectedServer.Version);
        Assert.Equal(16, connectedServer.DatabaseCount);
    }
}
