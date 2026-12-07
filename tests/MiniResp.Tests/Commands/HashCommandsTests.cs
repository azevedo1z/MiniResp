namespace MiniResp.Tests.Commands;

public sealed class HashCommandsTests : FakeClockServerTest
{
    [Fact]
    public async Task Hset_counts_new_fields_and_overwrites_existing_ones()
    {
        Assert.Equal(":1\r\n", await SendAsync("HSET h f1 v1"));
        Assert.Equal(":1\r\n", await SendAsync("HSET h f1 v2 f2 v2"));
        Assert.Equal(":0\r\n", await SendAsync("HSET h f1 v3 f1 v4"));
        Assert.Equal("$2\r\nv4\r\n", await SendAsync("HGET h f1"));
        Assert.Equal("+hash\r\n", await SendAsync("TYPE h"));
    }

    [Theory]
    [InlineData("HSET h", "hset")]
    [InlineData("HSET h f", "hset")]
    [InlineData("HSET h f v g", "hset")]
    [InlineData("HMSET h a", "hmset")]
    [InlineData("HMSET h a 1 b", "hmset")]
    [InlineData("HSETNX h f", "hsetnx")]
    [InlineData("HGET h", "hget")]
    [InlineData("HMGET h", "hmget")]
    [InlineData("HGETALL", "hgetall")]
    [InlineData("HDEL h", "hdel")]
    [InlineData("HLEN a b", "hlen")]
    [InlineData("HEXISTS h", "hexists")]
    [InlineData("HSTRLEN h", "hstrlen")]
    [InlineData("HINCRBY h f", "hincrby")]
    [InlineData("HINCRBYFLOAT h f", "hincrbyfloat")]
    [InlineData("HSCAN h", "hscan")]
    public async Task Hash_commands_check_their_argument_count(string command, string name)
    {
        Assert.Equal($"-ERR wrong number of arguments for '{name}' command\r\n", await SendAsync(command));
    }

    [Theory]
    [InlineData("HSET s f v")]
    [InlineData("HSETNX s f v")]
    [InlineData("HMSET s a 1")]
    [InlineData("HGET s f")]
    [InlineData("HMGET s a")]
    [InlineData("HGETALL s")]
    [InlineData("HKEYS s")]
    [InlineData("HVALS s")]
    [InlineData("HLEN s")]
    [InlineData("HEXISTS s a")]
    [InlineData("HSTRLEN s a")]
    [InlineData("HDEL s a")]
    [InlineData("HINCRBY s f 1")]
    [InlineData("HINCRBYFLOAT s f 1")]
    [InlineData("HSCAN s 0")]
    public async Task Hash_command_on_a_string_is_wrongtype(string command)
    {
        await SendAsync("SET s v");

        Assert.Equal(WrongType, await SendAsync(command));
        Assert.Equal("v", Server.StringGet("s"));
    }

    [Fact]
    public async Task Reads_of_a_missing_hash_behave_as_an_empty_hash()
    {
        Assert.Equal("$-1\r\n", await SendAsync("HGET missing f"));
        Assert.Equal("*1\r\n$-1\r\n", await SendAsync("HMGET missing a"));
        Assert.Equal("*0\r\n", await SendAsync("HGETALL missing"));
        Assert.Equal("*0\r\n", await SendAsync("HKEYS missing"));
        Assert.Equal("*0\r\n", await SendAsync("HVALS missing"));
        Assert.Equal(":0\r\n", await SendAsync("HLEN missing"));
        Assert.Equal(":0\r\n", await SendAsync("HEXISTS missing a"));
        Assert.Equal(":0\r\n", await SendAsync("HSTRLEN missing a"));
        Assert.Equal(":0\r\n", await SendAsync("HDEL missing a"));
        Assert.Equal("*2\r\n$1\r\n0\r\n*0\r\n", await SendAsync("HSCAN missing 0"));
    }

    [Fact]
    public async Task Hsetnx_sets_only_a_missing_field()
    {
        Assert.Equal(":1\r\n", await SendAsync("HSETNX h f v"));
        Assert.Equal(":0\r\n", await SendAsync("HSETNX h f w"));
        Assert.Equal("v", Server.HashGet("h", "f"));
    }

    [Fact]
    public async Task Hmset_replies_ok_and_hmget_returns_null_for_a_missing_field()
    {
        Assert.Equal("+OK\r\n", await SendAsync("HMSET h a 1 b 2"));
        Assert.Equal("*3\r\n$1\r\n1\r\n$1\r\n2\r\n$-1\r\n", await SendAsync("HMGET h a b c"));
    }

    [Fact]
    public async Task Hash_reads_list_fields_in_insertion_order_and_report_lengths()
    {
        await SendAsync("HSET h a 1 b 2 c 3");

        Assert.Equal("*6\r\n$1\r\na\r\n$1\r\n1\r\n$1\r\nb\r\n$1\r\n2\r\n$1\r\nc\r\n$1\r\n3\r\n", await SendAsync("HGETALL h"));
        Assert.Equal("*3\r\n$1\r\na\r\n$1\r\nb\r\n$1\r\nc\r\n", await SendAsync("HKEYS h"));
        Assert.Equal("*3\r\n$1\r\n1\r\n$1\r\n2\r\n$1\r\n3\r\n", await SendAsync("HVALS h"));
        Assert.Equal(":3\r\n", await SendAsync("HLEN h"));
        Assert.Equal(":1\r\n", await SendAsync("HEXISTS h a"));
        Assert.Equal(":0\r\n", await SendAsync("HEXISTS h z"));
        Assert.Equal(":1\r\n", await SendAsync("HSTRLEN h a"));
    }

