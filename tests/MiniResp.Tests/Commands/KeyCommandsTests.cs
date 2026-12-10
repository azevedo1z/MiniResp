using MiniResp.Testing;

namespace MiniResp.Tests.Commands;

public sealed class KeyCommandsTests : FakeClockServerTest
{
    [Theory]
    [InlineData("EXISTS", "exists")]
    [InlineData("DEL", "del")]
    [InlineData("UNLINK", "unlink")]
    [InlineData("RENAME a", "rename")]
    [InlineData("RENAMENX a", "renamenx")]
    [InlineData("DBSIZE x", "dbsize")]
    [InlineData("RANDOMKEY x", "randomkey")]
    public async Task Key_commands_check_their_argument_count(string command, string name)
    {
        Assert.Equal($"-ERR wrong number of arguments for '{name}' command\r\n", await SendAsync(command));
    }

    [Fact]
    public async Task Exists_counts_every_given_key_that_exists_including_repeats()
    {
        await SendAsync("SET a 1");
        await SendAsync("SET b 2");

        Assert.Equal(":3\r\n", await SendAsync("EXISTS a b c a"));
        Assert.Equal(":0\r\n", await SendAsync("EXISTS c"));
    }

    [Theory]
    [InlineData("DEL")]
    [InlineData("UNLINK")]
    public async Task Del_and_unlink_remove_the_given_keys_and_count_those_that_existed(string command)
    {
        await SendAsync("SET a 1");
        await SendAsync("SET b 2");

        Assert.Equal(":2\r\n", await SendAsync($"{command} a b c a"));
        Assert.Equal("$-1\r\n", await SendAsync("GET a"));
        Assert.Equal(":0\r\n", await SendAsync($"{command} x"));
    }

    [Fact]
    public async Task Del_does_not_count_an_expired_key()
    {
        await SendAsync("SET k v PX 10");
        Clock.Advance(TimeSpan.FromMilliseconds(11));

        Assert.Equal(":0\r\n", await SendAsync("DEL k"));
    }

