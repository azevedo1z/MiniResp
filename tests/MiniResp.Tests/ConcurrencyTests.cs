using MiniResp.Testing;

namespace MiniResp.Tests;

public sealed class ConcurrencyTests
{
    private const int ConnectionCount = 8;
    private const int IncrementsPerConnection = 200;
    private const int AccessorWriteCount = 200;

    [Fact]
    public async Task Increments_from_many_connections_beside_accessor_writes_are_never_lost()
    {
        await using var server = await MiniRespServer.StartAsync();
        var clients = await Task.WhenAll(Enumerable.Range(0, ConnectionCount).Select(_ => RespConnection.ConnectAsync(server.EndPoint)));

        var increments = clients.Select(client => IncrementRepeatedlyAsync(client));
        var accessorWrites = Task.Run(() =>
        {
            for (var index = 0; index < AccessorWriteCount; index++)
                server.HashSet("h", $"f{index}", "v");
        }, TestContext.Current.CancellationToken);
        await Task.WhenAll(increments.Append(accessorWrites));

        Assert.Equal($"{ConnectionCount * IncrementsPerConnection}", server.StringGet("n"));
        Assert.Equal(AccessorWriteCount, server.HashGetAll("h").Count);
        foreach (var client in clients)
            await client.DisposeAsync();
    }

    private static async Task IncrementRepeatedlyAsync(RespConnection client)
    {
        for (var index = 0; index < IncrementsPerConnection; index++)
            await client.SendAsync("INCR", "n");
    }
}
