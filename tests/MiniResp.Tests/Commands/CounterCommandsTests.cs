namespace MiniResp.Tests.Commands;

public sealed class CounterCommandsTests : FakeClockServerTest
{
    [Fact]
    public async Task Counters_start_at_zero_and_move_by_the_increment()
    {
        Assert.Equal(":1\r\n", await SendAsync("INCR k"));
        Assert.Equal(":2\r\n", await SendAsync("INCR k"));
        Assert.Equal(":12\r\n", await SendAsync("INCRBY k 10"));
        Assert.Equal(":11\r\n", await SendAsync("DECR k"));
        Assert.Equal(":6\r\n", await SendAsync("DECRBY k 5"));
        Assert.Equal("$1\r\n6\r\n", await SendAsync("GET k"));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("01")]
    [InlineData("1.0")]
    [InlineData("-0")]
    [InlineData("99999999999999999999")]
    public async Task Counter_on_a_value_that_is_not_a_canonical_integer_is_rejected(string value)
    {
        Server.StringSet("k", value);

        Assert.Equal("-ERR value is not an integer or out of range\r\n", await SendAsync("INCR k"));
        Assert.Equal(value, Server.StringGet("k"));
    }

    [Theory]
    [InlineData("9223372036854775807", "INCR k", "-ERR increment or decrement would overflow\r\n")]
    [InlineData("-9223372036854775808", "DECR k", "-ERR increment or decrement would overflow\r\n")]
    [InlineData("0", "DECRBY k -9223372036854775808", "-ERR decrement would overflow\r\n")]
    [InlineData("0", "INCRBY k x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("0", "INCRBY k 01", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("0", "INCRBY k", "-ERR wrong number of arguments for 'incrby' command\r\n")]
    [InlineData("0", "DECRBY k 1 2", "-ERR wrong number of arguments for 'decrby' command\r\n")]
    public async Task Counter_errors_leave_the_value_unchanged(string value, string command, string expectedReply)
    {
        Server.StringSet("k", value);

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(value, Server.StringGet("k"));
    }

    [Fact]
    public async Task Decrby_of_the_largest_integer_reaches_its_negation()
    {
        Assert.Equal(":-9223372036854775807\r\n", await SendAsync("DECRBY k 9223372036854775807"));
    }

    [Theory]
    [InlineData("INCR h")]
    [InlineData("INCRBYFLOAT h 1")]
    public async Task Counter_on_a_hash_is_wrongtype(string command)
    {
        Server.HashSet("h", "f", "v");

        Assert.Equal(WrongType, await SendAsync(command));
    }

    [Fact]
    public async Task Counters_keep_the_time_to_live()
    {
        await SendAsync("SET n 5 EX 100");

        Assert.Equal(":6\r\n", await SendAsync("INCR n"));
        Assert.Equal("$3\r\n7.5\r\n", await SendAsync("INCRBYFLOAT n 1.5"));
        Assert.Equal(":100\r\n", await SendAsync("TTL n"));
    }

    [Fact]
    public async Task Incrbyfloat_returns_and_stores_the_long_double_sum_with_up_to_17_decimals()
    {
        Assert.Equal("$3\r\n0.1\r\n", await SendAsync("INCRBYFLOAT k 0.1"));
        Assert.Equal("$3\r\n0.3\r\n", await SendAsync("INCRBYFLOAT k 0.2"));
        Server.StringSet("k", "12345.6789");

        Assert.Equal("$23\r\n12345.77889999999999926\r\n", await SendAsync("INCRBYFLOAT k 0.1"));
        Assert.Equal("12345.77889999999999926", Server.StringGet("k"));
    }

    [Theory]
    [InlineData("abc", "1", "-ERR value is not a valid float\r\n")]
    [InlineData("1", "abc", "-ERR value is not a valid float\r\n")]
    [InlineData("1", "nan", "-ERR value is not a valid float\r\n")]
    [InlineData("1", "1e5000", "-ERR value is not a valid float\r\n")]
    [InlineData("1", "inf", "-ERR increment would produce NaN or Infinity\r\n")]
    [InlineData("inf", "1", "-ERR increment would produce NaN or Infinity\r\n")]
    public async Task Incrbyfloat_rejects_what_is_not_a_finite_float(string value, string increment, string expectedReply)
    {
        Server.StringSet("k", value);

        Assert.Equal(expectedReply, await SendAsync($"INCRBYFLOAT k {increment}"));
        Assert.Equal(value, Server.StringGet("k"));
    }
}
