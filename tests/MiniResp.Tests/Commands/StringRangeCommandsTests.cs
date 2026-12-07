namespace MiniResp.Tests.Commands;

public sealed class StringRangeCommandsTests : FakeClockServerTest
{
    [Theory]
    [InlineData("APPEND h x")]
    [InlineData("STRLEN h")]
    [InlineData("GETRANGE h 0 1")]
    [InlineData("SETRANGE h 0 x")]
    public async Task String_range_command_on_a_hash_is_wrongtype(string command)
    {
        Server.HashSet("h", "f", "v");

        Assert.Equal(WrongType, await SendAsync(command));
        Assert.Equal("v", Server.HashGet("h", "f"));
    }

    [Fact]
    public async Task Append_creates_or_extends_and_keeps_the_expiry()
    {
        Assert.Equal(":3\r\n", await SendAsync("APPEND k abc"));
        await SendAsync("EXPIRE k 100");

        Assert.Equal(":6\r\n", await SendAsync("APPEND k def"));
        Assert.Equal("abcdef", Server.StringGet("k"));
        Assert.Equal(":6\r\n", await SendAsync("STRLEN k"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));
        Assert.Equal(":0\r\n", await SendAsync("STRLEN missing"));
    }

    [Theory]
    [InlineData("0 3", "$4\r\nHell\r\n")]
    [InlineData("-3 -1", "$3\r\nllo\r\n")]
    [InlineData("0 -1", "$5\r\nHello\r\n")]
    [InlineData("10 20", "$0\r\n\r\n")]
    [InlineData("3 1", "$0\r\n\r\n")]
    [InlineData("-100 100", "$5\r\nHello\r\n")]
    [InlineData("0 -100", "$1\r\nH\r\n")]
    [InlineData("-1 -2", "$0\r\n\r\n")]
    [InlineData("-100 -200", "$0\r\n\r\n")]
    [InlineData("-100 -6", "$1\r\nH\r\n")]
    [InlineData("4 4", "$1\r\no\r\n")]
    [InlineData("5 5", "$0\r\n\r\n")]
    [InlineData("-9223372036854775808 9223372036854775807", "$5\r\nHello\r\n")]
    [InlineData("x 1", "-ERR value is not an integer or out of range\r\n")]
    public async Task Getrange_clamps_offsets_to_the_string_bounds(string range, string expectedReply)
    {
        await SendAsync("SET k Hello");

        Assert.Equal(expectedReply, await SendAsync($"GETRANGE k {range}"));
    }

    [Fact]
    public async Task Getrange_of_a_missing_key_is_empty()
    {
        Assert.Equal("$0\r\n\r\n", await SendAsync("GETRANGE missing 0 1"));
    }

    [Fact]
    public async Task Setrange_overwrites_and_pads_with_zero_bytes()
    {
        await SendAsync("SET k Hello EX 100");

        Assert.Equal(":11\r\n", await SendAsync("SETRANGE k 6 World"));
        Assert.Equal(":11\r\n", await SendAsync("SETRANGE k 1 a"));
        Assert.Equal("$11\r\nHallo\0World\r\n", await SendAsync("GET k"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));
        Assert.Equal(":4\r\n", await SendAsync("SETRANGE missing 3 x"));
        Assert.Equal("$4\r\n\0\0\0x\r\n", await SendAsync("GET missing"));
    }

    [Fact]
    public async Task Setrange_with_an_empty_value_creates_nothing()
    {
        Assert.Equal(":0\r\n", await Client.SendAsync("SETRANGE", "n", "10", ""));
        Assert.False(Server.Exists("n"));
        await SendAsync("SET k abc");
        Assert.Equal(":3\r\n", await Client.SendAsync("SETRANGE", "k", "0", ""));
    }

    [Theory]
    [InlineData("SETRANGE k -1 x", "-ERR offset is out of range\r\n")]
    [InlineData("SETRANGE k x x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SETRANGE k 536870912 x", "-ERR string exceeds maximum allowed size (proto-max-bulk-len)\r\n")]
    [InlineData("SETRANGE k 9223372036854775807 x", "-ERR string exceeds maximum allowed size (proto-max-bulk-len)\r\n")]
    [InlineData("SETRANGE k 1", "-ERR wrong number of arguments for 'setrange' command\r\n")]
    public async Task Setrange_rejects_invalid_offsets_and_a_missing_value(string command, string expectedReply)
    {
        await SendAsync("SET k abc");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal("abc", Server.StringGet("k"));
    }
}
