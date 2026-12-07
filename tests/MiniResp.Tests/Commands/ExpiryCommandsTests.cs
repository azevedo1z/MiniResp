namespace MiniResp.Tests.Commands;

public sealed class ExpiryCommandsTests : FakeClockServerTest
{
    [Fact]
    public async Task Key_lives_until_its_expiry_time_and_disappears_one_millisecond_later()
    {
        await SendAsync("SET k v PX 1000");

        Clock.Advance(TimeSpan.FromMilliseconds(1000));
        Assert.Equal("$1\r\nv\r\n", await SendAsync("GET k"));
        Assert.Equal(":0\r\n", await SendAsync("PTTL k"));

        Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
        Assert.Equal(":-2\r\n", await SendAsync("PTTL k"));
    }

    [Theory]
    [InlineData(10_000, ":10\r\n")]
    [InlineData(9_500, ":10\r\n")]
    [InlineData(9_499, ":9\r\n")]
    [InlineData(499, ":0\r\n")]
    public async Task Ttl_rounds_the_remaining_milliseconds_to_the_nearest_second(int remainingMilliseconds, string expectedReply)
    {
        await SendAsync($"SET k v PX {remainingMilliseconds}");

        Assert.Equal(expectedReply, await SendAsync("TTL k"));
    }

    [Theory]
    [InlineData("TTL")]
    [InlineData("PTTL")]
    public async Task Ttl_is_minus_two_for_a_missing_key_and_minus_one_without_expiry(string command)
    {
        Assert.Equal(":-2\r\n", await SendAsync($"{command} k"));
        await SendAsync("SET k v");
        Assert.Equal(":-1\r\n", await SendAsync($"{command} k"));
    }

    [Theory]
    [InlineData("TTL", "-ERR wrong number of arguments for 'ttl' command\r\n")]
    [InlineData("TTL a b", "-ERR wrong number of arguments for 'ttl' command\r\n")]
    [InlineData("PTTL", "-ERR wrong number of arguments for 'pttl' command\r\n")]
    [InlineData("PERSIST a b", "-ERR wrong number of arguments for 'persist' command\r\n")]
    [InlineData("EXPIRE k", "-ERR wrong number of arguments for 'expire' command\r\n")]
    [InlineData("EXPIRE k x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("EXPIRE k 10 BOGUS", "-ERR Unsupported option BOGUS\r\n")]
    [InlineData("EXPIRE k x BOGUS", "-ERR Unsupported option BOGUS\r\n")]
    [InlineData("EXPIRE k 10 BOGUS NX", "-ERR Unsupported option BOGUS\r\n")]
    [InlineData("EXPIRE k 10 NX XX", "-ERR NX and XX, GT or LT options at the same time are not compatible\r\n")]
    [InlineData("EXPIRE k 10 XX NX", "-ERR NX and XX, GT or LT options at the same time are not compatible\r\n")]
    [InlineData("EXPIRE k 10 NX GT", "-ERR NX and XX, GT or LT options at the same time are not compatible\r\n")]
    [InlineData("EXPIRE k 10 GT LT", "-ERR GT and LT options at the same time are not compatible\r\n")]
    [InlineData("EXPIRE k 9223372036854775807", "-ERR invalid expire time in 'expire' command\r\n")]
    [InlineData("EXPIRE k 9223372036854775", "-ERR invalid expire time in 'expire' command\r\n")]
    [InlineData("EXPIRE k -9223372036854776", "-ERR invalid expire time in 'expire' command\r\n")]
    [InlineData("EXPIRE k 9223372036854775807 NX", "-ERR invalid expire time in 'expire' command\r\n")]
    public async Task Invalid_expiry_command_is_rejected_and_leaves_no_ttl(string command, string expectedReply)
    {
        await SendAsync("SET k v");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
    }

    [Fact]
    public async Task Expire_sets_the_time_to_live_of_an_existing_key()
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync("EXPIRE k 100"));
        Assert.Equal(":100000\r\n", await SendAsync("PTTL k"));
    }

    [Fact]
    public async Task Expire_of_a_missing_key_replies_zero()
    {
        Assert.Equal(":0\r\n", await SendAsync("EXPIRE missing 10"));
    }

