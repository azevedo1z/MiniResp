namespace MiniResp.Tests.Protocol;

public sealed class RequestHandlingTests : ServerTest
{
    [Fact]
    public async Task Inline_command_is_executed()
    {
        await Client.WriteAsync("ECHO \"a b\"\r\n");

        Assert.Equal("$3\r\na b\r\n", await Client.ReadReplyAsync());
    }

    [Fact]
    public async Task Pipelined_commands_reply_in_order()
    {
        await Client.WriteAsync("*1\r\n$4\r\nPING\r\n*2\r\n$4\r\nECHO\r\n$1\r\nz\r\nPING\r\n");

        Assert.Equal("+PONG\r\n", await Client.ReadReplyAsync());
        Assert.Equal("$1\r\nz\r\n", await Client.ReadReplyAsync());
        Assert.Equal("+PONG\r\n", await Client.ReadReplyAsync());
    }

    [Fact]
    public async Task Protocol_error_replies_and_closes_the_connection()
    {
        await Client.WriteAsync("*1\r\n$4\r\nPING\r\n*1\r\n$x\r\n");

        Assert.Equal("+PONG\r\n", await Client.ReadReplyAsync());
        Assert.Equal("-ERR Protocol error: invalid bulk length\r\n", await Client.ReadReplyAsync());
        Assert.True(await Client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Protocol_error_echoes_a_non_ascii_byte_unchanged()
    {
        await Client.WriteAsync("*1\r\nÿ3\r\n");

        Assert.Equal("-ERR Protocol error: expected '$', got 'ÿ'\r\n", await Client.ReadReplyAsync());
    }
}
