namespace MiniResp.Tests.Commands;

public sealed class ConnectionCommandsTests : ServerTest
{
    [Theory]
    [InlineData("PING", "+PONG\r\n")]
    [InlineData("ping", "+PONG\r\n")]
    [InlineData("PING hello", "$5\r\nhello\r\n")]
    [InlineData("PING a b", "-ERR wrong number of arguments for 'ping' command\r\n")]
    [InlineData("ECHO hi", "$2\r\nhi\r\n")]
    [InlineData("ECHO", "-ERR wrong number of arguments for 'echo' command\r\n")]
    [InlineData("ECHO a b", "-ERR wrong number of arguments for 'echo' command\r\n")]
    [InlineData("SELECT 15", "+OK\r\n")]
    [InlineData("SELECT 16", "-ERR DB index is out of range\r\n")]
    [InlineData("SELECT -1", "-ERR DB index is out of range\r\n")]
    [InlineData("SELECT x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SELECT 01", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SELECT", "-ERR wrong number of arguments for 'select' command\r\n")]
    public async Task Ping_echo_and_select_reply_or_reject_invalid_arguments(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Quit_replies_ok_and_closes_the_connection()
    {
        Assert.Equal("+OK\r\n", await SendAsync("QUIT"));
        Assert.True(await Client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Quit_ignores_its_arguments()
    {
        Assert.Equal("+OK\r\n", await SendAsync("QUIT now"));
    }

    [Fact]
    public async Task Each_connection_gets_its_own_increasing_id()
    {
        await using var other = await ConnectAnotherClientAsync();

        Assert.Equal(":1\r\n", await SendAsync("CLIENT ID"));
        Assert.Equal(":2\r\n", await other.SendAsync("CLIENT", "ID"));
    }
}