    [Fact]
    public async Task Each_database_has_its_own_keys()
    {
        await SendAsync("SET k zero");
        await SendAsync("SELECT 3");

        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
        await SendAsync("SET k three");
        await SendAsync("SELECT 0");
        Assert.Equal("$4\r\nzero\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Type_names_the_kind_of_value()
    {
        Server.HashSet("h", "f", "v");
        await SendAsync("SET s v");

        Assert.Equal("+string\r\n", await SendAsync("TYPE s"));
        Assert.Equal("+hash\r\n", await SendAsync("TYPE h"));
        Assert.Equal("+none\r\n", await SendAsync("TYPE missing"));
    }

    [Fact]
    public async Task Rename_moves_the_value_and_its_expiry_and_replaces_the_destination()
    {
        await SendAsync("SET a 1 EX 100");
        await SendAsync("SET c 3");

        Assert.Equal("+OK\r\n", await SendAsync("RENAME a c"));

        Assert.Equal("$-1\r\n", await SendAsync("GET a"));
        Assert.Equal("$1\r\n1\r\n", await SendAsync("GET c"));
        Assert.Equal(":100\r\n", await SendAsync("TTL c"));
    }

    [Theory]
    [InlineData("RENAME missing b")]
    [InlineData("RENAME missing missing")]
    [InlineData("RENAMENX missing b")]
    public async Task Rename_rejects_a_missing_source(string command)
    {
        Assert.Equal("-ERR no such key\r\n", await SendAsync(command));
    }

    [Fact]
    public async Task Rename_to_itself_keeps_the_key()
    {
        await SendAsync("SET a 1");

        Assert.Equal("+OK\r\n", await SendAsync("RENAME a a"));
        Assert.Equal(":0\r\n", await SendAsync("RENAMENX a a"));
        Assert.Equal("$1\r\n1\r\n", await SendAsync("GET a"));
    }

    [Fact]
    public async Task Renamenx_only_renames_onto_a_missing_key()
    {
        await SendAsync("SET a 1");
        await SendAsync("SET b 2");

        Assert.Equal(":0\r\n", await SendAsync("RENAMENX a b"));
        Assert.Equal(":1\r\n", await SendAsync("RENAMENX a c"));
        Assert.Equal("$1\r\n1\r\n", await SendAsync("GET c"));
        Assert.Equal("$1\r\n2\r\n", await SendAsync("GET b"));
    }

    [Fact]
    public async Task Keys_lists_the_live_keys_matching_the_pattern()
    {
        await SendAsync("SET user:1 a");
        await SendAsync("SET user:2 b");
        await SendAsync("SET order:1 c");
        await SendAsync("SET user:3 d PX 10");
        Clock.Advance(TimeSpan.FromMilliseconds(11));

        var reply = await SendAsync("KEYS user:*");

        Assert.StartsWith("*2\r\n", reply, StringComparison.Ordinal);
        Assert.Contains("$6\r\nuser:1\r\n", reply, StringComparison.Ordinal);
        Assert.Contains("$6\r\nuser:2\r\n", reply, StringComparison.Ordinal);
        Assert.Equal("*0\r\n", await SendAsync("KEYS nomatch"));
    }

    [Fact]
    public async Task Dbsize_counts_live_keys_of_the_selected_database()
    {
        await SendAsync("SET a 1");
        await SendAsync("SET b 2 PX 10");
        Server.StringSet("c", "3", database: 1);
        Clock.Advance(TimeSpan.FromMilliseconds(11));

        Assert.Equal(":1\r\n", await SendAsync("DBSIZE"));
    }

    [Theory]
    [InlineData("FLUSHDB")]
    [InlineData("FLUSHDB ASYNC")]
    [InlineData("flushdb sync")]
    public async Task Flushdb_empties_only_the_selected_database(string command)
    {
        await SendAsync("SET a 1");
        Server.StringSet("b", "2", database: 1);

        Assert.Equal("+OK\r\n", await SendAsync(command));

        Assert.Equal(":0\r\n", await SendAsync("DBSIZE"));
        Assert.True(Server.Exists("b", database: 1));
    }

    [Theory]
    [InlineData("FLUSHALL")]
    [InlineData("FLUSHALL ASYNC")]
    [InlineData("FLUSHALL SYNC")]
    public async Task Flushall_empties_every_database(string command)
    {
        await SendAsync("SET a 1");
        Server.StringSet("b", "2", database: 1);

        Assert.Equal("+OK\r\n", await SendAsync(command));

        Assert.Empty(Server.Keys());
        Assert.Empty(Server.Keys(database: 1));
    }

    [Theory]
    [InlineData("FLUSHDB x")]
    [InlineData("FLUSHDB SYNC SYNC")]
    [InlineData("FLUSHALL x")]
    public async Task Flush_with_an_unknown_mode_is_a_syntax_error(string command)
    {
        await SendAsync("SET a 1");

        Assert.Equal("-ERR syntax error\r\n", await SendAsync(command));
        Assert.Equal(":1\r\n", await SendAsync("DBSIZE"));
    }

    [Fact]
    public async Task Randomkey_is_null_in_an_empty_database_and_a_live_key_otherwise()
    {
        Assert.Equal("$-1\r\n", await SendAsync("RANDOMKEY"));
        await SendAsync("SET only v");

        Assert.Equal("$4\r\nonly\r\n", await SendAsync("RANDOMKEY"));
    }

    [Fact]
    public async Task Randomkey_with_a_seed_returns_the_same_sequence_on_every_run()
    {
        string[] pinnedForSeed42 = ["key:13", "key:2", "key:2", "key:10", "key:3", "key:5", "key:14", "key:10", "key:3", "key:15"];

        var keys = await RandomKeySequenceAsync(seed: 42);

        Assert.Equal(pinnedForSeed42, keys);
    }

    private static async Task<List<string>> RandomKeySequenceAsync(int seed)
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RandomSeed = seed });
        for (var index = 0; index < 20; index++)
            server.StringSet($"key:{index}", "v");

        await using var client = new RespConnection(server.ConnectInMemory());
        var keys = new List<string>();
        for (var draw = 0; draw < 10; draw++)
        {
            var reply = await client.SendAsync("RANDOMKEY");
            keys.Add(reply.Split("\r\n")[1]);
        }

        return keys;
    }
}