    [Fact]
    public async Task Hdel_counts_removed_fields_and_deletes_the_key_with_the_last_one()
    {
        await SendAsync("HSET h a 1 b 2");

        Assert.Equal(":1\r\n", await SendAsync("HDEL h a z a"));
        Assert.Equal(":1\r\n", await SendAsync("HDEL h b"));
        Assert.False(Server.Exists("h"));
    }

    [Fact]
    public async Task Changing_a_hash_keeps_its_expiry()
    {
        await SendAsync("HSET h f v");
        await SendAsync("EXPIRE h 100");

        await SendAsync("HSET h g w");
        await SendAsync("HDEL h f");
        await SendAsync("HINCRBY h n 1");

        Assert.Equal(":100\r\n", await SendAsync("TTL h"));
    }

    [Fact]
    public async Task Hincrby_counts_from_zero_and_rejects_non_integers_and_overflow()
    {
        Assert.Equal(":5\r\n", await SendAsync("HINCRBY h f 5"));
        Assert.Equal(":3\r\n", await SendAsync("HINCRBY h f -2"));
        Assert.Equal("-ERR value is not an integer or out of range\r\n", await SendAsync("HINCRBY h f x"));
        Assert.Equal("-ERR value is not an integer or out of range\r\n", await SendAsync("HINCRBY h f 01"));
        await SendAsync("HSET h s abc z 01 m 9223372036854775807");
        Assert.Equal("-ERR hash value is not an integer\r\n", await SendAsync("HINCRBY h s 1"));
        Assert.Equal("-ERR hash value is not an integer\r\n", await SendAsync("HINCRBY h z 1"));
        Assert.Equal("-ERR increment or decrement would overflow\r\n", await SendAsync("HINCRBY h m 1"));
    }

    [Fact]
    public async Task Hincrbyfloat_returns_the_long_double_sum_and_rejects_invalid_or_infinite_values()
    {
        Assert.Equal("$3\r\n0.1\r\n", await SendAsync("HINCRBYFLOAT h f 0.1"));
        Assert.Equal("$3\r\n0.3\r\n", await SendAsync("HINCRBYFLOAT h f 0.2"));
        await SendAsync("HSET h x 12345.6789 s abc i inf");
        Assert.Equal("$23\r\n12345.77889999999999926\r\n", await SendAsync("HINCRBYFLOAT h x 0.1"));
        Assert.Equal("-ERR value is not a valid float\r\n", await SendAsync("HINCRBYFLOAT h f abc"));
        Assert.Equal("-ERR value is NaN or Infinity\r\n", await SendAsync("HINCRBYFLOAT h f inf"));
        Assert.Equal("-ERR hash value is not a float\r\n", await SendAsync("HINCRBYFLOAT h s 1"));
        Assert.Equal("-ERR increment would produce NaN or Infinity\r\n", await SendAsync("HINCRBYFLOAT h i 1"));
    }

    [Theory]
    [InlineData("HSCAN h 0", "*2\r\n$1\r\n0\r\n*4\r\n$1\r\na\r\n$1\r\n1\r\n$1\r\nb\r\n$1\r\n2\r\n")]
    [InlineData("HSCAN h 5 COUNT 1", "*2\r\n$1\r\n0\r\n*4\r\n$1\r\na\r\n$1\r\n1\r\n$1\r\nb\r\n$1\r\n2\r\n")]
    [InlineData("HSCAN h 0 MATCH a*", "*2\r\n$1\r\n0\r\n*2\r\n$1\r\na\r\n$1\r\n1\r\n")]
    [InlineData("HSCAN h 0 NOVALUES", "*2\r\n$1\r\n0\r\n*2\r\n$1\r\na\r\n$1\r\nb\r\n")]
    [InlineData("HSCAN h 0 novalues MATCH b", "*2\r\n$1\r\n0\r\n*1\r\n$1\r\nb\r\n")]
    [InlineData("HSCAN h x", "-ERR invalid cursor\r\n")]
    [InlineData("HSCAN h 0 COUNT 0", "-ERR syntax error\r\n")]
    [InlineData("HSCAN h 0 COUNT x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("HSCAN h 0 BOGUS", "-ERR syntax error\r\n")]
    [InlineData("HSCAN h 0 TYPE string", "-ERR syntax error\r\n")]
    [InlineData("HSCAN h 0 MATCH", "-ERR syntax error\r\n")]
    public async Task Hscan_returns_the_whole_hash_in_one_page_and_rejects_invalid_options(string command, string expectedReply)
    {
        await SendAsync("HSET h a 1 b 2");

        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Fields_and_values_are_binary_safe()
    {
        await Client.SendAsync("HSET"u8.ToArray(), [1], [0, 255], [13, 10]);

        Assert.Equal("$2\r\n\r\n\r\n", await Client.SendAsync("HGET"u8.ToArray(), [1], [0, 255]));
        Assert.Equal("$-1\r\n", await Client.SendAsync("HGET"u8.ToArray(), [1], [0]));
    }
}
