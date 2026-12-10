using MiniResp.Testing;

namespace MiniResp.Conformance;

public sealed class ProtocolConformanceTests(ReferenceServer reference)
{
    [Theory]
    [InlineData("*x\r\n")]
    [InlineData("*\r\n")]
    [InlineData("*+1\r\n$4\r\nPING\r\n")]
    [InlineData("*01\r\n$4\r\nPING\r\n")]
    [InlineData("*1 \r\n$4\r\nPING\r\n")]
    [InlineData("*2147483648\r\n")]
    [InlineData("*1\r\nPING\r\n")]
    [InlineData("*1\r\n:4\r\nPING\r\n")]
    [InlineData("*1\r\n$x\r\n")]
    [InlineData("*1\r\n$-1\r\n")]
    [InlineData("*1\r\n$04\r\nPING\r\n")]
    [InlineData("*1\r\n$536870913\r\n")]
    [InlineData("*1\r\n$4\r\nPING\r\n*1\r\n$x\r\n*1\r\n$4\r\nPING\r\n")]
    [InlineData("ECHO \"ab\r\n")]
    [InlineData("ECHO \"a\"b\r\n")]
    [InlineData("ECHO 'a'b\r\n")]
    [InlineData("*1\r\nÿ3\r\n")]
    public async Task Malformed_request_gets_the_same_error_and_closes_the_connection(string payload)
    {
        var expected = await SendAndReadRepliesUntilClosedAsync(await reference.FlushAndConnectAsync(), payload);
        await using var server = await MiniRespServer.StartAsync();
        var actual = await SendAndReadRepliesUntilClosedAsync(await RespConnection.ConnectAsync(server.EndPoint), payload);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("PING\r\n", 1)]
    [InlineData("PING\n", 1)]
    [InlineData("   PING   \r\n", 1)]
    [InlineData("\r\nPING\r\n", 1)]
    [InlineData("*0\r\n*-1\r\nPING\r\n", 1)]
    [InlineData("ECHO \"a b\"\r\n", 1)]
    [InlineData("ECHO 'a b'\r\n", 1)]
    [InlineData("ECHO \"a\\x41\\n\\r\\t\\b\\a\\q\"\r\n", 1)]
    [InlineData("ECHO \"\\x4g\"\r\n", 1)]
    [InlineData("ECHO 'a\\'b' 'a\\nb'\r\n", 1)]
    [InlineData("ECHO a\"b\"\r\n", 1)]
    [InlineData("ECHO \"\"\r\n", 1)]
    [InlineData("ECHO\ta\r\n", 1)]
    [InlineData("ECHO a\vb\fc\r\n", 1)]
    [InlineData("\vECHO a\r\n", 1)]
    [InlineData("*1\r\n$4\r\nPINGXX\r\n", 1)]
    [InlineData("*1\r\n$4\r\nPING\r\nPING\r\n*2\r\n$4\r\nECHO\r\n$1\r\nz\r\n", 3)]
    public async Task Inline_and_pipelined_requests_get_the_same_replies(string payload, int replyCount)
    {
        await using var referenceConnection = await reference.FlushAndConnectAsync();
        await using var server = await MiniRespServer.StartAsync();
        await using var miniRespConnection = await RespConnection.ConnectAsync(server.EndPoint);

        await referenceConnection.WriteAsync(payload);
        await miniRespConnection.WriteAsync(payload);

        for (var replyIndex = 0; replyIndex < replyCount; replyIndex++)
        {
            Assert.Equal(await referenceConnection.ReadReplyAsync(), await miniRespConnection.ReadReplyAsync());
        }
    }

    private static async Task<string> SendAndReadRepliesUntilClosedAsync(RespConnection connection, string payload)
    {
        await using (connection)
        {
            await connection.WriteAsync(payload);
            return await ReadRepliesUntilClosedAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
    }

    private static async Task<string> ReadRepliesUntilClosedAsync(RespConnection connection)
    {
        var replies = "";
        while (!await connection.IsClosedByServerAsync())
            replies += await connection.ReadReplyAsync();

        return replies;
    }
}
