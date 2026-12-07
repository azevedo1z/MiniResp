using Microsoft.Extensions.Time.Testing;
using MiniResp.Testing;

namespace MiniResp.Tests;

public sealed class CommandLogTests
{
    private static readonly DateTimeOffset ClockStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Log_is_empty_when_recording_is_off_by_default()
    {
        await using var server = await MiniRespServer.StartAsync();
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);

        await client.SendAsync("SET", "k", "v");

        Assert.Empty(server.CommandLog);
    }

    [Fact]
    public async Task Each_command_is_recorded_with_connection_database_name_arguments_and_time()
    {
        var clock = new FakeTimeProvider(ClockStart);
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { TimeProvider = clock, RecordCommands = true });
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);

        await client.SendAsync("SELECT", "2");
        clock.Advance(TimeSpan.FromSeconds(5));
        await client.SendAsync("set", "k", "v");

        var entry = server.CommandLog[^1];
        Assert.Equal(2, server.CommandLog.Count);
        Assert.Equal(1, entry.ConnectionId);
        Assert.Equal(2, entry.Database);
        Assert.Equal("SET", entry.Name);
        Assert.Equal(["k"u8.ToArray(), "v"u8.ToArray()], entry.Arguments);
        Assert.Equal(ClockStart.AddSeconds(5), entry.ReceivedAt);
    }

    [Fact]
    public async Task Unknown_and_failing_commands_are_recorded_too()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);

        await client.SendAsync("FOO");
        await client.SendAsync("GET");

        Assert.Equal(["FOO", "GET"], server.CommandLog.Select(entry => entry.Name));
    }

    [Fact]
    public async Task Commands_from_different_connections_carry_their_connection_id()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
        await using var first = await RespConnection.ConnectAsync(server.EndPoint);
        await first.SendAsync("PING");
        await using var second = new RespConnection(server.ConnectInMemory());
        await second.SendAsync("PING");

        Assert.Equal([1L, 2L], server.CommandLog.Select(entry => entry.ConnectionId));
    }

    [Fact]
    public async Task Clear_command_log_empties_it()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);
        await client.SendAsync("PING");

        server.ClearCommandLog();
        await client.SendAsync("ECHO", "x");

        Assert.Equal("ECHO", Assert.Single(server.CommandLog).Name);
    }

    [Fact]
    public async Task Log_is_a_snapshot_that_later_commands_do_not_change()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });
        await using var client = await RespConnection.ConnectAsync(server.EndPoint);
        await client.SendAsync("PING");

        var snapshot = server.CommandLog;
        await client.SendAsync("PING");

        Assert.Single(snapshot);
    }

    [Fact]
    public async Task Accessors_are_not_recorded()
    {
        await using var server = await MiniRespServer.StartAsync(new MiniRespOptions { RecordCommands = true });

        server.StringSet("k", "v");

        Assert.Empty(server.CommandLog);
    }
}
