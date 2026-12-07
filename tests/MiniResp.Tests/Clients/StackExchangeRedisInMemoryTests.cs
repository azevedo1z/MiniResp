using MiniResp.StackExchangeRedis;
using StackExchange.Redis;

namespace MiniResp.Tests.Clients;

public sealed class StackExchangeRedisInMemoryTests
{
    [Fact]
    public async Task Multiplexer_connects_through_the_in_memory_tunnel()
    {
        await using var server = await MiniRespServer.StartAsync();

        await using var multiplexer = await ConnectionMultiplexer.ConnectAsync(server.CreateInMemoryConfiguration());

        Assert.True(multiplexer.IsConnected);
        Assert.True(await multiplexer.GetDatabase().PingAsync() >= TimeSpan.Zero);
        Assert.Equal(RedisProtocol.Resp2, multiplexer.GetServer(server.EndPoint).Protocol);
    }

    [Fact]
    public async Task Configuration_uses_the_miniresp_tunnel_and_the_server_endpoint()
    {
        await using var server = await MiniRespServer.StartAsync();

        var configuration = server.CreateInMemoryConfiguration();

        Assert.IsType<MiniRespTunnel>(configuration.Tunnel);
        Assert.Equal([server.EndPoint], configuration.EndPoints);
    }

    [Fact]
    public async Task Tunnel_needs_no_socket()
    {
        await using var server = await MiniRespServer.StartAsync();
        var tunnel = new MiniRespTunnel(server);

        Assert.Null(await tunnel.GetSocketConnectEndpointAsync(server.EndPoint, CancellationToken.None));
    }
}