    [Theory]
    [InlineData("EXPIRE k 0")]
    [InlineData("EXPIRE k -5")]
    [InlineData("EXPIRE k -9223372036854775")]
    [InlineData("EXPIRE k 0 NX")]
    public async Task Expire_with_a_zero_or_negative_ttl_deletes_the_key(string command)
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync(command));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Theory]
    [InlineData("EXPIRE k 10 NX", ":1\r\n", ":10\r\n")]
    [InlineData("EXPIRE k 10 nx", ":1\r\n", ":10\r\n")]
    [InlineData("EXPIRE k 10 NX NX", ":1\r\n", ":10\r\n")]
    [InlineData("EXPIRE k 10 XX", ":0\r\n", ":-1\r\n")]
    [InlineData("EXPIRE k 10 GT", ":0\r\n", ":-1\r\n")]
    [InlineData("EXPIRE k 10 LT", ":1\r\n", ":10\r\n")]
    [InlineData("EXPIRE k 0 GT", ":0\r\n", ":-1\r\n")]
    public async Task Expire_flags_on_a_key_without_expiry_treat_it_as_never_expiring(string command, string expectedReply, string expectedTtl)
    {
        await SendAsync("SET k v");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(expectedTtl, await SendAsync("TTL k"));
    }

    [Theory]
    [InlineData("EXPIRE k 10 NX", ":0\r\n", ":50\r\n")]
    [InlineData("EXPIRE k 10 XX", ":1\r\n", ":10\r\n")]
    [InlineData("EXPIRE k 5 GT", ":0\r\n", ":50\r\n")]
    [InlineData("EXPIRE k 500 GT", ":1\r\n", ":500\r\n")]
    [InlineData("EXPIRE k 500 LT", ":0\r\n", ":50\r\n")]
    [InlineData("EXPIRE k 5 LT", ":1\r\n", ":5\r\n")]
    [InlineData("EXPIRE k 50 GT", ":0\r\n", ":50\r\n")]
    public async Task Expire_flags_on_a_key_with_expiry_compare_against_the_current_ttl(string command, string expectedReply, string expectedTtl)
    {
        await SendAsync("SET k v EX 50");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(expectedTtl, await SendAsync("TTL k"));
    }

    [Fact]
    public async Task Pexpire_sets_the_time_to_live_in_milliseconds()
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync("PEXPIRE k 1500"));
        Assert.Equal(":1500\r\n", await SendAsync("PTTL k"));
    }

    [Fact]
    public async Task Expireat_and_pexpireat_set_an_absolute_expiry()
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync("EXPIREAT k 1767225700"));
        Assert.Equal(":100\r\n", await SendAsync("TTL k"));
        Assert.Equal(":1\r\n", await SendAsync("PEXPIREAT k 1767225600250"));
        Assert.Equal(":250\r\n", await SendAsync("PTTL k"));
    }

    [Theory]
    [InlineData("EXPIREAT k 1")]
    [InlineData("EXPIREAT k -1")]
    [InlineData("PEXPIREAT k -1")]
    [InlineData("PEXPIREAT k -9223372036854775808")]
    [InlineData("PEXPIRE k -9223372036854775808")]
    [InlineData("EXPIREAT k 1767225600")]
    public async Task Expiry_at_or_before_now_deletes_the_key(string command)
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync(command));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Theory]
    [InlineData("EXPIREAT k 9223372036854775807", "-ERR invalid expire time in 'expireat' command\r\n")]
    [InlineData("EXPIREAT k 9223372036854776", "-ERR invalid expire time in 'expireat' command\r\n")]
    [InlineData("PEXPIRE k 9223372036854775807", "-ERR invalid expire time in 'pexpire' command\r\n")]
    [InlineData("EXPIREAT k x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("PEXPIREAT k 100 BOGUS", "-ERR Unsupported option BOGUS\r\n")]
    [InlineData("PEXPIRE k", "-ERR wrong number of arguments for 'pexpire' command\r\n")]
    public async Task Invalid_millisecond_or_absolute_expiry_is_rejected_and_leaves_no_ttl(string command, string expectedReply)
    {
        await SendAsync("SET k v");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
    }

    [Fact]
    public async Task Expireat_and_pexpireat_honor_the_expire_flags()
    {
        await SendAsync("SET k v");

        Assert.Equal(":1\r\n", await SendAsync("EXPIREAT k 1767225700 NX"));
        Assert.Equal(":0\r\n", await SendAsync("EXPIREAT k 1767225800 NX"));
        Assert.Equal(":1\r\n", await SendAsync("PEXPIREAT k 1767225800000 GT"));
        Assert.Equal(":200\r\n", await SendAsync("TTL k"));
    }

    [Theory]
    [InlineData("PEXPIREAT k 99999999999999", "EXPIRETIME k", ":100000000000\r\n")]
    [InlineData("PEXPIREAT k 99999999999499", "EXPIRETIME k", ":99999999999\r\n")]
    [InlineData("PEXPIREAT k 99999999999999", "PEXPIRETIME k", ":99999999999999\r\n")]
    [InlineData("EXPIREAT k 99999999999", "PEXPIRETIME k", ":99999999999000\r\n")]
    public async Task Expiretime_rounds_to_the_nearest_second_and_pexpiretime_reports_milliseconds(string setExpiry, string read, string expectedReply)
    {
        await SendAsync("SET k v");
        await SendAsync(setExpiry);

        Assert.Equal(expectedReply, await SendAsync(read));
    }

    [Theory]
    [InlineData("EXPIRETIME")]
    [InlineData("PEXPIRETIME")]
    public async Task Expiretime_is_minus_two_for_a_missing_key_and_minus_one_without_expiry(string command)
    {
        Assert.Equal(":-2\r\n", await SendAsync($"{command} k"));
        await SendAsync("SET k v");
        Assert.Equal(":-1\r\n", await SendAsync($"{command} k"));
    }

    [Fact]
    public async Task Persist_removes_the_expiry()
    {
        await SendAsync("SET k v EX 100");

        Assert.Equal(":1\r\n", await SendAsync("PERSIST k"));
        Assert.Equal(":-1\r\n", await SendAsync("TTL k"));
        Assert.Equal(":0\r\n", await SendAsync("PERSIST k"));
        Assert.Equal(":0\r\n", await SendAsync("PERSIST missing"));
    }
}
