using System.Net;
using MiniResp.Testing;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(MiniResp.Conformance.ReferenceServer))]

[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace MiniResp.Conformance;

public sealed class ReferenceServer : IAsyncLifetime
{
    public const string Image = "redis:8.12.0-alpine";

    private readonly RedisContainer _container = new RedisBuilder(Image).Build();

    public EndPoint EndPoint => new DnsEndPoint(_container.Hostname, _container.GetMappedPublicPort(RedisBuilder.RedisPort));

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    internal async Task<RespConnection> FlushAndConnectAsync()
    {
        await using (var admin = await RespConnection.ConnectAsync(EndPoint))
        {
            var reply = await admin.SendAsync("FLUSHALL");
            if (reply != "+OK\r\n")
                throw new InvalidOperationException($"FLUSHALL failed on the reference server: {reply}");
        }

        return await RespConnection.ConnectAsync(EndPoint);
    }
}
