using MiniResp.Testing;

namespace MiniResp.Tests.Commands;

public sealed class TransactionCommandsTests : FakeClockServerTest
{
    private const string NullArray = "*-1\r\n";

    [Fact]
    public async Task Queued_commands_run_together_at_exec()
    {
        Assert.Equal("+OK\r\n", await SendAsync("MULTI"));
        Assert.Equal("+QUEUED\r\n", await SendAsync("SET k v"));
        Assert.Equal("+QUEUED\r\n", await SendAsync("INCR n"));
        Assert.Equal("+QUEUED\r\n", await SendAsync("GET k"));

        Assert.Equal("*3\r\n+OK\r\n:1\r\n$1\r\nv\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Commands_queued_after_subscribe_still_run_at_exec()
    {
        await SendAsync("SET k v");
        await SendAsync("MULTI");
        await SendAsync("SUBSCRIBE c");
        await SendAsync("GET k");

        Assert.Equal("*2\r\n*3\r\n$9\r\nsubscribe\r\n$1\r\nc\r\n:1\r\n$1\r\nv\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Exec_of_an_empty_transaction_is_an_empty_array()
    {
        await SendAsync("MULTI");

        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Nothing_runs_before_exec()
    {
        await using var other = await ConnectAnotherClientAsync();
        await SendAsync("MULTI");
        await SendAsync("SET k v");

        Assert.Equal("$-1\r\n", await other.SendAsync("GET", "k"));
    }

    [Theory]
    [InlineData("EXEC", "-ERR EXEC without MULTI\r\n")]
    [InlineData("DISCARD", "-ERR DISCARD without MULTI\r\n")]
    [InlineData("EXEC x", "-EXECABORT Transaction discarded because of: wrong number of arguments for 'exec' command\r\n")]
    [InlineData("MULTI x", "-ERR wrong number of arguments for 'multi' command\r\n")]
    [InlineData("DISCARD x", "-ERR wrong number of arguments for 'discard' command\r\n")]
    [InlineData("WATCH", "-ERR wrong number of arguments for 'watch' command\r\n")]
    [InlineData("UNWATCH x", "-ERR wrong number of arguments for 'unwatch' command\r\n")]
    public async Task Transaction_commands_outside_a_transaction_reply_with_errors(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    [Fact]
    public async Task Nested_multi_is_rejected_without_aborting_the_transaction()
    {
        await SendAsync("MULTI");

        Assert.Equal("-ERR MULTI calls can not be nested\r\n", await SendAsync("MULTI"));
        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watch_inside_multi_is_rejected_without_aborting_the_transaction()
    {
        await SendAsync("MULTI");

        Assert.Equal("-ERR WATCH inside MULTI is not allowed\r\n", await SendAsync("WATCH k"));
        await SendAsync("SET k v");
        Assert.Equal("*1\r\n+OK\r\n", await SendAsync("EXEC"));
    }

    [Theory]
    [InlineData("FOO", "-ERR unknown command 'FOO'\r\n")]
    [InlineData("GET", "-ERR wrong number of arguments for 'get' command\r\n")]
    [InlineData("CLIENT BOGUS", "-ERR unknown subcommand 'BOGUS'. Try CLIENT HELP.\r\n")]
    public async Task Command_rejected_while_queueing_aborts_exec(string command, string expectedReply)
    {
        await SendAsync("MULTI");
        await SendAsync("SET k v");

        Assert.Equal(expectedReply, await SendAsync(command));
        Assert.Equal("-EXECABORT Transaction discarded because of previous errors.\r\n", await SendAsync("EXEC"));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
        Assert.Equal("-ERR EXEC without MULTI\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Exec_with_arguments_discards_the_transaction()
    {
        await SendAsync("MULTI");
        await SendAsync("SET k v");

        Assert.Equal("-EXECABORT Transaction discarded because of: wrong number of arguments for 'exec' command\r\n", await SendAsync("EXEC x"));
        Assert.Equal("-ERR EXEC without MULTI\r\n", await SendAsync("EXEC"));
        Assert.Equal("$-1\r\n", await SendAsync("GET k"));
    }

    [Fact]
    public async Task Errors_while_executing_are_reported_in_place_and_do_not_stop_the_rest()
    {
        await SendAsync("SET s v");
        await SendAsync("MULTI");
        await SendAsync("HSET s f v");
        await SendAsync("SET k v");
        await SendAsync("INCR s");

        Assert.Equal(
            "*3\r\n-WRONGTYPE Operation against a key holding the wrong kind of value\r\n+OK\r\n-ERR value is not an integer or out of range\r\n",
            await SendAsync("EXEC"));
        Assert.Equal("v", Server.StringGet("k"));
    }

    [Fact]
    public async Task Discard_drops_the_queue()
    {
        await SendAsync("MULTI");
        await SendAsync("SET k v");

        Assert.Equal("+OK\r\n", await SendAsync("DISCARD"));
        Assert.False(Server.Exists("k"));
        Assert.Equal("-ERR DISCARD without MULTI\r\n", await SendAsync("DISCARD"));
    }

    [Fact]
    public async Task Select_inside_a_transaction_applies_to_later_queued_commands()
    {
        await SendAsync("MULTI");
        await SendAsync("SELECT 1");
        await SendAsync("SET k one");

        Assert.Equal("*2\r\n+OK\r\n+OK\r\n", await SendAsync("EXEC"));
        Assert.Equal("one", Server.StringGet("k", database: 1));
        Assert.Null(Server.StringGet("k"));
    }

    [Fact]
    public async Task Quit_inside_a_transaction_runs_at_once_and_closes_the_connection()
    {
        await SendAsync("MULTI");

        Assert.Equal("+OK\r\n", await SendAsync("QUIT"));
        Assert.True(await Client.IsClosedByServerAsync());
    }

    [Fact]
    public async Task Unwatch_inside_a_transaction_is_queued()
    {
        await SendAsync("MULTI");

        Assert.Equal("+QUEUED\r\n", await SendAsync("UNWATCH"));
        Assert.Equal("*1\r\n+OK\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watched_key_changed_by_another_connection_makes_exec_return_null()
    {
        await using var other = await ConnectAnotherClientAsync();
        await SendAsync("WATCH k");
        await other.SendAsync("SET", "k", "x");
        await SendAsync("MULTI");
        await SendAsync("SET k v");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
        Assert.Equal("x", Server.StringGet("k"));
    }

    [Theory]
    [InlineData("SET k x")]
    [InlineData("DEL k")]
    [InlineData("EXPIRE k 100")]
    [InlineData("PERSIST k")]
    [InlineData("APPEND k x")]
    [InlineData("RENAME k other")]
    [InlineData("FLUSHDB")]
    [InlineData("FLUSHALL")]
    public async Task Any_write_to_a_watched_key_aborts_exec(string write)
    {
        await SendAsync("SET k v PX 500000");
        await SendAsync("WATCH k");
        await SendAsync(write);
        await SendAsync("MULTI");
        await SendAsync("PING");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Renaming_onto_a_watched_key_aborts_exec()
    {
        await SendAsync("SET a 1");
        await SendAsync("WATCH b");
        await SendAsync("RENAME a b");
        await SendAsync("MULTI");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Writing_a_hash_field_of_a_watched_hash_aborts_exec()
    {
        await SendAsync("HSET h f v");
        await SendAsync("WATCH h");
        await SendAsync("HSET h f v");
        await SendAsync("MULTI");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Theory]
    [InlineData("GET k")]
    [InlineData("DEL other")]
    [InlineData("EXPIRE k 10 GT")]
    [InlineData("PERSIST k")]
    [InlineData("SET k v NX")]
    public async Task Reads_and_writes_that_change_nothing_do_not_abort_exec(string command)
    {
        await SendAsync("SET k v");
        await SendAsync("WATCH k");
        await SendAsync(command);
        await SendAsync("MULTI");
        await SendAsync("PING");

        Assert.Equal("*1\r\n+PONG\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Flush_does_not_abort_when_the_watched_key_did_not_exist()
    {
        await SendAsync("WATCH k");
        await SendAsync("FLUSHALL");
        await SendAsync("MULTI");

        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Write_to_the_watched_key_name_in_another_database_does_not_abort_exec()
    {
        await using var other = await ConnectAnotherClientAsync();
        await SendAsync("WATCH k");
        await other.SendAsync("SELECT", "1");
        await other.SendAsync("SET", "k", "v");
        await SendAsync("MULTI");

        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watched_key_that_expires_before_exec_makes_exec_return_null()
    {
        await SendAsync("SET k v PX 100");
        await SendAsync("WATCH k");
        Clock.Advance(TimeSpan.FromMilliseconds(101));
        await SendAsync("MULTI");
        await SendAsync("PING");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watched_key_already_expired_when_watched_does_not_abort_exec()
    {
        await SendAsync("SET k v PX 100");
        Clock.Advance(TimeSpan.FromMilliseconds(101));
        await SendAsync("WATCH k");
        await SendAsync("MULTI");

        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watched_key_changed_by_an_accessor_makes_exec_return_null()
    {
        await SendAsync("WATCH k");
        Server.StringSet("k", "from test");
        await SendAsync("MULTI");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Watched_hash_changed_by_an_accessor_makes_exec_return_null()
    {
        Server.HashSet("h", "f", "v");
        await SendAsync("WATCH h");
        Server.HashSet("h", "f", "w");
        await SendAsync("MULTI");

        Assert.Equal(NullArray, await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Unwatch_forgets_earlier_changes()
    {
        await SendAsync("WATCH k");
        Server.StringSet("k", "x");

        Assert.Equal("+OK\r\n", await SendAsync("UNWATCH"));
        await SendAsync("MULTI");
        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Exec_and_discard_end_the_watch()
    {
        await SendAsync("WATCH k");
        await SendAsync("MULTI");
        await SendAsync("EXEC");
        Server.StringSet("k", "x");
        await SendAsync("MULTI");
        Assert.Equal("*0\r\n", await SendAsync("EXEC"));

        await SendAsync("WATCH k");
        await SendAsync("MULTI");
        await SendAsync("DISCARD");
        Server.StringSet("k", "y");
        await SendAsync("MULTI");
        Assert.Equal("*0\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Writes_inside_exec_do_not_abort_the_same_exec()
    {
        await SendAsync("WATCH k");
        await SendAsync("MULTI");
        await SendAsync("SET k a");
        await SendAsync("SET k b");

        Assert.Equal("*2\r\n+OK\r\n+OK\r\n", await SendAsync("EXEC"));
    }

    [Fact]
    public async Task Queued_commands_are_logged_once_when_received()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
        await using var client = new RespConnection(server.ConnectInMemory());
        await client.SendAsync("MULTI");
        await client.SendAsync("SET", "k", "v");
        await client.SendAsync("EXEC");

        Assert.Equal(["MULTI", "SET", "EXEC"], server.CommandLog.Select(entry => entry.Name));
    }

    [Fact]
    public async Task Sentinel_inside_a_transaction_aborts_it_like_an_unknown_command()
    {
        await SendAsync("MULTI");

        Assert.StartsWith("-ERR unknown command 'SENTINEL'", await SendAsync("SENTINEL MASTERS"), StringComparison.Ordinal);
        Assert.Equal("+QUEUED\r\n", await SendAsync("SET k v"));
        Assert.Equal("-EXECABORT Transaction discarded because of previous errors.\r\n", await SendAsync("EXEC"));
        Assert.False(Server.Exists("k"));
    }
}
