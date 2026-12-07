namespace MiniResp.Tests.Commands;

public sealed class StringCommandsTests : FakeClockServerTest
{
    [Fact]
    public async Task Set_then_get_returns_the_value()
    {
        Assert.Equal("+OK\r\n", await SendAsync("SET k v"));
        Assert.Equal("$1\r\nv\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Get_of_a_missing_key_is_null()
    {
        Assert.Equal("$-1\r\n", await SendAsync("GET missing"));
    }

    [Fact]
    public async Task Keys_and_values_are_binary_safe()
    {
        byte[] key = [0, 255, 13, 10];
        byte[] value = [128, 0, 1];

        await Client.SendAsync("SET"u8.ToArray(), key, value);

        Assert.Equal("$3\r\n\x80\0\x01\r\n", await Client.SendAsync("GET"u8.ToArray(), key));
        Assert.Equal("$-1\r\n", await Client.SendAsync("GET"u8.ToArray(), [0, 255, 13]));
    }

    [Theory]
    [InlineData("GET", "-ERR wrong number of arguments for 'get' command\r\n")]
    [InlineData("GET a b", "-ERR wrong number of arguments for 'get' command\r\n")]
    [InlineData("SET k", "-ERR wrong number of arguments for 'set' command\r\n")]
    [InlineData("SET k v w", "-ERR syntax error\r\n")]
    [InlineData("SET k v BOGUS", "-ERR syntax error\r\n")]
    [InlineData("SET k v NX XX", "-ERR syntax error\r\n")]
    [InlineData("SET k v EX 1 PX 1", "-ERR syntax error\r\n")]
    [InlineData("SET k v KEEPTTL EX 1", "-ERR syntax error\r\n")]
    [InlineData("SET k v EX", "-ERR syntax error\r\n")]
    [InlineData("SET k v EX 10 EX", "-ERR syntax error\r\n")]
    [InlineData("SET k v EX x NX XX", "-ERR syntax error\r\n")]
    [InlineData("SET k v BOGUS EX x", "-ERR syntax error\r\n")]
    [InlineData("SET k v EX x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SET k v EX 0", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v EX -1", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v PX 0", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v EXAT 0", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v PXAT -5", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v EX 9223372036854775", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v PX 9223372036854775807", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v EXAT 9223372036854776", "-ERR invalid expire time in 'set' command\r\n")]
    [InlineData("SET k v EX 0 GET", "-ERR invalid expire time in 'set' command\r\n")]
    public async Task Invalid_get_or_set_is_rejected_and_stores_nothing(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Theory]
    [InlineData("SET k v EX 10 EX 20", 20_000L)]
    [InlineData("SET k v ex 10", 10_000L)]
    [InlineData("SET k v PX 1500", 1_500L)]
    [InlineData("SET k v EXAT 1767225610", 10_000L)]
    [InlineData("SET k v PXAT 1767225600250", 250L)]
    [InlineData("SET k v PXAT 9223372036854775807", 9_223_372_036_854_775_807L - FakeClockStartUnixMilliseconds)]
    public async Task Set_with_an_expiry_sets_the_time_to_live(string command, long expectedMilliseconds)
    {
        Assert.Equal("+OK\r\n", await SendAsync(command));
        Assert.Equal($":{expectedMilliseconds}\r\n", await SendAsync("PTTL k"));
    }

    [Fact]
    public async Task Set_with_an_absolute_time_in_the_past_replies_ok_and_leaves_no_key()
    {
        Assert.Equal("+OK\r\n", await SendAsync("SET k v PXAT 1"));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Set_nx_only_sets_a_missing_key()
    {
        Assert.Equal("+OK\r\n", await SendAsync("SET k v NX"));
        Assert.Equal("$-1\r\n", await SendAsync("SET k w NX"));
        Assert.Equal("$1\r\nv\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Set_xx_only_sets_an_existing_key()
    {
        Assert.Equal("$-1\r\n", await SendAsync("SET k v XX"));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
        await SendAsync("SET k v");
        Assert.Equal("+OK\r\n", await SendAsync("SET k w XX"));
        Assert.Equal("$1\r\nw\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Set_get_returns_the_previous_value()
    {
        Assert.Equal("$-1\r\n", await SendAsync("SET k v GET"));
        Assert.Equal("$1\r\nv\r\n", await SendAsync("SET k w GET GET"));
        Assert.Equal("$1\r\nw\r\n", await SendAsync("SET k x NX GET"));
        Assert.Equal("$1\r\nw\r\n", await SendAsync("GET k"));
        Assert.Equal("$-1\r\n", await SendAsync("SET n x XX GET"));
        Assert.Equal("$-1\r\n", await SendAsync("GET n"));
    }

    [Fact]
    public async Task Set_accepts_a_repeated_nx_flag()
    {
        await SendAsync("SET k v");

        Assert.Equal("$-1\r\n", await SendAsync("SET k v NX NX"));
    }

    [Theory]
    [InlineData("SETEX k 100 v", 100_000L)]
    [InlineData("PSETEX k 1500 v", 1_500L)]
    public async Task Setex_and_psetex_set_the_value_with_a_time_to_live(string command, long expectedMilliseconds)
    {
        Assert.Equal("+OK\r\n", await SendAsync(command));
        Assert.Equal("$1\r\nv\r\n", await SendAsync("GET k"));
        Assert.Equal($":{expectedMilliseconds}\r\n", await SendAsync("PTTL k"));
    }

    [Theory]
    [InlineData("SETEX k 0 v", "-ERR invalid expire time in 'setex' command\r\n")]
    [InlineData("SETEX k -1 v", "-ERR invalid expire time in 'setex' command\r\n")]
    [InlineData("SETEX k 9223372036854775 v", "-ERR invalid expire time in 'setex' command\r\n")]
    [InlineData("SETEX k x v", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SETEX k 10", "-ERR wrong number of arguments for 'setex' command\r\n")]
    [InlineData("PSETEX k 0 v", "-ERR invalid expire time in 'psetex' command\r\n")]
    [InlineData("PSETEX k 9223372036854775807 v", "-ERR invalid expire time in 'psetex' command\r\n")]
    public async Task Setex_and_psetex_reject_invalid_times(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Plain_set_clears_the_time_to_live_and_keepttl_keeps_it()
    {
        await SendAsync("SET k v EX 100");
        Assert.Equal("+OK\r\n", await SendAsync("SET k w KEEPTTL"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));
        Assert.Equal("$1\r\nw\r\n", await SendAsync("SET k x GET KEEPTTL"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));

        await SendAsync("SET k y");

        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
    }

    [Fact]
    public async Task Keepttl_in_the_last_millisecond_before_expiry_keeps_the_new_value()
    {
        await SendAsync("SET k a PX 1000");
        Clock.Advance(TimeSpan.FromMilliseconds(1000));

        Assert.Equal("+OK\r\n", await SendAsync("SET k b KEEPTTL"));
        Assert.Equal("$1\r\nb\r\n", await SendAsync("GET k"));
        Assert.Equal(":0\r\n", await SendAsync("PTTL k"));
    }

    [Theory]
    [InlineData("GETSET h x")]
    [InlineData("GETDEL h")]
    [InlineData("GETEX h")]
    [InlineData("GETEX h EX 10")]
    [InlineData("SET h v GET")]
    [InlineData("GET h")]
    public async Task String_command_on_a_hash_is_wrongtype(string command)
    {
        Server.HashSet("h", "f", "v");

        Assert.Equal(WrongType, await SendAsync(command));
        Assert.Equal("v", Server.HashGet("h", "f"));
    }

    [Fact]
    public async Task Setnx_sets_only_a_missing_key()
    {
        Assert.Equal(":1\r\n", await SendAsync("SETNX k v"));
        Assert.Equal(":0\r\n", await SendAsync("SETNX k w"));
        Assert.Equal("v", Server.StringGet("k"));
    }

    [Fact]
    public async Task Getset_returns_the_old_value_and_clears_the_expiry()
    {
        await SendAsync("SET k v EX 100");

        Assert.Equal("$1\r\nv\r\n", await SendAsync("GETSET k y"));
        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
        Assert.Equal("$-1\r\n", await SendAsync("GETSET n x"));
        Assert.Equal("x", Server.StringGet("n"));
    }

    [Fact]
    public async Task Getdel_returns_the_value_and_removes_the_key()
    {
        await SendAsync("SET k v");

        Assert.Equal("$1\r\nv\r\n", await SendAsync("GETDEL k"));
        Assert.Equal("$-1\r\n", await SendAsync("GETDEL k"));
        Assert.False(Server.Exists("k"));
    }

    [Fact]
    public async Task Getex_without_options_only_reads()
    {
        await SendAsync("SET k v EX 100");

        Assert.Equal("$1\r\nv\r\n", await SendAsync("GETEX k"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));
    }

    [Theory]
    [InlineData("GETEX k EX 100", ":100000\r\n")]
    [InlineData("GETEX k PX 5000", ":5000\r\n")]
    [InlineData("GETEX k EXAT 1767225610", ":10000\r\n")]
    [InlineData("GETEX k PXAT 1767225600250", ":250\r\n")]
    [InlineData("GETEX k EX 1 EX 2", ":2000\r\n")]
    [InlineData("GETEX k PERSIST", ":-1\r\n")]
    [InlineData("GETEX k PERSIST PERSIST", ":-1\r\n")]
    public async Task Getex_sets_or_removes_the_expiry(string command, string expectedPttl)
    {
        await SendAsync("SET k v EX 50");

        Assert.Equal("$1\r\nv\r\n", await SendAsync(command));
        Assert.Equal(expectedPttl, await SendAsync("PTTL k"));
    }

    [Fact]
    public async Task Getex_with_a_past_absolute_time_returns_the_value_and_deletes_the_key()
    {
        await SendAsync("SET k v");

        Assert.Equal("$1\r\nv\r\n", await SendAsync("GETEX k PXAT 1"));
        Assert.False(Server.Exists("k"));
    }

    [Theory]
    [InlineData("GETEX k EX 0", "-ERR invalid expire time in 'getex' command\r\n")]
    [InlineData("GETEX k EX -1", "-ERR invalid expire time in 'getex' command\r\n")]
    [InlineData("GETEX k EX x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("GETEX k EX", "-ERR syntax error\r\n")]
    [InlineData("GETEX k BOGUS", "-ERR syntax error\r\n")]
    [InlineData("GETEX k EX 1 PX 1", "-ERR syntax error\r\n")]
    [InlineData("GETEX k EX 1 PERSIST", "-ERR syntax error\r\n")]
    [InlineData("GETEX k PERSIST EX 1", "-ERR syntax error\r\n")]
    public async Task Getex_rejects_invalid_options(string command, string expectedReply)
    {
        await SendAsync("SET k v");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
    }

    [Theory]
    [InlineData("GETEX missing EX 10")]
    [InlineData("GETEX missing EX 0")]
    [InlineData("GETEX missing EX x")]
    public async Task Getex_of_a_missing_key_is_null_before_the_expiry_is_checked(string command)
    {
        Assert.Equal("$-1\r\n", await SendAsync(command));
    }

    [Theory]
    [InlineData("GETEX h EX 0")]
    [InlineData("GETEX h EX x")]
    public async Task Getex_on_a_hash_is_wrongtype_before_the_expiry_is_checked(string command)
    {
        Server.HashSet("h", "f", "v");

        Assert.Equal(WrongType, await SendAsync(command));
    }

    [Fact]
    public async Task Getex_checks_the_option_syntax_before_the_key()
    {
        Assert.Equal("-ERR syntax error\r\n", await SendAsync("GETEX missing BOGUS"));
    }

    [Fact]
    public async Task Mget_returns_null_for_missing_keys_and_other_types()
    {
        await SendAsync("SET a 1");
        Server.HashSet("h", "f", "v");

        Assert.Equal("*4\r\n$1\r\n1\r\n$-1\r\n$-1\r\n$1\r\n1\r\n", await SendAsync("MGET a b h a"));
    }

    [Fact]
    public async Task Mset_sets_every_pair_and_clears_expiry()
    {
        await SendAsync("SET e v EX 100");

        Assert.Equal("+OK\r\n", await SendAsync("MSET x 1 e w x 2"));

        Assert.Equal("2", Server.StringGet("x"));
        Assert.Equal(":-1\r\n", await SendAsync("TTL e"));
    }

    [Fact]
    public async Task Msetnx_sets_nothing_when_any_key_exists()
    {
        await SendAsync("SET a 1");

        Assert.Equal(":0\r\n", await SendAsync("MSETNX a 2 z 2"));
        Assert.False(Server.Exists("z"));
        Assert.Equal(":1\r\n", await SendAsync("MSETNX z 1 w 2 z 3"));
        Assert.Equal("3", Server.StringGet("z"));
    }

    [Theory]
    [InlineData("MGET", "mget")]
    [InlineData("MSET x", "mset")]
    [InlineData("MSET x 1 y", "mset")]
    [InlineData("MSETNX z", "msetnx")]
    [InlineData("MSETNX a 1 b", "msetnx")]
    public async Task Mget_mset_and_msetnx_check_their_argument_count(string command, string name)
    {
        Assert.Equal($"-ERR wrong number of arguments for '{name}' command\r\n", await SendAsync(command));
    }
}
