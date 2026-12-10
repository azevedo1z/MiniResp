using System.Net;
using System.Net.Sockets;
using MiniResp.Testing;

namespace MiniResp.Tests;

public sealed class ServerLifetimeTests
{
    [Fact]
    public async Task Server_listens_on_loopback_on_a_port_chosen_by_the_system()
    {
        await using var server = await MiniRespServer.StartAsync();

        Assert.Equal(IPAddress.Loopback, server.EndPoint.Address);
        Assert.NotEqual(0, server.EndPoint.Port);
    }

    [Fact]
    public async Task Null_options_start_a_server_with_the_defaults()
    {
        await using var server = await MiniRespServer.StartAsync(options: null);
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);

        Assert.Equal("+PONG\r\n", await client.SendAsync("PING"));
    }

    [Fact]
    public async Task Two_servers_have_separate_endpoints_and_unknown_command_lists()
    {
        await using var first = await MiniRespServer.StartAsync();
        await using var second = await MiniRespServer.StartAsync();
        await using var firstClient = await RespConnection.ConnectAsync(first.EndPoint);

        await firstClient.SendAsync("FOO");

        Assert.NotEqual(first.EndPoint, second.EndPoint);
        Assert.Single(first.UnknownCommands);
        Assert.Empty(second.UnknownCommands);
    }

    [Fact]
    public async Task Two_servers_keep_separate_keys_and_connection_ids()
    {
        await using var first = await MiniRespServer.StartAsync();
        await using var second = await MiniRespServer.StartAsync();
        await using var firstClient = await RespConnection.ConnectAsync(first.EndPoint);
        await using var secondClient = await RespConnection.ConnectAsync(second.EndPoint);

        await firstClient.SendAsync("SET", "k", "v");

        Assert.Equal("$-1\r\n", await secondClient.SendAsync("GET", "k"));
        Assert.Equal(":1\r\n", await secondClient.SendAsync("CLIENT", "ID"));
    }

    [Fact]
    public async Task Null_time_provider_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => MiniRespServer.StartAsync(new MiniRespOptions { TimeProvider = null! }));
    }

    [Fact]
    public async Task Clock_that_throws_during_an_accessor_does_not_leave_the_server_locked()
    {
        var clock = new FailingTimeProvider();
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { TimeProvider = clock });
        clock.Fails = true;
        Assert.Throws<InvalidOperationException>(() => server.StringGet("k"));
        clock.Fails = false;

        var value = "not read";
        var other = new Thread(() => value = server.StringGet("k"));
        other.Start();

        Assert.True(other.Join(TimeSpan.FromSeconds(5)), "Another thread could not take the engine lock.");
        Assert.Null(value);
    }

    [Fact]
    public async Task Disposing_completes_while_a_client_never_reads_its_replies()
    {
        var server = await MiniRespServer.StartAsync();
        server.StringSet("big", new string('x', 4 * 1024 * 1024));
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);
        for (var request = 0; request < 8; request++)
            await client.WriteAsync("GET big\r\n");

        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Client_that_resets_its_connection_does_not_disturb_the_server()
    {
        var server = await MiniRespServer.StartAsync();
        using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
        {
            await socket.ConnectAsync(server.EndPoint, TestContext.Current.CancellationToken);
            await socket.SendAsync("*1\r\n$4\r\nPING\r\n"u8.ToArray(), TestContext.Current.CancellationToken);
            socket.LingerState = new LingerOption(true, 0);
        }

        await using (var client = await RespConnection.ConnectAsync(server.EndPoint))
            Assert.Equal("+PONG\r\n", await client.SendAsync("PING"));

        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Disposing_the_server_closes_open_connections()
    {
        var server = await MiniRespServer.StartAsync();
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);
        await client.SendAsync("PING");

        await server.DisposeAsync();

        Assert.True(await client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Disposing_twice_is_harmless()
    {
        var server = await MiniRespServer.StartAsync();

        await server.DisposeAsync();
        await server.DisposeAsync();
    }

    private sealed class FailingTimeProvider : TimeProvider
    {
        public bool Fails { get; set; }

        public override DateTimeOffset GetUtcNow() => Fails ? throw new InvalidOperationException("The clock failed.") : base.GetUtcNow();
    }
}
