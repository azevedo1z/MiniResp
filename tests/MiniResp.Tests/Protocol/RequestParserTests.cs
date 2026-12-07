using System.Buffers;
using System.Text;
using MiniResp.Protocol;

namespace MiniResp.Tests.Protocol;

public sealed class RequestParserTests
{
    [Fact]
    public void Multibulk_command_is_parsed_into_its_arguments()
    {
        var result = ParseAll("*3\r\n$3\r\nSET\r\n$1\r\nk\r\n$5\r\nvalue\r\n");

        Assert.Equal([["SET", "k", "value"]], result.Commands);
        Assert.Equal(ParseStatus.Incomplete, result.FinalStatus);
        Assert.Equal(0, result.RemainingBytes);
    }

    [Fact]
    public void Pipelined_commands_are_parsed_in_order()
    {
        var result = ParseAll("*1\r\n$4\r\nPING\r\nPING\r\n*2\r\n$4\r\nECHO\r\n$1\r\nz\r\n");

        Assert.Equal([["PING"], ["PING"], ["ECHO", "z"]], result.Commands);
    }

    [Fact]
    public void Arguments_are_binary_safe()
    {
        byte[] value = [0, 255, 13, 10, (byte)'$', 128];
        var payload = Concat("*2\r\n$4\r\nECHO\r\n$6\r\n"u8.ToArray(), value, "\r\n"u8.ToArray());

        var result = ParseAll(new ReadOnlySequence<byte>(payload));

        Assert.Equal(value, result.RawCommands.Single()[1]);
    }

    [Fact]
    public void Empty_bulk_string_is_an_empty_argument()
    {
        var result = ParseAll("*2\r\n$4\r\nECHO\r\n$0\r\n\r\n");

        Assert.Equal([["ECHO", ""]], result.Commands);
    }

    [Theory]
    [InlineData("*0\r\nPING\r\n")]
    [InlineData("*-1\r\nPING\r\n")]
    [InlineData("*-5\r\nPING\r\n")]
    [InlineData("\r\nPING\r\n")]
    [InlineData("   \r\nPING\r\n")]
    public void Empty_requests_are_skipped(string payload)
    {
        var result = ParseAll(payload);

        Assert.Equal([["PING"]], result.Commands);
    }

    [Fact]
    public void Bytes_after_a_bulk_payload_are_skipped_without_checking_for_crlf()
    {
        var result = ParseAll("*1\r\n$4\r\nPINGXX\r\n");

        Assert.Equal([["PING"]], result.Commands);
    }

    [Theory]
    [InlineData("PING\r\n", new[] { "PING" })]
    [InlineData("PING\n", new[] { "PING" })]
    [InlineData("   PING   \r\n", new[] { "PING" })]
    [InlineData("SET k  v\r\n", new[] { "SET", "k", "v" })]
    [InlineData("ECHO\ta\r\n", new[] { "ECHO", "a" })]
    [InlineData("ECHO \"a b\"\r\n", new[] { "ECHO", "a b" })]
    [InlineData("ECHO 'a b'\r\n", new[] { "ECHO", "a b" })]
    [InlineData("ECHO \"a\\x41\\n\"\r\n", new[] { "ECHO", "aA\n" })]
    [InlineData("ECHO \"\\r\\t\\b\\a\\q\\\\\\\"\"\r\n", new[] { "ECHO", "\r\t\b\a" + "q\\\"" })]
    [InlineData("ECHO \"\\x4g\"\r\n", new[] { "ECHO", "x4g" })]
    [InlineData("ECHO 'a\\'b'\r\n", new[] { "ECHO", "a'b" })]
    [InlineData("ECHO 'a\\nb'\r\n", new[] { "ECHO", "a\\nb" })]
    [InlineData("ECHO a\"b\"\r\n", new[] { "ECHO", "ab" })]
    [InlineData("ECHO \"\"\r\n", new[] { "ECHO", "" })]
    [InlineData("ECHO a\vb\fc\r\n", new[] { "ECHO", "a\vb\fc" })]
    [InlineData("\v\fECHO a\r\n", new[] { "ECHO", "a" })]
    public void Inline_command_is_split_on_whitespace_honoring_quotes_and_escapes(string payload, string[] expected)
    {
        var result = ParseAll(payload);

        Assert.Equal([expected], result.Commands);
    }

    [Theory]
    [InlineData("*x\r\n", "invalid multibulk length")]
    [InlineData("*\r\n", "invalid multibulk length")]
    [InlineData("*+1\r\n", "invalid multibulk length")]
    [InlineData("*01\r\n", "invalid multibulk length")]
    [InlineData("*1 \r\n", "invalid multibulk length")]
    [InlineData("*2147483648\r\n", "invalid multibulk length")]
    [InlineData("*99999999999999999999\r\n", "invalid multibulk length")]
    [InlineData("*1\r\nPING\r\n", "expected '$', got 'P'")]
    [InlineData("*1\r\n:4\r\n", "expected '$', got ':'")]
    [InlineData("*1\r\n$x\r\n", "invalid bulk length")]
    [InlineData("*1\r\n$\r\n", "invalid bulk length")]
    [InlineData("*1\r\n$-1\r\n", "invalid bulk length")]
    [InlineData("*1\r\n$04\r\n", "invalid bulk length")]
    [InlineData("*1\r\n$+4\r\n", "invalid bulk length")]
    [InlineData("*1\r\n$4 \r\n", "invalid bulk length")]
    [InlineData("*1\r\n$536870913\r\n", "invalid bulk length")]
    [InlineData("ECHO \"ab\r\n", "unbalanced quotes in request")]
    [InlineData("ECHO \"a\"b\r\n", "unbalanced quotes in request")]
    [InlineData("ECHO 'a'b\r\n", "unbalanced quotes in request")]
    [InlineData("ECHO 'ab\r\n", "unbalanced quotes in request")]
    public void Malformed_request_is_a_protocol_error(string payload, string expectedError)
    {
        var result = ParseAll(payload);

        Assert.Equal(ParseStatus.ProtocolError, result.FinalStatus);
        Assert.Equal(expectedError, result.Error);
    }

