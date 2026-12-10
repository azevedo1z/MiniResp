using MiniResp.Testing;

namespace MiniResp.Tests;

public sealed class InMemoryTransportTests
{
    [Fact]
    public async Task In_memory_stream_is_served_by_the_same_engine()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var tcpClient = await RespConnection.ConnectAsync(server.EndPoint);
        Assert.Equal(":1\r\n", await tcpClient.SendAsync("CLIENT", "ID"));
        await using var memoryClient = new RespConnection(server.ConnectInMemory());

        await memoryClient.SendAsync("FOO");

        Assert.Equal("+PONG\r\n", await memoryClient.SendAsync("PING"));
        Assert.Equal(":2\r\n", await memoryClient.SendAsync("CLIENT", "ID"));
        Assert.Equal(["FOO"], server.UnknownCommands);
    }

    [Fact]
    public async Task Each_stream_is_a_separate_connection()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var first = new RespConnection(server.ConnectInMemory());
        await using var second = new RespConnection(server.ConnectInMemory());

        await first.SendAsync("CLIENT", "SETNAME", "first");

        Assert.Equal("$-1\r\n", await second.SendAsync("CLIENT", "GETNAME"));
    }

    [Fact]
    public async Task Stream_reads_end_when_the_server_is_disposed()
    {
        var server = await MiniRespServer.StartAsync();
        await using var client = new RespConnection(server.ConnectInMemory());
        await client.SendAsync("PING");

        await server.DisposeAsync();

        Assert.True(await client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Stream_reads_end_after_quit()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var client = new RespConnection(server.ConnectInMemory());

        await client.SendAsync("QUIT");

        Assert.True(await client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Disposing_the_stream_ends_its_connection_so_the_server_stops_promptly()
    {
        var server = await MiniRespServer.StartAsync();
        var stream = server.ConnectInMemory();
        await using (var client = new RespConnection(stream))
            await client.SendAsync("PING");

        await server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Stream_is_a_readable_and_writable_non_seekable_stream()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var stream = server.ConnectInMemory();

        Assert.True(stream.CanRead);
        Assert.True(stream.CanWrite);
        Assert.False(stream.CanSeek);
    }

    [Fact]
    public async Task Connect_stream_after_dispose_throws()
    {
        var server = await MiniRespServer.StartAsync();
        await server.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(server.ConnectInMemory);
    }
}
