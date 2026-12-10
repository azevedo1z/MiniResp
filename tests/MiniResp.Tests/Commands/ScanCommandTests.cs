using System.Text.RegularExpressions;

namespace MiniResp.Tests.Commands;

public sealed partial class ScanCommandTests : FakeClockServerTest
{
    [Fact]
    public async Task Scan_of_a_small_database_returns_every_key_and_cursor_zero()
    {
        await SendAsync("SET a 1");

        Assert.Equal("*2\r\n$1\r\n0\r\n*1\r\n$1\r\na\r\n", await SendAsync("SCAN 0"));
    }

    [Fact]
    public async Task Full_iteration_with_a_small_count_visits_every_key_once()
    {
        var expected = Enumerable.Range(0, 50).Select(index => $"key:{index}").ToHashSet();
        foreach (var key in expected)
            Server.StringSet(key, "v");

        var (seen, calls) = await ScanAllAsync("COUNT 7");

        Assert.Equal(expected.Order(), seen.Order());
        Assert.True(calls > 1, "COUNT 7 over 50 keys should take more than one call.");
    }

    [Fact]
    public async Task Key_present_during_the_whole_iteration_is_returned_even_when_others_are_deleted()
    {
        for (var index = 0; index < 20; index++)
            Server.StringSet($"key:{index}", "v");

        var first = await SendAsync("SCAN 0 COUNT 5");
        for (var index = 0; index < 10; index++)
            Server.Delete($"key:{index}");

        var (rest, _) = await ScanAllAsync("COUNT 5", Cursor(first));

        var firstKeys = ScanKeys(first).ToList();
        var survivors = Enumerable.Range(10, 10).Select(index => $"key:{index}");
        Assert.Equal(survivors.Order(), firstKeys.Concat(rest).Where(survivors.Contains).Distinct().Order());
    }

    [Fact]
    public async Task Match_and_type_filter_the_keys()
    {
        await SendAsync("SET user:1 a");
        await SendAsync("SET order:1 b");
        Server.HashSet("user:2", "f", "v");

        var (matched, _) = await ScanAllAsync("MATCH user:*");
        var (strings, _) = await ScanAllAsync("type STRING");
        var (hashes, _) = await ScanAllAsync("MATCH user:* TYPE hash");

        Assert.Equal(["user:1", "user:2"], matched.Order());
        Assert.Equal(["order:1", "user:1"], strings.Order());
        Assert.Equal(["user:2"], hashes);
        Assert.Equal("*2\r\n$1\r\n0\r\n*0\r\n", await SendAsync("SCAN 0 TYPE bogus"));
    }

    [Fact]
    public async Task Expired_keys_are_not_returned()
    {
        await SendAsync("SET a 1 PX 10");
        Clock.Advance(TimeSpan.FromMilliseconds(11));

        Assert.Equal("*2\r\n$1\r\n0\r\n*0\r\n", await SendAsync("SCAN 0"));
    }

    [Theory]
    [InlineData("SCAN 18446744073709551615", "*2\r\n$1\r\n0\r\n*0\r\n")]
    [InlineData("SCAN 0 COUNT 0", "-ERR syntax error\r\n")]
    [InlineData("SCAN 0 COUNT -1", "-ERR syntax error\r\n")]
    [InlineData("SCAN 0 COUNT x", "-ERR value is not an integer or out of range\r\n")]
    [InlineData("SCAN x", "-ERR invalid cursor\r\n")]
    [InlineData("SCAN -1", "-ERR invalid cursor\r\n")]
    [InlineData("SCAN 18446744073709551616", "-ERR invalid cursor\r\n")]
    [InlineData("SCAN 0 BOGUS", "-ERR syntax error\r\n")]
    [InlineData("SCAN 0 MATCH", "-ERR syntax error\r\n")]
    [InlineData("SCAN", "-ERR wrong number of arguments for 'scan' command\r\n")]
    public async Task Scan_accepts_the_largest_cursor_and_rejects_invalid_arguments(string command, string expectedReply)
    {
        Assert.Equal(expectedReply, await SendAsync(command));
    }

    private async Task<(List<string> Keys, int Calls)> ScanAllAsync(string options, string cursor = "0")
    {
        var keys = new List<string>();
        var calls = 0;
        do
        {
            var reply = await SendAsync($"SCAN {cursor} {options}");
            calls++;
            cursor = Cursor(reply);
            keys.AddRange(ScanKeys(reply));
        }
        while (cursor != "0");

        return (keys, calls);
    }

    private static string Cursor(string reply) => CursorPattern().Match(reply).Groups[1].Value;

    private static IEnumerable<string> ScanKeys(string reply)
    {
        var elements = reply[(reply.IndexOf('*', 1) + 1)..];
        return KeyPattern().Matches(elements).Select(match => match.Groups[1].Value);
    }

    [GeneratedRegex(@"^\*2\r\n\$\d+\r\n(\d+)\r\n")]
    private static partial Regex CursorPattern();

    [GeneratedRegex(@"\$\d+\r\n([^\r]*)\r\n")]
    private static partial Regex KeyPattern();
}