    [Fact]
    public void Commands_before_a_malformed_request_are_still_parsed()
    {
        var result = ParseAll("*1\r\n$4\r\nPING\r\n*1\r\n$x\r\n*1\r\n$4\r\nPING\r\n");

        Assert.Equal([["PING"]], result.Commands);
        Assert.Equal("invalid bulk length", result.Error);
    }

    [Theory]
    [InlineData("*2147483647\r\n")]
    [InlineData("*1\r\n$536870912\r\n")]
    [InlineData("*1\n$4\nPING\n")]
    [InlineData("*1\r\n$4\r\nPI")]
    [InlineData("PING")]
    public void Request_that_is_not_complete_yet_waits_for_more_data(string payload)
    {
        var result = ParseAll(payload);

        Assert.Empty(result.Commands);
        Assert.Equal(ParseStatus.Incomplete, result.FinalStatus);
        Assert.Equal(payload.Length, result.RemainingBytes);
    }

    [Theory]
    [InlineData("", "too big inline request")]
    [InlineData("*", "too big mbulk count string")]
    [InlineData("*1\r\n$", "too big bulk count string")]
    public void Line_without_terminator_longer_than_64_KiB_is_a_protocol_error(string prefix, string expectedError)
    {
        var payload = prefix + new string('1', 64 * 1024 + 1);

        var result = ParseAll(payload);

        Assert.Equal(expectedError, result.Error);
    }

    [Fact]
    public void Line_without_terminator_up_to_64_KiB_waits_for_more_data()
    {
        var result = ParseAll(new string('x', 64 * 1024));

        Assert.Equal(ParseStatus.Incomplete, result.FinalStatus);
    }

    [Fact]
    public void Command_split_at_every_possible_offset_is_parsed_once_complete()
    {
        var payload = "*3\r\n$3\r\nSET\r\n$3\r\nkey\r\n$5\r\nvalue\r\nPING x\r\n"u8.ToArray();

        for (var split = 1; split < payload.Length; split++)
        {
            var result = ParseAll(SequenceBuilder.FromSegments(payload[..split], payload[split..]));

            Assert.Equal([["SET", "key", "value"], ["PING", "x"]], result.Commands);
        }
    }

    [Fact]
    public void Every_prefix_of_a_command_is_incomplete()
    {
        var payload = "*2\r\n$4\r\nECHO\r\n$5\r\nhello\r\n"u8.ToArray();

        for (var length = 1; length < payload.Length; length++)
        {
            var result = ParseAll(new ReadOnlySequence<byte>(payload, 0, length));

            Assert.Empty(result.Commands);
            Assert.Equal(ParseStatus.Incomplete, result.FinalStatus);
        }
    }

    [Fact]
    public void Large_bulk_string_spread_over_many_segments_is_parsed()
    {
        var value = new byte[1024 * 1024];
        new Random(42).NextBytes(value);
        var payload = Concat(Encoding.ASCII.GetBytes($"*2\r\n$4\r\nECHO\r\n${value.Length}\r\n"), value, "\r\n"u8.ToArray());

        var result = ParseAll(SequenceBuilder.Chunked(payload, 4096));

        Assert.Equal(value, result.RawCommands.Single()[1]);
    }

    [Fact]
    public void Arguments_are_reusable_between_commands_without_leaking_previous_values()
    {
        var arguments = new CommandArguments();
        var first = SequenceBuilder.FromText("*3\r\n$3\r\nSET\r\n$1\r\nk\r\n$5\r\nvalue\r\n");
        var second = SequenceBuilder.FromText("*1\r\n$4\r\nPING\r\n");

        RequestParser.ParseNext(ref first, arguments, out _);
        RequestParser.ParseNext(ref second, arguments, out _);

        Assert.Equal(1, arguments.Count);
        Assert.Equal("PING"u8.ToArray(), arguments[0].ToArray());
    }

    private static ParseOutcome ParseAll(string payload) => ParseAll(SequenceBuilder.FromText(payload));

    private static ParseOutcome ParseAll(ReadOnlySequence<byte> buffer)
    {
        var arguments = new CommandArguments();
        var commands = new List<byte[][]>();
        ParseStatus status;
        string? error;
        while ((status = RequestParser.ParseNext(ref buffer, arguments, out error)) == ParseStatus.Command)
        {
            commands.Add([.. Enumerable.Range(0, arguments.Count).Select(arguments.ToArray)]);
        }

        return new ParseOutcome(commands, status, error, buffer.Length);
    }

    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(part => part)];

    private sealed record ParseOutcome(List<byte[][]> RawCommands, ParseStatus FinalStatus, string? Error, long RemainingBytes)
    {
        public string[][] Commands =>
            [.. RawCommands.Select(command => command.Select(Encoding.Latin1.GetString).ToArray())];
    }
}
