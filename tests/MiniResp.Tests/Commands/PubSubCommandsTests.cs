namespace MiniResp.Tests.Commands;

public sealed class PubSubCommandsTests : ServerTest
{
    [Fact]
    public async Task Subscribe_acknowledges_each_channel_with_the_running_count()
    {
        Assert.Equal("*3\r\n$9\r\nsubscribe\r\n$1\r\na\r\n:1\r\n", await SendAsync("SUBSCRIBE a b"));
        Assert.Equal("*3\r\n$9\r\nsubscribe\r\n$1\r\nb\r\n:2\r\n", await Client.ReadReplyAsync());
    }

    [Fact]
    public async Task Subscribing_twice_to_a_channel_counts_it_once()
    {
        Assert.Equal("*3\r\n$9\r\nsubscribe\r\n$1\r\na\r\n:1\r\n", await SendAsync("SUBSCRIBE a a"));
        Assert.Equal("*3\r\n$9\r\nsubscribe\r\n$1\r\na\r\n:1\r\n", await Client.ReadReplyAsync());
    }

    [Fact]
    public async Task Subscribe_without_a_channel_is_an_argument_count_error()
    {
        Assert.Equal("-ERR wrong number of arguments for 'subscribe' command\r\n", await SendAsync("SUBSCRIBE"));
    }

    [Fact]
    public async Task Subscribed_connection_answers_ping_in_pubsub_form_and_rejects_other_commands()
    {
        await SendAsync("SUBSCRIBE a");

        Assert.Equal("*2\r\n$4\r\npong\r\n$0\r\n\r\n", await SendAsync("PING"));
        Assert.Equal("*2\r\n$4\r\npong\r\n$1\r\nx\r\n", await SendAsync("PING x"));
        Assert.Equal(
            "-ERR Can't execute 'select': only (P|S)SUBSCRIBE / (P|S)UNSUBSCRIBE / PING / QUIT / RESET are allowed in this context\r\n",
            await SendAsync("SELECT 1"));
        Assert.Equal("-ERR wrong number of arguments for 'echo' command\r\n", await SendAsync("ECHO"));
        Assert.Equal("-ERR unknown command 'FOO', with args beginning with: 'x' \r\n", await SendAsync("FOO x"));
    }

    [Fact]
    public async Task Unsubscribe_without_channels_leaves_every_channel()
    {
        await SendAsync("SUBSCRIBE a");

        Assert.Equal("*3\r\n$11\r\nunsubscribe\r\n$1\r\na\r\n:0\r\n", await SendAsync("UNSUBSCRIBE"));
        Assert.Equal("+PONG\r\n", await SendAsync("PING"));
    }

    [Theory]
    [InlineData("UNSUBSCRIBE", "*3\r\n$11\r\nunsubscribe\r\n$-1\r\n:0\r\n")]
    [InlineData("UNSUBSCRIBE a", "*3\r\n$11\r\nunsubscribe\r\n$1\r\na\r\n:0\r\n")]
    public async Task Unsubscribe_when_not_subscribed_reports_zero_channels(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }
}
