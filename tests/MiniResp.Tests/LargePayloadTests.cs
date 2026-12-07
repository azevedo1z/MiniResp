using MiniResp.Testing;

namespace MiniResp.Tests;

public sealed class LargePayloadTests
{
    private static readonly string LargeValue = new('x', 200 * 1024);

    [Theory]
    [InlineData("tcp")]
    [InlineData("in-memory")]
    public async Task Value_larger_than_the_pipe_buffers_round_trips(string transport)
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var client = transport == "tcp"
            ? await RespConnection.ConnectAsync(server.EndPoint)
            : new RespConnection(server.ConnectInMemory());

        Assert.Equal("+OK\r\n", await client.SendAsync("SET", "k", LargeValue));

        Assert.Equal($"${LargeValue.Length}\r\n{LargeValue}\r\n", await client.SendAsync("GET", "k"));
        Assert.Equal(LargeValue, server.StringGet("k"));
    }
}
